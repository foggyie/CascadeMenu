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
    /// Fateful UI (Menu style 4): a rebuild of Fateful's dark glass menu on
    /// Nonsense's own widget layer, matching the real window geometry.
    ///
    ///   ┌──────────────────────────────────────────────────────────┐
    ///   │ Fateful    (Home  Modules  Configs  Players ...)   ⌕  ⚙   │
    ///   │ ──────────────────────────────────────────────────────── │
    ///   │ (All  Movement  Flight)                                   │
    ///   │ ┌──────────────────────────────────────────────────────┐ │
    ///   │ │ Double jump                              [switch]    │ │
    ///   │ │ Walk speed                               <  2.4  >   │ │
    ///   │ └──────────────────────────────────────────────────────┘ │
    ///   └──────────────────────────────────────────────────────────┘
    ///               ( ☰   ─   ▢   ✕ )   floating window bar
    ///
    /// It shows the same pages as every other style (built from
    /// <see cref="PageLines"/>), so switching styles never loses features.
    /// </summary>
    internal sealed partial class FatefulMenu : MonoBehaviour
    {
        // Window geometry, from Fateful/Core/UI/Menu/FatefulMenu.cs + WindowBar.cs.
        internal const float W = 920f;
        internal const float H = 580f;
        internal const float BarW = 149f;
        internal const float BarH = 38f;
        internal const float BarGap = 12f;

        /// <summary>Panel plus the floating window bar below it.</summary>
        internal const float FrameH = 638f;

        internal const float HeaderH = 58f;
        internal const float ViewH = H - HeaderH;
        internal const float ContentW = 880f;
        internal const float ViewportH = 470f;
        internal const float RowH = 52f;
        internal const float RowGap = 8f;
        internal const string FatefulGroup = "Fateful";

        private NonsenseMenuBehaviour _menu;
        private MenuConfig _config;

        private bool _open;
        private bool _screen = true;
        private bool _placed;
        private Vector3 _localPosition;
        private Quaternion _localRotation = Quaternion.identity;
        private bool _grabbing;
        private Transform _grabHand;
        private Vector3 _grabPosition;
        private Quaternion _grabRotation;

        private Canvas _canvas;
        private CanvasScaler _scaler;
        private RectTransform _canvasRect;
        private RectTransform _panel;
        private RectTransform _body;
        private CanvasGroup _bodyGroup;

        // Navigation.
        private int _tab;
        private int _sub;
        private float _contentHeight;

        // Search.
        private string _query = string.Empty;
        private bool _searchFocused;
        private float _searchT;

        // Scrolling (fast scroll, drag + inertia, scrollbar thumb).
        private float _scroll;
        private float _scrollTarget;
        private float _scrollVel;
        private float _scrollMax;
        private float _scrollActivity;
        private bool _scrollHot;
        private bool _scrollDrag;
        private bool _pressThumb;
        private bool _pressScroll;
        private bool _pressMoved;
        private float _pressStart;
        private float _thumbGrab;
        private float _thumbTop;
        private float _thumbH;

        // Window folding (minimise to the little tile).
        private bool _minimized;
        private float _fold;

        // Content caching.
        private List<NonsensePage> _pages;
        private float _pagesAt = -100f;
        private readonly List<PageLine> _lines = new List<PageLine>();
        private string _signature = string.Empty;
        private float _nextCheck;
        private bool _dirty = true;

        // Pointer.
        private readonly List<FatefulHit> _chromeHits = new List<FatefulHit>();
        private readonly List<FatefulHit> _rowHits = new List<FatefulHit>();
        private FatefulHit _hover;
        private FatefulHit _pressHit;
        private Vector2 _pressLocal;
        private bool _down;
        private bool _wasDown;
        private float _stickLatch;

        // VR laser.
        private LineRenderer _laser;
        private bool _hasSmooth;
        private Vector3 _origin;
        private Vector3 _direction;

        // PC window dragging.
        private Vector2 _screenPos = Vector2.zero;
        private bool _dragging;
        private Vector2 _dragScreen;
        private Vector2 _dragStartPos;
        private bool _cursorSaved;
        private CursorLockMode _savedLock;
        private bool _savedVisible;

        private sealed class FatefulHit
        {
            public RectTransform Rect;
            public Action Click;
            public Action<bool> Hover;
            public Action<float> Drag;
            public bool Row;
            public bool KeepsFocus;
        }

        internal bool IsOpen => _open;

        internal bool IsTyping => _open && !_minimized && (_searchFocused || _edit != null);

        // Inline text field editing (room name, custom text...): typed with the
        // PC keyboard or Fateful's own on-screen keyboard, never a pop-out.
        private PageLine _edit;
        private string _editLabel;
        private string _editText = string.Empty;
        private bool _revealEdit;

        private bool IsEditing(PageLine line)
        {
            return _edit != null && line != null && line.TextSet != null && line.Label == _editLabel;
        }

        private void BeginEdit(PageLine line)
        {
            if (line == null || line.TextSet == null) return;
            _searchFocused = false;
            _edit = line;
            _editLabel = line.Label;
            try { _editText = line.TextGet != null ? line.TextGet() ?? string.Empty : string.Empty; }
            catch { _editText = string.Empty; }
            MenuSearch.Discard();
            _revealEdit = true;
            _dirty = true;
        }

        private void EndEdit(bool commit)
        {
            if (_edit == null) return;
            PageLine line = _edit;
            string text = _editText;
            _edit = null;
            _editLabel = null;
            _dirty = true;
            if (!commit || line.TextSet == null) return;
            try { line.TextSet(text); }
            catch (Exception exception) { Plugin.Log?.LogWarning("Fateful text: " + exception.Message); }
        }

        private void PressEditKey(string key)
        {
            if (_edit == null) return;
            int max = Mathf.Max(1, _edit.TextMax);
            switch (key)
            {
                case "DONE": EndEdit(true); return;
                case "DEL": if (_editText.Length > 0) _editText = _editText.Substring(0, _editText.Length - 1); break;
                case "CLEAR": _editText = string.Empty; break;
                case "SPACE": if (_editText.Length < max) _editText += " "; break;
                default: if (_editText.Length < max) _editText += key; break;
            }
            _dirty = true;
        }

        internal void Initialize(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            _menu = menu;
            _config = config;
            FatefulPalette.SetAccent(config != null ? config.FatefulAccent.Value : 0);
        }

        internal void Toggle()
        {
            SetOpen(!_open);
        }

        internal void SetOpen(bool open)
        {
            if (_open == open) return;
            _open = open;
            if (open)
            {
                EnsureCanvas();
                if (_menu != null) _menu.HidePointer();
                _minimized = false;
                _fold = 0f;
                _dirty = true;
                _placed = false;
                _panel.gameObject.SetActive(true);
                ApplyMode(!NonsenseMenuBehaviour.IsVrActive());
                if (_screen) FreeCursor();
                else Place();
            }
            else
            {
                if (_panel != null) _panel.gameObject.SetActive(false);
                if (_laser != null) _laser.enabled = false;
                if (_cursorDot != null) _cursorDot.gameObject.SetActive(false);
                _grabbing = false;
                _dragging = false;
                _minimized = false;
                _fold = 0f;
                _searchFocused = false;
                EndEdit(false);
                FatefulTurnLock.Set(false);
                RestoreCursor();
            }
        }

        /// <summary>Folds the menu down to the little always-there tile.</summary>
        private void SetMinimized(bool on)
        {
            if (_minimized == on) return;
            _minimized = on;
            _searchFocused = false;
            _scrollDrag = false;
            _pressHit = null;
            _dragging = false;
            _dirty = true;

            // Keep the tile that hangs 318 px below the panel on screen.
            if (on && _screen && _panel != null)
            {
                float scale = Mathf.Max(0.0001f, _canvas != null ? _canvas.scaleFactor : 1f);
                float minY = -Screen.height * 0.5f / scale + 630f;
                if (_screenPos.y < minY)
                {
                    _screenPos.y = minY;
                    _panel.anchoredPosition = ClampScreen(_screenPos);
                }
            }

            if (!on) _body.gameObject.SetActive(true);
        }

        // -----------------------------------------------------------------
        // Frame
        // -----------------------------------------------------------------
        private void LateUpdate()
        {
            if (!_open) return;
            if (_config == null || _config.MenuStyle.Value != 4)
            {
                SetOpen(false);
                return;
            }

            try
            {
                // The Fateful laser is the only pointer while this menu is up.
                if (_menu != null) _menu.HidePointer();
                FatefulPalette.SetAccent(_config.FatefulAccent.Value);

                Keyboard keyboard = Keyboard.current;
                if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                {
                    if (_minimized) SetMinimized(false);
                    else if (_edit != null) EndEdit(false);
                    else if (_searchFocused) { _searchFocused = false; _dirty = true; }
                    else { SetOpen(false); return; }
                }

                bool screen = !NonsenseMenuBehaviour.IsVrActive();
                if (screen != _screen) ApplyMode(screen);

                // The thumbstick scrolls and switches tabs here, so the game
                // must not turn the player with it while the menu is open.
                FatefulTurnLock.Set(!screen);

                if (screen) ScreenInput();
                else VrInputUpdate();

                if (_edit != null)
                {
                    if (MenuSearch.ReadText(ref _editText, Mathf.Max(1, _edit.TextMax))) _dirty = true;
                    if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                        EndEdit(true);
                }
                else if (_searchFocused)
                {
                    if (MenuSearch.ReadKeyboard(ref _query))
                    {
                        _scroll = 0f;
                        _scrollTarget = 0f;
                        _dirty = true;
                    }
                }
                else
                {
                    MenuSearch.Discard();
                    ScrollKeys(keyboard);
                }

                float dt = Time.unscaledDeltaTime;
                Refresh();
                TickSubtabs(dt);
                TickTabs(dt);
                TickSearch(dt);
                TickFold(dt);
                TickScroll(dt);
                RefreshChrome();
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Fateful menu: " + exception);
            }
        }

        private void ScrollKeys(Keyboard keyboard)
        {
            if (keyboard == null || _minimized) return;
            if (keyboard.pageDownKey.wasPressedThisFrame) ScrollBy(ViewportH * 0.85f);
            if (keyboard.pageUpKey.wasPressedThisFrame) ScrollBy(-ViewportH * 0.85f);
            if (keyboard.homeKey.wasPressedThisFrame) { _scrollTarget = 0f; _scrollActivity = 1f; }
            if (keyboard.endKey.wasPressedThisFrame) { _scrollTarget = _scrollMax; _scrollActivity = 1f; }
        }

        // -----------------------------------------------------------------
        // Placement (VR world panel, PC screen window)
        // -----------------------------------------------------------------
        private static float PlayerScale => MenuAnchor.PlayerScale;

        /// <summary>Pixel scale of the PC window: 1:1 when it fits, shrunk on small screens.</summary>
        private static float ScreenScale
        {
            get
            {
                float fit = Mathf.Min(Screen.width * 0.96f / W, Screen.height * 0.94f / FrameH);
                return Mathf.Clamp(fit, 0.5f, 1.25f);
            }
        }

        private static Transform Anchor
        {
            get
            {
                return GorillaLocomotion.GTPlayer.Instance != null
                    ? GorillaLocomotion.GTPlayer.Instance.transform
                    : null;
            }
        }

        private void ApplyMode(bool screen)
        {
            if (_canvas == null || _panel == null) return;
            _screen = screen;

            if (screen)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.worldCamera = null;
                if (_scaler != null)
                {
                    _scaler.enabled = true;
                    _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                    _scaler.scaleFactor = ScreenScale;
                }
                _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 0.5f);
                _panel.pivot = new Vector2(0.5f, 0.5f);
                _panel.localScale = Vector3.one;
                _canvasRect.localScale = Vector3.one;
                _panel.anchoredPosition = ClampScreen(_screenPos);
                if (_body != null) _body.localScale = Vector3.one;
                if (_laser != null) _laser.enabled = false;
                if (_cursorDot != null) _cursorDot.gameObject.SetActive(false);
                FreeCursor();
            }
            else
            {
                _canvas.renderMode = RenderMode.WorldSpace;
                _canvas.worldCamera = NonsenseMenuBehaviour.ResolveViewCamera();
                if (_scaler != null) _scaler.enabled = false;
                _canvasRect.sizeDelta = new Vector2(W, FrameH);
                _canvasRect.pivot = new Vector2(0.5f, 0.5f);
                _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 0.5f);
                _panel.pivot = new Vector2(0.5f, 0.5f);
                _panel.anchoredPosition = Vector2.zero;
                if (_body != null) _body.localScale = Vector3.one;
                Resize();
                RestoreCursor();
                Place();
            }
        }

        private Vector2 ClampScreen(Vector2 position)
        {            if (_canvas == null) return position;
            float scale = Mathf.Max(0.0001f, _canvas.scaleFactor);
            float halfW = Screen.width * 0.5f / scale;
            float halfH = Screen.height * 0.5f / scale;
            position.x = Mathf.Clamp(position.x, -halfW + 80f, halfW - 80f);
            position.y = Mathf.Clamp(position.y, -halfH + 80f, halfH - 80f);
            return position;
        }

        private void Resize()
        {
            if (_config == null || _canvasRect == null) return;
            float meters = Mathf.Clamp(_config.FatefulSize.Value, 0.4f, 1.8f) * PlayerScale;
            float scale = meters / W;
            _canvasRect.localScale = new Vector3(scale, scale, scale);
        }

        private void Place()
        {
            Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
            if (camera == null || _canvasRect == null) return;
            MenuAnchor.GetPose(_config, camera, out Vector3 position, out Quaternion rotation);
            _canvasRect.SetPositionAndRotation(position, rotation);
            Resize();
            StorePose();
        }

        private void StorePose()
        {
            Transform anchor = Anchor;
            if (anchor == null || _canvasRect == null) return;
            _localPosition = anchor.InverseTransformPoint(_canvasRect.position);
            _localRotation = Quaternion.Inverse(anchor.rotation) * _canvasRect.rotation;
            _placed = true;
        }

        private void Follow()
        {
            Resize();
            if (_grabbing) return;
            Transform anchor = Anchor;
            if (anchor == null || _canvasRect == null) return;
            if (!_placed)
            {
                Place();
                return;
            }

            Vector3 target = anchor.TransformPoint(_localPosition);
            Quaternion rotation = anchor.rotation * _localRotation;
            Transform panel = _canvasRect;
            if ((panel.position - target).sqrMagnitude > 4f)
            {
                panel.SetPositionAndRotation(target, rotation);
                return;
            }
            float k = 1f - Mathf.Exp(-28f * Time.unscaledDeltaTime);
            panel.SetPositionAndRotation(Vector3.Lerp(panel.position, target, k),
                Quaternion.Slerp(panel.rotation, rotation, k));
        }

        // -----------------------------------------------------------------
        // PC pointer: mouse ray, wheel, drag-to-scroll, drag the window
        // -----------------------------------------------------------------
        private void ScreenInput()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            KeepCursorFree();

            Vector2 screen = mouse.position.ReadValue();
            bool inside = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _panel, screen, null, out Vector2 local);
            inside = inside && InsideFrame(local);

            bool click = mouse.leftButton.isPressed;
            bool pressed = click && !_down;
            _down = click;

            if (_dragging)
            {
                if (!click)
                {
                    _dragging = false;
                }
                else
                {
                    float scale = Mathf.Max(0.0001f, _canvas.scaleFactor);
                    _screenPos = ClampScreen(_dragStartPos + (screen - _dragScreen) / scale);
                    _panel.anchoredPosition = _screenPos;
                    SetHover(null);
                }
            }

            bool clicked = Pointer(inside, local, click);

            // Empty header space drags the PC window around.
            if (pressed && inside && !clicked && !_minimized && local.y > HeaderTop &&
                (HitAt(local) == null))
            {
                _dragging = true;
                _dragScreen = screen;
                _dragStartPos = _panel.anchoredPosition;
            }

            float wheel = mouse.scroll.ReadValue().y;
            if (inside && Mathf.Abs(wheel) > 0.01f)
            {
                if (_tabTrack != null && ContainsLocal(_tabTrack, local))
                {
                    _tabFollow = false;
                    _tabTarget -= wheel * 1.2f;
                }
                else if (_subBar != null && _subBar.gameObject.activeInHierarchy &&
                         ContainsLocal(_subBar, local))
                {
                    SubScrollBy(-wheel * 0.6f);
                }
                else
                {
                    ScrollBy(-wheel * 1.6f);
                }
            }
        }

        private float HeaderTop => FrameH * 0.5f - HeaderH;

        // -----------------------------------------------------------------
        // VR pointer: laser + trigger, grip grabs the panel
        // -----------------------------------------------------------------
        private void VrInputUpdate()
        {
            Follow();

            bool left = _config.FatefulPointer.Value == 0;
            if (GorillaTagger.Instance == null) return;
            Transform hand = left ? GorillaTagger.Instance.leftHandTransform : GorillaTagger.Instance.rightHandTransform;
            if (hand == null) return;

            Vector3 rawOrigin = hand.position + hand.forward * (0.04f * PlayerScale);
            float smoothing = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
            if (!_hasSmooth)
            {
                _origin = rawOrigin;
                _direction = hand.forward;
                _hasSmooth = true;
            }
            _origin = Vector3.Lerp(_origin, rawOrigin, smoothing);
            _direction = Vector3.Slerp(_direction, hand.forward, smoothing).normalized;

            ControllerInputPoller poller = ControllerInputPoller.instance;
            float trigger = poller != null
                ? (left ? poller.leftControllerIndexFloat : poller.rightControllerIndexFloat)
                : 0f;
            bool click = VrInput.Held(left ? VrButton.LeftTrigger : VrButton.RightTrigger) ||
                         trigger > (_down ? 0.35f : 0.6f);
            bool grip = VrInput.Held(left ? VrButton.LeftGrip : VrButton.RightGrip) ||
                        (poller != null && (left ? poller.leftControllerGripFloat : poller.rightControllerGripFloat) > 0.5f);

            Vector2 stick = left ? VrInput.LeftStick() : VrInput.RightStick();
            if (!_minimized && Mathf.Abs(stick.y) > 0.2f)
            {
                // Fast scroll: much quicker than a page per second, and it
                // keeps momentum after release.
                ScrollBy(-stick.y * 1100f * Time.unscaledDeltaTime);
            }
            if (Mathf.Abs(stick.x) > 0.7f && Time.unscaledTime > _stickLatch)
            {
                _stickLatch = Time.unscaledTime + 0.25f;
                SwitchTab(stick.x > 0f ? 1 : -1);
            }

            Vector3 hitWorld;
            Vector2 local;
            bool onPanel = RayToPanel(_origin, _direction, out hitWorld, out local);

            Transform other = left ? GorillaTagger.Instance.rightHandTransform : GorillaTagger.Instance.leftHandTransform;
            bool otherGrip = other != null && VrInput.Held(left ? VrButton.RightGrip : VrButton.LeftGrip);

            if (!_grabbing)
            {
                Transform grab = null;
                if (grip && onPanel) grab = hand;
                else if (otherGrip && NearPanel(other)) grab = other;
                if (grab != null)
                {
                    _grabbing = true;
                    _grabHand = grab;
                    _grabPosition = grab.InverseTransformPoint(_canvasRect.position);
                    _grabRotation = Quaternion.Inverse(grab.rotation) * _canvasRect.rotation;
                    Buzz(grab == GorillaTagger.Instance.leftHandTransform, 0.25f);
                }
            }
            else
            {
                bool still = _grabHand == hand ? grip : otherGrip;
                if (!still || _grabHand == null)
                {
                    _grabbing = false;
                    StorePose();
                }
                else
                {
                    _canvasRect.SetPositionAndRotation(_grabHand.TransformPoint(_grabPosition),
                        _grabHand.rotation * _grabRotation);
                    onPanel = RayToPanel(_origin, _direction, out hitWorld, out local);
                }
            }

            bool pressed = click && !_down;
            _down = click;
            if (Pointer(onPanel && !_grabbing, local, click) && pressed) Buzz(left, 0.3f);

            // A click can close the menu (window bar X): don't redraw the
            // laser or cursor dot for a menu that is gone.
            if (!_open)
            {
                if (_laser != null) _laser.enabled = false;
                if (_cursorDot != null) _cursorDot.gameObject.SetActive(false);
                return;
            }

            ShowCursorDot(onPanel && !_grabbing, local, click);
            DrawLaser(_origin, onPanel ? hitWorld : _origin + _direction * (0.6f * PlayerScale), onPanel, click || _grabbing);
        }

        private RectTransform _cursorDot;
        private Image _cursorFill;

        /// <summary>
        /// A dot drawn as the last child of the panel, so it always sits on top
        /// of every row and shows exactly where the laser will click.
        /// </summary>
        private void ShowCursorDot(bool show, Vector2 local, bool pressed)
        {
            if (_cursorDot == null)
            {
                if (_panel == null) return;
                _cursorDot = Node("PointerDot", _panel, 0f, 0f, 14f, 14f);
                _cursorFill = Box(_cursorDot, Color.white, 7);
                var ring = Node("Ring", _cursorDot, -3f, -3f, 20f, 20f);
                NonsenseUI.Outline(ring, new Color(0f, 0f, 0f, 0.85f), 10, 2);
                foreach (Graphic g in _cursorDot.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            }
            if (_cursorDot.GetSiblingIndex() != _panel.childCount - 1) _cursorDot.SetAsLastSibling();
            if (_cursorDot.gameObject.activeSelf != show) _cursorDot.gameObject.SetActive(show);
            if (!show) return;
            _cursorDot.anchoredPosition = new Vector2(local.x + W * 0.5f - 7f, -(FrameH * 0.5f - local.y) - 7f);
            _cursorFill.color = pressed ? FatefulPalette.Accent : Color.white;
        }

        private bool RayToPanel(Vector3 origin, Vector3 direction, out Vector3 hitWorld, out Vector2 local)
        {
            hitWorld = origin + direction;
            local = Vector2.zero;
            if (_panel == null) return false;

            Vector3 lo = _panel.InverseTransformPoint(origin);
            Vector3 ld = _panel.InverseTransformVector(direction);
            if (Mathf.Abs(ld.z) < 1e-6f) return false;
            float t = -lo.z / ld.z;
            if (t <= 0f) return false;
            Vector3 point = lo + ld * t;
            var flat = new Vector2(point.x, point.y);
            if (!InsideFrame(flat)) return false;
            hitWorld = _panel.TransformPoint(point);
            local = flat;
            return true;
        }

        // -----------------------------------------------------------------
        // Shared hover / click / drag handling
        // -----------------------------------------------------------------
        /// <summary>
        /// One pointer frame. Presses are deferred to release so a vertical
        /// drag can turn into a fast scroll without firing the row.
        /// </summary>
        private bool Pointer(bool inside, Vector2 local, bool down)
        {
            if (!inside)
            {
                if (_wasDown) EndPress();
                SetHover(null);
                _wasDown = down;
                return false;
            }

            FatefulHit hit = HitAt(local);
            bool clicked = false;

            if (down && !_wasDown)
            {
                _pressHit = hit;
                if (hit == null && _searchFocused)
                {
                    _searchFocused = false;
                    _dirty = true;
                }
                if (hit == null && _edit != null) EndEdit(true);
                _pressLocal = local;
                _pressMoved = false;
                _pressStart = _scrollTarget;
                _scrollVel = 0f;
                _pressThumb = hit != null && hit == _scrollHammerHit && OnThumb(local);
                // Keys and other window chrome never start a drag-scroll, so a
                // shaky laser can't turn a key press into a scroll.
                bool chrome = hit != null && hit != _scrollHammerHit && _chromeHits.Contains(hit);
                _pressScroll = !_pressThumb && !chrome && hit?.Drag == null &&
                               (ViewportContains(local) || (hit != null && hit == _scrollHammerHit)) &&
                               _scrollMax > 0.5f;
                if (_pressThumb)
                {
                    Vector2 vp = ToLocal(_viewport, local);
                    _thumbGrab = (_viewport.rect.yMax - vp.y) - _thumbTop;
                }
            }
            else if (down)
            {
                if (_pressHit != null && _pressHit.Drag != null)
                {
                    float dx = local.x - _pressLocal.x;
                    if (Mathf.Abs(dx) > 0.5f)
                    {
                        _pressHit.Drag(dx);
                        _pressLocal.x = local.x;
                        _pressMoved = true;
                    }
                    SetHover(hit);
                    _wasDown = down;
                    return false;
                }

                float dy = local.y - _pressLocal.y;
                if (!_pressMoved && Mathf.Abs(dy) > 9f)
                {
                    _pressMoved = true;
                    if (_pressThumb || _pressScroll)
                    {
                        _scrollDrag = true;
                        _pressHit = null;
                        SetHover(null);
                    }
                }

                if (_scrollDrag)
                {
                    if (_pressThumb) ScrollThumbTo(local);
                    else DragScrollBy(dy);
                }
                else
                {
                    SetHover(hit);
                }
            }
            else if (_wasDown)
            {
                if (_scrollDrag)
                {
                    EndScrollDrag();
                }
                else if (!_pressMoved && _pressHit != null && hit == _pressHit && _pressHit.Click != null)
                {
                    clicked = Click(_pressHit);
                }
                _pressHit = null;
                _pressThumb = false;
                _pressScroll = false;
                _pressMoved = false;
            }

            _wasDown = down;
            return clicked;
        }

        private void EndPress()
        {
            if (_scrollDrag) EndScrollDrag();
            _pressHit = null;
            _pressThumb = false;
            _pressScroll = false;
        }

        private bool Click(FatefulHit hit)
        {
            if (!hit.KeepsFocus)
            {
                _searchFocused = false;
                EndEdit(true);
            }
            MenuEvents.RaiseClicked();
            try
            {
                hit.Click();
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Fateful click: " + exception.Message);
            }
            _dirty = true;
            return true;
        }

        private void SetHover(FatefulHit hit)
        {
            if (ReferenceEquals(hit, _hover)) return;
            if (_hover != null && _hover.Hover != null) _hover.Hover(false);
            _hover = hit;
            if (_hover != null && _hover.Hover != null) _hover.Hover(true);
        }

        private bool OnThumb(Vector2 local)
        {
            if (_viewport == null || _scrollMax <= 0.5f) return false;
            Vector2 vp = ToLocal(_viewport, local);
            if (vp.x < _viewport.rect.xMax - 16f) return false;
            float fromTop = _viewport.rect.yMax - vp.y;
            return fromTop >= _thumbTop - 5f && fromTop <= _thumbTop + _thumbH + 5f;
        }

        private void DragScrollBy(float dy)
        {
            float max = _scrollMax;
            float target = _pressStart + dy;
            if (target < 0f) target *= 0.35f;
            else if (target > max) target = max + (target - max) * 0.35f;

            float dt = Mathf.Max(Time.unscaledDeltaTime, 0.001f);
            _scrollVel = Mathf.Lerp(_scrollVel, (target - _scrollTarget) / dt, 0.4f);
            _scrollTarget = target;
            _scroll = target;
            _scrollActivity = 1f;
        }

        private void ScrollThumbTo(Vector2 local)
        {
            Vector2 vp = ToLocal(_viewport, local);
            float fromTop = _viewport.rect.yMax - vp.y;
            float trackH = ViewportH - 6f;
            float usable = Mathf.Max(1f, trackH - _thumbH);
            float top = Mathf.Clamp(fromTop - _thumbGrab, 0f, usable);
            _scrollTarget = top / usable * _scrollMax;
            _scroll = _scrollTarget;
            _scrollActivity = 1f;
        }

        private void EndScrollDrag()
        {
            if (_scrollDrag)
            {
                _scrollTarget = Mathf.Clamp(_scroll + Mathf.Clamp(_scrollVel, -1800f, 1800f) * 0.16f,
                    0f, _scrollMax);
            }
            _scrollDrag = false;
        }

        private void ScrollBy(float delta)
        {
            _scrollTarget = Mathf.Clamp(_scrollTarget + delta, 0f, _scrollMax);
            _scrollActivity = 1f;
        }

        private void TickScroll(float dt)
        {
            _scrollMax = Mathf.Max(0f, _contentHeight - ViewportH);

            if (_scrollDrag)
            {
                _scroll = _scrollTarget;
            }
            else
            {
                _scrollTarget = Mathf.Clamp(_scrollTarget, 0f, _scrollMax);
                _scroll = Mathf.Lerp(_scroll, _scrollTarget, 1f - Mathf.Exp(-16f * dt));
                if (Mathf.Abs(_scroll - _scrollTarget) < 0.15f) _scroll = _scrollTarget;
            }

            if (_contentRect != null)
                _contentRect.anchoredPosition = new Vector2(0f, _scroll);

            float trackH = ViewportH - 6f;
            _thumbH = _scrollMax > 0.5f
                ? Mathf.Max(28f, trackH * ViewportH / Mathf.Max(1f, _contentHeight))
                : ViewportH;
            float usable = Mathf.Max(0f, trackH - _thumbH);
            _thumbTop = _scrollMax > 0.01f ? Mathf.Clamp01(_scroll / _scrollMax) * usable : 0f;

            _scrollActivity = Mathf.MoveTowards(_scrollActivity, 0f, dt * 0.9f);

            if (_scrollThumb != null)
            {
                _scrollThumb.sizeDelta = new Vector2(3f, _thumbH);
                _scrollThumb.anchoredPosition = new Vector2(W - 24f, -(HeaderH + 45f + _thumbTop));
                float alpha = _scrollMax > 0.5f
                    ? Mathf.Clamp01(_scrollActivity * 2f) * 0.55f + (_scrollHot ? 0.3f : 0f)
                    : 0f;
                var image = _scrollThumb.GetComponent<Image>();
                if (image != null) image.color = new Color(1f, 1f, 1f, alpha);
                if (_scrollThumb.gameObject.activeSelf != (_scrollMax > 0.5f))
                    _scrollThumb.gameObject.SetActive(_scrollMax > 0.5f);
            }

            if (_scrollHammer != null)
            {
                bool show = _scrollMax > 0.5f;
                if (_scrollHammer.gameObject.activeSelf != show)
                    _scrollHammer.gameObject.SetActive(show);
                if (show)
                {
                    _scrollHammer.sizeDelta = new Vector2(20f, _thumbH + 10f);
                    _scrollHammer.anchoredPosition = new Vector2(W - 26f, -(HeaderH + 42f - 2f + _thumbTop));
                }
            }
        }

        private void SwitchTab(int delta)
        {
            int count = SimpleTabs.Tabs.Length;
            if (count == 0) return;
            SetTab(((_tab + delta) % count + count) % count);
        }

        private void SetTab(int tab)
        {
            _query = string.Empty;
            _searchFocused = false;
            _tabFollow = true;
            if (_tab == tab)
            {
                _dirty = true;
                return;
            }
            _tab = tab;
            _sub = 0;
            _subSeen = -1;
            _scroll = 0f;
            _scrollTarget = 0f;
            _dirty = true;
            MenuEvents.RaisePageChanged();
        }

        private void OpenSettings()
        {
            SetTab(SettingsTab);
            _sub = 0;
            _subSeen = -1;
            _scroll = 0f;
            _scrollTarget = 0f;
            _dirty = true;
        }

        // -----------------------------------------------------------------
        // Content: the same pages as every other style
        // -----------------------------------------------------------------
        private List<NonsensePage> Pages()
        {
            if (_pages != null && Time.unscaledTime - _pagesAt <= 30f) return _pages;
            try
            {
                _pages = _menu.BuildPagesForImGui();
                if (_pages != null && _config != null && !_config.SimpleTabs.Value) SimpleTabs.Apply(_pages);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Fateful pages: " + exception.Message);
            }
            _pagesAt = Time.unscaledTime;
            _dirty = true;
            return _pages;
        }

        private NonsensePage CurrentPage()
        {
            return PageLines.TabPage(Pages(), _tab);
        }

        private List<string> SubTabs()
        {
            List<string> groups = PageLines.Groups(CurrentPage());
            if (_tab == SettingsTab && groups.Count > 0) groups.Insert(0, FatefulGroup);
            return groups;
        }

        private void BuildLines(List<string> groups)
        {
            _lines.Clear();
            PageLines.InlineText = true;
            try
            {
                BuildLinesInner(groups);
            }
            finally
            {
                PageLines.InlineText = false;
            }
        }

        private void BuildLinesInner(List<string> groups)
        {

            if (_query.Length > 0)
            {
                MenuSearch.Find(Pages(), _query, _lines);
                if (_lines.Count == 0)
                    _lines.Add(new PageLine { Label = "No matches for \"" + _query + "\"", Kind = LineKind.Info });
                return;
            }

            if (_tab == SettingsTab && groups.Count > 0)
            {
                string group = groups[Mathf.Clamp(_sub, 0, groups.Count - 1)];
                if (group == FatefulGroup)
                {
                    BuildFatefulSettings();
                    return;
                }
            }

            NonsensePage page = CurrentPage();
            if (page == null)
            {
                _lines.Add(new PageLine
                {
                    Label = "Open the Nonsense window",
                    Kind = LineKind.Action,
                    Value = () => "OPEN",
                    Click = () => _menu.SetMenuStyle(0)
                });
                return;
            }

            string active = groups.Count > 0 ? groups[Mathf.Clamp(_sub, 0, groups.Count - 1)] : null;
            PageLines.Build(page, active, _lines);
        }

        private void BuildFatefulSettings()
        {
            _lines.Add(new PageLine
            {
                Label = "Switch to Nonsense Window", Kind = LineKind.Action,
                Value = () => "USE", Click = () => _menu.SetMenuStyle(0)
            });
            _lines.Add(new PageLine
            {
                Label = "Switch to Glass Handheld", Kind = LineKind.Action,
                Value = () => "USE", Click = () => _menu.SetMenuStyle(1)
            });
            _lines.Add(new PageLine
            {
                Label = "Switch to Dear ImGui", Kind = LineKind.Action,
                Value = () => "USE", Click = () => _menu.SetMenuStyle(2)
            });
            _lines.Add(new PageLine
            {
                Label = "Switch to Wave", Kind = LineKind.Action,
                Value = () => "USE", Click = () => _menu.SetMenuStyle(3)
            });

            _lines.Add(new PageLine
            {
                Label = "Accent", Kind = LineKind.Value,
                Value = () => FatefulPalette.AccentName(_config.FatefulAccent.Value),
                Dec = () => _config.FatefulAccent.Value = (_config.FatefulAccent.Value + FatefulPalette.Presets.Length - 1) % FatefulPalette.Presets.Length,
                Inc = () => _config.FatefulAccent.Value = (_config.FatefulAccent.Value + 1) % FatefulPalette.Presets.Length,
                Click = () => _config.FatefulAccent.Value = (_config.FatefulAccent.Value + 1) % FatefulPalette.Presets.Length
            });
            _lines.Add(new PageLine
            {
                Label = "Pointer hand", Kind = LineKind.Value,
                Value = () => _config.FatefulPointer.Value == 0 ? "Left" : "Right",
                Dec = () => _config.FatefulPointer.Value = 0,
                Inc = () => _config.FatefulPointer.Value = 1,
                Click = () => _config.FatefulPointer.Value = _config.FatefulPointer.Value == 0 ? 1 : 0
            });
            _lines.Add(new PageLine
            {
                Label = "Size", Kind = LineKind.Value,
                Value = () => _config.FatefulSize.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m",
                Dec = () => _config.FatefulSize.Value = Mathf.Max(0.4f, _config.FatefulSize.Value - 0.1f),
                Inc = () => _config.FatefulSize.Value = Mathf.Min(1.8f, _config.FatefulSize.Value + 0.1f),
                Click = () => _config.FatefulSize.Value = Mathf.Min(1.8f, _config.FatefulSize.Value + 0.1f)
            });
            _lines.Add(new PageLine
            {
                Label = "Recenter window", Kind = LineKind.Action,
                Value = () => "DO", Click = Place
            });
            _lines.Add(new PageLine
            {
                Label = "Save settings", Kind = LineKind.Action,
                Value = () => "SAVE", Click = () => _menu.SaveAllSettings()
            });
            _lines.Add(new PageLine
            {
                Label = "Turn all mods off", Kind = LineKind.Action,
                Value = () => "OFF", Click = ModRegistry.DisableAll
            });
        }

        private int SettingsTab
        {
            get
            {
                for (int i = 0; i < SimpleTabs.Tabs.Length; i++)
                    if (string.Equals(SimpleTabs.Tabs[i].Name, "Settings", StringComparison.OrdinalIgnoreCase)) return i;
                return SimpleTabs.Tabs.Length - 1;
            }
        }

        /// <summary>Redraws only when something on screen actually changed.</summary>
        private void Refresh()
        {
            if (!_dirty && Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.25f;

            List<string> groups = SubTabs();
            if (_sub >= groups.Count) _sub = 0;

            BuildLines(groups);

            var signature = new StringBuilder(512);
            signature.Append(_tab).Append('|').Append(_sub).Append('|').Append(_query)
                .Append('|').Append(FatefulPalette.ToHex(FatefulPalette.Accent))
                .Append('|').Append(_editLabel).Append('|').Append(_edit != null ? _editText : string.Empty);
            for (int i = 0; i < _lines.Count; i++)
            {
                PageLine line = _lines[i];
                signature.Append('|').Append(line.Label).Append(':').Append((int)line.Kind)
                    .Append(':').Append(line.ValueText);
            }

            string text = signature.ToString();
            if (!_dirty && text == _signature) return;
            _signature = text;
            _dirty = false;
            List<string> shown = _query.Length > 0 ? new List<string>() : groups;
            RebuildRows(shown);
        }

        // -----------------------------------------------------------------
        // Cursor + helpers
        // -----------------------------------------------------------------
        private void FreeCursor()
        {
            if (!_cursorSaved)
            {
                _savedLock = Cursor.lockState;
                _savedVisible = Cursor.visible;
                _cursorSaved = true;
            }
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
            Cursor.lockState = _savedLock;
            Cursor.visible = _savedVisible;
            _cursorSaved = false;
        }

        private bool NearPanel(Transform hand)
        {
            if (_canvasRect == null) return false;
            Vector3 local = _canvasRect.InverseTransformPoint(hand.position);
            float depth = Mathf.Abs(local.z * _canvasRect.lossyScale.z);
            float halfW = W * 0.5f * _canvasRect.lossyScale.x;
            float halfH = FrameH * 0.5f * _canvasRect.lossyScale.y;
            return Mathf.Abs(local.x * _canvasRect.lossyScale.x) < halfW + 0.2f &&
                   Mathf.Abs(local.y * _canvasRect.lossyScale.y) < halfH + 0.2f &&
                   depth < 0.2f * PlayerScale;
        }

        private static void Buzz(bool left, float strength)
        {
            if (GorillaTagger.Instance != null) GorillaTagger.Instance.StartVibration(left, strength, 0.03f);
        }

        private void DrawLaser(Vector3 from, Vector3 to, bool hit, bool pressed)
        {
            if (_laser == null)
            {
                var go = new GameObject("FatefulLaser");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _laser = go.AddComponent<LineRenderer>();
                _laser.positionCount = 2;
                _laser.useWorldSpace = true;
                _laser.numCapVertices = 2;
                _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _laser.receiveShadows = false;
                Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                _laser.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 4000 };
            }
            Color start = pressed && hit
                ? Color.white
                : hit ? FatefulPalette.Accent : new Color(1f, 1f, 1f, 0.35f);
            _laser.enabled = true;
            _laser.SetPosition(0, from);
            _laser.SetPosition(1, to);
            _laser.startColor = start;
            _laser.endColor = new Color(start.r, start.g, start.b, hit ? 0.9f : 0f);
            float width = 0.004f * PlayerScale;
            _laser.startWidth = width;
            _laser.endWidth = width * (hit ? 1.5f : 0.5f);
        }

        private void OnDestroy()
        {
            FatefulTurnLock.Set(false);
            RestoreCursor();
            if (_laser != null && _laser.sharedMaterial != null) Destroy(_laser.sharedMaterial);
            if (_canvas != null) Destroy(_canvas.gameObject);
            if (_laser != null) Destroy(_laser.gameObject);
        }
    }
}
