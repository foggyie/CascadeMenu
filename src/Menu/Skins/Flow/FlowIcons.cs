using System;
using System.Collections.Generic;
using UnityEngine;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Line icons for the Flow skin. The UI font has no symbol glyphs (they
    /// render as empty boxes), so each icon is painted once from signed
    /// distance shapes into a small white texture and tinted by the Image.
    /// Shapes are drawn on a 24-unit grid, y pointing down (like SVG).
    /// </summary>
    internal static class FlowIcons
    {
        private const int Size = 64;
        private const float Stroke = 1.1f;
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        /// <summary>The icon for a sidebar tab name.</summary>
        internal static string ForTab(string name)
        {
            switch ((name ?? string.Empty).ToLowerInvariant())
            {
                case "quick": case "enabled": case "instance": return "star";
                case "search": return "search";
                case "movement": return "move";
                case "visual": case "visuals": return "eye";
                case "world": case "room": return "globe";
                case "fun": return "smile";
                case "client": return "monitor";
                case "player": case "profile": return "person";
                case "settings": return "gear";
                case "mothership": return "ufo";
                case "experimental": return "flask";
                case "guns": return "target";
                default: return "dot";
            }
        }

        internal static Sprite Get(string name)
        {
            name = name ?? "dot";
            if (Cache.TryGetValue(name, out Sprite cached) && cached != null) return cached;

            Func<Vector2, float> shape = Shape(name);
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[Size * Size];
            float unit = 24f / Size;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    // texture rows go bottom-up; the icon grid goes top-down
                    var p = new Vector2((x + 0.5f) * unit, 24f - (y + 0.5f) * unit);
                    float a = Mathf.Clamp01(0.5f - shape(p) / unit);
                    pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            Cache[name] = sprite;
            return sprite;
        }

        /// <summary>
        /// A 9-sliced panel with only ONE rounded corner, at the bottom left or
        /// bottom right (the sidebar's outer corner). One image instead of
        /// overlapping patches, so it stays even when the panel is see-through.
        /// </summary>
        internal static Sprite BottomCorner(int radius, bool left)
        {
            radius = Mathf.Max(1, radius);
            string key = "corner_" + radius + (left ? "L" : "R");
            if (Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            int size = radius * 2 + 12;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float fx = x + 0.5f - half, fy = y + 0.5f - half;   // texture y points up
                    bool rounded = fy < 0f && (fx < 0f) == left;
                    float r = rounded ? radius : 0f;
                    float qx = Mathf.Abs(fx) - half + r, qy = Mathf.Abs(fy) - half + r;
                    float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
                    float a = Mathf.Clamp01(0.5f - d);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            float border = radius + 2f;
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            Cache[key] = sprite;
            return sprite;
        }

        private static Func<Vector2, float> Shape(string name)
        {
            Vector2 c = new Vector2(12f, 12f);
            switch (name)
            {
                case "star":
                    return p => Mathf.Abs(Star(p, new Vector2(12f, 13f), 9.6f, 0.46f)) - Stroke;
                case "search":
                    return p => U(Ring(p, new Vector2(10.5f, 10.5f), 6.5f), Line(p, new Vector2(15.5f, 15.5f), new Vector2(20.5f, 20.5f), 1.4f));
                case "move":
                    return p => U(U(Line(p, V(5f, 6.5f), V(10.5f, 12f)), Line(p, V(10.5f, 12f), V(5f, 17.5f))),
                                  U(Line(p, V(12.5f, 6.5f), V(18f, 12f)), Line(p, V(18f, 12f), V(12.5f, 17.5f))));
                case "eye":
                    return p => U(EllipseRing(p, c, 10f, 6.2f), Disc(p, c, 2.9f));
                case "globe":
                    // Meridians: two circular arcs through the poles, clipped to the globe.
                    return p => U(U(Ring(p, c, 9.5f),
                                    Mathf.Max(U(Ring(p, V(20.64f, 12f), 12.84f, 1f), Ring(p, V(3.36f, 12f), 12.84f, 1f)), Disc(p, c, 9.3f))),
                                  Line(p, V(2.5f, 12f), V(21.5f, 12f), 1f));
                case "smile":
                    return p => U(U(Ring(p, c, 9.5f), Disc(p, V(8.8f, 9.5f), 1.45f)),
                                  U(Disc(p, V(15.2f, 9.5f), 1.45f), HalfRing(p, V(12f, 12.8f), 4.6f, false)));
                case "monitor":
                    return p => U(BoxRing(p, V(12f, 10.5f), V(9.5f, 6.5f), 2f),
                                  U(Line(p, V(12f, 17f), V(12f, 20.2f)), Line(p, V(8f, 20.5f), V(16f, 20.5f))));
                case "person":
                    return p => U(Ring(p, V(12f, 8f), 3.8f), HalfRing(p, V(12f, 21f), 7.5f, true));
                case "gear":
                    return p =>
                    {
                        float d = U(Ring(p, c, 6.4f, 1.3f), Ring(p, c, 2.5f));
                        for (int k = 0; k < 8; k++)
                        {
                            float ang = k * Mathf.PI / 4f;
                            var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                            d = U(d, Line(p, c + dir * 7.4f, c + dir * 9.6f, 1.7f));
                        }
                        return d;
                    };
                case "ufo":
                    return p => U(EllipseRing(p, V(12f, 14.5f), 10f, 3.8f), HalfRing(p, V(12f, 11.5f), 4.8f, true));
                case "flask":
                    return p =>
                    {
                        float d = Line(p, V(8.5f, 3f), V(15.5f, 3f));
                        d = U(d, Line(p, V(10f, 3f), V(10f, 9.5f)));
                        d = U(d, Line(p, V(14f, 3f), V(14f, 9.5f)));
                        d = U(d, Line(p, V(10f, 9.5f), V(4.5f, 19.8f)));
                        d = U(d, Line(p, V(14f, 9.5f), V(19.5f, 19.8f)));
                        d = U(d, Line(p, V(4.5f, 19.8f), V(19.5f, 19.8f)));
                        return U(d, Line(p, V(7.5f, 15f), V(16.5f, 15f), 0.9f));
                    };
                case "dots":
                    return p => U(U(Disc(p, V(12f, 5f), 2f), Disc(p, c, 2f)), Disc(p, V(12f, 19f), 2f));
                case "close":
                    return p => U(Line(p, V(6.5f, 6.5f), V(17.5f, 17.5f), 1.4f), Line(p, V(17.5f, 6.5f), V(6.5f, 17.5f), 1.4f));
                case "target":
                    return p =>
                    {
                        float d = U(Ring(p, c, 6.8f), Disc(p, c, 2.2f));
                        d = U(d, Line(p, V(12f, 1.5f), V(12f, 4.8f)));
                        d = U(d, Line(p, V(12f, 19.2f), V(12f, 22.5f)));
                        d = U(d, Line(p, V(1.5f, 12f), V(4.8f, 12f)));
                        return U(d, Line(p, V(19.2f, 12f), V(22.5f, 12f)));
                    };
                case "hand":
                    return p =>
                    {
                        float d = BoxRing(p, V(12f, 16f), V(6f, 5f), 3f);
                        d = U(d, Line(p, V(8.2f, 11f), V(8.2f, 5f)));
                        d = U(d, Line(p, V(11.4f, 11f), V(11.4f, 3f)));
                        d = U(d, Line(p, V(14.6f, 11f), V(14.6f, 3.6f)));
                        d = U(d, Line(p, V(17.6f, 12f), V(17.6f, 6.5f)));
                        return U(d, Line(p, V(6.2f, 15f), V(3f, 11.5f)));
                    };
                case "grip":
                    return p => U(U(Line(p, V(21f, 8f), V(8f, 21f), 1.2f), Line(p, V(21f, 13.5f), V(13.5f, 21f), 1.2f)), Line(p, V(21f, 19f), V(19f, 21f), 1.2f));
                case "chevron":
                    return p => U(Line(p, V(7f, 9.5f), V(12f, 14.5f), 1.3f), Line(p, V(12f, 14.5f), V(17f, 9.5f), 1.3f));
                default:
                    return p => Disc(p, c, 4f);
            }
        }

        // ---- signed distance helpers (negative inside) ----
        private static Vector2 V(float x, float y) { return new Vector2(x, y); }
        private static float U(float a, float b) { return Mathf.Min(a, b); }
        private static float Disc(Vector2 p, Vector2 c, float r) { return (p - c).magnitude - r; }
        private static float Ring(Vector2 p, Vector2 c, float r, float w = Stroke) { return Mathf.Abs((p - c).magnitude - r) - w; }

        private static float Line(Vector2 p, Vector2 a, Vector2 b, float w = Stroke)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-5f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude - w;
        }

        /// <summary>Half of a ring: the top half (y below the centre) or the bottom half.</summary>
        private static float HalfRing(Vector2 p, Vector2 c, float r, bool top)
        {
            bool inHalf = top ? p.y <= c.y : p.y >= c.y;
            if (inHalf) return Ring(p, c, r);
            float l = (p - new Vector2(c.x - r, c.y)).magnitude;
            float rr = (p - new Vector2(c.x + r, c.y)).magnitude;
            return Mathf.Min(l, rr) - Stroke;
        }

        private static float EllipseRing(Vector2 p, Vector2 c, float a, float b)
        {
            var q = new Vector2((p.x - c.x) / a, (p.y - c.y) / b);
            float d = (q.magnitude - 1f) * Mathf.Min(a, b);
            return Mathf.Abs(d) - Stroke;
        }

        private static float BoxRing(Vector2 p, Vector2 c, Vector2 half, float r)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + new Vector2(r, r);
            float d = Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
            return Mathf.Abs(d) - Stroke;
        }

        /// <summary>Five-point star (Inigo Quilez's sdStar5), point up.</summary>
        private static float Star(Vector2 p, Vector2 c, float r, float rf)
        {
            var k1 = new Vector2(0.809016994375f, -0.587785252292f);
            var k2 = new Vector2(-k1.x, k1.y);
            var q = new Vector2(Mathf.Abs(p.x - c.x), c.y - p.y);   // y up
            q -= 2f * Mathf.Max(Vector2.Dot(k1, q), 0f) * k1;
            q -= 2f * Mathf.Max(Vector2.Dot(k2, q), 0f) * k2;
            q.x = Mathf.Abs(q.x);
            q.y -= r;
            Vector2 ba = rf * new Vector2(-k1.y, k1.x) - new Vector2(0f, 1f);
            float h = Mathf.Clamp(Vector2.Dot(q, ba) / Vector2.Dot(ba, ba), 0f, r);
            return (q - ba * h).magnitude * Mathf.Sign(q.y * ba.x - q.x * ba.y);
        }
    }
}
