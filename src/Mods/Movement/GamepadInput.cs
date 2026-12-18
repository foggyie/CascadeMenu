using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace CascadeMenu.Mods.Movement
{
    /// <summary>
    /// Xbox (360 / One / Series) controller input for desktop play, through
    /// Unity's Input System (XInput pads show up as <see cref="Gamepad"/>).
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
