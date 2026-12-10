using System;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace CascadeMenu.ImGuiMenu
{
    /// <summary>
    /// Animated background effects for the main window (Settings → Background
    /// effect): Liquid, Smoke, Flow lines and Particles. They are drawn on the
    /// window's draw list right after the backdrop, so every control and panel
    /// sits on top of them. With "Follows cursor" on they react to the mouse
    /// on PC and to the laser pointer on the VR panel (ImGui's mouse position
    /// is the laser hit there).
    /// </summary>
    internal sealed partial class ImGuiCascadeView
    {
        private const int FxBlobs = 7;
        private const int FxRipples = 24;
        private const int FxSmoke = 110;
        private const int FxLines = 18;
        private const int FxLinePoints = 56;
        private const int FxDots = 64;

        private readonly System.Random _fxRandom = new System.Random(7);

        // Cursor tracking (window-local pixels).
        private NVec2 _fxCursor;
        private NVec2 _fxCursorVelocity;
        private bool _fxHasCursor;
        private float _fxMotion;          // 0 = cursor still, 1 = moving fast (smoothed)
        private NVec2 _fxLastRipple;
        private float _fxTime;
        private int _fxLastEffect = -1;

        // Liquid
        private readonly NVec2[] _blobPos = new NVec2[FxBlobs];
        private readonly NVec2[] _rippleAt = new NVec2[FxRipples];
        private readonly float[] _rippleAge = new float[FxRipples];
        private int _rippleNext;

        // Smoke
        private readonly NVec2[] _smokePos = new NVec2[FxSmoke];
        private readonly NVec2[] _smokeVel = new NVec2[FxSmoke];
        private readonly float[] _smokeAge = new float[FxSmoke];
        private readonly float[] _smokeLife = new float[FxSmoke];
        private readonly float[] _smokeSize = new float[FxSmoke];
        private float _smokeSpawn;
        private float _smokeTrail;

        // Particles
        private readonly NVec2[] _dotPos = new NVec2[FxDots];
        private readonly NVec2[] _dotVel = new NVec2[FxDots];
        private readonly float[] _dotSize = new float[FxDots];

        private float FxRand() { return (float)_fxRandom.NextDouble(); }

        /// <summary>
        /// Lets the panels see-through a little when an effect is on with the
        /// Solid background, so the effect isn't hidden behind them.
        /// </summary>
        private bool BackgroundFxOn
        {
            get { return _config != null && _config.ImGuiBgEffect.Value > 0; }
        }

        /// <summary>
        /// Plain look: behind the whole window body. (Skins paint their own solid
        /// frame over this, so with a skin the effect is drawn from DrawPContent,
        /// behind the page area, instead.)
        /// </summary>
        private void DrawBackgroundFx()
        {
            if (!BackgroundFxOn || SkinOn) return;
            NVec2 min = ImGui.GetWindowPos();
            NVec2 size = ImGui.GetWindowSize();
            float title = Mathf.Max(0f, ImGui.GetCursorStartPos().Y - ImGui.GetStyle().WindowPadding.Y);
            min.Y += title;
            size.Y = Mathf.Max(1f, size.Y - title);
            DrawBackgroundFxIn(min, size);
        }

        /// <summary>Draws the chosen effect into one rectangle of the current window.</summary>
        private void DrawBackgroundFxIn(NVec2 min, NVec2 size)
        {
            if (!BackgroundFxOn || Simple) return;
            int effect = _config.ImGuiBgEffect.Value;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            if (size.X < 20f || size.Y < 20f) return;
            NVec2 max = new NVec2(min.X + size.X, min.Y + size.Y);

            float dt = Mathf.Clamp(ImGui.GetIO().DeltaTime, 0.0001f, 0.05f);
            float speed = Mathf.Clamp(_config.ImGuiBgEffectSpeed.Value, 0.2f, 3f);
            float strength = Mathf.Clamp(_config.ImGuiBgEffectStrength.Value, 0.1f, 1f);
            _fxTime += dt * speed;

            if (effect != _fxLastEffect)
            {
                _fxLastEffect = effect;
                ResetFx(size);
            }

            TrackFxCursor(min, size, dt);

            Color accent = ImGuiStyleBuilder.Accent(_config);
            float h, s, v;
            Color.RGBToHSV(accent, out h, out s, out v);
            Color second = Color.HSVToRGB(Mathf.Repeat(h + 0.11f, 1f), Mathf.Clamp01(s * 0.9f), Mathf.Clamp01(Mathf.Max(v, 0.6f)));

            draw.PushClipRect(min, max, true);
            switch (effect)
            {
                case 1: DrawLiquid(draw, min, size, dt * speed, strength, accent, second); break;
                case 2: DrawSmoke(draw, min, size, dt * speed, dt, strength, accent); break;
                case 3: DrawFlowLines(draw, min, size, strength, accent, second); break;
                case 4: DrawParticles(draw, min, size, dt * speed, strength, accent, second); break;
            }
            draw.PopClipRect();
        }

        private void ResetFx(NVec2 size)
        {
            for (int i = 0; i < FxBlobs; i++) _blobPos[i] = new NVec2(size.X * FxRand(), size.Y * FxRand());
            for (int i = 0; i < FxRipples; i++) _rippleAge[i] = 99f;
            for (int i = 0; i < FxSmoke; i++) _smokeAge[i] = _smokeLife[i] = 0f;
            for (int i = 0; i < FxDots; i++)
            {
                _dotPos[i] = new NVec2(size.X * FxRand(), size.Y * FxRand());
                float a = FxRand() * Mathf.PI * 2f;
                float sp = 8f + FxRand() * 18f;
                _dotVel[i] = new NVec2(Mathf.Cos(a) * sp, Mathf.Sin(a) * sp);
                _dotSize[i] = 1.4f + FxRand() * 1.4f;
            }
        }

        private void TrackFxCursor(NVec2 min, NVec2 size, float dt)
        {
            NVec2 mouse = ImGui.GetIO().MousePos;
            NVec2 local = new NVec2(mouse.X - min.X, mouse.Y - min.Y);
            bool inside = _config.ImGuiBgEffectReact.Value &&
                          mouse.X > -1e6f && local.X >= 0f && local.Y >= 0f && local.X <= size.X && local.Y <= size.Y;
            if (!inside)
            {
                _fxHasCursor = false;
                _fxCursorVelocity = NVec2.Zero;
                _fxMotion = Mathf.MoveTowards(_fxMotion, 0f, dt * 2f);
                return;
            }
            if (!_fxHasCursor)
            {
                _fxCursor = local;
                _fxLastRipple = local;
                _fxHasCursor = true;
            }
            NVec2 velocity = (local - _fxCursor) / dt;
            float k = 1f - Mathf.Exp(-12f * dt);
            _fxCursorVelocity = NVec2.Lerp(_fxCursorVelocity, velocity, k);
            _fxCursor = local;
            float target = Mathf.Clamp01(_fxCursorVelocity.Length() / 900f);
            _fxMotion = Mathf.Lerp(_fxMotion, target, target > _fxMotion ? k : 1f - Mathf.Exp(-3f * dt));
        }

        private static uint FxColor(Color c, float alpha)
        {
            return ImGuiStyleBuilder.U32(new Color(c.r, c.g, c.b, Mathf.Clamp01(alpha)));
        }

        /// <summary>A soft round glow: stacked circles, faint at the rim, stronger at the core.</summary>
        private static void SoftCircle(ImDrawListPtr draw, NVec2 center, float radius, Color color, float alpha, int layers)
        {
            if (alpha <= 0.002f || radius < 1f) return;
            float each = alpha / layers;
            for (int i = 0; i < layers; i++)
            {
                float r = radius * (1f - i / (float)layers);
                draw.AddCircleFilled(center, Mathf.Max(1f, r), FxColor(color, each), r > 60f ? 40 : 24);
            }
        }

        // -----------------------------------------------------------------
        // Liquid: big slow blobs that blend into each other, one follows the
        // cursor, and moving the cursor leaves rings like a finger in water.
        // -----------------------------------------------------------------
        private void DrawLiquid(ImDrawListPtr draw, NVec2 min, NVec2 size, float step, float strength, Color a, Color b)
        {
            float small = Mathf.Min(size.X, size.Y);
            for (int i = 0; i < FxBlobs; i++)
            {
                float t = _fxTime * (0.11f + i * 0.017f);
                NVec2 target = new NVec2(
                    size.X * (0.5f + 0.42f * Mathf.Sin(t * 1.3f + i * 2.1f) * Mathf.Cos(t * 0.7f + i)),
                    size.Y * (0.5f + 0.42f * Mathf.Cos(t * 1.1f + i * 1.7f) * Mathf.Sin(t * 0.5f + i * 0.4f)));
                float follow = 1.2f;
                if (_fxHasCursor)
                {
                    if (i == 0)
                    {
                        // The lead blob chases the cursor like a drop of ink.
                        target = _fxCursor;
                        follow = 4f;
                    }
                    else
                    {
                        // The rest lean toward it, more when it moves.
                        NVec2 d = _fxCursor - _blobPos[i];
                        float pull = Mathf.Exp(-d.LengthSquared() / (small * small * 0.35f)) * (0.25f + 0.5f * _fxMotion);
                        target = NVec2.Lerp(target, _fxCursor, pull);
                    }
                }
                _blobPos[i] = NVec2.Lerp(_blobPos[i], target, 1f - Mathf.Exp(-follow * step));

                float radius = small * (0.26f + 0.06f * (i % 3)) * (1f + 0.08f * Mathf.Sin(_fxTime * 0.9f + i * 1.3f));
                if (i == 0 && _fxHasCursor) radius *= 0.6f + 0.35f * _fxMotion;
                Color c = Color.Lerp(a, b, (i % 4) / 3f);
                SoftCircle(draw, min + _blobPos[i], radius, c, 0.34f * strength, 12);
            }

            // Ripples from a moving cursor.
            if (_fxHasCursor && NVec2.Distance(_fxCursor, _fxLastRipple) > 26f)
            {
                _fxLastRipple = _fxCursor;
                _rippleAt[_rippleNext] = _fxCursor;
                _rippleAge[_rippleNext] = 0f;
                _rippleNext = (_rippleNext + 1) % FxRipples;
            }
            for (int i = 0; i < FxRipples; i++)
            {
                if (_rippleAge[i] > 1.4f) continue;
                _rippleAge[i] += step;
                float life = _rippleAge[i] / 1.4f;
                float r = 6f + _rippleAge[i] * 95f;
                float alpha = (1f - life) * (1f - life) * 0.45f * strength;
                draw.AddCircle(min + _rippleAt[i], r, FxColor(Color.Lerp(b, Color.white, 0.4f), alpha), 40, 1.6f);
                draw.AddCircle(min + _rippleAt[i], r * 0.62f, FxColor(a, alpha * 0.5f), 32, 1f);
            }
        }

        // -----------------------------------------------------------------
        // Smoke: soft puffs rise and curl; the cursor blows them around and
        // trails its own smoke while it moves.
        // -----------------------------------------------------------------
        private void DrawSmoke(ImDrawListPtr draw, NVec2 min, NVec2 size, float step, float dt, float strength, Color accent)
        {
            Color tint = Color.Lerp(new Color(0.86f, 0.87f, 0.9f), accent, 0.4f);

            _smokeSpawn += step * 22f;
            if (_fxHasCursor) _smokeTrail += dt * 70f * _fxMotion;
            while (_smokeSpawn >= 1f)
            {
                _smokeSpawn -= 1f;
                SpawnSmoke(new NVec2(size.X * FxRand(), size.Y + 30f), new NVec2((FxRand() - 0.5f) * 14f, -20f - FxRand() * 22f), 18f + FxRand() * 16f);
            }
            while (_smokeTrail >= 1f)
            {
                _smokeTrail -= 1f;
                NVec2 push = _fxCursorVelocity * 0.12f;
                SpawnSmoke(_fxCursor + new NVec2((FxRand() - 0.5f) * 10f, (FxRand() - 0.5f) * 10f), push, 10f + FxRand() * 10f);
            }

            for (int i = 0; i < FxSmoke; i++)
            {
                if (_smokeAge[i] >= _smokeLife[i]) continue;
                _smokeAge[i] += step;
                NVec2 p = _smokePos[i];

                // Curl: a slow noise field turns the drift so the smoke swirls.
                float angle = Mathf.PerlinNoise(p.X * 0.0045f + 3.1f, p.Y * 0.0045f + _fxTime * 0.12f) * Mathf.PI * 4f;
                NVec2 curl = new NVec2(Mathf.Cos(angle), Mathf.Sin(angle)) * 20f;
                NVec2 vel = _smokeVel[i] + curl * step * 2.2f;

                if (_fxHasCursor)
                {
                    NVec2 d = p - _fxCursor;
                    float dist2 = d.LengthSquared();
                    float near = Mathf.Exp(-dist2 / (2f * 130f * 130f));
                    // Blown along with the cursor, and pushed out of its way.
                    vel += _fxCursorVelocity * (near * 1.6f * dt);
                    if (dist2 > 1f) vel += d / Mathf.Sqrt(dist2) * (near * 60f * dt) * (0.3f + _fxMotion);
                }
                vel *= 1f - Mathf.Clamp01(0.6f * dt);
                _smokeVel[i] = vel;
                _smokePos[i] = p + vel * step;

                float life = _smokeAge[i] / _smokeLife[i];
                float r = _smokeSize[i] * (1f + life * 2.6f);
                float alpha = Mathf.Sin(life * Mathf.PI) * 0.16f * strength;
                SoftCircle(draw, min + _smokePos[i], r, tint, alpha, 5);
            }
        }

        private void SpawnSmoke(NVec2 at, NVec2 velocity, float sizePx)
        {
            for (int i = 0; i < FxSmoke; i++)
            {
                if (_smokeAge[i] < _smokeLife[i]) continue;
                _smokePos[i] = at;
                _smokeVel[i] = velocity;
                _smokeAge[i] = 0f;
                _smokeLife[i] = 3.5f + FxRand() * 3f;
                _smokeSize[i] = sizePx;
                return;
            }
        }

        // -----------------------------------------------------------------
        // Flow lines: thin wavy strands across the window that part around
        // the cursor like water around a finger.
        // -----------------------------------------------------------------
        private void DrawFlowLines(ImDrawListPtr draw, NVec2 min, NVec2 size, float strength, Color a, Color b)
        {
            float spacing = size.Y / FxLines;
            float amp = spacing * 0.9f;
            float lens = Mathf.Min(size.X, size.Y) * 0.22f;
            float part = spacing * (1.6f + 2.4f * _fxMotion);
            for (int line = 0; line < FxLines; line++)
            {
                float y0 = spacing * (line + 0.5f);
                Color c = Color.Lerp(a, b, line / (float)(FxLines - 1));
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int k = 0; k < FxLinePoints; k++)
                    {
                        float x = size.X * k / (FxLinePoints - 1);
                        float y = y0
                            + amp * Mathf.Sin(x * 0.009f + _fxTime * 0.9f + line * 0.55f)
                            + amp * 0.45f * Mathf.Sin(x * 0.021f - _fxTime * 1.3f + line * 1.3f);
                        if (_fxHasCursor)
                        {
                            float dx = x - _fxCursor.X;
                            float dy = y - _fxCursor.Y;
                            float fall = Mathf.Exp(-(dx * dx + dy * dy) / (2f * lens * lens));
                            // Part around the cursor, and get dragged a little with it.
                            y += Mathf.Sign(dy == 0f ? 1f : dy) * part * fall;
                            y += _fxCursorVelocity.Y * 0.04f * fall;
                        }
                        draw.PathLineTo(new NVec2(min.X + x, min.Y + y));
                    }
                    if (pass == 0) draw.PathStroke(FxColor(c, 0.07f * strength), ImDrawFlags.None, 4.5f); // glow
                    else draw.PathStroke(FxColor(c, 0.42f * strength), ImDrawFlags.None, 1.3f);
                }
            }
        }

        // -----------------------------------------------------------------
        // Particles: drifting dots joined by faint lines; the cursor links to
        // the nearby ones and nudges them away.
        // -----------------------------------------------------------------
        private void DrawParticles(ImDrawListPtr draw, NVec2 min, NVec2 size, float step, float strength, Color a, Color b)
        {
            const float link = 115f;
            const float reach = 170f;
            for (int i = 0; i < FxDots; i++)
            {
                NVec2 p = _dotPos[i] + _dotVel[i] * step;
                if (_fxHasCursor)
                {
                    NVec2 d = p - _fxCursor;
                    float dist = d.Length();
                    if (dist < reach && dist > 0.5f)
                    {
                        float push = (1f - dist / reach) * (14f + 110f * _fxMotion) * step;
                        p += d / dist * push;
                    }
                }
                // Wrap around the edges.
                if (p.X < -10f) p.X += size.X + 20f; else if (p.X > size.X + 10f) p.X -= size.X + 20f;
                if (p.Y < -10f) p.Y += size.Y + 20f; else if (p.Y > size.Y + 10f) p.Y -= size.Y + 20f;
                _dotPos[i] = p;
            }

            for (int i = 0; i < FxDots; i++)
            {
                for (int j = i + 1; j < FxDots; j++)
                {
                    float dist = NVec2.Distance(_dotPos[i], _dotPos[j]);
                    if (dist >= link) continue;
                    float alpha = (1f - dist / link) * 0.32f * strength;
                    draw.AddLine(min + _dotPos[i], min + _dotPos[j], FxColor(Color.Lerp(a, b, (i % 5) / 4f), alpha), 1f);
                }
            }
            if (_fxHasCursor)
            {
                for (int i = 0; i < FxDots; i++)
                {
                    float dist = NVec2.Distance(_dotPos[i], _fxCursor);
                    if (dist >= reach) continue;
                    float alpha = (1f - dist / reach) * (0.45f + 0.4f * _fxMotion) * strength;
                    draw.AddLine(min + _fxCursor, min + _dotPos[i], FxColor(Color.Lerp(b, Color.white, 0.3f), alpha), 1.2f);
                }
                SoftCircle(draw, min + _fxCursor, 26f + 20f * _fxMotion, b, 0.35f * strength, 6);
            }
            for (int i = 0; i < FxDots; i++)
            {
                Color c = Color.Lerp(a, Color.white, 0.35f);
                draw.AddCircleFilled(min + _dotPos[i], _dotSize[i], FxColor(c, 0.85f * strength), 10);
            }
        }
    }
}
