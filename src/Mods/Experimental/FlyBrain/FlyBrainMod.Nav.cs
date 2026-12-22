using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Movement;
using GorillaLocomotion;
using UnityEngine;

namespace NonsenseMenu.Mods.Experimental
{
    /// <summary>
    /// Fly Brain Plays, getting places:
    ///
    /// Path finding to players (when it's going to someone):
    /// 1. Direct: a body-sized path straight to where they will be (it leads a
    ///    moving target) is clear, so go straight there.
    /// 2. Their trail: it remembers where they walked for the last ~30 s; the
    ///    newest spot of that trail it can reach in a straight line is a place
    ///    a gorilla could get to, so it follows their footsteps.
    /// 3. Detour: tries spots around itself (16 directions, 3 distances) and
    ///    picks the reachable one that gets it closest to them.
    /// 4. Over it: a climbable wall or tree in the way gets climbed; else it
    ///    flies; else (if allowed) it noclips straight through.
    /// The spot it is heading for is shown to the brain as the thing to chase,
    /// so the fly's own steering follows the path too.
    ///
    /// Climbing like a gorilla: walking into a steep surface (wall, tree
    /// trunk, cliff) on its way it goes up it hand over hand, sliding toward
    /// the side its goal is on, and pulls itself up and over the top. Going to
    /// someone higher up, it keeps climbing until it is level with them.
    ///
    /// Noclip: "When blocked" ghosts straight through walls only when no path
    /// works; "Always" ghosts straight at whoever it goes to. While ghosting it
    /// flies (without colliders gravity would drop it through the floor), and
    /// it only turns collisions back on once its body is out in the open.
    /// </summary>
    public sealed partial class FlyBrainMod
    {
        private static readonly string[] NoclipNames = { "Off", "When no path works", "Always when going to someone" };

        private bool _smartPath = true;
        private bool _canClimb = true;
        private float _climbSpeed = 2.6f;
        private int _noclipMode = 1;

        // Path
        private readonly List<Vector3> _trail = new List<Vector3>();
        private VRRig _trailOf;
        private float _nextTrail;
        private Vector3 _navPoint;
        private bool _hasNav;
        private string _navMode = "-";
        private float _nextPlan;
        private float _blockedSince = -1f;

        // Climbing
        private bool _climbing;
        private float _mantleUntil;
        private Vector3 _wallNormal = Vector3.back;
        private Vector3 _wallPoint;

        // Noclip
        private bool _ghosting;
        private bool _weTurnedNoclipOn;

        // ====================================================================
        // Path finding
        // ====================================================================

        private bool GoingToSomeone
        {
            get { return _target != null && _target.gameObject.activeInHierarchy && _chase && (_mood == 0 || _mood == 3 || (_mood == 1 && _iAmIt)); }
        }

        /// <summary>Plans the way to the target and steers along it (runs after the brain has spoken).</summary>
        private void Navigate(GTPlayer player)
        {
            // Fixed goals don't run the mind's landing rules: land when the flight time is up.
            if (_mood != 0 && _flying && Time.unscaledTime > _flyUntil) _flying = false;

            if (!GoingToSomeone)
            {
                _hasNav = false;
                _navMode = "-";
                _blockedSince = -1f;
                _trail.Clear();
                _trailOf = null;
                UpdateGhost(player, false);
                return;
            }

            float now = Time.unscaledTime;
            Vector3 target = _target.transform.position;

            // Remember where they go (only spots on or near the ground: places a gorilla can stand).
            if (_trailOf != _target) { _trail.Clear(); _trailOf = _target; }
            if (now >= _nextTrail)
            {
                _nextTrail = now + 0.4f;
                if (_trail.Count == 0 || (_trail[_trail.Count - 1] - target).sqrMagnitude > 0.5f * 0.5f)
                {
                    if (Physics.Raycast(target, Vector3.down, 2.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        _trail.Add(target);
                    if (_trail.Count > 80) _trail.RemoveAt(0);
                }
            }

            Transform headT = GorillaHead;
            Vector3 head = headT != null ? headT.position : player.transform.position;
            float scale = Mathf.Max(0.05f, player.scale);
            Vector3 chest = head - Vector3.up * 0.3f * scale;
            Vector3 feet = chest;
            if (player.bodyCollider != null) feet.y = player.bodyCollider.bounds.min.y + 0.3f * scale;
            float radius = 0.25f * scale;

            // Noclip "Always": straight through everything.
            if (_noclipMode == 2 && Vector3.Distance(head, target) > 1.6f * scale)
            {
                _navPoint = target;
                _hasNav = true;
                _navMode = "noclip straight at them";
                UpdateGhost(player, true);
                SteerTo(head, _navPoint, 1f);
                return;
            }

            if (now >= _nextPlan || !_hasNav)
            {
                _nextPlan = now + 0.25f;
                Plan(player, head, chest, feet, radius, target, scale);
            }

            // Noclip "When no path works": after 2.5 s without a way, ghost through.
            bool blocked = _navMode == "no way found";
            if (blocked && _blockedSince < 0f) _blockedSince = now;
            if (!blocked && !_ghosting) _blockedSince = -1f;
            bool ghost = _noclipMode == 1 && ((blocked && now - _blockedSince > 2.5f) || (_ghosting && Vector3.Distance(head, target) > 1.6f * scale));
            if (ghost) { _navPoint = target; _navMode = "noclip through (no path)"; }
            UpdateGhost(player, ghost);

            if (_hasNav) SteerTo(head, _navPoint, _ghosting ? 1f : 0.75f);
        }

        private void Plan(GTPlayer player, Vector3 head, Vector3 chest, Vector3 feet, float radius, Vector3 target, float scale)
        {
            // Lead a moving target a little (their trail gives their velocity).
            Vector3 aim = target;
            if (_trail.Count >= 2)
            {
                Vector3 velocity = (_trail[_trail.Count - 1] - _trail[_trail.Count - 2]) / 0.4f;
                velocity.y = 0f;
                float eta = Mathf.Min(1f, Vector3.Distance(head, target) / Mathf.Max(1f, _speed));
                aim += Vector3.ClampMagnitude(velocity, 8f) * eta;
            }

            // 1. Straight there.
            if (Reachable(player, chest, feet, radius, aim) || Reachable(player, chest, feet, radius, target))
            {
                Set(Reachable(player, chest, feet, radius, aim) ? aim : target, "straight at them");
                return;
            }

            // 2. Their footsteps: the newest reachable spot of their trail.
            for (int i = _trail.Count - 1; i >= 0; i--)
            {
                if ((_trail[i] - head).sqrMagnitude < 1f) break;   // already there
                if (Reachable(player, chest, feet, radius, _trail[i]))
                {
                    Set(_trail[i], "following their trail (" + (_trail.Count - i) + " steps back)");
                    return;
                }
            }

            // 3. A detour spot around it that gets closer and can see them.
            float best = float.MaxValue;
            Vector3 bestSpot = Vector3.zero;
            float here = Vector3.Distance(head, target);
            for (int a = 0; a < 16; a++)
            {
                Vector3 dir = Quaternion.Euler(0f, a * 22.5f, 0f) * Vector3.forward;
                for (int d = 1; d <= 3; d++)
                {
                    float reach = d * 3f * scale;
                    float clear = Mathf.Min(Probe(player, chest, dir, reach, radius), Probe(player, feet, dir, reach, radius, true));
                    if (clear < reach * 0.95f) break;   // blocked: further out in this direction won't be reachable
                    Vector3 spot = chest + dir * reach;
                    float score = Vector3.Distance(spot, target);
                    if (Physics.Linecast(spot, target, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) score += 6f;  // can't see them from there
                    if (score < best) { best = score; bestSpot = spot; }
                }
            }
            if (best < here - 0.5f)
            {
                Set(bestSpot, "detour around something");
                return;
            }

            // 4. Over it (climb), up (fly) or nothing works.
            if (_canClimb && !_flying)
            {
                Set(target, "climbing toward them");
                return;
            }
            if (_canFly && _energy > 0.25f)
            {
                _flying = true;
                _flyUntil = Time.unscaledTime + 3f;
                Set(target, "flying over");
                return;
            }
            Set(target, "no way found");
        }

        private void Set(Vector3 point, string mode)
        {
            _navPoint = point;
            _hasNav = true;
            _navMode = mode;
        }

        /// <summary>A body could go there in a straight line (chest and feet both clear).</summary>
        private bool Reachable(GTPlayer player, Vector3 chest, Vector3 feet, float radius, Vector3 point)
        {
            Vector3 flat = point - chest;
            flat.y = 0f;
            float distance = flat.magnitude;
            if (distance < 0.3f) return Mathf.Abs(point.y - chest.y) < 2f;
            // Big height differences need climbing or flying.
            if (point.y - chest.y > 1.8f) return false;
            Vector3 dir = flat / distance;
            return Probe(player, chest, dir, distance, radius) >= distance * 0.98f &&
                   Probe(player, feet, dir, distance, radius, true) >= distance * 0.98f;
        }

        /// <summary>Turns toward a point (mostly path, a little of the brain's own turn).</summary>
        private void SteerTo(Vector3 from, Vector3 point, float weight)
        {
            Vector3 to = point - from;
            if (new Vector2(to.x, to.z).sqrMagnitude < 0.01f) return;
            float angle = Mathf.DeltaAngle(_yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
            float navTurn = Mathf.Clamp(angle / 40f, -1f, 1f);
            _turn = Mathf.Lerp(_turn, navTurn, weight);
            float facing = Mathf.Clamp01(1f - Mathf.Abs(angle) / 120f);
            if (_mind != Mind.Rest) _forward = Mathf.Max(_forward, 0.35f + 0.65f * facing);
        }

        // ====================================================================
        // Climbing
        // ====================================================================

        /// <summary>
        /// Goes up a steep surface in front of it, hand over hand, and over the
        /// top. Returns true while it is climbing (the walking code then rests).
        /// </summary>
        private bool Climb(GTPlayer player, Rigidbody body, Vector3 heading, float dt)
        {
            _climbing = false;
            if (!_canClimb || _flying || _ghosting || _forward < 0.2f) return false;

            float now = Time.unscaledTime;
            float scale = Mathf.Max(0.05f, player.scale);
            Transform headT = GorillaHead;
            Vector3 head = headT != null ? headT.position : player.transform.position;
            Vector3 v = body.linearVelocity;

            if (now < _mantleUntil)
            {
                // Pull up and over the edge.
                body.linearVelocity = new Vector3(0f, Mathf.Max(v.y, _climbSpeed * 1.3f * scale), 0f) + heading * (2.2f * scale);
                _climbing = true;
                return true;
            }

            Vector3 chest = head - Vector3.up * 0.2f * scale;
            RaycastHit wall;
            if (!Physics.Raycast(chest, heading, out wall, 0.75f * scale, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                Mathf.Abs(wall.normal.y) > 0.6f || wall.collider.GetComponentInParent<VRRig>() != null)
                return false;

            // Only climb when it wants to go this way: a goal up there or beyond, or nowhere else to go.
            bool goalAbove = GoingToSomeone && _target.transform.position.y > head.y + 0.4f * scale;
            bool goalAhead = GoingToSomeone && Vector3.Dot((_target.transform.position - head).normalized, heading) > 0.3f;
            if (!goalAbove && !goalAhead && _mind != Mind.Flee && !(GoingToSomeone && _navMode.StartsWith("climbing"))) return false;

            bool overTop = !Physics.Raycast(head + Vector3.up * 0.35f * scale, heading, 0.9f * scale,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            // Going to someone above: once level with them, pull over toward them.
            if (overTop || (goalAbove == false && GoingToSomeone && head.y > _target.transform.position.y + 0.5f))
            {
                _mantleUntil = now + 0.4f;
                _climbing = true;
                return true;
            }

            _climbing = true;
            _wallNormal = wall.normal;
            _wallPoint = wall.point;
            // Up the wall, hugging it, sliding sideways toward the goal.
            Vector3 side = Vector3.zero;
            if (GoingToSomeone)
            {
                Vector3 along = Vector3.ProjectOnPlane(_target.transform.position - head, wall.normal);
                along.y = 0f;
                side = along.sqrMagnitude > 0.25f ? along.normalized * (_climbSpeed * 0.5f * scale) : Vector3.zero;
            }
            Vector3 hug = -wall.normal * (0.6f * scale);
            hug.y = 0f;
            body.linearVelocity = hug + side + Vector3.up * (_climbSpeed * scale);
            // Face the wall while climbing.
            _yaw = Mathf.MoveTowardsAngle(_yaw, Mathf.Atan2(-wall.normal.x, -wall.normal.z) * Mathf.Rad2Deg, _turnSpeed * dt);
            return true;
        }

        /// <summary>Hands on the wall, one reaching up past the other.</summary>
        private void ClimbArms(float dt, float scale)
        {
            _gait += dt * 2.2f;
            Vector3 up = Vector3.up;
            Vector3 right = Vector3.Cross(up, -_wallNormal).normalized;
            foreach (Arm arm in Both())
            {
                float sideSign = arm.Left ? -1f : 1f;
                float phase = Mathf.Repeat(_gait + (arm.Left ? 0f : 0.5f), 1f);
                // Reach high, then pull down as the body rises (hand over hand).
                float height = phase < 0.5f ? Mathf.Lerp(0.45f, -0.05f, phase * 2f) : Mathf.Lerp(-0.05f, 0.45f, (phase - 0.5f) * 2f);
                Vector3 p = _wallPoint + _wallNormal * (0.04f * scale) + right * (sideSign * 0.25f * scale) + up * (height * scale);
                Pose(arm, p, up, _wallNormal);
                arm.HasPlant = false;
            }
        }

        // ====================================================================
        // Noclip
        // ====================================================================

        private void UpdateGhost(GTPlayer player, bool want)
        {
            if (want && !_ghosting)
            {
                if (NoclipController.IsEnabled)
                {
                    _ghosting = true;   // already on (you turned it on): use it, leave it on after
                }
                else if (NoclipController.SetActive(true))
                {
                    _weTurnedNoclipOn = true;
                    _ghosting = true;
                }
            }
            else if (!want && _ghosting)
            {
                // Only solid again once out in the open (never stuck inside a wall).
                if (player != null && InsideSomething(player)) return;
                StopGhost();
            }
        }

        private void StopGhost()
        {
            if (_weTurnedNoclipOn) NoclipController.SetActive(false);
            _weTurnedNoclipOn = false;
            _ghosting = false;
        }

        private static bool InsideSomething(GTPlayer player)
        {
            float scale = Mathf.Max(0.05f, player.scale);
            Transform headT = GorillaHead;
            Vector3 head = headT != null ? headT.position : player.transform.position;
            Vector3 bottom = head - Vector3.up * 0.7f * scale;
            return Physics.CheckCapsule(bottom, head, 0.3f * scale, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Ghost flight: straight at the goal through anything, no gravity.</summary>
        private void Ghost(GTPlayer player, Rigidbody body, float dt)
        {
            Transform headT = GorillaHead;
            Vector3 head = headT != null ? headT.position : player.transform.position;
            Vector3 to = (_hasNav ? _navPoint : head) - head;
            Vector3 want;
            if (to.magnitude > 0.8f) want = to.normalized * _flySpeed;
            else want = InsideSomething(player) ? Vector3.up * 3f : Vector3.zero;   // arrived: float up out of anything
            body.linearVelocity = Vector3.MoveTowards(body.linearVelocity, want, 20f * dt);
            float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            if (new Vector2(to.x, to.z).sqrMagnitude > 0.01f) _yaw = Mathf.MoveTowardsAngle(_yaw, yaw, _turnSpeed * 2f * dt);
        }

        private string PathText()
        {
            if (!Enabled) return "-";
            if (!GoingToSomeone) return "not going to anyone";
            return _navMode + (_climbing ? " · climbing" : string.Empty) + (_ghosting ? " · noclip on" : string.Empty) +
                   (_trail.Count > 0 ? " · remembers " + _trail.Count + " of their steps" : string.Empty);
        }
    }
}
