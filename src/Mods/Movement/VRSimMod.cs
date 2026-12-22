using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using GorillaLocomotion;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace NonsenseMenu.Mods.Movement
{
    /// <summary>
    /// VR Simulation: the Xbox pad (or keyboard and mouse) pretends to be a
    /// pair of VR controllers, and Gorilla Tag's own arm physics moves you,
    /// exactly as it does for a headset player. Nothing here sets your speed:
    /// the simulated hands touch the ground and push, and the game does the
    /// rest (so momentum, slides, glides and wall climbs all behave like VR).
    ///
    /// This is separate from Walk Sim. Walk Sim moves the body itself and
    /// animates the arms to match; VR Simulation only moves the hands.
    ///
    /// Moving: push the left stick (or WASD) and both arms paddle the ground
    /// the opposite way, one after the other, each hand swinging back round
    /// in a loop. Backwards pushes from under you out in front; sideways
    /// pushes outward. Run (L3 / Shift) pumps faster and longer, so the body
    /// glides between pushes. Walk into a wall to climb it hand over hand.
    ///
    /// Jumping: hold A (or Space) and the hands press down while the body
    /// sinks; let go and both arms shove the ground away. The longer the
    /// crouch, the higher you go. In the air the arms swing up, then reach
    /// down to catch the landing.
    ///
    /// Buttons: every simulated VR control (grips, triggers, X / Y / A / B)
    /// and the two hand-reaches can be set to any pad button in the settings.
    /// A reached hand goes out to the middle of the screen (aim with the
    /// right stick) to press buttons, grab ropes or tag people.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Movement")]
    public sealed class VRSimMod : Mod
    {
        internal static VRSimMod Instance;
        /// <summary>True while the simulated hands are driving the game's hands.</summary>
        internal static bool Driving;
        /// <summary>A hand is reached out to the screen centre (the overlay draws a crosshair).</summary>
        internal static bool Aiming;
        /// <summary>Q / E holds a hand out: the mouse buttons are its trigger and grip, not mouse-look.</summary>
        internal static bool MouseBusy;

        // ---- Simulated VR buttons, read by the poller patch -------------------
        internal static float GripL, GripR, TriggerL, TriggerR;
        internal static bool PrimaryL, PrimaryR, SecondaryL, SecondaryR;

        // ---- Settings ----------------------------------------------------------
        private float _stand = 0.72f;
        private float _stroke = 0.42f;
        private float _rate = 1.9f;
        private float _runBoost = 1.45f;
        private float _lift = 0.2f;
        private float _jumpPower = 1f;
        private bool _charge = true;
        private bool _climb = true;
        private float _look = 1f;
        private bool _natural = true;
        private float _headSway = 0.6f;
        private float _reach = 0.55f;

        internal const int CtlGripL = 0, CtlGripR = 1, CtlTrigL = 2, CtlTrigR = 3, CtlPrimL = 4, CtlSecL = 5,
            CtlPrimR = 6, CtlSecR = 7, CtlReachL = 8, CtlReachR = 9, CtlJump = 10;

        internal static readonly string[] ControlNames =
        {
            "Left grip", "Right grip", "Left trigger", "Right trigger",
            "Left X (primary)", "Left Y (secondary)", "Right A (primary)", "Right B (secondary)",
            "Reach left hand", "Reach right hand", "Jump",
        };

        /// <summary>Dropdown names: every controller family's name for each button.</summary>
        internal static readonly string[] PadNames =
        {
            "None", "LT / L2 / ZL", "RT / R2 / ZR", "LB / L1 / L", "RB / R1 / R",
            "A / Cross (bottom)", "B / Circle (right)", "X / Square (left)", "Y / Triangle (top)",
            "L3 (left stick click)", "R3 (right stick click)",
            "D-pad up", "D-pad down", "D-pad left", "D-pad right", "Start / Options / +",
        };

        // GamepadInput.Label ids for the same slots (D-pad names need no translating).
        private static readonly string[] PadIds =
        {
            null, "LT", "RT", "LB", "RB", "A", "B", "X", "Y", "L3", "R3",
            "D-pad up", "D-pad down", "D-pad left", "D-pad right", "Start",
        };

        /// <summary>A mapped button's name on the plugged-in controller (Cross, ZL, L1, ...).</summary>
        private string Btn(int control)
        {
            int i = Mathf.Clamp(_map[control], 0, PadIds.Length - 1);
            return i == 0 ? "None" : GamepadInput.Label(PadIds[i]);
        }

        private static readonly int[] DefaultMap = { 1, 2, 7, 8, 13, 11, 6, 14, 3, 4, 5 };
        private readonly int[] _map = (int[])DefaultMap.Clone();

        // ---- State -----------------------------------------------------------------
        private sealed class SimHand
        {
            public bool Left;
            public VRMap Map;
            public Transform SavedOverride;
            public Transform Visual;
            public Transform Controller;
            public Vector3 ControllerLocalPos;
            public Quaternion ControllerLocalRot;
            public bool HasLocal;
            public Vector3 Local;           // body frame (x right, y up, z forward), metres at scale 1
            public float ReachWeight;
            public bool Reaching;
            public Quaternion Rot = Quaternion.identity;
            public bool WasColliding;
        }

        private readonly SimHand _l = new SimHand { Left = true };
        private readonly SimHand _r = new SimHand { Left = false };
        private bool _captured;
        private VRRig _rig;

        private Vector2 _stick;
        private Vector2 _dir = new Vector2(0f, 1f);
        private bool _sprint;
        private bool _jumpHeld;
        private float _phase;
        private int _jumpState;             // 0 none, 1 crouch, 2 push
        private float _jumpT;
        private float _jumpCharge;
        private float _crouchY;
        private float _airPoseUntil;
        private int _mask;
        private float _nextMask;
        private bool _jumpWasHeld;
        private float _ownTap = -10f;
        private float _seed;

        public VRSimMod()
        {
            Name = "VR Simulation";
            isToggle = true;
            Instance = this;
            _seed = Random.value * 50f;

            AddSetting(ModSetting.Info("how", "How it works",
                "The pad acts as two VR controllers and the game's own arm physics moves you",
                () => "LS paddle · L3 run · RS look · hold " + Btn(CtlJump) + " to jump"));
            AddSetting(ModSetting.Slider("stand", "Arm length (stand height)",
                "How far below your head the hands push the ground: longer arms stand you up taller", 0.45f, 1f,
                () => _stand, v => _stand = v, v => v.ToString("0.00") + " m"));
            AddSetting(ModSetting.Slider("stroke", "Stroke length",
                "How far each hand pushes per stroke: longer strokes go faster", 0.2f, 0.7f,
                () => _stroke, v => _stroke = v, v => v.ToString("0.00") + " m"));
            AddSetting(ModSetting.Slider("rate", "Arm speed",
                "Strokes per second with the stick all the way over", 0.8f, 3.5f,
                () => _rate, v => _rate = v, v => v.ToString("0.0") + "/s"));
            AddSetting(ModSetting.Slider("run", "Run boost",
                "How much faster and longer the arms pump while running (L3 / Shift)", 1f, 2.2f,
                () => _runBoost, v => _runBoost = v, v => v.ToString("0.00") + "x"));
            AddSetting(ModSetting.Slider("lift", "Arm swing height",
                "How high each hand swings back round between pushes", 0.08f, 0.4f,
                () => _lift, v => _lift = v, v => v.ToString("0.00") + " m"));
            AddSetting(ModSetting.Slider("jump", "Jump power",
                "How hard both arms shove off the ground when you jump", 0.5f, 2f,
                () => _jumpPower, v => _jumpPower = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Toggle("charge", "Charge jumps",
                "Hold jump to crouch lower and jump higher (tap for a quick hop)",
                () => _charge, v => _charge = v));
            AddSetting(ModSetting.Toggle("climb", "Climb walls",
                "Push into a wall to climb it hand over hand",
                () => _climb, v => _climb = v));
            AddSetting(ModSetting.Toggle("dbljump", "Double-tap jump to fly",
                "Press jump twice quickly to start flying (WASD Fly); do it again to land. Shared with Walk Sim",
                () => DesktopControls.DoubleTapFly, v => DesktopControls.DoubleTapFly = v));
            AddSetting(ModSetting.Toggle("freelook", "Mouse look without right-click",
                "The mouse always turns your head (cursor hidden; open a menu or hold Alt to get it back)",
                () => DesktopControls.FreeLook, v => DesktopControls.FreeLook = v));
            AddSetting(ModSetting.Slider("reach", "Reach distance",
                "How far out a reached hand goes toward the screen centre", 0.3f, 1f,
                () => _reach, v => _reach = v, v => v.ToString("0.00") + " m"));
            AddSetting(ModSetting.Slider("look", "Look sensitivity",
                "Right stick / mouse look speed", 0.2f, 3f,
                () => _look, v => _look = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Toggle("natural", "Natural motion",
                "Resting hands drift and breathe, and the head sways a little, like a real player",
                () => _natural, v => _natural = v));
            AddSetting(ModSetting.Slider("sway", "Head sway",
                "How much the head drifts with Natural motion", 0f, 2f,
                () => _headSway, v => _headSway = v, v => v <= 0.01f ? "off" : v.ToString("0.0") + "°"));

            // Button map: every simulated control can go on any pad button.
            for (int i = 0; i < ControlNames.Length; i++)
            {
                int index = i;
                AddSetting(ModSetting.Dropdown("map" + i, ControlNames[i],
                    "Which Xbox button is the simulated " + ControlNames[i].ToLowerInvariant(),
                    PadNames,
                    () => _map[index], v => _map[index] = Mathf.Clamp(v, 0, PadNames.Length - 1)));
            }
            AddSetting(ModSetting.Button("resetmap", "Reset buttons",
                "Put every button back to the default layout", "Reset",
                () => { for (int i = 0; i < _map.Length; i++) _map[i] = DefaultMap[i]; ModKit.Notify("VR Simulation", "Buttons reset."); }));
        }

        /// <summary>One line per control for the on-screen controller's legend.</summary>
        internal string[] Legend()
        {
            return new[]
            {
                "<b>LS</b>  Paddle (arms push the ground)  ·  click to run",
                "<b>RS</b>  Look  ·  <b>" + Btn(CtlJump) + "</b>  Jump (hold = higher)",
                "<b>" + Btn(CtlReachL) + " / " + Btn(CtlReachR) + "</b>  Reach left / right hand to the centre",
                "<b>" + Btn(CtlGripL) + " / " + Btn(CtlGripR) + "</b>  Grip   <b>" + Btn(CtlTrigL) + " / " + Btn(CtlTrigR) + "</b>  Trigger",
                "<b>" + Btn(CtlPrimL) + "</b> X  <b>" + Btn(CtlSecL) + "</b> Y  <b>" + Btn(CtlPrimR) + "</b> A  <b>" + Btn(CtlSecR) + "</b> B  (VR buttons)",
                "<b>" + GamepadInput.Label("Back") + "</b>  Menu  ·  in menus: D-pad select, " + GamepadInput.Label(ConfirmId()) + " press, " + GamepadInput.Label(CancelId()) + " back",
            };
        }

        private static string ConfirmId() { return GamepadInput.Family == PadFamily.Nintendo && GamepadInput.NintendoConfirmRight ? "B" : "A"; }
        private static string CancelId() { return GamepadInput.Family == PadFamily.Nintendo && GamepadInput.NintendoConfirmRight ? "A" : "B"; }

        public override void OnEnable()
        {
            if (TurnOff<WalkSimMod>()) ModKit.Notify("VR Simulation", "Walk Sim turned off (they both move the hands).");
            DesktopControls.Acquire();
            _jumpState = 0;
            _phase = 0f;
        }

        public override void OnDisable()
        {
            Release();
            DesktopControls.HeadSway = 0f;
            DesktopControls.MoveBob = 0f;
            DesktopControls.Release();
            ClearButtons();
            Aiming = false;
            MouseBusy = false;
            _jumpState = 0;
            WalkSimMod.Gait = "";
            WalkSimMod.MoveAngle = float.NaN;
            WalkSimMod.JumpCharge = -1f;
        }

        /// <summary>Switches another mod off if it is on. True when it was.</summary>
        internal static bool TurnOff<T>() where T : Mod
        {
            foreach (Mod mod in ModRegistry.DiscoveredMods)
            {
                if (!(mod is T)) continue;
                if (!mod.Enabled && !mod.IsActive) return false;
                ModRegistry.SetEffect(mod, false);
                return true;
            }
            return false;
        }

        // -----------------------------------------------------------------
        // Input
        // -----------------------------------------------------------------

        public override void Update()
        {
            DesktopControls.HeadSway = _natural ? _headSway : 0f;
            DesktopControls.MoveBob = 0f;
            DesktopControls.Look(_look);
            DesktopControls.MoveInput move = DesktopControls.ReadMove();
            _stick = move.Plane;
            _sprint = move.Sprint;

            Keyboard kb = ModKit.Keys;
            Mouse mouse = Mouse.current;
            bool typing = DesktopControls.InputBlocked;
            bool padFree = GamepadInput.Pad != null && !DesktopControls.PadToMenu;

            _jumpHeld = (!typing && kb != null && kb.spaceKey.isPressed) || (padFree && PadHeld(_map[CtlJump]));

            // Double-tap jump: fly. Space and pad A are counted by DesktopControls;
            // a jump moved to another pad button is counted here.
            bool doubleTap = move.DoubleTap;
            bool otherJump = padFree && _map[CtlJump] != 5 && PadHeld(_map[CtlJump]);
            if (otherJump && !_jumpWasHeld)
            {
                float now = Time.unscaledTime;
                if (now - _ownTap < 0.3f) { doubleTap = true; _ownTap = -10f; }
                else _ownTap = now;
            }
            _jumpWasHeld = otherJump;
            if (doubleTap && DesktopControls.DoubleTapFly)
            {
                _jumpState = 0;
                DesktopControls.ToggleFly();
            }

            bool keyReachL = !typing && kb != null && kb.qKey.isPressed && !NonsenseMenuBehaviour.IsMenuOpen;
            bool keyReachR = !typing && kb != null && kb.eKey.isPressed && !NonsenseMenuBehaviour.IsMenuOpen;
            _l.Reaching = keyReachL || (padFree && PadHeld(_map[CtlReachL]));
            _r.Reaching = keyReachR || (padFree && PadHeld(_map[CtlReachR]));
            Aiming = Driving && (_l.Reaching || _r.Reaching);
            MouseBusy = keyReachL || keyReachR;

            // Simulated VR buttons.
            GripL = padFree ? PadValue(_map[CtlGripL]) : 0f;
            GripR = padFree ? PadValue(_map[CtlGripR]) : 0f;
            TriggerL = padFree ? PadValue(_map[CtlTrigL]) : 0f;
            TriggerR = padFree ? PadValue(_map[CtlTrigR]) : 0f;
            PrimaryL = padFree && PadHeld(_map[CtlPrimL]);
            SecondaryL = padFree && PadHeld(_map[CtlSecL]);
            PrimaryR = padFree && PadHeld(_map[CtlPrimR]);
            SecondaryR = padFree && PadHeld(_map[CtlSecR]);
            // Keyboard: while Q / E holds a hand out, left mouse is its trigger, right mouse its grip.
            if (MouseBusy && mouse != null)
            {
                float trig = mouse.leftButton.isPressed ? 1f : 0f;
                float grip = mouse.rightButton.isPressed ? 1f : 0f;
                if (keyReachL) { TriggerL = Mathf.Max(TriggerL, trig); GripL = Mathf.Max(GripL, grip); }
                if (keyReachR) { TriggerR = Mathf.Max(TriggerR, trig); GripR = Mathf.Max(GripR, grip); }
            }
            if (!Driving) ClearButtons();
        }

        private static void ClearButtons()
        {
            GripL = GripR = TriggerL = TriggerR = 0f;
            PrimaryL = PrimaryR = SecondaryL = SecondaryR = false;
        }

        internal static bool PadHeld(int button)
        {
            Gamepad pad = GamepadInput.Pad;
            if (pad == null) return false;
            switch (button)
            {
                case 1: return pad.leftTrigger.ReadValue() > 0.5f;
                case 2: return pad.rightTrigger.ReadValue() > 0.5f;
                case 3: return pad.leftShoulder.isPressed;
                case 4: return pad.rightShoulder.isPressed;
                case 5: return pad.buttonSouth.isPressed;
                case 6: return pad.buttonEast.isPressed;
                case 7: return pad.buttonWest.isPressed;
                case 8: return pad.buttonNorth.isPressed;
                case 9: return pad.leftStickButton.isPressed;
                case 10: return pad.rightStickButton.isPressed;
                case 11: return pad.dpad.up.isPressed;
                case 12: return pad.dpad.down.isPressed;
                case 13: return pad.dpad.left.isPressed;
                case 14: return pad.dpad.right.isPressed;
                case 15: return pad.startButton.isPressed;
                default: return false;
            }
        }

        /// <summary>Analog for the triggers (a half squeeze is a half grip), 0 / 1 for buttons.</summary>
        private static float PadValue(int button)
        {
            Gamepad pad = GamepadInput.Pad;
            if (pad == null) return 0f;
            if (button == 1) return Mathf.Clamp01(pad.leftTrigger.ReadValue());
            if (button == 2) return Mathf.Clamp01(pad.rightTrigger.ReadValue());
            return PadHeld(button) ? 1f : 0f;
        }

        // -----------------------------------------------------------------
        // Hands: written just before Gorilla Tag reads the controllers
        // -----------------------------------------------------------------

        /// <summary>Called from a prefix on GTPlayer.LateUpdate, so the game moves you this frame.</summary>
        internal void Drive(GTPlayer player)
        {
            if (!IsActive || player == null || player.headCollider == null || ControllersTracked())
            {
                if (_captured) Release();
                return;
            }
            VRRig rig = VRRig.LocalRig;
            if (rig == null && GorillaTagger.Instance != null) rig = GorillaTagger.Instance.offlineVRRig;
            if (rig == null) return;
            if (!_captured || _rig != rig)
            {
                Release();
                if (!Capture(player, rig)) return;
            }

            float s = Mathf.Max(0.05f, player.scale);
            float dt = Mathf.Clamp(Time.deltaTime, 0.0001f, 0.1f);
            float now = Time.time;
            if (Time.unscaledTime >= _nextMask)
            {
                _nextMask = Time.unscaledTime + 1f;
                _mask = player.locomotionEnabledLayers.value != 0 ? player.locomotionEnabledLayers.value : Physics.DefaultRaycastLayers;
            }

            Vector3 head = player.headCollider.transform.position;
            Vector3 forward, right;
            DesktopControls.FlatBasis(out forward, out right);

            // Ground and walls.
            RaycastHit hit;
            float groundDist = Physics.Raycast(head, Vector3.down, out hit, (_stand + 1.2f) * s, _mask, QueryTriggerInteraction.Ignore)
                ? hit.distance / s : 99f;
            bool touching = player.LeftHand.isColliding || player.RightHand.isColliding;
            bool onGround = groundDist <= _stand + 0.3f || touching;
            float vy = player.playerRigidBody != null ? player.playerRigidBody.linearVelocity.y / s : 0f;

            float m = Mathf.Clamp01(_stick.magnitude);
            bool moving = m > 0.12f;
            bool flying = DesktopControls.Flying;
            if (flying) _jumpState = 0;
            if (moving) _dir = _stick / Mathf.Max(0.0001f, _stick.magnitude);

            bool climbing = false;
            float wallDist = 0f;
            if (_climb && moving && !flying && _dir.y > 0.5f && _jumpState == 0)
            {
                Vector3 chest = head - Vector3.up * (0.15f * s);
                if (Physics.Raycast(chest, forward, out hit, 0.75f * s, _mask, QueryTriggerInteraction.Ignore) &&
                    Mathf.Abs(hit.normal.y) < 0.6f)
                {
                    climbing = true;
                    wallDist = hit.distance / s;
                }
            }

            // ---- Jump: crouch (hands press, body sinks), then both arms shove ----
            if (_jumpState == 0 && _jumpHeld && onGround && now >= _airPoseUntil && !flying)
            {
                _jumpState = 1;
                _jumpT = 0f;
                _jumpCharge = 0f;
                GamepadInput.Buzz(0.1f, 0.1f, 0.05f);
            }
            if (_jumpState == 1)
            {
                _jumpT += dt;
                _jumpCharge = _charge ? Mathf.Clamp01((_jumpT - 0.1f) / 0.6f) : 0f;
                _crouchY = -_stand * Mathf.Lerp(0.66f, 0.45f, _jumpCharge);
                bool release = _jumpT >= 0.09f && (!_charge || !_jumpHeld || _jumpT > 3f);
                if (!onGround) _jumpState = 0;
                else if (release) { _jumpState = 2; _jumpT = 0f; }
            }
            float pushTime = Mathf.Clamp(0.1f / _jumpPower, 0.05f, 0.2f);
            if (_jumpState == 2)
            {
                _jumpT += dt;
                if (_jumpT >= pushTime)
                {
                    // Hands leave the ground at full speed: the game turns that into the jump.
                    _jumpState = 0;
                    _airPoseUntil = now + 0.35f;
                    GamepadInput.Buzz(0.3f + 0.4f * _jumpCharge, 0.2f + 0.3f * _jumpCharge, 0.08f);
                }
            }

            // ---- Gait clock ----
            float boost = _sprint ? _runBoost : 1f;
            float rate = Mathf.Lerp(_rate * 0.6f, _rate, m) * boost;
            if (climbing) rate = Mathf.Min(rate, 1.8f);
            if ((moving || climbing) && _jumpState == 0) _phase = Mathf.Repeat(_phase + rate * dt, 1f);
            bool airborne = !onGround || now < _airPoseUntil || flying;

            Camera cam = player.mainCamera != null ? player.mainCamera : Camera.main;
            Transform view = cam != null ? cam.transform : player.headCollider.transform;

            for (int side = 0; side < 2; side++)
            {
                SimHand hand = side == 0 ? _l : _r;
                float sign = hand.Left ? -1f : 1f;
                float phase = Mathf.Repeat(_phase + (hand.Left ? 0f : 0.5f), 1f);

                Vector3 target;
                float follow = 30f;
                if (_jumpState == 1)
                {
                    target = Rest(sign);
                    target.y = _crouchY;
                    target.x += sign * 0.05f;
                    follow = 14f;
                }
                else if (_jumpState == 2)
                {
                    float p = Mathf.Clamp01(_jumpT / pushTime);
                    Vector3 from = Rest(sign);
                    from.y = _crouchY;
                    from.x += sign * 0.05f;
                    Vector3 to = from;
                    to.y = -(_stand + 0.28f + 0.14f * _jumpCharge);
                    // Shove back against where you want to go, to jump that way.
                    if (moving) { to.x -= _dir.x * 0.25f * m; to.z -= _dir.y * 0.25f * m; }
                    target = Vector3.Lerp(from, to, p);
                    follow = 0f;   // exact: the push speed is the jump
                }
                else if (airborne)
                {
                    target = Air(sign, vy);
                    follow = 10f;
                }
                else if (climbing)
                {
                    target = Climb(sign, phase, wallDist);
                }
                else if (moving)
                {
                    target = Stroke(sign, phase, m, boost);
                }
                else
                {
                    target = Settle(hand, sign);
                    follow = 12f;
                }

                if (!hand.HasLocal || follow <= 0f) hand.Local = target;
                else hand.Local = Vector3.Lerp(hand.Local, target, 1f - Mathf.Exp(-follow * dt));
                hand.HasLocal = true;

                Vector3 world = head + (right * hand.Local.x + Vector3.up * hand.Local.y + forward * hand.Local.z) * s;

                // Hand rotation: palm down, fingers along where you face (knuckles
                // lead while swinging round); flat on the wall when climbing.
                Vector3 normal = Vector3.up;
                Vector3 along = forward;
                if (climbing) { normal = -forward; along = Vector3.up; }
                else if (airborne) normal = Vector3.Slerp((Vector3.up * 0.3f - forward).normalized, Vector3.up, Mathf.Clamp01(-vy / 4f));
                Quaternion rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(along, normal).normalized, normal) *
                                 Quaternion.Euler(0f, sign * -12f, 0f);

                // Reach: the hand goes out to the screen centre.
                hand.ReachWeight = Mathf.MoveTowards(hand.ReachWeight, hand.Reaching ? 1f : 0f, dt * 6f);
                if (hand.ReachWeight > 0.001f)
                {
                    Vector3 reachPos = head + (view.forward * _reach + view.right * (sign * 0.07f) - view.up * 0.05f) * s;
                    Quaternion reachRot = Quaternion.LookRotation(view.forward, view.up) * Quaternion.Euler(10f, sign * -8f, 0f);
                    float w = hand.ReachWeight * hand.ReachWeight * (3f - 2f * hand.ReachWeight);
                    world = Vector3.Lerp(world, reachPos, w);
                    rot = Quaternion.Slerp(rot, reachRot, w);
                }
                hand.Rot = rot;

                if (hand.Controller != null)
                {
                    // The game adds its own hand offset to the controller: take it back
                    // out so the hand point lands exactly on the target.
                    Vector3 offset = Vector3.zero;
                    try { offset = player.GetHandOffset(hand.Left); } catch { }
                    hand.Controller.SetPositionAndRotation(world - rot * offset * s, rot);
                }
            }
            Driving = true;
            UpdateReadout(player, onGround, airborne, climbing, moving, vy, forward, right, s);
        }

        /// <summary>From a postfix on GTPlayer.LateUpdate: the hands you see go where the game put them.</summary>
        internal void AfterGame(GTPlayer player)
        {
            if (!_captured || player == null) return;
            float s = Mathf.Max(0.05f, player.scale);
            for (int side = 0; side < 2; side++)
            {
                SimHand hand = side == 0 ? _l : _r;
                if (hand.Visual == null) continue;
                Transform follower = null;
                try { follower = player.GetHandFollower(hand.Left); } catch { }
                Vector3 offset = Vector3.zero;
                try { offset = player.GetHandOffset(hand.Left); } catch { }
                Vector3 pos = follower != null ? follower.position - hand.Rot * offset * s
                    : (hand.Controller != null ? hand.Controller.position : hand.Visual.position);
                hand.Visual.SetPositionAndRotation(pos, hand.Rot);

                // A buzz when a hand meets a surface.
                bool colliding = hand.Left ? player.LeftHand.isColliding : player.RightHand.isColliding;
                if (colliding && !hand.WasColliding && hand.HasLocal)
                    GamepadInput.Buzz(hand.Left ? 0.14f : 0.04f, hand.Left ? 0.04f : 0.14f, 0.04f);
                hand.WasColliding = colliding;
            }
        }

        // ---- Poses in the body frame (x right, y up, z forward; metres at scale 1) ----

        private Vector3 Rest(float sign)
        {
            return new Vector3(sign * 0.2f, -_stand, 0.22f);
        }

        /// <summary>
        /// One paddle stroke. Contact: the hand is on the ground and slides from
        /// the front of the stroke to the back (against the way you want to go),
        /// which the game turns into the body moving forward. Recovery: the hand
        /// lifts, tucks in toward the body and swings back round to the front.
        /// </summary>
        private Vector3 Stroke(float sign, float phase, float m, float boost)
        {
            float length = _stroke * Mathf.Lerp(0.55f, 1f, m) * Mathf.Lerp(1f, 1.3f, Mathf.InverseLerp(1f, 2.2f, boost));
            float contact = boost > 1.01f ? 0.45f : 0.58f;   // running: both hands off at times, so you glide
            Vector3 c = Rest(sign);
            Vector3 d = new Vector3(_dir.x, 0f, _dir.y);
            Vector3 p;
            if (phase < contact)
            {
                float t = phase / contact;
                p = c + d * (length * (0.5f - t));
                p.y = -_stand - 0.02f;   // a touch into the ground so it really pushes
            }
            else
            {
                float q = (phase - contact) / (1f - contact);
                float e = q * q * (3f - 2f * q);
                float lift = Mathf.Sin(q * Mathf.PI);
                p = c + d * (length * (-0.5f + e));
                Vector3 shoulder = new Vector3(sign * 0.17f, 0f, 0.05f);
                Vector3 tuck = shoulder - p;
                tuck.y = 0f;
                p += tuck * (lift * 0.3f);
                p.y = -_stand + _lift * lift * Mathf.Lerp(1f, 1.3f, Mathf.InverseLerp(1f, 2.2f, boost));
            }
            // Never cross the arms (strafing).
            p.x = sign < 0f ? Mathf.Min(p.x, -0.06f) : Mathf.Max(p.x, 0.06f);
            return p;
        }

        /// <summary>Climbing: hand up the wall, pull it down (the body goes up), swing it back up off the wall.</summary>
        private Vector3 Climb(float sign, float phase, float wallDist)
        {
            const float contact = 0.55f;
            float top = 0.2f, bottom = -0.45f;
            if (phase < contact)
            {
                float t = phase / contact;
                return new Vector3(sign * 0.22f, Mathf.Lerp(top, bottom, t), wallDist + 0.04f);
            }
            float q = (phase - contact) / (1f - contact);
            float e = q * q * (3f - 2f * q);
            return new Vector3(sign * 0.25f, Mathf.Lerp(bottom, top, e), wallDist - 0.18f * Mathf.Sin(q * Mathf.PI));
        }

        /// <summary>In the air: up and forward going up, low and wide coming down to catch the landing.</summary>
        private Vector3 Air(float sign, float vy)
        {
            float rise = Mathf.Clamp(vy / 5f, -1f, 1f);
            float up = Mathf.Max(0f, rise), fall = Mathf.Max(0f, -rise);
            float sway = _natural ? Mathf.Sin(Time.time * 3f + (sign < 0f ? 0f : 1.6f)) * 0.03f : 0f;
            return new Vector3(sign * (0.22f + 0.1f * fall),
                -0.25f + 0.15f * up - (_stand - 0.15f) * fall + sway,
                0.32f + 0.06f * up - 0.08f * fall);
        }

        /// <summary>
        /// Stopping: the hands go back to rest under the shoulders, one at a
        /// time and lifted on the way so they don't drag you, then rest there
        /// drifting and breathing a little.
        /// </summary>
        private Vector3 Settle(SimHand hand, float sign)
        {
            Vector3 rest = Rest(sign);
            if (_natural)
            {
                float t = Time.time;
                float seed = _seed + (hand.Left ? 0f : 17.3f);
                rest.x += (Mathf.PerlinNoise(t * 0.3f, seed) - 0.5f) * 0.03f;
                rest.z += (Mathf.PerlinNoise(seed + 5f, t * 0.26f) - 0.5f) * 0.03f;
                rest.y += Mathf.Sin(t * 1.6f + seed) * 0.008f;
            }
            SimHand other = hand.Left ? _r : _l;
            float mine = Flat(hand.Local - Rest(sign));
            float theirs = Flat(other.Local - Rest(-sign));
            if (!hand.HasLocal || mine < 0.05f) return rest;
            // The hand further from home goes first; the other one waits on the ground.
            if (theirs > mine + 0.01f && theirs > 0.05f)
            {
                Vector3 hold = hand.Local;
                hold.y = -_stand;
                return hold;
            }
            rest.y += Mathf.Min(0.12f, mine * 0.6f);
            return rest;
        }

        private static float Flat(Vector3 v) { return new Vector2(v.x, v.z).magnitude; }

        // ---- The on-screen controller's readout (shares Walk Sim's fields) ----
        private void UpdateReadout(GTPlayer player, bool onGround, bool airborne, bool climbing, bool moving, float vy,
            Vector3 forward, Vector3 right, float s)
        {
            Vector3 v = player.playerRigidBody != null ? player.playerRigidBody.linearVelocity : Vector3.zero;
            Vector3 flat = new Vector3(v.x, 0f, v.z) / s;
            WalkSimMod.MoveAngle = flat.magnitude > 0.3f ? Mathf.Atan2(Vector3.Dot(flat, right), Vector3.Dot(flat, forward)) * Mathf.Rad2Deg : float.NaN;
            WalkSimMod.JumpCharge = _jumpState == 1 ? _jumpCharge : -1f;

            string g;
            if (_jumpState == 1) g = _charge && _jumpCharge > 0f ? "Charging jump " + Mathf.RoundToInt(_jumpCharge * 100f) + "%" : "Crouch";
            else if (_jumpState == 2) g = "Push off";
            else if (DesktopControls.Flying) g = "Flying";
            else if (climbing) g = "Climbing";
            else if (airborne) g = vy > 0.5f ? "Jump" : (flat.magnitude > 3f ? "Gliding" : "Falling");
            else if (_l.Reaching || _r.Reaching) g = "Reaching";
            else if (!moving) g = "Standing";
            else
            {
                float a = Mathf.Atan2(_dir.x, _dir.y) * Mathf.Rad2Deg;
                float abs = Mathf.Abs(a);
                string sideName = a > 0f ? "right" : "left";
                if (abs < 30f) g = _sprint ? "Running" : "Paddling";
                else if (abs > 150f) g = "Backpedal";
                else if (abs >= 60f && abs <= 120f) g = "Strafe " + sideName;
                else g = (abs < 90f ? "Paddle + strafe " : "Back + strafe ") + sideName;
            }
            WalkSimMod.Gait = g;
        }

        // -----------------------------------------------------------------
        // Capture / release
        // -----------------------------------------------------------------

        private static bool ControllersTracked()
        {
            try
            {
                UnityEngine.XR.InputDevice left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                UnityEngine.XR.InputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
                bool lt, rt;
                bool l = left.isValid && left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out lt) && lt;
                bool r = right.isValid && right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out rt) && rt;
                return l || r;
            }
            catch
            {
                return false;
            }
        }

        private bool Capture(GTPlayer player, VRRig rig)
        {
            if (rig.leftHand == null || rig.rightHand == null) return false;
            CaptureHand(_l, rig.leftHand, player);
            CaptureHand(_r, rig.rightHand, player);
            _rig = rig;
            _captured = true;
            WalkSimMod.DrivingHands = true;   // Hand Touch steps aside while we own the hands
            return true;
        }

        private static void CaptureHand(SimHand hand, VRMap map, GTPlayer player)
        {
            hand.Map = map;
            hand.SavedOverride = map.overrideTarget;
            if (hand.Visual == null)
            {
                var go = new GameObject("NonsenseVRSim_" + (hand.Left ? "LeftHand" : "RightHand"));
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                hand.Visual = go.transform;
            }
            if (map.rigTarget != null) hand.Visual.SetPositionAndRotation(map.rigTarget.position, map.rigTarget.rotation);
            map.overrideTarget = hand.Visual;
            try { hand.Controller = player.GetControllerTransform(hand.Left); }
            catch { hand.Controller = null; }
            if (hand.Controller != null)
            {
                hand.ControllerLocalPos = hand.Controller.localPosition;
                hand.ControllerLocalRot = hand.Controller.localRotation;
            }
            hand.HasLocal = false;
            hand.ReachWeight = 0f;
        }

        private void Release()
        {
            Driving = false;
            Aiming = false;
            if (!_captured) return;
            ReleaseHand(_l);
            ReleaseHand(_r);
            _captured = false;
            _rig = null;
            WalkSimMod.DrivingHands = false;
        }

        private static void ReleaseHand(SimHand hand)
        {
            if (hand.Map != null && hand.Map.overrideTarget == hand.Visual) hand.Map.overrideTarget = hand.SavedOverride;
            if (hand.Controller != null) hand.Controller.SetLocalPositionAndRotation(hand.ControllerLocalPos, hand.ControllerLocalRot);
            hand.Map = null;
            hand.SavedOverride = null;
            hand.Controller = null;
            hand.HasLocal = false;
        }
    }
}

namespace NonsenseMenu.Patches
{
    using NonsenseMenu.Mods.Movement;
    using GorillaLocomotion;

    /// <summary>VR Simulation writes the hands right before Gorilla Tag moves the player from them.</summary>
    [HarmonyPatch(typeof(GTPlayer), "LateUpdate")]
    internal static class VRSimDrivePatch
    {
        [HarmonyPrefix]
        private static void Prefix(GTPlayer __instance)
        {
            VRSimMod sim = VRSimMod.Instance;
            if (sim == null || (!sim.IsActive && !VRSimMod.Driving)) return;
            try { sim.Drive(__instance); }
            catch (System.Exception e) { Plugin.Log?.LogWarning("[VR Simulation] " + e.Message); }
        }

        [HarmonyPostfix]
        private static void Postfix(GTPlayer __instance)
        {
            VRSimMod sim = VRSimMod.Instance;
            if (sim == null || !VRSimMod.Driving) return;
            try { sim.AfterGame(__instance); }
            catch { }
        }
    }

    /// <summary>The simulated VR buttons, written before the game turns them into presses.</summary>
    [HarmonyPatch(typeof(ControllerInputPoller), "_UpdatePressFlags")]
    internal static class VRSimButtonPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        private static void Prefix(ControllerInputPoller __instance)
        {
            if (__instance == null || !VRSimMod.Driving) return;
            Merge(ref __instance.leftControllerGripFloat, VRSimMod.GripL);
            Merge(ref __instance.rightControllerGripFloat, VRSimMod.GripR);
            Merge(ref __instance.leftControllerIndexFloat, VRSimMod.TriggerL);
            Merge(ref __instance.rightControllerIndexFloat, VRSimMod.TriggerR);
            if (VRSimMod.GripL >= 0.75f) { __instance.leftGrab = true; __instance.leftGrabRelease = false; }
            if (VRSimMod.GripR >= 0.75f) { __instance.rightGrab = true; __instance.rightGrabRelease = false; }
            if (VRSimMod.TriggerL >= 0.75f) __instance.leftControllerTriggerButton = true;
            if (VRSimMod.TriggerR >= 0.75f) __instance.rightControllerTriggerButton = true;
            if (VRSimMod.PrimaryL) __instance.leftControllerPrimaryButton = true;
            if (VRSimMod.SecondaryL) __instance.leftControllerSecondaryButton = true;
            if (VRSimMod.PrimaryR) __instance.rightControllerPrimaryButton = true;
            if (VRSimMod.SecondaryR) __instance.rightControllerSecondaryButton = true;
        }

        private static void Merge(ref float field, float value)
        {
            if (value > field) field = value;
        }
    }
}
