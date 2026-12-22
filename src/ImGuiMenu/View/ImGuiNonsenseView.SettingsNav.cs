using System.Collections.Generic;
using NonsenseMenu.Menu;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Settings navigation: the sections of the chosen sub-tab in a bordered
    /// list on the left (the open one marked with an accent bar), and that
    /// section in a bordered panel on the right under a "Settings / Tab /
    /// Section" path. Both scroll on their own (wheel, stick or drag). On a
    /// narrow window (the VR wrist panel) the list turns into a row of
    /// buttons above the section instead.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private const string NavAll = "all";

        private void DrawSettingsNav(NonsensePage page, Group group, List<Part> parts)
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

            // Wide: a bordered list of sections on the left, the chosen
            // section in a bordered panel on the right. Each scrolls on its own.
            float longest = 0f;
            for (int i = 0; i < parts.Count; i++) longest = Mathf.Max(longest, ImGui.CalcTextSize(parts[i].Title).X);
            float listWidth = Mathf.Clamp(longest * 1.08f + 40f, 150f, Mathf.Max(150f, avail * 0.38f));
            float spacing = ImGui.GetStyle().ItemSpacing.X;
            float h = Mathf.Max(ImGui.GetFrameHeight() * 8f, ImGui.GetContentRegionAvail().Y - 2f);
            _normalPanelsNow = true;

            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(6f, 6f));
            ImGui.BeginChild("##setlist", new NVec2(listWidth, h), ImGuiChildFlags.Borders | ImGuiChildFlags.AlwaysUseWindowPadding, ImGuiWindowFlags.None);
            ImGui.PopStyleVar();
            float oldTop = _viewTop, oldHeight = _viewHeight;
            PointerScroll(false);
            DrawNavList(key, parts, chosen);
            DragScroll(ref _dragNavList);
            ImGui.EndChild();

            ImGui.SameLine(0f, spacing);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(10f, 8f));
            ImGui.BeginChild("##setbody", new NVec2(0f, h), ImGuiChildFlags.Borders | ImGuiChildFlags.AlwaysUseWindowPadding, ImGuiWindowFlags.None);
            ImGui.PopStyleVar();
            if (_navScrollTop)
            {
                _navScrollTop = false;
                ImGui.SetScrollY(0f);
            }
            _viewTop = ImGui.GetWindowPos().Y;
            _viewHeight = ImGui.GetWindowHeight();
            PointerScroll(false);
            DrawNavBody(page, group, parts, chosen);
            DragScroll(ref _dragNavBody);
            _viewTop = oldTop;
            _viewHeight = oldHeight;
            ImGui.EndChild();
        }

        private bool _dragNavList;
        private bool _dragNavBody;
        private bool _navScrollTop;

        /// <summary>The section list: one row per section, the open one marked with an accent bar.</summary>
        private void DrawNavList(string key, List<Part> parts, string chosen)
        {
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            Color accent = ImGuiStyleBuilder.Accent(_config);
            uint bar = ImGuiStyleBuilder.U32(new Color(accent.r, accent.g, accent.b, 1f));
            float rowH = Mathf.Round(ImGui.GetFrameHeight() * 1.1f);

            ImGui.TextDisabled("SECTIONS");
            ImGui.Separator();
            for (int i = 0; i <= parts.Count; i++)
            {
                bool isAll = i == parts.Count;
                string id = isAll ? NavAll : parts[i].Id;
                string label = isAll ? "Show all" : parts[i].Title;
                if (isAll)
                {
                    ImGui.Spacing();
                    ImGui.Separator();
                }
                bool selected = id == chosen;
                NVec2 p = ImGui.GetCursorScreenPos();
                ImGui.PushID(i);
                if (selected) ImGui.PushFont(_host.FontBold);
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 8f);
                ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new NVec2(0f, 0.5f));
                bool clicked = ImGui.Selectable(Esc(label) + "##nav", selected, ImGuiSelectableFlags.None, new NVec2(0f, rowH));
                ImGui.PopStyleVar();
                if (selected) ImGui.PopFont();
                ImGui.PopID();
                if (ImGui.IsItemHovered()) Tip(label, isAll ? "Every section of this tab, one after another" : PartTip(parts[i]));
                if (selected)
                {
                    draw.AddRectFilled(new NVec2(p.X, p.Y + 3f), new NVec2(p.X + 3f, p.Y + rowH - 3f), bar, 1.5f);
                }
                if (clicked && !selected)
                {
                    _tabChoice[key] = id;
                    _scrollTop = true;
                    _navScrollTop = true;
                }
            }
        }

        /// <summary>The path to where you are, then the chosen section (or all of them).</summary>
        private void DrawNavBody(NonsensePage page, Group group, List<Part> parts, string chosen)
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
                if (Simple) DrawRows(one.Section, one.From, one.To);
                else DrawParts(_single);
            }
            else if (Simple)
            {
                // Every section under its own folding header (no nested panels).
                for (int i = 0; i < parts.Count; i++) DrawNormalPart(parts[i]);
            }
            else
            {
                // Every section, each under its own titled line (no collapsing).
                DrawParts(parts);
            }
        }
    }
}
