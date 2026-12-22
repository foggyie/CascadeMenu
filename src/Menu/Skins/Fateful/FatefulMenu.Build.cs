using System;
using System.Collections.Generic;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    internal sealed partial class FatefulMenu
    {
        private sealed class TabRow
        {
            public RectTransform Rect;
            public Image Bg;
            public Image Icon;
            public TMP_Text Label;
            public float X;
            public float W;
            public float TextW;
            public float SelT;
            public bool Hover;
        }

        private RectTransform _content;
        private RectTransform _subBar;
        private RectTransform _subTrack;
        private RectTransform _subView;
        private RectTransform _subContent;
        private Image _subPill;
        private RectTransform _subLeft;
        private RectTransform _subRight;
        private Image _subLeftIcon;
        private Image _subRightIcon;
        private Image _subLeftBg;
        private Image _subRightBg;
        private readonly List<float> _subXs = new List<float>();
        private readonly List<float> _subWs = new List<float>();
        private readonly List<TMP_Text> _subTexts = new List<TMP_Text>();
        private float _subContentW;
        private float _subViewW;
        private float _subOffset;
        private float _subOffsetTarget;
        private float _subPillX;
        private float _subPillW;
        private bool _subPlaced;
        private int _subSeen = -1;
        private int _subHover = -1;
        private bool _subLeftHot;
        private bool _subRightHot;
        private RectTransform _viewport;
        private RectTransform _contentRect;
        private RectTransform _keyboard;
        private TMP_Text _keyboardTitle;
        private RectTransform _scrollThumb;
        private RectTransform _scrollHammer;
        private FatefulHit _scrollHammerHit;

        private RectTransform _searchButton;
        private Image _searchButtonBg;
        private Image _searchButtonIcon;
        private RectTransform _searchField;
        private CanvasGroup _searchFieldGroup;
        private Image _searchFieldBg;
        private TMP_Text _searchText;
        private RectTransform _searchClear;

        private RectTransform _tabTrack;
        private RectTransform _tabView;
        private RectTransform _tabStrip;
        private RectTransform _tabPrev;
        private RectTransform _tabNext;
        private Image _tabPrevIcon;
        private Image _tabNextIcon;
        private Image _tabPill;
        private float _tabViewW;
        private float _tabContentW;
        private float _tabTarget;
        private bool _tabFollow = true;
        private float _tabOffset;
        private float _tabPillX;
        private float _tabPillW;
        private bool _tabPillPlaced;
        private bool _tabPrevHot;
        private bool _tabNextHot;

        private RectTransform _bar;
        private CanvasGroup _barGroup;
        private RectTransform _tile;
        private CanvasGroup _tileGroup;
        private Image _tileBg;
        private TMP_Text _tileSub;

        private readonly List<TabRow> _tabRows = new List<TabRow>();
        private readonly List<FatefulSwitch> _switches = new List<FatefulSwitch>();

        // -----------------------------------------------------------------
        // Canvas + static chrome
        // -----------------------------------------------------------------
        private void EnsureCanvas()
        {
            if (_canvas != null) return;

            var go = new GameObject("FatefulMenuCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            UnityEngine.Object.DontDestroyOnLoad(go);
            _canvas = go.GetComponent<Canvas>();
            _scaler = go.GetComponent<CanvasScaler>();
            _canvasRect = (RectTransform)go.transform;
            _canvasRect.anchorMin = _canvasRect.anchorMax = new Vector2(0.5f, 0.5f);
            _canvasRect.pivot = new Vector2(0.5f, 0.5f);
            _canvasRect.sizeDelta = new Vector2(W, FrameH);
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 110;

            BuildChrome();
        }

        private void BuildChrome()
        {
            _panel = NonsenseUI.Rect("Panel", _canvasRect);
            _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 0.5f);
            _panel.pivot = new Vector2(0.5f, 0.5f);
            _panel.anchoredPosition = Vector2.zero;
            _panel.sizeDelta = new Vector2(W, FrameH);

            _body = Node("Body", _panel, 0f, 0f, W, H);
            _body.pivot = new Vector2(0.5f, 0.5f);
            _body.anchoredPosition = new Vector2(W * 0.5f, -H * 0.5f);
            _bodyGroup = _body.gameObject.AddComponent<CanvasGroup>();

            var bg = Node("Background", _body, 0f, 0f, W, H);
            Box(bg, FatefulPalette.Panel, 22);
            var edge = Node("Edge", _body, 0f, 0f, W, H);
            NonsenseUI.Outline(edge, FatefulPalette.Border, 22, 1);

            BuildHeader();
            BuildContent();
            BuildKeyboard();
            BuildBar();
            BuildTile();
        }

        // -----------------------------------------------------------------
        // Header: logo, tab strip, search, settings
        // -----------------------------------------------------------------
        private void BuildHeader()
        {
            Text(Node("Logo", _body, 28f, 14f, 220f, 30f), "Fateful", 19f,
                FatefulPalette.Text, TextAlignmentOptions.MidlineLeft, true);

            var rule = Node("HeaderRule", _body, 20f, 51f, W - 40f, 1f);
            NonsenseUI.Solid(rule, FatefulPalette.Border);

            BuildTabs();
            BuildSearch();

            var gear = Node("Gear", _body, 834f, 15f, 28f, 28f);
            var gearBg = NonsenseUI.Image(gear, NonsenseSprites.Circle(), Color.clear, Image.Type.Simple);
            var gearIcon = NonsenseUI.Image(Node("Icon", gear, 6f, 6f, 16f, 16f),
                NonsenseIcons.Get(NonsenseIcon.Gear), FatefulPalette.TextDim, Image.Type.Simple);
            RegisterChrome(gear, OpenSettings, on =>
            {
                if (gearBg != null) gearBg.color = on ? FatefulPalette.SurfaceHover : Color.clear;
                if (gearIcon != null) gearIcon.color = on ? FatefulPalette.Text : FatefulPalette.TextDim;
            });
        }

        private void BuildTabs()
        {
            _tabViewW = 604f;
            _tabContentW = 0f;

            _tabTrack = Node("TabBar", _body, 108f, 10f, 652f, 38f);
            Box(_tabTrack, FatefulPalette.SurfaceSunken, 12);

            _tabView = Node("TabView", _body, 132f, 14f, _tabViewW, 30f);
            NonsenseUI.Clip(_tabView);
            _tabStrip = Node("TabStrip", _tabView, 0f, 0f, 0f, 30f);

            var pillRect = Node("TabPill", _tabStrip, 0f, 1f, 0f, 28f);
            _tabPill = Box(pillRect, FatefulPalette.SurfaceHover, 9);

            float x = 0f;
            for (int i = 0; i < SimpleTabs.Tabs.Length; i++)
            {
                int index = i;
                string name = SimpleTabs.Tabs[i].Name;

                var row = Node("Tab" + i, _tabStrip, x, 0f, 220f, 30f);
                var rowBg = Box(row, Color.clear, 9);
                var iconRect = Node("Icon", row, 12f, 8f, 14f, 14f);
                var icon = NonsenseUI.Image(iconRect, NonsenseIcons.Get(SimpleTabs.Tabs[i].Icon),
                    FatefulPalette.TextMuted, Image.Type.Simple);
                var labelRect = Node("Label", row, 32f, 0f, 160f, 30f);
                var label = Text(labelRect, name, 12.5f, FatefulPalette.TextDim, TextAlignmentOptions.MidlineLeft);

                float textW = Mathf.Clamp(label.preferredWidth, 14f, 150f);
                float width = 44f + textW;
                row.sizeDelta = new Vector2(width, 30f);
                labelRect.sizeDelta = new Vector2(width - 40f, 30f);

                var tabRow = new TabRow
                {
                    Rect = row, Bg = rowBg, Icon = icon, Label = label,
                    X = x, W = width, TextW = textW
                };
                _tabRows.Add(tabRow);
                RegisterChrome(row, () => SetTab(index), on => tabRow.Hover = on);

                x += width + 2f;
            }

            _tabContentW = Mathf.Max(0f, x - 2f);
            _tabStrip.sizeDelta = new Vector2(_tabContentW, 30f);

            _tabPrev = Node("TabPrev", _body, 108f, 14f, 24f, 30f);
            _tabPrevIcon = NonsenseUI.Image(Node("Icon", _tabPrev, 7f, 10f, 10f, 10f),
                NonsenseIcons.Get(NonsenseIcon.ChevronLeft), FatefulPalette.TextMuted, Image.Type.Simple);
            RegisterChrome(_tabPrev, () =>
            {
                _tabFollow = false;
                _tabTarget = Mathf.Max(0f, _tabTarget - _tabViewW * 0.7f);
            }, on => _tabPrevHot = on);

            _tabNext = Node("TabNext", _body, 736f, 14f, 24f, 30f);
            _tabNextIcon = NonsenseUI.Image(Node("Icon", _tabNext, 7f, 10f, 10f, 10f),
                NonsenseIcons.Get(NonsenseIcon.ChevronRight), FatefulPalette.TextMuted, Image.Type.Simple);
            RegisterChrome(_tabNext, () =>
            {
                _tabFollow = false;
                _tabTarget = Mathf.Min(Mathf.Max(0f, _tabContentW - _tabViewW),
                    _tabTarget + _tabViewW * 0.7f);
            }, on => _tabNextHot = on);
        }

        private void BuildSearch()
        {
            _searchButton = Node("SearchButton", _body, 764f, 14f, 32f, 30f);
            _searchButtonBg = NonsenseUI.Image(_searchButton, NonsenseSprites.Circle(), Color.clear, Image.Type.Simple);
            _searchButtonIcon = NonsenseUI.Image(Node("Icon", _searchButton, 8f, 7f, 16f, 16f),
                NonsenseIcons.Get(NonsenseIcon.Search), FatefulPalette.TextDim, Image.Type.Simple);
            RegisterChrome(_searchButton, () => { _searchFocused = true; _dirty = true; }, on =>
            {
                if (_searchButtonBg != null) _searchButtonBg.color = on ? FatefulPalette.SurfaceHover : Color.clear;
                if (_searchButtonIcon != null) _searchButtonIcon.color = on ? FatefulPalette.Text : FatefulPalette.TextDim;
            }, true);

            _searchField = Node("SearchField", _body, 616f, 14f, 180f, 30f);
            _searchFieldGroup = _searchField.gameObject.AddComponent<CanvasGroup>();
            _searchFieldGroup.alpha = 0f;
            _searchFieldBg = Box(_searchField, FatefulPalette.Surface, 9);
            var fieldEdge = Node("Edge", _searchField, 0f, 0f, 180f, 30f);
            NonsenseUI.Outline(fieldEdge, FatefulPalette.Border, 9, 1);
            _searchText = Text(Node("Text", _searchField, 12f, 0f, 138f, 30f), string.Empty, 11f,
                FatefulPalette.TextMuted, TextAlignmentOptions.MidlineLeft);

            var clear = Node("Clear", _searchField, 150f, 3f, 24f, 24f);
            _searchClear = clear;
            var clearIcon = NonsenseUI.Image(Node("Icon", clear, 6f, 6f, 12f, 12f), NonsenseIcons.Get(NonsenseIcon.Close),
                FatefulPalette.TextMuted, Image.Type.Simple);
            RegisterChrome(_searchField, () => { _searchFocused = true; _dirty = true; }, on =>
            {
                if (_searchFieldBg != null)
                    _searchFieldBg.color = on ? FatefulPalette.SurfaceHover : FatefulPalette.Surface;
            }, true);
            RegisterChrome(clear, () =>
            {
                _query = string.Empty;
                _scroll = 0f;
                _scrollTarget = 0f;
                _dirty = true;
            }, on =>
            {
                if (clearIcon != null) clearIcon.color = on ? FatefulPalette.Text : FatefulPalette.TextMuted;
            }, true);

            _searchField.gameObject.SetActive(false);
        }

        // -----------------------------------------------------------------
        // Content: category bar + fast-scrolling row list
        // -----------------------------------------------------------------
        private void BuildContent()
        {
            _content = Node("Content", _body, 0f, HeaderH, W, ViewH);

            _subBar = Node("SubBar", _content, 12f, 0f, 724f, 30f);
            _viewport = Node("Viewport", _content, 20f, 42f, ContentW, ViewportH);
            NonsenseUI.Clip(_viewport);
            _contentRect = Node("Rows", _viewport, 0f, 0f, ContentW, ViewportH);

            _scrollThumb = Node("ScrollThumb", _body, W - 23f, HeaderH + 45f, 3f, 40f);
            _scrollThumb.anchoredPosition = new Vector2(W - 23f, -(HeaderH + 45f));
            Box(_scrollThumb, new Color(1f, 1f, 1f, 0f), 2);
            _scrollThumb.gameObject.SetActive(false);

            _scrollHammer = Node("ScrollHammer", _body, W - 26f, HeaderH + 42f, 20f, ViewportH);
            _scrollHammerHit = RegisterChrome(_scrollHammer, null, on => _scrollHot = on, true);
            _scrollHammer.gameObject.SetActive(false);
        }

        // VR keyboard: three layers (lower, upper, symbols), docked to the
        // bottom of the window over the rows. The title strip shows what is
        // being typed, so the field itself can scroll out of view.
        private const float KbH = 262f;
        private const float KbPad = 12f;
        private const float KbKeyH = 36f;
        private const float KbGap = 6f;

        private static readonly string[][] KbLayers =
        {
            new[] { "1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm" },
            new[] { "1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" },
            new[] { "1234567890", "!@#$%^&*()", "-_=+[]{}:", ".,?/;'\"" }
        };

        private sealed class KbKey
        {
            public int Row, Col;
            public TMP_Text Label;
        }

        private readonly List<KbKey> _kbKeys = new List<KbKey>();
        private int _kbLayer;          // 0 lower, 1 upper (shift), 2 symbols
        private TMP_Text _kbShiftLabel;
        private TMP_Text _kbModeLabel;
        private Image _kbShiftBg;
        private TMP_Text _keyboardText;

        private static readonly Color KeyColor = new Color(0.205f, 0.205f, 0.215f, 1f);
        private static readonly Color KeyHot = new Color(0.29f, 0.29f, 0.305f, 1f);
        private static readonly Color KeySpecial = new Color(0.15f, 0.15f, 0.16f, 1f);
        private static readonly Color KeyEdge = new Color(1f, 1f, 1f, 0.07f);

        private void BuildKeyboard()
        {
            float kbW = ContentW;
            float kbY = HeaderH + 42f + ViewportH - KbH - 4f;
            _keyboard = Node("Keyboard", _body, 20f, kbY, kbW, KbH);
            Box(_keyboard, new Color(0.075f, 0.075f, 0.08f, 0.985f), 16);
            RegisterChrome(_keyboard, null, null, true);
            NonsenseUI.Outline(Node("Edge", _keyboard, 0f, 0f, kbW, KbH), FatefulPalette.BorderStrong, 16, 1);

            // Title strip: field name + live preview of the text.
            _keyboardTitle = Text(Node("Title", _keyboard, KbPad + 4f, 8f, 180f, 30f), "SEARCH", 9f,
                FatefulPalette.TextMuted, TextAlignmentOptions.MidlineLeft, true);
            var preview = Node("Preview", _keyboard, KbPad + 190f, 8f, kbW - KbPad * 2f - 190f, 30f);
            Box(preview, FatefulPalette.SurfaceSunken, 9);
            NonsenseUI.Outline(Node("Edge", preview, 0f, 0f, kbW - KbPad * 2f - 190f, 30f), FatefulPalette.Accent, 9, 1);
            _keyboardText = Text(Node("Text", preview, 12f, 0f, kbW - KbPad * 2f - 214f, 30f), string.Empty, 12.5f,
                FatefulPalette.Text, TextAlignmentOptions.MidlineLeft);
            _keyboardText.overflowMode = TextOverflowModes.Ellipsis;
            _keyboardText.textWrappingMode = TextWrappingModes.NoWrap;

            float inner = kbW - KbPad * 2f;
            float unit = (inner - KbGap * 9f) / 10f;
            float top = 46f;
            _kbKeys.Clear();

            // Rows 0-2: character keys, centred.
            for (int r = 0; r < 3; r++)
            {
                int count = KbLayers[0][r].Length;
                float rowW = count * unit + (count - 1) * KbGap;
                float x = KbPad + (inner - rowW) * 0.5f;
                for (int c = 0; c < count; c++)
                {
                    AddCharKey(r, c, x, top, unit);
                    x += unit + KbGap;
                }
                top += KbKeyH + KbGap;
            }

            // Row 3: shift, 7 characters, delete.
            {
                float side = (inner - 7f * unit - 8f * KbGap) * 0.5f;
                float x = KbPad;
                var shift = AddKey("SHIFT", "SHIFT", x, top, side, true);
                _kbShiftLabel = shift.Key;
                _kbShiftBg = shift.Bg;
                x += side + KbGap;
                for (int c = 0; c < 7; c++)
                {
                    AddCharKey(3, c, x, top, unit);
                    x += unit + KbGap;
                }
                AddKey("DEL", "DEL", x, top, side, true);
                top += KbKeyH + KbGap;
            }

            // Row 4: mode, space, clear, done.
            {
                float x = KbPad;
                float mode = unit * 1.5f + KbGap * 0.5f;
                float clear = mode;
                float done = unit * 2f + KbGap;
                float space = inner - mode - clear - done - KbGap * 3f;
                _kbModeLabel = AddKey("?123", "MODE", x, top, mode, true).Key;
                x += mode + KbGap;
                AddKey("SPACE", "SPACE", x, top, space, true);
                x += space + KbGap;
                AddKey("CLEAR", "CLEAR", x, top, clear, true);
                x += clear + KbGap;
                var doneKey = AddKey("DONE", "DONE", x, top, done, true);
                doneKey.Bg.color = FatefulPalette.Accent;
                doneKey.Key.color = Color.white;
                doneKey.Fixed = true;
            }

            SetKbLayer(0);
            _keyboard.gameObject.SetActive(false);
        }

        private sealed class KeyParts
        {
            public Image Bg;
            public TMP_Text Key;
            public bool Fixed;   // keeps its own colours (DONE)
        }

        private void AddCharKey(int row, int col, float x, float y, float w)
        {
            var parts = AddKey(string.Empty, null, x, y, w, false);
            var key = new KbKey { Row = row, Col = col, Label = parts.Key };
            _kbKeys.Add(key);
            // Re-route the click to the key's character in the current layer.
            _chromeHits[_chromeHits.Count - 1].Click = () => TypeKey(CharAt(key));
        }

        private string CharAt(KbKey key)
        {
            string row = KbLayers[_kbLayer][key.Row];
            return key.Col < row.Length ? row[key.Col].ToString() : string.Empty;
        }

        private void SetKbLayer(int layer)
        {
            _kbLayer = layer;
            foreach (KbKey key in _kbKeys)
                if (key.Label != null) key.Label.text = CharAt(key);
            if (_kbModeLabel != null) _kbModeLabel.text = layer == 2 ? "ABC" : "?123";
            if (_kbShiftLabel != null) _kbShiftLabel.text = layer == 2 ? "SHIFT" : layer == 1 ? "SHIFT ON" : "SHIFT";
            if (_kbShiftBg != null) _kbShiftBg.color = layer == 1 ? FatefulPalette.Accent : KeySpecial;
        }

        private void TypeKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            switch (key)
            {
                case "SHIFT":
                    SetKbLayer(_kbLayer == 1 ? 0 : 1);
                    return;
                case "MODE":
                    SetKbLayer(_kbLayer == 2 ? 0 : 2);
                    return;
            }

            if (_edit != null)
            {
                PressEditKey(key);
            }
            else if (key == "DONE")
            {
                _searchFocused = false;
                _dirty = true;
            }
            else
            {
                _query = MenuSearch.Press(_query, key.Length == 1 ? key.ToUpperInvariant() : key);
                _scroll = 0f;
                _scrollTarget = 0f;
                _dirty = true;
            }

            // Shift is one letter only, like a phone keyboard.
            if (_kbLayer == 1 && key.Length == 1 && char.IsLetter(key[0])) SetKbLayer(0);
        }

        private KeyParts AddKey(string text, string key, float x, float y, float w, bool special)
        {
            var rect = Node("Key", _keyboard, x, y, w, KbKeyH);
            var parts = new KeyParts();
            Color rest = special ? KeySpecial : KeyColor;
            parts.Bg = Box(rect, rest, 9);
            NonsenseUI.Outline(Node("Edge", rect, 0f, 0f, w, KbKeyH), KeyEdge, 9, 1);
            parts.Key = Text(Node("Label", rect, 0f, 0f, w, KbKeyH), text, special ? 10f : 15f,
                FatefulPalette.Text, TextAlignmentOptions.Center, special);
            RegisterChrome(rect, () => TypeKey(key), on =>
            {
                if (parts.Fixed)
                {
                    parts.Bg.color = on ? Color.Lerp(FatefulPalette.Accent, Color.white, 0.2f) : FatefulPalette.Accent;
                    return;
                }
                bool shiftOn = key == "SHIFT" && _kbLayer == 1;
                parts.Bg.color = shiftOn ? FatefulPalette.Accent : on ? KeyHot : rest;
                parts.Key.color = on ? FatefulPalette.Accent : FatefulPalette.Text;
                if (shiftOn) parts.Key.color = Color.white;
            }, true);
            return parts;
        }

        // -----------------------------------------------------------------
        // Floating window bar + minimised tile
        // -----------------------------------------------------------------
        private void BuildBar()
        {
            float x = (W - BarW) * 0.5f;
            _bar = Node("Bar", _panel, x, H + BarGap, BarW, BarH);
            _barGroup = _bar.gameObject.AddComponent<CanvasGroup>();
            Box(_bar, FatefulPalette.Surface, 19);
            var barEdge = Node("BarEdge", _bar, 0f, 0f, BarW, BarH);
            NonsenseUI.Outline(barEdge, FatefulPalette.Border, 19, 1);

            var rule = Node("Rule", _bar, 40f, 11f, 1f, 16f);
            NonsenseUI.Solid(rule, FatefulPalette.Border);

            AddBarButton(_bar, 4f, NonsenseIcon.Sidebar, () =>
            {
                if (_minimized) SetMinimized(false);
                _searchFocused = true;
                _dirty = true;
            });
            AddBarButton(_bar, 47f, NonsenseIcon.Minus, () => SetMinimized(!_minimized));
            AddBarButton(_bar, 81f, NonsenseIcon.Move, BringHere);
            AddBarButton(_bar, 115f, NonsenseIcon.Close, () => SetOpen(false));
        }

        private void AddBarButton(RectTransform bar, float x, NonsenseIcon icon, Action click)
        {
            var button = Node("BarBtn", bar, x, 4f, 30f, 30f);
            var bg = NonsenseUI.Image(button, NonsenseSprites.Circle(), Color.clear, Image.Type.Simple);
            var iconImg = NonsenseUI.Image(Node("Icon", button, 8f, 8f, 14f, 14f),
                NonsenseIcons.Get(icon), FatefulPalette.TextDim, Image.Type.Simple);
            RegisterChrome(button, click, on =>
            {
                if (bg != null) bg.color = on ? FatefulPalette.SurfaceHover : Color.clear;
                if (iconImg != null) iconImg.color = on ? FatefulPalette.Text : FatefulPalette.TextDim;
            });
        }

        private void BringHere()
        {
            if (_screen)
            {
                _screenPos = Vector2.zero;
                _panel.anchoredPosition = Vector2.zero;
            }
            else
            {
                Place();
            }
        }

        private void BuildTile()
        {
            _tile = Node("Tile", _panel, (W - 236f) * 0.5f, H + 318f - 26f, 236f, 52f);
            _tile.pivot = new Vector2(0.5f, 0.5f);
            _tile.anchoredPosition = new Vector2(W * 0.5f, -(H + 318f));
            _tileGroup = _tile.gameObject.AddComponent<CanvasGroup>();
            _tileBg = Box(_tile, FatefulPalette.Surface, 26);
            var tileEdge = Node("Edge", _tile, 0f, 0f, 236f, 52f);
            NonsenseUI.Outline(tileEdge, FatefulPalette.Border, 26, 1);

            var mark = Node("Mark", _tile, 18f, 16f, 20f, 20f);
            Box(mark, FatefulPalette.Accent, 6);
            Text(Node("MarkText", mark, 0f, 0f, 20f, 20f), "F", 11f, Color.white,
                TextAlignmentOptions.Center, true);

            Text(Node("Name", _tile, 48f, 8f, 110f, 19f), "Fateful", 13.5f, FatefulPalette.Text,
                TextAlignmentOptions.MidlineLeft, true);
            _tileSub = Text(Node("Page", _tile, 48f, 26f, 110f, 16f), string.Empty, 11f,
                FatefulPalette.TextMuted, TextAlignmentOptions.MidlineLeft);

            RegisterChrome(_tile, () => SetMinimized(false), on =>
            {
                if (_tileBg != null)
                    _tileBg.color = on
                        ? Color.Lerp(FatefulPalette.Surface, FatefulPalette.SurfaceHover, 0.7f)
                        : FatefulPalette.Surface;
            });

            AddTileButton("Restore", 161f, NonsenseIcon.Recenter, () => SetMinimized(false));
            AddTileButton("Close", 195f, NonsenseIcon.Close, () => SetOpen(false));

            _tile.gameObject.SetActive(false);
        }

        private void AddTileButton(string name, float x, NonsenseIcon icon, Action click)
        {
            var button = Node("Tile" + name, _tile, x, 11f, 30f, 30f);
            var bg = NonsenseUI.Image(button, NonsenseSprites.Circle(), Color.clear, Image.Type.Simple);
            var iconImg = NonsenseUI.Image(Node("Icon", button, 8f, 8f, 14f, 14f),
                NonsenseIcons.Get(icon), FatefulPalette.TextDim, Image.Type.Simple);
            RegisterChrome(button, click, on =>
            {
                if (bg != null) bg.color = on ? FatefulPalette.SurfaceHover : Color.clear;
                if (iconImg != null) iconImg.color = on ? FatefulPalette.Text : FatefulPalette.TextDim;
            });
        }

        // -----------------------------------------------------------------
        // Per-frame header / search / fold state
        // -----------------------------------------------------------------
        private void TickTabs(float dt)
        {
            if (_tabRows.Count == 0) return;

            int selected = Mathf.Clamp(_tab, 0, _tabRows.Count - 1);

            // Real Fateful tabs widen by 20 px when selected, so the label
            // slides across and the pill grows with it.
            float cursor = 0f;
            for (int i = 0; i < _tabRows.Count; i++)
            {
                TabRow row = _tabRows[i];
                if (row == null || row.Rect == null) continue;
                row.SelT = Mathf.Lerp(row.SelT, i == selected ? 1f : 0f, 1f - Mathf.Exp(-16f * dt));
                float width = 44f + row.TextW + 20f * row.SelT;
                row.X = cursor;
                row.W = width;
                row.Rect.anchoredPosition = new Vector2(cursor, 0f);
                row.Rect.sizeDelta = new Vector2(width, 30f);
                if (row.Label != null)
                {
                    row.Label.rectTransform.anchoredPosition = new Vector2(32f + 20f * row.SelT, 0f);
                    row.Label.rectTransform.sizeDelta =
                        new Vector2(row.TextW + 20f * row.SelT + 8f, 30f);
                }
                cursor += width + 2f;
            }
            _tabContentW = Mathf.Max(0f, cursor - 2f);
            if (_tabStrip != null) _tabStrip.sizeDelta = new Vector2(_tabContentW, 30f);

            float max = Mathf.Max(0f, _tabContentW - _tabViewW);
            TabRow sel = _tabRows[selected];
            if (_tabFollow)
            {
                if (sel.X - _tabTarget < 24f) _tabTarget = sel.X - 24f;
                else if (sel.X + sel.W - _tabTarget > _tabViewW - 24f)
                    _tabTarget = sel.X + sel.W - _tabViewW + 24f;
            }
            _tabTarget = Mathf.Clamp(_tabTarget, 0f, max);

            _tabOffset = Mathf.Lerp(_tabOffset, _tabTarget, 1f - Mathf.Exp(-14f * dt));
            if (_tabStrip != null) _tabStrip.anchoredPosition = new Vector2(-_tabOffset, 0f);

            if (!_tabPillPlaced)
            {
                _tabPillX = sel.X;
                _tabPillW = sel.W;
                _tabPillPlaced = true;
            }
            float wasTab = _tabPillX;
            _tabPillX = Mathf.Lerp(_tabPillX, sel.X, 1f - Mathf.Exp(-16f * dt));
            _tabPillW = Mathf.Lerp(_tabPillW, sel.W, 1f - Mathf.Exp(-16f * dt));
            float tabVx = dt > 0.0001f ? Mathf.Abs(_tabPillX - wasTab) / dt : 0f;
            float tabStretch = Mathf.Min(tabVx * 0.016f, 12f);
            if (_tabPill != null)
            {
                RectTransform pill = _tabPill.rectTransform;
                pill.anchoredPosition = new Vector2(_tabPillX - tabStretch * 0.5f, -(1f - tabStretch * 0.125f));
                pill.sizeDelta = new Vector2(Mathf.Max(1f, _tabPillW + tabStretch), 28f - tabStretch * 0.25f);
            }

            for (int i = 0; i < _tabRows.Count; i++)
            {
                TabRow row = _tabRows[i];
                if (row == null || row.Rect == null) continue;
                bool on = i == selected;
                Color bg = on ? Color.clear : FatefulPalette.Alpha(FatefulPalette.Text, row.Hover ? 0.035f : 0f);
                if (row.Bg != null) row.Bg.color = bg;
                if (row.Icon != null)
                    row.Icon.color = on
                        ? Color.Lerp(FatefulPalette.Text, FatefulPalette.Accent, 0.6f)
                        : (row.Hover ? FatefulPalette.Text : FatefulPalette.TextMuted);
                if (row.Label != null)
                    row.Label.color = on
                        ? FatefulPalette.Text
                        : (row.Hover ? FatefulPalette.Text : FatefulPalette.TextDim);
            }

            bool canScroll = max > 0.5f;
            if (_tabPrev != null)
            {
                bool show = canScroll && _tabTarget > 1f;
                if (_tabPrev.gameObject.activeSelf != show) _tabPrev.gameObject.SetActive(show);
                if (_tabPrevIcon != null)
                    _tabPrevIcon.color = _tabPrevHot ? FatefulPalette.Text : FatefulPalette.TextDim;
            }
            if (_tabNext != null)
            {
                bool show = canScroll && _tabTarget < max - 1f;
                if (_tabNext.gameObject.activeSelf != show) _tabNext.gameObject.SetActive(show);
                if (_tabNextIcon != null)
                    _tabNextIcon.color = _tabNextHot ? FatefulPalette.Text : FatefulPalette.TextDim;
            }
        }

        private void TickSearch(float dt)
        {
            bool active = _searchFocused || _query.Length > 0;
            _searchT = Mathf.Lerp(_searchT, active ? 1f : 0f, 1f - Mathf.Exp(-14f * dt));

            if (_searchField != null)
            {
                float width = Mathf.Lerp(32f, 180f, _searchT);
                _searchField.anchoredPosition = new Vector2(796f - width, -14f);
                _searchField.sizeDelta = new Vector2(width, 30f);
                bool show = _searchT > 0.02f;
                if (_searchField.gameObject.activeSelf != show) _searchField.gameObject.SetActive(show);
                if (_searchFieldGroup != null)
                    _searchFieldGroup.alpha = Mathf.Clamp01(_searchT * 1.6f - 0.2f);
                if (_searchText != null)
                    _searchText.rectTransform.sizeDelta = new Vector2(Mathf.Max(12f, width - 42f), 30f);
                if (_searchClear != null)
                {
                    _searchClear.anchoredPosition = new Vector2(width - 30f, -4f);
                    bool canClear = _query.Length > 0 && _searchT > 0.5f;
                    if (_searchClear.gameObject.activeSelf != canClear)
                        _searchClear.gameObject.SetActive(canClear);
                }
            }

            if (_searchText != null)
            {
                string shown = _query.Length > 0 ? _query : "Search modules";
                if (_searchText.text != shown) _searchText.text = shown;
                _searchText.color = _query.Length > 0 ? FatefulPalette.Text : FatefulPalette.TextMuted;
            }
            if (_searchFieldBg != null && _searchT > 0.02f)
                _searchFieldBg.color = active ? FatefulPalette.SurfaceHover : FatefulPalette.Surface;

            if (_searchButton != null)
            {
                bool show = _searchT < 0.5f;
                if (_searchButton.gameObject.activeSelf != show) _searchButton.gameObject.SetActive(show);
                _searchButton.localScale = Vector3.one * (1f - 0.3f * _searchT);
            }
        }

        private void TickFold(float dt)
        {
            _fold = Mathf.Lerp(_fold, _minimized ? 1f : 0f, 1f - Mathf.Exp(-18f * dt));
            if (_minimized && _fold > 0.995f) _fold = 1f;
            if (!_minimized && _fold < 0.005f) _fold = 0f;

            if (_body != null)
            {
                bool show = _fold < 0.999f;
                if (_body.gameObject.activeSelf != show) _body.gameObject.SetActive(show);
                if (show)
                {
                    _bodyGroup.alpha = 1f - _fold;
                    _body.localScale = Vector3.one * (0.93f + 0.07f * (1f - _fold));
                }
            }

            if (_barGroup != null)
            {
                float alpha = Mathf.Clamp01(1f - _fold * 2.2f);
                _barGroup.alpha = alpha;
                if (_bar.gameObject.activeSelf != (alpha > 0.01f))
                    _bar.gameObject.SetActive(alpha > 0.01f);
            }

            if (_tile != null)
            {
                bool show = _fold > 0.3f;
                if (_tile.gameObject.activeSelf != show) _tile.gameObject.SetActive(show);
                if (show)
                {
                _tileGroup.alpha = Mathf.Clamp01((_fold - 0.3f) / 0.7f);
                _tile.localScale = Vector3.one * (0.7f + 0.3f * _fold);
                _tile.anchoredPosition = new Vector2(W * 0.5f,
                    -(H + 318f - (1f - _fold) * 30f));
                }
            }
        }

        private void RefreshChrome()
        {
            if (_tileSub != null)
            {
                string name = _tab >= 0 && _tab < SimpleTabs.Tabs.Length
                    ? SimpleTabs.Tabs[_tab].Name
                    : string.Empty;
                if (_tileSub.text != name) _tileSub.text = name;
            }

            bool keys = !_screen && (_searchFocused || _edit != null) && !_minimized;
            if (_keyboard != null && _keyboard.gameObject.activeSelf != keys)
                _keyboard.gameObject.SetActive(keys);
            if (keys && _keyboardTitle != null)
            {
                string title = _edit != null ? (_editLabel ?? "TEXT").ToUpperInvariant() : "SEARCH";
                if (_keyboardTitle.text != title) _keyboardTitle.text = title;
                string typed = (_edit != null ? _editText : _query) + "|";
                if (_keyboardText != null && _keyboardText.text != typed) _keyboardText.text = typed;
            }
        }

        // -----------------------------------------------------------------
        // Dynamic rows
        // -----------------------------------------------------------------
        private void RebuildRows(List<string> groups)
        {
            ClearChildren(_subBar);
            ClearChildren(_contentRect);

            if (_hover != null && _rowHits.Contains(_hover))
            {
                if (_hover.Hover != null) _hover.Hover(false);
                _hover = null;
            }

            _switches.Clear();
            _rowHits.Clear();

            BuildSubTabs(groups);

            float y = 8f;
            for (int i = 0; i < _lines.Count; i++)
            {
                AddRow(_lines[i], ref y, ContentW - 16f);
            }
            if (_lines.Count == 0)
            {
                Text(Node("Empty", _contentRect, 28f, 16f, ContentW - 56f, 30f),
                    _query.Length > 0 ? "Nothing matches \"" + _query + "\"" : "This category is empty",
                    12f, FatefulPalette.TextMuted, TextAlignmentOptions.MidlineLeft);
                y = 54f;
            }

            _contentHeight = y + 8f;
            _contentRect.sizeDelta = new Vector2(ContentW, Mathf.Max(_contentHeight, ViewportH));
            _scrollMax = Mathf.Max(0f, _contentHeight - ViewportH);
            _scrollTarget = Mathf.Clamp(_scrollTarget, 0f, _scrollMax);
            _scroll = Mathf.Clamp(_scroll, 0f, _scrollMax);
        }

        private void BuildSubTabs(List<string> groups)
        {
            _subXs.Clear();
            _subWs.Clear();
            _subTexts.Clear();
            _subHover = -1;

            if (groups == null || groups.Count == 0)
            {
                _subContent = null;
                _subPill = null;
                _subTrack = null;
                _subView = null;
                _subLeft = null;
                _subRight = null;
                _subContentW = 0f;
                _subViewW = 0f;
                _subOffsetTarget = 0f;
                return;
            }

            _subContentW = 6f;
            for (int i = 0; i < groups.Count; i++)
            {
                _subContentW += PillWidth(groups[i]) + 2f;
            }
            _subContentW = Mathf.Max(0f, _subContentW - 2f);

            const float maxW = 724f;
            _subViewW = Mathf.Min(_subContentW, maxW);

            _subTrack = Node("SubTrack", _subBar, 0f, 0f, _subViewW, 30f);
            Box(_subTrack, FatefulPalette.SurfaceSunken, 10);

            _subView = Node("SubView", _subBar, 0f, 0f, _subViewW, 30f);
            NonsenseUI.Clip(_subView);
            _subContent = Node("SubContent", _subView, 0f, 0f, _subContentW, 30f);

            var pillRect = Node("SubPill", _subContent, 0f, 3f, 0f, 24f);
            _subPill = Box(pillRect, FatefulPalette.SurfaceHover, 8);

            float x = 3f;
            for (int i = 0; i < groups.Count; i++)
            {
                int index = i;
                string name = groups[i];
                float w = PillWidth(name);
                _subXs.Add(x);
                _subWs.Add(w);

                var pill = Node("Sub" + i, _subContent, x, 3f, w, 24f);
                var label = Text(Node("Label", pill, 0f, 0f, w, 24f), name, 11.5f,
                    FatefulPalette.TextDim, TextAlignmentOptions.Center);
                _subTexts.Add(label);

                RegisterRow(pill, () =>
                {
                    if (_sub == index) return;
                    _sub = index;
                    _scroll = 0f;
                    _scrollTarget = 0f;
                    _dirty = true;
                }, on =>
                {
                    if (on) _subHover = index;
                    else if (_subHover == index) _subHover = -1;
                }, false, false);

                x += w + 2f;
            }

            _subLeft = Node("SubPrev", _subBar, 0f, 3f, 26f, 24f);
            _subLeftBg = Box(_subLeft, FatefulPalette.SurfaceSunken, 8);
            _subLeftIcon = NonsenseUI.Image(Node("Icon", _subLeft, 8f, 7f, 10f, 10f),
                NonsenseIcons.Get(NonsenseIcon.ChevronLeft), FatefulPalette.TextDim, Image.Type.Simple);
            RegisterRow(_subLeft, () => SubScrollBy(-_subViewW * 0.6f), on => _subLeftHot = on, false, false);

            _subRight = Node("SubNext", _subBar, _subViewW - 26f, 3f, 26f, 24f);
            _subRightBg = Box(_subRight, FatefulPalette.SurfaceSunken, 8);
            _subRightIcon = NonsenseUI.Image(Node("Icon", _subRight, 8f, 7f, 10f, 10f),
                NonsenseIcons.Get(NonsenseIcon.ChevronRight), FatefulPalette.TextDim, Image.Type.Simple);
            RegisterRow(_subRight, () => SubScrollBy(_subViewW * 0.6f), on => _subRightHot = on, false, false);

            float max = Mathf.Max(0f, _subContentW - _subViewW);
            _subOffsetTarget = Mathf.Clamp(_subOffsetTarget, 0f, max);
            _subOffset = Mathf.Clamp(_subOffset, 0f, max);
        }

        private void SubScrollBy(float delta)
        {
            float max = Mathf.Max(0f, _subContentW - _subViewW);
            _subOffsetTarget = Mathf.Clamp(_subOffsetTarget + delta, 0f, max);
        }

        private void TickSubtabs(float dt)
        {
            if (_subContent == null || _subXs.Count == 0) return;

            float max = Mathf.Max(0f, _subContentW - _subViewW);
            if (_subSeen != _sub)
            {
                _subSeen = _sub;
                int s = Mathf.Clamp(_sub, 0, _subXs.Count - 1);
                float left = _subXs[s];
                float right = left + _subWs[s];
                const float pad = 34f;
                if (left - pad < _subOffsetTarget) _subOffsetTarget = left - pad;
                else if (right + pad > _subOffsetTarget + _subViewW)
                    _subOffsetTarget = right + pad - _subViewW;
            }

            _subOffsetTarget = Mathf.Clamp(_subOffsetTarget, 0f, max);
            _subOffset = Mathf.Lerp(_subOffset, _subOffsetTarget, 1f - Mathf.Exp(-14f * dt));
            _subContent.anchoredPosition = new Vector2(-_subOffset, 0f);

            int sel = Mathf.Clamp(_sub, 0, _subXs.Count - 1);
            if (!_subPlaced)
            {
                _subPillX = _subXs[sel];
                _subPillW = _subWs[sel];
                _subPlaced = true;
            }
            float was = _subPillX;
            _subPillX = Mathf.Lerp(_subPillX, _subXs[sel], 1f - Mathf.Exp(-16f * dt));
            _subPillW = Mathf.Lerp(_subPillW, _subWs[sel], 1f - Mathf.Exp(-16f * dt));
            // The real pill stretches a little while it travels.
            float vx = dt > 0.0001f ? Mathf.Abs(_subPillX - was) / dt : 0f;
            float stretch = Mathf.Min(vx * 0.016f, 12f);
            if (_subPill != null)
            {
                RectTransform rect = _subPill.rectTransform;
                rect.anchoredPosition = new Vector2(_subPillX - stretch * 0.5f, -(3f - stretch * 0.125f));
                rect.sizeDelta = new Vector2(Mathf.Max(1f, _subPillW + stretch), 24f - stretch * 0.25f);
            }

            for (int i = 0; i < _subTexts.Count; i++)
            {
                TMP_Text label = _subTexts[i];
                if (label == null) continue;
                bool on = i == sel;
                label.color = on
                    ? FatefulPalette.Text
                    : (i == _subHover ? FatefulPalette.Text : FatefulPalette.TextDim);
            }

            bool can = max > 0.5f;
            if (_subLeft != null)
            {
                bool show = can && _subOffsetTarget > 1f;
                if (_subLeft.gameObject.activeSelf != show) _subLeft.gameObject.SetActive(show);
                if (_subLeftIcon != null)
                    _subLeftIcon.color = _subLeftHot ? FatefulPalette.Text : FatefulPalette.TextDim;
                if (_subLeftBg != null)
                    _subLeftBg.color = _subLeftHot ? FatefulPalette.SurfaceHover : FatefulPalette.SurfaceSunken;
            }
            if (_subRight != null)
            {
                bool show = can && _subOffsetTarget < max - 1f;
                if (_subRight.gameObject.activeSelf != show) _subRight.gameObject.SetActive(show);
                if (_subRightIcon != null)
                    _subRightIcon.color = _subRightHot ? FatefulPalette.Text : FatefulPalette.TextDim;
                if (_subRightBg != null)
                    _subRightBg.color = _subRightHot ? FatefulPalette.SurfaceHover : FatefulPalette.SurfaceSunken;
            }
        }

        private static float PillWidth(string text)
        {
            return Mathf.Clamp((text != null ? text.Length : 0) * 6.6f + 20f, 44f, 200f);
        }

        private void AddRow(PageLine line, ref float y, float width)
        {
            if (line == null) return;

            if (line.Kind == LineKind.Image)
            {
                // Live picture (player preview): shown as a card at the top of
                // the list, exactly like the real menu's visual preview. Drag
                // sideways to turn the model.
                const float cardH = 220f;
                var card = Node("Preview", _contentRect, 8f, y, width, cardH);
                var cardBg = Box(card, FatefulPalette.Surface, 14);
                var cardEdge = Node("Edge", card, 0f, 0f, width, cardH);
                var cardEdgeImage = NonsenseUI.Outline(cardEdge, FatefulPalette.Border, 14, 1);

                Texture texture = null;
                try
                {
                    texture = line.Image != null ? line.Image() : null;
                }
                catch
                {
                    texture = null;
                }
                if (texture != null)
                {
                    var rawRect = Node("Texture", card, (width - 200f) * 0.5f, 10f, 200f, 200f);
                    var raw = rawRect.gameObject.AddComponent<RawImage>();
                    raw.texture = texture;
                    raw.raycastTarget = false;
                    raw.color = Color.white;
                    raw.uvRect = new Rect(0f, 0f, 1f, 1f);
                }

                RegisterRow(card, null, on =>
                {
                    if (cardBg != null)
                        cardBg.color = on
                            ? Color.Lerp(FatefulPalette.Surface, FatefulPalette.SurfaceHover, 0.85f)
                            : FatefulPalette.Surface;
                    if (cardEdgeImage != null)
                        cardEdgeImage.color = on ? FatefulPalette.BorderStrong : FatefulPalette.Border;
                }, false, true,
                    line.Drag != null ? (Action<float>)(dx => line.Drag(dx)) : (Action<float>)null);

                y += cardH + RowGap;
                return;
            }

            if (line.Kind == LineKind.Header)
            {
                var header = Node("Header", _contentRect, 8f, y, width, 30f);
                var bar = Node("Bar", header, 8f, 9f, 3f, 12f);
                NonsenseUI.Solid(bar, FatefulPalette.Accent);
                Text(Node("Label", header, 20f, 0f, width - 28f, 30f),
                    (line.Label ?? string.Empty).ToUpperInvariant(), 9.5f,
                    FatefulPalette.TextMuted, TextAlignmentOptions.MidlineLeft, true);
                y += 30f;
                return;
            }

            var row = Node("Row", _contentRect, 8f, y, width, RowH);
            var bg = Box(row, FatefulPalette.Surface, 14);
            var edge = Node("Edge", row, 0f, 0f, width, RowH);
            var edgeImage = NonsenseUI.Outline(edge, FatefulPalette.Border, 14, 1);

            bool interactive = line.Click != null || (line.Dec != null && line.Inc != null);
            float labelWidth = Mathf.Max(90f, width - 32f - 190f);
            var title = Text(Node("Label", row, 16f, 0f, labelWidth, RowH),
                line.Label ?? string.Empty, 13.5f,
                interactive ? FatefulPalette.Text : FatefulPalette.TextDim,
                TextAlignmentOptions.MidlineLeft);

            Action<bool> hover = on =>
            {
                if (bg != null)
                    bg.color = on
                        ? Color.Lerp(FatefulPalette.Surface, FatefulPalette.SurfaceHover, 0.85f)
                        : FatefulPalette.Surface;
                if (edgeImage != null)
                    edgeImage.color = on ? FatefulPalette.BorderStrong : FatefulPalette.Border;
                if (title != null && line.Kind != LineKind.Info)
                    title.color = on || line.On ? FatefulPalette.Text : FatefulPalette.TextDim;
            };

            switch (line.Kind)
            {
                case LineKind.On:
                case LineKind.Off:
                {
                    float sx = width - 16f - 34f;
                    var track = Node("Switch", row, sx, (RowH - 19f) * 0.5f, 34f, 19f);
                    var trackImage = NonsenseUI.Image(track, NonsenseSprites.Pill(),
                        FatefulPalette.Track, Image.Type.Simple);
                    var knob = NonsenseUI.Rect("Knob", track);
                    knob.anchorMin = knob.anchorMax = new Vector2(0f, 0.5f);
                    knob.pivot = new Vector2(0f, 0.5f);
                    knob.sizeDelta = new Vector2(15f, 15f);
                    knob.anchoredPosition = new Vector2(2f, 0f);
                    NonsenseUI.Image(knob, NonsenseSprites.Circle(), FatefulPalette.Knob, Image.Type.Simple);

                    var sw = row.gameObject.AddComponent<FatefulSwitch>();
                    sw.Bind(trackImage, knob, line.IsOn ?? (() => line.On));
                    _switches.Add(sw);

                    if (line.Click != null)
                        RegisterRow(row, line.Click, on =>
                        {
                            hover(on);
                            title.color = FatefulPalette.Text;
                        });
                    break;
                }
                case LineKind.Value:
                {
                    if (line.Dec != null && line.Inc != null)
                    {
                        const float cw = 158f;
                        float x = width - 16f - cw;
                        var pill = Node("Stepper", row, x, (RowH - 30f) * 0.5f, cw, 30f);
                        var pillBg = Box(pill, FatefulPalette.SurfaceSunken, 9);
                        var dec = Node("Dec", pill, 0f, 0f, 30f, 30f);
                        var decIcon = NonsenseUI.Image(Node("Icon", dec, 10f, 10f, 10f, 10f),
                            NonsenseIcons.Get(NonsenseIcon.ChevronLeft), FatefulPalette.TextDim, Image.Type.Simple);
                        var inc = Node("Inc", pill, cw - 30f, 0f, 30f, 30f);
                        var incIcon = NonsenseUI.Image(Node("Icon", inc, 10f, 10f, 10f, 10f),
                            NonsenseIcons.Get(NonsenseIcon.ChevronRight), FatefulPalette.TextDim, Image.Type.Simple);
                        var value = Node("Value", pill, 30f, 0f, cw - 60f, 30f);
                        Text(value, line.ValueText, 11.5f, FatefulPalette.Text,
                            TextAlignmentOptions.Center);

                        RegisterRow(row, line.Click ?? line.Inc, hover);
                        RegisterRow(dec, line.Dec, on =>
                        {
                            if (pillBg != null)
                                pillBg.color = on ? FatefulPalette.SurfaceHover : FatefulPalette.SurfaceSunken;
                            if (decIcon != null)
                                decIcon.color = on ? FatefulPalette.Accent : FatefulPalette.TextDim;
                        });
                        RegisterRow(inc, line.Inc, on =>
                        {
                            if (pillBg != null)
                                pillBg.color = on ? FatefulPalette.SurfaceHover : FatefulPalette.SurfaceSunken;
                            if (incIcon != null)
                                incIcon.color = on ? FatefulPalette.Accent : FatefulPalette.TextDim;
                        });
                    }
                    else
                    {
                        Text(Node("Value", row, width - 16f - 220f, 0f, 220f, RowH), line.ValueText,
                            11.5f, FatefulPalette.TextMuted, TextAlignmentOptions.MidlineRight);
                        if (line.Click != null) RegisterRow(row, line.Click, hover);
                    }
                    break;
                }
                case LineKind.Action when line.TextSet != null:
                {
                    // Text field: click to type here (PC keyboard or the
                    // on-screen keyboard in VR). Enter / DONE saves it.
                    bool editing = IsEditing(line);
                    string current = editing ? _editText : line.ValueText;
                    bool empty = string.IsNullOrEmpty(current);
                    const float fw = 240f;
                    var field = Node("Field", row, width - 16f - fw, (RowH - 30f) * 0.5f, fw, 30f);
                    var fieldBg = Box(field, FatefulPalette.SurfaceSunken, 9);
                    var fieldEdge = Node("Edge", field, 0f, 0f, fw, 30f);
                    var fieldEdgeImage = NonsenseUI.Outline(fieldEdge,
                        editing ? FatefulPalette.Accent : FatefulPalette.Border, 9, 1);
                    string shown = empty && !editing ? (line.Placeholder ?? string.Empty) : current;
                    if (editing) shown += "|";
                    var fieldText = Text(Node("Text", field, 10f, 0f, fw - 20f, 30f), shown, 11.5f,
                        empty && !editing ? FatefulPalette.TextMuted : FatefulPalette.Text,
                        TextAlignmentOptions.MidlineLeft);
                    fieldText.overflowMode = TextOverflowModes.Ellipsis;
                    fieldText.textWrappingMode = TextWrappingModes.NoWrap;

                    if (editing)
                    {
                        title.color = FatefulPalette.Text;
                        if (_revealEdit)
                        {
                            // Keep the field above the VR keyboard.
                            _revealEdit = false;
                            float visible = _screen ? ViewportH - RowH : ViewportH - KbH - RowH;
                            if (y < _scrollTarget || y > _scrollTarget + visible)
                                _scrollTarget = Mathf.Max(0f, y - 12f);
                        }
                    }

                    PageLine target = line;
                    RegisterRow(row, () => BeginEdit(target), on =>
                    {
                        hover(on);
                        if (fieldBg != null)
                            fieldBg.color = on ? FatefulPalette.SurfaceHover : FatefulPalette.SurfaceSunken;
                        if (fieldEdgeImage != null && !IsEditing(target))
                            fieldEdgeImage.color = on ? FatefulPalette.BorderStrong : FatefulPalette.Border;
                    });
                    break;
                }
                case LineKind.Action:
                {
                    string text = line.ValueText;
                    float cw = Mathf.Clamp(text.Length * 7.5f + 28f, 64f, 180f);
                    var chip = Node("Chip", row, width - 16f - cw, (RowH - 28f) * 0.5f, cw, 28f);
                    var chipBg = Box(chip, FatefulPalette.SurfaceSunken, 8);
                    Text(Node("Label", chip, 0f, 0f, cw, 28f), text, 10.5f,
                        FatefulPalette.Accent, TextAlignmentOptions.Center, true);
                    if (line.Click != null)
                        RegisterRow(row, line.Click, on =>
                        {
                            hover(on);
                            if (chipBg != null)
                                chipBg.color = on ? FatefulPalette.SurfaceHover : FatefulPalette.SurfaceSunken;
                        });
                    break;
                }
                default:
                {
                    Text(Node("Value", row, width - 16f - 220f, 0f, 220f, RowH), line.ValueText,
                        11.5f, FatefulPalette.TextMuted, TextAlignmentOptions.MidlineRight);
                    break;
                }
            }

            y += RowH + RowGap;
        }

        // -----------------------------------------------------------------
        // Hit testing
        // -----------------------------------------------------------------
        private FatefulHit HitAt(Vector2 local)
        {
            if (_panel == null) return null;
            Vector3 world = _panel.TransformPoint(new Vector3(local.x, local.y, 0f));

            for (int i = _chromeHits.Count - 1; i >= 0; i--)
            {
                FatefulHit hit = _chromeHits[i];
                if (hit.Rect == null || !hit.Rect.gameObject.activeInHierarchy) continue;
                if (_minimized && _body != null && hit.Rect.IsChildOf(_body)) continue;
                if (_tabStrip != null && _tabView != null && hit.Rect.IsChildOf(_tabStrip) &&
                    !Contains(_tabView, world)) continue;
                if (Contains(hit.Rect, world)) return hit;
            }
            if (!_minimized)
            {
                for (int i = _rowHits.Count - 1; i >= 0; i--)
                {
                    FatefulHit hit = _rowHits[i];
                    if (hit.Rect == null || !hit.Rect.gameObject.activeInHierarchy) continue;
                    if (hit.Row && _viewport != null && !Contains(_viewport, world)) continue;
                    // Category pills are clipped by the bar's own view rect.
                    if (_subView != null && _subContent != null &&
                        hit.Rect.IsChildOf(_subContent) && !Contains(_subView, world)) continue;
                    if (Contains(hit.Rect, world)) return hit;
                }
            }
            return null;
        }

        private static bool Contains(RectTransform rect, Vector3 world)
        {
            Vector3 local = rect.InverseTransformPoint(world);
            return rect.rect.Contains(new Vector2(local.x, local.y));
        }

        private Vector2 ToLocal(RectTransform rect, Vector2 panelLocal)
        {
            Vector3 world = _panel.TransformPoint(new Vector3(panelLocal.x, panelLocal.y, 0f));
            Vector3 local = rect.InverseTransformPoint(world);
            return new Vector2(local.x, local.y);
        }

        private bool ContainsLocal(RectTransform rect, Vector2 panelLocal)
        {
            if (rect == null) return false;
            return rect.rect.Contains(ToLocal(rect, panelLocal));
        }

        private bool ViewportContains(Vector2 panelLocal)
        {
            return ContainsLocal(_viewport, panelLocal);
        }

        /// <summary>
        /// The clickable frame: the 920x580 panel plus the minimised tile
        /// hanging below it (the floating bar is already inside the frame).
        /// </summary>
        private bool InsideFrame(Vector2 panelLocal)
        {
            if (_panel == null) return false;
            if (_panel.rect.Contains(panelLocal)) return true;
            if (!_minimized || _tile == null) return false;
            Vector3 world = _panel.TransformPoint(new Vector3(panelLocal.x, panelLocal.y, 0f));
            return Contains(_tile, world);
        }

        private FatefulHit RegisterChrome(RectTransform rect, Action click, Action<bool> hover = null,
            bool keepsFocus = false)
        {
            var hit = new FatefulHit
            {
                Rect = rect, Click = click, Hover = hover, KeepsFocus = keepsFocus
            };
            _chromeHits.Add(hit);
            return hit;
        }

        private void RegisterRow(RectTransform rect, Action click, Action<bool> hover = null,
            bool keepsFocus = false, bool clipped = true, Action<float> drag = null)
        {
            _rowHits.Add(new FatefulHit
            {
                Rect = rect, Click = click, Hover = hover, Drag = drag,
                Row = clipped, KeepsFocus = keepsFocus
            });
        }

        private static void ClearChildren(RectTransform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                GameObject child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }

        // -----------------------------------------------------------------
        // Small factory helpers
        // -----------------------------------------------------------------
        private static RectTransform Node(string name, Transform parent, float x, float y, float width, float height)
        {
            return NonsenseUI.TopLeft(name, parent, x, y, width, height);
        }

        private static Image Box(RectTransform rect, Color color, int radius)
        {
            return NonsenseUI.Panel(rect, color, radius);
        }

        private static TextMeshProUGUI Text(RectTransform rect, string text, float size, Color color,
            TextAlignmentOptions alignment, bool bold = false)
        {
            return NonsenseUI.Text(rect, text, size, color, alignment, bold);
        }
    }
}
