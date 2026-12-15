using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using CascadeMenu.Mods.Core;
using CascadeMenu.Mods.Fun;
using CascadeMenu.Mods.Player;
using CascadeMenu.UI;

namespace CascadeMenu.Menu.Skins
{
    /// <summary>
    /// Oculus UI (Menu style 5): a retro pixel menu drawn into its own texture.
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
    internal sealed class OculusMenu : MonoBehaviour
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
        // Oculus adds SEARCH and PROFILE after the shared tabs.
        private static int SearchTab { get { return TabNames.Length - 2; } }
        private static int ProfileTab { get { return TabNames.Length - 1; } }

        private static string[] BuildTabNames()
        {
            string[] names = SimpleTabs.TabNames();
            var upper = new string[names.Length + 2];
            for (int i = 0; i < names.Length; i++) upper[i] = names[i].ToUpperInvariant();
            upper[names.Length] = "SEARCH";
            upper[names.Length + 1] = "PROFILE";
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

        private CascadeMenuBehaviour _menu;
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

        internal void Initialize(CascadeMenuBehaviour menu, MenuConfig config)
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
                _screen = !CascadeMenuBehaviour.IsVrActive();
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
                if (_laser != null) _laser.enabled = false; if (_dot != null) _dot.enabled = false;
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
            if (_config == null || _config.MenuStyle.Value != 5)
            {
                SetOpen(false);
                return;
            }
            try
            {
                bool screen = !CascadeMenuBehaviour.IsVrActive();
                if (screen != _screen)
                {
                    // Headset put on / taken off: switch between screen and world.
                    _screen = screen;
                    _placed = false;
                    _panel.SetActive(!screen);
                    if (_laser != null) _laser.enabled = false; if (_dot != null) _dot.enabled = false;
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
                Plugin.Log?.LogError("Oculus menu: " + exception);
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
            Camera camera = CascadeMenuBehaviour.ResolveViewCamera();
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
            float width = Mathf.Clamp(_config.OculusSize.Value, 0.4f, 1.8f) * PlayerScale;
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
            bool vr = CascadeMenuBehaviour.IsVrActive();
            bool click, grip = false;
            Transform hand = null;
            bool left = _config.OculusPointer.Value == 0;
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
                if (_laser != null) _laser.enabled = false; if (_dot != null) _dot.enabled = false;
                return;
            }

            if (vr) DrawLaser(origin, onPanel ? hitWorld : origin + direction * (0.6f * PlayerScale), onPanel, click || _grabbing);
            else if (_laser != null) _laser.enabled = false; if (_dot != null) _dot.enabled = false;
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
                Plugin.Log?.LogWarning("Oculus menu click: " + exception.Message);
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
            float h = Mathf.Clamp(Screen.height * 0.62f * (_config.OculusSize.Value / 0.9f), 200f, Screen.height - 20f);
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

        private LineRenderer _dot;

        /// <summary>The Oculus pointer: a thin white-to-blue beam with a round dot where it lands.</summary>
        private void DrawLaser(Vector3 from, Vector3 to, bool hit, bool pressed)
        {
            Color accent = Theme().Accent;
            if (_laser == null)
            {
                Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                var go = new GameObject("CascadeOculusLaser");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _laser = go.AddComponent<LineRenderer>();
                _laser.positionCount = 2;
                _laser.useWorldSpace = true;
                _laser.numCapVertices = 4;
                _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _laser.receiveShadows = false;
                _laser.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };

                // The endpoint dot: a tiny round-capped segment that reads as a sphere.
                var dotGo = new GameObject("CascadeOculusDot");
                if (Plugin.Root != null) dotGo.transform.SetParent(Plugin.Root.transform, false);
                _dot = dotGo.AddComponent<LineRenderer>();
                _dot.positionCount = 2;
                _dot.useWorldSpace = true;
                _dot.numCapVertices = 8;
                _dot.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _dot.receiveShadows = false;
                _dot.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            // Beam: bright white at the hand fading toward the panel, tinted when aiming.
            Color near = pressed && hit ? Color.white : new Color(1f, 1f, 1f, hit ? 0.85f : 0.3f);
            Color far = hit ? new Color(accent.r, accent.g, accent.b, 0.9f) : new Color(1f, 1f, 1f, 0f);
            float width = 0.0035f * PlayerScale;
            _laser.enabled = true;
            _laser.SetPosition(0, from);
            _laser.SetPosition(1, to);
            _laser.startColor = near;
            _laser.endColor = far;
            _laser.startWidth = width;
            _laser.endWidth = width * (hit ? 1.1f : 0.5f);

            if (_dot != null)
            {
                _dot.enabled = hit;
                if (hit)
                {
                    Vector3 dir = (to - from).sqrMagnitude > 1e-6f ? (to - from).normalized : Vector3.forward;
                    float r = (pressed ? 0.016f : 0.012f) * PlayerScale;
                    _dot.SetPosition(0, to - dir * 0.001f);
                    _dot.SetPosition(1, to + dir * 0.001f);
                    _dot.startWidth = _dot.endWidth = r;
                    Color dc = pressed ? Color.white : accent;
                    dc.a = 1f;
                    _dot.startColor = _dot.endColor = dc;
                }
            }
        }

        // -----------------------------------------------------------------
        // Content
        // -----------------------------------------------------------------
        // The same pages as Dear ImGui and the macOS window, rebuilt now and then
        // (rows read their values live, so only new players need a rebuild).
        private List<CascadePage> _pages;
        private float _pagesAt = -100f;
        private readonly List<PageLine> _lines = new List<PageLine>();
        private string _linesKey;
        private const string OculusSubTab = "OCULUS";
        private static readonly string[] EraNames = { "OCULUS", "UNIVERSAL MENU", "NAVIGATOR" };

        private int Era { get { return _config != null ? Mathf.Clamp(_config.OculusEra.Value, 0, 2) : 1; } }

        /// <summary>The era palette: background, accent, text, dim and card colours.</summary>
        private struct Palette
        {
            public Color32 Bg, Edge, Accent, Accent2, On, Off, Text, Dim, Card, Dock;
        }

        private Palette Theme()
        {
            switch (Era)
            {
                case 0: // Old (2019): deep blue-black, bright Oculus blue
                    return new Palette
                    {
                        Bg = new Color32(8, 11, 18, 236), Edge = new Color32(45, 123, 246, 90),
                        Accent = new Color32(45, 123, 246, 255), Accent2 = new Color32(120, 190, 255, 255),
                        On = new Color32(45, 123, 246, 255), Off = new Color32(120, 128, 140, 255),
                        Text = new Color32(245, 247, 250, 255), Dim = new Color32(150, 160, 174, 255),
                        Card = new Color32(255, 255, 255, 16), Dock = new Color32(0, 0, 0, 170)
                    };
                case 2: // Navigator (current): dark grey, Meta blue, left rail
                    return new Palette
                    {
                        Bg = new Color32(22, 24, 29, 244), Edge = new Color32(255, 255, 255, 26),
                        Accent = new Color32(24, 119, 242, 255), Accent2 = new Color32(120, 180, 255, 255),
                        On = new Color32(24, 119, 242, 255), Off = new Color32(110, 116, 126, 255),
                        Text = new Color32(246, 247, 249, 255), Dim = new Color32(166, 171, 180, 255),
                        Card = new Color32(255, 255, 255, 20), Dock = new Color32(255, 255, 255, 22)
                    };
                default: // Classic (2023 universal menu): frosted dark, pill dock
                    return new Palette
                    {
                        Bg = new Color32(16, 20, 28, 224), Edge = new Color32(255, 255, 255, 30),
                        Accent = new Color32(28, 127, 242, 255), Accent2 = new Color32(130, 196, 255, 255),
                        On = new Color32(28, 127, 242, 255), Off = new Color32(118, 126, 138, 255),
                        Text = new Color32(242, 244, 248, 255), Dim = new Color32(174, 182, 194, 255),
                        Card = new Color32(255, 255, 255, 16), Dock = new Color32(26, 32, 42, 220)
                    };
            }
        }

        private List<CascadePage> Pages()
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
                catch (Exception exception) { Plugin.Log?.LogWarning("Oculus pages: " + exception.Message); }
                _pagesAt = Time.unscaledTime;
                _linesKey = null;
            }
            return _pages;
        }

        private CascadePage CurrentPage()
        {
            return PageLines.TabPage(Pages(), _tab);
        }

        /// <summary>Sub-tabs: the page's own, exactly as in Dear ImGui (Settings starts with WAVE).</summary>
        private List<string> SubTabs()
        {
            if (_tab == SearchTab || _tab == ProfileTab) return new List<string>();
            List<string> groups = PageLines.Groups(CurrentPage());
            if (_tab == SettingsTab) groups.Insert(0, OculusSubTab);
            return groups;
        }

        private void BuildEntries(List<string> subTabs)
        {
            _entries.Clear();
            _image = null;
            _imageDrag = null;
            if (_tab == ProfileTab)
            {
                BuildProfile();
                return;
            }
            if (_tab == SearchTab)
            {
                BuildSearch();
                return;
            }
            string group = subTabs.Count > 0 ? subTabs[Mathf.Clamp(_sub, 0, subTabs.Count - 1)] : null;
            if (_tab == SettingsTab && group == OculusSubTab)
            {
                BuildSettings();
                return;
            }
            if (_tab == RoomTab) BuildRoom();

            CascadePage page = CurrentPage();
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

        // --- Profile -----------------------------------------------------
        private int _colorPreset;
        private static readonly string[] ColorNames = { "RED", "ORANGE", "YELLOW", "GREEN", "CYAN", "BLUE", "PURPLE", "PINK", "WHITE", "BLACK" };
        private static readonly Color[] ColorValues =
        {
            new Color(0.90f, 0.15f, 0.15f), new Color(1f, 0.55f, 0.10f), new Color(1f, 0.85f, 0.15f),
            new Color(0.25f, 0.80f, 0.30f), new Color(0.20f, 0.85f, 0.95f), new Color(0.15f, 0.45f, 0.95f),
            new Color(0.60f, 0.30f, 0.95f), new Color(1f, 0.45f, 0.75f), Color.white, new Color(0.05f, 0.05f, 0.05f)
        };

        /// <summary>PROFILE tab: your rig, name, colour and the session (time, room, players).</summary>
        private void BuildProfile()
        {
            EspPreview.Target = 0;                 // film you
            _image = () => EspPreview.Texture;     // shown beside the menu, drag to turn
            _imageDrag = EspPreview.DragTurn;

            string name = Photon.Pun.PhotonNetwork.LocalPlayer != null && !string.IsNullOrEmpty(Photon.Pun.PhotonNetwork.LocalPlayer.NickName)
                ? Photon.Pun.PhotonNetwork.LocalPlayer.NickName
                : (VRRig.LocalRig != null && !string.IsNullOrEmpty(VRRig.LocalRig.playerNameVisible) ? VRRig.LocalRig.playerNameVisible : "YOU");
            _entries.Add(new Entry { Label = "NAME", Tag = name, TagKind = 3 });

            Color c = VRRig.LocalRig != null ? VRRig.LocalRig.playerColor : Color.gray;
            _entries.Add(new Entry { Header = true, Label = "Color" });
            _entries.Add(new Entry
            {
                Label = "PRESET", Tag = ColorNames[Mathf.Clamp(_colorPreset, 0, ColorNames.Length - 1)], TagKind = 3,
                Dec = () => CyclePreset(-1), Inc = () => CyclePreset(1), Click = () => CyclePreset(1)
            });
            _entries.Add(ColorChannel("RED", 0, c));
            _entries.Add(ColorChannel("GREEN", 1, c));
            _entries.Add(ColorChannel("BLUE", 2, c));

            _entries.Add(new Entry { Header = true, Label = "Session" });
            System.DateTime now = System.DateTime.Now;
            _entries.Add(new Entry { Label = "TIME", Tag = now.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture), TagKind = 3 });
            _entries.Add(new Entry { Label = "DATE", Tag = now.ToString("ddd MMM d", System.Globalization.CultureInfo.InvariantCulture).ToUpperInvariant(), TagKind = 3 });
            NetworkSystem net = NetworkSystem.Instance;
            bool inRoom = net != null && net.InRoom;
            _entries.Add(new Entry { Label = "ROOM", Tag = inRoom ? FunActions.RoomName() : "NOT IN A ROOM", TagKind = 3 });
            int players = net != null ? net.RoomPlayerCount : 1;
            int max = Photon.Pun.PhotonNetwork.CurrentRoom != null ? Photon.Pun.PhotonNetwork.CurrentRoom.MaxPlayers : 0;
            _entries.Add(new Entry { Label = "PLAYERS", Tag = inRoom ? (max > 0 ? players + "/" + max : players.ToString()) : "-", TagKind = 3 });
            _entries.Add(new Entry { Label = "FPS", Tag = Mathf.RoundToInt(1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime)).ToString(), TagKind = 3 });
        }

        private Entry ColorChannel(string label, int ch, Color c)
        {
            int pct = Mathf.RoundToInt((ch == 0 ? c.r : ch == 1 ? c.g : c.b) * 100f);
            return new Entry
            {
                Label = label, Tag = pct + "%", TagKind = 3,
                Dec = () => NudgeColor(ch, -0.05f), Inc = () => NudgeColor(ch, 0.05f), Click = () => NudgeColor(ch, 0.05f)
            };
        }

        private void NudgeColor(int ch, float d)
        {
            Color c = VRRig.LocalRig != null ? VRRig.LocalRig.playerColor : Color.gray;
            float r = c.r, g = c.g, b = c.b;
            if (ch == 0) r = Mathf.Clamp01(r + d);
            else if (ch == 1) g = Mathf.Clamp01(g + d);
            else b = Mathf.Clamp01(b + d);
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
            try
            {
                if (GorillaNetworking.GorillaComputer.instance != null)
                    GorillaNetworking.GorillaComputer.instance.UpdateColor(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b));
            }
            catch (Exception e) { Plugin.Log?.LogWarning("Oculus profile colour: " + e.Message); }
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
                _imageQuad = new GameObject("CascadeOculusImage");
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

        /// <summary>Settings → OCULUS: options of this menu style itself.</summary>
        private void BuildSettings()
        {
            string[] eras = { "[OLD 2019]", "[UNIVERSAL 2023]", "[NAVIGATOR]" };
            _entries.Add(new Entry
            {
                Label = "OCULUS LOOK",
                Tag = eras[Era],
                TagKind = 3,
                Dec = () => { _config.OculusEra.Value = (Era + 2) % 3; _placed = false; _hasSmooth = false; },
                Inc = () => { _config.OculusEra.Value = (Era + 1) % 3; _placed = false; _hasSmooth = false; },
                Click = () => { _config.OculusEra.Value = (Era + 1) % 3; _placed = false; _hasSmooth = false; }
            });
            _entries.Add(new Entry { Label = "SWITCH TO MACOS WINDOW", Click = () => _menu.SetMenuStyle(0) });
            _entries.Add(new Entry { Label = "SWITCH TO WAVE", Click = () => _menu.SetMenuStyle(3) });
            _entries.Add(new Entry { Label = "SWITCH TO DEAR IMGUI", Click = () => _menu.SetMenuStyle(2) });
            _entries.Add(new Entry
            {
                Label = "POINTER HAND",
                Tag = _config.OculusPointer.Value == 0 ? "[LEFT]" : "[RIGHT]",
                TagKind = 3,
                Click = () =>
                {
                    _config.OculusPointer.Value = _config.OculusPointer.Value == 0 ? 1 : 0;
                    _hasSmooth = false;
                }
            });
            _entries.Add(new Entry
            {
                Label = "SIZE",
                Tag = _config.OculusSize.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "M",
                TagKind = 3,
                Dec = () => _config.OculusSize.Value = Mathf.Max(0.4f, _config.OculusSize.Value - 0.1f),
                Inc = () => _config.OculusSize.Value = Mathf.Min(1.8f, _config.OculusSize.Value + 0.1f),
                Click = () => _config.OculusSize.Value = Mathf.Min(1.8f, _config.OculusSize.Value + 0.1f)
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
               .Append('|').Append(Era).Append('|').Append(System.DateTime.Now.Minute).Append('|').Append(_query)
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
            Palette t = Theme();
            int era = Era;
            bool bottomDock = era != 2;   // Old & Classic dock at the bottom; Navigator uses a left rail.

            // Rounded background panel + edge, with a soft top sheen on the glass eras.
            int pr = era == 2 ? 26 : 34;
            px.FillRound(16, 16, TexW - 32, TexH - 32, pr, t.Bg);
            px.RoundOutline(16, 16, TexW - 32, TexH - 32, pr, 2, t.Edge);
            if (era != 2) px.VGradient(18, 18, TexW - 36, 90, new Color32(255, 255, 255, 14), new Color32(255, 255, 255, 0));

            // Header: era-accurate wordmark + a top clock / player count.
            string[] brand = { "OCULUS", "META QUEST", "META" };
            int titleW = px.Text(brand[era], Margin, 34, 6, t.Text);
            px.Text(EraNames[era], Margin + titleW + 16, 40, 3, t.Accent, t.Accent2);
            System.DateTime clockNow = System.DateTime.Now;
            NetworkSystem hdrNet = NetworkSystem.Instance;
            string status = clockNow.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture) + "   "
                + (hdrNet != null && hdrNet.InRoom ? hdrNet.RoomPlayerCount + "P" : "SOLO");
            int sw = WavePixels.TextWidth(status, 3);
            px.Text(status, (TexW - sw) / 2, 40, 3, t.Dim);

            // Close (round).
            const int closeId = 9000;
            int cd = 46, ccx = TexW - Margin - cd, ccy = 26;
            bool closeHover = _hover == closeId;
            px.FillCircle(ccx + cd / 2f, ccy + cd / 2f, cd / 2f, closeHover ? (Color32)Red : t.Card);
            int xw = WavePixels.TextWidth("X", 3);
            px.Text("X", ccx + (cd - xw) / 2, ccy + (cd - 21) / 2, 3, closeHover ? (Color32)White : t.Dim);
            _hits.Add(new Hit { Box = new RectInt(ccx - 6, ccy - 6, cd + 12, cd + 12), Id = closeId, Click = () => SetOpen(false) });

            // Disconnect pill when in a room.
            NetworkSystem net = NetworkSystem.Instance;
            if (net != null && net.InRoom)
            {
                const int leaveId = 9001;
                string leave = "DISCONNECT";
                int lw = WavePixels.TextWidth(leave, 3), pw = lw + 36, ph = 40;
                int lx = ccx - 20 - pw, ly = ccy + 2;
                bool lh = _hover == leaveId;
                px.FillRound(lx, ly, pw, ph, ph / 2, lh ? (Color32)Red : new Color32(Red.r, Red.g, Red.b, 70));
                px.Text(leave, lx + 18, ly + (ph - 21) / 2, 3, White);
                _hits.Add(new Hit { Box = new RectInt(lx, ly, pw, ph), Id = leaveId, Click = () => net.ReturnToSinglePlayer() });
            }

            // Content region + tabs.
            int contentTop = 118, rx, right, contentBottom;
            if (bottomDock)
            {
                rx = Margin + 6;
                right = TexW - Margin - 6;
                contentBottom = TexH - 118;
                DrawDock(px, t);
            }
            else
            {
                int railW = 248;
                DrawRail(px, t, Margin, contentTop, railW, TexH - contentTop - 36);
                rx = Margin + railW + 28;
                right = TexW - Margin - 6;
                contentBottom = TexH - 50;
            }

            int top = contentTop;
            if (_tab == SearchTab) top = DrawKeyboard(px, rx, right, top);
            if (subTabs.Count > 1) top = DrawSubTabs(px, t, subTabs, rx, right, top);

            int footer = contentBottom - 2;
            int perPage = Mathf.Max(1, (footer - top) / RowStep);
            int pages = Mathf.Max(1, (_entries.Count + perPage - 1) / perPage);
            _page = ((_page % pages) + pages) % pages;
            int first = _page * perPage;
            if (_entries.Count == 0) px.Text("NOTHING HERE", rx, top + 6, RowScale, t.Dim);
            for (int i = 0; i < perPage && first + i < _entries.Count; i++)
            {
                Entry entry = _entries[first + i];
                int id = 1000 + first + i;
                int ry = top + i * RowStep;
                if (entry.Header)
                {
                    px.Text(WavePixels.Fit("- " + (entry.Label ?? string.Empty).ToUpperInvariant() + " -", 3, right - rx), rx, ry + 8, 3, t.Accent, t.Accent2);
                    continue;
                }
                DrawRow(px, t, entry, id, first + i, rx, right, ry);
            }

            if (pages > 1) DrawPages(px, t, pages, rx, right, footer);
            px.Upload();
        }

        /// <summary>Old / Classic eras: tab pills in a taskbar-style dock at the bottom.</summary>
        private void DrawDock(WavePixels px, Palette t)
        {
            int bandH = 96, bandY = TexH - bandH - 8, bandX = Margin, bandW = TexW - Margin * 2;
            int dockR = Era == 0 ? 16 : Mathf.Min(40, bandH / 2);
            px.FillRound(bandX, bandY, bandW, bandH, dockR, t.Dock);
            px.RoundOutline(bandX, bandY, bandW, bandH, dockR, 2, t.Edge);

            int n = TabNames.Length, sc = 3, pad = 18, gap = 10, ph = 34;
            int[] w = new int[n];
            for (int i = 0; i < n; i++) w[i] = WavePixels.TextWidth(TabNames[i], sc) + pad * 2;

            int avail = bandW - 40;
            var rows = new List<List<int>>();
            var cur = new List<int>();
            int used = 0;
            for (int i = 0; i < n; i++)
            {
                if (cur.Count > 0 && used + gap + w[i] > avail) { rows.Add(cur); cur = new List<int>(); used = 0; }
                if (cur.Count > 0) used += gap;
                used += w[i];
                cur.Add(i);
            }
            if (cur.Count > 0) rows.Add(cur);

            int totalH = rows.Count * ph + (rows.Count - 1) * gap;
            int y0 = bandY + (bandH - totalH) / 2;
            for (int r = 0; r < rows.Count; r++)
            {
                List<int> row = rows[r];
                int rw = 0;
                for (int k = 0; k < row.Count; k++) { if (k > 0) rw += gap; rw += w[row[k]]; }
                int x = bandX + (bandW - rw) / 2, y = y0 + r * (ph + gap);
                for (int k = 0; k < row.Count; k++)
                {
                    int i = row[k], id = 100 + i, tab = i;
                    bool sel = _tab == i, hv = _hover == id;
                    if (sel) px.FillRound(x, y, w[i], ph, ph / 2, t.Accent);
                    else if (hv) px.FillRound(x, y, w[i], ph, ph / 2, t.Card);
                    int tw = WavePixels.TextWidth(TabNames[i], sc);
                    px.Text(TabNames[i], x + (w[i] - tw) / 2, y + (ph - 21) / 2, sc, sel ? (Color32)White : (hv ? t.Text : t.Dim));
                    _hits.Add(new Hit { Box = new RectInt(x, y, w[i], ph), Id = id, Click = () => { if (_tab != tab) { _tab = tab; _sub = 0; _subFirst = 0; _page = 0; } } });
                    x += w[i] + gap;
                }
            }
        }

        /// <summary>Navigator era: a vertical nav rail down the left.</summary>
        private void DrawRail(WavePixels px, Palette t, int x, int y, int w, int h)
        {
            px.FillRound(x, y, w, h, 20, new Color32(255, 255, 255, 10));
            int n = TabNames.Length;
            int item = Mathf.Min(46, (h - 12) / Mathf.Max(1, n));
            int sc = item >= 40 ? 3 : 2;
            int iy = y + 8;
            for (int i = 0; i < n; i++)
            {
                int id = 100 + i, tab = i;
                bool sel = _tab == i, hv = _hover == id;
                if (sel) { px.FillRound(x + 6, iy, w - 12, item - 6, 10, t.Card); px.FillRound(x + 6, iy, 6, item - 6, 3, t.Accent); }
                else if (hv) px.FillRound(x + 6, iy, w - 12, item - 6, 10, new Color32(255, 255, 255, 12));
                px.Text(WavePixels.Fit(TabNames[i], sc, w - 40), x + 22, iy + (item - 6 - 7 * sc) / 2, sc, sel ? t.Text : (hv ? t.Text : t.Dim));
                _hits.Add(new Hit { Box = new RectInt(x, iy, w, item), Id = id, Click = () => { if (_tab != tab) { _tab = tab; _sub = 0; _subFirst = 0; _page = 0; } } });
                iy += item;
            }
        }

        /// <summary>Sub-tab chips (pills), windowed with arrows.</summary>
        private int DrawSubTabs(WavePixels px, Palette t, List<string> subTabs, int rx, int right, int top)
        {
            const int prevSubId = 290, nextSubId = 291;
            int sc = 3, ph = 34, padp = 16, gap = 10;
            int arrowW = WavePixels.TextWidth("<", sc) + 24;
            int n = subTabs.Count;
            int[] w = new int[n];
            string[] tx = new string[n];
            for (int i = 0; i < n; i++) { tx[i] = PageLines.Clean(subTabs[i]).ToUpperInvariant(); w[i] = WavePixels.TextWidth(tx[i], sc) + padp * 2; }

            int room = right - rx - arrowW * 2;
            if (_subFirst > _sub) _subFirst = _sub;
            while (true)
            {
                int u = 0, last = _subFirst - 1;
                for (int i = _subFirst; i < n; i++) { if (u + w[i] > room && i > _subFirst) break; u += w[i] + gap; last = i; }
                if (_sub <= last || _subFirst >= _sub) break;
                _subFirst++;
            }
            _subFirst = Mathf.Clamp(_subFirst, 0, n - 1);

            int sx = rx;
            if (_subFirst > 0)
            {
                px.Text("<", sx, top + (ph - 21) / 2, sc, _hover == prevSubId ? t.Accent2 : t.Text);
                _hits.Add(new Hit { Box = new RectInt(sx - 8, top, arrowW, ph), Id = prevSubId, Click = () => { _sub = Mathf.Max(0, _sub - 1); _page = 0; } });
            }
            sx += arrowW;
            int shownLast = _subFirst;
            for (int i = _subFirst; i < n; i++)
            {
                if (sx + w[i] > right - arrowW && i > _subFirst) break;
                int id = 200 + i, sub = i;
                bool sel = i == _sub, hv = _hover == id;
                if (sel) px.FillRound(sx, top, w[i], ph, ph / 2, t.Accent);
                else if (hv) px.FillRound(sx, top, w[i], ph, ph / 2, t.Card);
                int tw = WavePixels.TextWidth(tx[i], sc);
                px.Text(tx[i], sx + (w[i] - tw) / 2, top + (ph - 21) / 2, sc, sel ? (Color32)White : (hv ? t.Text : t.Dim));
                _hits.Add(new Hit { Box = new RectInt(sx, top, w[i], ph), Id = id, Click = () => { _sub = sub; _page = 0; } });
                sx += w[i] + gap;
                shownLast = i;
            }
            if (shownLast < n - 1)
            {
                int ax = right - arrowW + 12;
                px.Text(">", ax, top + (ph - 21) / 2, sc, _hover == nextSubId ? t.Accent2 : t.Text);
                _hits.Add(new Hit { Box = new RectInt(ax - 8, top, arrowW, ph), Id = nextSubId, Click = () => { _sub = Mathf.Min(n - 1, _sub + 1); _page = 0; } });
            }
            return top + ph + 14;
        }

        /// <summary>One mod/setting row: label with an ON/OFF pill, a stepper, or a value tag.</summary>
        private void DrawRow(WavePixels px, Palette t, Entry entry, int id, int index, int rx, int right, int ry)
        {
            int rowH = 7 * RowScale + 10;
            bool stepper = entry.Dec != null && entry.Inc != null;
            bool clickable = entry.Click != null || stepper;
            bool hovered = _hover == id && entry.Click != null;
            if (hovered || _flash == id)
                px.FillRound(rx - 10, ry - 6, right - rx + 20, rowH, 10, _flash == id ? t.Accent : t.Card);

            string tagText = string.IsNullOrEmpty(entry.Tag) ? string.Empty : entry.Tag.ToUpperInvariant().Trim('[', ']');
            int x = rx + (hovered ? 8 : 0);

            if (stepper)
            {
                int arrow = WavePixels.TextWidth("<", RowScale);
                int vw = WavePixels.TextWidth(tagText, RowScale), gap = 5 * RowScale;
                int totalW = arrow + gap + vw + gap + arrow, sxp = right - totalW;
                int decId = 50000 + index, incId = 60000 + index;
                px.Text("<", sxp, ry, RowScale, _hover == decId ? t.Accent2 : t.Text);
                _hits.Add(new Hit { Box = new RectInt(sxp - 8, ry - 6, arrow + 18, RowStep), Id = decId, Click = entry.Dec });
                px.Text(tagText, sxp + arrow + gap, ry, RowScale, t.Accent2);
                int ix = sxp + arrow + gap + vw + gap;
                px.Text(">", ix, ry, RowScale, _hover == incId ? t.Accent2 : t.Text);
                _hits.Add(new Hit { Box = new RectInt(ix - 8, ry - 6, arrow + 18, RowStep), Id = incId, Click = entry.Inc });
                string label = WavePixels.Fit((entry.Label ?? string.Empty).ToUpperInvariant(), RowScale, sxp - x - 16);
                int w = px.Text(label, x, ry, RowScale, t.Text);
                if (entry.Click != null)
                    _hits.Add(new Hit { Box = new RectInt(rx - 10, ry - 6, Mathf.Max(40, x + w + 6 - (rx - 10)), RowStep), Id = id, Click = entry.Click });
                return;
            }

            if (entry.TagKind == 1 || entry.TagKind == 2)
            {
                string lbl = entry.TagKind == 1 ? "ON" : "OFF";
                int tw = WavePixels.TextWidth(lbl, 3), pw = tw + 28, ph = 30;
                int pxp = right - pw, pyp = ry + (7 * RowScale - ph) / 2 + 2;
                px.FillRound(pxp, pyp, pw, ph, ph / 2, entry.TagKind == 1 ? t.On : t.Off);
                px.Text(lbl, pxp + (pw - tw) / 2, pyp + (ph - 21) / 2, 3, White);
                string label = WavePixels.Fit((entry.Label ?? string.Empty).ToUpperInvariant(), RowScale, pxp - x - 16);
                px.Text(label, x, ry, RowScale, clickable ? t.Text : t.Dim);
                if (entry.Click != null)
                    _hits.Add(new Hit { Box = new RectInt(rx - 10, ry - 6, right - rx + 20, RowStep), Id = id, Click = entry.Click });
                return;
            }

            int tagW = tagText.Length == 0 ? 0 : WavePixels.TextWidth(tagText, RowScale);
            tagW = Mathf.Min(tagW, (right - x) / 2);
            string lab = WavePixels.Fit((entry.Label ?? string.Empty).ToUpperInvariant(), RowScale, right - x - tagW - 16);
            int ww = px.Text(lab, x, ry, RowScale, clickable ? t.Text : t.Dim);
            if (tagText.Length > 0)
            {
                string tag = WavePixels.Fit(tagText, RowScale, right - x - ww - 16);
                int tgw = WavePixels.TextWidth(tag, RowScale);
                px.Text(tag, right - tgw, ry, RowScale, t.Accent2);
            }
            if (entry.Click != null)
                _hits.Add(new Hit { Box = new RectInt(rx - 10, ry - 6, right - rx + 20, RowStep), Id = id, Click = entry.Click });
        }

        /// <summary>Page prev/next controls.</summary>
        private void DrawPages(WavePixels px, Palette t, int pages, int rx, int right, int footer)
        {
            const int prevId = 300, nextId = 301;
            string count = (_page + 1) + "/" + pages;
            int countW = WavePixels.TextWidth(count, 3);
            int prevW = WavePixels.TextWidth("< PREV", 3), nextW = WavePixels.TextWidth("NEXT >", 3);
            int y = footer + 12;
            px.Text("< PREV", rx, y, 3, _hover == prevId ? t.Accent2 : t.Text);
            _hits.Add(new Hit { Box = new RectInt(rx - 10, footer, prevW + 20, 44), Id = prevId, Click = () => _page-- });
            int cxp = rx + prevW + 36;
            px.Text(count, cxp, y, 3, t.Dim);
            int nx = cxp + countW + 36;
            px.Text("NEXT >", nx, y, 3, _hover == nextId ? t.Accent2 : t.Text);
            _hits.Add(new Hit { Box = new RectInt(nx - 10, footer, nextW + 20, 44), Id = nextId, Click = () => _page++ });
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
            _panel = new GameObject("CascadeOculusMenu");
            if (Plugin.Root != null) _panel.transform.SetParent(Plugin.Root.transform, false);
            _panel.AddComponent<MeshFilter>();
            var renderer = _panel.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _material = new Material(Shader.Find("UI/Default")) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3100 };
            _material.mainTexture = _pixels.Texture;
            renderer.sharedMaterial = _material;
            _mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "Cascade Oculus" };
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
            if (_dot != null) Destroy(_dot.gameObject);
            if (_imageMaterial != null) Destroy(_imageMaterial);
        }
    }
}
