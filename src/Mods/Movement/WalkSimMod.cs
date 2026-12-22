using NonsenseMenu.Mods.Core;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.XR;

namespace NonsenseMenu.Mods.Movement
{
    /// <summary>
    /// Walk Simulator: play Gorilla Tag on desktop like a VR player.
    ///
    /// Controls: WASD walk, Shift run, Space jump, hold right mouse (or arrow
    /// keys) to look. Walk into a wall taller than you to climb it.
    ///
    /// Body: a spring holds your head at "Stand height" above the ground, so
    /// the gorilla stands up on its arms instead of lying on the floor.
    ///
    /// Hands: each hand is planted flat on the surface under your shoulder and
    /// stays put while your body moves past it, then steps forward in an arc
    /// (like feet), one hand at a time. On a wall the hands climb hand over
    /// hand. The hands you and other players see are driven through VRRig's
    /// <c>VRMap.overrideTarget</c>; the game's physics hands follow the same
    /// path but hover ~10 cm off the surface, because in Gorilla Tag a hand
    /// touching a surface pins your velocity to zero (and tagging still works).
    ///
    /// Climbing: moving forward into a steep surface lifts you up it; when your
    /// head clears the top you are pushed up and over. Small ledges are
    /// stepped up automatically.
    ///
    /// Natural motion (on by default): standing still, the hands lift off the
    /// ground into a relaxed hold in front of you and drift and "breathe" like
    /// a real player's, with the odd small fidget; every step varies a little
    /// in timing and placement; and the head sways gently instead of being
    /// frozen. Controller Play adds an Xbox controller on top of the keys.
    ///
    /// Arm strokes: the hands plant toward where you are going and the body
    /// rolls past them, then each hand swings back round in a loop (up and in
    /// toward the body), like a VR player paddling the ground. Backpedalling
    /// pushes from under you out in front; strafing shuffles sideways without
    /// the arms crossing. The body leans into strafes and turns (circle
    /// strafing) and forward when running; backwards and sideways are a bit
    /// slower, like a person's.
    ///
    /// Jumps: you crouch and both hands slam down, then push off (hold Space /
    /// A to charge a higher jump), the arms swing up in the air and reach
    /// down to brace, and a hard landing slams both hands and sinks the body.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Movement")]
    public sealed class WalkSimMod : Mod
    {
        // ---- Settings ----------------------------------------------------
        private float _walkSpeed = 3.5f;
        private float _runMultiplier = 1.8f;
        private float _jumpSpeed = 5.5f;
        private float _airControl = 0.35f;
        private float _lookSensitivity = 1f;
        private float _standHeight = 0.8f;
        private bool _climb = true;
        private float _climbSpeed = 2.4f;
        private bool _animateHands = true;
        private float _stepSize = 1f;
        private float _stepHeight = 1f;
        private float _palmAngle = 0f;
        private float _handTwist = 0f;
        private bool _tapSounds = true;
        private bool _natural = true;
        private float _headSway = 0.8f;
        private float _idleAfter = 1.4f;
        private float _stillTime;
        private readonly System.Random _rng = new System.Random();
        private bool _chargeJumps = true;
        private bool _dirSpeeds = true;
        private bool _lean = true;

        // Gait / jump state
        private bool _jumpHeld;
        private float _windupStart = -1f;   // >= 0 while crouched for a jump
        private float _dip;                 // body sinks this far below Stand height (crouch, landings)
        private float _pushOffUntil;        // hands stay planted for a moment after take-off
        private bool _slam;                 // both hands slam down this frame
        private float _airTime;
        private float _fallSpeed;
        private float _vy;
        private Vector3 _moveDir = Vector3.forward;
        private Vector3 _lastForward;
        private float _yawRate;
        private Vector3 _lastHorizontal;
        private Vector3 _accel;
        private float _roll, _leanPitch;

        /// <summary>What the body is doing, for the on-screen controller ("Strafe left", "Jump"...).</summary>
        internal static string Gait = "";
        /// <summary>Move direction relative to the view in degrees (0 ahead, 90 right); NaN when still.</summary>
        internal static float MoveAngle = float.NaN;
        /// <summary>0..1 while charging a jump, otherwise -1.</summary>
        internal static float JumpCharge = -1f;

        // ---- Input / state -----------------------------------------------
        private Vector2 _input;
        private bool _sprint;
        private bool _jumpQueued;
        private float _noSpringUntil;
        private float _mantleUntil;
        private int _groundMask;
        private float _nextMask;

        private enum Mode { Ground, Climb, Air }
        private Mode _mode = Mode.Air;
        private Mode _prevMode = Mode.Air;
        private Vector3 _wallNormal = Vector3.back;

        private sealed class Hand
        {
            public bool Left;
            public VRMap Map;
            public Transform SavedOverride;
            public Transform Target;
            public Transform Controller;
            public Vector3 ControllerLocalPos;
            public Quaternion ControllerLocalRot;

            // Gait
            public bool Planted;
            public bool Stepping;
            public Vector3 Pos;          // current hand point on / near the surface
            public Vector3 Normal = Vector3.up;
            public Vector3 FromPos, ToPos;
            public Vector3 FromNormal, ToNormal;
            public float StepT, StepDuration;

            // Natural motion: per-step variation and idle fidgets
            public float Jitter = 1f;
            public float Lateral;
            public float NextFidget;
            public float FidgetT = -1f;
            public Vector3 FidgetDir;
        }

        private readonly Hand _leftHand = new Hand { Left = true };
        private readonly Hand _rightHand = new Hand { Left = false };
        private VRRig _capturedRig;
        private bool _captured;

        /// <summary>True while Walk Sim moves the hands (Hand Touch then hands its pose to Walk Sim).</summary>
        internal static bool DrivingHands;

        public WalkSimMod()
        {
            Name = "Walk Sim";
            isToggle = true;

            AddSetting(ModSetting.Slider("speed", "Walk speed",
                "How fast you walk (Shift runs)", 1f, 8f,
                () => _walkSpeed, v => _walkSpeed = v, v => v.ToString("0.0") + " m/s"));
            AddSetting(ModSetting.Slider("run", "Run multiplier",
                "Speed while holding Shift", 1f, 3f,
                () => _runMultiplier, v => _runMultiplier = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Slider("jump", "Jump strength",
                "Upward speed when you press Space", 0f, 12f,
                () => _jumpSpeed, v => _jumpSpeed = v, v => v.ToString("0.0") + " m/s"));
            AddSetting(ModSetting.Slider("air", "Air control",
                "How much you can steer while airborne", 0f, 1f,
                () => _airControl, v => _airControl = v, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Slider("look", "Look sensitivity",
                "Mouse (hold right button) and arrow-key look speed", 0.2f, 3f,
                () => _lookSensitivity, v => _lookSensitivity = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Slider("stand", "Stand height",
                "How high your body is held above the ground", 0.3f, 1.4f,
                () => _standHeight, v => _standHeight = v, v => v.ToString("0.00") + " m"));
            AddSetting(ModSetting.Toggle("climb", "Climb walls",
                "Walk into a wall taller than you to climb up and over it",
                () => _climb, v => _climb = v));
            AddSetting(ModSetting.Slider("climbSpeed", "Climb speed",
                "How fast you go up walls", 0.5f, 6f,
                () => _climbSpeed, v => _climbSpeed = v, v => v.ToString("0.0") + " m/s"));
            AddSetting(ModSetting.Toggle("hands", "Animate arms",
                "Plant and step the hands while no VR controllers are tracked",
                () => _animateHands, v =>
                {
                    _animateHands = v;
                    if (!v) ReleaseHands();
                }));
            AddSetting(ModSetting.Toggle("taps", "Hand tap sounds",
                "A tap sound each time a hand lands, like in VR (only you hear it)",
                () => _tapSounds, v => _tapSounds = v));
            AddSetting(ModSetting.Toggle("natural", "Natural motion",
                "Hands rest and sway when you stand still, steps vary a little, and the head moves gently, like a real player",
                () => _natural, v => _natural = v));
            AddSetting(ModSetting.Slider("sway", "Head sway",
                "How much the head drifts with Natural motion (others see your head move)", 0f, 2f,
                () => _headSway, v => _headSway = v, v => v <= 0.01f ? "off" : v.ToString("0.0") + "°"));
            AddSetting(ModSetting.Toggle("charge", "Charge jumps",
                "Hold Space / A to crouch lower and jump higher (tap for a normal jump)",
                () => _chargeJumps, v => _chargeJumps = v));
            AddSetting(ModSetting.Toggle("dbljump", "Double-tap jump to fly",
                "Press jump twice quickly to start flying (WASD Fly); do it again to land. Shared with VR Simulation",
                () => DesktopControls.DoubleTapFly, v => DesktopControls.DoubleTapFly = v));
            AddSetting(ModSetting.Toggle("freelook", "Mouse look without right-click",
                "The mouse always turns your head (cursor hidden; open a menu or hold Alt to get it back)",
                () => DesktopControls.FreeLook, v => DesktopControls.FreeLook = v));
            AddSetting(ModSetting.Toggle("dirspeed", "Human speeds",
                "Backwards and sideways are a little slower than forwards, like a person",
                () => _dirSpeeds, v => _dirSpeeds = v));
            AddSetting(ModSetting.Toggle("lean", "Body lean",
                "Lean into strafes and turns, forward when running, back when backpedalling",
                () => _lean, v => _lean = v));
            AddSetting(ModSetting.Slider("idle", "Rest hands after",
                "Seconds standing still before the hands lift into a relaxed hold", 0.5f, 5f,
                () => _idleAfter, v => _idleAfter = v, v => v.ToString("0.0") + " s"));
            AddSetting(ModSetting.Slider("stride", "Step size",
                "How far each hand reaches per step", 0.5f, 2f,
                () => _stepSize, v => _stepSize = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Slider("lift", "Step height",
                "How high hands lift between steps", 0.2f, 2.5f,
                () => _stepHeight, v => _stepHeight = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Slider("palm", "Palm angle",
                "Fine-tune if hands look tilted: tips fingers up (+) or down (-)", -90f, 90f,
                () => _palmAngle, v => _palmAngle = v, v => v.ToString("0") + "°"));
            AddSetting(ModSetting.Slider("twist", "Hand twist",
                "Fine-tune if hands look rolled: turns thumbs out (+) or in (-)", -90f, 90f,
                () => _handTwist, v => _handTwist = v, v => v.ToString("0") + "°"));
        }

        public override void OnEnable()
        {
            if (VRSimMod.TurnOff<VRSimMod>()) ModKit.Notify("Walk Sim", "VR Simulation turned off (they both move the hands).");
            DesktopControls.Acquire();
            _mode = Mode.Air;
        }

        public override void OnDisable()
        {
            ReleaseHands();
            DesktopControls.HeadSway = 0f;
            DesktopControls.MoveBob = 0f;
            DesktopControls.LeanRoll = 0f;
            DesktopControls.LeanPitch = 0f;
            DesktopControls.Release();
            _input = Vector2.zero;
            _jumpQueued = false;
            _jumpHeld = false;
            _windupStart = -1f;
            _dip = 0f;
            _roll = _leanPitch = 0f;
            Gait = "";
            MoveAngle = float.NaN;
            JumpCharge = -1f;
        }

        public override void Update()
        {
            DesktopControls.HeadSway = _natural ? _headSway : 0f;
            DesktopControls.Look(_lookSensitivity);
            DesktopControls.MoveInput input = DesktopControls.ReadMove();
            _input = input.Plane;
            _sprint = input.Sprint;
            if (input.JumpPressed) _jumpQueued = true;
            _jumpHeld = input.JumpHeld;
            if (input.DoubleTap && DesktopControls.DoubleTapFly)
            {
                _jumpQueued = false;
                CancelWindup();
                DesktopControls.ToggleFly();
            }
        }

        // -----------------------------------------------------------------
        // Body
        // -----------------------------------------------------------------

        public override void LateUpdate()
        {
            GTPlayer player = GTPlayer.Instance;
            if (player == null || player.playerRigidBody == null) return;
            Rigidbody body = player.playerRigidBody;
            float s = Mathf.Max(0.05f, player.scale);
            float dt = Mathf.Clamp(Time.deltaTime, 0.0001f, 0.1f);
            float now = Time.time;

            if (Time.unscaledTime >= _nextMask)
            {
                _nextMask = Time.unscaledTime + 1f;
                _groundMask = player.locomotionEnabledLayers.value != 0 ? player.locomotionEnabledLayers.value : Physics.DefaultRaycastLayers;
            }

            Transform headT = player.headCollider != null ? player.headCollider.transform : player.transform;
            Vector3 head = headT.position;

            Vector3 forward, right;
            DesktopControls.FlatBasis(out forward, out right);

            if (DesktopControls.Flying)
            {
                // WASD Fly owns the body: the arms just hang in their air pose.
                CancelWindup();
                _jumpQueued = false;
                _mode = Mode.Air;
                _prevMode = Mode.Air;
                _airTime = 0f;
                _fallSpeed = 0f;
                _stillTime = 0f;
                _dip = 0f;
                Vector3 fv = body.linearVelocity;
                _vy = fv.y;
                Vector3 flatFly = new Vector3(fv.x, 0f, fv.z);
                UpdateLean(forward, right, flatFly, s, dt);
                if (_animateHands && !ControllersTracked()) AnimateHands(player, head, forward, right, flatFly, s, dt);
                else if (_captured) ReleaseHands();
                _slam = false;
                Gait = "Flying";
                MoveAngle = flatFly.magnitude > 0.3f * s ? Mathf.Atan2(Vector3.Dot(flatFly, right), Vector3.Dot(flatFly, forward)) * Mathf.Rad2Deg : float.NaN;
                JumpCharge = -1f;
                return;
            }

            float stand = _standHeight * s;
            RaycastHit groundHit;
            bool groundFound = Physics.Raycast(head, Vector3.down, out groundHit, stand + 0.6f * s, _groundMask, QueryTriggerInteraction.Ignore);
            bool grounded = groundFound && head.y - groundHit.point.y <= stand + 0.35f * s;

            Vector3 v = body.linearVelocity;
            Vector3 horizontal = new Vector3(v.x, 0f, v.z);
            float speed = _walkSpeed * (_sprint ? _runMultiplier : 1f) * s;
            if (_dirSpeeds && _input.sqrMagnitude > 0.0001f)
            {
                // Like a person: full speed ahead, a bit slower sideways, slowest backwards.
                Vector2 n = _input.normalized;
                speed *= n.y >= 0f ? Mathf.Lerp(0.85f, 1f, n.y) : Mathf.Lerp(0.85f, 0.7f, -n.y);
            }
            if (_windupStart >= 0f) speed *= 0.45f;   // crouched for a jump
            Vector3 wish = forward * _input.y + right * _input.x;

            // ---- Climbing ----------------------------------------------------
            bool climbing = false;
            if (_climb && _input.y > 0.2f)
            {
                RaycastHit wall;
                Vector3 chest = head - Vector3.up * (0.2f * s);
                if (Physics.Raycast(chest, forward, out wall, 0.6f * s, _groundMask, QueryTriggerInteraction.Ignore) &&
                    Mathf.Abs(wall.normal.y) < 0.6f)
                {
                    bool overTop = !Physics.Raycast(head + Vector3.up * (0.3f * s), forward, 0.8f * s, _groundMask, QueryTriggerInteraction.Ignore);
                    if (overTop)
                    {
                        // Head clears the top: push up and over the edge.
                        _mantleUntil = now + 0.35f;
                    }
                    else
                    {
                        climbing = true;
                        _wallNormal = wall.normal;
                    }
                }
            }

            if (climbing || now < _mantleUntil) CancelWindup();

            if (now < _mantleUntil)
            {
                v.y = Mathf.Max(v.y, _climbSpeed * 1.2f * s);
                horizontal = forward * (2f * s);
                _mode = Mode.Climb;
            }
            else if (climbing)
            {
                v.y = _climbSpeed * s * Mathf.Clamp01(_input.y + 0.2f);
                // Hug the wall, and slide sideways along it with A/D.
                Vector3 along = Vector3.ProjectOnPlane(right * _input.x, _wallNormal);
                horizontal = -_wallNormal * (0.6f * s) + along * (speed * 0.5f);
                horizontal.y = 0f;
                _mode = Mode.Climb;
            }
            else
            {
                // ---- Walking ----------------------------------------------
                float control = grounded ? 1f : _airControl;
                float accel = (grounded ? 24f : 8f) * s;
                if (wish.sqrMagnitude > 0.0001f || grounded)
                {
                    horizontal = Vector3.MoveTowards(horizontal, wish * speed, accel * control * dt);
                }

                // Auto step-up for knee-high ledges.
                if (grounded && wish.sqrMagnitude > 0.01f)
                {
                    Vector3 knee = head - Vector3.up * (stand * 0.8f);
                    if (Physics.Raycast(knee, wish.normalized, 0.45f * s, _groundMask, QueryTriggerInteraction.Ignore) &&
                        !Physics.Raycast(head - Vector3.up * (0.15f * s), wish.normalized, 0.6f * s, _groundMask, QueryTriggerInteraction.Ignore))
                    {
                        v.y = Mathf.Max(v.y, 3f * s);
                        _noSpringUntil = now + 0.2f;
                    }
                }

                if (_jumpQueued && grounded && _jumpSpeed > 0f && _windupStart < 0f)
                {
                    // Crouch: both hands slam down and the body sinks before the push.
                    _windupStart = now;
                    _slam = true;
                    GamepadInput.Buzz(0.12f, 0.12f, 0.05f);
                }
                float dipTarget = 0f;
                if (_windupStart >= 0f)
                {
                    if (!grounded)
                    {
                        CancelWindup();   // walked off a ledge mid-crouch
                    }
                    else
                    {
                        float held = now - _windupStart;
                        float charge = _chargeJumps ? Mathf.Clamp01((held - 0.12f) / 0.6f) : 0f;
                        JumpCharge = _chargeJumps && held > 0.12f ? charge : -1f;
                        dipTarget = (0.06f + 0.12f * charge) * s;
                        bool release = held >= 0.08f && (!_chargeJumps || !_jumpHeld || held > 3f);
                        if (release)
                        {
                            // Push off: up, plus a shove the way you are moving.
                            v.y = _jumpSpeed * s * (1f + 0.45f * charge);
                            if (wish.sqrMagnitude > 0.01f)
                            {
                                horizontal += wish * (speed / 0.45f) * (0.12f + 0.25f * charge);
                            }
                            _noSpringUntil = now + 0.4f;
                            _pushOffUntil = now + 0.14f;
                            _windupStart = -1f;
                            JumpCharge = -1f;
                            _dip = 0f;
                            dipTarget = 0f;
                            grounded = false;
                            GamepadInput.Buzz(0.3f + 0.4f * charge, 0.2f + 0.3f * charge, 0.08f);
                        }
                    }
                }
                _dip = Mathf.Lerp(_dip, dipTarget, 1f - Mathf.Exp((dipTarget > _dip ? -12f : -5f) * dt));

                // Stand-height spring: keep the head at Stand height over the ground
                // (lower while crouching or soaking up a landing).
                if (grounded && now >= _noSpringUntil)
                {
                    float error = (groundHit.point.y + stand - _dip) - head.y;
                    float targetVy = Mathf.Clamp(error * 12f, -3f * s, 4f * s);
                    v.y = Mathf.Lerp(v.y, targetVy, 1f - Mathf.Exp(-14f * dt));
                }

                _mode = grounded ? Mode.Ground : Mode.Air;
            }
            _jumpQueued = false;

            // Landing: a hard one slams both hands down and sinks the body.
            if (_mode == Mode.Air)
            {
                _airTime += dt;
                _fallSpeed = Mathf.Min(_fallSpeed, v.y / s);
            }
            else
            {
                if (_prevMode == Mode.Air && _airTime > 0.22f && _mode == Mode.Ground)
                {
                    float impact = Mathf.Clamp01(-_fallSpeed / 9f);
                    _dip = Mathf.Max(_dip, Mathf.Lerp(0.03f, 0.16f, impact) * s);
                    _slam = true;
                    GamepadInput.Buzz(0.2f + 0.6f * impact, 0.15f + 0.5f * impact, 0.07f + 0.08f * impact);
                }
                _airTime = 0f;
                _fallSpeed = 0f;
            }
            _prevMode = _mode;
            _vy = v.y;

            body.linearVelocity = new Vector3(horizontal.x, v.y, horizontal.z);

            // Which way the body is travelling (the hands plant that way).
            Vector3 flatVel = new Vector3(horizontal.x, 0f, horizontal.z);
            Vector3 dirTarget = flatVel.magnitude > 0.3f * s ? flatVel.normalized
                : (wish.sqrMagnitude > 0.01f ? wish.normalized : forward);
            Vector3 blended = Vector3.Lerp(_moveDir, dirTarget, 1f - Mathf.Exp(-10f * dt));
            _moveDir = blended.sqrMagnitude > 0.0001f ? blended.normalized : forward;

            UpdateLean(forward, right, flatVel, s, dt);

            // Standing still (for the idle hands) and a little extra head motion while moving.
            float flatSpeed = new Vector2(horizontal.x, horizontal.z).magnitude;
            bool still = _mode == Mode.Ground && flatSpeed < 0.15f * s && _input.sqrMagnitude < 0.0025f;
            _stillTime = still ? _stillTime + dt : 0f;
            DesktopControls.MoveBob = _natural ? Mathf.Clamp01(flatSpeed / (4f * s)) * 0.6f : 0f;

            if (_animateHands && !ControllersTracked())
            {
                AnimateHands(player, head, forward, right, horizontal, s, dt);
            }
            else if (_captured)
            {
                ReleaseHands();
            }
            _slam = false;
            UpdateGait(forward, right, flatVel, s);
        }

        private void CancelWindup()
        {
            _windupStart = -1f;
            JumpCharge = -1f;
        }

        /// <summary>
        /// Lean into the way the body is being pushed: sideways acceleration
        /// (strafing, and turning while moving, as in a circle strafe) rolls the
        /// head, running tips it forward, backpedalling and crouching tip it.
        /// </summary>
        private void UpdateLean(Vector3 forward, Vector3 right, Vector3 flatVel, float s, float dt)
        {
            if (_lastForward.sqrMagnitude > 0.5f)
            {
                float rate = Vector3.SignedAngle(_lastForward, forward, Vector3.up) / dt;
                _yawRate = Mathf.Lerp(_yawRate, rate, 1f - Mathf.Exp(-8f * dt));
            }
            _lastForward = forward;
            _accel = Vector3.Lerp(_accel, (flatVel - _lastHorizontal) / dt, 1f - Mathf.Exp(-6f * dt));
            _lastHorizontal = flatVel;

            float rollTarget = 0f, pitchTarget = 0f;
            if (_lean && _natural && _mode == Mode.Ground)
            {
                float side = Vector3.Dot(flatVel, right) / s;
                float fwd = Vector3.Dot(flatVel, forward) / s;
                float aSide = Vector3.Dot(_accel, right) / s;
                float aFwd = Vector3.Dot(_accel, forward) / s;
                rollTarget = Mathf.Clamp(-(side * 0.5f + aSide * 0.45f), -7f, 7f);
                pitchTarget = Mathf.Clamp(fwd * 0.55f + aFwd * 0.2f, -4f, 5f);
            }
            pitchTarget += _dip / s * 18f;   // crouching / landing looks down a touch
            _roll = Mathf.Lerp(_roll, rollTarget, 1f - Mathf.Exp(-5f * dt));
            _leanPitch = Mathf.Lerp(_leanPitch, pitchTarget, 1f - Mathf.Exp(-6f * dt));
            DesktopControls.LeanRoll = _roll;
            DesktopControls.LeanPitch = _leanPitch;
        }

        /// <summary>Names the current movement for the on-screen controller.</summary>
        private void UpdateGait(Vector3 forward, Vector3 right, Vector3 flatVel, float s)
        {
            JumpCharge = _windupStart >= 0f ? Mathf.Max(0f, JumpCharge) : -1f;
            float sp = flatVel.magnitude / s;
            MoveAngle = sp > 0.3f ? Mathf.Atan2(Vector3.Dot(flatVel, right), Vector3.Dot(flatVel, forward)) * Mathf.Rad2Deg : float.NaN;

            if (_windupStart >= 0f) { Gait = _chargeJumps && JumpCharge > 0f ? "Charging jump " + Mathf.RoundToInt(JumpCharge * 100f) + "%" : "Crouch"; return; }
            if (_mode == Mode.Climb) { Gait = "Climbing"; return; }
            if (_mode == Mode.Air) { Gait = _vy > 0.5f * s ? "Jump" : "Falling"; return; }
            if (sp <= 0.3f)
            {
                Gait = Mathf.Abs(_yawRate) > 40f ? "Turning" : (_natural && _stillTime > _idleAfter ? "Resting" : "Standing");
                return;
            }
            float a = MoveAngle;
            float absA = Mathf.Abs(a);
            string side = a > 0f ? "right" : "left";
            if (absA < 30f) Gait = _sprint ? "Run" : "Walk";
            else if (absA > 150f) Gait = "Backpedal";
            else if (absA >= 60f && absA <= 120f) Gait = Mathf.Abs(_yawRate) > 35f ? "Circle strafe " + side : "Strafe " + side;
            else if (absA < 60f) Gait = (_sprint ? "Run" : "Walk") + " + strafe " + side;
            else Gait = "Back + strafe " + side;
        }

        /// <summary>True when real VR hand controllers are tracked (they own the hands then).</summary>
        private static bool ControllersTracked()
        {
            try
            {
                InputDevice left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                InputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
                bool leftTracked, rightTracked;
                bool l = left.isValid && left.TryGetFeatureValue(CommonUsages.isTracked, out leftTracked) && leftTracked;
                bool r = right.isValid && right.TryGetFeatureValue(CommonUsages.isTracked, out rightTracked) && rightTracked;
                return l || r;
            }
            catch
            {
                return false;
            }
        }

        // -----------------------------------------------------------------
        // Hands: planted steps on the ground or the wall
        // -----------------------------------------------------------------

        private void AnimateHands(GTPlayer player, Vector3 head, Vector3 forward, Vector3 right, Vector3 velocity, float s, float dt)
        {
            VRRig rig = VRRig.LocalRig;
            if (rig == null && GorillaTagger.Instance != null) rig = GorillaTagger.Instance.offlineVRRig;
            if (rig == null) return;
            if (!_captured || _capturedRig != rig)
            {
                ReleaseHands();
                if (!CaptureHands(player, rig)) return;
            }

            float speed = velocity.magnitude;
            for (int side = 0; side < 2; side++)
            {
                Hand hand = side == 0 ? _leftHand : _rightHand;
                Hand other = side == 0 ? _rightHand : _leftHand;
                float sign = hand.Left ? -1f : 1f;
                Vector3 shoulder = head + right * (sign * 0.2f * s) - Vector3.up * (0.15f * s);

                if (_natural && _stillTime > _idleAfter)
                {
                    Idle(hand, shoulder, forward, right, sign, s, dt);
                    continue;
                }

                // Just pushed off: the planted hands stay put a moment so the arms
                // straighten under you as the body rises, like a real push.
                if (Time.time < _pushOffUntil && hand.Planted)
                {
                    Apply(hand, forward, s);
                    continue;
                }

                Vector3 idealPos, idealNormal;
                bool hasSurface = FindIdeal(hand, shoulder, forward, right, velocity, s, out idealPos, out idealNormal);
                idealPos += right * (hand.Lateral * s);
                if (_mode != Mode.Climb)
                {
                    // Crouched for a jump: hands a little wider. Never cross the arms.
                    if (_windupStart >= 0f) idealPos += right * (sign * 0.07f * s);
                    float lateral = Vector3.Dot(idealPos - head, right);
                    float clamped = hand.Left ? Mathf.Min(lateral, -0.07f * s) : Mathf.Max(lateral, 0.07f * s);
                    idealPos += right * (clamped - lateral);
                }

                if (!hasSurface || _mode == Mode.Air)
                {
                    AirPose(hand, shoulder, forward, right, velocity, sign, s, dt);
                    continue;
                }

                if (_slam)
                {
                    // Jump crouch or hard landing: both hands hit the ground together.
                    BeginStep(hand, idealPos, idealNormal, 0.08f);
                }
                else if (!hand.Planted && !hand.Stepping)
                {
                    // Landing / first frame: step straight onto the surface.
                    BeginStep(hand, idealPos, idealNormal, 0.16f);
                }

                if (hand.Stepping)
                {
                    hand.StepT += dt / Mathf.Max(0.05f, hand.StepDuration);
                    float t = Mathf.Clamp01(hand.StepT);
                    float ease = t * t * (3f - 2f * t);
                    // Keep chasing the ideal spot while the step is in flight.
                    hand.ToPos = Vector3.Lerp(hand.ToPos, idealPos, 1f - Mathf.Exp(-6f * dt));
                    hand.ToNormal = Vector3.Slerp(hand.ToNormal, idealNormal, 1f - Mathf.Exp(-6f * dt));
                    Vector3 arcNormal = Vector3.Slerp(hand.FromNormal, hand.ToNormal, ease);
                    float lift = Mathf.Sin(t * Mathf.PI);
                    float spd01 = Mathf.Clamp01(speed / (5f * s));
                    float arc = lift * (0.12f + (_natural ? 0.1f * spd01 : 0f)) * _stepHeight * s;
                    Vector3 line = Vector3.Lerp(hand.FromPos, hand.ToPos, ease);
                    hand.Pos = line + arcNormal * arc;
                    hand.Normal = arcNormal;
                    if (_natural && _mode == Mode.Ground && hand.StepDuration > 0.1f)
                    {
                        // Recovery swing: the hand comes up and in toward the body
                        // (elbow bends) before reaching out again, so with the push
                        // it traces a loop, and the knuckles lead the way you move.
                        Vector3 tuck = Vector3.ProjectOnPlane(shoulder - line, Vector3.up);
                        hand.Pos += tuck * (lift * 0.22f);
                        hand.Normal = Vector3.Slerp(arcNormal, (arcNormal - _moveDir * 0.8f).normalized, lift * 0.45f);
                    }
                    if (t >= 1f)
                    {
                        // The hand lands: the game's own hand-tap sound (only you hear it).
                        if (_mode == Mode.Ground && _natural) _dip = Mathf.Max(_dip, (0.01f + 0.012f * spd01) * s);
                        if (_tapSounds && _mode != Mode.Air) HandTouchMod.PlayTap(hand.Left, null);
                        if (_mode != Mode.Air) GamepadInput.Buzz(hand.Left ? 0.16f : 0.05f, hand.Left ? 0.05f : 0.16f, 0.045f);
                        hand.Stepping = false;
                        hand.Planted = true;
                        hand.Pos = hand.ToPos;
                        hand.Normal = hand.ToNormal;
                    }
                }
                else
                {
                    // Planted: the hand stays where it is in the world.
                    float threshold = (_mode == Mode.Climb ? 0.22f : 0.2f + speed * 0.05f) * s * _stepSize * hand.Jitter;
                    float drift = Vector3.Distance(hand.Pos, idealPos);
                    float reach = Vector3.Distance(hand.Pos, shoulder);
                    bool tooFar = reach > 0.95f * s || drift > threshold * 2.2f;
                    // Strafing: the trailing hand reaching the middle steps over to the lead side.
                    if (_mode != Mode.Climb && sign * Vector3.Dot(hand.Pos - head, right) < 0.01f * s) tooFar = true;
                    bool otherBusy = other.Stepping && other.StepT < 0.6f;
                    if (_windupStart >= 0f && !tooFar)
                    {
                        // Crouched: hands stay planted for the push.
                    }
                    else if ((drift > threshold && !otherBusy) || tooFar)
                    {
                        float duration = _mode == Mode.Climb ? 0.26f : Mathf.Lerp(0.3f, 0.16f, Mathf.Clamp01(speed / (6f * s)));
                        if (_natural) duration *= Rand(0.88f, 1.12f);
                        BeginStep(hand, idealPos, idealNormal, duration);
                        // The next step lands a little differently, like a person's would.
                        hand.Jitter = _natural ? Rand(0.85f, 1.15f) : 1f;
                        hand.Lateral = _natural ? Rand(-0.03f, 0.03f) : 0f;
                    }
                }

                Apply(hand, _mode == Mode.Climb ? Vector3.up : forward, s);
            }
        }

        private float Rand(float a, float b) { return a + (float)_rng.NextDouble() * (b - a); }

        /// <summary>
        /// Standing still: the hand rises into a relaxed hold in front of the
        /// body (where a VR player's hands hang), drifts slowly, rises and falls
        /// with breathing, and now and then makes a small quick fidget.
        /// </summary>
        private void Idle(Hand hand, Vector3 shoulder, Vector3 forward, Vector3 right, float sign, float s, float dt)
        {
            float t = Time.time;
            float seed = hand.Left ? 0f : 17.3f;
            Vector3 rest = shoulder + forward * (0.3f * s) + right * (sign * 0.07f * s) - Vector3.up * (0.34f * s);
            Vector3 drift = right * ((Mathf.PerlinNoise(t * 0.31f, seed) - 0.5f) * 0.07f * s)
                          + forward * ((Mathf.PerlinNoise(seed + 5f, t * 0.27f) - 0.5f) * 0.07f * s)
                          + Vector3.up * (Mathf.Sin(t * 1.7f + seed) * 0.012f * s + (Mathf.PerlinNoise(t * 0.22f, seed + 9f) - 0.5f) * 0.04f * s);

            // A fidget every few seconds: a quick small lift / turn of one hand.
            if (hand.NextFidget <= 0f) hand.NextFidget = t + Rand(3f, 8f);
            if (hand.FidgetT < 0f && t >= hand.NextFidget)
            {
                hand.FidgetT = 0f;
                hand.FidgetDir = (Vector3.up * Rand(0.4f, 1f) + right * Rand(-0.6f, 0.6f) + forward * Rand(-0.3f, 0.6f)).normalized;
            }
            if (hand.FidgetT >= 0f)
            {
                hand.FidgetT += dt / 0.75f;
                drift += hand.FidgetDir * (Mathf.Sin(Mathf.Clamp01(hand.FidgetT) * Mathf.PI) * 0.07f * s);
                if (hand.FidgetT >= 1f) { hand.FidgetT = -1f; hand.NextFidget = t + Rand(3f, 9f); }
            }

            Vector3 target = rest + drift;
            float k = 1f - Mathf.Exp(-4.5f * dt);   // slow, relaxed lift off the ground
            hand.Pos = hand.Pos == Vector3.zero ? target : Vector3.Lerp(hand.Pos, target, k);
            // Back of the hand up and turned a little outward, fingers forward.
            Vector3 normal = (Vector3.up + right * (sign * 0.35f) - forward * 0.15f).normalized;
            hand.Normal = Vector3.Slerp(hand.Normal.sqrMagnitude > 0.01f ? hand.Normal : Vector3.up, normal, k);
            hand.Planted = false;
            hand.Stepping = false;
            Apply(hand, forward, s);
        }

        /// <summary>
        /// In the air: going up the arms swing up and forward (the follow-through
        /// of the push), coming down they reach low and wide to brace for the
        /// landing, palms down; leaning a little the way you are flying.
        /// </summary>
        private void AirPose(Hand hand, Vector3 shoulder, Vector3 forward, Vector3 right, Vector3 velocity, float sign, float s, float dt)
        {
            float rise = Mathf.Clamp(_vy / (5f * s), -1f, 1f);
            float fall = Mathf.Max(0f, -rise);
            float sway = Mathf.Sin(Time.time * 3f + (hand.Left ? 0f : 1.6f)) * 0.04f * s;
            Vector3 travel = Vector3.ProjectOnPlane(velocity, Vector3.up) / s;
            travel = Vector3.ClampMagnitude(travel * 0.03f, 0.12f) * s;
            Vector3 target = shoulder
                + forward * ((0.3f + 0.06f * Mathf.Max(0f, rise)) * s)
                + right * (sign * (0.12f + 0.1f * fall) * s)
                - Vector3.up * ((0.25f - 0.12f * Mathf.Max(0f, rise) + 0.12f * fall) * s - sway)
                + travel;
            hand.Pos = Vector3.Lerp(hand.Pos == Vector3.zero ? shoulder : hand.Pos, target, 1f - Mathf.Exp(-9f * dt));
            Vector3 normal = Vector3.Slerp((Vector3.up * 0.3f - forward).normalized, Vector3.up, _natural ? 0.35f + 0.65f * fall : 0f);
            hand.Normal = Vector3.Slerp(hand.Normal.sqrMagnitude > 0.01f ? hand.Normal : normal, normal, 1f - Mathf.Exp(-8f * dt));
            hand.Planted = false;
            hand.Stepping = false;
            Apply(hand, forward, s);
        }

        /// <summary>Where the hand should go next: on the ground toward where you are going, or up the wall.</summary>
        private bool FindIdeal(Hand hand, Vector3 shoulder, Vector3 forward, Vector3 right, Vector3 velocity, float s,
            out Vector3 point, out Vector3 normal)
        {
            RaycastHit hit;
            if (_mode == Mode.Climb)
            {
                // Reach up the wall above the shoulder.
                Vector3 into = -_wallNormal;
                Vector3 origin = shoulder + Vector3.up * (0.3f * s * _stepSize) - into * (0.15f * s);
                if (Physics.Raycast(origin, into, out hit, 1f * s, _groundMask, QueryTriggerInteraction.Ignore))
                {
                    point = hit.point + hit.normal * (0.05f * s);
                    normal = hit.normal;
                    return true;
                }
            }

            // Ground: a little in front of the shoulder, then reaching the way the
            // body is moving, further the faster you go (behind-ish when you
            // backpedal, out to the side when you strafe).
            float lead = (0.06f * s + velocity.magnitude * 0.07f) * _stepSize;
            Vector3 dir = _natural ? _moveDir : forward;
            Vector3 probe = shoulder + forward * (0.14f * s * _stepSize) + dir * lead + velocity * 0.05f + Vector3.up * (0.4f * s);
            if (Physics.Raycast(probe, Vector3.down, out hit, 2.2f * s, _groundMask, QueryTriggerInteraction.Ignore))
            {
                // Controller grip sits a few cm above a flat palm.
                point = hit.point + hit.normal * (0.05f * s);
                normal = hit.normal;
                return true;
            }

            point = shoulder;
            normal = Vector3.up;
            return false;
        }

        private static void BeginStep(Hand hand, Vector3 to, Vector3 toNormal, float duration)
        {
            hand.FromPos = hand.Pos == Vector3.zero ? to : hand.Pos;
            hand.FromNormal = hand.Normal.sqrMagnitude > 0.01f ? hand.Normal : toNormal;
            hand.ToPos = to;
            hand.ToNormal = toNormal;
            hand.StepT = 0f;
            hand.StepDuration = duration;
            hand.Stepping = true;
            hand.Planted = false;
        }

        /// <summary>
        /// Writes the hand pose. The rotation uses controller conventions
        /// (forward along the fingers, up out of the back of the hand), which
        /// is what VRMap expects from a tracked controller, so the game's own
        /// hand offset turns it into a flat palm.
        /// </summary>
        private void Apply(Hand hand, Vector3 facing, float s)
        {
            Vector3 n = hand.Normal.sqrMagnitude > 0.01f ? hand.Normal.normalized : Vector3.up;
            Vector3 along = Vector3.ProjectOnPlane(facing, n);
            if (along.sqrMagnitude < 0.0001f) along = Vector3.ProjectOnPlane(Vector3.forward, n);
            along.Normalize();

            float sign = hand.Left ? -1f : 1f;
            Quaternion flat = Quaternion.LookRotation(along, n);
            // Fingers slightly inward like a gorilla's knuckle stance, plus user fine-tuning.
            Quaternion pose = flat * Quaternion.Euler(-_palmAngle, sign * -12f, sign * _handTwist);

            Vector3 visual = hand.Pos;
            // Physics hand hovers off the surface so it never pins your velocity.
            Vector3 physics = hand.Pos + n * (0.1f * s);

            // Hand Touch is reaching with this hand: blend into its pose so the
            // hand really goes to the button / object (and the game feels it).
            Vector3 reachPos;
            Quaternion reachRot;
            float weight;
            if (HandTouchMod.TryPose(hand.Left, out reachPos, out reachRot, out weight))
            {
                visual = Vector3.Lerp(visual, reachPos, weight);
                physics = Vector3.Lerp(physics, reachPos, weight);
                pose = Quaternion.Slerp(pose, reachRot, weight);
            }

            if (hand.Target != null) hand.Target.SetPositionAndRotation(visual, pose);
            if (hand.Controller != null) hand.Controller.SetPositionAndRotation(physics, pose);
        }

        // -----------------------------------------------------------------
        // Capture / release
        // -----------------------------------------------------------------

        private bool CaptureHands(GTPlayer player, VRRig rig)
        {
            if (rig.leftHand == null || rig.rightHand == null) return false;
            CaptureHand(_leftHand, rig.leftHand, SafeController(player, true));
            CaptureHand(_rightHand, rig.rightHand, SafeController(player, false));
            _capturedRig = rig;
            _captured = true;
            DrivingHands = true;
            return true;
        }

        private static void CaptureHand(Hand hand, VRMap map, Transform controller)
        {
            hand.Map = map;
            hand.SavedOverride = map.overrideTarget;

            if (hand.Target == null)
            {
                var go = new GameObject("NonsenseWalkSim_" + (hand.Left ? "LeftHand" : "RightHand"));
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                hand.Target = go.transform;
            }
            if (map.rigTarget != null)
            {
                hand.Target.SetPositionAndRotation(map.rigTarget.position, map.rigTarget.rotation);
                hand.Pos = map.rigTarget.position;
            }
            hand.Normal = Vector3.up;
            hand.Planted = false;
            hand.Stepping = false;
            map.overrideTarget = hand.Target;

            hand.Controller = controller;
            if (controller != null)
            {
                hand.ControllerLocalPos = controller.localPosition;
                hand.ControllerLocalRot = controller.localRotation;
            }
        }

        private static Transform SafeController(GTPlayer player, bool left)
        {
            try { return player.GetControllerTransform(left); }
            catch { return null; }
        }

        private void ReleaseHands()
        {
            if (!_captured) return;
            ReleaseHand(_leftHand);
            ReleaseHand(_rightHand);
            _captured = false;
            DrivingHands = false;
            _capturedRig = null;
        }

        private static void ReleaseHand(Hand hand)
        {
            if (hand.Map != null && hand.Map.overrideTarget == hand.Target)
            {
                hand.Map.overrideTarget = hand.SavedOverride;
            }
            if (hand.Controller != null)
            {
                hand.Controller.SetLocalPositionAndRotation(hand.ControllerLocalPos, hand.ControllerLocalRot);
            }
            hand.Map = null;
            hand.SavedOverride = null;
            hand.Controller = null;
            hand.Planted = false;
            hand.Stepping = false;
        }
    }
}
