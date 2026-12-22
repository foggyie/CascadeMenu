using System;
using System.Collections.Generic;
using System.Reflection;
using NonsenseMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Visual
{
    /// <summary>
    /// Mirror HD: the mirrors in the map (City and others) render at a much
    /// higher resolution, with anti-aliasing and a faster refresh, instead of
    /// the game's small, 30 fps picture. Turning it off gives the game its
    /// own mirror texture back. Only you see the difference.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class MirrorHdMod : Mod
    {
        private static readonly string[] Resolutions = { "2x", "3x", "4x" };
        private static readonly string[] Refresh = { "30 fps (game)", "60 fps", "90 fps", "Every frame" };
        private static readonly string[] Smoothing = { "Off", "2x", "4x", "8x" };

        private static readonly FieldInfo SlowCamera = AccessTools.Field(typeof(SlowCameraUpdate), "myCamera");
        private static readonly FieldInfo SlowStep = AccessTools.Field(typeof(SlowCameraUpdate), "timeToNextFrame");

        private int _resolution;
        private int _refresh = 1;
        private int _smoothing = 2;
        private float _nextScan;

        private sealed class Entry
        {
            public Camera Camera;
            public SlowCameraUpdate Slow;
            public float SlowStepWas;
            // The mirror's own texture, resized in place (so every material that
            // shows it, even one that loads later, gets the sharp picture).
            public RenderTexture Texture;
            public int OriginalWidth, OriginalHeight, OriginalAa;
            public string Key;
        }

        private readonly List<Entry> _entries = new List<Entry>();

        public MirrorHdMod()
        {
            Name = "Mirror HD";
            isToggle = true;
            AddSetting(ModSetting.Info("count", "Mirrors", "Mirrors found and upgraded in this map",
                () => _entries.Count == 0 ? "None here yet (the main one is in City)" : _entries.Count + " upgraded"));
            AddSetting(ModSetting.Dropdown("res", "Sharpness", "How many times the game's mirror resolution (max 4096 px)",
                Resolutions, () => _resolution, v => _resolution = v));
            AddSetting(ModSetting.Dropdown("fps", "Refresh", "How often the mirror updates. Higher is smoother but costs more",
                Refresh, () => _refresh, v => _refresh = v));
            AddSetting(ModSetting.Dropdown("aa", "Smooth edges", "Anti-aliasing inside the mirror",
                Smoothing, () => _smoothing, v => _smoothing = v));
        }

        private string QualityKey
        {
            get { return _resolution + "|" + _smoothing; }
        }

        private float Step
        {
            get
            {
                switch (_refresh)
                {
                    case 0: return 1f / 30f;
                    case 1: return 1f / 60f;
                    case 2: return 1f / 90f;
                    default: return 0f; // WaitForSeconds(0): every frame
                }
            }
        }

        public override void OnEnable()
        {
            _nextScan = 0f;
        }

        public override void OnDisable()
        {
            for (int i = 0; i < _entries.Count; i++) Restore(_entries[i]);
            _entries.Clear();
        }

        public override void Update()
        {
            // Drop mirrors that went away (map change) and keep ours applied.
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                if (entry.Camera == null || entry.Texture == null)
                {
                    _entries.RemoveAt(i);
                    continue;
                }
                if (entry.Camera.targetTexture != entry.Texture)
                {
                    // The game gave the camera another texture: put this one back, take the new one.
                    Restore(entry);
                    _entries.RemoveAt(i);
                    continue;
                }
                if (entry.Key != QualityKey) Upgrade(entry);
                if (entry.Slow != null && SlowStep != null) SlowStep.SetValue(entry.Slow, Step);
            }

            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 3f;
            Scan();
        }

        private bool Known(Camera camera)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Camera == camera) return true;
            }
            return false;
        }

        private void Scan()
        {
            try
            {
                // The game's mirror cameras (rendered by hand a few times a second).
                foreach (SlowCameraUpdate slow in Resources.FindObjectsOfTypeAll<SlowCameraUpdate>())
                {
                    if (slow == null || !slow.gameObject.scene.IsValid()) continue;
                    Camera camera = SlowCamera != null ? SlowCamera.GetValue(slow) as Camera : null;
                    if (camera == null) camera = slow.GetComponent<Camera>();
                    if (camera == null || camera.targetTexture == null || Known(camera)) continue;
                    Add(camera, slow);
                }
                // Any other camera named like a mirror that draws into a texture.
                foreach (Camera camera in Resources.FindObjectsOfTypeAll<Camera>())
                {
                    if (camera == null || camera.targetTexture == null || !camera.gameObject.scene.IsValid()) continue;
                    if (Known(camera) || !LooksLikeMirror(camera.transform)) continue;
                    Add(camera, null);
                }
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Mirror HD scan: " + exception.Message);
            }
        }

        private static bool LooksLikeMirror(Transform t)
        {
            for (int depth = 0; t != null && depth < 3; depth++, t = t.parent)
            {
                if (t.name.IndexOf("mirror", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        private void Add(Camera camera, SlowCameraUpdate slow)
        {
            RenderTexture texture = camera.targetTexture;
            if (texture == null) return;
            var entry = new Entry
            {
                Camera = camera,
                Slow = slow,
                Texture = texture,
                OriginalWidth = texture.width,
                OriginalHeight = texture.height,
                OriginalAa = Mathf.Max(1, texture.antiAliasing),
                SlowStepWas = slow != null && SlowStep != null ? (float)SlowStep.GetValue(slow) : 0f
            };
            Upgrade(entry);
            _entries.Add(entry);
        }

        /// <summary>Resizes the mirror's texture to the chosen sharpness and smoothing.</summary>
        private void Upgrade(Entry entry)
        {
            entry.Key = QualityKey; // even on failure, so a bad texture is not retried every frame
            int scale = _resolution + 2;
            int aa = _smoothing == 0 ? 1 : _smoothing == 1 ? 2 : _smoothing == 2 ? 4 : 8;
            int w = Mathf.Clamp(entry.OriginalWidth * scale, 64, 4096);
            int h = Mathf.Clamp(entry.OriginalHeight * scale, 64, 4096);
            if (!Resize(entry.Texture, w, h, aa))
            {
                // This GPU refused that size: fall back to the game's own size.
                Resize(entry.Texture, entry.OriginalWidth, entry.OriginalHeight, entry.OriginalAa);
                return;
            }
            entry.Camera.allowMSAA = aa > 1;
            if (entry.Slow != null && SlowStep != null) SlowStep.SetValue(entry.Slow, Step);
        }

        private void Restore(Entry entry)
        {
            if (entry.Texture != null) Resize(entry.Texture, entry.OriginalWidth, entry.OriginalHeight, entry.OriginalAa);
            if (entry.Slow != null && SlowStep != null && entry.SlowStepWas > 0f) SlowStep.SetValue(entry.Slow, entry.SlowStepWas);
        }

        private static bool Resize(RenderTexture texture, int width, int height, int aa)
        {
            if (texture == null) return false;
            if (texture.width == width && texture.height == height && texture.antiAliasing == aa && texture.IsCreated()) return true;
            try
            {
                texture.Release();
                texture.width = width;
                texture.height = height;
                texture.antiAliasing = aa;
                return texture.Create();
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Mirror HD resize failed: " + exception.Message);
                return false;
            }
        }
    }
}
