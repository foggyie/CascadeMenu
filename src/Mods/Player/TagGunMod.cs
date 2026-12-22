using System.Reflection;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Tools;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Tag gun: aim at a player and fire to tag them through the game's own
    /// tag report (GameMode.ReportTag).
    ///
    /// How the game checks it (master client, GorillaTagManager.ReportTag):
    /// - Rock tag (classic Tag, one "it"): no distance check, so the API tag
    ///   works from anywhere. In rock tag the gun only ever uses the API.
    /// - Infection: the tagger must be within 6 m of the target, else the tag
    ///   is refused and you get reported. So from far away the gun teleports
    ///   you next to them, tags once the game has seen you there, and brings
    ///   you back.
    /// You have to be tagged ("it" / infected) yourself to tag anyone.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class TagGunMod : Mod
    {
        private const float GameTagRange = 6f;
        private static readonly string[] Modes = { "Smart (recommended)", "API only (close)", "Teleport + tag" };

        private static readonly FieldInfo IsCurrentlyTag =
            HarmonyLib.AccessTools.Field(typeof(GorillaTagManager), "isCurrentlyTag");

        private int _mode;
        private float _closeRange = 4.5f;
        private bool _returnBack = true;
        private float _waitBeforeTag = 0.3f;
        private float _cooldown = 0.6f;
        private readonly System.Action<RaycastHit, VRRig, NetPlayer> _fire;

        // Teleport + tag in progress.
        private bool _busy;
        private VRRig _target;
        private NetPlayer _targetPlayer;
        private Vector3 _home;
        private float _tagAt, _backAt;
        private bool _tagged;

        public TagGunMod()
        {
            Name = "Tag Gun";
            isToggle = true;
            _fire = Fire;

            AddSetting(ModSetting.Dropdown("mode", "Mode",
                "Smart: API when close or in rock tag, teleport + tag when far in infection",
                Modes, () => _mode, v => _mode = v));
            AddSetting(ModSetting.Slider("close", "API range", "Closer than this, Smart tags with the API without moving",
                1f, 5.5f, () => _closeRange, v => _closeRange = v, v => v.ToString("0.0") + " m"));
            AddSetting(ModSetting.Toggle("back", "Teleport back", "Return to where you were after a teleport tag",
                () => _returnBack, v => _returnBack = v));
            AddSetting(ModSetting.Slider("wait", "Wait before tag", "How long to stand next to them first (so the game sees you there)",
                0.15f, 0.8f, () => _waitBeforeTag, v => _waitBeforeTag = v, v => v.ToString("0.00") + " s"));
            AddSetting(ModSetting.Slider("cooldown", "Cooldown", "Seconds between shots",
                0.2f, 2f, () => _cooldown, v => _cooldown = v, v => v.ToString("0.0") + " s"));
            AddSetting(ModSetting.Info("state", "Game", "What the current room plays", Describe));
        }

        public override void OnDisable()
        {
            if (_busy && _returnBack) SafeTeleport.Go(_home, false);
            _busy = false;
            GunLib.Cleanup();
        }

        public override void Update()
        {
            SafeTeleport.Settle();
            if (_busy)
            {
                Step();
                return;
            }
            GunLib.Update(_fire, cooldown: _cooldown);
        }

        // -----------------------------------------------------------------
        // Firing
        // -----------------------------------------------------------------
        private void Fire(RaycastHit hit, VRRig rig, NetPlayer player)
        {
            if (rig == null || player == null || rig == VRRig.LocalRig)
            {
                ModKit.Notify("Tag Gun", "Aim at a player");
                return;
            }
            NetworkSystem net = NetworkSystem.Instance;
            if (net == null || !net.InRoom)
            {
                ModKit.Notify("Tag Gun", "Join a room first");
                return;
            }
            GorillaTagManager game = GorillaGameManager.instance as GorillaTagManager;
            if (game == null)
            {
                ModKit.Notify("Tag Gun", "Only works in Infection or Tag");
                return;
            }
            NetPlayer me = PlayerActions.LocalPlayer();
            if (me == null || !game.LocalIsTagged(me))
            {
                ModKit.Notify("Tag Gun", "You need to be tagged first");
                return;
            }
            if (game.LocalIsTagged(player))
            {
                ModKit.Notify("Tag Gun", PlayerActions.SafeName(player) + " is already tagged");
                return;
            }

            bool rock = IsRockTag(game);
            float distance = VRRig.LocalRig != null
                ? Vector3.Distance(VRRig.LocalRig.transform.position, rig.transform.position)
                : float.MaxValue;

            // Rock tag: API only. Infection: API when close, else teleport.
            bool api = rock || (_mode == 0 && distance <= _closeRange) || (_mode == 1);
            if (api)
            {
                if (!rock && distance > GameTagRange - 0.5f)
                {
                    ModKit.Notify("Tag Gun", "Too far for the API (" + Mathf.RoundToInt(distance) + " m). Infection only accepts tags within 6 m: use Smart or Teleport + tag");
                    return;
                }
                Report(player);
                ModKit.Notify("Tag Gun", "Tagged " + PlayerActions.SafeName(player) + (rock ? " (rock tag)" : string.Empty));
                return;
            }

            // Teleport next to them, wait until the game has seen us there, tag, come back.
            _busy = true;
            _target = rig;
            _targetPlayer = player;
            _home = SafeTeleport.Here;
            _tagged = false;
            _tagAt = Time.unscaledTime + _waitBeforeTag;
            _backAt = _tagAt + 0.2f;
            SafeTeleport.Go(SafeTeleport.NextTo(rig, _home, 1f));
        }

        private void Step()
        {
            if (_target == null || !_target.gameObject.activeInHierarchy)
            {
                Finish("Target left");
                return;
            }

            // Stay next to them while they move.
            if (!_tagged && VRRig.LocalRig != null &&
                Vector3.Distance(VRRig.LocalRig.transform.position, _target.transform.position) > 2.2f)
            {
                SafeTeleport.Go(SafeTeleport.NextTo(_target, SafeTeleport.Here, 1f), false);
            }

            if (!_tagged && Time.unscaledTime >= _tagAt)
            {
                _tagged = true;
                Report(_targetPlayer);
            }
            if (_tagged && Time.unscaledTime >= _backAt)
            {
                Finish("Tagged " + PlayerActions.SafeName(_targetPlayer));
            }
        }

        private void Finish(string message)
        {
            if (_returnBack) SafeTeleport.Go(_home, false);
            _busy = false;
            _target = null;
            _targetPlayer = null;
            ModKit.Notify("Tag Gun", message);
        }

        // -----------------------------------------------------------------
        // Game
        // -----------------------------------------------------------------
        private static void Report(NetPlayer player)
        {
            try
            {
                GorillaGameModes.GameMode.ReportTag(player);
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("[Nonsense] Tag report failed: " + exception.Message);
            }
        }

        /// <summary>Classic Tag (one "it", the rock) rather than Infection.</summary>
        private static bool IsRockTag(GorillaTagManager game)
        {
            try
            {
                if (IsCurrentlyTag != null) return (bool)IsCurrentlyTag.GetValue(game);
            }
            catch { }
            return false;
        }

        private string Describe()
        {
            GorillaTagManager game = GorillaGameManager.instance as GorillaTagManager;
            if (game == null) return "No tag game here";
            bool rock = IsRockTag(game);
            NetPlayer me = PlayerActions.LocalPlayer();
            bool it = me != null && game.LocalIsTagged(me);
            return (rock ? "Rock tag: API from anywhere" : "Infection: API within 6 m") +
                   (it ? " · you are tagged" : " · you are not tagged");
        }
    }
}
