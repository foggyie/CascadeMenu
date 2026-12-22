using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>Astral panel (centered title strip), light check box with a glow, gradient slider.</summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private void AstralPanel(ImDrawListPtr draw, NVec2 p, NVec2 bmin, NVec2 pmax, float width, string title, float boldH)
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            float headerH = Mathf.Round(30f * s);
            draw.AddRectFilled(bmin, pmax, U(k.PanelBg), k.PanelRound);
            draw.AddRectFilled(bmin, new NVec2(pmax.X, p.Y + headerH), U(k.PanelHead), k.PanelRound, ImDrawFlags.RoundCornersTop);
            ImGui.PushFont(_host.FontBold);
            float tw = ImGui.CalcTextSize(title).X;
            draw.AddText(new NVec2(p.X + (width - tw) * 0.5f, p.Y + (headerH - boldH) * 0.5f), U(k.Text), title);
            ImGui.PopFont();
        }

        private void AstralCheck(ImDrawListPtr draw, NVec2 pos, float w, float h, float t, float e, bool hovered)
        {
            BoxCheck(draw, pos, h, t, e, hovered, true);
        }

        /// <summary>Rounded dark track, accent → accent2 gradient fill, white knob with a glow.</summary>
        private void AstralSlider(ImDrawListPtr draw, NVec2 pos, float w, float h, float cy, float fillX, float frac, bool active, bool hovered)
        {
            ImGuiSkin k = Sk;
            Color accent = SkAccent;
            float hv = active || hovered ? 1f : 0f;
            float track = Mathf.Max(4f, h * 0.3f);
            var tmin = new NVec2(pos.X, cy - track * 0.5f);
            var tmax = new NVec2(pos.X + w, cy + track * 0.5f);
            draw.AddRectFilled(tmin, tmax, U(k.FrameBg), track * 0.5f);
            if (fillX > pos.X + 1f)
            {
                Color end = Color.Lerp(accent, k.Accent2, frac);
                draw.AddRectFilledMultiColor(tmin, new NVec2(fillX, tmax.Y), U(accent), U(end), U(end), U(accent));
            }
            float kr = track * (active ? 1.25f : 1.05f);
            float kx = Mathf.Clamp(fillX, pos.X + kr, pos.X + w - kr);
            draw.AddCircleFilled(new NVec2(kx, cy), kr + 2f, U(Color.Lerp(accent, k.Accent2, frac), 0.35f + 0.3f * hv));
            draw.AddCircleFilled(new NVec2(kx, cy), kr, U(Color.white));
        }
    }
}
