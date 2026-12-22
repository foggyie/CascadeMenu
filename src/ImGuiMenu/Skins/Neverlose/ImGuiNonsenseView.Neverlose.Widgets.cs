using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>Neverlose panel (spaced label above a rounded card), pill switch, thin track slider.</summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private void NeverlosePanel(ImDrawListPtr draw, NVec2 p, NVec2 bmin, NVec2 pmax, float width, string title, float boldH)
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            ImGui.PushFont(_host.FontBold);
            SpacedText(draw, new NVec2(p.X + 6f * s, p.Y + 1f), title.ToUpperInvariant(), 0.6f * s, U(k.TextDim));
            ImGui.PopFont();
            draw.AddRectFilled(bmin, pmax, U(k.PanelBg), k.PanelRound);
            draw.AddRect(bmin, pmax, U(k.Divider), k.PanelRound);
        }

        private void NeverloseCheck(ImDrawListPtr draw, NVec2 pos, float w, float h, float t, float e, bool hovered)
        {
            ImGuiSkin k = Sk;
            Color accent = SkAccent;
            float ph = Mathf.Round(h * 0.62f);
            var a = new NVec2(pos.X, pos.Y + (h - ph) * 0.5f);
            var b = new NVec2(a.X + w, a.Y + ph);
            Color off = hovered ? Color.Lerp(k.Button, Color.white, 0.06f) : k.Button;
            draw.AddRectFilled(a, b, U(Color.Lerp(off, accent, e)), ph * 0.5f);
            draw.AddRect(a, b, U(Color.Lerp(k.Border, accent, e)), ph * 0.5f);
            float r = ph * 0.5f - 2.5f;
            float kx = Mathf.Lerp(a.X + ph * 0.5f, b.X - ph * 0.5f, e);
            draw.AddCircleFilled(new NVec2(kx, a.Y + ph * 0.5f), r, U(Color.Lerp(Rgb(120, 126, 138), Color.white, e)));
        }

        /// <summary>Thin track, accent fill, white round knob.</summary>
        private void NeverloseSlider(ImDrawListPtr draw, NVec2 pos, float w, float h, float cy, float fillX, float frac, bool active, bool hovered)
        {
            float track = Mathf.Max(3f, h * 0.2f);
            var tmin = new NVec2(pos.X, cy - track * 0.5f);
            var tmax = new NVec2(pos.X + w, cy + track * 0.5f);
            draw.AddRectFilled(tmin, tmax, U(Sk.Button), track * 0.5f);
            if (fillX > pos.X + 1f) draw.AddRectFilled(tmin, new NVec2(fillX, tmax.Y), U(SkAccent), track * 0.5f);
            float kr = Mathf.Max(5f, h * (active ? 0.36f : 0.32f));
            float kx = Mathf.Clamp(fillX, pos.X + kr, pos.X + w - kr);
            draw.AddCircleFilled(new NVec2(kx, cy), kr, U(Color.white));
        }
    }
}
