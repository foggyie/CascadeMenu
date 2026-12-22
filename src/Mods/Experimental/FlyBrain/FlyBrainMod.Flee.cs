using System.Collections.Generic;
using GorillaLocomotion;
using UnityEngine;

namespace NonsenseMenu.Mods.Experimental
{
    /// <summary>
    /// Gorilla helpers for tag (helper brain only, never "Real fly brain only"):
    /// running away from whoever is "it" in a direction that is actually open,
    /// panicking when cornered, chasing hard when it is "it", and spotting when
    /// it is going round in circles so it can get itself out.
    /// </summary>
    public sealed partial class FlyBrainMod
    {
        // Threats (updated by Think): the flat direction away from them and the closest one.
        private Vector3 _away;
        private float _threatDistance = 999f;
        private string _runState = "-";

        // Going in circles: where it was over the last few seconds.
        private readonly List<Vector3> _recent = new List<Vector3>();
        private float _nextRecent;

        /// <summary>Should it be running from someone right now?</summary>
        private bool RunningAway
        {
            get
            {
                if (Pure || _threatDistance > 25f) return false;
                if (_mood == 0) return _mind == Mind.Flee;
                return _mood == 2 || (_mood == 1 && !_iAmIt);
            }
        }

        /// <summary>
        /// Who is dangerous and which way is away from them. In a tag game: whoever
        /// is "it" (nobody, if we are it). Outside tag games nobody is, unless the
        /// goal is "Always run away", then everyone is.
        /// </summary>
        private void UpdateThreats(GorillaTagManager game, List<VRRig> rigs, Vector3 me)
        {
            _away = Vector3.zero;
            _threatDistance = 999f;
            if (_iAmIt && game != null) return;
            foreach (VRRig rig in rigs)
            {
                if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                bool threat = game != null ? IsIt(game, rig) : _mood == 2;
                if (!threat) continue;
                Vector3 from = me - rig.transform.position;
                from.y = 0f;
                float d = from.magnitude;
                if (d < 0.05f || d > 40f) continue;
                _threatDistance = Mathf.Min(_threatDistance, d);
                // Closer ones push much harder.
                _away += from / (d * d);
            }
            _away.y = 0f;
            if (_away.sqrMagnitude > 0.000001f) _away.Normalize();
        }

        /// <summary>
        /// Runs from the threat: of 16 directions, the one that is most "away"
        /// and still open, sprinting the closer they are. Boxed in with them
        /// close: panics, jumping out toward the most open side.
        /// </summary>
        private void RunAway(GTPlayer player)
        {
            if (!RunningAway || _away.sqrMagnitude < 0.5f)
            {
                _runState = "-";
                return;
            }
            float scale = Mathf.Max(0.05f, player.scale);
            Transform headT = GorillaHead;
            Vector3 head = headT != null ? headT.position : player.transform.position;
            Vector3 chest = head - Vector3.up * 0.3f * scale;
            Vector3 feet = chest;
            if (player.bodyCollider != null) feet.y = player.bodyCollider.bounds.min.y + 0.3f * scale;
            float look = 4f * scale;
            float radius = 0.28f * scale;

            float bestYaw = _yaw, bestScore = float.MinValue, bestClear = 0f;
            for (int i = 0; i < 16; i++)
            {
                float yaw = i * 22.5f;
                Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                float clear = Clearance(player, chest, feet, yaw, look, radius);
                // Mostly away, but an open way beats a wall; small bias to keep its current heading.
                float score = Vector3.Dot(dir, _away) * 1.2f + clear / look * 1.0f
                              - Mathf.Abs(Mathf.DeltaAngle(_yaw, yaw)) / 180f * 0.25f;
                // Don't run back to where it got tagged or stuck before.
                Cell known = CellAt(head + dir * 6f * scale, false);
                if (known != null) score -= known.Danger * 0.5f + known.Stuck * 0.4f;
                if (score > bestScore) { bestScore = score; bestYaw = yaw; bestClear = clear; }
            }

            float urgency = Mathf.Clamp01((14f - _threatDistance) / 11f);
            float angle = Mathf.DeltaAngle(_yaw, bestYaw);
            float runTurn = Mathf.Clamp(angle / 40f, -1f, 1f);
            _turn = Mathf.Lerp(_turn, runTurn, 0.85f);
            float facing = Mathf.Clamp01(1f - Mathf.Abs(angle) / 120f);
            _forward = Mathf.Max(_forward, (0.55f + 0.45f * urgency) * (0.4f + 0.6f * facing));

            bool cornered = bestClear < 1.2f * scale && _threatDistance < 4f;
            if (cornered)
            {
                // Panic: spin to the most open side and jump for it.
                _yaw = Mathf.Repeat(_yaw + Mathf.Clamp(angle, -60f, 60f), 360f);
                _jumpNow = true;
                _fear = 1f;
                _runState = "cornered! panicking and jumping out";
            }
            else
            {
                // Jumping slows a gorilla on the ground: only the giant-fiber jump when they're right there.
                if (_threatDistance > 5f) _jumpNow = false;
                _runState = (urgency > 0.7f ? "sprinting away from " : "running from ") + "the tagger, " +
                            _threatDistance.ToString("0") + " m behind";
            }
        }

        /// <summary>
        /// Chasing: always heads for the target even with Smart path off, and lunges
        /// (full speed and a jump) when they are within reach and it is "it".
        /// </summary>
        private void Pursue(GTPlayer player)
        {
            if (Pure || !GoingToSomeone) return;
            Vector3 me = player.headCollider != null ? player.headCollider.transform.position : player.transform.position;
            Vector3 to = _target.transform.position - me;
            if (!_hasNav) SteerTo(me, _target.transform.position, 0.65f);
            if (_iAmIt || _mood == 3 || _mind == Mind.Chase)
            {
                float flat = new Vector2(to.x, to.z).magnitude;
                float facing = Vector3.Dot(new Vector3(to.x, 0f, to.z).normalized, Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward);
                if (facing > 0.5f) _forward = Mathf.Max(_forward, 1f);   // hunting: full speed once lined up
                if (flat < 2.4f && facing > 0.7f && Mathf.Abs(to.y) < 1.5f)
                {
                    _jumpNow = true;                                      // lunge to tag
                    _runState = "lunging at them";
                    return;
                }
                _runState = "hunting, " + flat.ToString("0") + " m away";
            }
        }

        /// <summary>
        /// Going round in circles: if it wanted to move the whole time but has
        /// stayed inside a small circle for 6 seconds, it counts as stuck even if
        /// it never stopped moving.
        /// </summary>
        private bool Circling(Vector3 here, bool wantsToMove, float now)
        {
            if (!wantsToMove)
            {
                _recent.Clear();
                return false;
            }
            if (now < _nextRecent) return false;
            _nextRecent = now + 0.5f;
            _recent.Add(here);
            if (_recent.Count > 12) _recent.RemoveAt(0);
            if (_recent.Count < 12) return false;
            Vector3 middle = Vector3.zero;
            foreach (Vector3 p in _recent) middle += p;
            middle /= _recent.Count;
            float spread = 0f;
            foreach (Vector3 p in _recent) spread = Mathf.Max(spread, Vector3.Distance(p, middle));
            if (spread > 1.6f) return false;
            _recent.Clear();
            return true;
        }

        /// <summary>The way out: the most open of its 8 eye directions (toward the target when chasing, away from the threat when running).</summary>
        private float OpenestYaw(Vector3 me)
        {
            float bestYaw = _yaw + 180f, bestScore = float.MinValue;
            Vector3 goal = Vector3.zero;
            if (GoingToSomeone) { goal = _target.transform.position - me; goal.y = 0f; goal.Normalize(); }
            else if (RunningAway) goal = _away;
            for (int s = 1; s < Sectors; s++)   // not straight ahead: that's what it is stuck on
            {
                float yaw = _yaw + s * 45f;
                Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                float score = (1f - _wall[s]) * 2f + Vector3.Dot(dir, goal) * 0.8f + (float)_random.NextDouble() * 0.3f;
                if (score > bestScore) { bestScore = score; bestYaw = yaw; }
            }
            return Mathf.Repeat(bestYaw, 360f);
        }

        private void ResetRunState()
        {
            _away = Vector3.zero;
            _threatDistance = 999f;
            _runState = "-";
            _recent.Clear();
        }
    }
}
