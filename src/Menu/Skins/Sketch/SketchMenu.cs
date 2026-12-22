using System;
using System.Collections.Generic;
using System.Text;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Sketch (Menu style 6): a settings board in the style of Gorilla Tag's
    /// own in-game settings screens: a muted teal board inside a rough,
    /// hand-drawn white frame, a big title with a chalky underline, rows of
    /// "Label   (OFF)   [✗][✓]", a status line and a white outlined button.
    /// Rows are paged (◀ ▶ at the bottom) instead of scrolled.
    ///
    /// Home lists the tabs; a tab lists its sub-tabs (when it has some), then
    /// the mods and settings. The round button top-right closes it, the one
    /// beside it (and the big bottom button) goes back.
    ///
    /// VR: point and pull the trigger. Grip it (pointing at it, or reaching in)
    /// to snap it into that hand; let go and it stays (and is remembered).
    /// Both grips resize. Thumbstick up/down turns pages.
    /// PC: mouse; drag the title area to move; wheel turns pages; Escape goes back.
    /// </summary>
    internal sealed class SketchMenu : MonoBehaviour, IPadNavSource
    {
        /// <summary>This skin's MenuConfig.MenuStyle value.</summary>
        internal const int Style = 6;

        private const float W = 920f, H = 940f;
        private const float FrameMargin = 20f;
        private const float Left = 86f, Right = 86f;
        private const float TitleY = 50f, TitleH = 86f;
        private const float LineY = 142f;
        private const float RowsY = 178f, RowH = 60f, RowStep = 68f;
        private const int RowsPerPage = 8;
        private const float StatusY = H - 214f;
        private const float BottomY = H - 150f, BottomH = 80f;
        private const float BtnW = 74f, BtnH = 50f;

        private static readonly Color BoardCentre = new Color(0.600f, 0.690f, 0.712f, 1f);
        private static readonly Color BoardEdge = new Color(0.478f, 0.574f, 0.604f, 1f);
        private static readonly Color Sel = new Color(0.114f, 0.322f, 0.392f, 1f);
        private static readonly Color SelHi = new Color(0.165f, 0.410f, 0.486f, 1f);
        private static readonly Color Unsel = new Color(0.635f, 0.718f, 0.741f, 1f);
        private static readonly Color UnselHi = new Color(0.722f, 0.796f, 0.816f, 1f);
        private static readonly Color PairLine = new Color(0.86f, 0.92f, 0.93f, 0.85f);
        private static readonly Color TextCol = new Color(1f, 1f, 1f, 1f);
        private static readonly Color SoftText = new Color(0.93f, 0.96f, 0.97f, 0.9f);
        private static readonly Color ButtonLine = new Color(0.247f, 0.631f, 0.702f, 1f);
        private static readonly Color ButtonText = new Color(0.455f, 0.573f, 0.635f, 1f);
        private static readonly Color ButtonHi = new Color(0.86f, 0.95f, 0.97f, 1f);
        private static readonly Color CircleCol = new Color(1f, 1f, 1f, 0.97f);
        private static readonly Color CircleHi = new Color(0.80f, 0.93f, 0.96f, 1f);

        private const string OwnGroup = "Sketch";

        // ---- rows ----
        private enum RowKind { Header, Info, Toggle, Value, Action, Open }

        private sealed class Row
        {
            public string Label;
            public string Value;
            public RowKind Kind;
            public bool On;
            public Action Click, Dec, Inc;
        }

        private sealed class Hit
        {
            public float X, Y, Bw, Bh;
            public Action Click;
            public Image Img;
            public Color Base, Over;
        }

        private NonsenseMenuBehaviour _menu;
        private MenuConfig _config;
        private bool _built, _open, _active, _dirty;
        private float _vis, _target;

        private Canvas _canvas;
        private CanvasScaler _scaler;
        private RectTransform _canvasRect, _panel, _root;
        private CanvasGroup _group;
        private RectTransform _cursorRect;
        private Image _cursorRing;
        private LineRenderer _laser;
        private TMP_FontAsset _font;
        private bool _fontLooked;

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<Hit> _hits = new List<Hit>();
        private Hit _hover;
        private readonly SteadyAim.Aim _aim = new SteadyAim.Aim();
        private SteadyAim.Sticky _sticky;
        private float _lastPress = -10f;
        private static readonly Func<Hit, Rect> RectOfHit = h => new Rect(h.X, h.Y, h.Bw, h.Bh);
        private string _signature;
        private float _nextCheck, _lastBuild = -100f;

        // navigation: _tab -1 = home; _group = the open sub-tab (null = list or whole page)
        private int _tab = -1;
        private string _groupName;
        private int _page;

        // pages from the shared model
        private List<NonsensePage> _pages;
        private float _pagesAt = -100f;
        private readonly List<PageLine> _lines = new List<PageLine>();
        private readonly List<PageLine> _shownLines = new List<PageLine>();
        private readonly PageLines.OpenChoice _openChoice = new PageLines.OpenChoice();
        private string _linesKey;

        // input
        private bool _screen, _down, _hasSmooth, _stickHeld;
        private Vector3 _origin, _direction;
        private bool _dragging;
        private Vector2 _screenPos, _dragScreen, _dragStartPos;
        private bool _cursorSaved, _savedVisible;
        private CursorLockMode _savedLock;

        // placement
        private bool _placed;
        private Vector3 _localPosition;
        private Quaternion _localRotation = Quaternion.identity;
        private bool _grabbing, _grabLeft;
        private Transform _grabHand;
        private bool _resizing;
        private float _resizeStartDist, _resizeStartSize;

        private static float PlayerScale { get { return MenuAnchor.PlayerScale; } }
        private static Transform Anchor
        {
            get { return GorillaLocomotion.GTPlayer.Instance != null ? GorillaLocomotion.GTPlayer.Instance.transform : null; }
        }

        internal bool IsOpen { get { return _open; } }

        /// <summary>True while the keyboard is up (mod keybinds stay quiet).</summary>
        internal bool IsTyping { get { return _open && _edit != null; } }

        // Search and typing: the board swaps its rows for a text box and keys.
        private TextEdit _edit;
        private bool _searching;
        private string _query = string.Empty;
        private string _resultsFor;
        private readonly List<PageLine> _results = new List<PageLine>();

        internal void Initialize(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            _menu = menu;
            _config = config;
        }

        internal void Toggle() { SetOpen(!_open); }

        internal void SetOpen(bool open)
        {
            if (_open == open) return;
            _open = open;
            if (open)
            {
                EnsureBuilt();
                if (_menu != null) _menu.HidePointer();
                _placed = false;
                _dirty = true;
                _target = 1f;
                _active = true;
                _panel.gameObject.SetActive(true);
                ApplyMode(!NonsenseMenuBehaviour.IsVrActive());
                if (!_screen) PlaceOrRestore();
            }
            else
            {
                _target = 0f;
                _grabbing = false;
                _resizing = false;
                _dragging = false;
                HideLaser();
                RestoreCursor();
            }
        }

        private void LateUpdate()
        {
            if (!_active) return;
            // Sketch is menu style 6. Any other style closes it (with the fade-out).
            if (_open && (_config == null || _config.MenuStyle.Value != Style)) SetOpen(false);
            try
            {
                Keyboard keyboard = Keyboard.current;
                if (_open && keyboard != null && keyboard.escapeKey.wasPressedThisFrame && !RightClickMenu.Busy) Back();
                if (_open && _edit != null && keyboard != null)
                {
                    if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) FinishKeys(true);
                    else if (_edit.ReadPc()) _dirty = true;
                }

                float speed = _target > _vis ? 9f : 11f;
                _vis = Mathf.MoveTowards(_vis, _target, Time.unscaledDeltaTime * speed);
                ApplyVisual();
                if (_target <= 0f && _vis <= 0.001f)
                {
                    _panel.gameObject.SetActive(false);
                    _active = false;
                    HideLaser();
                    return;
                }

                if (_open && _menu != null) _menu.HidePointer();
                bool screen = !NonsenseMenuBehaviour.IsVrActive();
                if (screen != _screen) ApplyMode(screen);

                if (_open)
                {
                    if (screen) ScreenInput();
                    else VrInput_();
                }
                else if (!screen)
                {
                    Follow();
                    HideLaser();
                }
                Refresh();
            }
            catch (Exception e) { Plugin.Log?.LogError("Sketch menu: " + e); }
        }

        private void ApplyVisual()
        {
            float e = _vis * _vis * (3f - 2f * _vis);
            if (_group != null) _group.alpha = e;
            float s = Mathf.Lerp(0.93f, 1f, e);
            if (_panel != null) _panel.localScale = new Vector3(s, s, 1f);
        }

        // -----------------------------------------------------------------
        // Navigation
        // -----------------------------------------------------------------
        private static int SettingsTab { get { return TabIndex("Settings"); } }

        private static int TabIndex(string name)
        {
            for (int i = 0; i < SimpleTabs.Tabs.Length; i++)
                if (string.Equals(SimpleTabs.Tabs[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        private List<NonsensePage> Pages()
        {
            if (_pages == null || Time.unscaledTime - _pagesAt > 5f)
            {
                try
                {
                    _pages = _menu.BuildPagesForImGui();
                    if (!_config.SimpleTabs.Value) SimpleTabs.Apply(_pages);
                }
                catch (Exception e) { Plugin.Log?.LogWarning("Sketch pages: " + e.Message); }
                _pagesAt = Time.unscaledTime;
                _linesKey = null;
            }
            return _pages;
        }

        private NonsensePage CurrentPage() { return _tab < 0 ? null : PageLines.TabPage(Pages(), _tab); }

        private List<string> Groups()
        {
            if (_tab < 0) return new List<string>();
            List<string> groups = PageLines.Groups(CurrentPage());
            if (_tab == SettingsTab) groups.Insert(0, OwnGroup);
            return groups;
        }

        private void OpenTab(int tab) { _tab = tab; _groupName = null; _page = 0; _dirty = true; }
        private void OpenGroup(string group) { _groupName = group; _page = 0; _dirty = true; }

        /// <summary>One level up: sub-tab → its tab's list → home → closed.</summary>
        private void Back()
        {
            if (_edit != null) { FinishKeys(false); return; }
            if (_searching) { _searching = false; _page = 0; _dirty = true; return; }
            if (_tab < 0) { SetOpen(false); return; }
            if (_groupName != null && Groups().Count > 0) _groupName = null;
            else _tab = -1;
            _page = 0;
            _dirty = true;
        }

        private string Title()
        {
            if (_edit != null) return _edit.Title;
            if (_searching) return "Search";
            if (_tab < 0) return "Nonsense Menu";
            if (_groupName != null) return PageLines.Clean(_groupName);
            return SimpleTabs.Tabs[_tab].Name;
        }

        private void BuildRows()
        {
            _rows.Clear();
            if (_searching) { BuildSearchRows(); return; }
            if (_tab < 0) { BuildHome(); return; }
            List<string> groups = Groups();
            if (_groupName != null && !groups.Contains(_groupName)) _groupName = null;
            if (_groupName == null && groups.Count > 0)
            {
                foreach (string g in groups)
                {
                    string captured = g;
                    int size = g == OwnGroup ? 0 : GroupSize(g);
                    _rows.Add(new Row { Kind = RowKind.Open, Label = PageLines.Clean(g), Value = size > 0 ? size.ToString() : "", Click = () => OpenGroup(captured) });
                }
                return;
            }
            if (_groupName == OwnGroup) { BuildOwnSettings(); return; }

            NonsensePage page = CurrentPage();
            if (page == null)
            {
                _rows.Add(new Row { Kind = RowKind.Action, Label = "Open in macOS menu", Click = () => _menu.SetMenuStyle(0) });
                return;
            }
            string key = _tab + "|" + (_groupName ?? "*") + "|" + page.GetHashCode();
            if (key != _linesKey)
            {
                _linesKey = key;
                _lines.Clear();
                PageLines.BuildEditable(page, _groupName, _lines);
                // Text boxes open the keyboard.
                foreach (PageLine l in _lines)
                {
                    if (l == null || l.TextSet == null) continue;
                    PageLine text = l;
                    text.Click = () => OpenText(text);
                }
            }
            // Choices with 3+ options open as a list right under them (a real dropdown).
            PageLines.ExpandChoices(_lines, _shownLines, _openChoice);
            foreach (PageLine line in _shownLines) { Row r = ToRow(line); if (r != null) _rows.Add(r); }
        }

        private void BuildSearchRows()
        {
            _rows.Add(new Row { Kind = RowKind.Action, Label = "Type to search", Value = _query, Click = OpenSearchKeys });
            string q = (_query ?? string.Empty).Trim();
            if (q.Length == 0)
            {
                _rows.Add(new Row { Kind = RowKind.Info, Label = "Finds every mod and setting" });
                return;
            }
            if (q != _resultsFor)
            {
                _resultsFor = q;
                _results.Clear();
                try { MenuSearch.Find(Pages(), q, _results); }
                catch (Exception e) { Plugin.Log?.LogWarning("Sketch search: " + e.Message); }
            }
            if (_results.Count == 0) { _rows.Add(new Row { Kind = RowKind.Info, Label = "No matches" }); return; }
            foreach (PageLine line in _results) { Row r = ToRow(line); if (r != null) _rows.Add(r); }
        }

        private void StartSearch()
        {
            _searching = true;
            _page = 0;
            OpenSearchKeys();
        }

        private void OpenSearchKeys()
        {
            _edit = new TextEdit("Search", _query, 32, "Type to search every tab", q => { _query = q; _page = 0; }, true);
            _dirty = true;
        }

        private void OpenText(PageLine line)
        {
            TextEdit edit = TextEdit.From(line);
            if (edit == null) return;
            _edit = edit;
            _dirty = true;
        }

        /// <summary>Done (saves) or Cancel / Back (keeps the old text).</summary>
        private void FinishKeys(bool save)
        {
            if (save && _edit != null && !_edit.Live) _edit.Apply();
            _edit = null;
            _linesKey = null;   // re-read the page so the new text shows
            _dirty = true;
        }

        private void BuildHome()
        {
            _rows.Add(new Row { Kind = RowKind.Open, Label = "Search everything", Value = "", Click = StartSearch });
            int[] counts = EnabledPerTab();
            for (int i = 0; i < SimpleTabs.Tabs.Length; i++)
            {
                int captured = i;
                string name = SimpleTabs.Tabs[i].Name;
                _rows.Add(new Row
                {
                    Kind = RowKind.Open,
                    Label = name,
                    Value = counts[i] > 0 ? counts[i] + " ON" : "",
                    Click = () => OpenTab(captured)
                });
            }
        }

        private int GroupSize(string group)
        {
            NonsensePage page = CurrentPage();
            if (page == null || page.Sections == null) return 0;
            int n = 0;
            foreach (NonsenseSection section in page.Sections)
            {
                if (section == null || section.Rows == null) continue;
                string g = !string.IsNullOrEmpty(section.Tab) ? section.Tab : (section.Title ?? string.Empty);
                if (g == group) n += section.Rows.Count;
            }
            return n;
        }

        private static int[] EnabledPerTab()
        {
            var counts = new int[SimpleTabs.Tabs.Length];
            try
            {
                foreach (Mod mod in ModRegistry.DiscoveredMods)
                {
                    if (mod == null || !mod.Enabled) continue;
                    int t = SimpleTabs.TabOfCategory(ModRegistry.CategoryOf(mod));
                    if (t >= 0 && t < counts.Length) counts[t]++;
                }
            }
            catch { }
            return counts;
        }

        private static Row ToRow(PageLine line)
        {
            var r = new Row { Label = line.Label, Click = line.Click, Dec = line.Dec, Inc = line.Inc };
            switch (line.Kind)
            {
                case LineKind.Image: return null;
                case LineKind.Header: r.Kind = RowKind.Header; r.Click = null; break;
                case LineKind.Info: r.Kind = RowKind.Info; r.Value = line.ValueText; break;
                case LineKind.On:
                case LineKind.Off: r.Kind = RowKind.Toggle; r.On = line.On; break;
                case LineKind.Action: r.Kind = RowKind.Action; r.Value = line.ValueText; break;
                default:
                    r.Kind = r.Dec != null || r.Inc != null ? RowKind.Value : (r.Click != null ? RowKind.Action : RowKind.Info);
                    r.Value = line.ValueText;
                    break;
            }
            return r;
        }

        /// <summary>Settings → Sketch: this skin's own options.</summary>
        private void BuildOwnSettings()
        {
            MenuConfig c = _config;
            _rows.Add(new Row
            {
                Kind = RowKind.Value, Label = "Size (VR)",
                Value = c.SketchSize.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " m",
                Dec = () => c.SketchSize.Value = Mathf.Clamp(Mathf.Round((c.SketchSize.Value - 0.05f) * 100f) / 100f, 0.4f, 1.6f),
                Inc = () => c.SketchSize.Value = Mathf.Clamp(Mathf.Round((c.SketchSize.Value + 0.05f) * 100f) / 100f, 0.4f, 1.6f)
            });
            _rows.Add(new Row
            {
                Kind = RowKind.Value, Label = "Pointer hand",
                Value = c.SketchPointer.Value == 0 ? "Left" : "Right",
                Dec = () => c.SketchPointer.Value = 1 - Mathf.Clamp(c.SketchPointer.Value, 0, 1),
                Inc = () => c.SketchPointer.Value = 1 - Mathf.Clamp(c.SketchPointer.Value, 0, 1)
            });
            _rows.Add(new Row { Kind = RowKind.Value, Label = "Hold in hand (VR)", Value = c.HoldMenu.Value ? "On" : "Off", Dec = () => c.HoldMenu.Value = !c.HoldMenu.Value, Inc = () => c.HoldMenu.Value = !c.HoldMenu.Value });
            _rows.Add(new Row { Kind = RowKind.Action, Label = "Recenter", Value = "In front of you", Click = Recenter });
            _rows.Add(new Row { Kind = RowKind.Header, Label = "Menu style" });
            for (int si = 0; si < MenuStyles.Names.Length; si++)
            {
                int style = si;
                bool current = style == 6;
                _rows.Add(new Row { Kind = RowKind.Action, Label = MenuStyles.Names[si], Value = current ? "In use" : "Use", Click = current ? (System.Action)null : () => _menu.SetMenuStyle(style) });
            }
        }

        private int PageCount { get { return Mathf.Max(1, (_rows.Count + RowsPerPage - 1) / RowsPerPage); } }

        private void TurnPage(int delta)
        {
            int next = Mathf.Clamp(_page + delta, 0, PageCount - 1);
            if (next == _page) return;
            _page = next;
            _dirty = true;
        }

        // -----------------------------------------------------------------
        // Building the view
        // -----------------------------------------------------------------
        private void Refresh()
        {
            if (!_dirty && Time.unscaledTime < _nextCheck) return;
            if (Time.unscaledTime - _lastBuild < 0.05f) return;
            _nextCheck = Time.unscaledTime + 0.25f;

            BuildRows();
            _page = Mathf.Clamp(_page, 0, PageCount - 1);

            var sb = new StringBuilder(256);
            sb.Append(_tab).Append('|').Append(_groupName).Append('|').Append(_page).Append('|').Append(ModRegistry.EnabledCount)
              .Append('|').Append(_searching).Append('|').Append(_query)
              .Append('|').Append(_edit != null ? _edit.Title + "=" + _edit.Text + (_edit.Shift ? "^" : "") : "")
              .Append('|').Append(RoomText());
            foreach (Row r in _rows) sb.Append('|').Append(r.Label).Append(r.Value).Append(r.On ? '1' : '0');
            string sig = sb.ToString();
            if (!_dirty && sig == _signature) return;
            _signature = sig;
            _dirty = false;
            _lastBuild = Time.unscaledTime;
            Build();
        }

        private void Build()
        {
            for (int i = _root.childCount - 1; i >= 0; i--) Destroy(_root.GetChild(i).gameObject);
            _hits.Clear();
            _hover = null;

            // Title, underline and the round buttons.
            float circle = 60f;
            float cx = W - Right - circle;
            CircleBtn("Close", "close", cx, TitleY + (TitleH - circle) * 0.5f, circle, () => SetOpen(false));
            float titleW = cx - Left - 16f;
            if (_tab >= 0 || _searching || _edit != null)
            {
                cx -= circle + 14f;
                CircleBtn("BackC", "back", cx, TitleY + (TitleH - circle) * 0.5f, circle, Back);
                titleW = cx - Left - 16f;
            }
            TextMeshProUGUI title = Lbl("Title", Title(), 60f, TextCol, Left + 4f, TitleY, titleW, TitleH, TextAlignmentOptions.MidlineLeft);
            title.fontSizeMin = 34f; title.enableAutoSizing = true; title.fontSizeMax = 60f;
            RectTransform line = NonsenseUI.TopLeft("Underline", _root, Left - 4f, LineY, W - Left - Right + 8f, 16f);
            NonsenseUI.Image(line, SketchArt.Underline(), Color.white, Image.Type.Simple);

            if (_edit != null) { BuildKeyboard(); return; }

            // Rows of this page.
            int start = _page * RowsPerPage;
            int end = Mathf.Min(_rows.Count, start + RowsPerPage);
            if (_rows.Count == 0)
                Lbl("Empty", "Nothing here yet.", 26f, SoftText, Left + 4f, RowsY, W - Left - Right, RowH, TextAlignmentOptions.MidlineLeft);
            for (int i = start; i < end; i++) BuildRow(_rows[i], i, RowsY + (i - start) * RowStep);

            // Status line.
            int on = ModRegistry.EnabledCount;
            string status = "<b>NONSENSE STATUS:</b>    <size=78%>" + on + (on == 1 ? " mod on" : " mods on") + "  ·  " + RoomText() + "</size>";
            Lbl("Status", status, 25f, TextCol, Left, StatusY, W - Left - Right, 40f, TextAlignmentOptions.Center);

            // Pages (bottom left).
            if (PageCount > 1)
            {
                float px = Left + 4f, py = BottomY + (BottomH - BtnH) * 0.5f;
                Pair("Pg", px, py, "left", "right", false, false, () => TurnPage(-1), () => TurnPage(1));
                Lbl("PgT", "PAGE " + (_page + 1) + "/" + PageCount, 22f, SoftText, px + BtnW * 2f + 26f, py, 180f, BtnH, TextAlignmentOptions.MidlineLeft, true);
            }

            // The big white button (bottom right): Back, or Close on the home page.
            float bw = 320f;
            bool home = _tab < 0 && !_searching;
            BigButton("Main", home ? "Close Menu" : "Back", W - Right - bw, BottomY, bw, BottomH, home ? (Action)(() => SetOpen(false)) : Back);
        }

        /// <summary>The keyboard board: the text box, the keys, then Cancel and Done.</summary>
        private void BuildKeyboard()
        {
            TextEdit edit = _edit;
            float x = Left, w = W - Left - Right, y = RowsY;
            RectTransform box = NonsenseUI.TopLeft("Field", _root, x, y, w, 70f);
            NonsenseUI.Image(box, NonsenseSprites.Rounded(6), Sel);
            NonsenseUI.Outline(NonsenseUI.TopLeft("FieldE", _root, x, y, w, 70f), PairLine, 6, 2);
            Lbl("FieldT", edit.Shown("FFFFFF"), 30f, edit.Empty ? SoftText : TextCol, x + 18f, y, w - 36f, 70f, TextAlignmentOptions.MidlineLeft);
            y += 84f;

            const float gap = 8f, kh = 58f;
            string[] rows = TextEdit.Rows;
            int most = 1;
            foreach (string row in rows) most = Mathf.Max(most, row.Length);
            float kw = (w - gap * (most - 1)) / most;
            for (int r = 0; r < rows.Length; r++)
            {
                string row = rows[r];
                float rowW = row.Length * kw + (row.Length - 1) * gap;
                float kx = x + (w - rowW) * 0.5f;
                for (int k = 0; k < row.Length; k++)
                {
                    KeyBtn("K" + r + "_" + k, kx, y, kw, kh, edit.Label(row[k]), row[k].ToString(), false);
                    kx += kw + gap;
                }
                y += kh + gap;
            }
            float quarter = (w - gap * 3f) / 4f;
            KeyBtn("KSh", x, y, quarter, kh, "Shift", "SHIFT", edit.Shift);
            KeyBtn("KSp", x + quarter + gap, y, quarter, kh, "Space", "SPACE", false);
            KeyBtn("KDel", x + 2f * (quarter + gap), y, quarter, kh, "Delete", "DEL", false);
            KeyBtn("KClr", x + 3f * (quarter + gap), y, quarter, kh, "Clear", "CLEAR", false);

            float bw = 320f;
            BigButton("Cancel", edit.Live ? "Back" : "Cancel", Left, BottomY, 260f, BottomH, () => FinishKeys(false));
            BigButton("Done", edit.Live ? "Show results" : "Done", W - Right - bw, BottomY, bw, BottomH, () => FinishKeys(true));
        }

        private void KeyBtn(string name, float x, float y, float w, float h, string label, string key, bool selected)
        {
            RectTransform r = NonsenseUI.TopLeft(name, _root, x, y, w, h);
            // Dark keys with white letters read well on the light board; Shift on = the bright blue.
            Color baseCol = selected ? ButtonLine : Sel;
            Image img = NonsenseUI.Image(r, NonsenseSprites.Rounded(4), baseCol);
            Lbl(name + "T", label, 26f, TextCol, x, y, w, h, TextAlignmentOptions.Center, true);
            _hits.Add(new Hit
            {
                X = x, Y = y, Bw = w, Bh = h, Img = img, Base = baseCol, Over = SelHi,
                Click = () => { if (_edit != null) { _edit.Press(key); _dirty = true; } }
            });
        }

        private void BuildRow(Row r, int i, float y)
        {
            string n = "R" + i;
            if (r.Kind == RowKind.Header)
            {
                Lbl(n + "H", (r.Label ?? string.Empty).ToUpperInvariant(), 21f, SoftText, Left + 4f, y + 14f, W - Left - Right, 34f, TextAlignmentOptions.BottomLeft, true);
                RectTransform rule = NonsenseUI.TopLeft(n + "L", _root, Left + 4f, y + RowH - 6f, W - Left - Right - 8f, 3f);
                NonsenseUI.Image(rule, NonsenseSprites.White(), new Color(1f, 1f, 1f, 0.45f), Image.Type.Simple);
                return;
            }

            float ctrlX = W - Right - (BtnW * 2f + 8f);
            float by = y + (RowH - BtnH) * 0.5f;
            bool hasCtrl = r.Kind == RowKind.Toggle || r.Kind == RowKind.Value || ((r.Kind == RowKind.Action || r.Kind == RowKind.Open) && r.Click != null);
            float valueX = Left + 390f;
            float labelW = valueX - Left - 20f;
            Lbl(n + "T", r.Label ?? string.Empty, 27f, TextCol, Left + 4f, y, labelW, RowH, TextAlignmentOptions.MidlineLeft);

            string value;
            switch (r.Kind)
            {
                case RowKind.Toggle: value = r.On ? "(ON)" : "(OFF)"; break;
                default: value = string.IsNullOrEmpty(r.Value) ? "" : "(" + r.Value + ")"; break;
            }
            float valueW = (hasCtrl ? ctrlX : W - Right) - valueX - 14f;
            if (value.Length > 0) Lbl(n + "V", value, 25f, TextCol, valueX, y, valueW, RowH, TextAlignmentOptions.MidlineLeft);

            switch (r.Kind)
            {
                case RowKind.Toggle:
                {
                    Action click = r.Click;
                    bool on = r.On;
                    Pair(n + "P", ctrlX, by, "x", "check", !on, on,
                        () => { if (on && click != null) click(); },
                        () => { if (!on && click != null) click(); });
                    break;
                }
                case RowKind.Value:
                    Pair(n + "P", ctrlX, by, "left", "right", false, false, r.Dec ?? r.Click, r.Inc ?? r.Click);
                    break;
                case RowKind.Action:
                case RowKind.Open:
                    if (r.Click != null)
                    {
                        Image img = Single(n + "B", W - Right - BtnW - 4f, by, r.Kind == RowKind.Open ? "right" : "check", r.Click);
                        // The whole row opens a tab / sub-tab.
                        if (r.Kind == RowKind.Open)
                            _hits.Insert(0, new Hit { X = Left, Y = y, Bw = W - Left - Right, Bh = RowH, Click = r.Click, Img = img, Base = Sel, Over = SelHi });
                    }
                    break;
            }
        }

        /// <summary>The joined ✗ / ✓ pair (or ◀ ▶) inside a thin light outline.</summary>
        private void Pair(string name, float x, float y, string leftGlyph, string rightGlyph, bool leftSel, bool rightSel, Action leftClick, Action rightClick)
        {
            RectTransform frame = NonsenseUI.TopLeft(name + "F", _root, x - 4f, y - 4f, BtnW * 2f + 8f, BtnH + 8f);
            NonsenseUI.Outline(frame, PairLine, 6, 2);
            Button(name + "A", x, y, leftGlyph, leftSel, leftClick);
            Button(name + "B", x + BtnW, y, rightGlyph, rightSel, rightClick);
        }

        private Image Single(string name, float x, float y, string glyph, Action click)
        {
            RectTransform frame = NonsenseUI.TopLeft(name + "F", _root, x - 4f, y - 4f, BtnW + 8f, BtnH + 8f);
            NonsenseUI.Outline(frame, PairLine, 6, 2);
            return Button(name, x, y, glyph, true, click);
        }

        private Image Button(string name, float x, float y, string glyph, bool selected, Action click)
        {
            RectTransform r = NonsenseUI.TopLeft(name, _root, x, y, BtnW, BtnH);
            Color baseCol = selected ? Sel : Unsel;
            Image img = NonsenseUI.Image(r, NonsenseSprites.Rounded(4), baseCol);
            float d = 32f;
            RectTransform icon = NonsenseUI.TopLeft(name + "I", _root, x + (BtnW - d) * 0.5f, y + (BtnH - d) * 0.5f, d, d);
            NonsenseUI.Image(icon, SketchArt.Circle(glyph), new Color(1f, 1f, 1f, selected ? 1f : 0.72f), Image.Type.Simple);
            _hits.Add(new Hit { X = x, Y = y, Bw = BtnW, Bh = BtnH, Click = click, Img = img, Base = baseCol, Over = selected ? SelHi : UnselHi });
            return img;
        }

        private void CircleBtn(string name, string glyph, float x, float y, float d, Action click)
        {
            RectTransform r = NonsenseUI.TopLeft(name, _root, x, y, d, d);
            Image img = NonsenseUI.Image(r, SketchArt.Circle(glyph), CircleCol, Image.Type.Simple);
            _hits.Add(new Hit { X = x, Y = y, Bw = d, Bh = d, Click = click, Img = img, Base = CircleCol, Over = CircleHi });
        }

        private void BigButton(string name, string text, float x, float y, float w, float h, Action click)
        {
            RectTransform fill = NonsenseUI.TopLeft(name, _root, x, y, w, h);
            Image img = NonsenseUI.Image(fill, NonsenseSprites.Rounded(5), Color.white);
            RectTransform edge = NonsenseUI.TopLeft(name + "E", _root, x, y, w, h);
            NonsenseUI.Outline(edge, ButtonLine, 5, 4);
            Lbl(name + "T", text, 25f, ButtonText, x + 10f, y, w - 20f, h, TextAlignmentOptions.Center);
            _hits.Add(new Hit { X = x, Y = y, Bw = w, Bh = h, Click = click, Img = img, Base = Color.white, Over = ButtonHi });
        }

        private TextMeshProUGUI Lbl(string name, string text, float size, Color color, float x, float y, float w, float h,
            TextAlignmentOptions align = TextAlignmentOptions.Left, bool bold = false)
        {
            TextMeshProUGUI label = NonsenseUI.Label(_root, name, text, size, color, x, y, w, h, align, bold);
            // Your menu font when you picked one; else the game's rounded font.
            if (NonsenseFonts.MenuIndex == 0 && Font() != null) label.font = _font;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.richText = true;
            return label;
        }

        /// <summary>
        /// The game's own rounded UI font when it is loaded (Varela Round), so
        /// the board reads like the game's settings screens; else Nonsense's.
        /// </summary>
        private TMP_FontAsset Font()
        {
            if (_fontLooked) return _font;
            _fontLooked = true;
            try
            {
                foreach (TMP_FontAsset f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                {
                    if (f == null || string.IsNullOrEmpty(f.name)) continue;
                    string n = f.name.ToLowerInvariant();
                    if (n.Contains("varela")) { _font = f; break; }
                }
                Plugin.Log?.LogInfo("Sketch menu font: " + (_font != null ? _font.name : "Nonsense default (no Varela Round loaded)"));
            }
            catch { }
            return _font;
        }

        private static string RoomText()
        {
            NetworkSystem net = NetworkSystem.Instance;
            if (net == null || !net.InRoom) return "Offline";
            string name = NonsenseMenu.Mods.Fun.FunActions.RoomName();
            string room = string.IsNullOrEmpty(name) ? "In room" : "Room " + name;
            return room + " (" + net.RoomPlayerCount + ")";
        }

        // -----------------------------------------------------------------
        // Pointer
        // -----------------------------------------------------------------
        private Hit Find(float x, float y)
        {
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                Hit h = _hits[i];
                if (x >= h.X && x <= h.X + h.Bw && y >= h.Y && y <= h.Y + h.Bh) return h;
            }
            return null;
        }

        private bool PointerFrame(bool inside, Vector2 local, bool pressed)
        {
            float tx = local.x + W * 0.5f, ty = H * 0.5f - local.y;
            Hit found = null;
            if (inside)
            {
                // Steady Aim's Button help: sticky hover and a little reach past the edges.
                int index = SteadyAim.Pick(_hits, RectOfHit, new Vector2(tx, ty), true, 24f, ref _sticky);
                found = index >= 0 ? _hits[index] : null;
            }
            else _sticky.Has = false;
            if (!ReferenceEquals(found, _hover))
            {
                if (_hover != null && _hover.Img != null) _hover.Img.color = _hover.Base;
                _hover = found;
                if (_hover != null && _hover.Img != null) _hover.Img.color = _hover.Over;
            }
            if (pressed && found != null && found.Click != null && SteadyAim.AllowPress(ref _lastPress))
            {
                MenuEvents.RaiseClicked();
                try { found.Click(); } catch (Exception e) { Plugin.Log?.LogWarning("Sketch click: " + e.Message); }
                _dirty = true;
                return true;
            }
            return false;
        }

        private bool RayToPanel(Vector3 origin, Vector3 direction, out Vector3 hitWorld, out Vector2 local)
        {
            hitWorld = origin + direction; local = Vector2.zero;
            if (_panel == null) return false;
            Vector3 lo = _panel.InverseTransformPoint(origin);
            Vector3 ld = _panel.InverseTransformVector(direction);
            if (Mathf.Abs(ld.z) < 1e-6f) return false;
            float t = -lo.z / ld.z;
            if (t <= 0f) return false;
            Vector3 p = lo + ld * t;
            if (Mathf.Abs(p.x) > W * 0.5f || Mathf.Abs(p.y) > H * 0.5f) return false;
            hitWorld = _panel.TransformPoint(p);
            local = new Vector2(p.x, p.y);
            return true;
        }

        private void VrInput_()
        {
            Follow();
            if (GorillaTagger.Instance == null || _config == null) return;
            bool left = _config.SketchPointer.Value == 0;
            Transform hand = left ? GorillaTagger.Instance.leftHandTransform : GorillaTagger.Instance.rightHandTransform;
            Transform other = left ? GorillaTagger.Instance.rightHandTransform : GorillaTagger.Instance.leftHandTransform;
            if (hand == null) return;

            Vector3 raw = hand.position + hand.forward * (0.04f * PlayerScale);
            ControllerInputPoller poller = ControllerInputPoller.instance;
            float trigger = poller != null ? (left ? poller.leftControllerIndexFloat : poller.rightControllerIndexFloat) : 0f;
            bool bound = VrInput.Held(left ? VrButton.LeftTrigger : VrButton.RightTrigger);
            // Steady Aim: shake filter + the aim holds still while the trigger is pulled.
            if (!_hasSmooth) _aim.Reset();
            _aim.Update(raw, hand.forward, bound ? 1f : trigger, 18f, _grabbing || _resizing);
            _origin = _aim.Origin;
            _direction = _aim.Direction;
            _hasSmooth = true;
            bool click = bound || trigger > (_down ? 0.35f : 0.6f);
            bool grip = VrInput.Held(left ? VrButton.LeftGrip : VrButton.RightGrip) ||
                        (poller != null && (left ? poller.leftControllerGripFloat : poller.rightControllerGripFloat) > 0.5f);
            bool otherGrip = VrInput.Held(left ? VrButton.RightGrip : VrButton.LeftGrip) ||
                             (poller != null && (left ? poller.rightControllerGripFloat : poller.leftControllerGripFloat) > 0.5f);
            bool pressed = click && !_down;
            _down = click;
            Vector2 stick = left ? VrInput.LeftStick() : VrInput.RightStick();
            Vector3 miss = _origin + _direction * (0.6f * PlayerScale);

            bool onPanel = RayToPanel(_origin, _direction, out Vector3 hitWorld, out Vector2 local);

            // Thumbstick flick up / down turns the page.
            bool flick = Mathf.Abs(stick.y) > 0.6f;
            if (flick && !_stickHeld && (onPanel || _grabbing)) TurnPage(stick.y > 0f ? -1 : 1);
            _stickHeld = Mathf.Abs(stick.y) > 0.35f && (_stickHeld || flick);

            // Both grips: resize.
            if (grip && otherGrip && other != null && (_resizing || _grabbing || onPanel))
            {
                float dist = Vector3.Distance(hand.position, other.position);
                if (!_resizing)
                {
                    _resizing = true; _grabbing = false;
                    _resizeStartDist = Mathf.Max(0.02f, dist);
                    _resizeStartSize = _config.SketchSize.Value;
                    Buzz(left, 0.2f);
                }
                _config.SketchSize.Value = Mathf.Clamp(_resizeStartSize * dist / _resizeStartDist, 0.4f, 1.6f);
                Resize();
                DrawLaser(_origin, onPanel ? hitWorld : miss, onPanel, true);
                UpdateCursor(onPanel, local, false, false);
                return;
            }
            if (_resizing && !(grip && otherGrip)) { _resizing = false; StorePose(true); }

            // Grab: it snaps into the gripping hand, follows it while held, stays where you let go.
            if (!_grabbing)
            {
                Transform by = null; bool byLeft = left;
                if (grip && (onPanel || HandTouching(hand))) by = hand;
                else if (otherGrip && other != null && HandTouching(other)) { by = other; byLeft = !left; }
                if (by != null) { _grabbing = true; _grabHand = by; _grabLeft = byLeft; Buzz(byLeft, 0.3f); }
            }
            if (_grabbing)
            {
                bool held = _grabLeft == left ? grip : otherGrip;
                if (!held || _grabHand == null)
                {
                    _grabbing = false; _grabHand = null;
                    StorePose(true);
                    Buzz(_grabLeft, 0.15f);
                }
                else
                {
                    HoldInHand(_grabHand);
                    onPanel = RayToPanel(_origin, _direction, out hitWorld, out local);
                }
            }
            bool pointerFree = !_grabbing || _grabHand != hand;

            if (PointerFrame(onPanel && pointerFree, local, pressed)) Buzz(left, 0.3f);
            bool show = onPanel && pointerFree;
            DrawLaser(_origin, show ? hitWorld : miss, show, click);
            UpdateCursor(show, local, _hover != null, click);
        }

        private void ScreenInput()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            KeepCursorFree();
            if (_scaler != null && Mathf.Abs(_scaler.scaleFactor - ScreenScale) > 0.001f)
            {
                _scaler.scaleFactor = ScreenScale;
                _panel.anchoredPosition = ClampScreen(_screenPos);
            }

            Vector2 screen = mouse.position.ReadValue();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_panel, screen, null, out Vector2 local);
            bool inside = Mathf.Abs(local.x) <= W * 0.5f && Mathf.Abs(local.y) <= H * 0.5f;
            float ty = H * 0.5f - local.y;
            float scale = Mathf.Max(0.0001f, _canvas.scaleFactor);
            bool click = mouse.leftButton.isPressed;
            bool pressed = click && !_down;
            _down = click;

            // The right-click pop-up is on top: ignore the mouse while it's up.
            if (RightClickMenu.Busy && !_dragging)
            {
                PointerFrame(false, local, false);
                return;
            }
            if (mouse.rightButton.wasPressedThisFrame && inside && !_dragging)
            {
                OpenRightClick(ty);
                return;
            }

            if (_dragging)
            {
                if (!click) _dragging = false;
                else
                {
                    _screenPos = ClampScreen(_dragStartPos + (screen - _dragScreen) / scale);
                    _panel.anchoredPosition = _screenPos;
                }
                PointerFrame(false, local, false);
                return;
            }
            // Pressing the title area (not a button) drags the board around.
            if (pressed && inside && ty <= LineY + 10f && Find(local.x + W * 0.5f, ty) == null)
            {
                _dragging = true;
                _dragScreen = screen;
                _dragStartPos = _panel.anchoredPosition;
                PointerFrame(false, local, false);
                return;
            }
            PointerFrame(inside, local, pressed);

            float wheel = mouse.scroll.ReadValue().y;
            if (inside && Mathf.Abs(wheel) > 0.01f) TurnPage(wheel > 0f ? -1 : 1);
        }

        private void OpenRightClick(float ty)
        {
            string title = null;
            var items = new List<RightClickMenu.Item>();
            int slot = ty >= RowsY ? (int)((ty - RowsY) / RowStep) : -1;
            int index = _page * RowsPerPage + slot;
            if (slot >= 0 && slot < RowsPerPage && ty - RowsY - slot * RowStep <= RowH && index < _rows.Count)
            {
                Row r = _rows[index];
                if (r.Kind != RowKind.Header)
                {
                    bool on = r.On;
                    var line = new PageLine
                    {
                        Label = r.Label, Click = r.Click, Dec = r.Dec, Inc = r.Inc, IsOn = () => on,
                        Kind = r.Kind == RowKind.Toggle ? (on ? LineKind.On : LineKind.Off) :
                               r.Kind == RowKind.Value ? LineKind.Value :
                               r.Kind == RowKind.Info ? LineKind.Info : LineKind.Action
                    };
                    items.AddRange(RightClickMenu.ForLine(_menu, line, null, out title));
                }
            }
            if (items.Count > 0) items.Add(RightClickMenu.Line());
            items.Add(RightClickMenu.Row("Back", Back));
            items.Add(RightClickMenu.Row("Recenter", Recenter));
            items.Add(RightClickMenu.Row("Close menu", () => SetOpen(false), true));
            for (int i = 0; i < items.Count; i++)
            {
                Action run = items[i].Run;
                if (run != null) items[i].Run = () => { run(); _dirty = true; };
            }
            RightClickMenu.Show(title, items);
        }

        private static void Buzz(bool left, float strength)
        {
            if (GorillaTagger.Instance != null) GorillaTagger.Instance.StartVibration(left, strength, 0.03f);
        }

        private void DrawLaser(Vector3 from, Vector3 to, bool hit, bool pressed)
        {
            if (!_open) { HideLaser(); return; }
            if (_laser == null)
            {
                Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                var go = new GameObject("NonsenseSketchLaser");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _laser = go.AddComponent<LineRenderer>();
                _laser.positionCount = 2; _laser.useWorldSpace = true; _laser.numCapVertices = 6;
                _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _laser.receiveShadows = false;
                _laser.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            Color near = new Color(1f, 1f, 1f, hit ? 0.3f : 0.16f);
            Color far = new Color(1f, 1f, 1f, hit ? (pressed ? 0.95f : 0.75f) : 0f);
            float width = 0.006f * PlayerScale;
            _laser.enabled = true;
            _laser.SetPosition(0, from); _laser.SetPosition(1, to);
            _laser.startColor = near; _laser.endColor = far;
            _laser.startWidth = width * 0.7f; _laser.endWidth = hit ? width : width * 0.4f;
        }

        private void HideLaser()
        {
            if (_laser != null) _laser.enabled = false;
            UpdateCursor(false, Vector2.zero, false, false);
        }

        private void UpdateCursor(bool show, Vector2 local, bool hot, bool pressed)
        {
            if (_cursorRect == null) return;
            if (!show)
            {
                if (_cursorRect.gameObject.activeSelf) _cursorRect.gameObject.SetActive(false);
                return;
            }
            if (!_cursorRect.gameObject.activeSelf) _cursorRect.gameObject.SetActive(true);
            float d = 18f * (pressed ? 0.8f : hot ? 1.3f : 1f);
            float tx = local.x + W * 0.5f, ty = H * 0.5f - local.y;
            _cursorRect.anchoredPosition = new Vector2(tx - d * 0.5f, -(ty - d * 0.5f));
            _cursorRect.sizeDelta = new Vector2(d, d);
            _cursorRing.color = hot ? Sel : new Color(0f, 0f, 0f, 0.5f);
            _cursorRect.SetAsLastSibling();
        }

        // -----------------------------------------------------------------
        // Placement
        // -----------------------------------------------------------------
        private void ApplyMode(bool screen)
        {
            if (_canvas == null) return;
            _screen = screen;
            if (screen)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.worldCamera = null;
                if (_scaler != null) { _scaler.enabled = true; _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; _scaler.scaleFactor = ScreenScale; }
                _canvasRect.localScale = Vector3.one;
                _panel.anchoredPosition = ClampScreen(_screenPos);
                _dragging = false;
                HideLaser();
                FreeCursor();
            }
            else
            {
                _canvas.renderMode = RenderMode.WorldSpace;
                _canvas.worldCamera = NonsenseMenuBehaviour.ResolveViewCamera();
                if (_scaler != null) _scaler.enabled = false;
                _canvasRect.sizeDelta = new Vector2(W, H);
                _panel.anchoredPosition = Vector2.zero;
                Resize();
                RestoreCursor();
                PlaceOrRestore();
            }
        }

        private static float ScreenScale
        {
            get { return Mathf.Clamp(Mathf.Min(Screen.width * 0.9f / W, Screen.height * 0.9f / H), 0.35f, 1.6f); }
        }

        private Vector2 ClampScreen(Vector2 position)
        {
            if (_canvas == null) return position;
            float scale = Mathf.Max(0.0001f, _canvas.scaleFactor);
            float spanX = Mathf.Max(0f, Screen.width * 0.5f / scale + W * 0.5f - 120f);
            float spanY = Mathf.Max(0f, Screen.height * 0.5f / scale + H * 0.5f - 120f);
            position.x = Mathf.Clamp(position.x, -spanX, spanX);
            position.y = Mathf.Clamp(position.y, -spanY, spanY);
            return position;
        }

        private void Resize()
        {
            if (_config == null || _canvasRect == null) return;
            float s = Mathf.Clamp(_config.SketchSize.Value, 0.4f, 1.6f) * (_config.HoldMenu.Value ? 0.55f : 1f) * PlayerScale / W;
            _canvasRect.localScale = new Vector3(s, s, s);
        }

        private void Place()
        {
            Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();
            if (cam == null || _canvasRect == null) return;
            MenuAnchor.GetPose(_config, cam, out Vector3 pos, out Quaternion rot);
            _canvasRect.SetPositionAndRotation(pos, rot);
            Resize();
            StorePose();
        }

        private void Recenter()
        {
            if (_screen)
            {
                _screenPos = Vector2.zero;
                if (_panel != null) _panel.anchoredPosition = Vector2.zero;
                return;
            }
            if (_config != null) _config.SketchSavedSpot.Value = "";
            _grabbing = false;
            Place();
        }

        private void StorePose(bool save = false)
        {
            Transform a = Anchor;
            if (a == null || _canvasRect == null) return;
            _localPosition = a.InverseTransformPoint(_canvasRect.position);
            _localRotation = Quaternion.Inverse(a.rotation) * _canvasRect.rotation;
            _placed = true;
            if (save) SaveSpot();
        }

        private static bool HeadFrame(out Vector3 origin, out Quaternion yaw)
        {
            origin = Vector3.zero; yaw = Quaternion.identity;
            Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();
            if (cam == null) return false;
            Transform head = cam.transform;
            Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Quaternion.Euler(0f, head.eulerAngles.y, 0f) * Vector3.forward;
            origin = head.position;
            yaw = Quaternion.LookRotation(flat.normalized, Vector3.up);
            return true;
        }

        /// <summary>Remembers the spot relative to your head, so it reopens there.</summary>
        private void SaveSpot()
        {
            if (_config == null || _canvasRect == null || !HeadFrame(out Vector3 origin, out Quaternion yaw)) return;
            Quaternion inv = Quaternion.Inverse(yaw);
            Vector3 p = inv * (_canvasRect.position - origin) / PlayerScale;
            Quaternion q = inv * _canvasRect.rotation;
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            float[] v = { p.x, p.y, p.z, q.x, q.y, q.z, q.w };
            string[] parts = new string[v.Length];
            for (int i = 0; i < v.Length; i++) parts[i] = v[i].ToString("0.#####", ci);
            _config.SketchSavedSpot.Value = string.Join(",", parts);
        }

        private bool TryLoadSpot(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero; rotation = Quaternion.identity;
            string raw = _config != null ? _config.SketchSavedSpot.Value : null;
            if (string.IsNullOrEmpty(raw)) return false;
            string[] parts = raw.Split(',');
            if (parts.Length != 7) return false;
            float[] v = new float[7];
            for (int i = 0; i < 7; i++)
            {
                if (!float.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i])) return false;
                if (float.IsNaN(v[i]) || float.IsInfinity(v[i])) return false;
            }
            position = new Vector3(v[0], v[1], v[2]);
            rotation = new Quaternion(v[3], v[4], v[5], v[6]);
            float len = Mathf.Sqrt(rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w);
            if (len < 0.5f || position.magnitude > 2f || position.magnitude < 0.1f) return false;
            rotation = new Quaternion(rotation.x / len, rotation.y / len, rotation.z / len, rotation.w / len);
            return true;
        }

        private void PlaceOrRestore()
        {
            if (_canvasRect == null) return;
            if (!TryLoadSpot(out Vector3 pos, out Quaternion rot) || !HeadFrame(out Vector3 origin, out Quaternion yaw)) { Place(); return; }
            Resize();
            _canvasRect.SetPositionAndRotation(origin + yaw * (pos * PlayerScale), yaw * rot);
            StorePose();
        }

        private static Quaternion HoldYaw(Transform hold, Camera cam)
        {
            Vector3 flat = Vector3.ProjectOnPlane(hold.position - cam.transform.position, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-6f) flat = Vector3.forward;
            return Quaternion.LookRotation(flat.normalized, Vector3.up);
        }

        /// <summary>While gripped: just above the hand, facing you (glides in = the snap).</summary>
        private void HoldInHand(Transform hold)
        {
            Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();
            if (hold == null || cam == null || _canvasRect == null) return;
            float s = Mathf.Abs(_canvasRect.lossyScale.x);
            Vector3 offset = new Vector3(0f, H * s * 0.5f + 0.06f * PlayerScale, 0.03f * PlayerScale);
            Vector3 target = hold.position + HoldYaw(hold, cam) * offset;
            Vector3 look = target - cam.transform.position;
            Quaternion rot = look.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(look.normalized, Vector3.up) : _canvasRect.rotation;
            float k = 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime);
            _canvasRect.SetPositionAndRotation(Vector3.Lerp(_canvasRect.position, target, k), Quaternion.Slerp(_canvasRect.rotation, rot, k));
        }

        private bool HandTouching(Transform hand)
        {
            if (hand == null || _panel == null) return false;
            Vector3 l = _panel.InverseTransformPoint(hand.position);
            float depth = Mathf.Abs(l.z) * Mathf.Abs(_panel.lossyScale.z);
            return depth < 0.09f * PlayerScale && Mathf.Abs(l.x) <= W * 0.5f + 20f && Mathf.Abs(l.y) <= H * 0.5f + 20f;
        }

        private void Follow()
        {
            Resize();
            if (_grabbing || _resizing) return;
            if (_config != null && _config.HoldMenu.Value && GorillaTagger.Instance != null)
            {
                // Above the hand that isn't pointing.
                HoldInHand(_config.SketchPointer.Value == 0 ? GorillaTagger.Instance.rightHandTransform : GorillaTagger.Instance.leftHandTransform);
                StorePose();
                return;
            }
            Transform a = Anchor;
            if (a == null || _canvasRect == null) return;
            if (!_placed) { PlaceOrRestore(); return; }
            Vector3 target = a.TransformPoint(_localPosition);
            Quaternion rot = a.rotation * _localRotation;
            Transform t = _canvasRect;
            if ((t.position - target).sqrMagnitude > 4f) { t.SetPositionAndRotation(target, rot); return; }
            float k = 1f - Mathf.Exp(-28f * Time.unscaledDeltaTime);
            t.SetPositionAndRotation(Vector3.Lerp(t.position, target, k), Quaternion.Slerp(t.rotation, rot, k));
        }

        // -----------------------------------------------------------------
        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            var go = new GameObject("NonsenseSketchMenu");
            if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
            _canvasRect = go.AddComponent<RectTransform>();
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 112;
            _scaler = go.AddComponent<CanvasScaler>();
            go.AddComponent<GraphicRaycaster>();
            _canvasRect.sizeDelta = new Vector2(W, H);

            _panel = NonsenseUI.Rect("Panel", _canvasRect);
            _panel.anchorMin = _panel.anchorMax = _panel.pivot = new Vector2(0.5f, 0.5f);
            _panel.sizeDelta = new Vector2(W, H);
            _panel.anchoredPosition = Vector2.zero;
            _group = _panel.gameObject.AddComponent<CanvasGroup>();

            RectTransform board = NonsenseUI.TopLeft("Board", _panel, 0f, 0f, W, H);
            NonsenseUI.Image(board, SketchArt.Vignette(BoardCentre, BoardEdge), Color.white, Image.Type.Simple);
            _root = NonsenseUI.TopLeft("Root", _panel, 0f, 0f, W, H);
            RectTransform frame = NonsenseUI.TopLeft("Frame", _panel, -FrameMargin, -FrameMargin, W + FrameMargin * 2f, H + FrameMargin * 2f);
            NonsenseUI.Image(frame, SketchArt.Frame(W, H, FrameMargin), Color.white, Image.Type.Simple);

            _cursorRect = NonsenseUI.TopLeft("Cursor", _panel, 0f, 0f, 18f, 18f);
            RectTransform fill = NonsenseUI.Rect("Fill", _cursorRect);
            NonsenseUI.Stretch(fill);
            NonsenseUI.Image(fill, NonsenseSprites.Circle(), Color.white, Image.Type.Simple);
            RectTransform ring = NonsenseUI.Rect("Ring", _cursorRect);
            NonsenseUI.Stretch(ring);
            _cursorRing = NonsenseUI.Image(ring, NonsenseSprites.CircleRing(2f), new Color(0f, 0f, 0f, 0.5f), Image.Type.Simple);
            _cursorRect.gameObject.SetActive(false);

            _panel.gameObject.SetActive(false);
        }

        private void FreeCursor()
        {
            if (!_cursorSaved) { _savedLock = Cursor.lockState; _savedVisible = Cursor.visible; _cursorSaved = true; }
            KeepCursorFree();
        }

        private static void KeepCursorFree()
        {
            if (Cursor.lockState == CursorLockMode.Locked) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;
        }

        private void RestoreCursor()
        {
            if (!_cursorSaved) return;
            Cursor.lockState = _savedLock; Cursor.visible = _savedVisible; _cursorSaved = false;
        }

        private void OnDestroy()
        {
            PadNav.Unregister(this);
            if (_canvasRect != null) Destroy(_canvasRect.gameObject);
            if (_laser != null) Destroy(_laser.gameObject);
        }

        // Controller highlight navigation (PadNav): every clickable box, in screen pixels.
        private void OnEnable() { PadNav.Register(this); }

        bool IPadNavSource.PadNavOpen { get { return _open && _screen && _built && _vis > 0.5f; } }

        void IPadNavSource.PadNavTargets(List<Rect> screenRects)
        {
            if (_panel == null) return;
            for (int i = 0; i < _hits.Count; i++)
            {
                Hit h = _hits[i];
                if (h == null || h.Click == null) continue;
                Vector2 a = PadNav.ScreenPoint(_panel, _canvas, new Vector2(h.X - W * 0.5f, H * 0.5f - (h.Y + h.Bh)));
                Vector2 b = PadNav.ScreenPoint(_panel, _canvas, new Vector2(h.X + h.Bw - W * 0.5f, H * 0.5f - h.Y));
                screenRects.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
            }
        }
    }
}
