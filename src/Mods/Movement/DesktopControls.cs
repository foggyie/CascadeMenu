using NonsenseMenu.Menu;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NonsenseMenu.Mods.Movement
{
    /// <summary>
    /// Shared keyboard and mouse handling for desktop movement mods (WASD Fly,
    /// Walk Sim).
    ///
    /// Look: hold the right mouse button (or use the arrow keys). Yaw goes
    /// through <see cref="GTPlayer.Turn"/>, the same call snap turn uses, so
    /// the body, hands and velocity history turn together. Pitch tilts only
    /// the camera, and only when no headset is active (a headset owns the
    /// camera rotation).
    ///
    /// Input is ignored while you type in the menu, so writing text does not
    /// walk you around.
    ///
    /// Xbox controller (while Controller Play is on): left stick moves, click
    /// it to run, A jumps (and flies up), B flies down, right stick looks.
    /// While a menu is open the pad drives the menu instead.
    /// </summary>
    internal static class DesktopControls
    {
        private static int _users;
        private static float _pitch;
        private static bool _baseTaken;
        private static Quaternion _baseRotation;
        private static Camera _camera;
        private static Vector2 _padLook;      // smoothed right-stick look (deg/s)
        private static bool _padSprint;       // L3 latches run until the stick is let go

        /// <summary>
        /// Natural head motion, in degrees (0 = off): a slow, wandering sway so
        /// your head (which other players see) is never frozen like a statue.
        /// Set by Walk Sim. <see cref="MoveBob"/> adds a little more while moving.
        /// </summary>
        internal static float HeadSway;
        internal static float MoveBob;

        /// <summary>
        /// Body lean, in degrees, set by Walk Sim: roll into strafes and
        /// turns (circle strafing), pitch forward when running and back when
        /// backpedalling or crouching for a jump. Others see the head tilt.
        /// </summary>
        internal static float LeanRoll;
        internal static float LeanPitch;

        /// <summary>
        /// Mouse look without holding the right button (like a PC shooter): the
        /// cursor is locked and hidden and the mouse always turns your head.
        /// Opening a menu, holding Alt, or a hand held by Hand Touch frees it.
        /// Shared by WASD Fly, Walk Sim and VR Simulation.
        /// </summary>
        internal static bool FreeLook;
        /// <summary>Double-tap jump turns flying on and off (Walk Sim / VR Simulation).</summary>
        internal static bool DoubleTapFly = true;

        private static int _lookFrame = -1;
        private static float _lastJumpTap = -10f;
        private static bool _lockedCursor;

        internal struct MoveInput
        {
            public Vector2 Plane;     // x = strafe, y = forward, each -1..1
            public float Vertical;    // +1 Space, -1 Ctrl
            public bool Sprint;
            public bool Slow;
            public bool JumpPressed;
            public bool JumpHeld;     // Space / A still down (Walk Sim charges a bigger jump)
            public bool DoubleTap;    // second jump press within 0.3 s (toggles flying)
        }

        /// <summary>True when keystrokes belong to a menu text field instead.</summary>
        internal static bool InputBlocked
        {
            get
            {
                NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
                return menu != null && (menu.IsTyping || menu.IsRebinding);
            }
        }

        /// <summary>The pad belongs to the menu while one is open on PC.</summary>
        internal static bool PadToMenu
        {
            get
            {
                NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
                return menu != null && menu.AnyMenuOpen && !NonsenseMenuBehaviour.IsVrActive();
            }
        }

        internal static void Acquire()
        {
            _users++;
        }

        /// <summary>Last user out puts the camera pitch back.</summary>
        internal static void Release()
        {
            _users = Mathf.Max(0, _users - 1);
            if (_users > 0) return;
            if (_baseTaken && _camera != null) _camera.transform.localRotation = _baseRotation;
            _baseTaken = false;
            _camera = null;
            _pitch = 0f;
            _padLook = Vector2.zero;
            _padSprint = false;
            HeadSway = 0f;
            MoveBob = 0f;
            LeanRoll = 0f;
            LeanPitch = 0f;
            UnlockCursor();
        }

        /// <summary>Two jump presses close together. Call with each new press.</summary>
        internal static bool JumpTap()
        {
            float now = Time.unscaledTime;
            if (now - _lastJumpTap < 0.3f)
            {
                _lastJumpTap = -10f;
                return true;
            }
            _lastJumpTap = now;
            return false;
        }

        /// <summary>Turns WASD Fly on or off (double-tap jump). Returns true when it is now flying.</summary>
        internal static bool ToggleFly()
        {
            foreach (NonsenseMenu.Mods.Core.Mod mod in NonsenseMenu.Mods.Core.ModRegistry.DiscoveredMods)
            {
                if (!(mod is NonsenseMenu.Mods.Flight.WASDFly)) continue;
                bool on = !(mod.Enabled || mod.IsActive);
                NonsenseMenu.Mods.Core.ModRegistry.SetEffect(mod, on);
                NonsenseMenu.Mods.Core.ModKit.Notify("Flying", on ? "On: double-tap jump again to land" : "Off");
                return on;
            }
            return false;
        }

        /// <summary>True while WASD Fly is flying you (Walk Sim / VR Simulation hand the body to it).</summary>
        internal static bool Flying
        {
            get { return NonsenseMenu.Mods.Flight.WASDFly.FlyingNow; }
        }

        private static void UnlockCursor()
        {
            if (!_lockedCursor) return;
            _lockedCursor = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        internal static MoveInput ReadMove()
        {
            var input = new MoveInput();
            Keyboard kb = NonsenseMenu.Mods.Core.ModKit.Keys;
            if (kb == null || InputBlocked) return input;

            if (kb.wKey.isPressed) input.Plane.y += 1f;
            if (kb.sKey.isPressed) input.Plane.y -= 1f;
            if (kb.dKey.isPressed) input.Plane.x += 1f;
            if (kb.aKey.isPressed) input.Plane.x -= 1f;
            if (kb.spaceKey.isPressed) input.Vertical += 1f;
            if (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed) input.Vertical -= 1f;
            input.Sprint = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            input.Slow = kb.leftAltKey.isPressed || kb.rightAltKey.isPressed;
            input.JumpPressed = kb.spaceKey.wasPressedThisFrame;
            input.JumpHeld = kb.spaceKey.isPressed;
            if (input.JumpPressed) input.DoubleTap = JumpTap();

            Gamepad pad = GamepadInput.Pad;
            if (pad != null && !PadToMenu)
            {
                Vector2 stick = GamepadInput.LeftStick;
                input.Plane += stick;
                if (pad.leftStickButton.wasPressedThisFrame) _padSprint = true;
                if (stick.sqrMagnitude < 0.04f) _padSprint = false;
                input.Sprint |= _padSprint;
                if (pad.buttonSouth.isPressed) input.Vertical += 1f;
                if (pad.buttonEast.isPressed) input.Vertical -= 1f;
                if (pad.buttonSouth.wasPressedThisFrame)
                {
                    input.JumpPressed = true;
                    input.DoubleTap |= JumpTap();
                }
                input.JumpHeld |= pad.buttonSouth.isPressed;
                input.Vertical = Mathf.Clamp(input.Vertical, -1f, 1f);
            }
            if (input.Plane.sqrMagnitude > 1f) input.Plane.Normalize();
            return input;
        }

        /// <summary>Applies mouse / arrow-key look. Call once per frame from Update.</summary>
        internal static void Look(float sensitivity)
        {
            // Two movement mods on at once (Walk Sim + WASD Fly) must not turn you twice.
            if (_lookFrame == Time.frameCount) return;
            _lookFrame = Time.frameCount;

            GTPlayer player = GTPlayer.Instance;
            if (player == null || InputBlocked) { UnlockCursor(); return; }

            Keyboard kb = NonsenseMenu.Mods.Core.ModKit.Keys;
            Mouse mouse = Mouse.current;
            float yaw = 0f;
            float pitch = 0f;

            // Free look: the cursor is locked and the mouse always looks, unless a
            // menu is open, Alt is held, a hand is held out, or the game is in the background.
            NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
            bool freeLook = FreeLook && mouse != null && Application.isFocused && !NonsenseMenuBehaviour.IsVrActive()
                && (menu == null || !menu.AnyMenuOpen)
                && !HandTouchMod.MouseBusy && !VRSimMod.MouseBusy
                && !NonsenseMenu.Mods.Overlays.HudEditorMod.Editing
                && (kb == null || (!kb.leftAltKey.isPressed && !kb.rightAltKey.isPressed));
            if (freeLook)
            {
                if (!_lockedCursor || Cursor.lockState != CursorLockMode.Locked)
                {
                    _lockedCursor = true;
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
            else
            {
                UnlockCursor();
            }

            // While Hand Touch holds a hand (Q / E), right mouse is the grip, not mouse-look.
            if (mouse != null && (freeLook || (mouse.rightButton.isPressed && !HandTouchMod.MouseBusy && !VRSimMod.MouseBusy)))
            {
                Vector2 delta = mouse.delta.ReadValue();
                yaw += delta.x * 0.12f * sensitivity;
                pitch -= delta.y * 0.12f * sensitivity;
            }
            // Right stick: turn and look, with a touch of inertia so it eases
            // in and out like a head instead of snapping.
            {
                float dt = Time.unscaledDeltaTime;
                Vector2 want = GamepadInput.Pad != null && !PadToMenu ? GamepadInput.RightStick : Vector2.zero;
                want = new Vector2(want.x * 210f, -want.y * 140f) * sensitivity;
                _padLook = Vector2.Lerp(_padLook, want, 1f - Mathf.Exp(-14f * dt));
                if (_padLook.sqrMagnitude < 0.01f) _padLook = Vector2.zero;
                yaw += _padLook.x * dt;
                pitch += _padLook.y * dt;
            }
            if (kb != null)
            {
                float dt = Time.unscaledDeltaTime;
                if (kb.rightArrowKey.isPressed) yaw += 150f * dt * sensitivity;
                if (kb.leftArrowKey.isPressed) yaw -= 150f * dt * sensitivity;
                if (kb.upArrowKey.isPressed) pitch -= 100f * dt * sensitivity;
                if (kb.downArrowKey.isPressed) pitch += 100f * dt * sensitivity;
            }

            if (Mathf.Abs(yaw) > 0.0001f)
            {
                try { player.Turn(yaw); } catch { }
            }

            if (NonsenseMenuBehaviour.IsVrActive()) return;
            Camera camera = player.mainCamera != null ? player.mainCamera : Camera.main;
            if (camera == null) return;

            if (_camera != camera)
            {
                _camera = camera;
                _baseRotation = camera.transform.localRotation;
                _baseTaken = true;
                _pitch = 0f;
            }

            if (Mathf.Abs(pitch) > 0.0001f) _pitch = Mathf.Clamp(_pitch + pitch, -85f, 85f);

            // Natural head motion: slow wandering sway (plus a little more while moving).
            float swayP = 0f, swayY = 0f, swayR = 0f;
            if (HeadSway > 0f)
            {
                float t = Time.time;
                float amp = HeadSway + MoveBob;
                swayP = (Mathf.PerlinNoise(t * 0.23f, 3.1f) - 0.5f) * 2f * amp;
                swayY = (Mathf.PerlinNoise(7.7f, t * 0.17f) - 0.5f) * 2.6f * amp;
                swayR = (Mathf.PerlinNoise(t * 0.19f, 11.3f) - 0.5f) * 1.2f * amp;
            }
            camera.transform.localRotation = _baseRotation * Quaternion.Euler(_pitch + swayP + LeanPitch, swayY, swayR + LeanRoll);
        }

        /// <summary>Flat forward / right from where you are looking.</summary>
        internal static void FlatBasis(out Vector3 forward, out Vector3 right)
        {
            GTPlayer player = GTPlayer.Instance;
            Transform view = player != null && player.mainCamera != null
                ? player.mainCamera.transform
                : (player != null && player.headCollider != null ? player.headCollider.transform : null);

            forward = view != null ? Vector3.ProjectOnPlane(view.forward, Vector3.up) : Vector3.forward;
            if (forward.sqrMagnitude < 0.001f && view != null) forward = Vector3.ProjectOnPlane(view.up, Vector3.up);
            forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
            right = Vector3.Cross(Vector3.up, forward).normalized;
        }

        /// <summary>Full 3D forward (fly in the direction you look).</summary>
        internal static Vector3 ViewForward()
        {
            GTPlayer player = GTPlayer.Instance;
            if (player != null && player.mainCamera != null) return player.mainCamera.transform.forward;
            Vector3 f, r;
            FlatBasis(out f, out r);
            return f;
        }
    }

    /// <summary>
    /// Lets any mod switch Gorilla Tag's gravity off for the local player
    /// (read by <c>FlyGravityPatch</c>). Reference counted, so two mods can
    /// hold it at once and gravity only returns when both let go.
    /// </summary>
    internal static class GravityHold
    {
        internal static int Holds { get; private set; }

        internal static void Acquire()
        {
            Holds++;
        }

        internal static void Release()
        {
            Holds = Mathf.Max(0, Holds - 1);
        }
    }
}
