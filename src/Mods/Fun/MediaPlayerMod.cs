using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using BepInEx;
using CascadeMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Video;

namespace CascadeMenu.Mods.Fun
{
    /// <summary>
    /// Media Player: plays a sound or video from your PC, or a YouTube link,
    /// through the speakers in the map and on the city TV screen.
    ///
    /// Everything here is local: only you hear and see it. Other players keep
    /// hearing the normal game music and seeing the normal TV.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Fun")]
    public sealed class MediaPlayerMod : Mod
    {
        internal static MediaPlayerMod Instance;

        private static readonly string[] Targets = { "Speakers", "TV screen", "TV + speakers", "Just me (no position)" };
        private static readonly string[] Ranges = { "Nearby (60 m)", "Whole map", "Nearest one" };
        private static readonly string[] Screens = { "Nearest screen", "All screens" };

        internal int Target = 2;
        internal int Range;
        internal int ScreenChoice;
        internal float Volume = 0.8f;
        internal bool Loop;
        internal bool MuteGame = true;
        internal bool FlipY;
        internal bool FlipX;
        private string _url = string.Empty;

        public MediaPlayerMod()
        {
            Name = "Media Player";
            isToggle = true;
            Instance = this;

            AddSetting(ModSetting.Info("external", "Uses outside program",
                "Note: the file picker is a Windows dialog opened through PowerShell, and Open folder uses File Explorer. Playing needs neither",
                () => "PowerShell (file picker only)"));
            AddSetting(ModSetting.Info("status", "Now playing", "What the player is doing",
                () => MediaEngine.Status, () => MediaEngine.Busy));
            AddSetting(ModSetting.Dropdown("target", "Play on",
                "Speakers in the map, the city TV, or both. Only you hear and see it.",
                Targets, () => Target, v => Target = v));
            AddSetting(ModSetting.Button("pick", "Play a file from your PC",
                "MP3, WAV or OGG sound, or an MP4 / WEBM / MOV video", "Browse...",
                () => MediaFiles.Pick(path => { if (path != null) MediaEngine.Play(path); })));
            AddSetting(ModSetting.Text("url", "YouTube link",
                "Paste a YouTube link (needs yt-dlp, see below)", () => _url, v => _url = (v ?? string.Empty).Trim()));
            AddSetting(ModSetting.Button("yt", "Play YouTube link",
                "Downloads the video once (kept in the Media folder), then plays it", "Play",
                () => MediaFiles.YouTube(_url, Target == 0, path => { if (path != null) MediaEngine.Play(path); })));
            AddSetting(ModSetting.Button("pause", "Pause / resume", "Pause or continue what is playing", "Pause",
                MediaEngine.TogglePause));
            AddSetting(ModSetting.Button("stop", "Stop", "Stop and give the speakers and TV back to the game", "Stop",
                () => MediaEngine.Stop("Stopped")));
            AddSetting(ModSetting.Slider("volume", "Volume", "How loud it plays", 0f, 1f,
                () => Volume, v => Volume = v, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Toggle("loop", "Loop", "Start again when it ends", () => Loop, v => Loop = v));
            AddSetting(ModSetting.Toggle("mute", "Mute game music", "Silence the speakers' and TV's own sound while yours plays",
                () => MuteGame, v => MuteGame = v));
            AddSetting(ModSetting.Dropdown("range", "Which speakers", "Speakers near you, every speaker in the map, or just the closest",
                Ranges, () => Range, v => Range = v));
            AddSetting(ModSetting.Dropdown("screens", "Which TV", "The closest screen or every screen in the map",
                Screens, () => ScreenChoice, v => ScreenChoice = v));
            AddSetting(ModSetting.Toggle("flipy", "Flip TV upside down", "Turn on if the video shows upside down",
                () => FlipY, v => FlipY = v));
            AddSetting(ModSetting.Toggle("flipx", "Flip TV sideways", "Turn on if the video shows mirrored",
                () => FlipX, v => FlipX = v));
            AddSetting(ModSetting.Info("ytdlp", "yt-dlp", "The free tool that downloads YouTube videos",
                MediaFiles.ToolStatus, () => MediaFiles.YtDlpPath == null));
            AddSetting(ModSetting.Button("getytdlp", "Get yt-dlp",
                "Downloads yt-dlp.exe from its official GitHub page into the Media folder", "Download",
                MediaFiles.DownloadYtDlp));
            AddSetting(ModSetting.Button("folder", "Media folder",
                "Open BepInEx/config/CascadeMenu/Media (put ffmpeg.exe here for HD YouTube)", "Open",
                MediaFiles.OpenFolder));
        }

        public override void OnDisable()
        {
            MediaEngine.Stop("Stopped");
        }
    }

    // =====================================================================
    // Files: PC picker, yt-dlp
    // =====================================================================
    internal static class MediaFiles
    {
        private static readonly ConcurrentQueue<Action> MainThread = new ConcurrentQueue<Action>();
        private static bool _picking;
        private static bool _downloading;
        private static UnityWebRequest _toolRequest;

        internal static readonly string[] AudioExtensions = { ".mp3", ".wav", ".ogg" };

        internal static string Folder
        {
            get
            {
                string root = !string.IsNullOrEmpty(Paths.ConfigPath)
                    ? Paths.ConfigPath
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BepInEx", "config");
                return Path.Combine(root, "CascadeMenu", "Media");
            }
        }

        private static string CacheFolder
        {
            get { return Path.Combine(Folder, "YouTube"); }
        }

        private static void EnsureFolders()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                Directory.CreateDirectory(CacheFolder);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Media folder: " + exception.Message);
            }
        }

        /// <summary>Runs queued work on Unity's thread (called by the engine every frame).</summary>
        internal static void Pump()
        {
            Action action;
            while (MainThread.TryDequeue(out action))
            {
                try { action(); }
                catch (Exception exception) { Plugin.Log?.LogWarning("Media: " + exception.Message); }
            }
            PumpToolDownload();
        }

        private static void Post(Action action)
        {
            MainThread.Enqueue(action);
            MediaEngine.Ensure();
        }

        internal static bool IsAudio(string path)
        {
            string ext = Path.GetExtension(path ?? string.Empty).ToLowerInvariant();
            return Array.IndexOf(AudioExtensions, ext) >= 0;
        }

        internal static void OpenFolder()
        {
            EnsureFolders();
            try
            {
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + Folder + "\"", UseShellExecute = true });
            }
            catch (Exception exception)
            {
                ModKit.Notify("Media Player", "Could not open the folder: " + exception.Message);
            }
        }

        // ---------------------------------------------------------------
        // PC file picker (a Windows dialog on a worker thread: no freeze)
        // ---------------------------------------------------------------
        internal static void Pick(Action<string> done)
        {
            if (_picking)
            {
                ModKit.Notify("Media Player", "A file dialog is already open.");
                return;
            }
            _picking = true;
            EnsureFolders();
            MediaEngine.Ensure();
            string start = Folder.Replace("'", "''");
            ModKit.Notify("Media Player", "Pick a sound or video in the Windows dialog.");

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string picked = null;
                try
                {
                    string script =
                        "Add-Type -AssemblyName System.Windows.Forms; " +
                        "$d = New-Object System.Windows.Forms.OpenFileDialog; " +
                        "$d.Title = 'Pick a sound or video'; " +
                        "$d.Filter = 'Sound or video (*.mp3;*.wav;*.ogg;*.mp4;*.webm;*.mov;*.m4v)|*.mp3;*.wav;*.ogg;*.mp4;*.webm;*.mov;*.m4v|All files (*.*)|*.*'; " +
                        "$d.InitialDirectory = '" + start + "'; " +
                        "$f = New-Object System.Windows.Forms.Form; $f.TopMost = $true; " +
                        "if ($d.ShowDialog($f) -eq [System.Windows.Forms.DialogResult]::OK) { [Console]::Out.Write($d.FileName) }; " +
                        "$f.Dispose();";
                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = "-NoProfile -NonInteractive -STA -WindowStyle Hidden -Command \"" + script + "\"",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        CreateNoWindow = true
                    };
                    using (Process process = Process.Start(psi))
                    {
                        string output = process.StandardOutput.ReadToEnd();
                        process.WaitForExit();
                        output = (output ?? string.Empty).Trim();
                        if (output.Length > 0 && File.Exists(output)) picked = output;
                    }
                }
                catch (Exception exception)
                {
                    Post(() => ModKit.Notify("Media Player", "The file dialog failed: " + exception.Message));
                }
                finally
                {
                    _picking = false;
                }
                string result = picked;
                Post(() => done(result));
            });
        }

        // ---------------------------------------------------------------
        // yt-dlp
        // ---------------------------------------------------------------
        internal static string YtDlpPath
        {
            get { return FindTool("yt-dlp.exe"); }
        }

        private static string FfmpegPath
        {
            get { return FindTool("ffmpeg.exe"); }
        }

        private static float _nextToolCheck;
        private static readonly Dictionary<string, string> ToolCache = new Dictionary<string, string>();

        /// <summary>Looks in the Media folder, then on PATH. Checked at most every 2 s.</summary>
        private static string FindTool(string exe)
        {
            if (Time.unscaledTime >= _nextToolCheck)
            {
                _nextToolCheck = Time.unscaledTime + 2f;
                ToolCache.Clear();
            }
            string cached;
            if (ToolCache.TryGetValue(exe, out cached)) return cached;

            string found = null;
            try
            {
                string local = Path.Combine(Folder, exe);
                if (File.Exists(local)) found = local;
                if (found == null)
                {
                    string path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                    foreach (string dir in path.Split(Path.PathSeparator))
                    {
                        if (string.IsNullOrWhiteSpace(dir)) continue;
                        string candidate = Path.Combine(dir.Trim().Trim('"'), exe);
                        if (File.Exists(candidate)) { found = candidate; break; }
                    }
                }
            }
            catch { }
            ToolCache[exe] = found;
            return found;
        }

        internal static string ToolStatus()
        {
            if (_downloading) return "Downloading yt-dlp...";
            string yt = YtDlpPath;
            if (yt == null) return "Missing: press Get yt-dlp";
            return FfmpegPath != null ? "Ready (HD with ffmpeg)" : "Ready (add ffmpeg.exe for HD)";
        }

        internal static void DownloadYtDlp()
        {
            if (_downloading) return;
            EnsureFolders();
            MediaEngine.Ensure();
            string target = Path.Combine(Folder, "yt-dlp.exe");
            string temp = target + ".download";
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            _toolRequest = new UnityWebRequest("https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe", "GET")
            {
                downloadHandler = new DownloadHandlerFile(temp) { removeFileOnAbort = true },
                timeout = 180
            };
            _toolRequest.SendWebRequest();
            _downloading = true;
            ModKit.Notify("Media Player", "Downloading yt-dlp from GitHub...");
        }

        private static void PumpToolDownload()
        {
            if (!_downloading || _toolRequest == null || !_toolRequest.isDone) return;
            _downloading = false;
            string target = Path.Combine(Folder, "yt-dlp.exe");
            string temp = target + ".download";
            bool ok = _toolRequest.result == UnityWebRequest.Result.Success;
            string error = _toolRequest.error;
            _toolRequest.Dispose();
            _toolRequest = null;
            if (ok)
            {
                try
                {
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(temp, target);
                    ToolCache.Clear();
                    ModKit.Notify("Media Player", "yt-dlp is ready. Paste a YouTube link and press Play.");
                    return;
                }
                catch (Exception exception) { error = exception.Message; }
            }
            ModKit.Notify("Media Player", "yt-dlp download failed: " + error);
        }

        private static readonly Regex VideoId = new Regex(@"(?:v=|youtu\.be/|shorts/|live/|embed/)([A-Za-z0-9_-]{11})", RegexOptions.Compiled);
        private static bool _ytRunning;

        /// <summary>
        /// Downloads a YouTube link once into Media/YouTube and hands back the
        /// file. Speakers-only with ffmpeg gets an MP3 (so every speaker plays);
        /// otherwise an MP4 video (HD when ffmpeg is there to merge it).
        /// </summary>
        internal static void YouTube(string url, bool audioOnly, Action<string> done)
        {
            url = (url ?? string.Empty).Trim().Trim('"', '\'');
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                ModKit.Notify("Media Player", "Paste a full link first, like https://youtu.be/...");
                return;
            }
            if (url.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0)
            {
                ModKit.Notify("Media Player", "That link has characters it can't use.");
                return;
            }
            string tool = YtDlpPath;
            if (tool == null)
            {
                ModKit.Notify("Media Player", "yt-dlp is missing. Press Get yt-dlp first.");
                return;
            }
            if (_ytRunning)
            {
                ModKit.Notify("Media Player", "Still downloading the last link...");
                return;
            }
            EnsureFolders();
            MediaEngine.Ensure();

            string ffmpeg = FfmpegPath;
            bool mp3 = audioOnly && ffmpeg != null;
            Match idMatch = VideoId.Match(url);
            string id = idMatch.Success ? idMatch.Groups[1].Value : null;

            // Already downloaded? Play it straight away.
            string cached = FindCached(id, mp3);
            if (cached != null)
            {
                done(cached);
                return;
            }

            string format = ffmpeg != null
                ? "bv*[height<=1080][vcodec^=avc1]+ba[ext=m4a]/b[ext=mp4][vcodec^=avc1]/b[ext=mp4]/b"
                : "b[ext=mp4][vcodec^=avc1]/b[ext=mp4]/18/b";
            string args = "--no-playlist --no-part --no-mtime --newline --progress " +
                          "-o \"" + Path.Combine(CacheFolder, "%(id)s" + (mp3 ? ".audio" : string.Empty) + ".%(ext)s") + "\" " +
                          "--print after_move:filepath ";
            if (ffmpeg != null) args += "--ffmpeg-location \"" + Path.GetDirectoryName(ffmpeg) + "\" ";
            args += mp3 ? "-x --audio-format mp3 " : "-f \"" + format + "\" --merge-output-format mp4 ";
            args += "-- \"" + url + "\"";

            _ytRunning = true;
            MediaEngine.Status = "Downloading from YouTube...";
            MediaEngine.Busy = true;
            ModKit.Notify("Media Player", "Downloading the video, it starts by itself when ready.");

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string result = null;
                string lastError = null;
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = tool,
                        Arguments = args,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true,
                        WorkingDirectory = CacheFolder
                    };
                    using (var process = new Process { StartInfo = psi })
                    {
                        DataReceivedEventHandler onLine = (sender, e) =>
                        {
                            string line = e.Data;
                            if (string.IsNullOrEmpty(line)) return;
                            line = line.Trim();
                            if (line.StartsWith("[download]") && line.Contains("%"))
                            {
                                int pct = line.IndexOf('%');
                                int start = line.LastIndexOf(' ', Math.Max(0, pct - 1)) + 1;
                                string amount = pct > start ? line.Substring(start, pct - start) : "";
                                MediaEngine.Status = "Downloading from YouTube... " + amount + "%";
                            }
                            else if (line.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase))
                            {
                                lastError = line;
                            }
                            else
                            {
                                try { if (File.Exists(line)) result = line; } catch { }
                            }
                        };
                        process.OutputDataReceived += onLine;
                        process.ErrorDataReceived += onLine;
                        process.Start();
                        process.BeginOutputReadLine();
                        process.BeginErrorReadLine();
                        if (!process.WaitForExit(10 * 60 * 1000))
                        {
                            try { process.Kill(); } catch { }
                            lastError = "It took more than 10 minutes.";
                        }
                        process.WaitForExit();
                    }
                }
                catch (Exception exception)
                {
                    lastError = exception.Message;
                }
                if (result == null) result = FindCached(id, mp3);
                _ytRunning = false;

                string file = result;
                string error = lastError;
                Post(() =>
                {
                    MediaEngine.Busy = false;
                    if (file == null)
                    {
                        MediaEngine.Status = "YouTube download failed";
                        ModKit.Notify("Media Player", "YouTube download failed. " + (error ?? "Check the link."));
                    }
                    done(file);
                });
            });
        }

        private static string FindCached(string id, bool mp3)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try
            {
                if (!Directory.Exists(CacheFolder)) return null;
                foreach (string file in Directory.GetFiles(CacheFolder, id + ".*"))
                {
                    string name = Path.GetFileName(file);
                    bool isAudio = name.StartsWith(id + ".audio.", StringComparison.OrdinalIgnoreCase);
                    if (isAudio != mp3) continue;
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext == ".mp4" || ext == ".webm" || ext == ".mp3") return file;
                }
            }
            catch { }
            return null;
        }
    }

    // =====================================================================
    // Playback
    // =====================================================================
    internal sealed class MediaEngine : MonoBehaviour
    {
        private static MediaEngine _instance;

        internal static volatile string Status = "Nothing playing";
        internal static bool Busy;

        private static readonly FieldInfo SpeakerSources = AccessTools.Field(typeof(GorillaTag.Audio.LoudSpeakerNetwork), "_speakerSources");
        private static readonly FieldInfo MusicAudio = AccessTools.Field(typeof(MusicSource), "audioSource");
        private static readonly FieldInfo SyncedAudio = AccessTools.Field(typeof(SynchedMusicController), "audioSource");
        private static readonly FieldInfo SyncedAudioArray = AccessTools.Field(typeof(SynchedMusicController), "audioSourceArray");
        private static readonly FieldInfo TargetRenderer = AccessTools.Field(typeof(VODTarget), "targetRenderer");
        private static readonly FieldInfo TargetStatic = AccessTools.Field(typeof(VODTarget), "staticScreen");
        private static readonly FieldInfo TargetUpNext = AccessTools.Field(typeof(VODTarget), "upNext");
        private static readonly FieldInfo PlayerAudio = AccessTools.Field(typeof(VODPlayer), "audioSource");

        private sealed class TvScreen
        {
            public Renderer Renderer;
            public Material Restore;
            public GameObject Static;
            public bool StaticWasOn;
            public Behaviour UpNext;
            public bool UpNextWasOn;
        }

        private string _path;
        private bool _paused;
        private AudioClip _clip;
        private VideoPlayer _video;
        private RenderTexture _texture;
        private Material _screenMaterial;
        private readonly List<AudioSource> _outputs = new List<AudioSource>();
        private readonly List<TvScreen> _screens = new List<TvScreen>();
        private readonly Dictionary<AudioSource, bool> _muted = new Dictionary<AudioSource, bool>();
        private int _token;

        internal static void Ensure()
        {
            if (_instance != null) return;
            var go = new GameObject("CascadeMediaPlayer");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<MediaEngine>();
        }

        private static MediaPlayerMod Settings
        {
            get { return MediaPlayerMod.Instance; }
        }

        private static int Target
        {
            get { return Settings != null ? Settings.Target : 2; }
        }

        private static bool WantsTv
        {
            get { return Target == 1 || Target == 2; }
        }

        private static bool WantsSpeakers
        {
            get { return Target == 0 || Target == 2; }
        }

        internal static void Play(string path)
        {
            Ensure();
            _instance.Begin(path);
        }

        internal static void Stop(string why)
        {
            if (_instance != null) _instance.End(why);
        }

        internal static void TogglePause()
        {
            if (_instance == null || _instance._path == null) return;
            MediaEngine e = _instance;
            e._paused = !e._paused;
            if (e._video != null)
            {
                if (e._paused) e._video.Pause();
                else e._video.Play();
            }
            for (int i = 0; i < e._outputs.Count; i++)
            {
                AudioSource source = e._outputs[i];
                if (source == null || e._video != null) continue;
                if (e._paused) source.Pause();
                else source.UnPause();
            }
            Status = (e._paused ? "Paused: " : "Playing: ") + Path.GetFileName(e._path);
        }

        // -----------------------------------------------------------------
        // Start / stop
        // -----------------------------------------------------------------
        private void Begin(string path)
        {
            End(null);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                Status = "File not found";
                return;
            }
            _path = path;
            _paused = false;
            int token = ++_token;
            Status = "Loading: " + Path.GetFileName(path);
            if (MediaFiles.IsAudio(path)) StartCoroutine(LoadClip(path, token));
            else StartVideo(path);
        }

        private void End(string why)
        {
            _token++;
            StopAllCoroutines();
            for (int i = 0; i < _outputs.Count; i++)
            {
                if (_outputs[i] != null) Destroy(_outputs[i].gameObject);
            }
            _outputs.Clear();
            if (_video != null)
            {
                _video.Stop();
                Destroy(_video);
                _video = null;
            }
            RestoreScreens();
            RestoreMutes();
            if (_texture != null)
            {
                _texture.Release();
                Destroy(_texture);
                _texture = null;
            }
            if (_clip != null)
            {
                Destroy(_clip);
                _clip = null;
            }
            bool was = _path != null;
            _path = null;
            _paused = false;
            _startedClip = false;
            if (why != null && was) Status = why;
            else if (why != null && !Busy) Status = "Nothing playing";
        }

        private IEnumerator LoadClip(string path, int token)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            AudioType type = ext == ".wav" ? AudioType.WAV : ext == ".ogg" ? AudioType.OGGVORBIS : AudioType.MPEG;
            string uri = new Uri(path).AbsoluteUri;
            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(uri, type))
            {
                ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = false;
                yield return request.SendWebRequest();
                if (token != _token) yield break;
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Fail("Could not load the sound: " + request.error);
                    yield break;
                }
                _clip = DownloadHandlerAudioClip.GetContent(request);
            }
            if (_clip == null)
            {
                Fail("Could not read that sound file.");
                yield break;
            }
            _clip.name = Path.GetFileNameWithoutExtension(path);

            List<AudioSource> places = WantsSpeakers || !WantsTv ? FindSpeakers() : new List<AudioSource>();
            if (WantsTv) FindScreensForAudio(places);
            BuildOutputs(places);
            double at = AudioSettings.dspTime + 0.15;
            for (int i = 0; i < _outputs.Count; i++)
            {
                _outputs[i].clip = _clip;
                _outputs[i].loop = Settings != null && Settings.Loop;
                _outputs[i].PlayScheduled(at); // every speaker starts on the same sample
            }
            Status = "Playing: " + Path.GetFileName(path) + Where(places.Count);
        }

        private void StartVideo(string path)
        {
            bool tv = WantsTv;
            if (tv) FindScreens();
            if (tv && _screens.Count == 0) ModKit.Notify("Media Player", "No TV screen here (the TV is in City). Playing the sound only.");

            List<AudioSource> places;
            if (tv && _screens.Count > 0) places = new List<AudioSource>();
            else places = Target == 3 ? new List<AudioSource>() : FindSpeakers();
            if (places.Count > 1) places.RemoveRange(1, places.Count - 1); // a video has one sound output
            if (tv && _screens.Count > 0) places.Add(ScreenAnchor(_screens[0].Renderer));
            BuildOutputs(places);

            _video = gameObject.AddComponent<VideoPlayer>();
            _video.playOnAwake = false;
            _video.source = VideoSource.Url;
            _video.url = path;
            _video.isLooping = Settings != null && Settings.Loop;
            _video.skipOnDrop = true;
            _video.renderMode = _screens.Count > 0 ? VideoRenderMode.RenderTexture : VideoRenderMode.APIOnly;
            _video.audioOutputMode = VideoAudioOutputMode.AudioSource;
            _video.controlledAudioTrackCount = 1;
            _video.EnableAudioTrack(0, true);
            if (_outputs.Count > 0) _video.SetTargetAudioSource(0, _outputs[0]);
            _video.errorReceived += (player, message) => Fail("Video error: " + message);
            _video.loopPointReached += player =>
            {
                if (Settings == null || !Settings.Loop) End("Finished");
            };
            _video.prepareCompleted += OnPrepared;
            _video.Prepare();
        }

        private void OnPrepared(VideoPlayer player)
        {
            if (player != _video) return;
            if (_screens.Count > 0)
            {
                // Full video resolution (up to 1080p) so the TV is sharp.
                int w = Mathf.Clamp((int)player.width, 16, 1920);
                int h = Mathf.Clamp((int)player.height, 16, 1080);
                _texture = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32)
                {
                    name = "CascadeMediaTV",
                    filterMode = FilterMode.Bilinear,
                    anisoLevel = 4,
                    useMipMap = false
                };
                _texture.Create();
                player.targetTexture = _texture;
                _screenMaterial = MakeScreenMaterial(_texture);
            }
            player.Play();
            Status = "Playing: " + Path.GetFileName(_path) + (_screens.Count > 0 ? " on the TV" : string.Empty);
        }

        private void Fail(string message)
        {
            End(null);
            Status = message;
            ModKit.Notify("Media Player", message);
        }

        private static string Where(int speakers)
        {
            if (Target == 3 || speakers == 0) return " (just for you)";
            return " on " + speakers + (speakers == 1 ? " speaker" : " speakers");
        }

        // -----------------------------------------------------------------
        // Speakers
        // -----------------------------------------------------------------
        private List<AudioSource> FindSpeakers()
        {
            var all = new List<AudioSource>();
            if (Target == 3) return all;
            try
            {
                foreach (var net in UnityEngine.Object.FindObjectsByType<GorillaTag.Audio.LoudSpeakerNetwork>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    var sources = SpeakerSources != null ? SpeakerSources.GetValue(net) as AudioSource[] : null;
                    if (sources != null) all.AddRange(sources);
                }
                foreach (var music in UnityEngine.Object.FindObjectsByType<MusicSource>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (MusicAudio != null) all.Add(MusicAudio.GetValue(music) as AudioSource);
                }
                foreach (var synced in UnityEngine.Object.FindObjectsByType<SynchedMusicController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (SyncedAudio != null) all.Add(SyncedAudio.GetValue(synced) as AudioSource);
                    var array = SyncedAudioArray != null ? SyncedAudioArray.GetValue(synced) as AudioSource[] : null;
                    if (array != null) all.AddRange(array);
                }
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Media speakers: " + exception.Message);
            }

            Vector3 me = ListenerPosition();
            int range = Settings != null ? Settings.Range : 0;
            var picked = new List<AudioSource>();
            foreach (AudioSource source in all)
            {
                if (source == null || !source.gameObject.activeInHierarchy) continue;
                if (range == 0 && (source.transform.position - me).sqrMagnitude > 60f * 60f) continue;
                bool duplicate = false;
                for (int i = 0; i < picked.Count; i++)
                {
                    if ((picked[i].transform.position - source.transform.position).sqrMagnitude < 1f) { duplicate = true; break; }
                }
                if (!duplicate) picked.Add(source);
            }
            picked.Sort((a, b) => (a.transform.position - me).sqrMagnitude.CompareTo((b.transform.position - me).sqrMagnitude));
            int max = range == 2 ? 1 : 16;
            if (picked.Count > max) picked.RemoveRange(max, picked.Count - max);
            if (picked.Count == 0 && WantsSpeakers && !WantsTv)
                ModKit.Notify("Media Player", "No speakers near you, so it plays just for you.");
            return picked;
        }

        private void FindScreensForAudio(List<AudioSource> places)
        {
            FindScreens();
            if (_screens.Count > 0) places.Add(ScreenAnchor(_screens[0].Renderer));
            _screens.Clear(); // a sound file shows nothing on the TV
        }

        /// <summary>An AudioSource-shaped place at the TV, used as a position for our speaker.</summary>
        private AudioSource ScreenAnchor(Renderer screen)
        {
            var go = new GameObject("CascadeMediaTVAnchor");
            go.transform.SetParent(screen.transform, false);
            go.transform.position = screen.bounds.center;
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.minDistance = 4f;
            source.maxDistance = 50f;
            source.spatialBlend = 1f;
            _anchors.Add(go);
            return source;
        }

        private readonly List<GameObject> _anchors = new List<GameObject>();

        /// <summary>One new AudioSource per place, copying how the game's speaker sounds.</summary>
        private void BuildOutputs(List<AudioSource> places)
        {
            float volume = Settings != null ? Settings.Volume : 0.8f;
            if (places.Count == 0)
            {
                var go = new GameObject("CascadeMediaOut");
                go.transform.SetParent(transform, false);
                var flat = go.AddComponent<AudioSource>();
                flat.playOnAwake = false;
                flat.spatialBlend = 0f; // everywhere, like headphones
                flat.volume = volume;
                flat.priority = 0;
                _outputs.Add(flat);
            }
            for (int i = 0; i < places.Count; i++)
            {
                AudioSource from = places[i];
                var go = new GameObject("CascadeMediaSpeaker");
                go.transform.SetParent(from.transform, false);
                var output = go.AddComponent<AudioSource>();
                output.playOnAwake = false;
                output.outputAudioMixerGroup = from.outputAudioMixerGroup;
                output.spatialBlend = 1f;
                output.rolloffMode = from.rolloffMode == AudioRolloffMode.Custom ? AudioRolloffMode.Logarithmic : from.rolloffMode;
                output.minDistance = Mathf.Max(from.minDistance, 3f);
                output.maxDistance = Mathf.Max(from.maxDistance, 45f);
                output.spread = from.spread;
                output.dopplerLevel = 0f;
                output.priority = 0;
                output.volume = volume;
                _outputs.Add(output);
                if (!_anchors.Contains(from.gameObject)) Mute(from);
            }
        }

        private void Mute(AudioSource source)
        {
            if (source == null || _muted.ContainsKey(source)) return;
            _muted[source] = source.mute;
        }

        private void RestoreMutes()
        {
            foreach (KeyValuePair<AudioSource, bool> pair in _muted)
            {
                if (pair.Key != null) pair.Key.mute = pair.Value;
            }
            _muted.Clear();
            foreach (GameObject anchor in _anchors)
            {
                if (anchor != null) Destroy(anchor);
            }
            _anchors.Clear();
        }

        // -----------------------------------------------------------------
        // TV
        // -----------------------------------------------------------------
        private void FindScreens()
        {
            _screens.Clear();
            Vector3 me = ListenerPosition();
            try
            {
                foreach (VODTarget target in UnityEngine.Object.FindObjectsByType<VODTarget>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    Renderer renderer = TargetRenderer != null ? TargetRenderer.GetValue(target) as Renderer : null;
                    if (renderer == null || !renderer.gameObject.activeInHierarchy) continue;
                    var screen = new TvScreen { Renderer = renderer };
                    screen.Static = TargetStatic != null ? TargetStatic.GetValue(target) as GameObject : null;
                    screen.UpNext = TargetUpNext != null ? TargetUpNext.GetValue(target) as Behaviour : null;
                    _screens.Add(screen);
                }
                foreach (VODPlayer player in UnityEngine.Object.FindObjectsByType<VODPlayer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    Mute(PlayerAudio != null ? PlayerAudio.GetValue(player) as AudioSource : null);
                }
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Media TV: " + exception.Message);
            }
            _screens.Sort((a, b) => (a.Renderer.bounds.center - me).sqrMagnitude.CompareTo((b.Renderer.bounds.center - me).sqrMagnitude));
            bool all = Settings != null && Settings.ScreenChoice == 1;
            if (!all && _screens.Count > 1) _screens.RemoveRange(1, _screens.Count - 1);
        }

        private static Material MakeScreenMaterial(Texture texture)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Texture");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var material = new Material(shader) { name = "CascadeMediaTV" };
            material.mainTexture = texture;
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            material.color = Color.white;
            return material;
        }

        private void ApplyScreens()
        {
            if (_screenMaterial == null) return;
            bool flipX = Settings != null && Settings.FlipX;
            bool flipY = Settings != null && Settings.FlipY;
            var scale = new Vector2(flipX ? -1f : 1f, flipY ? -1f : 1f);
            var offset = new Vector2(flipX ? 1f : 0f, flipY ? 1f : 0f);
            if (_screenMaterial.mainTextureScale != scale)
            {
                _screenMaterial.mainTextureScale = scale;
                _screenMaterial.mainTextureOffset = offset;
                if (_screenMaterial.HasProperty("_BaseMap"))
                {
                    _screenMaterial.SetTextureScale("_BaseMap", scale);
                    _screenMaterial.SetTextureOffset("_BaseMap", offset);
                }
            }
            for (int i = 0; i < _screens.Count; i++)
            {
                TvScreen screen = _screens[i];
                if (screen.Renderer == null) continue;
                // The game swaps the TV material now and then: remember its
                // latest choice for later and put ours back.
                Material current = screen.Renderer.sharedMaterial;
                if (current != _screenMaterial)
                {
                    screen.Restore = current;
                    screen.Renderer.sharedMaterial = _screenMaterial;
                }
                if (screen.Static != null && screen.Static.activeSelf)
                {
                    screen.StaticWasOn = true;
                    screen.Static.SetActive(false);
                }
                if (screen.UpNext != null && screen.UpNext.enabled)
                {
                    screen.UpNextWasOn = true;
                    screen.UpNext.enabled = false;
                }
            }
        }

        private void RestoreScreens()
        {
            for (int i = 0; i < _screens.Count; i++)
            {
                TvScreen screen = _screens[i];
                if (screen.Renderer != null && screen.Restore != null && screen.Renderer.sharedMaterial == _screenMaterial)
                    screen.Renderer.sharedMaterial = screen.Restore;
                if (screen.Static != null && screen.StaticWasOn) screen.Static.SetActive(true);
                if (screen.UpNext != null && screen.UpNextWasOn) screen.UpNext.enabled = true;
            }
            _screens.Clear();
            if (_screenMaterial != null)
            {
                Destroy(_screenMaterial);
                _screenMaterial = null;
            }
        }

        // -----------------------------------------------------------------
        // Frame
        // -----------------------------------------------------------------
        private void Update()
        {
            MediaFiles.Pump();
            if (_path == null) return;

            float volume = Settings != null ? Settings.Volume : 0.8f;
            bool loop = Settings != null && Settings.Loop;
            bool any = false;
            for (int i = 0; i < _outputs.Count; i++)
            {
                AudioSource output = _outputs[i];
                if (output == null) continue;
                any = true;
                if (!Mathf.Approximately(output.volume, volume)) output.volume = volume;
                if (_clip != null && output.loop != loop) output.loop = loop;
            }
            if (_video != null && _video.isLooping != loop) _video.isLooping = loop;

            // The map changed and took our speakers with it.
            if (!any && _outputs.Count > 0)
            {
                End("Stopped (left the map)");
                return;
            }
            // A sound file that reached its end.
            if (_clip != null && !loop && !_paused && _outputs.Count > 0 && _outputs[0] != null &&
                !_outputs[0].isPlaying && _outputs[0].time <= 0f && AudioSettings.dspTime > 0 && _startedClip)
            {
                End("Finished");
                return;
            }
            if (_clip != null && _outputs.Count > 0 && _outputs[0] != null && _outputs[0].isPlaying) _startedClip = true;

            bool mute = Settings == null || Settings.MuteGame;
            foreach (KeyValuePair<AudioSource, bool> pair in _muted)
            {
                if (pair.Key != null && pair.Key.mute != (mute || pair.Value)) pair.Key.mute = mute || pair.Value;
            }
        }

        private bool _startedClip;

        private void LateUpdate()
        {
            if (_path != null) ApplyScreens();
        }

        private void OnDestroy()
        {
            End(null);
        }

        private static Vector3 ListenerPosition()
        {
            Camera camera = Camera.main;
            return camera != null ? camera.transform.position : Vector3.zero;
        }
    }
}
