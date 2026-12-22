using System.Collections.Generic;
using NonsenseMenu.Mods.Player;
using GorillaLocomotion;
using UnityEngine;

namespace NonsenseMenu.Mods.Experimental
{
    /// <summary>
    /// Memory and exploring (helper brain, Own mind only).
    ///
    /// The fly remembers the map as 4 m squares: where it has been and how
    /// often, spots where it got stuck, spots where it got tagged, and high
    /// lookouts. It remembers gorillas too: who it met, said hi to, and who
    /// tagged it. Exploring heads for the nearest squares it knows least,
    /// away from bad spots; "say hi" prefers gorillas it hasn't seen lately
    /// and avoids ones that tagged it. A new map clears the map memory.
    /// </summary>
    public sealed partial class FlyBrainMod
    {
        private const float CellSize = 4f;

        private sealed class Cell
        {
            public int Visits;
            public int Stuck;
            public int Danger;
            public bool Lookout;
        }

        private sealed class Person
        {
            public string Name;
            public int Met;
            public int Hi;
            public int TaggedMe;
            public float LastMet = -999f;
            public float LastHi = -999f;
        }

        private readonly Dictionary<long, Cell> _cells = new Dictionary<long, Cell>();
        private readonly Dictionary<string, Person> _people = new Dictionary<string, Person>();
        private long _cellNow = long.MinValue;
        private Vector3 _lastMemoryPos;
        private bool _hasMemoryPos;
        private float _nextMemory;
        private int _discovered;
        private float _groundAverage;
        private bool _wasIt;
        private string _lastMemory = "-";

        // Exploring
        private Vector3 _explorePoint;
        private bool _hasExplore;
        private float _exploreBest;
        private float _exploreProgressAt;

        // Saying hi
        private float _waveUntil;
        private bool _saidHi;

        // Dodging: keep going round the same side for a moment instead of dithering.
        private float _dodgeSide;
        private float _dodgeUntil;

        private static long KeyOf(Vector3 p)
        {
            long x = Mathf.FloorToInt(p.x / CellSize);
            long z = Mathf.FloorToInt(p.z / CellSize);
            return (x << 32) ^ (z & 0xffffffffL);
        }

        private Cell CellAt(Vector3 p, bool make)
        {
            Cell cell;
            long key = KeyOf(p);
            if (!_cells.TryGetValue(key, out cell) && make)
            {
                cell = new Cell();
                _cells[key] = cell;
            }
            return cell;
        }

        private int VisitsAt(Vector3 p) { Cell c = CellAt(p, false); return c != null ? c.Visits : 0; }

        private static string IdOf(VRRig rig)
        {
            if (rig == null || rig.Creator == null) return null;
            string id = rig.Creator.UserId;
            return string.IsNullOrEmpty(id) ? PlayerActions.SafeName(rig.Creator) : id;
        }

        private Person PersonOf(VRRig rig)
        {
            string id = IdOf(rig);
            if (id == null) return null;
            Person p;
            if (!_people.TryGetValue(id, out p))
            {
                p = new Person();
                _people[id] = p;
            }
            p.Name = PlayerActions.SafeName(rig.Creator);
            return p;
        }

        /// <summary>A few times a second: where it is, who is near, and whether it just got tagged.</summary>
        private void Remember(GTPlayer player, GorillaTagManager game, List<VRRig> rigs, Vector3 me)
        {
            float now = Time.unscaledTime;

            // Tagged just now: remember the tagger and the spot.
            if (_iAmIt && !_wasIt && game != null)
            {
                VRRig tagger = Closest(rigs, me, r => IsIt(game, r));
                Person who = PersonOf(tagger);
                if (who != null) who.TaggedMe++;
                CellAt(me, true).Danger++;
                _lastMemory = "got tagged" + (who != null ? " by " + who.Name : string.Empty) + ": remembering this spot";
            }
            _wasIt = _iAmIt;

            if (now < _nextMemory) return;
            _nextMemory = now + 0.25f;

            // A new map (or a big teleport): the old map memory means nothing here.
            if (_hasMemoryPos && (me - _lastMemoryPos).sqrMagnitude > 150f * 150f)
            {
                _cells.Clear();
                _cellNow = long.MinValue;
                _discovered = 0;
                _hasExplore = false;
                _lastMemory = "new place: starting a fresh map";
            }
            _lastMemoryPos = me;
            _hasMemoryPos = true;

            long key = KeyOf(me);
            if (key != _cellNow)
            {
                _cellNow = key;
                Cell cell = CellAt(me, true);
                if (cell.Visits == 0)
                {
                    _discovered++;
                    _curiosity = Mathf.Max(0f, _curiosity - 0.04f);   // a bit satisfied
                    _lastMemory = "found a new spot (" + _discovered + " so far)";
                }
                cell.Visits++;
                if (_grounded)
                {
                    _groundAverage = _discovered <= 1 ? me.y : Mathf.Lerp(_groundAverage, me.y, 0.1f);
                    if (me.y > _groundAverage + 3f && !cell.Lookout)
                    {
                        cell.Lookout = true;
                        _lastMemory = "found a high lookout";
                    }
                }
            }

            // Meeting people (anyone within 4 m, once per 20 s each).
            foreach (VRRig rig in rigs)
            {
                if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                if ((rig.transform.position - me).sqrMagnitude > 16f) continue;
                Person p = PersonOf(rig);
                if (p == null || now - p.LastMet < 20f) continue;
                p.LastMet = now;
                p.Met++;
            }
        }

        private void RememberStuck(Vector3 here)
        {
            CellAt(here, true).Stuck++;
            _lastMemory = "got stuck here: will avoid this spot";
        }

        /// <summary>How much the fly wants to go see this gorilla (Own mind, "say hi").</summary>
        private float Liking(VRRig rig)
        {
            Person p = PersonOf(rig);
            if (p == null) return 1f;
            float now = Time.unscaledTime;
            float w = 1f;
            if (p.Met == 0) w *= 2f;                       // someone new
            if (now - p.LastHi < 60f) w *= 0.2f;           // just said hi
            if (p.TaggedMe > 0) w *= 1f / (1f + p.TaggedMe); // wary of taggers
            return w;
        }

        // ------------------------------------------------------------------
        // Exploring
        // ------------------------------------------------------------------

        /// <summary>The best spot to explore: open to walk to, on ground, little known, not a bad spot.</summary>
        private bool PickExplorePoint(GTPlayer player)
        {
            float scale = Mathf.Max(0.05f, player.scale);
            Transform headT = GorillaHead;
            Vector3 head = headT != null ? headT.position : player.transform.position;
            Vector3 chest = head - Vector3.up * 0.3f * scale;
            Vector3 feet = chest;
            if (player.bodyCollider != null) feet.y = player.bodyCollider.bounds.min.y + 0.3f * scale;
            float radius = 0.25f * scale;

            float best = float.MinValue;
            Vector3 bestPoint = Vector3.zero;
            for (int a = 0; a < 16; a++)
            {
                float yaw = a * 22.5f;
                Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                float open = Clearance(player, chest, feet, yaw, 16f * scale, radius);
                for (int d = 1; d <= 3; d++)
                {
                    float reach = (2f + d * 4f) * scale;
                    if (open < reach * 0.95f) break;
                    Vector3 spot = chest + dir * reach;
                    // Somewhere to stand (no walking off cliffs unless it can fly).
                    if (!_canFly && !Physics.Raycast(spot, Vector3.down, 5f * scale, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        continue;
                    Cell cell = CellAt(spot, false);
                    int visits = cell != null ? cell.Visits : 0;
                    float score = 3f / (1f + visits) + reach * 0.04f + (float)_random.NextDouble() * 0.4f
                                  - Mathf.Abs(Mathf.DeltaAngle(_yaw, yaw)) / 180f * 0.3f;
                    if (cell != null) score -= cell.Stuck * 1.2f + cell.Danger * 1.5f;
                    if (score > best) { best = score; bestPoint = spot; }
                }
            }
            _hasExplore = best > float.MinValue;
            if (_hasExplore)
            {
                _explorePoint = bestPoint;
                _exploreBest = float.MaxValue;
                _exploreProgressAt = Time.unscaledTime;
            }
            return _hasExplore;
        }

        /// <summary>Exploring (Override): walk to the spot, pick the next one there; give up on spots it can't reach.</summary>
        private void Explore(GTPlayer player)
        {
            float now = Time.unscaledTime;
            Vector3 me = player.headCollider != null ? player.headCollider.transform.position : player.transform.position;
            if (!_hasExplore && !PickExplorePoint(player))
            {
                _mind = Mind.Wander;
                return;
            }
            Vector3 to = _explorePoint - me;
            float flat = new Vector2(to.x, to.z).magnitude;
            if (flat < 1.5f)
            {
                _lastMemory = "explored a spot";
                if (!PickExplorePoint(player)) { _mind = Mind.Wander; return; }
            }
            else if (flat < _exploreBest - 0.5f)
            {
                _exploreBest = flat;
                _exploreProgressAt = now;
            }
            else if (now - _exploreProgressAt > 5f)
            {
                CellAt(_explorePoint, true).Stuck++;   // can't get there: a bad spot
                _lastMemory = "couldn't reach that spot: trying another";
                PickExplorePoint(player);
            }
            if (_hasExplore) SteerTo(me, _explorePoint, 0.8f);
        }

        // ------------------------------------------------------------------
        // Saying hi
        // ------------------------------------------------------------------

        /// <summary>Arrived next to the one it went to see: face them, a little hop and a wave, once.</summary>
        private void SayHi(Vector3 me)
        {
            if (_target == null) return;
            Vector3 to = _target.transform.position - me;
            float angle = Mathf.DeltaAngle(_yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
            _turn = Mathf.Clamp(angle / 40f, -1f, 1f);
            if (_saidHi) return;
            _saidHi = true;
            _waveUntil = Time.unscaledTime + 1.8f;
            _jumpNow = true;   // a happy little hop
            Person p = PersonOf(_target);
            if (p != null)
            {
                p.Hi++;
                p.LastHi = Time.unscaledTime;
                _lastMemory = "said hi to " + p.Name + (p.Hi > 1 ? " (" + p.Hi + " times now)" : " for the first time");
            }
        }

        /// <summary>Wander bias: drift toward the side it knows less.</summary>
        private float WanderBias(Vector3 me)
        {
            Vector3 left = me + Quaternion.Euler(0f, _yaw - 60f, 0f) * Vector3.forward * 8f;
            Vector3 right = me + Quaternion.Euler(0f, _yaw + 60f, 0f) * Vector3.forward * 8f;
            int l = VisitsAt(left), r = VisitsAt(right);
            if (l == r) return 0f;
            return l < r ? -0.3f : 0.3f;
        }

        /// <summary>Where it is actually trying to get to, for dodging around things on the way.</summary>
        private bool GoalYaw(Vector3 me, out float yaw)
        {
            yaw = _yaw;
            Vector3 to;
            if (GoingToSomeone) to = (_hasNav ? _navPoint : _target.transform.position) - me;
            else if (_mind == Mind.Explore && _hasExplore && _mood == 0) to = _explorePoint - me;
            else if (RunningAway && _away.sqrMagnitude > 0.5f) to = _away;
            else return false;
            if (new Vector2(to.x, to.z).sqrMagnitude < 0.01f) return false;
            yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            return true;
        }

        private string MemoryText()
        {
            if (!Enabled) return "-";
            if (Pure) return "None in real-brain-only mode";
            int stuck = 0, danger = 0, lookouts = 0;
            foreach (Cell c in _cells.Values)
            {
                if (c.Stuck > 0) stuck++;
                if (c.Danger > 0) danger++;
                if (c.Lookout) lookouts++;
            }
            int hi = 0;
            foreach (Person p in _people.Values) hi += p.Hi;
            return _cells.Count + " spots known (" + _discovered + " found) · " + lookouts + " lookouts · " +
                   stuck + " stuck spots · " + danger + " tag spots · met " + _people.Count + " gorillas, said hi " + hi + "x · last: " + _lastMemory;
        }

        private void ForgetAll()
        {
            _cells.Clear();
            _people.Clear();
            _cellNow = long.MinValue;
            _discovered = 0;
            _hasExplore = false;
            _hasMemoryPos = false;
            _lastMemory = "forgot everything";
        }
    }
}
