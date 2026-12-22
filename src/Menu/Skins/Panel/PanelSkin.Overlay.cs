using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Configuration;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Pop-ups every panel skin shares, drawn on top of the skin:
    /// Search (type on the PC keyboard or the on-screen keys; finds every mod
    /// and setting on every tab, works right there) and the menu style list.
    /// Also the shared "hold in hand" and "touch to press" options.
    /// </summary>
    internal abstract partial class PanelSkin
    {
        private enum Pop { None, Search, Choice, Text }

        private Pop _pop;
        private string _query = string.Empty;
        private int _resultPage;
        private readonly List<PageLine> _results = new List<PageLine>();
        private string _resultsKey;

        // The open dropdown list (menu style, or any choice setting).
        private string _choiceTitle;
        private string[] _choiceOptions, _choiceBlurbs;
        private Func<int> _choiceGet;
        private Action<int> _choiceSet;
        private int _choicePage = -1;

        // The text box being typed into (its own pop-up with the on-screen keys).
        private TextEdit _edit;

        private ConfigEntry<bool> _handEntry, _pokeEntry;
        private bool _pokeDown;

        /// <summary>True while a skin's search box takes the keyboard (mod keybinds stay quiet).</summary>
        internal static bool AnyTyping
        {
            get
            {
                foreach (PanelSkin s in Skins) if (s != null && s._open && (s._pop == Pop.Search || s._pop == Pop.Text)) return true;
                return false;
            }
        }

        protected bool PopupOpen { get { return _pop != Pop.None; } }

        /// <summary>Opens the search pop-up (skins call this from their own Search button).</summary>
        protected void OpenSearch()
        {
            _pop = Pop.Search;
            _resultPage = 0;
            MenuSearch.Discard();
            Dirty = true;
        }

        /// <summary>Opens the list of menu styles.</summary>
        protected void OpenStyles()
        {
            OpenChoice("Menu style", MenuStyles.Names, () => StyleId,
                i => { if (i != StyleId) Menu.SetMenuStyle(i); }, MenuStyles.Blurbs);
        }

        /// <summary>
        /// A real dropdown: every option in one big list, the current one lit.
        /// Clicking one picks it and closes the list.
        /// </summary>
        protected void OpenChoice(string title, string[] options, Func<int> get, Action<int> set, string[] blurbs = null)
        {
            if (options == null || options.Length == 0 || set == null) return;
            _choiceTitle = PageLines.Clean(title);
            _choiceOptions = options;
            _choiceBlurbs = blurbs != null && blurbs.Length >= options.Length ? blurbs : null;
            _choiceGet = get;
            _choiceSet = set;
            _choicePage = -1;   // opens on the page with the current option
            _pop = Pop.Choice;
            Dirty = true;
        }

        /// <summary>
        /// Turns choice lines with 3+ options into dropdowns (a click opens the
        /// list) and text lines into text boxes (a click opens the keyboard).
        /// </summary>
        protected void UseDropdowns(List<PageLine> lines)
        {
            if (lines == null) return;
            foreach (PageLine l in lines)
            {
                if (l == null) continue;
                PageLine line = l;
                if (line.TextSet != null)
                {
                    line.Click = () => OpenText(line);
                    if (line.Value == null) line.Value = () => line.TextGet != null ? line.TextGet() : string.Empty;
                    continue;
                }
                if (line.Options == null || line.Options.Length < 3 || line.Choose == null) continue;
                line.Click = () => OpenChoice(line.Label, line.Options, line.Selected, line.Choose);
            }
        }

        /// <summary>Opens the keyboard pop-up for a text line.</summary>
        protected void OpenText(PageLine line)
        {
            TextEdit edit = TextEdit.From(line);
            if (edit == null) return;
            _edit = edit;
            _pop = Pop.Text;
            Dirty = true;
        }

        private void FinishText(bool save)
        {
            if (save && _edit != null) _edit.Apply();
            _edit = null;
            _lineCache.Clear();
            ClosePop();
        }

        /// <summary>Wheel / stick: pages the search results while it's open, else the skin scrolls.</summary>
        private void RoutedScroll(float x, float y, int dir)
        {
            if (_pop == Pop.Search) { _resultPage += dir; Dirty = true; return; }
            if (_pop == Pop.Choice) { _choicePage = Mathf.Max(0, _choicePage) + dir; Dirty = true; return; }
            if (_pop != Pop.None) return;
            OnScroll(x, y, dir);
        }

        protected static bool InRoom { get { return NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom; } }

        /// <summary>Leaves the room (every skin has this).</summary>
        protected void Disconnect()
        {
            if (InRoom) NetworkSystem.Instance.ReturnToSinglePlayer();
            Dirty = true;
        }

        private void ClosePop()
        {
            _pop = Pop.None;
            Dirty = true;
        }

        // ---- shared options: hold in hand, touch to press --------------------
        protected virtual bool DefaultHoldInHand { get { return false; } }

        private void BindSharedOptions()
        {
            if (Config == null || Config.File == null) return;
            _handEntry = Config.File.Bind(SkinName, "Hold In Hand", DefaultHoldInHand,
                "In VR the menu sits above your hand and goes where it goes (off: it floats where you leave it)");
            _pokeEntry = Config.File.Bind(SkinName, "Touch To Press", DefaultHoldInHand,
                "In VR press buttons by touching them with your other hand (the laser still works)");
        }

        /// <summary>Hold In Hand, for the setup guide.</summary>
        internal bool HeldInHand
        {
            get { return HoldInHandOn; }
            set { if (_handEntry != null) _handEntry.Value = value; }
        }

        protected bool HoldInHandOn { get { return _handEntry != null && _handEntry.Value; } }
        protected bool TouchToPress { get { return _pokeEntry != null && _pokeEntry.Value; } }

        /// <summary>Settings lines for the shared options (every skin lists them).</summary>
        protected List<PageLine> SharedLines()
        {
            var list = new List<PageLine>();
            list.Add(new PageLine
            {
                Label = "Menu style", Kind = LineKind.Value,
                Value = () => MenuStyles.Name(StyleId),
                Click = OpenStyles,
                Dec = () => Menu.SetMenuStyle((StyleId + MenuStyles.Names.Length - 1) % MenuStyles.Names.Length),
                Inc = () => Menu.SetMenuStyle((StyleId + 1) % MenuStyles.Names.Length)
            });
            list.Add(new PageLine { Label = "Search everything", Kind = LineKind.Action, Value = () => "OPEN", Click = OpenSearch });
            list.Add(new PageLine
            {
                Label = "Disconnect", Kind = LineKind.Action,
                Value = () => InRoom ? "Leave room" : "Not in a room",
                Click = Disconnect
            });
            AddShared(list, "Hold in hand (VR)", _handEntry);
            AddShared(list, "Touch to press (VR)", _pokeEntry);
            return list;
        }

        private void AddShared(List<PageLine> list, string label, ConfigEntry<bool> entry)
        {
            if (entry == null) return;
            list.Add(new PageLine
            {
                Label = label, Kind = entry.Value ? LineKind.On : LineKind.Off,
                IsOn = () => entry.Value,
                Click = () => { entry.Value = !entry.Value; Dirty = true; }
            });
        }

        // ---- keyboard (PC) ----------------------------------------------------
        /// <summary>Runs each frame while open: typing, Ctrl+F / slash to search, Escape closes the pop-up.</summary>
        private bool PopupKeys(Keyboard keyboard)
        {
            if (keyboard == null || !HasMenuTools) return false;
            if (_pop == Pop.Search)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) { ClosePop(); MenuSearch.Discard(); return true; }
                if (MenuSearch.ReadKeyboard(ref _query)) { _resultPage = 0; Dirty = true; }
                return true;
            }
            if (_pop == Pop.Text)
            {
                if (_edit == null || keyboard.escapeKey.wasPressedThisFrame) { FinishText(false); return true; }
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) { FinishText(true); return true; }
                if (_edit.ReadPc()) Dirty = true;
                return true;
            }
            if (_pop == Pop.Choice && keyboard.escapeKey.wasPressedThisFrame) { ClosePop(); return true; }
            bool ctrl = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
            if ((ctrl && keyboard.fKey.wasPressedThisFrame) || keyboard.slashKey.wasPressedThisFrame)
            {
                OpenSearch();
                return true;
            }
            return false;
        }

        private void AppendPopupSignature(StringBuilder sb)
        {
            sb.Append("|P").Append((int)_pop).Append(InRoom ? 'R' : '-');
            if (_pop == Pop.Text && _edit != null)
            {
                sb.Append('|').Append(_edit.Text).Append(_edit.Shift ? '^' : '_');
                return;
            }
            if (_pop == Pop.Choice)
            {
                int cur = -1;
                try { cur = _choiceGet != null ? _choiceGet() : -1; } catch { }
                sb.Append('|').Append(_choiceTitle).Append('|').Append(_choicePage).Append('|').Append(cur);
                return;
            }
            if (_pop != Pop.Search) return;
            sb.Append('|').Append(_query).Append('|').Append(_resultPage);
            foreach (PageLine l in _results) sb.Append('|').Append(l.ValueText).Append(l.On ? '1' : '0');
        }

        // ---- drawing ------------------------------------------------------
        private void DrawPopup()
        {
            if (_pop == Pop.None) return;
            Color accent = LaserColor;
            accent.a = 1f;

            // Dim backdrop: clicking it closes the pop-up.
            Image dim = Box(0f, 0f, W, H, new Color(0f, 0f, 0f, 0.55f), 0);
            Hit(0f, 0f, W, H, ClosePop, dim, new Color(0f, 0f, 0f, 0.6f));

            float cw = Mathf.Min(W - 32f, 660f);
            float ch = Mathf.Min(H - 32f, 720f);
            float cx = (W - cw) * 0.5f, cy = (H - ch) * 0.5f;
            Box(cx, cy, cw, ch, new Color(0.075f, 0.078f, 0.095f, 0.98f), 16);
            Outline(cx, cy, cw, ch, new Color(accent.r, accent.g, accent.b, 0.45f), 16, 2);
            Hit(cx, cy, cw, ch, null);   // the card itself swallows clicks

            const float pad = 14f;
            string title = _pop == Pop.Search ? "Search" : _pop == Pop.Text ? (_edit != null ? _edit.Title : "Type") : _choiceTitle ?? "Choose";
            Text(cx + pad, cy + 6f, cw - 80f, 40f, "<b>" + title + "</b>", 22f, Color.white);
            Image closeBg = Box(cx + cw - 46f, cy + 8f, 34f, 34f, new Color(1f, 1f, 1f, 0.07f), 8);
            Icon(cx + cw - 38f, cy + 16f, 18f, NonsenseIcon.Close, Color.white);
            Hit(cx + cw - 46f, cy + 8f, 34f, 34f, () => { if (_pop == Pop.Text) FinishText(false); else ClosePop(); }, closeBg, new Color(0.9f, 0.25f, 0.3f, 0.85f));

            if (_pop == Pop.Search) DrawSearch(cx, cy + 50f, cw, ch - 50f, pad, accent);
            else if (_pop == Pop.Text) DrawTextEdit(cx, cy + 50f, cw, ch - 50f, pad, accent);
            else DrawChoice(cx, cy + 50f, cw, ch - 50f, pad, accent);
        }

        private void DrawChoice(float x, float y, float w, float h, float pad, Color accent)
        {
            string[] names = _choiceOptions ?? new string[0];
            int n = names.Length;
            int cur = -1;
            try { cur = _choiceGet != null ? _choiceGet() : -1; } catch { }
            bool blurbs = _choiceBlurbs != null;
            Color dim = new Color(1f, 1f, 1f, 0.55f);

            // Big rows (easy to hit); pages when they don't all fit.
            const float gap = 6f, pagerH = 48f;
            float rowH = blurbs ? 58f : 48f;
            float listH = h - pad;
            int per = Mathf.Max(1, (int)((listH + gap) / (rowH + gap)));
            bool paged = n > per;
            if (paged) per = Mathf.Max(1, (int)((listH - pagerH - 8f + gap) / (rowH + gap)));
            int pages = Mathf.Max(1, (n + per - 1) / per);
            if (_choicePage < 0) _choicePage = cur >= 0 ? cur / per : 0;
            _choicePage = Mathf.Clamp(_choicePage, 0, pages - 1);

            float bx = x + pad, bw = w - pad * 2f;
            Action<int> set = _choiceSet;
            for (int j = 0; j < per; j++)
            {
                int i = _choicePage * per + j;
                if (i >= n) break;
                float by = y + j * (rowH + gap);
                bool current = i == cur;
                Image bg = Box(bx, by, bw, rowH, current ? new Color(accent.r, accent.g, accent.b, 0.35f) : new Color(1f, 1f, 1f, 0.06f), 10);
                string name = "<b>" + PageLines.Clean(names[i]) + "</b>" + (current ? "  <color=#9fe8b0>(selected)</color>" : "");
                if (blurbs)
                {
                    Text(bx + 14f, by + 2f, bw - 28f, rowH * 0.55f, name, 17f, Color.white, TextAlignmentOptions.BottomLeft);
                    Text(bx + 14f, by + rowH * 0.55f, bw - 28f, rowH * 0.42f, _choiceBlurbs[i], 12f, dim, TextAlignmentOptions.TopLeft);
                }
                else Text(bx + 14f, by, bw - 28f, rowH, name, 17f, Color.white);
                int pick = i;
                Hit(bx, by, bw, rowH, () =>
                    {
                        ClosePop();
                        try { set?.Invoke(pick); } catch (Exception e) { Plugin.Log?.LogWarning(SkinName + " choice: " + e.Message); }
                        _lineCache.Clear();
                    }, bg,
                    current ? new Color(accent.r, accent.g, accent.b, 0.45f) : new Color(1f, 1f, 1f, 0.14f));
            }

            if (paged)
            {
                float py = y + h - pad - pagerH;
                Image prev = Box(bx, py, 140f, pagerH, new Color(1f, 1f, 1f, 0.08f), 10);
                Text(bx, py, 140f, pagerH, "‹ Prev", 16f, Color.white, TextAlignmentOptions.Center);
                Hit(bx, py, 140f, pagerH, () => { _choicePage = (_choicePage - 1 + pages) % pages; Dirty = true; }, prev, new Color(1f, 1f, 1f, 0.16f));
                Text(bx + 150f, py, bw - 300f, pagerH, (_choicePage + 1) + " / " + pages, 15f, dim, TextAlignmentOptions.Center);
                Image next = Box(bx + bw - 140f, py, 140f, pagerH, new Color(1f, 1f, 1f, 0.08f), 10);
                Text(bx + bw - 140f, py, 140f, pagerH, "Next ›", 16f, Color.white, TextAlignmentOptions.Center);
                Hit(bx + bw - 140f, py, 140f, pagerH, () => { _choicePage = (_choicePage + 1) % pages; Dirty = true; }, next, new Color(1f, 1f, 1f, 0.16f));
            }
        }

        private void DrawSearch(float x, float y, float w, float h, float pad, Color accent)
        {
            Color text = Color.white;
            Color dim = new Color(1f, 1f, 1f, 0.55f);

            // Query field.
            float fx = x + pad, fw = w - pad * 2f;
            Box(fx, y, fw, 44f, new Color(1f, 1f, 1f, 0.07f), 10);
            Icon(fx + 12f, y + 12f, 20f, NonsenseIcon.Search, dim);
            bool empty = string.IsNullOrEmpty(_query);
            string shown = empty
                ? (ScreenMode ? "Type to search every tab..." : "Use the keys below to search...")
                : _query + "<color=#" + ColorUtility.ToHtmlStringRGB(accent) + ">|</color>";
            Text(fx + 42f, y, fw - 50f, 44f, shown, 17f, empty ? dim : text);
            y += 54f;

            // Keyboard at the bottom (VR needs it; on PC it's a handy extra).
            const float keyH = 36f, keyGap = 5f;
            float kbH = 5f * (keyH + keyGap);
            float kbY = y + h - 54f - kbH - pad;
            float listH = kbY - y - 44f;

            // Results.
            List<PageLine> results = Results();
            const float rowH = 38f;
            int per = Mathf.Max(1, (int)(listH / rowH));
            int pages = Mathf.Max(1, (results.Count + per - 1) / per);
            _resultPage = Mathf.Clamp(_resultPage, 0, pages - 1);
            if (empty)
                Text(fx, y + 6f, fw, 30f, "Finds every mod and setting on every tab.", 15f, dim);
            else if (results.Count == 0)
                Text(fx, y + 6f, fw, 30f, "No matches for \"" + _query.Trim() + "\"", 15f, dim);
            float ry = y;
            for (int i = _resultPage * per; i < results.Count && i < (_resultPage + 1) * per; i++)
            {
                ResultRow(results[i], fx, ry, fw, rowH - 4f, accent, text, dim);
                ry += rowH;
            }

            // Pager.
            float py = kbY - 40f;
            if (pages > 1)
            {
                Image prev = Box(fx, py, 90f, 32f, new Color(1f, 1f, 1f, 0.07f), 8);
                Text(fx, py, 90f, 32f, "‹ Prev", 14f, text, TextAlignmentOptions.Center);
                Hit(fx, py, 90f, 32f, () => { _resultPage = (_resultPage - 1 + pages) % pages; Dirty = true; }, prev, new Color(1f, 1f, 1f, 0.15f));
                Text(fx + 100f, py, fw - 200f, 32f, (_resultPage + 1) + " / " + pages + "   (" + CountMatches(results) + " found)", 13f, dim, TextAlignmentOptions.Center);
                Image next = Box(fx + fw - 90f, py, 90f, 32f, new Color(1f, 1f, 1f, 0.07f), 8);
                Text(fx + fw - 90f, py, 90f, 32f, "Next ›", 14f, text, TextAlignmentOptions.Center);
                Hit(fx + fw - 90f, py, 90f, 32f, () => { _resultPage = (_resultPage + 1) % pages; Dirty = true; }, next, new Color(1f, 1f, 1f, 0.15f));
            }

            DrawKeys(fx, kbY, fw, keyH, keyGap, accent);
        }

        private static int CountMatches(List<PageLine> results)
        {
            int n = 0;
            foreach (PageLine l in results) if (l.Kind != LineKind.Header) n++;
            return n;
        }

        private List<PageLine> Results()
        {
            string q = (_query ?? string.Empty).Trim();
            string key = q + "|" + _pagesAt;
            if (key == _resultsKey) return _results;
            _resultsKey = key;
            _results.Clear();
            if (q.Length == 0) return _results;
            try { MenuSearch.Find(Pages(), q, _results); }
            catch (Exception e) { Plugin.Log?.LogWarning(SkinName + " search: " + e.Message); }
            _results.RemoveAll(l => l == null || l.Kind == LineKind.Image);
            return _results;
        }

        private void ResultRow(PageLine l, float x, float y, float w, float h, Color accent, Color text, Color dim)
        {
            if (l.Kind == LineKind.Header)
            {
                Text(x + 4f, y + 6f, w - 8f, h - 6f, (l.Label ?? "").ToUpperInvariant(), 12f, accent);
                return;
            }
            Image bg = Box(x, y, w, h, new Color(1f, 1f, 1f, 0.045f), 8);
            Mod mod = IsToggle(l) || l.Kind == LineKind.Action ? ModRegistry.Find(l.Label) : null;
            float right = x + w;
            if (mod != null && mod.HasSettings)
            {
                Image gear = Box(right - h, y, h, h, new Color(1f, 1f, 1f, 0.06f), 8);
                Icon(right - h + (h - 18f) * 0.5f, y + (h - 18f) * 0.5f, 18f, NonsenseIcon.Gear, dim);
                Mod captured = mod;
                Hit(right - h, y, h, h, () => { ClosePop(); OpenModSettingsHere(captured); }, gear, new Color(1f, 1f, 1f, 0.16f));
                right -= h + 6f;
            }
            float rw = right - x;

            switch (l.Kind)
            {
                case LineKind.On:
                case LineKind.Off:
                {
                    bool on = l.On;
                    TextMeshProUGUI t = Text(x + 12f, y, rw - 90f, h, l.Label, 15f, text);
                    Image pill = Box(right - 66f, y + (h - 24f) * 0.5f, 56f, 24f, on ? accent : new Color(1f, 1f, 1f, 0.12f), 12);
                    Text(right - 66f, y + (h - 24f) * 0.5f, 56f, 24f, on ? "ON" : "OFF", 12f, Color.white, TextAlignmentOptions.Center, true);
                    Hit(x, y, rw, h, l.Click, bg, new Color(1f, 1f, 1f, 0.11f), t, Color.white).Line = l;
                    return;
                }
                case LineKind.Info:
                    Text(x + 12f, y, rw * 0.55f, h, l.Label, 15f, dim);
                    Text(x + rw * 0.45f, y, rw * 0.55f - 12f, h, l.ValueText, 14f, dim, TextAlignmentOptions.MidlineRight);
                    Hit(x, y, rw, h, null).Line = l;
                    return;
                case LineKind.Action:
                {
                    string v = l.ValueText;
                    TextMeshProUGUI t = Text(x + 12f, y, rw * 0.65f, h, l.Label, 15f, text);
                    Text(x + rw * 0.5f, y, rw * 0.5f - 12f, h, string.IsNullOrEmpty(v) ? "›" : v, 13f, accent, TextAlignmentOptions.MidlineRight, true);
                    Hit(x, y, rw, h, l.Click, bg, new Color(1f, 1f, 1f, 0.11f), t, Color.white).Line = l;
                    return;
                }
                default:
                {
                    Text(x + 12f, y, rw * 0.5f, h, l.Label, 15f, text);
                    if (IsStepper(l))
                    {
                        float vx = x + rw * 0.5f, vw = rw * 0.5f - 6f;
                        Image dec = Box(vx, y + 4f, 30f, h - 8f, new Color(1f, 1f, 1f, 0.08f), 6);
                        Text(vx, y, 30f, h, "‹", 18f, accent, TextAlignmentOptions.Center, true);
                        Hit(vx, y, 30f, h, l.Dec, dec, new Color(1f, 1f, 1f, 0.18f)).Line = l;
                        Text(vx + 34f, y, vw - 68f, h, l.ValueText, 14f, Color.white, TextAlignmentOptions.Center);
                        if (l.Click != null) Hit(vx + 34f, y, vw - 68f, h, l.Click).Line = l;
                        Image inc = Box(vx + vw - 30f, y + 4f, 30f, h - 8f, new Color(1f, 1f, 1f, 0.08f), 6);
                        Text(vx + vw - 30f, y, 30f, h, "›", 18f, accent, TextAlignmentOptions.Center, true);
                        Hit(vx + vw - 30f, y, 30f, h, l.Inc, inc, new Color(1f, 1f, 1f, 0.18f)).Line = l;
                    }
                    else
                    {
                        Text(x + rw * 0.5f, y, rw * 0.5f - 12f, h, l.ValueText, 14f, Color.white, TextAlignmentOptions.MidlineRight);
                        Hit(x, y, rw, h, l.Click, bg, new Color(1f, 1f, 1f, 0.11f)).Line = l;
                    }
                    return;
                }
            }
        }

        /// <summary>The search keys (capitals, no Shift).</summary>
        private void DrawKeys(float x, float y, float w, float keyH, float gap, Color accent)
        {
            DrawKeyGrid(x, y, w, keyH, gap, accent, MenuSearch.KeyRows, null,
                key => { _query = MenuSearch.Press(_query, key); _resultPage = 0; Dirty = true; });
        }

        /// <summary>
        /// An on-screen keyboard: the rows, then Space / Delete / Clear (and
        /// Shift when <paramref name="edit"/> is given; its letters follow Shift).
        /// </summary>
        private void DrawKeyGrid(float x, float y, float w, float keyH, float gap, Color accent, string[] rows, TextEdit edit, Action<string> press)
        {
            int most = 1;
            foreach (string row in rows) most = Mathf.Max(most, row.Length);
            float keyW = (w - gap * (most - 1)) / most;
            Color fill = new Color(1f, 1f, 1f, 0.08f);
            for (int r = 0; r < rows.Length; r++)
            {
                string row = rows[r];
                float rowW = row.Length * keyW + (row.Length - 1) * gap;
                float kx = x + (w - rowW) * 0.5f;
                for (int i = 0; i < row.Length; i++)
                {
                    string key = row[i].ToString();
                    Key(kx, y, keyW, keyH, edit != null ? edit.Label(row[i]) : key, key, fill, press);
                    kx += keyW + gap;
                }
                y += keyH + gap;
            }
            Color soft = new Color(accent.r, accent.g, accent.b, 0.35f);
            if (edit != null)
            {
                float quarter = (w - gap * 3f) / 4f;
                Key(x, y, quarter, keyH, "Shift", "SHIFT", edit.Shift ? new Color(accent.r, accent.g, accent.b, 0.6f) : fill, press);
                Key(x + quarter + gap, y, quarter, keyH, "Space", "SPACE", fill, press);
                Key(x + 2f * (quarter + gap), y, quarter, keyH, "Delete", "DEL", fill, press);
                Key(x + 3f * (quarter + gap), y, quarter, keyH, "Clear", "CLEAR", soft, press);
                return;
            }
            float third = (w - gap * 2f) / 3f;
            Key(x, y, third, keyH, "Space", "SPACE", fill, press);
            Key(x + third + gap, y, third, keyH, "Delete", "DEL", fill, press);
            Key(x + 2f * (third + gap), y, third, keyH, "Clear", "CLEAR", soft, press);
        }

        private void Key(float x, float y, float w, float h, string label, string key, Color fill, Action<string> press)
        {
            Image bg = Box(x, y, w, h, fill, 7);
            TextMeshProUGUI t = Text(x, y, w, h, label, 16f, Color.white, TextAlignmentOptions.Center, true);
            Hit(x, y, w, h, () => press(key), bg, Lighter(fill, 0.25f), t, Color.white);
        }

        /// <summary>The text box pop-up: the text, the keys, Done and Cancel.</summary>
        private void DrawTextEdit(float x, float y, float w, float h, float pad, Color accent)
        {
            TextEdit edit = _edit;
            if (edit == null) return;
            Color dim = new Color(1f, 1f, 1f, 0.55f);
            float fx = x + pad, fw = w - pad * 2f;

            Box(fx, y, fw, 54f, new Color(1f, 1f, 1f, 0.08f), 10);
            Outline(fx, y, fw, 54f, new Color(accent.r, accent.g, accent.b, 0.6f), 10, 2);
            Text(fx + 14f, y, fw - 28f, 54f, edit.Shown(ColorUtility.ToHtmlStringRGB(accent)), 19f, edit.Empty ? dim : Color.white);
            y += 60f;
            Text(fx, y, fw, 26f, (edit.Text ?? string.Empty).Length + " / " + edit.Max +
                 (ScreenMode ? "   ·   type on your keyboard, Enter = Done, Esc = Cancel" : "   ·   press the keys below"), 13f, dim);
            y += 34f;

            // Done / Cancel at the bottom, the keys above them.
            const float btnH = 52f, keyH = 44f, keyGap = 6f;
            float by = y + h - 94f - btnH - pad;
            float kbH = (TextEdit.Rows.Length + 1) * (keyH + keyGap);
            float ky = Mathf.Max(y, by - 12f - kbH);
            Action<string> press = key => { if (_edit != null) { _edit.Press(key); Dirty = true; } };
            DrawKeyGrid(fx, ky, fw, keyH, keyGap, accent, TextEdit.Rows, edit, press);

            float half = (fw - 10f) * 0.5f;
            Image cancel = Box(fx, by, half, btnH, new Color(1f, 1f, 1f, 0.08f), 10);
            Text(fx, by, half, btnH, "Cancel", 18f, Color.white, TextAlignmentOptions.Center, true);
            Hit(fx, by, half, btnH, () => FinishText(false), cancel, new Color(1f, 1f, 1f, 0.16f));
            Image done = Box(fx + half + 10f, by, half, btnH, new Color(accent.r, accent.g, accent.b, 0.75f), 10);
            Text(fx + half + 10f, by, half, btnH, "Done", 18f, Color.white, TextAlignmentOptions.Center, true);
            Hit(fx + half + 10f, by, half, btnH, () => FinishText(true), done, new Color(accent.r, accent.g, accent.b, 0.95f));
        }

        // ---- touch to press (VR) -----------------------------------------
        /// <summary>
        /// The tip of the pointing hand touching the panel presses what's
        /// under it (like the classic hand-held menus). True while the hand is
        /// close enough that the laser should step aside.
        /// </summary>
        private bool PokeFrame(Transform hand, bool left)
        {
            if (!TouchToPress || hand == null || Panel == null) { _pokeDown = false; return false; }
            Vector3 tip = hand.TransformPoint(new Vector3(0f, -0.1f, 0f));
            Vector3 l = Panel.InverseTransformPoint(tip);
            float depth = Mathf.Abs(l.z) * Mathf.Abs(Panel.lossyScale.z);
            bool inside = Mathf.Abs(l.x) <= W * 0.5f && Mathf.Abs(l.y) <= H * 0.5f;
            float s = PlayerScale;
            if (!inside || depth > 0.1f * s) { _pokeDown = false; return false; }
            // Lift a little further than the touch distance before the next press (shaky fingers).
            bool touching = depth < (_pokeDown ? 0.045f : 0.025f) * s;
            bool pressed = touching && !_pokeDown;
            _pokeDown = touching;
            var local = new Vector2(l.x, l.y);
            if (PointerFrame(true, local, pressed)) Buzz(left, 0.35f);
            HideLaser();
            UpdateCursor(true, local, _hover != null, touching);
            return true;
        }
    }
}
