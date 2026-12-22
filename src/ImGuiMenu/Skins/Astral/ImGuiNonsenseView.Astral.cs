using System.Collections.Generic;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Astral skin: window frame, panel box, check and slider. Pages come from DrawPContent.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        // =================================================================
        // Astral
        //   ┌───────────────────────────────────────────────────────┐
        //   │ Astral  ✦ ˚ ✧  (gradient, stars, ribbons)   ⌂ ✈ ◉ ★ ⚙ │
        //   ├───────────────────────────────────────────────────────┤
        //   │ [ Miscellaneous                                     ⌄ ] │  sub-tab dropdown
        //   │ ┌──── Movement ────┐ ┌───── Extras ─────┐              │  centered titles
        //   │ │ ■ Bunny hop       │ │ □ Third person   │              │
        //   ├───────────────────────────────────────────────────────┤
        //   │ (●) you / Room ABCD · 7/10        [search] ⚙ Leave ×  │  footer
        //   └───────────────────────────────────────────────────────┘
        // =================================================================
        private void DrawAstralFrame()
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec2 wp = ImGui.GetWindowPos(), ws = ImGui.GetWindowSize();
            var wmax = new NVec2(wp.X + ws.X, wp.Y + ws.Y);
            float frame = ImGui.GetFrameHeight();
            float bannerH = Mathf.Round(46f * s);
            float footerH = Mathf.Round(frame + 12f * s);
            float r = k.Round;
            Color accent = SkAccent;
            Color accent2 = k.Accent2;

            draw.AddRectFilled(wp, wmax, U(k.Bg), r);

            // Banner: accent → accent2 gradient, rounded top corners.
            float cap = Mathf.Max(r, 1f);
            draw.AddRectFilled(wp, new NVec2(wp.X + cap * 2f, wp.Y + bannerH), U(accent), r, ImDrawFlags.RoundCornersTopLeft);
            draw.AddRectFilled(new NVec2(wmax.X - cap * 2f, wp.Y), new NVec2(wmax.X, wp.Y + bannerH), U(accent2), r, ImDrawFlags.RoundCornersTopRight);
            draw.AddRectFilledMultiColor(new NVec2(wp.X + cap, wp.Y), new NVec2(wmax.X - cap, wp.Y + bannerH),
                U(accent), U(accent2), U(accent2), U(accent));
            AstralStars(draw, wp, new NVec2(wmax.X, wp.Y + bannerH));

            // Title.
            ImGui.PushFont(_host.FontTitle);
            string title = TitleText();
            float th = ImGui.GetFontSize();
            draw.AddText(new NVec2(wp.X + 16f * s + 1f, wp.Y + (bannerH - th) * 0.5f + 1f), U(Color.black, 0.18f), title);
            draw.AddText(new NVec2(wp.X + 16f * s, wp.Y + (bannerH - th) * 0.5f), U(Color.white), title);
            float titleRight = wp.X + 16f * s + ImGui.CalcTextSize(title).X;
            ImGui.PopFont();

            // Icon tabs on the right of the banner.
            List<NonsensePage> tabs = MainTabs();
            float iconSize = Mathf.Round(18f * s);
            float slot = Mathf.Round(34f * s);
            float room = wmax.X - 12f * s - (titleRight + 20f * s);
            if (tabs.Count > 0 && slot * tabs.Count > room) slot = Mathf.Max(iconSize + 4f, room / tabs.Count);
            float x0 = wmax.X - 12f * s - slot * tabs.Count;
            float dt = Mathf.Max(ImGui.GetIO().DeltaTime, 0.0001f);
            for (int i = 0; i < tabs.Count; i++)
            {
                NonsensePage page = tabs[i];
                string key = "a|" + KeyOf(page);
                bool selected = Same(page, _tabPage);
                var min = new NVec2(x0 + i * slot, wp.Y + 4f * s);
                ImGui.SetCursorScreenPos(min);
                if (ImGui.InvisibleButton("##atab" + i, new NVec2(slot, bannerH - 8f * s))) PickMainTab(page);
                bool hovered = ImGui.IsItemHovered();
                Tip(Clean(page.Title), page.Subtitle);
                float fill = Anim(_pTabFill, key, selected, 8f, dt);
                float hover = Anim(_pTabHover, key, hovered, 10f, dt);
                float alpha = Mathf.Lerp(0.62f, 1f, Mathf.Max(fill, hover * 0.7f));
                float ix = Mathf.Round(min.X + (slot - iconSize) * 0.5f);
                float iy = Mathf.Round(wp.Y + (bannerH - iconSize) * 0.5f - 1f * s - 1.5f * hover);
                Icon(draw, page.Icon, new NVec2(ix + 1f, iy + 1f), iconSize, U(Color.black, 0.15f * alpha));
                Icon(draw, page.Icon, new NVec2(ix, iy), iconSize, U(Color.white, alpha));
                if (fill > 0.01f)
                {
                    float bw = iconSize * 0.9f * fill;
                    float cx = min.X + slot * 0.5f;
                    draw.AddRectFilled(new NVec2(cx - bw * 0.5f, wp.Y + bannerH - 5f * s), new NVec2(cx + bw * 0.5f, wp.Y + bannerH - 3f * s), U(Color.white, fill), 1f);
                }
            }
            SkinDragArea("##adrag", wp, new NVec2(Mathf.Max(10f, x0 - wp.X - 6f), bannerH));

            // Sub-tab dropdown bar.
            float m = 14f * s;
            float barY = wp.Y + bannerH + 12f * s;
            float barH = Mathf.Round(frame + 10f * s);
            SubTabSet set = SubTabsOf(_current);
            bool searching = !string.IsNullOrEmpty(_search);
            string barText = searching ? "Search results" : set.Ids.Count > 0 ? set.Names[set.ChosenIndex] : Clean(_current != null ? _current.Title : string.Empty);
            bool canPick = !searching && set.Ids.Count > 1;
            var barMin = new NVec2(wp.X + m, barY);
            var barMax = new NVec2(wmax.X - m, barY + barH);
            ImGui.SetCursorScreenPos(barMin);
            if (ImGui.InvisibleButton("##asubbar", new NVec2(barMax.X - barMin.X, barH)) && canPick) ImGui.OpenPopup("##asubpop");
            bool barHover = ImGui.IsItemHovered() && canPick;
            draw.AddRectFilled(barMin, barMax, U(barHover ? Color.Lerp(k.Bar, Color.white, 0.04f) : k.Bar), k.FrameRound + 2f);
            ImGui.PushFont(_host.FontBold);
            draw.AddText(new NVec2(barMin.X + 16f * s, barMin.Y + (barH - ImGui.GetFontSize()) * 0.5f), U(k.Text), barText);
            ImGui.PopFont();
            if (canPick)
            {
                float cs = Mathf.Round(14f * s);
                Icon(draw, NonsenseIcon.ChevronDown, new NVec2(barMax.X - 14f * s - cs, barMin.Y + (barH - cs) * 0.5f), cs, U(barHover ? k.Text : k.TextDim));
            }
            ImGui.SetNextWindowPos(new NVec2(barMin.X, barMax.Y + 4f));
            ImGui.SetNextWindowSize(new NVec2(barMax.X - barMin.X, 0f));
            if (ImGui.BeginPopup("##asubpop"))
            {
                for (int i = 0; i < set.Ids.Count; i++)
                {
                    bool sel = set.Ids[i] == set.Chosen;
                    if (ImGui.Selectable(set.Names[i] + "##asub" + i, sel)) PickSubTab(set, i);
                    ImGui.SameLine(ImGui.GetContentRegionAvail().X * 0.6f);
                    ImGui.TextDisabled(set.Descs[i]);
                }
                ImGui.EndPopup();
            }

            // Footer: you on the left, controls on the right.
            float footerTop = wmax.Y - footerH;
            draw.AddRectFilled(new NVec2(wp.X, footerTop), wmax, U(k.Bar), r, ImDrawFlags.RoundCornersBottom);
            draw.AddLine(new NVec2(wp.X, footerTop), new NVec2(wmax.X, footerTop), U(k.Divider));
            float cy = footerTop + (footerH - frame) * 0.5f;
            float searchX = DrawSkinControls(BottomRowRight(wmax.X - 10f * s), cy, Mathf.Clamp(ws.X * 0.26f, 110f, 220f));
            AstralYou(draw, new NVec2(wp.X + 12f * s, footerTop), footerH, searchX - 12f * s);

            // Content between the bar and the footer.
            float top = barMax.Y + 10f * s;
            DrawPContent(new NVec2(wp.X + m, top), new NVec2(ws.X - m * 2f, footerTop - 8f * s - top));

            draw.AddRect(new NVec2(wp.X - 1f, wp.Y - 1f), new NVec2(wmax.X + 1f, wmax.Y + 1f), U(k.Edge), r + 1f);
        }

        /// <summary>Drifting, twinkling stars and soft ribbons across the Astral banner.</summary>
        private void AstralStars(ImDrawListPtr draw, NVec2 min, NVec2 max)
        {
            float s = PScale;
            float time = Time.unscaledTime;
            float w = max.X - min.X, h = max.Y - min.Y;
            draw.PushClipRect(min, max, true);

            // Ribbons: two slow sine waves.
            for (int band = 0; band < 2; band++)
            {
                float phase = band * 2.1f;
                float amp = h * (0.18f + band * 0.08f);
                float mid = min.Y + h * (0.45f + band * 0.12f);
                float px = min.X, py = mid + Mathf.Sin(phase + time * 0.7f) * amp;
                for (float x = 8f; x <= w + 8f; x += 8f)
                {
                    float nx = min.X + x;
                    float ny = mid + Mathf.Sin(x * 0.012f + phase + time * (0.7f + band * 0.25f)) * amp;
                    draw.AddLine(new NVec2(px, py), new NVec2(nx, ny), U(Color.white, 0.13f), 1.3f * s);
                    px = nx;
                    py = ny;
                }
            }

            for (int i = 0; i < 46; i++)
            {
                float h1 = Hash01(i * 12.9898f), h2 = Hash01(i * 78.233f), h3 = Hash01(i * 37.719f);
                float x = min.X + Mathf.Repeat(h1 + time * 0.006f * (0.4f + h3), 1f) * w;
                float y = min.Y + 3f + h2 * (h - 6f);
                float tw = 0.3f + 0.7f * (0.5f + 0.5f * Mathf.Sin(time * (1.4f + h3 * 2.6f) + i));
                float size = (0.7f + h3 * 1.5f) * s;
                uint c = U(Color.white, 0.75f * tw);
                if (h3 > 0.78f)
                {
                    // Sparkle: a four-point star.
                    float l = size * 2.6f;
                    draw.AddLine(new NVec2(x - l, y), new NVec2(x + l, y), c, 1f);
                    draw.AddLine(new NVec2(x, y - l), new NVec2(x, y + l), c, 1f);
                    draw.AddCircleFilled(new NVec2(x, y), size * 0.8f, c);
                }
                else draw.AddCircleFilled(new NVec2(x, y), size, c);
            }
            draw.PopClipRect();
        }

        private static float Hash01(float v)
        {
            float x = Mathf.Sin(v) * 43758.5453f;
            return x - Mathf.Floor(x);
        }

        /// <summary>Astral footer: tiny avatar, "name / status" (click: your menu).</summary>
        private void AstralYou(ImDrawListPtr draw, NVec2 min, float h, float maxRight)
        {
            float s = PScale;
            float av = Mathf.Round(h * 0.56f);
            var at = new NVec2(min.X, min.Y + (h - av) * 0.5f);
            string name = LocalName();
            bool online = false;
            try { online = NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom; } catch { }
            string status = online ? ShortStatus() : "Offline";
            ImGui.PushFont(_host.FontBold);
            float nameW = ImGui.CalcTextSize(name).X;
            ImGui.PopFont();
            float width = Mathf.Min(maxRight - min.X, av + 8f * s + nameW + ImGui.CalcTextSize(" / " + status).X);
            if (width < av) return;

            ImGui.SetCursorScreenPos(new NVec2(min.X - 4f, min.Y + 3f));
            if (ImGui.InvisibleButton("##ame", new NVec2(width + 8f, h - 6f))) ImGui.OpenPopup("##memenu");
            bool hovered = ImGui.IsItemHovered();
            Tip("You", "Settings, appearance, switch menu, profiles");
            DrawMeMenu(name);
            if (hovered) draw.AddRectFilled(new NVec2(min.X - 4f, min.Y + 3f), new NVec2(min.X + width + 4f, min.Y + h - 3f), U(Sk.ButtonHover, 0.6f), 6f * s);

            VRRig me = LocalRig();
            DrawPortrait("ame", LocalRig, RigColor(me), at, av);
            float tx = at.X + av + 8f * s;
            float ty = min.Y + (h - ImGui.GetFontSize()) * 0.5f;
            draw.PushClipRect(new NVec2(tx, min.Y), new NVec2(maxRight, min.Y + h), true);
            ImGui.PushFont(_host.FontBold);
            draw.AddText(new NVec2(tx, ty), U(Sk.Text), name);
            ImGui.PopFont();
            draw.AddText(new NVec2(tx + nameW, ty), U(Sk.TextDim), " / " + status);
            draw.PopClipRect();
        }
    }
}
