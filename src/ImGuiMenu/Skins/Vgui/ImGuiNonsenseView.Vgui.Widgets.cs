using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>VGUI group box (title cut into the border), sunken tick box, ticked groove slider.</summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private void VguiPanel(ImDrawListPtr draw, NVec2 p, NVec2 bmin, NVec2 pmax, float width, string title, float boldH)
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            // Light outline with the title cut into the top edge, letter-spaced.
            draw.AddRect(new NVec2(bmin.X + 1f, bmin.Y + 1f), new NVec2(pmax.X + 1f, pmax.Y + 1f), U(k.Edge, 0.8f));
            draw.AddRect(bmin, pmax, U(k.Border, 0.75f));
            string label = title.ToUpperInvariant();
            float sp = 1.6f * s;
            float tw = SpacedText(draw, NVec2.Zero, label, sp, 0, false);
            float tx = p.X + 10f * s;
            draw.AddRectFilled(new NVec2(tx - 4f * s, p.Y), new NVec2(tx + tw + 4f * s, p.Y + ImGui.GetFontSize()), U(k.Side));
            SpacedText(draw, new NVec2(tx, p.Y), label, sp, U(k.TextDim));
        }

        private void VguiCheck(ImDrawListPtr draw, NVec2 pos, float w, float h, float t, float e, bool hovered)
        {
            ImGuiSkin k = Sk;
            float box = Mathf.Round(h * 0.5f);
            var a = new NVec2(Mathf.Round(pos.X + (w - box) * 0.5f), Mathf.Round(pos.Y + (h - box) * 0.5f));
            var b = new NVec2(a.X + box, a.Y + box);
            draw.AddRectFilled(a, b, U(hovered ? k.FrameHover : k.FrameBg));
            // Sunken bevel: dark top-left, light bottom-right.
            Bevel(draw, a, b, k.Edge, new Color(k.Border.r, k.Border.g, k.Border.b, k.Border.a * 0.7f));
            if (e > 0.05f) CheckMark(draw, a, box, U(k.Text, e), Mathf.Max(1.4f, box * 0.13f), e);
        }

        /// <summary>Dark groove, tick marks below, a raised rectangular knob.</summary>
        private void VguiSlider(ImDrawListPtr draw, NVec2 pos, float w, float h, float cy, float fillX, float frac, bool active, bool hovered)
        {
            ImGuiSkin k = Sk;
            float gy = pos.Y + h * 0.38f;
            draw.AddLine(new NVec2(pos.X, gy), new NVec2(pos.X + w, gy), U(k.Edge), 2f);
            draw.AddLine(new NVec2(pos.X, gy + 1.5f), new NVec2(pos.X + w, gy + 1.5f), U(k.Border, 0.5f), 1f);
            for (int i = 0; i <= 10; i++)
            {
                float tx = Mathf.Round(pos.X + w * i / 10f);
                draw.AddLine(new NVec2(tx, gy + 5f * PScale), new NVec2(tx, gy + 9f * PScale), U(k.TextDim, 0.8f));
            }
            float kw = 7f * PScale, kh = h * 0.62f;
            float kx = Mathf.Clamp(fillX, pos.X + kw * 0.5f, pos.X + w - kw * 0.5f);
            var a = new NVec2(Mathf.Round(kx - kw * 0.5f), Mathf.Round(gy - kh * 0.5f));
            var b = new NVec2(a.X + kw, a.Y + kh);
            draw.AddRectFilled(a, b, U(active ? k.ButtonHover : k.Button));
            Bevel(draw, a, b, k.Border, k.Edge);
        }
    }
}
