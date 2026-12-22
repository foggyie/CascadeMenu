using System.Collections.Generic;
using System.Reflection;
using NonsenseMenu.Mods.Core;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Tag All: tags every untagged player in the room, one after another,
    /// the same way the Tag Gun's teleport + tag does: it puts you next to
    /// each player, waits until the game has seen you there, reports the tag
    /// through the game's own GameMode.ReportTag, then moves on. When it is
    /// done (or turned off) it brings you back and switches itself off.
    ///
    /// Works in Infection, and you have to be infected yourself. (Classic
    /// rock tag has a single "it", so there is nothing to tag "all" of; the
    /// master-only "Tag Everyone" under Game covers hosts.)
    /// </summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class TagAllMod : Mod
    {
        private static readonly FieldInfo IsCurrentlyTag =
            HarmonyLib.AccessTools.Field(typeof(GorillaTagManager), "isCurrentlyTag");

        // Fast by default: the host only needs one network update of us next
        // to them, and the tag is re-sent until it lands (or times out).
        private float _wait = 0.12f;
        private float _between = 0f;
        private const float ResendEvery = 0.06f;
        private const float GiveUpAfter = 0.45f;
        private bool _returnBack = true;

        private readonly Queue<NetPlayer> _queue = new Queue<NetPlayer>();
        private NetPlayer _player;
        private VRRig _rig;
        private Vector3 _home;
        private float _tagAt, _nextAt, _giveUpAt;
        private bool _tagged;
        private bool _stop;
        private int _done;

        public TagAllMod()
        {
            Name = "Tag All";
            isToggle = true;

            AddSetting(ModSetting.Slider("wait", "Wait before tag", "How long to stand next to each player first (so the game sees you there)",
                0.05f, 0.8f, () => _wait, v => _wait = v, v => v.ToString("0.00") + " s"));
            AddSetting(ModSetting.Slider("between", "Pause between players", "Extra time after each tag",
                0f, 1f, () => _between, v => _between = v, v => v.ToString("0.00") + " s"));
            AddSetting(ModSetting.Toggle("back", "Teleport back", "Return to where you were when it finishes",
                () => _returnBack, v => _returnBack = v));
            AddSetting(ModSetting.Info("state", "Progress", "What Tag All is doing", Describe));
        }

        // A finished (or interrupted) job: never resume it at the next launch.
        public override bool RestoreOnLaunch => false;

        public override void OnEnable()
        {
            _queue.Clear();
            _player = null;
            _rig = null;
            _done = 0;
            _stop = false;
            _home = SafeTeleport.Here;

            string problem = Check(out GorillaTagManager game);
            if (problem != null)
            {
                ModKit.Notify("Tag All", problem);
                _stop = true;
                return;
            }
            NetPlayer me = PlayerActions.LocalPlayer();
            foreach (NetPlayer player in PlayerActions.GetPlayers())
            {
                if (player == null || player == me || game.LocalIsTagged(player)) continue;
                _queue.Enqueue(player);
            }
            if (_queue.Count == 0)
            {
                ModKit.Notify("Tag All", "Everyone is already tagged");
                _stop = true;
                return;
            }
            ModKit.Notify("Tag All", "Tagging " + _queue.Count + " player(s)");
            _nextAt = Time.unscaledTime;
        }

        public override void OnDisable()
        {
            if (_returnBack && (_player != null || _done > 0)) SafeTeleport.Go(_home, false);
            _queue.Clear();
            _player = null;
            _rig = null;
        }

        public override void Update()
        {
            SafeTeleport.Settle();
            if (_stop)
            {
                SetEnabled(false);
                return;
            }
            GorillaTagManager game = GorillaGameManager.instance as GorillaTagManager;
            NetworkSystem net = NetworkSystem.Instance;
            if (game == null || net == null || !net.InRoom)
            {
                Finish("Stopped: left the game");
                return;
            }

            if (_player == null)
            {
                if (Time.unscaledTime < _nextAt) return;
                if (!Next(game))
                {
                    Finish("Tagged " + _done + " player(s)");
                    return;
                }
            }

            // Lost them, or someone else got them first: next.
            if (_rig == null || !_rig.gameObject.activeInHierarchy || game.LocalIsTagged(_player))
            {
                if (_tagged) _done++;
                _player = null;
                _nextAt = Time.unscaledTime + _between;
                return;
            }

            // Stay next to them while they move.
            if (VRRig.LocalRig != null &&
                Vector3.Distance(VRRig.LocalRig.transform.position, _rig.transform.position) > 2.2f)
            {
                SafeTeleport.Go(SafeTeleport.NextTo(_rig, SafeTeleport.Here, 1f), false);
            }

            // Report the tag, and keep re-sending it every few frames until the
            // game shows them tagged (handled above) or we give up on them.
            if (Time.unscaledTime >= _tagAt)
            {
                if (!_tagged) _giveUpAt = Time.unscaledTime + GiveUpAfter;
                _tagged = true;
                try { GorillaGameModes.GameMode.ReportTag(_player); }
                catch (System.Exception exception) { Debug.LogWarning("[Nonsense] Tag All: " + exception.Message); }
                _tagAt = Time.unscaledTime + ResendEvery;
            }
            if (_tagged && Time.unscaledTime >= _giveUpAt)
            {
                _player = null;
                _nextAt = Time.unscaledTime + _between;
            }
        }

        private bool Next(GorillaTagManager game)
        {
            while (_queue.Count > 0)
            {
                NetPlayer player = _queue.Dequeue();
                if (player == null || game.LocalIsTagged(player)) continue;
                VRRig rig = PlayerActions.FindRigObject(player);
                if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                _player = player;
                _rig = rig;
                _tagged = false;
                _tagAt = Time.unscaledTime + _wait;
                SafeTeleport.Go(SafeTeleport.NextTo(rig, SafeTeleport.Here, 1f), false);
                return true;
            }
            return false;
        }

        private void Finish(string message)
        {
            ModKit.Notify("Tag All", message);
            SetEnabled(false);
        }

        private static string Check(out GorillaTagManager game)
        {
            game = null;
            NetworkSystem net = NetworkSystem.Instance;
            if (net == null || !net.InRoom) return "Join a room first";
            game = GorillaGameManager.instance as GorillaTagManager;
            if (game == null) return "Only works in Infection";
            if (IsRockTag(game)) return "Rock tag has one 'it': use the Tag Gun instead";
            NetPlayer me = PlayerActions.LocalPlayer();
            if (me == null || !game.LocalIsTagged(me)) return "You need to be infected first";
            return null;
        }

        private static bool IsRockTag(GorillaTagManager game)
        {
            try { if (IsCurrentlyTag != null) return (bool)IsCurrentlyTag.GetValue(game); }
            catch { }
            return false;
        }

        private string Describe()
        {
            if (!Enabled) return "Idle";
            return _player != null
                ? "Tagging " + PlayerActions.SafeName(_player) + " · " + _done + " done · " + _queue.Count + " left"
                : _done + " done · " + _queue.Count + " left";
        }
    }
}
