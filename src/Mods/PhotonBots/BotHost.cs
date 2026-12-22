using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NonsenseMenu.Mods.Util;

namespace NonsenseMenu.Mods.PhotonBots
{
    /// <summary>
    /// PhotonBots: runs the Rust bot engine (photonbots-engine.exe) as a child
    /// process and drives it over stdin with the same JSON commands the desktop
    /// GUI sends. Accounts come from BepInEx\config\accounts.txt.
    /// Shared by every mod on the PhotonBots page (macOS window and Dear ImGui).
    /// </summary>
    internal static class BotHost
    {
        internal static readonly string[] Modes =
        {
            "idle", "follow", "walk", "orbit", "hover", "cycle", "scar", "stick", "swarm", "figure8", "spiral", "train", "mirror", "cock", "bounce", "zigzag",
            "halo", "wave", "box", "tornado", "pendulum", "helix", "scatter", "kiss", "cage", "flower", "bob", "copy", "grab",
        };

        internal static readonly string[] Gestures =
        {
            "none", "wave", "clap", "cheer", "tpose", "flap", "floss", "disco", "robot", "salute", "headbang", "bounce", "spin", "party",
        };

        // ── settings shared by the mods ──
        internal static string FolderOverride = string.Empty;
        internal static int Count = 1;
        internal static string Nick = "PBOT{RAND(3)}";
        internal static string Mode = "orbit";
        internal static string Gesture = "none";

        // ── live state from the engine ──
        internal static readonly List<KeyValuePair<string, string>> Accounts = new List<KeyValuePair<string, string>>();
        internal static readonly List<string> Humans = new List<string>();
        /// <summary>Bot actor number in the room -> account user (from [PLAYERS]).</summary>
        internal static readonly Dictionary<int, string> BotActors = new Dictionary<int, string>();
        /// <summary>Bots go wherever you go (room / region changes).</summary>
        internal static bool AutoJoin = true;
        internal static readonly List<string> Owned = new List<string>();
        internal static readonly List<string> Log = new List<string>();
        internal static string Follow = string.Empty;
        internal static string ModeNow = string.Empty;
        internal static string SoundNow = string.Empty;

        private static Process _proc;
        private static readonly ConcurrentQueue<string> Lines = new ConcurrentQueue<string>();
        private static string _engineRoom = string.Empty;
        private static string _engineRegion = string.Empty;

        internal static bool Running
        {
            get
            {
                try { return _proc != null && !_proc.HasExited; }
                catch { return false; }
            }
        }

        internal static int InRoom
        {
            get { return Accounts.Count(a => a.Value == "room"); }
        }

        internal static string EngineRoom
        {
            get { return _engineRoom; }
        }

        // ───────────────────────── paths ─────────────────────────

        /// <summary>BepInEx\config\accounts.txt</summary>
        internal static string AccountsFile
        {
            get { return Path.Combine(BepInEx.Paths.ConfigPath, "accounts.txt"); }
        }

        /// <summary>Folder with config.json and the engine (Desktop\PhotonBots unless overridden).</summary>
        internal static string Root
        {
            get
            {
                var candidates = new List<string>();
                if (!string.IsNullOrWhiteSpace(FolderOverride)) candidates.Add(FolderOverride.Trim().Trim('"'));
                string env = Environment.GetEnvironmentVariable("PHOTONBOTS_HOME");
                if (!string.IsNullOrWhiteSpace(env)) candidates.Add(env);
                candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "PhotonBots"));
                candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "PhotonBots"));
                foreach (string c in candidates)
                {
                    try
                    {
                        if (File.Exists(Path.Combine(c, "config.json")) && File.Exists(ExePath(c))) return c;
                    }
                    catch { }
                }
                return null;
            }
        }

        internal static string ExePath(string root)
        {
            string built = Path.Combine(root, "engine", "target", "release", "photonbots-engine.exe");
            return File.Exists(built) ? built : Path.Combine(root, "photonbots-engine.exe");
        }

        /// <summary>Lines in accounts.txt that are not blank or comments. Makes a template when missing.</summary>
        internal static int AccountLines()
        {
            try
            {
                string file = AccountsFile;
                if (!File.Exists(file))
                {
                    File.WriteAllText(file,
                        "# PhotonBots accounts (NonsenseMenu) - one Steam account per line:\n" +
                        "#   username:password\n" +
                        "#   username:password:sharedSecret   (Steam Guard mobile secret, optional)\n" +
                        "# Lines starting with # are ignored.\n");
                    return 0;
                }
                return File.ReadAllLines(file).Count(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith("#", StringComparison.Ordinal));
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>Sound folder (empty = PhotonBots\voice\soundboard).</summary>
        internal static string SoundFolderOverride = string.Empty;

        internal static string SoundDir
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(SoundFolderOverride)) return SoundFolderOverride.Trim().Trim('"');
                string root = Root;
                return root == null ? null : Path.Combine(root, "voice", "soundboard");
            }
        }

        internal static string SoundPath(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (Path.IsPathRooted(name)) return name;
            string dir = SoundDir;
            return dir == null ? null : Path.Combine(dir, name);
        }

        /// <summary>Work handed back from background threads (Explorer pickers), run by <see cref="Pump"/>.</summary>
        private static readonly ConcurrentQueue<Action> MainThread = new ConcurrentQueue<Action>();

        private static bool _picking;

        /// <summary>
        /// Opens a File Explorer window (through PowerShell) to pick a file. <paramref name="apply"/>
        /// gets the full path on the game's main thread; nothing happens when the window is cancelled.
        /// </summary>
        internal static void PickFile(string title, string filter, string startDir, Action<string> apply)
        {
            const string script =
                "Add-Type -AssemblyName System.Windows.Forms; " +
                "$o = New-Object System.Windows.Forms.Form; $o.TopMost = $true; $o.ShowInTaskbar = $false; $o.Opacity = 0; $o.Show(); $o.Activate(); " +
                "$d = New-Object System.Windows.Forms.OpenFileDialog; $d.Title = $env:PB_TITLE; $d.Filter = $env:PB_FILTER; " +
                "if ($env:PB_START -and (Test-Path -LiteralPath $env:PB_START)) { $d.InitialDirectory = $env:PB_START }; " +
                "if ($d.ShowDialog($o) -eq 'OK') { $d.FileName }; $o.Close()";
            Pick(script, title, filter, startDir, apply);
        }

        /// <summary>Opens a File Explorer window (through PowerShell) to pick a folder.</summary>
        internal static void PickFolder(string title, string startDir, Action<string> apply)
        {
            // An Explorer-style open window that accepts a folder: open the folder, then press Open.
            const string script =
                "Add-Type -AssemblyName System.Windows.Forms; " +
                "$o = New-Object System.Windows.Forms.Form; $o.TopMost = $true; $o.ShowInTaskbar = $false; $o.Opacity = 0; $o.Show(); $o.Activate(); " +
                "$d = New-Object System.Windows.Forms.OpenFileDialog; $d.Title = $env:PB_TITLE; " +
                "$d.ValidateNames = $false; $d.CheckFileExists = $false; $d.CheckPathExists = $true; $d.FileName = 'Select this folder'; " +
                "if ($env:PB_START -and (Test-Path -LiteralPath $env:PB_START)) { $d.InitialDirectory = $env:PB_START }; " +
                "if ($d.ShowDialog($o) -eq 'OK') { Split-Path -Parent $d.FileName }; $o.Close()";
            Pick(script, title, null, startDir, apply);
        }

        private static void Pick(string script, string title, string filter, string startDir, Action<string> apply)
        {
            if (_picking)
            {
                AddLog("An Explorer window is already open (it may be behind the game).");
                return;
            }
            _picking = true;
            AddLog("Opened File Explorer: pick in the window (Alt+Tab if it is behind the game).");
            var env = new Dictionary<string, string>
            {
                { "PB_TITLE", title ?? "PhotonBots" },
                { "PB_FILTER", filter ?? string.Empty },
                { "PB_START", startDir ?? string.Empty },
            };
            RunPowerShell(script, env, lines =>
            {
                string path = lines.Select(l => l.Trim()).LastOrDefault(l => l.Length > 0);
                MainThread.Enqueue(() =>
                {
                    _picking = false;
                    if (string.IsNullOrEmpty(path)) return;
                    apply(path);
                    AddLog("Picked " + path);
                });
            }, () => MainThread.Enqueue(() => _picking = false));
        }

        /// <summary>Shows accounts.txt selected in File Explorer.</summary>
        internal static void ShowAccountsInExplorer()
        {
            AccountLines(); // makes the template when missing
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + AccountsFile + "\"") { UseShellExecute = false });
            }
            catch (Exception e)
            {
                AddLog("Could not open Explorer: " + e.Message);
            }
        }

        /// <summary>Voices PowerShell (Windows SAPI) can speak with, for text-to-speech.</summary>
        internal static readonly List<string> Voices = new List<string>();

        internal static void LoadVoices()
        {
            const string script =
                "Add-Type -AssemblyName System.Speech; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
                "$s.GetInstalledVoices() | ForEach-Object { $_.VoiceInfo.Name }; $s.Dispose()";
            RunPowerShell(script, null, lines =>
            {
                lock (Voices)
                {
                    Voices.Clear();
                    Voices.AddRange(lines.Where(l => l.Trim().Length > 0).Select(l => l.Trim()));
                }
                Lines.Enqueue("PowerShell voices: " + (lines.Count == 0 ? "none found" : string.Join(", ", lines)));
            });
        }

        private static void RunPowerShell(string script, Dictionary<string, string> env, Action<List<string>> done, Action failed = null)
        {
            new System.Threading.Thread(() =>
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = "-NoProfile -NonInteractive -STA -Command \"" + script.Replace("\"", "\\\"") + "\"",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                    };
                    if (env != null)
                    {
                        foreach (KeyValuePair<string, string> pair in env) psi.EnvironmentVariables[pair.Key] = pair.Value ?? string.Empty;
                    }
                    using (Process p = Process.Start(psi))
                    {
                        var lines = new List<string>();
                        string line;
                        while ((line = p.StandardOutput.ReadLine()) != null) lines.Add(line);
                        p.WaitForExit(60000);
                        done?.Invoke(lines);
                    }
                }
                catch (Exception e)
                {
                    Lines.Enqueue("PowerShell failed: " + e.Message);
                    failed?.Invoke();
                }
            }) { IsBackground = true }.Start();
        }

        internal static List<string> Sounds()
        {
            try
            {
                string dir = SoundDir;
                if (dir == null || !Directory.Exists(dir)) return new List<string>();
                return Directory.GetFiles(dir)
                    .Select(Path.GetFileName)
                    .Where(n =>
                    {
                        string l = n.ToLowerInvariant();
                        return l.EndsWith(".mp3", StringComparison.Ordinal) || l.EndsWith(".wav", StringComparison.Ordinal) ||
                               l.EndsWith(".mp4", StringComparison.Ordinal) || l.EndsWith(".m4a", StringComparison.Ordinal);
                    })
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch
            {
                return new List<string>();
            }
        }

        // ───────────────────────── the game ─────────────────────────

        internal static bool GameInRoom
        {
            get
            {
                try { return NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom; }
                catch { return false; }
            }
        }

        internal static string GameRoom
        {
            get
            {
                try { return NetworkSystem.Instance != null ? NetworkSystem.Instance.RoomName ?? string.Empty : string.Empty; }
                catch { return string.Empty; }
            }
        }

        internal static string GameRegion
        {
            get
            {
                string r = string.Empty;
                try { if (NetworkSystem.Instance != null) r = NetworkSystem.Instance.CurrentRegion ?? string.Empty; }
                catch { }
                r = r.Trim().ToLowerInvariant();
                int slash = r.IndexOf('/');
                if (slash >= 0) r = r.Substring(0, slash);
                return r.Length == 0 ? "us" : r;
            }
        }

        internal static string MyName
        {
            get
            {
                try { return NetworkSystem.Instance != null ? NetworkSystem.Instance.GetMyNickName() ?? string.Empty : string.Empty; }
                catch { return string.Empty; }
            }
        }

        // ───────────────────────── engine ─────────────────────────

        internal static void AddLog(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            Log.Add(line);
            if (Log.Count > 60) Log.RemoveAt(0);
            Plugin.Log?.LogInfo("[PhotonBots] " + line);
        }

        internal static string LastLog
        {
            get
            {
                Pump();
                return Log.Count > 0 ? Log[Log.Count - 1] : "-";
            }
        }

        /// <summary>Reads queued engine / PowerShell output on the main thread.</summary>
        internal static void Pump()
        {
            int n = 0;
            string line;
            while (n++ < 200 && Lines.TryDequeue(out line)) Handle(line);
            Action act;
            while (MainThread.TryDequeue(out act))
            {
                try { act(); }
                catch (Exception e) { AddLog("PhotonBots: " + e.Message); }
            }
        }

        /// <summary>Starts the bots in the room you are in. False (and a log line) when it cannot.</summary>
        internal static bool Start()
        {
            string root = Root;
            if (root == null)
            {
                AddLog("PhotonBots folder not found: set it on the Run Bots settings page.");
                return false;
            }
            if (AccountLines() == 0)
            {
                AddLog("No accounts: add username:password lines to " + AccountsFile);
                return false;
            }

            Stop();
            // Standby: the bots sign in and wait ("online"); Join Me sends them to your room.
            _engineRoom = string.Empty;
            _engineRegion = string.Empty;
            var args = new List<string>
            {
                "--accounts", AccountsFile, "--standby",
                "--region", GameRegion + "/*", "--regions", GameRegion,
                "--count", Math.Max(1, Count).ToString(CultureInfo.InvariantCulture),
                "--nick", string.IsNullOrWhiteSpace(Nick) ? "PBOT{RAND(3)}" : Nick,
                "--move", Mode,
            };

            // Always use the build the game is running now. The engine's config.json
            // has a build number too, but it goes stale after every Gorilla Tag
            // update and bots on an old AppVersion cannot see the player's room.
            string gameVersion = GameApi.GameAppVersion;
            if (gameVersion.Length > 0)
            {
                args.Add("--app-version");
                args.Add(gameVersion + "_" + Photon.Pun.PhotonNetwork.PunVersion);
                args.Add("--voice-version");
                args.Add(gameVersion);
                args.Add("--auth-version");
                args.Add(gameVersion);
            }

            string me = MyName;
            if (me.Length > 0)
            {
                args.Add("--follow");
                args.Add(me);
            }
            if (Gesture != "none")
            {
                args.Add("--gesture");
                args.Add(Gesture);
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = ExePath(root),
                    Arguments = string.Join(" ", args.Select(Quote)),
                    WorkingDirectory = root,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                };
                var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
                p.OutputDataReceived += (s, e) => { if (e.Data != null) Lines.Enqueue(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) Lines.Enqueue("[ERROR] " + e.Data); };
                p.Exited += (s, e) => Lines.Enqueue("[engine exited]");
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                _proc = p;
                Owned.Clear();
                AddLog("Signing in " + Math.Max(1, Count) + " bot(s); they wait online until you press Join Me");
                return true;
            }
            catch (Exception e)
            {
                AddLog("Could not start the engine: " + e.Message);
                return false;
            }
        }

        /// <summary>Asks the engine to leave cleanly; kills it if it has not gone after a few seconds.</summary>
        internal static void Stop(int waitMs = 0)
        {
            Process p = _proc;
            _proc = null;
            Accounts.Clear();
            Humans.Clear();
            if (p == null) return;
            try
            {
                if (p.HasExited) return;
                try
                {
                    p.StandardInput.WriteLine("{\"cmd\":\"quit\"}");
                    p.StandardInput.Flush();
                }
                catch { }
                if (waitMs > 0 && p.WaitForExit(waitMs)) return;
                Process victim = p;
                new System.Threading.Thread(() =>
                {
                    try { if (!victim.WaitForExit(4000)) victim.Kill(); }
                    catch { }
                }) { IsBackground = true }.Start();
                AddLog("Bots stopping");
            }
            catch { }
        }

        /// <summary>Sends one JSON command. Quiet when the engine is not running (settings loading).</summary>
        internal static bool Send(string json)
        {
            Process p = _proc;
            if (p == null) return false;
            try
            {
                if (p.HasExited) return false;
                p.StandardInput.WriteLine(json);
                p.StandardInput.Flush();
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Send from a button: tells the user when the bots are not running.</summary>
        internal static void Act(string json)
        {
            if (!Send(json)) AddLog("Start the bots first (Run Bots).");
        }

        /// <summary>Reads engine output and follows you when you change room. Called every frame by Run Bots.</summary>
        internal static void Tick()
        {
            Pump();

            if (!Running || !AutoJoin) return;
            string room = GameRoom;
            string region = GameRegion;
            if (GameInRoom && room.Length > 0 && (room != _engineRoom || region != _engineRegion))
            {
                if (region != _engineRegion) Send(Js.Cmd("region", Js.P("region", region + "/*")));
                _engineRoom = room;
                _engineRegion = region;
                Send(Js.Cmd("room", Js.P("room", room)));
                AddLog("You moved to " + room + (InRoom > 0 ? ": bringing the bots in your room" : string.Empty));
            }
        }

        /// <summary>Send every online bot to the room you are in now (Join My Room).</summary>
        internal static void JoinMyRoom()
        {
            JoinMe(null, true);
        }

        private static void Handle(string line)
        {
            if (line.StartsWith("[ACCOUNTS] ", StringComparison.Ordinal))
            {
                string j = line.Substring(11);
                List<string> users = Js.All(j, "user");
                List<string> states = Js.All(j, "status");
                Accounts.Clear();
                for (int i = 0; i < users.Count; i++)
                {
                    Accounts.Add(new KeyValuePair<string, string>(users[i], i < states.Count ? states[i] : "?"));
                }
                Follow = Js.All(j, "follow").FirstOrDefault() ?? string.Empty;
                ModeNow = Js.All(j, "modes").LastOrDefault() ?? string.Empty;
                SoundNow = Js.All(j, "sound").FirstOrDefault() ?? string.Empty;
            }
            else if (line.StartsWith("[PLAYERS] ", StringComparison.Ordinal))
            {
                string j = line.Substring(10);
                List<string> names = Js.All(j, "name");
                List<string> bots = Js.All(j, "bot");
                List<string> actors = Js.All(j, "actor");
                List<string> users = Js.All(j, "user");
                BotActors.Clear();
                for (int i = 0; i < actors.Count && i < users.Count; i++)
                {
                    int nr;
                    if (users[i].Length > 0 && int.TryParse(actors[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out nr)) BotActors[nr] = users[i];
                }
                Humans.Clear();
                for (int i = 0; i < names.Count; i++)
                {
                    bool bot = i < bots.Count && bots[i] == "true";
                    if (!bot && names[i].Length > 0) Humans.Add(names[i]);
                }
            }
            else if (line.StartsWith("[COSMETICS] ", StringComparison.Ordinal))
            {
                foreach (string id in Js.All(line.Substring(12), "id"))
                {
                    if (!Owned.Contains(id)) Owned.Add(id);
                }
            }
            else
            {
                // drop the engine's "hh:mm:ss.mmm " timestamp
                AddLog(line.Length > 13 && line[2] == ':' ? line.Substring(13) : line);
            }
        }

        private static string Quote(string a)
        {
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
            return "\"" + a.Replace("\\\"", "\\\\\"").Replace("\"", "\\\"") + "\"";
        }

        // ───────────────────────── summaries for Info rows ─────────────────────────

        /// <summary>Why Run Bots is waiting (null when it is not).</summary>
        internal static string Waiting;

        /// <summary>What stops the bots from starting right now, or null when they can.</summary>
        internal static string Blocker()
        {
            if (Root == null) return "PhotonBots folder not found: press Browse PhotonBots folder (Run Bots settings).";
            if (AccountLines() == 0) return "No accounts yet: press Sign in with QR to add one.";
            return null;
        }

        /// <summary>A NonsenseMenu toast, if the menu is up.</summary>
        internal static void Toast(string title, string message)
        {
            try
            {
                NonsenseMenu.Menu.NonsenseMenuBehaviour menu = NonsenseMenu.Menu.NonsenseMenuBehaviour.Instance;
                if (menu != null) menu.ShowToast(title, message);
            }
            catch { }
            AddLog(message);
        }

        internal static string Status
        {
            get
            {
                if (!Running && !string.IsNullOrEmpty(Waiting)) return Waiting;
                if (Running) return StateSummary();
                return "Stopped";
            }
        }

        /// <summary>"2 online, 1 in your room, 1 failed" for the Info rows.</summary>
        internal static string StateSummary()
        {
            var parts = new List<string>();
            string[] order = { "login", "joining", "online", "room", "failed", "banned" };
            foreach (string st in order)
            {
                int n = Accounts.Count(a => a.Value == st);
                if (n > 0) parts.Add(n + " " + StateWord(st));
            }
            return parts.Count == 0 ? "signing in..." : string.Join(", ", parts);
        }

        internal static string StateWord(string state)
        {
            switch (state)
            {
                case "login": return "signing in";
                case "joining": return "joining";
                case "online": return "online";
                case "room": return "in your room";
                case "failed": return "failed";
                case "banned": return "banned";
                default: return "not started";
            }
        }

        internal static int CountState(string state)
        {
            return Accounts.Count(a => a.Value == state);
        }

        /// <summary>Send bots to the room you are in: the named bots, or every online bot when all is true.</summary>
        internal static void JoinMe(string[] bots, bool all, int count = 1)
        {
            if (!Running)
            {
                AddLog("Start the bots first (Run Bots).");
                return;
            }
            if (!GameInRoom || GameRoom.Length == 0)
            {
                AddLog("Join a room first: the bots go to the room you are in.");
                return;
            }
            if (GameRegion != _engineRegion) Send(Js.Cmd("region", Js.P("region", GameRegion + "/*")));
            if (GameRoom != _engineRoom) Send(Js.Cmd("room", Js.P("room", GameRoom)));
            _engineRoom = GameRoom;
            _engineRegion = GameRegion;
            if (all) Send(Js.Cmd("join", Js.P("all", true)));
            else if (bots != null) Send(Js.Cmd("join", Js.P("bots", bots)));
            else Send(Js.Cmd("join", Js.P("count", Math.Max(1, count))));
            AddLog("Joining " + _engineRoom);
        }

        internal static string Short(IEnumerable<string> items, int max)
        {
            List<string> list = items.ToList();
            if (list.Count == 0) return "-";
            string text = string.Join(", ", list.Take(max));
            return list.Count > max ? text + " (+" + (list.Count - max) + ")" : text;
        }
    }

    /// <summary>Tiny JSON helpers (engine output is simple, flat JSON).</summary>
    internal static class Js
    {
        internal static string Str(string s)
        {
            return "\"" + (s ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        internal static KeyValuePair<string, object> P(string key, object value)
        {
            return new KeyValuePair<string, object>(key, value);
        }

        internal static string Cmd(string cmd, params KeyValuePair<string, object>[] kv)
        {
            var sb = new StringBuilder("{\"cmd\":" + Str(cmd));
            foreach (KeyValuePair<string, object> pair in kv)
            {
                sb.Append(',').Append(Str(pair.Key)).Append(':');
                object v = pair.Value;
                switch (v)
                {
                    case null: sb.Append("null"); break;
                    case bool b: sb.Append(b ? "true" : "false"); break;
                    case string s: sb.Append(Str(s)); break;
                    case string[] arr: sb.Append('[').Append(string.Join(",", arr.Select(Str))).Append(']'); break;
                    case float[] nums: sb.Append('[').Append(string.Join(",", nums.Select(n => n.ToString(CultureInfo.InvariantCulture)))).Append(']'); break;
                    case float f: sb.Append(f.ToString(CultureInfo.InvariantCulture)); break;
                    case double d: sb.Append(d.ToString(CultureInfo.InvariantCulture)); break;
                    default: sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); break;
                }
            }
            return sb.Append('}').ToString();
        }

        /// <summary>All values of a field in a JSON text, in order ("user":"x" gives x).</summary>
        internal static List<string> All(string json, string key)
        {
            var list = new List<string>();
            string pat = "\"" + key + "\":";
            int i = 0;
            while ((i = json.IndexOf(pat, i, StringComparison.Ordinal)) >= 0)
            {
                i += pat.Length;
                while (i < json.Length && json[i] == ' ') i++;
                if (i < json.Length && json[i] == '"')
                {
                    var sb = new StringBuilder();
                    for (i++; i < json.Length && json[i] != '"'; i++)
                    {
                        if (json[i] == '\\' && i + 1 < json.Length)
                        {
                            i++;
                            sb.Append(json[i] == 'n' ? '\n' : json[i]);
                        }
                        else
                        {
                            sb.Append(json[i]);
                        }
                    }
                    list.Add(sb.ToString());
                }
                else
                {
                    int j = i;
                    while (j < json.Length && ",}]".IndexOf(json[j]) < 0) j++;
                    list.Add(json.Substring(i, j - i).Trim());
                    i = j;
                }
            }
            return list;
        }
    }
}
