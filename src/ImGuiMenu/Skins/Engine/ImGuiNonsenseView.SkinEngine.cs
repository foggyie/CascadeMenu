using System;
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
    /// The skin engine (Settings → Dear ImGui → Look → Skin). Every skin draws
    /// the SAME pages, rows and mods; a skin (<see cref="ImGuiSkin"/>) only picks
    /// the palette, the window frame, the panel box and the widget looks.
    ///
    /// Shared pieces, used by every frame:
    ///   MainTabs()        the pages shown as top-level tabs
    ///   SubTabsOf(page)   the page's sub-tabs (groups, or parts)
    ///   DrawSkinControls  search, ⚙ menu, Leave, × (laid out right to left)
    ///   DrawPContent      the scrolling page view: titled panels of rows
    ///
    /// Each skin lives in its own folder, Skins/&lt;Name&gt;/:
    ///   &lt;Name&gt;Skin.cs                       palette, shapes, font, which looks it uses
    ///   ImGuiNonsenseView.&lt;Name&gt;.cs          its window frame (tabs, sub-tabs, controls)
    ///   ImGuiNonsenseView.&lt;Name&gt;.Widgets.cs  its panel box, switch and slider
    /// This folder (Engine) has what they share; the rows are in SkinWidgets.cs.
    ///
    /// The Primordial frame, for example:
    ///   ┌──────────────────────────────────────────────────────────┐
    ///   │ NONSENSE  room · 7/10             [ search ]  ⚙  Leave  × │  top bar
    ///   ├══════════════════════════════════════════════════════════┤  accent line
    ///   │ ▌Jumping      │ ┌ Jumping ─────────┐ ┌ Gravity ───────┐ │
    ///   │  9 options    │ │ ■ Double jump     │ │ □ Weightless   │ │  titled panels
    ///   │ [you        ⋯]│ └───────────────────┘ └────────────────┘ │
    ///   ├══════════════════════════════════════════════════════════┤
    ///   │    ⌂      ✈       ◉       ★       ⚙                      │  bottom tabs
    ///   └──────────────────────────────────────────────────────────┘
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        /// <summary>The skin for this frame (null = the regular Nonsense layout).</summary>
        private ImGuiSkin _sk;

        private ImGuiSkin Sk
        {
            get { return _sk ?? ImGuiSkin.Fallback; }
        }

        // Palette shortcuts (the current skin's colors).
        private Color PBg { get { return Sk.Bg; } }
        private Color PBar { get { return Sk.Bar; } }
        private Color PSide { get { return Sk.Side; } }
        private Color PEdge { get { return Sk.Edge; } }
        private Color PPanel { get { return Sk.PanelBg; } }
        private Color PText { get { return Sk.Text; } }
        private Color PTextDim { get { return Sk.TextDim; } }

        private readonly Dictionary<string, float> _pTabFill = new Dictionary<string, float>();
        private readonly Dictionary<string, float> _pTabHover = new Dictionary<string, float>();
        private readonly Dictionary<string, float> _pSubAnim = new Dictionary<string, float>();
        private readonly Dictionary<string, float> _pPanelHeight = new Dictionary<string, float>();
        private readonly Dictionary<string, float> _pSideScroll = new Dictionary<string, float>();
        private readonly List<NonsensePage> _pMainTabs = new List<NonsensePage>();
        private string _pAnimKey;
        private float _pFade = 1f;
        private float _pSlide;

        private static Color Rgb(int r, int g, int b)
        {
            return new Color(r / 255f, g / 255f, b / 255f, 1f);
        }

        /// <summary>True when a skin (not the regular Nonsense layout) draws the menu.</summary>
        private bool SkinOn
        {
            get { return _sk != null && !Simple; }
        }

        private float PScale
        {
            get { return Mathf.Max(0.75f, ImGui.GetFontSize() / 16f); }
        }

        private static uint U(Color c, float alpha = 1f)
        {
            return ImGuiStyleBuilder.U32(new Color(c.r, c.g, c.b, c.a * alpha * ImGui.GetStyle().Alpha));
        }

        private Color SkAccent
        {
            get { return ImGuiStyleBuilder.Accent(_config); }
        }

        /// <summary>The whole window body in the current skin.</summary>
        private void DrawSkin()
        {
            if (Time.unscaledTime >= _nextInfo)
            {
                _nextInfo = Time.unscaledTime + 0.25f;
                _infoCache = InfoText();
            }
            switch (Sk.Frame)
            {
                case SkinFrame.Astral: DrawAstralFrame(); break;
                case SkinFrame.Neverlose: DrawNeverloseFrame(); break;
                case SkinFrame.Panorama: DrawPanoramaFrame(); break;
                case SkinFrame.Vgui: DrawVguiFrame(); break;
                case SkinFrame.Skeet: DrawSkeetFrame(); break;
                default: DrawPrimordial(); break;
            }
        }


        // -----------------------------------------------------------------
        // Style for every window drawn this frame (menu, popups, confirm,
        // keyboard, player card)
        // -----------------------------------------------------------------
        private int _pColors;
        private int _pVars;

        private void PushPrimordialFrame()
        {
            ImGuiSkin k = Sk;
            Color accent = SkAccent;
            _pColors = 0;
            PushC(ImGuiCol.Text, k.Text);
            PushC(ImGuiCol.TextDisabled, k.TextDim);
            PushC(ImGuiCol.FrameBg, k.FrameBg);
            PushC(ImGuiCol.FrameBgHovered, k.FrameHover);
            PushC(ImGuiCol.FrameBgActive, Color.Lerp(k.FrameHover, Color.white, 0.04f));
            PushC(ImGuiCol.Button, k.Button);
            PushC(ImGuiCol.ButtonHovered, k.ButtonHover);
            PushC(ImGuiCol.ButtonActive, Color.Lerp(k.ButtonHover, Color.white, 0.06f));
            PushC(ImGuiCol.Header, k.Button);
            PushC(ImGuiCol.HeaderHovered, k.ButtonHover);
            PushC(ImGuiCol.HeaderActive, Color.Lerp(k.ButtonHover, Color.white, 0.06f));
            PushC(ImGuiCol.SliderGrab, accent);
            PushC(ImGuiCol.SliderGrabActive, Color.Lerp(accent, Color.white, 0.2f));
            PushC(ImGuiCol.CheckMark, accent);
            PushC(ImGuiCol.Border, k.Border);
            PushC(ImGuiCol.Separator, k.Divider);
            PushC(ImGuiCol.PopupBg, k.Popup);
            PushC(ImGuiCol.ChildBg, new Color(0f, 0f, 0f, 0f));
            PushC(ImGuiCol.ScrollbarBg, new Color(0f, 0f, 0f, 0f));
            PushC(ImGuiCol.ScrollbarGrab, k.ButtonHover);
            PushC(ImGuiCol.WindowBg, new Color(k.Bg.r, k.Bg.g, k.Bg.b, 1f));
            PushC(ImGuiCol.TitleBg, k.Bar.a < 1f ? k.Popup : k.Bar);
            PushC(ImGuiCol.TitleBgActive, k.Bar.a < 1f ? k.Popup : k.Bar);
            PushC(ImGuiCol.TextSelectedBg, new Color(accent.r, accent.g, accent.b, 0.35f));
            _pVars = 0;
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, k.FrameRound); _pVars++;
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, k.PanelRound); _pVars++;
            ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, Mathf.Min(k.FrameRound, 6f)); _pVars++;
            ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, k.Round); _pVars++;
            ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, k.FrameRound); _pVars++;
            ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, k.FrameRound); _pVars++;
            ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, k.Frame == SkinFrame.Vgui || k.Frame == SkinFrame.Panorama || k.Frame == SkinFrame.Skeet ? 1f : 0f); _pVars++;
        }

        private void PopPrimordialFrame()
        {
            ImGui.PopStyleVar(_pVars);
            ImGui.PopStyleColor(_pColors);
            _pVars = 0;
            _pColors = 0;
        }

        private void PushC(ImGuiCol col, Color c)
        {
            ImGui.PushStyleColor(col, ImGuiStyleBuilder.V(c));
            _pColors++;
        }

        // -----------------------------------------------------------------
        // Shared pieces
        // -----------------------------------------------------------------

        /// <summary>The pages shown as top-level tabs.</summary>
        private List<NonsensePage> MainTabs()
        {
            _pMainTabs.Clear();
            for (int i = 0; i < _pages.Count; i++) if (!_pages[i].HiddenFromSidebar) _pMainTabs.Add(_pages[i]);
            return _pMainTabs;
        }

        /// <summary>A page's sub-tabs: "All" + its groups, or the page + its parts.</summary>
        private sealed class SubTabSet
        {
            public string Key;
            public string Chosen;
            public readonly List<string> Ids = new List<string>();
            public readonly List<string> Names = new List<string>();
            public readonly List<string> Descs = new List<string>();

            public int ChosenIndex
            {
                get { int i = Ids.IndexOf(Chosen); return i < 0 ? 0 : i; }
            }
        }

        private readonly SubTabSet _subTabs = new SubTabSet();

        private SubTabSet SubTabsOf(NonsensePage page)
        {
            SubTabSet set = _subTabs;
            set.Ids.Clear();
            set.Names.Clear();
            set.Descs.Clear();
            set.Key = null;
            set.Chosen = null;
            if (page == null) return set;
            PageTree tree = TreeOf(page);
            if (tree.SubTabs)
            {
                set.Key = GroupKey(page);
                set.Ids.Add("all"); set.Names.Add("All"); set.Descs.Add("Everything here");
                for (int g = 0; g < tree.Groups.Count; g++)
                {
                    set.Ids.Add(tree.Groups[g].Id);
                    set.Names.Add(Clean(tree.Groups[g].Name));
                    set.Descs.Add(Describe(tree.Groups[g].Parts));
                }
            }
            else
            {
                set.Key = PartKey(page, null);
                set.Ids.Add("all"); set.Names.Add(Clean(page.Title)); set.Descs.Add(Describe(tree.Parts));
                if (tree.Parts.Count >= 2)
                {
                    for (int p = 0; p < tree.Parts.Count; p++)
                    {
                        set.Ids.Add(tree.Parts[p].Id);
                        set.Names.Add(string.IsNullOrEmpty(tree.Parts[p].Title) ? "Part " + (p + 1) : tree.Parts[p].Title);
                        set.Descs.Add(RowsText(tree.Parts[p].To - tree.Parts[p].From));
                    }
                }
            }
            set.Chosen = Choice(set.Key, set.Ids);
            return set;
        }

        private void PickSubTab(SubTabSet set, int index)
        {
            if (set == null || set.Key == null || index < 0 || index >= set.Ids.Count) return;
            _tabChoice[set.Key] = set.Ids[index];
        }

        private void PickMainTab(NonsensePage page)
        {
            _search = string.Empty;
            Go(page, true);
        }

        /// <summary>Drag this empty area to move the window (PC only).</summary>
        private void SkinDragArea(string id, NVec2 min, NVec2 size)
        {
            if (_host.WorldMode || size.X < 4f || size.Y < 4f) return;
            NVec2 wp = ImGui.GetWindowPos();
            ImGui.SetCursorScreenPos(min);
            ImGui.InvisibleButton(id, size);
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f))
            {
                NVec2 d = ImGui.GetIO().MouseDelta;
                ImGui.SetWindowPos(new NVec2(wp.X + d.X, wp.Y + d.Y));
            }
            if (!string.IsNullOrEmpty(_infoCache)) Tip(TitleText(), _infoCache);
        }

        /// <summary>
        /// Search, ⚙ menu, Leave and × laid out from <paramref name="right"/> inward.
        /// Returns the left edge of the leftmost control.
        /// </summary>
        private float DrawSkinControls(float right, float cy, float searchW, bool leave = true)
        {
            float frame = ImGui.GetFrameHeight();
            float closeW = frame;
            float leaveW = leave ? ImGui.CalcTextSize("Leave").X + ImGui.GetStyle().FramePadding.X * 2f : 0f;
            float x = right - closeW;
            float closeX = x;
            if (leave) x -= 8f + leaveW;
            float leaveX = x;
            x -= 6f + frame;
            float gearX = x;
            float searchX = x;
            if (searchW > 0f)
            {
                x -= 8f + searchW;
                searchX = x;
                ImGui.SetCursorScreenPos(new NVec2(searchX, cy));
                if (_host.WorldMode)
                {
                    if (FieldButton("##search", string.IsNullOrEmpty(_search) ? "Search" : _search, searchW,
                            _kbOpen && _kbTarget == SearchTarget, string.IsNullOrEmpty(_search)))
                        OpenKeyboard(SearchTarget, _search);
                }
                else
                {
                    ImGui.SetNextItemWidth(searchW);
                    ImGui.InputTextWithHint("##search", "Search", ref _search, 64);
                }
            }

            ImGui.SetCursorScreenPos(new NVec2(gearX, cy));
            if (ImGui.Button("##pmenu", new NVec2(frame, frame))) ImGui.OpenPopup("##headermenu");
            IconOnItem(NonsenseIcon.Gear);
            Tip("Menu", "Text size, profiles and settings");
            DrawHeaderMenu();
            DrawNewProfilePopup();

            if (leave)
            {
                ImGui.SetCursorScreenPos(new NVec2(leaveX, cy));
                if (ImGui.Button("Leave##pleave", new NVec2(leaveW, frame))) AskDisconnect();
                Tip("Leave lobby", "Disconnect from this lobby (asks first)");
            }

            ImGui.SetCursorScreenPos(new NVec2(closeX, cy));
            ImGui.PushStyleColor(ImGuiCol.Button, new NVec4(0f, 0f, 0f, 0f));
            ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 0f);
            if (ImGui.Button("##pclose", new NVec2(closeW, frame))) _menu.CloseImGuiMenu();
            IconOnItem(NonsenseIcon.Close);
            ImGui.PopStyleVar();
            ImGui.PopStyleColor();
            Tip("Close the menu");
            return searchX;
        }

        /// <summary>Draws an icon centered on the last item (brighter when hovered).</summary>
        private void IconOnItem(NonsenseIcon icon)
        {
            NVec2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax();
            float size = Mathf.Round(Mathf.Min(max.X - min.X, max.Y - min.Y) * 0.56f);
            var at = new NVec2(Mathf.Round(min.X + (max.X - min.X - size) * 0.5f), Mathf.Round(min.Y + (max.Y - min.Y - size) * 0.5f));
            Icon(ImGui.GetWindowDrawList(), icon, at, size, U(ImGui.IsItemHovered() ? Sk.TextOn : Sk.Text));
        }

        /// <summary>Text drawn with extra space between letters (section labels).</summary>
        private float SpacedText(ImDrawListPtr draw, NVec2 pos, string text, float spacing, uint color, bool draw_ = true)
        {
            float x = pos.X;
            for (int i = 0; i < text.Length; i++)
            {
                string c = text[i].ToString();
                if (draw_) draw.AddText(new NVec2(x, pos.Y), color, c);
                x += ImGui.CalcTextSize(c).X + spacing;
            }
            return x - pos.X - (text.Length > 0 ? spacing : 0f);
        }


        /// <summary>Wheel-scrolls a list that may not fit. Returns the scroll offset.</summary>
        private float SideScroll(string key, float content, NVec2 min, NVec2 max, float step)
        {
            key = key ?? "-";
            float maxScroll = Mathf.Max(0f, content - (max.Y - min.Y));
            float scroll;
            _pSideScroll.TryGetValue(key, out scroll);
            if (maxScroll > 0f && ImGui.IsMouseHoveringRect(min, max))
            {
                float wheel = ImGui.GetIO().MouseWheel;
                if (wheel != 0f) scroll -= wheel * step;
            }
            scroll = Mathf.Clamp(scroll, 0f, maxScroll);
            _pSideScroll[key] = scroll;
            return scroll;
        }

        /// <summary>Soft fades where a list is cut off, so it reads as scrollable.</summary>
        private void SideFades(ImDrawListPtr draw, NVec2 min, NVec2 max, float scroll, float maxScroll, Color bg)
        {
            uint solid = U(bg), clear = U(bg, 0f);
            float fade = 18f * PScale;
            if (scroll > 0.5f)
                draw.AddRectFilledMultiColor(min, new NVec2(max.X - 1f, min.Y + fade), solid, solid, clear, clear);
            if (scroll < maxScroll - 0.5f)
                draw.AddRectFilledMultiColor(new NVec2(min.X, max.Y - fade), new NVec2(max.X - 1f, max.Y), clear, clear, solid, solid);
        }

        private float _pMeHover;

        private float MeCardH(float nameH)
        {
            float s = PScale;
            float avatar = Mathf.Round(Mathf.Max(30f * s, nameH + ImGui.GetFontSize() + 2f * s));
            return avatar + 16f * s;
        }

        /// <summary>
        /// You: avatar with an online dot, name, room status and a ⋯ hint.
        /// Click opens the same menu as Nonsense's "you" card.
        /// </summary>
        private void DrawPMeCard(ImDrawListPtr draw, NVec2 min, NVec2 max, float nameH, float dt)
        {
            float s = PScale;
            float h = max.Y - min.Y;
            float pad = 8f * s;
            float avatar = h - pad * 2f;

            ImGui.SetCursorScreenPos(min);
            if (ImGui.InvisibleButton("##pme", new NVec2(max.X - min.X, h))) ImGui.OpenPopup("##memenu");
            bool hovered = ImGui.IsItemHovered();
            Tip("You", "Settings, appearance, switch menu, profiles");
            DrawMeMenu(LocalName());

            _pMeHover = Mathf.Clamp01(_pMeHover + dt * 8f * (hovered ? 1f : -1f));
            float r = Mathf.Min(8f * s, Sk.Round);
            Color cardBg = Sk.Button.a < 1f ? new Color(0f, 0f, 0f, 0.25f) : Sk.Button;
            draw.AddRectFilled(min, max, U(Color.Lerp(cardBg, Sk.ButtonHover, _pMeHover)), r);
            draw.AddRect(min, max, U(Color.Lerp(Sk.Border, Sk.TextDim, _pMeHover * 0.4f)), r);

            // Avatar + online dot.
            var at = new NVec2(min.X + pad, min.Y + pad);
            VRRig me = LocalRig();
            DrawPortrait("pme", LocalRig, RigColor(me), at, avatar);
            bool online = false;
            try { online = NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom; } catch { }
            float dotR = Mathf.Max(3f, 4f * s);
            var dot = new NVec2(at.X + avatar - dotR * 0.6f, at.Y + avatar - dotR * 0.6f);
            draw.AddCircleFilled(dot, dotR + 2f, U(new Color(cardBg.r, cardBg.g, cardBg.b, 1f)));
            draw.AddCircleFilled(dot, dotR, U(online ? Rgb(76, 201, 110) : Rgb(110, 110, 110)));

            // ⋯ on the right, brightening on hover.
            float dotsX = max.X - pad - 10f * s;
            float midY = min.Y + h * 0.5f;
            uint dc = U(Color.Lerp(PTextDim, PText, _pMeHover));
            for (int i = -1; i <= 1; i++) draw.AddCircleFilled(new NVec2(dotsX + i * 5f * s, midY), Mathf.Max(1.2f, 1.6f * s), dc);

            // Name over status, sized from the real line heights.
            float textX = at.X + avatar + 9f * s;
            float textW = dotsX - 12f * s - textX;
            float lines = nameH + 2f * s + ImGui.GetFontSize();
            float ty = at.Y + (avatar - lines) * 0.5f;
            ImGui.PushFont(_host.FontBold);
            draw.AddText(new NVec2(textX, ty), U(PText), Fit(LocalName(), textW));
            ImGui.PopFont();
            string status = online ? ShortStatus() : "Offline";
            draw.AddText(new NVec2(textX, ty + nameH + 2f * s), U(PTextDim), Fit(status, textW));
        }

        private static string Describe(List<Part> parts)
        {
            int rows = 0;
            for (int i = 0; i < parts.Count; i++) rows += parts[i].To - parts[i].From;
            return RowsText(rows);
        }

        private static string RowsText(int rows)
        {
            return rows + (rows == 1 ? " option" : " options");
        }

        // -----------------------------------------------------------------
        // Content: panels of rows; fades and slides in when the view changes
        // -----------------------------------------------------------------
        private void DrawPContent(NVec2 min, NVec2 size)
        {
            if (size.X < 40f || size.Y < 40f) return;

            // Background effect behind the page (the skin's frame is already drawn).
            DrawBackgroundFxIn(min, size);

            string viewKey = "-";
            if (_current != null)
            {
                string chosenGroup;
                _tabChoice.TryGetValue(GroupKey(_current), out chosenGroup);
                string chosenPart;
                _tabChoice.TryGetValue(PartKey(_current, null), out chosenPart);
                viewKey = KeyOf(_current) + "|" + chosenGroup + "|" + chosenPart + "|" + (string.IsNullOrEmpty(_search) ? "" : "search");
            }
            if (viewKey != _pAnimKey)
            {
                _pAnimKey = viewKey;
                _pFade = 0f;
                _pSlide = 20f;
            }
            float dt = Mathf.Max(ImGui.GetIO().DeltaTime, 0.0001f);
            _pFade = Mathf.Min(1f, _pFade + dt * 4f);
            _pSlide = Mathf.Max(0f, _pSlide - dt * 160f);

            ImGui.SetCursorScreenPos(min);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(2f, 2f));
            ImGui.BeginChild("##pcontent", size, ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollWithMouse);
            ImGui.PopStyleVar();
            _viewTop = ImGui.GetWindowPos().Y;
            _viewHeight = ImGui.GetWindowHeight();
            if (_scrollTop)
            {
                ImGui.SetScrollY(0f);
                _scrollTop = false;
                _scrollTarget = 0f;
                _scrollLastSet = 0f;
            }
            else
            {
                PageWheel();
                PointerScroll(true);
            }
            float contentWidth = ImGui.GetContentRegionAvail().X;
            if (Mathf.Abs(contentWidth - _measuredWidth) > 1f)
            {
                _measuredWidth = contentWidth;
                _rowHeights.Clear();
            }

            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * _pFade);
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + _pSlide);
            if (!string.IsNullOrEmpty(_search) && _search.Trim().Length > 0) DrawSearch(_search.Trim());
            else if (_current != null) DrawPPage(_current);
            else ImGui.TextDisabled("No pages yet.");
            ImGui.PopStyleVar();

            DragScroll(ref _dragScrolling);
            ImGui.EndChild();
        }

        /// <summary>A page: sub-tab picked by the frame, parts as panels.</summary>
        private void DrawPPage(NonsensePage page)
        {
            if (page.HiddenFromSidebar)
            {
                if (ImGui.ArrowButton("##ppageback", ImGuiDir.Left)) Back();
                Tip("Back", "Go back to the previous page");
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                ImGui.PushFont(_host.FontBold);
                ImGui.TextUnformatted(Clean(page.Title));
                ImGui.PopFont();
                ImGui.Dummy(new NVec2(1f, 4f));
            }
            else
            {
                // Starred mods as quick switches on top of every main page (only once you star one).
                List<NonsenseMenu.Mods.Core.Mod> favorites = Favorites.Mods();
                if (favorites.Count > 0)
                {
                    DrawFavoriteChips(favorites);
                    ImGui.Dummy(new NVec2(1f, 6f));
                }
            }

            PageTree tree = TreeOf(page);
            ImGui.PushID(KeyOf(page));
            List<Part> parts;
            if (tree.SubTabs)
            {
                var ids = new List<string> { "all" };
                for (int g = 0; g < tree.Groups.Count; g++) ids.Add(tree.Groups[g].Id);
                string chosen = Choice(GroupKey(page), ids);
                Group group = tree.Groups.Find(g => g.Id == chosen);
                if (group != null) parts = group.Parts;
                else
                {
                    parts = new List<Part>();
                    for (int g = 0; g < tree.Groups.Count; g++) parts.AddRange(tree.Groups[g].Parts);
                }
            }
            else
            {
                parts = tree.Parts;
                var ids = new List<string> { "all" };
                for (int p = 0; p < parts.Count; p++) ids.Add(parts[p].Id);
                string chosen = Choice(PartKey(page, null), ids);
                Part one = parts.Find(p => p.Id == chosen);
                if (one != null) parts = new List<Part> { one };
            }
            DrawPPanels(parts);
            ImGui.PopID();
        }

        /// <summary>Two columns of panels on wide windows, balanced by size.</summary>
        private void DrawPPanels(List<Part> parts)
        {
            bool two = parts.Count >= 2 && ImGui.GetContentRegionAvail().X >= 560f;
            if (!two)
            {
                for (int i = 0; i < parts.Count; i++) DrawPPanel(parts[i]);
                return;
            }
            _left.Clear();
            _right.Clear();
            int lw = 0, rw = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                int weight = Mathf.Min(parts[i].To - parts[i].From, 30) + 3;
                if (lw <= rw) { _left.Add(parts[i]); lw += weight; }
                else { _right.Add(parts[i]); rw += weight; }
            }
            Part[] left = _left.ToArray(), right = _right.ToArray();
            ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new NVec2(Sk.Frame == SkinFrame.Panorama ? 14f * PScale : 6f * PScale, 0f));
            bool table = ImGui.BeginTable("##ppanels", 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings);
            ImGui.PopStyleVar();
            if (!table) return;
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            for (int n = 0; n < left.Length; n++) DrawPPanel(left[n]);
            ImGui.TableSetColumnIndex(1);
            for (int n = 0; n < right.Length; n++) DrawPPanel(right[n]);
            ImGui.EndTable();
        }

        /// <summary>
        /// One part as a panel, boxed the skin's way. The box is drawn on the
        /// PARENT window's draw list (behind the panel's child window) with last
        /// frame's height (one frame behind, unnoticeable).
        /// </summary>
        private void DrawPPanel(Part part)
        {
            float s = PScale;
            ImGuiSkin k = Sk;
            string title = string.IsNullOrEmpty(part.Title) ? (part.Section != null ? Clean(part.Section.Title) : string.Empty) : part.Title;
            Color accent = SkAccent;

            ImGui.PushID(part.Index);
            string hkey = (_current != null ? KeyOf(_current) : "-") + "|" + part.Index;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec2 p = ImGui.GetCursorScreenPos();
            float width = ImGui.GetContentRegionAvail().X;

            // Where the box starts (some skins put the title above it) and where rows start inside.
            float boxTop = 0f, rowsTop, padX = 12f * s, padY = 8f * s;
            ImGui.PushFont(_host.FontBold);
            float boldH = ImGui.GetFontSize();
            ImGui.PopFont();
            switch (k.Panel)
            {
                case SkinPanel.Centered: rowsTop = Mathf.Round(30f * s) + 8f * s; break;
                case SkinPanel.LabelAbove: boxTop = boldH + 8f * s; rowsTop = boxTop + 6f * s; padX = 14f * s; break;
                case SkinPanel.Bare: rowsTop = boldH * 1.3f + 10f * s; padX = 2f; padY = 0f; break;
                case SkinPanel.GroupBox: boxTop = ImGui.GetFontSize() * 0.5f; rowsTop = boxTop + 12f * s; padX = 12f * s; break;
                case SkinPanel.Skeet: boxTop = boldH * 0.5f; rowsTop = boxTop + 14f * s; padX = 17f * s; break;
                default: rowsTop = Mathf.Round(30f * s) + 8f * s; break;
            }

            float height;
            if (!_pPanelHeight.TryGetValue(hkey, out height)) height = rowsTop + 40f * s;
            var bmin = new NVec2(p.X, p.Y + boxTop);
            var pmax = new NVec2(p.X + width, p.Y + height);
            // Each skin draws its own box (Skins/<Name>/): the rows inside are shared.
            switch (k.Panel)
            {
                case SkinPanel.Centered: AstralPanel(draw, p, bmin, pmax, width, title, boldH); break;
                case SkinPanel.LabelAbove: NeverlosePanel(draw, p, bmin, pmax, width, title, boldH); break;
                case SkinPanel.Bare: PanoramaPanel(draw, p, bmin, pmax, width, title, boldH); break;
                case SkinPanel.GroupBox: VguiPanel(draw, p, bmin, pmax, width, title, boldH); break;
                case SkinPanel.Skeet: SkeetPanel(draw, p, bmin, pmax, width, title, boldH); break;
                default: PrimordialPanel(draw, p, bmin, pmax, width, title, boldH); break;
            }

            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(padX, padY));
            ImGui.BeginChild("##ppanel", new NVec2(width, 0f),
                ImGuiChildFlags.AutoResizeY | ImGuiChildFlags.AlwaysUseWindowPadding,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
            ImGui.PopStyleVar();
            ImGui.SetCursorPosY(rowsTop);
            // Settings-list skins get taller rows (the dividers sit between them).
            NVec2 spacing = ImGui.GetStyle().ItemSpacing;
            bool roomy = k.ControlRight;
            if (roomy) ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new NVec2(spacing.X, (k.Panel == SkinPanel.Bare ? 16f : 13f) * s));
            bool wasInCard = _inCard;
            _inCard = true;
            DrawRows(part.Section, part.From, part.To);
            _inCard = wasInCard;
            if (roomy) ImGui.PopStyleVar();
            ImGui.Dummy(new NVec2(1f, k.Panel == SkinPanel.GroupBox ? 4f * s : k.Panel == SkinPanel.Skeet ? 6f * s : 0f));
            ImGui.EndChild();
            _pPanelHeight[hkey] = ImGui.GetItemRectSize().Y;
            ImGui.Dummy(new NVec2(1f, (k.Panel == SkinPanel.Bare ? 18f : k.Panel == SkinPanel.GroupBox || k.Panel == SkinPanel.Skeet ? 14f : 10f) * s));
            ImGui.PopID();
        }

        /// <summary>Sub-tabs as a dropdown (when tabs don't fit). Returns the right edge.</summary>
        private float SubTabCombo(SubTabSet set, float x, float y, float w)
        {
            w = Mathf.Max(80f, w);
            ImGui.SetCursorScreenPos(new NVec2(x, y));
            ImGui.SetNextItemWidth(w);
            if (ImGui.BeginCombo("##subcombo", set.Names[set.ChosenIndex]))
            {
                for (int i = 0; i < set.Ids.Count; i++)
                    if (ImGui.Selectable(set.Names[i] + "##sc" + i, set.Ids[i] == set.Chosen)) PickSubTab(set, i);
                ImGui.EndCombo();
            }
            return x + w;
        }

        /// <summary>Eases a 0..1 value in a dictionary toward on/off.</summary>
        private static float Anim(Dictionary<string, float> store, string key, bool on, float speed, float dt)
        {
            float v;
            store.TryGetValue(key, out v);
            v = Mathf.Clamp01(v + dt * speed * (on ? 1f : -1f));
            store[key] = v;
            return v;
        }
    }
}
