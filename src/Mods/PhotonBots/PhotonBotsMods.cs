using System.Collections.Generic;
using System.Globalization;
using NonsenseMenu.Mods.Core;

// PhotonBots page: every mod in this namespace lands on the "PhotonBots"
// category, which ModRegistry shows in the macOS window sidebar and in the
// Dear ImGui menu. Accounts: BepInEx\config\accounts.txt (username:password).
namespace NonsenseMenu.Mods.PhotonBots
{
    /// <summary>Start/stop the bots. On: bots join the room you are in and follow you.</summary>
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class RunBotsMod : Mod
    {
        public RunBotsMod()
        {
            Name = "Run Bots";
            isToggle = true;
            PhotonBotsLayout.Register();

            AddSetting(ModSetting.Info("pb_status", "Status", "Signing in / online / in your room / failed / banned",
                () => BotHost.Status));
            AddSetting(ModSetting.Stepper("pb_count", "Bots to send", "How many accounts sign in when you switch this on",
                1, 50, () => BotHost.Count, v => BotHost.Count = v));
            AddSetting(ModSetting.Text("pb_nick", "Bot name", "Name for new bots; {RAND(n)} adds n random letters",
                () => BotHost.Nick, v => BotHost.Nick = v ?? string.Empty));
            AddSetting(ModSetting.Button("pb_add", "Add bot", "One more bot joins your room", "Add",
                () => BotHost.Act(Js.Cmd("join", Js.P("count", 1)))));
            AddSetting(ModSetting.Button("pb_remove", "Remove bot", "One bot leaves", "Remove",
                () => BotHost.Act(Js.Cmd("leave", Js.P("count", 1)))));

            // Several at once
            AddSetting(ModSetting.Stepper("pb_amount", "Amount", "How many bots Add more / Remove more use",
                1, 20, () => _amount, v => _amount = v));
            AddSetting(ModSetting.Button("pb_add_more", "Add more", "That many more bots join (needs free accounts)", "Add",
                () => BotHost.Act(Js.Cmd("join", Js.P("count", _amount)))));
            AddSetting(ModSetting.Button("pb_remove_more", "Remove more", "That many bots leave", "Remove",
                () => BotHost.Act(Js.Cmd("leave", Js.P("count", _amount)))));

            // One particular bot
            AddSetting(ModSetting.Info("pb_pick", "Selected bot", "Pick a bot with Prev / Next, then remove it",
                () => Picked() ?? "-"));
            AddSetting(ModSetting.Button("pb_pick_prev", "Previous bot", "Select the previous bot", "Prev",
                () => _picked--));
            AddSetting(ModSetting.Button("pb_pick_next", "Next bot", "Select the next bot", "Next",
                () => _picked++));
            AddSetting(ModSetting.Button("pb_remove_one", "Remove selected", "Only the selected bot leaves", "Remove",
                () =>
                {
                    string who = Picked();
                    if (who == null) BotHost.AddLog("No bot in the room to remove.");
                    else BotHost.Act(Js.Cmd("leave", Js.P("bots", new[] { who })));
                }));
            AddSetting(ModSetting.Button("pb_remove_each", "Remove one each", "Every bot leaves, one at a time", "All",
                () => RemoveEach()));
            AddSetting(ModSetting.Info("pb_accounts", "Accounts file", "One account per line: username:password[:sharedSecret]",
                () => BotHost.AccountLines() + " in " + BotHost.AccountsFile, () => BotHost.AccountLines() == 0));
            AddSetting(ModSetting.Info("pb_bots", "Accounts in use", "Bot accounts and their state",
                () => BotHost.Short(AccountStates(), 6)));
            AddSetting(ModSetting.Text("pb_folder", "PhotonBots folder", "Folder with config.json and the engine (empty = Desktop\\PhotonBots)",
                () =>
                {
                    BotHost.Pump(); // apply an Explorer pick
                    return BotHost.FolderOverride;
                }, v => BotHost.FolderOverride = v ?? string.Empty));
            AddSetting(ModSetting.Button("pb_folder_browse", "Browse PhotonBots folder", "Pick the PhotonBots folder in File Explorer", "Browse",
                () => BotHost.PickFolder("Open the PhotonBots folder, then press Open", BotHost.Root,
                    path => BotHost.FolderOverride = path)));
            AddSetting(ModSetting.Button("pb_accounts_open", "Show accounts.txt", "Opens File Explorer at BepInEx\\config\\accounts.txt", "Open",
                () => BotHost.ShowAccountsInExplorer()));
            AddSetting(ModSetting.Info("pb_root", "Engine", "Where the engine was found",
                () => BotHost.Root ?? "not found", () => BotHost.Root == null));
            AddSetting(ModSetting.Info("pb_log", "Last message", "Latest line from the engine",
                () => BotHost.LastLog));
        }

        private int _amount = 3;
        private int _picked;
        private float _eachNext;
        private int _eachLeft;

        /// <summary>Bots that are logging in, joining or in the room.</summary>
        private static List<string> ActiveBots()
        {
            var list = new List<string>();
            foreach (KeyValuePair<string, string> a in BotHost.Accounts)
            {
                if (a.Value == "room" || a.Value == "joining" || a.Value == "login") list.Add(a.Key);
            }
            return list;
        }

        private string Picked()
        {
            List<string> bots = ActiveBots();
            if (bots.Count == 0) return null;
            _picked = ((_picked % bots.Count) + bots.Count) % bots.Count;
            return bots[_picked];
        }

        /// <summary>Removes the bots one by one, about a second apart.</summary>
        private void RemoveEach()
        {
            int n = ActiveBots().Count;
            if (n == 0 || !BotHost.Running)
            {
                BotHost.AddLog("No bots to remove.");
                return;
            }
            _eachLeft = n;
            _eachNext = 0f;
            BotHost.AddLog("Removing " + n + " bot(s) one each");
        }

        private static IEnumerable<string> AccountStates()
        {
            foreach (KeyValuePair<string, string> a in BotHost.Accounts)
            {
                if (a.Value != "idle") yield return a.Key + " (" + a.Value + ")";
            }
        }

        public override void OnEnable()
        {
            _wasRunning = false;
            _holdAfterExit = false;
            _lastBlocker = null;
            _nextCheck = 0f;
            TryStart();
        }

        public override void OnDisable()
        {
            _eachLeft = 0;
            BotHost.Waiting = null;
            BotHost.Stop();
        }

        // The switch stays on: when the bots cannot start yet (no accounts, not in a
        // room, engine missing) it waits and shows why, then starts by itself.
        private bool _wasRunning;
        private bool _holdAfterExit;
        private string _holdRoom = string.Empty;
        private int _holdAccounts;
        private string _lastBlocker;
        private float _nextCheck;

        private void TryStart()
        {
            string blocker = BotHost.Blocker();
            if (blocker != null)
            {
                BotHost.Waiting = blocker;
                if (blocker != _lastBlocker) BotHost.Toast("PhotonBots", blocker);
                _lastBlocker = blocker;
                return;
            }
            _lastBlocker = null;
            BotHost.Waiting = null;
            if (BotHost.Start())
            {
                _wasRunning = true;
                BotHost.Toast("PhotonBots", "Signing in " + System.Math.Max(1, BotHost.Count) + " bot(s): use Join Me when they are online");
            }
            else
            {
                Hold();
            }
        }

        /// <summary>Wait for a change (another room, a new account) before trying again.</summary>
        private void Hold()
        {
            _holdAfterExit = true;
            _holdRoom = BotHost.GameRoom;
            _holdAccounts = BotHost.AccountLines();
        }

        public override void Update()
        {
            BotHost.Tick();
            if (BotHost.Running)
            {
                if (_eachLeft > 0 && UnityEngine.Time.time >= _eachNext)
                {
                    _eachLeft--;
                    _eachNext = UnityEngine.Time.time + 1f;
                    BotHost.Send(Js.Cmd("leave", Js.P("count", 1)));
                }
                return;
            }

            if (_wasRunning)
            {
                // The engine stopped on its own: say why and wait for a change.
                _wasRunning = false;
                BotHost.Tick();
                string why = BotHost.LastLog;
                BotHost.Waiting = "Bots stopped: " + why + " (retries when you change room or add an account)";
                BotHost.Toast("Bots stopped", why);
                Hold();
            }

            if (UnityEngine.Time.time < _nextCheck) return;
            _nextCheck = UnityEngine.Time.time + 1f;

            if (_holdAfterExit)
            {
                bool changed = BotHost.GameRoom != _holdRoom || BotHost.AccountLines() != _holdAccounts;
                if (!changed) return;
                _holdAfterExit = false;
            }
            TryStart();
        }
    }

    /// <summary>The bots follow you (or the player named in its settings).</summary>
    [ModCategory("PhotonBots")]
    public sealed class BotsFollowMod : Mod
    {
        private string _target = string.Empty;

        public BotsFollowMod()
        {
            Name = "Bots Follow Me";
            isToggle = false;

            AddSetting(ModSetting.Info("pb_following", "Following", "Who the bots follow now",
                () => BotHost.Follow.Length > 0 ? BotHost.Follow : "-"));
            AddSetting(ModSetting.Info("pb_players", "Players in room", "Players the bots can follow",
                () => BotHost.Short(BotHost.Humans, 8)));
            AddSetting(ModSetting.Text("pb_target", "Player name", "Follow someone else (name as shown above)",
                () => _target, v => _target = v ?? string.Empty));
            AddSetting(ModSetting.Button("pb_follow_other", "Follow player", "Bots follow the player named above", "Follow",
                () => FollowName(_target.Trim())));
        }

        private static void FollowName(string name)
        {
            if (name.Length == 0)
            {
                BotHost.AddLog("Type a player name first.");
                return;
            }
            BotHost.Act(Js.Cmd("enable", Js.P("enabled", true)));
            BotHost.Act(Js.Cmd("follow", Js.P("target", name)));
        }

        public override void Execute()
        {
            FollowName(BotHost.MyName);
        }
    }

    /// <summary>Freezes the bots in place while on.</summary>
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class BotsPauseMod : Mod
    {
        public BotsPauseMod()
        {
            Name = "Pause Bots";
            isToggle = true;
        }

        public override void OnEnable()
        {
            BotHost.Act(Js.Cmd("enable", Js.P("enabled", false)));
        }

        public override void OnDisable()
        {
            BotHost.Send(Js.Cmd("enable", Js.P("enabled", true)));
        }
    }

    /// <summary>Movement pattern around the followed player.</summary>
    [ModCategory("PhotonBots")]
    public sealed class BotsMovementMod : Mod
    {
        public BotsMovementMod()
        {
            Name = "Bot Movement";
            isToggle = false;

            AddSetting(ModSetting.Dropdown("pb_mode", "Movement", "Pattern the bots move in (applies right away)",
                BotHost.Modes, () => Index(BotHost.Modes, BotHost.Mode), v =>
                {
                    BotHost.Mode = Pick(BotHost.Modes, v, "orbit");
                    Apply();
                }));
            AddSetting(ModSetting.Info("pb_mode_now", "Engine mode", "What the engine reports",
                () => BotHost.ModeNow.Length > 0 ? BotHost.ModeNow : "-"));
        }

        private static void Apply()
        {
            if (!BotHost.Running) return;
            BotHost.Send(Js.Cmd("enable", Js.P("enabled", true)));
            BotHost.Send(Js.Cmd("move", Js.P("mode", BotHost.Mode)));
        }

        public override void Execute()
        {
            if (!BotHost.Running)
            {
                BotHost.AddLog("Start the bots first (Run Bots).");
                return;
            }
            Apply();
        }

        internal static int Index(string[] list, string value)
        {
            int i = System.Array.IndexOf(list, value);
            return i < 0 ? 0 : i;
        }

        internal static string Pick(string[] list, int index, string fallback)
        {
            return list != null && index >= 0 && index < list.Length ? list[index] : fallback;
        }
    }

    /// <summary>Bots play a gesture animation while on.</summary>
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class BotsGestureMod : Mod
    {
        private float _speed = 1f;

        public BotsGestureMod()
        {
            Name = "Bot Gesture";
            isToggle = true;

            AddSetting(ModSetting.Dropdown("pb_gesture", "Gesture", "Animation the bots play",
                BotHost.Gestures, () => BotsMovementMod.Index(BotHost.Gestures, Current), v =>
                {
                    Current = BotsMovementMod.Pick(BotHost.Gestures, v, "wave");
                    if (IsActive) Send();
                }));
            AddSetting(ModSetting.Slider("pb_gesture_speed", "Speed", "Animation speed",
                0.25f, 3f, () => _speed, v =>
                {
                    _speed = v;
                    if (IsActive) Send();
                }, v => v.ToString("0.00", CultureInfo.InvariantCulture) + "x"));
        }

        private string Current { get; set; } = "wave";

        private void Send()
        {
            BotHost.Gesture = Current;
            BotHost.Act(Js.Cmd("gesture", Js.P("name", Current), Js.P("speed", _speed)));
        }

        public override void OnEnable()
        {
            Send();
        }

        public override void OnDisable()
        {
            BotHost.Gesture = "none";
            BotHost.Send(Js.Cmd("gesture", Js.P("name", "none")));
        }
    }

    /// <summary>
    /// Bots play a sound file (or speak text with PowerShell's Windows voices)
    /// over voice chat. The sound folder can be changed like the PhotonBots folder.
    /// </summary>
    [ModCategory("PhotonBots")]
    public sealed class BotsSoundMod : Mod
    {
        private string _file = string.Empty;
        private float _volume = 1f;
        private string _say = string.Empty;
        private string _voice = string.Empty;
        private int _rate;

        public BotsSoundMod()
        {
            Name = "Bot Soundboard";
            isToggle = false;

            // Which file
            AddSetting(ModSetting.Text("pb_sound_folder", "Sound folder", "Folder with .mp3 / .wav / .mp4 / .m4a files (empty = PhotonBots\\voice\\soundboard)",
                () =>
                {
                    BotHost.Pump(); // apply an Explorer pick
                    return BotHost.SoundFolderOverride;
                }, v => BotHost.SoundFolderOverride = v ?? string.Empty));
            AddSetting(ModSetting.Button("pb_sound_folder_browse", "Browse sound folder", "Pick the sound folder in File Explorer", "Browse",
                () => BotHost.PickFolder("Open the sound folder, then press Open", BotHost.SoundDir,
                    path => BotHost.SoundFolderOverride = path)));
            AddSetting(ModSetting.Info("pb_sound_dir", "Using", "Folder the sounds are read from",
                () => SoundsInfo(), () => BotHost.Sounds().Count == 0));
            AddSetting(ModSetting.Text("pb_sound_file", "Sound", "File name in the folder (or a full path); Prev / Next pick one",
                () =>
                {
                    BotHost.Pump();
                    return _file;
                }, v => _file = v ?? string.Empty));
            AddSetting(ModSetting.Button("pb_sound_prev", "Previous sound", "Pick the previous file in the folder", "Prev",
                () => Step(-1)));
            AddSetting(ModSetting.Button("pb_sound_next", "Next sound", "Pick the next file in the folder", "Next",
                () => Step(1)));
            AddSetting(ModSetting.Slider("pb_volume", "Volume", "Voice volume",
                0.05f, 2f, () => _volume, v => _volume = v, v => Percent(v) + "%"));
            AddSetting(ModSetting.Button("pb_sound_play", "Play", "Bots play the sound in voice chat", "Play",
                () => Play()));
            AddSetting(ModSetting.Button("pb_stop_sound", "Stop sound", "Stop whatever the bots are playing", "Stop",
                () => BotHost.Act(Js.Cmd("sound", Js.P("stop", true)))));
            AddSetting(ModSetting.Button("pb_sound_browse", "Browse sound", "Pick a sound file in File Explorer", "Browse",
                () => BotHost.PickFile("Pick a sound for the bots",
                    "Sounds (*.mp3;*.wav;*.mp4;*.m4a)|*.mp3;*.wav;*.mp4;*.m4a|All files (*.*)|*.*",
                    BotHost.SoundDir, path => _file = path)));
            AddSetting(ModSetting.Info("pb_sound_now", "Playing", "What the bots are playing",
                () => BotHost.SoundNow.Length > 0 ? BotHost.SoundNow : "-"));

            // Text to speech (PowerShell / Windows voices)
            AddSetting(ModSetting.Text("pb_say", "Text to say", "Bots speak this with a Windows voice (PowerShell)",
                () => _say, v => _say = v ?? string.Empty));
            AddSetting(ModSetting.Text("pb_voice", "Voice", "Windows voice name (empty = default); Next voice cycles the installed ones",
                () => _voice, v => _voice = v ?? string.Empty));
            AddSetting(ModSetting.Button("pb_voice_next", "Next voice", "Pick the next installed Windows voice", "Next",
                () => NextVoice()));
            AddSetting(ModSetting.Stepper("pb_rate", "Speed", "Speaking speed, -10 (slow) to 10 (fast)",
                -10, 10, () => _rate, v => _rate = v));
            AddSetting(ModSetting.Button("pb_say_go", "Say it", "Bots speak the text above", "Say",
                () => Say()));
        }

        private void Say()
        {
            string text = _say.Trim();
            if (text.Length == 0)
            {
                BotHost.AddLog("Type something to say first.");
                return;
            }
            if (_voice.Trim().Length > 0)
            {
                BotHost.Act(Js.Cmd("tts", Js.P("text", text), Js.P("voice", _voice.Trim()),
                    Js.P("rate", _rate), Js.P("volume", _volume)));
            }
            else
            {
                BotHost.Act(Js.Cmd("tts", Js.P("text", text), Js.P("rate", _rate), Js.P("volume", _volume)));
            }
        }

        private static string SoundsInfo()
        {
            string dir = BotHost.SoundDir;
            if (dir == null) return "PhotonBots folder not found";
            return BotHost.Sounds().Count + " file(s) in " + dir;
        }

        private void Step(int delta)
        {
            List<string> files = BotHost.Sounds();
            if (files.Count == 0)
            {
                BotHost.AddLog("No sound files in " + (BotHost.SoundDir ?? "the sound folder"));
                return;
            }
            int i = files.IndexOf(_file.Trim());
            i = i < 0 ? (delta > 0 ? 0 : files.Count - 1) : ((i + delta) % files.Count + files.Count) % files.Count;
            _file = files[i];
        }

        private void NextVoice()
        {
            List<string> voices;
            lock (BotHost.Voices) voices = new List<string>(BotHost.Voices);
            if (voices.Count == 0)
            {
                BotHost.AddLog("Asking PowerShell for the Windows voices; press Next voice again in a moment.");
                BotHost.LoadVoices();
                return;
            }
            int i = voices.IndexOf(_voice.Trim());
            _voice = voices[(i + 1) % voices.Count];
        }

        private void Play()
        {
            if (_file.Trim().Length == 0) Step(1);
            string name = _file.Trim();
            if (name.Length == 0) return;
            string path = BotHost.SoundPath(name);
            if (path == null || !System.IO.File.Exists(path))
            {
                BotHost.AddLog("Sound file not found: " + (path ?? name));
                return;
            }
            BotHost.Act(Js.Cmd("sound", Js.P("path", path), Js.P("volume", _volume)));
        }

        private static string Percent(float v)
        {
            return ((int)(v * 100f + 0.5f)).ToString(CultureInfo.InvariantCulture);
        }

        public override void Execute()
        {
            Play();
        }
    }

    /// <summary>Bots swap cosmetics as fast as they can while on.</summary>
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class BotsSpazMod : Mod
    {
        private float _interval = 0.15f;

        public BotsSpazMod()
        {
            Name = "Bot Cosmetic Spaz";
            isToggle = true;

            AddSetting(ModSetting.Slider("pb_spaz_iv", "Interval", "Seconds between swaps",
                0.05f, 1f, () => _interval, v =>
                {
                    _interval = v;
                    if (IsActive) BotHost.Send(Js.Cmd("spaz", Js.P("on", true), Js.P("interval", _interval)));
                }, v => v.ToString("0.00", CultureInfo.InvariantCulture) + "s"));
        }

        public override void OnEnable()
        {
            BotHost.Act(Js.Cmd("spaz", Js.P("on", true), Js.P("interval", _interval)));
        }

        public override void OnDisable()
        {
            BotHost.Send(Js.Cmd("spaz", Js.P("on", false)));
        }
    }

    /// <summary>Put cosmetics the bot accounts own on the bots.</summary>
    [ModCategory("PhotonBots")]
    public sealed class BotsCosmeticsMod : Mod
    {
        private string _items = string.Empty;

        public BotsCosmeticsMod()
        {
            Name = "Bot Cosmetics";
            isToggle = false;

            AddSetting(ModSetting.Info("pb_owned", "Owned", "Cosmetic IDs the bot accounts own (shown once a bot joins)",
                () => BotHost.Short(BotHost.Owned, 10)));
            AddSetting(ModSetting.Text("pb_items", "Cosmetic IDs", "IDs to wear, separated by commas or spaces",
                () => _items, v => _items = v ?? string.Empty));
            AddSetting(ModSetting.Button("pb_wear", "Wear", "Bots wear only the IDs above", "Wear",
                () => Wear()));
            AddSetting(ModSetting.Button("pb_wear_all", "Wear everything owned", "Bots put on every owned item", "All",
                () => BotHost.Act(Js.Cmd("cosmetics", Js.P("items", BotHost.Owned.ToArray()), Js.P("only", true)))));
            AddSetting(ModSetting.Button("pb_clear", "Remove all", "Bots take every cosmetic off", "Clear",
                () => BotHost.Act(Js.Cmd("cosmetics", Js.P("items", string.Empty), Js.P("only", true)))));
        }

        private void Wear()
        {
            if (_items.Trim().Length == 0)
            {
                BotHost.AddLog("Type cosmetic IDs first (see Owned).");
                return;
            }
            BotHost.Act(Js.Cmd("cosmetics", Js.P("items", _items.Trim()), Js.P("only", true)));
        }

        public override void Execute()
        {
            Wear();
        }
    }

    /// <summary>Rename the bots or change their colour.</summary>
    [ModCategory("PhotonBots")]
    public sealed class BotsLookMod : Mod
    {
        private string _name = string.Empty;
        private int _r = 9;
        private int _g = 0;
        private int _b = 0;

        public BotsLookMod()
        {
            Name = "Bot Name & Colour";
            isToggle = false;

            AddSetting(ModSetting.Text("pb_rename", "New name", "Bots rejoin with this name",
                () => _name, v => _name = v ?? string.Empty));
            AddSetting(ModSetting.Button("pb_rename_go", "Rename", "Apply the name above", "Rename",
                () =>
                {
                    if (_name.Trim().Length == 0) BotHost.AddLog("Type a name first.");
                    else BotHost.Act(Js.Cmd("name", Js.P("name", _name.Trim())));
                }));
            AddSetting(ModSetting.Stepper("pb_r", "Red", "0-9, like the game's colour screen", 0, 9, () => _r, v => _r = v));
            AddSetting(ModSetting.Stepper("pb_g", "Green", "0-9", 0, 9, () => _g, v => _g = v));
            AddSetting(ModSetting.Stepper("pb_b", "Blue", "0-9", 0, 9, () => _b, v => _b = v));
            AddSetting(ModSetting.Button("pb_colour_go", "Set colour", "Apply the colour above", "Apply",
                () => Colour()));
        }

        private void Colour()
        {
            BotHost.Act(Js.Cmd("colour", Js.P("r", _r), Js.P("g", _g), Js.P("b", _b), Js.P("scale", 9)));
        }

        public override void Execute()
        {
            Colour();
        }
    }
}
