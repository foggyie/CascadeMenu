using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Desktop;
using NonsenseMenu.Mods.Flight;
using NonsenseMenu.Mods.Fun;
using NonsenseMenu.Mods.Game;
using NonsenseMenu.Mods.Movement;
using NonsenseMenu.Mods.Performance;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Snake;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Visual;

namespace NonsenseMenu.Menu
{
    /// <summary>One physical controller button that can be used as a bind.</summary>
    internal enum VrButton
    {
        None = 0,
        LeftPrimary,     // X
        LeftSecondary,   // Y
        LeftTrigger,
        LeftGrip,
        LeftStick,       // joystick click
        RightPrimary,    // A
        RightSecondary,  // B
        RightTrigger,
        RightGrip,
        RightStick,      // joystick click

        // Stick pushes. Appended so saved binds keep their meaning.
        LeftStickUp,
        LeftStickDown,
        LeftStickLeft,
        LeftStickRight,
        RightStickUp,
        RightStickDown,
        RightStickLeft,
        RightStickRight
    }

    /// <summary>
    /// One place for VR controller reads.
    ///
    /// Gorilla Tag drives its own input through the Input System, so the most
    /// reliable source is the XR device that XRController.leftHand/rightHand
    /// points at. Controls are looked up by name because different Input System
    /// builds expose different typed properties.
    ///
    /// Fallback chain: XRController (Input System) -> ControllerInputPoller ->
    /// legacy UnityEngine.XR.InputDevices. That keeps sticks and buttons alive
    /// on SteamVR, OpenXR, Oculus and the legacy XR runtime.
    /// </summary>
    internal static class VrInput
    {
        /// <summary>Dropdown labels, in <see cref="VrButton"/> order.</summary>
        // Quest / Index naming: the left controller has X (bottom) and Y (top),
        // the right controller has A (bottom) and B (top).
        internal static readonly string[] ButtonNames =
        {
            "None",
            "Left X (bottom button)",
            "Left Y (top button)",
            "Left Trigger",
            "Left Grip",
            "Left Stick click",
            "Right A (bottom button)",
            "Right B (top button)",
            "Right Trigger",
            "Right Grip",
            "Right Stick click",
            "Left Stick push up",
            "Left Stick push down",
            "Left Stick push left",
            "Left Stick push right",
            "Right Stick push up",
            "Right Stick push down",
            "Right Stick push left",
            "Right Stick push right"
        };

        /// <summary>"Left hand", "Right hand" or "Not bound".</summary>
        internal static string HandOf(VrButton button)
        {
            if (button == VrButton.None) return "Not bound";
            return IsLeft(button) ? "Left hand" : "Right hand";
        }

        /// <summary>True for the eight stick-push directions.</summary>
        internal static bool IsStickPush(VrButton button)
        {
            return button >= VrButton.LeftStickUp && button <= VrButton.RightStickRight;
        }

        /// <summary>
        /// What Gorilla Tag itself does with this input, or null. Used by the
        /// bind checker so a bind that also turns you or grabs is flagged.
        /// </summary>
        internal static string GameUse(VrButton button)
        {
            switch (button)
            {
                case VrButton.RightStickLeft:
                case VrButton.RightStickRight:
                    return "turning (if turn is on)";
                case VrButton.LeftGrip:
                case VrButton.RightGrip:
                    return "grabbing";
                default:
                    return null;
            }
        }

        private const float PushOn = 0.7f;   // stick must go this far to count
        private const float PushOff = 0.45f; // and come back this far to release

        private const int ButtonCount = (int)VrButton.RightStickRight + 1;

        private static readonly bool[] LastHeld = new bool[ButtonCount];

        private static readonly bool[] PressedThisFrame = new bool[ButtonCount];

        private static int _cachedFrame = -1;

        internal static bool VrActive
        {
            get { return UnityEngine.XR.XRSettings.isDeviceActive; }
        }

        // -----------------------------------------------------------------
        // Parsing / formatting
        // -----------------------------------------------------------------
        internal static VrButton Parse(string value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                VrButton parsed;
                if (Enum.TryParse(value.Trim(), true, out parsed))
                {
                    return parsed;
                }
            }
            return VrButton.None;
        }

        internal static string Format(VrButton button)
        {
            return button.ToString();
        }

        internal static int IndexOf(string value)
        {
            return Mathf.Clamp((int)Parse(value), 0, ButtonNames.Length - 1);
        }

        internal static VrButton FromIndex(int index)
        {
            return (VrButton)Mathf.Clamp(index, 0, ButtonNames.Length - 1);
        }

        internal static string Name(VrButton button)
        {
            int index = Mathf.Clamp((int)button, 0, ButtonNames.Length - 1);
            return ButtonNames[index];
        }

        // -----------------------------------------------------------------
        // Sticks
        // -----------------------------------------------------------------
        /// <summary>Right stick, preferring the Input System XR device.</summary>
        internal static Vector2 RightStick()
        {
            XRController right = XRController.rightHand;
            if (right != null)
            {
                Vector2Control axis = right.TryGetChildControl<Vector2Control>("primary2DAxis");
                if (axis != null)
                {
                    Vector2 value = axis.ReadValue();
                    if (value.sqrMagnitude > 0.0001f)
                    {
                        return value;
                    }
                }
            }

            ControllerInputPoller poller = ControllerInputPoller.instance;
            if (poller != null)
            {
                return poller.rightControllerPrimary2DAxis;
            }
            return LegacyStick(false);
        }

        /// <summary>Left stick, same sources as <see cref="RightStick"/>.</summary>
        internal static Vector2 LeftStick()
        {
            XRController left = XRController.leftHand;
            if (left != null)
            {
                Vector2Control axis = left.TryGetChildControl<Vector2Control>("primary2DAxis");
                if (axis != null)
                {
                    Vector2 value = axis.ReadValue();
                    if (value.sqrMagnitude > 0.0001f)
                    {
                        return value;
                    }
                }
            }

            ControllerInputPoller poller = ControllerInputPoller.instance;
            if (poller != null)
            {
                Vector2 value = poller.leftControllerPrimary2DAxis;
                if (value.sqrMagnitude > 0.0001f) return value;
            }
            return LegacyStick(true);
        }

        private static Vector2 LegacyStick(bool left)
        {
            UnityEngine.XR.InputDevice device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(
                left ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand);
            Vector2 value;
            if (device.isValid && device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out value))
            {
                return value;
            }
            return Vector2.zero;
        }

        /// <summary>
        /// Stick push as a button, with hysteresis so a push held near the
        /// threshold does not flicker on and off.
        /// </summary>
        private static bool StickPushHeld(VrButton button)
        {
            EnsureFrame(); // keeps LastHeld current for the hysteresis below
            Vector2 stick = IsLeft(button) ? LeftStick() : RightStick();
            float amount;
            switch (button)
            {
                case VrButton.LeftStickUp:
                case VrButton.RightStickUp: amount = stick.y; break;
                case VrButton.LeftStickDown:
                case VrButton.RightStickDown: amount = -stick.y; break;
                case VrButton.LeftStickLeft:
                case VrButton.RightStickLeft: amount = -stick.x; break;
                default: amount = stick.x; break;
            }
            // Mostly in this direction, not a diagonal that belongs to a neighbour.
            bool dominant = amount >= Mathf.Max(Mathf.Abs(stick.x), Mathf.Abs(stick.y)) - 0.001f;
            float threshold = LastHeld[(int)button] ? PushOff : PushOn;
            return amount > threshold && (dominant || LastHeld[(int)button]);
        }

        // -----------------------------------------------------------------
        // Buttons
        // -----------------------------------------------------------------
        /// <summary>True while the button is held down.</summary>
        internal static bool Held(VrButton button)
        {
            if (button == VrButton.None)
            {
                return false;
            }

            if (IsStickPush(button))
            {
                return StickPushHeld(button);
            }

            if (IsStickClick(button))
            {
                // OR across Input System + Legacy XR because some OpenXR/SteamVR profiles
                // expose a stub primary2DAxisClick that stays false while the other backend reports true.
                bool? inputSys = ReadInputSystem(button);
                if (inputSys == true) return true;
                bool? legacy = ReadLegacy(button);
                return legacy == true;
            }

            bool? value = ReadInputSystem(button);
            if (value.HasValue) return value.Value;

            value = ReadPoller(button);
            if (value.HasValue) return value.Value;

            value = ReadLegacy(button);
            return value.HasValue && value.Value;
        }

        /// <summary>True on the frame the button went down.</summary>
        internal static bool Pressed(VrButton button)
        {
            if (button == VrButton.None)
            {
                return false;
            }

            EnsureFrame();
            return PressedThisFrame[(int)button];
        }

        /// <summary>Right stick click, kept for existing callers.</summary>
        internal static bool RightStickClicked()
        {
            return Pressed(VrButton.RightStick);
        }

        /// <summary>First button that went down this frame, or None.</summary>
        internal static bool CapturePressed(out VrButton button)
        {
            EnsureFrame();
            for (int i = 1; i < ButtonCount; i++)
            {
                // Stick pushes are picked from the dropdown instead: the stick
                // also scrolls the menu, so a scroll would get captured.
                if (PressedThisFrame[i] && !IsStickPush((VrButton)i))
                {
                    button = (VrButton)i;
                    return true;
                }
            }
            button = VrButton.None;
            return false;
        }

        /// <summary>
        /// Marks everything that is already held as "not new". Called when a
        /// rebind starts so the trigger/grip used to press the Rebind button is
        /// not captured as the new binding.
        /// </summary>
        internal static void PrimeHeld()
        {
            EnsureFrame();
            for (int i = 0; i < ButtonCount; i++)
            {
                PressedThisFrame[i] = false;
            }
        }

        private static void EnsureFrame()
        {
            int frame = Time.frameCount;
            if (frame == _cachedFrame)
            {
                return;
            }
            _cachedFrame = frame;

            for (int i = 1; i < ButtonCount; i++)
            {
                bool now = Held((VrButton)i);
                PressedThisFrame[i] = now && !LastHeld[i];
                LastHeld[i] = now;
            }
        }

        // -----------------------------------------------------------------
        // Sources
        // -----------------------------------------------------------------
        private static bool? ReadInputSystem(VrButton button)
        {
            XRController controller = Hand(button);
            if (controller == null)
            {
                return null;
            }

            if (IsAxis(button))
            {
                AxisControl axis = controller.TryGetChildControl<AxisControl>(ControlName(button));
                if (axis != null)
                {
                    return axis.ReadValue() > 0.5f;
                }
                return null;
            }

            if (IsStickClick(button))
            {
                ButtonControl thumb = controller.TryGetChildControl<ButtonControl>("thumbstickClicked");
                if (thumb != null && thumb.isPressed) return true;
                ButtonControl primary = controller.TryGetChildControl<ButtonControl>("primary2DAxisClick");
                if (primary != null && primary.isPressed) return true;
                ButtonControl secondary = controller.TryGetChildControl<ButtonControl>("secondary2DAxisClick");
                if (secondary != null && secondary.isPressed) return true;
                ButtonControl joy = controller.TryGetChildControl<ButtonControl>("joystickClicked");
                if (joy != null && joy.isPressed) return true;
                return false;
            }

            ButtonControl control = controller.TryGetChildControl<ButtonControl>(ControlName(button));
            return control != null ? (bool?)control.isPressed : null;
        }

        private static bool? ReadPoller(VrButton button)
        {
            ControllerInputPoller poller = ControllerInputPoller.instance;
            if (poller == null)
            {
                return null;
            }

            switch (button)
            {
                case VrButton.LeftPrimary:
                    return poller.leftControllerPrimaryButton;
                case VrButton.LeftSecondary:
                    return poller.leftControllerSecondaryButton;
                case VrButton.LeftTrigger:
                    return poller.leftControllerTriggerButton || poller.leftControllerIndexFloat > 0.5f;
                case VrButton.LeftGrip:
                    return poller.leftControllerGripFloat > 0.5f;
                case VrButton.RightPrimary:
                    return poller.rightControllerPrimaryButton;
                case VrButton.RightSecondary:
                    return poller.rightControllerSecondaryButton;
                case VrButton.RightTrigger:
                    return poller.rightControllerTriggerButton || poller.rightControllerIndexFloat > 0.5f;
                case VrButton.RightGrip:
                    return poller.rightControllerGripFloat > 0.5f;
                default:
                    // The poller does not expose the joystick click.
                    return null;
            }
        }

        private static bool? ReadLegacy(VrButton button)
        {
            bool left = IsLeft(button);
            UnityEngine.XR.InputDevice device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(
                left ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand);
            if (!device.isValid)
            {
                return null;
            }

            switch (button)
            {
                case VrButton.LeftPrimary:
                case VrButton.RightPrimary:
                    if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool primary))
                    {
                        return primary;
                    }
                    break;

                case VrButton.LeftSecondary:
                case VrButton.RightSecondary:
                    if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool secondary))
                    {
                        return secondary;
                    }
                    break;

                case VrButton.LeftTrigger:
                case VrButton.RightTrigger:
                    if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out float trigger))
                    {
                        return trigger > 0.5f;
                    }
                    if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out bool triggerButton))
                    {
                        return triggerButton;
                    }
                    break;

                case VrButton.LeftGrip:
                case VrButton.RightGrip:
                    if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.grip, out float grip))
                    {
                        return grip > 0.5f;
                    }
                    if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool gripButton))
                    {
                        return gripButton;
                    }
                    break;

                case VrButton.LeftStick:
                case VrButton.RightStick:
                    if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxisClick, out bool primaryClick))
                    {
                        return primaryClick;
                    }
                    if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondary2DAxisClick, out bool secondaryClick))
                    {
                        return secondaryClick;
                    }
                    break;
            }
            return null;
        }

        private static XRController Hand(VrButton button)
        {
            return IsLeft(button) ? XRController.leftHand : XRController.rightHand;
        }

        private static bool IsLeft(VrButton button)
        {
            switch (button)
            {
                case VrButton.LeftPrimary:
                case VrButton.LeftSecondary:
                case VrButton.LeftTrigger:
                case VrButton.LeftGrip:
                case VrButton.LeftStick:
                case VrButton.LeftStickUp:
                case VrButton.LeftStickDown:
                case VrButton.LeftStickLeft:
                case VrButton.LeftStickRight:
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsAxis(VrButton button)
        {
            switch (button)
            {
                case VrButton.LeftTrigger:
                case VrButton.RightTrigger:
                case VrButton.LeftGrip:
                case VrButton.RightGrip:
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsStickClick(VrButton button)
        {
            return button == VrButton.LeftStick || button == VrButton.RightStick;
        }

        private static string ControlName(VrButton button)
        {
            switch (button)
            {
                case VrButton.LeftPrimary:
                case VrButton.RightPrimary:
                    return "primaryButton";
                case VrButton.LeftSecondary:
                case VrButton.RightSecondary:
                    return "secondaryButton";
                case VrButton.LeftTrigger:
                case VrButton.RightTrigger:
                    return "trigger";
                case VrButton.LeftGrip:
                case VrButton.RightGrip:
                    return "grip";
                default:
                    return "primary2DAxisClick";
            }
        }
    }
}
