using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Skeet group box, check box and slider:
    ///   ┌ Main ───────────────────────┐   inset box, title cut into the border
    ///   │ ■ Enabled                   │   9px grey gradient square → accent gradient
    ///   │   Slider                    │   label in line with the check labels
    ///   │   ▬▬▬▬▬▬▬▬▬▬▬50%────────── │   grey bar, accent fill, value at the fill's end
    ///   │                            ◢│   corner grip
    ///   └─────────────────────────────┘
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private void SkeetPanel(ImDrawListPtr draw, NVec2 p, NVec2 bmin, NVec2 pmax, float width, string title, float boldH)
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            draw.AddRectFilled(bmin, pmax, U(k.PanelBg));
            draw.AddRect(bmin, pmax, U(Color.black, 0.85f));
            draw.AddRect(new NVec2(bmin.X + 1f, bmin.Y + 1f), new NVec2(pmax.X - 1f, pmax.Y - 1f), U(Color.white, 0.1f));

            // Corner grip (decoration, like skeet's resize triangle).
            float g = Mathf.Round(6f * s);
            var gmax = new NVec2(pmax.X - 2f, pmax.Y - 2f);
            draw.AddTriangleFilled(new NVec2(gmax.X - g, gmax.Y), new NVec2(gmax.X, gmax.Y - g), gmax, U(Rgb(51, 51, 51)));

            if (string.IsNullOrEmpty(title)) return;
            ImGui.PushFont(_host.FontBold);
            float tw = ImGui.CalcTextSize(title).X;
            // Cut the top border where the title sits, then the title with a soft shadow.
            draw.AddRectFilled(new NVec2(bmin.X + 8f * s, bmin.Y - 1f), new NVec2(bmin.X + 16f * s + tw, bmin.Y + 2f), U(k.PanelBg));
            var tp = new NVec2(Mathf.Round(bmin.X + 12f * s), Mathf.Round(bmin.Y - boldH * 0.5f));
            draw.AddText(new NVec2(tp.X + 1f, tp.Y + 1f), U(Color.black, 0.43f), title);
            draw.AddText(tp, U(k.Text), title);
            ImGui.PopFont();
        }

        /// <summary>Grey gradient square (lighter on hover) that fills with an accent gradient.</summary>
        private void SkeetCheck(ImDrawListPtr draw, NVec2 pos, float w, float h, float t, float e, bool hovered)
        {
            float box = Mathf.Round(Mathf.Max(8f, 9f * PScale));
            var a = new NVec2(Mathf.Round(pos.X), Mathf.Round(pos.Y + (h - box) * 0.5f));
            var b = new NVec2(a.X + box, a.Y + box);
            SkeetGradient(draw, a, b, hovered);
            if (e > 0.01f)
            {
                Color accent = SkAccent;
                draw.AddRectFilledMultiColor(a, b, U(accent, e), U(accent, e), U(accent, 0.6f * e), U(accent, 0.6f * e));
            }
            draw.AddRect(a, b, U(Color.black));
        }

        /// <summary>Grey gradient bar, accent gradient up to the value.</summary>
        private void SkeetSlider(ImDrawListPtr draw, NVec2 pos, float w, float h, float cy, float fillX, float frac, bool active, bool hovered)
        {
            var a = new NVec2(Mathf.Round(pos.X), Mathf.Round(pos.Y));
            var b = new NVec2(Mathf.Round(pos.X + w), Mathf.Round(pos.Y + h));
            SkeetGradient(draw, a, b, hovered || active);
            float fx = Mathf.Round(fillX);
            if (fx > a.X)
            {
                Color accent = SkAccent;
                draw.AddRectFilledMultiColor(a, new NVec2(fx, b.Y), U(accent), U(accent), U(accent, 0.6f), U(accent, 0.6f));
            }
            draw.AddRect(a, b, U(Color.black));
        }

        /// <summary>The value under the end of the slider's fill, outlined so it reads on any color.</summary>
        private void SkeetSliderValue(string text, float frac)
        {
            NVec2 a = ImGui.GetItemRectMin(), b = ImGui.GetItemRectMax();
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            ImGui.PushFont(_host.FontBold);
            NVec2 ts = ImGui.CalcTextSize(text);
            float x = Mathf.Round(Mathf.Clamp(a.X + (b.X - a.X) * frac - ts.X * 0.5f, a.X, b.X - ts.X));
            float y = Mathf.Round(b.Y - ts.Y * 0.45f);
            uint outline = U(Color.black, 0.6f);
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                    if (i != 0 || j != 0) draw.AddText(new NVec2(x + i, y + j), outline, text);
            draw.AddText(new NVec2(x, y), U(Sk.Text), text);
            ImGui.PopFont();
            // Room for the part of the value that hangs below the bar.
            ImGui.Dummy(new NVec2(1f, Mathf.Max(1f, ts.Y * 0.4f)));
        }

        /// <summary>Indent that lines sliders, dropdowns and buttons up with the labels after check boxes.</summary>
        private float SkeetIndent()
        {
            return SkinCheckWidth() + 10f * PScale;
        }

        private static void SkeetGradient(ImDrawListPtr draw, NVec2 a, NVec2 b, bool lit)
        {
            Color top = lit ? Rgb(91, 91, 91) : Rgb(76, 76, 76);
            Color bottom = lit ? Rgb(66, 66, 66) : Rgb(51, 51, 51);
            draw.AddRectFilledMultiColor(a, b, U(top), U(top), U(bottom), U(bottom));
        }
    }
}
