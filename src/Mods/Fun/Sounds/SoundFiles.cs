using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using UnityEngine;
using UnityEngine.Networking;

namespace NonsenseMenu.Mods.Fun.Sounds
{
    /// <summary>
    /// Sound files for Custom Menu Sounds and Custom Hand Taps: the folders
    /// under BepInEx/config/NonsenseMenu, the packs (sub-folders) in them, and
    /// loading .wav / .ogg / .mp3 files in the background (call
    /// <see cref="Poll"/> each frame; <see cref="Get"/> returns null until a
    /// file is ready).
    /// </summary>
    internal static class SoundFiles
    {
        private static readonly string[] Extensions = { ".wav", ".ogg", ".mp3" };
        private static readonly Dictionary<string, AudioClip> Loaded = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, UnityWebRequest> Loading = new Dictionary<string, UnityWebRequest>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> Done = new List<string>();

        /// <summary>BepInEx/config/NonsenseMenu/&lt;name&gt;, created with a short how-to the first time.</summary>
        internal static string Folder(string name, string howTo)
        {
            string folder = Path.Combine(Paths.ConfigPath, "NonsenseMenu", name);
            try
            {
                Directory.CreateDirectory(folder);
                string readme = Path.Combine(folder, "README.txt");
                if (!File.Exists(readme)) File.WriteAllText(readme, howTo);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Sound folder " + name + ": " + exception.Message);
            }
            return folder;
        }

        /// <summary>The packs in a folder: each sub-folder, by name.</summary>
        internal static string[] Packs(string folder)
        {
            try
            {
                string[] dirs = Directory.GetDirectories(folder);
                var names = new List<string>();
                foreach (string dir in dirs) names.Add(Path.GetFileName(dir));
                names.Sort(StringComparer.OrdinalIgnoreCase);
                return names.ToArray();
            }
            catch
            {
                return new string[0];
            }
        }

        /// <summary>The sound files directly in a folder, sorted.</summary>
        internal static List<string> Files(string folder)
        {
            var list = new List<string>();
            try
            {
                foreach (string file in Directory.GetFiles(folder))
                {
                    string ext = Path.GetExtension(file);
                    if (Array.IndexOf(Extensions, ext.ToLowerInvariant()) >= 0) list.Add(file);
                }
            }
            catch { }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        /// <summary>The file in a folder whose name (without extension) matches, or null.</summary>
        internal static string Named(List<string> files, string name)
        {
            foreach (string file in files)
                if (string.Equals(Path.GetFileNameWithoutExtension(file), name, StringComparison.OrdinalIgnoreCase)) return file;
            return null;
        }

        /// <summary>The clip if it is loaded; starts loading it if not (null until ready).</summary>
        internal static AudioClip Get(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            AudioClip clip;
            if (Loaded.TryGetValue(path, out clip) && clip != null) return clip;
            if (Loading.ContainsKey(path) || Failed.Contains(path)) return null;
            try
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                AudioType type = ext == ".wav" ? AudioType.WAV : ext == ".ogg" ? AudioType.OGGVORBIS : AudioType.MPEG;
                UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, type);
                ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = false;
                request.SendWebRequest();
                Loading[path] = request;
            }
            catch (Exception exception)
            {
                Failed.Add(path);
                Plugin.Log?.LogWarning("Couldn't load sound " + Path.GetFileName(path) + ": " + exception.Message);
            }
            return null;
        }

        /// <summary>Finishes loads that are done. Call every frame from whoever uses sounds.</summary>
        internal static void Poll()
        {
            if (Loading.Count == 0) return;
            Done.Clear();
            foreach (KeyValuePair<string, UnityWebRequest> pair in Loading)
            {
                UnityWebRequest request = pair.Value;
                if (!request.isDone) continue;
                Done.Add(pair.Key);
                try
                {
                    if (request.result == UnityWebRequest.Result.Success)
                    {
                        AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                        if (clip != null)
                        {
                            clip.name = Path.GetFileNameWithoutExtension(pair.Key);
                            Loaded[pair.Key] = clip;
                        }
                        else Failed.Add(pair.Key);
                    }
                    else
                    {
                        Failed.Add(pair.Key);
                        Plugin.Log?.LogWarning("Couldn't load sound " + Path.GetFileName(pair.Key) + ": " + request.error);
                    }
                }
                catch (Exception exception)
                {
                    Failed.Add(pair.Key);
                    Plugin.Log?.LogWarning("Couldn't read sound " + Path.GetFileName(pair.Key) + ": " + exception.Message);
                }
                request.Dispose();
            }
            foreach (string key in Done) Loading.Remove(key);
        }

        /// <summary>Forget what is loaded (after files were changed), so they load again.</summary>
        internal static void Reload()
        {
            Loaded.Clear();
            Failed.Clear();
        }

        /// <summary>A short synthesized blip: a pitch sweep with a quick fade (no file needed).</summary>
        internal static AudioClip Blip(string name, float fromHz, float toHz, float seconds, float loudness)
        {
            const int rate = 44100;
            int n = Mathf.Max(32, (int)(rate * seconds));
            var data = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float f = Mathf.Lerp(fromHz, toHz, i / (float)n);
                phase += 2.0 * Math.PI * f / rate;
                float attack = Mathf.Min(1f, i / (rate * 0.003f));
                float env = attack * Mathf.Exp(-t * 6f / seconds);
                // A touch of the octave makes it sound less like a test tone.
                data[i] = (float)(Math.Sin(phase) * 0.8 + Math.Sin(phase * 2.0) * 0.2) * env * loudness;
            }
            AudioClip clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }

    /// <summary>
    /// Gorilla Tag's own sounds: the clips every hand tap is played from
    /// (one per surface, plus the button and other effect sounds), by index.
    /// </summary>
    internal static class GameSounds
    {
        private static AudioClip[] Clips
        {
            get
            {
                VRRig rig = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
                if (rig == null) rig = VRRig.LocalRig;
                if (rig == null) return null;
                return rig.clipToPlay != null && rig.clipToPlay.Length > 0 ? rig.clipToPlay : rig.handTapSound;
            }
        }

        internal static int Count { get { AudioClip[] c = Clips; return c != null ? c.Length : 0; } }

        internal static AudioClip Clip(int index)
        {
            AudioClip[] c = Clips;
            return c != null && index >= 0 && index < c.Length ? c[index] : null;
        }

        /// <summary>"#67 · name", or a note while the game hasn't loaded its sounds yet.</summary>
        internal static string Describe(int index)
        {
            int count = Count;
            if (count == 0) return "#" + index + " (the game's sounds load once you're in the game)";
            AudioClip clip = Clip(index);
            return "#" + index + " of " + (count - 1) + " · " + (clip != null ? clip.name : "(empty)");
        }

        /// <summary>The next index in a direction that has a sound.</summary>
        internal static int Step(int index, int direction)
        {
            int count = Count;
            if (count == 0) return Mathf.Max(0, index + direction);
            for (int i = 0; i < count; i++)
            {
                index = (index + direction + count) % count;
                if (Clip(index) != null) return index;
            }
            return index;
        }
    }
}
