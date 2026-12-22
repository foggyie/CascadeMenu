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
            var go = new GameObject("NonsenseMediaPlayer");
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
                    name = "NonsenseMediaTV",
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
            var go = new GameObject("NonsenseMediaTVAnchor");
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
                var go = new GameObject("NonsenseMediaOut");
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
                var go = new GameObject("NonsenseMediaSpeaker");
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
            var material = new Material(shader) { name = "NonsenseMediaTV" };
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
