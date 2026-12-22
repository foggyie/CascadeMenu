using System.Collections.Generic;
using UnityEngine;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Icons and picker textures for the Onyx menu, drawn in code (the UI
    /// font has no symbol glyphs): save disk, chevron, check, avatar, plus the
    /// colour picker's hue bar and saturation / brightness square.
    /// </summary>
    internal static class OnyxArt
    {
        private const int Size = 96;
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        private delegate float Cover(float x, float y);

        internal static Sprite Save() { return Get("save", SaveCover); }
        internal static Sprite ChevronDown() { return Get("chev_down", (x, y) => Line(x, y, 0.28f, 0.62f, 0.5f, 0.38f, 0.06f) + Line(x, y, 0.5f, 0.38f, 0.72f, 0.62f, 0.06f)); }
        internal static Sprite ChevronRight() { return Get("chev_right", (x, y) => Line(x, y, 0.38f, 0.26f, 0.62f, 0.5f, 0.06f) + Line(x, y, 0.62f, 0.5f, 0.38f, 0.74f, 0.06f)); }
        internal static Sprite ChevronLeft() { return Get("chev_left", (x, y) => Line(x, y, 0.62f, 0.26f, 0.38f, 0.5f, 0.06f) + Line(x, y, 0.38f, 0.5f, 0.62f, 0.74f, 0.06f)); }
        internal static Sprite Check() { return Get("check", (x, y) => Line(x, y, 0.22f, 0.52f, 0.42f, 0.32f, 0.07f) + Line(x, y, 0.42f, 0.32f, 0.8f, 0.72f, 0.07f)); }
        internal static Sprite Plus() { return Get("plus", (x, y) => Line(x, y, 0.5f, 0.22f, 0.5f, 0.78f, 0.06f) + Line(x, y, 0.22f, 0.5f, 0.78f, 0.5f, 0.06f)); }
        internal static Sprite Avatar() { return Get("avatar", AvatarCover); }
        internal static Sprite Ring() { return Get("ring", (x, y) => Mathf.Abs(Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) - 0.4f) < 0.07f ? 1f : 0f); }

        private static Sprite Get(string key, Cover cover)
        {
            if (Cache.TryGetValue(key, out Sprite sprite) && sprite != null) return sprite;
            var tex = NewTex(Size, Size);
            var pixels = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float a = 0f;
                    for (int sy = 0; sy < 4; sy++)
                        for (int sx = 0; sx < 4; sx++)
                            a += Mathf.Clamp01(cover((x + (sx + 0.5f) / 4f) / Size, (y + (sy + 0.5f) / 4f) / Size));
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

        private static Texture2D NewTex(int w, int h)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        private static float SaveCover(float x, float y)
        {
            // A floppy disk: rounded square outline, a label slot on top and a plate at the bottom.
            float edge = Box(x, y, 0.16f, 0.16f, 0.84f, 0.84f);
            bool rim = edge > -0.065f && edge <= 0f;
            bool slot = x > 0.32f && x < 0.62f && y > 0.62f && y < 0.84f && !(x > 0.38f && x < 0.56f && y > 0.62f && y < 0.78f);
            bool plate = x > 0.3f && x < 0.7f && y > 0.16f && y < 0.46f && !(x > 0.36f && x < 0.64f && y > 0.16f && y < 0.4f);
            return rim || slot || plate ? 1f : 0f;
        }

        private static float AvatarCover(float x, float y)
        {
            var p = new Vector2(x, y);
            float d = Vector2.Distance(p, new Vector2(0.5f, 0.5f));
            if (Mathf.Abs(d - 0.44f) < 0.045f) return 1f;
            if (d > 0.44f) return 0f;
            // Head and shoulders.
            if (Vector2.Distance(p, new Vector2(0.5f, 0.6f)) < 0.14f && Vector2.Distance(p, new Vector2(0.5f, 0.6f)) > 0.09f) return 1f;
            float sd = Vector2.Distance(p, new Vector2(0.5f, 0.18f));
            return sd < 0.27f && sd > 0.22f && y > 0.22f ? 1f : 0f;
        }

        // Signed distance-ish to a box: negative inside, the distance to the nearest edge.
        private static float Box(float x, float y, float x0, float y0, float x1, float y1)
        {
            return -Mathf.Min(Mathf.Min(x - x0, x1 - x), Mathf.Min(y - y0, y1 - y));
        }

        private static float Line(float x, float y, float ax, float ay, float bx, float by, float width)
        {
            var p = new Vector2(x, y);
            var a = new Vector2(ax, ay);
            Vector2 ab = new Vector2(bx, by) - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t) < width ? 1f : 0f;
        }

        // ---- colour picker -------------------------------------------------
        private static Sprite _hue;

        /// <summary>A vertical rainbow (hue 0 at the top).</summary>
        internal static Sprite HueBar()
        {
            if (_hue != null) return _hue;
            const int h = 128;
            var tex = NewTex(1, h);
            for (int y = 0; y < h; y++) tex.SetPixel(0, y, Color.HSVToRGB(1f - y / (float)(h - 1), 1f, 1f));
            tex.Apply(false, true);
            _hue = Sprite.Create(tex, new Rect(0, 0, 1, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            _hue.hideFlags = HideFlags.HideAndDontSave;
            return _hue;
        }

        private static Texture2D _svTex;
        private static Sprite _sv;
        private static float _svHue = -1f;

        /// <summary>The saturation (left → right) / brightness (bottom → top) square for one hue.</summary>
        internal static Sprite SvSquare(float hue)
        {
            const int n = 48;
            if (_svTex == null)
            {
                _svTex = NewTex(n, n);
                _sv = Sprite.Create(_svTex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                _sv.hideFlags = HideFlags.HideAndDontSave;
            }
            if (Mathf.Abs(hue - _svHue) > 0.001f)
            {
                _svHue = hue;
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                        px[y * n + x] = Color.HSVToRGB(hue, x / (float)(n - 1), y / (float)(n - 1));
                _svTex.SetPixels(px);
                _svTex.Apply(false, false);
            }
            return _sv;
        }
    }
}
