using System;
using System.Collections.Generic;
using UnityEngine;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Procedural art for the Sketch skin, painted once into textures:
    /// the rough hand-drawn white frame, the soft vignette behind it, the
    /// wobbly title underline, and white circle icons with their glyph cut
    /// out (so the button colour shows through the ✗ / ✓ / arrow).
    /// </summary>
    internal static class SketchArt
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        // ---- noise ----
        private static float Hash(int n, int seed)
        {
            unchecked
            {
                uint h = (uint)(n * 374761393 + seed * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        /// <summary>Smooth 1D value noise in -1..1.</summary>
        private static float Noise(float t, int seed)
        {
            int i = Mathf.FloorToInt(t);
            float f = t - i;
            float u = f * f * (3f - 2f * f);
            return Mathf.Lerp(Hash(i, seed), Hash(i + 1, seed), u) * 2f - 1f;
        }

        /// <summary>A hand's wobble: slow drift plus a little fine shake (pixels).</summary>
        private static float Wobble(float t, int seed, float amp)
        {
            return Noise(t / 46f, seed) * amp + Noise(t / 7f, seed + 17) * amp * 0.28f;
        }

        private static Sprite Make(Texture2D tex, string key, Vector4 border = default)
        {
            tex.Apply(false, true);
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            Cache[key] = sprite;
            return sprite;
        }

        private static Texture2D NewTex(int w, int h)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        /// <summary>
        /// The rough white frame for a panel of <paramref name="w"/> x <paramref name="h"/>
        /// units, drawn with a <paramref name="margin"/>-unit overhang on each side
        /// (place the image that much outside the panel). Two passes of a chalky
        /// stroke per edge, overshooting at the corners like a quick sketch.
        /// </summary>
        internal static Sprite Frame(float w, float h, float margin)
        {
            string key = "frame_" + Mathf.RoundToInt(w) + "x" + Mathf.RoundToInt(h) + "_" + Mathf.RoundToInt(margin);
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            const float s = 0.5f;   // texture pixels per unit
            int tw = Mathf.CeilToInt((w + margin * 2f) * s);
            int th = Mathf.CeilToInt((h + margin * 2f) * s);
            var alpha = new float[tw * th];
            float inset = (margin + 6f) * s;          // stroke centre: just inside the panel edge
            float over = 9f * s;                       // corner overshoot

            for (int pass = 0; pass < 2; pass++)
            {
                float thick = (pass == 0 ? 9.5f : 5.0f) * s;
                float shift = (pass == 0 ? 0f : 3.4f) * s;
                float amp = (pass == 0 ? 3.0f : 3.8f) * s;
                for (int edge = 0; edge < 4; edge++)
                {
                    int seed = 31 + edge * 7 + pass * 101;
                    bool horizontal = edge < 2;
                    float len = horizontal ? tw : th;
                    float a0 = inset - over * (1f + Hash(edge, seed));
                    float a1 = len - inset + over * (1f + Hash(edge + 9, seed));
                    float baseLine = edge == 0 || edge == 2 ? inset + shift : (horizontal ? th : tw) - inset - shift;
                    int band = Mathf.CeilToInt(thick + amp * 2f + 4f);
                    int lo = Mathf.Max(0, Mathf.FloorToInt(baseLine) - band);
                    int hi = Mathf.Min((horizontal ? th : tw) - 1, Mathf.CeilToInt(baseLine) + band);
                    for (int across = lo; across <= hi; across++)
                    {
                        for (int along = 0; along < len; along++)
                        {
                            float t = Mathf.Clamp(along, a0, a1);
                            float line = baseLine + Wobble(t, seed, amp);
                            float da = along - t, dc = across - line;
                            float d = Mathf.Sqrt(da * da + dc * dc);
                            float th2 = thick * (0.8f + 0.35f * (Noise(t / 11f, seed + 3) * 0.5f + 0.5f));
                            float a = Mathf.Clamp01(th2 * 0.5f - d + 0.5f);
                            if (a <= 0f) continue;
                            int x = horizontal ? along : across;
                            int yTop = horizontal ? across : along;
                            int idx = (th - 1 - yTop) * tw + x;
                            if (a > alpha[idx]) alpha[idx] = a;
                        }
                    }
                }
            }

            var pixels = new Color32[tw * th];
            for (int i = 0; i < pixels.Length; i++)
            {
                float a = alpha[i];
                if (a <= 0f) continue;
                // chalk grain
                a *= 0.86f + 0.14f * Hash(i, 5);
                pixels[i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
            }
            Texture2D tex = NewTex(tw, th);
            tex.SetPixels32(pixels);
            return Make(tex, key);
        }

        /// <summary>The board behind the rows: lighter in the middle, darker toward the edges.</summary>
        internal static Sprite Vignette(Color centre, Color edge)
        {
            string key = "vig_" + ColorUtility.ToHtmlStringRGBA(centre) + ColorUtility.ToHtmlStringRGBA(edge);
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;
            const int n = 64;
            Texture2D tex = NewTex(n, n);
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float fx = (x + 0.5f) / n * 2f - 1f, fy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Clamp01(Mathf.Sqrt(fx * fx * 0.9f + fy * fy) / 1.32f);
                    float k = r * r * (3f - 2f * r);
                    pixels[y * n + x] = Color.Lerp(centre, edge, k);
                }
            }
            tex.SetPixels32(pixels);
            return Make(tex, key);
        }

        /// <summary>A thick hand-drawn horizontal stroke (the title underline).</summary>
        internal static Sprite Underline()
        {
            const string key = "underline";
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;
            const int tw = 640, th = 28;
            Texture2D tex = NewTex(tw, th);
            var pixels = new Color32[tw * th];
            float a0 = 6f, a1 = tw - 6f;
            for (int y = 0; y < th; y++)
            {
                for (int x = 0; x < tw; x++)
                {
                    float t = Mathf.Clamp(x, a0, a1);
                    float line = th * 0.5f + Wobble(t, 77, 1.6f);
                    float thick = 9f + 2f * Noise(t / 23f, 78);
                    float d = Mathf.Sqrt((x - t) * (x - t) + (y - line) * (y - line));
                    float a = Mathf.Clamp01(thick * 0.5f - d + 0.5f) * (0.9f + 0.1f * Hash(y * tw + x, 9));
                    pixels[y * tw + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            return Make(tex, key);
        }

        /// <summary>
        /// A white disc with a glyph cut out of it: "x", "check", "left",
        /// "right", "back", "close". Tint with the Image colour.
        /// </summary>
        internal static Sprite Circle(string glyph)
        {
            string key = "circle_" + glyph;
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;
            const int n = 96;
            float unit = 24f / n;
            Func<Vector2, float> shape = Glyph(glyph);
            Texture2D tex = NewTex(n, n);
            var pixels = new Color32[n * n];
            var c = new Vector2(12f, 12f);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2((x + 0.5f) * unit, 24f - (y + 0.5f) * unit);
                    float disc = Mathf.Clamp01(0.5f - ((p - c).magnitude - 11.4f) / unit);
                    float cut = shape == null ? 0f : Mathf.Clamp01(0.5f - shape(p) / unit);
                    float a = disc * (1f - cut);
                    pixels[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            return Make(tex, key);
        }

        private static Func<Vector2, float> Glyph(string name)
        {
            switch (name)
            {
                case "x":
                case "close":
                    return p => Mathf.Min(Line(p, V(7.6f, 7.6f), V(16.4f, 16.4f), 1.9f), Line(p, V(16.4f, 7.6f), V(7.6f, 16.4f), 1.9f));
                case "check":
                    return p => Mathf.Min(Line(p, V(6.6f, 12.4f), V(10.4f, 16.2f), 1.9f), Line(p, V(10.4f, 16.2f), V(17.6f, 8.2f), 1.9f));
                case "left":
                    return p => Mathf.Min(Line(p, V(14f, 6.8f), V(8.8f, 12f), 1.9f), Line(p, V(8.8f, 12f), V(14f, 17.2f), 1.9f));
                case "right":
                    return p => Mathf.Min(Line(p, V(10f, 6.8f), V(15.2f, 12f), 1.9f), Line(p, V(15.2f, 12f), V(10f, 17.2f), 1.9f));
                case "back":
                    return p => Mathf.Min(Mathf.Min(Line(p, V(11f, 7f), V(6.4f, 12f), 1.8f), Line(p, V(6.4f, 12f), V(11f, 17f), 1.8f)),
                                          Line(p, V(7f, 12f), V(17.6f, 12f), 1.8f));
                default:
                    return null;
            }
        }

        private static Vector2 V(float x, float y) { return new Vector2(x, y); }

        private static float Line(Vector2 p, Vector2 a, Vector2 b, float w)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-5f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude - w;
        }
    }
}
