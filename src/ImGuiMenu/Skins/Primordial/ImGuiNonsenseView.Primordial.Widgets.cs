using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>Primordial panel (header strip + accent line), rounded check box, thin slider.</summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private void PrimordialPanel(ImDrawListPtr draw, NVec2 p, NVec2 bmin, NVec2 pmax, float width, string title, float boldH)
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            float headerH = Mathf.Round(30f * s);
            draw.AddRectFilled(p, pmax, U(k.PanelBg), k.PanelRound);
            draw.AddRectFilled(p, new NVec2(pmax.X, p.Y + headerH), U(k.PanelHead), k.PanelRound, ImDrawFlags.RoundCornersTop);
            draw.AddLine(new NVec2(p.X, p.Y + headerH), new NVec2(pmax.X, p.Y + headerH), U(SkAccent, 0.55f), 1f);
            draw.AddRect(p, pmax, U(k.PanelHead), k.PanelRound);
            ImGui.PushFont(_host.FontBold);
            draw.AddText(new NVec2(p.X + 12f * s, p.Y + (headerH - boldH) * 0.5f), U(k.Text), title);
            ImGui.PopFont();
        }

        private void PrimordialCheck(ImDrawListPtr draw, NVec2 pos, float w, float h, float t, float e, bool hovered)
        {
            BoxCheck(draw, pos, h, t, e, hovered, false);
        }

        /// <summary>Rounded box that fills with the accent; the check mark pops in. <paramref name="light"/>: white mark + glow (Astral).</summary>
        private void BoxCheck(ImDrawListPtr draw, NVec2 pos, float h, float t, float e, bool hovered, bool light)
        {
            ImGuiSkin k = Sk;
            Color accent = SkAccent;
            float box = Mathf.Round(h * 0.66f);
            var bmin = new NVec2(pos.X, pos.Y + (h - box) * 0.5f);
            var bmax = new NVec2(bmin.X + box, bmin.Y + box);
            Color off = light ? (hovered ? k.ButtonHover : k.Button) : (hovered ? k.FrameHover : k.FrameBg);
            float r = Mathf.Min(3.5f, k.FrameRound + 0.5f);
            if (light && t > 0.05f)
                draw.AddRectFilled(new NVec2(bmin.X - 2f, bmin.Y - 2f), new NVec2(bmax.X + 2f, bmax.Y + 2f), U(accent, 0.22f * e), r + 2f);
            draw.AddRectFilled(bmin, bmax, U(Color.Lerp(off, accent, e)), r);
            draw.AddRect(bmin, bmax, U(hovered ? Color.Lerp(k.ButtonHover, accent, 0.5f) : k.Border, 1f - e * 0.6f), r);
            if (t > 0.05f)
            {
                // Ease-out-back pop.
                float q = t - 1f;
                float pop = 1f + 2.70158f * q * q * q + 1.70158f * q * q;
                CheckMark(draw, bmin, box, light ? U(Color.white, t) : U(k.FrameBg, t), 2f, pop);
            }
        }

        /// <summary>Dark track, accent fill, small light knob.</summary>
        private void PrimordialSlider(ImDrawListPtr draw, NVec2 pos, float w, float h, float cy, float fillX, float frac, bool active, bool hovered)
        {
            ImGuiSkin k = Sk;
            float track = Mathf.Max(5f, h * 0.32f);
            var tmin = new NVec2(pos.X, cy - track * 0.5f);
            var tmax = new NVec2(pos.X + w, cy + track * 0.5f);
            draw.AddRectFilled(tmin, tmax, U(k.FrameBg), track * 0.5f);
            draw.AddRect(tmin, tmax, U(k.Border), track * 0.5f);
            if (fillX > pos.X + 1f)
            {
                Color fill = Color.Lerp(k.Border, SkAccent, active || hovered ? 0.85f : 0.7f);
                draw.AddRectFilled(tmin, new NVec2(fillX, tmax.Y), U(fill), track * 0.5f);
            }
            float kw = Mathf.Max(6f, track * 1.2f), kh = h * 0.62f;
            float kx = Mathf.Clamp(fillX, pos.X + kw * 0.5f, pos.X + w - kw * 0.5f);
            draw.AddRectFilled(new NVec2(kx - kw * 0.5f, cy - kh * 0.5f), new NVec2(kx + kw * 0.5f, cy + kh * 0.5f),
                U(active ? Rgb(235, 235, 235) : Rgb(200, 200, 200)), 2f);
        }
    }
}
