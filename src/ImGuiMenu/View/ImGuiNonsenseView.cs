using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// The Nonsense menu drawn with Dear ImGui, in the classic ImGui layout:
    /// a title bar, an info line, native tabs, then each page as plain ImGui
    /// widgets (control on the left, label on the right), sections split by
    /// separator headings and player lists as expandable tree nodes.
    ///
    /// It renders the same pages MenuApp builds for the Nonsense window, so
    /// every mod and setting is available without duplicated menu code.
    /// Scrolling: mouse wheel, right stick in VR, or click-and-drag on any
    /// empty part of the page.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private static readonly Regex RichText = new Regex("<[^>]+>", RegexOptions.Compiled);

        private readonly ImGuiHost _host;
        private readonly NonsenseMenuBehaviour _menu;
        private readonly MenuConfig _config;

        private List<NonsensePage> _pages = new List<NonsensePage>();
        private NonsensePage _current;   // what the content area shows
        private NonsensePage _tabPage;   // which top-level tab is selected
        private int _forceTabFrames;    // frames left to push SetSelected onto _tabPage
        private readonly List<NonsensePage> _history = new List<NonsensePage>();
        private string _search = string.Empty;
        private bool _scrollTop;

        private bool _dragScrolling;
        private bool _dragTabs;
        private int _appliedSize = -1;
        private readonly Dictionary<NonsenseRow, string> _textEdits = new Dictionary<NonsenseRow, string>();
        private readonly Dictionary<NonsenseRow, float> _rowHeights = new Dictionary<NonsenseRow, float>();
        private static readonly Dictionary<NonsenseRow, string> IdCache = new Dictionary<NonsenseRow, string>();
        private static readonly Dictionary<string, string> CleanCache = new Dictionary<string, string>();


        private readonly List<ImGuiToastItem> _toasts = new List<ImGuiToastItem>();

        private bool _confirmPending;
        private string _confirmTitle, _confirmMessage, _confirmText;
        private Action _confirmAction;

        internal ImGuiNonsenseView(ImGuiHost host, NonsenseMenuBehaviour menu, MenuConfig config)
        {
            _host = host;
            _menu = menu;
            _config = config;
        }

        private bool Classic
        {
            get { return _config == null || _config.ImGuiColorMode.Value == 2; }
        }

        // -----------------------------------------------------------------
        // Pages
        // -----------------------------------------------------------------
        private static string KeyOf(NonsensePage page)
        {
            if (page == null) return string.Empty;
            string tag = page.Tag as string;
            return !string.IsNullOrEmpty(tag) ? tag : page.Title;
        }

        private static bool Same(NonsensePage a, NonsensePage b)
        {
            return a != null && b != null && (a == b || KeyOf(a) == KeyOf(b));
        }

        private bool _rebuildPending;
        private float _nextRebuild;

        /// <summary>
        /// Asks for fresh pages. Rebuilding builds every page, so requests are
        /// batched: at most one rebuild every 0.75 s (live values update anyway).
        /// </summary>
        internal void Rebuild()
        {
            _rebuildPending = true;
        }

        private readonly NonsenseMenu.Mods.Player.PlayerListWatcher _players = new NonsenseMenu.Mods.Player.PlayerListWatcher();

        /// <summary>
        /// Rebuilds only the Players page, and only for newcomers who stayed a
        /// couple of seconds (or a new room). Leavers vanish on their own.
        /// </summary>
        private void TickPlayers()
        {
            if (_current == null || (_current.Tag as string) != NonsenseMenu.Mods.Player.PlayerActions.PlayersTag) return;
            if (!_players.ShouldRebuild()) return;
            NonsensePage fresh;
            try
            {
                fresh = NonsenseMenu.Mods.Player.PlayerActions.BuildPlayersPage(_menu);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Dear ImGui player list refresh failed: " + exception.Message);
                _players.MarkBuilt();
                return;
            }
            for (int i = 0; i < _pages.Count; i++)
            {
                if (KeyOf(_pages[i]) == KeyOf(fresh)) { _trees.Remove(_pages[i]); _pages[i] = fresh; }
            }
            if (Same(_tabPage, fresh)) _tabPage = fresh;
            _current = fresh; // same page, same scroll; open player entries stay open (same IDs)
            _players.MarkBuilt();
        }

        private void TickRebuild()
        {
            if (!_rebuildPending || Time.unscaledTime < _nextRebuild) return;
            RebuildNow();
        }

        internal void RebuildNow()
        {
            _players.MarkBuilt();
            _rebuildPending = false;
            _nextRebuild = Time.unscaledTime + 0.2f; // fast enough that pagers feel instant
            string key = _current != null ? KeyOf(_current) : (_config != null ? _config.LastPageTag.Value : null);
            string title = _current != null ? _current.Title : (_config != null ? _config.LastPageTitle.Value : null);
            string tabKey = _tabPage != null ? KeyOf(_tabPage) : null;
            NonsensePage keep = _current;

            try
            {
                _pages = _menu.BuildPagesForImGui() ?? new List<NonsensePage>();
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Dear ImGui could not build pages: " + exception);
                _pages = new List<NonsensePage>();
            }

            NonsensePage found = Find(key, title);
            if (found != null) _current = found;
            else if (keep != null && keep.HiddenFromSidebar) _current = keep; // mod settings, player page...
            else _current = FirstVisible();

            NonsensePage tab = _current != null && !_current.HiddenFromSidebar ? _current : Find(tabKey, null);
            SelectTab(tab ?? FirstVisible());
            _textEdits.Clear();
            _rowHeights.Clear();
            _trees.Clear();
            IdCache.Clear();
        }

        private NonsensePage Find(string tag, string title)
        {
            if (!string.IsNullOrEmpty(tag))
            {
                for (int i = 0; i < _pages.Count; i++)
                {
                    if (KeyOf(_pages[i]) == tag) return _pages[i];
                }
            }
            if (!string.IsNullOrEmpty(title))
            {
                for (int i = 0; i < _pages.Count; i++)
                {
                    if (_pages[i].Title == title) return _pages[i];
                }
            }
            return null;
        }

        private NonsensePage FirstVisible()
        {
            for (int i = 0; i < _pages.Count; i++)
            {
                if (!_pages[i].HiddenFromSidebar) return _pages[i];
            }
            return _pages.Count > 0 ? _pages[0] : null;
        }

        private void SelectTab(NonsensePage page)
        {
            if (page == null || page.HiddenFromSidebar) return;
            if (!Same(page, _tabPage)) _forceTabFrames = 3;
            _tabPage = page;
        }

        internal void ShowPage(NonsensePage page)
        {
            if (page == null) return;
            string key = KeyOf(page);
            bool replaced = false;
            for (int i = 0; i < _pages.Count; i++)
            {
                if (KeyOf(_pages[i]) == key)
                {
                    _pages[i] = page;
                    replaced = true;
                    break;
                }
            }
            if (!replaced) _pages.Add(page);
            Go(page, true);
        }

        internal void Navigate(string tag, string title)
        {
            NonsensePage page = Find(tag, title);
            if (page != null) Go(page, true);
        }

        internal void Back()
        {
            if (_history.Count == 0) return;
            NonsensePage previous = _history[_history.Count - 1];
            _history.RemoveAt(_history.Count - 1);
            NonsensePage fresh = Find(KeyOf(previous), previous.Title) ?? previous;
            Go(fresh, false);
        }

        private void Go(NonsensePage page, bool record)
        {
            if (page == null) return;
            if (record && _current != null && !Same(_current, page))
            {
                _history.Add(_current);
                if (_history.Count > 24) _history.RemoveAt(0);
            }
            _current = page;
            SelectTab(page);
            _scrollTop = true;            _textEdits.Clear();
            try { _menu.NotifyPageChanged(page); } catch { }
        }

        internal void SaveLastPage()
        {
            if (_current == null) return;
            try { _menu.NotifyPageChanged(_current); } catch { }
        }

        internal void Toast(string title, string message)
        {
            ImGuiToasts.Add(_toasts, title, message);
        }

        internal void Confirm(string title, string message, string confirmText, Action onConfirm)
        {
            _confirmTitle = title ?? "Are you sure?";
            _confirmMessage = message ?? string.Empty;
            _confirmText = string.IsNullOrEmpty(confirmText) ? "Confirm" : confirmText;
            _confirmAction = onConfirm;
            _confirmPending = true;
        }

        // -----------------------------------------------------------------
        // Frame
        // -----------------------------------------------------------------
        internal void Draw(int width, int height)
        {
            bool world = _host.WorldMode;
            if (!world) _vrDockLeft = float.MaxValue;
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                _rowPress = null; // a new press: the row under it claims it again
                if (ImGui.IsAnyItemHovered()) NonsenseMenu.Menu.MenuEvents.RaiseClicked();   // menu sounds
            }
            ImGuiWindowFlags flags = ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoScrollbar |
                                     ImGuiWindowFlags.NoScrollWithMouse;
            // A skin (Primordial, Astral, Neverlose, Panorama, VGUI, Skeet) draws its own frame instead of the title bar.
            _sk = ImGuiSkin.For(_config);
            if (SkinOn) flags |= ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoBackground;
            if (world)
            {
                ImGui.SetNextWindowPos(NVec2.Zero, ImGuiCond.Always);
                ImGui.SetNextWindowSize(new NVec2(width, height), ImGuiCond.Always);
                flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoBringToFrontOnFocus;
            }
            else
            {
                // Window size preset (Settings → Dear ImGui → Window size), applied when it changes.
                int preset = _config != null ? _config.ImGuiWindowSize.Value : 1;

                if (ImGuiBridge.ResetWindow)
                {
                    ImGuiBridge.ResetWindow = false;
                    _appliedSize = -2; // re-apply the size preset, centered
                }

                // First frame: reopen exactly where and how big you left it.
                if (_appliedSize == -1 && _config != null && _config.ImGuiRemember.Value)
                {
                    float[] saved = ParseRect(_config.ImGuiWindowRect.Value);
                    if (saved != null)
                    {
                        _appliedSize = preset;
                        float w = Mathf.Clamp(saved[2], 300f, width);
                        float h = Mathf.Clamp(saved[3], 200f, height);
                        float x = Mathf.Clamp(saved[0], 0f, Mathf.Max(0f, width - 80f));
                        float y = Mathf.Clamp(saved[1], 0f, Mathf.Max(0f, height - 40f));
                        ImGui.SetNextWindowSize(new NVec2(w, h), ImGuiCond.Always);
                        ImGui.SetNextWindowPos(new NVec2(x, y), ImGuiCond.Always);
                    }
                }

                if (preset != _appliedSize)
                {
                    _appliedSize = preset;
                    NVec2 size = preset == 0 ? new NVec2(560f, 400f)
                        : preset == 2 ? new NVec2(1040f, 720f)
                        : preset == 3 ? new NVec2(width - 16f, height - 16f)
                        : new NVec2(760f, 540f);
                    size = new NVec2(Mathf.Min(size.X, width - 16f), Mathf.Min(size.Y, height - 16f));
                    ImGui.SetNextWindowSize(size, ImGuiCond.Always);
                    ImGui.SetNextWindowPos(new NVec2(width * 0.5f, height * 0.5f), ImGuiCond.Always, new NVec2(0.5f, 0.5f));
                }
                ApplyOpenPlacement(width, height);
                ImGui.SetNextWindowSizeConstraints(
                    new NVec2(Mathf.Min(420f, width), Mathf.Min(300f, height)), new NVec2(width, height));
            }

            bool open = true;
            _tooltips = _config == null || _config.ImGuiTooltips.Value;
            _tipAccent = ImGuiStyleBuilder.Accent(_config);
            _tipBold = _host.FontBold;
            TickFps();
            TrackTabInput();
            TickRebuild();
            TickPlayers();
            // Primordial skin: its palette and shapes for every window this frame
            // (menu, popups, confirm, keyboard, player card).
            bool primordialFrame = SkinOn;
            if (primordialFrame) PushPrimordialFrame();
            int bgMode = _config != null ? _config.ImGuiBackground.Value : 0;
            _glass = bgMode == 2 && !world ? ImGuiGlass.Screen(_config != null ? _config.ImGuiGlassBlur.Value : 0.6f) : null;
            int bgColors = PushBackgroundColors(bgMode);
            float openAlpha = OpenAlpha;
            if (openAlpha < 0.999f) ImGui.PushStyleVar(ImGuiStyleVar.Alpha, openAlpha);
            bool shown = ImGui.Begin(TitleText() + "###nonsense_main", ref open, flags);
            if (shown && !world) RememberOpenPos();
            if (bgColors > 0) ImGui.PopStyleColor(1); // WindowBg; ChildBg stays until End
            if (shown)
            {
                DrawBackdrop(bgMode);
                DrawBackgroundFx();
                if (!world) RememberWindow();
                if (SkinOn)
                {
                    DrawSkin();
                }
                else
                {
                bool simple = Simple;
                if (simple)
                {
                    // Normal ImGui: a slim search + Disconnect bar above the tabs.
                    DrawSimpleBar();
                }
                else if (CleanHeader)
                {
                    DrawCleanHeader();
                }
                else
                {
                    DrawInfoLine();
                    DrawToolbar();
                }
                // Normal ImGui: native tabs across the top, like a classic ImGui tool.
                int tabs = simple ? 0 : _config != null ? _config.ImGuiTabs.Value : 1;
                float stripHeight = ImGui.GetFrameHeight() + ImGui.GetStyle().ScrollbarSize + 6f;

                if (tabs == 1)
                {
                    float sidebar = _config != null ? _config.ImGuiSidebarWidth.Value : 190f;
                    float side = Mathf.Clamp(sidebar, 120f, Mathf.Max(120f, ImGui.GetContentRegionAvail().X * 0.5f));
                    // Sidebar: pages on top, your card at the bottom.
                    ImGui.BeginGroup();
                    float cardSpace = MeCardHeight + ImGui.GetStyle().ItemSpacing.Y;
                    ImGui.BeginChild("##tabs", new NVec2(side, -cardSpace), ImGuiChildFlags.Borders, ImGuiWindowFlags.None);
                    DrawSidebar();
                    PointerScroll(false);
                    DragScroll(ref _dragTabs);
                    ImGui.EndChild();
                    DrawMeCard(side);
                    ImGui.EndGroup();
                    ImGui.SameLine(0f, 10f);
                    DrawContent(NVec2.Zero);
                }
                else if (tabs == 2)
                {
                    DrawContent(new NVec2(0f, -(stripHeight + ImGui.GetStyle().ItemSpacing.Y)));
                    // In VR, stop short of the Floating/Wrist switch in the bottom-right corner.
                    float stripW = _vrDockLeft < float.MaxValue
                        ? Mathf.Max(60f, _vrDockLeft - 8f - ImGui.GetCursorScreenPos().X)
                        : 0f;
                    ImGui.BeginChild("##tabs", new NVec2(stripW, stripHeight), ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar);
                    DrawTabButtons(false);
                    ImGui.EndChild();
                }
                else if (tabs == 3)
                {
                    DrawTabRows();
                    ImGui.Separator();
                    DrawContent(NVec2.Zero);
                }
                else
                {
                    DrawTabBar();
                    DrawContent(NVec2.Zero);
                }
                if (!simple) DrawAccentLine();
                }
            }
            ImGui.End();
            if (bgColors > 1) ImGui.PopStyleColor(bgColors - 1);
            if (openAlpha < 0.999f) ImGui.PopStyleVar();

            if (world) DrawVrDock(width, height);
            if (world && _kbOpen && !_host.SeparateKeyboard) DrawKeyboard(width, height);
            DrawToasts(width, height);
            DrawPlayerCard(width, height);
            DrawConfirm();
            if (primordialFrame) PopPrimordialFrame();
            PrunePortraits();
            RunDeferred();

            if (!open) _menu.CloseImGuiMenu();
        }

        /// <summary>"Nonsense | v1.3.0 | 2026-11-24 07:25:50 AM" + search, back, recenter.</summary>
        private void DrawInfoLine()
        {
            float left = ImGui.GetCursorPosX();
            float right = left + ImGui.GetContentRegionAvail().X;
            ImGuiStylePtr style = ImGui.GetStyle();
            float button = ImGui.GetFrameHeight();
            float small = ImGui.CalcTextSize("A+").X + style.FramePadding.X * 2f;
            float searchW = Mathf.Clamp(ImGui.GetContentRegionAvail().X * 0.26f, 110f, 240f);
            bool world = _host.WorldMode;
            float disconnectW = ImGui.CalcTextSize("Disconnect").X + style.FramePadding.X * 2f;
            float rightWidth = searchW + 2f * (small + style.ItemSpacing.X) +
                               disconnectW + style.ItemSpacing.X +
                               (_history.Count > 0 ? button + style.ItemSpacing.X : 0f) +
                               (world ? 2f * (button + style.ItemSpacing.X) : 0f);

            if (Time.unscaledTime >= _nextInfo)
            {
                _nextInfo = Time.unscaledTime + 0.25f;
                _infoCache = InfoText();
            }
            string info = _infoCache ?? string.Empty;
            bool hasInfo = info.Length > 0;
            if (hasInfo)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(info);
            }
            // Long info line: put the controls on their own row instead of overlapping.
            float infoW = hasInfo ? ImGui.CalcTextSize(info).X : 0f;
            if (hasInfo && infoW + rightWidth + 16f <= right - left) ImGui.SameLine(right - rightWidth);
            else if (hasInfo) ImGui.SetCursorPosX(Mathf.Max(left, right - rightWidth));
            else ImGui.SetCursorPosX(Mathf.Max(left, right - rightWidth));

            if (_history.Count > 0)
            {
                if (ImGui.ArrowButton("##back", ImGuiDir.Left)) Back();
                Tip("Back", "Go to the page you were on before");
                Tip("Back");
                ImGui.SameLine();
            }

            // Menu size: text and widgets smaller / bigger.
            if (ImGui.Button("A-##smaller")) ChangeScale(-0.1f);
            Tip("Smaller text", "Make the menu text and buttons smaller");
            Tip("Make the menu smaller");
            ImGui.SameLine();
            if (ImGui.Button("A+##bigger")) ChangeScale(0.1f);
            Tip("Bigger text", "Make the menu text and buttons bigger");
            Tip("Make the menu bigger");
            ImGui.SameLine();

            if (world)
            {
                if (ImGui.Button("◎##recenter", new NVec2(button, button))) _host.RecenterAndForget();
                Tip("Recenter", "Bring the menu back in front of you");
                Tip("Bring the panel in front of you");
                ImGui.SameLine();
                if (ImGui.Button("⌨##kb", new NVec2(button, button))) OpenKeyboard(SearchTarget, _search);
                Tip("Keyboard", "Type a search with the on-screen keyboard");
                Tip("On-screen keyboard");
                ImGui.SameLine();
                // In VR the search box is typed with the on-screen keyboard.
                if (FieldButton("##search", string.IsNullOrEmpty(_search) ? "Search" : _search, searchW,
                        _kbOpen && _kbTarget == SearchTarget, string.IsNullOrEmpty(_search)))
                {
                    OpenKeyboard(SearchTarget, _search);
                }
            }
            else
            {
                ImGui.SetNextItemWidth(searchW);
                ImGui.InputTextWithHint("##search", "Search", ref _search, 64);
            }
            Tip("Search every page for a mod or setting");

            // Disconnect (same as the macOS window): asks first; holding grip skips the question.
            ImGui.SameLine();
            if (ImGui.Button("Disconnect##leave", new NVec2(disconnectW, 0f))) AskDisconnect();
            Tip("Disconnect", "Leave this lobby (hold grip while pressing to skip the question)");
        }

        /// <summary>Normal ImGui: search every page, and leave the lobby.</summary>
        private void DrawSimpleBar()
        {
            ImGuiStylePtr style = ImGui.GetStyle();
            float button = ImGui.GetFrameHeight();
            bool world = _host.WorldMode;
            float disconnectW = ImGui.CalcTextSize("Disconnect").X + style.FramePadding.X * 2f;
            float searchW = ImGui.GetContentRegionAvail().X - disconnectW - style.ItemSpacing.X -
                            (world ? button + style.ItemSpacing.X : 0f);
            searchW = Mathf.Max(80f, searchW);
            if (world)
            {
                if (ImGui.Button("⌨##kbsimple", new NVec2(button, button))) OpenKeyboard(SearchTarget, _search);
                Tip("Keyboard", "Type a search with the on-screen keyboard");
                ImGui.SameLine();
                if (FieldButton("##searchsimple", string.IsNullOrEmpty(_search) ? "Search mods and settings" : _search, searchW,
                        _kbOpen && _kbTarget == SearchTarget, string.IsNullOrEmpty(_search)))
                {
                    OpenKeyboard(SearchTarget, _search);
                }
            }
            else
            {
                ImGui.SetNextItemWidth(searchW);
                ImGui.InputTextWithHint("##searchsimple", "Search mods and settings", ref _search, 64);
            }
            Tip("Search", "Search every page for a mod or setting");
            ImGui.SameLine();
            if (ImGui.Button("Disconnect##leavesimple", new NVec2(disconnectW, 0f))) AskDisconnect();
            Tip("Disconnect", "Leave this lobby (hold grip while pressing to skip the question)");
        }

        private void AskDisconnect()
        {
            NetworkSystem system = NetworkSystem.Instance;
            if (system == null || !system.InRoom)
            {
                Toast("Disconnect", "You are not in a lobby");
                return;
            }
            ControllerInputPoller poller = ControllerInputPoller.instance;
            bool gripHeld = poller != null &&
                (poller.leftControllerGripFloat > 0.65f || poller.rightControllerGripFloat > 0.65f);
            if (gripHeld)
            {
                Disconnect();
                return;
            }
            Confirm("Disconnect from lobby?", "Are you sure you want to disconnect?", "Yes, disconnect", Disconnect);
        }

        private static void Disconnect()
        {
            NetworkSystem system = NetworkSystem.Instance;
            if (system != null) system.ReturnToSinglePlayer();
        }

        // Info line items (Settings → Dear ImGui → Info line).
        internal const int InfoName = 1, InfoRoom = 2, InfoPlayers = 4, InfoPing = 8, InfoFps = 16,
            InfoRegion = 32, InfoTime = 64, InfoDate = 128, InfoVersion = 256, InfoMaster = 512;

        private float _nextInfo;
        private string _infoCache;
        private float _fpsTime;
        private int _fpsFrames;
        private float _fps;

        private void TickFps()
        {
            _fpsTime += Time.unscaledDeltaTime;
            _fpsFrames++;
            if (_fpsTime < 0.5f) return;
            _fps = _fpsFrames / _fpsTime;
            _fpsTime = 0f;
            _fpsFrames = 0;
        }

        private string TitleText()
        {
            string title = _config != null ? _config.ImGuiTitle.Value : null;
            return string.IsNullOrEmpty(title) || title.Trim().Length == 0 ? MenuBrand.Name : MenuBrand.Rename(title.Trim().Replace("#", string.Empty));
        }

        /// <summary>"NAME | Room: ABCD (us) | 7/10 players | 80 ms | 90 FPS | 3:04:12 PM | v1.3.0".</summary>
        private string InfoText()
        {
            int items = _config != null ? _config.ImGuiInfoItems.Value : 0x17F;
            if (items == 0) return string.Empty;
            var parts = new List<string>(8);
            if ((items & InfoName) != 0) parts.Add(PlayerName());

            NetworkSystem network = null;
            try { network = NetworkSystem.Instance; } catch { }
            bool inRoom = network != null && network.InRoom;
            if ((items & (InfoRoom | InfoRegion)) != 0)
            {
                if (!inRoom) parts.Add("Not in a room");
                else
                {
                    string room = (items & InfoRoom) != 0 ? "Room: " + (network.RoomName ?? "?") : "Room";
                    if ((items & InfoRegion) != 0 && !string.IsNullOrEmpty(network.CurrentRegion)) room += " (" + network.CurrentRegion + ")";
                    parts.Add(room);
                }
            }
            if ((items & InfoPlayers) != 0 && inRoom)
            {
                int max = 0;
                try { if (network.CurrentRoom != null) max = network.CurrentRoom.MaxPlayers; } catch { }
                parts.Add("Players: " + network.RoomPlayerCount + (max > 0 ? "/" + max : string.Empty));
            }
            if ((items & InfoMaster) != 0 && inRoom)
            {
                bool master = false;
                try { master = network.IsMasterClient; } catch { }
                parts.Add(master ? "Master: you" : "Master: other");
            }
            if ((items & InfoPing) != 0 && inRoom)
            {
                int ping = -1;
                try { ping = Photon.Pun.PhotonNetwork.GetPing(); } catch { }
                if (ping >= 0) parts.Add("Ping: " + ping + " ms");
            }
            if ((items & InfoFps) != 0) parts.Add("FPS: " + Mathf.RoundToInt(_fps));
            if ((items & (InfoTime | InfoDate)) != 0)
            {
                bool clock24 = _config != null && _config.ImGui24h.Value;
                string format = ((items & InfoDate) != 0 ? "yyyy-MM-dd " : string.Empty) +
                                ((items & InfoTime) != 0 ? (clock24 ? "HH:mm:ss" : "h:mm:ss tt") : string.Empty);
                parts.Add(DateTime.Now.ToString(format.Trim(), CultureInfo.InvariantCulture));
            }
            if ((items & InfoVersion) != 0) parts.Add(PluginInfo.DisplayVersion);
            return string.Join(" | ", parts.ToArray());
        }

        /// <summary>Saves the PC window's spot and size once you let go of the mouse.</summary>
        private void RememberWindow()
        {
            if (_config == null || !_config.ImGuiRemember.Value || ImGui.IsWindowCollapsed()) return;
            if (ImGui.IsMouseDown(ImGuiMouseButton.Left)) return;
            NVec2 pos = ImGui.GetWindowPos();
            NVec2 size = ImGui.GetWindowSize();
            string rect = Mathf.RoundToInt(pos.X) + "," + Mathf.RoundToInt(pos.Y) + "," +
                          Mathf.RoundToInt(size.X) + "," + Mathf.RoundToInt(size.Y);
            if (rect != _config.ImGuiWindowRect.Value) _config.ImGuiWindowRect.Value = rect;
        }

        private static float[] ParseRect(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string[] bits = text.Split(',');
            if (bits.Length != 4) return null;
            var values = new float[4];
            for (int i = 0; i < 4; i++)
            {
                if (!float.TryParse(bits[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return null;
            }
            return values[2] >= 100f && values[3] >= 100f ? values : null;
        }

        private string PlayerName()
        {
            if (SpoofState.NameActive) return SpoofState.DisplayName;
            string custom = _config != null ? _config.ImGuiName.Value : null;
            if (!string.IsNullOrEmpty(custom) && custom.Trim().Length > 0) return custom.Trim();
            try
            {
                if (VRRig.LocalRig != null && !string.IsNullOrEmpty(VRRig.LocalRig.playerNameVisible))
                {
                    return Clean(VRRig.LocalRig.playerNameVisible);
                }
            }
            catch { }
            return "Player";
        }

        private void ChangeScale(float delta)
        {
            if (_config == null) return;
            _config.ImGuiScale.Value = Mathf.Clamp(Mathf.Round((_config.ImGuiScale.Value + delta) * 10f) / 10f, 0.7f, 1.8f);
            _rowHeights.Clear();
        }

        // -----------------------------------------------------------------
        // Tabs: sidebar groups and wrapped rows
        // -----------------------------------------------------------------
        private static readonly string[] TabGroups = { "Main", "Mods", "System" };

        /// <summary>Which sidebar group a page belongs to, like the macOS window's sidebar.</summary>
        private static string TabGroupOf(NonsensePage page)
        {
            string tag = page.Tag as string ?? string.Empty;
            string title = page.Title ?? string.Empty;
            if (tag.StartsWith("nonsense.category.", StringComparison.Ordinal)) return "Mods";
            List<string> categories = NonsenseMenu.Mods.Core.ModRegistry.Categories();
            if (categories.Contains(title) || title == "Movement & Flight") return "Mods";
            switch (title)
            {
                case "Settings":
                case "About":
                case "Profiler":
                case "Utilities":
                case "Debug":
                case "Debug Console":
                case "Gallery":
                case "Themes":
                    return "System";
                default:
                    return "Main";
            }
        }

        /// <summary>Left sidebar: grouped (Main / Mods / System), scroll with wheel, stick or drag.</summary>
        private void DrawSidebar()
        {
            for (int g = 0; g < TabGroups.Length; g++)
            {
                bool header = false;
                for (int i = 0; i < _pages.Count; i++)
                {
                    NonsensePage page = _pages[i];
                    if (page.HiddenFromSidebar || TabGroupOf(page) != TabGroups[g]) continue;
                    if (!header)
                    {
                        header = true;
                        if (g > 0)
                        {
                            // A line and some air between Main / Mods / System.
                            ImGui.Spacing();
                            ImGui.Separator();
                            ImGui.Spacing();
                        }
                        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 6f);
                        ImGui.TextDisabled(TabGroups[g].ToUpperInvariant());
                        ImGui.Dummy(new NVec2(1f, 2f));
                    }
                    DrawPageNode(page, i);
                }
            }
        }

        /// <summary>Top layout with every tab visible: one wrapped row per group.</summary>
        private void DrawTabRows()
        {
            float labelW = ImGui.CalcTextSize("SYSTEM").X + 12f;
            for (int g = 0; g < TabGroups.Length; g++)
            {
                bool started = false;
                float left = 0f;
                for (int i = 0; i < _pages.Count; i++)
                {
                    NonsensePage page = _pages[i];
                    if (page.HiddenFromSidebar || TabGroupOf(page) != TabGroups[g]) continue;
                    string title = Clean(page.Title);
                    float w = ImGui.CalcTextSize(title).X + ImGui.GetStyle().FramePadding.X * 2f;
                    if (!started)
                    {
                        started = true;
                        ImGui.AlignTextToFramePadding();
                        ImGui.TextDisabled(TabGroups[g].ToUpperInvariant());
                        ImGui.SameLine(labelW);
                        left = ImGui.GetCursorPosX();
                    }
                    else
                    {
                        ImGui.SameLine();
                        if (ImGui.GetContentRegionAvail().X < w)
                        {
                            ImGui.NewLine();
                            ImGui.SetCursorPosX(left);
                        }
                    }
                    bool selected = Same(page, _tabPage);
                    ImGui.PushID(i);
                    if (selected) ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetStyle().Colors[(int)ImGuiCol.TabSelected]);
                    if (ImGui.Button(title))
                    {
                        _search = string.Empty;
                        Go(page, true);
                    }
                    Tip(page.Title, page.Subtitle);
                    if (selected) ImGui.PopStyleColor();
                    ImGui.PopID();
                }
            }
        }

        /// <summary>
        /// Native ImGui tab bar, compact: every tab fits on one row (they shrink
        /// instead of scrolling), and a name too long for its tab rolls slowly
        /// back and forth instead of being cut off. (No ▾ list: every tab is
        /// already on screen, and its names would be blank there.)
        /// </summary>
        private void DrawTabBar()
        {
            NVec2 pad = ImGui.GetStyle().FramePadding;
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new NVec2(Mathf.Min(pad.X, 6f), Mathf.Min(pad.Y, 3f)));
            ImGui.PushStyleVar(ImGuiStyleVar.ItemInnerSpacing, new NVec2(2f, ImGui.GetStyle().ItemInnerSpacing.Y));
            NVec2 barMin = ImGui.GetCursorScreenPos();
            float barW = ImGui.GetContentRegionAvail().X;
            if (!ImGui.BeginTabBar("##pages", ImGuiTabBarFlags.FittingPolicyResizeDown))
            {
                ImGui.PopStyleVar(2);
                return;
            }

            float padX = ImGui.GetStyle().FramePadding.X;
            float maxText = ImGui.GetFontSize() * 4.6f;   // longest label shown whole; longer ones roll
            bool forcing = _forceTabFrames > 0;
            for (int i = 0; i < _pages.Count; i++)
            {
                NonsensePage page = _pages[i];
                if (page.HiddenFromSidebar) continue;
                string title = Clean(page.Title);
                float textW = ImGui.CalcTextSize(title).X;
                ImGui.SetNextItemWidth(Mathf.Min(textW, maxText) + padX * 2f);
                ImGuiTabItemFlags itemFlags = forcing && Same(page, _tabPage) ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                // No visible label: we draw it ourselves so it can roll.
                bool open = TabItem("###tab" + i, itemFlags);
                RollingTabLabel(title, textW, padX, i);
                if (ImGui.IsItemHovered()) Tip(title, page.Subtitle);
                if (open)
                {
                    // A click on another tab (not our own programmatic switch).
                    if (!forcing && !Same(page, _tabPage))
                    {
                        _search = string.Empty;
                        Go(page, true);
                    }
                    ImGui.EndTabItem();
                }
            }
            ImGui.EndTabBar();
            ImGui.PopStyleVar(2);
            if (_forceTabFrames > 0) _forceTabFrames--;

            // Mouse wheel over the tabs: previous / next tab.
            int step = WheelStep(barMin, new NVec2(barMin.X + barW, ImGui.GetCursorScreenPos().Y));
            if (step != 0)
            {
                var visible = new List<NonsensePage>();
                foreach (NonsensePage page in _pages) if (!page.HiddenFromSidebar) visible.Add(page);
                int at = visible.FindIndex(page => Same(page, _tabPage));
                int next = Mathf.Clamp((at < 0 ? 0 : at) + step, 0, visible.Count - 1);
                if (visible.Count > 0 && next != at)
                {
                    _search = string.Empty;
                    Go(visible[next], true);
                }
            }
        }

        // -----------------------------------------------------------------
        // Mouse wheel on tab rows
        // -----------------------------------------------------------------
        private struct WheelRow
        {
            public NVec2 Min, Max;
            public int Frame;
        }

        private readonly List<WheelRow> _wheelRows = new List<WheelRow>();
        private float _tabWheel;

        /// <summary>
        /// A row of tabs drawn this frame: remembers it (so the page doesn't also
        /// scroll under the mouse) and returns -1 / +1 when the wheel moves over
        /// it (up = previous tab). Small trackpad steps add up to one.
        /// </summary>
        private int WheelStep(NVec2 min, NVec2 max)
        {
            int frame = ImGui.GetFrameCount();
            if (_wheelRows.Count > 32) _wheelRows.RemoveAll(r => r.Frame < frame - 1);
            _wheelRows.Add(new WheelRow { Min = min, Max = max, Frame = frame });
            if (!ImGui.IsMouseHoveringRect(min, max, false) || !ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows)) return 0;
            float wheel = ImGui.GetIO().MouseWheel;
            if (Mathf.Abs(wheel) < 0.0001f) return 0;
            _tabWheel += wheel;
            if (_tabWheel >= 0.99f) { _tabWheel = 0f; return -1; }
            if (_tabWheel <= -0.99f) { _tabWheel = 0f; return 1; }
            return 0;
        }

        /// <summary>Is the mouse over a tab row drawn last frame? (The page wheel then leaves it alone.)</summary>
        private bool OverTabRow()
        {
            int frame = ImGui.GetFrameCount();
            _wheelRows.RemoveAll(r => r.Frame < frame - 1);
            foreach (WheelRow row in _wheelRows)
                if (ImGui.IsMouseHoveringRect(row.Min, row.Max, false)) return true;
            return false;
        }

        /// <summary>Moves a sub-tab choice one step (wheel over its row).</summary>
        private string StepChoice(string key, List<string> ids, string chosen, int step)
        {
            if (step == 0 || ids.Count == 0) return chosen;
            int at = ids.IndexOf(chosen);
            int next = Mathf.Clamp((at < 0 ? 0 : at) + step, 0, ids.Count - 1);
            if (next == at) return chosen;
            _tabChoice[key] = ids[next];
            _scrollTop = true;
            return ids[next];
        }

        /// <summary>
        /// Draws a tab's name inside the tab just added. If it doesn't fit it
        /// rolls: waits, slides to show the end, waits, slides back.
        /// </summary>
        private static void RollingTabLabel(string title, float textW, float padX, int index)
        {
            NVec2 min = ImGui.GetItemRectMin();
            NVec2 max = ImGui.GetItemRectMax();
            float left = min.X + padX;
            float right = max.X - padX;
            float room = right - left;
            if (room <= 2f) return;
            float y = min.Y + (max.Y - min.Y - ImGui.GetFontSize()) * 0.5f;

            float x = left;
            float over = textW - room;
            if (over > 0.5f)
            {
                const float speed = 22f;   // pixels per second
                const float hold = 1.2f;   // pause at each end, seconds
                float travel = over / speed;
                float cycle = (hold + travel) * 2f;
                // Each tab starts at a different point, so they don't all move together.
                float t = Mathf.Repeat((float)ImGui.GetTime() + index * 0.7f, cycle);
                float shift;
                if (t < hold) shift = 0f;
                else if (t < hold + travel) shift = (t - hold) * speed;
                else if (t < hold * 2f + travel) shift = over;
                else shift = over - (t - hold * 2f - travel) * speed;
                x = left - Mathf.Clamp(shift, 0f, over);
            }
            else
            {
                x = left + (room - textW) * 0.5f;   // fits: centered
            }

            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            draw.PushClipRect(new NVec2(left, min.Y), new NVec2(right, max.Y), true);
            draw.AddText(new NVec2(x, y), ImGui.GetColorU32(ImGuiCol.Text), title);
            draw.PopClipRect();
        }

        /// <summary>Tab buttons for the Left / Bottom positions.</summary>
        private void DrawTabButtons(bool vertical)
        {
            for (int i = 0; i < _pages.Count; i++)
            {
                NonsensePage page = _pages[i];
                if (page.HiddenFromSidebar) continue;
                bool selected = Same(page, _tabPage);
                ImGui.PushID(i);
                if (vertical)
                {
                    if (ImGui.Selectable(Clean(page.Title), selected)) { _search = string.Empty; Go(page, true); }
                }
                else
                {
                    if (selected) ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetStyle().Colors[(int)ImGuiCol.TabSelected]);
                    if (ImGui.Button(Clean(page.Title))) { _search = string.Empty; Go(page, true); }
                    if (selected) ImGui.PopStyleColor();
                    ImGui.SameLine();
                }
                ImGui.PopID();
            }
            if (!vertical) ImGui.NewLine();
        }

        private void DrawContent(NVec2 size)
        {
            // We scroll the page ourselves (smooth, and never "snaps back").
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(12f, 8f));
            ImGui.BeginChild("##content", size, ImGuiChildFlags.AlwaysUseWindowPadding, ImGuiWindowFlags.NoScrollWithMouse);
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
                // Normal ImGui's two panels scroll themselves (the VR beam scrolls the one it is on).
                if (!_normalPanelsLast) PointerScroll(true);
            }

            // Row heights depend on the width (text wrapping): re-measure when it changes.
            float contentWidth = ImGui.GetContentRegionAvail().X;
            if (Mathf.Abs(contentWidth - _measuredWidth) > 1f)
            {
                _measuredWidth = contentWidth;
                _rowHeights.Clear();
            }

            if (!string.IsNullOrEmpty(_search) && _search.Trim().Length > 0) DrawSearch(_search.Trim());
            else if (_current != null) DrawPage(_current);
            else ImGui.TextDisabled("No pages yet.");

            if (!_normalPanelsNow) DragScroll(ref _dragScrolling);
            _normalPanelsLast = _normalPanelsNow;
            _normalPanelsNow = false;
            ImGui.EndChild();
        }

        // -----------------------------------------------------------------
        // Normal ImGui: two bordered panels side by side, each scrolling on its
        // own, sections as collapsing headers, widgets with the label on the right.
        // -----------------------------------------------------------------
        private bool _normalPanelsNow;
        private bool _normalPanelsLast;
        private bool _dragLeftPanel;
        private bool _dragRightPanel;

        private void DrawNormalParts(List<Part> parts)
        {
            float availX = ImGui.GetContentRegionAvail().X;
            if (parts.Count < 2 || availX < 520f)
            {
                for (int i = 0; i < parts.Count; i++) DrawNormalPart(parts[i]);
                return;
            }
            _left.Clear();
            _right.Clear();
            int leftWeight = 0, rightWeight = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                int weight = Mathf.Min(parts[i].To - parts[i].From, 30) + 3;
                if (leftWeight <= rightWeight) { _left.Add(parts[i]); leftWeight += weight; }
                else { _right.Add(parts[i]); rightWeight += weight; }
            }
            Part[] left = _left.ToArray();
            Part[] right = _right.ToArray();
            float spacing = ImGui.GetStyle().ItemSpacing.X;
            float w = Mathf.Floor((availX - spacing) * 0.5f);
            float h = Mathf.Max(ImGui.GetFrameHeight() * 6f, ImGui.GetContentRegionAvail().Y - 2f);
            _normalPanelsNow = true;
            NormalPanel("##nleft", left, w, h, ref _dragLeftPanel);
            ImGui.SameLine(0f, spacing);
            NormalPanel("##nright", right, w, h, ref _dragRightPanel);
        }

        private void NormalPanel(string id, Part[] parts, float w, float h, ref bool dragging)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(8f, 8f));
            ImGui.BeginChild(id, new NVec2(w, h), ImGuiChildFlags.Borders | ImGuiChildFlags.AlwaysUseWindowPadding, ImGuiWindowFlags.None);
            ImGui.PopStyleVar();
            float oldTop = _viewTop, oldHeight = _viewHeight;
            _viewTop = ImGui.GetWindowPos().Y;
            _viewHeight = ImGui.GetWindowHeight();
            PointerScroll(false);
            for (int i = 0; i < parts.Length; i++) DrawNormalPart(parts[i]);
            DragScroll(ref dragging);
            _viewTop = oldTop;
            _viewHeight = oldHeight;
            ImGui.EndChild();
        }

        private void DrawNormalPart(Part part)
        {
            ImGui.PushID(part.Index);
            if (!string.IsNullOrEmpty(part.Title))
            {
                bool open = ImGui.CollapsingHeader(part.Title + "##nh", ImGuiTreeNodeFlags.DefaultOpen);
                if (part.From == 0 && !string.IsNullOrEmpty(part.Section.Description)) Tip(part.Section.Description);
                if (!open)
                {
                    ImGui.PopID();
                    return;
                }
            }
            DrawRows(part.Section, part.From, part.To);
            ImGui.Spacing();
            ImGui.PopID();
        }

        // -----------------------------------------------------------------
        // Window background: Solid / Clear / Frosted / Image
        // -----------------------------------------------------------------
        private bool _childClear;
        private Texture _glass;     // the blurred game behind the window (Frosted glass, PC)

        /// <summary>Window colors for the background style; returns how many were pushed.</summary>
        private int PushBackgroundColors(int mode)
        {
            _childClear = mode != 0;
            if (mode == 0)
            {
                // Solid means solid: the Window opacity slider does not make it see-through.
                NVec4 solidBg = ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg];
                solidBg.W = 1f;
                NVec4 solidChild = ImGui.GetStyle().Colors[(int)ImGuiCol.ChildBg];
                // With an effect, panels go part see-through so the effect shows behind them.
                solidChild.W = BackgroundFxOn ? Mathf.Min(solidChild.W, 0.45f) : 1f;
                ImGui.PushStyleColor(ImGuiCol.ChildBg, solidChild);
                ImGui.PushStyleColor(ImGuiCol.WindowBg, solidBg);
                return 2;
            }
            // Child panels (sidebar, cards) go see-through so the glass/picture shows.
            // Pushed first so it stays on until the window ends.
            NVec4 child = ImGui.GetStyle().Colors[(int)ImGuiCol.ChildBg];
            child.W = mode == 1 ? 0.08f : mode == 2 ? 0.12f : 0.18f;
            ImGui.PushStyleColor(ImGuiCol.ChildBg, child);
            NVec4 bg = ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg];
            if (mode == 1) bg.W = 0.16f;                 // Clear: just a hint of tint
            else if (mode == 2) bg.W = _glass != null ? 0f : 0.6f; // the blur + tint is drawn in DrawBackdrop
            else bg.W = 1f;                              // Image: solid underneath (shows if no image)
            ImGui.PushStyleColor(ImGuiCol.WindowBg, bg);
            return 2;
        }

        /// <summary>Draws the glass or picture behind everything in the main window.</summary>
        private void DrawBackdrop(int mode)
        {
            if (mode == 0 || mode == 1) return;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec2 min = ImGui.GetWindowPos();
            NVec2 size = ImGui.GetWindowSize();
            NVec2 max = new NVec2(min.X + size.X, min.Y + size.Y);
            float rounding = ImGui.GetStyle().WindowRounding;

            // Begin already drew the title bar on this draw list: start below it
            // so the picture never covers the title.
            float title = Mathf.Max(0f, ImGui.GetCursorStartPos().Y - ImGui.GetStyle().WindowPadding.Y);
            min.Y += title;
            size.Y = Mathf.Max(1f, size.Y - title);
            ImDrawFlags corners = title > 0f ? ImDrawFlags.RoundCornersBottom : ImDrawFlags.RoundCornersAll;

            ImGui.PushClipRect(min, max, false);
            if (mode == 2)
            {
                NVec4 tintColor = ImGui.GetStyle().Colors[(int)ImGuiCol.TitleBg];
                if (_glass != null)
                {
                    // Windows-style frosted glass: the game behind, blurred, then
                    // a thin layer of the menu color over it.
                    NVec2 display = ImGui.GetIO().DisplaySize;
                    float u0 = min.X / Mathf.Max(1f, display.X), u1 = max.X / Mathf.Max(1f, display.X);
                    float top = min.Y / Mathf.Max(1f, display.Y), bottom = max.Y / Mathf.Max(1f, display.Y);
                    // The grabbed game picture comes in upside down here; Glass Flip turns it back if a setup differs.
                    bool flip = !(_config != null && _config.ImGuiGlassFlip.Value);
                    NVec2 uvA = flip ? new NVec2(u0, top) : new NVec2(u0, 1f - top);
                    NVec2 uvB = flip ? new NVec2(u1, bottom) : new NVec2(u1, 1f - bottom);
                    draw.AddImageRounded(_host.TextureId(_glass), min, max, uvA, uvB, 0xFFFFFFFF, rounding, corners);
                    float tint = _config != null ? Mathf.Clamp(_config.ImGuiGlassTint.Value, 0f, 0.9f) : 0.35f;
                    draw.AddRectFilled(min, max, ImGuiStyleBuilder.U32(new Color(tintColor.X, tintColor.Y, tintColor.Z, tint)), rounding, corners);
                }
                else
                {
                    // VR panel (no game picture behind it) or the first frame: milky glass.
                    draw.AddRectFilled(min, max, ImGuiStyleBuilder.U32(new Color(
                        Mathf.Lerp(tintColor.X, 0.85f, 0.15f), Mathf.Lerp(tintColor.Y, 0.88f, 0.15f), Mathf.Lerp(tintColor.Z, 0.95f, 0.15f), 0.55f)),
                        rounding, corners);
                }
                // A soft top light, like real acrylic (no grain: it read as snow).
                uint light = ImGuiStyleBuilder.U32(new Color(1f, 1f, 1f, 0.06f));
                uint none = ImGuiStyleBuilder.U32(new Color(1f, 1f, 1f, 0f));
                draw.AddRectFilledMultiColor(min, new NVec2(max.X, min.Y + Mathf.Min(120f, size.Y * 0.3f)), light, light, none, none);
                draw.AddRect(min, max, ImGuiStyleBuilder.U32(new Color(1f, 1f, 1f, 0.14f)), rounding, corners, 1f);
            }
            else
            {
                NonsenseBackgroundManager.SyncFromConfig(_config, false);
                Texture2D source = NonsenseBackgroundManager.CurrentTexture;
                float frostAmount = _config != null ? _config.ImGuiBgFrost.Value : 0f;
                Texture image = source != null ? ImGuiGlass.FrostImage(source, frostAmount) : null;
                if (image != null)
                {
                    // "Cover": fill the window and crop the picture instead of squashing it.
                    float imageAspect = source.width / (float)Mathf.Max(1, source.height);
                    float windowAspect = size.X / Mathf.Max(1f, size.Y);
                    float u0 = 0f, u1 = 1f, v0 = 0f, v1 = 1f;
                    if (windowAspect > imageAspect)
                    {
                        float keep = imageAspect / windowAspect;
                        v0 = (1f - keep) * 0.5f;
                        v1 = 1f - v0;
                    }
                    else
                    {
                        float keep = windowAspect / imageAspect;
                        u0 = (1f - keep) * 0.5f;
                        u1 = 1f - u0;
                    }
                    // Unity textures start at the bottom row; ImGui's UV 0 is the top.
                    draw.AddImageRounded(_host.TextureId(image), min, max, new NVec2(u0, v1), new NVec2(u1, v0),
                        0xFFFFFFFF, rounding, corners);
                    float dim = _config != null ? Mathf.Clamp(_config.ImGuiBgDim.Value, 0f, 0.9f) : 0.45f;
                    draw.AddRectFilled(min, max, ImGuiStyleBuilder.U32(new Color(0f, 0f, 0f, dim)), rounding, corners);
                }
                else
                {
                    // Say why it looks solid instead of failing silently.
                    string why = NonsenseBackgroundManager.CurrentName;
                    string hint = string.IsNullOrEmpty(why) || why == "None"
                        ? "No background image yet: Settings > Background > Upload"
                        : "Background image: " + why;
                    NVec2 hs = ImGui.CalcTextSize(hint);
                    draw.AddText(new NVec2(max.X - hs.X - 14f, max.Y - hs.Y - 10f),
                        ImGuiStyleBuilder.U32(new Color(1f, 1f, 1f, 0.45f)), hint);
                }
            }
            ImGui.PopClipRect();
        }

        /// <summary>The color line along one side of the window (shared settings with the macOS window).</summary>
        private void DrawAccentLine()
        {
            if (_config == null || !_config.AccentLine.Value) return;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec2 min = ImGui.GetWindowPos();
            NVec2 size = ImGui.GetWindowSize();
            NVec2 max = new NVec2(min.X + size.X, min.Y + size.Y);
            int side = Mathf.Clamp(_config.AccentLineSide.Value, 0, 3);
            float t = Mathf.Clamp(_config.AccentLineThickness.Value, 1f, 8f);
            bool edge = _config.AccentLineEdge.Value;
            // Off: stop short of the rounded corners (rounded ends). On: edge to edge.
            float inset = edge ? 0f : Mathf.Max(10f, ImGui.GetStyle().WindowRounding + 6f);
            Color c = _config.AccentLineColorNow(ImGuiStyleBuilder.Accent(_config));
            c.a = 1f;
            uint col = ImGuiStyleBuilder.U32(c);
            float round = edge ? 0f : t * 0.5f;

            NVec2 a, b;
            switch (side)
            {
                case 1: a = new NVec2(min.X + inset, max.Y - t); b = new NVec2(max.X - inset, max.Y); break;
                case 2: a = new NVec2(min.X, min.Y + inset); b = new NVec2(min.X + t, max.Y - inset); break;
                case 3: a = new NVec2(max.X - t, min.Y + inset); b = new NVec2(max.X, max.Y - inset); break;
                default: a = new NVec2(min.X + inset, min.Y); b = new NVec2(max.X - inset, min.Y + t); break;
            }
            ImGui.PushClipRect(min, max, false);
            draw.AddRectFilled(a, b, col, round);
            ImGui.PopClipRect();
        }

        private float _scrollTarget = -1f;
        private float _scrollLastSet = -1f;
        private float _measuredWidth = -1f;

        /// <summary>
        /// Mouse wheel / VR stick for the page. ImGui's own wheel jumps a
        /// whole step in one frame; this glides to the target instead, and
        /// follows the scrollbar or drag-scroll when you use those.
        /// </summary>
        private void PageWheel()
        {
            ImGuiIOPtr io = ImGui.GetIO();
            float current = ImGui.GetScrollY();
            float max = ImGui.GetScrollMaxY();
            bool smooth = _config == null || _config.ImGuiSmoothScroll.Value;

            // Moved by something else (scrollbar, drag, clamp): start from there.
            if (_scrollTarget < 0f || Mathf.Abs(current - _scrollLastSet) > 0.5f) _scrollTarget = current;

            float wheel = io.MouseWheel;
            if (Mathf.Abs(wheel) > 0.0001f && ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows) && !ImGui.IsAnyItemActive() && !OverTabRow())
            {
                float step = ImGui.GetFontSize() * 5f;
                _scrollTarget = Mathf.Clamp(_scrollTarget - wheel * step, 0f, max);
            }
            _scrollTarget = Mathf.Clamp(_scrollTarget, 0f, max);

            if (Mathf.Abs(_scrollTarget - current) > 0.5f)
            {
                float next = _scrollTarget;
                if (smooth)
                {
                    float k = 1f - Mathf.Exp(-16f * Mathf.Max(io.DeltaTime, 0.0001f));
                    next = Mathf.Lerp(current, _scrollTarget, k);
                    if (Mathf.Abs(next - _scrollTarget) < 0.75f) next = _scrollTarget;
                }
                ImGui.SetScrollY(next);
                _scrollLastSet = next;
            }
            else
            {
                _scrollLastSet = current;
            }
        }

        /// <summary>
        /// VR pointer drag / stick scroll from the host, applied straight to
        /// the pane under the beam (no smoothing, so it never lags or slows).
        /// </summary>
        private void PointerScroll(bool page)
        {
            if (!_host.WorldMode) return;
            if (!ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows)) return;
            float delta = _host.TakeScroll();
            if (Mathf.Abs(delta) < 0.01f) return;
            float y = Mathf.Clamp(ImGui.GetScrollY() + delta, 0f, ImGui.GetScrollMaxY());
            ImGui.SetScrollY(y);
            if (page)
            {
                _scrollTarget = y;
                _scrollLastSet = y;
            }
        }

        /// <summary>
        /// Click-and-drag on empty space scrolls the current area (page or
        /// sidebar), like a phone. The easy way to scroll with the VR laser.
        /// </summary>
        private static void DragScroll(ref bool dragging)
        {
            ImGuiIOPtr io = ImGui.GetIO();
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) &&
                ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows) && !ImGui.IsAnyItemHovered())
            {
                dragging = true;
            }
            if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) dragging = false;
            if (dragging && Mathf.Abs(io.MouseDelta.Y) > 0f)
            {
                ImGui.SetScrollY(Mathf.Clamp(ImGui.GetScrollY() - io.MouseDelta.Y, 0f, ImGui.GetScrollMaxY()));
            }
        }

        // -----------------------------------------------------------------
        // Page structure: page > sub-tabs (groups) > sub-sub-tabs (parts)
        // -----------------------------------------------------------------
        // A part is one card: a whole section, or the rows under one of its
        // sub-headers. Groups are sections that share a tab (or a title).
        // Nothing is ever cut into numbered pieces.
        private sealed class Part
        {
            public NonsenseSection Section;
            public int From, To, Index;
            public string Title, Id;
        }

        private sealed class Group
        {
            public string Name, Id;
            public readonly List<Part> Parts = new List<Part>();
        }

        private sealed class PageTree
        {
            public bool SubTabs;
            public readonly List<Group> Groups = new List<Group>();
            public readonly List<Part> Parts = new List<Part>();
        }

        private readonly Dictionary<NonsensePage, PageTree> _trees = new Dictionary<NonsensePage, PageTree>();
        private readonly Dictionary<string, string> _tabChoice = new Dictionary<string, string>();

        private static string GroupOf(NonsenseSection section)
        {
            return !string.IsNullOrEmpty(section.Tab) ? section.Tab : section.Title;
        }

        private PageTree TreeOf(NonsensePage page)
        {
            PageTree tree;
            if (_trees.TryGetValue(page, out tree)) return tree;
            tree = new PageTree();
            for (int i = 0; i < page.Sections.Count; i++)
            {
                NonsenseSection section = page.Sections[i];
                string name = GroupOf(section) ?? string.Empty;
                Group group = tree.Groups.Find(g => g.Name == name);
                if (group == null)
                {
                    group = new Group { Name = name, Id = "g:" + name };
                    tree.Groups.Add(group);
                }

                var starts = new List<int>();
                for (int r = 0; r < section.Rows.Count; r++)
                {
                    if (section.Rows[r] is NonsenseSubheaderRow) starts.Add(r);
                }
                if (starts.Count == 0)
                {
                    AddPart(tree, group, section, 0, section.Rows.Count, section.Title);
                    continue;
                }
                if (starts[0] > 0) AddPart(tree, group, section, 0, starts[0], section.Title);
                for (int s = 0; s < starts.Count; s++)
                {
                    int to = s + 1 < starts.Count ? starts[s + 1] : section.Rows.Count;
                    string title = Clean(section.Rows[starts[s]].Title);
                    AddPart(tree, group, section, starts[s] + 1, to, string.IsNullOrEmpty(title) ? section.Title : title);
                }
            }
            tree.Groups.RemoveAll(g => g.Parts.Count == 0);
            tree.SubTabs = tree.Groups.Count >= 2 &&
                           page.Title != "Players" && page.Title != "Room" && page.Title != "Shop" && page.Title != "Cosmetics";
            _trees[page] = tree;
            return tree;
        }

        private static void AddPart(PageTree tree, Group group, NonsenseSection section, int from, int to, string title)
        {
            if (to <= from) return;
            string clean = Clean(title ?? string.Empty);
            string id = "p:" + clean;
            int n = 2;
            while (group.Parts.Exists(p => p.Id == id)) id = "p:" + clean + "#" + n++;
            var part = new Part { Section = section, From = from, To = to, Title = clean, Id = id, Index = tree.Parts.Count };
            group.Parts.Add(part);
            tree.Parts.Add(part);
        }

        private string Choice(string key, List<string> ids)
        {
            string chosen;
            if (_tabChoice.TryGetValue(key, out chosen) && ids.Contains(chosen)) return chosen;
            return ids.Count > 0 ? ids[0] : null;
        }

        private static string GroupKey(NonsensePage page)
        {
            return KeyOf(page) + "|groups";
        }

        private static string PartKey(NonsensePage page, Group group)
        {
            return KeyOf(page) + "|" + (group != null ? group.Id : "page") + "|parts";
        }

        // -----------------------------------------------------------------
        // Page
        // -----------------------------------------------------------------
        private readonly List<string> _ids = new List<string>();
        private readonly List<string> _labels = new List<string>();
        private readonly List<string> _tips = new List<string>();

        /// <summary>A sub-tab's tooltip: its section's description and how many items it has.</summary>
        private static string GroupTip(Group group)
        {
            string description = null;
            int rows = 0;
            for (int i = 0; i < group.Parts.Count; i++)
            {
                Part part = group.Parts[i];
                rows += part.To - part.From;
                if (description == null && !string.IsNullOrEmpty(part.Section.Description)) description = part.Section.Description;
            }
            string count = rows + (rows == 1 ? " item" : " items");
            return string.IsNullOrEmpty(description) ? count : description + "  (" + count + ")";
        }

        private static string PartTip(Part part)
        {
            int rows = part.To - part.From;
            string count = rows + (rows == 1 ? " item" : " items");
            string description = part.From == 0 ? part.Section.Description : null;
            return string.IsNullOrEmpty(description) ? "Show only " + part.Title + "  (" + count + ")" : description + "  (" + count + ")";
        }

        private void DrawPage(NonsensePage page)
        {
            // Sub-pages (mod settings, a player, a category) get a back row.
            if (page.HiddenFromSidebar)
            {
                if (ImGui.ArrowButton("##pageback", ImGuiDir.Left)) Back();
                Tip("Back", "Go back to the previous page");
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(Clean(page.Title));
                if (!string.IsNullOrEmpty(page.Subtitle))
                {
                    ImGui.SameLine();
                    ImGui.TextDisabled("· " + Esc(Clean(page.Subtitle)));
                }
                ImGui.Separator();
            }
            else if (CleanHeader && string.IsNullOrEmpty(_search))
            {
                DrawPageHeading(page);
            }

            PageTree tree = TreeOf(page);
            // Settings: show each section as a header you can minimize, instead of
            // splitting the sections into sub-sub-tab pills.
            _collapsibleSections = page.Title == "Settings";
            ImGui.PushID(KeyOf(page));

            // Sub-tabs: every one visible, wrapping onto more rows (no arrows).
            Group group = null;
            if (tree.SubTabs)
            {
                _ids.Clear();
                _labels.Clear();
                _tips.Clear();
                _ids.Add("all");
                _labels.Add("All");
                _tips.Add("Everything on this page");
                for (int g = 0; g < tree.Groups.Count; g++)
                {
                    _ids.Add(tree.Groups[g].Id);
                    _labels.Add(Clean(tree.Groups[g].Name));
                    _tips.Add(GroupTip(tree.Groups[g]));
                }
                // Settings opens on its first tab (Quick), not on "All" (everything at once).
                if (_collapsibleSections && tree.Groups.Count > 0 && !_tabChoice.ContainsKey(GroupKey(page)))
                    _tabChoice[GroupKey(page)] = tree.Groups[0].Id;
                string chosen = TopTabs(GroupKey(page), _labels, _ids, _tips);
                group = tree.Groups.Find(g => g.Id == chosen);
            }

            // Sub-sub-tabs: the parts of the chosen sub-tab, as small pills.
            // (Skipped on Settings: every section is a minimizable header instead.)
            List<Part> parts = group != null ? group.Parts : tree.Parts;
            if (!_collapsibleSections && parts.Count >= 2 && (group != null || !tree.SubTabs))
            {
                _ids.Clear();
                _labels.Clear();
                _tips.Clear();
                _ids.Add("all");
                _labels.Add("All");
                _tips.Add("Show every part");
                for (int p = 0; p < parts.Count; p++)
                {
                    _ids.Add(parts[p].Id);
                    _labels.Add(parts[p].Title);
                    _tips.Add(PartTip(parts[p]));
                }
                string chosen = Pills(PartKey(page, group), _labels, _ids, _tips);
                Part one = parts.Find(p => p.Id == chosen);
                if (one != null)
                {
                    _single.Clear();
                    _single.Add(one);
                    parts = _single;
                }
            }
            if (tree.SubTabs || parts.Count >= 2) ImGui.Dummy(new NVec2(1f, 8f));

            if (_collapsibleSections && string.IsNullOrEmpty(_search))
            {
                // Settings: a section list with guide lines on the left and one
                // section at a time on the right, instead of collapsing headers.
                _collapsibleSections = false;
                DrawSettingsNav(page, group, parts);
            }
            else
            {
                DrawParts(parts);
            }
            ImGui.PopID();
            _collapsibleSections = false;
        }

        private readonly List<Part> _single = new List<Part>();

        /// <summary>Top-level sub-tabs: text with an accent underline, wrapped onto rows.</summary>
        private string TopTabs(string key, List<string> labels, List<string> ids, List<string> tips)
        {
            string chosen = Choice(key, ids);
            float avail = ImGui.GetContentRegionAvail().X;
            float startX = ImGui.GetCursorPosX();
            NVec2 rowMin = ImGui.GetCursorScreenPos();
            float x = 0f;
            const float pad = 11f;
            float h = ImGui.GetFrameHeight();
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            Color accent = ImGuiStyleBuilder.Accent(_config);
            NVec4 text = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
            NVec4 dim = ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];

            // If every tab fits on one row, stretch them to fill the whole width
            // so the tab bar spans the window; otherwise keep natural widths and wrap.
            float natural = 0f;
            for (int i = 0; i < ids.Count; i++) natural += ImGui.CalcTextSize(labels[i]).X + pad * 2f + (i > 0 ? 2f : 0f);
            bool stretch = ids.Count > 0 && natural <= avail;
            float stretchW = stretch ? Mathf.Floor((avail - (ids.Count - 1) * 2f) / ids.Count) : 0f;

            for (int i = 0; i < ids.Count; i++)
            {
                float w = stretch
                    ? (i == ids.Count - 1 ? avail - x : stretchW)
                    : ImGui.CalcTextSize(labels[i]).X + pad * 2f;
                if (i > 0)
                {
                    if (!stretch && x + w > avail) x = 0f;
                    else ImGui.SameLine(startX + x, 0f);
                }
                if (x == 0f) ImGui.SetCursorPosX(startX);
                NVec2 p = ImGui.GetCursorScreenPos();
                bool clicked = ImGui.InvisibleButton("##tt" + i, new NVec2(w, h + 4f));
                Tip(labels[i], tips != null && i < tips.Count ? tips[i] : null);
                bool hovered = ImGui.IsItemHovered();
                bool selected = ids[i] == chosen;
                if (clicked && !selected)
                {
                    chosen = ids[i];
                    _tabChoice[key] = chosen;
                    _scrollTop = true;
                    selected = true;
                }
                if (hovered && !selected)
                    draw.AddRectFilled(p, new NVec2(p.X + w, p.Y + h), ImGuiStyleBuilder.U32(new Color(1f, 1f, 1f, 0.05f)), Mathf.Min(h * 0.3f, ImGui.GetStyle().FrameRounding));
                NVec4 c = selected ? text : hovered ? NVec4.Lerp(dim, text, 0.6f) : dim;
                float fy = p.Y + (h - ImGui.GetFontSize()) * 0.5f;
                // Centered when stretched to fill, left-aligned when wrapping.
                float labelW = ImGui.CalcTextSize(labels[i]).X;
                float fx = stretch ? p.X + (w - labelW) * 0.5f : p.X + pad;
                draw.AddText(new NVec2(fx, fy), ImGuiStyleBuilder.U32(new Color(c.X, c.Y, c.Z, c.W)), labels[i]);
                if (selected)
                {
                    float barL = stretch ? p.X + 4f : p.X + pad * 0.6f;
                    float barR = stretch ? p.X + w - 4f : p.X + w - pad * 0.6f;
                    draw.AddRectFilled(new NVec2(barL, p.Y + h + 1f), new NVec2(barR, p.Y + h + 3.5f),
                        ImGuiStyleBuilder.U32(accent), Mathf.Min(2f, ImGui.GetStyle().FrameRounding));
                }
                x += w + 2f;
            }
            // A faint line under the tab rows.
            NVec2 line = ImGui.GetCursorScreenPos();
            NVec4 sep = ImGui.GetStyle().Colors[(int)ImGuiCol.Separator];
            draw.AddLine(new NVec2(line.X, line.Y), new NVec2(line.X + avail, line.Y),
                ImGuiStyleBuilder.U32(new Color(sep.X, sep.Y, sep.Z, sep.W * 0.6f)), 1f);
            ImGui.Dummy(new NVec2(1f, 3f));
            int step = WheelStep(rowMin, new NVec2(rowMin.X + avail, line.Y + 3f));
            return StepChoice(key, ids, chosen, step);
        }

        /// <summary>Second-level sub-tabs: rounded pills, wrapped onto rows.</summary>
        private string Pills(string key, List<string> labels, List<string> ids, List<string> tips)
        {
            string chosen = Choice(key, ids);
            float avail = ImGui.GetContentRegionAvail().X;
            float startX = ImGui.GetCursorPosX();
            NVec2 rowMin = ImGui.GetCursorScreenPos();
            float x = 0f;
            NVec2 padding = new NVec2(10f, 3f);
            float h = ImGui.GetFontSize() + padding.Y * 2f;
            Color accent = ImGuiStyleBuilder.Accent(_config);
            NVec4 frame = ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBg];
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, padding);
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, Mathf.Min(h * 0.5f, ImGui.GetStyle().FrameRounding));
            for (int i = 0; i < ids.Count; i++)
            {
                float w = ImGui.CalcTextSize(labels[i]).X + padding.X * 2f;
                if (i > 0)
                {
                    if (x + w > avail) x = 0f;
                    else ImGui.SameLine(startX + x, 0f);
                }
                if (x == 0f) ImGui.SetCursorPosX(startX);
                bool selected = ids[i] == chosen;
                if (selected)
                {
                    ImGui.PushStyleColor(ImGuiCol.Button, ImGuiStyleBuilder.V(accent));
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGuiStyleBuilder.V(Color.Lerp(accent, Color.white, 0.12f)));
                    ImGui.PushStyleColor(ImGuiCol.ButtonActive, ImGuiStyleBuilder.V(accent));
                    ImGui.PushStyleColor(ImGuiCol.Text, new NVec4(1f, 1f, 1f, 1f));
                }
                else
                {
                    ImGui.PushStyleColor(ImGuiCol.Button, new NVec4(frame.X, frame.Y, frame.Z, Mathf.Max(0.5f, frame.W)));
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBgHovered]);
                    ImGui.PushStyleColor(ImGuiCol.ButtonActive, ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBgActive]);
                    ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
                }
                bool pillClicked = ImGui.Button(labels[i] + "##pill" + i);
                Tip(labels[i], tips != null && i < tips.Count ? tips[i] : null);
                if (pillClicked && !selected)
                {
                    chosen = ids[i];
                    _tabChoice[key] = chosen;
                    _scrollTop = true;
                }
                ImGui.PopStyleColor(4);
                x += w + 6f;
            }
            ImGui.PopStyleVar(2);
            NVec2 rowEnd = ImGui.GetItemRectMax();
            int step = WheelStep(rowMin, new NVec2(rowMin.X + avail, rowEnd.Y));
            return StepChoice(key, ids, chosen, step);
        }

        // -----------------------------------------------------------------
        // Cards: one rounded box per part, two columns on a wide window
        // -----------------------------------------------------------------
        private bool _inCard;
        private float _viewTop;
        private float _viewHeight;
        private readonly List<Part> _left = new List<Part>();
        private readonly List<Part> _right = new List<Part>();

        private bool CardMode
        {
            get { return _config == null || (_config.ImGuiCards.Value && !_config.ImGuiSimple.Value); }
        }

        /// <summary>Normal ImGui: plain Dear ImGui window (Settings → Dear ImGui → Normal ImGui).</summary>
        private bool Simple
        {
            get { return _config != null && _config.ImGuiSimple.Value; }
        }

        // Minimizable Settings sections.
        private bool _collapsibleSections;
        private HashSet<string> _collapsed;

        private void LoadCollapsed()
        {
            if (_collapsed != null) return;
            _collapsed = new HashSet<string>();
            string saved = _config != null ? _config.ImGuiCollapsedSections.Value : null;
            if (string.IsNullOrEmpty(saved)) return;
            foreach (string id in saved.Split('|'))
                if (!string.IsNullOrEmpty(id)) _collapsed.Add(id);
        }

        private static string SectionId(Part part)
        {
            return (part.Section != null ? Clean(part.Section.Title) : "") + "/" + part.Title;
        }

        // Sections start minimized (a tidy list of headers), except the Quick one.
        // _collapsed holds the ones you flipped from that default.
        private static bool StartsOpen(Part part)
        {
            return part.Section != null && part.Section.Title == "Quick";
        }

        private bool IsCollapsed(Part part)
        {
            LoadCollapsed();
            bool flipped = _collapsed.Contains(SectionId(part));
            return StartsOpen(part) ? flipped : !flipped;
        }

        private void SetCollapsed(Part part, bool collapsed)
        {
            LoadCollapsed();
            bool flip = StartsOpen(part) ? collapsed : !collapsed;
            bool changed = flip ? _collapsed.Add(SectionId(part)) : _collapsed.Remove(SectionId(part));
            if (changed && _config != null)
                _config.ImGuiCollapsedSections.Value = string.Join("|", new List<string>(_collapsed).ToArray());
        }

        /// <summary>A clickable section title with a caret. Returns true if the section is open.</summary>
        private bool SectionHeader(Part part)
        {
            bool collapsed = IsCollapsed(part);
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            float h = ImGui.GetFrameHeight();
            float avail = Mathf.Max(1f, ImGui.GetContentRegionAvail().X);
            NVec2 p = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton("##sec", new NVec2(avail, h)))
            {
                collapsed = !collapsed;
                SetCollapsed(part, collapsed);
            }
            bool hovered = ImGui.IsItemHovered();
            if (hovered && part.From == 0 && !string.IsNullOrEmpty(part.Section.Description)) Tip(part.Section.Description);

            NVec4 tc = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
            NVec4 dc = ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];
            uint caret = ImGuiStyleBuilder.U32(new Color(dc.X, dc.Y, dc.Z, dc.W));
            float cx = p.X + 3f, cy = p.Y + h * 0.5f;
            if (collapsed)
                draw.AddTriangleFilled(new NVec2(cx, cy - 4f), new NVec2(cx + 6f, cy), new NVec2(cx, cy + 4f), caret);
            else
                draw.AddTriangleFilled(new NVec2(cx - 1f, cy - 2f), new NVec2(cx + 7f, cy - 2f), new NVec2(cx + 3f, cy + 4f), caret);

            ImGui.PushFont(_host.FontBold);
            float ty = p.Y + (h - ImGui.GetFontSize()) * 0.5f;
            uint col = ImGuiStyleBuilder.U32(new Color(tc.X, tc.Y, tc.Z, hovered ? tc.W : tc.W * 0.92f));
            draw.AddText(new NVec2(p.X + 16f, ty), col, part.Title);
            ImGui.PopFont();

            NVec4 sep = ImGui.GetStyle().Colors[(int)ImGuiCol.Separator];
            draw.AddLine(new NVec2(p.X, p.Y + h), new NVec2(p.X + avail, p.Y + h),
                ImGuiStyleBuilder.U32(new Color(sep.X, sep.Y, sep.Z, sep.W * 0.6f)), 1f);
            return !collapsed;
        }

        private void DrawParts(List<Part> parts)
        {
            if (TilesMode)
            {
                for (int i = 0; i < parts.Count; i++) DrawTilePart(parts[i]);
                return;
            }
            if (Simple)
            {
                if (IsPlayersPage) DrawNormalRoom(parts);
                else DrawNormalParts(parts);
                return;
            }
            if (!CardMode)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    Part part = parts[i];
                    ImGui.PushID(part.Index);
                    if (_collapsibleSections && !string.IsNullOrEmpty(part.Title))
                    {
                        ImGui.Spacing();
                        bool open = SectionHeader(part);
                        ImGui.Dummy(new NVec2(1f, 2f));
                        if (!open) { ImGui.PopID(); continue; }
                    }
                    else if (!string.IsNullOrEmpty(part.Title))
                    {
                        ImGui.Spacing();
                        ImGui.SeparatorText(part.Title);
                        if (part.From == 0 && !string.IsNullOrEmpty(part.Section.Description)) Tip(part.Section.Description);
                    }
                    DrawRows(part.Section, part.From, part.To);
                    ImGui.PopID();
                }
                return;
            }

            bool two = parts.Count >= 2 && ImGui.GetContentRegionAvail().X >= 720f;
            if (!two)
            {
                for (int i = 0; i < parts.Count; i++) DrawCard(parts[i]);
                return;
            }

            // Balance the two columns by row count (stable: never jumps around).
            _left.Clear();
            _right.Clear();
            int leftWeight = 0, rightWeight = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                int weight = Mathf.Min(parts[i].To - parts[i].From, 30) + 3;
                if (leftWeight <= rightWeight) { _left.Add(parts[i]); leftWeight += weight; }
                else { _right.Add(parts[i]); rightWeight += weight; }
            }
            Part[] left = _left.ToArray();
            Part[] right = _right.ToArray();
            if (!ImGui.BeginTable("##cards", 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings)) return;
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            for (int n = 0; n < left.Length; n++) DrawCard(left[n]);
            ImGui.TableSetColumnIndex(1);
            for (int n = 0; n < right.Length; n++) DrawCard(right[n]);
            ImGui.EndTable();
        }

        private void DrawCard(Part part)
        {
            ImGui.PushID(part.Index);
            NVec4 bg = ImGui.GetStyle().Colors[(int)ImGuiCol.ChildBg];
            int mode = _config != null ? _config.ImGuiBackground.Value : 0;
            if (mode != 0) bg.W = Mathf.Max(bg.W, mode == 1 ? 0.22f : 0.38f);
            NVec4 border = ImGui.GetStyle().Colors[(int)ImGuiCol.Border];
            border.W *= 0.7f;
            ImGui.PushStyleColor(ImGuiCol.ChildBg, bg);
            ImGui.PushStyleColor(ImGuiCol.Border, border);
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, Mathf.Max(8f, ImGui.GetStyle().WindowRounding));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(13f, 10f));
            ImGui.BeginChild("##card", NVec2.Zero,
                ImGuiChildFlags.Borders | ImGuiChildFlags.AutoResizeY | ImGuiChildFlags.AlwaysUseWindowPadding,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
            ImGui.PopStyleVar(2);
            ImGui.PopStyleColor(2);

            bool collapsibleCard = _collapsibleSections && !string.IsNullOrEmpty(part.Title);
            bool openCard = true;
            if (collapsibleCard)
            {
                openCard = SectionHeader(part);
                if (openCard) ImGui.Dummy(new NVec2(1f, 2f));
            }
            else if (!string.IsNullOrEmpty(part.Title))
            {
                ImGui.PushFont(_host.FontBold);
                ImGui.TextUnformatted(part.Title);
                ImGui.PopFont();
                if (part.From == 0 && !string.IsNullOrEmpty(part.Section.Description)) Tip(part.Section.Description);
                NVec2 p = ImGui.GetCursorScreenPos();
                float left = ImGui.GetWindowPos().X;
                float right = left + ImGui.GetWindowWidth();
                NVec4 sep = ImGui.GetStyle().Colors[(int)ImGuiCol.Separator];
                ImGui.GetWindowDrawList().AddLine(new NVec2(left, p.Y), new NVec2(right, p.Y), ImGuiStyleBuilder.U32(new Color(sep.X, sep.Y, sep.Z, sep.W)), 1f);
                ImGui.Dummy(new NVec2(1f, 2f));
            }

            if (openCard)
            {
                bool wasInCard = _inCard;
                _inCard = true;
                DrawRows(part.Section, part.From, part.To);
                _inCard = wasInCard;
            }
            ImGui.EndChild();
            ImGui.Dummy(new NVec2(1f, 6f)); // air between cards
            ImGui.PopID();
        }

        /// <summary>Kept for the search results: one section with its title.</summary>
        private void DrawSection(NonsenseSection section, bool heading, string key)
        {
            if (heading && !string.IsNullOrEmpty(section.Title))
            {
                ImGui.Spacing();
                ImGui.SeparatorText(Clean(section.Title));
                if (!string.IsNullOrEmpty(section.Description)) Tip(section.Description);
            }
            DrawRows(section, 0, section.Rows.Count);
        }

        /// <summary>(Sub-tabs are our own buttons now, so there is no ImGui tab state to guard.)</summary>
        private void TrackTabInput()
        {
        }

        // -----------------------------------------------------------------
        // Sidebar: one plain row per page (sub-tabs live on top of the page)
        // -----------------------------------------------------------------
        private void DrawPageNode(NonsensePage page, int index)
        {
            ImGui.PushID(index);
            if (IconRow("##page", page.Icon, Clean(page.Title), Same(page, _tabPage), 1.25f, PageStats.EnabledCount(page)))
            {
                _search = string.Empty;
                if (!Same(page, _current)) Go(page, true); // keeps the sub-tab you were on
            }
            Tip(page.Title, page.Subtitle);
            ImGui.PopID();
        }

        /// <summary>Opens a page, optionally on one sub-tab and one sub-sub-tab.</summary>
        private void Open(NonsensePage page, Group group, Part part)
        {
            _search = string.Empty;
            if (!Same(page, _current)) Go(page, true);
            if (group != null) _tabChoice[GroupKey(page)] = group.Id;
            else if (part == null) _tabChoice[GroupKey(page)] = "all";
            _tabChoice[PartKey(page, group)] = part != null ? part.Id : "all";
            _scrollTop = true;
        }

        /// <summary>Draws rows [from, to), skipping the ones scrolled out of view.</summary>
        private void DrawRows(NonsenseSection section, int from, int to)
        {
            float spacing = ImGui.GetStyle().ItemSpacing.Y;
            // The page's scroll view (rows may sit inside a card, a child window).
            float viewTop = _viewHeight > 0f ? _viewTop : ImGui.GetWindowPos().Y;
            float viewHeight = _viewHeight > 0f ? _viewHeight : ImGui.GetWindowHeight();
            bool firstRow = true;
            for (int r = from; r < to; r++)
            {
                NonsenseRow row = section.Rows[r];

                // Cards: a thin line between rows, like a settings list.
                if (_inCard && !firstRow && (!SkinOn || Sk.RowDividers) && !(row is NonsenseSubheaderRow))
                {
                    NVec2 p = ImGui.GetCursorScreenPos();
                    float lineY = p.Y - spacing * 0.5f;
                    float left = ImGui.GetWindowPos().X + ImGui.GetStyle().WindowPadding.X;
                    float right = ImGui.GetWindowPos().X + ImGui.GetWindowWidth() - ImGui.GetStyle().WindowPadding.X;
                    NVec4 sep = ImGui.GetStyle().Colors[(int)ImGuiCol.Separator];
                    ImGui.GetWindowDrawList().AddLine(new NVec2(left, lineY), new NVec2(right, lineY),
                        ImGuiStyleBuilder.U32(new Color(sep.X, sep.Y, sep.Z, sep.W * 0.55f)), 1f);
                }
                firstRow = false;

                // Rows far off-screen become a spacer of their last measured height,
                // so long pages cost almost nothing while scrolled away. Rows within
                // one screen of the view are always drawn for real, so their height
                // is fresh before they scroll in (no jump-back while scrolling).
                float known;
                if (_rowHeights.TryGetValue(row, out known) && known > spacing)
                {
                    float y = ImGui.GetCursorScreenPos().Y;
                    bool near = y + known >= viewTop - viewHeight && y <= viewTop + viewHeight * 2f;
                    if (near) known = -1f;
                }
                else
                {
                    known = -1f;
                }
                if (known > 0f)
                {
                    ImGui.Dummy(new NVec2(1f, known - spacing));
                    continue;
                }

                float before = ImGui.GetCursorPosY();
                ImGui.PushID(r);
                try
                {
                    DrawRowWhole(row);
                    _rowHeights[row] = ImGui.GetCursorPosY() - before;
                }
                catch (Exception exception)
                {
                    ImGui.TextColored(new NVec4(1f, 0.4f, 0.4f, 1f), "row error");
                    Plugin.Log?.LogWarning("Dear ImGui row \"" + section.Rows[r].Title + "\": " + exception.Message);
                }
                ImGui.PopID();
            }
        }

        // -----------------------------------------------------------------
        // Whole-row clicks
        // -----------------------------------------------------------------
        private NonsenseRow _rowPress;

        /// <summary>
        /// Draws a row; for toggles and buttons the whole row is the hit area,
        /// not only the switch or the button (the name, the empty space, the
        /// subtitle). Small targets were hard to hit with a VR laser, mostly on
        /// the small wrist panel. A widget in the row still wins where it is.
        /// </summary>
        private void DrawRowWhole(NonsenseRow row)
        {
            Action whole = WholeRowAction(row);
            if (whole == null)
            {
                DrawRow(row);
                return;
            }

            NVec2 start = ImGui.GetCursorScreenPos();
            DrawRow(row);
            float left = ImGui.GetWindowPos().X + ImGui.GetStyle().WindowPadding.X * 0.5f;
            float right = ImGui.GetWindowPos().X + ImGui.GetWindowWidth() - ImGui.GetStyle().WindowPadding.X * 0.5f;
            float bottom = ImGui.GetCursorScreenPos().Y - ImGui.GetStyle().ItemSpacing.Y * 0.5f;
            var min = new NVec2(left, start.Y - ImGui.GetStyle().ItemSpacing.Y * 0.5f);
            var max = new NVec2(right, bottom);
            if (max.Y <= min.Y + 2f) return;

            bool released = ImGui.IsMouseReleased(ImGuiMouseButton.Left);
            bool over = ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, max, false) && !ImGui.IsAnyItemHovered()
                        && !_host.GestureScrolling;
            if (over)
            {
                NVec4 hover = ImGui.GetStyle().Colors[(int)ImGuiCol.HeaderHovered];
                ImGui.GetWindowDrawList().AddRectFilled(min, max,
                    ImGuiStyleBuilder.U32(new Color(hover.X, hover.Y, hover.Z, 0.12f)), ImGui.GetStyle().FrameRounding);
                if (ImGui.IsMouseClicked(ImGuiMouseButton.Left)) _rowPress = row;
                if (released && _rowPress == row)
                {
                    _rowPress = null;
                    Run(whole);
                    return;
                }
            }
            if (released && _rowPress == row) _rowPress = null;
        }

        /// <summary>What clicking anywhere on the row does (null: only its widgets click).</summary>
        private static Action WholeRowAction(NonsenseRow row)
        {
            switch (row)
            {
                case NonsenseToggleRow toggle:
                    if (!toggle.Enabled || toggle.Set == null) return null;
                    return () => toggle.Set(!(toggle.Get != null && toggle.Get()));
                case NonsenseModRow mod:
                    if (mod.IsToggle)
                    {
                        if (mod.SetEnabled == null) return null;
                        return () => mod.SetEnabled(!(mod.GetEnabled != null && mod.GetEnabled()));
                    }
                    return mod.Activate;
                case NonsenseButtonRow button:
                    return button.Click;
                default:
                    return null;
            }
        }

        // -----------------------------------------------------------------
        // On-screen keyboard (VR)
        // -----------------------------------------------------------------
        private static readonly object SearchTarget = new object();
        private static readonly string[] KeyRows = { "1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm" };

        private bool _kbOpen;
        private object _kbTarget;     // SearchTarget or a NonsenseTextFieldRow
        private string _kbBuffer = string.Empty;
        private bool _kbShift;

        private void OpenKeyboard(object target, string text)
        {
            _kbTarget = target;
            _kbBuffer = text ?? string.Empty;
            _kbOpen = true;
        }

        private void KeyboardChanged()
        {
            if (_kbTarget == SearchTarget) _search = _kbBuffer;
        }

        private void KeyboardEnter()
        {
            var field = _kbTarget as NonsenseTextFieldRow;
            if (field != null && field.Set != null)
            {
                string value = _kbBuffer;
                Run(() => field.Set(value));
            }
            _kbOpen = false;
            _kbTarget = null;
        }

        // The VR keyboard is its own panel (ImGuiHost.Keyboard.cs), typed on
        // with both hands; it reads and edits the text through these.
        internal bool KeyboardOpen
        {
            get { return _kbOpen; }
        }

        internal bool KeyboardShift
        {
            get { return _kbShift; }
        }

        internal string KeyboardText
        {
            get { return _kbBuffer; }
        }

        internal string KeyboardLabel
        {
            get
            {
                var field = _kbTarget as NonsenseTextFieldRow;
                return _kbTarget == SearchTarget ? "Search" : field != null ? Clean(field.Title) : "Text";
            }
        }

        internal void CloseKeyboard()
        {
            _kbOpen = false;
            _kbTarget = null;
            _kbShift = false;
        }

        /// <summary>One key from the VR keyboard: a character, or Back, Shift, Space, Clear, Enter or Close.</summary>
        internal void KeyboardKey(string key)
        {
            if (!_kbOpen || string.IsNullOrEmpty(key)) return;
            var field = _kbTarget as NonsenseTextFieldRow;
            int maxLength = field != null ? field.MaxLength : 64;
            switch (key)
            {
                case "Back":
                    if (_kbBuffer.Length > 0)
                    {
                        _kbBuffer = _kbBuffer.Substring(0, _kbBuffer.Length - 1);
                        KeyboardChanged();
                    }
                    return;
                case "Shift":
                    _kbShift = !_kbShift;
                    return;
                case "Space":
                    key = " ";
                    break;
                case "Clear":
                    _kbBuffer = string.Empty;
                    KeyboardChanged();
                    return;
                case "Enter":
                    KeyboardEnter();
                    return;
                case "Close":
                    CloseKeyboard();
                    return;
            }
            if (_kbBuffer.Length + key.Length > maxLength) return;
            if (_kbShift && key.Length == 1 && char.IsLetter(key[0]))
            {
                key = key.ToUpperInvariant();
                _kbShift = false;
            }
            _kbBuffer += key;
            KeyboardChanged();
        }

        /// <summary>Fallback: an ImGui keyboard window along the bottom of the VR panel (if the separate keyboard can't start).</summary>
        private void DrawKeyboard(int width, int height)
        {
            float keyW = Mathf.Clamp(width / 15f, 56f, 96f);
            float keyH = ImGui.GetFrameHeight() * 1.6f;
            ImGui.SetNextWindowPos(new NVec2(width * 0.5f, height - 10f), ImGuiCond.Always, new NVec2(0.5f, 1f));
            ImGui.SetNextWindowBgAlpha(0.97f);
            if (!ImGui.Begin("Keyboard###nonsense_kb", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove |
                                                       ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings))
            {
                ImGui.End();
                return;
            }

            // What you are typing.
            var field = _kbTarget as NonsenseTextFieldRow;
            string label = _kbTarget == SearchTarget ? "Search" : field != null ? Clean(field.Title) : "Text";
            ImGui.AlignTextToFramePadding();
            ImGui.TextDisabled(Esc(label) + ":");
            ImGui.SameLine();
            ImGui.TextUnformatted(_kbBuffer + "_");

            int maxLength = field != null ? field.MaxLength : 64;
            for (int r = 0; r < KeyRows.Length; r++)
            {
                string row = KeyRows[r];
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + r * keyW * 0.25f);
                for (int k = 0; k < row.Length; k++)
                {
                    if (k > 0) ImGui.SameLine();
                    char c = _kbShift ? char.ToUpperInvariant(row[k]) : row[k];
                    if (ImGui.Button(c + "##k" + r + "_" + k, new NVec2(keyW, keyH)) && _kbBuffer.Length < maxLength)
                    {
                        _kbBuffer += c;
                        if (_kbShift) _kbShift = false;
                        KeyboardChanged();
                    }
                }
                if (r == 3)
                {
                    ImGui.SameLine();
                    if (ImGui.Button("⌫ Back##kb_bs", new NVec2(keyW * 1.6f, keyH)) && _kbBuffer.Length > 0)
                    {
                        _kbBuffer = _kbBuffer.Substring(0, _kbBuffer.Length - 1);
                        KeyboardChanged();
                    }
                }
            }

            if (_kbShift) ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonActive]);
            if (ImGui.Button("Shift##kb_shift", new NVec2(keyW * 1.6f, keyH))) _kbShift = !_kbShift;
            if (_kbShift) ImGui.PopStyleColor();
            ImGui.SameLine();
            foreach (string symbol in new[] { "-", "_", ".", "#", "@" })
            {
                if (ImGui.Button(symbol + "##kb_s" + symbol, new NVec2(keyW * 0.8f, keyH)) && _kbBuffer.Length < maxLength)
                {
                    _kbBuffer += symbol;
                    KeyboardChanged();
                }
                ImGui.SameLine();
            }
            if (ImGui.Button("Space##kb_sp", new NVec2(keyW * 3f, keyH)) && _kbBuffer.Length < maxLength)
            {
                _kbBuffer += " ";
                KeyboardChanged();
            }
            ImGui.SameLine();
            if (ImGui.Button("Clear##kb_clr", new NVec2(keyW * 1.3f, keyH)))
            {
                _kbBuffer = string.Empty;
                KeyboardChanged();
            }
            ImGui.SameLine();
            if (ImGui.Button("Enter##kb_ok", new NVec2(keyW * 1.6f, keyH))) KeyboardEnter();
            ImGui.SameLine();
            if (ImGui.Button("Close##kb_x", new NVec2(keyW * 1.3f, keyH)))
            {
                _kbOpen = false;
                _kbTarget = null;
            }
            ImGui.End();
        }

        /// <summary>A text box drawn as a button (VR): click it to type with the on-screen keyboard.</summary>
        private static bool FieldButton(string id, string text, float width, bool active, bool placeholder)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetStyle().Colors[(int)(active ? ImGuiCol.FrameBgActive : ImGuiCol.FrameBg)]);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBgHovered]);
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBgActive]);
            if (placeholder) ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
            ImGui.PushStyleVar(ImGuiStyleVar.ButtonTextAlign, new NVec2(0f, 0.5f));
            bool clicked = ImGui.Button(text + id, new NVec2(width, 0f));
            ImGui.PopStyleVar();
            if (placeholder) ImGui.PopStyleColor();
            ImGui.PopStyleColor(3);
            return clicked;
        }

        private void DrawSearch(string query)
        {
            ImGui.TextDisabled("Results for \"" + Esc(query) + "\"");
            int shown = 0;
            for (int p = 0; p < _pages.Count && shown < 80; p++)
            {
                NonsensePage page = _pages[p];
                for (int s = 0; s < page.Sections.Count && shown < 80; s++)
                {
                    NonsenseSection section = page.Sections[s];
                    bool header = false;
                    for (int r = 0; r < section.Rows.Count && shown < 80; r++)
                    {
                        NonsenseRow row = section.Rows[r];
                        if (row is NonsenseSubheaderRow) continue;
                        string text = row.SearchText ?? string.Empty;
                        if (text.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                            section.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;

                        if (!header)
                        {
                            header = true;
                            ImGui.PushID(p * 1000 + s);
                            ImGui.Spacing();
                            ImGui.SeparatorText(Clean(page.Title) + " › " + Clean(section.Title));
                            if (ImGui.IsItemClicked()) { _search = string.Empty; Go(page, true); }
                            Tip("Click to open this page");
                            ImGui.PopID();
                        }
                        ImGui.PushID(p * 100000 + s * 1000 + r);
                        DrawRowWhole(row);
                        ImGui.PopID();
                        shown++;
                    }
                }
            }
            if (shown == 0) ImGui.TextDisabled("Nothing matches. Try a shorter word.");
        }

        // -----------------------------------------------------------------
        // Rows (classic ImGui: control first, label to its right)
        // -----------------------------------------------------------------
        private float ItemWidth
        {
            get { return Mathf.Clamp(ImGui.GetContentRegionAvail().X * 0.42f, 150f, 380f); }
        }

        private static string Id(NonsenseRow row, string suffix)
        {
            string id;
            if (IdCache.TryGetValue(row, out id)) return id;
            id = Clean(row.Title) + "##" + suffix;
            IdCache[row] = id;
            return id;
        }

        // -----------------------------------------------------------------
        // Card rows: label on the left, the control on the right
        // -----------------------------------------------------------------
        private readonly Dictionary<uint, float> _switchAnim = new Dictionary<uint, float>();

        private float ControlWidth
        {
            get { return Mathf.Clamp(ImGui.GetContentRegionAvail().X * 0.46f, 120f, 300f); }
        }

        /// <summary>The row title on the left; leaves the cursor where a control of <paramref name="width"/> ends at the right edge.</summary>
        private static void RowLabel(string title, string tip, float width, bool highlight = false)
        {
            float start = ImGui.GetCursorPosX();
            float avail = ImGui.GetContentRegionAvail().X;
            ImGui.AlignTextToFramePadding();
            if (highlight) ImGui.PushStyleColor(ImGuiCol.Text, new NVec4(0.55f, 0.95f, 0.6f, 1f));
            ImGui.TextUnformatted(Clean(title));
            if (highlight) ImGui.PopStyleColor();
            Tip(tip);
            ImGui.SameLine(Mathf.Max(ImGui.GetCursorPosX() + 4f, start + avail - width));
        }

        private static float ButtonWidth(string text)
        {
            return ImGui.CalcTextSize(text).X + ImGui.GetStyle().FramePadding.X * 2f;
        }

        private float SwitchWidth
        {
            get { return SkinOn ? SkinCheckWidth() : Mathf.Round(ImGui.GetFrameHeight() * 0.78f) * 1.85f; }
        }

        /// <summary>An on/off switch (pill with a sliding knob). True when clicked.</summary>
        private bool Switch(string id, ref bool value)
        {
            if (SkinOn) return PCheck(id, ref value);
            float h = ImGui.GetFrameHeight();
            float th = Mathf.Round(h * 0.78f);
            float tw = th * 1.85f;
            uint key = ImGui.GetID(id);
            NVec2 pos = ImGui.GetCursorScreenPos();
            bool pressed = ImGui.InvisibleButton(id, new NVec2(tw, h));
            if (pressed) value = !value;
            bool hovered = ImGui.IsItemHovered();

            float t;
            if (!_switchAnim.TryGetValue(key, out t)) t = value ? 1f : 0f;
            t = Mathf.MoveTowards(t, value ? 1f : 0f, ImGui.GetIO().DeltaTime * 9f);
            _switchAnim[key] = t;

            NVec4 off = ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBg];
            Color offColor = new Color(off.X, off.Y, off.Z, Mathf.Max(off.W, 0.85f));
            if (hovered) offColor = Color.Lerp(offColor, Color.white, 0.08f);
            Color track = Color.Lerp(offColor, ImGuiStyleBuilder.Accent(_config), t);
            float y = pos.Y + (h - th) * 0.5f;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(new NVec2(pos.X, y), new NVec2(pos.X + tw, y + th), ImGuiStyleBuilder.U32(track), th * 0.5f);
            float r = th * 0.5f - 2.5f;
            float cx = pos.X + th * 0.5f + t * (tw - th);
            Color knob = Color.Lerp(new Color(0.78f, 0.79f, 0.83f, 1f), Color.white, t);
            draw.AddCircleFilled(new NVec2(cx, y + th * 0.5f), r, ImGuiStyleBuilder.U32(knob), 24);
            return pressed;
        }

        /// <summary>The card version of a row. False for row types that keep their usual look.</summary>
        private bool DrawCardRow(NonsenseRow row)
        {
            if (SkinOn && DrawPRow(row)) return true;
            switch (row)
            {
                case NonsenseToggleRow toggle:
                {
                    bool value = toggle.Get != null && toggle.Get();
                    float gear = toggle.OpenSettings != null ? ButtonWidth("...") + 6f : 0f;
                    RowLabel(toggle.Title, toggle.Subtitle, SwitchWidth + gear);
                    if (toggle.OpenSettings != null)
                    {
                        if (ImGui.SmallButton("...##set")) Run(toggle.OpenSettings);
                        Tip("Settings");
                        ImGui.SameLine(0f, 6f);
                    }
                    if (!toggle.Enabled) ImGui.BeginDisabled();
                    if (Switch("##sw", ref value) && toggle.Set != null) Run(() => toggle.Set(value));
                    if (!toggle.Enabled) ImGui.EndDisabled();
                    Tip(toggle.Title, toggle.Subtitle);
                    return true;
                }

                case NonsenseSliderRow slider:
                {
                    float value = slider.Get != null ? slider.Get() : slider.Min;
                    string shown = slider.Format != null ? slider.Format(value) : value.ToString("0.##");
                    float w = ControlWidth;
                    RowLabel(slider.Title, slider.Subtitle, w);
                    ImGui.SetNextItemWidth(w);
                    if (ImGui.SliderFloat("##s", ref value, slider.Min, slider.Max, Esc(Clean(shown))) && slider.Set != null)
                    {
                        float set = value;
                        Run(() => slider.Set(set));
                    }
                    Tip(slider.Title, slider.Subtitle);
                    return true;
                }

                case NonsenseDropdownRow dropdown:
                {
                    int selected = dropdown.Get != null ? dropdown.Get() : 0;
                    string preview = selected >= 0 && selected < dropdown.Options.Length ? Clean(dropdown.Options[selected]) : "-";
                    float w = ControlWidth;
                    RowLabel(dropdown.Title, dropdown.Subtitle, w);
                    ImGui.SetNextItemWidth(w);
                    if (ImGui.BeginCombo("##d", preview))
                    {
                        for (int i = 0; i < dropdown.Options.Length; i++)
                        {
                            int index = i;
                            bool isSelected = i == selected;
                            if (ImGui.Selectable(Clean(dropdown.Options[i]) + "##" + i, isSelected)) Run(() => dropdown.Set(index));
                            if (isSelected) ImGui.SetItemDefaultFocus();
                        }
                        ImGui.EndCombo();
                    }
                    Tip(dropdown.Title, dropdown.Subtitle);
                    return true;
                }

                case NonsenseButtonRow button:
                {
                    string text = Clean(string.IsNullOrEmpty(button.ButtonText) ? button.Title : button.ButtonText);
                    if (string.Equals(text, Clean(button.Title), StringComparison.OrdinalIgnoreCase))
                    {
                        // One wide button, like "Reset Window Position".
                        if (ImGui.Button(text + "##b", new NVec2(-1f, 0f))) Run(button.Click);
                    }
                    else
                    {
                        RowLabel(button.Title, button.Subtitle, Mathf.Max(ButtonWidth(text), 90f));
                        if (ImGui.Button(text + "##b", new NVec2(Mathf.Max(ButtonWidth(text), 90f), 0f))) Run(button.Click);
                    }
                    Tip(button.Title, button.Subtitle);
                    return true;
                }

                case NonsenseDualButtonRow dual:
                {
                    string a = Clean(dual.PrimaryText), b = Clean(dual.SecondaryText);
                    RowLabel(dual.Title, dual.Subtitle, ButtonWidth(a) + ButtonWidth(b) + ImGui.GetStyle().ItemSpacing.X);
                    if (ImGui.Button(a + "##p")) Run(dual.Primary);
                    ImGui.SameLine();
                    if (ImGui.Button(b + "##s")) Run(dual.Secondary);
                    Tip(dual.Title, dual.Subtitle);
                    return true;
                }

                case NonsenseStepperRow stepper:
                {
                    int value = stepper.Get != null ? stepper.Get() : stepper.Min;
                    int edited = value;
                    string format = stepper.Format != null ? Clean(stepper.Format(value)) : null;
                    string title = !string.IsNullOrEmpty(format) && format != value.ToString(CultureInfo.InvariantCulture)
                        ? stepper.Title + "  (" + format + ")" : stepper.Title;
                    float w = Mathf.Min(ControlWidth, 160f);
                    RowLabel(title, stepper.Subtitle, w);
                    ImGui.SetNextItemWidth(w);
                    if (ImGui.InputInt("##st", ref edited) && stepper.Set != null)
                    {
                        int set = Mathf.Clamp(edited, stepper.Min, stepper.Max);
                        if (set != value) Run(() => stepper.Set(set));
                    }
                    Tip(stepper.Title, stepper.Subtitle);
                    return true;
                }

                case NonsenseLabelRow label:
                {
                    string value = Clean(label.GetValue != null ? label.GetValue() : label.Value);
                    bool hot = label.IsHighlighted != null && label.IsHighlighted();
                    if (value.Length == 0) return false;
                    float w = Mathf.Min(ImGui.CalcTextSize(value).X, ImGui.GetContentRegionAvail().X * 0.6f);
                    RowLabel(label.Title, label.Subtitle, w);
                    if (hot) ImGui.PushStyleColor(ImGuiCol.Text, new NVec4(0.55f, 0.95f, 0.6f, 1f));
                    else ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
                    ImGui.TextUnformatted(value);
                    ImGui.PopStyleColor();
                    Tip(label.Title, label.Subtitle);
                    return true;
                }

                case NonsenseTextFieldRow field:
                {
                    if (_host.WorldMode) return false; // VR keeps the tap-to-type box
                    float w = ControlWidth;
                    RowLabel(field.Title, field.Subtitle, w);
                    TextInput(field, "##tf", w);
                    return true;
                }

                case NonsenseSwatchRow swatches:
                {
                    float size = ImGui.GetFrameHeight();
                    RowLabel(swatches.Title, swatches.Subtitle, swatches.Colors.Length * (size + 3f));
                    for (int i = 0; i < swatches.Colors.Length; i++)
                    {
                        int index = i;
                        if (ImGui.ColorButton("##sw" + i, ImGuiStyleBuilder.V(swatches.Colors[i]),
                                ImGuiColorEditFlags.NoTooltip | ImGuiColorEditFlags.NoAlpha, new NVec2(size, size)))
                        {
                            Run(() => swatches.Pick(index));
                        }
                        if (i < swatches.Colors.Length - 1) ImGui.SameLine(0f, 3f);
                    }
                    return true;
                }

                case NonsenseColorWheelRow wheel:
                {
                    Color c = wheel.Get != null ? wheel.Get() : Color.white;
                    NVec4 v = ImGuiStyleBuilder.V(c);
                    string title = Clean(wheel.Title) + (wheel.GetRoleLabel != null ? " (" + Clean(wheel.GetRoleLabel()) + ")" : string.Empty);
                    float w = ControlWidth;
                    RowLabel(title, wheel.Subtitle, w);
                    ImGui.SetNextItemWidth(w);
                    if (ImGui.ColorEdit4("##wheel", ref v,
                            ImGuiColorEditFlags.PickerHueWheel | ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.DisplayHex) && wheel.Set != null)
                    {
                        Color set = new Color(v.X, v.Y, v.Z, c.a);
                        Run(() => wheel.Set(set));
                    }
                    return true;
                }

                case NonsenseModRow mod:
                    WithRightClick(mod, () => DrawModCard(mod));
                    return true;

                default:
                    return false;
            }
        }

        /// <summary>Draws a mod row; right-clicking anywhere on it opens its right-click menu.</summary>
        private void WithRightClick(NonsenseModRow mod, Action draw)
        {
            NVec2 start = ImGui.GetCursorScreenPos();
            draw();
            float end = ImGui.GetCursorScreenPos().Y;
            NVec2 win = ImGui.GetWindowPos();
            var min = new NVec2(win.X, start.Y);
            var max = new NVec2(win.X + ImGui.GetWindowWidth(), Mathf.Max(end, start.Y + ImGui.GetFrameHeight()));
            string id = "##rc_" + mod.Title;
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) &&
                ImGui.IsMouseHoveringRect(min, max))
                ImGui.OpenPopup(id);
            ModPopup(mod, id);
        }

        /// <summary>The right-click menu of a mod (ImGui pop-up).</summary>
        internal void ModPopup(NonsenseModRow mod, string id)
        {
            if (!ImGui.BeginPopup(id)) return;
            ImGui.TextDisabled(Clean(mod.Title));
            ImGui.Separator();
            if (mod.IsToggle)
            {
                bool on = mod.GetEnabled != null && mod.GetEnabled();
                if (ImGui.MenuItem(on ? "Turn off" : "Turn on") && mod.SetEnabled != null) Run(() => mod.SetEnabled(!on));
            }
            else if (mod.Activate != null && ImGui.MenuItem("Run")) Run(mod.Activate);
            if (mod.OpenSettings != null && ImGui.MenuItem("Settings...")) Run(mod.OpenSettings);
            if (mod.Rebind != null && ImGui.MenuItem("Bind a key...")) Run(mod.Rebind);
            bool starred = Favorites.Contains(mod.Title);
            if (ImGui.MenuItem(starred ? "Unstar" : "Star")) Favorites.Toggle(mod.Title);
            if (ImGui.MenuItem("Copy name")) GUIUtility.systemCopyBuffer = Clean(mod.Title);
            ImGui.EndPopup();
        }

        /// <summary>A mod in a card: name on the left; bind, settings and the on/off switch on the right.</summary>
        private void DrawModCard(NonsenseModRow mod)
        {
            bool active = mod.GetActive != null && mod.GetActive();
            string key = mod.GetKeyLabel != null ? mod.GetKeyLabel() : "None";
            string keyText = string.IsNullOrEmpty(key) || key == "None" ? "bind" : key;
            string action = mod.GetActionLabel != null ? mod.GetActionLabel() : "Run";
            action = Clean(string.IsNullOrEmpty(action) ? "Run" : action);
            float spacing = 6f;
            bool starred = Favorites.Contains(mod.Title);
            string star = starred ? "\u2605" : "\u2606";
            float width = ButtonWidth(star) + spacing + (mod.Rebind != null ? ButtonWidth(keyText) + spacing : 0f) +
                          (mod.OpenSettings != null ? ButtonWidth("...") + spacing : 0f) +
                          (mod.IsToggle ? SwitchWidth : Mathf.Max(ButtonWidth(action), 70f));
            RowLabel(mod.Title, mod.Subtitle, width, active);
            if (starred) ImGui.PushStyleColor(ImGuiCol.Text, ImGuiStyleBuilder.V(ImGuiStyleBuilder.Accent(_config)));
            if (ImGui.SmallButton(star + "##star")) Favorites.Toggle(mod.Title);
            if (starred) ImGui.PopStyleColor();
            Tip(starred ? "Unstar" : "Star", starred ? "Remove from the favorites bar on top" : "Pin this mod to the favorites bar on top of the menu");
            ImGui.SameLine(0f, spacing);
            if (mod.Rebind != null)
            {
                if (ImGui.SmallButton(keyText + "##key")) Run(mod.Rebind);
                Tip("Keyboard bind. Controller binds are on the mod's settings page (...).");
                ImGui.SameLine(0f, spacing);
            }
            if (mod.OpenSettings != null)
            {
                if (ImGui.SmallButton("...##gear")) Run(mod.OpenSettings);
                Tip("Settings and controller bind");
                ImGui.SameLine(0f, spacing);
            }
            if (mod.IsToggle)
            {
                bool enabled = mod.GetEnabled != null && mod.GetEnabled();
                if (Switch("##on", ref enabled) && mod.SetEnabled != null)
                {
                    bool set = enabled;
                    Run(() => mod.SetEnabled(set));
                }
                Tip(mod.Title, ModTip(mod, enabled ? (active ? "On (running)" : "On") : "Off", key));
            }
            else
            {
                if (ImGui.Button(action + "##run", new NVec2(Mathf.Max(ButtonWidth(action), 70f), 0f))) Run(mod.Activate);
                Tip(mod.Title, mod.Subtitle);
            }
        }

        /// <summary>A mod's tooltip: what it does, whether it is on, and its key.</summary>
        private static string ModTip(NonsenseModRow mod, string state, string key)
        {
            string text = string.IsNullOrEmpty(mod.Subtitle) ? string.Empty : Clean(mod.Subtitle) + "\n";
            text += state;
            if (!string.IsNullOrEmpty(key) && key != "None") text += "  ·  Key: " + key;
            if (mod.OpenSettings != null) text += "  ·  ... for settings";
            return text;
        }

        /// <summary>The PC text box (shared by both layouts).</summary>
        private void TextInput(NonsenseTextFieldRow field, string id, float width)
        {
            string buffer;
            if (!_textEdits.TryGetValue(field, out buffer)) buffer = field.Get != null ? field.Get() ?? string.Empty : string.Empty;
            ImGui.SetNextItemWidth(width);
            bool enter = ImGui.InputTextWithHint(id, field.Placeholder ?? string.Empty, ref buffer,
                (uint)Mathf.Max(8, field.MaxLength + 1), ImGuiInputTextFlags.EnterReturnsTrue);
            bool active = ImGui.IsItemActive();
            if (active) _textEdits[field] = buffer;
            if ((enter || ImGui.IsItemDeactivatedAfterEdit()) && field.Set != null)
            {
                string set = buffer;
                Run(() => field.Set(set));
                _textEdits.Remove(field);
            }
            else if (!active)
            {
                _textEdits.Remove(field);
            }
            Tip(field.Title, field.Subtitle);
        }

        private void DrawRow(NonsenseRow row)
        {
            if (_inCard && DrawCardRow(row)) return;
            switch (row)
            {
                case NonsenseSubheaderRow sub:
                    ImGui.Spacing();
                    ImGui.TextDisabled(Esc(Clean(sub.Title).ToUpperInvariant()));
                    return;

                case NonsenseLabelRow label:
                {
                    string value = Clean(label.GetValue != null ? label.GetValue() : label.Value);
                    bool hot = label.IsHighlighted != null && label.IsHighlighted();
                    if (hot) ImGui.PushStyleColor(ImGuiCol.Text, new NVec4(0.55f, 0.95f, 0.6f, 1f));
                    ImGui.PushTextWrapPos(0f);
                    ImGui.TextUnformatted(Clean(label.Title) + (value.Length > 0 ? ": " + value : string.Empty));
                    ImGui.PopTextWrapPos();
                    if (hot) ImGui.PopStyleColor();
                    Tip(label.Title, label.Subtitle);
                    return;
                }

                case NonsenseHeroRow hero:
                    ImGui.PushFont(_host.FontTitle);
                    ImGui.TextUnformatted(Clean(hero.Value));
                    ImGui.PopFont();
                    ImGui.TextDisabled(Esc(Clean(hero.Title)));
                    Tip(hero.Title, hero.Subtitle);
                    return;

                case NonsenseToggleRow toggle:
                {
                    bool value = toggle.Get != null && toggle.Get();
                    if (!toggle.Enabled) ImGui.BeginDisabled();
                    if (ImGui.Checkbox(Id(toggle, "t"), ref value) && toggle.Set != null) Run(() => toggle.Set(value));
                    if (!toggle.Enabled) ImGui.EndDisabled();
                    Tip(toggle.Title, toggle.Subtitle);
                    if (toggle.OpenSettings != null)
                    {
                        ImGui.SameLine();
                        if (ImGui.SmallButton("...##set")) Run(toggle.OpenSettings);
                        Tip("Settings");
                    }
                    return;
                }

                case NonsenseSliderRow slider:
                {
                    float value = slider.Get != null ? slider.Get() : slider.Min;
                    string shown = slider.Format != null ? slider.Format(value) : value.ToString("0.##");
                    ImGui.SetNextItemWidth(ItemWidth);
                    if (ImGui.SliderFloat(Id(slider, "s"), ref value, slider.Min, slider.Max, Esc(Clean(shown))) && slider.Set != null)
                    {
                        float set = value;
                        Run(() => slider.Set(set));
                    }
                    Tip(slider.Title, slider.Subtitle);
                    return;
                }

                case NonsenseButtonRow button:
                {
                    string text = Clean(string.IsNullOrEmpty(button.ButtonText) ? button.Title : button.ButtonText);
                    if (ImGui.Button(text + "##b")) Run(button.Click);
                    Tip(button.Title, button.Subtitle);
                    if (!string.Equals(text, Clean(button.Title), StringComparison.OrdinalIgnoreCase))
                    {
                        ImGui.SameLine();
                        ImGui.AlignTextToFramePadding();
                        ImGui.TextUnformatted(Clean(button.Title));
                        Tip(button.Title, button.Subtitle);
                    }
                    return;
                }

                case NonsenseDualButtonRow dual:
                    if (ImGui.Button(Clean(dual.PrimaryText) + "##p")) Run(dual.Primary);
                    ImGui.SameLine();
                    if (ImGui.Button(Clean(dual.SecondaryText) + "##s")) Run(dual.Secondary);
                    ImGui.SameLine();
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextUnformatted(Clean(dual.Title));
                    Tip(dual.Title, dual.Subtitle);
                    return;

                case NonsenseCosmeticRow cosmetic:
                {
                    // The cosmetic's picture in a rounded frame, then name + buttons.
                    float size = Mathf.Round(ImGui.GetFrameHeight() * 2.1f);
                    NVec2 at = ImGui.GetCursorScreenPos();
                    ImDrawListPtr draw = ImGui.GetWindowDrawList();
                    NVec4 frame = ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBg];
                    draw.AddRectFilled(at, new NVec2(at.X + size, at.Y + size),
                        ImGuiStyleBuilder.U32(new Color(frame.X, frame.Y, frame.Z, Mathf.Max(0.6f, frame.W))), 8f);
                    if (cosmetic.Icon != null) DrawSprite(draw, cosmetic.Icon, at, size, 4f);
                    ImGui.Dummy(new NVec2(size, size));
                    Tip(cosmetic.Title, cosmetic.Subtitle);
                    ImGui.SameLine(0f, 10f);
                    ImGui.BeginGroup();
                    ImGui.PushFont(_host.FontBold);
                    ImGui.TextUnformatted(Clean(cosmetic.Title));
                    ImGui.PopFont();
                    if (!string.IsNullOrEmpty(cosmetic.Subtitle)) ImGui.TextDisabled(Esc(Clean(cosmetic.Subtitle)));
                    if (!cosmetic.Available) ImGui.BeginDisabled();
                    if (ImGui.SmallButton((cosmetic.Owned ? "Wear" : "Try on") + "##try")) Run(cosmetic.TryOn);
                    Tip(cosmetic.Owned ? "Wear" : "Try on", cosmetic.Owned ? "Put this cosmetic on" : "Try it on");
                    ImGui.SameLine();
                    if (ImGui.SmallButton((cosmetic.Owned ? "Owned" : cosmetic.InCart ? "In cart" : "Cart") + "##cart")) Run(cosmetic.Cart);
                    if (!cosmetic.Available) ImGui.EndDisabled();
                    ImGui.EndGroup();
                    return;
                }

                case NonsensePlayerRow player:
                    DrawPlayer(player);
                    return;

                case NonsensePortraitRow portrait:
                {
                    Color color = portrait.GetColor != null ? portrait.GetColor() : Color.gray;
                    ImGui.ColorButton("##pc", ImGuiStyleBuilder.V(color), ImGuiColorEditFlags.NoTooltip, new NVec2(ImGui.GetFrameHeight(), ImGui.GetFrameHeight()));
                    ImGui.SameLine();
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextUnformatted(Clean(portrait.Title) + (string.IsNullOrEmpty(portrait.Subtitle) ? string.Empty : " - " + Clean(portrait.Subtitle)));
                    return;
                }

                case NonsenseStepperRow stepper:
                {
                    int value = stepper.Get != null ? stepper.Get() : stepper.Min;
                    int edited = value;
                    ImGui.SetNextItemWidth(ItemWidth);
                    if (ImGui.InputInt(Id(stepper, "st"), ref edited) && stepper.Set != null)
                    {
                        int set = Mathf.Clamp(edited, stepper.Min, stepper.Max);
                        if (set != value) Run(() => stepper.Set(set));
                    }
                    string format = stepper.Format != null ? Clean(stepper.Format(value)) : null;
                    if (!string.IsNullOrEmpty(format) && format != value.ToString(CultureInfo.InvariantCulture))
                    {
                        ImGui.SameLine();
                        ImGui.TextDisabled("(" + Esc(format) + ")");
                    }
                    Tip(stepper.Title, stepper.Subtitle);
                    return;
                }

                case NonsenseRadioRow radio:
                {
                    int selected = radio.Get != null ? radio.Get() : 0;
                    for (int i = 0; i < radio.Options.Length; i++)
                    {
                        int index = i;
                        if (ImGui.RadioButton(Clean(radio.Options[i]) + "##" + i, selected == i)) Run(() => radio.Set(index));
                        ImGui.SameLine();
                    }
                    ImGui.TextUnformatted(Clean(radio.Title));
                    Tip(radio.Title, radio.Subtitle);
                    return;
                }

                case NonsenseDropdownRow dropdown:
                {
                    int selected = dropdown.Get != null ? dropdown.Get() : 0;
                    string preview = selected >= 0 && selected < dropdown.Options.Length ? Clean(dropdown.Options[selected]) : "-";
                    ImGui.SetNextItemWidth(ItemWidth);
                    if (ImGui.BeginCombo(Id(dropdown, "d"), preview))
                    {
                        for (int i = 0; i < dropdown.Options.Length; i++)
                        {
                            int index = i;
                            bool isSelected = i == selected;
                            if (ImGui.Selectable(Clean(dropdown.Options[i]) + "##" + i, isSelected)) Run(() => dropdown.Set(index));
                            if (isSelected) ImGui.SetItemDefaultFocus();
                        }
                        ImGui.EndCombo();
                    }
                    Tip(dropdown.Title, dropdown.Subtitle);
                    return;
                }

                case NonsenseModRow mod:
                    WithRightClick(mod, () => DrawMod(mod));
                    return;

                case NonsensePresetRow preset:
                    DrawPreset(preset);
                    return;

                case NonsenseTextFieldRow field:
                {
                    string buffer;
                    if (!_textEdits.TryGetValue(field, out buffer)) buffer = field.Get != null ? field.Get() ?? string.Empty : string.Empty;

                    if (_host.WorldMode)
                    {
                        // VR: tap the box, type on the ImGui keyboard, Enter saves.
                        bool editing = _kbOpen && _kbTarget == field;
                        string shown = editing ? _kbBuffer : buffer;
                        if (FieldButton("##tf", string.IsNullOrEmpty(shown) ? (field.Placeholder ?? string.Empty) : shown,
                                ItemWidth, editing, string.IsNullOrEmpty(shown)))
                        {
                            OpenKeyboard(field, buffer);
                        }
                        ImGui.SameLine();
                        ImGui.AlignTextToFramePadding();
                        ImGui.TextUnformatted(Clean(field.Title));
                        Tip(field.Title, field.Subtitle);
                        return;
                    }

                    ImGui.SetNextItemWidth(ItemWidth);
                    bool enter = ImGui.InputTextWithHint(Id(field, "tf"), field.Placeholder ?? string.Empty, ref buffer,
                        (uint)Mathf.Max(8, field.MaxLength + 1), ImGuiInputTextFlags.EnterReturnsTrue);
                    bool active = ImGui.IsItemActive();
                    if (active) _textEdits[field] = buffer;
                    if ((enter || ImGui.IsItemDeactivatedAfterEdit()) && field.Set != null)
                    {
                        string set = buffer;
                        Run(() => field.Set(set));
                        _textEdits.Remove(field);
                    }
                    else if (!active)
                    {
                        _textEdits.Remove(field);
                    }
                    Tip(field.Title, field.Subtitle);
                    return;
                }

                case NonsenseSwatchRow swatches:
                {
                    float size = ImGui.GetFrameHeight();
                    for (int i = 0; i < swatches.Colors.Length; i++)
                    {
                        int index = i;
                        if (ImGui.ColorButton("##sw" + i, ImGuiStyleBuilder.V(swatches.Colors[i]),
                                ImGuiColorEditFlags.NoTooltip | ImGuiColorEditFlags.NoAlpha, new NVec2(size, size)))
                        {
                            Run(() => swatches.Pick(index));
                        }
                        ImGui.SameLine(0f, 3f);
                    }
                    ImGui.SameLine();
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextUnformatted(Clean(swatches.Title));
                    Tip(swatches.Title, swatches.Subtitle);
                    return;
                }

                case NonsenseConsoleRow console:
                {
                    ImGui.BeginChild("##console", new NVec2(0f, 240f), ImGuiChildFlags.Borders, ImGuiWindowFlags.HorizontalScrollbar);
                    bool atBottom = ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - 4f;
                    ImGui.TextUnformatted(Clean(console.GetText()));
                    if (atBottom) ImGui.SetScrollHereY(1f);
                    ImGui.EndChild();
                    return;
                }

                case NonsenseChipRow chips:
                {
                    int selected = chips.Get != null ? chips.Get() : 0;
                    for (int i = 0; i < chips.Options.Length; i++)
                    {
                        int index = i;
                        if (ImGui.RadioButton(Clean(chips.Options[i]) + "##c" + i, selected == i) && chips.Set != null) Run(() => chips.Set(index));
                        ImGui.SameLine();
                    }
                    ImGui.TextUnformatted(Clean(chips.Title));
                    return;
                }

                case NonsenseColorWheelRow wheel:
                {
                    Color c = wheel.Get != null ? wheel.Get() : Color.white;
                    NVec4 v = ImGuiStyleBuilder.V(c);
                    string label = Clean(wheel.Title) + (wheel.GetRoleLabel != null ? " (" + Clean(wheel.GetRoleLabel()) + ")" : string.Empty);
                    ImGui.SetNextItemWidth(ItemWidth);
                    if (ImGui.ColorEdit4(label + "##wheel", ref v,
                            ImGuiColorEditFlags.PickerHueWheel | ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.DisplayHex) && wheel.Set != null)
                    {
                        Color set = new Color(v.X, v.Y, v.Z, c.a);
                        Run(() => wheel.Set(set));
                    }
                    Tip(wheel.Title, wheel.Subtitle);
                    return;
                }

                case NonsensePreviewRow preview:
                    DrawThemePreview(preview);
                    return;

                case NonsenseImageRow image:
                    DrawImageRow(image);
                    return;

                default:
                    ImGui.TextUnformatted(Clean(row.Title));
                    ImGui.SameLine();
                    ImGui.TextDisabled("(Nonsense window only)");
                    return;
            }
        }

        private void DrawMod(NonsenseModRow mod)
        {
            bool active = mod.GetActive != null && mod.GetActive();
            if (mod.IsToggle)
            {
                bool enabled = mod.GetEnabled != null && mod.GetEnabled();
                if (active) ImGui.PushStyleColor(ImGuiCol.Text, new NVec4(0.55f, 0.95f, 0.6f, 1f));
                if (ImGui.Checkbox(Clean(mod.Title) + "##on", ref enabled) && mod.SetEnabled != null)
                {
                    bool set = enabled;
                    Run(() => mod.SetEnabled(set));
                }
                if (active) ImGui.PopStyleColor();
            }
            else
            {
                string action = mod.GetActionLabel != null ? mod.GetActionLabel() : "Run";
                if (ImGui.Button(Clean(string.IsNullOrEmpty(action) ? "Run" : action) + "##run")) Run(mod.Activate);
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(Clean(mod.Title));
            }
            Tip(mod.Title, mod.Subtitle);

            // Bind + settings, pushed to the right edge.
            string key = mod.GetKeyLabel != null ? mod.GetKeyLabel() : "None";
            string keyText = string.IsNullOrEmpty(key) || key == "None" ? "bind" : key;
            float keyW = ImGui.CalcTextSize(keyText).X + ImGui.GetStyle().FramePadding.X * 2f;
            float gearW = ImGui.CalcTextSize("...").X + ImGui.GetStyle().FramePadding.X * 2f;
            float needed = (mod.Rebind != null ? keyW + 6f : 0f) + (mod.OpenSettings != null ? gearW + 6f : 0f);
            ImGui.SameLine(Mathf.Max(ImGui.GetCursorPosX() + 6f, ImGui.GetWindowWidth() - needed - ImGui.GetStyle().WindowPadding.X - ImGui.GetStyle().ScrollbarSize));
            if (mod.Rebind != null)
            {
                if (ImGui.SmallButton(keyText + "##key")) Run(mod.Rebind);
                Tip("Keyboard bind. Controller binds are on the mod's settings page (...).");
                ImGui.SameLine();
            }
            if (mod.OpenSettings != null)
            {
                if (ImGui.SmallButton("...##gear")) Run(mod.OpenSettings);
                Tip("Settings and controller bind");
            }
            else
            {
                ImGui.NewLine();
            }
        }

        /// <summary>A player as an expandable tree node, like a classic room list.</summary>
        private void DrawPlayer(NonsensePlayerRow player)
        {
            // Left the room: just drop the row (no list refresh).
            if (!NonsenseMenu.Mods.Player.PlayerRoster.Contains(player.UserId)) return;
            bool selected = player.IsSelected != null && player.IsSelected();
            bool muted = player.IsMuted != null && player.IsMuted();
            bool tapping = player.IsTapping != null && player.IsTapping();
            string label = Clean(player.Title) + (string.IsNullOrEmpty(player.IdDisplay) ? string.Empty : " - " + Clean(player.IdDisplay)) +
                           (tapping ? "  [TAP]" : string.Empty) + (muted ? "  [muted]" : string.Empty);

            if (Simple)
            {
                DrawPlayerSimple(player, label, selected, muted);
                return;
            }

            // Their real gorilla, live (head, hands and cosmetics move).
            float size = Mathf.Round(ImGui.GetFrameHeight() * 1.75f);
            NVec2 at = ImGui.GetCursorScreenPos();
            Func<VRRig> getRig = player.GetRig;
            if (getRig == null)
            {
                string id = player.UserId;
                getRig = () => NonsenseMenu.Mods.Player.PlayerActions.FindRigObject(NonsenseMenu.Mods.Player.PlayerActions.FindPlayer(id));
            }
            Color tint = player.GetColor != null ? player.GetColor() : Color.gray;
            DrawPortrait("pl:" + player.UserId, getRig, tint, at, size);
            ImGui.Dummy(new NVec2(size, size));
            if (ImGui.IsItemClicked()) OpenPlayerCard(player);
            Tip(player.Title, "Their gorilla, live. Click it for their player card with a live camera.");
            ImGui.SameLine(0f, 10f);
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (size - ImGui.GetFrameHeight()) * 0.5f);

            ImGuiTreeNodeFlags flags = ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.FramePadding |
                                       (selected ? ImGuiTreeNodeFlags.Selected : ImGuiTreeNodeFlags.None);
            bool expanded = ImGui.TreeNodeEx(label + "##pl" + player.UserId, flags);

            // Platform badge right after the name: [QUEST] green, [STEAM] blue, [PC] purple.
            string platform = NonsenseMenu.Mods.Player.PlayerActions.PlatformTag(
                NonsenseMenu.Mods.Player.PlayerActions.FindPlayer(player.UserId), null);
            if (platform != null)
            {
                NVec2 nodeMin = ImGui.GetItemRectMin();
                NVec2 nodeMax = ImGui.GetItemRectMax();
                float labelEnd = nodeMin.X + ImGui.GetTreeNodeToLabelSpacing() + ImGui.CalcTextSize(label).X + 8f;
                string badge = "[" + platform.ToUpperInvariant() + "]";
                float y = nodeMin.Y + (nodeMax.Y - nodeMin.Y - ImGui.GetFontSize()) * 0.5f;
                ImGui.GetWindowDrawList().AddText(new NVec2(labelEnd, y),
                    ImGuiStyleBuilder.U32(NonsenseMenu.Mods.Player.PlayerActions.PlatformColor(platform)), badge);
            }
            ImGui.Dummy(new NVec2(1f, 2f));
            if (!expanded) return;

            if (!string.IsNullOrEmpty(player.Subtitle)) ImGui.TextUnformatted(Clean(player.Subtitle));
            if (!string.IsNullOrEmpty(player.UserId)) ImGui.TextUnformatted("User ID: " + Clean(player.UserId));
            if (player.GetColor != null)
            {
                Color color = player.GetColor();
                ImGui.ColorButton("##pc", ImGuiStyleBuilder.V(color), ImGuiColorEditFlags.NoTooltip, new NVec2(ImGui.GetTextLineHeight(), ImGui.GetTextLineHeight()));
                ImGui.SameLine();
                ImGui.TextUnformatted("Color (0-9): " +
                                      Mathf.RoundToInt(color.r * 9f) + "," + Mathf.RoundToInt(color.g * 9f) + "," + Mathf.RoundToInt(color.b * 9f));
            }

            ImGui.SeparatorText("Actions");
            if (ImGui.Button("View##v")) OpenPlayerCard(player);
            Tip("View", "Player card: live camera, stats and quick actions");
            ImGui.SameLine();
            if (ImGui.Button("Open##o")) Run(player.Open);
            Tip("Open", "This player's page: teleport, follow, info and more");
            ImGui.SameLine();
            if (ImGui.Button((muted ? "Unmute" : "Mute") + "##m")) Run(player.ToggleMute);
            Tip(muted ? "Unmute" : "Mute", "Only for you: stop or start hearing this player");
            ImGui.SameLine();
            if (ImGui.Button("Copy ID##c")) Run(player.CopyId);
            Tip("Copy ID", "Copy this player's user ID to the clipboard");
            ImGui.SameLine();
            if (ImGui.Button("Copy name##n")) Run(player.CopyName);
            Tip("Copy name", "Copy this player's name to the clipboard");
            ImGui.SameLine();
            if (ImGui.Button("Report##r")) Run(player.Report);
            Tip("Report", "Open the game's report menu for this player");
            ImGui.TreePop();
        }

        /// <summary>Simple mode player row: "[Steam] NAME - ID" tree node, details and actions inside.</summary>
        private void DrawPlayerSimple(NonsensePlayerRow player, string label, bool selected, bool muted)
        {
            NetPlayer net = NonsenseMenu.Mods.Player.PlayerActions.FindPlayer(player.UserId);
            string platform = NonsenseMenu.Mods.Player.PlayerActions.PlatformTag(net, null);
            string prefix = platform != null ? "[" + platform + "] " : string.Empty;
            string name = net != null ? NonsenseMenu.Mods.Player.PlayerActions.SafeName(net) : Clean(player.Title);
            label = name.ToUpperInvariant() + (string.IsNullOrEmpty(player.UserId) ? string.Empty : " - " + Clean(player.UserId)) +
                    (muted ? "  [muted]" : string.Empty);

            ImGuiTreeNodeFlags flags = ImGuiTreeNodeFlags.SpanAvailWidth |
                                       (selected ? ImGuiTreeNodeFlags.Selected : ImGuiTreeNodeFlags.None);
            bool expanded = ImGui.TreeNodeEx("##spl" + player.UserId, flags);
            NVec2 min = ImGui.GetItemRectMin();
            NVec2 max = ImGui.GetItemRectMax();
            float x = min.X + ImGui.GetTreeNodeToLabelSpacing();
            float y = min.Y + (max.Y - min.Y - ImGui.GetFontSize()) * 0.5f;
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            if (prefix.Length > 0)
            {
                draw.AddText(new NVec2(x, y), ImGuiStyleBuilder.U32(NonsenseMenu.Mods.Player.PlayerActions.PlatformColor(platform)), prefix);
                x += ImGui.CalcTextSize(prefix).X;
            }
            draw.AddText(new NVec2(x, y), ImGui.GetColorU32(ImGuiCol.Text), label);
            if (!expanded) return;

            if (!string.IsNullOrEmpty(player.UserId)) ImGui.TextUnformatted("User ID: " + Clean(player.UserId));
            ImGui.TextUnformatted("Platform: " + (platform ?? "Unknown"));
            VRRig rig = player.GetRig != null ? player.GetRig() : NonsenseMenu.Mods.Player.PlayerActions.FindRigObject(net);
            if (rig != null)
            {
                int fps = NonsenseMenu.Mods.Player.PlayerActions.GetRigFps(rig);
                if (fps >= 0) ImGui.TextUnformatted("FPS: " + fps);
            }
            try { if (net != null && net.IsMasterClient) ImGui.TextUnformatted("Master client"); } catch { }
            if (!string.IsNullOrEmpty(player.Subtitle)) ImGui.TextDisabled(Clean(player.Subtitle));
            if (player.GetColor != null)
            {
                Color color = player.GetColor();
                ImGui.TextUnformatted("Color (0-9): " +
                                      Mathf.RoundToInt(color.r * 9f) + "," + Mathf.RoundToInt(color.g * 9f) + "," + Mathf.RoundToInt(color.b * 9f));
            }
            ImGui.SeparatorText("Actions");
            if (ImGui.Button("Goto##sg")) GotoPlayer(net, name);
            ImGui.SameLine();
            if (ImGui.Button("View##sv")) OpenPlayerCard(player);
            ImGui.SameLine();
            if (ImGui.Button("Open##so")) Run(player.Open);
            ImGui.SameLine();
            if (ImGui.Button((muted ? "Unmute" : "Mute") + "##sm")) Run(player.ToggleMute);
            ImGui.SameLine();
            if (ImGui.Button("Copy ID##sc")) Run(player.CopyId);
            ImGui.SameLine();
            if (ImGui.Button("Report##sr")) Run(player.Report);
            ImGui.TreePop();
        }

        private void DrawPreset(NonsensePresetRow preset)
        {
            bool selected = preset.IsSelected != null && preset.IsSelected();
            NVec2 start = ImGui.GetCursorScreenPos();
            float height = ImGui.GetFrameHeight();
            if (ImGui.Selectable("##preset", selected, ImGuiSelectableFlags.None, new NVec2(0f, height))) Run(preset.Apply);
            Tip(preset.Title, preset.Subtitle);

            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            float x = start.X + 4f;
            float swatch = height - 6f;
            for (int i = 0; i < preset.Swatch.Length && i < 6; i++)
            {
                NVec2 a = new NVec2(x, start.Y + 3f);
                draw.AddRectFilled(a, new NVec2(a.X + swatch, a.Y + swatch), ImGuiStyleBuilder.U32(preset.Swatch[i]), ImGuiStyleBuilder.Rounding(_config) * 0.5f);
                x += swatch + 2f;
            }
            draw.AddText(new NVec2(x + 6f, start.Y + (height - ImGui.GetTextLineHeight()) * 0.5f),
                ImGui.GetColorU32(ImGuiCol.Text), Clean(preset.Title) + (selected ? "  ✓" : string.Empty));
        }

        /// <summary>A live picture (ESP preview), full width; dragging it calls the row's Drag.</summary>
        private void DrawImageRow(NonsenseImageRow row)
        {
            Texture texture = row.Texture;
            if (!string.IsNullOrEmpty(row.Title)) ImGui.TextDisabled(Clean(row.Title) + (string.IsNullOrEmpty(row.Subtitle) ? string.Empty : "  -  " + Clean(row.Subtitle)));
            if (texture == null)
            {
                ImGui.TextDisabled("Starting...");
                return;
            }
            float width = ImGui.GetContentRegionAvail().X;
            float height = Mathf.Min(width / row.Aspect, ImGui.GetFontSize() * 22f);
            width = height * row.Aspect;
            float pad = (ImGui.GetContentRegionAvail().X - width) * 0.5f;
            if (pad > 0f) ImGui.SetCursorPosX(ImGui.GetCursorPosX() + pad);
            // Unity textures start at the bottom row; ImGui's UV 0 is the top.
            ImGui.Image(_host.TextureId(texture), new NVec2(width, height), new NVec2(0f, 1f), new NVec2(1f, 0f));
            if (row.Drag != null && ImGui.IsItemHovered() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f))
                row.Drag(ImGui.GetIO().MouseDelta.X);
        }

        private void DrawThemePreview(NonsensePreviewRow row)
        {
            NonsenseTheme theme = NonsenseTheme.Active;
            if (theme == null)
            {
                ImGui.TextDisabled("Theme not loaded yet");
                return;
            }
            Color[] colors =
            {
                theme.ContentBg.Value, theme.SidebarBg.Value, theme.Accent.Value, theme.ToggleOn.Value,
                theme.TextPrimary.Value, theme.TextSecondary.Value, theme.FieldBg.Value, theme.Danger.Value
            };
            float size = ImGui.GetFrameHeight();
            for (int i = 0; i < colors.Length; i++)
            {
                ImGui.ColorButton("##pv" + i, ImGuiStyleBuilder.V(colors[i]), ImGuiColorEditFlags.NoAlpha, new NVec2(size, size));
                ImGui.SameLine(0f, 3f);
            }
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(Clean(row.Title));
        }

        // -----------------------------------------------------------------
        // Helpers
        // -----------------------------------------------------------------
        /// <summary>BeginTabItem with flags but no close button (ImGui.NET only exposes that with a ref bool).</summary>
        private static unsafe bool TabItem(string label, ImGuiTabItemFlags flags)
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(label + "\0");
            fixed (byte* text = bytes)
            {
                return ImGuiNative.igBeginTabItem(text, null, flags) != 0;
            }
        }

        private static bool _tooltips = true;

        private static Color _tipAccent = new Color(0.49f, 0.36f, 1f, 1f);
        private static ImFontPtr _tipBold;

        private static void Tip(string text)
        {
            Tip(null, text);
        }

        /// <summary>
        /// Hover tooltip for the last item: its name (accent, bold) and what it
        /// does. Shows after a short moment; moving to the next item shows its
        /// tooltip right away. Works on disabled items too.
        /// </summary>
        private static void Tip(string title, string text)
        {
            if (!_tooltips) return;
            string name = string.IsNullOrEmpty(title) ? null : Clean(title);
            string body = string.IsNullOrEmpty(text) ? null : Clean(text);
            if (body != null && name != null && string.Equals(body, name, StringComparison.OrdinalIgnoreCase)) body = null;
            if (name == null && body == null) return;
            if (!ImGui.IsItemHovered(ImGuiHoveredFlags.DelayShort | ImGuiHoveredFlags.AllowWhenDisabled)) return;

            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(11f, 8f));
            ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 8f);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 8f);
            ImGui.BeginTooltip();
            ImGui.PopStyleVar(3);
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 22f);
            if (name != null)
            {
                bool bold = _tipBold.NativePtrIsValid();
                if (bold) ImGui.PushFont(_tipBold);
                ImGui.PushStyleColor(ImGuiCol.Text, ImGuiStyleBuilder.V(_tipAccent));
                ImGui.TextUnformatted(name); // never a format string: names can contain %
                ImGui.PopStyleColor();
                if (bold) ImGui.PopFont();
            }
            if (body != null) ImGui.TextUnformatted(body);
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }

        /// <summary>
        /// Runs a row action without letting an exception skip the Pop calls
        /// around it (an unbalanced ImGui stack would break the frame).
        /// </summary>
        private static void Run(Action action)
        {
            if (action == null) return;
            try
            {
                action();
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Dear ImGui action failed: " + exception);
            }
        }

        /// <summary>Strips Unity rich-text tags (&lt;b&gt;, &lt;color=…&gt;, &lt;size=…&gt;).</summary>
        private static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            text = MenuBrand.Rename(text);
            if (text.IndexOf('<') < 0) return text;
            string clean;
            if (CleanCache.TryGetValue(text, out clean)) return clean;
            if (CleanCache.Count > 2000) CleanCache.Clear();
            clean = RichText.Replace(text, string.Empty);
            CleanCache[text] = clean;
            return clean;
        }

        /// <summary>Escapes printf '%' for ImGui format-string parameters (TextDisabled, slider formats).</summary>
        private static string Esc(string text)
        {
            return string.IsNullOrEmpty(text) ? string.Empty : text.Replace("%", "%%");
        }

        // -----------------------------------------------------------------
        // Overlays
        // -----------------------------------------------------------------
        private void DrawToasts(int width, int height)
        {
            ImGuiToasts.Draw(_toasts, width, height, _host, _config, "mtoast");
        }

        private void DrawConfirm()
        {
            const string id = "Please confirm##nonsense";
            if (_confirmPending)
            {
                ImGui.OpenPopup(id);
                _confirmPending = false;
            }
            if (!ImGui.BeginPopupModal(id, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings)) return;

            ImGui.TextUnformatted(Clean(_confirmTitle));
            ImGui.Separator();
            ImGui.PushTextWrapPos(420f);
            ImGui.TextUnformatted(Clean(_confirmMessage));
            ImGui.PopTextWrapPos();
            ImGui.Spacing();
            if (ImGui.Button(Clean(_confirmText) + "##yes", new NVec2(140f, 0f)))
            {
                Action action = _confirmAction;
                _confirmAction = null;
                ImGui.CloseCurrentPopup();
                Run(action);
            }
            ImGui.SameLine();
            if (ImGui.Button("Cancel##no", new NVec2(100f, 0f)))
            {
                _confirmAction = null;
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndPopup();
        }
    }
}
