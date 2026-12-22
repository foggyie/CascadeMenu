using NonsenseMenu.Mods.Core;
using GorillaLocomotion;
using UnityEngine;

namespace NonsenseMenu.Mods.Experimental
{
    /// <summary>
    /// Fly Brain Plays, the head and the camera:
    ///
    /// The gorilla's real head is the player's head collider, never the
    /// camera you happen to watch through (a third-person camera sits behind
    /// the gorilla, which put the hands behind it).
    ///
    /// Head movement (PC): the fly turns the gorilla's head itself. It looks
    /// where it is going, turns to watch whoever it is after or the threat it
    /// is escaping, tilts up and down toward them, and while wandering makes
    /// quick fly-like glances (saccades) around. The body follows the head as
    /// in the normal game, so the arms line up with it. In VR your own head
    /// is never moved.
    ///
    /// Follow camera (PC): its own camera on top of the normal view, smoothly
    /// following the gorilla: chase (behind), side, orbit (slowly circling)
    /// or overhead (from above, good for watching the path finding). It pulls
    /// in when a wall would block the view. Off: the normal view.
    /// </summary>
    public sealed partial class FlyBrainMod
    {
        private static readonly string[] CameraNames = { "Off (normal view)", "Chase (behind)", "Side", "Orbit", "Overhead" };

        private bool _headMoves = true;
        private int _cameraMode = 1;
        private float _cameraDistance = 3f;

        // Head
        private float _lookYawOffset, _lookPitch, _pitchShown;
        private float _nextGlance;
        private Camera _pitchCamera;
        private Quaternion _pitchBase;
        private bool _pitchTaken;
        private string _lookingWhere = "-";

        // Follow camera
        private Camera _followCamera;
        private Vector3 _camPos;
        private Quaternion _camRot;
        private bool _camHasPose;
        private float _orbit;
        private readonly RaycastHit[] _camHits = new RaycastHit[12];

        /// <summary>The gorilla's head (not the camera you watch through).</summary>
        private static Transform GorillaHead
        {
            get
            {
                GTPlayer player = GTPlayer.Instance;
                if (player == null) return null;
                if (player.headCollider != null) return player.headCollider.transform;
                return player.transform;
            }
        }

        /// <summary>Where the gorilla's body faces (its first-person camera, flat).</summary>
        private static Vector3 GorillaFacing(float fallbackYaw)
        {
            GTPlayer player = GTPlayer.Instance;
            Transform view = player != null && player.mainCamera != null ? player.mainCamera.transform : GorillaHead;
            Vector3 f = view != null ? view.forward : Vector3.zero;
            f.y = 0f;
            if (f.sqrMagnitude < 0.001f) f = Quaternion.Euler(0f, fallbackYaw, 0f) * Vector3.forward;
            return f.normalized;
        }

        // ====================================================================
        // Head movement
        // ====================================================================

        private void UpdateHead(GTPlayer player, float dt)
        {
            if (!_headMoves || UnityEngine.XR.XRSettings.isDeviceActive)
            {
                RestorePitch();
                return;
            }

            Transform head = GorillaHead;
            Vector3 eye = head != null ? head.position : player.transform.position;
            float now = Time.unscaledTime;

            // What to look at: who it's after, the strongest threat, or glance around.
            Vector3? lookAt = null;
            if (GoingToSomeone) { lookAt = _target.transform.position; _lookingWhere = "watching its target"; }
            else
            {
                int best = -1;
                float strongest = 0.08f;
                for (int s = 0; s < Sectors; s++) if (_size[s] + _loom[s] > strongest) { strongest = _size[s] + _loom[s]; best = s; }
                if (best >= 0 && !_chase)
                {
                    // Glance back at the threat now and then while running from it.
                    float back = Mathf.Repeat(now, 2.5f) < 0.6f ? 1f : 0f;
                    _lookYawOffset = Mathf.MoveTowards(_lookYawOffset, back * Mathf.Clamp(Mathf.DeltaAngle(0f, best * 45f), -110f, 110f), 400f * dt);
                    _lookPitch = Mathf.MoveTowards(_lookPitch, 0f, 60f * dt);
                    _lookingWhere = back > 0f ? "glancing back at the threat" : "looking where it runs";
                }
                else if (now >= _nextGlance)
                {
                    // Fly-like saccades: quick glances, then hold.
                    _nextGlance = now + 0.7f + 1.3f * (float)_random.NextDouble();
                    bool glance = _random.NextDouble() < 0.6;
                    _lookYawOffset = glance ? ((float)_random.NextDouble() * 2f - 1f) * 50f : 0f;
                    _lookPitch = glance ? ((float)_random.NextDouble() * 2f - 1f) * 15f : 0f;
                    _lookingWhere = glance ? "glancing around" : "looking ahead";
                }
            }
            if (lookAt.HasValue)
            {
                Vector3 to = lookAt.Value - eye;
                float yawTo = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                // The head can lead the body by up to 70°.
                _lookYawOffset = Mathf.Clamp(Mathf.DeltaAngle(_yaw, yawTo), -70f, 70f);
                float flat = new Vector2(to.x, to.z).magnitude;
                _lookPitch = Mathf.Clamp(-Mathf.Atan2(to.y, Mathf.Max(0.1f, flat)) * Mathf.Rad2Deg, -60f, 60f);
            }
            else if (_climbing || _swinging)
            {
                _lookYawOffset = 0f;
                _lookPitch = -35f;   // look up the wall / at the branch
            }

            // Turn the head (and with it the body) toward heading + glance, fast like a fly.
            float wantYaw = _yaw + _lookYawOffset;
            Vector3 facing = GorillaFacing(_yaw);
            float current = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            float delta = Mathf.DeltaAngle(current, wantYaw);
            float step = Mathf.Clamp(delta, -_turnSpeed * 2.5f * dt, _turnSpeed * 2.5f * dt);
            if (Mathf.Abs(step) > 0.01f)
            {
                try { player.Turn(step); } catch { }
            }

            // Tilt up and down (the PC camera's pitch).
            Camera camera = player.mainCamera != null ? player.mainCamera : Camera.main;
            if (camera == null || Movement.WalkSimMod.DrivingHands) return;
            if (_pitchCamera != camera)
            {
                RestorePitch();
                _pitchCamera = camera;
                _pitchBase = camera.transform.localRotation;
                _pitchTaken = true;
                _pitchShown = 0f;
            }
            _pitchShown = Mathf.MoveTowards(_pitchShown, _lookPitch, 160f * dt);
            camera.transform.localRotation = _pitchBase * Quaternion.Euler(_pitchShown, 0f, 0f);
        }

        private void RestorePitch()
        {
            if (_pitchTaken && _pitchCamera != null) _pitchCamera.transform.localRotation = _pitchBase;
            _pitchTaken = false;
            _pitchCamera = null;
        }

        // ====================================================================
        // Follow camera
        // ====================================================================

        private void UpdateFollowCamera(GTPlayer player, float dt)
        {
            if (_cameraMode == 0 || UnityEngine.XR.XRSettings.isDeviceActive)
            {
                StopFollowCamera();
                return;
            }
            Camera main = player.mainCamera != null ? player.mainCamera : Camera.main;
            if (_followCamera == null)
            {
                var go = new GameObject("NonsenseFly_FollowCamera");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _followCamera = go.AddComponent<Camera>();
                _camHasPose = false;
            }
            if (main != null)
            {
                // Same look as the game's view, drawn over it.
                _followCamera.cullingMask = main.cullingMask;
                _followCamera.clearFlags = main.clearFlags;
                _followCamera.backgroundColor = main.backgroundColor;
                _followCamera.depth = main.depth + 5f;
                _followCamera.nearClipPlane = 0.05f;
                _followCamera.farClipPlane = Mathf.Max(500f, main.farClipPlane);
            }
            _followCamera.fieldOfView = 70f;
            _followCamera.enabled = true;

            float scale = Mathf.Max(0.05f, player.scale);
            Transform head = GorillaHead;
            Vector3 focus = (head != null ? head.position : player.transform.position) - Vector3.up * 0.25f * scale;
            Vector3 heading = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            float distance = _cameraDistance * scale;
            _orbit += dt * 18f;

            Vector3 wanted;
            switch (_cameraMode)
            {
                case 2: wanted = focus + right * distance + Vector3.up * (0.6f * scale) + heading * (0.4f * scale); break;
                case 3:
                    Vector3 around = Quaternion.Euler(0f, _orbit, 0f) * Vector3.forward;
                    wanted = focus + around * distance + Vector3.up * (1.0f * scale);
                    break;
                case 4: wanted = focus + Vector3.up * (distance * 2.2f) - heading * (distance * 0.5f); break;
                default: wanted = focus - heading * distance + Vector3.up * (1.0f * scale); break;
            }

            // Don't let a wall get between the camera and the gorilla: pull in.
            Vector3 dir = wanted - focus;
            float length = dir.magnitude;
            if (length > 0.01f)
            {
                dir /= length;
                float nearest = length;
                int count = Physics.SphereCastNonAlloc(focus, 0.2f * scale, dir, _camHits, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = _camHits[i];
                    if (hit.collider == null || hit.distance <= 0f) continue;
                    if (hit.collider.transform.IsChildOf(player.transform) || hit.collider.GetComponentInParent<VRRig>() != null) continue;
                    nearest = Mathf.Min(nearest, hit.distance);
                }
                wanted = focus + dir * Mathf.Max(0.5f * scale, nearest - 0.15f * scale);
            }

            Quaternion look = Quaternion.LookRotation((focus - wanted).sqrMagnitude > 0.0001f ? focus - wanted : heading, Vector3.up);
            if (!_camHasPose)
            {
                _camPos = wanted;
                _camRot = look;
                _camHasPose = true;
            }
            float k = 1f - Mathf.Exp(-6f * dt);
            _camPos = Vector3.Lerp(_camPos, wanted, k);
            _camRot = Quaternion.Slerp(_camRot, look, 1f - Mathf.Exp(-8f * dt));
            _followCamera.transform.SetPositionAndRotation(_camPos, _camRot);
        }

        private void StopFollowCamera()
        {
            if (_followCamera != null) Object.Destroy(_followCamera.gameObject);
            _followCamera = null;
            _camHasPose = false;
        }
    }
}
