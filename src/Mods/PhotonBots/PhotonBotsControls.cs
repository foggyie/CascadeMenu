using System.Collections.Generic;
using System.Globalization;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using UnityEngine;
using UnityEngine.XR;

// More bot controls for the PhotonBots page: tuning, spin / spaz, teleport,
// jumpscare, grab and throw, copy microphone, room joining and one-bot controls.
namespace NonsenseMenu.Mods.PhotonBots
{
    internal static class Fmt
    {
        internal static string N(float v, string unit)
        {
            return v.ToString("0.0#", CultureInfo.InvariantCulture) + unit;
        }
    }

    /// <summary>
    /// Run Bots signs the accounts in and they wait "online". This sends the ones you
    /// pick (or all of them) to the room you are in.
    /// </summary>
    [ModCategory("PhotonBots")]
    public sealed class BotsJoinMeMod : Mod
    {
        private int _picked;
        private int _howMany = 1;

        public BotsJoinMeMod()
        {
            Name = "Join Me";
            isToggle = false;

            AddSetting(ModSetting.Info("pb_jm_status", "Bots", "How many are signing in, online, in your room, failed or banned",
                () => BotHost.Running ? BotHost.StateSummary() : "switch Run Bots on first", () => !BotHost.Running));
            AddSetting(ModSetting.Info("pb_jm_list", "Accounts", "Each account and its state",
                () => BotHost.Short(Lines(), 8)));
            AddSetting(ModSetting.Info("pb_jm_sel", "Selected", "Pick with Prev / Next",
                () => Selected() == null ? "-" : Selected() + " - " + BotHost.StateWord(StateOf(Selected()))));
            AddSetting(ModSetting.Button("pb_jm_prev", "Previous bot", "Select the previous account", "Prev", () => _picked--));
            AddSetting(ModSetting.Button("pb_jm_next", "Next bot", "Select the next account", "Next", () => _picked++));
            AddSetting(ModSetting.Button("pb_jm_one", "Join me: selected", "Only the selected bot joins your room", "Join",
                () => JoinSelected()));
            AddSetting(ModSetting.Button("pb_jm_all", "Join me: all online", "Every online bot joins your room", "Join all",
                () => BotHost.JoinMe(null, true)));
            AddSetting(ModSetting.Stepper("pb_jm_n", "How many", "For Join that many", 1, 50, () => _howMany, v => _howMany = v));
            AddSetting(ModSetting.Button("pb_jm_count", "Join me: that many", "That many online bots join your room", "Join",
                () => BotHost.JoinMe(null, false, _howMany)));
            AddSetting(ModSetting.Button("pb_jm_retry", "Sign in again", "Signs in the accounts that failed or have not started", "Retry",
                () => BotHost.Act(Js.Cmd("auth"))));
            AddSetting(ModSetting.Button("pb_jm_leave", "Leave", "The selected bot leaves your room (it signs out)", "Leave",
                () => LeaveSelected()));
        }

        private static string StateOf(string user)
        {
            foreach (KeyValuePair<string, string> a in BotHost.Accounts)
            {
                if (a.Key == user) return a.Value;
            }
            return "idle";
        }

        private static IEnumerable<string> Lines()
        {
            foreach (KeyValuePair<string, string> a in BotHost.Accounts) yield return a.Key + " (" + BotHost.StateWord(a.Value) + ")";
        }

        private string Selected()
        {
            if (BotHost.Accounts.Count == 0) return null;
            _picked = ((_picked % BotHost.Accounts.Count) + BotHost.Accounts.Count) % BotHost.Accounts.Count;
            return BotHost.Accounts[_picked].Key;
        }

        private void JoinSelected()
        {
            string who = Selected();
            if (who == null) BotHost.AddLog("No accounts yet.");
            else BotHost.JoinMe(new[] { who }, false);
        }

        private void LeaveSelected()
        {
            string who = Selected();
            if (who == null) BotHost.AddLog("No accounts yet.");
            else BotHost.Act(Js.Cmd("leave", Js.P("bots", new[] { who })));
        }

        public override void Execute()
        {
            BotHost.JoinMe(null, true);
        }
    }

    /// <summary>Orbit radius, speed, walk speed and how often bots update.</summary>
    [ModCategory("PhotonBots")]
    public sealed class BotsTuneMod : Mod
    {
        private float _radius = 1.05f;
        private float _speed = 1f;
        private float _walk = 2f;
        private int _rate = 30;

        public BotsTuneMod()
        {
            Name = "Bot Speed & Radius";
            isToggle = false;

            AddSetting(ModSetting.Slider("pb_radius", "Radius", "How far the bots orbit / follow from you",
                0.3f, 6f, () => _radius, v => { _radius = v; Send(); }, v => Fmt.N(v, " m")));
            AddSetting(ModSetting.Slider("pb_speed", "Speed", "How fast orbit and the other patterns move",
                0f, 5f, () => _speed, v => { _speed = v; Send(); }, v => Fmt.N(v, "x")));
            AddSetting(ModSetting.Slider("pb_walk", "Walk speed", "Walk Towards: metres a second",
                0.3f, 10f, () => _walk, v => { _walk = v; Send(); }, v => Fmt.N(v, " m/s")));
            AddSetting(ModSetting.Stepper("pb_rate", "Serialization rate", "Body updates a second (the game sends 30)",
                5, 60, () => _rate, v => { _rate = v; Send(); }));
        }

        private void Send()
        {
            if (!BotHost.Running) return;
            BotHost.Send(Js.Cmd("tune", Js.P("radius", _radius), Js.P("speed", _speed), Js.P("walk", _walk), Js.P("rate", _rate)));
        }

        public override void Execute()
        {
            if (!BotHost.Running) BotHost.AddLog("Start the bots first (Run Bots).");
            Send();
        }
    }

    /// <summary>Bots jump straight to their spot every update (no easing).</summary>
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class BotsSnappyMod : Mod
    {
        public BotsSnappyMod()
        {
            Name = "Snappy Serialization";
            isToggle = true;
        }

        public override void OnEnable() { BotHost.Act(Js.Cmd("tune", Js.P("snappy", true))); }
        public override void OnDisable() { BotHost.Send(Js.Cmd("tune", Js.P("snappy", false))); }
    }

    /// <summary>Bots spin around while on.</summary>
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class BotsSpinMod : Mod
    {
        private float _speed = 5f;

        public BotsSpinMod()
        {
            Name = "Spin Bot";
            isToggle = true;
            AddSetting(ModSetting.Slider("pb_spin_speed", "Spin speed", "Turns a second x5",
                0.5f, 30f, () => _speed, v =>
                {
                    _speed = v;
                    if (IsActive) BotHost.Send(Js.Cmd("spin", Js.P("on", true), Js.P("speed", _speed)));
                }, v => Fmt.N(v, "")));
        }

        public override void OnEnable() { BotHost.Act(Js.Cmd("spin", Js.P("on", true), Js.P("speed", _speed))); }
        public override void OnDisable() { BotHost.Send(Js.Cmd("spin", Js.P("on", false))); }
    }

    /// <summary>Bots flail their arms randomly.</summary>
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class BotsSpazArmsMod : Mod
    {
        public BotsSpazArmsMod()
        {
            Name = "Spaz Arms";
            isToggle = true;
        }

        public override void OnEnable() { BotHost.Act(Js.Cmd("spazarms", Js.P("on", true))); }
        public override void OnDisable() { BotHost.Send(Js.Cmd("spazarms", Js.P("on", false))); }
    }

    /// <summary>Bots shake their whole body and head randomly.</summary>
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class BotsSpazRigMod : Mod
    {
        public BotsSpazRigMod()
        {
            Name = "Spaz Rig";
            isToggle = true;
        }

        public override void OnEnable() { BotHost.Act(Js.Cmd("spazrig", Js.P("on", true))); }
        public override void OnDisable() { BotHost.Send(Js.Cmd("spazrig", Js.P("on", false))); }
    }

    /// <summary>Every bot pops right next to you.</summary>
    [ModCategory("PhotonBots")]
    public sealed class BotsTeleportMod : Mod
    {
        public BotsTeleportMod()
        {
            Name = "Teleport Bots To Me";
            isToggle = false;
        }

        public override void Execute() { BotHost.Act(Js.Cmd("tp")); }
    }

    /// <summary>The bots pop up in your face for a moment.</summary>
    [ModCategory("PhotonBots")]
    public sealed class BotsJumpscareMod : Mod
    {
        public BotsJumpscareMod()
        {
            Name = "Jumpscare Me";
            isToggle = false;
        }

        public override void Execute() { BotHost.Act(Js.Cmd("jumpscare")); }
    }

    /// <summary>
    /// Hold right grip (E on PC) next to a bot to grab it; let go to throw it.
    /// The bot follows your hand while held.
    /// </summary>
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class BotsGrabMod : Mod
    {
        private float _reach = 0.6f;
        private float _power = 1.5f;
        private string _held;
        private float _nextSend;
        private readonly Queue<KeyValuePair<float, Vector3>> _trail = new Queue<KeyValuePair<float, Vector3>>();

        public BotsGrabMod()
        {
            Name = "Grab And Throw";
            isToggle = true;
            AddSetting(ModSetting.Info("pb_grab_help", "How", "Hold right grip (E on PC) on a bot, let go to throw",
                () => _held != null ? "Holding " + _held : "Grip near a bot"));
            AddSetting(ModSetting.Slider("pb_grab_reach", "Reach", "How close your hand must be",
                0.2f, 2f, () => _reach, v => _reach = v, v => Fmt.N(v, " m")));
            AddSetting(ModSetting.Slider("pb_grab_power", "Throw power", "Multiplies your hand speed",
                0.5f, 5f, () => _power, v => _power = v, v => Fmt.N(v, "x")));
        }

        public override void OnDisable()
        {
            Release(Vector3.zero);
        }

        private static bool Grip()
        {
            if (XRSettings.isDeviceActive && ControllerInputPoller.instance != null)
                return ControllerInputPoller.instance.rightControllerGripFloat > 0.55f;
            return ModKit.Keys != null && ModKit.Keys.eKey.isPressed;
        }

        public override void Update()
        {
            if (!BotHost.Running || GorillaTagger.Instance == null || GorillaTagger.Instance.rightHandTransform == null) return;
            Vector3 hand = GorillaTagger.Instance.rightHandTransform.position;
            float now = Time.time;
            _trail.Enqueue(new KeyValuePair<float, Vector3>(now, hand));
            while (_trail.Count > 0 && now - _trail.Peek().Key > 0.12f) _trail.Dequeue();

            bool grip = Grip();
            if (_held == null)
            {
                if (grip) _held = Nearest(hand);
                if (_held == null) return;
                BotHost.AddLog("Grabbed " + _held);
            }

            if (!grip)
            {
                KeyValuePair<float, Vector3> first = _trail.Peek();
                float dt = now - first.Key;
                Vector3 vel = dt > 0.01f ? (hand - first.Value) / dt : Vector3.zero;
                Release(vel * _power);
                return;
            }

            if (now >= _nextSend)
            {
                _nextSend = now + 1f / 30f;
                BotHost.Send(Js.Cmd("hold", Js.P("bots", new[] { _held }), Js.P("pos", V(hand))));
            }
        }

        private void Release(Vector3 vel)
        {
            if (_held == null) return;
            BotHost.Send(Js.Cmd("throw", Js.P("bots", new[] { _held }), Js.P("vel", V(vel))));
            _held = null;
        }

        private static float[] V(Vector3 v)
        {
            return new[] { v.x, v.y, v.z };
        }

        /// <summary>The bot whose rig is closest to the hand, within reach.</summary>
        private string Nearest(Vector3 hand)
        {
            string best = null;
            float bestD = _reach;
            List<VRRig> rigs = PlayerActions.GetRemoteRigs();
            if (rigs == null) return null;
            foreach (VRRig rig in rigs)
            {
                if (rig == null || rig.Creator == null) continue;
                string user;
                if (!BotHost.BotActors.TryGetValue(rig.Creator.ActorNumber, out user)) continue;
                float d = Vector3.Distance(rig.transform.position, hand);
                if (d < bestD)
                {
                    bestD = d;
                    best = user;
                }
            }
            return best;
        }
    }

    /// <summary>The bots speak with your microphone.</summary>
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class BotsCopyMicMod : Mod
    {
        private float _volume = 1f;

        public BotsCopyMicMod()
        {
            Name = "Copy Microphone";
            isToggle = true;
            AddSetting(ModSetting.Slider("pb_mic_volume", "Mic volume", "How loud the bots repeat you",
                0.1f, 3f, () => _volume, v =>
                {
                    _volume = v;
                    if (IsActive) BotHost.Send(Js.Cmd("mic", Js.P("on", true), Js.P("volume", _volume)));
                }, v => Fmt.N(v, "x")));
        }

        public override void OnEnable() { BotHost.Act(Js.Cmd("mic", Js.P("on", true), Js.P("volume", _volume))); }
        public override void OnDisable() { BotHost.Send(Js.Cmd("mic", Js.P("on", false))); }
    }

    /// <summary>Bots rise and open their arms with your voice.</summary>
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class BotsMicVisualizerMod : Mod
    {
        private float _strength = 5f;

        public BotsMicVisualizerMod()
        {
            Name = "Mic Visualizer";
            isToggle = true;
            AddSetting(ModSetting.Slider("pb_micvis_strength", "Strength", "How much the bots react to your voice",
                0.5f, 20f, () => _strength, v =>
                {
                    _strength = v;
                    if (IsActive) BotHost.Send(Js.Cmd("mic", Js.P("visual", true), Js.P("strength", _strength)));
                }, v => Fmt.N(v, "")));
        }

        public override void OnEnable() { BotHost.Act(Js.Cmd("mic", Js.P("visual", true), Js.P("strength", _strength))); }
        public override void OnDisable() { BotHost.Send(Js.Cmd("mic", Js.P("visual", false))); }
    }

    /// <summary>Bring the bots to the room you are in now.</summary>
    [ModCategory("PhotonBots")]
    public sealed class BotsJoinMyRoomMod : Mod
    {
        public BotsJoinMyRoomMod()
        {
            Name = "Join My Room";
            isToggle = false;
            AddSetting(ModSetting.Info("pb_myroom", "Your room", "Room the bots would join",
                () => BotHost.GameInRoom ? BotHost.GameRoom + " (" + BotHost.GameRegion + ")" : "not in a room"));
        }

        public override void Execute() { BotHost.JoinMyRoom(); }
    }

    /// <summary>On: the bots follow you into every room you join (Sync Join).</summary>
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class BotsAutoJoinMod : Mod
    {
        public BotsAutoJoinMod()
        {
            Name = "Auto Join My Room";
            isToggle = true;
        }

        public override void OnEnable()
        {
            BotHost.AutoJoin = true;
            if (BotHost.Running) BotHost.JoinMyRoom();
        }

        public override void OnDisable() { BotHost.AutoJoin = false; }
    }

    /// <summary>Control one bot: its own movement, teleport, jumpscare, name, leave.</summary>
    [ModCategory("PhotonBots")]
    public sealed class BotsSelectedMod : Mod
    {
        private int _picked;
        private string _mode = "orbit";
        private string _name = string.Empty;

        public BotsSelectedMod()
        {
            Name = "Selected Bot";
            isToggle = false;

            AddSetting(ModSetting.Info("pb_sel", "Bot", "Pick with Prev / Next",
                () => Picked() ?? "no bots in the room"));
            AddSetting(ModSetting.Button("pb_sel_prev", "Previous bot", "Select the previous bot", "Prev", () => _picked--));
            AddSetting(ModSetting.Button("pb_sel_next", "Next bot", "Select the next bot", "Next", () => _picked++));
            AddSetting(ModSetting.Dropdown("pb_sel_mode", "Its movement", "Movement for this bot only",
                BotHost.Modes, () => BotsMovementMod.Index(BotHost.Modes, _mode), v =>
                {
                    _mode = BotsMovementMod.Pick(BotHost.Modes, v, "orbit");
                    For(who => Js.Cmd("move", Js.P("mode", _mode), Js.P("bots", new[] { who })));
                }));
            AddSetting(ModSetting.Button("pb_sel_tp", "Teleport to me", "Only this bot pops next to you", "Teleport",
                () => For(who => Js.Cmd("tp", Js.P("bots", new[] { who })))));
            AddSetting(ModSetting.Button("pb_sel_scare", "Jumpscare", "Only this bot jumps in your face", "Scare",
                () => For(who => Js.Cmd("jumpscare", Js.P("bots", new[] { who })))));
            AddSetting(ModSetting.Text("pb_sel_name", "New name", "Rename only this bot (it rejoins)",
                () => _name, v => _name = v ?? string.Empty));
            AddSetting(ModSetting.Button("pb_sel_rename", "Rename", "Apply the name above to this bot", "Rename",
                () =>
                {
                    if (_name.Trim().Length == 0) BotHost.AddLog("Type a name first.");
                    else For(who => Js.Cmd("name", Js.P("name", _name.Trim()), Js.P("bots", new[] { who })));
                }));
            AddSetting(ModSetting.Button("pb_sel_leave", "Leave", "This bot leaves the room", "Leave",
                () => For(who => Js.Cmd("leave", Js.P("bots", new[] { who })))));
        }

        private void For(System.Func<string, string> cmd)
        {
            string who = Picked();
            if (who == null) BotHost.AddLog("No bot in the room.");
            else BotHost.Act(cmd(who));
        }

        private string Picked()
        {
            var bots = new List<string>();
            foreach (KeyValuePair<string, string> a in BotHost.Accounts)
            {
                if (a.Value == "room") bots.Add(a.Key);
            }
            if (bots.Count == 0) return null;
            _picked = ((_picked % bots.Count) + bots.Count) % bots.Count;
            return bots[_picked];
        }

        public override void Execute()
        {
            For(who => Js.Cmd("tp", Js.P("bots", new[] { who })));
        }
    }
}
