using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using BepInEx;
using CascadeMenu.Mods.Core;
using CascadeMenu.Mods.Overlays;
using UnityEngine;

namespace CascadeMenu.Mods.Fun
{
    /// <summary>
    /// Spotify / Now Playing: shows the song your PC is playing and lets you
    /// pause, skip and go back, with buttons on the menu. It reads Windows'
    /// own "now playing" (the same media info the volume flyout shows) through
    /// a small PowerShell helper, so it works with Spotify, browsers and other
    /// players and needs no Spotify login or key. Windows / PC only; it only
    /// touches media already playing on your own machine.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Fun")]
    public sealed class SpotifyMod : Mod
    {
        internal static SpotifyMod Instance;
        internal static string NowPlaying = "Nothing playing";
        internal static bool IsPlaying;

        private Process _helper;
        private float _nextRead;
        private string _title = string.Empty;
        private string _artist = string.Empty;

        public SpotifyMod()
        {
            Name = "Spotify / Now Playing";
            isToggle = true;
            Instance = this;

            AddSetting(ModSetting.Info("external", "Uses outside program",
                "Note: reads Windows' media controls through a hidden PowerShell helper (runs while this is on, closes when it's off). Nothing is sent online",
                () => "PowerShell (hidden)"));
            AddSetting(ModSetting.Info("now", "Now playing", "The song your PC is playing", () => NowPlaying));
            AddSetting(ModSetting.Button("toggle", "Play / Pause", "Pause or resume what is playing", "Play/Pause", () => Send("toggle")));
            AddSetting(ModSetting.Button("prev", "Previous", "Back to the previous track", "◀◀", () => Send("prev")));
            AddSetting(ModSetting.Button("next", "Next", "Skip to the next track", "▶▶", () => Send("next")));
            AddSetting(ModSetting.Info("help", "How", "No Spotify login needed; it reads Windows' own now-playing info",
                () => XRActive ? "Buttons work in VR too; show it on the HUD with the Now Playing overlay" : "Works with Spotify, browsers and other players"));
        }

        private static bool XRActive { get { return UnityEngine.XR.XRSettings.isDeviceActive; } }

        private static string Folder
        {
            get
            {
                string root = !string.IsNullOrEmpty(Paths.ConfigPath)
                    ? Paths.ConfigPath
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BepInEx", "config");
                return Path.Combine(root, "CascadeMenu", "NowPlaying");
            }
        }

        public override void OnEnable()
        {
            NowPlaying = "Starting…";
            IsPlaying = false;
            try
            {
                Directory.CreateDirectory(Folder);
                string script = Path.Combine(Folder, "nowplaying.ps1");
                File.WriteAllText(script, HelperScript);
                // Clear any leftover command files.
                foreach (string cmd in new[] { "toggle", "next", "prev" })
                {
                    string f = Path.Combine(Folder, "cmd_" + cmd + ".txt");
                    if (File.Exists(f)) File.Delete(f);
                }
                _helper = Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\" -Dir \"" + Folder + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Now Playing: " + e.Message);
                NowPlaying = "Couldn't start (needs Windows PowerShell)";
            }
        }

        public override void OnDisable()
        {
            try { if (_helper != null && !_helper.HasExited) _helper.Kill(); } catch { }
            try { _helper?.Dispose(); } catch { }
            _helper = null;
            NowPlaying = "Nothing playing";
            IsPlaying = false;
        }

        public override void Update()
        {
            if (Time.unscaledTime < _nextRead) return;
            _nextRead = Time.unscaledTime + 0.5f;
            try
            {
                string path = Path.Combine(Folder, "nowplaying.json");
                if (!File.Exists(path)) return;
                string json = File.ReadAllText(path);
                _title = Extract(json, "title");
                _artist = Extract(json, "artist");
                string status = Extract(json, "status");
                IsPlaying = status == "4";   // 4 = Playing, 5 = Paused (Windows SMTC)
                if (string.IsNullOrEmpty(_title)) NowPlaying = "Nothing playing";
                else NowPlaying = (IsPlaying ? "▶ " : "❚❚ ") + _title + (string.IsNullOrEmpty(_artist) ? "" : "  —  " + _artist);
            }
            catch { }
        }

        private void Send(string command)
        {
            if (!Enabled) { ModKit.Notify("Now Playing", "Turn on Spotify / Now Playing first"); return; }
            try { File.WriteAllText(Path.Combine(Folder, "cmd_" + command + ".txt"), "1"); }
            catch (Exception e) { Plugin.Log?.LogWarning("Now Playing: " + e.Message); }
        }

        /// <summary>Pulls one string or number value out of the compact JSON the helper writes.</summary>
        private static string Extract(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return string.Empty;
            string needle = "\"" + key + "\":";
            int at = json.IndexOf(needle, StringComparison.Ordinal);
            if (at < 0) return string.Empty;
            int i = at + needle.Length;
            while (i < json.Length && (json[i] == ' ')) i++;
            if (i >= json.Length) return string.Empty;
            if (json[i] == '"')
            {
                i++;
                var sb = new StringBuilder();
                while (i < json.Length && json[i] != '"')
                {
                    if (json[i] == '\\' && i + 1 < json.Length) { i++; sb.Append(json[i] == 'n' ? ' ' : json[i]); }
                    else sb.Append(json[i]);
                    i++;
                }
                return sb.ToString();
            }
            int end = i;
            while (end < json.Length && json[end] != ',' && json[end] != '}') end++;
            return json.Substring(i, end - i).Trim();
        }

        // PowerShell helper: reads Windows' GlobalSystemMediaTransportControls
        // (the OS "now playing"), writes nowplaying.json, and runs pause/skip
        // commands dropped as cmd_*.txt files. It only reads and controls media
        // already playing on this PC.
        private const string HelperScript = @"param([string]$Dir)
$ErrorActionPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$ext = [System.WindowsRuntimeSystemExtensions]
$asTaskGeneric = ($ext.GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Await($op, $t) {
  if ($op -eq $null) { return $null }
  $m = $asTaskGeneric.MakeGenericMethod($t)
  $task = $m.Invoke($null, @($op))
  $null = $task.Wait(-1)
  $task.Result
}
[Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager,Windows.Media.Control,ContentType=WindowsRuntime] | Out-Null
$mgrType = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]
$mgr = Await ($mgrType::RequestAsync()) $mgrType
$propType = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties]
function Esc($s) { if ($s -eq $null) { return '' } ($s -replace '\\','\\' -replace '""','\""' -replace ""`r"",'' -replace ""`n"",' ') }
while ($true) {
  try {
    $s = $null
    if ($mgr -ne $null) { $s = $mgr.GetCurrentSession() }
    if ($s -ne $null) {
      foreach ($c in @('toggle','next','prev')) {
        $f = Join-Path $Dir (""cmd_$c.txt"")
        if (Test-Path $f) {
          Remove-Item $f -Force
          if ($c -eq 'toggle') { $null = Await ($s.TryTogglePlayPauseAsync()) ([bool]) }
          elseif ($c -eq 'next') { $null = Await ($s.TrySkipNextAsync()) ([bool]) }
          elseif ($c -eq 'prev') { $null = Await ($s.TrySkipPreviousAsync()) ([bool]) }
        }
      }
      $p = Await ($s.TryGetMediaPropertiesAsync()) $propType
      $info = $s.GetPlaybackInfo()
      $status = 0; if ($info -ne $null) { $status = [int]$info.PlaybackStatus }
      $title = ''; $artist = ''
      if ($p -ne $null) { $title = Esc $p.Title; $artist = Esc $p.Artist }
      $json = ""{""""title"""":""""$title"""",""""artist"""":""""$artist"""",""""status"""":$status}""
      Set-Content -Path (Join-Path $Dir 'nowplaying.json') -Value $json -Encoding UTF8
    } else {
      Set-Content -Path (Join-Path $Dir 'nowplaying.json') -Value '{""title"":"""",""artist"":"""",""status"":0}' -Encoding UTF8
    }
  } catch { }
  Start-Sleep -Milliseconds 500
}
";
    }

    /// <summary>Shows the current song on the game HUD. Needs Spotify / Now Playing on.</summary>
    [PluginToggleable]
    [ModCategory("Overlays")]
    public sealed class NowPlayingOverlay : OverlayMod
    {
        public NowPlayingOverlay()
        {
            Name = "Now Playing";
            DefaultAnchor = HudAnchor.BottomCenter;
            DefaultSlot = 0;
            Design = HudDesign.TerminalWindow;
            BadgeTitle = "NOW PLAYING";
            AccentColor = new Color(0.11f, 0.85f, 0.44f, 1f);
            CardWidth = 360f;
            CardHeight = 96f;
            FontSize = 18f;
            SortingOrder = 236;
            AutoSize = true;
            RefreshInterval = 0.5f;
        }

        protected override string Build()
        {
            if (SpotifyMod.Instance == null || !SpotifyMod.Instance.Enabled)
                return "<color=#647082>turn on Spotify / Now Playing (Fun tab)</color>";
            return SpotifyMod.NowPlaying;
        }
    }
}
