using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using NonsenseMenu.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Onyx (menu style 12): a clean desktop-client style window. A sidebar
    /// with sections (Main / Core / Menu) and a profile card at the bottom; a
    /// top bar with a save button, the config and config-group dropdowns and
    /// search; and each tab's sub-tabs as cards in two columns with real
    /// switches, slider tracks, dropdowns, colour pickers and a three-dot
    /// button on mods that have settings. Dark and light themes.
    ///
    /// Extra pages: Inventory (wear any cosmetic on yourself, with a live
    /// preview gorilla you can spin, and your colour), Configs (create, save,
    /// rename, delete, groups, share by clipboard) and Menu (interaction
    /// mode, placement, size and height with a ghost preview, render quality,
    /// auto hide, haptics and animations, anchor hand).
    ///
    /// Our own design and branding; the layout idea follows the common
    /// "desktop client" menu look the user showed us.
    /// </summary>
    internal sealed partial class OnyxMenu : MonoBehaviour, IPadNavSource
    {
        internal const int Style = 12;
        private const string Section = "Onyx";

        // Layout, in panel units (top-left origin).
        private const float W = 1120f, H = 700f;
        private const float SideW = 232f, TopH = 62f;
        private const float VX = SideW + 16f, VY = TopH + 34f;           // content viewport
        private const float VW = W - SideW - 32f, VH = H - TopH - 34f - 14f;
        private const float WorldWidth = 0.6f;                         // metres wide at Size 1

        internal static readonly string[] InteractNames = { "Raycast (laser line)", "Cursor (dot, no line)", "Touch (finger)" };
        internal static readonly string[] PlaceNames = { "Float on hand", "Wrist menu", "Panel in the world" };
        internal static readonly string[] QualityNames = { "Extra High", "High", "Medium", "Low" };
        internal static readonly string[] HideNames = { "Off", "10 s", "20 s", "30 s", "1 min", "2 min" };
        private static readonly float[] HideSeconds = { 0f, 10f, 20f, 30f, 60f, 120f };
        internal static readonly string[] ThemeNames = { "Dark", "Light" };

        private NonsenseMenuBehaviour _menu;
        private MenuConfig _config;
        private ConfigEntry<int> _interact, _place, _quality, _autoHide, _theme, _anchor;
        private ConfigEntry<float> _size, _height;
        private ConfigEntry<bool> _haptics, _scaleAnim, _fadeAnim;
        private ConfigEntry<string> _accent, _groupsEntry, _groupMap, _usage, _savedSpot;

        private bool _built, _open, _active, _dirty;
        private float _vis;
        private Canvas _canvas;
        private CanvasScaler _scaler;
        private CanvasGroup _group;
        private RectTransform _canvasRect, _panel, _root, _viewport, _scrollRoot, _popRoot, _cursorRect;
        private Image _cursorRing;
        private LineRenderer _laser;
        private GameObject _ghostGo;
        private RectTransform _ghostRect, _ghostScreen;

        // ---- pointer state -------------------------------------------------
        private bool _screen, _down, _hasSmooth, _pokeDown;
        private readonly SteadyAim.Aim _aim = new SteadyAim.Aim();
        private SteadyAim.Sticky _sticky;
        private float _lastPress = -10f;
        private Hit _hover, _dragHit;
        private Vector2 _lastPointer;
        private bool _scrollDrag;
        private float _scrollDragStart, _scrollDragFrom;
        private float _lastActive;
        private bool _cursorSaved, _savedVisible;
        private CursorLockMode _savedLock;
        private Vector2 _screenPos, _winDragFrom, _winDragMouse;
        private bool _winDrag;

        // ---- placement -----------------------------------------------------
        private bool _placed;
        private Vector3 _localPos;
        private Quaternion _localRot = Quaternion.identity;
        private bool _grabbing;
        private Vector3 _grabPos;
        private Quaternion _grabRot = Quaternion.identity;
        private float _pendingSize = -1f, _pendingHeight = -100f, _ghostUntil;

        private static float PlayerScale { get { return MenuAnchor.PlayerScale; } }
        private static Transform Body { get { return GorillaLocomotion.GTPlayer.Instance != null ? GorillaLocomotion.GTPlayer.Instance.transform : null; } }

        internal bool IsOpen { get { return _open; } }
        // Typing in the keyboard, or typing a search straight from the PC keyboard (mod keybinds pause).
        internal bool IsTyping { get { return _open && (_edit != null || (_view == View.Search && _screen)); } }

        private bool RightAnchor { get { return _anchor != null && _anchor.Value == 1; } }
        private static OnyxMenu _self;

        /// <summary>On a hand or wrist rather than a panel in the world (for the setup guide).</summary>
        internal static bool OnHand
        {
            get { return _self != null && _self.PlaceMode != 2; }
            set { if (_self != null && _self._place != null) _self._place.Value = value ? 0 : 2; }
        }

        private int PlaceMode { get { return _place != null ? Mathf.Clamp(_place.Value, 0, 2) : 0; } }
        private int Interact { get { return _interact != null ? Mathf.Clamp(_interact.Value, 0, 2) : 0; } }
        private int Quality { get { return _quality != null ? Mathf.Clamp(_quality.Value, 0, 3) : 1; } }
        private float AppliedSize { get { return _size != null ? _size.Value : 1f; } }
        private float AppliedHeight { get { return _height != null ? _height.Value : 0f; } }
        private float ShownSize { get { return _pendingSize > 0f ? _pendingSize : AppliedSize; } }
        private float ShownHeight { get { return _pendingHeight > -50f ? _pendingHeight : AppliedHeight; } }

        internal void Initialize(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            _menu = menu;
            _config = config;
            if (config == null || config.File == null) return;
            ConfigFile f = config.File;
            _interact = f.Bind(Section, "Interaction", 0, new ConfigDescription("VR: 0 raycast (laser line), 1 cursor (just a dot, click with the trigger), 2 touch with your finger", new AcceptableValueRange<int>(0, 2)));
            _self = this;
            _place = f.Bind(Section, "Placement", 0, new ConfigDescription("VR: 0 floats above your hand, 1 small wrist menu, 2 a panel in the world (grip to move it)", new AcceptableValueRange<int>(0, 2)));
            _quality = f.Bind(Section, "Render Quality", 1, new ConfigDescription("0 extra high, 1 high, 2 medium, 3 low: lower draws fewer shadows and refreshes live values less often", new AcceptableValueRange<int>(0, 3)));
            _autoHide = f.Bind(Section, "Auto Hide", 0, new ConfigDescription("Close the menu after you leave it alone: 0 off, 1 10 s, 2 20 s, 3 30 s, 4 1 min, 5 2 min", new AcceptableValueRange<int>(0, HideSeconds.Length - 1)));
            _theme = f.Bind(Section, "Theme", 0, new ConfigDescription("0 dark, 1 light", new AcceptableValueRange<int>(0, 1)));
            _anchor = f.Bind(Section, "Anchor Hand", 0, new ConfigDescription("VR: the hand the menu sits on (0 left, 1 right); you point with the other", new AcceptableValueRange<int>(0, 1)));
            _size = f.Bind(Section, "Size", 1f, new ConfigDescription("Menu size (1 = 60 cm wide in VR)", new AcceptableValueRange<float>(0.4f, 1.8f)));
            _height = f.Bind(Section, "Height Offset", 0f, new ConfigDescription("VR: raise or lower the menu (metres)", new AcceptableValueRange<float>(-0.4f, 0.4f)));
            _haptics = f.Bind(Section, "Haptics", true, "A little buzz when you press something");
            _scaleAnim = f.Bind(Section, "Scale Animation", true, "The menu grows in when it opens");
            _fadeAnim = f.Bind(Section, "Fade Animation", true, "The menu fades in and out");
            _accent = f.Bind(Section, "Accent", "4F7CFF", "Accent colour (hex) for switches, sliders and highlights");
            _groupsEntry = f.Bind(Section, "Config Groups", "Main", "Your config groups, separated by |");
            _groupMap = f.Bind(Section, "Config Group Map", "", "Which group each config is in (name=group, separated by |)");
            _usage = f.Bind(Section, "Usage", "", "How often you use each mod from this menu (for search suggestions)");
            _savedSpot = f.Bind(Section, "Panel Spot", "", "Where the world panel was left (relative to you)");
            Application.onBeforeRender += BeforeRender;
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
                _dirty = true;
                _active = true;
                _placed = false;
                _hasSmooth = false;
                _pokeDown = false;
                _lastActive = Time.unscaledTime;
                _panel.gameObject.SetActive(true);
                if (_view == View.Inventory) EnterInventory();
                ApplyMode(!NonsenseMenuBehaviour.IsVrActive());
            }
            else
            {
                if (_edit != null) FinishKeys(false);
                ClosePop();
                _grabbing = false;
                _dragHit = null;
                _scrollDrag = false;
                _winDrag = false;
                ApplyPending();
                HideLaser();
                HideGhost();
                RestoreCursor();
                LeaveInventory();
            }
        }

        private void OnDestroy()
        {
            Application.onBeforeRender -= BeforeRender;
            PadNav.Unregister(this);
            if (_canvasRect != null) Destroy(_canvasRect.gameObject);
            if (_laser != null) Destroy(_laser.gameObject);
            if (_ghostGo != null) Destroy(_ghostGo);
        }

        private void LateUpdate()
        {
            if (!_active) return;
            if (_open && (_config == null || _config.MenuStyle.Value != Style)) SetOpen(false);
            try
            {
                Keyboard kb = Keyboard.current;
                if (_open && kb != null && !RightClickMenu.Busy)
                {
                    if (_edit != null)
                    {
                        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) FinishKeys(true);
                        else if (kb.escapeKey.wasPressedThisFrame) FinishKeys(false);
                        else if (_edit.ReadPc()) { _dirty = true; _lastActive = Time.unscaledTime; }
                    }
                    else if (kb.escapeKey.wasPressedThisFrame) Back();
                    else if (_view != View.Search && (kb.slashKey.wasPressedThisFrame || (kb.ctrlKey.isPressed && kb.fKey.wasPressedThisFrame))) StartSearch();
                }

                bool screen = !NonsenseMenuBehaviour.IsVrActive();
                if (screen != _screen) ApplyMode(screen);

                // Auto hide: closes after you leave it alone for a while.
                float hide = HideSeconds[_autoHide != null ? Mathf.Clamp(_autoHide.Value, 0, HideSeconds.Length - 1) : 0];
                if (_open && hide > 0f && _edit == null && Time.unscaledTime - _lastActive > hide) SetOpen(false);

                // Ghost preview: size / height changes apply once you stop changing them.
                if (_pendingSize > 0f || _pendingHeight > -50f)
                {
                    if (Time.unscaledTime > _ghostUntil) ApplyPending();
                    else ShowGhost();
                }

                AnimateOpen();
                if (!_open && _vis <= 0.001f)
                {
                    _panel.gameObject.SetActive(false);
                    _active = false;
                    HideLaser();
                    return;
                }
                if (_open && _menu != null) _menu.HidePointer();
                if (!_screen) Place(false);
                if (_open)
                {
                    if (_screen) ScreenInput();
                    else VrInputFrame();
                }
                ReadSearchTyping();
                TickLive();
                Refresh();
            }
            catch (Exception e) { Plugin.Log?.LogError("Onyx menu: " + e); }
        }

        private void AnimateOpen()
        {
            float target = _open ? 1f : 0f;
            bool scale = _scaleAnim == null || _scaleAnim.Value;
            bool fade = _fadeAnim == null || _fadeAnim.Value;
            if (!scale && !fade) _vis = target;
            else _vis = Mathf.MoveTowards(_vis, target, Time.unscaledDeltaTime * (_open ? 7f : 9f));
            float e = _vis * _vis * (3f - 2f * _vis);
            if (_group != null) _group.alpha = fade ? e : (_vis > 0f ? 1f : 0f);
            float s = scale ? Mathf.Lerp(0.88f, 1f, e) : 1f;
            if (_panel != null) _panel.localScale = new Vector3(s, s, 1f);
        }

        private void Buzz(float strength)
        {
            if (_haptics != null && !_haptics.Value) return;
            if (GorillaTagger.Instance == null) return;
            GorillaTagger.Instance.StartVibration(PointerLeft, strength, 0.03f);
        }

        // -----------------------------------------------------------------
        // Placement
        // -----------------------------------------------------------------
        private bool PointerLeft { get { return PlaceMode == 2 ? false : RightAnchor; } }

        private Transform AnchorHand
        {
            get
            {
                GorillaTagger t = GorillaTagger.Instance;
                if (t == null) return null;
                return RightAnchor ? t.rightHandTransform : t.leftHandTransform;
            }
        }

        private Transform PointerHand
        {
            get
            {
                GorillaTagger t = GorillaTagger.Instance;
                if (t == null) return null;
                return PointerLeft ? t.leftHandTransform : t.rightHandTransform;
            }
        }

        private void BeforeRender()
        {
            if (!_active || _screen || _canvasRect == null) return;
            try { Place(false); } catch { }
        }

        /// <summary>Where the menu goes for a size and height (VR). False when it cannot be placed yet.</summary>
        private bool PoseFor(float size, float height, out Vector3 pos, out Quaternion rot, out float scale)
        {
            pos = Vector3.zero; rot = Quaternion.identity;
            float s = PlayerScale;
            int mode = PlaceMode;
            scale = Mathf.Clamp(size, 0.3f, 2f) * WorldWidth * s / W * (mode == 1 ? 0.55f : 1f);
            Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();
            if (cam == null) return false;
            Vector3 head = cam.transform.position;
            if (mode == 2)
            {
                Transform body = Body;
                if (_grabbing) { pos = _grabPos; rot = _grabRot; return true; }
                if (!_placed || body == null) return false;
                pos = body.TransformPoint(_localPos) + Vector3.up * (height * s);
                rot = body.rotation * _localRot;
                return true;
            }
            Transform hand = AnchorHand;
            if (hand == null) return false;
            float lift = mode == 1 ? 0.05f : 0.06f;
            float half = H * scale * 0.5f;
            pos = hand.position + Vector3.up * (half + (lift + height) * s);
            if (mode == 1) pos += (head - hand.position).normalized * (0.03f * s);
            Vector3 look = pos - head;
            rot = look.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(look.normalized, Vector3.up) : Quaternion.identity;
            return true;
        }

        private void Place(bool snap)
        {
            if (_canvasRect == null || !_open) return;
            if (PlaceMode == 2 && !_placed && !_grabbing) PlaceWorldPanel();
            if (!PoseFor(AppliedSize, AppliedHeight, out Vector3 pos, out Quaternion rot, out float scale)) return;
            _canvasRect.localScale = new Vector3(scale, scale, scale);
            if (snap || PlaceMode != 0 || (_canvasRect.position - pos).sqrMagnitude > 1f)
            {
                _canvasRect.SetPositionAndRotation(pos, rot);
                return;
            }
            float k = 1f - Mathf.Exp(-30f * Time.unscaledDeltaTime);
            _canvasRect.SetPositionAndRotation(Vector3.Lerp(_canvasRect.position, pos, k), Quaternion.Slerp(_canvasRect.rotation, rot, k));
        }

        /// <summary>World panel: where you left it (relative to you), else in front of you.</summary>
        private void PlaceWorldPanel()
        {
            Transform body = Body;
            Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();
            if (body == null || cam == null) return;
            if (TryLoadSpot(out Vector3 lp, out Quaternion lr)) { _localPos = lp; _localRot = lr; _placed = true; return; }
            Transform head = cam.transform;
            Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            flat.Normalize();
            float s = PlayerScale;
            Vector3 pos = head.position + flat * (0.62f * s) + Vector3.up * (-0.1f * s);
            Quaternion rot = Quaternion.LookRotation(flat, Vector3.up);
            _localPos = body.InverseTransformPoint(pos);
            _localRot = Quaternion.Inverse(body.rotation) * rot;
            _placed = true;
        }

        private void SaveSpot()
        {
            if (_savedSpot == null) return;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            float[] v = { _localPos.x, _localPos.y, _localPos.z, _localRot.x, _localRot.y, _localRot.z, _localRot.w };
            var parts = new string[v.Length];
            for (int i = 0; i < v.Length; i++) parts[i] = v[i].ToString("0.#####", ci);
            _savedSpot.Value = string.Join(",", parts);
        }

        private bool TryLoadSpot(out Vector3 pos, out Quaternion rot)
        {
            pos = Vector3.zero; rot = Quaternion.identity;
            string raw = _savedSpot != null ? _savedSpot.Value : null;
            if (string.IsNullOrEmpty(raw)) return false;
            string[] p = raw.Split(',');
            if (p.Length != 7) return false;
            var v = new float[7];
            for (int i = 0; i < 7; i++)
                if (!float.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i]) || float.IsNaN(v[i])) return false;
            pos = new Vector3(v[0], v[1], v[2]);
            if (pos.magnitude > 3f) return false;
            rot = new Quaternion(v[3], v[4], v[5], v[6]);
            float len = Mathf.Sqrt(rot.x * rot.x + rot.y * rot.y + rot.z * rot.z + rot.w * rot.w);
            if (len < 0.5f) return false;
            rot = new Quaternion(rot.x / len, rot.y / len, rot.z / len, rot.w / len);
            return true;
        }

        private void RecenterPanel()
        {
            if (_savedSpot != null) _savedSpot.Value = "";
            _placed = false;
            _screenPos = Vector2.zero;
            if (_screen && _panel != null) _panel.anchoredPosition = Vector2.zero;
        }

        // ---- ghost preview ---------------------------------------------------
        private void SetPendingSize(float v) { _pendingSize = Mathf.Clamp(Mathf.Round(v * 20f) / 20f, 0.4f, 1.8f); _ghostUntil = Time.unscaledTime + 1.4f; }
        private void SetPendingHeight(float v) { _pendingHeight = Mathf.Clamp(Mathf.Round(v * 100f) / 100f, -0.4f, 0.4f); _ghostUntil = Time.unscaledTime + 1.4f; }

        private void ApplyPending()
        {
            if (_pendingSize > 0f && _size != null) _size.Value = _pendingSize;
            if (_pendingHeight > -50f && _height != null) _height.Value = _pendingHeight;
            bool had = _pendingSize > 0f || _pendingHeight > -50f;
            _pendingSize = -1f;
            _pendingHeight = -100f;
            HideGhost();
            if (had && _screen) ApplyScreenScale();
            if (had) _dirty = true;
        }

        private void ShowGhost()
        {
            if (_screen)
            {
                if (_ghostScreen == null || _canvasRect == null) return;
                _ghostScreen.gameObject.SetActive(true);
                float k = ShownSize / Mathf.Max(0.01f, AppliedSize);
                _ghostScreen.sizeDelta = new Vector2(W * k, H * k);
                _ghostScreen.anchoredPosition = _panel.anchoredPosition;
                return;
            }
            if (_ghostGo == null) BuildGhost();
            if (!PoseFor(ShownSize, ShownHeight, out Vector3 pos, out Quaternion rot, out float scale)) return;
            _ghostGo.SetActive(true);
            _ghostRect.SetPositionAndRotation(pos, rot);
            _ghostRect.localScale = new Vector3(scale, scale, scale);
        }

        private void HideGhost()
        {
            if (_ghostGo != null) _ghostGo.SetActive(false);
            if (_ghostScreen != null) _ghostScreen.gameObject.SetActive(false);
        }

        private void BuildGhost()
        {
            _ghostGo = new GameObject("NonsenseOnyxGhost");
            if (Plugin.Root != null) _ghostGo.transform.SetParent(Plugin.Root.transform, false);
            _ghostRect = _ghostGo.AddComponent<RectTransform>();
            Canvas c = _ghostGo.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            c.sortingOrder = 111;
            _ghostRect.sizeDelta = new Vector2(W, H);
            RectTransform fill = NonsenseUI.Rect("Fill", _ghostRect);
            NonsenseUI.Stretch(fill);
            NonsenseUI.Image(fill, NonsenseSprites.Rounded(18), new Color(1f, 1f, 1f, 0.06f));
            RectTransform edge = NonsenseUI.Rect("Edge", _ghostRect);
            NonsenseUI.Stretch(edge);
            NonsenseUI.Outline(edge, new Color(1f, 1f, 1f, 0.7f), 18, 3);
            _ghostGo.SetActive(false);
        }

        // -----------------------------------------------------------------
        // Input
        // -----------------------------------------------------------------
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
            if (Mathf.Abs(p.x) > W * 0.5f + 30f || Mathf.Abs(p.y) > H * 0.5f + 30f) return false;
            hitWorld = _panel.TransformPoint(p);
            local = new Vector2(p.x, p.y);
            return true;
        }

        private void VrInputFrame()
        {
            if (GorillaTagger.Instance == null || _vis < 0.5f) { HideLaser(); return; }
            Transform hand = PointerHand;
            if (hand == null) return;
            bool left = PointerLeft;
            ControllerInputPoller poller = ControllerInputPoller.instance;
            float trigger = poller != null ? (left ? poller.leftControllerIndexFloat : poller.rightControllerIndexFloat) : 0f;
            bool bound = VrInput.Held(left ? VrButton.LeftTrigger : VrButton.RightTrigger);
            bool grip = VrInput.Held(left ? VrButton.LeftGrip : VrButton.RightGrip) ||
                        (poller != null && (left ? poller.leftControllerGripFloat : poller.rightControllerGripFloat) > 0.6f);
            Vector2 stick = left ? VrInput.LeftStick() : VrInput.RightStick();

            // Touch: the tip of your finger presses what it touches.
            if (Interact == 2 && PokeFrame(hand)) return;

            Vector3 raw = hand.position + hand.forward * (0.04f * PlayerScale);
            if (!_hasSmooth) _aim.Reset();
            _aim.Update(raw, hand.forward, bound ? 1f : trigger, 18f, _dragHit != null || _scrollDrag || _grabbing);
            _hasSmooth = true;
            Vector3 origin = _aim.Origin, dir = _aim.Direction;
            bool click = bound || trigger > (_down ? 0.35f : 0.6f);
            bool pressed = click && !_down;
            _down = click;
            bool onPanel = RayToPanel(origin, dir, out Vector3 hitWorld, out Vector2 local);

            // World panel: grip while pointing at it to carry it; let go and it stays there.
            if (PlaceMode == 2)
            {
                if (!_grabbing && grip && onPanel)
                {
                    _grabbing = true;
                    _grabPos = _canvasRect.position;
                    _grabRot = _canvasRect.rotation;
                    _grabOffset = Quaternion.Inverse(hand.rotation) * (_canvasRect.position - hand.position);
                    _grabRotOffset = Quaternion.Inverse(hand.rotation) * _canvasRect.rotation;
                    Buzz(0.3f);
                }
                if (_grabbing)
                {
                    if (!grip)
                    {
                        _grabbing = false;
                        Transform body = Body;
                        if (body != null)
                        {
                            _localPos = body.InverseTransformPoint(_canvasRect.position - Vector3.up * (AppliedHeight * PlayerScale));
                            _localRot = Quaternion.Inverse(body.rotation) * _canvasRect.rotation;
                            _placed = true;
                            SaveSpot();
                        }
                    }
                    else
                    {
                        _grabPos = hand.position + hand.rotation * _grabOffset;
                        _grabRot = hand.rotation * _grabRotOffset;
                    }
                }
            }

            if (onPanel) _lastActive = Time.unscaledTime;
            // Thumbstick up / down scrolls the cards.
            if (onPanel && Mathf.Abs(stick.y) > 0.25f) ScrollBy(-stick.y * 900f * Time.unscaledDeltaTime);

            if (PointerFrame(onPanel && !_grabbing, local, pressed, click)) Buzz(0.3f);
            bool line = Interact == 0;
            if (line) DrawLaser(origin, onPanel ? hitWorld : origin + dir * (0.6f * PlayerScale), onPanel, click);
            else HideLaserOnly();
            UpdateCursor(onPanel, local, _hover != null, click);
        }

        private Vector3 _grabOffset;
        private Quaternion _grabRotOffset = Quaternion.identity;

        private bool PokeFrame(Transform hand)
        {
            if (hand == null || _panel == null) return false;
            Vector3 tip = hand.TransformPoint(new Vector3(0f, -0.1f, 0f));
            Vector3 l = _panel.InverseTransformPoint(tip);
            float depth = Mathf.Abs(l.z) * Mathf.Abs(_panel.lossyScale.z);
            bool inside = Mathf.Abs(l.x) <= W * 0.5f + 20f && Mathf.Abs(l.y) <= H * 0.5f + 20f;
            float s = PlayerScale;
            if (!inside || depth > 0.08f * s) { _pokeDown = false; return false; }
            bool touching = depth < (_pokeDown ? 0.04f : 0.02f) * s;
            bool pressed = touching && !_pokeDown;
            _pokeDown = touching;
            var local = new Vector2(l.x, l.y);
            _lastActive = Time.unscaledTime;
            if (PointerFrame(true, local, pressed, touching)) Buzz(0.35f);
            HideLaserOnly();
            UpdateCursor(true, local, _hover != null, touching);
            return true;
        }

        private void ScreenInput()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            KeepCursorFree();
            if (_scaler != null && Mathf.Abs(_scaler.scaleFactor - ScreenScale) > 0.001f) ApplyScreenScale();
            Vector2 screen = mouse.position.ReadValue();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_panel, screen, null, out Vector2 local);
            bool inside = Mathf.Abs(local.x) <= W * 0.5f && Mathf.Abs(local.y) <= H * 0.5f;
            bool click = mouse.leftButton.isPressed;
            bool pressed = click && !_down;
            _down = click;
            if (inside) _lastActive = Time.unscaledTime;
            if (RightClickMenu.Busy) { PointerFrame(false, local, false, false); return; }

            // Drag the window by its top bar or the logo.
            float tx = local.x + W * 0.5f, ty = H * 0.5f - local.y;
            if (_winDrag)
            {
                if (!click) _winDrag = false;
                else
                {
                    float scale = Mathf.Max(0.0001f, _canvas.scaleFactor);
                    _screenPos = _winDragFrom + (screen - _winDragMouse) / scale;
                    _panel.anchoredPosition = _screenPos;
                }
                PointerFrame(false, local, false, false);
                return;
            }
            if (pressed && inside && _pop == Pop.None && ty < TopH && FindHit(tx, ty) == null)
            {
                _winDrag = true;
                _winDragMouse = screen;
                _winDragFrom = _panel.anchoredPosition;
                return;
            }
            PointerFrame(inside, local, pressed, click);
            float wheel = mouse.scroll.ReadValue().y;
            if (inside && Mathf.Abs(wheel) > 0.01f) ScrollBy(-Mathf.Sign(wheel) * 0.6f);
        }

        /// <summary>One pointer frame: hover, presses, drags (sliders, colours, spinning) and drag-scrolling.</summary>
        private bool PointerFrame(bool inside, Vector2 local, bool pressed, bool held)
        {
            float tx = local.x + W * 0.5f, ty = H * 0.5f - local.y;
            var p = new Vector2(tx, ty);

            // A drag in progress keeps going while held, wherever the pointer goes.
            if (_dragHit != null)
            {
                if (!held) _dragHit = null;
                else
                {
                    Rect r = RectOf(_dragHit);
                    if (_dragHit.Drag != null)
                        _dragHit.Drag(Mathf.Clamp01((tx - r.x) / Mathf.Max(1f, r.width)), Mathf.Clamp01((ty - r.y) / Mathf.Max(1f, r.height)));
                    if (_dragHit.Turn != null) _dragHit.Turn(tx - _lastPointer.x);
                    _lastPointer = p;
                    _dirty = true;
                    return false;
                }
            }
            if (_scrollDrag)
            {
                if (!held) _scrollDrag = false;
                else { SetScroll(_scrollDragFrom - (ty - _scrollDragStart)); return false; }
            }

            Hit found = null;
            if (inside)
            {
                int index = SteadyAim.Pick(_hits, RectOfHit, p, true, 22f, ref _sticky);
                found = index >= 0 ? _hits[index] : null;
            }
            else _sticky.Has = false;
            if (!ReferenceEquals(found, _hover))
            {
                if (_hover != null && _hover.Img != null) _hover.Img.color = _hover.Base;
                _hover = found;
                if (_hover != null && _hover.Img != null) _hover.Img.color = _hover.Over;
            }
            if (!pressed) return false;
            if (found != null && (found.Drag != null || found.Turn != null))
            {
                _dragHit = found;
                _lastPointer = p;
                Rect r = RectOf(found);
                if (found.Drag != null) found.Drag(Mathf.Clamp01((tx - r.x) / Mathf.Max(1f, r.width)), Mathf.Clamp01((ty - r.y) / Mathf.Max(1f, r.height)));
                _dirty = true;
                return true;
            }
            if (found != null && found.Click != null && SteadyAim.AllowPress(ref _lastPress))
            {
                MenuEvents.RaiseClicked();
                try { found.Click(); } catch (Exception e) { Plugin.Log?.LogWarning("Onyx click: " + e.Message); }
                _dirty = true;
                _nextCheck = 0f;
                return true;
            }
            // Pressing empty space in the cards drags them up and down.
            if (found == null && _pop == Pop.None && tx >= VX && tx <= VX + VW && ty >= VY && ty <= VY + VH)
            {
                _scrollDrag = true;
                _scrollDragStart = ty;
                _scrollDragFrom = _scroll;
            }
            // Pressing outside a pop-up closes it.
            else if (found == null && _pop != Pop.None) { ClosePop(); }
            return false;
        }

        private Hit FindHit(float x, float y)
        {
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                Rect r = RectOf(_hits[i]);
                if (r.Contains(new Vector2(x, y))) return _hits[i];
            }
            return null;
        }

        // ---- laser and cursor -------------------------------------------------
        private void DrawLaser(Vector3 from, Vector3 to, bool hit, bool pressed)
        {
            if (!_open) { HideLaser(); return; }
            if (_laser == null)
            {
                Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                var go = new GameObject("NonsenseOnyxLaser");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _laser = go.AddComponent<LineRenderer>();
                _laser.positionCount = 2; _laser.useWorldSpace = true; _laser.numCapVertices = 6;
                _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _laser.receiveShadows = false;
                _laser.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            Color c = Accent;
            float width = 0.005f * PlayerScale;
            _laser.enabled = true;
            _laser.SetPosition(0, from); _laser.SetPosition(1, to);
            _laser.startColor = new Color(c.r, c.g, c.b, hit ? 0.3f : 0.15f);
            _laser.endColor = new Color(c.r, c.g, c.b, hit ? (pressed ? 1f : 0.8f) : 0f);
            _laser.startWidth = width * 0.7f; _laser.endWidth = hit ? width : width * 0.4f;
        }

        private void HideLaserOnly() { if (_laser != null) _laser.enabled = false; }

        private void HideLaser()
        {
            HideLaserOnly();
            UpdateCursor(false, Vector2.zero, false, false);
        }

        private void UpdateCursor(bool show, Vector2 local, bool hot, bool pressed)
        {
            if (_cursorRect == null) return;
            if (!show || _screen)
            {
                if (_cursorRect.gameObject.activeSelf) _cursorRect.gameObject.SetActive(false);
                return;
            }
            if (!_cursorRect.gameObject.activeSelf) _cursorRect.gameObject.SetActive(true);
            float d = (Interact == 1 ? 22f : 16f) * (pressed ? 0.8f : hot ? 1.3f : 1f);
            float tx = local.x + W * 0.5f, ty = H * 0.5f - local.y;
            _cursorRect.anchoredPosition = new Vector2(tx - d * 0.5f, -(ty - d * 0.5f));
            _cursorRect.sizeDelta = new Vector2(d, d);
            _cursorRing.color = hot ? Accent : new Color(0f, 0f, 0f, 0.55f);
            _cursorRect.SetAsLastSibling();
        }

        // -----------------------------------------------------------------
        // Modes and setup
        // -----------------------------------------------------------------
        private void ApplyMode(bool screen)
        {
            if (_canvas == null) return;
            _screen = screen;
            HideGhost();
            if (screen)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.worldCamera = null;
                if (_scaler != null) { _scaler.enabled = true; _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; }
                ApplyScreenScale();
                _canvasRect.localScale = Vector3.one;
                _panel.anchoredPosition = _screenPos;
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
                RestoreCursor();
                Place(true);
            }
        }

        private float ScreenScale
        {
            get { return Mathf.Clamp(Mathf.Min(Screen.width * 0.92f / W, Screen.height * 0.92f / H), 0.35f, 1.6f) * Mathf.Clamp(AppliedSize, 0.4f, 1.8f); }
        }

        private void ApplyScreenScale()
        {
            if (_scaler != null && _screen) _scaler.scaleFactor = ScreenScale;
        }

        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;
            var go = new GameObject("NonsenseOnyxMenu");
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
            _group = _panel.gameObject.AddComponent<CanvasGroup>();
            _root = NonsenseUI.TopLeft("Root", _panel, 0f, 0f, W, H);

            // The cards scroll inside a clipped viewport.
            _viewport = NonsenseUI.TopLeft("Viewport", _panel, VX, VY, VW, VH);
            NonsenseUI.Clip(_viewport);
            _scrollRoot = NonsenseUI.TopLeft("Scroll", _viewport, 0f, 0f, VW, VH);
            _popRoot = NonsenseUI.TopLeft("Pop", _panel, 0f, 0f, W, H);

            _cursorRect = NonsenseUI.TopLeft("Cursor", _panel, 0f, 0f, 16f, 16f);
            RectTransform fill = NonsenseUI.Rect("Fill", _cursorRect);
            NonsenseUI.Stretch(fill);
            NonsenseUI.Image(fill, NonsenseSprites.Circle(), Color.white, Image.Type.Simple);
            RectTransform ring = NonsenseUI.Rect("Ring", _cursorRect);
            NonsenseUI.Stretch(ring);
            _cursorRing = NonsenseUI.Image(ring, NonsenseSprites.CircleRing(2f), new Color(0f, 0f, 0f, 0.55f), Image.Type.Simple);
            _cursorRect.gameObject.SetActive(false);

            _ghostScreen = NonsenseUI.Rect("GhostScreen", _canvasRect);
            _ghostScreen.anchorMin = _ghostScreen.anchorMax = _ghostScreen.pivot = new Vector2(0.5f, 0.5f);
            NonsenseUI.Outline(_ghostScreen, new Color(1f, 1f, 1f, 0.75f), 18, 3);
            _ghostScreen.gameObject.SetActive(false);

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

        private void OnEnable() { PadNav.Register(this); }

        bool IPadNavSource.PadNavOpen { get { return _open && _screen && _built && _vis > 0.5f; } }

        void IPadNavSource.PadNavTargets(List<Rect> screenRects)
        {
            if (_panel == null) return;
            for (int i = 0; i < _hits.Count; i++)
            {
                Hit h = _hits[i];
                if (h == null || (h.Click == null && h.Drag == null)) continue;
                Rect r = RectOf(h);
                if (r.x < -1000f) continue;
                Vector2 a = PadNav.ScreenPoint(_panel, _canvas, new Vector2(r.xMin - W * 0.5f, H * 0.5f - r.yMax));
                Vector2 b = PadNav.ScreenPoint(_panel, _canvas, new Vector2(r.xMax - W * 0.5f, H * 0.5f - r.yMin));
                screenRects.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
            }
        }
    }
}
