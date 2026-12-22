using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using GorillaLocomotion;
using UnityEngine;

namespace NonsenseMenu.Mods.Game
{
    // ---------------------------------------------------------------------
    // Master client: only the room's host can run these (the game itself
    // refuses them for everyone else). They use the game's own functions.
    // ---------------------------------------------------------------------
    internal static class Master
    {
        internal static bool IsMaster
        {
            get
            {
                NetworkSystem net = NetworkSystem.Instance;
                return net != null && net.InRoom && net.IsMasterClient;
            }
        }

        /// <summary>The tag / infection manager, or null with a message saying why.</summary>
        internal static GorillaTagManager Game(string what)
        {
            if (!IsMaster)
            {
                ModKit.Notify(what, "Only the room's master client can do this");
                return null;
            }
            GorillaTagManager game = GorillaGameManager.instance as GorillaTagManager;
            if (game == null) ModKit.Notify(what, "Only works in Tag / Infection");
            return game;
        }

        internal static string Status()
        {
            NetworkSystem net = NetworkSystem.Instance;
            if (net == null || !net.InRoom) return "Not in a room";
            GorillaTagManager game = GorillaGameManager.instance as GorillaTagManager;
            string mode = game == null ? "other mode" : game.isCurrentlyTag ? "Tag (rock)" : "Infection";
            return (net.IsMasterClient ? "You are master" : "You are NOT master") + " · " + mode;
        }
    }

    /// <summary>Master: infect every player.</summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class MasterTagAllMod : Mod
    {
        public MasterTagAllMod()
        {
            Name = "Master: Tag Everyone";
            isToggle = false;
            AddSetting(ModSetting.Info("status", "Status", "Master client and game mode", Master.Status));
        }

        public override void Execute()
        {
            GorillaTagManager game = Master.Game("Tag Everyone");
            if (game == null) return;
            if (game.isCurrentlyTag)
            {
                ModKit.Notify("Tag Everyone", "Switch to Infection first (rock tag has one 'it')");
                return;
            }
            int count = 0;
            foreach (NetPlayer player in PlayerActions.GetPlayers())
            {
                if (player == null || game.IsInfected(player)) continue;
                try { game.AddInfectedPlayer(player, false); count++; }
                catch (System.Exception e) { Debug.LogWarning("[Nonsense] Tag everyone: " + e.Message); }
            }
            ModKit.Notify("Tag Everyone", "Infected " + count + " player(s)");
        }
    }

    /// <summary>Master: start a fresh round (clears who is tagged).</summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class MasterRestartRoundMod : Mod
    {
        public MasterRestartRoundMod()
        {
            Name = "Master: Restart Round";
            isToggle = false;
        }

        public override void Execute()
        {
            GorillaTagManager game = Master.Game("Restart Round");
            if (game == null) return;
            try
            {
                game.ClearInfectionState();
                game.ResetGame();
                ModKit.Notify("Restart Round", "New round started");
            }
            catch (System.Exception e) { Debug.LogWarning("[Nonsense] Restart round: " + e.Message); }
        }
    }

    /// <summary>Master: switch between Tag (one rock "it") and Infection.</summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class MasterSwitchModeMod : Mod
    {
        public MasterSwitchModeMod()
        {
            Name = "Master: Tag ⇄ Infection";
            isToggle = false;
            AddSetting(ModSetting.Info("status", "Status", "Master client and game mode", Master.Status));
        }

        public override void Execute()
        {
            GorillaTagManager game = Master.Game("Switch Mode");
            if (game == null) return;
            try
            {
                bool toTag = !game.isCurrentlyTag;
                game.SetisCurrentlyTag(toTag);
                ModKit.Notify("Switch Mode", "Now playing " + (toTag ? "Tag (rock)" : "Infection"));
            }
            catch (System.Exception e) { Debug.LogWarning("[Nonsense] Switch mode: " + e.Message); }
        }
    }

    /// <summary>
    /// Master: change who is tagged. Aim the gun at a player and fire:
    /// Tag → they become "it" (the rock) / infected; Untag → they are cured;
    /// in rock tag "Untag" hands "it" to you.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class MasterTagTargetGunMod : Mod
    {
        private static readonly System.Reflection.MethodInfo ChangeIt =
            HarmonyLib.AccessTools.Method(typeof(GorillaTagManager), "ChangeCurrentIt");
        private static readonly System.Reflection.MethodInfo CopyList =
            HarmonyLib.AccessTools.Method(typeof(GorillaTagManager), "CopyInfectedListToArray");

        private int _action;    // 0 tag, 1 untag
        private readonly System.Action<RaycastHit, VRRig, NetPlayer> _fire;

        public MasterTagTargetGunMod()
        {
            Name = "Master: Tag Target Gun";
            isToggle = true;
            _fire = Fire;
            AddSetting(ModSetting.Dropdown("action", "Shot does", "Tag: make them it / infected. Untag: cure them",
                new[] { "Tag them", "Untag them" }, () => _action, v => _action = v));
            AddSetting(ModSetting.Info("status", "Status", "Master client and game mode", Master.Status));
            AddSetting(ModSetting.Button("me", "Make me it", "You become it / infected", "Me",
                () => Apply(PlayerActions.LocalPlayer(), true)));
        }

        public override void Update()
        {
            NonsenseMenu.Mods.Tools.GunLib.Update(_fire, 0.3f);
        }

        public override void OnDisable()
        {
            NonsenseMenu.Mods.Tools.GunLib.Cleanup();
        }

        private void Fire(RaycastHit hit, VRRig rig, NetPlayer player)
        {
            if (player == null)
            {
                ModKit.Notify("Tag Target", "Aim at a player");
                return;
            }
            Apply(player, _action == 0);
        }

        internal static void Apply(NetPlayer player, bool tag)
        {
            GorillaTagManager game = Master.Game("Tag Target");
            if (game == null || player == null) return;
            string who = PlayerActions.SafeName(player);
            try
            {
                if (game.isCurrentlyTag)
                {
                    // Rock tag: exactly one "it". Untag gives it to you instead.
                    NetPlayer it = tag ? player : PlayerActions.LocalPlayer();
                    if (ChangeIt == null) { ModKit.Notify("Tag Target", "This game version has no 'it' switch"); return; }
                    ChangeIt.Invoke(game, new object[] { it, false });
                    ModKit.Notify("Tag Target", PlayerActions.SafeName(it) + " is now it");
                    return;
                }

                if (tag)
                {
                    if (game.IsInfected(player)) { ModKit.Notify("Tag Target", who + " is already tagged"); return; }
                    game.AddInfectedPlayer(player, false);
                    ModKit.Notify("Tag Target", "Tagged " + who);
                }
                else
                {
                    if (!game.currentInfected.Remove(player)) { ModKit.Notify("Tag Target", who + " is not tagged"); return; }
                    if (CopyList != null) CopyList.Invoke(game, null);
                    game.UpdateInfectionState();
                    ModKit.Notify("Tag Target", "Cured " + who);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Nonsense] Tag target: " + e.Message);
            }
        }
    }

    /// <summary>Master: cure everyone except one player (who stays / becomes tagged).</summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class MasterUntagAllMod : Mod
    {
        private static readonly System.Reflection.MethodInfo CopyList =
            HarmonyLib.AccessTools.Method(typeof(GorillaTagManager), "CopyInfectedListToArray");

        public MasterUntagAllMod()
        {
            Name = "Master: Untag Everyone (keep me)";
            isToggle = false;
        }

        public override void Execute()
        {
            GorillaTagManager game = Master.Game("Untag Everyone");
            if (game == null) return;
            if (game.isCurrentlyTag)
            {
                MasterTagTargetGunMod.Apply(PlayerActions.LocalPlayer(), true);
                return;
            }
            try
            {
                NetPlayer me = PlayerActions.LocalPlayer();
                int cured = game.currentInfected.RemoveAll(p => p != me);
                if (me != null && !game.currentInfected.Contains(me)) game.currentInfected.Add(me);
                if (CopyList != null) CopyList.Invoke(game, null);
                game.UpdateInfectionState();
                ModKit.Notify("Untag Everyone", "Cured " + cured + " player(s); you are the only one tagged");
            }
            catch (System.Exception e) { Debug.LogWarning("[Nonsense] Untag everyone: " + e.Message); }
        }
    }

    /// <summary>
    /// Master: the slingshot hit targets (flip-number score boards). The host
    /// owns their score and sends it to everyone, so as master you can set
    /// it, hit them from anywhere, lock it, or reset it.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class MasterHitTargetsMod : Mod
    {
        private static readonly System.Reflection.FieldInfo ScoreField =
            HarmonyLib.AccessTools.Field(typeof(HitTargetNetworkState), "networkedScore");
        private static readonly System.Reflection.FieldInfo CooldownField =
            HarmonyLib.AccessTools.Field(typeof(HitTargetNetworkState), "nextHittableTimestamp");

        private float _score = 999f;
        private bool _lock;
        private readonly System.Action<RaycastHit, VRRig, NetPlayer> _fire;
        private bool _gun;

        public MasterHitTargetsMod()
        {
            Name = "Master: Hit Targets";
            isToggle = true;
            _fire = Fire;
            AddSetting(ModSetting.Info("status", "Targets", "Hit targets in the loaded maps and their scores", Status));
            AddSetting(ModSetting.Slider("score", "Score", "The score to set on every hit target", 0f, 999f,
                () => _score, v => _score = Mathf.Round(v), v => Mathf.RoundToInt(v).ToString()));
            AddSetting(ModSetting.Button("set", "Set score", "Set every hit target to that score", "Set", () => SetAll(Mathf.RoundToInt(_score))));
            AddSetting(ModSetting.Button("reset", "Reset", "Set every hit target back to 0", "Reset", () => SetAll(0)));
            AddSetting(ModSetting.Button("hitall", "Hit all", "Count one hit on every target, from where you stand", "Hit", HitAll));
            AddSetting(ModSetting.Toggle("lock", "Lock score", "Keep every target on that score (hits do not change it)",
                () => _lock, v => _lock = v));
            AddSetting(ModSetting.Toggle("gun", "Hit gun", "Aim the gun at a target and fire to hit it",
                () => _gun, v => { _gun = v; if (!v) NonsenseMenu.Mods.Tools.GunLib.Cleanup(); }));
        }

        private static HitTargetNetworkState[] _cache = new HitTargetNetworkState[0];
        private static float _nextFind;

        private static HitTargetNetworkState[] Targets()
        {
            if (Time.unscaledTime >= _nextFind)
            {
                _nextFind = Time.unscaledTime + 2f;
                _cache = Object.FindObjectsByType<HitTargetNetworkState>(FindObjectsSortMode.None);
            }
            return _cache;
        }

        private static GorillaTag.WatchableIntSO Score(HitTargetNetworkState t)
        {
            if (t == null || ScoreField == null) return null; // unloaded with its map
            return ScoreField.GetValue(t) as GorillaTag.WatchableIntSO;
        }

        private static string Status()
        {
            HitTargetNetworkState[] all = Targets();
            if (all.Length == 0) return "No hit targets in the loaded maps";
            var parts = new System.Collections.Generic.List<string>();
            for (int i = 0; i < all.Length && i < 6; i++)
            {
                GorillaTag.WatchableIntSO s = Score(all[i]);
                parts.Add(s != null ? s.Value.ToString() : "?");
            }
            return all.Length + " target(s): " + string.Join(", ", parts.ToArray()) + (Master.IsMaster ? string.Empty : " · not master");
        }

        private static bool CheckMaster()
        {
            if (Master.IsMaster) return true;
            ModKit.Notify("Hit Targets", "Only the room's master client can change hit targets");
            return false;
        }

        private static void SetAll(int score)
        {
            if (!CheckMaster()) return;
            int n = 0;
            foreach (HitTargetNetworkState t in Targets())
            {
                GorillaTag.WatchableIntSO s = Score(t);
                if (s == null) continue;
                try
                {
                    if (s.Value != score) t.PlayAudio(s.Value, score);
                    s.Value = score;
                    n++;
                }
                catch (System.Exception e) { Debug.LogWarning("[Nonsense] Hit target score: " + e.Message); }
            }
            ModKit.Notify("Hit Targets", "Set " + n + " target(s) to " + score);
        }

        private static void Hit(HitTargetNetworkState t)
        {
            if (t == null) return;
            if (CooldownField != null) CooldownField.SetValue(t, 0f); // no wait between hits
            t.TargetHit(SafeTeleport.Here, t.transform.position);
        }

        private void HitAll()
        {
            if (!CheckMaster()) return;
            HitTargetNetworkState[] all = Targets();
            for (int i = 0; i < all.Length; i++)
            {
                try { Hit(all[i]); }
                catch (System.Exception e) { Debug.LogWarning("[Nonsense] Hit target: " + e.Message); }
            }
            ModKit.Notify("Hit Targets", "Hit " + all.Length + " target(s)");
        }

        private void Fire(RaycastHit hit, VRRig rig, NetPlayer player)
        {
            if (!CheckMaster() || hit.collider == null) return;
            HitTargetNetworkState t = hit.collider.GetComponentInParent<HitTargetNetworkState>();
            if (t == null)
            {
                // Aimed near one: take the closest target to the hit point.
                float best = 2f;
                foreach (HitTargetNetworkState c in Targets())
                {
                    float d = Vector3.Distance(c.transform.position, hit.point);
                    if (d < best) { best = d; t = c; }
                }
            }
            if (t == null) { ModKit.Notify("Hit Targets", "Aim at a hit target"); return; }
            try
            {
                Hit(t);
                GorillaTag.WatchableIntSO s = Score(t);
                ModKit.Notify("Hit Targets", "Hit! Score " + (s != null ? s.Value.ToString() : "?"));
            }
            catch (System.Exception e) { Debug.LogWarning("[Nonsense] Hit target gun: " + e.Message); }
        }

        public override void Update()
        {
            if (_gun) NonsenseMenu.Mods.Tools.GunLib.Update(_fire, 0.15f);
            if (!_lock || !Master.IsMaster) return;
            int score = Mathf.RoundToInt(_score);
            foreach (HitTargetNetworkState t in Targets())
            {
                GorillaTag.WatchableIntSO s = Score(t);
                if (s != null && s.Value != score) s.Value = score;
            }
        }

        public override void OnDisable()
        {
            if (_gun) NonsenseMenu.Mods.Tools.GunLib.Cleanup();
        }
    }

    /// <summary>
    /// Master: lock or hide the room (Photon's own host controls).
    /// Closed = nobody else can join. Hidden = not found by matchmaking
    /// (friends can still join by code while it is open).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class MasterRoomAccessMod : Mod
    {
        private static readonly System.Type RoomSys = HarmonyLib.AccessTools.TypeByName("RoomSystem");
        private static readonly System.Reflection.MethodInfo ExpectedSize =
            RoomSys != null ? HarmonyLib.AccessTools.Method(RoomSys, "GetCurrentRoomExpectedSize") : null;

        private float _maxPlayers = 10f;

        public MasterRoomAccessMod()
        {
            Name = "Master: Room Lock, Hide & Size";
            isToggle = false;
            AddSetting(ModSetting.Info("status", "Room", "Open / visible right now", Status));
            AddSetting(ModSetting.Button("open", "Open / close", "Closed rooms let nobody else join", "Toggle", ToggleOpen));
            AddSetting(ModSetting.Button("visible", "Show / hide", "Hidden rooms are not found by matchmaking", "Toggle", ToggleVisible));
            AddSetting(ModSetting.Slider("max", "Max players", "Room size to set (capped at what this room type allows)",
                2f, 20f, () => _maxPlayers, v => _maxPlayers = Mathf.Round(v), v => Mathf.RoundToInt(v) + " players"));
            AddSetting(ModSetting.Button("applymax", "Set max players", "Resize the room (never above what the game allows here)",
                "Set", ApplyMax));
        }

        /// <summary>What the game itself expects this room to hold (10, or 20 in subscription / Virtual Stump rooms).</summary>
        private static int AllowedMax()
        {
            try
            {
                if (ExpectedSize != null) return (byte)ExpectedSize.Invoke(null, null);
            }
            catch { }
            return 10;
        }

        private void ApplyMax()
        {
            Photon.Realtime.Room room = Room("Max Players");
            if (room == null) return;
            int want = Mathf.RoundToInt(_maxPlayers);
            int allowed = AllowedMax();
            int size = Mathf.Clamp(want, Mathf.Max(2, room.PlayerCount), allowed);
            room.MaxPlayers = (byte)size;
            string note = want > allowed
                ? " (the game only allows " + allowed + " here)"
                : want < room.PlayerCount ? " (there are already " + room.PlayerCount + " players)" : string.Empty;
            ModKit.Notify("Max Players", "Room is now " + size + " players" + note);
        }

        public override void Execute()
        {
            ToggleOpen();
        }

        private static Photon.Realtime.Room Room(string what)
        {
            Photon.Realtime.Room room = Photon.Pun.PhotonNetwork.CurrentRoom;
            if (room == null) { ModKit.Notify(what, "Not in a room"); return null; }
            if (!Photon.Pun.PhotonNetwork.IsMasterClient) { ModKit.Notify(what, "Only the room's master client can change this"); return null; }
            return room;
        }

        private static void ToggleOpen()
        {
            Photon.Realtime.Room room = Room("Room Lock");
            if (room == null) return;
            room.IsOpen = !room.IsOpen;
            ModKit.Notify("Room Lock", room.IsOpen ? "Room is open: people can join" : "Room is closed: nobody else can join");
        }

        private static void ToggleVisible()
        {
            Photon.Realtime.Room room = Room("Room Hide");
            if (room == null) return;
            room.IsVisible = !room.IsVisible;
            ModKit.Notify("Room Hide", room.IsVisible ? "Room is visible to matchmaking" : "Room is hidden from matchmaking");
        }

        private static string Status()
        {
            Photon.Realtime.Room room = Photon.Pun.PhotonNetwork.CurrentRoom;
            if (room == null) return "Not in a room";
            return (room.IsOpen ? "Open" : "Closed") + " · " + (room.IsVisible ? "Visible" : "Hidden") +
                   " · " + room.PlayerCount + "/" + room.MaxPlayers +
                   " · allows " + AllowedMax() +
                   (Photon.Pun.PhotonNetwork.IsMasterClient ? " · you are master" : " · not master");
        }
    }

    /// <summary>Master: how long after a tag before the next one counts.</summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class MasterTagCooldownMod : Mod
    {
        private float _cooldown = 1f;
        private float _original = -1f;

        public MasterTagCooldownMod()
        {
            Name = "Master: Tag Cooldown";
            isToggle = true;
            AddSetting(ModSetting.Slider("cooldown", "Cooldown", "Seconds before the next tag counts (game default is a few seconds)",
                0f, 10f, () => _cooldown, v => _cooldown = v, v => v.ToString("0.0") + " s"));
        }

        public override void Update()
        {
            if (!Master.IsMaster) return;
            GorillaTagManager game = GorillaGameManager.instance as GorillaTagManager;
            if (game == null) return;
            if (_original < 0f) _original = game.tagCoolDown;
            game.tagCoolDown = _cooldown;
        }

        public override void OnDisable()
        {
            GorillaTagManager game = GorillaGameManager.instance as GorillaTagManager;
            if (game != null && _original >= 0f) game.tagCoolDown = _original;
            _original = -1f;
        }
    }
}
