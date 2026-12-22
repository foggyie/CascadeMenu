using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>Panorama panel (no box, big section title), white check box, see-through rail slider.</summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private void PanoramaPanel(ImDrawListPtr draw, NVec2 p, NVec2 bmin, NVec2 pmax, float width, string title, float boldH)
        {
            ImGui.PushFont(_host.FontBold);
            draw.AddText(_host.FontBold, Mathf.Round(boldH * 1.3f), new NVec2(p.X + 2f, p.Y), U(Sk.TextOn), title);
            ImGui.PopFont();
        }

        private void PanoramaCheck(ImDrawListPtr draw, NVec2 pos, float w, float h, float t, float e, bool hovered)
        {
            float box = Mathf.Round(h * 0.78f);
            var a = new NVec2(pos.X + (w - box) * 0.5f, pos.Y + (h - box) * 0.5f);
            var b = new NVec2(a.X + box, a.Y + box);
            float hv = hovered ? 1f : 0f;
            if (e < 1f)
            {
                draw.AddRectFilled(a, b, U(new Color(0.12f, 0.13f, 0.15f, (0.32f + 0.16f * hv) * (1f - e))), 2.5f);
                draw.AddRect(a, b, U(new Color(0.88f, 0.9f, 0.92f, (0.42f + 0.28f * hv) * (1f - e))), 2.5f, ImDrawFlags.None, 1.2f);
            }
            if (e > 0f)
            {
                draw.AddRectFilled(a, b, U(new Color(0.98f, 0.98f, 0.99f, e)), 2.5f);
                CheckMark(draw, a, box, U(new Color(0.30f, 0.28f, 0.26f, e)), Mathf.Max(1.6f, box * 0.1f), 1f);
            }
        }

        /// <summary>Light see-through rail, lighter fill, flat rectangular grab.</summary>
        private void PanoramaSlider(ImDrawListPtr draw, NVec2 pos, float w, float h, float cy, float fillX, float frac, bool active, bool hovered)
        {
            float hv = active || hovered ? 1f : 0f;
            float half = Mathf.Max(3f, 4f * PScale);
            var tmin = new NVec2(pos.X, cy - half);
            var tmax = new NVec2(pos.X + w, cy + half);
            draw.AddRectFilled(tmin, tmax, U(new Color(0.79f, 0.81f, 0.84f, 0.30f + 0.12f * hv)), 1f);
            if (fillX > pos.X + 1f)
                draw.AddRectFilled(tmin, new NVec2(fillX, tmax.Y), U(new Color(0.9f, 0.9f, 0.91f, 0.40f + 0.06f * hv)), 1f);
            float gw = (16f + (active ? 2f : 0f)) * PScale, gh = (10f + (active ? 2f : 0f)) * PScale;
            float kx = Mathf.Clamp(fillX, pos.X + gw * 0.5f, pos.X + w - gw * 0.5f);
            draw.AddRectFilled(new NVec2(kx - gw * 0.5f, cy - gh * 0.5f), new NVec2(kx + gw * 0.5f, cy + gh * 0.5f),
                U(new Color(0.85f + 0.1f * hv, 0.86f + 0.1f * hv, 0.88f + 0.09f * hv, 0.95f)), 2f);
        }
    }
}
