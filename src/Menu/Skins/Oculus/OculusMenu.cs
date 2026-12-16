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
    /// Oculus UI (Menu style 5): a real world-space canvas made to look like the
    /// 2019 Quest universal menu — a dark rounded window with clean text, and a
    /// floating dock of round icons along the bottom with a clock. Point with the
    /// hand laser and pull the trigger; grip to move it.
    ///
    /// Built on CascadeUI (rounded panels, TextMeshPro, sprite circles), not the
    /// pixel Wave canvas, so it can actually match the system UI. The content is
    /// the same mod pages as every other menu style.
    /// </summary>
    internal sealed class OculusMenu : MonoBehaviour
    {
        // Design size of the canvas, in UI units.
        private const float W = 1200f;
        private const float H = 860f;

        // Window (content) + dock geometry, in top-left canvas coords.
        private const float WinX = 70f, WinY = 24f, WinW = 1060f, WinH = 600f;
        private const float DockH = 104f, DockGap = 18f;

        private static readonly Color Bg = new Color(0.09f, 0.11f, 0.15f, 1f);
        private static readonly Color DockBg = new Color(0.05f, 0.06f, 0.09f, 0.99f);
        private static readonly Color Edge = new Color(1f, 1f, 1f, 0.12f);
        private static readonly Color Accent = new Color(0.13f, 0.48f, 0.96f, 1f);
        private static readonly Color AccentSoft = new Color(0.13f, 0.48f, 0.96f, 0.28f);
        private static readonly Color TextCol = new Color(0.95f, 0.96f, 0.98f, 1f);
        private static readonly Color DimCol = new Color(0.62f, 0.66f, 0.72f, 1f);
        private static readonly Color RowCol = new Color(1f, 1f, 1f, 0.05f);
        private static readonly Color RowHover = new Color(1f, 1f, 1f, 0.12f);
        private static readonly Color OffCol = new Color(0.40f, 0.43f, 0.49f, 1f);
        private static readonly Color Danger = new Color(0.93f, 0.33f, 0.33f, 1f);

        // ---- content model (shared with the other skins) --------------------
        private sealed class Entry
        {
            public string Label;
            public string Tag;
            public int TagKind;  // 0 none, 1 on, 2 off, 3 info/value
            public Action Click;
            public Action Dec;
            public Action Inc;
            public bool Header;
        }

        private sealed class Hit
        {
            public float X, Y, Bw, Bh;   // top-left canvas coords
            public Action Click;
            public Image Highlight;      // tinted on hover (optional)
            public Color Base, Over;
        }

        private static readonly string[] TabNames = BuildTabNames();
        private static int RoomTab { get { return IndexOf("Room"); } }
        private static int SettingsTab { get { return IndexOf("Settings"); } }
        private static int EnabledTab { get { return IndexOf("Enabled"); } }
        private static int SearchTab { get { return TabNames.Length - 2; } }
        private static int ProfileTab { get { return TabNames.Length - 1; } }

        private static string[] BuildTabNames()
        {
            string[] names = SimpleTabs.TabNames();
            var all = new string[names.Length + 2];
            for (int i = 0; i < names.Length; i++) all[i] = names[i];
            all[names.Length] = "Search";
            all[names.Length + 1] = "Profile";
            return all;
        }

        private static int IndexOf(string name)
        {
            for (int i = 0; i < SimpleTabs.Tabs.Length; i++)
                if (string.Equals(SimpleTabs.Tabs[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        private CascadeMenuBehaviour _menu;
        private MenuConfig _config;
        private bool _open;

        // canvas
        private Canvas _canvas;
        private CanvasScaler _scaler;
        private RectTransform _canvasRect;
        private RectTransform _panel;    // design-size root (pivot centre)
        private RectTransform _window;   // content panel
        private RectTransform _dock;     // bottom dock
        private RectTransform _rowsRoot; // rebuilt content rows live here
        private TextMeshProUGUI _clock;
        private RawImage _rigImage;
        private RectTransform _rigRect;
        private bool _built;

        // navigation
        private int _tab;
        private int _sub;
        private int _page;
        private bool _muteAll;
        private string _query = string.Empty;
        private Func<Texture> _image;
        private Action<float> _imageDrag;

        // content build
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Hit> _dockHits = new List<Hit>();
        private readonly List<Hit> _rowHits = new List<Hit>();
        private readonly List<Image> _dockIcons = new List<Image>();
        private List<CascadePage> _pages;
        private float _pagesAt = -100f;
        private readonly List<PageLine> _lines = new List<PageLine>();
        private string _linesKey;
        private string _searchKey;
        private string _signature = string.Empty;
        private bool _dirty = true;
        private float _nextCheck;
        private Hit _hover;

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
                _panel.gameObject.SetActive(true);
                ApplyMode(!CascadeMenuBehaviour.IsVrActive());
                if (!_screen) Place();
            }
            else
            {
                if (_panel != null) _panel.gameObject.SetActive(false);
                HideLaser();
                _grabbing = false;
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
            if (!_open) return;
            if (_config == null || _config.MenuStyle.Value != 5) { SetOpen(false); return; }
            try
            {
                if (_menu != null) _menu.HidePointer();
                bool screen = !CascadeMenuBehaviour.IsVrActive();
                if (screen != _screen) ApplyMode(screen);

                if (screen) ScreenInput();
                else VrInput_();

                if (_tab == SearchTab)
                {
                    if (MenuSearch.ReadKeyboard(ref _query)) { _page = 0; _dirty = true; }
                }
                else MenuSearch.Discard();

                if (_clock != null) _clock.text = DateTime.Now.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
                Refresh();
                UpdateRig();
            }
            catch (Exception e) { Plugin.Log?.LogError("Oculus menu: " + e); }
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
                if (_scaler != null) { _scaler.enabled = true; _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; _scaler.scaleFactor = Mathf.Clamp(Screen.height / H * 0.9f, 0.5f, 2f); }
                _panel.anchorMin = _panel.anchorMax = _panel.pivot = new Vector2(0.5f, 0.5f);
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
                _panel.anchorMin = _panel.anchorMax = _panel.pivot = new Vector2(0.5f, 0.5f);
                _panel.anchoredPosition = Vector2.zero;
                Resize();
                RestoreCursor();
                Place();
            }
        }

        private void Resize()
        {
            if (_config == null || _canvasRect == null) return;
            float meters = Mathf.Clamp(_config.OculusSize.Value, 0.4f, 1.8f) * PlayerScale;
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
            if (_grabbing) return;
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
        // Pointer
        // -----------------------------------------------------------------
        private void VrInput_()
        {
            Follow();
            if (GorillaTagger.Instance == null) return;
            bool left = _config.OculusPointer.Value == 0;
            Transform hand = left ? GorillaTagger.Instance.leftHandTransform : GorillaTagger.Instance.rightHandTransform;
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

            Vector2 stick = left ? VrInput.LeftStick() : VrInput.RightStick();
            if (Mathf.Abs(stick.x) > 0.7f && Time.unscaledTime > _stickLatch) { _stickLatch = Time.unscaledTime + 0.3f; _page += stick.x > 0f ? 1 : -1; _dirty = true; }

            Vector3 hitWorld; Vector2 local;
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
                    _grabbing = true; _grabHand = grab;
                    _grabPosition = grab.InverseTransformPoint(_canvasRect.position);
                    _grabRotation = Quaternion.Inverse(grab.rotation) * _canvasRect.rotation;
                    Buzz(grab == GorillaTagger.Instance.leftHandTransform, 0.25f);
                }
            }
            else
            {
                bool still = _grabHand == hand ? grip : otherGrip;
                if (!still || _grabHand == null) { _grabbing = false; StorePose(); }
                else
                {
                    _canvasRect.SetPositionAndRotation(_grabHand.TransformPoint(_grabPosition), _grabHand.rotation * _grabRotation);
                    onPanel = RayToPanel(_origin, _direction, out hitWorld, out local);
                }
            }

            bool pressed = click && !_down;
            _down = click;
            if (PointerFrame(onPanel && !_grabbing, local, pressed)) Buzz(left, 0.3f);
            if (!_open) { HideLaser(); return; }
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

        /// <summary>Panel-local (centre origin) point from the laser ray.</summary>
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

        /// <summary>Hover + click. Returns true when something was clicked.</summary>
        private bool PointerFrame(bool inside, Vector2 local, bool pressed)
        {
            // Convert centre-origin local to top-left canvas coords.
            float tx = local.x + W * 0.5f;
            float ty = H * 0.5f - local.y;
            Hit found = null;
            if (inside)
            {
                found = Find(_rowHits, tx, ty) ?? Find(_dockHits, tx, ty);
            }
            if (!ReferenceEquals(found, _hover))
            {
                if (_hover != null && _hover.Highlight != null) _hover.Highlight.color = _hover.Base;
                _hover = found;
                if (_hover != null && _hover.Highlight != null) _hover.Highlight.color = _hover.Over;
            }
            if (pressed && found != null && found.Click != null)
            {
                MenuEvents.RaiseClicked();
                try { found.Click(); } catch (Exception e) { Plugin.Log?.LogWarning("Oculus click: " + e.Message); }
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

        private bool NearPanel(Transform hand)
        {
            Vector3 local = _panel.InverseTransformPoint(hand.position);
            float depth = Mathf.Abs(local.z * _panel.lossyScale.z);
            return Mathf.Abs(local.x) < W * 0.6f && Mathf.Abs(local.y) < H * 0.6f && depth < 0.2f * PlayerScale;
        }

        private static void Buzz(bool left, float strength)
        {
            if (GorillaTagger.Instance != null) GorillaTagger.Instance.StartVibration(left, strength, 0.03f);
        }

        private void DrawLaser(Vector3 from, Vector3 to, bool hit, bool pressed)
        {
            if (_laser == null)
            {
                Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                var go = new GameObject("CascadeOculusLaser");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _laser = go.AddComponent<LineRenderer>();
                _laser.positionCount = 2; _laser.useWorldSpace = true; _laser.numCapVertices = 4;
                _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _laser.receiveShadows = false;
                _laser.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                var dgo = new GameObject("CascadeOculusDot");
                if (Plugin.Root != null) dgo.transform.SetParent(Plugin.Root.transform, false);
                _dot = dgo.AddComponent<LineRenderer>();
                _dot.positionCount = 2; _dot.useWorldSpace = true; _dot.numCapVertices = 8;
                _dot.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _dot.receiveShadows = false;
                _dot.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            Color near = pressed && hit ? Color.white : new Color(1f, 1f, 1f, hit ? 0.85f : 0.3f);
            Color far = hit ? new Color(Accent.r, Accent.g, Accent.b, 0.9f) : new Color(1f, 1f, 1f, 0f);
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
                Color dc = pressed ? Color.white : Accent; dc.a = 1f;
                _dot.startColor = _dot.endColor = dc;
            }
        }

        // -----------------------------------------------------------------
        // Content data (same pages as the other styles)
        // -----------------------------------------------------------------
        private List<CascadePage> Pages()
        {
            float every = _tab == RoomTab || _tab == EnabledTab ? 3f : 30f;
            if (_pages == null || Time.unscaledTime - _pagesAt > every)
            {
                try
                {
                    _pages = _menu.BuildPagesForImGui();
                    if (!_config.SimpleTabs.Value) SimpleTabs.Apply(_pages);
                }
                catch (Exception e) { Plugin.Log?.LogWarning("Oculus pages: " + e.Message); }
                _pagesAt = Time.unscaledTime;
                _linesKey = null;
            }
            return _pages;
        }

        private CascadePage CurrentPage() { return PageLines.TabPage(Pages(), _tab); }

        private List<string> SubTabs()
        {
            if (_tab == SearchTab || _tab == ProfileTab) return new List<string>();
            List<string> groups = PageLines.Groups(CurrentPage());
            if (_tab == SettingsTab) groups.Insert(0, "Oculus");
            return groups;
        }

        private void BuildEntries(List<string> subTabs)
        {
            _entries.Clear();
            _image = null; _imageDrag = null;
            if (_tab == ProfileTab) { BuildProfile(); return; }
            if (_tab == SearchTab) { BuildSearch(); return; }
            string group = subTabs.Count > 0 ? subTabs[Mathf.Clamp(_sub, 0, subTabs.Count - 1)] : null;
            if (_tab == SettingsTab && group == "Oculus") { BuildSettings(); return; }
            if (_tab == RoomTab) BuildRoom();

            CascadePage page = CurrentPage();
            if (page == null) { _entries.Add(new Entry { Label = "Open in macOS menu", Click = () => _menu.SetMenuStyle(0) }); return; }
            string key = _tab + "|" + (group ?? "*") + "|" + page.GetHashCode();
            if (key != _linesKey) { _linesKey = key; _lines.Clear(); PageLines.Build(page, group, _lines); }
            foreach (PageLine line in _lines)
            {
                if (line.Kind == LineKind.Image) { if (_image == null) { _image = line.Image; _imageDrag = line.Drag; } continue; }
                _entries.Add(ToEntry(line));
            }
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
                    e.Tag = line.ValueText; e.TagKind = 3; break;
                default:
                    e.Tag = line.ValueText; e.TagKind = 3; break;
            }
            return e;
        }

        private void BuildRoom()
        {
            NetworkSystem net = NetworkSystem.Instance;
            bool inRoom = net != null && net.InRoom;
            _entries.Add(new Entry { Label = "Room", Tag = inRoom ? FunActions.RoomName() : "Not in a room", TagKind = 3 });
            if (!inRoom) return;
            _entries.Add(new Entry { Label = "Disconnect", Click = () => net.ReturnToSinglePlayer() });
            _entries.Add(new Entry { Label = "Mute everyone", Tag = _muteAll ? "ON" : "OFF", TagKind = _muteAll ? 1 : 2, Click = () => { _muteAll = !_muteAll; FunActions.MuteAll(_muteAll); } });
        }

        private void BuildSettings()
        {
            _entries.Add(new Entry { Label = "Switch to macOS window", Click = () => _menu.SetMenuStyle(0) });
            _entries.Add(new Entry { Label = "Switch to Wave", Click = () => _menu.SetMenuStyle(3) });
            _entries.Add(new Entry { Label = "Switch to Dear ImGui", Click = () => _menu.SetMenuStyle(2) });
            _entries.Add(new Entry
            {
                Label = "Pointer hand", Tag = _config.OculusPointer.Value == 0 ? "LEFT" : "RIGHT", TagKind = 3,
                Click = () => { _config.OculusPointer.Value = _config.OculusPointer.Value == 0 ? 1 : 0; _hasSmooth = false; }
            });
            _entries.Add(new Entry
            {
                Label = "Size", Tag = _config.OculusSize.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "m", TagKind = 3,
                Dec = () => _config.OculusSize.Value = Mathf.Max(0.4f, _config.OculusSize.Value - 0.1f),
                Inc = () => _config.OculusSize.Value = Mathf.Min(1.8f, _config.OculusSize.Value + 0.1f)
            });
            _entries.Add(new Entry { Label = "Recenter", Click = Place });
            _entries.Add(new Entry { Label = "Save settings", Click = () => _menu.SaveAllSettings() });
            _entries.Add(new Entry { Label = "Turn all mods off", Click = ModRegistry.DisableAll });
        }

        private void BuildSearch()
        {
            string q = _query.Trim();
            _entries.Add(new Entry { Label = q.Length == 0 ? "Type on your keyboard to search" : "Search: " + q, TagKind = 3 });
            if (q.Length == 0) return;
            string key = "s|" + q + "|" + _pagesAt;
            if (key != _searchKey) { _searchKey = key; _lines.Clear(); MenuSearch.Find(Pages(), q, _lines); _searchKey = "s|" + q + "|" + _pagesAt; }
            foreach (PageLine line in _lines) _entries.Add(ToEntry(line));
            if (_entries.Count <= 1) _entries.Add(new Entry { Label = "No matches" });
        }

        // ---- profile ----
        private int _colorPreset;
        private static readonly string[] ColorNames = { "RED", "ORANGE", "YELLOW", "GREEN", "CYAN", "BLUE", "PURPLE", "PINK", "WHITE", "BLACK" };
        private static readonly Color[] ColorValues =
        {
            new Color(0.90f, 0.15f, 0.15f), new Color(1f, 0.55f, 0.10f), new Color(1f, 0.85f, 0.15f),
            new Color(0.25f, 0.80f, 0.30f), new Color(0.20f, 0.85f, 0.95f), new Color(0.15f, 0.45f, 0.95f),
            new Color(0.60f, 0.30f, 0.95f), new Color(1f, 0.45f, 0.75f), Color.white, new Color(0.05f, 0.05f, 0.05f)
        };

        private void BuildProfile()
        {
            EspPreview.Target = 0;
            _image = () => EspPreview.Texture;
            _imageDrag = EspPreview.DragTurn;

            string name = Photon.Pun.PhotonNetwork.LocalPlayer != null && !string.IsNullOrEmpty(Photon.Pun.PhotonNetwork.LocalPlayer.NickName)
                ? Photon.Pun.PhotonNetwork.LocalPlayer.NickName
                : (VRRig.LocalRig != null && !string.IsNullOrEmpty(VRRig.LocalRig.playerNameVisible) ? VRRig.LocalRig.playerNameVisible : "You");
            _entries.Add(new Entry { Label = "Name", Tag = name, TagKind = 3 });

            Color c = VRRig.LocalRig != null ? VRRig.LocalRig.playerColor : Color.gray;
            _entries.Add(new Entry { Header = true, Label = "Color" });
            _entries.Add(new Entry { Label = "Preset", Tag = ColorNames[Mathf.Clamp(_colorPreset, 0, ColorNames.Length - 1)], TagKind = 3, Dec = () => CyclePreset(-1), Inc = () => CyclePreset(1), Click = () => CyclePreset(1) });
            _entries.Add(ColorChannel("Red", 0, c));
            _entries.Add(ColorChannel("Green", 1, c));
            _entries.Add(ColorChannel("Blue", 2, c));

            _entries.Add(new Entry { Header = true, Label = "Session" });
            DateTime now = DateTime.Now;
            _entries.Add(new Entry { Label = "Time", Tag = now.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture), TagKind = 3 });
            _entries.Add(new Entry { Label = "Date", Tag = now.ToString("ddd MMM d", System.Globalization.CultureInfo.InvariantCulture), TagKind = 3 });
            NetworkSystem net = NetworkSystem.Instance;
            bool inRoom = net != null && net.InRoom;
            _entries.Add(new Entry { Label = "Room", Tag = inRoom ? FunActions.RoomName() : "Not in a room", TagKind = 3 });
            int players = net != null ? net.RoomPlayerCount : 1;
            int max = Photon.Pun.PhotonNetwork.CurrentRoom != null ? Photon.Pun.PhotonNetwork.CurrentRoom.MaxPlayers : 0;
            _entries.Add(new Entry { Label = "Players", Tag = inRoom ? (max > 0 ? players + "/" + max : players.ToString()) : "-", TagKind = 3 });
            _entries.Add(new Entry { Label = "FPS", Tag = Mathf.RoundToInt(1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime)).ToString(), TagKind = 3 });
        }

        private Entry ColorChannel(string label, int ch, Color c)
        {
            int pct = Mathf.RoundToInt((ch == 0 ? c.r : ch == 1 ? c.g : c.b) * 100f);
            return new Entry { Label = label, Tag = pct + "%", TagKind = 3, Dec = () => NudgeColor(ch, -0.05f), Inc = () => NudgeColor(ch, 0.05f), Click = () => NudgeColor(ch, 0.05f) };
        }

        private void NudgeColor(int ch, float d)
        {
            Color c = VRRig.LocalRig != null ? VRRig.LocalRig.playerColor : Color.gray;
            float r = c.r, g = c.g, b = c.b;
            if (ch == 0) r = Mathf.Clamp01(r + d); else if (ch == 1) g = Mathf.Clamp01(g + d); else b = Mathf.Clamp01(b + d);
            ApplyColor(r, g, b);
        }

        private void CyclePreset(int dir)
        {
            _colorPreset = ((_colorPreset + dir) % ColorValues.Length + ColorValues.Length) % ColorValues.Length;
            Color c = ColorValues[_colorPreset];
            ApplyColor(c.r, c.g, c.b);
        }

        private static void ApplyColor(float r, float g, float b)
        {
            try { if (GorillaNetworking.GorillaComputer.instance != null) GorillaNetworking.GorillaComputer.instance.UpdateColor(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b)); }
            catch (Exception e) { Plugin.Log?.LogWarning("Oculus colour: " + e.Message); }
        }

        // -----------------------------------------------------------------
        // View: build the window content on change, dock once
        // -----------------------------------------------------------------
        private void Refresh()
        {
            if (!_dirty && Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.25f;

            List<string> subTabs = SubTabs();
            if (_sub >= subTabs.Count) _sub = 0;
            BuildEntries(subTabs);

            var sb = new StringBuilder(256);
            sb.Append(_tab).Append('|').Append(_sub).Append('|').Append(_page).Append('|').Append(_query)
              .Append('|').Append(NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom)
              .Append('|').Append(DateTime.Now.Minute);
            for (int i = 0; i < _entries.Count; i++) sb.Append('|').Append(_entries[i].Label).Append(_entries[i].Tag);
            string sig = sb.ToString();
            if (!_dirty && sig == _signature) return;
            _signature = sig; _dirty = false;

            BuildContent(subTabs);
            PaintDock();
        }

        private void BuildContent(List<string> subTabs)
        {
            _hover = null;
            _rowHits.Clear();
            for (int i = _rowsRoot.childCount - 1; i >= 0; i--) Destroy(_rowsRoot.GetChild(i).gameObject);

            float pad = 28f;
            float x = pad, y = 70f;                 // header above
            float right = WinW - pad;

            // Header: tab name + where you are.
            string title = _tab >= 0 && _tab < TabNames.Length ? TabNames[_tab] : "Menu";
            CascadeUI.Label(_rowsRoot, "Title", title, 30f, TextCol, pad, 20f, 520f, 44f, TextAlignmentOptions.Left, true);

            // Work-in-progress badge: this skin is still being built to match the
            // real Quest UI, so every tab carries a standing "WIP" notice.
            float wipW = 60f, wipX = WinW - pad - 44f - 12f - wipW;
            RectTransform wip = CascadeUI.TopLeft("Wip", _rowsRoot, wipX, 24f, wipW, 30f);
            CascadeUI.Image(wip, CascadeSprites.Pill(), new Color(0.96f, 0.66f, 0.16f, 0.95f));
            CascadeUI.Label(_rowsRoot, "WipT", "WIP", 14f, new Color(0.08f, 0.06f, 0.02f, 1f), wipX, 24f, wipW, 30f, TextAlignmentOptions.Center, true);

            // Close (round) top-right.
            RectTransform close = CascadeUI.TopLeft("Close", _rowsRoot, WinW - pad - 44f, 18f, 44f, 44f);
            Image closeImg = CascadeUI.Image(close, CascadeSprites.Circle(), RowCol);
            CascadeUI.Label(_rowsRoot, "CloseX", "X", 20f, DimCol, WinW - pad - 44f, 18f, 44f, 44f, TextAlignmentOptions.Center, true);
            _rowHits.Add(new Hit { X = WinX + WinW - pad - 44f, Y = WinY + 18f, Bw = 44f, Bh = 44f, Click = () => SetOpen(false), Highlight = closeImg, Base = RowCol, Over = new Color(Danger.r, Danger.g, Danger.b, 0.8f) });

            // Sub-tab chips: measure every chip first and scale the whole row so
            // it always fits the window width (no run-off past the right edge).
            if (subTabs.Count > 1)
            {
                int n = subTabs.Count;
                float gapC = 8f;
                float avail = right - pad;
                var labels = new string[n];
                var ws = new float[n];
                float total = gapC * (n - 1);
                for (int i = 0; i < n; i++)
                {
                    labels[i] = PageLines.Clean(subTabs[i]);
                    ws[i] = Mathf.Min(190f, 22f + labels[i].Length * 10.5f);
                    total += ws[i];
                }
                float scale = total > avail ? avail / total : 1f;
                float fs = 15f * Mathf.Clamp(scale, 0.62f, 1f);
                float chipH = 40f;
                float sx = pad;
                for (int i = 0; i < n; i++)
                {
                    float wch = ws[i] * scale;
                    int sub = i;
                    bool sel = i == _sub;
                    RectTransform chip = CascadeUI.TopLeft("Chip" + i, _rowsRoot, sx, y, wch, chipH);
                    Image chImg = CascadeUI.Image(chip, CascadeSprites.Pill(), sel ? Accent : RowCol);
                    CascadeUI.Label(_rowsRoot, "ChipT" + i, labels[i], fs, sel ? Color.white : DimCol, sx, y, wch, chipH, TextAlignmentOptions.Center, sel);
                    _rowHits.Add(new Hit { X = WinX + sx, Y = WinY + y, Bw = wch, Bh = chipH, Click = () => { _sub = sub; _page = 0; }, Highlight = chImg, Base = sel ? Accent : RowCol, Over = sel ? Accent : RowHover });
                    sx += wch + gapC * scale;
                }
                y += 54f;
            }

            // Rows (paged).
            float rowH = 54f, step = 60f;
            float bottom = WinH - 60f;
            int perPage = Mathf.Max(1, (int)((bottom - y) / step));
            int pages = Mathf.Max(1, (_entries.Count + perPage - 1) / perPage);
            _page = ((_page % pages) + pages) % pages;
            int first = _page * perPage;

            // Rig preview (profile) shows on the right; narrow the rows.
            bool rig = _tab == ProfileTab && _image != null;
            float rowsRight = rig ? right - 330f : right;
            ShowRig(rig, y, bottom);

            if (_entries.Count == 0)
                CascadeUI.Label(_rowsRoot, "Empty", "Nothing here", 18f, DimCol, pad, y + 10f, 400f, 40f);

            for (int i = 0; i < perPage && first + i < _entries.Count; i++)
            {
                Entry e = _entries[first + i];
                float ry = y + i * step;
                if (e.Header)
                {
                    CascadeUI.Label(_rowsRoot, "H" + i, e.Label.ToUpperInvariant(), 13f, Accent, pad + 4f, ry + 16f, rowsRight - pad, 24f, TextAlignmentOptions.Left, true);
                    continue;
                }
                RectTransform row = CascadeUI.TopLeft("Row" + i, _rowsRoot, pad - 6f, ry, rowsRight - pad + 12f, rowH);
                Image rowBg = CascadeUI.Image(row, CascadeSprites.Rounded(14), e.Click != null || (e.Dec != null) ? RowCol : new Color(0, 0, 0, 0));
                CascadeUI.Label(_rowsRoot, "L" + i, e.Label, 18f, e.Click != null || e.Dec != null ? TextCol : DimCol, pad + 14f, ry, rowsRight - pad - 180f, rowH, TextAlignmentOptions.Left);

                if (e.Dec != null && e.Inc != null)
                {
                    float bx = rowsRight - 150f;
                    MakeMini("Dec" + i, bx, ry + 9f, "<", e.Dec, WinX, WinY);
                    CascadeUI.Label(_rowsRoot, "V" + i, e.Tag ?? "", 17f, Accent, bx + 40f, ry, 70f, rowH, TextAlignmentOptions.Center, true);
                    MakeMini("Inc" + i, bx + 112f, ry + 9f, ">", e.Inc, WinX, WinY);
                    if (e.Click != null) _rowHits.Add(new Hit { X = WinX + pad - 6f, Y = WinY + ry, Bw = (rowsRight - 160f) - (pad - 6f), Bh = rowH, Click = e.Click, Highlight = rowBg, Base = RowCol, Over = RowHover });
                }
                else if (e.TagKind == 1 || e.TagKind == 2)
                {
                    bool on = e.TagKind == 1;
                    float pw = 78f, ph = 36f, pxp = rowsRight - pw, pyp = ry + (rowH - ph) / 2f;
                    RectTransform pill = CascadeUI.TopLeft("P" + i, _rowsRoot, pxp, pyp, pw, ph);
                    CascadeUI.Image(pill, CascadeSprites.Pill(), on ? Accent : OffCol);
                    CascadeUI.Label(_rowsRoot, "PT" + i, on ? "ON" : "OFF", 14f, Color.white, pxp, pyp, pw, ph, TextAlignmentOptions.Center, true);
                    if (e.Click != null) _rowHits.Add(new Hit { X = WinX + pad - 6f, Y = WinY + ry, Bw = rowsRight - pad + 12f, Bh = rowH, Click = e.Click, Highlight = rowBg, Base = RowCol, Over = RowHover });
                }
                else
                {
                    if (!string.IsNullOrEmpty(e.Tag))
                        CascadeUI.Label(_rowsRoot, "T" + i, e.Tag, 17f, e.Click != null ? Accent : DimCol, rowsRight - 360f, ry, 360f, rowH, TextAlignmentOptions.Right);
                    if (e.Click != null) _rowHits.Add(new Hit { X = WinX + pad - 6f, Y = WinY + ry, Bw = rowsRight - pad + 12f, Bh = rowH, Click = e.Click, Highlight = rowBg, Base = RowCol, Over = RowHover });
                }
            }

            // Page controls.
            if (pages > 1)
            {
                CascadeUI.Label(_rowsRoot, "Pg", (_page + 1) + " / " + pages, 15f, DimCol, pad, WinH - 50f, 160f, 34f, TextAlignmentOptions.Left);
                MakeText("Prev", "< Prev", rowsRight - 260f, WinH - 52f, 120f, 36f, () => _page--, WinX, WinY);
                MakeText("Next", "Next >", rowsRight - 130f, WinH - 52f, 120f, 36f, () => _page++, WinX, WinY);
            }
        }

        private void MakeMini(string name, float x, float y, string glyph, Action click, float offX, float offY)
        {
            RectTransform r = CascadeUI.TopLeft(name, _rowsRoot, x, y, 36f, 36f);
            Image img = CascadeUI.Image(r, CascadeSprites.Circle(), RowCol);
            CascadeUI.Label(_rowsRoot, name + "G", glyph, 18f, TextCol, x, y, 36f, 36f, TextAlignmentOptions.Center, true);
            _rowHits.Add(new Hit { X = offX + x, Y = offY + y, Bw = 36f, Bh = 36f, Click = click, Highlight = img, Base = RowCol, Over = RowHover });
        }

        private void MakeText(string name, string label, float x, float y, float w, float h, Action click, float offX, float offY)
        {
            RectTransform r = CascadeUI.TopLeft(name, _rowsRoot, x, y, w, h);
            Image img = CascadeUI.Image(r, CascadeSprites.Pill(), RowCol);
            CascadeUI.Label(_rowsRoot, name + "T", label, 15f, TextCol, x, y, w, h, TextAlignmentOptions.Center, true);
            _rowHits.Add(new Hit { X = offX + x, Y = offY + y, Bw = w, Bh = h, Click = click, Highlight = img, Base = RowCol, Over = RowHover });
        }

        private void ShowRig(bool show, float y, float bottom)
        {
            if (!show)
            {
                if (_rigRect != null && _rigRect.gameObject.activeSelf) _rigRect.gameObject.SetActive(false);
                return;
            }
            if (_rigRect == null)
            {
                _rigRect = CascadeUI.TopLeft("Rig", _window, WinW - 28f - 300f, y, 300f, 300f);
                CascadeUI.Image(_rigRect, CascadeSprites.Rounded(18), new Color(0f, 0f, 0f, 0.35f));
                RectTransform raw = CascadeUI.TopLeft("RigTex", _rigRect, 6f, 6f, 288f, 288f);
                _rigImage = raw.gameObject.AddComponent<RawImage>();
                _rigImage.raycastTarget = false;
            }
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
        // Dock: round icon per tab, built once, repainted on selection
        // -----------------------------------------------------------------
        private void BuildDock()
        {
            _dockHits.Clear();
            _dockIcons.Clear();
            float iconD = 62f, gap = 12f;
            int n = TabNames.Length;
            float clockW = 150f;
            float inner = W - 120f - clockW;
            float total = n * iconD + (n - 1) * gap;
            float scale = total > inner ? inner / total : 1f;
            iconD *= scale; gap *= scale;
            total = n * iconD + (n - 1) * gap;
            float startX = (W - total - clockW) * 0.5f;
            float cy = (DockH - iconD) * 0.5f;

            for (int i = 0; i < n; i++)
            {
                int tab = i;
                float ix = startX + i * (iconD + gap);
                RectTransform circ = CascadeUI.TopLeft("Dock" + i, _dock, ix, cy, iconD, iconD);
                Image img = CascadeUI.Image(circ, CascadeSprites.Circle(), RowCol);
                _dockIcons.Add(img);
                string glyph = TabNames[i].Length > 0 ? TabNames[i].Substring(0, 1).ToUpperInvariant() : "?";
                CascadeUI.Label(_dock, "DockG" + i, glyph, iconD * 0.42f, TextCol, ix, cy, iconD, iconD, TextAlignmentOptions.Center, true);
                _dockHits.Add(new Hit { X = ix, Y = cy, Bw = iconD, Bh = iconD, Click = () => { if (_tab != tab) { _tab = tab; _sub = 0; _page = 0; _dirty = true; } }, Highlight = img, Base = RowCol, Over = RowHover });
            }

            _clock = CascadeUI.Label(_dock, "Clock", "", 20f, TextCol, W - clockW - 24f, 20f, clockW, 30f, TextAlignmentOptions.Right, true);
            CascadeUI.Label(_dock, "ClockD", DateTime.Now.ToString("ddd MMM d", System.Globalization.CultureInfo.InvariantCulture), 12f, DimCol, W - clockW - 24f, 52f, clockW, 24f, TextAlignmentOptions.Right);
        }

        private void PaintDock()
        {
            for (int i = 0; i < _dockIcons.Count; i++)
            {
                if (_dockIcons[i] == null) continue;
                bool sel = i == _tab;
                Color baseCol = sel ? Accent : RowCol;
                _dockIcons[i].color = baseCol;
                _dockHits[i].Base = baseCol;
                _dockHits[i].Over = sel ? Accent : RowHover;
            }
        }

        // -----------------------------------------------------------------
        // Setup
        // -----------------------------------------------------------------
        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            var root = new GameObject("CascadeOculusMenu");
            if (Plugin.Root != null) root.transform.SetParent(Plugin.Root.transform, false);
            _canvasRect = root.AddComponent<RectTransform>();
            _canvas = root.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 110;
            _scaler = root.AddComponent<CanvasScaler>();
            root.AddComponent<GraphicRaycaster>();
            _canvasRect.sizeDelta = new Vector2(W, H);

            _panel = CascadeUI.Rect("Panel", _canvasRect);
            _panel.anchorMin = _panel.anchorMax = _panel.pivot = new Vector2(0.5f, 0.5f);
            _panel.sizeDelta = new Vector2(W, H);
            _panel.anchoredPosition = Vector2.zero;

            // Window (content). Fill and outline must live on separate nodes:
            // a RectTransform holds one Image, so sharing one would overwrite
            // the solid fill with the thin outline and the panel goes see-through.
            _window = CascadeUI.TopLeft("Window", _panel, WinX, WinY, WinW, WinH);
            RectTransform winBg = CascadeUI.TopLeft("WinBg", _window, 0f, 0f, WinW, WinH);
            CascadeUI.Image(winBg, CascadeSprites.Rounded(28), Bg);
            RectTransform winEdge = CascadeUI.TopLeft("WinEdge", _window, 0f, 0f, WinW, WinH);
            CascadeUI.Outline(winEdge, Edge, 28, 2);
            _rowsRoot = CascadeUI.TopLeft("Rows", _window, 0f, 0f, WinW, WinH);

            // Dock.
            float dockY = WinY + WinH + DockGap;
            _dock = CascadeUI.TopLeft("Dock", _panel, 0f, dockY, W, DockH);
            RectTransform dockBg = CascadeUI.TopLeft("DockBg", _dock, 60f, 0f, W - 120f, DockH);
            CascadeUI.Image(dockBg, CascadeSprites.Pill(), DockBg);
            RectTransform dockEdge = CascadeUI.TopLeft("DockEdge", _dock, 60f, 0f, W - 120f, DockH);
            CascadeUI.Outline(dockEdge, Edge, (int)(DockH / 2f), 2);
            BuildDock();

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
