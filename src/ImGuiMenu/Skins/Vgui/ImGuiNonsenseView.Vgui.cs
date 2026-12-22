using System.Collections.Generic;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// VGUI (GoldSrc) skin: window frame, panel box, check and slider. Pages come from DrawPContent.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        // =================================================================
        // VGUI (GoldSrc)
        //   ┌───────────────────────────────────────────────────────┐
        //   │ nonsense                                   ⌂  ✈  ◉  ★  │  title + icon tabs
        //   │ All  Jumping  Gravity            [search] ⚙ Leave  ×   │  sub-tabs + controls
        //   │ ┌───────────────────────────────────────────────────┐ │
        //   │ │ ┌ J U M P I N G ───────┐  ┌ G R A V I T Y ───────┐ │ │  group boxes
        //   │ │ │ ☑ Double jump  desc  │  │ ☐ Weightless         │ │ │
        //   │ │ └──────────────────────┘  └──────────────────────┘ │ │
        //   │ └───────────────────────────────────────────────────┘ │  sunken inset
        //   └───────────────────────────────────────────────────────┘
        // =================================================================
        private void DrawVguiFrame()
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec2 wp = ImGui.GetWindowPos(), ws = ImGui.GetWindowSize();
            var wmax = new NVec2(wp.X + ws.X, wp.Y + ws.Y);
            float frame = ImGui.GetFrameHeight();
            Color accent = SkAccent;
            float dt = Mathf.Max(ImGui.GetIO().DeltaTime, 0.0001f);

            // Raised window: light top-left edge, dark bottom-right edge.
            draw.AddRectFilled(wp, wmax, U(k.Bg));
            Bevel(draw, wp, new NVec2(wmax.X - 1f, wmax.Y - 1f), k.Border, k.Edge);
            draw.AddRect(new NVec2(wp.X - 1f, wp.Y - 1f), new NVec2(wmax.X + 1f, wmax.Y + 1f), U(Color.black, 0.45f));

            // Title + icon tabs.
            float titleH = Mathf.Round(46f * s);
            ImGui.PushFont(_host.FontTitle);
            string title = TitleText().ToLowerInvariant();
            float th = ImGui.GetFontSize();
            draw.AddText(new NVec2(wp.X + 14f * s, wp.Y + (titleH - th) * 0.5f), U(k.Text), title);
            float titleRight = wp.X + 14f * s + ImGui.CalcTextSize(title).X;
            ImGui.PopFont();

            List<NonsensePage> tabs = MainTabs();
            float iconSize = Mathf.Round(18f * s);
            float slot = Mathf.Round(40f * s);
            float room = wmax.X - 12f * s - (titleRight + 20f * s);
            if (tabs.Count > 0 && slot * tabs.Count > room) slot = Mathf.Max(iconSize + 4f, room / tabs.Count);
            float x0 = wmax.X - 12f * s - slot * tabs.Count;
            for (int i = 0; i < tabs.Count; i++)
            {
                NonsensePage page = tabs[i];
                string key = "v|" + KeyOf(page);
                bool selected = Same(page, _tabPage);
                var min = new NVec2(x0 + i * slot, wp.Y + 6f * s);
                ImGui.SetCursorScreenPos(min);
                if (ImGui.InvisibleButton("##vtab" + i, new NVec2(slot, titleH - 12f * s))) PickMainTab(page);
                bool hovered = ImGui.IsItemHovered();
                Tip(Clean(page.Title), page.Subtitle);
                float fill = Anim(_pTabFill, key, selected, 10f, dt);
                float hover = Anim(_pTabHover, key, hovered, 12f, dt);
                Color c = Color.Lerp(Color.Lerp(k.TextDim, k.Text, hover), accent, fill);
                Icon(draw, page.Icon, new NVec2(Mathf.Round(min.X + (slot - iconSize) * 0.5f), Mathf.Round(wp.Y + (titleH - iconSize) * 0.5f)), iconSize, U(c));
            }
            SkinDragArea("##vdrag", wp, new NVec2(Mathf.Max(10f, x0 - wp.X - 6f), titleH));

            // Sub-tabs (text) on the left, controls on the right.
            float rowH = Mathf.Round(frame + 6f * s);
            float rowY = wp.Y + titleH;
            float cy = rowY + (rowH - frame) * 0.5f;
            float searchX = DrawSkinControls(wmax.X - 14f * s, cy, Mathf.Clamp(ws.X * 0.2f, 110f, 220f));
            VguiSubTabs(draw, wp.X + 14f * s, cy, searchX - 14f * s, dt);

            // Sunken inset with the pages.
            var imin = new NVec2(wp.X + 12f * s, rowY + rowH + 6f * s);
            var imax = new NVec2(wmax.X - 12f * s, wmax.Y - 12f * s);
            draw.AddRectFilled(imin, imax, U(k.Side));
            Bevel(draw, imin, imax, k.Edge, k.Border);
            DrawPContent(new NVec2(imin.X + 14f * s, imin.Y + 14f * s), new NVec2(imax.X - imin.X - 28f * s, imax.Y - imin.Y - 22f * s));
        }

        private void VguiSubTabs(ImDrawListPtr draw, float x, float cy, float maxRight, float dt)
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            float frame = ImGui.GetFrameHeight();
            SubTabSet set = SubTabsOf(_current);
            if (!string.IsNullOrEmpty(_search) || set.Ids.Count <= 1)
            {
                string text = !string.IsNullOrEmpty(_search) ? "search results" : _current != null ? Clean(_current.Title) : string.Empty;
                draw.AddText(new NVec2(x, cy + (frame - ImGui.GetFontSize()) * 0.5f), U(k.TextOn), text);
                return;
            }
            float gap = 18f * s;
            float total = 0f;
            for (int i = 0; i < set.Ids.Count; i++) total += ImGui.CalcTextSize(set.Names[i]).X + gap;
            if (x + total > maxRight)
            {
                SubTabCombo(set, x, cy, Mathf.Min(220f * s, maxRight - x));
                return;
            }
            for (int i = 0; i < set.Ids.Count; i++)
            {
                float w = ImGui.CalcTextSize(set.Names[i]).X;
                bool selected = set.Ids[i] == set.Chosen;
                ImGui.SetCursorScreenPos(new NVec2(x - 4f, cy));
                if (ImGui.InvisibleButton("##vsub" + i, new NVec2(w + 8f, frame))) PickSubTab(set, i);
                bool hovered = ImGui.IsItemHovered();
                Tip(set.Names[i], set.Descs[i]);
                string key = "vs|" + set.Key + "|" + set.Ids[i];
                float fill = Anim(_pSubAnim, key, selected, 10f, dt);
                Color c = Color.Lerp(hovered ? k.Text : k.TextDim, k.TextOn, fill);
                float ty = cy + (frame - ImGui.GetFontSize()) * 0.5f;
                draw.AddText(new NVec2(x, ty), U(c), set.Names[i]);
                if (fill > 0.01f)
                    draw.AddLine(new NVec2(x, ty + ImGui.GetFontSize() + 2f * s), new NVec2(x + w * fill, ty + ImGui.GetFontSize() + 2f * s), U(k.TextOn, fill));
                x += w + gap;
            }
        }

        /// <summary>A 1px bevel: <paramref name="topLeft"/> on the top/left edges, <paramref name="bottomRight"/> on the others.</summary>
        private static void Bevel(ImDrawListPtr draw, NVec2 min, NVec2 max, Color topLeft, Color bottomRight)
        {
            draw.AddLine(min, new NVec2(max.X, min.Y), U(topLeft));
            draw.AddLine(min, new NVec2(min.X, max.Y), U(topLeft));
            draw.AddLine(new NVec2(min.X, max.Y), max, U(bottomRight));
            draw.AddLine(new NVec2(max.X, min.Y), max, U(bottomRight));
        }
    }
}
