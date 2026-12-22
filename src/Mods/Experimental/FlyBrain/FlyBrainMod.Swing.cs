using NonsenseMenu.Mods.Core;
using GorillaLocomotion;
using UnityEngine;

namespace NonsenseMenu.Mods.Experimental
{
    /// <summary>
    /// Fly Brain Plays, getting around the trees like an ape:
    ///
    /// Swinging (brachiation): while it is on the move it looks for the
    /// underside of a branch (or any overhang) above and ahead of it, grabs it
    /// and swings under it like a pendulum, pumping toward where it wants to
    /// go. At the top of the forward swing it lets go and flies on; in the air
    /// it catches the next branch within reach, so it can go branch to branch
    /// without touching the ground.
    ///
    /// Leaping: when the ground ahead drops away (the edge of a branch, a
    /// treehouse, a cliff), it looks across the gap for somewhere to land
    /// (another tree, a branch, a ledge), works out the exact launch velocity to
    /// land there under gravity, checks the flight path is clear and jumps.
    ///
    /// Both head the way it's going: toward its path spot or target, else the
    /// way it is facing (wandering, fleeing).
    /// </summary>
    public sealed partial class FlyBrainMod
    {
        private bool _canSwing = true;
        private bool _canLeap = true;

        // Swinging
        private bool _swinging;
        private Vector3 _pivot;
        private float _ropeLength;
        private float _swingStarted;
        private float _nextGrab;
        private bool _leadLeft;
        private int _swingsInARow;

        // Leaping
        private bool _leaping;
        private float _leapUntil;
        private Vector3 _leapLanding;
        private float _nextLeapCheck;

        private string _treeState = "-";

        /// <summary>Where it wants to go, flat (path spot, target, or straight ahead).</summary>
        private Vector3 GoalDirection(Vector3 head)
        {
            Vector3 to = Vector3.zero;
            if (GoingToSomeone) to = (_hasNav ? _navPoint : _target.transform.position) - head;
            to.y = 0f;
            if (to.sqrMagnitude < 0.04f) to = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
            return to.normalized;
        }

        /// <summary>Decides to grab a branch or leap a gap (runs with the brain, 30 times a second).</summary>
        private void TreeTravel(GTPlayer player)
        {
            float now = Time.unscaledTime;
            if (_leaping && (now > _leapUntil || (_grounded && now > _leapUntil - 0.25f)))
            {
                _leaping = false;
                _treeState = "landed";
            }
            if (_ghosting || _climbing || _mind == Mind.Rest || (_flying && !_swinging))
            {
                if (_swinging) LetGo(player, false);
                return;
            }
            bool going = _forward > 0.25f || _leaping || (!_grounded && _swingsInARow > 0);
            if (!going) return;

            float scale = Mathf.Max(0.05f, player.scale);
            Transform headT = GorillaHead;
            Vector3 head = headT != null ? headT.position : player.transform.position;
            Vector3 goal = GoalDirection(head);

            // Grab a branch: when moving on the ground, or mid-air after a swing or leap.
            if (_canSwing && !_swinging && now >= _nextGrab)
            {
                Vector3 grab;
                if (FindBranch(head, goal, scale, !_grounded, out grab))
                {
                    _swinging = true;
                    _pivot = grab;
                    _ropeLength = Mathf.Clamp(Vector3.Distance(head, grab), 0.9f * scale, 2.6f * scale);
                    _swingStarted = now;
                    _leadLeft = !_leadLeft;
                    _leaping = false;
                    _treeState = _swingsInARow > 0 ? "caught the next branch" : "grabbed a branch";
                    return;
                }
            }

            // Leap a gap.
            if (_canLeap && !_swinging && !_leaping && _grounded && now >= _nextLeapCheck)
            {
                _nextLeapCheck = now + 0.3f;
                TryLeap(player, head, goal, scale);
            }
        }

        // ------------------------------------------------------------------
        // Branches
        // ------------------------------------------------------------------

        /// <summary>The underside of something overhead, ahead of it, within an arm's swing.</summary>
        private bool FindBranch(Vector3 head, Vector3 goal, float scale, bool inAir, out Vector3 grab)
        {
            grab = Vector3.zero;
            Vector3 right = Vector3.Cross(Vector3.up, goal);
            float best = float.MaxValue;
            float[] ahead = inAir ? new[] { 0.6f, 1.2f, 1.8f } : new[] { 0.4f, 1.0f, 1.6f };
            float[] sides = { 0f, -0.6f, 0.6f };
            foreach (float a in ahead)
            {
                foreach (float s in sides)
                {
                    Vector3 from = head + (goal * a + right * s) * scale;
                    RaycastHit hit;
                    if (!Physics.Raycast(from, Vector3.up, out hit, 2.4f * scale, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        continue;
                    if (hit.normal.y > -0.3f) continue;                                     // not an underside
                    if (hit.collider.GetComponentInParent<VRRig>() != null) continue;
                    float above = hit.point.y - head.y;
                    if (above < 0.5f * scale) continue;                                    // too low to swing under
                    // Room to swing: open air in front, under the branch.
                    if (Physics.SphereCast(head, 0.25f * scale, goal, out RaycastHit block, 1.2f * scale,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && block.collider.GetComponentInParent<VRRig>() == null)
                        continue;
                    // Prefer ahead, centred, around 1.3 m up.
                    float score = Mathf.Abs(s) + Mathf.Abs(above - 1.3f * scale) - a * 0.4f;
                    if (score < best) { best = score; grab = hit.point; }
                }
            }
            return best < float.MaxValue;
        }

        /// <summary>
        /// Swinging under the branch: a pendulum on a rope of fixed length,
        /// pumped toward the goal; lets go at the top of the forward swing.
        /// Returns true while hanging (the walking code rests).
        /// </summary>
        private bool Swing(GTPlayer player, Rigidbody body, float dt)
        {
            if (!_swinging) return false;
            float now = Time.unscaledTime;
            float scale = Mathf.Max(0.05f, player.scale);
            Transform headT = GorillaHead;
            Vector3 head = headT != null ? headT.position : player.transform.position;
            Vector3 goal = GoalDirection(head);

            Vector3 r = head - _pivot;
            float distance = r.magnitude;
            if (distance < 0.01f || distance > _ropeLength * 2.2f) { LetGo(player, false); return false; }
            Vector3 dir = r / distance;

            Vector3 v = body.linearVelocity;
            // The rope: no moving away from (or into) the branch, and pull back to the rope's length.
            v -= Vector3.Dot(v, dir) * dir;
            v -= dir * ((distance - _ropeLength) * 10f * dt * 6f);
            // Pump toward the goal along the swing.
            Vector3 tangent = Vector3.ProjectOnPlane(goal, dir);
            if (tangent.sqrMagnitude > 0.001f) v += tangent.normalized * (7f * scale * dt);
            body.linearVelocity = v;
            _yaw = Mathf.MoveTowardsAngle(_yaw, Mathf.Atan2(goal.x, goal.z) * Mathf.Rad2Deg, _turnSpeed * dt);

            // Let go at the top of the forward swing (past the branch, still rising), or after a while.
            Vector3 flat = r;
            flat.y = 0f;
            bool pastBranch = Vector3.Dot(flat, goal) > _ropeLength * 0.35f;
            bool rising = v.y > 0.4f * scale;
            bool fast = v.magnitude > 3f * scale;
            if ((pastBranch && rising && fast) || now - _swingStarted > 2.6f) LetGo(player, true);
            return true;
        }

        private void LetGo(GTPlayer player, bool fling)
        {
            if (!_swinging) return;
            _swinging = false;
            _nextGrab = Time.unscaledTime + 0.35f;
            if (fling)
            {
                Rigidbody body = player != null ? player.playerRigidBody : null;
                if (body != null)
                {
                    float scale = Mathf.Max(0.05f, player.scale);
                    Transform headT = GorillaHead;
                    Vector3 goal = GoalDirection(headT != null ? headT.position : player.transform.position);
                    body.linearVelocity += goal * (1.8f * scale) + Vector3.up * (1.2f * scale);
                }
                _swingsInARow++;
                _treeState = "let go, flying to the next one";
            }
            else
            {
                _swingsInARow = 0;
            }
        }

        // ------------------------------------------------------------------
        // Leaping
        // ------------------------------------------------------------------

        private void TryLeap(GTPlayer player, Vector3 head, Vector3 goal, float scale)
        {
            Vector3 feet = head - Vector3.up * 0.8f * scale;
            if (player.bodyCollider != null) feet.y = player.bodyCollider.bounds.min.y;

            // Is there a drop just ahead?
            Vector3 edge = feet + goal * (1.1f * scale) + Vector3.up * 0.3f * scale;
            RaycastHit below;
            bool floor = Physics.Raycast(edge, Vector3.down, out below, 2.8f * scale, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (floor) return;   // ground continues: just walk

            // Look across the gap for somewhere to land, nearest first, a little left/right too.
            Vector3 gravity = Physics.gravity;
            for (int d = 2; d <= 11; d++)
            {
                foreach (float turn in new[] { 0f, -20f, 20f })
                {
                    Vector3 dir = Quaternion.Euler(0f, turn, 0f) * goal;
                    Vector3 probe = feet + dir * (d * scale) + Vector3.up * 3f * scale;
                    RaycastHit land;
                    if (!Physics.Raycast(probe, Vector3.down, out land, 9f * scale, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        continue;
                    if (land.normal.y < 0.65f || land.collider.GetComponentInParent<VRRig>() != null) continue;
                    float rise = land.point.y - feet.y;
                    if (rise > 2.2f * scale || rise < -5f * scale) continue;

                    // Launch velocity to land there in time T: v = Δ/T - g·T/2.
                    Vector3 delta = land.point + Vector3.up * 0.1f * scale - feet;
                    float horizontal = new Vector2(delta.x, delta.z).magnitude;
                    float time = Mathf.Clamp(horizontal / (6f * scale), 0.45f, 1.2f);
                    Vector3 launch = delta / time - gravity * (time * 0.5f);
                    if (launch.magnitude > 15f * scale) continue;
                    if (!ArcClear(head, launch, gravity, time, scale)) continue;

                    Rigidbody body = player.playerRigidBody;
                    if (body == null) return;
                    body.linearVelocity = launch;
                    _leaping = true;
                    _leapUntil = Time.unscaledTime + time + 0.35f;
                    _leapLanding = land.point;
                    _yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    _treeState = "leaping " + horizontal.ToString("0.0") + " m across a gap";
                    return;
                }
            }
            _treeState = "edge ahead, nowhere to land";
        }

        /// <summary>The flight path (sampled along the arc) doesn't hit anything.</summary>
        private static bool ArcClear(Vector3 start, Vector3 launch, Vector3 gravity, float time, float scale)
        {
            Vector3 previous = start;
            const int steps = 8;
            for (int i = 1; i <= steps; i++)
            {
                float t = time * i / steps;
                Vector3 p = start + launch * t + gravity * (0.5f * t * t);
                Vector3 seg = p - previous;
                if (i < steps && Physics.SphereCast(previous, 0.22f * scale, seg.normalized, out RaycastHit hit, seg.magnitude,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<VRRig>() == null)
                    return false;
                previous = p;
            }
            return true;
        }

        // ------------------------------------------------------------------
        // Arms
        // ------------------------------------------------------------------

        /// <summary>Hanging: lead hand on the branch, the other reaching ahead for the next one.</summary>
        private void SwingArms(Vector3 head, float scale)
        {
            Vector3 goal = GoalDirection(head);
            Arm lead = _leadLeft ? _leftArm : _rightArm;
            Arm other = _leadLeft ? _rightArm : _leftArm;
            Pose(lead, _pivot - Vector3.up * 0.04f * scale, goal, Vector3.down);
            Vector3 reach = head + Vector3.up * 0.6f * scale + goal * 0.6f * scale + Vector3.Cross(Vector3.up, goal) * ((_leadLeft ? 0.25f : -0.25f) * scale);
            Pose(other, reach, goal, Vector3.down);
            lead.HasPlant = other.HasPlant = false;
        }

        /// <summary>In a leap: both arms stretched forward toward the landing.</summary>
        private void LeapArms(Vector3 head, float scale)
        {
            Vector3 to = _leapLanding - head;
            Vector3 goal = new Vector3(to.x, 0f, to.z).sqrMagnitude > 0.01f ? new Vector3(to.x, 0f, to.z).normalized : GoalDirection(head);
            Vector3 right = Vector3.Cross(Vector3.up, goal);
            foreach (Arm arm in Both())
            {
                float side = arm.Left ? -1f : 1f;
                Vector3 p = head + goal * (0.6f * scale) + right * (side * 0.3f * scale) + Vector3.up * (0.1f * scale);
                Pose(arm, p, goal, Vector3.up);
                arm.HasPlant = false;
            }
        }

        private string TreeText()
        {
            if (!Enabled) return "-";
            string now = _swinging ? "swinging" : _leaping ? "leaping" : "on foot";
            return now + " · " + _treeState + (_swingsInARow > 1 ? " · " + _swingsInARow + " branches in a row" : string.Empty);
        }
    }
}
