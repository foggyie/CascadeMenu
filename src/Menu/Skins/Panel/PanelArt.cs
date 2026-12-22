using System;
using System.Collections.Generic;
using UnityEngine;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Baked sprites for the newer skins: rounded shapes filled with a colour
    /// function (horizontal gradients, header glows, a ring logo). Made once
    /// per key and cached; sizes are in pixels = panel units.
    /// </summary>
    internal static class PanelArt
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        /// <summary>
        /// A w×h rounded box. <paramref name="fill"/> gets (u, v) with u left→right
        /// and v top→bottom, both 0..1. topOnly rounds only the top corners.
        /// </summary>
        internal static Sprite Bake(string key, int w, int h, int radius, bool topOnly, Func<float, float, Color> fill)
        {
            Sprite sprite;
            if (Cache.TryGetValue(key, out sprite) && sprite != null) return sprite;
            w = Mathf.Clamp(w, 2, 2048);
            h = Mathf.Clamp(h, 2, 2048);
            radius = Mathf.Clamp(radius, 0, Mathf.Min(w, h) / 2);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
                name = "NonsensePanelArt_" + key
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                // Texture rows go bottom → top; v goes top → bottom.
                float v = 1f - (y + 0.5f) / h;
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    Color c = fill(u, v);
                    c.a *= Coverage(x + 0.5f, h - (y + 0.5f), w, h, radius, topOnly);
                    px[y * w + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            Cache[key] = sprite;
            return sprite;
        }

        // Anti-aliased rounded-rect mask; (x, y) from the top-left.
        private static float Coverage(float x, float y, int w, int h, int r, bool topOnly)
        {
            if (r <= 0) return 1f;
            float cx, cy;
            bool corner = false;
            if (x < r) cx = r; else if (x > w - r) cx = w - r; else cx = x;
            if (y < r) cy = r; else if (y > h - r && !topOnly) cy = h - r; else cy = y;
            corner = cx != x && cy != y;
            if (!corner) return 1f;
            float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
            return Mathf.Clamp01(r - d + 0.5f);
        }

        /// <summary>Several colours spread evenly from 0 to 1.</summary>
        internal static Color Stops(Color[] stops, float t)
        {
            if (stops == null || stops.Length == 0) return Color.white;
            if (stops.Length == 1) return stops[0];
            t = Mathf.Clamp01(t) * (stops.Length - 1);
            int i = Mathf.Min(stops.Length - 2, (int)t);
            return Color.Lerp(stops[i], stops[i + 1], t - i);
        }

        /// <summary>
        /// The skins' own logo: an "N" for Nonsense with the colours running across
        /// it, or a plain ring when you gave the menu your own name.
        /// </summary>
        internal static Sprite Logo(string key, int size, float thickness, Color[] stops)
        {
            bool ring = MenuBrand.Custom;
            key += ring ? "_ring" : "_n";
            Sprite sprite;
            if (Cache.TryGetValue(key, out sprite) && sprite != null) return sprite;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
                name = "NonsensePanelRing_" + key
            };
            var px = new Color32[size * size];
            float c = size * 0.5f, outer = c - 1f, inner = outer - thickness;
            // The N: two uprights and the slash between them, all with round ends (y goes up).
            float half = thickness * 0.5f, l = size * 0.12f + half, r = size - l, lo = size * 0.08f + half, hi = size - lo;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - c, dy = y + 0.5f - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a, at;
                if (ring)
                {
                    a = Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - inner + 0.5f);
                    at = Mathf.Repeat((Mathf.Atan2(dy, dx) * Mathf.Rad2Deg + 180f) / 360f, 1f);
                }
                else
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float near = Mathf.Min(ToLine(p, new Vector2(l, lo), new Vector2(l, hi)),
                        Mathf.Min(ToLine(p, new Vector2(r, lo), new Vector2(r, hi)), ToLine(p, new Vector2(l, hi), new Vector2(r, lo))));
                    a = Mathf.Clamp01(half - near + 0.5f);
                    at = (p.x + size - p.y) / (2f * size);
                }
                Color col = Stops(stops, at);
                col.a *= a;
                px[y * size + x] = col;
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>Distance from a point to a line between two points.</summary>
        private static float ToLine(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            return (p - (a + ab * t)).magnitude;
        }

        internal static Color Hex(string hex)
        {
            Color c;
            return ColorUtility.TryParseHtmlString(hex, out c) ? c : Color.magenta;
        }
    }
}
