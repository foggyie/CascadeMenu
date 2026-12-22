using System.Collections.Generic;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Neverlose skin: window frame, panel box, check and slider. Pages come from DrawPContent.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        // =================================================================
        // Neverlose
        //   ┌──────────┬─────────────────────────────────────────────┐
        //   │ NONSENSE  │ (All)(Jumping)(Gravity)       [search] ⚙ L × │
        //   │ ROOM ·7  │─────────────────────────────────────────────│
        //   │ MENU     │ MAIN                  OTHER                 │
        //   │ ⌂ Home   │ ┌───────────────────┐ ┌───────────────────┐ │
        //   │ ✈ Move   │ │ Enabled      (●)  │ │ 1            (●)  │ │
        //   │          │ │ FOV  ━━●── [ 90 ] │ │                   │ │
        //   │ [you   ›]│ └───────────────────┘ └───────────────────┘ │
        //   └──────────┴─────────────────────────────────────────────┘
        // =================================================================
        private void DrawNeverloseFrame()
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec2 wp = ImGui.GetWindowPos(), ws = ImGui.GetWindowSize();
            var wmax = new NVec2(wp.X + ws.X, wp.Y + ws.Y);
            float frame = ImGui.GetFrameHeight();
            float r = k.Round;
            float sideW = Mathf.Round(Mathf.Min(196f * s, ws.X * 0.27f));
            Color accent = SkAccent;
            float dt = Mathf.Max(ImGui.GetIO().DeltaTime, 0.0001f);

            // Sidebar is the outer frame; the content sits in a darker rounded panel.
            draw.AddRectFilled(wp, wmax, U(k.Side), r);
            var cmin = new NVec2(wp.X + sideW, wp.Y);
            draw.AddRectFilled(cmin, wmax, U(k.Bg), r);

            // Brand + status.
            ImGui.PushFont(_host.FontTitle);
            string brand = TitleText().ToUpperInvariant();
            float th = ImGui.GetFontSize();
            float bx = wp.X + 20f * s, by = wp.Y + 18f * s;
            draw.PushClipRect(wp, new NVec2(wp.X + sideW - 8f * s, wmax.Y), true);
            SpacedText(draw, new NVec2(bx, by), brand, 1.2f * s, U(k.TextOn));
            ImGui.PopFont();
            ImGui.PushFont(_host.FontBold);
            float sub = ImGui.GetFontSize();
            SpacedText(draw, new NVec2(bx, by + th + 2f * s), Fit(ShortStatus().ToUpperInvariant(), sideW - 60f * s), 1.4f * s, U(k.TextDim));
            ImGui.PopFont();
            draw.PopClipRect();
            float brandBottom = by + th + sub + 14f * s;
            draw.AddLine(new NVec2(wp.X + 14f * s, brandBottom), new NVec2(wp.X + sideW - 14f * s, brandBottom), U(k.Divider, 0.8f));
            SkinDragArea("##ndrag", wp, new NVec2(sideW, brandBottom - wp.Y));

            // You at the bottom.
            ImGui.PushFont(_host.FontBold);
            float nameH = ImGui.GetFontSize();
            ImGui.PopFont();
            float cardH = MeCardH(nameH);
            float cardBottom = wmax.Y - 12f * s;
            DrawPMeCard(draw, new NVec2(wp.X + 10f * s, cardBottom - cardH), new NVec2(wp.X + sideW - 10f * s, cardBottom), nameH, dt);

            // Pages list.
            List<NonsensePage> tabs = MainTabs();
            float listTop = brandBottom + 12f * s;
            float listBottom = cardBottom - cardH - 10f * s;
            float itemH = Mathf.Round(frame + 8f * s);
            float labelH = ImGui.GetFontSize() + 8f * s;
            float content = labelH + tabs.Count * itemH;
            var clipMin = new NVec2(wp.X, listTop);
            var clipMax = new NVec2(wp.X + sideW, listBottom);
            float scroll = SideScroll("nl|pages", content, clipMin, clipMax, itemH);
            float maxScroll = Mathf.Max(0f, content - (listBottom - listTop));
            draw.PushClipRect(clipMin, clipMax, true);
            float y = listTop - scroll;
            ImGui.PushFont(_host.FontBold);
            SpacedText(draw, new NVec2(wp.X + 20f * s, y), "MENU", 1.2f * s, U(k.TextDim, 0.8f));
            ImGui.PopFont();
            y += labelH;
            float iconSize = Mathf.Round(16f * s);
            for (int i = 0; i < tabs.Count; i++, y += itemH)
            {
                if (y + itemH < listTop || y > listBottom) continue;
                NonsensePage page = tabs[i];
                string key = "n|" + KeyOf(page);
                bool selected = Same(page, _tabPage);
                var min = new NVec2(wp.X + 10f * s, y);
                var max = new NVec2(wp.X + sideW - 10f * s, y + itemH - 2f * s);
                ImGui.SetCursorScreenPos(min);
                bool clicked = ImGui.InvisibleButton("##ntab" + i, new NVec2(max.X - min.X, max.Y - min.Y));
                bool inside = ImGui.IsMouseHoveringRect(clipMin, clipMax);
                if (clicked && inside) PickMainTab(page);
                bool hovered = ImGui.IsItemHovered() && inside;
                Tip(Clean(page.Title), page.Subtitle);
                float fill = Anim(_pTabFill, key, selected, 9f, dt);
                float hover = Anim(_pTabHover, key, hovered && !selected, 10f, dt);
                if (fill + hover > 0.01f)
                    draw.AddRectFilled(min, max, U(k.ButtonHover, Mathf.Max(fill, hover * 0.5f)), k.FrameRound + 1f);
                float iy = min.Y + (max.Y - min.Y - iconSize) * 0.5f;
                Icon(draw, page.Icon, new NVec2(min.X + 10f * s, iy), iconSize, U(Color.Lerp(k.TextDim, accent, fill)));
                Color tc = Color.Lerp(Color.Lerp(k.TextDim, k.Text, hover), k.TextOn, fill);
                draw.AddText(new NVec2(min.X + 18f * s + iconSize, min.Y + (max.Y - min.Y - ImGui.GetFontSize()) * 0.5f), U(tc),
                    Fit(Clean(page.Title), max.X - min.X - iconSize - 26f * s));
            }
            draw.PopClipRect();
            SideFades(draw, clipMin, clipMax, scroll, maxScroll, k.Side);

            // Top bar of the content: sub-tab pills, then the controls.
            float topH = Mathf.Round(frame + 26f * s);
            float cy = wp.Y + (topH - frame) * 0.5f;
            float searchX = DrawSkinControls(wmax.X - 14f * s, cy, Mathf.Clamp(ws.X * 0.2f, 110f, 220f));
            float pillsX = cmin.X + 16f * s;
            float pillsEnd = NeverlosePills(draw, pillsX, cy, searchX - 14f * s);
            SkinDragArea("##ndrag2", new NVec2(pillsEnd + 4f, wp.Y), new NVec2(Mathf.Max(0f, searchX - pillsEnd - 12f), topH));
            draw.AddLine(new NVec2(cmin.X + 14f * s, wp.Y + topH), new NVec2(wmax.X - 14f * s, wp.Y + topH), U(k.Divider));

            DrawPContent(new NVec2(cmin.X + 14f * s, wp.Y + topH + 12f * s),
                new NVec2(wmax.X - cmin.X - 28f * s, ws.Y - topH - 24f * s));

            draw.AddRect(new NVec2(wp.X - 1f, wp.Y - 1f), new NVec2(wmax.X + 1f, wmax.Y + 1f), U(k.Edge), r + 1f);
        }

        /// <summary>Neverlose sub-tabs as pills (a dropdown if they don't fit). Returns the right edge used.</summary>
        private float NeverlosePills(ImDrawListPtr draw, float x, float cy, float maxRight)
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            float frame = ImGui.GetFrameHeight();
            SubTabSet set = SubTabsOf(_current);
            if (!string.IsNullOrEmpty(_search) || set.Ids.Count <= 1)
            {
                string title = !string.IsNullOrEmpty(_search) ? "Search results" : _current != null ? Clean(_current.Title) : string.Empty;
                ImGui.PushFont(_host.FontBold);
                draw.AddText(new NVec2(x, cy + (frame - ImGui.GetFontSize()) * 0.5f), U(k.TextOn), title);
                float w = ImGui.CalcTextSize(title).X;
                ImGui.PopFont();
                return x + w;
            }
            float pad = 12f * s, gap = 4f * s;
            float total = 0f;
            for (int i = 0; i < set.Ids.Count; i++) total += ImGui.CalcTextSize(set.Names[i]).X + pad * 2f + gap;
            if (x + total > maxRight) return SubTabCombo(set, x, cy, Mathf.Min(220f * s, maxRight - x));

            float dt = Mathf.Max(ImGui.GetIO().DeltaTime, 0.0001f);
            for (int i = 0; i < set.Ids.Count; i++)
            {
                float w = ImGui.CalcTextSize(set.Names[i]).X + pad * 2f;
                bool selected = set.Ids[i] == set.Chosen;
                var min = new NVec2(x, cy);
                var max = new NVec2(x + w, cy + frame);
                ImGui.SetCursorScreenPos(min);
                if (ImGui.InvisibleButton("##npill" + i, new NVec2(w, frame))) PickSubTab(set, i);
                bool hovered = ImGui.IsItemHovered();
                Tip(set.Names[i], set.Descs[i]);
                string key = "np|" + set.Key + "|" + set.Ids[i];
                float fill = Anim(_pSubAnim, key, selected, 10f, dt);
                if (fill > 0.01f || hovered)
                    draw.AddRectFilled(min, max, U(k.Button, Mathf.Max(fill, hovered ? 0.5f : 0f)), k.FrameRound + 2f);
                Color tc = Color.Lerp(hovered ? k.Text : k.TextDim, k.TextOn, fill);
                draw.AddText(new NVec2(min.X + pad, min.Y + (frame - ImGui.GetFontSize()) * 0.5f), U(tc), set.Names[i]);
                x += w + gap;
            }
            return x;
        }
    }
}
