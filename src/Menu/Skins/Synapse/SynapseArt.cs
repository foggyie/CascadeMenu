using System.Collections.Generic;
using UnityEngine;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Icons for the Synapse menu, drawn in code (the UI font has no star or
    /// magnifier glyphs): an outlined / filled five-point star and a search glass.
    /// </summary>
    internal static class SynapseArt
    {
        private const int Size = 96;
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        internal static Sprite Star(bool filled) { return Get(filled ? "star_on" : "star_off", (x, y) => StarCover(x, y, filled)); }

        internal static Sprite Search() { return Get("search", SearchCover); }

        private delegate float Cover(float x, float y);

        private static Sprite Get(string key, Cover cover)
        {
            if (Cache.TryGetValue(key, out Sprite sprite) && sprite != null) return sprite;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    // 4x4 samples per pixel for smooth edges. Coordinates 0..1, y up.
                    float a = 0f;
                    for (int sy = 0; sy < 4; sy++)
                        for (int sx = 0; sx < 4; sx++)
                            a += cover((x + (sx + 0.5f) / 4f) / Size, (y + (sy + 0.5f) / 4f) / Size);
                    pixels[y * Size + x] = new Color(1f, 1f, 1f, a / 16f);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            sprite = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            Cache[key] = sprite;
            return sprite;
        }

        private static Vector2[] _star;

        private static Vector2[] StarPoints()
        {
            if (_star != null) return _star;
            _star = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float r = i % 2 == 0 ? 0.46f : 0.19f;
                float a = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
                _star[i] = new Vector2(0.5f + Mathf.Cos(a) * r, 0.52f + Mathf.Sin(a) * r);
            }
            return _star;
        }

        private static float StarCover(float x, float y, bool filled)
        {
            Vector2[] pts = StarPoints();
            var p = new Vector2(x, y);
            bool inside = false;
            float edge = float.MaxValue;
            for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            {
                Vector2 a = pts[i], b = pts[j];
                if ((a.y > y) != (b.y > y) && x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x) inside = !inside;
                edge = Mathf.Min(edge, Segment(p, a, b));
            }
            const float line = 0.035f;
            if (filled) return inside || edge < line ? 1f : 0f;
            return edge < line ? 1f : 0f;
        }

        private static float SearchCover(float x, float y)
        {
            var p = new Vector2(x, y);
            var c = new Vector2(0.43f, 0.57f);
            const float r = 0.25f, ring = 0.065f;
            if (Mathf.Abs(Vector2.Distance(p, c) - r) < ring) return 1f;
            Vector2 from = c + new Vector2(0.7071f, -0.7071f) * (r + ring * 0.5f);
            return Segment(p, from, new Vector2(0.84f, 0.16f)) < 0.075f ? 1f : 0f;
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
