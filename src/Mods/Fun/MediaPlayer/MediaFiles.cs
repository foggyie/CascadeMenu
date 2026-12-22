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
using NonsenseMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Video;

namespace NonsenseMenu.Mods.Fun
{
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
                return Path.Combine(root, "NonsenseMenu", "Media");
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
                        NonsenseMenu.Mods.Util.ChildProcesses.Track(process);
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
}
