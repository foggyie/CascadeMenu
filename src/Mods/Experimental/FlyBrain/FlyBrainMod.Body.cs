using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using GorillaLocomotion;
using UnityEngine;

namespace NonsenseMenu.Mods.Experimental
{
    /// <summary>
    /// Fly Brain Plays, the body side:
    /// - Arms: the gorilla's visible hands walk (plant, push back, swing
    ///   forward, one after the other), flap like wings while flying and rest
    ///   on the ground while resting. Through the game's own VRMap override
    ///   (as Walk Sim does), so others see it too; the physics hands are left
    ///   alone so they never fight the fly's movement.
    /// - Sight lines (only you see them): the 8 directions of the fly's eyes,
    ///   coloured by what each one sees, a line to whoever it is focused on and
    ///   an arrow for where it is heading.
    /// - Getting unstuck: if it tries to move but doesn't, it backs up, turns
    ///   and hops; stuck again and again, it flies up and out. A target it can't
    ///   get any closer to is given up on.
    /// </summary>
    public sealed partial class FlyBrainMod
    {
        private bool _animateArms = true;
        private bool _showSight = true;

        // ---- Arms ----------------------------------------------------------
        private sealed class Arm
        {
            public bool Left;
            public VRMap Map;
            public Transform Saved;
            public Transform Target;
            public Vector3 Planted;      // where the hand is on the ground during the push
            public bool HasPlant;
            // The game's hand controller (on PC the visible arm follows it too).
            public Transform Controller;
            public Vector3 ControllerLocalPos;
            public Quaternion ControllerLocalRot;
        }

        private static float _armScale = 1f;

        private readonly Arm _leftArm = new Arm { Left = true };
        private readonly Arm _rightArm = new Arm { Left = false };
        private bool _armsCaptured;
        private float _gait;
        private Vector3 _lastBodyPos;
        private float _bodySpeed;

        // ---- Sight lines ---------------------------------------------------
        private readonly List<LineRenderer> _sightRays = new List<LineRenderer>();
        private LineRenderer _targetLine, _headingLine;
        private Material _lineMaterial;

        // ---- Stuck ---------------------------------------------------------
        private Vector3 _stuckFrom;
        private float _stuckSince;
        private float _unstickUntil;
        private float _unstickYaw;
        private int _stuckCount;
        private float _stuckCountReset;
        private int _stuckTotal;
        private float _bestTargetDistance;
        private float _targetProgressAt;
        private VRRig _progressTarget;

        // ====================================================================
        // Arms
        // ====================================================================

        private void UpdateArms(GTPlayer player, float dt)
        {
            if (!_animateArms || Movement.WalkSimMod.DrivingHands)
            {
                ReleaseArms();
                return;
            }
            VRRig rig = VRRig.LocalRig;
            if (rig == null || rig.leftHand == null || rig.rightHand == null) return;
            if (!_armsCaptured)
            {
                Capture(_leftArm, rig.leftHand, SafeController(player, true));
                Capture(_rightArm, rig.rightHand, SafeController(player, false));
                _armsCaptured = true;
                _lastBodyPos = player.transform.position;
            }

            Transform headT = GorillaHead;
            Vector3 head = headT != null ? headT.position : player.transform.position;
            Vector3 body = player.transform.position;
            // Real speed from the physics body (the transform can lag a frame behind).
            Rigidbody physics = player.playerRigidBody;
            Vector3 velocity = physics != null ? physics.linearVelocity : (dt > 0f ? (body - _lastBodyPos) / dt : Vector3.zero);
            velocity.y = 0f;
            _bodySpeed = Mathf.Lerp(_bodySpeed, velocity.magnitude, 0.25f);
            _lastBodyPos = body;

            // The gorilla's body faces where the head looks, not where the fly walks:
            // put the hands in front of the body, or they end up beside or behind it.
            // The gorilla model's own facing is the truest "front".
            Vector3 forward = rig.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = GorillaFacing(_yaw);
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float scale = Mathf.Max(0.05f, player.scale);
            _armScale = scale;

            if (_swinging)
            {
                SwingArms(head, scale);
                return;
            }
            if (_leaping)
            {
                LeapArms(head, scale);
                return;
            }
            if (_climbing)
            {
                ClimbArms(dt, scale);
                return;
            }

            if (_flying || _ghosting)
            {
                // Wings: both arms out to the sides, flapping together.
                _gait += dt * 6f;
                float flap = Mathf.Sin(_gait * Mathf.PI * 2f);
                foreach (Arm arm in Both())
                {
                    float side = arm.Left ? -1f : 1f;
                    Vector3 p = head - Vector3.up * 0.2f * scale + right * (side * 0.55f * scale) +
                                Vector3.up * (flap * 0.35f * scale) - forward * (0.1f * scale);
                    Pose(arm, p, forward, Vector3.Lerp(Vector3.up, -right * side, 0.6f));
                    arm.HasPlant = false;
                }
                return;
            }

            if (Time.unscaledTime < _waveUntil)
            {
                // Saying hi: left knuckles down, right hand up waving.
                float wave = Mathf.Sin(Time.unscaledTime * 10f);
                foreach (Arm arm in Both())
                {
                    if (arm.Left)
                    {
                        Vector3 spot = Ground(head - Vector3.up * (0.25f * scale) - right * (0.28f * scale) + forward * (0.3f * scale), scale);
                        Pose(arm, spot, forward, Vector3.up);
                        arm.Planted = spot;
                        arm.HasPlant = true;
                    }
                    else
                    {
                        Vector3 hand = head + Vector3.up * (0.3f * scale) + right * ((0.35f + 0.15f * wave) * scale) + forward * (0.15f * scale);
                        Pose(arm, hand, forward, Vector3.up);
                        arm.HasPlant = false;
                    }
                }
                return;
            }

            bool moving = (_bodySpeed > 0.3f || _forward > 0.3f) && _mind != Mind.Rest;
            float stride = 0.7f * scale;
            if (moving) _gait += dt * Mathf.Clamp(Mathf.Max(_bodySpeed, _forward * _speed) / (stride * 2f), 0.8f, 3.5f);

            foreach (Arm arm in Both())
            {
                float side = arm.Left ? -1f : 1f;
                Vector3 shoulder = head - Vector3.up * (0.25f * scale) + right * (side * 0.28f * scale);
                if (!moving)
                {
                    // Standing or resting: knuckles on the ground in front of the shoulders.
                    Vector3 spot = Ground(shoulder + forward * (0.3f * scale), scale);
                    arm.Planted = arm.HasPlant ? Vector3.Lerp(arm.Planted, spot, dt * 6f) : spot;
                    arm.HasPlant = true;
                    Pose(arm, arm.Planted, forward, Vector3.up);
                    continue;
                }

                // Walk cycle, the two arms half a step apart: first half the hand
                // pushes (stays planted as the body passes), second half it swings
                // forward in an arc to its next spot.
                float phase = Mathf.Repeat(_gait + (arm.Left ? 0f : 0.5f), 1f);
                Vector3 front = Ground(shoulder + forward * (stride * 0.6f), scale);
                if (phase < 0.5f)
                {
                    if (!arm.HasPlant) { arm.Planted = front; arm.HasPlant = true; }
                    // A hand left too far behind (sharp turn) catches up.
                    if ((arm.Planted - shoulder).magnitude > 1.1f * scale) arm.Planted = front;
                    Pose(arm, arm.Planted, forward, Vector3.up);
                }
                else
                {
                    float t = (phase - 0.5f) * 2f;
                    Vector3 from = arm.HasPlant ? arm.Planted : Ground(shoulder - forward * (stride * 0.4f), scale);
                    Vector3 p = Vector3.Lerp(from, front, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 0.32f * scale);
                    Pose(arm, p, forward, Vector3.up);
                    if (t > 0.95f) { arm.Planted = front; arm.HasPlant = true; }
                    else arm.HasPlant = false;
                }
            }
        }

        private IEnumerable<Arm> Both()
        {
            yield return _leftArm;
            yield return _rightArm;
        }

        /// <summary>The ground under a point (or a reach below it when there is none).</summary>
        private static Vector3 Ground(Vector3 p, float scale)
        {
            RaycastHit hit;
            if (Physics.Raycast(p + Vector3.up * 0.3f * scale, Vector3.down, out hit, 1.6f * scale,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * 0.03f * scale;
            return p - Vector3.up * 0.6f * scale;
        }

        /// <summary>Same hand conventions as a tracked controller (fingers forward, back of the hand up).</summary>
        private static void Pose(Arm arm, Vector3 position, Vector3 facing, Vector3 up)
        {
            if (arm.Target == null) return;
            Vector3 along = Vector3.ProjectOnPlane(facing, up);
            if (along.sqrMagnitude < 0.0001f) along = Vector3.ProjectOnPlane(Vector3.forward, up);
            float sign = arm.Left ? -1f : 1f;
            Quaternion rot = Quaternion.LookRotation(along.normalized, up) * Quaternion.Euler(0f, sign * -12f, 0f);
            arm.Target.SetPositionAndRotation(position, rot);
            // The physics hand follows the same path but hovers off the surface:
            // in Gorilla Tag a hand touching a surface stops your movement.
            // (In VR the tracked controller overrides this, which is fine.)
            if (arm.Controller != null && !UnityEngine.XR.XRSettings.isDeviceActive)
                arm.Controller.SetPositionAndRotation(position + up.normalized * (0.1f * _armScale), rot);
        }

        private static Transform SafeController(GTPlayer player, bool left)
        {
            try { return player.GetControllerTransform(left); }
            catch { return null; }
        }

        private static void Capture(Arm arm, VRMap map, Transform controller)
        {
            arm.Controller = controller;
            if (controller != null)
            {
                arm.ControllerLocalPos = controller.localPosition;
                arm.ControllerLocalRot = controller.localRotation;
            }
            arm.Map = map;
            arm.Saved = map.overrideTarget;
            if (arm.Target == null)
            {
                var go = new GameObject("NonsenseFly_" + (arm.Left ? "LeftHand" : "RightHand"));
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                arm.Target = go.transform;
            }
            if (map.rigTarget != null) arm.Target.SetPositionAndRotation(map.rigTarget.position, map.rigTarget.rotation);
            arm.HasPlant = false;
            map.overrideTarget = arm.Target;
        }

        private void ReleaseArms()
        {
            if (!_armsCaptured) return;
            foreach (Arm arm in Both())
            {
                if (arm.Map != null && arm.Map.overrideTarget == arm.Target) arm.Map.overrideTarget = arm.Saved;
                if (arm.Controller != null) arm.Controller.SetLocalPositionAndRotation(arm.ControllerLocalPos, arm.ControllerLocalRot);
                arm.Controller = null;
                arm.Map = null;
                arm.Saved = null;
                arm.HasPlant = false;
            }
            _armsCaptured = false;
        }

        // ====================================================================
        // Getting unstuck
        // ====================================================================

        /// <summary>Called after the brain and the mind have spoken; can override both.</summary>
        private void CheckStuck(GTPlayer player)
        {
            float now = Time.unscaledTime;
            Vector3 here = player.transform.position;

            if (now < _unstickUntil)
            {
                // Back up for the first part, then turn away hard, with a hop.
                bool backing = _unstickUntil - now > 0.8f;
                _forward = backing ? -0.7f : 0.6f;
                // Back away from what it hit, turning toward the open way out; then go.
                float off = Mathf.DeltaAngle(_yaw, _unstickYaw);
                _turn = Mathf.Abs(off) > 5f ? Mathf.Clamp(off / 30f, -1f, 1f) : 0f;
                _jumpNow = !backing;
                _stuckFrom = here;
                _stuckSince = now;
                return;
            }

            if (now > _stuckCountReset) _stuckCount = 0;

            // Wants to get somewhere (even when Avoid has slowed it right down: that's exactly when it gets stuck).
            bool hanging = _mind == Mind.Approach && _hangUntil > 0f && now < _hangUntil;
            bool trying = _flying || _ghosting ||
                          (_mind != Mind.Rest && !hanging && (_forward > 0.05f || GoingToSomeone || RunningAway));
            bool circling = Circling(here, trying && !_climbing && !_swinging, now);
            Vector3 gone = here - _stuckFrom;
            // Climbing, flying and ghosting go up and down too; walking only counts sideways.
            if (!_flying && !_climbing && !_ghosting && !_swinging && !_leaping) gone.y = 0f;
            if (!circling && (!trying || gone.magnitude > 0.5f))
            {
                _stuckFrom = here;
                _stuckSince = now;
            }
            else if (circling || now - _stuckSince > (_flying ? 1.0f : 1.3f))
            {
                _stuckCount++;
                _stuckTotal++;
                _stuckCountReset = now + 12f;
                // Turn toward the most open way out (toward the target / away from the threat when it can).
                Vector3 head = player.headCollider != null ? player.headCollider.transform.position : here;
                float outYaw = OpenestYaw(head);
                _unstickUntil = now + 1.4f;
                _unstickYaw = outYaw;
                string how = circling ? "going in circles" : "stuck";
                RememberStuck(here);
                if (_stuckCount >= 3 && _canFly && _energy > 0.15f)
                {
                    // Keeps getting stuck: fly up and out.
                    _flying = true;
                    _flyUntil = now + 1.8f;
                    _stuckCount = 0;
                    _lastBrainActivity = how + " again: flying out";
                }
                else if (_stuckCount >= 3)
                {
                    // Can't fly: give up on this plan and wander off the open way for a bit.
                    if (_mood == 0 && _mind != Mind.Chase && _mind != Mind.Flee)
                    {
                        _mind = Mind.Wander;
                        _mindUntil = now + 4f;
                        _target = null;
                    }
                    _stuckCount = 0;
                    _lastBrainActivity = how + " again: trying a different way";
                }
                else
                {
                    _lastBrainActivity = how + ": backing up and turning to the open side";
                }
                _stuckFrom = here;
                _stuckSince = now;
            }

            // Going to someone but getting no closer for a while: give up on them.
            if (_mood == 0 && (_mind == Mind.Approach) && _target != null)
            {
                float d = Vector3.Distance(_target.transform.position, here);
                if (_progressTarget != _target)
                {
                    _progressTarget = _target;
                    _bestTargetDistance = d;
                    _targetProgressAt = now;
                }
                else if (d < _bestTargetDistance - 0.5f)
                {
                    _bestTargetDistance = d;
                    _targetProgressAt = now;
                }
                else if (now - _targetProgressAt > 6f && d > 2.5f)
                {
                    _mindUntil = 0f;      // decide something else
                    _curiosity = 0.3f;
                    _progressTarget = null;
                }
            }
        }

        // ====================================================================
        // Avoiding things before it hits them
        // ====================================================================

        private bool _avoidCollisions = true;
        private bool _avoidClimb;
        private string _avoidState = "clear";
        private readonly RaycastHit[] _castHits = new RaycastHit[16];

        /// <summary>
        /// Looks ahead along where it is going with a body-sized probe (chest and
        /// feet). If something is in the way it picks the most open direction
        /// closest to where it wanted to go and steers there, slowing down the
        /// tighter it gets. Flying, it climbs over instead. Players don't count
        /// (it wants to reach them), nor does your own body.
        /// </summary>
        private void Avoid(GTPlayer player)
        {
            _avoidClimb = false;
            if (!_avoidCollisions || Time.unscaledTime < _unstickUntil) { _avoidState = _avoidCollisions ? "unsticking" : "off"; return; }
            // Going through or over things on purpose: don't steer away from them.
            if (_ghosting) { _avoidState = "noclip"; return; }
            if (_swinging || _leaping) { _avoidState = _swinging ? "swinging" : "leaping"; return; }
            if (_climbing || Time.unscaledTime < _mantleUntil) { _avoidState = "climbing"; return; }
            if (GoingToSomeone && _navMode.StartsWith("climbing")) { _avoidState = "heading for a wall to climb"; return; }
            bool going = _flying || _forward > 0.15f;
            if (!going) { _avoidState = "clear"; return; }

            float scale = Mathf.Max(0.05f, player.scale);
            Transform headT = GorillaHead;
            Vector3 head = headT != null ? headT.position : player.transform.position;
            Vector3 chest = head - Vector3.up * 0.3f * scale;
            Vector3 feet = chest;
            if (player.bodyCollider != null) feet.y = player.bodyCollider.bounds.min.y + 0.3f * scale;

            float speed = _flying ? _flySpeed * Mathf.Max(0.35f, Mathf.Abs(_forward)) : Mathf.Max(_bodySpeed, _forward * _speed);
            float look = Mathf.Clamp(0.9f + speed * 0.55f, 1.2f, 5f) * scale;
            float radius = 0.28f * scale;

            float ahead = Clearance(player, chest, feet, _yaw, look, radius);
            if (ahead >= look)
            {
                _avoidState = "clear";
                return;
            }

            if (_flying)
            {
                // Over it rather than around it.
                _avoidClimb = true;
                _avoidState = "climbing over something";
                if (ahead < look * 0.4f) _turn = Mathf.Clamp(_turn + (_random.NextDouble() < 0.5 ? -0.5f : 0.5f), -1f, 1f);
                return;
            }

            // Where it is really trying to get to (its path, the spot it explores, away from
            // the tagger), else where the brain is turning; then the most open way nearest to it.
            float goalYaw;
            float wanted = GoalYaw(head, out goalYaw) ? Mathf.Clamp(Mathf.DeltaAngle(_yaw, goalYaw), -150f, 150f) : _turn * 35f;
            bool keepSide = Time.unscaledTime < _dodgeUntil;
            float bestOffset = 0f, bestScore = float.MinValue, bestClear = ahead;
            for (int i = 1; i <= 10; i++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float offset = side * i * 15f;
                    float clear = Clearance(player, chest, feet, _yaw + offset, look, radius);
                    float score = clear / look * 2f - Mathf.Abs(Mathf.DeltaAngle(offset, wanted)) / 180f;
                    // Keep going round the side it already picked (no dithering left-right-left).
                    if (keepSide && Mathf.Sign(offset) == _dodgeSide) score += 0.35f;
                    if (score > bestScore) { bestScore = score; bestOffset = offset; bestClear = clear; }
                }
                if (bestClear >= look && i >= 2) break;   // found a fully open way close by
            }

            _dodgeSide = Mathf.Sign(bestOffset);
            _dodgeUntil = Time.unscaledTime + 0.8f;
            float tight = Mathf.Clamp01(ahead / look);
            _turn = Mathf.Sign(bestOffset) * Mathf.Clamp(Mathf.Abs(bestOffset) / 45f, 0.45f, 1f);
            _forward = Mathf.Min(_forward, 0.15f + 0.85f * tight);
            if (bestClear < look * 0.5f) _forward = Mathf.Min(_forward, 0.1f);   // boxed in: mostly turn on the spot
            _avoidState = "steering " + (bestOffset > 0f ? "right " : "left ") + Mathf.RoundToInt(Mathf.Abs(bestOffset)) + "° around something " +
                          ahead.ToString("0.0") + " m ahead";
        }

        /// <summary>How far a body-sized probe gets in that direction (chest and feet), up to <paramref name="look"/>.</summary>
        private float Clearance(GTPlayer player, Vector3 chest, Vector3 feet, float yaw, float look, float radius)
        {
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            return Mathf.Min(Probe(player, chest, dir, look, radius), Probe(player, feet, dir, look, radius, true));
        }

        private float Probe(GTPlayer player, Vector3 from, Vector3 dir, float look, float radius, bool low = false)
        {
            int count = Physics.SphereCastNonAlloc(from, radius, dir, _castHits, look,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = look;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _castHits[i];
                if (hit.collider == null || hit.distance <= 0f) continue;   // started inside: ourselves
                Transform t = hit.collider.transform;
                if (t.IsChildOf(player.transform)) continue;
                if (hit.collider.GetComponentInParent<VRRig>() != null) continue;
                // Near the feet, ground you can walk up is not in the way.
                if (low && Vector3.Dot(hit.normal, Vector3.up) > 0.6f) continue;
                if (hit.distance < nearest) nearest = hit.distance;
            }
            return nearest;
        }

        // ====================================================================
        // Sight lines (only you see them)
        // ====================================================================

        private void UpdateSight(GTPlayer player)
        {
            if (!_showSight)
            {
                ClearSight();
                return;
            }
            if (_lineMaterial == null)
            {
                // Same as the gun beam: shaders that take the line's own colour.
                Shader shader = Shader.Find("GUI/Text Shader") ?? Shader.Find("Hidden/Internal-Colored") ??
                                Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
                _lineMaterial = new Material(shader) { name = "Nonsense Fly Sight" };
            }
            while (_sightRays.Count < Sectors) _sightRays.Add(NewLine("NonsenseFly_Ray" + _sightRays.Count, 0.012f));
            if (_targetLine == null) _targetLine = NewLine("NonsenseFly_Target", 0.02f);
            if (_headingLine == null) _headingLine = NewLine("NonsenseFly_Heading", 0.03f);

            Transform headT = GorillaHead;
            Vector3 eye = (headT != null ? headT.position : player.transform.position) - Vector3.up * 0.15f;
            Color seen = _chase ? new Color(0.2f, 0.9f, 1f) : new Color(1f, 0.25f, 0.2f);
            for (int s = 0; s < Sectors; s++)
            {
                Vector3 dir = Quaternion.Euler(0f, _yaw + s * 45f, 0f) * Vector3.forward;
                float strength = Mathf.Clamp01(_size[s] * 2.5f + _loom[s]);
                float length = 0.8f + 2.2f * strength;
                if (_wall[s] > 0f) length = Mathf.Min(length, Mathf.Max(0.3f, (1f - _wall[s]) * 4f));
                Color c = Color.Lerp(new Color(0.6f, 0.6f, 0.6f, 0.35f), seen, strength);
                if (_wall[s] > 0.6f && strength < 0.2f) c = new Color(1f, 0.85f, 0.2f, 0.8f);
                SetLine(_sightRays[s], eye, eye + dir * length, c);
            }

            bool focused = GoingToSomeone;
            _targetLine.enabled = focused;
            if (focused)
            {
                // Through the spot it is heading for, then on to them: the path it plans.
                bool via = _hasNav && (_navPoint - _target.transform.position).sqrMagnitude > 0.25f;
                _targetLine.positionCount = via ? 3 : 2;
                _targetLine.SetPosition(0, eye);
                if (via) _targetLine.SetPosition(1, _navPoint);
                _targetLine.SetPosition(via ? 2 : 1, _target.transform.position);
                _targetLine.startColor = _targetLine.endColor = _ghosting ? new Color(0.7f, 0.4f, 1f, 0.9f) : new Color(1f, 0.9f, 0.2f, 0.9f);
            }

            Vector3 heading = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
            SetLine(_headingLine, eye - Vector3.up * 0.25f, eye - Vector3.up * 0.25f + heading * (0.6f + Mathf.Abs(_forward)), Color.white);
        }

        private LineRenderer NewLine(string name, float width)
        {
            var go = new GameObject(name);
            if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = _lineMaterial;
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.startWidth = line.endWidth = width;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private static void SetLine(LineRenderer line, Vector3 a, Vector3 b, Color color)
        {
            line.enabled = true;
            line.SetPosition(0, a);
            line.SetPosition(1, b);
            line.startColor = line.endColor = color;
        }

        private void ClearSight()
        {
            foreach (LineRenderer line in _sightRays) if (line != null) Object.Destroy(line.gameObject);
            _sightRays.Clear();
            if (_targetLine != null) Object.Destroy(_targetLine.gameObject);
            if (_headingLine != null) Object.Destroy(_headingLine.gameObject);
            _targetLine = _headingLine = null;
        }

        // ====================================================================
        // Stats
        // ====================================================================

        private static readonly string[] SectorNames = { "front", "front-right", "right", "back-right", "back", "back-left", "left", "front-left" };

        /// <summary>Who it is focused on (or the scariest thing it sees), how far and where.</summary>
        private string LookingText()
        {
            if (!Enabled) return "-";
            Transform headT = GorillaHead;
            if (headT == null) return "-";
            VRRig focus = _target != null && _target.gameObject.activeInHierarchy && _chase ? _target : null;
            if (focus != null)
            {
                Vector3 to = focus.transform.position - headT.position;
                float angle = Mathf.DeltaAngle(_yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                string name = focus.Creator != null ? PlayerActions.SafeName(focus.Creator) : "a player";
                return name + " · " + to.magnitude.ToString("0.0") + " m · " +
                       (Mathf.Abs(angle) < 10f ? "dead ahead" : Mathf.Abs(Mathf.RoundToInt(angle)) + "° " + (angle > 0f ? "right" : "left")) +
                       (to.y > 1.2f ? " · above" : to.y < -1.2f ? " · below" : string.Empty);
            }
            int best = -1;
            float strongest = 0.02f;
            for (int s = 0; s < Sectors; s++)
            {
                float v = _size[s] + _loom[s];
                if (v > strongest) { strongest = v; best = s; }
            }
            if (best < 0) return "nothing (no " + (_chase ? "targets" : "threats") + " in sight)";
            return (_chase ? "target " : "threat ") + SectorNames[best] + " · size " + Mathf.RoundToInt(_size[best] * 100f) +
                   "% · looming " + Mathf.RoundToInt(_loom[best] * 100f) + "%";
        }

        /// <summary>What the brain told the body this moment.</summary>
        private string CommandsText()
        {
            if (!Enabled) return "-";
            string turn = Mathf.Abs(_turn) < 0.08f ? "straight" : (_turn > 0f ? "right " : "left ") + Mathf.RoundToInt(Mathf.Abs(_turn) * 100f) + "%";
            string walk = _forward < -0.05f ? "back " + Mathf.RoundToInt(-_forward * 100f) + "%" : "walk " + Mathf.RoundToInt(_forward * 100f) + "%";
            return (_flying ? "FLYING · " : string.Empty) + walk + " · turn " + turn + (_jumpNow ? " · JUMP" : string.Empty) +
                   " · " + _bodySpeed.ToString("0.0") + " m/s" + (_grounded ? "" : " · airborne") +
                   " · path: " + _avoidState +
                   (_stuckTotal > 0 ? " · got stuck " + _stuckTotal + "x" : string.Empty);
        }
    }
}
