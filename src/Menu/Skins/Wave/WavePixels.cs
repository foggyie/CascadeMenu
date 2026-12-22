using System;
using System.Collections.Generic;
using UnityEngine;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// The Wave menu's picture: a texture drawn by hand with a chunky 5×7 pixel
    /// font (no ImGui, no TextMeshPro). Coordinates are top-left pixels.
    /// </summary>
    internal sealed class WavePixels
    {
        internal readonly int Width;
        internal readonly int Height;
        internal readonly Texture2D Texture;
        private readonly Color32[] _pixels;
        private readonly Color32[] _blank;

        internal WavePixels(int width, int height)
        {
            Width = width;
            Height = height;
            _pixels = new Color32[width * height];
            _blank = new Color32[width * height];
            Texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
                name = "Nonsense Wave"
            };
        }

        internal void Clear()
        {
            Array.Copy(_blank, _pixels, _pixels.Length);
        }

        internal void Upload()
        {
            Texture.SetPixels32(_pixels);
            Texture.Apply(false);
        }

        internal void Fill(int x, int y, int w, int h, Color32 c)
        {
            int x0 = Mathf.Max(0, x), y0 = Mathf.Max(0, y);
            int x1 = Mathf.Min(Width, x + w), y1 = Mathf.Min(Height, y + h);
            if (c.a == 255)
            {
                for (int py = y0; py < y1; py++)
                {
                    int row = (Height - 1 - py) * Width;
                    for (int px = x0; px < x1; px++) _pixels[row + px] = c;
                }
                return;
            }
            float a = c.a / 255f;
            for (int py = y0; py < y1; py++)
            {
                int row = (Height - 1 - py) * Width;
                for (int px = x0; px < x1; px++)
                {
                    Color32 d = _pixels[row + px];
                    float da = d.a / 255f;
                    float oa = a + da * (1f - a);
                    if (oa <= 0f) continue;
                    _pixels[row + px] = new Color32(
                        (byte)((c.r * a + d.r * da * (1f - a)) / oa),
                        (byte)((c.g * a + d.g * da * (1f - a)) / oa),
                        (byte)((c.b * a + d.b * da * (1f - a)) / oa),
                        (byte)(oa * 255f));
                }
            }
        }

        internal void Outline(int x, int y, int w, int h, int t, Color32 c)
        {
            Fill(x, y, w, t, c);
            Fill(x, y + h - t, w, t, c);
            Fill(x, y, t, h, c);
            Fill(x + w - t, y, t, h, c);
        }

        /// <summary>Blends one colour onto one pixel at the given coverage (0..1).</summary>
        private void Blend(int px, int py, Color32 c, float coverage)
        {
            if (px < 0 || py < 0 || px >= Width || py >= Height || coverage <= 0f) return;
            float a = (c.a / 255f) * Mathf.Clamp01(coverage);
            if (a <= 0f) return;
            int idx = (Height - 1 - py) * Width + px;
            Color32 d = _pixels[idx];
            float da = d.a / 255f;
            float oa = a + da * (1f - a);
            if (oa <= 0f) return;
            _pixels[idx] = new Color32(
                (byte)((c.r * a + d.r * da * (1f - a)) / oa),
                (byte)((c.g * a + d.g * da * (1f - a)) / oa),
                (byte)((c.b * a + d.b * da * (1f - a)) / oa),
                (byte)(oa * 255f));
        }

        /// <summary>A filled circle with a soft 1px edge, centred on (cx, cy).</summary>
        internal void FillCircle(float cx, float cy, float r, Color32 c)
        {
            if (r <= 0f) return;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r)), x1 = Mathf.Min(Width, Mathf.CeilToInt(cx + r) + 1);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r)), y1 = Mathf.Min(Height, Mathf.CeilToInt(cy + r) + 1);
            for (int py = y0; py < y1; py++)
            for (int px = x0; px < x1; px++)
            {
                float dx = px + 0.5f - cx, dy = py + 0.5f - cy;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                Blend(px, py, c, r + 0.5f - d);
            }
        }

        /// <summary>A rounded rectangle, drawn in one pass so translucent fills don't seam.</summary>
        internal void FillRound(int x, int y, int w, int h, int radius, Color32 c)
        {
            if (w <= 0 || h <= 0) return;
            radius = Mathf.Clamp(radius, 0, Mathf.Min(w, h) / 2);
            if (radius <= 0) { Fill(x, y, w, h, c); return; }
            int x0 = Mathf.Max(0, x), y0 = Mathf.Max(0, y);
            int x1 = Mathf.Min(Width, x + w), y1 = Mathf.Min(Height, y + h);
            for (int py = y0; py < y1; py++)
            for (int px = x0; px < x1; px++)
            {
                float fx = px + 0.5f - x, fy = py + 0.5f - y;
                float dx = Mathf.Max(Mathf.Max(radius - fx, fx - (w - radius)), 0f);
                float dy = Mathf.Max(Mathf.Max(radius - fy, fy - (h - radius)), 0f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                Blend(px, py, c, radius + 0.5f - d);
            }
        }

        /// <summary>A rounded-rectangle outline of thickness <paramref name="t"/>.</summary>
        internal void RoundOutline(int x, int y, int w, int h, int radius, int t, Color32 c)
        {
            if (w <= 0 || h <= 0 || t <= 0) return;
            radius = Mathf.Clamp(radius, 0, Mathf.Min(w, h) / 2);
            int x0 = Mathf.Max(0, x), y0 = Mathf.Max(0, y);
            int x1 = Mathf.Min(Width, x + w), y1 = Mathf.Min(Height, y + h);
            for (int py = y0; py < y1; py++)
            for (int px = x0; px < x1; px++)
            {
                float fx = px + 0.5f - x, fy = py + 0.5f - y;
                float dx = Mathf.Max(Mathf.Max(radius - fx, fx - (w - radius)), 0f);
                float dy = Mathf.Max(Mathf.Max(radius - fy, fy - (h - radius)), 0f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float outer = radius + 0.5f - d;              // 1 at edge, fades out
                float inner = d - (radius - t) + 0.5f;        // only the rim
                Blend(px, py, c, Mathf.Min(outer, inner));
            }
        }

        /// <summary>A top-to-bottom colour gradient filling a rectangle.</summary>
        internal void VGradient(int x, int y, int w, int h, Color32 top, Color32 bottom)
        {
            if (h <= 0) return;
            for (int row = 0; row < h; row++)
            {
                float t = h > 1 ? row / (float)(h - 1) : 0f;
                Fill(x, y + row, w, 1, Color32.Lerp(top, bottom, t));
            }
        }

        /// <summary>Width of a text in pixels at this scale.</summary>
        internal static int TextWidth(string text, int scale)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return text.Length * 6 * scale - scale;
        }

        /// <summary>Cuts a text to fit a width, ending in "..".</summary>
        internal static string Fit(string text, int scale, int width)
        {
            if (string.IsNullOrEmpty(text) || TextWidth(text, scale) <= width) return text;
            int chars = Mathf.Max(1, (width + scale) / (6 * scale) - 2);
            return text.Substring(0, Mathf.Min(text.Length, chars)) + "..";
        }

        /// <summary>Pixel text with a hard drop shadow. Returns its width.</summary>
        internal int Text(string text, int x, int y, int scale, Color32 color)
        {
            return Text(text, x, y, scale, color, color);
        }

        /// <summary>Pixel text fading from one color to another, left to right.</summary>
        internal int Text(string text, int x, int y, int scale, Color32 from, Color32 to)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            if (NonsenseMenu.Menu.MenuBrand.Custom)
                text = NonsenseMenu.Menu.MenuBrand.Rename(text).Replace("NONSENSE", NonsenseMenu.Menu.MenuBrand.Name.ToUpperInvariant());
            int width = TextWidth(text, scale);
            int shadow = Mathf.Max(1, scale / 2 + 1);
            var dark = new Color32(0, 0, 0, (byte)Mathf.Min(220, from.a));
            DrawGlyphs(text, x + shadow, y + shadow, scale, dark, dark, width);
            DrawGlyphs(text, x, y, scale, from, to, width);
            return width;
        }

        /// <summary>
        /// Highlighted pixel text: a glowing colored rim around a bright fill
        /// (the selected tab). Returns its width.
        /// </summary>
        internal int TextGlow(string text, int x, int y, int scale, Color32 from, Color32 to, Color32 glow)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int width = TextWidth(text, scale);
            int g = Mathf.Max(2, scale / 2 + 1);
            var soft = new Color32(glow.r, glow.g, glow.b, (byte)(glow.a * 0.35f));
            // Soft outer haze, then a solid rim, then the letters.
            for (int dy = -g - 2; dy <= g + 2; dy += g + 2)
            for (int dx = -g - 2; dx <= g + 2; dx += g + 2)
                if (dx != 0 || dy != 0) DrawGlyphs(text, x + dx, y + dy, scale, soft, soft, width);
            for (int dy = -g; dy <= g; dy += g)
            for (int dx = -g; dx <= g; dx += g)
                if (dx != 0 || dy != 0) DrawGlyphs(text, x + dx, y + dy, scale, glow, glow, width);
            DrawGlyphs(text, x, y, scale, from, to, width);
            return width;
        }

        private void DrawGlyphs(string text, int x, int y, int scale, Color32 from, Color32 to, int width)
        {
            int cx = x;
            for (int i = 0; i < text.Length; i++)
            {
                string[] glyph = Glyph(text[i]);
                if (glyph != null)
                {
                    float t = width > 0 ? Mathf.Clamp01((cx - x + 2.5f * scale) / width) : 0f;
                    Color32 c = Color32.Lerp(from, to, t);
                    for (int row = 0; row < 7; row++)
                    {
                        string bits = glyph[row];
                        for (int col = 0; col < 5; col++)
                        {
                            if (bits[col] == '#') Fill(cx + col * scale, y + row * scale, scale, scale, c);
                        }
                    }
                }
                cx += 6 * scale;
            }
        }

        // -----------------------------------------------------------------
        // 5×7 font (upper case; lower case is drawn as upper case)
        // -----------------------------------------------------------------
        private static Dictionary<char, string[]> _font;

        private static string[] Glyph(char c)
        {
            if (_font == null) _font = BuildFont();
            if (c == ' ') return null;
            c = char.ToUpperInvariant(c);
            string[] glyph;
            if (_font.TryGetValue(c, out glyph)) return glyph;
            return _font['?'];
        }

        private static Dictionary<char, string[]> BuildFont()
        {
            var f = new Dictionary<char, string[]>();
            f['A'] = new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" };
            f['B'] = new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." };
            f['C'] = new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." };
            f['D'] = new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." };
            f['E'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" };
            f['F'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." };
            f['G'] = new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".####" };
            f['H'] = new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" };
            f['I'] = new[] { ".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###." };
            f['J'] = new[] { "..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##.." };
            f['K'] = new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" };
            f['L'] = new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" };
            f['M'] = new[] { "#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#" };
            f['N'] = new[] { "#...#", "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#" };
            f['O'] = new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." };
            f['P'] = new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." };
            f['Q'] = new[] { ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#" };
            f['R'] = new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" };
            f['S'] = new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." };
            f['T'] = new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." };
            f['U'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." };
            f['V'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.." };
            f['W'] = new[] { "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "#.#.#", ".#.#." };
            f['X'] = new[] { "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#" };
            f['Y'] = new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." };
            f['Z'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" };
            f['0'] = new[] { ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###." };
            f['1'] = new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." };
            f['2'] = new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####" };
            f['3'] = new[] { "####.", "....#", "....#", ".###.", "....#", "....#", "####." };
            f['4'] = new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." };
            f['5'] = new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." };
            f['6'] = new[] { "..##.", ".#...", "#....", "####.", "#...#", "#...#", ".###." };
            f['7'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." };
            f['8'] = new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." };
            f['9'] = new[] { ".###.", "#...#", "#...#", ".####", "....#", "...#.", ".##.." };
            f['.'] = new[] { ".....", ".....", ".....", ".....", ".....", ".##..", ".##.." };
            f[','] = new[] { ".....", ".....", ".....", ".....", ".##..", "..#..", ".#..." };
            f[':'] = new[] { ".....", ".##..", ".##..", ".....", ".##..", ".##..", "....." };
            f[';'] = new[] { ".....", ".##..", ".##..", ".....", ".##..", "..#..", ".#..." };
            f['!'] = new[] { "..#..", "..#..", "..#..", "..#..", "..#..", ".....", "..#.." };
            f['?'] = new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".....", "..#.." };
            f['-'] = new[] { ".....", ".....", ".....", "#####", ".....", ".....", "....." };
            f['_'] = new[] { ".....", ".....", ".....", ".....", ".....", ".....", "#####" };
            f['+'] = new[] { ".....", "..#..", "..#..", "#####", "..#..", "..#..", "....." };
            f['='] = new[] { ".....", ".....", "#####", ".....", "#####", ".....", "....." };
            f['/'] = new[] { "....#", "....#", "...#.", "..#..", ".#...", "#....", "#...." };
            f['\\'] = new[] { "#....", "#....", ".#...", "..#..", "...#.", "....#", "....#" };
            f['('] = new[] { "...#.", "..#..", ".#...", ".#...", ".#...", "..#..", "...#." };
            f[')'] = new[] { ".#...", "..#..", "...#.", "...#.", "...#.", "..#..", ".#..." };
            f['['] = new[] { ".###.", ".#...", ".#...", ".#...", ".#...", ".#...", ".###." };
            f[']'] = new[] { ".###.", "...#.", "...#.", "...#.", "...#.", "...#.", ".###." };
            f['<'] = new[] { "...#.", "..#..", ".#...", "#....", ".#...", "..#..", "...#." };
            f['>'] = new[] { ".#...", "..#..", "...#.", "....#", "...#.", "..#..", ".#..." };
            f['\''] = new[] { "..#..", "..#..", ".#...", ".....", ".....", ".....", "....." };
            f['"'] = new[] { ".#.#.", ".#.#.", ".....", ".....", ".....", ".....", "....." };
            f['#'] = new[] { ".#.#.", ".#.#.", "#####", ".#.#.", "#####", ".#.#.", ".#.#." };
            f['@'] = new[] { ".###.", "#...#", "#.###", "#.#.#", "#.###", "#....", ".####" };
            f['%'] = new[] { "##..#", "##..#", "...#.", "..#..", ".#...", "#..##", "#..##" };
            f['&'] = new[] { ".##..", "#..#.", "#.#..", ".#...", "#.#.#", "#..#.", ".##.#" };
            f['*'] = new[] { ".....", "#.#.#", ".###.", "#####", ".###.", "#.#.#", "....." };
            f['|'] = new[] { "..#..", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." };
            f['$'] = new[] { "..#..", ".####", "#.#..", ".###.", "..#.#", "####.", "..#.." };
            f['^'] = new[] { "..#..", ".#.#.", "#...#", ".....", ".....", ".....", "....." };
            f['~'] = new[] { ".....", ".....", ".#...", "#.#.#", "...#.", ".....", "....." };
            f['·'] = new[] { ".....", ".....", ".....", ".##..", ".##..", ".....", "....." };
            return f;
        }
    }
}
