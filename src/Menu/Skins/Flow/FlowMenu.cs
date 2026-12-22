using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Configuration;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Fun;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Flow (Menu style 5): a dark, feature-rich panel in the style of modern
    /// VR mod menus. The header carries the wordmark, a breadcrumb, status pills
    /// and square icon buttons. The sidebar is split into NOW and FEATURES, with
    /// icons, live "on" counts, and the open tab's sub-tabs listed under it.
    /// Content is grouped into cards of rows: switches, sliders, segmented
    /// controls and chips. The sidebar and content scroll.
    ///
    /// VR: point with the hand laser and pull the trigger; grip to grab and move
    /// it; grip with BOTH hands to resize; thumbstick up/down scrolls.
    /// PC: mouse; drag the header to move; wheel scrolls; Escape closes.
    /// Opening fades and scales it in so it "gets clearer"; closing reverses it.
    ///
    /// The design language is inspired by menus of this kind; the branding is
    /// Nonsense's own, not a copy of any product's name or logo.
    /// </summary>
    internal sealed class FlowMenu : MonoBehaviour, IPadNavSource
    {
        /// <summary>This skin's MenuConfig.MenuStyle value.</summary>
        internal const int Style = 5;

        // Default window size; the window itself can be resized (edges / corner grip).
        private const float RefW = 1060f;
        private const float RefH = 780f;
        private const float MinW = 860f, MaxW = 1700f, MinH = 600f, MaxH = 1150f;
        private const float HeaderH = 88f;
        private const float Pad = 26f;
        /// <summary>Text runs a little larger than the base sizes, like the reference.</summary>
        private const float TextBase = 1.1f;
        private float _w = RefW, _h = RefH;
        private float W { get { return _w; } }
        private float H { get { return _h; } }
        private float ViewH { get { return _h - HeaderH; } }

        // Palette: surface colours are recomputed from the Flow settings in ReadStyle.
        private Color Bg = new Color(0.051f, 0.051f, 0.058f, 1f);
        private Color SideBg = new Color(0.039f, 0.039f, 0.045f, 1f);
        private Color Card = new Color(0.078f, 0.078f, 0.088f, 1f);
        private Color CardLine = new Color(1f, 1f, 1f, 0.065f);
        private Color Well = new Color(0.058f, 0.058f, 0.066f, 1f);
        private Color Raised = new Color(0.125f, 0.125f, 0.138f, 1f);
        private Color RaisedHi = new Color(0.19f, 0.19f, 0.21f, 1f);
        private Color SelFill = new Color(0.125f, 0.125f, 0.14f, 1f);
        private Color SubSel = new Color(0.098f, 0.098f, 0.11f, 1f);
        private static readonly Color Hover = new Color(1f, 1f, 1f, 0.045f);
        private static readonly Color Clear = new Color(0f, 0f, 0f, 0f);
        private static readonly Color Divider = new Color(1f, 1f, 1f, 0.07f);
        private static readonly Color TextCol = new Color(0.94f, 0.94f, 0.96f, 1f);
        private static readonly Color SoftText = new Color(0.80f, 0.80f, 0.84f, 1f);
        private static readonly Color DimCol = new Color(0.58f, 0.59f, 0.64f, 1f);
        private static readonly Color FaintCol = new Color(0.42f, 0.43f, 0.48f, 1f);
        private static readonly Color OffTrack = new Color(0.20f, 0.20f, 0.23f, 1f);
        private static readonly Color Knob = new Color(0.60f, 0.61f, 0.66f, 1f);

        private static readonly Color[] Accents =
        {
            new Color(0.898f, 0.282f, 0.302f, 1f), // red
            new Color(0.231f, 0.510f, 0.965f, 1f), // blue
            new Color(0.612f, 0.345f, 0.957f, 1f), // purple
            new Color(0.259f, 0.745f, 0.408f, 1f), // green
            new Color(0.961f, 0.569f, 0.180f, 1f), // orange
        };
        private static readonly string[] AccentNames = { "Red", "Blue", "Purple", "Green", "Orange", "Custom" };

        private static readonly string[] SurfaceNames = { "Charcoal", "Navy", "Plum", "Pine", "Black" };
        private static readonly Color[] Surfaces =
        {
            new Color(0.051f, 0.051f, 0.058f, 1f),
            new Color(0.039f, 0.050f, 0.088f, 1f),
            new Color(0.066f, 0.045f, 0.072f, 1f),
            new Color(0.038f, 0.063f, 0.055f, 1f),
            new Color(0.018f, 0.018f, 0.020f, 1f),
        };

        /// <summary>A theme preset ("class" of look): applied by writing the individual settings.</summary>
        private struct Theme
        {
            public string Name;
            public int Accent;
            public string Custom;
            public int Surface;
            public float Bright, Opacity, Round;
        }
        private static readonly Theme[] Themes =
        {
            new Theme { Name = "Crimson",  Accent = 0, Surface = 0, Bright = 1.00f, Opacity = 1.00f, Round = 1.0f },
            new Theme { Name = "Midnight", Accent = 1, Surface = 1, Bright = 1.00f, Opacity = 1.00f, Round = 1.0f },
            new Theme { Name = "Glass",    Accent = 2, Surface = 0, Bright = 1.25f, Opacity = 0.72f, Round = 1.4f },
            new Theme { Name = "Mono",     Accent = 5, Custom = "#E8E8EC", Surface = 4, Bright = 1.00f, Opacity = 1.00f, Round = 0.5f },
            new Theme { Name = "Forest",   Accent = 3, Surface = 3, Bright = 1.00f, Opacity = 1.00f, Round = 1.0f },
            new Theme { Name = "Sunset",   Accent = 4, Surface = 2, Bright = 1.10f, Opacity = 0.92f, Round = 1.2f },
        };

        // ---- live style (read from the config by ReadStyle) ----
        private Color _accent = new Color(0.898f, 0.282f, 0.302f, 1f);
        private float _sideW = 280f;
        private bool _sideRight;
        private float _round = 1f, _textScale = 1f, _density = 1f, _opacity = 1f;
        private bool _showPills = true, _showIcons = true, _showCounts = true, _showShortcuts = true, _catColors;
        private string _styleKey = string.Empty;

        private Color Accent { get { return _accent; } }
        private Color AccentSoft { get { return Soft(_accent); } }
        private Color AccentHi { get { return Hi(_accent); } }
        /// <summary>Opaque dark tint of a colour (chip and pill fills).</summary>
        private static Color Soft(Color c) { return new Color(0.045f + c.r * 0.24f, 0.045f + c.g * 0.24f, 0.05f + c.b * 0.24f, 1f); }
        private static Color Hi(Color c) { return new Color(0.05f + c.r * 0.34f, 0.05f + c.g * 0.34f, 0.055f + c.b * 0.34f, 1f); }
        private static Color LineOf(Color c) { c.a = 0.5f; return c; }
        private static Color ChipText(Color c) { return Color.Lerp(c, Color.white, 0.62f); }

        private float SideW { get { return _sideW; } }
        private float SideX { get { return _sideRight ? W - _sideW : 0f; } }
        private float ContentX { get { return _sideRight ? 0f : _sideW; } }
        private float ContentW { get { return W - _sideW; } }
        private bool InSide(float x) { return x >= SideX && x < SideX + _sideW; }

        /// <summary>Rounded-corner sprite, scaled by the Roundness setting.</summary>
        private Sprite Rnd(int radius) { return NonsenseSprites.Rounded(Mathf.Max(1, Mathf.RoundToInt(radius * _round))); }

        /// <summary>
        /// Fully rounded ends for a shape of height h. (NonsenseSprites.Pill is a
        /// fixed 64x32 image that is stretched, which makes long chips oval.)
        /// </summary>
        private static Sprite Cap(float h) { return NonsenseSprites.Rounded(Mathf.Max(1, Mathf.FloorToInt(h * 0.5f))); }

        private TextMeshProUGUI Lbl(Transform root, string name, string text, float size, Color color, float x, float y, float w, float h,
            TextAlignmentOptions align = TextAlignmentOptions.Left, bool bold = false)
        {
            return NonsenseUI.Label(root, name, text, size * _textScale * TextBase, color, x, y, w, h, align, bold);
        }

        /// <summary>Per-category colour, for "Category Colours".</summary>
        private static Color CategoryColor(string tab)
        {
            switch ((tab ?? string.Empty).ToLowerInvariant())
            {
                case "movement": return new Color(0.29f, 0.56f, 0.98f, 1f);
                case "visual": return new Color(0.66f, 0.42f, 0.98f, 1f);
                case "world": return new Color(0.27f, 0.78f, 0.47f, 1f);
                case "fun": return new Color(0.98f, 0.60f, 0.20f, 1f);
                case "client": return new Color(0.20f, 0.80f, 0.86f, 1f);
                case "player": return new Color(0.96f, 0.40f, 0.66f, 1f);
                case "settings": return new Color(0.62f, 0.64f, 0.70f, 1f);
                case "mothership": return new Color(0.30f, 0.85f, 0.75f, 1f);
                case "experimental": return new Color(0.95f, 0.82f, 0.25f, 1f);
                default: return new Color(0.898f, 0.282f, 0.302f, 1f);
            }
        }

        private Color TintFor(string tab) { return _catColors && !string.IsNullOrEmpty(tab) ? CategoryColor(tab) : _accent; }

        // Navigation: NOW items, then the real feature tabs, then Profile.
        private static readonly string[] NowItems = { "Quick", "Search", "Instance" };

        private sealed class SliderInfo
        {
            public Func<float> Get;
            public float Min, Max;
            public Action<float> Set;
            public Func<float, string> Fmt;
            public float Frac()
            {
                float v = Get != null ? Get() : Min;
                return Mathf.Clamp01((v - Min) / Mathf.Max(0.0001f, Max - Min));
            }
            public void SetFrac(float f) { Set?.Invoke(Mathf.Lerp(Min, Max, Mathf.Clamp01(f))); }
        }

        private sealed class ChoiceInfo
        {
            public string[] Options;
            public Func<int> Get;
            public Action<int> Set;
            public Color[] Colors;   // optional swatch dot per option
            public int Current { get { int n = Options != null ? Options.Length : 0; return n == 0 ? 0 : Mathf.Clamp(Get != null ? Get() : 0, 0, n - 1); } }
            public void Pick(int i) { int n = Options != null ? Options.Length : 0; if (n > 0) Set?.Invoke(((i % n) + n) % n); }
        }

        private sealed class Entry
        {
            public string Label;
            public string Tag;
            public int TagKind;   // 0 none, 1 on, 2 off, 3 value, 4 action
            public Action Click;
            public Action Dec;
            public Action Inc;
            public bool Header;
            public SliderInfo Slider;
            public ChoiceInfo Choice;
            public string Tab;       // feature tab the row belongs to (category colours)
        }

        private sealed class Hit
        {
            public float X, Y, Bw, Bh;   // panel top-left coords, before scrolling
            public int Layer;            // 0 fixed, 1 scrolls with content, 2 scrolls with sidebar
            public Action Click;
            public Action<float> Scrub;   // continuous while pressed; arg is 0..1 across the hit
            public Image Highlight;
            public Color Base, Over;
            public Entry Entry;          // the row it belongs to (right-click menu)
        }

        private Entry _curEntry;         // set while a row's hits are being added

        private NonsenseMenuBehaviour _menu;
        private MenuConfig _config;
        private bool _open;

        // canvas
        private Canvas _canvas;
        private CanvasScaler _scaler;
        private CanvasGroup _group;
        private RectTransform _canvasRect;
        private RectTransform _panel;
        private RectTransform _sideRoot;     // scrolled, rebuilt
        private RectTransform _scrollRoot;   // scrolled, persistent (holds the rig preview)
        private RectTransform _contentRoot;  // inside _scrollRoot, rebuilt
        private RectTransform _headerRoot;
        // frame pieces that move or recolour with the style settings
        private Image _bgImg, _sideImg, _edgeImg;
        private RectTransform _sideRect, _sideDivRect, _sideViewRect, _contentViewRect;
        private bool _built;
        private bool _active;

        // open / close animation
        private float _vis;       // 0 hidden .. 1 shown
        private float _target;

        // scrolling (canvas units)
        private float _scroll, _scrollTarget, _contentH;
        private float _sideScroll, _sideScrollTarget, _sideH;

        // nav / content
        private int _nav;
        private int _tab;
        private int _sub;
        private string _query = string.Empty;
        private Mod _settingsMod;   // a mod whose settings fill the content (from its gear button)
        private TextEdit _edit;     // a text box being typed into (fills the content with the keyboard)
        private Func<Texture> _image;
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Hit> _hits = new List<Hit>();          // content + header
        private readonly List<Hit> _sideHits = new List<Hit>();      // sidebar (rebuilt with content)
        private List<NonsensePage> _pages;
        private float _pagesAt = -100f;
        private readonly List<PageLine> _lines = new List<PageLine>();         // the open tab
        private readonly List<PageLine> _shownLines = new List<PageLine>();    // _lines with the open dropdown's options
        private readonly PageLines.OpenChoice _openChoice = new PageLines.OpenChoice();
        private readonly List<PageLine> _searchLines = new List<PageLine>();   // search results (kept apart)
        private readonly Dictionary<string, Queue<SliderInfo>> _richSlider = new Dictionary<string, Queue<SliderInfo>>();
        private readonly Dictionary<string, Queue<ChoiceInfo>> _richChoice = new Dictionary<string, Queue<ChoiceInfo>>();
        private string _linesKey;
        private string _searchKey;
        private string _signature = string.Empty;
        private bool _dirty = true;
        private float _nextCheck;
        private Hit _hover;
        private readonly SteadyAim.Aim _aim = new SteadyAim.Aim();
        private SteadyAim.Sticky _sticky, _sideSticky;
        private float _lastPress = -10f;
        private RawImage _rigImage;
        private Image _rigBg, _rigEdge;
        private RectTransform _rigRect;

        // pointer: a beam (LineRenderer) and a dot drawn ON the panel (UI), like the reference
        private LineRenderer _laser;
        private RectTransform _cursorRect;
        private Image _cursorFill, _cursorRing;
        private int _beamStyle;
        private float _beamWidth = 1f, _dotSize = 1f;
        private bool _pcDot;

        // resizing by dragging an edge / the corner grip (pointer or mouse)
        private int _sizeMode;                 // 0 none, 1 width (right edge), 2 height (bottom edge), 3 both (corner)
        private float _sizeStartW, _sizeStartH;
        private Vector2 _sizeStartPointer;     // PC: screen px; VR: canvas units on the start plane
        private Vector2 _sizeStartPos;         // PC: panel offset at start
        private Vector3 _sizeStartWorld;       // VR: canvas pose at start
        private Quaternion _sizeStartRot;
        private float _sizeScale;
        private Image _gripImg;
        private bool _gripHot;

        // VR grab: gripping snaps the window into that hand; it follows the hand
        // only while held, then stays where you let go (saved in the config).
        private bool _grabLeft;

        // VR: carrying the window by its header with the laser
        private bool _laserMoving;
        private float _moveDist;
        private Vector3 _moveLocalOffset;

        // collapsed cards (this session)
        private readonly HashSet<string> _collapsed = new HashSet<string>();
        private bool _hasSmooth;
        private Vector3 _origin, _direction;
        private bool _down;
        private Hit _scrubHit;          // slider grabbed on press; only it scrubs until release
        private float _lastBuild = -100f;

        // PC window
        private Vector2 _screenPos;     // panel offset from screen centre (canvas units)
        private bool _dragging;
        private Vector2 _dragScreen, _dragStartPos;

        // live header readouts (updated without a rebuild)
        private TextMeshProUGUI _fpsLabel;
        private TextMeshProUGUI _roomLabel;
        private float _nextStats;
        private float _fpsSmooth = 60f;

        // profile colour: shown at once, sent to the game at most 5x a second
        private Color _pendingColor;
        private bool _colorDirty;
        private float _colorHoldUntil;
        private float _nextColorSend;

        // placement
        private bool _placed, _screen;
        private Vector3 _localPosition;
        private Quaternion _localRotation = Quaternion.identity;
        private bool _grabbing;
        private Transform _grabHand;
        // two-hand resize
        private bool _resizing;
        private float _resizeStartDist;
        private float _resizeStartSize;
        private bool _cursorSaved;
        private CursorLockMode _savedLock;
        private bool _savedVisible;

        private static float PlayerScale { get { return MenuAnchor.PlayerScale; } }
        private static Transform Anchor
        {
            get { return GorillaLocomotion.GTPlayer.Instance != null ? GorillaLocomotion.GTPlayer.Instance.transform : null; }
        }

        internal bool IsOpen { get { return _open; } }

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
                _laserMoving = false;
                if (_sizeMode != 0) EndSize();
                HideLaser();
                RestoreCursor();
            }
        }

        private void HideLaser()
        {
            if (_laser != null) _laser.enabled = false;
            UpdateCursor(false, Vector2.zero, false, false);
        }

        // -----------------------------------------------------------------
        private void LateUpdate()
        {
            if (!_active) return;
            // Flow is menu style 5. Any other style closes it (with the fade-out).
            if (_open && (_config == null || _config.MenuStyle.Value != Style)) SetOpen(false);
            try
            {
                // PC: Escape clears the search box first, then closes.
                Keyboard keyboard = Keyboard.current;
                if (_open && keyboard != null && keyboard.escapeKey.wasPressedThisFrame && !RightClickMenu.Busy)
                {
                    if (_edit != null) CloseText(false);
                    else if (NavKind(_nav) == 1 && !string.IsNullOrEmpty(_query)) { _query = string.Empty; ResetScroll(); _dirty = true; }
                    else SetOpen(false);
                }

                // Animate visibility (fade + scale), unscaled so it plays while paused.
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

                    if (_edit != null)
                    {
                        if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)) CloseText(true);
                        else if (_edit.ReadPc()) _dirty = true;
                    }
                    else if (NavKind(_nav) == 1) { if (MenuSearch.ReadKeyboard(ref _query)) { ResetScroll(); _dirty = true; } }
                    else MenuSearch.Discard();
                }
                else if (!screen)
                {
                    Follow();
                    HideLaser();
                }

                Refresh();
                ApplyScroll();
                UpdateStats();
                UpdateRig();
            }
            catch (Exception e) { Plugin.Log?.LogError("Flow menu: " + e); }
        }

        /// <summary>True while the search box takes keys, so mod keybinds stay quiet.</summary>
        internal bool IsTyping => _open && (NavKind(_nav) == 1 || _edit != null);

        private void ApplyVisual()
        {
            float e = _vis * _vis * (3f - 2f * _vis);   // smoothstep
            if (_group != null) _group.alpha = e;
            float s = Mathf.Lerp(0.92f, 1f, e);
            if (_panel != null) _panel.localScale = new Vector3(s, s, 1f);
        }

        // -----------------------------------------------------------------
        // Scrolling
        // -----------------------------------------------------------------
        private void ResetScroll() { _scroll = _scrollTarget = 0f; }

        private void ScrollBy(bool sidebar, float amount)
        {
            if (sidebar) _sideScrollTarget += amount;
            else _scrollTarget += amount;
        }

        private void ApplyScroll()
        {
            _scrollTarget = Mathf.Clamp(_scrollTarget, 0f, Mathf.Max(0f, _contentH - ViewH));
            _sideScrollTarget = Mathf.Clamp(_sideScrollTarget, 0f, Mathf.Max(0f, _sideH - ViewH));
            float k = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
            _scroll = Mathf.Abs(_scroll - _scrollTarget) < 0.5f ? _scrollTarget : Mathf.Lerp(_scroll, _scrollTarget, k);
            _sideScroll = Mathf.Abs(_sideScroll - _sideScrollTarget) < 0.5f ? _sideScrollTarget : Mathf.Lerp(_sideScroll, _sideScrollTarget, k);
            if (_scrollRoot != null) _scrollRoot.anchoredPosition = new Vector2(0f, _scroll);
            if (_sideRoot != null) _sideRoot.anchoredPosition = new Vector2(0f, _sideScroll);
        }

        // -----------------------------------------------------------------
        // Placement (shared pattern with the other world skins)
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
                Place();
            }
        }

        /// <summary>PC: fit the whole panel inside the game window (width AND height).</summary>
        private static float ScreenScale
        {
            get
            {
                // Based on the DEFAULT size: resizing the window then makes it
                // bigger on screen instead of shrinking everything inside it.
                float fit = Mathf.Min(Screen.width * 0.94f / RefW, Screen.height * 0.92f / RefH);
                return Mathf.Clamp(fit, 0.4f, 1.6f);
            }
        }

        private float MaxWidthNow { get { return _screen && _canvas != null ? Mathf.Min(MaxW, Screen.width * 0.98f / Mathf.Max(0.0001f, _canvas.scaleFactor)) : MaxW; } }
        private float MaxHeightNow { get { return _screen && _canvas != null ? Mathf.Min(MaxH, Screen.height * 0.98f / Mathf.Max(0.0001f, _canvas.scaleFactor)) : MaxH; } }

        /// <summary>PC: keep at least a strip of the window on screen when dragged.</summary>
        private Vector2 ClampScreen(Vector2 position)
        {
            if (_canvas == null) return position;
            float scale = Mathf.Max(0.0001f, _canvas.scaleFactor);
            float halfW = Screen.width * 0.5f / scale;
            float halfH = Screen.height * 0.5f / scale;
            float spanX = Mathf.Max(0f, halfW + W * 0.5f - 120f);
            float spanY = Mathf.Max(0f, halfH + H * 0.5f - HeaderH);
            position.x = Mathf.Clamp(position.x, -spanX, spanX);
            position.y = Mathf.Clamp(position.y, -spanY, spanY);
            return position;
        }

        private void Resize()
        {
            if (_config == null || _canvasRect == null) return;
            // VR size is the width of a DEFAULT-size window, so resizing adds room
            // instead of shrinking the contents.
            float meters = (Handheld ? Mathf.Clamp(_config.FlowHandSize.Value, 0.2f, 0.7f) : Mathf.Clamp(_config.FlowSize.Value, 0.4f, 2.0f)) * PlayerScale;
            float s = meters / RefW;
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

        /// <summary>Remembers the window's pose relative to your body (to stay put while open);
        /// <paramref name="save"/> also writes the spot, relative to your head, to the config.</summary>
        private void StorePose(bool save = false)
        {
            Transform a = Anchor;
            if (a == null || _canvasRect == null) return;
            _localPosition = a.InverseTransformPoint(_canvasRect.position);
            _localRotation = Quaternion.Inverse(a.rotation) * _canvasRect.rotation;
            _placed = true;
            if (save) SaveSpot();
        }

        /// <summary>Your head position and the way you face (level, no pitch or roll).</summary>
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

        /// <summary>Saves where the window is relative to your head, so it reopens in the
        /// same spot in front of you wherever you are and whichever way you face.</summary>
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
            _config.FlowSavedPose.Value = string.Join(",", parts);
        }

        /// <summary>The saved spot from the config (head-relative), when there is a sane one.</summary>
        private bool TryLoadPose(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero; rotation = Quaternion.identity;
            string raw = _config != null ? _config.FlowSavedPose.Value : null;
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
            // Never reopen out of reach: farther than 2 m from your head means start fresh.
            if (len < 0.5f || position.magnitude > 2f || position.magnitude < 0.1f) return false;
            rotation = new Quaternion(rotation.x / len, rotation.y / len, rotation.z / len, rotation.w / len);
            return true;
        }

        /// <summary>Opens where you last left it (relative to your head), or in front of you the first time.</summary>
        private void PlaceOrRestore()
        {
            if (_canvasRect == null) return;
            if (!TryLoadPose(out Vector3 pos, out Quaternion rot) || !HeadFrame(out Vector3 origin, out Quaternion yaw)) { Place(); return; }
            Resize();
            _canvasRect.SetPositionAndRotation(origin + yaw * (pos * PlayerScale), yaw * rot);
            StorePose();
        }

        /// <summary>Compact VR size (the "Hand" button): a small window that's easy to carry.</summary>
        private bool Handheld { get { return !_screen && _config != null && (_config.FlowHandheld.Value || _config.HoldMenu.Value); } }

        /// <summary>A level frame at the hand that faces away from your head.</summary>
        private static Quaternion HoldYaw(Transform hold, Camera cam)
        {
            Vector3 flat = Vector3.ProjectOnPlane(hold.position - cam.transform.position, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-6f) flat = Vector3.forward;
            return Quaternion.LookRotation(flat.normalized, Vector3.up);
        }

        /// <summary>While gripped: the window sits just above the holding hand, facing you.
        /// It glides in over a few frames when first grabbed (the snap).</summary>
        private void HoldInHand(Transform hold)
        {
            Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();
            if (hold == null || cam == null || _canvasRect == null) return;
            float s = Mathf.Abs(_canvasRect.lossyScale.x);
            Vector3 offset = new Vector3(0f, H * s * 0.5f + 0.06f * PlayerScale, 0.03f * PlayerScale);
            Vector3 target = hold.position + HoldYaw(hold, cam) * offset;
            Vector3 look = target - cam.transform.position;
            Quaternion rot = look.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(look.normalized, Vector3.up) : _canvasRect.rotation;
            Transform t = _canvasRect;
            float k = 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime);
            t.SetPositionAndRotation(Vector3.Lerp(t.position, target, k), Quaternion.Slerp(t.rotation, rot, k));
        }

        private void ToggleHandheld()
        {
            if (_config == null) return;
            _config.FlowHandheld.Value = !_config.FlowHandheld.Value;
            _dirty = true;
        }

        /// <summary>A hand reaching into the window (near its surface, within its bounds).</summary>
        private bool HandTouching(Transform hand)
        {
            if (hand == null || _panel == null) return false;
            Vector3 l = _panel.InverseTransformPoint(hand.position);
            float depth = Mathf.Abs(l.z) * Mathf.Abs(_panel.lossyScale.z);
            return depth < 0.09f * PlayerScale && Mathf.Abs(l.x) <= W * 0.5f + 20f && Mathf.Abs(l.y) <= H * 0.5f + 20f;
        }

        /// <summary>Not held: the window stays where you left it, relative to your body.</summary>
        private void Follow()
        {
            Resize();
            if (_grabbing || _resizing || _laserMoving || _sizeMode != 0) return;
            if (_config != null && _config.HoldMenu.Value && GorillaTagger.Instance != null)
            {
                // Above the hand that isn't pointing.
                HoldInHand(_config.FlowPointer.Value == 0 ? GorillaTagger.Instance.rightHandTransform : GorillaTagger.Instance.leftHandTransform);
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
        // Pointer + grab + two-hand resize
        // -----------------------------------------------------------------
        private void VrInput_()
        {
            Follow();
            if (GorillaTagger.Instance == null) return;
            bool left = _config.FlowPointer.Value == 0;
            Transform hand = left ? GorillaTagger.Instance.leftHandTransform : GorillaTagger.Instance.rightHandTransform;
            Transform other = left ? GorillaTagger.Instance.rightHandTransform : GorillaTagger.Instance.leftHandTransform;
            if (hand == null) return;

            Vector3 raw = hand.position + hand.forward * (0.04f * PlayerScale);
            ControllerInputPoller poller = ControllerInputPoller.instance;
            float trigger = poller != null ? (left ? poller.leftControllerIndexFloat : poller.rightControllerIndexFloat) : 0f;
            bool bound = VrInput.Held(left ? VrButton.LeftTrigger : VrButton.RightTrigger);
            // Steady Aim: shake filter + the aim holds still while the trigger is pulled.
            if (!_hasSmooth) _aim.Reset();
            _aim.Update(raw, hand.forward, bound ? 1f : trigger, 18f, _grabbing || _resizing || _scrubHit != null);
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

            Vector3 hitWorld; Vector2 local;
            bool onPanel = RayToPanel(_origin, _direction, out hitWorld, out local);

            // 1) Dragging an edge / the corner grip with the laser resizes the window.
            if (_sizeMode != 0)
            {
                if (!click) EndSize();
                else if (RayToStartPlane(out Vector3 w, out Vector2 p))
                {
                    ResizeTo(p.x - _sizeStartPointer.x, _sizeStartPointer.y - p.y);
                    DrawLaser(_origin, w, true, true);
                    UpdateCursor(true, CanvasToPanel(w), true, true);
                    return;
                }
                DrawLaser(_origin, miss, false, true);
                UpdateCursor(false, Vector2.zero, false, false);
                return;
            }

            // 2) Trigger on empty header space carries the window along the laser;
            //    the thumbstick pushes it away / pulls it closer meanwhile.
            if (_laserMoving)
            {
                if (!click) { _laserMoving = false; StorePose(true); }
                else
                {
                    if (Mathf.Abs(stick.y) > 0.25f)
                        _moveDist = Mathf.Clamp(_moveDist + stick.y * 1.2f * PlayerScale * Time.unscaledDeltaTime, 0.2f * PlayerScale, 3f * PlayerScale);
                    Vector3 point = _origin + _direction * _moveDist;
                    Quaternion rot = _canvasRect.rotation;
                    Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();
                    if (cam != null)
                    {
                        Vector3 fwd = point - cam.transform.position;
                        if (fwd.sqrMagnitude > 1e-4f) rot = Quaternion.LookRotation(fwd.normalized, Vector3.up);
                    }
                    _canvasRect.SetPositionAndRotation(point + rot * _moveLocalOffset, rot);
                    DrawLaser(_origin, point, true, true);
                    UpdateCursor(true, CanvasToPanel(point), true, true);
                    return;
                }
            }

            // Thumbstick up/down scrolls the part of the panel being pointed at.
            if (onPanel && Mathf.Abs(stick.y) > 0.25f)
                ScrollBy(InSide(local.x + W * 0.5f), -stick.y * 1100f * Time.unscaledDeltaTime);

            // Two-hand grip: scale. Only when the panel is involved (already held,
            // or the pointer is on it): both grips for anything else must not resize.
            if (grip && otherGrip && other != null && (_resizing || _grabbing || onPanel))
            {
                float dist = Vector3.Distance(hand.position, other.position);
                if (!_resizing)
                {
                    _resizing = true; _grabbing = false;
                    _resizeStartDist = Mathf.Max(0.02f, dist);
                    _resizeStartSize = Handheld ? _config.FlowHandSize.Value : _config.FlowSize.Value;
                    Buzz(left, 0.2f);
                }
                float factor = dist / Mathf.Max(0.02f, _resizeStartDist);
                if (Handheld) _config.FlowHandSize.Value = Mathf.Clamp(_resizeStartSize * factor, 0.2f, 0.7f);
                else _config.FlowSize.Value = Mathf.Clamp(_resizeStartSize * factor, 0.4f, 2.0f);
                Resize();
                DrawLaser(_origin, onPanel ? hitWorld : miss, onPanel, true);
                UpdateCursor(onPanel, local, false, false);
                return;
            }
            if (_resizing && !(grip && otherGrip)) { _resizing = false; StorePose(true); }

            // Grab: grip while pointing at the window, or reach into it and grip
            // with either hand. It snaps into that hand and follows it only while
            // you hold grip; let go and it stays there (and is remembered).
            if (!_grabbing)
            {
                Transform by = null; bool byLeft = left;
                if (grip && (onPanel || HandTouching(hand))) by = hand;
                else if (otherGrip && other != null && HandTouching(other)) { by = other; byLeft = !left; }
                if (by != null)
                {
                    _grabbing = true; _grabHand = by; _grabLeft = byLeft;
                    Buzz(byLeft, 0.3f);
                }
            }
            if (_grabbing)
            {
                bool held = _grabLeft == left ? grip : otherGrip;
                if (!held || _grabHand == null)
                {
                    _grabbing = false;
                    _grabHand = null;
                    StorePose(true);
                    Buzz(_grabLeft, 0.15f);
                }
                else
                {
                    HoldInHand(_grabHand);
                    onPanel = RayToPanel(_origin, _direction, out hitWorld, out local);
                }
            }
            // Holding it in the other hand leaves the pointer free to use it.
            bool pointerFree = !_grabbing || _grabHand != hand;

            // Edges and the corner grip (they reach a little past the panel).
            int edge = 0;
            Vector3 planeWorld = miss; Vector2 planeLocal = Vector2.zero;
            if (pointerFree && RayToPlane(_origin, _direction, out planeWorld, out planeLocal))
                edge = EdgeAt(planeLocal.x + W * 0.5f, H * 0.5f - planeLocal.y);
            SetGripHot(edge != 0);
            if (pressed && edge != 0)
            {
                StartSizeVr(edge, planeWorld);
                Buzz(left, 0.25f);
                DrawLaser(_origin, planeWorld, true, true);
                return;
            }

            // Header press on empty space: start carrying the window.
            if (pressed && onPanel && !_grabbing && H * 0.5f - local.y <= HeaderH && HitAt(local) == null)
            {
                _laserMoving = true;
                _moveDist = Vector3.Distance(_origin, hitWorld);
                _moveLocalOffset = Quaternion.Inverse(_canvasRect.rotation) * (_canvasRect.position - hitWorld);
                Buzz(left, 0.25f);
                DrawLaser(_origin, hitWorld, true, true);
                return;
            }

            if (PointerFrame(onPanel && pointerFree, local, pressed)) Buzz(left, 0.3f);
            bool show = onPanel || edge != 0;
            DrawLaser(_origin, onPanel ? hitWorld : (edge != 0 ? planeWorld : miss), show, click || !pointerFree);
            UpdateCursor(show, onPanel ? local : planeLocal, _hover != null || edge != 0, click);
        }

        private void ScreenInput()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            KeepCursorFree();

            // Follow game-window resizes.
            if (_scaler != null)
            {
                float fit = ScreenScale;
                if (Mathf.Abs(_scaler.scaleFactor - fit) > 0.001f)
                {
                    _scaler.scaleFactor = fit;
                    _panel.anchoredPosition = ClampScreen(_screenPos);
                }
            }

            Vector2 screen = mouse.position.ReadValue();
            // This helper reports "hit" for any point on the overlay plane, so
            // check the bounds ourselves.
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_panel, screen, null, out Vector2 local);
            bool inside = Mathf.Abs(local.x) <= W * 0.5f && Mathf.Abs(local.y) <= H * 0.5f;
            float tx = local.x + W * 0.5f;
            float ty = H * 0.5f - local.y;
            float scale = Mathf.Max(0.0001f, _canvas.scaleFactor);

            bool click = mouse.leftButton.isPressed;
            bool pressed = click && !_down;
            _down = click;

            // The right-click pop-up is on top: ignore the mouse while it's up.
            if (RightClickMenu.Busy && _sizeMode == 0 && !_dragging)
            {
                PointerFrame(false, local, false);
                ShowPcDot(false, local, false, false);
                return;
            }
            if (mouse.rightButton.wasPressedThisFrame && inside && _sizeMode == 0 && !_dragging)
            {
                OpenRightClick(HitAt(local));
                return;
            }

            // Resizing: drag the right edge, bottom edge or corner grip.
            if (_sizeMode != 0)
            {
                if (!click) EndSize();
                else
                {
                    Vector2 d = (screen - _sizeStartPointer) / scale;
                    ResizeTo(d.x, -d.y);
                }
                PointerFrame(false, local, false);
                ShowPcDot(true, local, true, click);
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
                ShowPcDot(inside, local, false, click);
                return;
            }

            int edge = EdgeAt(tx, ty);
            SetGripHot(edge != 0);
            if (pressed && edge != 0)
            {
                _sizeMode = edge;
                _sizeStartW = _w; _sizeStartH = _h;
                _sizeStartPointer = screen;
                _sizeStartPos = _panel.anchoredPosition;
                return;
            }

            // Pressing empty header space drags the window around.
            if (pressed && inside && ty <= HeaderH && HitAt(local) == null)
            {
                _dragging = true;
                _dragScreen = screen;
                _dragStartPos = _panel.anchoredPosition;
                PointerFrame(false, local, false);
                return;
            }

            PointerFrame(inside, local, pressed);
            ShowPcDot(inside || edge != 0, local, _hover != null || edge != 0, click);

            // Wheel scrolls the sidebar or the content, whichever is under the mouse.
            float wheel = mouse.scroll.ReadValue().y;
            if (inside && ty > HeaderH && Mathf.Abs(wheel) > 0.01f)
            {
                float notches = Mathf.Abs(wheel) >= 20f ? wheel / 120f : Mathf.Sign(wheel);
                ScrollBy(InSide(tx), -notches * 90f);
            }
        }

        private void OpenRightClick(Hit hit)
        {
            string title = null;
            var items = new List<RightClickMenu.Item>();
            Entry e = hit != null ? hit.Entry : null;
            if (e != null && !e.Header)
            {
                var line = new PageLine
                {
                    Label = e.Label, Click = e.Click, Dec = e.Dec, Inc = e.Inc,
                    Kind = e.TagKind == 1 ? LineKind.On : e.TagKind == 2 ? LineKind.Off :
                           e.TagKind == 4 ? LineKind.Action : e.Dec != null || e.Inc != null ? LineKind.Value : LineKind.Info,
                    IsOn = () => e.TagKind == 1
                };
                Mod rcMod = e.TagKind == 1 || e.TagKind == 2 || e.TagKind == 4 ? ModRegistry.Find(e.Label) : null;
                items.AddRange(RightClickMenu.ForLine(_menu, line, rcMod != null && rcMod.HasSettings ? (Action)(() => OpenModSettings(rcMod)) : null, out title));
            }
            else if (hit != null && hit.Click != null)
            {
                items.Add(RightClickMenu.Row("Select", hit.Click));
            }
            if (items.Count > 0) items.Add(RightClickMenu.Line());
            items.Add(RightClickMenu.Row("Search...", () => SelectNav(1)));
            items.Add(RightClickMenu.StyleRow(_menu));
            items.Add(RightClickMenu.Row("Recenter", Recenter));
            items.Add(RightClickMenu.Row("Close menu", () => SetOpen(false), true));
            for (int i = 0; i < items.Count; i++)
            {
                Action run = items[i].Run;
                if (run != null) items[i].Run = () => { run(); _dirty = true; };
            }
            RightClickMenu.Show(title, items);
        }

        private void ShowPcDot(bool show, Vector2 local, bool hot, bool pressed)
        {
            bool dot = _pcDot && show;
            UpdateCursor(dot, local, hot, pressed);
            if (dot) Cursor.visible = false;
        }

        // ---- resizing ----
        /// <summary>Which resize zone a panel point (top-left coords) is in: 1 right edge, 2 bottom edge, 3 corner.</summary>
        private int EdgeAt(float tx, float ty)
        {
            const float m = 12f, corner = 36f;
            if (tx >= W - corner && tx <= W + m && ty >= H - corner && ty <= H + m) return 3;
            if (tx >= W - m && tx <= W + m && ty > HeaderH && ty <= H) return 1;
            if (ty >= H - m && ty <= H + m && tx >= 0f && tx <= W) return 2;
            return 0;
        }

        private void StartSizeVr(int edge, Vector3 planeWorld)
        {
            _sizeMode = edge;
            _sizeStartW = _w; _sizeStartH = _h;
            _sizeStartWorld = _canvasRect.position;
            _sizeStartRot = _canvasRect.rotation;
            _sizeScale = Mathf.Max(1e-6f, _canvasRect.lossyScale.x);
            _sizeStartPointer = StartPlaneLocal(planeWorld);
        }

        private Vector2 StartPlaneLocal(Vector3 world)
        {
            Vector3 l = Quaternion.Inverse(_sizeStartRot) * (world - _sizeStartWorld) / _sizeScale;
            return new Vector2(l.x, l.y);
        }

        /// <summary>The laser hit on the plane the window had when the resize began.</summary>
        private bool RayToStartPlane(out Vector3 world, out Vector2 local)
        {
            world = Vector3.zero; local = Vector2.zero;
            Vector3 n = _sizeStartRot * Vector3.forward;
            float denom = Vector3.Dot(_direction, n);
            if (Mathf.Abs(denom) < 1e-5f) return false;
            float t = Vector3.Dot(_sizeStartWorld - _origin, n) / denom;
            if (t <= 0f) return false;
            world = _origin + _direction * t;
            local = StartPlaneLocal(world);
            return true;
        }

        /// <summary>dx / dy: how far the pointer moved right / down since the drag began (menu units).</summary>
        private void ResizeTo(float dx, float dy)
        {
            float nw = (_sizeMode & 1) != 0 ? Mathf.Round(Mathf.Clamp(_sizeStartW + dx, MinW, MaxWidthNow)) : _sizeStartW;
            float nh = (_sizeMode & 2) != 0 ? Mathf.Round(Mathf.Clamp(_sizeStartH + dy, MinH, MaxHeightNow)) : _sizeStartH;
            if (Mathf.Approximately(nw, _w) && Mathf.Approximately(nh, _h)) return;
            _w = nw; _h = nh;
            // keep the top-left corner where it is
            float dW = nw - _sizeStartW, dH = nh - _sizeStartH;
            if (_screen)
            {
                _screenPos = _sizeStartPos + new Vector2(dW * 0.5f, -dH * 0.5f);
                _panel.anchoredPosition = _screenPos;
            }
            else
            {
                _canvasRect.position = _sizeStartWorld + _sizeStartRot * new Vector3(dW * 0.5f, -dH * 0.5f, 0f) * _sizeScale;
            }
            ApplyFrame();
            _dirty = true;
        }

        private void EndSize()
        {
            _sizeMode = 0;
            if (_config != null)
            {
                _config.FlowWidth.Value = _w;
                _config.FlowHeight.Value = _h;
            }
            if (_screen) { _screenPos = ClampScreen(_screenPos); if (_panel != null) _panel.anchoredPosition = _screenPos; }
            else StorePose(true);
            _dirty = true;
        }

        private void SetGripHot(bool hot)
        {
            if (hot == _gripHot || _gripImg == null) return;
            _gripHot = hot;
            _gripImg.color = hot ? Accent : FaintCol;
        }

        // ---- pointer dot (drawn on the panel) ----
        private Vector2 CanvasToPanel(Vector3 world)
        {
            Vector3 l = _panel.InverseTransformPoint(world);
            return new Vector2(l.x, l.y);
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
            float d = 16f * _dotSize * (pressed ? 0.8f : hot ? 1.3f : 1f);
            float tx = local.x + W * 0.5f, ty = H * 0.5f - local.y;
            _cursorRect.anchoredPosition = new Vector2(tx - d * 0.5f, -(ty - d * 0.5f));
            _cursorRect.sizeDelta = new Vector2(d, d);
            _cursorFill.color = new Color(1f, 1f, 1f, 0.95f);
            _cursorRing.color = hot ? Accent : new Color(0f, 0f, 0f, 0.55f);
            _cursorRect.SetAsLastSibling();
        }

        /// <summary>The hit under a panel-local (centre origin) point, if any.</summary>
        private Hit HitAt(Vector2 local)
        {
            float tx = local.x + W * 0.5f;
            float ty = H * 0.5f - local.y;
            return Find(_hits, tx, ty) ?? Find(_sideHits, tx, ty);
        }

        /// <summary>Like RayToPanel, without the bounds check (for the resize zones just outside).</summary>
        private bool RayToPlane(Vector3 origin, Vector3 direction, out Vector3 hitWorld, out Vector2 local)
        {
            hitWorld = origin + direction; local = Vector2.zero;
            if (_panel == null) return false;
            Vector3 lo = _panel.InverseTransformPoint(origin);
            Vector3 ld = _panel.InverseTransformVector(direction);
            if (Mathf.Abs(ld.z) < 1e-6f) return false;
            float t = -lo.z / ld.z;
            if (t <= 0f) return false;
            Vector3 p = lo + ld * t;
            hitWorld = _panel.TransformPoint(p);
            local = new Vector2(p.x, p.y);
            return true;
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

        private bool PointerFrame(bool inside, Vector2 local, bool pressed)
        {
            float tx = local.x + W * 0.5f;
            float ty = H * 0.5f - local.y;

            // A slider grabbed on press keeps scrubbing until release, even if
            // the pointer drifts off its track; nothing else reacts meanwhile.
            if (_scrubHit != null)
            {
                if (!_down) _scrubHit = null;
                else
                {
                    if (inside) Scrub(_scrubHit, tx);
                    return false;
                }
            }

            Hit found = null;
            if (inside) found = Steady(_hits, tx, ty, ref _sticky) ?? Steady(_sideHits, tx, ty, ref _sideSticky);
            else { _sticky.Has = false; _sideSticky.Has = false; }
            if (!ReferenceEquals(found, _hover))
            {
                if (_hover != null && _hover.Highlight != null) _hover.Highlight.color = _hover.Base;
                _hover = found;
                if (_hover != null && _hover.Highlight != null) _hover.Highlight.color = _hover.Over;
            }
            if (pressed && found != null && found.Scrub != null)
            {
                _scrubHit = found;
                Scrub(found, tx);
                return true;   // haptic on the grab only
            }
            if (pressed && found != null && found.Click != null && SteadyAim.AllowPress(ref _lastPress))
            {
                MenuEvents.RaiseClicked();
                try { found.Click(); } catch (Exception e) { Plugin.Log?.LogWarning("Flow click: " + e.Message); }
                _dirty = true;
                return true;
            }
            return false;
        }

        private void Scrub(Hit hit, float tx)
        {
            float frac = (tx - hit.X) / Mathf.Max(1f, hit.Bw);
            try { hit.Scrub(Mathf.Clamp01(frac)); }
            catch (Exception e) { Plugin.Log?.LogWarning("Flow slider: " + e.Message); }
            _dirty = true;
        }

        private Func<Hit, Rect> _rectOf;

        /// <summary>A hit's rectangle on the panel right now (after scrolling).</summary>
        private Rect HitRect(Hit h)
        {
            float hy = h.Y;
            if (h.Layer == 1) hy -= _scroll;
            else if (h.Layer == 2) hy -= _sideScroll;
            return new Rect(h.X, hy, h.Bw, h.Bh);
        }

        /// <summary>False where the hit's viewport clips it away.</summary>
        private bool Visible(Hit h, float x, float y)
        {
            if (h.Layer == 1) return !(y < HeaderH || InSide(x));
            if (h.Layer == 2) return !(y < HeaderH || !InSide(x));
            return true;
        }

        /// <summary>Find with Steady Aim's Button help (sticky hover, a little reach past the edges).</summary>
        private Hit Steady(List<Hit> hits, float x, float y, ref SteadyAim.Sticky sticky)
        {
            if (_rectOf == null) _rectOf = HitRect;
            int i = SteadyAim.Pick(hits, _rectOf, new Vector2(x, y), false, 20f, ref sticky);
            if (i < 0) return null;
            Hit h = hits[i];
            if (Visible(h, x, y)) return h;
            sticky.Has = false;
            return Find(hits, x, y);
        }

        private Hit Find(List<Hit> hits, float x, float y)
        {
            for (int i = 0; i < hits.Count; i++)
            {
                Hit h = hits[i];
                float hy = h.Y;
                if (h.Layer == 1)
                {
                    if (y < HeaderH || InSide(x)) continue;   // clipped by the content viewport
                    hy -= _scroll;
                }
                else if (h.Layer == 2)
                {
                    if (y < HeaderH || !InSide(x)) continue;  // clipped by the sidebar viewport
                    hy -= _sideScroll;
                }
                if (x >= h.X && x <= h.X + h.Bw && y >= hy && y <= hy + h.Bh) return h;
            }
            return null;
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
                var go = new GameObject("NonsenseFlowLaser");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _laser = go.AddComponent<LineRenderer>();
                _laser.positionCount = 2; _laser.useWorldSpace = true; _laser.numCapVertices = 6;
                _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _laser.receiveShadows = false;
                _laser.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            // A soft light-grey beam (or the accent), brighter where it meets the panel.
            Color baseCol = _beamStyle == 1 ? Accent : new Color(0.90f, 0.90f, 0.93f, 1f);
            Color near = baseCol; near.a = hit ? 0.30f : 0.16f;
            Color far = baseCol; far.a = hit ? (pressed ? 0.95f : 0.72f) : 0f;
            float width = 0.006f * PlayerScale * _beamWidth;
            _laser.enabled = true;
            _laser.SetPosition(0, from); _laser.SetPosition(1, to);
            _laser.startColor = near; _laser.endColor = far;
            _laser.startWidth = width * 0.7f; _laser.endWidth = hit ? width : width * 0.4f;
        }

        // -----------------------------------------------------------------
        // Navigation model
        // -----------------------------------------------------------------
        // FEATURES lists the SimpleTabs except the two that NOW already covers:
        // "Room" is the Instance item and "Enabled" is the Quick item.
        private static int[] _featureIdx;
        private static int[] FeatureIdx
        {
            get
            {
                if (_featureIdx == null)
                {
                    var list = new List<int>();
                    for (int i = 0; i < SimpleTabs.Tabs.Length; i++)
                    {
                        string n = SimpleTabs.Tabs[i].Name;
                        if (n == "Room" || n == "Enabled") continue;
                        list.Add(i);
                    }
                    _featureIdx = list.ToArray();
                }
                return _featureIdx;
            }
        }

        private static int TabIndex(string name)
        {
            for (int i = 0; i < SimpleTabs.Tabs.Length; i++)
                if (string.Equals(SimpleTabs.Tabs[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        private static int NavCount { get { return NowItems.Length + FeatureIdx.Length + 1; } }
        private static int FeatureStart { get { return NowItems.Length; } }
        private static int ProfileNav { get { return NavCount - 1; } }

        /// <summary>0 Quick, 1 Search, 2 Instance, 3 feature tab, 4 Profile.</summary>
        private static int NavKind(int nav)
        {
            if (nav < NowItems.Length)
            {
                if (nav == 0) return 0;
                if (nav == 1) return 1;
                return 2;
            }
            if (nav == ProfileNav) return 4;
            return 3;
        }

        private static string NavName(int nav)
        {
            if (nav < NowItems.Length) return NowItems[nav];
            if (nav == ProfileNav) return "Profile";
            int k = nav - FeatureStart;
            int[] f = FeatureIdx;
            return k >= 0 && k < f.Length ? SimpleTabs.Tabs[f[k]].Name : "Menu";
        }

        /// <summary>The nav item that shows a SimpleTabs tab, or -1.</summary>
        private static int NavOfTab(string name)
        {
            int[] f = FeatureIdx;
            for (int k = 0; k < f.Length; k++)
                if (string.Equals(SimpleTabs.Tabs[f[k]].Name, name, StringComparison.OrdinalIgnoreCase)) return FeatureStart + k;
            return -1;
        }

        /// <summary>True when the selected nav item shows a real tab page (sub-tabs, rows).</summary>
        private bool UsesTabPage
        {
            get
            {
                int kind = NavKind(_nav);
                return kind == 3 || (kind == 2 && TabIndex("Room") >= 0);
            }
        }

        /// <summary>
        /// Points _tab at the page the selected nav item shows. Done before the
        /// sub-tabs are read, so a nav change never shows the previous tab's sub-tabs.
        /// </summary>
        private void SyncTab()
        {
            int kind = NavKind(_nav);
            if (kind == 3)
            {
                int k = _nav - FeatureStart;
                if (k >= 0 && k < FeatureIdx.Length) _tab = FeatureIdx[k];
            }
            else if (kind == 2)
            {
                int room = TabIndex("Room");
                if (room >= 0) _tab = room;
            }
        }

        private void SelectNav(int nav)
        {
            _edit = null;
            if (_settingsMod != null) { _settingsMod = null; _dirty = true; ResetScroll(); }
            if (_nav == nav) return;
            _nav = nav; _sub = 0; ResetScroll(); _dirty = true;
        }

        private void SelectSub(int sub)
        {
            _edit = null;
            if (_settingsMod != null) { _settingsMod = null; _dirty = true; ResetScroll(); }
            if (_sub == sub) return;
            _sub = sub; ResetScroll(); _dirty = true;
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
                catch (Exception e) { Plugin.Log?.LogWarning("Flow pages: " + e.Message); }
                _pagesAt = Time.unscaledTime;
                _linesKey = null;
            }
            return _pages;
        }

        private NonsensePage CurrentPage() { return PageLines.TabPage(Pages(), _tab); }

        private List<string> SubTabs()
        {
            if (!UsesTabPage) return new List<string>();
            List<string> groups = PageLines.Groups(CurrentPage());
            if (NavKind(_nav) == 3 && string.Equals(NavName(_nav), "Settings", StringComparison.OrdinalIgnoreCase)) groups.Insert(0, "Flow");
            return groups;
        }

        /// <summary>How many controls a sub-tab holds (the sidebar count).</summary>
        private int GroupSize(string group)
        {
            if (group == "Flow") return 0;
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

        private void BuildEntries(List<string> subTabs)
        {
            _entries.Clear();
            _image = null;
            if (_settingsMod != null) { BuildModSettings(); return; }
            switch (NavKind(_nav))
            {
                case 0: BuildQuick(); return;
                case 1: BuildSearch(); return;
                case 2: if (!UsesTabPage) { BuildRoom(); return; } break;   // the real Room page when there is one
                case 4: BuildProfile(); return;
            }

            string group = subTabs.Count > 0 ? subTabs[Mathf.Clamp(_sub, 0, subTabs.Count - 1)] : null;
            if (group == "Flow") { BuildFlowSettings(); return; }

            NonsensePage page = CurrentPage();
            if (page == null) { _entries.Add(new Entry { Label = "Open in macOS menu", TagKind = 4, Click = () => _menu.SetMenuStyle(0) }); return; }
            string key = _tab + "|" + (group ?? "*") + "|" + page.GetHashCode();
            if (key != _linesKey) { _linesKey = key; _lines.Clear(); PageLines.BuildEditable(page, group, _lines); }
            BuildRich(page, group);
            // 2-6 options draw as a segmented bar; longer choices open as a list
            // right under the row (a real dropdown) instead of stepping with - / +.
            PageLines.ExpandChoices(_lines, _shownLines, _openChoice, 7);
            foreach (PageLine line in _shownLines)
            {
                if (line.Kind == LineKind.Image) { if (_image == null) { _image = line.Image; } continue; }
                Entry e = ToEntry(line);
                if (e.TagKind == 3) Enrich(e);
                _entries.Add(e);
            }
        }

        /// <summary>
        /// PageLines.Build flattens sliders and choice rows into plain value
        /// lines (step with - / +), losing the range and the option list. We
        /// re-read the same page/group from the rich model and match by label so
        /// Flow can draw a real slider track and a segmented control.
        /// </summary>
        private void BuildRich(NonsensePage page, string group)
        {
            _richSlider.Clear();
            _richChoice.Clear();
            if (page == null || page.Sections == null) return;
            foreach (NonsenseSection section in page.Sections)
            {
                if (section == null || section.Rows == null || section.Rows.Count == 0) continue;
                string g = !string.IsNullOrEmpty(section.Tab) ? section.Tab : (section.Title ?? string.Empty);
                if (group != null && g != group) continue;
                foreach (NonsenseRow row in section.Rows)
                {
                    if (row == null) continue;
                    string label = PageLines.Clean(row.Title);
                    if (string.IsNullOrEmpty(label)) continue;
                    if (row is NonsenseSliderRow slider)
                        Enqueue(_richSlider, label, new SliderInfo { Get = slider.Get, Min = slider.Min, Max = slider.Max, Set = slider.Set, Fmt = slider.Format });
                    else if (row is NonsenseRadioRow radio)
                        Enqueue(_richChoice, label, new ChoiceInfo { Options = radio.Options, Get = radio.Get, Set = radio.Set });
                    else if (row is NonsenseDropdownRow drop)
                        Enqueue(_richChoice, label, new ChoiceInfo { Options = drop.Options, Get = drop.Get, Set = drop.Set });
                    else if (row is NonsenseChipRow chip)
                        Enqueue(_richChoice, label, new ChoiceInfo { Options = chip.Options, Get = chip.Get, Set = chip.Set });
                }
            }
        }

        private static void Enqueue<T>(Dictionary<string, Queue<T>> map, string key, T value)
        {
            if (!map.TryGetValue(key, out Queue<T> q)) { q = new Queue<T>(); map[key] = q; }
            q.Enqueue(value);
        }

        private void Enrich(Entry e)
        {
            if (e.Choice == null && _richChoice.TryGetValue(e.Label, out Queue<ChoiceInfo> cq) && cq.Count > 0) e.Choice = cq.Dequeue();
            else if (e.Slider == null && _richSlider.TryGetValue(e.Label, out Queue<SliderInfo> sq) && sq.Count > 0) e.Slider = sq.Dequeue();
        }

        private Entry ToEntry(PageLine line)
        {
            var e = new Entry { Label = line.Label, Click = line.Click, Dec = line.Dec, Inc = line.Inc };
            if (line.TextSet != null)
            {
                // A text box: a click opens Flow's keyboard to type into it.
                PageLine text = line;
                e.Click = () => OpenText(text);
                e.Tag = line.ValueText;
                if (string.IsNullOrEmpty(e.Tag)) e.Tag = "TYPE";
                e.TagKind = 4;
                return e;
            }
            switch (line.Kind)
            {
                case LineKind.Header: e.Header = true; e.Click = null; break;
                case LineKind.On: case LineKind.Off:
                    e.Tag = line.On ? "ON" : "OFF"; e.TagKind = line.On ? 1 : 2; break;
                case LineKind.Action:
                    e.Tag = line.ValueText; e.TagKind = 4; break;
                default:
                    e.Tag = line.ValueText; e.TagKind = 3; break;
            }
            return e;
        }

        private void BuildQuick()
        {
            int count = 0;
            foreach (Mod mod in ModRegistry.DiscoveredMods)
            {
                if (mod == null || !mod.Enabled) continue;
                Mod captured = mod;
                _entries.Add(new Entry { Label = mod.Name, Tag = "ON", TagKind = 1, Tab = TabNameOf(mod), Click = () => ModRegistry.SetEffect(captured, false) });
                if (++count >= 60) break;
            }
        }

        private void BuildRoom()
        {
            NetworkSystem net = NetworkSystem.Instance;
            bool inRoom = net != null && net.InRoom;
            _entries.Add(new Entry { Header = true, Label = "Instance" });
            _entries.Add(new Entry { Label = "Room", Tag = inRoom ? FunActions.RoomName() : "Not in a room", TagKind = 3 });
            int players = net != null ? net.RoomPlayerCount : 1;
            int max = Photon.Pun.PhotonNetwork.CurrentRoom != null ? Photon.Pun.PhotonNetwork.CurrentRoom.MaxPlayers : 0;
            _entries.Add(new Entry { Label = "Players", Tag = inRoom ? (max > 0 ? players + "/" + max : players.ToString()) : "-", TagKind = 3 });
            if (inRoom) _entries.Add(new Entry { Label = "Disconnect", TagKind = 4, Click = () => net.ReturnToSinglePlayer() });
        }

        private void BuildSearch()
        {
            string q = _query.Trim();
            if (q.Length == 0) return;
            List<NonsensePage> pages = Pages();   // may refresh _pagesAt, so read it before keying
            string key = "s|" + q + "|" + _pagesAt;
            if (key != _searchKey) { _searchKey = key; _searchLines.Clear(); MenuSearch.Find(pages, q, _searchLines); }
            foreach (PageLine line in _searchLines)
            {
                if (line.Kind == LineKind.Image) continue;
                _entries.Add(ToEntry(line));
            }
        }

        /// <summary>A mod's own settings in the content area, with Back on top.</summary>
        private void BuildModSettings()
        {
            Mod mod = _settingsMod;
            _entries.Add(Head(mod.Name));
            _entries.Add(new Entry { Label = "‹ Back", TagKind = 4, Click = CloseModSettings });
            if (mod.isToggle)
                _entries.Add(new Entry { Label = "Turned on", Tag = mod.Enabled ? "ON" : "OFF", TagKind = mod.Enabled ? 1 : 2, Click = () => ModRegistry.SetEffect(mod, !mod.Enabled) });
            var lines = new List<PageLine>();
            try
            {
                NonsensePage page = ModRegistry.BuildSettingsPage(_menu, mod);
                if (page != null) PageLines.BuildEditable(page, null, lines);
            }
            catch (Exception e) { Plugin.Log?.LogWarning("Flow settings: " + e.Message); }
            bool first = true;
            foreach (PageLine line in lines)
            {
                if (line == null || line.Kind == LineKind.Image) continue;
                if (first && line.Kind == LineKind.Header) { first = false; continue; }
                first = false;
                Entry e = ToEntry(line);
                _entries.Add(e);
            }
        }

        private void OpenText(PageLine line)
        {
            TextEdit edit = TextEdit.From(line);
            if (edit == null) return;
            _edit = edit;
            _dirty = true;
        }

        private void CloseText(bool save)
        {
            if (save && _edit != null) _edit.Apply();
            _edit = null;
            _linesKey = null;   // re-read the page so the new text shows
            _dirty = true;
        }

        private void OpenModSettings(Mod mod)
        {
            if (mod == null) return;
            _settingsMod = mod;
            ResetScroll();
            _dirty = true;
        }

        private void CloseModSettings()
        {
            _settingsMod = null;
            ResetScroll();
            _dirty = true;
        }

        private static string TabNameOf(Mod mod)
        {
            int t = SimpleTabs.TabOfCategory(ModRegistry.CategoryOf(mod));
            return t >= 0 && t < SimpleTabs.Tabs.Length ? SimpleTabs.Tabs[t].Name : "Mods";
        }

        // ---- Flow settings: themes, colours, shape, transparency, layout ----
        private static Entry Head(string title) { return new Entry { Header = true, Label = title }; }

        private Entry SliderEntry(string label, ConfigEntry<float> cfg, float min, float max, float step, Func<float, string> fmt)
        {
            return new Entry
            {
                Label = label, Tag = fmt(cfg.Value), TagKind = 3,
                Dec = () => cfg.Value = Mathf.Clamp(cfg.Value - step, min, max),
                Inc = () => cfg.Value = Mathf.Clamp(cfg.Value + step, min, max),
                Slider = new SliderInfo { Min = min, Max = max, Get = () => cfg.Value, Set = v => cfg.Value = v }
            };
        }

        private static Entry SwitchEntry(string label, ConfigEntry<bool> cfg)
        {
            return new Entry { Label = label, Tag = cfg.Value ? "ON" : "OFF", TagKind = cfg.Value ? 1 : 2, Click = () => cfg.Value = !cfg.Value };
        }

        private Entry ChoiceEntry(string label, string[] options, Func<int> get, Action<int> set, Color[] colors = null)
        {
            return new Entry
            {
                Label = label, TagKind = 3,
                Choice = new ChoiceInfo { Options = options, Colors = colors, Get = get, Set = v => { set(v); _dirty = true; } }
            };
        }

        private static string Pct(float v) { return Mathf.RoundToInt(v * 100f) + "%"; }

        private void BuildFlowSettings()
        {
            MenuConfig c = _config;

            _entries.Add(Head("Theme"));
            var themeNames = new string[Themes.Length];
            var themeColors = new Color[Themes.Length];
            for (int i = 0; i < Themes.Length; i++) { themeNames[i] = Themes[i].Name; themeColors[i] = ThemeSwatch(i); }
            _entries.Add(ChoiceEntry("Preset", themeNames, () => c.FlowTheme.Value, ApplyTheme, themeColors));

            _entries.Add(Head("Colours"));
            var accentColors = new Color[AccentNames.Length];
            for (int i = 0; i < Accents.Length; i++) accentColors[i] = Accents[i];
            accentColors[Accents.Length] = CustomAccent();
            _entries.Add(ChoiceEntry("Accent", AccentNames, () => c.FlowAccent.Value, v => c.FlowAccent.Value = v, accentColors));
            if (c.FlowAccent.Value >= Accents.Length)
            {
                _entries.Add(CustomChannel("Custom red", 0));
                _entries.Add(CustomChannel("Custom green", 1));
                _entries.Add(CustomChannel("Custom blue", 2));
            }
            var surfaceColors = new Color[Surfaces.Length];
            for (int i = 0; i < Surfaces.Length; i++) surfaceColors[i] = Shade(Surfaces[i], 3.2f, 1f, 1f);
            _entries.Add(ChoiceEntry("Background", SurfaceNames, () => c.FlowSurface.Value, v => c.FlowSurface.Value = v, surfaceColors));
            _entries.Add(SliderEntry("Brightness", c.FlowBrightness, 0.6f, 1.8f, 0.1f, Pct));
            _entries.Add(SwitchEntry("Category colours", c.FlowCategoryColors));

            _entries.Add(Head("Shape & size"));
            _entries.Add(SliderEntry("Roundness", c.FlowRoundness, 0f, 2f, 0.1f, Pct));
            _entries.Add(SliderEntry("Text size", c.FlowTextSize, 0.85f, 1.25f, 0.05f, Pct));
            _entries.Add(ChoiceEntry("Density", new[] { "Compact", "Normal", "Roomy" }, () => c.FlowDensity.Value, v => c.FlowDensity.Value = v));
            _entries.Add(SliderEntry("Sidebar width", c.FlowSidebarWidth, 220f, 360f, 10f, v => Mathf.RoundToInt(v).ToString()));
            _entries.Add(SliderEntry("VR size", c.FlowSize, 0.4f, 2.0f, 0.05f, v => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "m"));
            _entries.Add(SliderEntry("Window width", c.FlowWidth, MinW, MaxW, 20f, v => Mathf.RoundToInt(v).ToString()));
            _entries.Add(SliderEntry("Window height", c.FlowHeight, MinH, MaxH, 20f, v => Mathf.RoundToInt(v).ToString()));
            _entries.Add(new Entry { Label = "Reset window size", TagKind = 4, Click = () => { c.FlowWidth.Value = RefW; c.FlowHeight.Value = RefH; } });

            _entries.Add(Head("Pointer"));
            _entries.Add(ChoiceEntry("Beam colour", new[] { "White", "Accent" }, () => c.FlowBeamStyle.Value, v => c.FlowBeamStyle.Value = v));
            _entries.Add(SliderEntry("Beam width", c.FlowBeamWidth, 0.5f, 2f, 0.1f, Pct));
            _entries.Add(SliderEntry("Dot size", c.FlowDotSize, 0.5f, 2f, 0.1f, Pct));
            _entries.Add(SwitchEntry("Dot cursor on PC", c.FlowPcDot));

            _entries.Add(Head("Transparency"));
            _entries.Add(SliderEntry("Opacity", c.FlowOpacity, 0.35f, 1f, 0.05f, Pct));

            _entries.Add(Head("Layout"));
            _entries.Add(ChoiceEntry("Sidebar", new[] { "Left", "Right" }, () => c.FlowSidebarRight.Value ? 1 : 0, v => c.FlowSidebarRight.Value = v == 1));
            _entries.Add(SwitchEntry("Status pills", c.FlowShowPills));
            _entries.Add(SwitchEntry("Icons", c.FlowShowIcons));
            _entries.Add(SwitchEntry("Counts", c.FlowShowCounts));
            _entries.Add(SwitchEntry("Shortcuts card", c.FlowShowShortcuts));

            _entries.Add(Head("Controls"));
            _entries.Add(SwitchEntry("Small handheld size (VR)", c.FlowHandheld));
            _entries.Add(SwitchEntry("Hold in hand (VR)", c.HoldMenu));
            _entries.Add(SliderEntry("Handheld size", c.FlowHandSize, 0.2f, 0.7f, 0.02f, v => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "m"));
            _entries.Add(ChoiceEntry("Pointer hand", new[] { "Left", "Right" }, () => c.FlowPointer.Value == 0 ? 0 : 1, v => { c.FlowPointer.Value = v; _hasSmooth = false; }));
            _entries.Add(new Entry { Label = "Recenter", TagKind = 4, Click = Recenter });

            _entries.Add(Head("Menu style"));
            for (int si = 0; si < MenuStyles.Names.Length; si++)
            {
                int style = si;
                bool current = style == 5;
                _entries.Add(new Entry { Label = MenuStyles.Names[si], Tag = current ? "IN USE" : MenuStyles.Blurbs[si], TagKind = 4, Click = current ? (Action)null : () => _menu.SetMenuStyle(style) });
            }

            _entries.Add(Head("Menu"));
            _entries.Add(new Entry { Label = "Reset Flow look", TagKind = 4, Click = ResetLook });
            _entries.Add(new Entry { Label = "Save settings", TagKind = 4, Click = () => _menu.SaveAllSettings() });
            _entries.Add(new Entry { Label = "Turn all mods off", TagKind = 4, Click = ModRegistry.DisableAll });
        }

        private Entry CustomChannel(string label, int ch)
        {
            Func<float> get = () => { Color a = CustomAccent(); return ch == 0 ? a.r : ch == 1 ? a.g : a.b; };
            Action<float> set = v =>
            {
                Color a = CustomAccent();
                v = Mathf.Clamp01(v);
                if (ch == 0) a.r = v; else if (ch == 1) a.g = v; else a.b = v;
                _config.FlowCustomAccent.Value = "#" + ColorUtility.ToHtmlStringRGB(a);
                _dirty = true;
            };
            return new Entry
            {
                Label = label, Tag = Mathf.RoundToInt(get() * 255f).ToString(), TagKind = 3,
                Dec = () => set(get() - 0.05f), Inc = () => set(get() + 0.05f),
                Slider = new SliderInfo { Min = 0f, Max = 1f, Get = get, Set = set }
            };
        }

        private static Color ThemeSwatch(int i)
        {
            Theme t = Themes[i];
            if (t.Accent < Accents.Length) return Accents[t.Accent];
            return ColorUtility.TryParseHtmlString(t.Custom, out Color c) ? c : Color.white;
        }

        /// <summary>Applies a theme preset by writing the individual look settings.</summary>
        private void ApplyTheme(int index)
        {
            Theme t = Themes[Mathf.Clamp(index, 0, Themes.Length - 1)];
            MenuConfig c = _config;
            c.FlowTheme.Value = index;
            if (!string.IsNullOrEmpty(t.Custom)) c.FlowCustomAccent.Value = t.Custom;
            c.FlowAccent.Value = t.Accent;
            c.FlowSurface.Value = t.Surface;
            c.FlowBrightness.Value = t.Bright;
            c.FlowOpacity.Value = t.Opacity;
            c.FlowRoundness.Value = t.Round;
            _dirty = true;
        }

        private void ResetLook()
        {
            ApplyTheme(0);
            MenuConfig c = _config;
            c.FlowTextSize.Value = 1f;
            c.FlowDensity.Value = 1;
            c.FlowSidebarWidth.Value = 280f;
            c.FlowSidebarRight.Value = false;
            c.FlowShowPills.Value = true;
            c.FlowShowIcons.Value = true;
            c.FlowShowCounts.Value = true;
            c.FlowShowShortcuts.Value = true;
            c.FlowCategoryColors.Value = false;
            c.FlowWidth.Value = RefW;
            c.FlowHeight.Value = RefH;
            c.FlowBeamStyle.Value = 0;
            c.FlowBeamWidth.Value = 1f;
            c.FlowDotSize.Value = 1f;
            c.FlowPcDot.Value = false;
        }

        // ---- classes: saved sets of mods, switched on/off together ----
        private sealed class ModClass
        {
            public string Name;
            public readonly List<string> Mods = new List<string>();
        }

        private const int MaxClasses = 8;

        private static string Safe(string text) { return (text ?? string.Empty).Replace(";", "").Replace("=", "").Replace("|", "").Trim(); }

        private List<ModClass> LoadClasses()
        {
            var list = new List<ModClass>();
            string raw = _config != null ? _config.FlowClasses.Value : null;
            if (string.IsNullOrEmpty(raw)) return list;
            foreach (string part in raw.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                var mc = new ModClass { Name = part.Substring(0, eq).Trim() };
                foreach (string m in part.Substring(eq + 1).Split('|'))
                    if (!string.IsNullOrWhiteSpace(m)) mc.Mods.Add(m.Trim());
                if (mc.Name.Length > 0) list.Add(mc);
            }
            return list;
        }

        private void SaveClasses(List<ModClass> list)
        {
            var sb = new StringBuilder();
            foreach (ModClass mc in list)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(Safe(mc.Name)).Append('=');
                for (int i = 0; i < mc.Mods.Count; i++) { if (i > 0) sb.Append('|'); sb.Append(Safe(mc.Mods[i])); }
            }
            _config.FlowClasses.Value = sb.ToString();
            _dirty = true;
        }

        private static Mod FindMod(string name)
        {
            foreach (Mod m in ModRegistry.DiscoveredMods)
                if (m != null && Safe(m.Name) == name) return m;
            return null;
        }

        /// <summary>How many of the class's mods are on; total = how many still exist.</summary>
        private static int ClassOn(ModClass mc, out int total)
        {
            int on = 0; total = 0;
            foreach (string n in mc.Mods)
            {
                Mod m = FindMod(n);
                if (m == null) continue;
                total++;
                if (m.Enabled) on++;
            }
            return on;
        }

        /// <summary>All on => turn the class off; otherwise turn every mod in it on.</summary>
        private void ToggleClass(ModClass mc)
        {
            int on = ClassOn(mc, out int total);
            bool turnOn = on < total;
            foreach (string n in mc.Mods)
            {
                Mod m = FindMod(n);
                if (m != null && m.Enabled != turnOn) ModRegistry.SetEffect(m, turnOn);
            }
            _dirty = true;
        }

        /// <summary>Saves the mods that are on now as a class, named after their main category.</summary>
        private void SaveCurrentAsClass()
        {
            List<ModClass> list = LoadClasses();
            if (list.Count >= MaxClasses) return;
            var mc = new ModClass();
            var tally = new Dictionary<string, int>();
            foreach (Mod m in ModRegistry.DiscoveredMods)
            {
                if (m == null || !m.Enabled) continue;
                mc.Mods.Add(Safe(m.Name));
                string tab = TabNameOf(m);
                tally[tab] = (tally.TryGetValue(tab, out int n) ? n : 0) + 1;
            }
            if (mc.Mods.Count == 0) return;
            string best = "Custom"; int bestN = 0;
            foreach (KeyValuePair<string, int> kv in tally) if (kv.Value > bestN) { best = kv.Key; bestN = kv.Value; }
            string baseName = best + " class", name = baseName;
            for (int k = 2; list.Exists(x => x.Name == name); k++) name = baseName + " " + k;
            mc.Name = name;
            list.Add(mc);
            SaveClasses(list);
        }

        private void DeleteClass(int index)
        {
            List<ModClass> list = LoadClasses();
            if (index < 0 || index >= list.Count) return;
            list.RemoveAt(index);
            SaveClasses(list);
        }

        // ---- profile ----
        private void BuildProfile()
        {
            EspPreview.Target = 0;
            _image = () => EspPreview.Texture;

            string name = Photon.Pun.PhotonNetwork.LocalPlayer != null && !string.IsNullOrEmpty(Photon.Pun.PhotonNetwork.LocalPlayer.NickName)
                ? Photon.Pun.PhotonNetwork.LocalPlayer.NickName
                : (VRRig.LocalRig != null && !string.IsNullOrEmpty(VRRig.LocalRig.playerNameVisible) ? VRRig.LocalRig.playerNameVisible : "You");
            _entries.Add(new Entry { Header = true, Label = "Profile" });
            _entries.Add(new Entry { Label = "Name", Tag = name, TagKind = 3 });

            _entries.Add(new Entry { Header = true, Label = "Colour" });
            _entries.Add(ColorChannel("Red", 0));
            _entries.Add(ColorChannel("Green", 1));
            _entries.Add(ColorChannel("Blue", 2));

            _entries.Add(new Entry { Header = true, Label = "Session" });
            DateTime now = DateTime.Now;
            _entries.Add(new Entry { Label = "Time", Tag = now.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture), TagKind = 3 });
            _entries.Add(new Entry { Label = "Date", Tag = now.ToString("ddd, MMM d", System.Globalization.CultureInfo.InvariantCulture), TagKind = 3 });
            NetworkSystem net = NetworkSystem.Instance;
            bool inRoom = net != null && net.InRoom;
            _entries.Add(new Entry { Label = "Room", Tag = inRoom ? FunActions.RoomName() : "Offline", TagKind = 3 });
            if (inRoom)
            {
                int max = Photon.Pun.PhotonNetwork.CurrentRoom != null ? Photon.Pun.PhotonNetwork.CurrentRoom.MaxPlayers : 0;
                _entries.Add(new Entry { Label = "Players", Tag = max > 0 ? net.RoomPlayerCount + "/" + max : net.RoomPlayerCount.ToString(), TagKind = 3 });
            }
        }

        private Entry ColorChannel(string label, int ch)
        {
            int pct = Mathf.RoundToInt(Channel(ch) * 100f);
            return new Entry
            {
                Label = label, Tag = pct + "%", TagKind = 3,
                Dec = () => SetChannel(ch, Channel(ch) - 0.05f),
                Inc = () => SetChannel(ch, Channel(ch) + 0.05f),
                Slider = new SliderInfo { Min = 0f, Max = 1f, Get = () => Channel(ch), Set = v => SetChannel(ch, v) }
            };
        }

        private Color ShownColor()
        {
            if (Time.unscaledTime < _colorHoldUntil) return _pendingColor;
            return VRRig.LocalRig != null ? VRRig.LocalRig.playerColor : Color.gray;
        }

        private float Channel(int ch)
        {
            Color c = ShownColor();
            return ch == 0 ? c.r : ch == 1 ? c.g : c.b;
        }

        private void SetChannel(int ch, float v)
        {
            Color c = ShownColor();
            v = Mathf.Clamp01(v);
            if (ch == 0) c.r = v; else if (ch == 1) c.g = v; else c.b = v;
            _pendingColor = c;
            _colorDirty = true;
            _colorHoldUntil = Time.unscaledTime + 1f;   // show our value until the game catches up
            _dirty = true;
        }

        private void FlushColor()
        {
            if (!_colorDirty || Time.unscaledTime < _nextColorSend) return;
            _nextColorSend = Time.unscaledTime + 0.2f;
            _colorDirty = false;
            Color c = _pendingColor;
            try { if (GorillaNetworking.GorillaComputer.instance != null) GorillaNetworking.GorillaComputer.instance.UpdateColor(c.r, c.g, c.b); }
            catch (Exception e) { Plugin.Log?.LogWarning("Flow colour: " + e.Message); }
        }

        // -----------------------------------------------------------------
        // View
        // -----------------------------------------------------------------
        private void Refresh()
        {
            if (!_dirty && Time.unscaledTime < _nextCheck) return;
            // At most ~20 rebuilds a second: dragging a slider marks the view
            // dirty every frame, and a full rebuild each frame causes hitching.
            if (Time.unscaledTime - _lastBuild < 0.05f) return;
            _nextCheck = Time.unscaledTime + 0.25f;

            ReadStyle();
            SyncTab();
            List<string> subTabs = SubTabs();
            if (_sub >= subTabs.Count) _sub = 0;
            BuildEntries(subTabs);

            NetworkSystem net = NetworkSystem.Instance;
            bool inRoom = net != null && net.InRoom;
            var sb = new StringBuilder(256);
            sb.Append(_nav).Append('|').Append(_tab).Append('|').Append(_sub)
              .Append('|').Append(_query).Append('|').Append(ModRegistry.EnabledCount)
              .Append('|').Append(_settingsMod != null ? _settingsMod.Name : "")
              .Append('|').Append(_edit != null ? _edit.Title + "=" + _edit.Text + (_edit.Shift ? "^" : "") : "")
              .Append('|').Append(_config != null ? _config.FlowAccent.Value : 0)
              .Append('|').Append(inRoom).Append('|').Append(inRoom ? net.RoomPlayerCount : 0)
              .Append('|').Append(DateTime.Now.Minute);
            for (int i = 0; i < subTabs.Count; i++) sb.Append('|').Append(subTabs[i]);
            for (int i = 0; i < _entries.Count; i++) sb.Append('|').Append(_entries[i].Label).Append(_entries[i].Tag);
            string sig = sb.ToString();
            if (!_dirty && sig == _signature) return;
            _signature = sig; _dirty = false;
            _lastBuild = Time.unscaledTime;

            BuildSidebar(subTabs);
            BuildHeader(subTabs);
            BuildContent();
        }

        private void ClearChildren(RectTransform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--) Destroy(root.GetChild(i).gameObject);
        }

        private static float TextWidth(TextMeshProUGUI label)
        {
            if (label == null) return 0f;
            try { return label.GetPreferredValues(label.text).x; }
            catch { return label.text.Length * label.fontSize * 0.55f; }
        }

        private static void SetRect(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
        }

        private Image Icon(RectTransform root, string name, string icon, float x, float y, float size, Color color)
        {
            RectTransform r = NonsenseUI.TopLeft(name, root, x, y, size, size);
            return NonsenseUI.Image(r, FlowIcons.Get(icon), color, Image.Type.Simple);
        }

        // ---- sidebar ----
        private void BuildSidebar(List<string> subTabs)
        {
            _sideHits.Clear();
            ClearChildren(_sideRoot);

            float x = 14f, w = SideW - 28f, y = 16f;
            int[] f = FeatureIdx;
            int[] perTab = EnabledPerTab();
            NetworkSystem net = NetworkSystem.Instance;
            int players = net != null && net.InRoom ? net.RoomPlayerCount : -1;
            bool showSubs = UsesTabPage && subTabs.Count > 1;

            Section("NOW", x, ref y);
            NavRow(0, NowItems[0], ModRegistry.EnabledCount, null, x, w, ref y);
            NavRow(1, NowItems[1], -1, null, x, w, ref y);
            NavRow(2, NowItems[2], players, null, x, w, ref y);
            if (showSubs && NavKind(_nav) == 2) SubRows(subTabs, null, x, w, ref y);

            y += 10f;
            Section("FEATURES", x, ref y);
            for (int k = 0; k < f.Length; k++)
            {
                int nav = FeatureStart + k;
                string tab = SimpleTabs.Tabs[f[k]].Name;
                NavRow(nav, tab, perTab[f[k]], tab, x, w, ref y);
                if (showSubs && nav == _nav) SubRows(subTabs, tab, x, w, ref y);
            }

            y += 10f;
            NavRow(ProfileNav, "Profile", -1, null, x, w, ref y);
            _sideH = y + 16f;
        }

        private void Section(string text, float x, ref float y)
        {
            Lbl(_sideRoot, "Sec" + text, text, 13f, FaintCol, x + 10f, y, 200f, 26f, TextAlignmentOptions.Left, true);
            y += 30f;
        }

        private void NavRow(int nav, string label, int count, string tab, float x, float w, ref float y)
        {
            float h = Mathf.Round(48f * _density);
            bool sel = nav == _nav;
            bool tinted = _catColors && tab != null;
            Color tint = TintFor(tab);
            RectTransform row = NonsenseUI.TopLeft("Nav" + nav, _sideRoot, x, y, w, h);
            Image bg = NonsenseUI.Image(row, Rnd(10), sel ? SelFill : Clear);
            float tx = x + 16f;
            if (_showIcons)
            {
                Icon(_sideRoot, "NavI" + nav, FlowIcons.ForTab(label), x + 13f, y + (h - 20f) / 2f, 20f, tinted ? tint : (sel ? TextCol : DimCol));
                tx = x + 45f;
            }
            bool counted = _showCounts && count > 0;
            Lbl(_sideRoot, "NavT" + nav, label, 17f, sel ? TextCol : SoftText, tx, y, x + w - (counted ? 58f : 10f) - tx, h, TextAlignmentOptions.Left, sel);
            if (counted)
                Lbl(_sideRoot, "NavC" + nav, count.ToString(), 15f, sel || tinted ? tint : FaintCol, x + w - 60f, y, 46f, h, TextAlignmentOptions.Right, true);

            int captured = nav;
            _sideHits.Add(new Hit { X = SideX + x, Y = HeaderH + y, Bw = w, Bh = h, Layer = 2, Click = () => SelectNav(captured), Highlight = bg, Base = sel ? SelFill : Clear, Over = sel ? SelFill : Hover });
            y += h + 4f;
        }

        private void SubRows(List<string> subTabs, string tab, float x, float w, ref float y)
        {
            float h = Mathf.Round(38f * _density);
            Color tint = TintFor(tab);
            for (int i = 0; i < subTabs.Count; i++)
            {
                bool sel = i == _sub;
                float sx = x + 14f, sw = w - 14f;
                RectTransform row = NonsenseUI.TopLeft("Sub" + i, _sideRoot, sx, y, sw, h);
                Image bg = NonsenseUI.Image(row, Rnd(9), sel ? SubSel : Clear);
                RectTransform dot = NonsenseUI.TopLeft("SubD" + i, _sideRoot, sx + 14f, y + h / 2f - 3f, 6f, 6f);
                NonsenseUI.Image(dot, NonsenseSprites.Circle(), tint, Image.Type.Simple);
                int count = _showCounts ? GroupSize(subTabs[i]) : 0;
                Lbl(_sideRoot, "SubT" + i, PageLines.Clean(subTabs[i]), 15f, sel ? TextCol : DimCol, sx + 30f, y, sw - (count > 0 ? 84f : 36f), h, TextAlignmentOptions.Left, sel);
                if (count > 0)
                    Lbl(_sideRoot, "SubC" + i, count.ToString(), 14f, sel ? tint : FaintCol, sx + sw - 56f, y, 42f, h, TextAlignmentOptions.Right, sel);
                int captured = i;
                _sideHits.Add(new Hit { X = SideX + sx, Y = HeaderH + y, Bw = sw, Bh = h, Layer = 2, Click = () => SelectSub(captured), Highlight = bg, Base = sel ? SubSel : Clear, Over = sel ? SubSel : Hover });
                y += h + 2f;
            }
            y += 4f;
        }

        /// <summary>
        /// Mods that are on, per SimpleTabs tab. A tab merges several categories
        /// (Movement = Movement + Flight, Client = Tools + Desktop + Performance),
        /// so map each mod's category to its tab rather than comparing names.
        /// </summary>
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

        // ---- header ----
        private void BuildHeader(List<string> subTabs)
        {
            _hits.Clear();   // header + content hits are rebuilt together (header first, content appends)
            ClearChildren(_headerRoot);

            float cy = HeaderH / 2f;
            float x = Pad;

            // Wordmark: one label, two colours.
            string brand = MenuBrand.Name;
            int cut = brand.IndexOf(' ');
            if (cut <= 0) cut = Mathf.Min(3, brand.Length);
            string mark = "<color=#" + ColorUtility.ToHtmlStringRGB(Accent) + ">" + brand.Substring(0, cut) + "</color>" + brand.Substring(cut);
            TextMeshProUGUI markLabel = Lbl(_headerRoot, "Mark", mark, 27f, TextCol, x, cy - 20f, 200f, 40f, TextAlignmentOptions.Left, true);
            float mw = Mathf.Min(200f, TextWidth(markLabel) + 2f);
            SetRect(markLabel.rectTransform, x, cy - 20f, mw, 40f);
            x += mw + 24f;

            // Page icon + name, then "/ Sub-tab" in a softer tone.
            if (_showIcons)
            {
                Icon(_headerRoot, "PageI", FlowIcons.ForTab(NavName(_nav)), x, cy - 10f, 20f, TextCol);
                x += 30f;
            }
            // Room left for the breadcrumb once the pills and buttons are placed.
            float cluster = (_showPills ? 330f : 0f) + (_screen ? 3f : 4f) * 48f + 20f;
            float avail = Mathf.Max(80f, W - Pad - cluster - x);
            TextMeshProUGUI title = Lbl(_headerRoot, "Crumb", NavName(_nav), 20f, TextCol, x, cy - 18f, 220f, 36f, TextAlignmentOptions.Left, true);
            float tw = Mathf.Min(TextWidth(title) + 2f, avail * 0.55f);
            SetRect(title.rectTransform, x, cy - 18f, tw, 36f);
            x += tw;
            if (UsesTabPage && subTabs.Count > 1)
            {
                string sub = "/ " + PageLines.Clean(subTabs[Mathf.Clamp(_sub, 0, subTabs.Count - 1)]);
                TextMeshProUGUI crumb = Lbl(_headerRoot, "Crumb2", sub, 20f, SoftText, x + 8f, cy - 18f, 200f, 36f, TextAlignmentOptions.Left, true);
                float sw = Mathf.Min(TextWidth(crumb) + 2f, Mathf.Max(40f, avail - tw - 8f));
                SetRect(crumb.rectTransform, x + 8f, cy - 18f, sw, 36f);
                x += 8f + sw;
            }
            x += 18f;

            // Status pills: mods on, FPS, room.
            const float ph = 36f;
            float py = cy - ph / 2f;
            _fpsLabel = null; _roomLabel = null;
            if (_showPills)
            {
                x += Pill("On", x, py, ph, ModRegistry.EnabledCount + " on", AccentSoft, Accent, true, 0f, out _) + 8f;
                x += Pill("Fps", x, py, ph, FpsText(), Raised, DimCol, false, 100f, out _fpsLabel) + 8f;
                x += Pill("Inst", x, py, ph, RoomText(), RaisedHi, TextCol, true, 0f, out _roomLabel) + 14f;
            }

            // Square icon buttons.
            const float b = 40f;
            float by = cy - b / 2f;
            if (!_screen)
            {
                SquareBtn("Hand", "hand", x, by, b, ToggleHandheld, RaisedHi, _config != null && _config.FlowHandheld.Value);
                x += b + 8f;
            }
            SquareBtn("More", "dots", x, by, b, OpenFlowSettings, RaisedHi); x += b + 8f;
            SquareBtn("Recenter", "target", x, by, b, Recenter, RaisedHi); x += b + 8f;
            SquareBtn("Close", "close", x, by, b, () => SetOpen(false), AccentHi);

            RectTransform div = NonsenseUI.TopLeft("HDiv", _headerRoot, 0f, HeaderH - 1f, W, 1f);
            NonsenseUI.Image(div, NonsenseSprites.White(), Divider, Image.Type.Simple);
        }

        /// <summary>A rounded status pill; returns its width.</summary>
        private float Pill(string name, float x, float y, float h, string text, Color bg, Color fg, bool bold, float fixedW, out TextMeshProUGUI label)
        {
            RectTransform r = NonsenseUI.TopLeft(name, _headerRoot, x, y, 10f, h);
            NonsenseUI.Image(r, Rnd(8), bg);
            label = Lbl(_headerRoot, name + "T", text, 15f, fg, x, y, 10f, h, TextAlignmentOptions.Center, bold);
            float w = fixedW > 0f ? fixedW : Mathf.Clamp(TextWidth(label) + 28f, 56f, 170f);
            SetRect(r, x, y, w, h);
            SetRect(label.rectTransform, x + 6f, y, w - 12f, h);
            return w;
        }

        private void SquareBtn(string name, string icon, float x, float y, float d, Action click, Color over, bool active = false)
        {
            RectTransform r = NonsenseUI.TopLeft(name, _headerRoot, x, y, d, d);
            Color baseCol = active ? AccentSoft : Raised;
            Image img = NonsenseUI.Image(r, Rnd(8), baseCol);
            Icon(_headerRoot, name + "I", icon, x + (d - 18f) / 2f, y + (d - 18f) / 2f, 18f, active ? Accent : SoftText);
            _hits.Add(new Hit { X = x, Y = y, Bw = d, Bh = d, Click = click, Highlight = img, Base = baseCol, Over = active ? AccentHi : over });
        }

        private string FpsText() { return Mathf.RoundToInt(_fpsSmooth) + " fps"; }

        private static string RoomText()
        {
            NetworkSystem net = NetworkSystem.Instance;
            if (net == null || !net.InRoom) return "Offline";
            string name = FunActions.RoomName();
            return string.IsNullOrEmpty(name) ? "In room" : name;
        }

        /// <summary>FPS and room pills tick twice a second without rebuilding the UI.</summary>
        private void UpdateStats()
        {
            FlushColor();
            float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            _fpsSmooth = Mathf.Lerp(_fpsSmooth, 1f / dt, 0.1f);
            if (Time.unscaledTime < _nextStats) return;
            _nextStats = Time.unscaledTime + 0.5f;
            if (_fpsLabel != null) _fpsLabel.text = FpsText();
            if (_roomLabel != null) _roomLabel.text = RoomText();
        }

        /// <summary>Header "more" button: jump to Settings, whose first sub-tab is Flow's own.</summary>
        private void OpenFlowSettings()
        {
            int nav = NavOfTab("Settings");
            if (nav < 0) return;
            _nav = nav; _sub = 0; ResetScroll(); _dirty = true;
        }

        /// <summary>PC: back to the screen centre. VR: back in front of you.</summary>
        private void Recenter()
        {
            if (_screen)
            {
                _screenPos = Vector2.zero;
                if (_panel != null) _panel.anchoredPosition = Vector2.zero;
            }
            else
            {
                if (_config != null) _config.FlowSavedPose.Value = "";
                _grabbing = false; _laserMoving = false;
                Place();
            }
        }

        // ---- content ----
        private void AddHit(float x, float y, float w, float h, Action click, Image highlight, Color baseCol, Color over)
        {
            _hits.Add(new Hit { X = ContentX + x, Y = HeaderH + y, Bw = w, Bh = h, Layer = 1, Click = click, Highlight = highlight, Base = baseCol, Over = over, Entry = _curEntry });
        }

        private void BuildContent()
        {
            _hover = null;
            ClearChildren(_contentRoot);

            float x = Pad, y = 22f;
            float cw = W - SideW - Pad * 2f;
            int kind = NavKind(_nav);

            if (_edit != null) { BuildTextEditor(x, y, cw); return; }

            Lbl(_contentRoot, "Title", NavName(_nav), 30f, TextCol, x, y, cw, 42f, TextAlignmentOptions.Left, true);
            y += 58f;

            if (kind == 1)
            {
                RectTransform field = NonsenseUI.TopLeft("Field", _contentRoot, x, y, cw, 50f);
                NonsenseUI.Image(field, Rnd(10), Card);
                NonsenseUI.Outline(NonsenseUI.TopLeft("FieldO", _contentRoot, x, y, cw, 50f), CardLine, Mathf.Max(1, Mathf.RoundToInt(10f * _round)), 1);
                Icon(_contentRoot, "FieldI", "search", x + 16f, y + 15f, 20f, FaintCol);
                bool empty = string.IsNullOrEmpty(_query);
                string shown = empty ? "Search features..." : _query + "<color=#" + ColorUtility.ToHtmlStringRGB(Accent) + ">|</color>";
                Lbl(_contentRoot, "FieldT", shown, 17f, empty ? FaintCol : TextCol, x + 46f, y, cw - 62f, 50f, TextAlignmentOptions.Left);
                y += 64f;
                SearchKeys(x, ref y, cw);
                if (empty)
                {
                    Lbl(_contentRoot, "Hint", _screen ? "Type on your keyboard (or press the keys above) to search every tab." : "Press the keys above to search every tab.", 16f, DimCol, x + 4f, y, cw, 30f);
                    _contentH = y + 50f;
                    return;
                }
                if (_entries.Count == 0)
                {
                    Lbl(_contentRoot, "Hint", "No matches for \"" + _query.Trim() + "\"", 16f, DimCol, x + 4f, y, cw, 30f);
                    _contentH = y + 50f;
                    return;
                }
            }

            if (kind == 0)
            {
                BuildQuickCards(x, ref y, cw);
                _contentH = y + 10f;
                return;
            }

            // Profile: the rig preview sits to the right of the cards.
            bool rig = kind == 4 && _image != null;
            float rigW = cw >= 900f ? 300f : 230f;
            float rowsW = rig ? cw - rigW - 20f : cw;
            ShowRig(rig, x + cw - rigW, y, rigW / 300f);

            if (_entries.Count == 0)
                Lbl(_contentRoot, "Empty", "Nothing here", 17f, DimCol, x + 4f, y, 400f, 40f);

            // Cards, like the reference: "• Title  value · value · value  v".
            // Tap a card's title row to fold it away. Rows sit indented on a guide line.
            int i = 0, card = 0;
            const float headH = 54f;
            while (i < _entries.Count)
            {
                string cardTitle = null;
                if (_entries[i].Header) { cardTitle = _entries[i].Label; i++; }
                int start = i;
                while (i < _entries.Count && !_entries[i].Header) i++;
                if (start == i) continue;   // a header with nothing under it

                string key = _nav + "|" + _sub + "|" + cardTitle;
                bool collapsed = cardTitle != null && _collapsed.Contains(key);
                float top = cardTitle != null ? headH : 10f;
                float ch = top + 8f;
                if (collapsed) ch = headH;
                else for (int k = start; k < i; k++) ch += RowHeight(_entries[k]);

                RectTransform cardRect = NonsenseUI.TopLeft("Card" + card, _contentRoot, x, y, rowsW, ch);
                NonsenseUI.Image(cardRect, Rnd(14), Card);
                NonsenseUI.Outline(NonsenseUI.TopLeft("CardO" + card, _contentRoot, x, y, rowsW, ch), CardLine, Mathf.Max(1, Mathf.RoundToInt(14f * _round)), 1);

                if (cardTitle != null)
                {
                    RectTransform head = NonsenseUI.TopLeft("CardH" + card, _contentRoot, x + 4f, y + 4f, rowsW - 8f, headH - 8f);
                    Image headBg = NonsenseUI.Image(head, Rnd(11), Clear);
                    RectTransform dot = NonsenseUI.TopLeft("CardD" + card, _contentRoot, x + 20f, y + headH / 2f - 4f, 8f, 8f);
                    NonsenseUI.Image(dot, NonsenseSprites.Circle(), Accent, Image.Type.Simple);
                    TextMeshProUGUI t = Lbl(_contentRoot, "CardT" + card, cardTitle, 17f, TextCol, x + 36f, y, 300f, headH, TextAlignmentOptions.Left, true);
                    float titleW = Mathf.Min(TextWidth(t) + 2f, rowsW * 0.45f);
                    SetRect(t.rectTransform, x + 36f, y, titleW, headH);
                    string summary = Summary(start, i);
                    if (summary.Length > 0)
                        Lbl(_contentRoot, "CardS" + card, summary, 15f, DimCol, x + 36f + titleW + 12f, y, rowsW - titleW - 100f, headH, TextAlignmentOptions.Left);
                    RectTransform chev = NonsenseUI.TopLeft("CardC" + card, _contentRoot, x + rowsW - 36f, y + headH / 2f - 9f, 18f, 18f);
                    if (collapsed) chev.localEulerAngles = new Vector3(0f, 0f, 90f);   // points right when folded
                    NonsenseUI.Image(chev, FlowIcons.Get("chevron"), DimCol, Image.Type.Simple);
                    string captured = key;
                    AddHit(x, y, rowsW, headH, () => { if (!_collapsed.Remove(captured)) _collapsed.Add(captured); }, headBg, Clear, Hover);
                }

                if (!collapsed)
                {
                    float ry = y + top;
                    float rx = x + 8f, rw = rowsW - 16f;
                    if (cardTitle != null)
                    {
                        // nested look: guide line on the left, rows indented
                        RectTransform guide = NonsenseUI.TopLeft("CardG" + card, _contentRoot, x + 23f, ry + 4f, 1f, ch - top - 18f);
                        NonsenseUI.Image(guide, NonsenseSprites.White(), Divider, Image.Type.Simple);
                        rx = x + 30f; rw = rowsW - 38f;
                    }
                    for (int k = start; k < i; k++)
                    {
                        float rh = RowHeight(_entries[k]);
                        BuildRow(_entries[k], k, rx, ry, rw, rh);
                        ry += rh;
                    }
                }
                y += ch + 14f;
                card++;
            }
            if (rig) y = Mathf.Max(y, 80f + 340f * rigW / 300f + 14f);
            _contentH = y + 10f;
        }

        /// <summary>"Avatar · Trust Rank · World Items": the card's current choices and what's on.</summary>
        private string Summary(int start, int end)
        {
            var parts = new List<string>();
            for (int k = start; k < end && parts.Count < 4; k++)
            {
                Entry e = _entries[k];
                if (e.Choice != null && e.Choice.Options != null && e.Choice.Options.Length > 0)
                    parts.Add(PageLines.Clean(e.Choice.Options[e.Choice.Current]));
                else if (e.TagKind == 1)
                    parts.Add(e.Label);
            }
            return string.Join(" · ", parts.ToArray());
        }

        private static bool IsSegment(Entry e)
        {
            return e.Choice != null && e.Choice.Options != null && e.Choice.Options.Length >= 2 && e.Choice.Options.Length <= 6;
        }

        private float RowHeight(Entry e)
        {
            return Mathf.Round((e != null && IsSegment(e) ? 96f : 52f) * _density);
        }

        private void BuildRow(Entry e, int i, float x, float y, float w, float h)
        {
            _curEntry = e;
            try { BuildRowInner(e, i, x, y, w, h); }
            finally { _curEntry = null; }
        }

        private void BuildRowInner(Entry e, int i, float x, float y, float w, float h)
        {
            bool interactive = e.Click != null || e.Dec != null || e.Slider != null || IsSegment(e);
            RectTransform row = NonsenseUI.TopLeft("Row" + i, _contentRoot, x, y + 2f, w, h - 4f);
            Image bg = NonsenseUI.Image(row, Rnd(10), Clear);

            // Segmented control: label on its own line, full-width bar beneath it.
            if (IsSegment(e))
            {
                float barH = Mathf.Round(42f * _density);
                float barY = y + h - barH - 8f;
                Lbl(_contentRoot, "L" + i, e.Label, 17f, TextCol, x + 12f, y + 2f, w - 24f, barY - y - 2f, TextAlignmentOptions.Left, false);
                BuildSegmented(e, i, x + 10f, barY, w - 20f, barH);
                return;
            }

            Lbl(_contentRoot, "L" + i, e.Label, 17f, interactive ? TextCol : DimCol, x + 12f, y, e.Slider != null ? w * 0.34f - 16f : w - 220f, h, TextAlignmentOptions.Left);

            if (e.Slider != null) { BuildSlider(e, i, x, y, w, h); return; }

            if (e.Dec != null && e.Inc != null)
            {
                float bx = x + w - 168f;
                Mini("Dec" + i, bx, y + (h - 30f) / 2f, "−", e.Dec);
                Lbl(_contentRoot, "V" + i, e.Tag ?? "", 16f, TextCol, bx + 34f, y, 92f, h, TextAlignmentOptions.Center, true);
                Mini("Inc" + i, bx + 130f, y + (h - 30f) / 2f, "+", e.Inc);
                if (e.Click != null) AddHit(x, y, w - 180f, h, e.Click, bg, Clear, Hover);
            }
            else if (e.TagKind == 1 || e.TagKind == 2)
            {
                Switch("T" + i, x + w - 64f, y + (h - 28f) / 2f, e.TagKind == 1);
                GearFor(e, i, x + w - 64f - 44f, y, h);
                if (e.Click != null) AddHit(x, y, w, h, e.Click, bg, Clear, Hover);
            }
            else
            {
                bool click = e.Click != null;
                if (click && e.TagKind == 4) GearFor(e, i, x + w - 30f - 44f, y, h);
                if (!string.IsNullOrEmpty(e.Tag))
                    Lbl(_contentRoot, "T" + i, e.Tag, 16f, click ? Accent : DimCol, x + w - (click ? 330f : 312f), y, 300f, h, TextAlignmentOptions.Right);
                if (click)
                {
                    RectTransform chev = NonsenseUI.TopLeft("Chev" + i, _contentRoot, x + w - 30f, y + (h - 18f) / 2f, 18f, 18f);
                    chev.localEulerAngles = new Vector3(0f, 0f, 90f);   // the down chevron, turned to point right
                    NonsenseUI.Image(chev, FlowIcons.Get("chevron"), FaintCol, Image.Type.Simple);
                    AddHit(x, y, w, h, e.Click, bg, Clear, Hover);
                }
            }
        }

        /// <summary>A gear button on a mod's row that opens its settings (only mods that have some).</summary>
        private void GearFor(Entry e, int i, float x, float y, float h)
        {
            if (_settingsMod != null || e == null || string.IsNullOrEmpty(e.Label)) return;
            Mod mod = ModRegistry.Find(e.Label);
            if (mod == null || !mod.HasSettings) return;
            Mini("Gear" + i, x, y + (h - 30f) / 2f, null, () => OpenModSettings(mod), "gear");
        }

        private void BuildSlider(Entry e, int i, float x, float y, float w, float h)
        {
            SliderInfo si = e.Slider;
            float valueW = 76f;
            float valueX = x + w - valueW - 10f;
            float minusX = x + w * 0.34f;
            float plusX = valueX - 10f - 30f;
            float trackX = minusX + 30f + 14f;
            float trackW = Mathf.Max(48f, plusX - 14f - trackX);
            float cy = y + h * 0.5f;

            if (e.Dec != null) Mini("Dec" + i, minusX, cy - 15f, "−", e.Dec);
            if (e.Inc != null) Mini("Inc" + i, plusX, cy - 15f, "+", e.Inc);

            const float th = 5f;
            RectTransform back = NonsenseUI.TopLeft("STk" + i, _contentRoot, trackX, cy - th / 2f, trackW, th);
            NonsenseUI.Image(back, Cap(th), OffTrack);
            float frac = si.Frac();
            RectTransform fill = NonsenseUI.TopLeft("SFl" + i, _contentRoot, trackX, cy - th / 2f, Mathf.Max(th, trackW * frac), th);
            NonsenseUI.Image(fill, Cap(th), Accent);
            const float kd = 16f;
            float kx = trackX + Mathf.Clamp(trackW * frac, 0f, trackW) - kd / 2f;
            RectTransform knob = NonsenseUI.TopLeft("SKn" + i, _contentRoot, kx, cy - kd / 2f, kd, kd);
            NonsenseUI.Image(knob, NonsenseSprites.Circle(), Accent, Image.Type.Simple);

            Lbl(_contentRoot, "SVal" + i, e.Tag ?? "", 16f, TextCol, valueX, y, valueW, h, TextAlignmentOptions.Right, false);

            // Drag anywhere along the track to scrub (height is generous).
            _hits.Add(new Hit { X = ContentX + trackX, Y = HeaderH + (cy - 20f), Bw = trackW, Bh = 40f, Layer = 1, Scrub = f => si.SetFrac(f), Entry = _curEntry });
        }

        private void BuildSegmented(Entry e, int i, float x, float y, float w, float barH)
        {
            ChoiceInfo ci = e.Choice;
            string[] opts = ci.Options;
            int n = opts.Length;
            int cur = ci.Current;
            RectTransform bar = NonsenseUI.TopLeft("Seg" + i, _contentRoot, x, y, w, barH);
            NonsenseUI.Image(bar, Rnd(10), Well);
            float segW = w / n;
            for (int k = 0; k < n; k++)
            {
                bool sel = k == cur;
                float sx = x + k * segW;
                RectTransform segBg = NonsenseUI.TopLeft("SegB" + i + "_" + k, _contentRoot, sx + 3f, y + 3f, segW - 6f, barH - 6f);
                Image img = NonsenseUI.Image(segBg, Rnd(8), sel ? AccentSoft : Clear);
                TextMeshProUGUI t = Lbl(_contentRoot, "SegT" + i + "_" + k, PageLines.Clean(opts[k]), 15f, sel ? Accent : DimCol, sx, y, segW, barH, TextAlignmentOptions.Center, sel);
                if (ci.Colors != null && k < ci.Colors.Length)
                {
                    // swatch dot just left of the centred text
                    float textW = Mathf.Min(TextWidth(t), segW - 30f);
                    float dx = sx + segW / 2f + 7f - textW / 2f - 16f;   // text moves 7 right to centre dot + text
                    RectTransform dot = NonsenseUI.TopLeft("SegD" + i + "_" + k, _contentRoot, dx, y + barH / 2f - 5f, 10f, 10f);
                    NonsenseUI.Image(dot, NonsenseSprites.Circle(), ci.Colors[k], Image.Type.Simple);
                    SetRect(t.rectTransform, sx + 7f, y, segW, barH);
                }
                int idx = k;
                AddHit(sx, y, segW, barH, () => ci.Pick(idx), img, sel ? AccentSoft : Clear, sel ? AccentSoft : Hover);
            }
        }

        private void Switch(string name, float x, float y, bool on)
        {
            const float tw = 50f, th = 28f, kd = 22f;
            RectTransform track = NonsenseUI.TopLeft(name, _contentRoot, x, y, tw, th);
            NonsenseUI.Image(track, Cap(th), on ? Accent : OffTrack);
            float kx = on ? x + tw - kd - 3f : x + 3f;
            RectTransform knob = NonsenseUI.TopLeft(name + "K", _contentRoot, kx, y + 3f, kd, kd);
            NonsenseUI.Image(knob, NonsenseSprites.Circle(), on ? Color.white : Knob, Image.Type.Simple);
        }

        /// <summary>A text box being typed into: its name, the text, the keys, Cancel and Done.</summary>
        private void BuildTextEditor(float x, float y, float cw)
        {
            TextEdit edit = _edit;
            Lbl(_contentRoot, "Title", edit.Title, 30f, TextCol, x, y, cw, 42f, TextAlignmentOptions.Left, true);
            y += 58f;
            RectTransform field = NonsenseUI.TopLeft("Field", _contentRoot, x, y, cw, 56f);
            NonsenseUI.Image(field, Rnd(10), Card);
            NonsenseUI.Outline(NonsenseUI.TopLeft("FieldO", _contentRoot, x, y, cw, 56f), Accent, Mathf.Max(1, Mathf.RoundToInt(10f * _round)), 2);
            Lbl(_contentRoot, "FieldT", edit.Shown(ColorUtility.ToHtmlStringRGB(Accent)), 19f, edit.Empty ? FaintCol : TextCol, x + 16f, y, cw - 32f, 56f, TextAlignmentOptions.Left);
            y += 64f;
            Lbl(_contentRoot, "Count", (edit.Text ?? string.Empty).Length + " / " + edit.Max +
                (_screen ? "   ·   type on your keyboard, Enter = Done, Esc = Cancel" : "   ·   press the keys below"), 14f, DimCol, x + 4f, y, cw, 24f);
            y += 36f;
            KeyGrid(x, ref y, cw, TextEdit.Rows, edit, key => { if (_edit != null) { _edit.Press(key); _dirty = true; } });

            float half = (cw - 12f) / 2f;
            const float bh = 56f;
            RectTransform cancel = NonsenseUI.TopLeft("Cancel", _contentRoot, x, y, half, bh);
            Image ci = NonsenseUI.Image(cancel, Rnd(10), Raised);
            Lbl(_contentRoot, "CancelT", "Cancel", 18f, TextCol, x, y, half, bh, TextAlignmentOptions.Center, true);
            AddHit(x, y, half, bh, () => CloseText(false), ci, Raised, RaisedHi);
            RectTransform done = NonsenseUI.TopLeft("Done", _contentRoot, x + half + 12f, y, half, bh);
            Image di = NonsenseUI.Image(done, Rnd(10), Accent);
            Lbl(_contentRoot, "DoneT", "Done", 18f, Color.white, x + half + 12f, y, half, bh, TextAlignmentOptions.Center, true);
            AddHit(x + half + 12f, y, half, bh, () => CloseText(true), di, Accent, AccentSoft);
            _contentH = y + bh + 30f;
        }

        /// <summary>On-screen keys for searching (VR and PC).</summary>
        private void SearchKeys(float x, ref float y, float cw)
        {
            KeyGrid(x, ref y, cw, MenuSearch.KeyRows, null, key => { _query = MenuSearch.Press(_query, key); ResetScroll(); _dirty = true; });
        }

        /// <summary>An on-screen keyboard: the rows, then (Shift,) Space, Delete, Clear.</summary>
        private void KeyGrid(float x, ref float y, float cw, string[] rows, TextEdit edit, Action<string> press)
        {
            const float kh = 46f, gap = 6f;
            int most = 1;
            foreach (string row in rows) most = Mathf.Max(most, row.Length);
            float kw = (cw - gap * (most - 1)) / most;
            for (int r = 0; r < rows.Length; r++)
            {
                string row = rows[r];
                float rowW = row.Length * kw + (row.Length - 1) * gap;
                float kx = x + (cw - rowW) * 0.5f;
                for (int k = 0; k < row.Length; k++)
                {
                    string key = row[k].ToString();
                    KeyButton("K" + r + "_" + k, kx, y, kw, kh, edit != null ? edit.Label(row[k]) : key, key, Raised, press);
                    kx += kw + gap;
                }
                y += kh + gap;
            }
            if (edit != null)
            {
                float quarter = (cw - gap * 3f) / 4f;
                KeyButton("KSh", x, y, quarter, kh, "Shift", "SHIFT", edit.Shift ? Accent : Raised, press);
                KeyButton("KSp", x + quarter + gap, y, quarter, kh, "Space", "SPACE", Raised, press);
                KeyButton("KDel", x + 2f * (quarter + gap), y, quarter, kh, "Delete", "DEL", Raised, press);
                KeyButton("KClr", x + 3f * (quarter + gap), y, quarter, kh, "Clear", "CLEAR", AccentSoft, press);
            }
            else
            {
                float third = (cw - gap * 2f) / 3f;
                KeyButton("KSp", x, y, third, kh, "Space", "SPACE", Raised, press);
                KeyButton("KDel", x + third + gap, y, third, kh, "Delete", "DEL", Raised, press);
                KeyButton("KClr", x + 2f * (third + gap), y, third, kh, "Clear", "CLEAR", AccentSoft, press);
            }
            y += kh + 16f;
        }

        private void KeyButton(string name, float x, float y, float w, float h, string label, string key, Color fill, Action<string> press)
        {
            RectTransform r = NonsenseUI.TopLeft(name, _contentRoot, x, y, w, h);
            Image img = NonsenseUI.Image(r, Rnd(8), fill);
            Lbl(_contentRoot, name + "T", label, 17f, TextCol, x, y, w, h, TextAlignmentOptions.Center, true);
            AddHit(x, y, w, h, () => press(key), img, fill, RaisedHi);
        }

        private void Mini(string name, float x, float y, string glyph, Action click, string icon = null)
        {
            const float d = 30f;
            RectTransform r = NonsenseUI.TopLeft(name, _contentRoot, x, y, d, d);
            Image img = NonsenseUI.Image(r, NonsenseSprites.Circle(), Raised, Image.Type.Simple);
            if (icon != null) Icon(_contentRoot, name + "G", icon, x + 9f, y + 9f, 12f, SoftText);
            else Lbl(_contentRoot, name + "G", glyph, 18f, SoftText, x, y - 1f, d, d, TextAlignmentOptions.Center, true);
            AddHit(x, y, d, d, click, img, Raised, RaisedHi);
        }

        /// <summary>A card background + hairline outline; returns both so the height can be set later.</summary>
        private void CardFrame(string name, float x, float y, float w, float h, string title, out RectTransform fill, out RectTransform line)
        {
            fill = NonsenseUI.TopLeft(name, _contentRoot, x, y, w, h);
            NonsenseUI.Image(fill, Rnd(14), Card);
            line = NonsenseUI.TopLeft(name + "O", _contentRoot, x, y, w, h);
            NonsenseUI.Outline(line, CardLine, Mathf.Max(1, Mathf.RoundToInt(14f * _round)), 1);
            if (title != null)
                Lbl(_contentRoot, name + "T", title, 13f, FaintCol, x + 20f, y + 14f, w - 40f, 22f, TextAlignmentOptions.Left, true);
        }

        private void BuildQuickCards(float x, ref float y, float cw)
        {
            const float pad = 20f, gap = 8f;

            // ACTIVE NOW: every mod that is on, as a chip; tap a chip to turn it off.
            float lineH = Mathf.Round(30f * Mathf.Lerp(1f, _density, 0.5f));
            int radius = Mathf.Max(1, Mathf.FloorToInt(lineH * 0.5f * Mathf.Min(1f, _round)));
            float cardY = y;
            CardFrame("QCard", x, cardY, cw, 100f, "ACTIVE NOW", out RectTransform card, out RectTransform cardO);

            float left = x + pad, right = x + cw - pad;
            float cx = left, cy = cardY + 46f;
            int shown = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                if (e.TagKind != 1) continue;
                Color tint = TintFor(e.Tab);

                // Fill and outline share one corner radius, so their edges line up.
                RectTransform chip = NonsenseUI.TopLeft("Chip" + i, _contentRoot, 0f, 0f, 10f, lineH);
                Image img = NonsenseUI.Image(chip, NonsenseSprites.Rounded(radius), Soft(tint));
                RectTransform outline = NonsenseUI.TopLeft("ChipO" + i, _contentRoot, 0f, 0f, 10f, lineH);
                NonsenseUI.Outline(outline, LineOf(tint), radius, 1);
                TextMeshProUGUI label = Lbl(_contentRoot, "ChipT" + i, e.Label, 14f, ChipText(tint), 0f, 0f, 10f, lineH, TextAlignmentOptions.Left);
                Image cross = Icon(_contentRoot, "ChipX" + i, "close", 0f, 0f, 10f, tint);

                float textW = Mathf.Min(TextWidth(label) + 2f, right - left - 44f);
                float wch = 12f + textW + 8f + 10f + 11f;
                if (cx + wch > right && cx > left) { cx = left; cy += lineH + gap; }
                SetRect(chip, cx, cy, wch, lineH);
                SetRect(outline, cx, cy, wch, lineH);
                SetRect(label.rectTransform, cx + 12f, cy, textW, lineH);
                SetRect(cross.rectTransform, cx + 12f + textW + 8f, cy + (lineH - 10f) / 2f, 10f, 10f);
                _curEntry = e;
                AddHit(cx, cy, wch, lineH, e.Click, img, Soft(tint), Hi(tint));
                _curEntry = null;
                cx += wch + gap;
                shown++;
            }
            if (shown == 0)
                Lbl(_contentRoot, "QEmpty", "Nothing on. Turn mods on from the tabs on the left.", 15f, DimCol, left, cy, cw - pad * 2f, lineH, TextAlignmentOptions.Left);
            float cardH = cy + lineH + pad - cardY;
            SetRect(card, x, cardY, cw, cardH);
            SetRect(cardO, x, cardY, cw, cardH);
            y = cardY + cardH + 14f;

            // CLASSES: saved sets of mods; the switch turns the whole set on or off.
            List<ModClass> classes = LoadClasses();
            float rh = RowHeight(null);
            float ch = 44f + 8f + (classes.Count + 1) * rh;
            CardFrame("CCard", x, y, cw, ch, "CLASSES", out _, out _);
            float ry = y + 44f, rx = x + 8f, rw = cw - 16f;
            for (int k = 0; k < classes.Count; k++)
            {
                ModClass mc = classes[k];
                int on = ClassOn(mc, out int total);
                bool all = total > 0 && on == total;
                RectTransform row = NonsenseUI.TopLeft("Cls" + k, _contentRoot, rx, ry + 2f, rw, rh - 4f);
                Image bg = NonsenseUI.Image(row, Rnd(10), Clear);
                Lbl(_contentRoot, "ClsN" + k, mc.Name, 17f, TextCol, rx + 12f, ry, rw - 300f, rh, TextAlignmentOptions.Left);
                string state = total == 0 ? "mods missing" : on + " / " + total + " on";
                Lbl(_contentRoot, "ClsS" + k, state, 15f, all ? Accent : DimCol, rx + rw - 260f, ry, 140f, rh, TextAlignmentOptions.Right);
                Switch("ClsW" + k, rx + rw - 104f, ry + (rh - 28f) / 2f, all);
                ModClass captured = mc;
                AddHit(rx, ry, rw - 46f, rh, () => ToggleClass(captured), bg, Clear, Hover);
                int index = k;
                Mini("ClsD" + k, rx + rw - 40f, ry + (rh - 30f) / 2f, null, () => DeleteClass(index), "close");
                ry += rh;
            }
            bool full = classes.Count >= MaxClasses;
            var save = full
                ? new Entry { Label = "Class limit reached (" + MaxClasses + "). Delete one to save another.", TagKind = 0 }
                : new Entry { Label = "Save the mods that are on as a class", Tag = ModRegistry.EnabledCount > 0 ? ModRegistry.EnabledCount + " mods" : "turn some on first", TagKind = 4, Click = ModRegistry.EnabledCount > 0 ? (Action)SaveCurrentAsClass : null };
            BuildRow(save, 900, rx, ry, rw, rh);
            y += ch + 14f;

            if (!_showShortcuts) return;

            // SHORTCUTS
            var shortcuts = new List<Entry>
            {
                new Entry { Label = "Turn all mods off", TagKind = 4, Click = ModRegistry.DisableAll },
                new Entry { Label = "Flow settings", TagKind = 4, Click = OpenFlowSettings },
                new Entry { Label = "Save settings", TagKind = 4, Click = () => _menu.SaveAllSettings() },
            };
            float sh = 44f + 8f + shortcuts.Count * rh;
            CardFrame("SCard", x, y, cw, sh, "SHORTCUTS", out _, out _);
            ry = y + 44f;
            for (int k = 0; k < shortcuts.Count; k++)
            {
                BuildRow(shortcuts[k], 1000 + k, rx, ry, rw, rh);
                ry += rh;
            }
            y += sh + 14f;
        }

        private void ShowRig(bool show, float x, float y, float scale = 1f)
        {
            if (!show)
            {
                if (_rigRect != null && _rigRect.gameObject.activeSelf) _rigRect.gameObject.SetActive(false);
                return;
            }
            if (_rigRect == null)
            {
                _rigRect = NonsenseUI.TopLeft("Rig", _scrollRoot, x, y, 300f, 340f);
                _rigBg = NonsenseUI.Image(_rigRect, Rnd(14), Card);
                RectTransform edge = NonsenseUI.TopLeft("RigO", _rigRect, 0f, 0f, 300f, 340f);
                _rigEdge = NonsenseUI.Outline(edge, CardLine, 14, 1);
                Lbl(_rigRect, "RigT", "YOUR MONKE", 13f, FaintCol, 20f, 14f, 260f, 22f, TextAlignmentOptions.Left, true);
                RectTransform raw = NonsenseUI.TopLeft("RigTex", _rigRect, 12f, 44f, 276f, 284f);
                _rigImage = raw.gameObject.AddComponent<RawImage>();
                _rigImage.raycastTarget = false;
            }
            // follow the look settings (roundness, card colour)
            int r = Mathf.Max(1, Mathf.RoundToInt(14f * _round));
            _rigBg.sprite = NonsenseSprites.Rounded(r);
            _rigBg.color = Card;
            _rigEdge.sprite = NonsenseSprites.Outline(r, 1);
            _rigRect.anchoredPosition = new Vector2(x, -y);
            _rigRect.localScale = new Vector3(scale, scale, 1f);
            _rigRect.gameObject.SetActive(true);
            _rigRect.SetAsLastSibling();
        }

        private void UpdateRig()
        {
            if (_rigImage == null || _rigRect == null || !_rigRect.gameObject.activeInHierarchy) return;
            Texture tex = null;
            try { tex = _image != null ? _image() : null; } catch { tex = null; }
            if (tex != null) _rigImage.texture = tex;
            _rigImage.color = tex != null ? Color.white : new Color(1, 1, 1, 0);
        }

        // -----------------------------------------------------------------
        // Setup
        // -----------------------------------------------------------------
        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            var root = new GameObject("NonsenseFlowMenu");
            if (Plugin.Root != null) root.transform.SetParent(Plugin.Root.transform, false);
            _canvasRect = root.AddComponent<RectTransform>();
            _canvas = root.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 112;
            _scaler = root.AddComponent<CanvasScaler>();
            root.AddComponent<GraphicRaycaster>();
            _canvasRect.sizeDelta = new Vector2(W, H);

            _panel = NonsenseUI.Rect("Panel", _canvasRect);
            _panel.anchorMin = _panel.anchorMax = _panel.pivot = new Vector2(0.5f, 0.5f);
            _panel.sizeDelta = new Vector2(W, H);
            _panel.anchoredPosition = Vector2.zero;
            _group = _panel.gameObject.AddComponent<CanvasGroup>();

            RectTransform bg = NonsenseUI.TopLeft("Bg", _panel, 0f, 0f, W, H);
            _bgImg = NonsenseUI.Image(bg, NonsenseSprites.Rounded(22), Bg);
            NonsenseMenu.Mods.Visual.Shaders.GlassTarget.Mark(_bgImg, false);

            // Sidebar background: one image, square except its outer bottom corner.
            _sideRect = NonsenseUI.TopLeft("Side", _panel, 0f, HeaderH, 280f, H - HeaderH);
            _sideImg = NonsenseUI.Image(_sideRect, FlowIcons.BottomCorner(22, true), SideBg);
            _sideDivRect = NonsenseUI.TopLeft("SideDiv", _panel, 279f, HeaderH, 1f, H - HeaderH);
            NonsenseUI.Image(_sideDivRect, NonsenseSprites.White(), Divider, Image.Type.Simple);

            // Scrolling viewports, clipped with a stencil mask (works when rotated in VR).
            _sideViewRect = NonsenseUI.TopLeft("SideView", _panel, 0f, HeaderH, 279f, H - HeaderH - 6f);
            NonsenseUI.Clip(_sideViewRect);
            _sideRoot = NonsenseUI.TopLeft("SideRoot", _sideViewRect, 0f, 0f, 280f, H);

            _contentViewRect = NonsenseUI.TopLeft("ContentView", _panel, 280f, HeaderH, W - 280f, H - HeaderH - 6f);
            NonsenseUI.Clip(_contentViewRect);
            _scrollRoot = NonsenseUI.TopLeft("ScrollRoot", _contentViewRect, 0f, 0f, W - 280f, H - HeaderH);
            _contentRoot = NonsenseUI.TopLeft("ContentRoot", _scrollRoot, 0f, 0f, W - 280f, H - HeaderH);

            _headerRoot = NonsenseUI.TopLeft("HeaderRoot", _panel, 0f, 0f, W, HeaderH);

            RectTransform edge = NonsenseUI.TopLeft("Edge", _panel, 0f, 0f, W, H);
            _edgeImg = NonsenseUI.Outline(edge, Divider, 22, 1);

            // Corner grip: drag it (or the right / bottom edge) to resize.
            RectTransform grip = NonsenseUI.TopLeft("Grip", _panel, W - 26f, H - 26f, 16f, 16f);
            _gripImg = NonsenseUI.Image(grip, FlowIcons.Get("grip"), FaintCol, Image.Type.Simple);

            // Pointer dot, drawn on the panel itself so it sits exactly on the surface.
            _cursorRect = NonsenseUI.TopLeft("Cursor", _panel, 0f, 0f, 16f, 16f);
            RectTransform fill = NonsenseUI.Rect("Fill", _cursorRect);
            NonsenseUI.Stretch(fill);
            _cursorFill = NonsenseUI.Image(fill, NonsenseSprites.Circle(), Color.white, Image.Type.Simple);
            RectTransform ring = NonsenseUI.Rect("Ring", _cursorRect);
            NonsenseUI.Stretch(ring);
            _cursorRing = NonsenseUI.Image(ring, NonsenseSprites.CircleRing(2f), new Color(0f, 0f, 0f, 0.55f), Image.Type.Simple);
            _cursorRect.gameObject.SetActive(false);

            _panel.gameObject.SetActive(false);
            _styleKey = string.Empty;
            ReadStyle();
        }

        private Color CustomAccent()
        {
            string hex = _config != null ? _config.FlowCustomAccent.Value : null;
            if (!string.IsNullOrEmpty(hex) && !hex.StartsWith("#")) hex = "#" + hex;
            return !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color c) ? new Color(c.r, c.g, c.b, 1f) : Accents[0];
        }

        private static Color Shade(Color s, float k, float bright, float alpha)
        {
            return new Color(Mathf.Clamp01(s.r * k * bright + 0.004f * k), Mathf.Clamp01(s.g * k * bright + 0.004f * k), Mathf.Clamp01(s.b * k * bright + 0.004f * k), alpha);
        }

        /// <summary>
        /// Reads every Flow look setting into fields. When anything changed, the
        /// frame is re-laid-out and the whole view rebuilt.
        /// </summary>
        private void ReadStyle()
        {
            if (_config == null) return;
            MenuConfig c = _config;
            int a = c.FlowAccent.Value;
            _accent = a >= Accents.Length ? CustomAccent() : Accents[Mathf.Clamp(a, 0, Accents.Length - 1)];
            _sideW = Mathf.Round(Mathf.Clamp(c.FlowSidebarWidth.Value, 220f, 360f));
            _sideRight = c.FlowSidebarRight.Value;
            _round = Mathf.Clamp(c.FlowRoundness.Value, 0f, 2f);
            _textScale = Mathf.Clamp(c.FlowTextSize.Value, 0.85f, 1.25f);
            _density = c.FlowDensity.Value <= 0 ? 0.84f : c.FlowDensity.Value >= 2 ? 1.18f : 1f;
            _opacity = Mathf.Clamp(c.FlowOpacity.Value, 0.35f, 1f);
            _showPills = c.FlowShowPills.Value;
            _showIcons = c.FlowShowIcons.Value;
            _showCounts = c.FlowShowCounts.Value;
            _showShortcuts = c.FlowShowShortcuts.Value;
            _catColors = c.FlowCategoryColors.Value;
            _beamStyle = c.FlowBeamStyle.Value;
            _beamWidth = Mathf.Clamp(c.FlowBeamWidth.Value, 0.5f, 2f);
            _dotSize = Mathf.Clamp(c.FlowDotSize.Value, 0.5f, 2f);
            _pcDot = c.FlowPcDot.Value;
            if (_sizeMode == 0)   // while dragging an edge the live size wins
            {
                _w = Mathf.Round(Mathf.Clamp(c.FlowWidth.Value, MinW, MaxWidthNow));
                _h = Mathf.Round(Mathf.Clamp(c.FlowHeight.Value, MinH, MaxHeightNow));
            }

            float bright = Mathf.Clamp(c.FlowBrightness.Value, 0.6f, 1.8f);
            Color s = Surfaces[Mathf.Clamp(c.FlowSurface.Value, 0, Surfaces.Length - 1)];
            float cardA = Mathf.Lerp(_opacity, 1f, 0.4f);
            float selA = Mathf.Lerp(_opacity, 1f, 0.5f);
            Bg = Shade(s, 1f, bright, _opacity);
            SideBg = Shade(s, 0.78f, bright, _opacity);
            Card = Shade(s, 1.53f, bright, cardA);
            Well = Shade(s, 1.14f, bright, cardA);
            Raised = Shade(s, 2.45f, bright, 1f);
            RaisedHi = Shade(s, 3.7f, bright, 1f);
            SelFill = Shade(s, 2.45f, bright, selA);
            SubSel = Shade(s, 1.9f, bright, selA);

            string key = ColorUtility.ToHtmlStringRGB(_accent) + "|" + _sideW + "|" + _sideRight + "|" + _round + "|" + _textScale + "|" + _density
                + "|" + _opacity + "|" + bright + "|" + c.FlowSurface.Value + "|" + _showPills + _showIcons + _showCounts + _showShortcuts + _catColors
                + "|" + _w + "x" + _h;
            if (key == _styleKey) return;
            _styleKey = key;
            _dirty = true;
            ApplyFrame();
        }

        /// <summary>Moves and recolours the fixed frame (background, sidebar, viewports).</summary>
        private void ApplyFrame()
        {
            if (_bgImg == null) return;
            float vh = H - HeaderH;
            _panel.sizeDelta = new Vector2(W, H);
            if (!_screen) _canvasRect.sizeDelta = new Vector2(W, H);
            SetRect(_bgImg.rectTransform, 0f, 0f, W, H);
            SetRect(_edgeImg.rectTransform, 0f, 0f, W, H);
            _headerRoot.sizeDelta = new Vector2(W, HeaderH);
            if (_gripImg != null) SetRect(_gripImg.rectTransform, W - 26f, H - 26f, 16f, 16f);
            int r = Mathf.Max(1, Mathf.RoundToInt(22f * _round));
            _bgImg.sprite = NonsenseSprites.Rounded(r);
            _bgImg.color = Bg;
            SetRect(_sideRect, SideX, HeaderH, _sideW, vh);
            _sideImg.sprite = FlowIcons.BottomCorner(r, !_sideRight);
            _sideImg.color = SideBg;
            SetRect(_sideDivRect, _sideRight ? SideX : _sideW - 1f, HeaderH, 1f, vh);
            SetRect(_sideViewRect, _sideRight ? SideX + 1f : 0f, HeaderH, _sideW - 1f, vh - 6f);
            _sideRoot.sizeDelta = new Vector2(_sideW, H);
            SetRect(_contentViewRect, ContentX, HeaderH, ContentW, vh - 6f);
            _scrollRoot.sizeDelta = new Vector2(ContentW, vh);
            _contentRoot.sizeDelta = new Vector2(ContentW, vh);
            _edgeImg.sprite = NonsenseSprites.Outline(r, 1);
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

        private void OnEnable() { PadNav.Register(this); }

        // ---- Controller highlight (console-style menu control) ----------------
        bool IPadNavSource.PadNavOpen { get { return _open && _screen && _built && _vis > 0.5f; } }

        void IPadNavSource.PadNavTargets(List<Rect> screenRects)
        {
            AddPadTargets(_hits, screenRects);
            AddPadTargets(_sideHits, screenRects);
        }

        private void AddPadTargets(List<Hit> hits, List<Rect> output)
        {
            if (_panel == null) return;
            for (int i = 0; i < hits.Count; i++)
            {
                Hit h = hits[i];
                if (h == null || (h.Click == null && h.Scrub == null)) continue;
                float y = h.Y;
                if (h.Layer == 1) y -= _scroll;
                else if (h.Layer == 2) y -= _sideScroll;
                float cx = h.X + h.Bw * 0.5f, cy = y + h.Bh * 0.5f;
                if (cx < 0f || cx > W || cy < 0f || cy > H) continue;
                // Clipped by its viewport (content or sidebar), like the click test.
                if (h.Layer == 1 && (cy < HeaderH || InSide(cx))) continue;
                if (h.Layer == 2 && (cy < HeaderH || !InSide(cx))) continue;
                Vector2 a = PadNav.ScreenPoint(_panel, _canvas, new Vector2(h.X - W * 0.5f, H * 0.5f - (y + h.Bh)));
                Vector2 b = PadNav.ScreenPoint(_panel, _canvas, new Vector2(h.X + h.Bw - W * 0.5f, H * 0.5f - y));
                output.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
            }
        }
    }
}
