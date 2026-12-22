using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// Shared engine for the newer canvas skins (Click GUI, Aura, Orbit):
    /// opening / fading, PC screen mode with the mouse (drag the top bar,
    /// wheel turns pages), VR with a laser (trigger clicks, grip grabs and
    /// moves it, both grips resize, stick turns pages), a remembered spot,
    /// controller highlight navigation and the shared tabs / sub-tabs / lines
    /// model. A skin only lays out its view in <see cref="Draw"/> with
    /// <see cref="Box"/>, <see cref="Text"/> and <see cref="Hit"/>.
    /// Coordinates are panel units from the top-left corner.
    /// </summary>
    internal abstract partial class PanelSkin : MonoBehaviour, IPadNavSource
    {
        // ---- the skins that use this engine (for the menu's open/close logic) ----
        private static readonly List<PanelSkin> Skins = new List<PanelSkin>();

        internal static void CreateAll(GameObject host, NonsenseMenuBehaviour menu, MenuConfig config)
        {
            if (host == null) return;
            Add(host.AddComponent<ClickGuiMenu>(), menu, config);
            Add(host.AddComponent<AuraMenu>(), menu, config);
            Add(host.AddComponent<OrbitMenu>(), menu, config);
            Add(host.AddComponent<TemplateMenu>(), menu, config);
            Add(host.AddComponent<SetupGuide>(), menu, config);
        }

        private static void Add(PanelSkin skin, NonsenseMenuBehaviour menu, MenuConfig config)
        {
            skin.Initialize(menu, config);
            Skins.Add(skin);
        }

        /// <summary>The skin for a MenuStyle value, or null.</summary>
        internal static PanelSkin For(int style)
        {
            for (int i = 0; i < Skins.Count; i++) if (Skins[i] != null && Skins[i].StyleId == style) return Skins[i];
            return null;
        }

        internal static bool AnyOpen
        {
            get
            {
                for (int i = 0; i < Skins.Count; i++) if (Skins[i] != null && Skins[i].IsOpen) return true;
                return false;
            }
        }

        internal static void CloseAll() { CloseOthers(-1); }

        internal static void CloseOthers(int style)
        {
            for (int i = 0; i < Skins.Count; i++)
                if (Skins[i] != null && Skins[i].StyleId != style && Skins[i].IsOpen) Skins[i].SetOpen(false);
        }

        internal static readonly string[] StyleNames = { "Click GUI", "Aura", "Orbit", "Template" };
        internal const int FirstStyle = 7;
        internal const int LastStyle = 10;

        // -----------------------------------------------------------------
        // What a skin provides
        // -----------------------------------------------------------------
        internal abstract int StyleId { get; }
        protected abstract string SkinName { get; }
        /// <summary>Panel size in canvas units.</summary>
        protected abstract Vector2 PanelSize { get; }
        /// <summary>Width in metres in VR at size 1.</summary>
        protected virtual float VrWidth { get { return 1.0f; } }

        /// <summary>In VR, a hand the panel rides above (null: it floats where you leave it).</summary>
        protected virtual Transform RideHand
        {
            get
            {
                if (!HoldInHandOn || GorillaTagger.Instance == null) return null;
                return PointerLeft ? GorillaTagger.Instance.rightHandTransform : GorillaTagger.Instance.leftHandTransform;
            }
        }
        /// <summary>Static background, built once.</summary>
        protected virtual void BuildChrome(RectTransform panel) { }
        /// <summary>The live view: called when something changed.</summary>
        protected abstract void Draw();
        /// <summary>PC: pressing here (not on a button) drags the panel.</summary>
        protected virtual bool IsDragArea(float x, float y) { return y < 60f; }
        /// <summary>Wheel / stick over the panel.</summary>
        protected virtual void OnScroll(float x, float y, int dir) { TurnPage(dir); }
        /// <summary>Extra state that should rebuild the view when it changes.</summary>
        protected virtual void AppendSignature(StringBuilder sb) { }
        /// <summary>VR world-space: bend into a curve (Orbit). 0 = flat.</summary>
        protected virtual void Tick() { }

        /// <summary>False closes the panel (the player switched to another style).</summary>
        protected virtual bool StyleInUse { get { return Config != null && Config.MenuStyle.Value == StyleId; } }
        /// <summary>Search, style list and the right-click menu (the setup guide has none).</summary>
        protected virtual bool HasMenuTools { get { return true; } }

        protected float W { get { return PanelSize.x; } }
        protected float H { get { return PanelSize.y; } }

        // -----------------------------------------------------------------
        // State
        // -----------------------------------------------------------------
        protected NonsenseMenuBehaviour Menu;
        protected MenuConfig Config;
        private ConfigEntry<float> _sizeEntry;
        private ConfigEntry<int> _pointerEntry;
        private ConfigEntry<string> _spotEntry;

        private bool _built, _open, _active;
        protected bool Dirty;
        private float _vis, _target;

        private Canvas _canvas;
        private CanvasScaler _scaler;
        private RectTransform _canvasRect;
        protected RectTransform Panel;
        protected RectTransform Root;
        private CanvasGroup _group;
        private RectTransform _cursorRect;
        private Image _cursorRing;
        private LineRenderer _laser;

        protected sealed class HitBox
        {
            public float X, Y, Bw, Bh;
            public Action Click;
            public Image Img;
            public Color Base, Over;
            public TextMeshProUGUI Label;
            public Color LabelBase, LabelOver;
            /// <summary>The row this box belongs to (for the right-click menu).</summary>
            public PageLine Line;
        }

        private readonly List<HitBox> _hits = new List<HitBox>();
        private HitBox _hover;
        private readonly SteadyAim.Aim _aim = new SteadyAim.Aim();
        private SteadyAim.Sticky _sticky;
        private float _lastPress = -10f;
        private static readonly Func<HitBox, Rect> RectOfHit = h => new Rect(h.X, h.Y, h.Bw, h.Bh);
        private string _signature;
        private float _nextCheck, _lastBuild = -100f;

        // Navigation (shared): tab -1 = home, group null = the tab's list.
        protected int Tab = -1;
        protected string Group;
        protected int Page;

        private List<NonsensePage> _pages;
        private float _pagesAt = -100f;
        private readonly Dictionary<string, List<PageLine>> _lineCache = new Dictionary<string, List<PageLine>>();

        // Input
        private bool _screen, _down, _hasSmooth, _stickHeld;
        private Vector3 _origin, _direction;
        private bool _dragging;
        private Vector2 _screenPos, _dragScreen, _dragStartPos;
        private bool _cursorSaved, _savedVisible;
        private CursorLockMode _savedLock;

        // Placement
        private bool _placed;
        private Vector3 _localPosition;
        private Quaternion _localRotation = Quaternion.identity;
        private bool _grabbing, _grabLeft;
        private Transform _grabHand;
        private bool _resizing;
        private float _resizeStartDist, _resizeStartSize;

        protected static float PlayerScale { get { return MenuAnchor.PlayerScale; } }
        private static Transform Anchor
        {
            get { return GorillaLocomotion.GTPlayer.Instance != null ? GorillaLocomotion.GTPlayer.Instance.transform : null; }
        }

        internal bool IsOpen { get { return _open; } }
        protected bool ScreenMode { get { return _screen; } }

        internal void Initialize(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            Menu = menu;
            Config = config;
            if (config != null && config.File != null)
            {
                _sizeEntry = config.File.Bind(SkinName, "Size", 1f, new ConfigDescription("Menu size in VR (1 = normal)", new AcceptableValueRange<float>(0.4f, 2f)));
                _pointerEntry = config.File.Bind(SkinName, "Pointer Hand", 1, new ConfigDescription("Hand that points at the menu: 0 = left, 1 = right", new AcceptableValueRange<int>(0, 1)));
                _spotEntry = config.File.Bind(SkinName, "Saved Spot", "", "Where you left the menu in VR (relative to your head)");
            }
            BindSharedOptions();
            OnInitialized();
        }

        protected virtual void OnInitialized() { }

        protected float SizeSetting
        {
            get { return _sizeEntry != null ? Mathf.Clamp(_sizeEntry.Value, 0.4f, 2f) : 1f; }
            set { if (_sizeEntry != null) _sizeEntry.Value = Mathf.Clamp(value, 0.4f, 2f); }
        }

        protected bool PointerLeft
        {
            get { return _pointerEntry != null && _pointerEntry.Value == 0; }
            set { if (_pointerEntry != null) _pointerEntry.Value = value ? 0 : 1; }
        }

        internal void Toggle() { SetOpen(!_open); }

        internal void SetOpen(bool open)
        {
            if (_open == open) return;
            _open = open;
            if (open)
            {
                EnsureBuilt();
                if (Menu != null) Menu.HidePointer();
                _placed = false;
                Dirty = true;
                _target = 1f;
                _active = true;
                Panel.gameObject.SetActive(true);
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
            if (_open && !StyleInUse) SetOpen(false);
            try
            {
                Keyboard keyboard = Keyboard.current;
                if (_open && keyboard != null && !RightClickMenu.Busy && !PopupKeys(keyboard) && keyboard.escapeKey.wasPressedThisFrame) Back();

                float speed = _target > _vis ? 9f : 11f;
                _vis = Mathf.MoveTowards(_vis, _target, Time.unscaledDeltaTime * speed);
                float e = _vis * _vis * (3f - 2f * _vis);
                if (_group != null) _group.alpha = e;
                float s = Mathf.Lerp(0.94f, 1f, e);
                Panel.localScale = new Vector3(s, s, 1f);
                if (_target <= 0f && _vis <= 0.001f)
                {
                    Panel.gameObject.SetActive(false);
                    _active = false;
                    HideLaser();
                    return;
                }

                if (_open && Menu != null) Menu.HidePointer();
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
                Tick();
                Refresh();
            }
            catch (Exception ex) { Plugin.Log?.LogError(SkinName + " menu: " + ex); }
        }

        // -----------------------------------------------------------------
        // Shared tabs / sub-tabs / lines
        // -----------------------------------------------------------------
        protected static int TabCount { get { return SimpleTabs.Tabs.Length; } }
        protected static string TabName(int i) { return i >= 0 && i < SimpleTabs.Tabs.Length ? SimpleTabs.Tabs[i].Name : ""; }
        protected static NonsenseIcon TabIcon(int i) { return i >= 0 && i < SimpleTabs.Tabs.Length ? SimpleTabs.Tabs[i].Icon : NonsenseIcon.Home; }

        protected static int TabIndex(string name)
        {
            for (int i = 0; i < SimpleTabs.Tabs.Length; i++)
                if (string.Equals(SimpleTabs.Tabs[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        protected List<NonsensePage> Pages()
        {
            if (_pages == null || Time.unscaledTime - _pagesAt > 5f)
            {
                try
                {
                    _pages = Menu.BuildPagesForImGui();
                    if (!Config.SimpleTabs.Value) SimpleTabs.Apply(_pages);
                }
                catch (Exception e) { Plugin.Log?.LogWarning(SkinName + " pages: " + e.Message); }
                _pagesAt = Time.unscaledTime;
                _lineCache.Clear();
            }
            return _pages;
        }

        protected NonsensePage TabPage(int tab) { return tab < 0 ? null : PageLines.TabPage(Pages(), tab); }

        protected List<string> GroupsOf(int tab)
        {
            NonsensePage page = TabPage(tab);
            return page != null ? PageLines.Groups(page) : new List<string>();
        }

        /// <summary>The lines of a tab (or one of its sub-tabs; null = all).</summary>
        protected List<PageLine> LinesOf(int tab, string group)
        {
            string key = tab + "|" + (group ?? "*");
            List<PageLine> lines;
            if (_lineCache.TryGetValue(key, out lines)) return lines;
            lines = new List<PageLine>();
            NonsensePage page = TabPage(tab);
            if (page != null)
            {
                try { PageLines.BuildEditable(page, group, lines); }
                catch (Exception e) { Plugin.Log?.LogWarning(SkinName + " lines: " + e.Message); }
            }
            lines.RemoveAll(l => l == null || l.Kind == LineKind.Image);
            UseDropdowns(lines);
            _lineCache[key] = lines;
            return lines;
        }

        protected static int[] EnabledPerTab()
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

        protected void OpenTab(int tab) { Tab = tab; Group = null; Page = 0; Dirty = true; }
        protected void OpenGroup(string group) { Group = group; Page = 0; Dirty = true; }

        /// <summary>One level up: sub-tab → tab → home → closed.</summary>
        protected virtual void Back()
        {
            if (Tab < 0) { SetOpen(false); return; }
            if (Group != null && GroupsOf(Tab).Count > 0) Group = null;
            else Tab = -1;
            Page = 0;
            Dirty = true;
        }

        protected virtual int PageCount { get { return 1; } }

        protected void TurnPage(int delta)
        {
            int next = Mathf.Clamp(Page + delta, 0, Mathf.Max(1, PageCount) - 1);
            if (next == Page) return;
            Page = next;
            Dirty = true;
        }

        protected void MarkDirty() { Dirty = true; }

        // -----------------------------------------------------------------
        // Building the view
        // -----------------------------------------------------------------
        private void Refresh()
        {
            if (!Dirty && Time.unscaledTime < _nextCheck) return;
            if (Time.unscaledTime - _lastBuild < 0.05f) return;
            _nextCheck = Time.unscaledTime + 0.25f;

            var sb = new StringBuilder(256);
            sb.Append(Tab).Append('|').Append(Group).Append('|').Append(Page).Append('|').Append(ModRegistry.EnabledCount);
            AppendSignature(sb);
            AppendPopupSignature(sb);
            if (Tab >= 0)
            {
                foreach (PageLine l in LinesOf(Tab, Group)) sb.Append('|').Append(l.ValueText).Append(l.On ? '1' : '0');
            }
            string sig = sb.ToString();
            if (!Dirty && sig == _signature) return;
            _signature = sig;
            Dirty = false;
            _lastBuild = Time.unscaledTime;

            for (int i = Root.childCount - 1; i >= 0; i--) Destroy(Root.GetChild(i).gameObject);
            _hits.Clear();
            _hover = null;
            try { Draw(); DrawPopup(); }
            catch (Exception e) { Plugin.Log?.LogWarning(SkinName + " draw: " + e); }
        }

        /// <summary>A filled rounded box.</summary>
        protected Image Box(float x, float y, float w, float h, Color color, int radius, RectTransform parent = null)
        {
            RectTransform r = NonsenseUI.TopLeft("Box", parent ?? Root, x, y, w, h);
            Image img = radius > 0
                ? NonsenseUI.Image(r, NonsenseSprites.Rounded(radius), color)
                : NonsenseUI.Image(r, NonsenseSprites.White(), color, Image.Type.Simple);
            img.raycastTarget = false;
            return img;
        }

        protected Image Sprite(float x, float y, float w, float h, Sprite sprite, Color color, Image.Type type = Image.Type.Simple, RectTransform parent = null)
        {
            RectTransform r = NonsenseUI.TopLeft("Img", parent ?? Root, x, y, w, h);
            Image img = NonsenseUI.Image(r, sprite, color, type);
            img.raycastTarget = false;
            return img;
        }

        protected Image Outline(float x, float y, float w, float h, Color color, int radius, int thickness = 1, RectTransform parent = null)
        {
            RectTransform r = NonsenseUI.TopLeft("Edge", parent ?? Root, x, y, w, h);
            Image img = NonsenseUI.Image(r, NonsenseSprites.Outline(radius, thickness), color);
            img.raycastTarget = false;
            return img;
        }

        protected Image Icon(float x, float y, float size, NonsenseIcon icon, Color color, RectTransform parent = null)
        {
            Sprite s = NonsenseIcons.Get(icon);
            return s != null ? Sprite(x, y, size, size, s, color, Image.Type.Simple, parent) : null;
        }

        protected TextMeshProUGUI Text(float x, float y, float w, float h, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool bold = false, RectTransform parent = null)
        {
            TextMeshProUGUI t = NonsenseUI.Label(parent ?? Root, "Text", text ?? "", size, color, x, y, w, h, align, bold);
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.richText = true;
            return t;
        }

        /// <summary>A clickable area; the image (and label) light up on hover.</summary>
        protected HitBox Hit(float x, float y, float w, float h, Action click, Image img = null, Color? over = null,
            TextMeshProUGUI label = null, Color? labelOver = null)
        {
            var hit = new HitBox
            {
                X = x, Y = y, Bw = w, Bh = h, Click = click, Img = img,
                Base = img != null ? img.color : Color.clear,
                Over = over ?? (img != null ? img.color : Color.clear),
                Label = label,
                LabelBase = label != null ? label.color : Color.clear,
                LabelOver = labelOver ?? (label != null ? label.color : Color.clear),
            };
            _hits.Add(hit);
            return hit;
        }

        protected static Color Lighter(Color c, float amount)
        {
            return new Color(Mathf.Lerp(c.r, 1f, amount), Mathf.Lerp(c.g, 1f, amount), Mathf.Lerp(c.b, 1f, amount), c.a);
        }

        // -----------------------------------------------------------------
        // Pointer
        // -----------------------------------------------------------------
        private HitBox Find(float x, float y)
        {
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                HitBox h = _hits[i];
                if (x >= h.X && x <= h.X + h.Bw && y >= h.Y && y <= h.Y + h.Bh) return h;
            }
            return null;
        }

        private bool PointerFrame(bool inside, Vector2 local, bool pressed)
        {
            float tx = local.x + W * 0.5f, ty = H * 0.5f - local.y;
            HitBox found = null;
            if (inside)
            {
                // Steady Aim's Button help: sticky hover and a little reach past the edges.
                int index = SteadyAim.Pick(_hits, RectOfHit, new Vector2(tx, ty), true, 24f, ref _sticky);
                found = index >= 0 ? _hits[index] : null;
            }
            else _sticky.Has = false;
            if (!ReferenceEquals(found, _hover))
            {
                SetHover(_hover, false);
                _hover = found;
                SetHover(_hover, true);
            }
            if (pressed && found != null && found.Click != null && SteadyAim.AllowPress(ref _lastPress))
            {
                MenuEvents.RaiseClicked();
                try { found.Click(); } catch (Exception e) { Plugin.Log?.LogWarning(SkinName + " click: " + e.Message); }
                _lineCache.Clear();
                Dirty = true;
                return true;
            }
            return false;
        }

        private static void SetHover(HitBox h, bool on)
        {
            if (h == null) return;
            if (h.Img != null) h.Img.color = on ? h.Over : h.Base;
            if (h.Label != null) h.Label.color = on ? h.LabelOver : h.LabelBase;
        }

        /// <summary>
        /// A skin with tilted parts (Orbit in VR) tests the laser against them
        /// first; return true with the hit in panel-local units (centre origin,
        /// y up), as if the part were flat.
        /// </summary>
        protected virtual bool TiltedRay(Vector3 origin, Vector3 direction, out Vector3 hitWorld, out Vector2 local)
        {
            hitWorld = Vector3.zero; local = Vector2.zero;
            return false;
        }

        /// <summary>Ray against a tilted child rect; local = where that point sits on the flat panel.</summary>
        protected bool RayToChild(RectTransform part, Vector3 origin, Vector3 direction, out Vector3 hitWorld, out Vector2 panelLocal)
        {
            hitWorld = Vector3.zero; panelLocal = Vector2.zero;
            if (part == null || Panel == null) return false;
            Vector3 lo = part.InverseTransformPoint(origin);
            Vector3 ld = part.InverseTransformVector(direction);
            if (Mathf.Abs(ld.z) < 1e-6f) return false;
            float t = -lo.z / ld.z;
            if (t <= 0f) return false;
            Vector3 p = lo + ld * t;
            Rect r = part.rect;
            if (!r.Contains(new Vector2(p.x, p.y))) return false;
            hitWorld = part.TransformPoint(p);
            // The part is a direct child of Root anchored top-left: its pivot sits at
            // anchoredPosition, and an unrotated local point p lies at pivot + p.
            float px = part.anchoredPosition.x + p.x;
            float py = -(part.anchoredPosition.y + p.y);
            panelLocal = new Vector2(px - W * 0.5f, H * 0.5f - py);
            return true;
        }

        // The cursor dot lives on the flat panel: hide it when the laser hits a tilted part.
        private bool _tiltedHit;

        private bool RayToPanel(Vector3 origin, Vector3 direction, out Vector3 hitWorld, out Vector2 local)
        {
            _tiltedHit = false;
            if (!_screen)
            {
                _tiltedHit = TiltedRay(origin, direction, out hitWorld, out local);
                if (_tiltedHit) return true;
            }
            hitWorld = origin + direction; local = Vector2.zero;
            if (Panel == null) return false;
            Vector3 lo = Panel.InverseTransformPoint(origin);
            Vector3 ld = Panel.InverseTransformVector(direction);
            if (Mathf.Abs(ld.z) < 1e-6f) return false;
            float t = -lo.z / ld.z;
            if (t <= 0f) return false;
            Vector3 p = lo + ld * t;
            if (Mathf.Abs(p.x) > W * 0.5f || Mathf.Abs(p.y) > H * 0.5f) return false;
            hitWorld = Panel.TransformPoint(p);
            local = new Vector2(p.x, p.y);
            return true;
        }

        private void VrInput_()
        {
            Follow();
            if (GorillaTagger.Instance == null || Config == null) return;
            bool left = PointerLeft;
            Transform hand = left ? GorillaTagger.Instance.leftHandTransform : GorillaTagger.Instance.rightHandTransform;
            Transform other = left ? GorillaTagger.Instance.rightHandTransform : GorillaTagger.Instance.leftHandTransform;
            if (hand == null) return;
            if (!_grabbing && !_resizing && PokeFrame(hand, left)) return;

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

            bool flick = Mathf.Abs(stick.y) > 0.6f;
            if (flick && !_stickHeld && (onPanel || _grabbing))
                RoutedScroll(local.x + W * 0.5f, H * 0.5f - local.y, stick.y > 0f ? -1 : 1);
            _stickHeld = Mathf.Abs(stick.y) > 0.35f && (_stickHeld || flick);

            if (grip && otherGrip && other != null && (_resizing || _grabbing || onPanel))
            {
                float dist = Vector3.Distance(hand.position, other.position);
                if (!_resizing)
                {
                    _resizing = true; _grabbing = false;
                    _resizeStartDist = Mathf.Max(0.02f, dist);
                    _resizeStartSize = SizeSetting;
                    Buzz(left, 0.2f);
                }
                SizeSetting = _resizeStartSize * dist / _resizeStartDist;
                Resize();
                DrawLaser(_origin, onPanel ? hitWorld : miss, onPanel, true);
                UpdateCursor(onPanel, local, false, false);
                return;
            }
            if (_resizing && !(grip && otherGrip)) { _resizing = false; StorePose(true); }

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
            UpdateCursor(show && !_tiltedHit, local, _hover != null, click);
        }

        private void ScreenInput()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            KeepCursorFree();
            if (_scaler != null && Mathf.Abs(_scaler.scaleFactor - ScreenScale) > 0.001f)
            {
                _scaler.scaleFactor = ScreenScale;
                Panel.anchoredPosition = ClampScreen(_screenPos);
            }

            Vector2 screen = mouse.position.ReadValue();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Panel, screen, null, out Vector2 local);
            bool inside = Mathf.Abs(local.x) <= W * 0.5f && Mathf.Abs(local.y) <= H * 0.5f;
            float tx = local.x + W * 0.5f, ty = H * 0.5f - local.y;
            float scale = Mathf.Max(0.0001f, _canvas.scaleFactor);
            bool click = mouse.leftButton.isPressed;
            bool pressed = click && !_down;
            _down = click;

            // The right-click pop-up is on top: ignore the mouse while it's up.
            if (RightClickMenu.Busy)
            {
                _dragging = false;
                PointerFrame(false, local, false);
                return;
            }

            if (_dragging)
            {
                if (!click) _dragging = false;
                else
                {
                    _screenPos = ClampScreen(_dragStartPos + (screen - _dragScreen) / scale);
                    Panel.anchoredPosition = _screenPos;
                }
                PointerFrame(false, local, false);
                return;
            }
            if (pressed && inside && IsDragArea(tx, ty) && Find(tx, ty) == null)
            {
                _dragging = true;
                _dragScreen = screen;
                _dragStartPos = Panel.anchoredPosition;
                PointerFrame(false, local, false);
                return;
            }
            PointerFrame(inside, local, pressed);

            float wheel = mouse.scroll.ReadValue().y;
            if (inside && Mathf.Abs(wheel) > 0.01f) RoutedScroll(tx, ty, wheel > 0f ? -1 : 1);
            if (HasMenuTools && mouse.rightButton.wasPressedThisFrame && inside) OpenRightClick(Find(tx, ty));
        }

        // -----------------------------------------------------------------
        // Right-click menu (PC)
        // -----------------------------------------------------------------
        private void OpenRightClick(HitBox hit)
        {
            string title = null;
            var items = new List<RightClickMenu.Item>();
            if (hit != null && hit.Line != null)
            {
                PageLine line = hit.Line;
                Mod mod = IsToggle(line) || line.Kind == LineKind.Action ? ModRegistry.Find(line.Label) : null;
                items.AddRange(RightClickMenu.ForLine(Menu, line, mod != null && mod.HasSettings ? (Action)(() => OpenModSettingsHere(mod)) : null, out title));
            }
            else if (hit != null && hit.Click != null)
            {
                items.Add(RightClickMenu.Row("Select", hit.Click));
            }
            if (items.Count > 0) items.Add(RightClickMenu.Line());
            items.Add(RightClickMenu.Row("Back", Back));
            items.Add(RightClickMenu.Row("Search...", OpenSearch));
            if (InRoom) items.Add(RightClickMenu.Row("Disconnect", Disconnect, true));
            items.Add(RightClickMenu.Row("Menu style...", OpenStyles));
            items.Add(RightClickMenu.Row("Recenter", Recenter));
            items.Add(RightClickMenu.Row("Close menu", () => SetOpen(false), true));
            // Whatever runs, redraw with fresh values.
            for (int i = 0; i < items.Count; i++)
            {
                Action run = items[i].Run;
                if (run != null) items[i].Run = () => { run(); _lineCache.Clear(); Dirty = true; };
            }
            RightClickMenu.Show(title, items);
        }

        /// <summary>Right-click → Settings on a mod: show its settings in this skin.</summary>
        protected virtual void OpenModSettingsHere(Mod mod) { RightClickMenu.ShowSettings(Menu, mod); }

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
                var go = new GameObject("Nonsense" + SkinName + "Laser");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _laser = go.AddComponent<LineRenderer>();
                _laser.positionCount = 2; _laser.useWorldSpace = true; _laser.numCapVertices = 6;
                _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _laser.receiveShadows = false;
                _laser.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            Color tint = LaserColor;
            Color near = new Color(tint.r, tint.g, tint.b, hit ? 0.3f : 0.16f);
            Color far = new Color(tint.r, tint.g, tint.b, hit ? (pressed ? 0.95f : 0.75f) : 0f);
            float width = 0.006f * PlayerScale;
            _laser.enabled = true;
            _laser.SetPosition(0, from); _laser.SetPosition(1, to);
            _laser.startColor = near; _laser.endColor = far;
            _laser.startWidth = width * 0.7f; _laser.endWidth = hit ? width : width * 0.4f;
        }

        protected virtual Color LaserColor { get { return Color.white; } }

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
            float d = 16f * (pressed ? 0.8f : hot ? 1.3f : 1f);
            float tx = local.x + W * 0.5f, ty = H * 0.5f - local.y;
            _cursorRect.anchoredPosition = new Vector2(tx - d * 0.5f, -(ty - d * 0.5f));
            _cursorRect.sizeDelta = new Vector2(d, d);
            _cursorRing.color = hot ? LaserColor : new Color(0f, 0f, 0f, 0.5f);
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
                Panel.anchoredPosition = ClampScreen(_screenPos);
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
                Panel.anchoredPosition = Vector2.zero;
                Resize();
                RestoreCursor();
                PlaceOrRestore();
            }
            Dirty = true;
        }

        protected virtual float ScreenFill { get { return 0.9f; } }

        private float ScreenScale
        {
            get { return Mathf.Clamp(Mathf.Min(Screen.width * ScreenFill / W, Screen.height * ScreenFill / H), 0.35f, 1.6f); }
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
            if (_canvasRect == null) return;
            float s = VrWidth * SizeSetting * PlayerScale / W;
            _canvasRect.localScale = new Vector3(s, s, s);
        }

        private void Place()
        {
            Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();
            if (cam == null || _canvasRect == null) return;
            MenuAnchor.GetPose(Config, cam, out Vector3 pos, out Quaternion rot);
            _canvasRect.SetPositionAndRotation(pos, rot);
            Resize();
            StorePose();
        }

        protected void Recenter()
        {
            if (_screen)
            {
                _screenPos = Vector2.zero;
                if (Panel != null) Panel.anchoredPosition = Vector2.zero;
                return;
            }
            if (_spotEntry != null) _spotEntry.Value = "";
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

        private void SaveSpot()
        {
            if (_spotEntry == null || _canvasRect == null || !HeadFrame(out Vector3 origin, out Quaternion yaw)) return;
            Quaternion inv = Quaternion.Inverse(yaw);
            Vector3 p = inv * (_canvasRect.position - origin) / PlayerScale;
            Quaternion q = inv * _canvasRect.rotation;
            float[] v = { p.x, p.y, p.z, q.x, q.y, q.z, q.w };
            string[] parts = new string[v.Length];
            for (int i = 0; i < v.Length; i++) parts[i] = v[i].ToString("0.#####", CultureInfo.InvariantCulture);
            _spotEntry.Value = string.Join(",", parts);
        }

        private bool TryLoadSpot(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero; rotation = Quaternion.identity;
            string raw = _spotEntry != null ? _spotEntry.Value : null;
            if (string.IsNullOrEmpty(raw)) return false;
            string[] parts = raw.Split(',');
            if (parts.Length != 7) return false;
            float[] v = new float[7];
            for (int i = 0; i < 7; i++)
            {
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return false;
                if (float.IsNaN(v[i]) || float.IsInfinity(v[i])) return false;
            }
            position = new Vector3(v[0], v[1], v[2]);
            rotation = new Quaternion(v[3], v[4], v[5], v[6]);
            float len = Mathf.Sqrt(rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w);
            if (len < 0.5f || position.magnitude > 2.5f || position.magnitude < 0.1f) return false;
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

        private void HoldInHand(Transform hold)
        {
            Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();
            if (hold == null || cam == null || _canvasRect == null) return;
            float s = Mathf.Abs(_canvasRect.lossyScale.x);
            Vector3 flat = Vector3.ProjectOnPlane(hold.position - cam.transform.position, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-6f) flat = Vector3.forward;
            Quaternion yaw = Quaternion.LookRotation(flat.normalized, Vector3.up);
            Vector3 offset = new Vector3(0f, H * s * 0.5f + 0.06f * PlayerScale, 0.03f * PlayerScale);
            Vector3 target = hold.position + yaw * offset;
            Vector3 look = target - cam.transform.position;
            Quaternion rot = look.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(look.normalized, Vector3.up) : _canvasRect.rotation;
            float k = 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime);
            _canvasRect.SetPositionAndRotation(Vector3.Lerp(_canvasRect.position, target, k), Quaternion.Slerp(_canvasRect.rotation, rot, k));
        }

        private bool HandTouching(Transform hand)
        {
            if (hand == null || Panel == null) return false;
            Vector3 l = Panel.InverseTransformPoint(hand.position);
            float depth = Mathf.Abs(l.z) * Mathf.Abs(Panel.lossyScale.z);
            return depth < 0.09f * PlayerScale && Mathf.Abs(l.x) <= W * 0.5f + 20f && Mathf.Abs(l.y) <= H * 0.5f + 20f;
        }

        private void Follow()
        {
            Resize();
            if (_grabbing || _resizing) return;
            Transform ride = RideHand;
            if (ride != null) { HoldInHand(ride); StorePose(); return; }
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

            var go = new GameObject("Nonsense" + SkinName + "Menu");
            if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
            _canvasRect = go.AddComponent<RectTransform>();
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 112;
            _scaler = go.AddComponent<CanvasScaler>();
            go.AddComponent<GraphicRaycaster>();
            _canvasRect.sizeDelta = new Vector2(W, H);

            Panel = NonsenseUI.Rect("Panel", _canvasRect);
            Panel.anchorMin = Panel.anchorMax = Panel.pivot = new Vector2(0.5f, 0.5f);
            Panel.sizeDelta = new Vector2(W, H);
            Panel.anchoredPosition = Vector2.zero;
            _group = Panel.gameObject.AddComponent<CanvasGroup>();

            RectTransform chrome = NonsenseUI.TopLeft("Chrome", Panel, 0f, 0f, W, H);
            BuildChrome(chrome);
            Root = NonsenseUI.TopLeft("Root", Panel, 0f, 0f, W, H);

            _cursorRect = NonsenseUI.TopLeft("Cursor", Panel, 0f, 0f, 16f, 16f);
            RectTransform fill = NonsenseUI.Rect("Fill", _cursorRect);
            NonsenseUI.Stretch(fill);
            NonsenseUI.Image(fill, NonsenseSprites.Circle(), Color.white, Image.Type.Simple);
            RectTransform ring = NonsenseUI.Rect("Ring", _cursorRect);
            NonsenseUI.Stretch(ring);
            _cursorRing = NonsenseUI.Image(ring, NonsenseSprites.CircleRing(2f), new Color(0f, 0f, 0f, 0.5f), Image.Type.Simple);
            _cursorRect.gameObject.SetActive(false);

            Panel.gameObject.SetActive(false);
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

        private void OnEnable() { PadNav.Register(this); }

        private void OnDestroy()
        {
            PadNav.Unregister(this);
            Skins.Remove(this);
            if (_canvasRect != null) Destroy(_canvasRect.gameObject);
            if (_laser != null) Destroy(_laser.gameObject);
        }

        // Controller highlight navigation: every clickable box, in screen pixels.
        bool IPadNavSource.PadNavOpen { get { return _open && _screen && _built && _vis > 0.5f; } }

        void IPadNavSource.PadNavTargets(List<Rect> screenRects)
        {
            if (Panel == null) return;
            for (int i = 0; i < _hits.Count; i++)
            {
                HitBox h = _hits[i];
                if (h == null || h.Click == null) continue;
                Vector2 a = PadNav.ScreenPoint(Panel, _canvas, new Vector2(h.X - W * 0.5f, H * 0.5f - (h.Y + h.Bh)));
                Vector2 b = PadNav.ScreenPoint(Panel, _canvas, new Vector2(h.X + h.Bw - W * 0.5f, H * 0.5f - h.Y));
                screenRects.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
            }
        }

        // -----------------------------------------------------------------
        // Lines → common shapes (skins draw them their own way)
        // -----------------------------------------------------------------
        protected static bool IsToggle(PageLine l) { return l.Kind == LineKind.On || l.Kind == LineKind.Off; }
        protected static bool IsStepper(PageLine l) { return l.Dec != null || l.Inc != null; }

        /// <summary>A mod's settings page as lines (the title line dropped).</summary>
        protected List<PageLine> ModSettingsLines(Mod mod)
        {
            var lines = new List<PageLine>();
            if (mod == null) return lines;
            try
            {
                NonsensePage page = ModRegistry.BuildSettingsPage(Menu, mod);
                if (page != null) PageLines.BuildEditable(page, null, lines);
                UseDropdowns(lines);
            }
            catch (Exception e) { Plugin.Log?.LogWarning(SkinName + " settings: " + e.Message); }
            lines.RemoveAll(l => l == null || l.Kind == LineKind.Image);
            if (lines.Count > 0 && lines[0].Kind == LineKind.Header) lines.RemoveAt(0);
            return lines;
        }

        protected static int SettingsTab { get { return TabIndex("Settings"); } }

        /// <summary>The tab's sub-tabs; the Settings tab gets this skin's own group first.</summary>
        protected List<string> GroupsWithOwn(int tab)
        {
            var groups = new List<string>(GroupsOf(tab));
            if (tab >= 0 && tab == SettingsTab) groups.Insert(0, SkinName);
            return groups;
        }

        /// <summary>Lines of a sub-tab, with this skin's own group on the Settings tab.</summary>
        protected List<PageLine> LinesWithOwn(int tab, string group)
        {
            if (tab >= 0 && tab == SettingsTab && group == SkinName) return OwnLines();
            return LinesOf(tab, group);
        }

        /// <summary>This skin's own settings group (Settings tab).</summary>
        protected virtual List<PageLine> OwnLines() { return OwnSettings(); }

        protected static string Fit(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Length <= max ? text : text.Substring(0, Mathf.Max(1, max - 1)) + "\u2026";
        }

        /// <summary>Settings → this skin: size, pointer hand, recenter and switching style.</summary>
        protected List<PageLine> OwnSettings()
        {
            var list = new List<PageLine>();
            list.Add(new PageLine
            {
                Label = "Size (VR)", Kind = LineKind.Value,
                Value = () => SizeSetting.ToString("0.00", CultureInfo.InvariantCulture) + "x",
                Dec = () => SizeSetting = Mathf.Round((SizeSetting - 0.05f) * 100f) / 100f,
                Inc = () => SizeSetting = Mathf.Round((SizeSetting + 0.05f) * 100f) / 100f
            });
            list.Add(new PageLine
            {
                Label = "Pointer hand", Kind = LineKind.Value,
                Value = () => PointerLeft ? "Left" : "Right",
                Dec = () => PointerLeft = !PointerLeft,
                Inc = () => PointerLeft = !PointerLeft
            });
            list.Add(new PageLine { Label = "Recenter", Kind = LineKind.Action, Value = () => "In front of you", Click = Recenter });
            list.InsertRange(0, SharedLines());
            return list;
        }
    }
}
