using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// More background effects: Aurora, Starfield, Synthwave grid, Digital
    /// rain, Bubbles and Hex pulse. Same rules as the first five: drawn on the
    /// window's draw list behind every control, colored from the accent, and
    /// (with "Follows cursor") reacting to the mouse or the VR laser.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private const int FxStars = 140;
        private const int FxRainColumns = 48;
        private const int FxBubbles = 34;

        private readonly Vector3[] _stars = new Vector3[FxStars];        // x, y in -1..1, z depth
        private readonly float[] _rainY = new float[FxRainColumns];
        private readonly float[] _rainSpeed = new float[FxRainColumns];
        private readonly int[] _rainLength = new int[FxRainColumns];
        private readonly NVec2[] _bubblePos = new NVec2[FxBubbles];
        private readonly float[] _bubbleSize = new float[FxBubbles];
        private readonly float[] _bubbleSpeed = new float[FxBubbles];
        private readonly float[] _bubblePop = new float[FxBubbles];      // > 0 while popping
        private bool _fx2Ready;
        private NVec2 _fx2Size;

        /// <summary>Called from DrawBackgroundFxIn for effects 5 and up.</summary>
        private void DrawMoreFx(int effect, ImDrawListPtr draw, NVec2 min, NVec2 size, float step, float strength, Color a, Color b)
        {
            if (!_fx2Ready || NVec2.Distance(_fx2Size, size) > 40f) ResetMoreFx(size);
            switch (effect)
            {
                case 5: DrawAurora(draw, min, size, strength, a, b); break;
                case 6: DrawStarfield(draw, min, size, step, strength, a); break;
                case 7: DrawSynthGrid(draw, min, size, strength, a, b); break;
                case 8: DrawRain(draw, min, size, step, strength, a); break;
                case 9: DrawBubbles(draw, min, size, step, strength, a, b); break;
                case 10: DrawHexPulse(draw, min, size, strength, a, b); break;
            }
        }

        private void ResetMoreFx(NVec2 size)
        {
            _fx2Ready = true;
            _fx2Size = size;
            for (int i = 0; i < FxStars; i++) _stars[i] = new Vector3(FxRand() * 2f - 1f, FxRand() * 2f - 1f, 0.05f + FxRand());
            for (int i = 0; i < FxRainColumns; i++)
            {
                _rainY[i] = -FxRand() * size.Y;
                _rainSpeed[i] = 60f + FxRand() * 140f;
                _rainLength[i] = 6 + (int)(FxRand() * 14f);
            }
            for (int i = 0; i < FxBubbles; i++) NewBubble(i, size, true);
        }

        // -----------------------------------------------------------------
        // Aurora: soft colored curtains that sway, brighter near the cursor.
        // -----------------------------------------------------------------
        private void DrawAurora(ImDrawListPtr draw, NVec2 min, NVec2 size, float strength, Color a, Color b)
        {
            const int bands = 4;
            const int steps = 48;
            float colW = size.X / steps;
            for (int band = 0; band < bands; band++)
            {
                Color c = Color.Lerp(a, b, band / (float)(bands - 1));
                float baseY = size.Y * (0.25f + band * 0.13f);
                for (int i = 0; i < steps; i++)
                {
                    float x = i * colW;
                    float t = _fxTime * (0.35f + band * 0.07f);
                    float wave = Mathf.Sin(x * 0.012f + t + band) * 0.6f + Mathf.Sin(x * 0.027f - t * 1.3f + band * 2f) * 0.4f;
                    float y = baseY + wave * size.Y * 0.08f;
                    float height = size.Y * (0.18f + 0.1f * Mathf.Sin(x * 0.02f + t * 0.8f + band));
                    float glow = 0.5f + 0.5f * Mathf.Sin(x * 0.03f + t * 1.7f + band * 1.3f);
                    if (_fxHasCursor)
                    {
                        float d = Mathf.Abs(_fxCursor.X - (x + colW * 0.5f));
                        glow += Mathf.Clamp01(1f - d / 160f) * (0.6f + _fxMotion);
                    }
                    float alpha = 0.16f * strength * Mathf.Clamp01(glow);
                    uint top = FxColor(c, 0f);
                    uint mid = FxColor(c, alpha);
                    var p0 = new NVec2(min.X + x, min.Y + y - height * 0.5f);
                    var p1 = new NVec2(min.X + x + colW + 1f, min.Y + y);
                    var p2 = new NVec2(min.X + x + colW + 1f, min.Y + y + height * 0.5f);
                    draw.AddRectFilledMultiColor(p0, p1, top, top, mid, mid);
                    draw.AddRectFilledMultiColor(new NVec2(p0.X, p1.Y), p2, mid, mid, top, top);
                }
            }
        }

        // -----------------------------------------------------------------
        // Starfield: flying through stars; the cursor steers the center.
        // -----------------------------------------------------------------
        private void DrawStarfield(ImDrawListPtr draw, NVec2 min, NVec2 size, float step, float strength, Color a)
        {
            NVec2 center = new NVec2(size.X * 0.5f, size.Y * 0.5f);
            if (_fxHasCursor) center = NVec2.Lerp(center, _fxCursor, 0.35f);
            float speed = 0.22f + 0.9f * _fxMotion;
            Color tint = Color.Lerp(Color.white, a, 0.45f);
            float spread = Mathf.Max(size.X, size.Y) * 0.6f;
            for (int i = 0; i < FxStars; i++)
            {
                Vector3 s = _stars[i];
                float oldZ = s.z;
                s.z -= step * speed;
                if (s.z <= 0.02f)
                {
                    s = new Vector3(FxRand() * 2f - 1f, FxRand() * 2f - 1f, 1f);
                    oldZ = s.z;
                }
                _stars[i] = s;
                var now = new NVec2(center.X + s.x / s.z * spread * 0.25f, center.Y + s.y / s.z * spread * 0.25f);
                var before = new NVec2(center.X + s.x / oldZ * spread * 0.25f, center.Y + s.y / oldZ * spread * 0.25f);
                if (now.X < -20f || now.Y < -20f || now.X > size.X + 20f || now.Y > size.Y + 20f) continue;
                float near = 1f - s.z;
                float alpha = (0.25f + 0.75f * near) * strength;
                float width = 0.8f + 2.2f * near;
                draw.AddLine(min + before, min + now, FxColor(tint, alpha), width);
                draw.AddCircleFilled(min + now, width * 0.6f, FxColor(Color.white, alpha), 8);
            }
        }

        // -----------------------------------------------------------------
        // Synthwave grid: a glowing floor scrolling toward you under a sun.
        // -----------------------------------------------------------------
        private void DrawSynthGrid(ImDrawListPtr draw, NVec2 min, NVec2 size, float strength, Color a, Color b)
        {
            float horizon = size.Y * 0.45f;
            NVec2 sun = new NVec2(size.X * 0.5f, horizon - size.Y * 0.02f);
            if (_fxHasCursor) sun.X = Mathf.Lerp(sun.X, _fxCursor.X, 0.25f);
            float sunR = Mathf.Min(size.X, size.Y) * 0.2f;
            SoftCircle(draw, min + sun, sunR * 1.6f, b, 0.18f * strength, 6);
            draw.AddCircleFilled(min + sun, sunR, FxColor(Color.Lerp(b, Color.white, 0.2f), 0.35f * strength), 48);
            // Sun stripes.
            for (int i = 0; i < 5; i++)
            {
                float y = sun.Y + sunR * (0.15f + i * 0.17f);
                draw.AddRectFilled(new NVec2(min.X + sun.X - sunR, min.Y + y), new NVec2(min.X + sun.X + sunR, min.Y + y + 2f + i),
                    FxColor(new Color(0f, 0f, 0f, 1f), 0.25f * strength));
            }
            // Horizon glow.
            uint glow = FxColor(a, 0.3f * strength), none = FxColor(a, 0f);
            draw.AddRectFilledMultiColor(new NVec2(min.X, min.Y + horizon - 30f), new NVec2(min.X + size.X, min.Y + horizon), none, none, glow, glow);
            // Floor lines toward the horizon.
            float floor = size.Y - horizon;
            uint line = FxColor(a, 0.45f * strength);
            for (int i = -12; i <= 12; i++)
            {
                float xBottom = size.X * 0.5f + i * size.X * 0.12f;
                float xTop = size.X * 0.5f + i * size.X * 0.012f;
                draw.AddLine(new NVec2(min.X + xTop, min.Y + horizon), new NVec2(min.X + xBottom, min.Y + size.Y), line, 1.2f);
            }
            // Cross lines scroll toward you (spaced by perspective).
            float scroll = Mathf.Repeat(_fxTime * 0.6f, 1f);
            for (int i = 0; i < 14; i++)
            {
                float d = (i + scroll) / 14f;
                float y = horizon + floor * d * d;
                draw.AddLine(new NVec2(min.X, min.Y + y), new NVec2(min.X + size.X, min.Y + y), FxColor(a, (0.15f + 0.4f * d) * strength), 1.2f);
            }
        }

        // -----------------------------------------------------------------
        // Digital rain: falling columns of blocks, the head bright.
        // -----------------------------------------------------------------
        private void DrawRain(ImDrawListPtr draw, NVec2 min, NVec2 size, float step, float strength, Color a)
        {
            float colW = size.X / FxRainColumns;
            float cell = Mathf.Max(6f, colW * 0.9f);
            for (int i = 0; i < FxRainColumns; i++)
            {
                float speed = _rainSpeed[i];
                float x = i * colW + colW * 0.5f;
                if (_fxHasCursor && Mathf.Abs(_fxCursor.X - x) < 60f) speed *= 2.2f + _fxMotion * 2f;
                _rainY[i] += speed * step;
                if (_rainY[i] - _rainLength[i] * cell > size.Y)
                {
                    _rainY[i] = -FxRand() * size.Y * 0.4f;
                    _rainLength[i] = 6 + (int)(FxRand() * 14f);
                }
                for (int k = 0; k < _rainLength[i]; k++)
                {
                    float y = _rainY[i] - k * cell;
                    if (y < -cell || y > size.Y + cell) continue;
                    float fade = 1f - k / (float)_rainLength[i];
                    Color c = k == 0 ? Color.Lerp(a, Color.white, 0.7f) : a;
                    // Blocks flicker like changing glyphs.
                    float flicker = 0.65f + 0.35f * Mathf.Sin((i * 13 + k * 7) + _fxTime * 9f);
                    float s = cell * (k == 0 ? 0.55f : 0.42f);
                    draw.AddRectFilled(new NVec2(min.X + x - s * 0.5f, min.Y + y - s * 0.5f),
                        new NVec2(min.X + x + s * 0.5f, min.Y + y + s * 0.5f),
                        FxColor(c, fade * flicker * 0.55f * strength), 1.5f);
                }
            }
        }

        // -----------------------------------------------------------------
        // Bubbles: rising bubbles that pop when the cursor touches them.
        // -----------------------------------------------------------------
        private void NewBubble(int i, NVec2 size, bool anywhere)
        {
            _bubbleSize[i] = 6f + FxRand() * 22f;
            _bubbleSpeed[i] = 18f + FxRand() * 40f;
            _bubblePos[i] = new NVec2(FxRand() * size.X, anywhere ? FxRand() * size.Y : size.Y + _bubbleSize[i]);
            _bubblePop[i] = 0f;
        }

        private void DrawBubbles(ImDrawListPtr draw, NVec2 min, NVec2 size, float step, float strength, Color a, Color b)
        {
            for (int i = 0; i < FxBubbles; i++)
            {
                float r = _bubbleSize[i];
                if (_bubblePop[i] > 0f)
                {
                    // Popping: a ring that grows and fades.
                    _bubblePop[i] += step * 3f;
                    float k = _bubblePop[i];
                    if (k >= 1f)
                    {
                        NewBubble(i, size, false);
                        continue;
                    }
                    draw.AddCircle(min + _bubblePos[i], r * (1f + k), FxColor(Color.white, (1f - k) * 0.6f * strength), 24, 1.5f);
                    continue;
                }
                NVec2 p = _bubblePos[i];
                p.Y -= _bubbleSpeed[i] * step;
                p.X += Mathf.Sin(_fxTime * 1.5f + i) * 12f * step;
                _bubblePos[i] = p;
                if (p.Y < -r * 2f)
                {
                    NewBubble(i, size, false);
                    continue;
                }
                if (_fxHasCursor && NVec2.Distance(p, _fxCursor) < r + 4f)
                {
                    _bubblePop[i] = 0.01f;
                    continue;
                }
                Color c = Color.Lerp(a, b, (i % 4) / 3f);
                draw.AddCircleFilled(min + p, r, FxColor(c, 0.12f * strength), 24);
                draw.AddCircle(min + p, r, FxColor(Color.Lerp(c, Color.white, 0.4f), 0.45f * strength), 24, 1.2f);
                draw.AddCircleFilled(min + p + new NVec2(-r * 0.35f, -r * 0.35f), r * 0.22f, FxColor(Color.white, 0.4f * strength), 10);
            }
        }

        // -----------------------------------------------------------------
        // Hex pulse: a honeycomb with waves of light; the cursor sends ripples.
        // -----------------------------------------------------------------
        private void DrawHexPulse(ImDrawListPtr draw, NVec2 min, NVec2 size, float strength, Color a, Color b)
        {
            const float r = 22f;
            float w = r * 1.732f;
            float hStep = r * 1.5f;
            int rows = Mathf.CeilToInt(size.Y / hStep) + 1;
            int cols = Mathf.CeilToInt(size.X / w) + 1;
            NVec2 origin = new NVec2(size.X * 0.5f, size.Y * 0.5f);
            for (int row = 0; row < rows; row++)
            {
                for (int col = 0; col < cols; col++)
                {
                    var c = new NVec2(col * w + (row % 2) * w * 0.5f, row * hStep);
                    float d = NVec2.Distance(c, origin);
                    float wave = 0.5f + 0.5f * Mathf.Sin(d * 0.025f - _fxTime * 2.2f);
                    if (_fxHasCursor)
                    {
                        float dc = NVec2.Distance(c, _fxCursor);
                        wave += Mathf.Clamp01(1f - dc / 140f) * (0.5f + _fxMotion) * (0.5f + 0.5f * Mathf.Sin(dc * 0.08f - _fxTime * 8f));
                    }
                    wave = Mathf.Clamp01(wave);
                    if (wave < 0.15f) continue;
                    Color col2 = Color.Lerp(a, b, wave);
                    DrawHex(draw, min + c, r - 2f, FxColor(col2, wave * 0.35f * strength), FxColor(col2, wave * 0.08f * strength));
                }
            }
        }

        private static readonly NVec2[] HexPoints = new NVec2[6];

        private static void DrawHex(ImDrawListPtr draw, NVec2 center, float r, uint edge, uint fill)
        {
            NVec2[] points = HexPoints;
            for (int i = 0; i < 6; i++)
            {
                float ang = Mathf.Deg2Rad * (60f * i - 30f);
                points[i] = new NVec2(center.X + r * Mathf.Cos(ang), center.Y + r * Mathf.Sin(ang));
            }
            for (int i = 0; i < 6; i++)
            {
                draw.AddTriangleFilled(center, points[i], points[(i + 1) % 6], fill);
                draw.AddLine(points[i], points[(i + 1) % 6], edge, 1.2f);
            }
        }
    }
}
