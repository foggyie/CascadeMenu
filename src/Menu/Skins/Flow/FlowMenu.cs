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
    /// Flow (Menu style 6): a dark, feature-rich world-space panel in the style
    /// of modern VR mod menus — a left sidebar split into NOW and FEATURES with
    /// live "on" counts and a selection bar, a header with a wordmark and status
    /// pills, and content built from pill toggles, sliders and chips.
    ///
    /// Point with the hand laser and pull the trigger; grip to grab and move it;
    /// grip with BOTH hands to resize. Opening fades and scales it in so it
    /// "gets clearer" as it arrives, and closing reverses that.
    ///
    /// The design language is inspired by menus of this kind; the branding is
    /// Cascade's own, not a copy of any product's name or logo.
    /// </summary>
    internal sealed class FlowMenu : MonoBehaviour
    {
        private const float W = 1280f;
        private const float H = 820f;
        private const float HeaderH = 92f;
        private const float SideW = 300f;
        private const float Pad = 26f;

        // Palette ----------------------------------------------------------
        private static readonly Color Bg = new Color(0.047f, 0.047f, 0.058f, 1f);
        private static readonly Color SideBg = new Color(0.035f, 0.035f, 0.045f, 1f);
        private static readonly Color Card = new Color(0.088f, 0.088f, 0.104f, 1f);
        private static readonly Color CardSoft = new Color(0.12f, 0.12f, 0.14f, 1f);
        private static readonly Color Divider = new Color(1f, 1f, 1f, 0.07f);
        private static readonly Color TextCol = new Color(0.95f, 0.95f, 0.97f, 1f);
        private static readonly Color DimCol = new Color(0.52f, 0.53f, 0.58f, 1f);
        private static readonly Color FaintCol = new Color(0.40f, 0.41f, 0.46f, 1f);
        private static readonly Color OffTrack = new Color(0.17f, 0.17f, 0.20f, 1f);
        private static readonly Color Knob = new Color(0.80f, 0.81f, 0.85f, 1f);

        private static readonly Color[] Accents =
        {
            new Color(0.886f, 0.247f, 0.247f, 1f), // red
            new Color(0.231f, 0.510f, 0.965f, 1f), // blue
            new Color(0.612f, 0.345f, 0.957f, 1f), // purple
            new Color(0.259f, 0.745f, 0.408f, 1f), // green
            new Color(0.961f, 0.569f, 0.180f, 1f), // orange
        };
        private Color Accent { get { int i = _config != null ? _config.FlowAccent.Value : 0; return Accents[Mathf.Clamp(i, 0, Accents.Length - 1)]; } }
        private Color AccentSoft { get { Color c = Accent; c.a = 0.16f; return c; } }
        private Color AccentDim { get { Color c = Accent; c.a = 0.28f; return c; } }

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
            public float X, Y, Bw, Bh;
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
        private RectTransform _sideRoot;
        private RectTransform _contentRoot;
        private RectTransform _headerRoot;
        private bool _built;
        private bool _active;

        // open / close animation
        private float _vis;       // 0 hidden .. 1 shown
        private float _target;

        // nav / content
        private int _nav;
        private int _tab;
        private int _sub;
        private int _page;
        private string _query = string.Empty;
        private Func<Texture> _image;
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Hit> _hits = new List<Hit>();          // content + header
        private readonly List<Hit> _sideHits = new List<Hit>();      // sidebar (rebuilt with content)
        private List<CascadePage> _pages;
        private float _pagesAt = -100f;
        private readonly List<PageLine> _lines = new List<PageLine>();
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
        private float _stickLatch;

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
            if (_config == null || _config.MenuStyle.Value != 6) { _open = false; _target = 0f; }
            try
            {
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

                    if (NavKind(_nav) == 1) { if (MenuSearch.ReadKeyboard(ref _query)) { _page = 0; _dirty = true; } }
                    else MenuSearch.Discard();
                }
                else if (!screen)
                {
                    Follow();
                    HideLaser();
                }

                Refresh();
                UpdateRig();
            }
            catch (Exception e) { Plugin.Log?.LogError("Flow menu: " + e); }
        }

        private void ApplyVisual()
        {
            float e = _vis * _vis * (3f - 2f * _vis);   // smoothstep
            if (_group != null) _group.alpha = e;
            float s = Mathf.Lerp(0.92f, 1f, e);
            if (_panel != null) _panel.localScale = new Vector3(s, s, 1f);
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
                if (_scaler != null) { _scaler.enabled = true; _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; _scaler.scaleFactor = Mathf.Clamp(Screen.height / H * 0.85f, 0.5f, 2f); }
                _canvasRect.localScale = Vector3.one;
                _panel.anchoredPosition = Vector2.zero;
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

            Vector2 stick = left ? VrInput.LeftStick() : VrInput.RightStick();
            if (Mathf.Abs(stick.x) > 0.7f && Time.unscaledTime > _stickLatch) { _stickLatch = Time.unscaledTime + 0.3f; _page += stick.x > 0f ? 1 : -1; _dirty = true; }

            Vector3 hitWorld; Vector2 local;
            bool onPanel = RayToPanel(_origin, _direction, out hitWorld, out local);

            // Two-hand grip: resize. Both grips held => scale by hand distance.
            if (grip && otherGrip && other != null)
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
            Vector2 screen = mouse.position.ReadValue();
            bool inside = RectTransformUtility.ScreenPointToLocalPointInRectangle(_panel, screen, null, out Vector2 local);
            bool click = mouse.leftButton.isPressed;
            bool pressed = click && !_down;
            _down = click;
            PointerFrame(inside, local, pressed);
            float wheel = mouse.scroll.ReadValue().y;
            if (inside && Mathf.Abs(wheel) > 0.01f) { _page += wheel < 0f ? 1 : -1; _dirty = true; }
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
            Hit found = null;
            if (inside) found = Find(_hits, tx, ty) ?? Find(_sideHits, tx, ty);
            if (!ReferenceEquals(found, _hover))
            {
                if (_hover != null && _hover.Highlight != null) _hover.Highlight.color = _hover.Base;
                _hover = found;
                if (_hover != null && _hover.Highlight != null) _hover.Highlight.color = _hover.Over;
            }
            if (found != null && found.Scrub != null && _down)
            {
                float frac = (tx - found.X) / Mathf.Max(1f, found.Bw);
                found.Scrub(Mathf.Clamp01(frac));
                _dirty = true;
                return pressed;   // haptic on the first press only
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

        private static Hit Find(List<Hit> hits, float x, float y)
        {
            for (int i = 0; i < hits.Count; i++)
            {
                Hit h = hits[i];
                if (x >= h.X && x <= h.X + h.Bw && y >= h.Y && y <= h.Y + h.Bh) return h;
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
        private static string[] FeatureTabs { get { return SimpleTabs.TabNames(); } }
        private static int NavCount { get { return NowItems.Length + FeatureTabs.Length + 1; } }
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
            int ti = nav - FeatureStart;
            string[] f = FeatureTabs;
            return ti >= 0 && ti < f.Length ? f[ti] : "Menu";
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
            if (NavKind(_nav) != 3) return new List<string>();
            List<string> groups = PageLines.Groups(CurrentPage());
            if (string.Equals(NavName(_nav), "Settings", StringComparison.OrdinalIgnoreCase)) groups.Insert(0, "Flow");
            return groups;
        }

        private void BuildEntries(List<string> subTabs)
        {
            _entries.Clear();
            _image = null;
            switch (NavKind(_nav))
            {
                case 0: BuildQuick(); return;
                case 1: BuildSearch(); return;
                case 2: BuildRoom(); return;
                case 4: BuildProfile(); return;
            }

            _tab = _nav - FeatureStart;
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
            _entries.Add(new Entry { Header = true, Label = "Active now" });
            int count = 0;
            foreach (Mod mod in ModRegistry.DiscoveredMods)
            {
                if (mod == null || !mod.Enabled) continue;
                Mod captured = mod;
                _entries.Add(new Entry { Label = mod.Name, Tag = "OFF", TagKind = 1, Click = () => ModRegistry.SetEffect(captured, false) });
                if (++count >= 40) break;
            }
            if (count == 0) _entries.Add(new Entry { Label = "Nothing is on. Turn mods on from the tabs on the left.", TagKind = 0 });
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
            _entries.Add(new Entry { Header = true, Label = "Search features" });
            if (q.Length == 0) { _entries.Add(new Entry { Label = "Type on your keyboard to search", TagKind = 0 }); return; }
            string key = "s|" + q + "|" + _pagesAt;
            if (key != _searchKey) { _searchKey = key; _lines.Clear(); MenuSearch.Find(Pages(), q, _lines); }
            foreach (PageLine line in _lines)
            {
                if (line.Kind == LineKind.Image) continue;
                _entries.Add(ToEntry(line));
            }
            if (_entries.Count <= 1) _entries.Add(new Entry { Label = "No matches", TagKind = 0 });
        }

        private void BuildFlowSettings()
        {
            _entries.Add(new Entry { Header = true, Label = "Flow menu" });
            _entries.Add(new Entry
            {
                Label = "Accent colour", Tag = AccentName(), TagKind = 3,
                Dec = () => CycleAccent(-1), Inc = () => CycleAccent(1), Click = () => CycleAccent(1)
            });
            _entries.Add(new Entry
            {
                Label = "Pointer hand", Tag = _config.FlowPointer.Value == 0 ? "LEFT" : "RIGHT", TagKind = 3,
                Dec = () => { _config.FlowPointer.Value = _config.FlowPointer.Value == 0 ? 1 : 0; _hasSmooth = false; },
                Inc = () => { _config.FlowPointer.Value = _config.FlowPointer.Value == 0 ? 1 : 0; _hasSmooth = false; },
                Click = () => { _config.FlowPointer.Value = _config.FlowPointer.Value == 0 ? 1 : 0; _hasSmooth = false; }
            });
            _entries.Add(new Entry
            {
                Label = "Size", Tag = _config.FlowSize.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "m", TagKind = 3,
                Dec = () => _config.FlowSize.Value = Mathf.Max(0.4f, _config.FlowSize.Value - 0.1f),
                Inc = () => _config.FlowSize.Value = Mathf.Min(2.0f, _config.FlowSize.Value + 0.1f)
            });
            _entries.Add(new Entry { Label = "Recenter", TagKind = 4, Click = Place });
            _entries.Add(new Entry { Header = true, Label = "Other styles" });
            _entries.Add(new Entry { Label = "macOS window", TagKind = 4, Click = () => _menu.SetMenuStyle(0) });
            _entries.Add(new Entry { Label = "Save settings", TagKind = 4, Click = () => _menu.SaveAllSettings() });
            _entries.Add(new Entry { Label = "Turn all mods off", TagKind = 4, Click = ModRegistry.DisableAll });
        }

        private string AccentName()
        {
            string[] n = { "RED", "BLUE", "PURPLE", "GREEN", "ORANGE" };
            return n[Mathf.Clamp(_config.FlowAccent.Value, 0, n.Length - 1)];
        }

        private void CycleAccent(int dir)
        {
            int v = _config.FlowAccent.Value + dir;
            if (v < 0) v = Accents.Length - 1;
            if (v >= Accents.Length) v = 0;
            _config.FlowAccent.Value = v;
            _dirty = true;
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

            Color c = VRRig.LocalRig != null ? VRRig.LocalRig.playerColor : Color.gray;
            _entries.Add(new Entry { Header = true, Label = "Colour" });
            _entries.Add(ColorChannel("Red", 0, c));
            _entries.Add(ColorChannel("Green", 1, c));
            _entries.Add(ColorChannel("Blue", 2, c));

            _entries.Add(new Entry { Header = true, Label = "Session" });
            DateTime now = DateTime.Now;
            _entries.Add(new Entry { Label = "Time", Tag = now.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture), TagKind = 3 });
            _entries.Add(new Entry { Label = "Date", Tag = now.ToString("ddd MMM d", System.Globalization.CultureInfo.InvariantCulture), TagKind = 3 });
            _entries.Add(new Entry { Label = "FPS", Tag = Mathf.RoundToInt(1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime)).ToString(), TagKind = 3 });
        }

        private Entry ColorChannel(string label, int ch, Color c)
        {
            int pct = Mathf.RoundToInt((ch == 0 ? c.r : ch == 1 ? c.g : c.b) * 100f);
            return new Entry { Label = label, Tag = pct + "%", TagKind = 3, Dec = () => NudgeColor(ch, -0.05f), Inc = () => NudgeColor(ch, 0.05f) };
        }

        private void NudgeColor(int ch, float d)
        {
            Color c = VRRig.LocalRig != null ? VRRig.LocalRig.playerColor : Color.gray;
            float r = c.r, g = c.g, b = c.b;
            if (ch == 0) r = Mathf.Clamp01(r + d); else if (ch == 1) g = Mathf.Clamp01(g + d); else b = Mathf.Clamp01(b + d);
            try { if (GorillaNetworking.GorillaComputer.instance != null) GorillaNetworking.GorillaComputer.instance.UpdateColor(r, g, b); }
            catch (Exception e) { Plugin.Log?.LogWarning("Flow colour: " + e.Message); }
        }

        // -----------------------------------------------------------------
        // View
        // -----------------------------------------------------------------
        private void Refresh()
        {
            if (!_dirty && Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.25f;

            List<string> subTabs = SubTabs();
            if (_sub >= subTabs.Count) _sub = 0;
            BuildEntries(subTabs);

            var sb = new StringBuilder(256);
            sb.Append(_nav).Append('|').Append(_tab).Append('|').Append(_sub).Append('|').Append(_page)
              .Append('|').Append(_query).Append('|').Append(ModRegistry.EnabledCount)
              .Append('|').Append(_config != null ? _config.FlowAccent.Value : 0)
              .Append('|').Append(DateTime.Now.Minute);
            for (int i = 0; i < _entries.Count; i++) sb.Append('|').Append(_entries[i].Label).Append(_entries[i].Tag);
            string sig = sb.ToString();
            if (!_dirty && sig == _signature) return;
            _signature = sig; _dirty = false;

            BuildSidebar();
            BuildHeader(subTabs);
            BuildContent(subTabs);
        }

        private void ClearChildren(RectTransform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--) Destroy(root.GetChild(i).gameObject);
        }

        private void BuildSidebar()
        {
            _sideHits.Clear();
            ClearChildren(_sideRoot);

            float x = 20f, y = HeaderH + 18f, w = SideW - 40f;
            int enabledTotal = ModRegistry.EnabledCount;

            Section(_sideRoot, "NOW", x, ref y);
            for (int i = 0; i < NowItems.Length; i++)
                NavRow(i, NowItems[i], i == 0 ? enabledTotal : -1, x, w, ref y);

            y += 14f;
            Section(_sideRoot, "FEATURES", x, ref y);
            string[] f = FeatureTabs;
            for (int i = 0; i < f.Length; i++)
                NavRow(FeatureStart + i, f[i], TabEnabledCount(f[i]), x, w, ref y);

            NavRow(ProfileNav, "Profile", -1, x, w, ref y);
        }

        private void Section(RectTransform root, string text, float x, ref float y)
        {
            CascadeUI.Label(root, "Sec" + text, text, 13f, FaintCol, x + 6f, y, 200f, 22f, TextAlignmentOptions.Left, true);
            y += 30f;
        }

        private void NavRow(int nav, string label, int count, float x, float w, ref float y)
        {
            float h = 46f;
            bool sel = nav == _nav;
            RectTransform row = CascadeUI.TopLeft("Nav" + nav, _sideRoot, x, y, w, h);
            Image bg = CascadeUI.Image(row, CascadeSprites.Rounded(12), sel ? AccentSoft : new Color(0, 0, 0, 0));
            if (sel)
            {
                RectTransform bar = CascadeUI.TopLeft("NavBar" + nav, _sideRoot, x, y + 9f, 4f, h - 18f);
                CascadeUI.Image(bar, CascadeSprites.Rounded(2), Accent);
            }
            Color txt = sel ? Accent : TextCol;
            CascadeUI.Label(_sideRoot, "NavT" + nav, label, 18f, txt, x + 18f, y, w - 80f, h, TextAlignmentOptions.Left, sel);

            if (count > 0)
            {
                float bw = count > 99 ? 46f : 34f;
                RectTransform badge = CascadeUI.TopLeft("NavB" + nav, _sideRoot, x + w - bw - 10f, y + (h - 24f) / 2f, bw, 24f);
                CascadeUI.Image(badge, CascadeSprites.Pill(), sel ? Accent : CardSoft);
                CascadeUI.Label(_sideRoot, "NavC" + nav, count.ToString(), 13f, sel ? Color.white : DimCol, x + w - bw - 10f, y + (h - 24f) / 2f, bw, 24f, TextAlignmentOptions.Center, true);
            }

            int captured = nav;
            _sideHits.Add(new Hit { X = x, Y = y, Bw = w, Bh = h, Click = () => { if (_nav != captured) { _nav = captured; _sub = 0; _page = 0; _dirty = true; } }, Highlight = bg, Base = sel ? AccentSoft : new Color(0, 0, 0, 0), Over = sel ? AccentSoft : new Color(1, 1, 1, 0.05f) });
            y += h + 4f;
        }

        private int TabEnabledCount(string tab)
        {
            int n = 0;
            try
            {
                foreach (Mod mod in ModRegistry.DiscoveredMods)
                    if (mod != null && mod.Enabled && string.Equals(ModRegistry.CategoryOf(mod), tab, StringComparison.OrdinalIgnoreCase)) n++;
            }
            catch { }
            return n;
        }

        private void BuildHeader(List<string> subTabs)
        {
            _hits.Clear();   // header + content hits are rebuilt together (header first, content appends)
            ClearChildren(_headerRoot);

            // Wordmark: two-tone.
            CascadeUI.Label(_headerRoot, "Mark1", "Cas", 26f, Accent, Pad, 26f, 70f, 40f, TextAlignmentOptions.Left, true);
            CascadeUI.Label(_headerRoot, "Mark2", "cade", 26f, TextCol, Pad + 54f, 26f, 120f, 40f, TextAlignmentOptions.Left, true);
            CascadeUI.Label(_headerRoot, "Crumb", NavName(_nav), 22f, DimCol, Pad + 185f, 27f, 300f, 40f, TextAlignmentOptions.Left, false);

            float rx = W - Pad;
            // Close
            rx -= 44f; RoundBtn(_headerRoot, "Close", rx, 26f, 40f, "X", DimCol, () => SetOpen(false), new Color(0.88f, 0.26f, 0.26f, 0.85f));
            rx -= 52f; RoundBtn(_headerRoot, "Link", rx, 26f, 40f, "⌗", DimCol, Place, new Color(1, 1, 1, 0.1f));
            rx -= 52f; RoundBtn(_headerRoot, "More", rx, 26f, 40f, "⋮", DimCol, () => { }, new Color(1, 1, 1, 0.1f));

            // Instance pill
            rx -= 12f + 90f; Pill(_headerRoot, "Inst", rx, 31f, 90f, 32f, "World", CardSoft, TextCol);
            // FPS pill
            int fps = Mathf.RoundToInt(1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime));
            rx -= 10f + 96f; Pill(_headerRoot, "Fps", rx, 31f, 96f, 32f, fps + " FPS", CardSoft, DimCol);
            // "N on" pill
            int on = ModRegistry.EnabledCount;
            rx -= 10f + 78f; Pill(_headerRoot, "On", rx, 31f, 78f, 32f, on + " on", Accent, Color.white);

            // bottom divider
            RectTransform div = CascadeUI.TopLeft("HDiv", _headerRoot, 0f, HeaderH - 2f, W, 2f);
            CascadeUI.Image(div, CascadeSprites.White(), Divider);
        }

        private void RoundBtn(RectTransform root, string name, float x, float y, float d, string glyph, Color col, Action click, Color over)
        {
            RectTransform r = CascadeUI.TopLeft(name, root, x, y, d, d);
            Image img = CascadeUI.Image(r, CascadeSprites.Circle(), new Color(1, 1, 1, 0.07f));
            CascadeUI.Label(root, name + "G", glyph, 18f, col, x, y, d, d, TextAlignmentOptions.Center, true);
            _hits.Add(new Hit { X = x, Y = y, Bw = d, Bh = d, Click = click, Highlight = img, Base = new Color(1, 1, 1, 0.07f), Over = over });
        }

        private void Pill(RectTransform root, string name, float x, float y, float w, float h, string text, Color bg, Color fg)
        {
            RectTransform r = CascadeUI.TopLeft(name, root, x, y, w, h);
            CascadeUI.Image(r, CascadeSprites.Pill(), bg);
            CascadeUI.Label(root, name + "T", text, 14f, fg, x, y, w, h, TextAlignmentOptions.Center, true);
        }

        private void BuildContent(List<string> subTabs)
        {
            _hover = null;
            ClearChildren(_contentRoot);

            float x = Pad, y = 24f;
            float cw = W - SideW - Pad * 2f;

            // Big title
            CascadeUI.Label(_contentRoot, "Title", NavName(_nav), 34f, TextCol, x, y, cw, 48f, TextAlignmentOptions.Left, true);
            y += 66f;

            // Search field
            if (NavKind(_nav) == 1)
            {
                RectTransform field = CascadeUI.TopLeft("Field", _contentRoot, x, y, cw, 54f);
                CascadeUI.Image(field, CascadeSprites.Rounded(14), Card);
                string shown = string.IsNullOrEmpty(_query) ? "Search features..." : _query;
                CascadeUI.Label(_contentRoot, "FieldT", shown, 18f, string.IsNullOrEmpty(_query) ? FaintCol : TextCol, x + 18f, y, cw - 36f, 54f, TextAlignmentOptions.Left);
                y += 68f;
            }

            // Sub-tab pills (feature tabs)
            if (subTabs.Count > 1)
            {
                int n = subTabs.Count;
                float gap = 8f, avail = cw;
                var labels = new string[n];
                var ws = new float[n];
                float total = gap * (n - 1);
                for (int i = 0; i < n; i++) { labels[i] = PageLines.Clean(subTabs[i]); ws[i] = Mathf.Min(170f, 24f + labels[i].Length * 10f); total += ws[i]; }
                float scale = total > avail ? avail / total : 1f;
                float fs = 14f * Mathf.Clamp(scale, 0.6f, 1f);
                float sx = x;
                for (int i = 0; i < n; i++)
                {
                    float wch = ws[i] * scale; int sub = i; bool sel = i == _sub;
                    RectTransform chip = CascadeUI.TopLeft("Sub" + i, _contentRoot, sx, y, wch, 40f);
                    Image img = CascadeUI.Image(chip, CascadeSprites.Pill(), sel ? AccentDim : Card);
                    CascadeUI.Label(_contentRoot, "SubT" + i, labels[i], fs, sel ? Accent : DimCol, sx, y, wch, 40f, TextAlignmentOptions.Center, sel);
                    _hits.Add(new Hit { X = SideW + sx, Y = HeaderH + y, Bw = wch, Bh = 40f, Click = () => { _sub = sub; _page = 0; }, Highlight = img, Base = sel ? AccentDim : Card, Over = sel ? AccentDim : CardSoft });
                    sx += wch + gap * scale;
                }
                y += 54f;
            }

            // Quick chips (special: flow-wrapped pills)
            if (NavKind(_nav) == 0)
            {
                BuildQuickChips(x, ref y, cw);
                return;
            }

            // Rig preview for profile
            bool rig = NavKind(_nav) == 4 && _image != null;
            float rowsRight = x + cw - (rig ? 300f : 0f);
            ShowRig(rig, y);

            // Rows (paged, variable height: segmented controls are two lines tall).
            float bottom = H - HeaderH - 60f;
            float availH = bottom - y;

            // Pack entries into pages by cumulative height.
            var starts = new List<int> { 0 };
            float acc = 0f;
            for (int i = 0; i < _entries.Count; i++)
            {
                float h = EntryHeight(_entries[i]);
                if (acc + h > availH && acc > 0f) { starts.Add(i); acc = 0f; }
                acc += h;
            }
            int pages = starts.Count;
            _page = ((_page % pages) + pages) % pages;
            int first = starts[_page];
            int last = _page + 1 < starts.Count ? starts[_page + 1] : _entries.Count;

            if (_entries.Count == 0)
                CascadeUI.Label(_contentRoot, "Empty", "Nothing here", 18f, DimCol, x, y + 8f, 400f, 40f);

            float ry = y;
            for (int i = first; i < last; i++)
            {
                float h = EntryHeight(_entries[i]);
                BuildRow(_entries[i], i, x, ry, rowsRight - x, h);
                ry += h;
            }

            if (pages > 1)
            {
                CascadeUI.Label(_contentRoot, "Pg", (_page + 1) + " / " + pages, 14f, DimCol, x, H - HeaderH - 46f, 120f, 32f, TextAlignmentOptions.Left);
                TextBtn("Prev", "Prev", x + cw - 220f, H - HeaderH - 48f, 100f, 34f, () => _page--);
                TextBtn("Next", "Next", x + cw - 110f, H - HeaderH - 48f, 100f, 34f, () => _page++);
            }
        }

        private static bool IsSegment(Entry e)
        {
            return e.Choice != null && e.Choice.Options != null && e.Choice.Options.Length >= 2 && e.Choice.Options.Length <= 4;
        }

        /// <summary>Row height including its spacing below.</summary>
        private static float EntryHeight(Entry e)
        {
            if (e.Header) return 44f;
            if (IsSegment(e)) return 112f;   // label line + full-width segmented bar
            return 64f;
        }

        private void BuildRow(Entry e, int i, float x, float y, float w, float rowH)
        {
            if (e.Header)
            {
                CascadeUI.Label(_contentRoot, "H" + i, e.Label.ToUpperInvariant(), 13f, FaintCol, x + 2f, y + 18f, w, 24f, TextAlignmentOptions.Left, true);
                return;
            }
            bool interactive = e.Click != null || e.Dec != null || IsSegment(e);
            RectTransform row = CascadeUI.TopLeft("Row" + i, _contentRoot, x, y, w, rowH);
            Image bg = CascadeUI.Image(row, CascadeSprites.Rounded(14), interactive ? Card : new Color(0, 0, 0, 0));

            float hx = SideW + x, hy = HeaderH + y;

            // Segmented control: label on its own line, full-width bar beneath it.
            if (IsSegment(e))
            {
                CascadeUI.Label(_contentRoot, "L" + i, e.Label, 17f, TextCol, x + 18f, y + 12f, w - 36f, 28f, TextAlignmentOptions.Left, false);
                BuildSegmentedFull(e, i, x, y + 50f, w, 48f);
                return;
            }

            CascadeUI.Label(_contentRoot, "L" + i, e.Label, 18f, interactive ? TextCol : DimCol, x + 18f, y, w - 200f, rowH, TextAlignmentOptions.Left);

            if (e.Slider != null) { BuildSlider(e, i, x, y, w, rowH); return; }

            if (e.Dec != null && e.Inc != null)
            {
                float bx = x + w - 184f;
                Mini("Dec" + i, bx, y + (rowH - 38f) / 2f, "−", e.Dec);
                CascadeUI.Label(_contentRoot, "V" + i, e.Tag ?? "", 17f, Accent, bx + 42f, y, 84f, rowH, TextAlignmentOptions.Center, true);
                Mini("Inc" + i, bx + 130f, y + (rowH - 38f) / 2f, "+", e.Inc);
                if (e.Click != null) _hits.Add(new Hit { X = hx, Y = hy, Bw = w - 200f, Bh = rowH, Click = e.Click, Highlight = bg, Base = Card, Over = CardSoft });
            }
            else if (e.TagKind == 1 || e.TagKind == 2)
            {
                bool on = e.TagKind == 1;
                Toggle("T" + i, x + w - 76f, y + (rowH - 34f) / 2f, on);
                if (e.Click != null) _hits.Add(new Hit { X = hx, Y = hy, Bw = w, Bh = rowH, Click = e.Click, Highlight = bg, Base = Card, Over = CardSoft });
            }
            else
            {
                if (!string.IsNullOrEmpty(e.Tag))
                    CascadeUI.Label(_contentRoot, "T" + i, e.Tag, 17f, e.Click != null ? Accent : DimCol, x + w - 320f, y, 300f, rowH, TextAlignmentOptions.Right);
                if (e.Click != null)
                {
                    CascadeUI.Label(_contentRoot, "Chev" + i, "›", 22f, FaintCol, x + w - 34f, y, 24f, rowH, TextAlignmentOptions.Center, true);
                    _hits.Add(new Hit { X = hx, Y = hy, Bw = w, Bh = rowH, Click = e.Click, Highlight = bg, Base = Card, Over = CardSoft });
                }
            }
        }

        private void BuildSlider(Entry e, int i, float x, float y, float w, float rowH)
        {
            SliderInfo si = e.Slider;
            float valueW = 70f;
            float valueX = x + w - valueW - 8f;
            float plusX = valueX - 12f - 38f;
            float minusX = x + w * 0.30f + 10f;
            float trackX = minusX + 48f;
            float trackW = Mathf.Max(48f, plusX - 14f - trackX);
            float cy = y + rowH * 0.5f;

            if (e.Dec != null) Mini("Dec" + i, minusX, cy - 19f, "−", e.Dec);
            if (e.Inc != null) Mini("Inc" + i, plusX, cy - 19f, "+", e.Inc);

            float th = 8f;
            RectTransform back = CascadeUI.TopLeft("STk" + i, _contentRoot, trackX, cy - th / 2f, trackW, th);
            CascadeUI.Image(back, CascadeSprites.Pill(), OffTrack);
            float frac = si.Frac();
            RectTransform fill = CascadeUI.TopLeft("SFl" + i, _contentRoot, trackX, cy - th / 2f, Mathf.Max(th, trackW * frac), th);
            CascadeUI.Image(fill, CascadeSprites.Pill(), Accent);
            float kd = 20f;
            float kx = trackX + Mathf.Clamp(trackW * frac, 0f, trackW) - kd / 2f;
            RectTransform knob = CascadeUI.TopLeft("SKn" + i, _contentRoot, kx, cy - kd / 2f, kd, kd);
            CascadeUI.Image(knob, CascadeSprites.Circle(), Color.white);

            CascadeUI.Label(_contentRoot, "SVal" + i, e.Tag ?? "", 16f, Accent, valueX, y, valueW + 4f, rowH, TextAlignmentOptions.Right, true);

            // Drag anywhere along the track to scrub (height is generous).
            _hits.Add(new Hit { X = SideW + trackX, Y = HeaderH + (cy - 22f), Bw = trackW, Bh = 44f, Scrub = f => si.SetFrac(f) });
        }

        private void BuildSegmentedFull(Entry e, int i, float x, float y, float w, float barH)
        {
            ChoiceInfo ci = e.Choice;
            string[] opts = ci.Options;
            int n = opts.Length;
            int cur = ci.Current;
            float barX = x + 16f;
            float barW = w - 32f;
            RectTransform bar = CascadeUI.TopLeft("Seg" + i, _contentRoot, barX, y, barW, barH);
            CascadeUI.Image(bar, CascadeSprites.Rounded(12), CardSoft);
            float segW = barW / n;
            for (int k = 0; k < n; k++)
            {
                bool sel = k == cur;
                float sx = barX + k * segW;
                if (sel)
                {
                    RectTransform segBg = CascadeUI.TopLeft("SegB" + i + "_" + k, _contentRoot, sx + 3f, y + 3f, segW - 6f, barH - 6f);
                    CascadeUI.Image(segBg, CascadeSprites.Rounded(10), AccentDim);
                }
                CascadeUI.Label(_contentRoot, "SegT" + i + "_" + k, PageLines.Clean(opts[k]), 15f, sel ? Accent : DimCol, sx, y, segW, barH, TextAlignmentOptions.Center, sel);
                int idx = k;
                _hits.Add(new Hit { X = SideW + sx, Y = HeaderH + y, Bw = segW, Bh = barH, Click = () => ci.Pick(idx) });
            }
        }

        private void Toggle(string name, float x, float y, bool on)
        {
            float tw = 62f, th = 34f, kd = th - 8f;
            RectTransform track = CascadeUI.TopLeft(name, _contentRoot, x, y, tw, th);
            CascadeUI.Image(track, CascadeSprites.Pill(), on ? Accent : OffTrack);
            float kx = on ? x + tw - kd - 4f : x + 4f;
            RectTransform knob = CascadeUI.TopLeft(name + "K", _contentRoot, kx, y + 4f, kd, kd);
            CascadeUI.Image(knob, CascadeSprites.Circle(), on ? Color.white : Knob);
        }

        private void Mini(string name, float x, float y, string glyph, Action click)
        {
            RectTransform r = CascadeUI.TopLeft(name, _contentRoot, x, y, 38f, 38f);
            Image img = CascadeUI.Image(r, CascadeSprites.Circle(), CardSoft);
            CascadeUI.Label(_contentRoot, name + "G", glyph, 20f, TextCol, x, y, 38f, 38f, TextAlignmentOptions.Center, true);
            _hits.Add(new Hit { X = SideW + x, Y = HeaderH + y, Bw = 38f, Bh = 38f, Click = click, Highlight = img, Base = CardSoft, Over = AccentDim });
        }

        private void TextBtn(string name, string label, float x, float y, float w, float h, Action click)
        {
            RectTransform r = CascadeUI.TopLeft(name, _contentRoot, x, y, w, h);
            Image img = CascadeUI.Image(r, CascadeSprites.Pill(), Card);
            CascadeUI.Label(_contentRoot, name + "T", label, 15f, TextCol, x, y, w, h, TextAlignmentOptions.Center, true);
            _hits.Add(new Hit { X = SideW + x, Y = HeaderH + y, Bw = w, Bh = h, Click = click, Highlight = img, Base = Card, Over = CardSoft });
        }

        private void BuildQuickChips(float x, ref float y, float cw)
        {
            // Card background for "Active now".
            var chips = new List<Entry>();
            foreach (Entry e in _entries) if (!e.Header && e.TagKind == 1) chips.Add(e);

            float cardY = y, cardPad = 18f;
            float cx = x + cardPad, cy = y + cardPad + 4f;
            float lineH = 44f, gap = 10f, maxX = x + cw - cardPad;

            // Measure to size the card.
            float probeX = cx, probeY = cy; int rows = 1;
            foreach (Entry e in chips)
            {
                float wch = 36f + e.Label.Length * 10.5f;
                if (probeX + wch > maxX) { probeX = cx; probeY += lineH + gap; rows++; }
                probeX += wch + gap;
            }
            float cardH = chips.Count == 0 ? 90f : (cardPad * 2f + rows * lineH + (rows - 1) * gap + 8f);
            RectTransform card = CascadeUI.TopLeft("QCard", _contentRoot, x, cardY, cw, cardH);
            CascadeUI.Image(card, CascadeSprites.Rounded(16), Card);
            CascadeUI.Label(_contentRoot, "QHdr", "ACTIVE NOW", 13f, FaintCol, cx, cardY + 12f, 300f, 20f, TextAlignmentOptions.Left, true);
            cy = cardY + cardPad + 26f;

            if (chips.Count == 0)
            {
                CascadeUI.Label(_contentRoot, "QEmpty", "Nothing on. Turn mods on from the tabs on the left.", 16f, DimCol, cx, cy, cw - cardPad * 2f, 40f, TextAlignmentOptions.Left);
                y = cardY + cardH + 20f;
                return;
            }

            float px = cx, py = cy; int idx = 0;
            foreach (Entry e in chips)
            {
                float wch = 36f + e.Label.Length * 10.5f;
                if (px + wch > maxX) { px = cx; py += lineH + gap; }
                RectTransform chip = CascadeUI.TopLeft("Chip" + idx, _contentRoot, px, py, wch, lineH);
                Image img = CascadeUI.Image(chip, CascadeSprites.Pill(), AccentSoft);
                CascadeUI.Outline(CascadeUI.TopLeft("ChipO" + idx, _contentRoot, px, py, wch, lineH), AccentDim, (int)(lineH / 2f), 2);
                CascadeUI.Label(_contentRoot, "ChipT" + idx, e.Label, 15f, TextCol, px + 14f, py, wch - 42f, lineH, TextAlignmentOptions.Left);
                CascadeUI.Label(_contentRoot, "ChipX" + idx, "×", 20f, Accent, px + wch - 30f, py, 24f, lineH, TextAlignmentOptions.Center, true);
                Action click = e.Click;
                _hits.Add(new Hit { X = SideW + px, Y = HeaderH + py, Bw = wch, Bh = lineH, Click = click, Highlight = img, Base = AccentSoft, Over = AccentDim });
                px += wch + gap; idx++;
            }
            y = cardY + cardH + 20f;
        }

        private void ShowRig(bool show, float y)
        {
            if (!show)
            {
                if (_rigRect != null && _rigRect.gameObject.activeSelf) _rigRect.gameObject.SetActive(false);
                return;
            }
            if (_rigRect == null)
            {
                _rigRect = CascadeUI.TopLeft("Rig", _panel, W - Pad - 300f, HeaderH + y, 288f, 300f);
                CascadeUI.Image(_rigRect, CascadeSprites.Rounded(18), Card);
                RectTransform raw = CascadeUI.TopLeft("RigTex", _rigRect, 8f, 8f, 272f, 284f);
                _rigImage = raw.gameObject.AddComponent<RawImage>();
                _rigImage.raycastTarget = false;
            }
            _rigRect.anchoredPosition = new Vector2(W - Pad - 300f, -(HeaderH + y));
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
            CascadeUI.Image(bg, CascadeSprites.Rounded(26), Bg);
            RectTransform edge = CascadeUI.TopLeft("Edge", _panel, 0f, 0f, W, H);
            CascadeUI.Outline(edge, Divider, 26, 2);

            // Sidebar background.
            RectTransform side = CascadeUI.TopLeft("Side", _panel, 0f, 0f, SideW, H);
            CascadeUI.Image(side, CascadeSprites.Rounded(26), SideBg);
            RectTransform sideDiv = CascadeUI.TopLeft("SideDiv", _panel, SideW - 1f, 20f, 2f, H - 40f);
            CascadeUI.Image(sideDiv, CascadeSprites.White(), Divider);

            _sideRoot = CascadeUI.TopLeft("SideRoot", _panel, 0f, 0f, SideW, H);
            _headerRoot = CascadeUI.TopLeft("HeaderRoot", _panel, 0f, 0f, W, HeaderH);
            _contentRoot = CascadeUI.TopLeft("ContentRoot", _panel, SideW, HeaderH, W - SideW, H - HeaderH);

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
