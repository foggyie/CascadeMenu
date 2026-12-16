using System;
using System.Collections.Generic;
using System.Text;
using CascadeMenu.Mods.Core;
using CascadeMenu.Mods.Fun;
using CascadeMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CascadeMenu.Menu.Skins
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
    /// Cascade's own, not a copy of any product's name or logo.
    /// </summary>
    internal sealed class FlowMenu : MonoBehaviour
    {
        /// <summary>This skin's MenuConfig.MenuStyle value.</summary>
        internal const int Style = 5;

        private const float W = 1280f;
        private const float H = 820f;
        private const float HeaderH = 80f;
        private const float SideW = 280f;
        private const float Pad = 28f;
        private const float ViewH = H - HeaderH;

        // Palette ----------------------------------------------------------
        private static readonly Color Bg = new Color(0.051f, 0.051f, 0.058f, 1f);
        private static readonly Color SideBg = new Color(0.039f, 0.039f, 0.045f, 1f);
        private static readonly Color Card = new Color(0.078f, 0.078f, 0.088f, 1f);
        private static readonly Color CardLine = new Color(1f, 1f, 1f, 0.065f);
        private static readonly Color Well = new Color(0.058f, 0.058f, 0.066f, 1f);
        private static readonly Color Raised = new Color(0.125f, 0.125f, 0.138f, 1f);
        private static readonly Color RaisedHi = new Color(0.19f, 0.19f, 0.21f, 1f);
        private static readonly Color SelFill = new Color(0.125f, 0.125f, 0.14f, 1f);
        private static readonly Color SubSel = new Color(0.098f, 0.098f, 0.11f, 1f);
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
        private Color Accent { get { int i = _config != null ? _config.FlowAccent.Value : 0; return Accents[Mathf.Clamp(i, 0, Accents.Length - 1)]; } }
        /// <summary>Opaque dark tint of the accent (chip and pill fills).</summary>
        private Color AccentSoft { get { Color c = Accent; return new Color(0.045f + c.r * 0.24f, 0.045f + c.g * 0.24f, 0.05f + c.b * 0.24f, 1f); } }
        private Color AccentHi { get { Color c = Accent; return new Color(0.05f + c.r * 0.34f, 0.05f + c.g * 0.34f, 0.055f + c.b * 0.34f, 1f); } }
        private Color AccentLine { get { Color c = Accent; c.a = 0.55f; return c; } }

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
        }

        private sealed class Hit
        {
            public float X, Y, Bw, Bh;   // panel top-left coords, before scrolling
            public int Layer;            // 0 fixed, 1 scrolls with content, 2 scrolls with sidebar
            public Action Click;
            public Action<float> Scrub;   // continuous while pressed; arg is 0..1 across the hit
            public Image Highlight;
            public Color Base, Over;
        }

        private CascadeMenuBehaviour _menu;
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
        private Func<Texture> _image;
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Hit> _hits = new List<Hit>();          // content + header
        private readonly List<Hit> _sideHits = new List<Hit>();      // sidebar (rebuilt with content)
        private List<CascadePage> _pages;
        private float _pagesAt = -100f;
        private readonly List<PageLine> _lines = new List<PageLine>();         // the open tab
        private readonly List<PageLine> _searchLines = new List<PageLine>();   // search results (kept apart)
        private readonly Dictionary<string, Queue<SliderInfo>> _richSlider = new Dictionary<string, Queue<SliderInfo>>();
        private readonly Dictionary<string, Queue<ChoiceInfo>> _richChoice = new Dictionary<string, Queue<ChoiceInfo>>();
        private string _linesKey;
        private string _searchKey;
        private string _signature = string.Empty;
        private bool _dirty = true;
        private float _nextCheck;
        private Hit _hover;
        private RawImage _rigImage;
        private RectTransform _rigRect;

        // pointer
        private LineRenderer _laser;
        private LineRenderer _dot;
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
        private Vector3 _grabPosition;
        private Quaternion _grabRotation;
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

        internal void Initialize(CascadeMenuBehaviour menu, MenuConfig config)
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
                ApplyMode(!CascadeMenuBehaviour.IsVrActive());
                if (!_screen) Place();
            }
            else
            {
                _target = 0f;
                _grabbing = false;
                _resizing = false;
                HideLaser();
                RestoreCursor();
            }
        }

        private void HideLaser()
        {
            if (_laser != null) _laser.enabled = false;
            if (_dot != null) _dot.enabled = false;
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
                if (_open && keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                {
                    if (NavKind(_nav) == 1 && !string.IsNullOrEmpty(_query)) { _query = string.Empty; ResetScroll(); _dirty = true; }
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
                bool screen = !CascadeMenuBehaviour.IsVrActive();
                if (screen != _screen) ApplyMode(screen);

                if (_open)
                {
                    if (screen) ScreenInput();
                    else VrInput_();

                    if (NavKind(_nav) == 1) { if (MenuSearch.ReadKeyboard(ref _query)) { ResetScroll(); _dirty = true; } }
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
        internal bool IsTyping => _open && NavKind(_nav) == 1;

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
                _canvas.worldCamera = CascadeMenuBehaviour.ResolveViewCamera();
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
                float fit = Mathf.Min(Screen.width * 0.94f / W, Screen.height * 0.92f / H);
                return Mathf.Clamp(fit, 0.4f, 1.6f);
            }
        }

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
            float meters = Mathf.Clamp(_config.FlowSize.Value, 0.4f, 2.0f) * PlayerScale;
            float s = meters / W;
            _canvasRect.localScale = new Vector3(s, s, s);
        }

        private void Place()
        {
            Camera cam = CascadeMenuBehaviour.ResolveViewCamera();
            if (cam == null || _canvasRect == null) return;
            MenuAnchor.GetPose(_config, cam, out Vector3 pos, out Quaternion rot);
            _canvasRect.SetPositionAndRotation(pos, rot);
            Resize();
            StorePose();
        }

        private void StorePose()
        {
            Transform a = Anchor;
            if (a == null || _canvasRect == null) return;
            _localPosition = a.InverseTransformPoint(_canvasRect.position);
            _localRotation = Quaternion.Inverse(a.rotation) * _canvasRect.rotation;
            _placed = true;
        }

        private void Follow()
        {
            Resize();
            if (_grabbing || _resizing) return;
            Transform a = Anchor;
            if (a == null || _canvasRect == null) return;
            if (!_placed) { Place(); return; }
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
            float k = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
            if (!_hasSmooth) { _origin = raw; _direction = hand.forward; _hasSmooth = true; }
            _origin = Vector3.Lerp(_origin, raw, k);
            _direction = Vector3.Slerp(_direction, hand.forward, k).normalized;

            ControllerInputPoller poller = ControllerInputPoller.instance;
            float trigger = poller != null ? (left ? poller.leftControllerIndexFloat : poller.rightControllerIndexFloat) : 0f;
            bool click = VrInput.Held(left ? VrButton.LeftTrigger : VrButton.RightTrigger) || trigger > (_down ? 0.35f : 0.6f);
            bool grip = VrInput.Held(left ? VrButton.LeftGrip : VrButton.RightGrip) ||
                        (poller != null && (left ? poller.leftControllerGripFloat : poller.rightControllerGripFloat) > 0.5f);
            bool otherGrip = VrInput.Held(left ? VrButton.RightGrip : VrButton.LeftGrip) ||
                             (poller != null && (left ? poller.rightControllerGripFloat : poller.leftControllerGripFloat) > 0.5f);

            Vector3 hitWorld; Vector2 local;
            bool onPanel = RayToPanel(_origin, _direction, out hitWorld, out local);

            // Thumbstick up/down scrolls the part of the panel being pointed at.
            Vector2 stick = left ? VrInput.LeftStick() : VrInput.RightStick();
            if (onPanel && Mathf.Abs(stick.y) > 0.25f)
            {
                bool side = local.x + W * 0.5f < SideW;
                ScrollBy(side, -stick.y * 1100f * Time.unscaledDeltaTime);
            }

            // Two-hand grip: resize. Both grips held => scale by hand distance.
            // Only when the panel is involved (already held, or the pointer is on
            // it): holding both grips for anything else in the game must not resize.
            if (grip && otherGrip && other != null && (_resizing || _grabbing || onPanel))
            {
                float dist = Vector3.Distance(hand.position, other.position);
                if (!_resizing)
                {
                    _resizing = true; _grabbing = false;
                    _resizeStartDist = Mathf.Max(0.02f, dist);
                    _resizeStartSize = _config.FlowSize.Value;
                    Buzz(left, 0.2f);
                }
                float factor = dist / Mathf.Max(0.02f, _resizeStartDist);
                _config.FlowSize.Value = Mathf.Clamp(_resizeStartSize * factor, 0.4f, 2.0f);
                Resize();
                _down = click;
                DrawLaser(_origin, onPanel ? hitWorld : _origin + _direction * (0.6f * PlayerScale), onPanel, true);
                return;
            }
            if (_resizing && !(grip && otherGrip)) { _resizing = false; StorePose(); }

            // Single grip: move.
            if (!_grabbing)
            {
                if (grip && onPanel)
                {
                    _grabbing = true; _grabHand = hand;
                    _grabPosition = hand.InverseTransformPoint(_canvasRect.position);
                    _grabRotation = Quaternion.Inverse(hand.rotation) * _canvasRect.rotation;
                    Buzz(left, 0.25f);
                }
            }
            else
            {
                if (!grip || _grabHand == null) { _grabbing = false; StorePose(); }
                else
                {
                    _canvasRect.SetPositionAndRotation(_grabHand.TransformPoint(_grabPosition), _grabHand.rotation * _grabRotation);
                    onPanel = RayToPanel(_origin, _direction, out hitWorld, out local);
                }
            }

            bool pressed = click && !_down;
            _down = click;
            if (PointerFrame(onPanel && !_grabbing, local, pressed)) Buzz(left, 0.3f);
            DrawLaser(_origin, onPanel ? hitWorld : _origin + _direction * (0.6f * PlayerScale), onPanel, click || _grabbing);
        }

        private void ScreenInput()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            KeepCursorFree();

            // Follow game-window resizes so the panel always fits.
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

            bool click = mouse.leftButton.isPressed;
            bool pressed = click && !_down;
            _down = click;

            if (_dragging)
            {
                if (!click) _dragging = false;
                else
                {
                    float scale = Mathf.Max(0.0001f, _canvas.scaleFactor);
                    _screenPos = ClampScreen(_dragStartPos + (screen - _dragScreen) / scale);
                    _panel.anchoredPosition = _screenPos;
                }
                PointerFrame(false, local, false);
                return;
            }

            // Pressing empty header space drags the window around.
            float tx = local.x + W * 0.5f;
            float ty = H * 0.5f - local.y;
            if (pressed && inside && ty <= HeaderH && HitAt(local) == null)
            {
                _dragging = true;
                _dragScreen = screen;
                _dragStartPos = _panel.anchoredPosition;
                PointerFrame(false, local, false);
                return;
            }

            PointerFrame(inside, local, pressed);

            // Wheel scrolls the sidebar or the content, whichever is under the mouse.
            float wheel = mouse.scroll.ReadValue().y;
            if (inside && ty > HeaderH && Mathf.Abs(wheel) > 0.01f)
            {
                float notches = Mathf.Abs(wheel) >= 20f ? wheel / 120f : Mathf.Sign(wheel);
                ScrollBy(tx < SideW, -notches * 90f);
            }
        }

        /// <summary>The hit under a panel-local (centre origin) point, if any.</summary>
        private Hit HitAt(Vector2 local)
        {
            float tx = local.x + W * 0.5f;
            float ty = H * 0.5f - local.y;
            return Find(_hits, tx, ty) ?? Find(_sideHits, tx, ty);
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

            Hit found = inside ? Find(_hits, tx, ty) ?? Find(_sideHits, tx, ty) : null;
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
            if (pressed && found != null && found.Click != null)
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

        private Hit Find(List<Hit> hits, float x, float y)
        {
            for (int i = 0; i < hits.Count; i++)
            {
                Hit h = hits[i];
                float hy = h.Y;
                if (h.Layer == 1)
                {
                    if (y < HeaderH || x < SideW) continue;   // clipped by the content viewport
                    hy -= _scroll;
                }
                else if (h.Layer == 2)
                {
                    if (y < HeaderH || x >= SideW) continue;  // clipped by the sidebar viewport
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
                var go = new GameObject("CascadeFlowLaser");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _laser = go.AddComponent<LineRenderer>();
                _laser.positionCount = 2; _laser.useWorldSpace = true; _laser.numCapVertices = 4;
                _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _laser.receiveShadows = false;
                _laser.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                var dgo = new GameObject("CascadeFlowDot");
                if (Plugin.Root != null) dgo.transform.SetParent(Plugin.Root.transform, false);
                _dot = dgo.AddComponent<LineRenderer>();
                _dot.positionCount = 2; _dot.useWorldSpace = true; _dot.numCapVertices = 8;
                _dot.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _dot.receiveShadows = false;
                _dot.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            Color near = pressed && hit ? Color.white : new Color(1f, 1f, 1f, hit ? 0.85f : 0.28f);
            Color acc = Accent;
            Color far = hit ? new Color(acc.r, acc.g, acc.b, 0.9f) : new Color(1f, 1f, 1f, 0f);
            float width = 0.0035f * PlayerScale;
            _laser.enabled = true;
            _laser.SetPosition(0, from); _laser.SetPosition(1, to);
            _laser.startColor = near; _laser.endColor = far;
            _laser.startWidth = width; _laser.endWidth = width * (hit ? 1.1f : 0.5f);
            _dot.enabled = hit;
            if (hit)
            {
                Vector3 dir = (to - from).sqrMagnitude > 1e-6f ? (to - from).normalized : Vector3.forward;
                float r = (pressed ? 0.016f : 0.012f) * PlayerScale;
                _dot.SetPosition(0, to - dir * 0.001f); _dot.SetPosition(1, to + dir * 0.001f);
                _dot.startWidth = _dot.endWidth = r;
                Color dc = pressed ? Color.white : acc; dc.a = 1f;
                _dot.startColor = _dot.endColor = dc;
            }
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
            if (_nav == nav) return;
            _nav = nav; _sub = 0; ResetScroll(); _dirty = true;
        }

        private void SelectSub(int sub)
        {
            if (_sub == sub) return;
            _sub = sub; ResetScroll(); _dirty = true;
        }

        private List<CascadePage> Pages()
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

        private CascadePage CurrentPage() { return PageLines.TabPage(Pages(), _tab); }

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
            CascadePage page = CurrentPage();
            if (page == null || page.Sections == null) return 0;
            int n = 0;
            foreach (CascadeSection section in page.Sections)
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
            switch (NavKind(_nav))
            {
                case 0: BuildQuick(); return;
                case 1: BuildSearch(); return;
                case 2: if (!UsesTabPage) { BuildRoom(); return; } break;   // the real Room page when there is one
                case 4: BuildProfile(); return;
            }

            string group = subTabs.Count > 0 ? subTabs[Mathf.Clamp(_sub, 0, subTabs.Count - 1)] : null;
            if (group == "Flow") { BuildFlowSettings(); return; }

            CascadePage page = CurrentPage();
            if (page == null) { _entries.Add(new Entry { Label = "Open in macOS menu", TagKind = 4, Click = () => _menu.SetMenuStyle(0) }); return; }
            string key = _tab + "|" + (group ?? "*") + "|" + page.GetHashCode();
            if (key != _linesKey) { _linesKey = key; _lines.Clear(); PageLines.Build(page, group, _lines); }
            BuildRich(page, group);
            foreach (PageLine line in _lines)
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
        private void BuildRich(CascadePage page, string group)
        {
            _richSlider.Clear();
            _richChoice.Clear();
            if (page == null || page.Sections == null) return;
            foreach (CascadeSection section in page.Sections)
            {
                if (section == null || section.Rows == null || section.Rows.Count == 0) continue;
                string g = !string.IsNullOrEmpty(section.Tab) ? section.Tab : (section.Title ?? string.Empty);
                if (group != null && g != group) continue;
                foreach (CascadeRow row in section.Rows)
                {
                    if (row == null) continue;
                    string label = PageLines.Clean(row.Title);
                    if (string.IsNullOrEmpty(label)) continue;
                    if (row is CascadeSliderRow slider)
                        Enqueue(_richSlider, label, new SliderInfo { Get = slider.Get, Min = slider.Min, Max = slider.Max, Set = slider.Set, Fmt = slider.Format });
                    else if (row is CascadeRadioRow radio)
                        Enqueue(_richChoice, label, new ChoiceInfo { Options = radio.Options, Get = radio.Get, Set = radio.Set });
                    else if (row is CascadeDropdownRow drop)
                        Enqueue(_richChoice, label, new ChoiceInfo { Options = drop.Options, Get = drop.Get, Set = drop.Set });
                    else if (row is CascadeChipRow chip)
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

        private static Entry ToEntry(PageLine line)
        {
            var e = new Entry { Label = line.Label, Click = line.Click, Dec = line.Dec, Inc = line.Inc };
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
                _entries.Add(new Entry { Label = mod.Name, Tag = "ON", TagKind = 1, Click = () => ModRegistry.SetEffect(captured, false) });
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
            List<CascadePage> pages = Pages();   // may refresh _pagesAt, so read it before keying
            string key = "s|" + q + "|" + _pagesAt;
            if (key != _searchKey) { _searchKey = key; _searchLines.Clear(); MenuSearch.Find(pages, q, _searchLines); }
            foreach (PageLine line in _searchLines)
            {
                if (line.Kind == LineKind.Image) continue;
                _entries.Add(ToEntry(line));
            }
        }

        private void BuildFlowSettings()
        {
            _entries.Add(new Entry { Header = true, Label = "Flow menu" });
            _entries.Add(new Entry
            {
                Label = "Accent",
                Choice = new ChoiceInfo
                {
                    Options = new[] { "Red", "Blue", "Purple", "Green", "Orange" },
                    Get = () => _config.FlowAccent.Value,
                    Set = v => { _config.FlowAccent.Value = v; _dirty = true; }
                },
                TagKind = 3
            });
            _entries.Add(new Entry
            {
                Label = "Pointer hand",
                Choice = new ChoiceInfo
                {
                    Options = new[] { "Left", "Right" },
                    Get = () => _config.FlowPointer.Value == 0 ? 0 : 1,
                    Set = v => { _config.FlowPointer.Value = v; _hasSmooth = false; }
                },
                TagKind = 3
            });
            _entries.Add(new Entry
            {
                Label = "Size", Tag = _config.FlowSize.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "m", TagKind = 3,
                Dec = () => _config.FlowSize.Value = Mathf.Max(0.4f, _config.FlowSize.Value - 0.05f),
                Inc = () => _config.FlowSize.Value = Mathf.Min(2.0f, _config.FlowSize.Value + 0.05f),
                Slider = new SliderInfo { Min = 0.4f, Max = 2.0f, Get = () => _config.FlowSize.Value, Set = v => _config.FlowSize.Value = v }
            });
            _entries.Add(new Entry { Label = "Recenter", TagKind = 4, Click = Recenter });
            _entries.Add(new Entry { Header = true, Label = "Menu" });
            _entries.Add(new Entry { Label = "Switch to macOS window", TagKind = 4, Click = () => _menu.SetMenuStyle(0) });
            _entries.Add(new Entry { Label = "Save settings", TagKind = 4, Click = () => _menu.SaveAllSettings() });
            _entries.Add(new Entry { Label = "Turn all mods off", TagKind = 4, Click = ModRegistry.DisableAll });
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

            SyncTab();
            List<string> subTabs = SubTabs();
            if (_sub >= subTabs.Count) _sub = 0;
            BuildEntries(subTabs);

            NetworkSystem net = NetworkSystem.Instance;
            bool inRoom = net != null && net.InRoom;
            var sb = new StringBuilder(256);
            sb.Append(_nav).Append('|').Append(_tab).Append('|').Append(_sub)
              .Append('|').Append(_query).Append('|').Append(ModRegistry.EnabledCount)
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
            RectTransform r = CascadeUI.TopLeft(name, root, x, y, size, size);
            return CascadeUI.Image(r, FlowIcons.Get(icon), color, Image.Type.Simple);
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
            NavRow(0, NowItems[0], ModRegistry.EnabledCount, x, w, ref y);
            NavRow(1, NowItems[1], -1, x, w, ref y);
            NavRow(2, NowItems[2], players, x, w, ref y);
            if (showSubs && NavKind(_nav) == 2) SubRows(subTabs, x, w, ref y);

            y += 10f;
            Section("FEATURES", x, ref y);
            for (int k = 0; k < f.Length; k++)
            {
                int nav = FeatureStart + k;
                NavRow(nav, SimpleTabs.Tabs[f[k]].Name, perTab[f[k]], x, w, ref y);
                if (showSubs && nav == _nav) SubRows(subTabs, x, w, ref y);
            }

            y += 10f;
            NavRow(ProfileNav, "Profile", -1, x, w, ref y);
            _sideH = y + 16f;
        }

        private void Section(string text, float x, ref float y)
        {
            CascadeUI.Label(_sideRoot, "Sec" + text, text, 13f, FaintCol, x + 10f, y, 200f, 26f, TextAlignmentOptions.Left, true);
            y += 30f;
        }

        private void NavRow(int nav, string label, int count, float x, float w, ref float y)
        {
            const float h = 44f;
            bool sel = nav == _nav;
            RectTransform row = CascadeUI.TopLeft("Nav" + nav, _sideRoot, x, y, w, h);
            Image bg = CascadeUI.Image(row, CascadeSprites.Rounded(10), sel ? SelFill : Clear);
            Icon(_sideRoot, "NavI" + nav, FlowIcons.ForTab(label), x + 13f, y + (h - 20f) / 2f, 20f, sel ? TextCol : DimCol);
            CascadeUI.Label(_sideRoot, "NavT" + nav, label, 17f, sel ? TextCol : SoftText, x + 45f, y, w - 100f, h, TextAlignmentOptions.Left, sel);
            if (count > 0)
                CascadeUI.Label(_sideRoot, "NavC" + nav, count.ToString(), 15f, sel ? Accent : FaintCol, x + w - 60f, y, 46f, h, TextAlignmentOptions.Right, true);

            int captured = nav;
            _sideHits.Add(new Hit { X = x, Y = HeaderH + y, Bw = w, Bh = h, Layer = 2, Click = () => SelectNav(captured), Highlight = bg, Base = sel ? SelFill : Clear, Over = sel ? SelFill : Hover });
            y += h + 4f;
        }

        private void SubRows(List<string> subTabs, float x, float w, ref float y)
        {
            const float h = 36f;
            for (int i = 0; i < subTabs.Count; i++)
            {
                bool sel = i == _sub;
                float sx = x + 14f, sw = w - 14f;
                RectTransform row = CascadeUI.TopLeft("Sub" + i, _sideRoot, sx, y, sw, h);
                Image bg = CascadeUI.Image(row, CascadeSprites.Rounded(9), sel ? SubSel : Clear);
                RectTransform dot = CascadeUI.TopLeft("SubD" + i, _sideRoot, sx + 14f, y + h / 2f - 3f, 6f, 6f);
                CascadeUI.Image(dot, CascadeSprites.Circle(), Accent, Image.Type.Simple);
                CascadeUI.Label(_sideRoot, "SubT" + i, PageLines.Clean(subTabs[i]), 15f, sel ? TextCol : DimCol, sx + 30f, y, sw - 80f, h, TextAlignmentOptions.Left, sel);
                int count = GroupSize(subTabs[i]);
                if (count > 0)
                    CascadeUI.Label(_sideRoot, "SubC" + i, count.ToString(), 14f, sel ? Accent : FaintCol, sx + sw - 56f, y, 42f, h, TextAlignmentOptions.Right, sel);
                int captured = i;
                _sideHits.Add(new Hit { X = sx, Y = HeaderH + y, Bw = sw, Bh = h, Layer = 2, Click = () => SelectSub(captured), Highlight = bg, Base = sel ? SubSel : Clear, Over = sel ? SubSel : Hover });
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
            string mark = "<color=#" + ColorUtility.ToHtmlStringRGB(Accent) + ">Cas</color>cade";
            TextMeshProUGUI markLabel = CascadeUI.Label(_headerRoot, "Mark", mark, 27f, TextCol, x, cy - 20f, 200f, 40f, TextAlignmentOptions.Left, true);
            float mw = Mathf.Min(200f, TextWidth(markLabel) + 2f);
            SetRect(markLabel.rectTransform, x, cy - 20f, mw, 40f);
            x += mw + 24f;

            // Page icon + name, then "/ Sub-tab" in a softer tone.
            Icon(_headerRoot, "PageI", FlowIcons.ForTab(NavName(_nav)), x, cy - 10f, 20f, TextCol);
            x += 30f;
            TextMeshProUGUI title = CascadeUI.Label(_headerRoot, "Crumb", NavName(_nav), 20f, TextCol, x, cy - 18f, 220f, 36f, TextAlignmentOptions.Left, true);
            float tw = Mathf.Min(220f, TextWidth(title) + 2f);
            SetRect(title.rectTransform, x, cy - 18f, tw, 36f);
            x += tw;
            if (UsesTabPage && subTabs.Count > 1)
            {
                string sub = "/ " + PageLines.Clean(subTabs[Mathf.Clamp(_sub, 0, subTabs.Count - 1)]);
                TextMeshProUGUI crumb = CascadeUI.Label(_headerRoot, "Crumb2", sub, 20f, DimCol, x + 8f, cy - 18f, 200f, 36f, TextAlignmentOptions.Left, false);
                float sw = Mathf.Min(200f, TextWidth(crumb) + 2f);
                SetRect(crumb.rectTransform, x + 8f, cy - 18f, sw, 36f);
                x += 8f + sw;
            }
            x += 20f;

            // Status pills: mods on, FPS, room.
            const float ph = 34f;
            float py = cy - ph / 2f;
            x += Pill("On", x, py, ph, ModRegistry.EnabledCount + " on", AccentSoft, Accent, true, 0f, out _) + 8f;
            x += Pill("Fps", x, py, ph, FpsText(), Raised, DimCol, false, 100f, out _fpsLabel) + 8f;
            x += Pill("Inst", x, py, ph, RoomText(), RaisedHi, TextCol, true, 0f, out _roomLabel) + 14f;

            // Square icon buttons.
            const float b = 36f;
            float by = cy - b / 2f;
            SquareBtn("More", "dots", x, by, b, OpenFlowSettings, RaisedHi); x += b + 8f;
            SquareBtn("Recenter", "target", x, by, b, Recenter, RaisedHi); x += b + 8f;
            SquareBtn("Close", "close", x, by, b, () => SetOpen(false), AccentHi);

            RectTransform div = CascadeUI.TopLeft("HDiv", _headerRoot, 0f, HeaderH - 1f, W, 1f);
            CascadeUI.Image(div, CascadeSprites.White(), Divider, Image.Type.Simple);
        }

        /// <summary>A rounded status pill; returns its width.</summary>
        private float Pill(string name, float x, float y, float h, string text, Color bg, Color fg, bool bold, float fixedW, out TextMeshProUGUI label)
        {
            RectTransform r = CascadeUI.TopLeft(name, _headerRoot, x, y, 10f, h);
            CascadeUI.Image(r, CascadeSprites.Rounded(8), bg);
            label = CascadeUI.Label(_headerRoot, name + "T", text, 15f, fg, x, y, 10f, h, TextAlignmentOptions.Center, bold);
            float w = fixedW > 0f ? fixedW : Mathf.Clamp(TextWidth(label) + 28f, 56f, 170f);
            SetRect(r, x, y, w, h);
            SetRect(label.rectTransform, x + 6f, y, w - 12f, h);
            return w;
        }

        private void SquareBtn(string name, string icon, float x, float y, float d, Action click, Color over)
        {
            RectTransform r = CascadeUI.TopLeft(name, _headerRoot, x, y, d, d);
            Image img = CascadeUI.Image(r, CascadeSprites.Rounded(8), Raised);
            Icon(_headerRoot, name + "I", icon, x + (d - 18f) / 2f, y + (d - 18f) / 2f, 18f, SoftText);
            _hits.Add(new Hit { X = x, Y = y, Bw = d, Bh = d, Click = click, Highlight = img, Base = Raised, Over = over });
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
            else Place();
        }

        // ---- content ----
        private void AddHit(float x, float y, float w, float h, Action click, Image highlight, Color baseCol, Color over)
        {
            _hits.Add(new Hit { X = SideW + x, Y = HeaderH + y, Bw = w, Bh = h, Layer = 1, Click = click, Highlight = highlight, Base = baseCol, Over = over });
        }

        private void BuildContent()
        {
            _hover = null;
            ClearChildren(_contentRoot);

            float x = Pad, y = 22f;
            float cw = W - SideW - Pad * 2f;
            int kind = NavKind(_nav);

            CascadeUI.Label(_contentRoot, "Title", NavName(_nav), 30f, TextCol, x, y, cw, 42f, TextAlignmentOptions.Left, true);
            y += 58f;

            if (kind == 1)
            {
                RectTransform field = CascadeUI.TopLeft("Field", _contentRoot, x, y, cw, 50f);
                CascadeUI.Image(field, CascadeSprites.Rounded(10), Card);
                CascadeUI.Outline(CascadeUI.TopLeft("FieldO", _contentRoot, x, y, cw, 50f), CardLine, 10, 1);
                Icon(_contentRoot, "FieldI", "search", x + 16f, y + 15f, 20f, FaintCol);
                bool empty = string.IsNullOrEmpty(_query);
                string shown = empty ? "Search features..." : _query + "<color=#" + ColorUtility.ToHtmlStringRGB(Accent) + ">|</color>";
                CascadeUI.Label(_contentRoot, "FieldT", shown, 17f, empty ? FaintCol : TextCol, x + 46f, y, cw - 62f, 50f, TextAlignmentOptions.Left);
                y += 64f;
                if (empty)
                {
                    CascadeUI.Label(_contentRoot, "Hint", "Type on your keyboard to search every tab.", 16f, DimCol, x + 4f, y, cw, 30f);
                    _contentH = y + 50f;
                    return;
                }
                if (_entries.Count == 0)
                {
                    CascadeUI.Label(_contentRoot, "Hint", "No matches for \"" + _query.Trim() + "\"", 16f, DimCol, x + 4f, y, cw, 30f);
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
            float rowsW = rig ? cw - 320f : cw;
            ShowRig(rig, x + cw - 300f, y);

            if (_entries.Count == 0)
                CascadeUI.Label(_contentRoot, "Empty", "Nothing here", 17f, DimCol, x + 4f, y, 400f, 40f);

            // Cards: every header starts a new card, titled in small caps.
            int i = 0, card = 0;
            while (i < _entries.Count)
            {
                string cardTitle = null;
                if (_entries[i].Header) { cardTitle = _entries[i].Label; i++; }
                int start = i;
                while (i < _entries.Count && !_entries[i].Header) i++;
                if (start == i) continue;   // a header with nothing under it

                float top = cardTitle != null ? 44f : 10f;
                float ch = top + 8f;
                for (int k = start; k < i; k++) ch += RowHeight(_entries[k]);

                RectTransform cardRect = CascadeUI.TopLeft("Card" + card, _contentRoot, x, y, rowsW, ch);
                CascadeUI.Image(cardRect, CascadeSprites.Rounded(14), Card);
                CascadeUI.Outline(CascadeUI.TopLeft("CardO" + card, _contentRoot, x, y, rowsW, ch), CardLine, 14, 1);
                if (cardTitle != null)
                    CascadeUI.Label(_contentRoot, "CardT" + card, cardTitle.ToUpperInvariant(), 13f, FaintCol, x + 20f, y + 14f, rowsW - 40f, 22f, TextAlignmentOptions.Left, true);

                float ry = y + top;
                for (int k = start; k < i; k++)
                {
                    float rh = RowHeight(_entries[k]);
                    BuildRow(_entries[k], k, x + 8f, ry, rowsW - 16f, rh);
                    ry += rh;
                }
                y += ch + 14f;
                card++;
            }
            if (rig) y = Mathf.Max(y, 80f + 340f);
            _contentH = y + 10f;
        }

        private static bool IsSegment(Entry e)
        {
            return e.Choice != null && e.Choice.Options != null && e.Choice.Options.Length >= 2 && e.Choice.Options.Length <= 5;
        }

        private static float RowHeight(Entry e)
        {
            return IsSegment(e) ? 96f : 52f;
        }

        private void BuildRow(Entry e, int i, float x, float y, float w, float h)
        {
            bool interactive = e.Click != null || e.Dec != null || e.Slider != null || IsSegment(e);
            RectTransform row = CascadeUI.TopLeft("Row" + i, _contentRoot, x, y + 2f, w, h - 4f);
            Image bg = CascadeUI.Image(row, CascadeSprites.Rounded(10), Clear);

            // Segmented control: label on its own line, full-width bar beneath it.
            if (IsSegment(e))
            {
                CascadeUI.Label(_contentRoot, "L" + i, e.Label, 17f, TextCol, x + 12f, y + 6f, w - 24f, 30f, TextAlignmentOptions.Left, false);
                BuildSegmented(e, i, x + 10f, y + 40f, w - 20f, 44f);
                return;
            }

            CascadeUI.Label(_contentRoot, "L" + i, e.Label, 17f, interactive ? TextCol : DimCol, x + 12f, y, e.Slider != null ? w * 0.34f - 16f : w - 220f, h, TextAlignmentOptions.Left);

            if (e.Slider != null) { BuildSlider(e, i, x, y, w, h); return; }

            if (e.Dec != null && e.Inc != null)
            {
                float bx = x + w - 168f;
                Mini("Dec" + i, bx, y + (h - 30f) / 2f, "−", e.Dec);
                CascadeUI.Label(_contentRoot, "V" + i, e.Tag ?? "", 16f, TextCol, bx + 34f, y, 92f, h, TextAlignmentOptions.Center, true);
                Mini("Inc" + i, bx + 130f, y + (h - 30f) / 2f, "+", e.Inc);
                if (e.Click != null) AddHit(x, y, w - 180f, h, e.Click, bg, Clear, Hover);
            }
            else if (e.TagKind == 1 || e.TagKind == 2)
            {
                Switch("T" + i, x + w - 64f, y + (h - 28f) / 2f, e.TagKind == 1);
                if (e.Click != null) AddHit(x, y, w, h, e.Click, bg, Clear, Hover);
            }
            else
            {
                bool click = e.Click != null;
                if (!string.IsNullOrEmpty(e.Tag))
                    CascadeUI.Label(_contentRoot, "T" + i, e.Tag, 16f, click ? Accent : DimCol, x + w - (click ? 330f : 312f), y, 300f, h, TextAlignmentOptions.Right);
                if (click)
                {
                    RectTransform chev = CascadeUI.TopLeft("Chev" + i, _contentRoot, x + w - 30f, y + (h - 18f) / 2f, 18f, 18f);
                    chev.localEulerAngles = new Vector3(0f, 0f, 90f);   // the down chevron, turned to point right
                    CascadeUI.Image(chev, FlowIcons.Get("chevron"), FaintCol, Image.Type.Simple);
                    AddHit(x, y, w, h, e.Click, bg, Clear, Hover);
                }
            }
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
            RectTransform back = CascadeUI.TopLeft("STk" + i, _contentRoot, trackX, cy - th / 2f, trackW, th);
            CascadeUI.Image(back, CascadeSprites.Pill(), OffTrack);
            float frac = si.Frac();
            RectTransform fill = CascadeUI.TopLeft("SFl" + i, _contentRoot, trackX, cy - th / 2f, Mathf.Max(th, trackW * frac), th);
            CascadeUI.Image(fill, CascadeSprites.Pill(), Accent);
            const float kd = 16f;
            float kx = trackX + Mathf.Clamp(trackW * frac, 0f, trackW) - kd / 2f;
            RectTransform knob = CascadeUI.TopLeft("SKn" + i, _contentRoot, kx, cy - kd / 2f, kd, kd);
            CascadeUI.Image(knob, CascadeSprites.Circle(), Accent, Image.Type.Simple);

            CascadeUI.Label(_contentRoot, "SVal" + i, e.Tag ?? "", 16f, TextCol, valueX, y, valueW, h, TextAlignmentOptions.Right, false);

            // Drag anywhere along the track to scrub (height is generous).
            _hits.Add(new Hit { X = SideW + trackX, Y = HeaderH + (cy - 20f), Bw = trackW, Bh = 40f, Layer = 1, Scrub = f => si.SetFrac(f) });
        }

        private void BuildSegmented(Entry e, int i, float x, float y, float w, float barH)
        {
            ChoiceInfo ci = e.Choice;
            string[] opts = ci.Options;
            int n = opts.Length;
            int cur = ci.Current;
            RectTransform bar = CascadeUI.TopLeft("Seg" + i, _contentRoot, x, y, w, barH);
            CascadeUI.Image(bar, CascadeSprites.Rounded(10), Well);
            float segW = w / n;
            for (int k = 0; k < n; k++)
            {
                bool sel = k == cur;
                float sx = x + k * segW;
                RectTransform segBg = CascadeUI.TopLeft("SegB" + i + "_" + k, _contentRoot, sx + 3f, y + 3f, segW - 6f, barH - 6f);
                Image img = CascadeUI.Image(segBg, CascadeSprites.Rounded(8), sel ? AccentSoft : Clear);
                CascadeUI.Label(_contentRoot, "SegT" + i + "_" + k, PageLines.Clean(opts[k]), 15f, sel ? Accent : DimCol, sx, y, segW, barH, TextAlignmentOptions.Center, sel);
                int idx = k;
                AddHit(sx, y, segW, barH, () => ci.Pick(idx), img, sel ? AccentSoft : Clear, sel ? AccentSoft : Hover);
            }
        }

        private void Switch(string name, float x, float y, bool on)
        {
            const float tw = 50f, th = 28f, kd = 22f;
            RectTransform track = CascadeUI.TopLeft(name, _contentRoot, x, y, tw, th);
            CascadeUI.Image(track, CascadeSprites.Pill(), on ? Accent : OffTrack);
            float kx = on ? x + tw - kd - 3f : x + 3f;
            RectTransform knob = CascadeUI.TopLeft(name + "K", _contentRoot, kx, y + 3f, kd, kd);
            CascadeUI.Image(knob, CascadeSprites.Circle(), on ? Color.white : Knob, Image.Type.Simple);
        }

        private void Mini(string name, float x, float y, string glyph, Action click)
        {
            const float d = 30f;
            RectTransform r = CascadeUI.TopLeft(name, _contentRoot, x, y, d, d);
            Image img = CascadeUI.Image(r, CascadeSprites.Circle(), Raised, Image.Type.Simple);
            CascadeUI.Label(_contentRoot, name + "G", glyph, 18f, SoftText, x, y - 1f, d, d, TextAlignmentOptions.Center, true);
            AddHit(x, y, d, d, click, img, Raised, RaisedHi);
        }

        private void BuildQuickCards(float x, ref float y, float cw)
        {
            // "ACTIVE NOW": every mod that is on, as a chip; tap a chip to turn it off.
            const float pad = 20f, lineH = 34f, gap = 8f;
            float cardY = y;
            RectTransform card = CascadeUI.TopLeft("QCard", _contentRoot, x, cardY, cw, 100f);
            CascadeUI.Image(card, CascadeSprites.Rounded(14), Card);
            RectTransform cardO = CascadeUI.TopLeft("QCardO", _contentRoot, x, cardY, cw, 100f);
            CascadeUI.Outline(cardO, CardLine, 14, 1);
            CascadeUI.Label(_contentRoot, "QHdr", "ACTIVE NOW", 13f, FaintCol, x + pad, cardY + 14f, 300f, 22f, TextAlignmentOptions.Left, true);

            float left = x + pad, right = x + cw - pad;
            float cx = left, cy = cardY + 46f;
            int shown = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                if (e.TagKind != 1) continue;
                RectTransform chip = CascadeUI.TopLeft("Chip" + i, _contentRoot, 0f, 0f, 10f, lineH);
                Image img = CascadeUI.Image(chip, CascadeSprites.Pill(), AccentSoft);
                RectTransform outline = CascadeUI.TopLeft("ChipO" + i, _contentRoot, 0f, 0f, 10f, lineH);
                CascadeUI.Outline(outline, AccentLine, 17, 1);
                TextMeshProUGUI label = CascadeUI.Label(_contentRoot, "ChipT" + i, e.Label, 15f, TextCol, 0f, 0f, 10f, lineH, TextAlignmentOptions.Left);
                TextMeshProUGUI x2 = CascadeUI.Label(_contentRoot, "ChipX" + i, "×", 18f, Accent, 0f, 0f, 18f, lineH, TextAlignmentOptions.Center, true);

                float textW = Mathf.Min(TextWidth(label) + 2f, right - left - 50f);
                float wch = 14f + textW + 6f + 18f + 10f;
                if (cx + wch > right && cx > left) { cx = left; cy += lineH + gap; }
                SetRect(chip, cx, cy, wch, lineH);
                SetRect(outline, cx, cy, wch, lineH);
                SetRect(label.rectTransform, cx + 14f, cy, textW, lineH);
                SetRect(x2.rectTransform, cx + 14f + textW + 6f, cy - 1f, 18f, lineH);
                AddHit(cx, cy, wch, lineH, e.Click, img, AccentSoft, AccentHi);
                cx += wch + gap;
                shown++;
            }
            if (shown == 0)
            {
                CascadeUI.Label(_contentRoot, "QEmpty", "Nothing on. Turn mods on from the tabs on the left.", 15f, DimCol, left, cy, cw - pad * 2f, lineH, TextAlignmentOptions.Left);
            }
            float cardH = cy + lineH + pad - cardY;
            SetRect(card, x, cardY, cw, cardH);
            SetRect(cardO, x, cardY, cw, cardH);
            y = cardY + cardH + 14f;

            // "SHORTCUTS"
            var shortcuts = new List<Entry>
            {
                new Entry { Label = "Turn all mods off", TagKind = 4, Click = ModRegistry.DisableAll },
                new Entry { Label = "Flow settings", TagKind = 4, Click = OpenFlowSettings },
                new Entry { Label = "Save settings", TagKind = 4, Click = () => _menu.SaveAllSettings() },
            };
            float sh = 44f + 8f + shortcuts.Count * 52f;
            RectTransform sCard = CascadeUI.TopLeft("SCard", _contentRoot, x, y, cw, sh);
            CascadeUI.Image(sCard, CascadeSprites.Rounded(14), Card);
            CascadeUI.Outline(CascadeUI.TopLeft("SCardO", _contentRoot, x, y, cw, sh), CardLine, 14, 1);
            CascadeUI.Label(_contentRoot, "SHdr", "SHORTCUTS", 13f, FaintCol, x + pad, y + 14f, 300f, 22f, TextAlignmentOptions.Left, true);
            float ry = y + 44f;
            for (int k = 0; k < shortcuts.Count; k++)
            {
                BuildRow(shortcuts[k], 1000 + k, x + 8f, ry, cw - 16f, 52f);
                ry += 52f;
            }
            y += sh + 14f;
        }

        private void ShowRig(bool show, float x, float y)
        {
            if (!show)
            {
                if (_rigRect != null && _rigRect.gameObject.activeSelf) _rigRect.gameObject.SetActive(false);
                return;
            }
            if (_rigRect == null)
            {
                _rigRect = CascadeUI.TopLeft("Rig", _scrollRoot, x, y, 300f, 340f);
                CascadeUI.Image(_rigRect, CascadeSprites.Rounded(14), Card);
                RectTransform edge = CascadeUI.TopLeft("RigO", _rigRect, 0f, 0f, 300f, 340f);
                CascadeUI.Outline(edge, CardLine, 14, 1);
                CascadeUI.Label(_rigRect, "RigT", "YOUR MONKE", 13f, FaintCol, 20f, 14f, 260f, 22f, TextAlignmentOptions.Left, true);
                RectTransform raw = CascadeUI.TopLeft("RigTex", _rigRect, 12f, 44f, 276f, 284f);
                _rigImage = raw.gameObject.AddComponent<RawImage>();
                _rigImage.raycastTarget = false;
            }
            _rigRect.anchoredPosition = new Vector2(x, -y);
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

            var root = new GameObject("CascadeFlowMenu");
            if (Plugin.Root != null) root.transform.SetParent(Plugin.Root.transform, false);
            _canvasRect = root.AddComponent<RectTransform>();
            _canvas = root.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 112;
            _scaler = root.AddComponent<CanvasScaler>();
            root.AddComponent<GraphicRaycaster>();
            _canvasRect.sizeDelta = new Vector2(W, H);

            _panel = CascadeUI.Rect("Panel", _canvasRect);
            _panel.anchorMin = _panel.anchorMax = _panel.pivot = new Vector2(0.5f, 0.5f);
            _panel.sizeDelta = new Vector2(W, H);
            _panel.anchoredPosition = Vector2.zero;
            _group = _panel.gameObject.AddComponent<CanvasGroup>();

            // Panel background + outline on separate nodes.
            RectTransform bg = CascadeUI.TopLeft("Bg", _panel, 0f, 0f, W, H);
            CascadeUI.Image(bg, CascadeSprites.Rounded(22), Bg);

            // Sidebar background: below the header, square on top, rounded bottom-left.
            RectTransform side = CascadeUI.TopLeft("Side", _panel, 0f, HeaderH, SideW, H - HeaderH);
            CascadeUI.Image(side, CascadeSprites.Rounded(22), SideBg);
            RectTransform sideTop = CascadeUI.TopLeft("SideTop", _panel, 0f, HeaderH, SideW, 40f);
            CascadeUI.Image(sideTop, CascadeSprites.White(), SideBg, Image.Type.Simple);
            RectTransform sideDiv = CascadeUI.TopLeft("SideDiv", _panel, SideW - 1f, HeaderH, 1f, H - HeaderH);
            CascadeUI.Image(sideDiv, CascadeSprites.White(), Divider, Image.Type.Simple);

            // Scrolling viewports, clipped with a stencil mask (works when rotated in VR).
            RectTransform sideView = CascadeUI.TopLeft("SideView", _panel, 0f, HeaderH, SideW - 1f, H - HeaderH - 6f);
            CascadeUI.Clip(sideView);
            _sideRoot = CascadeUI.TopLeft("SideRoot", sideView, 0f, 0f, SideW, H);

            RectTransform contentView = CascadeUI.TopLeft("ContentView", _panel, SideW, HeaderH, W - SideW, H - HeaderH - 6f);
            CascadeUI.Clip(contentView);
            _scrollRoot = CascadeUI.TopLeft("ScrollRoot", contentView, 0f, 0f, W - SideW, H - HeaderH);
            _contentRoot = CascadeUI.TopLeft("ContentRoot", _scrollRoot, 0f, 0f, W - SideW, H - HeaderH);

            _headerRoot = CascadeUI.TopLeft("HeaderRoot", _panel, 0f, 0f, W, HeaderH);

            RectTransform edge = CascadeUI.TopLeft("Edge", _panel, 0f, 0f, W, H);
            CascadeUI.Outline(edge, Divider, 22, 1);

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
            if (_canvasRect != null) Destroy(_canvasRect.gameObject);
            if (_laser != null) Destroy(_laser.gameObject);
            if (_dot != null) Destroy(_dot.gameObject);
        }
    }
}
