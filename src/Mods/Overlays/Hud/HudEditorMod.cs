using System.Collections.Generic;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NonsenseMenu.Mods.Overlays
{
    /// <summary>
    /// HUD Editor: move and resize every HUD that's on.
    /// PC: drag a HUD to move it, scroll over it (or drag its bottom-right
    /// corner) to resize, right-click to put it back, Esc when done.
    /// VR: point the right hand at a HUD, hold the trigger to move it, push
    /// the right stick up/down to resize, B puts it back.
    /// Spots are saved (BepInEx/config/NonsenseMenu.HudLayout.txt).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Overlays")]
    public sealed class HudEditorMod : Mod
    {
        /// <summary>True while editing: mouse look and the button clicker leave the mouse alone.</summary>
        internal static bool Editing;

        private static readonly Color FrameIdle = new Color(1f, 1f, 1f, 0.55f);
        private static readonly Color FrameHot = new Color(0.36f, 0.78f, 1f, 1f);
        private const float CornerPx = 26f;

        private readonly Dictionary<HudHandle, RectTransform> _frames = new Dictionary<HudHandle, RectTransform>();
        private readonly List<HudHandle> _gone = new List<HudHandle>();
        private readonly Vector3[] _world = new Vector3[4];
        private readonly Vector2[] _screen = new Vector2[4];

        private HudHandle _hover, _drag;
        private bool _resize;
        private Vector2 _startMouse, _startSpot, _grabOffset;
        private float _startScale, _startWidth;
        private bool _cursorSaved, _savedVisible;
        private CursorLockMode _savedLock;
        private bool _resetHeld;

        private GameObject _bannerRoot;
        private LineRenderer _laser;

        public HudEditorMod()
        {
            Name = "HUD Editor";
            isToggle = true;
            AddSetting(ModSetting.Info("how", "How",
                "PC: drag a HUD to move it, scroll over it or drag its bottom-right corner to resize, right-click puts it back, Esc when done. VR: point your right hand at a HUD, hold the trigger to move it, right stick up/down resizes, B puts it back",
                () => NonsenseMenuBehaviour.IsVrActive() ? "Point · trigger move · stick resize · B reset" : "Drag · scroll resize · right-click reset · Esc"));
            AddSetting(ModSetting.Info("count", "Moved HUDs",
                "How many HUDs have their own spot or size",
                () => HudLayoutStore.Count == 0 ? "None (all in their default spots)" : HudLayoutStore.Count + " HUD" + (HudLayoutStore.Count == 1 ? "" : "s")));
            AddSetting(ModSetting.Button("resetall", "Reset all HUDs",
                "Put every HUD back in its default spot and size", "Reset",
                () => { HudLayoutStore.ResetAll(); ModKit.Notify("HUD Editor", "Every HUD is back in its default spot."); }));
        }

        public override void OnEnable()
        {
            Editing = true;
            NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
            if (menu != null) menu.CloseAllMenus();
            if (!_cursorSaved)
            {
                _cursorSaved = true;
                _savedLock = Cursor.lockState;
                _savedVisible = Cursor.visible;
            }
            ModKit.Notify("HUD Editor", NonsenseMenuBehaviour.IsVrActive()
                ? "Point at a HUD: trigger moves it, stick resizes, B resets. Turn HUD Editor off in the menu when done."
                : "Drag HUDs to move them, scroll to resize, right-click to reset. Esc when done.");
        }

        public override void OnDisable()
        {
            Editing = false;
            _drag = null;
            _hover = null;
            HudLayoutStore.Save();
            foreach (KeyValuePair<HudHandle, RectTransform> kv in _frames)
                if (kv.Value != null) Object.Destroy(kv.Value.gameObject);
            _frames.Clear();
            if (_bannerRoot != null) { Object.Destroy(_bannerRoot); _bannerRoot = null; }
            if (_laser != null) { Object.Destroy(_laser.gameObject); _laser = null; }
            if (_cursorSaved)
            {
                _cursorSaved = false;
                Cursor.lockState = _savedLock;
                Cursor.visible = _savedVisible;
            }
        }

        public override void LateUpdate()
        {
            bool vr = NonsenseMenuBehaviour.IsVrActive();
            NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
            bool menuOpen = menu != null && menu.AnyMenuOpen;

            if (vr) VrFrame(menuOpen);
            else PcFrame(menuOpen);

            DrawFrames();
            Banner(!vr);
        }

        // -----------------------------------------------------------------
        // PC: the mouse
        // -----------------------------------------------------------------
        private void PcFrame(bool menuOpen)
        {
            if (_laser != null) _laser.enabled = false;
            Keyboard kb = ModKit.Keys;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && !menuOpen)
            {
                ModRegistry.SetEffect(this, false);
                return;
            }
            Mouse mouse = Mouse.current;
            if (mouse == null || menuOpen || !Application.isFocused) { EndDrag(); _hover = null; return; }
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;

            Vector2 mp = mouse.position.ReadValue();
            if (_drag == null) _hover = Pick(mp, out _);

            if (mouse.leftButton.wasPressedThisFrame && _hover != null)
            {
                Rect box;
                Pick(mp, out box);
                StartDrag(_hover, mp, box, mp.x > box.xMax - CornerPx && mp.y < box.yMin + CornerPx);
                Camera cam = CameraFor(_drag);
                Vector2 hit;
                if (!_drag.Screen && cam != null && PlaneHit(_drag, cam.ScreenPointToRay(mp), out hit)) _grabOffset = _startSpot - hit;
            }

            if (_drag != null)
            {
                if (!mouse.leftButton.isPressed) { EndDrag(); return; }
                if (_resize)
                {
                    float d = (mp.x - _startMouse.x) - (mp.y - _startMouse.y);
                    SetScale(_drag, _startScale * Mathf.Max(0.1f, 1f + d / Mathf.Max(60f, _startWidth)));
                }
                else if (_drag.Screen)
                {
                    Vector2 delta = mp - _startMouse;
                    SetSpot(_drag, _startSpot + new Vector2(delta.x / Mathf.Max(1, Screen.width), delta.y / Mathf.Max(1, Screen.height)));
                }
                else
                {
                    Camera cam = CameraFor(_drag);
                    Vector2 hit;
                    if (cam != null && PlaneHit(_drag, cam.ScreenPointToRay(mp), out hit)) SetSpot(_drag, hit + _grabOffset);
                }
                return;
            }

            if (_hover != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) SetScale(_hover, _hover.ScaleNow() * (scroll > 0f ? 1.08f : 1f / 1.08f));
                if (mouse.rightButton.wasPressedThisFrame) ResetOne(_hover);
            }
        }

        private void StartDrag(HudHandle h, Vector2 mouse, Rect box, bool corner)
        {
            _drag = h;
            _resize = corner;
            _startMouse = mouse;
            _startSpot = h.SpotNow();
            _startScale = h.ScaleNow();
            _startWidth = box.width;
            _grabOffset = Vector2.zero;
        }

        private void EndDrag()
        {
            if (_drag == null) return;
            _drag = null;
            HudLayoutStore.Save();
        }

        /// <summary>The smallest HUD box under a screen point.</summary>
        private HudHandle Pick(Vector2 p, out Rect box)
        {
            HudHandle best = null;
            box = default(Rect);
            float bestArea = float.MaxValue;
            for (int i = 0; i < HudHandle.All.Count; i++)
            {
                HudHandle h = HudHandle.All[i];
                if (!Usable(h)) continue;
                Rect r;
                if (!ScreenBox(h, out r) || !r.Contains(p)) continue;
                float area = r.width * r.height;
                if (area < bestArea) { bestArea = area; best = h; box = r; }
            }
            return best;
        }

        private bool ScreenBox(HudHandle h, out Rect r)
        {
            r = default(Rect);
            if (!h.ScreenCorners(CameraFor(h), _world, _screen)) return false;
            Vector2 min = _screen[0], max = _screen[0];
            for (int i = 1; i < 4; i++) { min = Vector2.Min(min, _screen[i]); max = Vector2.Max(max, _screen[i]); }
            r = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return r.width > 2f && r.height > 2f;
        }

        // -----------------------------------------------------------------
        // VR: point with the right hand
        // -----------------------------------------------------------------
        private void VrFrame(bool menuOpen)
        {
            GorillaTagger tagger = GorillaTagger.Instance;
            ControllerInputPoller poller = ControllerInputPoller.instance;
            Transform hand = tagger != null ? tagger.rightHandTransform : null;
            if (hand == null || poller == null || menuOpen)
            {
                EndDrag();
                _hover = null;
                if (_laser != null) _laser.enabled = false;
                return;
            }

            Ray ray = new Ray(hand.position, hand.forward);
            bool trigger = poller.rightControllerIndexFloat > 0.5f;
            float hitDist = 2f;

            if (_drag == null)
            {
                _hover = null;
                float best = float.MaxValue;
                for (int i = 0; i < HudHandle.All.Count; i++)
                {
                    HudHandle h = HudHandle.All[i];
                    if (!Usable(h) || h.Screen) continue;
                    Vector3 world;
                    if (!RayOnHud(h, ray, out world)) continue;
                    float d = Vector3.Distance(ray.origin, world);
                    if (d < best) { best = d; _hover = h; }
                }
                if (_hover != null) hitDist = best;
                if (trigger && _hover != null)
                {
                    _drag = _hover;
                    _resize = false;
                    _startSpot = _drag.SpotNow();
                    _startScale = _drag.ScaleNow();
                    Vector2 hit;
                    _grabOffset = PlaneHit(_drag, ray, out hit) ? _startSpot - hit : Vector2.zero;
                }
            }
            else
            {
                if (!trigger) { EndDrag(); }
                else
                {
                    Vector2 hit;
                    if (PlaneHit(_drag, ray, out hit)) SetSpot(_drag, hit + _grabOffset);
                    Vector3 w;
                    if (RayOnHud(_drag, ray, out w)) hitDist = Vector3.Distance(ray.origin, w);
                }
            }

            HudHandle target = _drag ?? _hover;
            if (target != null)
            {
                float y = poller.rightControllerPrimary2DAxis.y;
                if (Mathf.Abs(y) > 0.25f) SetScale(target, target.ScaleNow() * (1f + y * 0.9f * Time.unscaledDeltaTime));
                bool b = poller.rightControllerSecondaryButton;
                if (b && !_resetHeld) ResetOne(target);
                _resetHeld = b;
            }
            else _resetHeld = poller.rightControllerSecondaryButton;

            Laser(ray, hitDist, target != null);
        }

        private void Laser(Ray ray, float length, bool onHud)
        {
            if (_laser == null)
            {
                var go = new GameObject("NonsenseHudEditorLaser");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _laser = go.AddComponent<LineRenderer>();
                _laser.positionCount = 2;
                _laser.useWorldSpace = true;
                _laser.material = ModKit.UnlitMaterial(Color.white);
                _laser.numCapVertices = 4;
            }
            float scale = MenuAnchor.PlayerScale;
            _laser.enabled = true;
            _laser.startWidth = 0.004f * scale;
            _laser.endWidth = 0.002f * scale;
            Color c = onHud ? FrameHot : new Color(1f, 1f, 1f, 0.5f);
            _laser.startColor = c;
            _laser.endColor = new Color(c.r, c.g, c.b, 0.2f);
            _laser.SetPosition(0, ray.origin);
            _laser.SetPosition(1, ray.origin + ray.direction * Mathf.Min(length, 3f * scale));
        }

        private static bool RayOnHud(HudHandle h, Ray ray, out Vector3 world)
        {
            world = Vector3.zero;
            RectTransform rect = h.Rect;
            if (rect == null) return false;
            var plane = new Plane(rect.forward, rect.position);
            float t;
            if (!plane.Raycast(ray, out t) || t <= 0f) return false;
            world = ray.GetPoint(t);
            Vector3 local = rect.InverseTransformPoint(world);
            return rect.rect.Contains(new Vector2(local.x, local.y));
        }

        // -----------------------------------------------------------------
        // Shared
        // -----------------------------------------------------------------
        private static bool Usable(HudHandle h)
        {
            return h != null && h.Rect != null && h.isActiveAndEnabled && !string.IsNullOrEmpty(h.Id);
        }

        private static Camera CameraFor(HudHandle h)
        {
            if (h == null || h.Screen) return null;
            Camera cam = h.GetComponentInParent<Camera>();
            if (cam == null || !cam.isActiveAndEnabled) cam = NonsenseMenuBehaviour.ResolveViewCamera();
            return cam;
        }

        /// <summary>Where a ray crosses the HUD's own depth, in its parent's space (x, y).</summary>
        private static bool PlaneHit(HudHandle h, Ray ray, out Vector2 hit)
        {
            hit = Vector2.zero;
            Transform parent = h.Rect != null ? h.Rect.parent : null;
            float z = h.NaturalPosition.z;
            Vector3 o = parent != null ? parent.InverseTransformPoint(ray.origin) : ray.origin;
            Vector3 d = parent != null ? parent.InverseTransformVector(ray.direction) : ray.direction;
            if (Mathf.Abs(d.z) < 1e-6f) return false;
            float t = (z - o.z) / d.z;
            if (t <= 0f) return false;
            Vector3 p = o + d * t;
            hit = new Vector2(p.x, p.y);
            return true;
        }

        private static void SetSpot(HudHandle h, Vector2 spot)
        {
            HudLayoutStore.Spot s;
            if (!HudLayoutStore.TryGet(h.Id, out s)) s.Scale = 1f;
            if (h.Screen) spot = new Vector2(Mathf.Clamp01(spot.x), Mathf.Clamp01(spot.y));
            s.Moved = true;
            s.X = spot.x;
            s.Y = spot.y;
            HudLayoutStore.Set(h.Id, s);
            h.Apply();
        }

        private static void SetScale(HudHandle h, float scale)
        {
            HudLayoutStore.Spot s;
            if (!HudLayoutStore.TryGet(h.Id, out s))
            {
                s.Moved = false;
                Vector2 now = h.SpotNow();
                s.X = now.x;
                s.Y = now.y;
            }
            s.Scale = Mathf.Clamp(scale, 0.3f, 3f);
            HudLayoutStore.Set(h.Id, s);
            h.Apply();
        }

        private static void ResetOne(HudHandle h)
        {
            HudLayoutStore.Reset(h.Id);
            HudLayoutStore.Save();
            ModKit.Notify("HUD Editor", h.Title + " is back in its default spot.");
        }

        /// <summary>An outline and name on every HUD that can be moved.</summary>
        private void DrawFrames()
        {
            _gone.Clear();
            foreach (KeyValuePair<HudHandle, RectTransform> kv in _frames)
                if (!Usable(kv.Key) || kv.Value == null) _gone.Add(kv.Key);
            for (int i = 0; i < _gone.Count; i++)
            {
                RectTransform f;
                if (_frames.TryGetValue(_gone[i], out f) && f != null) Object.Destroy(f.gameObject);
                _frames.Remove(_gone[i]);
            }

            for (int i = 0; i < HudHandle.All.Count; i++)
            {
                HudHandle h = HudHandle.All[i];
                if (!Usable(h)) continue;
                RectTransform frame;
                if (!_frames.TryGetValue(h, out frame) || frame == null)
                {
                    frame = BuildFrame(h);
                    _frames[h] = frame;
                }
                if (frame.GetSiblingIndex() != frame.parent.childCount - 1) frame.SetAsLastSibling();
                bool hot = h == _hover || h == _drag;
                Image edge = frame.GetComponent<Image>();
                if (edge != null) edge.color = hot ? FrameHot : FrameIdle;
                TextMeshProUGUI label = frame.GetComponentInChildren<TextMeshProUGUI>();
                if (label != null)
                {
                    float s = h.ScaleNow();
                    string text = Mathf.Abs(s - 1f) > 0.01f ? h.Title + "  " + Mathf.RoundToInt(s * 100f) + "%" : h.Title;
                    if (label.text != text) label.text = text;
                    label.color = hot ? FrameHot : Color.white;
                }
            }
        }

        private static RectTransform BuildFrame(HudHandle h)
        {
            RectTransform frame = NonsenseUI.Rect("HudEditFrame", h.Rect);
            NonsenseUI.Stretch(frame, -4f, -4f, -4f, -4f);
            frame.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Image edge = NonsenseUI.Outline(frame, FrameIdle, 8, 3);
            edge.raycastTarget = false;

            // Bottom-right resize grip.
            RectTransform grip = NonsenseUI.Rect("Grip", frame);
            grip.anchorMin = grip.anchorMax = grip.pivot = new Vector2(1f, 0f);
            grip.sizeDelta = new Vector2(14f, 14f);
            grip.anchoredPosition = Vector2.zero;
            NonsenseUI.Panel(grip, new Color(1f, 1f, 1f, 0.8f), 3).raycastTarget = false;

            RectTransform labelRect = NonsenseUI.Rect("Name", frame);
            labelRect.anchorMin = new Vector2(0f, 1f);
            labelRect.anchorMax = new Vector2(1f, 1f);
            labelRect.pivot = new Vector2(0f, 0f);
            labelRect.sizeDelta = new Vector2(0f, 26f);
            labelRect.anchoredPosition = new Vector2(2f, 2f);
            TextMeshProUGUI label = NonsenseUI.Text(labelRect, h.Title, 20f, Color.white, TextAlignmentOptions.BottomLeft, true);
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            return frame;
        }

        /// <summary>PC: a hint along the top of the screen.</summary>
        private void Banner(bool show)
        {
            if (!show)
            {
                if (_bannerRoot != null && _bannerRoot.activeSelf) _bannerRoot.SetActive(false);
                return;
            }
            if (_bannerRoot == null)
            {
                _bannerRoot = new GameObject("NonsenseHudEditorBanner", typeof(RectTransform), typeof(Canvas));
                if (Plugin.Root != null) _bannerRoot.transform.SetParent(Plugin.Root.transform, false);
                Canvas canvas = _bannerRoot.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 31000;
                var scaler = _bannerRoot.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 1f;
                RectTransform bar = NonsenseUI.Rect("Bar", _bannerRoot.transform);
                bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0.5f, 1f);
                bar.sizeDelta = new Vector2(980f, 46f);
                bar.anchoredPosition = new Vector2(0f, -18f);
                NonsenseUI.Panel(bar, new Color(0.05f, 0.06f, 0.08f, 0.88f), 23).raycastTarget = false;
                RectTransform textRect = NonsenseUI.Rect("Text", bar);
                NonsenseUI.Stretch(textRect, 18f, 18f, 0f, 0f);
                TextMeshProUGUI t = NonsenseUI.Text(textRect,
                    "<b>HUD Editor</b>   drag to move  ·  scroll or drag the corner to resize  ·  right-click resets  ·  <b>Esc</b> done",
                    20f, Color.white, TextAlignmentOptions.Center, false);
                t.raycastTarget = false;
                t.richText = true;
            }
            if (!_bannerRoot.activeSelf) _bannerRoot.SetActive(true);
        }
    }
}
