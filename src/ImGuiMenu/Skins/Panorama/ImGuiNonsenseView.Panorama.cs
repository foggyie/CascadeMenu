using System.Collections.Generic;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Panorama skin: window frame, panel box, check and slider. Pages come from DrawPContent.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        // =================================================================
        // Panorama
        //   ┌───────────────────────────────────────────────────────┐
        //   │ NONSENSE                              [search] ⚙ Leave × │  header
        //   │───────────────────────────────────────────────────────│
        //   │   HOME    MOVEMENT    VISUAL    FUN                    │  tabs, white underline
        //   │           ‾‾‾‾‾‾‾‾                                     │
        //   │   All   Jumping   Gravity                              │  sub-tabs
        //   │───────────────────────────────────────────────────────│
        //   │ Jumping                      Gravity                   │  section titles
        //   │ Double jump           [✓]    Weightless          [ ]   │  rows, dividers
        //   └───────────────────────────────────────────────────────┘
        // =================================================================
        private void DrawPanoramaFrame()
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec2 wp = ImGui.GetWindowPos(), ws = ImGui.GetWindowSize();
            var wmax = new NVec2(wp.X + ws.X, wp.Y + ws.Y);
            float frame = ImGui.GetFrameHeight();
            float a = k.BodyAlpha;

            // Translucent blue-to-warm body, like the CS settings panel.
            draw.AddRectFilledMultiColor(wp, wmax,
                U(new Color(55f / 255f, 72f / 255f, 94f / 255f, a)), U(new Color(52f / 255f, 74f / 255f, 98f / 255f, a)),
                U(new Color(72f / 255f, 58f / 255f, 48f / 255f, a)), U(new Color(44f / 255f, 44f / 255f, 50f / 255f, a)));
            draw.AddRect(wp, wmax, U(k.Divider));

            // Header.
            float headerH = Mathf.Round(58f * s);
            draw.AddRectFilled(wp, new NVec2(wmax.X, wp.Y + headerH), U(new Color(34f / 255f, 44f / 255f, 58f / 255f, 0.55f)));
            ImGui.PushFont(_host.FontTitle);
            string title = TitleText().ToUpperInvariant();
            float th = ImGui.GetFontSize();
            draw.AddText(_host.FontTitle, Mathf.Round(th * 1.15f), new NVec2(wp.X + 26f * s, wp.Y + (headerH - th * 1.15f) * 0.5f), U(k.TextOn), title);
            ImGui.PopFont();
            float searchX = DrawSkinControls(wmax.X - 18f * s, wp.Y + (headerH - frame) * 0.5f, Mathf.Clamp(ws.X * 0.22f, 120f, 240f));
            SkinDragArea("##pdrag", wp, new NVec2(Mathf.Max(10f, searchX - wp.X - 8f), headerH));
            draw.AddLine(new NVec2(wp.X, wp.Y + headerH), new NVec2(wmax.X, wp.Y + headerH), U(k.Divider));

            // Main tabs.
            float y = wp.Y + headerH + 1f;
            float tabsH = Mathf.Round(46f * s);
            List<NonsensePage> tabs = MainTabs();
            ImGui.PushFont(_host.FontBold);
            UnderlineTabs(draw, "pt", tabs.Count, i => Clean(tabs[i].Title).ToUpperInvariant(), i => Same(tabs[i], _tabPage),
                i => PickMainTab(tabs[i]), i => tabs[i].Subtitle, new NVec2(wp.X + 12f * s, y), ws.X - 24f * s, tabsH, false);
            ImGui.PopFont();
            y += tabsH;
            draw.AddLine(new NVec2(wp.X, y), new NVec2(wmax.X, y), U(k.Divider));

            // Sub-tabs (only when the page has some).
            SubTabSet set = SubTabsOf(_current);
            if (string.IsNullOrEmpty(_search) && set.Ids.Count > 1)
            {
                float subH = Mathf.Round(38f * s);
                UnderlineTabs(draw, "ps", set.Ids.Count, i => set.Names[i], i => set.Ids[i] == set.Chosen,
                    i => PickSubTab(set, i), i => set.Descs[i], new NVec2(wp.X + 12f * s, y + 1f), ws.X - 24f * s, subH, true);
                y += subH + 1f;
                draw.AddLine(new NVec2(wp.X, y), new NVec2(wmax.X, y), U(k.Divider));
            }

            DrawPContent(new NVec2(wp.X + 24f * s, y + 14f * s), new NVec2(ws.X - 48f * s, wmax.Y - y - 26f * s));
        }

        /// <summary>
        /// A row of text tabs with Panorama's white underline (slides up when picked,
        /// a faint line on hover). Falls back to equal widths when they don't fit.
        /// </summary>
        private void UnderlineTabs(ImDrawListPtr draw, string id, int count, System.Func<int, string> label, System.Func<int, bool> selected,
            System.Action<int> pick, System.Func<int, string> tip, NVec2 origin, float width, float h, bool small)
        {
            if (count <= 0) return;
            float s = PScale;
            float pad = (small ? 16f : 22f) * s;
            float total = 0f;
            for (int i = 0; i < count; i++) total += ImGui.CalcTextSize(label(i)).X + pad * 2f;
            bool squeeze = total > width;
            float equal = width / count;
            float dt = Mathf.Max(ImGui.GetIO().DeltaTime, 0.0001f);
            float x = origin.X;
            for (int i = 0; i < count; i++)
            {
                string text = label(i);
                float w = squeeze ? equal : ImGui.CalcTextSize(text).X + pad * 2f;
                if (squeeze) text = Fit(text, w - 8f);
                var min = new NVec2(x, origin.Y);
                ImGui.SetCursorScreenPos(min);
                if (ImGui.InvisibleButton("##" + id + i, new NVec2(w, h))) pick(i);
                bool hovered = ImGui.IsItemHovered();
                string t = tip(i);
                if (!string.IsNullOrEmpty(t)) Tip(label(i), t);
                string key = id + "|" + text + "|" + i;
                bool sel = selected(i);
                float active = Anim(_pTabFill, key, sel, 13f, dt);
                float hover = Anim(_pTabHover, key, hovered && !sel, 19f, dt);
                float emphasis = Mathf.Max(active, hover * 0.55f);
                float ch = (215f + 29f * emphasis) / 255f;
                NVec2 ts = ImGui.CalcTextSize(text);
                draw.AddText(new NVec2(Mathf.Round(min.X + (w - ts.X) * 0.5f), Mathf.Round(min.Y + (h - ts.Y) * 0.5f)), U(new Color(ch, ch, ch, 1f)), text);

                float uw = Mathf.Min(w - 16f * s, ts.X + 20f * s);
                float ux = Mathf.Round(min.X + (w - uw) * 0.5f);
                draw.PushClipRect(min, new NVec2(min.X + w, min.Y + h), true);
                if (hover > 0f && active < 1f)
                    draw.AddRectFilled(new NVec2(ux, min.Y + h - 2f * s), new NVec2(ux + uw, min.Y + h - 2f * s + 1f), U(Color.white, 0.5f * hover * (1f - active)));
                if (active > 0f)
                {
                    float bh = (small ? 3f : 4f) * s;
                    float uy = min.Y + h - bh + (1f - active) * 8f * s;
                    draw.AddRectFilled(new NVec2(ux, uy), new NVec2(ux + uw, uy + bh), U(new Color(244f / 255f, 246f / 255f, 248f / 255f, active)));
                }
                draw.PopClipRect();
                x += w;
            }
        }
    }
}
