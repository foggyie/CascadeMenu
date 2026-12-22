using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Fun;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.UI;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Wave UI (Menu style 3): a retro pixel menu drawn into its own texture.
    ///
    ///   WAVE V1.3.0                                         X
    ///   MOVEMENT   [MOVEMENT]  FLIGHT
    ///   VISUAL     DOUBLE JUMP [ON]
    ///   FUN        WALL WALK [OFF]
    ///   CLIENT     ...
    ///   ROOM                         &lt; PREV   1/3   NEXT &gt;
    ///   PLAYER
    ///   SETTINGS
    ///
    /// Point with your hand's laser and pull the trigger to click any line.
    /// Grip it to move it. It rides along with you (walking, turning,
    /// teleporting) at the spot you left it.
    /// </summary>
    internal sealed class WaveMenu : MonoBehaviour
    {
        private const int TexW = 1120;
        private const int TexH = 640;
        private const int Margin = 40;
        private const int TabScale = 5;
        private const int RowScale = 4;
        private const int RowStep = 40;

        // Main tabs come from SimpleTabs, so every menu style shows the same ones.
        private static readonly string[] TabNames = BuildTabNames();
        private static int RoomTab { get { return IndexOf("Room"); } }
        private static int SettingsTab { get { return IndexOf("Settings"); } }
        private static int EnabledTab { get { return IndexOf("Enabled"); } }
        // Search is Wave's own last tab, after the shared ones.
        private static int SearchTab { get { return TabNames.Length - 1; } }

        private static string[] BuildTabNames()
        {
            string[] names = SimpleTabs.TabNames();
            var upper = new string[names.Length + 1];
            for (int i = 0; i < names.Length; i++) upper[i] = names[i].ToUpperInvariant();
            upper[names.Length] = "SEARCH";
            return upper;
        }

        private static int IndexOf(string name)
        {
            for (int i = 0; i < SimpleTabs.Tabs.Length; i++)
                if (string.Equals(SimpleTabs.Tabs[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        private static readonly Color32 White = new Color32(240, 240, 240, 255);
        private static readonly Color32 Grey = new Color32(176, 176, 180, 255);
        private static readonly Color32 Blue = new Color32(30, 96, 255, 255);
        private static readonly Color32 Cyan = new Color32(88, 214, 255, 255);
        private static readonly Color32 Red = new Color32(236, 54, 54, 255);
        private static readonly Color32 Ice = new Color32(196, 236, 255, 255);

        private sealed class Entry
        {
            public string Label;
            public string Tag;
            public int TagKind; // 0 none, 1 on (blue), 2 off (red), 3 info (cyan)
            public Action Click;
            public Action Dec;      // "<" on a value line
            public Action Inc;      // ">" on a value line
            public bool Header;     // a section title
        }

        private sealed class Hit
        {
            public RectInt Box;
            public int Id;
            public Action Click;
        }

        private NonsenseMenuBehaviour _menu;
        private MenuConfig _config;
        private bool _open;
        private string _query = string.Empty;
        private string _searchKey;
        private Func<Texture> _image;        // live picture on this view (ESP preview)
        private Action<float> _imageDrag;
        private GameObject _imageQuad;
        private Material _imageMaterial;
        private bool _turning;

        // Picture
        private WavePixels _pixels;
        private GameObject _panel;
        private Material _material;
        private Mesh _mesh;
        private readonly List<Hit> _hits = new List<Hit>();
        private readonly List<Entry> _entries = new List<Entry>();
        private bool _dirty = true;
        private string _signature = string.Empty;
        private float _nextCheck;

        // Navigation
        private int _tab;
        private int _sub;
        private int _subFirst;
        private int _page;
        private int _hover = -1;
        private int _flash = -1;
        private float _flashUntil;
        private bool _muteAll;

        // Pointer
        private LineRenderer _laser;
        private bool _hasSmooth;
        private Vector3 _origin;
        private Vector3 _direction;
        private bool _down;
        private float _stickLatch;

        // Placement: kept relative to the player so it travels with you.
        private bool _placed;
        private Vector3 _localPosition;
        private Quaternion _localRotation = Quaternion.identity;
        private bool _grabbing;
        private Transform _grabHand;
        private Vector3 _grabPosition;
        private Quaternion _grabRotation;

        internal bool IsOpen
        {
            get { return _open; }
        }

        internal void Initialize(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            _menu = menu;
            _config = config;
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
                EnsureBuilt();
                _placed = false;
                _dirty = true;
                _screen = !NonsenseMenuBehaviour.IsVrActive();
                if (_screen) FreeCursor();
                else
                {
                    _panel.SetActive(true);
                    Place();
                }
            }
            else
            {
                if (_panel != null) _panel.SetActive(false);
                if (_laser != null) _laser.enabled = false;
                if (_imageQuad != null) _imageQuad.SetActive(false);
                _grabbing = false;
                _dragging = false;
                RestoreCursor();
            }
        }

        // -----------------------------------------------------------------
        // Frame
        // -----------------------------------------------------------------
        private void LateUpdate()
        {
            if (!_open) return;
            if (_config == null || _config.MenuStyle.Value != 3)
            {
                SetOpen(false);
                return;
            }
            try
            {
                bool screen = !NonsenseMenuBehaviour.IsVrActive();
                if (screen != _screen)
                {
                    // Headset put on / taken off: switch between screen and world.
                    _screen = screen;
                    _placed = false;
                    _panel.SetActive(!screen);
                    if (_laser != null) _laser.enabled = false;
                    if (screen) FreeCursor();
                    else RestoreCursor();
                }
                if (screen)
                {
                    ScreenPointer();
                }
                else
                {
                    Follow();
                    Pointer();
                }
                if (_tab == SearchTab)
                {
                    if (MenuSearch.ReadKeyboard(ref _query)) { _page = 0; _dirty = true; }
                }
                else MenuSearch.Discard();
                Refresh();
                UpdateImage(screen);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Wave menu: " + exception);
            }
        }

        private static float PlayerScale
        {
            get { return MenuAnchor.PlayerScale; }
        }

        private static Transform Anchor
        {
            get { return GorillaLocomotion.GTPlayer.Instance != null ? GorillaLocomotion.GTPlayer.Instance.transform : null; }
        }

        private void Place()
        {
            Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
            if (camera == null) return;
            Vector3 position;
            Quaternion rotation;
            MenuAnchor.GetPose(_config, camera, out position, out rotation);
            _panel.transform.SetPositionAndRotation(position, rotation);
            Resize();
            StorePose();
        }

        private void Resize()
        {
            float width = Mathf.Clamp(_config.WaveSize.Value, 0.4f, 1.8f) * PlayerScale;
            _panel.transform.localScale = new Vector3(width, width * TexH / TexW, 1f);
        }

        private void StorePose()
        {
            Transform anchor = Anchor;
            if (anchor == null) return;
            _localPosition = anchor.InverseTransformPoint(_panel.transform.position);
            _localRotation = Quaternion.Inverse(anchor.rotation) * _panel.transform.rotation;
            _placed = true;
        }

        /// <summary>Keeps its spot next to you; a teleport snaps it along at once.</summary>
        private void Follow()
        {
            Resize();
            if (_grabbing) return;
            Transform anchor = Anchor;
            if (anchor == null) return;
            if (!_placed)
            {
                Place();
                return;
            }
            Vector3 target = anchor.TransformPoint(_localPosition);
            Quaternion rotation = anchor.rotation * _localRotation;
            Transform t = _panel.transform;
            if ((t.position - target).sqrMagnitude > 4f)
            {
                t.SetPositionAndRotation(target, rotation);
                return;
            }
            float k = 1f - Mathf.Exp(-28f * Time.unscaledDeltaTime);
            t.SetPositionAndRotation(Vector3.Lerp(t.position, target, k), Quaternion.Slerp(t.rotation, rotation, k));
        }

        // -----------------------------------------------------------------
        // Pointer: laser + trigger (VR), mouse ray (PC)
        // -----------------------------------------------------------------
        private void Pointer()
        {
            bool vr = NonsenseMenuBehaviour.IsVrActive();
            bool click, grip = false;
            Transform hand = null;
            bool left = _config.WavePointer.Value == 0;
            Vector3 origin, direction;
            if (GorillaTagger.Instance != null)
            {
                hand = left ? GorillaTagger.Instance.leftHandTransform : GorillaTagger.Instance.rightHandTransform;
                if (hand == null) return;
                Vector3 rawOrigin = hand.position + hand.forward * (0.04f * PlayerScale);
                float k = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
                if (!_hasSmooth)
                {
                    _origin = rawOrigin;
                    _direction = hand.forward;
                    _hasSmooth = true;
                }
                _origin = Vector3.Lerp(_origin, rawOrigin, k);
                _direction = Vector3.Slerp(_direction, hand.forward, k).normalized;
                origin = _origin;
                direction = _direction;

                ControllerInputPoller poller = ControllerInputPoller.instance;
                float trigger = poller != null ? (left ? poller.leftControllerIndexFloat : poller.rightControllerIndexFloat) : 0f;
                click = VrInput.Held(left ? VrButton.LeftTrigger : VrButton.RightTrigger) || trigger > (_down ? 0.35f : 0.6f);
                grip = VrInput.Held(left ? VrButton.LeftGrip : VrButton.RightGrip) ||
                       (poller != null && (left ? poller.leftControllerGripFloat : poller.rightControllerGripFloat) > 0.5f);

                // Stick left/right flips pages.
                Vector2 stick = left ? VrInput.LeftStick() : VrInput.RightStick();
                if (Mathf.Abs(stick.x) > 0.7f && Time.unscaledTime > _stickLatch)
                {
                    _stickLatch = Time.unscaledTime + 0.35f;
                    _page += stick.x > 0f ? 1 : -1;
                    _dirty = true;
                }
            }
            else return;

            Vector3 hitWorld;
            Vector2 pixel;
            bool onPanel = RayToPanel(_panel.transform, origin, direction, out hitWorld, out pixel);

            // Grip to move it: the pointing hand aiming at it, or the other hand close to it.
            Transform other = vr && GorillaTagger.Instance != null
                ? (left ? GorillaTagger.Instance.rightHandTransform : GorillaTagger.Instance.leftHandTransform)
                : null;
            bool otherGrip = other != null && (VrInput.Held(left ? VrButton.RightGrip : VrButton.LeftGrip));
            if (!_grabbing)
            {
                Transform grab = null;
                if (grip && onPanel && hand != null) grab = hand;
                else if (otherGrip && NearPanel(other)) grab = other;
                if (grab != null)
                {
                    _grabbing = true;
                    _grabHand = grab;
                    _grabPosition = grab.InverseTransformPoint(_panel.transform.position);
                    _grabRotation = Quaternion.Inverse(grab.rotation) * _panel.transform.rotation;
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
                    _panel.transform.SetPositionAndRotation(_grabHand.TransformPoint(_grabPosition), _grabHand.rotation * _grabRotation);
                    onPanel = RayToPanel(_panel.transform, origin, direction, out hitWorld, out pixel);
                }
            }

            // Hover + click (on the press, so it lands where you aimed).
            bool pressed = click && !_down;
            _down = click;
            if (HoverAndClick(onPanel && !_grabbing, pixel, pressed)) Buzz(left, 0.3f);

            // The click may have closed the menu (X button): SetOpen already
            // hid the laser, so don't draw it again for a menu that is gone.
            if (!_open)
            {
                if (_laser != null) _laser.enabled = false;
                return;
            }

            if (vr) DrawLaser(origin, onPanel ? hitWorld : origin + direction * (0.6f * PlayerScale), onPanel, click || _grabbing);
            else if (_laser != null) _laser.enabled = false;
        }

        /// <summary>Updates the hovered line; on a press, runs it. True when something was clicked.</summary>
        private bool HoverAndClick(bool inside, Vector2 pixel, bool pressed)
        {
            int hover = -1;
            Action action = null;
            if (inside)
            {
                var p = new Vector2Int((int)pixel.x, (int)pixel.y);
                for (int i = 0; i < _hits.Count; i++)
                {
                    if (_hits[i].Box.Contains(p))
                    {
                        hover = _hits[i].Id;
                        action = _hits[i].Click;
                        break;
                    }
                }
            }
            if (hover != _hover)
            {
                _hover = hover;
                _dirty = true;
            }
            if (!pressed || action == null) return false;
            MenuEvents.RaiseClicked();   // menu sounds
            _flash = hover;
            _flashUntil = Time.unscaledTime + 0.15f;
            try
            {
                action();
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Wave menu click: " + exception.Message);
            }
            _dirty = true;
            return true;
        }

        // -----------------------------------------------------------------
        // PC: drawn on the screen, clicked with the mouse, dragged to move
        // -----------------------------------------------------------------
        private bool _screen;
        private bool _dragging;
        private Vector2 _screenPos = new Vector2(-1f, -1f);
        private Vector2 _dragOffset;
        private bool _cursorSaved;
        private CursorLockMode _savedLock;
        private bool _savedVisible;

        /// <summary>Where the menu sits on the screen (GUI pixels, top-left origin).</summary>
        private Rect ScreenRect()
        {
            float h = Mathf.Clamp(Screen.height * 0.62f * (_config.WaveSize.Value / 0.9f), 200f, Screen.height - 20f);
            float w = h * TexW / TexH;
            if (w > Screen.width - 20f)
            {
                w = Screen.width - 20f;
                h = w * TexH / TexW;
            }
            if (_screenPos.x < 0f) _screenPos = new Vector2(Screen.width * 0.04f, (Screen.height - h) * 0.4f);
            _screenPos.x = Mathf.Clamp(_screenPos.x, -w + 80f, Screen.width - 80f);
            _screenPos.y = Mathf.Clamp(_screenPos.y, 0f, Screen.height - 60f);
            return new Rect(_screenPos.x, _screenPos.y, w, h);
        }

        private void ScreenPointer()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            KeepCursorFree();
            Vector2 raw = mouse.position.ReadValue();
            var at = new Vector2(raw.x, Screen.height - raw.y);
            Rect rect = ScreenRect();
            bool inside = rect.Contains(at);
            var pixel = new Vector2((at.x - rect.x) / rect.width * TexW, (at.y - rect.y) / rect.height * TexH);

            bool click = mouse.leftButton.isPressed;
            bool pressed = click && !_down;
            _down = click;

            // Drag on the live picture beside the menu: turn around the gorilla.
            if (_image != null && _imageDrag != null)
            {
                if (pressed && ImageRect().Contains(at)) _turning = true;
                if (!click) _turning = false;
                if (_turning)
                {
                    _imageDrag(mouse.delta.ReadValue().x);
                    return;
                }
            }

            if (_dragging)
            {
                if (!click) _dragging = false;
                else _screenPos = at - _dragOffset;
                HoverAndClick(false, pixel, false);
                return;
            }
            bool clicked = HoverAndClick(inside, pixel, pressed);
            if (pressed && inside && !clicked && _hover < 0)
            {
                // Grab empty space (title, gaps) and drag the menu around.
                _dragging = true;
                _dragOffset = at - _screenPos;
            }
            float wheel = mouse.scroll.ReadValue().y;
            if (inside && Mathf.Abs(wheel) > 0.01f)
            {
                _page += wheel < 0f ? 1 : -1;
                _dirty = true;
            }
        }

        private void OnGUI()
        {
            if (!_open || !_screen || _pixels == null) return;
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            GUI.depth = -9000;
            GUI.DrawTexture(ScreenRect(), _pixels.Texture, ScaleMode.StretchToFill, true);
            if (_image != null)
            {
                Texture texture = null;
                try { texture = _image(); } catch { }
                if (texture != null) GUI.DrawTexture(ImageRect(), texture, ScaleMode.StretchToFill, false);
            }
        }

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
            Vector3 local = _panel.transform.InverseTransformPoint(hand.position);
            float depth = Mathf.Abs(local.z * _panel.transform.lossyScale.z);
            return Mathf.Abs(local.x) < 0.6f && Mathf.Abs(local.y) < 0.6f && depth < 0.2f * PlayerScale;
        }

        private static void Buzz(bool left, float strength)
        {
            if (GorillaTagger.Instance != null) GorillaTagger.Instance.StartVibration(left, strength, 0.03f);
        }

        private static bool RayToPanel(Transform panel, Vector3 origin, Vector3 direction, out Vector3 hitWorld, out Vector2 pixel)
        {
            hitWorld = origin + direction;
            pixel = Vector2.zero;
            Vector3 lo = panel.InverseTransformPoint(origin);
            Vector3 ld = panel.InverseTransformVector(direction);
            if (Mathf.Abs(ld.z) < 1e-6f) return false;
            float t = -lo.z / ld.z;
            if (t <= 0f) return false;
            Vector3 p = lo + ld * t;
            if (Mathf.Abs(p.x) > 0.5f || Mathf.Abs(p.y) > 0.5f) return false;
            hitWorld = panel.TransformPoint(p);
            pixel = new Vector2((p.x + 0.5f) * TexW, (0.5f - p.y) * TexH);
            return true;
        }

        private void DrawLaser(Vector3 from, Vector3 to, bool hit, bool pressed)
        {
            if (_laser == null)
            {
                var go = new GameObject("NonsenseWaveLaser");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _laser = go.AddComponent<LineRenderer>();
                _laser.positionCount = 2;
                _laser.useWorldSpace = true;
                _laser.numCapVertices = 2;
                _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _laser.receiveShadows = false;
                Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                _laser.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            Color start = pressed && hit ? Color.white : hit ? (Color)Cyan : new Color(1f, 1f, 1f, 0.35f);
            _laser.enabled = true;
            _laser.SetPosition(0, from);
            _laser.SetPosition(1, to);
            _laser.startColor = start;
            _laser.endColor = new Color(start.r, start.g, start.b, hit ? 0.9f : 0f);
            float width = 0.004f * PlayerScale;
            _laser.startWidth = width;
            _laser.endWidth = width * (hit ? 1.5f : 0.5f);
        }

        // -----------------------------------------------------------------
        // Content
        // -----------------------------------------------------------------
        // The same pages as Dear ImGui and the macOS window, rebuilt now and then
        // (rows read their values live, so only new players need a rebuild).
        private List<NonsensePage> _pages;
        private float _pagesAt = -100f;
        private readonly List<PageLine> _lines = new List<PageLine>();
        private string _linesKey;
        private const string WaveSubTab = "WAVE";

        private List<NonsensePage> Pages()
        {
            float every = _tab == RoomTab || _tab == EnabledTab ? 3f : 30f;
            if (_pages == null || Time.unscaledTime - _pagesAt > every)
            {
                try
                {
                    _pages = _menu.BuildPagesForImGui();
                    // Wave always shows the main tabs, even with Simple tabs off elsewhere.
                    if (!_config.SimpleTabs.Value) SimpleTabs.Apply(_pages);
                }
                catch (Exception exception) { Plugin.Log?.LogWarning("Wave pages: " + exception.Message); }
                _pagesAt = Time.unscaledTime;
                _linesKey = null;
            }
            return _pages;
        }

        private NonsensePage CurrentPage()
        {
            return PageLines.TabPage(Pages(), _tab);
        }

        /// <summary>Sub-tabs: the page's own, exactly as in Dear ImGui (Settings starts with WAVE).</summary>
        private List<string> SubTabs()
        {
            if (_tab == SearchTab) return new List<string>();
            List<string> groups = PageLines.Groups(CurrentPage());
            if (_tab == SettingsTab) groups.Insert(0, WaveSubTab);
            return groups;
        }

        private void BuildEntries(List<string> subTabs)
        {
            _entries.Clear();
            _image = null;
            _imageDrag = null;
            if (_tab == SearchTab)
            {
                BuildSearch();
                return;
            }
            string group = subTabs.Count > 0 ? subTabs[Mathf.Clamp(_sub, 0, subTabs.Count - 1)] : null;
            if (_tab == SettingsTab && group == WaveSubTab)
            {
                BuildSettings();
                return;
            }
            if (_tab == RoomTab) BuildRoom();

            NonsensePage page = CurrentPage();
            if (page == null)
            {
                _entries.Add(new Entry { Label = "OPEN IN MACOS MENU", Click = () => _menu.SetMenuStyle(0) });
                return;
            }
            string key = _tab + "|" + (group ?? "*") + "|" + page.GetHashCode();
            if (key != _linesKey)
            {
                _linesKey = key;
                _lines.Clear();
                PageLines.Build(page, group, _lines);
            }
            foreach (PageLine line in _lines)
            {
                if (line.Kind == LineKind.Image)
                {
                    // Pictures are shown beside the menu, not as a line.
                    if (_image == null) { _image = line.Image; _imageDrag = line.Drag; }
                    continue;
                }
                _entries.Add(ToEntry(line));
            }
        }

        /// <summary>SEARCH tab: every matching mod and setting, from every page.</summary>
        private void BuildSearch()
        {
            string q = _query.Trim();
            if (q.Length == 0) return;
            string key = "search|" + q + "|" + _pagesAt;
            if (key != _searchKey)
            {
                _searchKey = key;
                _linesKey = null;
                _lines.Clear();
                MenuSearch.Find(Pages(), q, _lines);
                key = "search|" + q + "|" + _pagesAt; // Pages() may have rebuilt
                _searchKey = key;
            }
            foreach (PageLine line in _lines) _entries.Add(ToEntry(line));
            if (_entries.Count == 0) _entries.Add(new Entry { Label = "NO MATCHES FOR " + q.ToUpperInvariant() });
        }

        /// <summary>Shows the page's live picture beside the menu (VR: a panel on its right; PC: next to it).</summary>
        private void UpdateImage(bool screen)
        {
            Texture texture = null;
            if (_image != null)
            {
                try { texture = _image(); } catch { texture = null; }
            }
            if (screen || texture == null || _panel == null)
            {
                if (_imageQuad != null && _imageQuad.activeSelf) _imageQuad.SetActive(false);
                return;
            }
            if (_imageQuad == null)
            {
                _imageQuad = new GameObject("NonsenseWaveImage");
                _imageQuad.transform.SetParent(_panel.transform, false);
                _imageQuad.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var renderer = _imageQuad.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                _imageMaterial = new Material(Shader.Find("UI/Default")) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3101 };
                renderer.sharedMaterial = _imageMaterial;
            }
            if (_imageMaterial.mainTexture != texture) _imageMaterial.mainTexture = texture;
            // Same height as 60% of the menu, keeping the picture's shape, just right of it.
            float ly = 0.6f;
            float lx = ly * TexH / (float)TexW * (texture.width / (float)Mathf.Max(1, texture.height));
            _imageQuad.transform.localScale = new Vector3(lx, ly, 1f);
            _imageQuad.transform.localPosition = new Vector3(0.5f + lx * 0.5f + 0.02f, 0.05f, 0f);
            _imageQuad.transform.localRotation = Quaternion.identity;
            if (!_imageQuad.activeSelf) _imageQuad.SetActive(true);
        }

        /// <summary>PC: where the live picture sits, right of the menu.</summary>
        private Rect ImageRect()
        {
            Rect menu = ScreenRect();
            float h = menu.height * 0.6f;
            float w = h * EspPreview.Aspect;
            return new Rect(menu.xMax + 8f, menu.y + menu.height * 0.15f, w, h);
        }

        private static Entry ToEntry(PageLine line)
        {
            var entry = new Entry { Label = line.Label, Click = line.Click, Dec = line.Dec, Inc = line.Inc };
            switch (line.Kind)
            {
                case LineKind.Header:
                    entry.Header = true;
                    entry.Click = null;
                    break;
                case LineKind.On:
                case LineKind.Off:
                    bool on = line.On;
                    entry.Tag = on ? "[ON]" : "[OFF]";
                    entry.TagKind = on ? 1 : 2;
                    break;
                case LineKind.Action:
                {
                    string text = line.ValueText;
                    entry.Tag = string.IsNullOrEmpty(text) ? null : "[" + text + "]";
                    entry.TagKind = 3;
                    break;
                }
                default:
                {
                    string text = line.ValueText;
                    entry.Tag = string.IsNullOrEmpty(text) ? null : text;
                    entry.TagKind = 3;
                    break;
                }
            }
            return entry;
        }

        /// <summary>Quick room controls on top of the Room page.</summary>
        private void BuildRoom()
        {
            NetworkSystem net = NetworkSystem.Instance;
            bool inRoom = net != null && net.InRoom;
            _entries.Add(new Entry { Label = "ROOM:", Tag = inRoom ? FunActions.RoomName() : "NOT IN A ROOM", TagKind = 3 });
            if (!inRoom) return;
            _entries.Add(new Entry { Label = "DISCONNECT", Click = () => net.ReturnToSinglePlayer() });
            _entries.Add(new Entry
            {
                Label = "TOGGLE MUTE",
                Tag = _muteAll ? "[ON]" : "[OFF]",
                TagKind = _muteAll ? 1 : 2,
                Click = () =>
                {
                    _muteAll = !_muteAll;
                    FunActions.MuteAll(_muteAll);
                }
            });
        }

        /// <summary>Settings → WAVE: options of this menu style itself.</summary>
        private void BuildSettings()
        {
            _entries.Add(new Entry { Label = "SWITCH TO MACOS WINDOW", Click = () => _menu.SetMenuStyle(0) });
            _entries.Add(new Entry { Label = "SWITCH TO DEAR IMGUI", Click = () => _menu.SetMenuStyle(2) });
            _entries.Add(new Entry { Label = "SWITCH TO HANDHELD", Click = () => _menu.SetMenuStyle(1) });
            _entries.Add(new Entry
            {
                Label = "POINTER HAND",
                Tag = _config.WavePointer.Value == 0 ? "[LEFT]" : "[RIGHT]",
                TagKind = 3,
                Click = () =>
                {
                    _config.WavePointer.Value = _config.WavePointer.Value == 0 ? 1 : 0;
                    _hasSmooth = false;
                }
            });
            _entries.Add(new Entry
            {
                Label = "BACKDROP",
                Tag = _config.WaveBackdrop.Value ? "[ON]" : "[OFF]",
                TagKind = _config.WaveBackdrop.Value ? 1 : 2,
                Click = () => _config.WaveBackdrop.Value = !_config.WaveBackdrop.Value
            });
            _entries.Add(new Entry
            {
                Label = "SIZE",
                Tag = _config.WaveSize.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "M",
                TagKind = 3,
                Dec = () => _config.WaveSize.Value = Mathf.Max(0.4f, _config.WaveSize.Value - 0.1f),
                Inc = () => _config.WaveSize.Value = Mathf.Min(1.8f, _config.WaveSize.Value + 0.1f),
                Click = () => _config.WaveSize.Value = Mathf.Min(1.8f, _config.WaveSize.Value + 0.1f)
            });
            _entries.Add(new Entry { Label = "RECENTER", Click = Place });
            _entries.Add(new Entry { Label = "SAVE SETTINGS", Click = () => _menu.SaveAllSettings() });
            _entries.Add(new Entry { Label = "TURN ALL MODS OFF", Click = ModRegistry.DisableAll });
        }

        /// <summary>Redraws when something on screen changed (checked a few times a second).</summary>
        private void Refresh()
        {
            if (_flash >= 0 && Time.unscaledTime > _flashUntil)
            {
                _flash = -1;
                _dirty = true;
            }
            if (!_dirty && Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.25f;

            List<string> subTabs = SubTabs();
            if (_sub >= subTabs.Count) _sub = 0;
            BuildEntries(subTabs);
            var sig = new StringBuilder(256);
            sig.Append(_tab).Append('|').Append(_sub).Append('|').Append(_page).Append('|').Append(_hover).Append('|').Append(_flash)
               .Append('|').Append(_config.WaveBackdrop.Value).Append('|').Append(_query)
               .Append('|').Append(NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom);
            for (int i = 0; i < _entries.Count; i++) sig.Append('|').Append(_entries[i].Label).Append(_entries[i].Tag);
            string signature = sig.ToString();
            if (!_dirty && signature == _signature) return;
            _signature = signature;
            _dirty = false;
            Draw(subTabs);
        }

        // -----------------------------------------------------------------
        // Drawing
        // -----------------------------------------------------------------
        private void Draw(List<string> subTabs)
        {
            WavePixels px = _pixels;
            px.Clear();
            _hits.Clear();
            if (_config.WaveBackdrop.Value)
            {
                px.Fill(0, 0, TexW, TexH, new Color32(4, 6, 14, 150));
                px.Outline(0, 0, TexW, TexH, 3, new Color32(Blue.r, Blue.g, Blue.b, 150));
            }

            // Title.
            px.Text("Wave " + PluginInfo.DisplayVersion, Margin, 26, 7, Blue, Cyan);

            // Close.
            const int closeId = 9000;
            int cx = TexW - Margin - 30;
            px.Text("X", cx, 30, 5, _hover == closeId ? Red : Grey);
            _hits.Add(new Hit { Box = new RectInt(cx - 14, 16, 58, 64), Id = closeId, Click = () => SetOpen(false) });

            // Disconnect: leave the lobby from any tab.
            NetworkSystem net = NetworkSystem.Instance;
            if (net != null && net.InRoom)
            {
                const int leaveId = 9001;
                string leave = "[DISCONNECT]";
                int lw = WavePixels.TextWidth(leave, 3);
                int lx = cx - 40 - lw;
                px.Text(leave, lx, 38, 3, _hover == leaveId ? Red : new Color32(255, 140, 140, 255));
                _hits.Add(new Hit { Box = new RectInt(lx - 10, 24, lw + 20, 46), Id = leaveId, Click = () => net.ReturnToSinglePlayer() });
            }

            // Tabs down the left.
            int y = 118;
            int tabStep = 7 * TabScale + 14;
            int tabW = WavePixels.TextWidth("SETTINGS", TabScale) + 10;
            for (int i = 0; i < TabNames.Length; i++)
            {
                int id = 100 + i;
                int tab = i;
                bool selected = _tab == i;
                int x = Margin + (_hover == id && !selected ? 8 : 0);
                if (selected) px.TextGlow(TabNames[i], x, y, TabScale, White, Ice, Blue);
                else px.Text(TabNames[i], x, y, TabScale, _hover == id ? Cyan : Grey);
                _hits.Add(new Hit
                {
                    Box = new RectInt(Margin - 10, y - 7, tabW + 20, tabStep),
                    Id = id,
                    Click = () =>
                    {
                        if (_tab != tab)
                        {
                            _tab = tab;
                            _sub = 0;
                            _subFirst = 0;
                            _page = 0;
                        }
                    }
                });
                y += tabStep;
            }

            // Right side: sub-tabs, then the lines.
            int rx = Margin + tabW + 34;
            int right = TexW - Margin;
            int top = 118;
            if (_tab == SearchTab) top = DrawKeyboard(px, rx, right, top);
            if (subTabs.Count > 1)
            {
                // A window of sub-tabs around the chosen one; < > step through the rest.
                const int prevSubId = 290, nextSubId = 291;
                int arrowW = WavePixels.TextWidth("<", 3) + 24;
                int[] widths = new int[subTabs.Count];
                string[] texts = new string[subTabs.Count];
                for (int i = 0; i < subTabs.Count; i++)
                {
                    string name = PageLines.Clean(subTabs[i]).ToUpperInvariant();
                    texts[i] = i == _sub ? "[" + name + "]" : name;
                    widths[i] = WavePixels.TextWidth(texts[i], 3);
                }
                int room = right - rx - arrowW * 2;
                if (_subFirst > _sub) _subFirst = _sub;
                while (true)
                {
                    int used = 0, last = _subFirst - 1;
                    for (int i = _subFirst; i < subTabs.Count; i++)
                    {
                        if (used + widths[i] > room && i > _subFirst) break;
                        used += widths[i] + 30;
                        last = i;
                    }
                    if (_sub <= last || _subFirst >= _sub) break;
                    _subFirst++;
                }
                _subFirst = Mathf.Clamp(_subFirst, 0, subTabs.Count - 1);

                int sx = rx;
                if (_subFirst > 0)
                {
                    px.Text("<", sx, top, 3, _hover == prevSubId ? Cyan : White);
                    _hits.Add(new Hit { Box = new RectInt(sx - 8, top - 10, arrowW, 41), Id = prevSubId, Click = () => { _sub = Mathf.Max(0, _sub - 1); _page = 0; } });
                }
                sx += arrowW;
                int shownLast = _subFirst;
                for (int i = _subFirst; i < subTabs.Count; i++)
                {
                    if (sx + widths[i] > right - arrowW && i > _subFirst) break;
                    int id = 200 + i;
                    int sub = i;
                    if (i == _sub) px.TextGlow(texts[i], sx, top, 3, White, Ice, Blue);
                    else px.Text(texts[i], sx, top, 3, _hover == id ? White : Grey);
                    _hits.Add(new Hit { Box = new RectInt(sx - 8, top - 10, widths[i] + 16, 41), Id = id, Click = () => { _sub = sub; _page = 0; } });
                    sx += widths[i] + 30;
                    shownLast = i;
                }
                if (shownLast < subTabs.Count - 1)
                {
                    int ax = right - arrowW + 12;
                    px.Text(">", ax, top, 3, _hover == nextSubId ? Cyan : White);
                    _hits.Add(new Hit { Box = new RectInt(ax - 8, top - 10, arrowW, 41), Id = nextSubId, Click = () => { _sub = Mathf.Min(subTabs.Count - 1, _sub + 1); _page = 0; } });
                }
                top += 44;
            }

            int footer = TexH - 58;
            int perPage = Mathf.Max(1, (footer - top) / RowStep);
            int pages = Mathf.Max(1, (_entries.Count + perPage - 1) / perPage);
            _page = ((_page % pages) + pages) % pages;
            int first = _page * perPage;
            if (_entries.Count == 0) px.Text("NOTHING HERE", rx, top, RowScale, Grey);
            for (int i = 0; i < perPage && first + i < _entries.Count; i++)
            {
                Entry entry = _entries[first + i];
                int id = 1000 + first + i;
                int ry = top + i * RowStep;
                if (entry.Header)
                {
                    // Section title: small blue line, not clickable.
                    px.Text(WavePixels.Fit("- " + (entry.Label ?? string.Empty).ToUpperInvariant() + " -", 3, right - rx), rx, ry + 6, 3, Blue, Cyan);
                    continue;
                }
                bool stepper = entry.Dec != null && entry.Inc != null;
                bool hovered = _hover == id && entry.Click != null;
                if (hovered || _flash == id)
                    px.Fill(rx - 12, ry - 6, right - rx + 24, 7 * RowScale + 12, new Color32(Cyan.r, Cyan.g, Cyan.b, (byte)(_flash == id ? 90 : 40)));
                int x = rx + (hovered ? 10 : 0);
                string tagText = string.IsNullOrEmpty(entry.Tag) ? string.Empty : entry.Tag.ToUpperInvariant();
                int arrow = WavePixels.TextWidth("<", RowScale);
                int tagW = tagText.Length == 0 ? 0 : WavePixels.TextWidth(" " + tagText, RowScale);
                if (stepper) tagW += (arrow + 6 * RowScale) * 2;
                tagW = Mathf.Min(tagW, (right - x) / 2);
                string label = WavePixels.Fit((entry.Label ?? string.Empty).ToUpperInvariant(), RowScale, right - x - tagW);
                int w = px.Text(label, x, ry, RowScale, entry.Click != null || stepper ? White : Grey);
                int tx = x + w + 6 * RowScale;
                if (stepper)
                {
                    int decId = 50000 + first + i, incId = 60000 + first + i;
                    px.Text("<", tx, ry, RowScale, _hover == decId ? Cyan : White);
                    _hits.Add(new Hit { Box = new RectInt(tx - 10, ry - 6, arrow + 20, RowStep), Id = decId, Click = entry.Dec });
                    tx += arrow + 6 * RowScale;
                    string value = WavePixels.Fit(tagText, RowScale, right - tx - arrow - 6 * RowScale);
                    int vw = px.Text(value, tx, ry, RowScale, Cyan);
                    tx += vw + 6 * RowScale;
                    px.Text(">", tx, ry, RowScale, _hover == incId ? Cyan : White);
                    _hits.Add(new Hit { Box = new RectInt(tx - 10, ry - 6, arrow + 20, RowStep), Id = incId, Click = entry.Inc });
                }
                else if (tagText.Length > 0)
                {
                    string tag = WavePixels.Fit(tagText, RowScale, right - tx);
                    if (entry.TagKind == 1) px.Text(tag, tx, ry, RowScale, Blue, Cyan);
                    else px.Text(tag, tx, ry, RowScale, entry.TagKind == 2 ? Red : Cyan);
                }
                // The row itself (left part when it has < >, so the arrows keep their own clicks).
                if (entry.Click != null)
                {
                    int width = stepper ? Mathf.Max(40, x + w + 4 - (rx - 12)) : right - rx + 24;
                    _hits.Add(new Hit { Box = new RectInt(rx - 12, ry - 6, width, RowStep), Id = id, Click = entry.Click });
                }
            }

            // Pages.
            if (pages > 1)
            {
                const int prevId = 300, nextId = 301;
                string count = (_page + 1) + "/" + pages;
                int countW = WavePixels.TextWidth(count, 3);
                int prevW = WavePixels.TextWidth("< PREV", 3);
                px.Text("< PREV", rx, footer + 14, 3, _hover == prevId ? Cyan : White);
                _hits.Add(new Hit { Box = new RectInt(rx - 10, footer, prevW + 20, 50), Id = prevId, Click = () => _page-- });
                int cxp = rx + prevW + 40;
                px.Text(count, cxp, footer + 14, 3, Grey);
                int nx = cxp + countW + 40;
                int nextW = WavePixels.TextWidth("NEXT >", 3);
                px.Text("NEXT >", nx, footer + 14, 3, _hover == nextId ? Cyan : White);
                _hits.Add(new Hit { Box = new RectInt(nx - 10, footer, nextW + 20, 50), Id = nextId, Click = () => _page++ });
            }

            px.Upload();
        }

        /// <summary>SEARCH tab: the query and an on-menu keyboard. Returns where the results start.</summary>
        private int DrawKeyboard(WavePixels px, int rx, int right, int top)
        {
            bool blink = (int)(Time.unscaledTime * 2f) % 2 == 0;
            string shown = _query.Length == 0 ? "TYPE TO SEARCH" : _query + (blink ? "_" : " ");
            px.Fill(rx - 12, top - 8, right - rx + 24, 40, new Color32(Blue.r, Blue.g, Blue.b, 50));
            px.Text(WavePixels.Fit(shown, RowScale, right - rx), rx, top, RowScale, _query.Length == 0 ? Grey : White);
            top += 46;

            const int keyW = 56, keyH = 36, gap = 6;
            for (int r = 0; r < MenuSearch.KeyRows.Length; r++)
            {
                string row = MenuSearch.KeyRows[r];
                int x = rx + r * 18;
                for (int k = 0; k < row.Length; k++)
                {
                    string key = row[k].ToString();
                    x = DrawKey(px, key, key, x, top, keyW, keyH, 400 + r * 20 + k) + gap;
                }
                if (r == MenuSearch.KeyRows.Length - 1)
                {
                    x = DrawKey(px, "SPACE", "SPACE", x + 10, top, 96, keyH, 480) + gap;
                    x = DrawKey(px, "DEL", "DEL", x, top, 64, keyH, 481) + gap;
                    DrawKey(px, "CLEAR", "CLEAR", x, top, 90, keyH, 482);
                }
                top += keyH + gap;
            }
            return top + 10;
        }

        private int DrawKey(WavePixels px, string text, string key, int x, int y, int w, int h, int id)
        {
            bool hover = _hover == id || _flash == id;
            px.Fill(x, y, w, h, hover ? new Color32(Cyan.r, Cyan.g, Cyan.b, 120) : new Color32(255, 255, 255, 28));
            px.Outline(x, y, w, h, 2, hover ? Cyan : new Color32(Blue.r, Blue.g, Blue.b, 200));
            int tw = WavePixels.TextWidth(text, 3);
            px.Text(text, x + (w - tw) / 2, y + (h - 21) / 2, 3, White);
            _hits.Add(new Hit
            {
                Box = new RectInt(x, y, w, h), Id = id,
                Click = () => { _query = MenuSearch.Press(_query, key); _page = 0; }
            });
            return x + w;
        }

        // -----------------------------------------------------------------
        // Setup
        // -----------------------------------------------------------------
        private void EnsureBuilt()
        {
            if (_panel != null) return;
            _pixels = new WavePixels(TexW, TexH);
            _panel = new GameObject("NonsenseWaveMenu");
            if (Plugin.Root != null) _panel.transform.SetParent(Plugin.Root.transform, false);
            _panel.AddComponent<MeshFilter>();
            var renderer = _panel.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _material = new Material(Shader.Find("UI/Default")) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3100 };
            _material.mainTexture = _pixels.Texture;
            renderer.sharedMaterial = _material;
            _mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "Nonsense Wave" };
            _mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f)
            };
            _mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            _mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            _mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _mesh.RecalculateBounds();
            _panel.GetComponent<MeshFilter>().sharedMesh = _mesh;
            _panel.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_panel != null) Destroy(_panel);
            if (_material != null) Destroy(_material);
            if (_mesh != null) Destroy(_mesh);
            if (_pixels != null) Destroy(_pixels.Texture);
            if (_laser != null) Destroy(_laser.gameObject);
            if (_imageMaterial != null) Destroy(_imageMaterial);
        }
    }
}
