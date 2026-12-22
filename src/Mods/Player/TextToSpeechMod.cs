using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using NonsenseMenu.Mods.Core;
using Photon.Voice.Unity;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Text to speech. Type a line, press Speak (or the mod's keybind) and a
    /// Windows voice reads it out, either through your microphone so everyone
    /// in the room hears it, just for you, or both.
    /// </summary>
    [ModCategory("Player")]
    public sealed class TextToSpeechMod : Mod
    {
        internal static readonly string[] VoiceNames = { "Default voice", "Female voice", "Male voice" };
        internal static readonly string[] OutputNames = { "Mic + me", "Mic only (others hear)", "Only me" };

        private string _text = "Hello from Nonsense";
        private int _voice = 0;
        private int _output = 0;
        private float _rate = 0f;
        private float _volume = 100f;

        public TextToSpeechMod()
        {
            Name = "Text To Speech";
            isToggle = false;

            AddSetting(ModSetting.Info("external", "Uses outside program",
                "Note: the voice comes from Windows' own speech voices, made by a hidden PowerShell script each time it speaks",
                () => "PowerShell + Windows voices"));
            AddSetting(ModSetting.Text("text", "Text",
                "What to say (up to 300 characters)",
                () => _text, v => _text = v ?? string.Empty));
            AddSetting(ModSetting.Dropdown("voice", "Voice",
                "Which installed Windows voice to use", VoiceNames,
                () => _voice, v => _voice = Mathf.Clamp(v, 0, VoiceNames.Length - 1)));
            AddSetting(ModSetting.Dropdown("output", "Play through",
                "Your mic sends it to the room; Only me plays it just for you", OutputNames,
                () => _output, v => _output = Mathf.Clamp(v, 0, OutputNames.Length - 1)));
            AddSetting(ModSetting.Slider("rate", "Speed",
                "How fast the voice talks", -10f, 10f,
                () => _rate, v => _rate = v, v => (v >= 0f ? "+" : string.Empty) + Mathf.RoundToInt(v)));
            AddSetting(ModSetting.Slider("volume", "Volume",
                "Voice loudness", 10f, 100f,
                () => _volume, v => _volume = v, v => Mathf.RoundToInt(v) + "%"));
        }

        public override void Execute()
        {
            TtsEngine.Speak(_text, Mathf.RoundToInt(_rate), Mathf.RoundToInt(_volume), _voice, _output);
        }
    }

    /// <summary>Stops the current line and gives the microphone back.</summary>
    [ModCategory("Player")]
    public sealed class TextToSpeechStopMod : Mod
    {
        public TextToSpeechStopMod()
        {
            Name = "Stop Speaking";
            isToggle = false;
        }

        public override void Execute()
        {
            TtsEngine.Stop();
        }
    }

    /// <summary>
    /// Synthesizes speech with Windows' built-in System.Speech (through a
    /// hidden PowerShell process, so nothing extra has to be installed and
    /// the game thread never waits), loads the WAV into an AudioClip and plays
    /// it. For the mic, Photon Voice's Recorder is switched to the clip for
    /// the length of the line and then put back exactly as it was.
    /// </summary>
    internal static class TtsEngine
    {
        private const int MaxChars = 300;

        private static readonly string Script =
            "param([string]$t,[string]$o,[int]$r,[int]$v,[int]$g)\n" +
            "Add-Type -AssemblyName System.Speech\n" +
            "$s = New-Object System.Speech.Synthesis.SpeechSynthesizer\n" +
            "try {\n" +
            "  if ($g -eq 1) { $s.SelectVoiceByHints([System.Speech.Synthesis.VoiceGender]::Female) }\n" +
            "  elseif ($g -eq 2) { $s.SelectVoiceByHints([System.Speech.Synthesis.VoiceGender]::Male) }\n" +
            "} catch {}\n" +
            "$s.Rate = [Math]::Max(-10,[Math]::Min(10,$r))\n" +
            "$s.Volume = [Math]::Max(0,[Math]::Min(100,$v))\n" +
            "$f = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(48000,[System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen,[System.Speech.AudioFormat.AudioChannel]::Mono)\n" +
            "$s.SetOutputToWaveFile($o, $f)\n" +
            "$s.Speak([IO.File]::ReadAllText($t, [Text.Encoding]::UTF8))\n" +
            "$s.Dispose()\n";

        private static volatile bool _busy;
        private static volatile string _result;   // finished WAV path
        private static volatile string _error;

        private static AudioSource _local;
        private static int _token;

        // Saved microphone state while a clip is playing through it.
        private static Recorder _recorder;
        private static bool _micTaken;
        private static Recorder.InputSourceType _savedSource;
        private static AudioClip _savedClip;
        private static bool _savedLoop;
        private static bool _savedTransmit;

        internal static void Speak(string text, int rate, int volume, int voice, int output)
        {
            text = (text ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                Notify("Text To Speech", "Type something to say first.");
                return;
            }
            if (text.Length > MaxChars) text = text.Substring(0, MaxChars);
            if (_busy)
            {
                Notify("Text To Speech", "Still preparing the last line...");
                return;
            }
            if (Plugin.Instance == null) return;

            _busy = true;
            _result = null;
            _error = null;

            string folder = Path.Combine(Path.GetTempPath(), "NonsenseTTS");
            string id = Guid.NewGuid().ToString("N").Substring(0, 8);
            string scriptPath = Path.Combine(folder, "speak.ps1");
            string textPath = Path.Combine(folder, id + ".txt");
            string wavPath = Path.Combine(folder, id + ".wav");

            var worker = new Thread(() => Synthesize(folder, scriptPath, textPath, wavPath, text, rate, volume, voice))
            {
                IsBackground = true,
                Name = "NonsenseTTS"
            };
            worker.Start();
            Plugin.Instance.StartCoroutine(WaitAndPlay(wavPath, textPath, output));
        }

        internal static void Stop()
        {
            _token++;
            if (_local != null) _local.Stop();
            RestoreMic();
        }

        private static void Synthesize(string folder, string scriptPath, string textPath, string wavPath,
            string text, int rate, int volume, int voice)
        {
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(scriptPath, Script, new UTF8Encoding(false));
                // The text goes through a file, never the command line, so any
                // quotes or symbols in it cannot break (or inject into) the command.
                File.WriteAllText(textPath, text, new UTF8Encoding(false));

                string shell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                    "WindowsPowerShell", "v1.0", "powershell.exe");
                if (!File.Exists(shell)) shell = "powershell.exe";

                var info = new ProcessStartInfo
                {
                    FileName = shell,
                    Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + scriptPath +
                                "\" -t \"" + textPath + "\" -o \"" + wavPath + "\" -r " + rate + " -v " + volume + " -g " + voice,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                };

                using (Process process = Process.Start(info))
                {
                    NonsenseMenu.Mods.Util.ChildProcesses.Track(process);
                    if (process == null)
                    {
                        _error = "Could not start PowerShell.";
                        return;
                    }
                    string stderr = process.StandardError.ReadToEnd();
                    if (!process.WaitForExit(30000))
                    {
                        try { process.Kill(); } catch { }
                        _error = "Speech timed out.";
                        return;
                    }
                    if (!File.Exists(wavPath))
                    {
                        _error = string.IsNullOrEmpty(stderr) ? "No audio was produced." : stderr.Trim();
                        return;
                    }
                }
                _result = wavPath;
            }
            catch (Exception exception)
            {
                _error = exception.Message;
            }
        }

        private static IEnumerator WaitAndPlay(string wavPath, string textPath, int output)
        {
            float started = Time.realtimeSinceStartup;
            while (_result == null && _error == null && Time.realtimeSinceStartup - started < 35f) yield return null;
            _busy = false;

            if (_result == null)
            {
                Notify("Text To Speech", "Failed: " + (_error ?? "timed out"));
                Debug.LogWarning("[Nonsense TTS] " + (_error ?? "timed out"));
                yield break;
            }

            AudioClip clip = null;
            try
            {
                clip = LoadWav(File.ReadAllBytes(wavPath), "NonsenseTTS");
            }
            catch (Exception exception)
            {
                Notify("Text To Speech", "Could not read the audio: " + exception.Message);
            }
            TryDelete(wavPath);
            TryDelete(textPath);
            if (clip == null) yield break;

            int token = ++_token;
            bool viaMic = output == 0 || output == 1;
            bool local = output == 0 || output == 2;

            if (viaMic && !UseMic(clip))
            {
                Notify("Text To Speech", "Not in a room with voice, playing it just for you.");
                local = true;
                viaMic = false;
            }
            if (local) PlayLocal(clip);

            float end = Time.realtimeSinceStartup + clip.length + 0.35f;
            while (Time.realtimeSinceStartup < end && token == _token) yield return null;

            if (token == _token)
            {
                RestoreMic();
                UnityEngine.Object.Destroy(clip, 1f);
            }
        }

        // -----------------------------------------------------------------
        // Microphone routing
        // -----------------------------------------------------------------

        private static bool UseMic(AudioClip clip)
        {
            Recorder recorder = FindRecorder();
            if (recorder == null) return false;

            try
            {
                if (!_micTaken || _recorder != recorder)
                {
                    _recorder = recorder;
                    _savedSource = recorder.SourceType;
                    _savedClip = recorder.AudioClip;
                    _savedLoop = recorder.LoopAudioClip;
                    _savedTransmit = recorder.TransmitEnabled;
                    _micTaken = true;
                }

                recorder.SourceType = Recorder.InputSourceType.AudioClip;
                recorder.AudioClip = clip;
                recorder.LoopAudioClip = false;
                recorder.TransmitEnabled = true;
                recorder.RestartRecording(true);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Nonsense TTS] mic routing failed: " + exception.Message);
                RestoreMic();
                return false;
            }
        }

        private static void RestoreMic()
        {
            if (!_micTaken) return;
            _micTaken = false;
            Recorder recorder = _recorder;
            _recorder = null;
            if (recorder == null) return;
            try
            {
                recorder.SourceType = _savedSource;
                recorder.AudioClip = _savedClip;
                recorder.LoopAudioClip = _savedLoop;
                recorder.TransmitEnabled = _savedTransmit;
                recorder.RestartRecording(true);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Nonsense TTS] mic restore failed: " + exception.Message);
            }
        }

        private static Recorder FindRecorder()
        {
            Recorder[] all = UnityEngine.Object.FindObjectsByType<Recorder>(FindObjectsSortMode.None);
            Recorder fallback = null;
            for (int i = 0; i < all.Length; i++)
            {
                Recorder recorder = all[i];
                if (recorder == null || !recorder.isActiveAndEnabled) continue;
                if (recorder.IsRecording) return recorder;
                if (fallback == null) fallback = recorder;
            }
            return fallback;
        }

        private static void PlayLocal(AudioClip clip)
        {
            if (_local == null)
            {
                var go = new GameObject("NonsenseTTSLocal");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _local = go.AddComponent<AudioSource>();
                _local.playOnAwake = false;
                _local.spatialBlend = 0f;
            }
            _local.Stop();
            _local.clip = clip;
            _local.volume = 1f;
            _local.Play();
        }

        // -----------------------------------------------------------------
        // WAV
        // -----------------------------------------------------------------

        /// <summary>Reads a 16-bit PCM WAV (what System.Speech writes) into an AudioClip.</summary>
        private static AudioClip LoadWav(byte[] bytes, string name)
        {
            if (bytes == null || bytes.Length < 44 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF")
                throw new InvalidDataException("not a WAV file");

            int channels = 1, sampleRate = 48000, bits = 16;
            int pos = 12;
            int dataStart = -1, dataLength = 0;
            while (pos + 8 <= bytes.Length)
            {
                string chunk = Encoding.ASCII.GetString(bytes, pos, 4);
                int size = BitConverter.ToInt32(bytes, pos + 4);
                int body = pos + 8;
                if (chunk == "fmt ")
                {
                    channels = BitConverter.ToInt16(bytes, body + 2);
                    sampleRate = BitConverter.ToInt32(bytes, body + 4);
                    bits = BitConverter.ToInt16(bytes, body + 14);
                }
                else if (chunk == "data")
                {
                    dataStart = body;
                    dataLength = Math.Min(size, bytes.Length - body);
                    break;
                }
                pos = body + size + (size & 1);
            }

            if (dataStart < 0 || bits != 16 || channels < 1) throw new InvalidDataException("unsupported WAV format");

            int samples = dataLength / 2;
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                data[i] = BitConverter.ToInt16(bytes, dataStart + i * 2) / 32768f;
            }

            AudioClip clip = AudioClip.Create(name, samples / channels, channels, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void Notify(string title, string message)
        {
            ModKit.Notify(title, message);
        }
    }
}
