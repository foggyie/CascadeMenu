using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace NonsenseMenu.Mods.Movement
{
    /// <summary>Which kind of controller is plugged in (for button names and the on-screen pad).</summary>
    internal enum PadFamily { Xbox360, XboxOne, PlayStation, Nintendo, Generic }

    /// <summary>
    /// Controller input for desktop play, through Unity's Input System: Xbox
    /// (360 / One / Series), PlayStation (DualShock 4 / DualSense), Nintendo
    /// (Switch Pro) and other gamepads all show up as <see cref="Gamepad"/>.
    /// The kind is detected automatically (<see cref="Family"/>) so buttons
    /// are named the way they're printed on your controller.
    ///
    /// Only live while Controller Play is on (<see cref="Enabled"/>), so a pad
    /// that's plugged in never moves you unless you asked for it.
    ///
    /// Sticks get a radial dead zone and a curved response (small pushes are
    /// fine, full push is full speed), like console games.
    /// </summary>
    internal static class GamepadInput
    {
        /// <summary>Set by Controller Play while it's on.</summary>
        internal static bool Enabled;
        internal static float DeadZone = 0.18f;
        internal static bool InvertY;
        internal static bool Rumble = true;

        internal static Gamepad Pad
        {
            get { return Enabled ? Gamepad.current : null; }
        }

        internal static bool Connected { get { return Pad != null; } }

        // ---- Controller kind -------------------------------------------------
        private static int _familyDevice = -1;
        private static PadFamily _family = PadFamily.Xbox360;

        /// <summary>
        /// Nintendo layout: A (right button) confirms and B (bottom) goes back
        /// in menus, like on a Switch. Set by Controller Play.
        /// </summary>
        internal static bool NintendoConfirmRight = true;

        /// <summary>The detected kind of the current controller (Xbox 360 when none).</summary>
        internal static PadFamily Family
        {
            get
            {
                Gamepad pad = Gamepad.current;
                if (pad == null) return _family;
                if (pad.deviceId != _familyDevice)
                {
                    _familyDevice = pad.deviceId;
                    _family = Detect(pad);
                }
                return _family;
            }
        }

        internal static PadFamily Detect(Gamepad pad)
        {
            if (pad == null) return PadFamily.Xbox360;
            string type = pad.GetType().Name.ToLowerInvariant();
            string all = string.Empty;
            try
            {
                var d = pad.description;
                all = (d.manufacturer + " " + d.product + " " + d.interfaceName + " " + pad.layout + " " + pad.displayName + " " + pad.name).ToLowerInvariant();
            }
            catch { }
            if (type.Contains("dualshock") || type.Contains("dualsense") || all.Contains("dualshock") || all.Contains("dualsense") ||
                all.Contains("sony") || all.Contains("playstation") || all.Contains("ps4") || all.Contains("ps5"))
                return PadFamily.PlayStation;
            if (type.Contains("switch") || all.Contains("nintendo") || all.Contains("pro controller") || all.Contains("joy-con") || all.Contains("joycon"))
                return PadFamily.Nintendo;
            if (type.Contains("xinput") || type.Contains("xbox") || all.Contains("xbox") || all.Contains("xinput"))
            {
                if (all.Contains("360")) return PadFamily.Xbox360;
                if (all.Contains("one") || all.Contains("series") || all.Contains("elite") || all.Contains("wireless controller"))
                    return PadFamily.XboxOne;
                return PadFamily.Xbox360;
            }
            return PadFamily.Generic;
        }

        internal static string FamilyName(PadFamily f)
        {
            switch (f)
            {
                case PadFamily.XboxOne: return "Xbox One / Series";
                case PadFamily.PlayStation: return "PlayStation";
                case PadFamily.Nintendo: return "Nintendo";
                case PadFamily.Generic: return "Gamepad";
                default: return "Xbox 360";
            }
        }

        /// <summary>
        /// A button's name on the current controller. Ids are the Xbox names:
        /// A B X Y LB RB LT RT L3 R3 Back Start Guide LS RS.
        /// (A is always the bottom face button, B the right one, and so on.)
        /// </summary>
        internal static string Label(string id) { return Label(id, Family); }

        internal static string Label(string id, PadFamily f)
        {
            switch (f)
            {
                case PadFamily.PlayStation:
                    switch (id)
                    {
                        case "A": return "Cross";
                        case "B": return "Circle";
                        case "X": return "Square";
                        case "Y": return "Triangle";
                        case "LB": return "L1";
                        case "RB": return "R1";
                        case "LT": return "L2";
                        case "RT": return "R2";
                        case "Back": return "Share";
                        case "Start": return "Options";
                        case "Guide": return "Home";
                    }
                    break;
                case PadFamily.Nintendo:
                    switch (id)
                    {
                        case "A": return "B";
                        case "B": return "A";
                        case "X": return "Y";
                        case "Y": return "X";
                        case "LB": return "L";
                        case "RB": return "R";
                        case "LT": return "ZL";
                        case "RT": return "ZR";
                        case "Back": return "-";
                        case "Start": return "+";
                        case "Guide": return "Home";
                    }
                    break;
                case PadFamily.XboxOne:
                    if (id == "Back") return "View";
                    if (id == "Start") return "Menu";
                    break;
            }
            return id;
        }

        /// <summary>The menu "confirm" button (bottom face, or right on Nintendo with that option on).</summary>
        internal static ButtonControl Confirm(Gamepad pad)
        {
            if (pad == null) return null;
            return Family == PadFamily.Nintendo && NintendoConfirmRight ? pad.buttonEast : pad.buttonSouth;
        }

        /// <summary>The menu "back" button.</summary>
        internal static ButtonControl Cancel(Gamepad pad)
        {
            if (pad == null) return null;
            return Family == PadFamily.Nintendo && NintendoConfirmRight ? pad.buttonSouth : pad.buttonEast;
        }

        /// <summary>Puts the mouse pointer on a screen point (pixels, bottom-left origin).</summary>
        internal static void WarpTo(Vector2 pos)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            pos.x = Mathf.Clamp(pos.x, 0f, Screen.width - 1f);
            pos.y = Mathf.Clamp(pos.y, 0f, Screen.height - 1f);
            try { mouse.WarpCursorPosition(pos); } catch { }
        }

        /// <summary>The Back / View button (opens and closes the menu).</summary>
        internal static bool MenuHeld
        {
            get
            {
                Gamepad pad = Pad;
                return pad != null && pad.selectButton.isPressed;
            }
        }

        internal static Vector2 LeftStick { get { return Shape(Pad != null ? Pad.leftStick.ReadValue() : Vector2.zero, 1.6f); } }

        internal static Vector2 RightStick
        {
            get
            {
                Vector2 v = Shape(Pad != null ? Pad.rightStick.ReadValue() : Vector2.zero, 2f);
                if (InvertY) v.y = -v.y;
                return v;
            }
        }

        /// <summary>Radial dead zone, then a power curve that keeps the direction.</summary>
        private static Vector2 Shape(Vector2 raw, float power)
        {
            float m = raw.magnitude;
            if (m <= DeadZone) return Vector2.zero;
            float t = Mathf.Clamp01((m - DeadZone) / (1f - DeadZone));
            return raw / m * Mathf.Pow(t, power);
        }

        internal static bool Held(ButtonControl b) { return Pad != null && b != null && b.isPressed; }
        internal static bool Pressed(ButtonControl b) { return Pad != null && b != null && b.wasPressedThisFrame; }

        private static float _rumbleUntil;

        /// <summary>A short buzz (hand taps, jumps). Stops by itself.</summary>
        internal static void Buzz(float low, float high, float seconds)
        {
            Gamepad pad = Pad;
            if (pad == null || !Rumble) return;
            try
            {
                pad.SetMotorSpeeds(Mathf.Clamp01(low), Mathf.Clamp01(high));
                _rumbleUntil = Time.unscaledTime + seconds;
            }
            catch { }
        }

        /// <summary>Call every frame: ends buzzes.</summary>
        internal static void Tick()
        {
            if (_rumbleUntil > 0f && Time.unscaledTime >= _rumbleUntil)
            {
                _rumbleUntil = 0f;
                StopRumble();
            }
        }

        internal static void StopRumble()
        {
            try { if (Gamepad.current != null) Gamepad.current.ResetHaptics(); } catch { }
        }

        // ---- driving the menus on PC: the pad acts as the mouse --------------
        /// <summary>Moves the real cursor by a screen-pixel delta.</summary>
        internal static void MoveCursor(Vector2 delta)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || delta.sqrMagnitude < 0.0001f) return;
            Vector2 pos = mouse.position.ReadValue() + delta;
            pos.x = Mathf.Clamp(pos.x, 0f, Screen.width - 1f);
            pos.y = Mathf.Clamp(pos.y, 0f, Screen.height - 1f);
            try { mouse.WarpCursorPosition(pos); } catch { }
        }

        /// <summary>Presses or releases the left mouse button (the menus' click).</summary>
        internal static void SetMouseButton(bool down)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            try
            {
                using (StateEvent.From(mouse, out InputEventPtr ptr))
                {
                    mouse.leftButton.WriteValueIntoEvent(down ? 1f : 0f, ptr);
                    InputSystem.QueueEvent(ptr);
                }
            }
            catch { }
        }

        /// <summary>One wheel notch up (+1) or down (-1).</summary>
        internal static void Scroll(float notches)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            try
            {
                using (StateEvent.From(mouse, out InputEventPtr ptr))
                {
                    mouse.scroll.WriteValueIntoEvent(new Vector2(0f, notches * 120f), ptr);
                    InputSystem.QueueEvent(ptr);
                }
            }
            catch { }
        }

        /// <summary>Presses or releases Escape (the menus' back / close).</summary>
        internal static void SetEscape(bool down)
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            try
            {
                using (StateEvent.From(kb, out InputEventPtr ptr))
                {
                    kb.escapeKey.WriteValueIntoEvent(down ? 1f : 0f, ptr);
                    InputSystem.QueueEvent(ptr);
                }
            }
            catch { }
        }
    }
}
