using System.Collections.Generic;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Primordial skin: top bar, sub-tabs in the sidebar, icon tabs along the bottom; panel box, check and slider.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        /// <summary>The Primordial frame.</summary>
        private void DrawPrimordial()
        {
            float s = PScale;
            float rounding = Sk.Round;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec2 wp = ImGui.GetWindowPos(), ws = ImGui.GetWindowSize();
            // Narrow windows (wrist panel, small PC window) get a slimmer sidebar.
            float topH = Mathf.Round(52f * s), bottomH = Mathf.Round(62f * s);
            float sideW = Mathf.Round(Mathf.Min(178f * s, ws.X * 0.26f));
            var wmax = new NVec2(wp.X + ws.X, wp.Y + ws.Y);
            Color accent = SkAccent;

            // Frame: body, top bar, bottom bar, sidebar, accent lines, borders.
            draw.AddRectFilled(wp, wmax, U(PBg), rounding);
            draw.AddRectFilled(wp, new NVec2(wmax.X, wp.Y + topH), U(PBar), rounding, ImDrawFlags.RoundCornersTop);
            draw.AddRectFilled(new NVec2(wp.X, wmax.Y - bottomH), wmax, U(PBar), rounding, ImDrawFlags.RoundCornersBottom);
            draw.AddRectFilled(new NVec2(wp.X, wp.Y + topH), new NVec2(wp.X + sideW, wmax.Y - bottomH), U(PSide));
            draw.AddRectFilled(new NVec2(wp.X + sideW, wp.Y + topH), new NVec2(wp.X + sideW + 1f, wmax.Y - bottomH), U(PBar));
            draw.AddRectFilled(new NVec2(wp.X + sideW + 1f, wp.Y + topH), new NVec2(wp.X + sideW + 2f, wmax.Y - bottomH), U(PEdge));
            draw.AddRectFilled(new NVec2(wp.X, wp.Y + topH - 1f), new NVec2(wmax.X, wp.Y + topH), U(accent));
            draw.AddRectFilled(new NVec2(wp.X, wmax.Y - bottomH), new NVec2(wmax.X, wmax.Y - bottomH + 1f), U(accent));
            draw.AddRect(wp, wmax, U(PBar), rounding);

            DrawPTopBar(wp, ws, topH);
            DrawPBottomTabs(wp, ws, bottomH);
            DrawPSidebar(wp, topH, bottomH, sideW, accent);
            DrawPContent(new NVec2(wp.X + sideW + 14f * s, wp.Y + topH + 12f * s),
                new NVec2(ws.X - sideW - 28f * s, ws.Y - topH - bottomH - 24f * s));

            // Outer dark edge on top of everything.
            draw.AddRect(new NVec2(wp.X - 1f, wp.Y - 1f), new NVec2(wmax.X + 1f, wmax.Y + 1f), U(PEdge), rounding + 1f, ImDrawFlags.None, 1f);
        }

        // -----------------------------------------------------------------
        // Primordial: top bar
        // -----------------------------------------------------------------
        private void DrawPTopBar(NVec2 wp, NVec2 ws, float topH)
        {
            float s = PScale;
            float frame = ImGui.GetFrameHeight();
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            float cy = wp.Y + (topH - frame) * 0.5f;
            float searchW = Mathf.Clamp(ws.X * 0.24f, 120f, 240f);
            float searchX = DrawSkinControls(wp.X + ws.X - 14f * s, cy, searchW);

            // Title and a muted status.
            ImGui.PushFont(_host.FontTitle);
            string title = TitleText().ToUpperInvariant();
            float th = ImGui.GetFontSize();
            draw.AddText(new NVec2(wp.X + 18f * s, wp.Y + (topH - th) * 0.5f), U(PText), title);
            float titleW = ImGui.CalcTextSize(title).X;
            ImGui.PopFont();
            string status = ShortStatus();
            float statusX = wp.X + 18f * s + titleW + 12f;
            if (statusX + ImGui.CalcTextSize(status).X < searchX - 10f)
                draw.AddText(new NVec2(statusX, wp.Y + (topH - ImGui.GetFontSize()) * 0.5f + 1f), U(PTextDim), status);

            SkinDragArea("##pdrag", wp, new NVec2(Mathf.Max(10f, searchX - wp.X - 8f), topH));
        }

        // -----------------------------------------------------------------
        // Primordial: bottom bar with the main tabs, icon over label
        // -----------------------------------------------------------------
        private void DrawPBottomTabs(NVec2 wp, NVec2 ws, float bottomH)
        {
            float s = PScale;
            List<NonsensePage> tabs = MainTabs();
            if (tabs.Count == 0) return;

            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            float pad = 16f * s;
            // Wide enough for the longest label (so "Enabled" / "Players" aren't cut), but never
            // wider than the bar allows.
            float longest = 0f;
            for (int i = 0; i < tabs.Count; i++) longest = Mathf.Max(longest, ImGui.CalcTextSize(Clean(tabs[i].Title)).X);
            // In VR the Floating/Wrist switch sits in the bottom-right corner: stop before it.
            float left = wp.X + pad;
            float right = BottomRowRight(wp.X + ws.X - pad);
            float room = Mathf.Max(1f, right - left);
            float fits = room / tabs.Count;
            float w = Mathf.Min(fits, Mathf.Clamp(longest + 20f * s, 64f * s, 120f * s));
            float total = w * tabs.Count;
            float x0 = left + Mathf.Max(0f, (room - total) * 0.5f);
            float top = wp.Y + ws.Y - bottomH;
            float dt = Mathf.Max(ImGui.GetIO().DeltaTime, 0.0001f);
            float iconSize = Mathf.Round(20f * s);

            for (int i = 0; i < tabs.Count; i++)
            {
                NonsensePage page = tabs[i];
                string key = KeyOf(page);
                bool selected = Same(page, _tabPage);
                var min = new NVec2(x0 + i * w, top + 6f * s);
                var max = new NVec2(min.X + w, top + bottomH - 6f * s);
                ImGui.SetCursorScreenPos(min);
                if (ImGui.InvisibleButton("##ptab" + i, new NVec2(w, max.Y - min.Y))) PickMainTab(page);
                bool hovered = ImGui.IsItemHovered();
                Tip(Clean(page.Title), page.Subtitle);

                float fill, hover;
                _pTabFill.TryGetValue(key, out fill);
                _pTabHover.TryGetValue(key, out hover);
                fill = Mathf.Clamp01(fill + dt * 6.5f * (selected ? 1f : -1f));
                hover = Mathf.Clamp01(hover + dt * 8f * (hovered && !selected ? 1f : -1f));
                _pTabFill[key] = fill;
                _pTabHover[key] = hover;

                if (fill > 0.01f)
                {
                    Color pill = Color.Lerp(PBg, Rgb(48, 48, 48), fill);
                    draw.AddRectFilled(new NVec2(min.X + 4f, min.Y), new NVec2(max.X - 4f, max.Y), U(pill, fill), 10f);
                }
                float lift = -3f * hover;
                float bright = Mathf.Lerp(127f, 230f, fill) / 255f + 50f / 255f * hover;
                Color tc = new Color(bright, bright, bright, 1f);
                float iconX = min.X + (w - iconSize) * 0.5f;
                float iconY = min.Y + 5f * s + lift;
                Icon(draw, page.Icon, new NVec2(iconX, iconY), iconSize, U(tc));
                string label = Fit(Clean(page.Title), w - 8f);
                NVec2 ls = ImGui.CalcTextSize(label);
                draw.AddText(new NVec2(min.X + (w - ls.X) * 0.5f, iconY + iconSize + 3f * s), U(tc), label);
            }
        }

        // -----------------------------------------------------------------
        // Primordial: sidebar with the page's sub-tabs (name + description)
        // -----------------------------------------------------------------
        private void DrawPSidebar(NVec2 wp, float topH, float bottomH, float sideW, Color accent)
        {
            float s = PScale;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            float dt = Mathf.Max(ImGui.GetIO().DeltaTime, 0.0001f);

            // The profile card's height follows the font, so the two lines never collide.
            ImGui.PushFont(_host.FontBold);
            float nameH = ImGui.GetFontSize();
            ImGui.PopFont();
            float cardBottom = wp.Y + ImGui.GetWindowSize().Y - bottomH - 10f * s;
            float cardH = MeCardH(nameH);
            float cardTop = cardBottom - cardH;
            DrawPMeCard(draw, new NVec2(wp.X + 10f * s, cardTop), new NVec2(wp.X + sideW - 10f * s, cardBottom), nameH, dt);

            if (_current == null || !string.IsNullOrEmpty(_search)) return;
            SubTabSet set = SubTabsOf(_current);
            string key = set.Key;

            float itemH = Mathf.Round(Mathf.Max(44f * s, nameH + ImGui.GetFontSize() + 16f * s));
            float gap = 6f * s;
            float x = wp.X + 16f * s;
            float listTop = wp.Y + topH + 14f * s;
            float bottom = cardTop - 10f * s;              // the list stops above the card
            float w = sideW - 28f * s;

            float scroll = SideScroll(key, set.Ids.Count * (itemH + gap) - gap, new NVec2(wp.X, listTop), new NVec2(wp.X + sideW, bottom), itemH + gap);
            float maxScroll = Mathf.Max(0f, set.Ids.Count * (itemH + gap) - gap - (bottom - listTop));
            float y = listTop - scroll;

            var clipMin = new NVec2(wp.X, listTop - 4f * s);
            var clipMax = new NVec2(wp.X + sideW, bottom);
            draw.PushClipRect(clipMin, clipMax, true);
            for (int i = 0; i < set.Ids.Count; i++, y += itemH + gap)
            {
                if (y + itemH < clipMin.Y || y > bottom) continue;   // off-screen: not drawn, not clickable
                bool selected = set.Ids[i] == set.Chosen;
                ImGui.SetCursorScreenPos(new NVec2(x, y));
                bool clicked = ImGui.InvisibleButton("##psub" + i, new NVec2(w, itemH));
                bool inside = ImGui.IsMouseHoveringRect(clipMin, clipMax);
                if (clicked && inside) PickSubTab(set, i);
                bool hovered = ImGui.IsItemHovered() && inside;

                string akey = key + "|" + set.Ids[i];
                float a;
                _pSubAnim.TryGetValue(akey, out a);
                a = Mathf.Lerp(a, hovered || selected ? 1f : 0f, Mathf.Clamp01(12f * dt));
                _pSubAnim[akey] = a;
                if (a > 0.001f)
                {
                    float alpha = selected ? 1f : a * 0.6f;
                    draw.AddRectFilled(new NVec2(x - 12f * s, y), new NVec2(x - 10f * s, y + itemH), U(accent, alpha));
                    draw.AddRectFilledMultiColor(new NVec2(x - 10f * s, y), new NVec2(x + w, y + itemH),
                        U(Rgb(46, 46, 46), alpha), U(Rgb(34, 34, 34), alpha), U(Rgb(34, 34, 34), alpha), U(Rgb(46, 46, 46), alpha));
                }
                float t = selected ? 1f : a;
                float tv = Mathf.Lerp(140f, 230f, t) / 255f;
                ImGui.PushFont(_host.FontBold);
                draw.AddText(new NVec2(x + 2f, y + 7f * s), U(new Color(tv, tv, tv, 1f)), Fit(set.Names[i], w - 4f));
                ImGui.PopFont();
                float dv = (selected ? 110f : 85f) / 255f;
                draw.AddText(new NVec2(x + 2f, y + 7f * s + nameH + 3f * s), U(new Color(dv, dv, dv, 1f)), Fit(set.Descs[i], w - 4f));
            }
            draw.PopClipRect();
            SideFades(draw, clipMin, clipMax, scroll, maxScroll, PSide);
        }
    }
}
