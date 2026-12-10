using System.Collections.Generic;
using CascadeMenu.Menu;
using CascadeMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace CascadeMenu.ImGuiMenu
{
    /// <summary>
    /// Settings navigation without arrows. The sections of the chosen sub-tab
    /// are listed down the left, joined by a guide line with a tick to each one
    /// (the open one is highlighted with an accent bar). The right side shows
    /// only that section, under a "Settings / Tab / Section" path so you always
    /// know where you are. On a narrow window (the VR wrist panel) the list
    /// turns into a row of buttons above the section instead.
    /// </summary>
    internal sealed partial class ImGuiCascadeView
    {
        private const string NavAll = "all";

        private void DrawSettingsNav(CascadePage page, Group group, List<Part> parts)
        {
            string key = PartKey(page, group);
            _ids.Clear();
            for (int i = 0; i < parts.Count; i++) _ids.Add(parts[i].Id);
            _ids.Add(NavAll);
            string chosen;
            if (!_tabChoice.TryGetValue(key, out chosen) || !_ids.Contains(chosen))
            {
                chosen = parts.Count > 0 ? parts[0].Id : NavAll;
                _tabChoice[key] = chosen;
            }

            float avail = ImGui.GetContentRegionAvail().X;
            bool wide = avail >= 520f;
            float railWidth = Mathf.Clamp(avail * 0.27f, 150f, 230f);

            if (!wide)
            {
                // Narrow: the same choices as wrapping buttons.
                _labels.Clear();
                _tips.Clear();
                _ids.Clear();
                for (int i = 0; i < parts.Count; i++)
                {
                    _ids.Add(parts[i].Id);
                    _labels.Add(parts[i].Title);
                    _tips.Add(PartTip(parts[i]));
                }
                _ids.Add(NavAll);
                _labels.Add("Show all");
                _tips.Add("Every section of this tab, one after another");
                chosen = Pills(key, _labels, _ids, _tips);
                ImGui.Dummy(new NVec2(1f, 4f));
                DrawNavBody(page, group, parts, chosen);
                return;
            }

            if (!ImGui.BeginTable("##setnav", 2, ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.SizingFixedFit)) return;
            ImGui.TableSetupColumn("nav", ImGuiTableColumnFlags.WidthFixed, railWidth);
            ImGui.TableSetupColumn("body", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            DrawNavRail(key, parts, chosen, railWidth);

            ImGui.TableSetColumnIndex(1);
            // A thin line between the list and the settings.
            NVec2 top = ImGui.GetCursorScreenPos();
            DrawNavBody(page, group, parts, chosen);
            float bottom = ImGui.GetCursorScreenPos().Y;
            NVec4 sep = ImGui.GetStyle().Colors[(int)ImGuiCol.Separator];
            ImGui.GetWindowDrawList().AddLine(new NVec2(top.X - 8f, top.Y), new NVec2(top.X - 8f, Mathf.Max(top.Y + 40f, bottom)),
                ImGuiStyleBuilder.U32(new Color(sep.X, sep.Y, sep.Z, sep.W * 0.7f)), 1f);
            ImGui.EndTable();
        }

        /// <summary>The section list: a guide line with a tick to each section.</summary>
        private void DrawNavRail(string key, List<Part> parts, string chosen, float width)
        {
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            Color accent = ImGuiStyleBuilder.Accent(_config);
            NVec4 sep = ImGui.GetStyle().Colors[(int)ImGuiCol.Separator];
            uint guide = ImGuiStyleBuilder.U32(new Color(sep.X, sep.Y, sep.Z, Mathf.Max(0.35f, sep.W)));
            float rowH = Mathf.Round(ImGui.GetFrameHeight() * 1.15f);
            float guideX = ImGui.GetCursorScreenPos().X + 7f;

            ImGui.TextDisabled("SECTIONS");
            ImGui.Dummy(new NVec2(1f, 2f));
            float firstMid = -1f, lastMid = -1f;

            for (int i = 0; i <= parts.Count; i++)
            {
                bool isAll = i == parts.Count;
                string id = isAll ? NavAll : parts[i].Id;
                string label = isAll ? "Show all" : parts[i].Title;
                if (isAll) ImGui.Dummy(new NVec2(1f, 6f));

                NVec2 p = ImGui.GetCursorScreenPos();
                ImGui.PushID(i);
                bool clicked = ImGui.InvisibleButton("##nav", new NVec2(width - 4f, rowH));
                ImGui.PopID();
                bool hovered = ImGui.IsItemHovered();
                bool selected = id == chosen;
                if (hovered) Tip(label, isAll ? "Every section of this tab, one after another" : PartTip(parts[i]));
                if (clicked && !selected)
                {
                    _tabChoice[key] = id;
                    _scrollTop = true;
                }

                float mid = p.Y + rowH * 0.5f;
                float textX = guideX + 14f;
                if (selected || hovered)
                {
                    Color fill = selected ? new Color(accent.r, accent.g, accent.b, 0.18f) : new Color(1f, 1f, 1f, 0.05f);
                    draw.AddRectFilled(new NVec2(textX - 6f, p.Y + 1f), new NVec2(p.X + width - 4f, p.Y + rowH - 1f),
                        ImGuiStyleBuilder.U32(fill), 6f);
                }
                if (selected)
                {
                    draw.AddRectFilled(new NVec2(textX - 6f, p.Y + 4f), new NVec2(textX - 3f, p.Y + rowH - 4f),
                        ImGuiStyleBuilder.U32(new Color(accent.r, accent.g, accent.b, 1f)), 2f);
                }

                if (!isAll)
                {
                    // Tick from the guide line to this section.
                    uint tick = selected ? ImGuiStyleBuilder.U32(new Color(accent.r, accent.g, accent.b, 1f)) : guide;
                    draw.AddLine(new NVec2(guideX, mid), new NVec2(textX - 8f, mid), tick, selected ? 2f : 1f);
                    draw.AddCircleFilled(new NVec2(guideX, mid), selected ? 3.2f : 2.2f, tick, 12);
                    if (firstMid < 0f) firstMid = mid;
                    lastMid = mid;
                }

                ImFontPtr font = selected ? _host.FontBold : ImGui.GetFont();
                float fontSize = ImGui.GetFontSize();
                draw.PushClipRect(new NVec2(textX, p.Y), new NVec2(p.X + width - 8f, p.Y + rowH), true);
                draw.AddText(font, fontSize, new NVec2(textX + 2f, p.Y + (rowH - fontSize) * 0.5f),
                    TextColor(selected ? 1f : hovered ? 0.9f : 0.7f), label);
                draw.PopClipRect();
            }

            // The guide line joining every section.
            if (firstMid >= 0f && lastMid > firstMid)
                draw.AddLine(new NVec2(guideX, firstMid), new NVec2(guideX, lastMid), guide, 1f);
        }

        /// <summary>The path to where you are, then the chosen section (or all of them).</summary>
        private void DrawNavBody(CascadePage page, Group group, List<Part> parts, string chosen)
        {
            Part one = chosen == NavAll ? null : parts.Find(p => p.Id == chosen);

            // Settings / Tab / Section
            Color accent = ImGuiStyleBuilder.Accent(_config);
            ImGui.TextDisabled(Esc(Clean(page.Title)));
            if (group != null && !string.IsNullOrEmpty(group.Name))
            {
                ImGui.SameLine(0f, 6f);
                ImGui.TextDisabled("/");
                ImGui.SameLine(0f, 6f);
                ImGui.TextDisabled(Esc(Clean(group.Name)));
            }
            ImGui.SameLine(0f, 6f);
            ImGui.TextDisabled("/");
            ImGui.SameLine(0f, 6f);
            ImGui.PushStyleColor(ImGuiCol.Text, new NVec4(accent.r, accent.g, accent.b, 1f));
            ImGui.PushFont(_host.FontBold);
            ImGui.TextUnformatted(Esc(one != null ? one.Title : "All sections"));
            ImGui.PopFont();
            ImGui.PopStyleColor();
            if (one != null && one.From == 0 && !string.IsNullOrEmpty(one.Section.Description))
                ImGui.TextDisabled(Esc(Clean(one.Section.Description)));
            ImGui.Separator();
            ImGui.Dummy(new NVec2(1f, 4f));

            if (one != null)
            {
                _single.Clear();
                _single.Add(one);
                DrawParts(_single);
            }
            else
            {
                // Every section, each under its own titled line (no collapsing).
                DrawParts(parts);
            }
        }
    }
}
