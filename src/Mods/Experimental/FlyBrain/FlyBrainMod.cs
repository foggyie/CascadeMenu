using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using GorillaLocomotion;
using UnityEngine;

namespace NonsenseMenu.Mods.Experimental
{
    /// <summary>
    /// Fly Brain Plays: a fruit fly's brain drives your gorilla.
    ///
    /// Every frame the mod turns what the gorilla "sees" into the kind of
    /// signals a fly's eyes send: the world around you is split into 8
    /// slices like a fly's all-round vision, and for each slice it measures
    /// how big the nearest player looks, how fast they are growing (looming,
    /// the fly's "something is about to hit me" signal) and how close the
    /// nearest wall is. A brain turns that into walk / turn / jump, which the
    /// mod plays as gorilla movement.
    ///
    /// Three brains:
    /// - Real fly brain only (default): tools\flybrain\flybrain.py runs the
    ///   FlyWire connectome (every neuron of the fruit fly brain) as a
    ///   spiking model. The game only feeds its eyes (looming -> LPLC2, small
    ///   things -> LC10a) and plays its descending neurons as movement
    ///   (DNa02 turn, DNp09 forward, MDN back, DNp01 escape jump). Nothing
    ///   hand-made decides: no mind, no goals, no path finding, no wall
    ///   reflex, no baseline walking. No answer from the program = it stands.
    /// - Real fly brain + gorilla helpers: the same connectome, with the
    ///   hand-made extras on top (mind, chase/run goal, path finding,
    ///   climbing, swinging, flying, bump avoidance).
    /// - Built-in reflexes: a small hand-made imitation, no program needed.
    /// The program talks over UDP on this machine only (127.0.0.1).
    ///
    /// Private rooms only (or when not in a room): in a public lobby it
    /// pauses, because a bot moving your gorilla there gets you reported.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Experimental")]
    public sealed partial class FlyBrainMod : Mod
    {
        private const int Sectors = 8;
        private static readonly string[] BrainNames =
        {
            "Real fly brain only (connectome)", "Real fly brain + gorilla helpers", "Built-in reflexes (hand-made, no program)"
        };

        /// <summary>The connectome alone drives: no hand-made logic anywhere.</summary>
        private bool Pure { get { return _brain == 0; } }
        private static readonly string[] MoodNames =
        {
            "Own mind (AI: decides by itself)", "Auto (run if not it, chase if it)", "Always run away", "Always chase"
        };

        /// <summary>What the fly has decided to do (Own mind).</summary>
        private enum Mind { Wander, Approach, Chase, Flee, Rest, Explore }
        private static readonly string[] MindNames = { "wandering", "going to say hi", "hunting", "fleeing", "resting", "exploring" };

        private int _brain;
        private int _mood;
        private bool _canFly = true;
        private float _flySpeed = 7f;
        private float _speed = 4f;
        private float _turnSpeed = 140f;
        private float _jump = 6.5f;
        private int _port = 47811;

        // Senses (relative to the fly's heading; sector 0 straight ahead, going clockwise).
        private readonly float[] _size = new float[Sectors];
        private readonly float[] _loom = new float[Sectors];
        private readonly float[] _wall = new float[Sectors];
        private readonly float[] _prevSize = new float[Sectors];
        private bool _chase;
        private bool _grounded;

        // Motor commands, from whichever brain.
        private float _forward, _turn;
        private bool _jumpNow;
        private float _yaw;
        private float _lastJump;
        private string _lastBrainActivity = "-";

        // Own mind: drives that build up and fade, and the decision they lead to.
        private Mind _mind = Mind.Wander;
        private float _mindUntil;
        private VRRig _target;
        private float _fear, _curiosity, _energy = 1f;
        private bool _flying;
        private float _flyUntil;
        private float _hangUntil;
        private float _wanderTurn, _nextWanderTurn;
        private bool _iAmIt;
        private readonly System.Random _random = new System.Random();

        // External brain link.
        private UdpClient _udp;
        private IPEndPoint _brainEnd;
        private float _lastReply = -100f;
        private float _nextSend;

        private bool _pausedPublic;
        private float _nextSense;

        public FlyBrainMod()
        {
            Name = "Fly Brain Plays";
            isToggle = true;

            AddSetting(ModSetting.Dropdown("brain", "Brain",
                "Real fly brain only: the FlyWire connectome alone moves you (the goal, path, climb, swing, fly and avoid options do nothing). " +
                "+ gorilla helpers: the connectome plus the hand-made extras. Built-in reflexes: hand-made, no program needed",
                BrainNames, () => _brain, v => { _brain = v; CloseLink(); if (v == 2) StopProgram(); }));
            AddSetting(ModSetting.Toggle("autoStart", "Start the brain program for me",
                "Runs tools\\flybrain\\flybrain.py with Python in its own window when the fly needs it, and closes it when you turn the fly off",
                () => _autoStart, v => { _autoStart = v; if (!v) StopProgram(); }));
            AddSetting(ModSetting.Dropdown("mood", "Goal",
                "What other gorillas mean to the fly: a threat to escape or a target to chase",
                MoodNames, () => _mood, v => _mood = v));
            AddSetting(ModSetting.Toggle("fly", "Can fly",
                "Flies fly: it takes off to reach people far away or up high, and to escape (costs energy)",
                () => _canFly, v => _canFly = v));
            AddSetting(ModSetting.Slider("flySpeed", "Fly speed", "Top speed in the air",
                2f, 14f, () => _flySpeed, v => _flySpeed = v, v => v.ToString("0.0") + " m/s"));
            AddSetting(ModSetting.Slider("speed", "Walk speed", "Top speed when the brain says walk",
                1f, 9f, () => _speed, v => _speed = v, v => v.ToString("0.0") + " m/s"));
            AddSetting(ModSetting.Slider("turn", "Turn speed", "How fast the fly turns",
                30f, 360f, () => _turnSpeed, v => _turnSpeed = v, v => Mathf.RoundToInt(v) + "°/s"));
            AddSetting(ModSetting.Slider("jump", "Escape jump", "How hard the giant-fiber escape jump launches you",
                0f, 14f, () => _jump, v => _jump = v, v => v.ToString("0.0")));
            AddSetting(ModSetting.Toggle("head", "Fly moves the head (PC)",
                "The fly turns the gorilla's head itself: looks where it goes, watches its target or the threat, and glances around like a fly. The body follows the head (never in VR)",
                () => _headMoves, v => { _headMoves = v; if (!v) RestorePitch(); }));
            AddSetting(ModSetting.Dropdown("camera", "Follow camera (PC)",
                "Its own camera following the gorilla: chase, side, slow orbit or overhead (great for watching the path finding)",
                CameraNames, () => _cameraMode, v => { _cameraMode = v; if (v == 0) StopFollowCamera(); }));
            AddSetting(ModSetting.Slider("camDistance", "Camera distance", "How far the follow camera stays",
                1.5f, 8f, () => _cameraDistance, v => _cameraDistance = v, v => v.ToString("0.0") + " m"));
            AddSetting(ModSetting.Toggle("arms", "Move arms",
                "The gorilla's arms walk (plant, push, swing), flap while flying and rest on the ground. Everyone sees it",
                () => _animateArms, v => { _animateArms = v; if (!v) ReleaseArms(); }));
            AddSetting(ModSetting.Toggle("path", "Smart path to players",
                "Finds a way to whoever it goes to: straight there (leading them if they move), along their own footsteps, or a detour; climbs or flies when nothing else works",
                () => _smartPath, v => _smartPath = v));
            AddSetting(ModSetting.Toggle("climb", "Climb walls and trees",
                "Like a real gorilla: goes up walls, trunks and cliffs in its way hand over hand, and pulls itself over the top",
                () => _canClimb, v => _canClimb = v));
            AddSetting(ModSetting.Slider("climbSpeed", "Climb speed", "How fast it goes up",
                0.5f, 6f, () => _climbSpeed, v => _climbSpeed = v, v => v.ToString("0.0") + " m/s"));
            AddSetting(ModSetting.Toggle("swing", "Swing on branches",
                "Grabs the underside of branches overhead and swings like an ape, letting go at the top of the swing and catching the next one",
                () => _canSwing, v => { _canSwing = v; if (!v) _swinging = false; }));
            AddSetting(ModSetting.Toggle("leap", "Jump between trees",
                "At an edge it looks across the gap for a branch, tree or ledge to land on and leaps there (works out the exact jump)",
                () => _canLeap, v => _canLeap = v));
            AddSetting(ModSetting.Dropdown("noclip", "Go through walls (noclip)",
                "When no path works it ghosts straight through, or always ghosts straight at whoever it goes to. Collisions come back once it's out in the open",
                NoclipNames, () => _noclipMode, v => { _noclipMode = v; if (v == 0 && _ghosting) StopGhost(); }));
            AddSetting(ModSetting.Toggle("avoid", "Avoid bumping into things",
                "Looks ahead along its path and steers around walls, trees and rocks before it hits them (flying, it climbs over)",
                () => _avoidCollisions, v => _avoidCollisions = v));
            AddSetting(ModSetting.Toggle("sight", "Show what it sees",
                "Lines only you see: its 8 eye directions (red = threat, blue = target, yellow = wall), a line to who it's after and its heading",
                () => _showSight, v => { _showSight = v; if (!v) ClearSight(); }));
            AddSetting(ModSetting.Slider("port", "Program port", "UDP port the fly brain program listens on (it answers on the next one)",
                1024f, 65000f, () => _port, v => { _port = Mathf.RoundToInt(v); CloseLink(); StopProgram(); }, v => Mathf.RoundToInt(v).ToString()));
            AddSetting(ModSetting.Info("runsOn", "Uses outside program",
                "Note: the fly brain is a Python program (tools\\flybrain\\flybrain.py). Turning this on opens it in a cmd window; keep that window open. Needs Python 3",
                () => "Python, in a cmd window"));
            AddSetting(ModSetting.Info("status", "Status", "What the fly is doing", Status));
            AddSetting(ModSetting.Info("memory", "Memory",
                "Own mind + helpers: the places it has been, spots where it got stuck or tagged, high lookouts, and the gorillas it met",
                MemoryText));
            AddSetting(ModSetting.Button("forget", "Forget everything", "Clear its map and people memory", "Forget", ForgetAll));
            AddSetting(ModSetting.Info("mind", "Mind", "Own mind: its drives (fear, curiosity, energy) and what it decided", MindText));
            AddSetting(ModSetting.Info("looking", "Looking at", "Who it is focused on (or the strongest thing it sees), how far and which way", LookingText));
            AddSetting(ModSetting.Info("headInfo", "Head", "What the fly is doing with the gorilla's head",
                () => !Enabled ? "-" : !_headMoves ? "off" : UnityEngine.XR.XRSettings.isDeviceActive ? "VR: your head" :
                    _lookingWhere + " · turned " + Mathf.RoundToInt(_lookYawOffset) + "° · tilt " + Mathf.RoundToInt(-_pitchShown) + "°"));
            AddSetting(ModSetting.Info("pathInfo", "Path", "How it is getting to who it's after", PathText));
            AddSetting(ModSetting.Info("trees", "Trees", "Swinging on branches and leaping gaps", TreeText));
            AddSetting(ModSetting.Info("commands", "Body", "What the brain is telling the body right now, and how fast it is going", CommandsText));
            AddSetting(ModSetting.Info("neurons", "Brain activity", "The brain's own report (the program shows neuron firing rates)", () => Enabled ? _lastBrainActivity : "-"));
            AddSetting(ModSetting.Info("senses", "Fly eyes", "What each of the 8 directions sees: size + looming of players (|||||) and walls (W)", Senses));
        }

        public override void OnEnable()
        {
            Vector3 facing = GorillaFacing(0f);
            _yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            Array.Clear(_prevSize, 0, Sectors);
            _forward = _turn = 0f;
            _jumpNow = false;
            _pausedPublic = false;
            _lastBrainActivity = "-";
            _mind = Mind.Wander;
            _mindUntil = 0f;
            _target = null;
            _fear = 0f;
            _curiosity = 0.6f;
            _energy = 1f;
            _flying = false;
            _stuckTotal = 0;
            _stuckCount = 0;
            _unstickUntil = 0f;
            _progressTarget = null;
            ResetRunState();
        }

        public override void OnDisable()
        {
            CloseLink();
            StopProgram();
            ReleaseArms();
            ClearSight();
            StopFollowCamera();
            RestorePitch();
            if (_ghosting) StopGhost();
            _climbing = false;
            _swinging = false;
            _leaping = false;
            _swingsInARow = 0;
            _trail.Clear();
            if (_lineMaterial != null) UnityEngine.Object.Destroy(_lineMaterial);
            _lineMaterial = null;
        }

        // ------------------------------------------------------------------

        public override void Update()
        {
            string why;
            if (!Allowed(out why))
            {
                if (!_pausedPublic) ModKit.Notify("Fly Brain", why);
                _pausedPublic = true;
                ReleaseArms();
                ClearSight();
                StopFollowCamera();
                RestorePitch();
                if (_ghosting) StopGhost();   // never noclip in a public lobby
                StopProgram();
                return;
            }
            if (_pausedPublic)
            {
                _pausedPublic = false;
                ModKit.Notify("Fly Brain", "Private room: the fly is back in control");
            }

            GTPlayer player = ModKit.Player;
            if (player == null) return;
            float dt = Time.deltaTime;

            if (Time.unscaledTime >= _nextSense)
            {
                _nextSense = Time.unscaledTime + 1f / 30f;
                if (Pure)
                {
                    PureStep(player);
                    Act(player, dt);
                    UpdateSight(player);
                    return;
                }
                Think(player, 1f / 30f);
                Sense(player, 1f / 30f);
                if (_brain != 2) { EnsureProgram(); Exchange(); }
                if (_brain == 2 || Time.unscaledTime - _lastReply > 1f) Reflexes();
                Override(player);
                RunAway(player);
                if (_smartPath || _noclipMode == 2) Navigate(player);
                else { _hasNav = false; UpdateGhost(player, false); }
                Pursue(player);
                CheckStuck(player);
                Avoid(player);
                TreeTravel(player);
            }
            Act(player, dt);
            UpdateSight(player);
        }

        /// <summary>Arms after the game's own updates (as Walk Sim does), so its hand code doesn't undo them.</summary>
        public override void LateUpdate()
        {
            if (_pausedPublic) return;
            GTPlayer player = ModKit.Player;
            if (player == null) return;
            float dt = Mathf.Clamp(Time.deltaTime, 0.0001f, 0.1f);
            UpdateArms(player, dt);
            UpdateFollowCamera(player, dt);
        }

        /// <summary>Private room or not in a room at all. Public lobbies: paused.</summary>
        private static bool Allowed(out string why)
        {
            why = null;
            NetworkSystem net = NetworkSystem.Instance;
            if (net == null || !net.InRoom) return true;
            Photon.Realtime.Room room = Photon.Pun.PhotonNetwork.CurrentRoom;
            if (room != null && !room.IsVisible) return true;
            why = "Paused: public lobby. Fly Brain only plays in private rooms";
            return false;
        }

        // ------------------------------------------------------------------
        // Own mind: drives and decisions
        // ------------------------------------------------------------------

        private static bool IsIt(GorillaTagManager game, VRRig rig)
        {
            return game != null && rig != null && rig.Creator != null && game.LocalIsTagged(rig.Creator);
        }

        /// <summary>
        /// Fear rises when something dangerous looms or comes close, curiosity
        /// builds while nothing happens, energy drains running and flying and
        /// comes back resting. Every few seconds (or right away when scared) it
        /// picks what to do from those, like an animal: wander, go up to someone,
        /// hunt them (when it is "it"), flee, or rest.
        /// </summary>
        private void Think(GTPlayer player, float step)
        {
            GorillaTagManager game = GorillaGameManager.instance as GorillaTagManager;
            NetPlayer local = PlayerActions.LocalPlayer();
            _iAmIt = game != null && local != null && game.LocalIsTagged(local);

            Vector3 me = player.headCollider != null ? player.headCollider.transform.position : player.transform.position;
            List<VRRig> rigs = PlayerActions.GetRemoteRigs();
            UpdateThreats(game, rigs, me);
            Remember(player, game, rigs, me);

            if (_mood != 0)
            {
                _chase = _mood == 3 || (_mood == 1 && _iAmIt);
                // Fixed chase: go for the closest player still to tag (anyone outside tag games).
                if (_chase && (_target == null || !_target.gameObject.activeInHierarchy || IsIt(game, _target) || Time.unscaledTime >= _mindUntil))
                {
                    _target = Closest(rigs, me, r => game == null || !IsIt(game, r));
                    _mindUntil = Time.unscaledTime + 2f;
                }
                if (!_chase) _target = null;
                return;
            }

            // Danger: the closest tagger (anyone at all outside tag games is only mildly scary).
            float danger = 0f;
            foreach (VRRig rig in rigs)
            {
                if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                if (game == null || _iAmIt || !IsIt(game, rig)) continue;
                float d = Vector3.Distance(rig.transform.position, me);
                // Tag: it gets nervous from about 14 m and is terrified up close.
                danger = Mathf.Max(danger, Mathf.Clamp01((14f - d) / 11f));
            }
            // Looming only frightens when the eyes are watching threats, not the one it chose to go to.
            float loomAll = 0f;
            if (!_chase) for (int s = 0; s < Sectors; s++) loomAll += _loom[s];
            _fear = Mathf.Max(_fear - step * 0.12f, Mathf.Clamp01(danger + loomAll * 0.8f));

            bool moving = _mind != Mind.Rest;
            _energy = Mathf.Clamp01(_energy + step * (_flying ? -0.07f : moving ? -0.012f : 0.09f));
            if (_mind == Mind.Wander || _mind == Mind.Rest) _curiosity += step * (0.06f + 0.06f * (float)_random.NextDouble());
            else if (_mind == Mind.Explore) _curiosity += step * 0.04f;   // exploring still makes it want company, slower

            if (_target != null && (!_target.gameObject.activeInHierarchy)) _target = null;

            float now = Time.unscaledTime;
            Mind next = _mind;
            bool urgent = false;
            if (_iAmIt && game != null)
            {
                // It: hunt the closest player still to tag.
                if (_mind != Mind.Chase || _target == null || IsIt(game, _target))
                {
                    _target = Closest(rigs, me, r => !IsIt(game, r));
                    urgent = true;
                }
                next = _target != null ? Mind.Chase : Mind.Wander;
            }
            else if (_fear > 0.45f)
            {
                next = Mind.Flee;
                urgent = _mind != Mind.Flee;
            }
            else if (now >= _mindUntil || (_mind == Mind.Flee && _fear < 0.2f) || (_mind == Mind.Chase && !_iAmIt))
            {
                if (_energy < 0.25f) next = Mind.Rest;
                else if (_mind == Mind.Rest && _energy < 0.7f) next = Mind.Rest;
                else if (_curiosity > 1f && rigs.Count > 0)
                {
                    // Pick someone to go see, nearer ones more likely.
                    _target = Pick(rigs, me);
                    next = _target != null ? Mind.Approach : Mind.Wander;
                    _curiosity = 0f;
                }
                else if (_energy > 0.4f && _random.NextDouble() < 0.6)
                {
                    // Go discover somewhere it knows little about.
                    _hasExplore = false;
                    next = Mind.Explore;
                }
                else next = Mind.Wander;
                urgent = true;
            }

            if (urgent || next != _mind)
            {
                if (next != _mind) { _hangUntil = 0f; _saidHi = false; }
                _mind = next;
                _mindUntil = now + (next == Mind.Approach ? 8f + 6f * (float)_random.NextDouble()
                                  : next == Mind.Explore ? 10f + 8f * (float)_random.NextDouble()
                                  : next == Mind.Rest ? 4f
                                  : 3f + 4f * (float)_random.NextDouble());
            }
            _chase = _mind == Mind.Approach || _mind == Mind.Chase;

            // Flying: take off to reach someone far away or up high, or to escape; land when close or tired.
            if (!_canFly)
            {
                _flying = false;
                return;
            }
            if (_target != null && _chase)
            {
                Vector3 to = _target.transform.position - me;
                float flat = new Vector2(to.x, to.z).magnitude;
                if (!_flying && _energy > 0.35f && (flat > 9f || to.y > 1.5f)) { _flying = true; _flyUntil = now + 6f; }
                if (_flying && ((flat < 2.5f && Mathf.Abs(to.y) < 1.5f) || _energy < 0.12f || now > _flyUntil)) _flying = false;
            }
            else if (_mind == Mind.Flee && _fear > 0.75f && _energy > 0.4f && !_flying)
            {
                _flying = true;          // escape takeoff, like the giant fiber
                _flyUntil = now + 1.8f;
            }
            else if (_flying && (now > _flyUntil || _energy < 0.12f))
            {
                _flying = false;
            }
        }

        private static VRRig Closest(List<VRRig> rigs, Vector3 me, Func<VRRig, bool> wanted)
        {
            VRRig best = null;
            float bestDistance = float.MaxValue;
            foreach (VRRig rig in rigs)
            {
                if (rig == null || !rig.gameObject.activeInHierarchy || !wanted(rig)) continue;
                float d = Vector3.Distance(rig.transform.position, me);
                if (d < bestDistance) { bestDistance = d; best = rig; }
            }
            return best;
        }

        private VRRig Pick(List<VRRig> rigs, Vector3 me)
        {
            float total = 0f;
            var weights = new List<KeyValuePair<VRRig, float>>();
            foreach (VRRig rig in rigs)
            {
                if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                float d = Vector3.Distance(rig.transform.position, me);
                if (d > 60f) continue;
                float w = Liking(rig) / (2f + d);   // new faces more, taggers and ones it just greeted less
                weights.Add(new KeyValuePair<VRRig, float>(rig, w));
                total += w;
            }
            float roll = (float)_random.NextDouble() * total;
            foreach (KeyValuePair<VRRig, float> pair in weights)
            {
                roll -= pair.Value;
                if (roll <= 0f) return pair.Key;
            }
            return weights.Count > 0 ? weights[weights.Count - 1].Key : null;
        }

        /// <summary>The mind's say over the brain's motor output: rest, hang around, wander, steer in flight.</summary>
        private void Override(GTPlayer player)
        {
            if (_mood != 0) return;
            float now = Time.unscaledTime;
            switch (_mind)
            {
                case Mind.Rest:
                    _forward = 0f;
                    _turn = 0f;
                    _jumpNow = false;
                    break;
                case Mind.Wander:
                    if (now >= _nextWanderTurn)
                    {
                        _nextWanderTurn = now + 1f + 2.5f * (float)_random.NextDouble();
                        Vector3 here = player.headCollider != null ? player.headCollider.transform.position : player.transform.position;
                        _wanderTurn = Mathf.Clamp(((float)_random.NextDouble() * 2f - 1f) * 0.6f + WanderBias(here), -0.8f, 0.8f);
                    }
                    if (_wall[0] < 0.6f) _turn = Mathf.Clamp(_turn + _wanderTurn, -1f, 1f);
                    _forward = Mathf.Max(_forward, 0.4f);
                    break;
                case Mind.Approach:
                    if (_target == null) break;
                    // Arrived: hang around in front of them for a bit, then lose interest.
                    Vector3 me = player.headCollider != null ? player.headCollider.transform.position : player.transform.position;
                    if (Vector3.Distance(_target.transform.position, me) < 2.2f)
                    {
                        if (_hangUntil <= 0f) _hangUntil = now + 2f + 2f * (float)_random.NextDouble();
                        _forward = 0f;
                        _jumpNow = false;
                        SayHi(me);
                        if (now > _hangUntil) _mindUntil = 0f;
                    }
                    break;
                case Mind.Explore:
                    Explore(player);
                    break;
            }
        }

        private string MindText()
        {
            if (!Enabled) return "-";
            if (Pure) return "None: the real brain only has its wiring (no hand-made mind)";
            if (_mood != 0) return "Goal is fixed (pick Own mind to let it decide)";
            string who = _target != null && _target.Creator != null && (_mind == Mind.Approach || _mind == Mind.Chase)
                ? " " + PlayerActions.SafeName(_target.Creator) : string.Empty;
            string feeling = _fear > 0.8f ? " · terrified" : _fear > 0.45f ? " · scared" : _iAmIt ? " · it: hunting" : string.Empty;
            return MindNames[(int)_mind] + who + (_flying ? " (flying)" : string.Empty) + feeling +
                   " · fear " + Mathf.RoundToInt(_fear * 100f) + "% · curiosity " + Mathf.RoundToInt(Mathf.Min(1f, _curiosity) * 100f) +
                   "% · energy " + Mathf.RoundToInt(_energy * 100f) + "%";
        }

        // ------------------------------------------------------------------
        // Eyes
        // ------------------------------------------------------------------

        private void Sense(GTPlayer player, float step)
        {
            Vector3 me = player.headCollider != null ? player.headCollider.transform.position : player.transform.position;
            _grounded = player.BodyOnGround;
            Array.Clear(_size, 0, Sectors);
            Vector3 feet = me;
            if (player.bodyCollider != null) feet.y = player.bodyCollider.bounds.min.y + 0.25f * Mathf.Max(0.05f, player.scale);
            else feet.y -= 0.7f;

            GorillaTagManager game = GorillaGameManager.instance as GorillaTagManager;

            List<VRRig> rigs = PlayerActions.GetRemoteRigs();
            if (!Pure && GoingToSomeone)
            {
                // Going to someone: the eyes fixate on them, seen where the path leads
                // (the next spot on the way), so the brain's own steering follows the path.
                Vector3 real = _target.transform.position - me;
                Vector3 lure = (_hasNav && _smartPath ? _navPoint : _target.transform.position) - me;
                float d = real.magnitude;
                if (d > 0.05f && d < 60f && lure.sqrMagnitude > 0.0001f)
                {
                    int sector = SectorOf(lure);
                    _size[sector] = Mathf.Clamp01(2f * Mathf.Atan(0.25f / d) / Mathf.PI * 4f);
                }
                rigs = NoRigs;
            }
            foreach (VRRig rig in rigs)
            {
                if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                if (Pure)
                {
                    // Real brain only: every player is just something its eyes see.
                }
                else if (_mood == 0 && (_mind == Mind.Approach || _mind == Mind.Chase))
                {
                    // Own mind with a goal: the eyes fixate on the one it picked.
                    if (rig != _target) continue;
                }
                else if (_mood == 0)
                {
                    // Wandering, resting or fleeing: the dangerous ones (or everyone outside tag games).
                    if (game != null && !IsIt(game, rig)) continue;
                }
                else
                {
                    // Chasing: only players still to tag matter. Running: only taggers.
                    bool theyAreIt = IsIt(game, rig);
                    if (game != null && (_chase ? theyAreIt : !theyAreIt)) continue;
                }

                Vector3 to = rig.transform.position - me;
                float distance = to.magnitude;
                if (distance < 0.05f || distance > 40f) continue;
                int sector = SectorOf(to);
                // Angular size of a gorilla (~0.5 m across), 0..1.
                float size = Mathf.Clamp01(2f * Mathf.Atan(0.25f / distance) / Mathf.PI * 4f);
                if (size > _size[sector]) _size[sector] = size;
            }
            for (int s = 0; s < Sectors; s++)
            {
                // Looming: how fast it grows, per second (only growth counts).
                _loom[s] = Mathf.Clamp01(Mathf.Max(0f, _size[s] - _prevSize[s]) / step * 0.5f);
                _prevSize[s] = _size[s];

                // Walls: 1 = touching, 0 = nothing within 4 m. Checked at head height
                // and near the feet, so low things (logs, ledges, rocks) count too.
                Vector3 dir = Quaternion.Euler(0f, _yaw + s * 45f, 0f) * Vector3.forward;
                RaycastHit hit;
                float wall = Physics.Raycast(me, dir, out hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    ? 1f - hit.distance / 4f : 0f;
                if (Physics.Raycast(feet, dir, out hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    Vector3.Dot(hit.normal, Vector3.up) < 0.6f)   // a slope you can walk up isn't a wall
                    wall = Mathf.Max(wall, 1f - hit.distance / 4f);
                _wall[s] = wall;
            }
        }

        private static readonly List<VRRig> NoRigs = new List<VRRig>();

        private int SectorOf(Vector3 to)
        {
            float angle = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg - _yaw;
            angle = Mathf.Repeat(angle + 22.5f, 360f);
            return Mathf.Clamp((int)(angle / 45f), 0, Sectors - 1);
        }

        // ------------------------------------------------------------------
        // Built-in brain: fly reflex circuits
        // ------------------------------------------------------------------

        private void Reflexes()
        {
            // Left/right halves of the eyes (sector 0 = front, 2 = right, 6 = left).
            float loomLeft = _loom[5] + _loom[6] + _loom[7];
            float loomRight = _loom[1] + _loom[2] + _loom[3];
            float loomAll = 0f, maxSize = 0f;
            for (int s = 0; s < Sectors; s++) { loomAll += _loom[s]; maxSize = Mathf.Max(maxSize, _size[s]); }

            if (!_chase)
            {
                // Looming escape: LPLC2-like detectors → giant fiber → jump away.
                _jumpNow = loomAll > 0.55f;
                // Turn away from the side that looms more, walk faster the bigger the threat.
                float threatLeft = loomLeft + _size[5] + _size[6] + _size[7];
                float threatRight = loomRight + _size[1] + _size[2] + _size[3];
                _turn = Mathf.Clamp((threatLeft - threatRight) * 2f, -1f, 1f);
                if (_size[0] > 0.05f || _loom[0] > 0.05f) _turn = threatLeft >= threatRight ? 1f : -1f;
                _forward = Mathf.Clamp01(0.35f + maxSize * 3f + loomAll);
            }
            else
            {
                // Object fixation: turn toward the biggest target, walk at it, jump when close.
                int best = -1;
                float bestSize = 0.02f;
                for (int s = 0; s < Sectors; s++) if (_size[s] > bestSize) { bestSize = _size[s]; best = s; }
                if (best < 0)
                {
                    _turn = 0.35f;        // nothing seen: search by circling
                    _forward = 0.5f;
                }
                else
                {
                    float angle = best <= 4 ? best * 45f : (best - 8) * 45f;
                    _turn = Mathf.Clamp(angle / 90f, -1f, 1f);
                    _forward = Mathf.Abs(angle) <= 45f ? 1f : 0.3f;
                }
                _jumpNow = bestSize > 0.35f && best == 0;
            }

            // Walls ahead: steer to the more open side.
            if (_wall[0] > 0.6f)
            {
                _turn = _wall[1] + _wall[2] < _wall[6] + _wall[7] ? 1f : -1f;
                _forward = Mathf.Min(_forward, 0.25f);
            }
            if (_brain == 2)
                _lastBrainActivity = _chase ? "chasing (fixation)" : (_jumpNow ? "escape jump!" : loomAll > 0.05f ? "looming: turning away" : "wandering");
        }

        // ------------------------------------------------------------------
        // Body
        // ------------------------------------------------------------------

        private void Act(GTPlayer player, float dt)
        {
            _yaw = Mathf.Repeat(_yaw + _turn * _turnSpeed * dt, 360f);
            Vector3 heading = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;

            Rigidbody body = player.playerRigidBody;
            if (body == null) return;

            bool climbing = false;
            if (_ghosting)
            {
                Ghost(player, body, dt);
            }
            else if (Swing(player, body, dt))
            {
                climbing = true;   // hanging: no walking, no jumping
            }
            else if (_flying)
            {
                Fly(player, body, heading, dt);
            }
            else if (_leaping)
            {
                climbing = true;   // ballistic: let the leap carry it
            }
            else if (!Pure && Climb(player, body, heading, dt))
            {
                climbing = true;
            }
            else if (Mathf.Abs(_forward) > 0.05f)
            {
                Vector3 v = body.linearVelocity;
                Vector3 flat = new Vector3(v.x, 0f, v.z);
                Vector3 want = heading * (_forward * _speed);
                // Steer the horizontal velocity toward what the brain wants (gentler in the air).
                float grip = _grounded ? 8f : 2f;
                flat = Vector3.MoveTowards(flat, want, grip * _speed * dt);
                body.linearVelocity = new Vector3(flat.x, v.y, flat.z);
            }

            if (!_flying && !_ghosting && !climbing && _jumpNow && _grounded && _jump > 0f && Time.unscaledTime - _lastJump > 0.6f)
            {
                _lastJump = Time.unscaledTime;
                Vector3 v = body.linearVelocity;
                body.linearVelocity = new Vector3(v.x, Mathf.Max(v.y, 0f) + _jump, v.z) + heading * (_jump * 0.4f);
            }

            // PC: the fly moves the gorilla's head (and with it the body).
            UpdateHead(player, dt);
        }

        /// <summary>
        /// In the air the fly sets its own velocity (so gravity doesn't win):
        /// forward along its heading, and up or down toward the one it is
        /// flying at (or simply up and away when escaping).
        /// </summary>
        private void Fly(GTPlayer player, Rigidbody body, Vector3 heading, float dt)
        {
            Vector3 me = player.headCollider != null ? player.headCollider.transform.position : player.transform.position;
            float climb;
            if (_target != null && _chase)
            {
                Vector3 to = _target.transform.position - me;
                climb = Mathf.Clamp((to.y + 0.3f) * 2f, -4f, 4f);
                // In the air its eyes are good enough to aim straight at them.
                float want = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                float off = Mathf.DeltaAngle(_yaw, want);
                _yaw = Mathf.Repeat(_yaw + Mathf.Clamp(off, -_turnSpeed * 1.5f * dt, _turnSpeed * 1.5f * dt), 360f);
                heading = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
            }
            else
            {
                climb = 3f;   // escape: up and away
            }
            // Keep off walls in front.
            if (_wall[0] > 0.75f) climb = Mathf.Max(climb, 2.5f);
            if (_avoidClimb) climb = Mathf.Max(climb, 3.5f);

            float speed = Mathf.Max(0.35f, Mathf.Abs(_forward)) * _flySpeed;
            Vector3 want3 = heading * speed + Vector3.up * climb;
            body.linearVelocity = Vector3.MoveTowards(body.linearVelocity, want3, 14f * dt);
        }

        // ------------------------------------------------------------------
        // External brain program (UDP on 127.0.0.1)
        // ------------------------------------------------------------------

        private void Exchange()
        {
            try
            {
                if (_udp == null)
                {
                    _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, _port + 1));
                    // Windows: don't fail reads just because the program isn't up yet (SIO_UDP_CONNRESET off).
                    try { _udp.Client.IOControl(-1744830452, new byte[] { 0 }, null); } catch { }
                    _brainEnd = new IPEndPoint(IPAddress.Loopback, _port);
                }

                // Read every answer that arrived; keep the newest.
                while (_udp.Available > 0)
                {
                    IPEndPoint from = null;
                    byte[] data = _udp.Receive(ref from);
                    if (from != null && IPAddress.IsLoopback(from.Address)) Parse(Encoding.UTF8.GetString(data));
                }

                if (Time.unscaledTime >= _nextSend)
                {
                    _nextSend = Time.unscaledTime + 1f / 30f;
                    var sb = new StringBuilder(256);
                    sb.Append("t=").Append(Time.unscaledTime.ToString("0.000", CultureInfo.InvariantCulture));
                    sb.Append(";chase=").Append(!Pure && _chase ? '1' : '0');
                    sb.Append(";ground=").Append(_grounded ? '1' : '0');
                    sb.Append(";fly=").Append(_flying ? '1' : '0');
                    // The game steers around walls itself: the program shouldn't fight it with its own wall reflex.
                    if (!Pure && _avoidCollisions) sb.Append(";walls=game");
                    sb.Append(";mind=").Append(Pure ? "pure" : _mood == 0 ? MindNames[(int)_mind].Replace(' ', '_') : "fixed");
                    Append(sb, "size", _size);
                    Append(sb, "loom", _loom);
                    Append(sb, "wall", _wall);
                    byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
                    _udp.Send(bytes, bytes.Length, _brainEnd);
                }
            }
            catch (SocketException)
            {
                // Program not running (ICMP port unreachable on Windows): keep trying quietly.
                CloseLink();
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogDebug("Fly Brain link: " + exception.Message);
                CloseLink();
            }
        }

        private static void Append(StringBuilder sb, string key, float[] values)
        {
            sb.Append(';').Append(key).Append('=');
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(values[i].ToString("0.###", CultureInfo.InvariantCulture));
            }
        }

        /// <summary>Answer: "forward=0.8;turn=-0.3;jump=0;info=GF 0 Hz · DNa02 L 40 Hz".</summary>
        private void Parse(string text)
        {
            foreach (string part in text.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string key = part.Substring(0, eq).Trim();
                string value = part.Substring(eq + 1).Trim();
                float f;
                switch (key)
                {
                    case "forward":
                        if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) _forward = Mathf.Clamp(f, -1f, 1f);
                        break;
                    case "turn":
                        if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) _turn = Mathf.Clamp(f, -1f, 1f);
                        break;
                    case "jump":
                        _jumpNow = value == "1" || value == "true";
                        break;
                    case "info":
                        _lastBrainActivity = value.Length > 120 ? value.Substring(0, 120) : value;
                        break;
                }
            }
            _lastReply = Time.unscaledTime;
        }

        private void CloseLink()
        {
            try { _udp?.Close(); } catch { }
            _udp = null;
        }

        // ------------------------------------------------------------------

        private string Status()
        {
            if (!Enabled) return "Off";
            if (_pausedPublic) return "Paused (public lobby)";
            if (Pure)
                return (Time.unscaledTime - _lastReply < 1f ? "Real fly brain only" : "Waiting for the brain program (standing still)") +
                       ProgramNote() + " · " + _lastBrainActivity;
            string brain = _brain == 2
                ? "Built-in reflexes"
                : Time.unscaledTime - _lastReply < 1f ? "Real fly brain + helpers" : "Waiting for the program (using reflexes)";
            string doing = _runState != "-" ? _runState : _chase ? "chasing" : "running";
            return brain + ProgramNote() + " · " + doing + " · " + _lastBrainActivity;
        }

        private string Senses()
        {
            if (!Enabled) return "-";
            string[] names = { "F", "FR", "R", "BR", "B", "BL", "L", "FL" };
            var sb = new StringBuilder();
            for (int s = 0; s < Sectors; s++)
            {
                if (s > 0) sb.Append("  ");
                sb.Append(names[s]).Append(' ').Append(Bar(_loom[s] + _size[s]));
                if (_wall[s] > 0.5f) sb.Append('W');
            }
            return sb.ToString();
        }

        private static string Bar(float v)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(v * 5f), 0, 5);
            return new string('|', n) + new string('.', 5 - n);
        }
    }
}
