using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Movement;
using GorillaLocomotion;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Flight
{
    /// <summary>
    /// Desktop free flight.
    ///
    /// Controls: WASD move (toward where you look), Space up, Ctrl down,
    /// Shift faster, Alt slower. Hold right mouse (or arrow keys) to look.
    ///
    /// What was broken before and is fixed here:
    ///  - Gravity was never switched off, so you fell as soon as you let go
    ///    of the keys. Now Gorilla Tag's gravity is held off while flying, so
    ///    you hover in place.
    ///  - It moved the rigidbody's transform directly, which fights the
    ///    physics step (jitter, rubber-banding). It now drives velocity, with
    ///    smooth acceleration. "Pass through walls" keeps the old direct move.
    ///  - Looking up/down rotated around the world X axis, which rolled the
    ///    view sideways when you were not facing north. Look now uses the
    ///    game's own turn plus a camera pitch.
    ///  - Keys were read while typing in the menu.
    ///
    /// PC only (does nothing while a headset is in use) and snappy: you move
    /// at full speed while a key is held and stop dead the moment you let go.
    ///
    /// No more dragging: on PC the game's hands used to hang where the
    /// controllers would be and scrape along the floor and walls, and a hand
    /// touching something pins your speed in Gorilla Tag. While flying, the
    /// hands are held up in front of you instead (unless Walk Sim, VR
    /// Simulation or Hand Touch is already moving them).
    ///
    /// Double-tap jump in Walk Sim or VR Simulation turns this on and off.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Flight")]
    public class WASDFly : Mod
    {
        private const float BaseSpeed = 8f;

        private float _speedScale = 1f;
        private float _lookSensitivity = 1f;
        private bool _passThroughWalls = false;
        private bool _flatMovement = false;

        private Vector3 _move;
        private float _multiplier = 1f;
        private Vector3 _velocity;
        private Rigidbody _body;
        private bool _savedUseGravity;
        private bool _holding;
        private bool _active;   // false in VR: the mod does nothing there

        internal static WASDFly Instance;
        /// <summary>True while this mod is flying you on PC.</summary>
        internal static bool FlyingNow { get { return Instance != null && Instance._active; } }

        // Parked hands (so they can't drag along surfaces while flying).
        private Transform _leftCtrl, _rightCtrl;
        private Vector3 _leftLocal, _rightLocal;
        private Quaternion _leftLocalRot, _rightLocalRot;
        private bool _parked;

        public WASDFly()
        {
            Name = "WASD Fly";
            isToggle = true;
            Instance = this;

            AddSetting(ModSetting.Slider("speed", "Speed multiplier",
                "Scales flight speed (Shift doubles it, Alt halves it)",
                0.25f, 4f, () => _speedScale, v => _speedScale = v, v => v.ToString("0.00") + "x"));
            AddSetting(ModSetting.Slider("look", "Look sensitivity",
                "Mouse (hold right button) and arrow-key look speed",
                0.2f, 3f, () => _lookSensitivity, v => _lookSensitivity = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Toggle("flat", "Level flight",
                "W/S stay level instead of flying where you look; Space/Ctrl change height",
                () => _flatMovement, v => _flatMovement = v));
            AddSetting(ModSetting.Toggle("freelook", "Mouse look without right-click",
                "The mouse always turns your head, like a PC shooter (cursor hidden; open a menu or hold Alt to get it back). Shared with Walk Sim and VR Simulation",
                () => DesktopControls.FreeLook, v => DesktopControls.FreeLook = v));
            AddSetting(ModSetting.Toggle("ghost", "Pass through walls",
                "Move straight through geometry instead of bumping into it",
                () => _passThroughWalls, v => _passThroughWalls = v));
        }

        public override void OnEnable()
        {
            _move = Vector3.zero;
            _velocity = Vector3.zero;
            _active = false;
            if (NonsenseMenu.Menu.NonsenseMenuBehaviour.IsVrActive())
            {
                ModKit.Notify("WASD Fly", "PC only: it does nothing while you play in VR.");
                return;
            }
            _active = true;
            DesktopControls.Acquire();

            GTPlayer player = GTPlayer.Instance;
            _body = player != null ? player.playerRigidBody : null;
            if (_body != null)
            {
                _savedUseGravity = _body.useGravity;
                _body.useGravity = false;
                _body.linearVelocity = Vector3.zero;
            }
            GravityHold.Acquire();
            _holding = true;
        }

        public override void OnDisable()
        {
            if (!_active) return;
            _active = false;
            if (_holding)
            {
                GravityHold.Release();
                _holding = false;
            }
            if (_body != null)
            {
                _body.useGravity = _savedUseGravity;
                _body.linearVelocity = Vector3.zero;
            }
            _body = null;
            _move = Vector3.zero;
            _velocity = Vector3.zero;
            Unpark();
            DesktopControls.Release();
        }

        /// <summary>
        /// From a prefix on GTPlayer.LateUpdate: hold the game's hands up in
        /// front of the head so they never scrape the floor (which drags you).
        /// </summary>
        internal void ParkHands(GTPlayer player)
        {
            bool someoneElse = WalkSimMod.DrivingHands || VRSimMod.Driving ||
                               (HandTouchMod.Instance != null && HandTouchMod.Instance.IsActive);
            if (!_active || someoneElse || player == null || player.headCollider == null)
            {
                Unpark();
                return;
            }
            if (!_parked)
            {
                try
                {
                    _leftCtrl = player.GetControllerTransform(true);
                    _rightCtrl = player.GetControllerTransform(false);
                }
                catch { _leftCtrl = _rightCtrl = null; }
                if (_leftCtrl == null || _rightCtrl == null) return;
                _leftLocal = _leftCtrl.localPosition; _leftLocalRot = _leftCtrl.localRotation;
                _rightLocal = _rightCtrl.localPosition; _rightLocalRot = _rightCtrl.localRotation;
                _parked = true;
            }
            float s = Mathf.Max(0.05f, player.scale);
            Vector3 forward, right;
            DesktopControls.FlatBasis(out forward, out right);
            Vector3 head = player.headCollider.transform.position;
            Quaternion rot = Quaternion.LookRotation(forward, Vector3.up);
            Vector3 basePos = head + (forward * 0.32f - Vector3.up * 0.12f) * s;
            _leftCtrl.SetPositionAndRotation(basePos - right * (0.24f * s), rot);
            _rightCtrl.SetPositionAndRotation(basePos + right * (0.24f * s), rot);
        }

        private void Unpark()
        {
            if (!_parked) return;
            _parked = false;
            if (_leftCtrl != null) _leftCtrl.SetLocalPositionAndRotation(_leftLocal, _leftLocalRot);
            if (_rightCtrl != null) _rightCtrl.SetLocalPositionAndRotation(_rightLocal, _rightLocalRot);
            _leftCtrl = _rightCtrl = null;
        }

        public override void Update()
        {
            if (!_active) return;
            DesktopControls.Look(_lookSensitivity);

            DesktopControls.MoveInput input = DesktopControls.ReadMove();
            _multiplier = (input.Sprint ? 2f : 1f) * (input.Slow ? 0.5f : 1f);

            Vector3 flatForward, right;
            DesktopControls.FlatBasis(out flatForward, out right);
            Vector3 forward = _flatMovement ? flatForward : DesktopControls.ViewForward();

            Vector3 move = forward * input.Plane.y + right * input.Plane.x + Vector3.up * input.Vertical;
            _move = move.sqrMagnitude > 1f ? move.normalized : move;
        }

        public override void LateUpdate()
        {
            if (!_active) return;
            GTPlayer player = GTPlayer.Instance;
            if (player == null || player.playerRigidBody == null) return;
            Rigidbody body = player.playerRigidBody;

            // Re-grab after a respawn / scene change and keep gravity off.
            if (body != _body)
            {
                _body = body;
                _savedUseGravity = body.useGravity;
            }
            if (body.useGravity) body.useGravity = false;

            float speed = BaseSpeed * _speedScale * _multiplier * player.scale;
            // No smoothing: full speed while a key is held, a dead stop when released.
            _velocity = _move * speed;

            if (_passThroughWalls)
            {
                body.linearVelocity = Vector3.zero;
                if (_velocity.sqrMagnitude > 0.0001f) body.transform.position += _velocity * Time.deltaTime;
            }
            else
            {
                // Zero velocity with no input = hover in place.
                body.linearVelocity = _velocity;
            }
        }
    }
}

namespace NonsenseMenu.Patches
{
    using NonsenseMenu.Mods.Flight;
    using GorillaLocomotion;

    /// <summary>WASD Fly parks the hands right before Gorilla Tag reads them.</summary>
    [HarmonyPatch(typeof(GTPlayer), "LateUpdate")]
    internal static class WASDFlyHandsPatch
    {
        [HarmonyPrefix]
        private static void Prefix(GTPlayer __instance)
        {
            WASDFly fly = WASDFly.Instance;
            if (fly == null) return;
            try { fly.ParkHands(__instance); }
            catch { }
        }
    }
}
