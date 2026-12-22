using System.Collections.Generic;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Skeet / gamesense skin, redrawn from the look of the skeet ImGui example
    /// (Downloads/Skeetgamesense). Nothing from it is bundled: its icon font and
    /// background picture are replaced by Nonsense's own icons and a drawn texture.
    ///
    ///   ┌─────────────────────────────────────────────────────────┐
    ///   │▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀ rainbow line ▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀│
    ///   │ ▓▓▓ │ All  Jumping  Gravity          [search] ⚙ Leave × │
    ///   │  ⌂  │ ┌ Jumping ──────────────┐ ┌ Gravity ─────────────┐ │
    ///   │─────│ │ ■ Double jump         │ │ □ Weightless          │ │
    ///   │  ✈  │ │   Height              │ │                       │ │
    ///   │ ▓▓▓ │ │   ▬▬▬▬▬▬▬▬▬▬12──────  │ │                      ◢│ │
    ///   │ (●) │ └───────────────────────┘ └───────────────────────┘ │
    ///   └─────────────────────────────────────────────────────────┘
    /// Icon tabs down the left (selected one opens into the body), dark
    /// textured body, inset group boxes with the title cut into the border.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private static readonly Color SkeetDark = new Color(12f / 255f, 12f / 255f, 12f / 255f, 1f);

        private void DrawSkeetFrame()
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec2 wp = ImGui.GetWindowPos(), ws = ImGui.GetWindowSize();
            var wmax = new NVec2(wp.X + ws.X, wp.Y + ws.Y);
            float frame = ImGui.GetFrameHeight();
            float dt = Mathf.Max(ImGui.GetIO().DeltaTime, 0.0001f);

            // Layered outer border: black, faint light line, dark band, textured body.
            draw.AddRectFilled(wp, wmax, U(SkeetDark));
            draw.AddRect(wp, wmax, U(Color.black));
            draw.AddRect(new NVec2(wp.X + 1f, wp.Y + 1f), new NVec2(wmax.X - 1f, wmax.Y - 1f), U(Color.white, 0.1f));
            var bmin = new NVec2(wp.X + 5f, wp.Y + 5f);
            var bmax = new NVec2(wmax.X - 5f, wmax.Y - 5f);
            draw.AddRectFilled(bmin, bmax, U(Rgb(19, 19, 19)));
            SkeetTexture(draw, bmin, bmax);
            draw.AddRect(new NVec2(bmin.X - 1f, bmin.Y - 1f), new NVec2(bmax.X + 1f, bmax.Y + 1f), U(Color.white, 0.1f));

            // Tab column on the left.
            float colL = bmin.X + 1f;
            float colR = Mathf.Round(colL + 68f * s);
            float topY = Mathf.Round(wp.Y + 21f * s);
            List<NonsensePage> tabs = MainTabs();
            float av = Mathf.Round(Mathf.Min(34f * s, colR - colL - 20f * s));
            float youArea = av + 20f * s;
            float tabH = Mathf.Round(68f * s);
            if (tabs.Count > 0 && topY + tabH * tabs.Count > bmax.Y - youArea)
                tabH = Mathf.Max(frame + 6f, Mathf.Floor((bmax.Y - youArea - topY) / tabs.Count));
            float tabsEnd = topY + tabH * tabs.Count;

            // Dark column above and below the tabs, with the column's right edge.
            draw.AddRectFilled(new NVec2(colL, bmin.Y), new NVec2(colR, topY), U(SkeetDark));
            draw.AddRectFilled(new NVec2(colL, tabsEnd), new NVec2(colR, bmax.Y), U(SkeetDark));
            SkeetColumnEdge(draw, colR, bmin.Y + 3f, topY);
            SkeetColumnEdge(draw, colR, tabsEnd, bmax.Y);

            float iconSize = Mathf.Round(Mathf.Min(28f * s, tabH * 0.46f));
            for (int i = 0; i < tabs.Count; i++)
            {
                NonsensePage page = tabs[i];
                string key = "sk|" + KeyOf(page);
                bool selected = Same(page, _tabPage);
                var min = new NVec2(colL, topY + i * tabH);
                var max = new NVec2(colR, min.Y + tabH);
                ImGui.SetCursorScreenPos(min);
                if (ImGui.InvisibleButton("##sktab" + i, new NVec2(max.X - min.X, tabH))) PickMainTab(page);
                bool hovered = ImGui.IsItemHovered();
                Tip(Clean(page.Title), page.Subtitle);
                if (!selected)
                {
                    draw.AddRectFilled(min, max, U(SkeetDark));
                    SkeetColumnEdge(draw, colR, min.Y, max.Y);
                }
                else
                {
                    // The picked tab opens into the body: lines above and below, no right edge.
                    draw.AddLine(new NVec2(min.X, min.Y), new NVec2(max.X + 1f, min.Y), U(Color.black));
                    draw.AddLine(new NVec2(min.X, min.Y + 1f), new NVec2(max.X + 1f, min.Y + 1f), U(Color.white, 0.05f));
                    draw.AddLine(new NVec2(min.X, max.Y - 1f), new NVec2(max.X + 1f, max.Y - 1f), U(Color.black));
                    draw.AddLine(new NVec2(min.X, max.Y - 2f), new NVec2(max.X + 1f, max.Y - 2f), U(Color.white, 0.05f));
                }
                float fill = Anim(_pTabFill, key, selected, 9f, dt);
                float hover = Anim(_pTabHover, key, hovered, 10f, dt);
                float alpha = Mathf.Max(Mathf.Lerp(0.25f, 0.9f, fill), 0.25f + 0.25f * hover);
                var ip = new NVec2(Mathf.Round(min.X + (colR - colL - iconSize) * 0.5f), Mathf.Round(min.Y + (tabH - iconSize) * 0.5f));
                Icon(draw, page.Icon, ip, iconSize, U(k.Text, alpha));
            }

            // You: a small portrait at the bottom of the column (click: your menu).
            SkeetYou(draw, new NVec2(Mathf.Round(colL + (colR - colL - av) * 0.5f), Mathf.Round(bmax.Y - 10f * s - av)), av);

            // The rainbow line along the top, with a dark shadow under it.
            SkeetRainbow(draw, wp.X + 6f, wmax.X - 6f, wp.Y + 6f);

            // Sub-tabs + controls, then the pages.
            float cx0 = colR + Mathf.Round(15f * s);
            float cx1 = bmax.X - Mathf.Round(10f * s);
            float cy = Mathf.Round(wp.Y + 17f * s);
            float searchX = DrawSkinControls(cx1, cy, Mathf.Clamp(ws.X * 0.2f, 110f, 210f));
            float tabsRight = SkeetSubTabs(draw, cx0, cy, searchX - 12f * s, dt);
            SkinDragArea("##skdrag", new NVec2(colR, wp.Y), new NVec2(Mathf.Max(0f, cx1 - colR), cy - wp.Y));
            SkinDragArea("##skdrag2", new NVec2(tabsRight + 6f, cy), new NVec2(Mathf.Max(0f, searchX - tabsRight - 14f), frame));

            float top = cy + frame + Mathf.Round(12f * s);
            DrawPContent(new NVec2(cx0, top), new NVec2(cx1 - cx0, bmax.Y - Mathf.Round(10f * s) - top));
        }

        /// <summary>The 1px dark + faint light pair on the right edge of the tab column.</summary>
        private static void SkeetColumnEdge(ImDrawListPtr draw, float x, float y0, float y1)
        {
            if (y1 <= y0) return;
            draw.AddLine(new NVec2(x - 1f, y0), new NVec2(x - 1f, y1), U(Color.black));
            draw.AddLine(new NVec2(x, y0), new NVec2(x, y1), U(Color.white, 0.05f));
        }

        /// <summary>Blue → pink → lime line along the top (skeet's signature), dark shadow below.</summary>
        private static void SkeetRainbow(ImDrawListPtr draw, float x0, float x1, float y)
        {
            float mid = (x0 + x1) * 0.5f;
            var blue = new Color(55f / 255f, 177f / 255f, 218f / 255f, 1f);
            var pink = new Color(201f / 255f, 84f / 255f, 192f / 255f, 1f);
            var lime = new Color(204f / 255f, 227f / 255f, 54f / 255f, 1f);
            draw.AddRectFilled(new NVec2(x0, y), new NVec2(x1, y + 1f), U(SkeetDark));
            draw.AddRectFilledMultiColor(new NVec2(x0 + 1f, y + 1f), new NVec2(mid, y + 3f), U(blue), U(pink), U(pink), U(blue));
            draw.AddRectFilledMultiColor(new NVec2(mid, y + 1f), new NVec2(x1 - 1f, y + 3f), U(pink), U(lime), U(lime), U(pink));
            draw.AddRectFilled(new NVec2(x0 + 1f, y + 3f), new NVec2(x1 - 1f, y + 4f), U(Color.black, 0.43f));
        }

        /// <summary>The dark body texture: faint diagonal hatching (drawn, not a picture).</summary>
        private static void SkeetTexture(ImDrawListPtr draw, NVec2 min, NVec2 max)
        {
            draw.PushClipRect(min, max, true);
            float h = max.Y - min.Y;
            uint line = U(Color.white, 0.022f);
            uint shade = U(Color.black, 0.18f);
            for (float x = min.X - h; x < max.X; x += 4f)
            {
                draw.AddLine(new NVec2(x, max.Y), new NVec2(x + h, min.Y), line);
                draw.AddLine(new NVec2(x + 1f, max.Y), new NVec2(x + 1f + h, min.Y), shade);
            }
            draw.PopClipRect();
        }

        /// <summary>Your portrait at the foot of the tab column; opens your menu.</summary>
        private void SkeetYou(ImDrawListPtr draw, NVec2 at, float av)
        {
            if (av < 12f) return;
            ImGui.SetCursorScreenPos(new NVec2(at.X - 3f, at.Y - 3f));
            if (ImGui.InvisibleButton("##skme", new NVec2(av + 6f, av + 6f))) ImGui.OpenPopup("##memenu");
            bool hovered = ImGui.IsItemHovered();
            string name = LocalName();
            Tip(name, "Settings, appearance, switch menu, profiles");
            DrawMeMenu(name);
            draw.AddRect(new NVec2(at.X - 2f, at.Y - 2f), new NVec2(at.X + av + 2f, at.Y + av + 2f),
                hovered ? U(SkAccent) : U(Color.white, 0.1f));
            VRRig me = LocalRig();
            DrawPortrait("skme", LocalRig, RigColor(me), at, av);
        }

        /// <summary>Sub-tabs as plain text (picked one in the accent), or a dropdown when they don't fit. Returns the right edge.</summary>
        private float SkeetSubTabs(ImDrawListPtr draw, float x, float cy, float maxRight, float dt)
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            float frame = ImGui.GetFrameHeight();
            float ty = cy + (frame - ImGui.GetFontSize()) * 0.5f;
            SubTabSet set = SubTabsOf(_current);
            if (!string.IsNullOrEmpty(_search) || set.Ids.Count <= 1)
            {
                string text = !string.IsNullOrEmpty(_search) ? "Search results" : _current != null ? Clean(_current.Title) : string.Empty;
                ImGui.PushFont(_host.FontBold);
                draw.AddText(new NVec2(x, ty), U(k.Text), text);
                float w = ImGui.CalcTextSize(text).X;
                ImGui.PopFont();
                return x + w;
            }
            float gap = 16f * s;
            float total = 0f;
            for (int i = 0; i < set.Ids.Count; i++) total += ImGui.CalcTextSize(set.Names[i]).X + gap;
            if (x + total > maxRight) return SubTabCombo(set, x, cy, Mathf.Min(200f * s, maxRight - x));

            Color accent = SkAccent;
            for (int i = 0; i < set.Ids.Count; i++)
            {
                float w = ImGui.CalcTextSize(set.Names[i]).X;
                bool selected = set.Ids[i] == set.Chosen;
                ImGui.SetCursorScreenPos(new NVec2(x - 4f, cy));
                if (ImGui.InvisibleButton("##sksub" + i, new NVec2(w + 8f, frame))) PickSubTab(set, i);
                bool hovered = ImGui.IsItemHovered();
                Tip(set.Names[i], set.Descs[i]);
                float fill = Anim(_pSubAnim, "sks|" + set.Key + "|" + set.Ids[i], selected, 10f, dt);
                Color c = Color.Lerp(hovered ? k.Text : k.TextDim, accent, fill);
                draw.AddText(new NVec2(x + 1f, ty + 1f), U(Color.black, 0.43f), set.Names[i]);
                draw.AddText(new NVec2(x, ty), U(c), set.Names[i]);
                x += w + gap;
            }
            return x - gap;
        }
    }
}
