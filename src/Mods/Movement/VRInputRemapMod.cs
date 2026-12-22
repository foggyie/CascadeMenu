using NonsenseMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Movement
{
    /// <summary>
    /// VR Input Remap: change what your VR controllers do in Gorilla Tag.
    /// Swap hands, swap grip and trigger, swap the face buttons, invert or
    /// swap the thumbsticks, and make grip / trigger lighter or heavier to
    /// press. Works on a real headset's controllers and on VR Simulation's
    /// pretend ones (the remap runs after both are read, before the game uses
    /// them). Only your own input changes; nobody else is affected.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Movement")]
    public sealed class VRInputRemapMod : Mod
    {
        internal static VRInputRemapMod Instance;

        internal bool SwapHands;
        internal bool SwapGripTrigger;
        internal bool SwapFaceButtons;
        internal bool SwapSticks;
        internal bool InvertLeftX, InvertLeftY, InvertRightX, InvertRightY;
        internal float GripSensitivity = 1f;
        internal float TriggerSensitivity = 1f;

        /// <summary>True while any remap is switched on (Hand Touch then skips its second write).</summary>
        internal static bool Changing
        {
            get
            {
                VRInputRemapMod m = Instance;
                return m != null && m.IsActive && m.AnyOption;
            }
        }

        private bool AnyOption
        {
            get
            {
                return SwapHands || SwapGripTrigger || SwapFaceButtons || SwapSticks ||
                       InvertLeftX || InvertLeftY || InvertRightX || InvertRightY ||
                       Mathf.Abs(GripSensitivity - 1f) > 0.01f || Mathf.Abs(TriggerSensitivity - 1f) > 0.01f;
            }
        }

        public VRInputRemapMod()
        {
            Name = "VR Input Remap";
            isToggle = true;
            Instance = this;

            AddSetting(ModSetting.Info("what", "Applies to",
                "Your headset's controllers, and VR Simulation's pretend ones",
                () => "Real VR controllers + VR Simulation"));
            AddSetting(ModSetting.Toggle("hands", "Swap left and right hands",
                "Every button and stick on the left controller acts as the right one, and the other way round",
                () => SwapHands, v => SwapHands = v));
            AddSetting(ModSetting.Toggle("griptrig", "Swap grip and trigger",
                "Grip acts as the trigger and the trigger as grip, on both hands",
                () => SwapGripTrigger, v => SwapGripTrigger = v));
            AddSetting(ModSetting.Toggle("face", "Swap face buttons",
                "A acts as B and X as Y (primary and secondary swap), on both hands",
                () => SwapFaceButtons, v => SwapFaceButtons = v));
            AddSetting(ModSetting.Toggle("sticks", "Swap thumbsticks",
                "The left stick acts as the right one (turning) and the other way round",
                () => SwapSticks, v => SwapSticks = v));
            AddSetting(ModSetting.Toggle("lx", "Invert left stick left/right", "Flip the left stick sideways",
                () => InvertLeftX, v => InvertLeftX = v));
            AddSetting(ModSetting.Toggle("ly", "Invert left stick up/down", "Flip the left stick up and down",
                () => InvertLeftY, v => InvertLeftY = v));
            AddSetting(ModSetting.Toggle("rx", "Invert right stick left/right",
                "Flip the right stick sideways (snap / smooth turn goes the other way)",
                () => InvertRightX, v => InvertRightX = v));
            AddSetting(ModSetting.Toggle("ry", "Invert right stick up/down", "Flip the right stick up and down",
                () => InvertRightY, v => InvertRightY = v));
            AddSetting(ModSetting.Slider("grip", "Grip sensitivity",
                "Above 1x a lighter squeeze counts as a full grip; below 1x you have to squeeze harder", 0.5f, 2.5f,
                () => GripSensitivity, v => GripSensitivity = v, v => v.ToString("0.00") + "x"));
            AddSetting(ModSetting.Slider("trigger", "Trigger sensitivity",
                "Above 1x a lighter pull counts as a full trigger; below 1x you have to pull harder", 0.5f, 2.5f,
                () => TriggerSensitivity, v => TriggerSensitivity = v, v => v.ToString("0.00") + "x"));
            AddSetting(ModSetting.Button("reset", "Reset", "Turn every remap off", "Reset", () =>
            {
                SwapHands = SwapGripTrigger = SwapFaceButtons = SwapSticks = false;
                InvertLeftX = InvertLeftY = InvertRightX = InvertRightY = false;
                GripSensitivity = TriggerSensitivity = 1f;
                ModKit.Notify("VR Input Remap", "Back to normal controls.");
            }));
        }

        // Last frame's final states, for the "pressed this frame" flags.
        private static bool _lgPrev, _rgPrev, _lgRelPrev = true, _rgRelPrev = true;
        private static bool _liPrev, _riPrev, _liRelPrev = true, _riRelPrev = true;

        private static readonly AccessTools.FieldRef<ControllerInputPoller, bool> LeftIndexPressed = Ref("_leftIndexPressed");
        private static readonly AccessTools.FieldRef<ControllerInputPoller, bool> LeftIndexReleased = Ref("_leftIndexReleased");
        private static readonly AccessTools.FieldRef<ControllerInputPoller, bool> LeftIndexPressedNow = Ref("_leftIndexPressedThisFrame");
        private static readonly AccessTools.FieldRef<ControllerInputPoller, bool> LeftIndexReleasedNow = Ref("_leftIndexReleasedThisFrame");
        private static readonly AccessTools.FieldRef<ControllerInputPoller, bool> RightIndexPressed = Ref("_rightIndexPressed");
        private static readonly AccessTools.FieldRef<ControllerInputPoller, bool> RightIndexReleased = Ref("_rightIndexReleased");
        private static readonly AccessTools.FieldRef<ControllerInputPoller, bool> RightIndexPressedNow = Ref("_rightIndexPressedThisFrame");
        private static readonly AccessTools.FieldRef<ControllerInputPoller, bool> RightIndexReleasedNow = Ref("_rightIndexReleasedThisFrame");

        private static AccessTools.FieldRef<ControllerInputPoller, bool> Ref(string name)
        {
            try { return AccessTools.FieldRefAccess<ControllerInputPoller, bool>(name); }
            catch { return null; }
        }

        /// <summary>Runs after the controllers (and any simulated buttons) are read, before presses are worked out.</summary>
        internal static void Apply(ControllerInputPoller p)
        {
            VRInputRemapMod m = Instance;
            if (p == null || m == null || !m.IsActive || !m.AnyOption) return;

            if (m.SwapHands)
            {
                Swap(ref p.leftControllerGripFloat, ref p.rightControllerGripFloat);
                Swap(ref p.leftControllerIndexFloat, ref p.rightControllerIndexFloat);
                Swap(ref p.leftControllerIndexTouch, ref p.rightControllerIndexTouch);
                Swap(ref p.leftControllerPrimaryButton, ref p.rightControllerPrimaryButton);
                Swap(ref p.leftControllerSecondaryButton, ref p.rightControllerSecondaryButton);
                Swap(ref p.leftControllerPrimaryButtonTouch, ref p.rightControllerPrimaryButtonTouch);
                Swap(ref p.leftControllerSecondaryButtonTouch, ref p.rightControllerSecondaryButtonTouch);
                Swap(ref p.leftControllerPrimary2DAxis, ref p.rightControllerPrimary2DAxis);
            }
            if (m.SwapGripTrigger)
            {
                Swap(ref p.leftControllerGripFloat, ref p.leftControllerIndexFloat);
                Swap(ref p.rightControllerGripFloat, ref p.rightControllerIndexFloat);
            }
            if (m.SwapFaceButtons)
            {
                Swap(ref p.leftControllerPrimaryButton, ref p.leftControllerSecondaryButton);
                Swap(ref p.rightControllerPrimaryButton, ref p.rightControllerSecondaryButton);
                Swap(ref p.leftControllerPrimaryButtonTouch, ref p.leftControllerSecondaryButtonTouch);
                Swap(ref p.rightControllerPrimaryButtonTouch, ref p.rightControllerSecondaryButtonTouch);
            }
            if (m.SwapSticks) Swap(ref p.leftControllerPrimary2DAxis, ref p.rightControllerPrimary2DAxis);
            if (m.InvertLeftX) p.leftControllerPrimary2DAxis.x = -p.leftControllerPrimary2DAxis.x;
            if (m.InvertLeftY) p.leftControllerPrimary2DAxis.y = -p.leftControllerPrimary2DAxis.y;
            if (m.InvertRightX) p.rightControllerPrimary2DAxis.x = -p.rightControllerPrimary2DAxis.x;
            if (m.InvertRightY) p.rightControllerPrimary2DAxis.y = -p.rightControllerPrimary2DAxis.y;

            p.leftControllerGripFloat = Mathf.Clamp01(p.leftControllerGripFloat * m.GripSensitivity);
            p.rightControllerGripFloat = Mathf.Clamp01(p.rightControllerGripFloat * m.GripSensitivity);
            p.leftControllerIndexFloat = Mathf.Clamp01(p.leftControllerIndexFloat * m.TriggerSensitivity);
            p.rightControllerIndexFloat = Mathf.Clamp01(p.rightControllerIndexFloat * m.TriggerSensitivity);

            // Work the presses out again from the remapped values.
            Grab(p.leftControllerGripFloat, ref _lgPrev, ref _lgRelPrev,
                out p.leftGrab, out p.leftGrabRelease, out p.leftGrabMomentary, out p.leftGrabReleaseMomentary);
            Grab(p.rightControllerGripFloat, ref _rgPrev, ref _rgRelPrev,
                out p.rightGrab, out p.rightGrabRelease, out p.rightGrabMomentary, out p.rightGrabReleaseMomentary);
            p.leftControllerTriggerButton = p.leftControllerIndexFloat >= 0.75f;
            p.rightControllerTriggerButton = p.rightControllerIndexFloat >= 0.75f;
            bool a, b, c, d;
            Grab(p.leftControllerIndexFloat, ref _liPrev, ref _liRelPrev, out a, out b, out c, out d);
            Write(p, LeftIndexPressed, a); Write(p, LeftIndexReleased, b); Write(p, LeftIndexPressedNow, c); Write(p, LeftIndexReleasedNow, d);
            Grab(p.rightControllerIndexFloat, ref _riPrev, ref _riRelPrev, out a, out b, out c, out d);
            Write(p, RightIndexPressed, a); Write(p, RightIndexReleased, b); Write(p, RightIndexPressedNow, c); Write(p, RightIndexReleasedNow, d);
        }

        private static void Grab(float value, ref bool prevPressed, ref bool prevReleased,
            out bool pressed, out bool released, out bool pressedNow, out bool releasedNow)
        {
            pressed = value >= 0.75f;
            released = value <= 0.65f;
            pressedNow = pressed && !prevPressed;
            releasedNow = released && !prevReleased;
            prevPressed = pressed;
            prevReleased = released;
        }

        private static void Write(ControllerInputPoller p, AccessTools.FieldRef<ControllerInputPoller, bool> field, bool value)
        {
            if (field == null) return;
            try { field(p) = value; } catch { }
        }

        private static void Swap<T>(ref T a, ref T b)
        {
            T t = a;
            a = b;
            b = t;
        }
    }
}

namespace NonsenseMenu.Patches
{
    using NonsenseMenu.Mods.Movement;

    /// <summary>VR Input Remap: last to touch the controller values before the game uses them.</summary>
    [HarmonyPatch(typeof(ControllerInputPoller), "_UpdatePressFlags")]
    internal static class VRInputRemapPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        private static void Prefix(ControllerInputPoller __instance)
        {
            try { VRInputRemapMod.Apply(__instance); }
            catch { }
        }
    }
}
