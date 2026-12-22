using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace NonsenseMenu.Mods.Overlays
{
    /// <summary>
    /// Saved HUD positions and sizes from the HUD Editor, one line per HUD in
    /// BepInEx/config/NonsenseMenu.HudLayout.txt ("id|x|y|scale").
    /// For a HUD in the view, x/y are its spot in its parent's space (metres,
    /// the distance stays the HUD's own); for a screen HUD they are the
    /// fraction of the screen width/height.
    /// </summary>
    internal static class HudLayoutStore
    {
        internal struct Spot
        {
            public bool Moved;
            public float X, Y;
            public float Scale;
        }

        private static Dictionary<string, Spot> _spots;
        private static bool _dirty;

        private static string FilePath
        {
            get
            {
                string dir = !string.IsNullOrEmpty(BepInEx.Paths.ConfigPath) ? BepInEx.Paths.ConfigPath : Application.persistentDataPath;
                return Path.Combine(dir, "NonsenseMenu.HudLayout.txt");
            }
        }

        private static Dictionary<string, Spot> Spots
        {
            get
            {
                if (_spots != null) return _spots;
                _spots = new Dictionary<string, Spot>();
                try
                {
                    string path = FilePath;
                    if (File.Exists(path))
                    {
                        foreach (string raw in File.ReadAllLines(path))
                        {
                            string[] p = raw.Split('|');
                            if (p.Length < 5) continue;
                            var s = new Spot
                            {
                                Moved = p[1] == "1",
                                X = Parse(p[2], 0f),
                                Y = Parse(p[3], 0f),
                                Scale = Mathf.Clamp(Parse(p[4], 1f), 0.3f, 3f),
                            };
                            _spots[p[0]] = s;
                        }
                    }
                }
                catch (Exception e) { Plugin.Log?.LogWarning("HUD layout: couldn't read it: " + e.Message); }
                return _spots;
            }
        }

        private static float Parse(string s, float fallback)
        {
            float v;
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        internal static bool TryGet(string id, out Spot spot)
        {
            return Spots.TryGetValue(id, out spot);
        }

        internal static void Set(string id, Spot spot)
        {
            Spots[id] = spot;
            _dirty = true;
        }

        internal static void Reset(string id)
        {
            if (Spots.Remove(id)) _dirty = true;
        }

        internal static void ResetAll()
        {
            if (Spots.Count == 0) return;
            Spots.Clear();
            _dirty = true;
            Save();
        }

        internal static int Count { get { return Spots.Count; } }

        internal static void Save()
        {
            if (!_dirty || _spots == null) return;
            _dirty = false;
            try
            {
                var sb = new StringBuilder();
                foreach (KeyValuePair<string, Spot> kv in _spots)
                {
                    sb.Append(kv.Key).Append('|').Append(kv.Value.Moved ? "1" : "0").Append('|')
                      .Append(kv.Value.X.ToString("0.#####", CultureInfo.InvariantCulture)).Append('|')
                      .Append(kv.Value.Y.ToString("0.#####", CultureInfo.InvariantCulture)).Append('|')
                      .Append(kv.Value.Scale.ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');
                }
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch (Exception e) { Plugin.Log?.LogWarning("HUD layout: couldn't save it: " + e.Message); }
        }
    }

    /// <summary>
    /// Put on a HUD's root so the HUD Editor can move and resize it. Runs after
    /// the HUD's own code each frame: it remembers where the HUD put itself
    /// ("natural" spot) and moves / scales it to the saved spot instead. Works
    /// for HUDs that place themselves every frame and for ones that do it once.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    internal sealed class HudHandle : MonoBehaviour
    {
        internal static readonly List<HudHandle> All = new List<HudHandle>();

        internal string Id;
        internal string Title;
        /// <summary>On a screen-space canvas (pixels) rather than in the view.</summary>
        internal bool Screen;

        private RectTransform _rect;
        private bool _applied;
        private Vector3 _natPos, _natScale, _appPos, _appScale;

        internal RectTransform Rect { get { return _rect; } }
        internal Vector3 NaturalPosition { get { return _natPos; } }
        internal Vector3 NaturalScale { get { return _natScale; } }

        /// <summary>Adds (or finds) the handle on a HUD root.</summary>
        internal static HudHandle Attach(GameObject root, string id, string title, bool screen)
        {
            if (root == null) return null;
            HudHandle h = root.GetComponent<HudHandle>();
            if (h == null) h = root.AddComponent<HudHandle>();
            h.Id = id;
            h.Title = string.IsNullOrEmpty(title) ? Pretty(id) : title;
            h.Screen = screen;
            h._rect = root.transform as RectTransform;
            return h;
        }

        /// <summary>"NonsenseHud_FpsGraph" → "Fps Graph".</summary>
        internal static string Pretty(string id)
        {
            if (string.IsNullOrEmpty(id)) return "HUD";
            string s = id;
            if (s.StartsWith("NonsenseHud_")) s = s.Substring("NonsenseHud_".Length);
            else if (s.StartsWith("Nonsense")) s = s.Substring("Nonsense".Length);
            var sb = new StringBuilder(s.Length + 4);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '_') { sb.Append(' '); continue; }
                if (i > 0 && char.IsUpper(c) && !char.IsUpper(s[i - 1]) && s[i - 1] != ' ' && s[i - 1] != '_') sb.Append(' ');
                sb.Append(c);
            }
            string r = sb.ToString().Trim();
            return r.Length == 0 ? "HUD" : r;
        }

        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }

        private Vector3 CurrentPosition { get { return Screen ? _rect.position : _rect.localPosition; } }

        private void LateUpdate()
        {
            if (_rect == null) _rect = transform as RectTransform;
            if (_rect == null || string.IsNullOrEmpty(Id)) return;
            Capture();
            Apply();
        }

        /// <summary>Learns where the HUD put itself this frame (ignoring our own last write).</summary>
        private void Capture()
        {
            Vector3 pos = CurrentPosition;
            Vector3 scale = _rect.localScale;
            if (!_applied || (pos - _appPos).sqrMagnitude > 1e-12f) _natPos = pos;
            if (!_applied || (scale - _appScale).sqrMagnitude > 1e-14f) _natScale = scale;
            _applied = false;
        }

        internal void Apply()
        {
            if (_rect == null) return;
            HudLayoutStore.Spot spot;
            if (!HudLayoutStore.TryGet(Id, out spot)) return;
            Vector3 pos = _natPos;
            if (spot.Moved)
            {
                if (Screen) pos = new Vector3(spot.X * UnityEngine.Screen.width, spot.Y * UnityEngine.Screen.height, _natPos.z);
                else pos = new Vector3(spot.X, spot.Y, _natPos.z);
            }
            Vector3 scale = _natScale * Mathf.Clamp(spot.Scale <= 0f ? 1f : spot.Scale, 0.3f, 3f);
            if (Screen) _rect.position = pos; else _rect.localPosition = pos;
            _rect.localScale = scale;
            _appPos = pos;
            _appScale = scale;
            _applied = true;
        }

        /// <summary>The HUD's spot now (parent space, or screen fractions for a screen HUD).</summary>
        internal Vector2 SpotNow()
        {
            Vector3 p = CurrentPosition;
            if (Screen) return new Vector2(p.x / Mathf.Max(1, UnityEngine.Screen.width), p.y / Mathf.Max(1, UnityEngine.Screen.height));
            return new Vector2(p.x, p.y);
        }

        internal float ScaleNow()
        {
            HudLayoutStore.Spot spot;
            return HudLayoutStore.TryGet(Id, out spot) && spot.Scale > 0f ? spot.Scale : 1f;
        }

        /// <summary>The four corners on the screen (pixels), for the editor's hit test.</summary>
        internal bool ScreenCorners(Camera cam, Vector3[] world, Vector2[] screen)
        {
            if (_rect == null) return false;
            _rect.GetWorldCorners(world);
            for (int i = 0; i < 4; i++)
            {
                if (Screen) { screen[i] = world[i]; continue; }
                if (cam == null) return false;
                Vector3 sp = cam.WorldToScreenPoint(world[i]);
                if (sp.z <= 0.01f) return false;
                screen[i] = sp;
            }
            return true;
        }
    }
}
