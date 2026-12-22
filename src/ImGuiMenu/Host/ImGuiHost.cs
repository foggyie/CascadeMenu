using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using UnityEngine.InputSystem;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Runs the Dear ImGui menu: context, fonts, style, input and output.
    ///
    /// Output modes:
    ///  - Screen (PC): ImGui renders at the window's resolution and is drawn
    ///    over the game in OnGUI. The mouse clicks it directly.
    ///  - World (VR): ImGui renders into a 1400×900 texture shown on a floating
    ///    panel in front of you. Point the right controller (laser) and pull
    ///    the trigger to click; the right stick scrolls. On PC in world mode
    ///    the mouse ray works too.
    /// </summary>
    internal sealed partial class ImGuiHost : MonoBehaviour, IImGuiMenu
    {
        // The big VR panel is 1400 x 900; compact is about the PC window's size,
        // on a panel shrunk by the same amount so text stays the same size.
        private const int FullWorldWidth = 1400;
        private int WorldWidth { get { return Compact ? 900 : FullWorldWidth; } }
        private int WorldHeight { get { return Compact ? 600 : 900; } }
        private bool Compact { get { return _config != null && _config.ImGuiVrCompact.Value; } }
        private float CompactFactor { get { return (float)WorldWidth / FullWorldWidth; } }
        private const float PanelWidthMeters = 1.0f;

        private NonsenseMenuBehaviour _menu;
        private MenuConfig _config;
        private IntPtr _context;
        private ImGuiRenderer _renderer;
        private ImGuiNonsenseView _view;
        private bool _open;
        private bool _ok;

        // Fonts
        private float _fontScale = -1f;
        private int _fontChoice = -1;
        private IntPtr _glyphRanges;
        private IntPtr _symbolRanges;
        internal ImFontPtr FontBody;
        internal ImFontPtr FontBold;
        internal ImFontPtr FontTitle;
        internal ImFontPtr HudFont;
        internal ImFontPtr HudFontBold;
        private int _hudFontKey = -1;

        private int HudFontKey()
        {
            if (_config == null) return 0;
            return _config.ImGuiHudFont.Value * 10 + _config.ImGuiHudSize.Value;
        }

        // Input
        private readonly Queue<char> _chars = new Queue<char>();
        private Keyboard _hookedKeyboard;
        private bool _cursorSaved;
        private CursorLockMode _savedLock;
        private bool _savedVisible;

        // World panel
        private GameObject _panel;
        private Material _panelMaterial;
        private Mesh _panelMesh;
        private bool _panelFlipped;
        // Held-on-wrist mount: the panel's pose in the wrist hand's local space.
        private Vector3 _wristLocalPosition;
        private Quaternion _wristLocalRotation = Quaternion.identity;
        private bool _hasWristPose;
        private LineRenderer _laser;
        private bool _worldMode;

        // VR pointer state
        private bool _hasSmooth;
        private bool _shownVrHint;
        private float _liveSize = -1f;

        // Cursor tug-of-war detection (see KeepCursorFree).
        private bool _virtualCursor;
        private Vector2 _virtualPos;
        private float _relockWindowStart;
        private int _relocks;
        private Vector3 _smoothOrigin;
        private Vector3 _smoothDirection;
        private bool _grabbing;

        // VR resize grip (bottom-right corner): point, hold the trigger, drag.
        private const float MinPanelSize = 0.25f;
        private const float GripPixels = 56f;
        private bool _resizing;
        private Vector3 _resizeAnchor;   // top-left corner, stays put while resizing
        private bool _gripHover;
        private Vector3 _grabPosition;
        private Quaternion _grabRotation;
        private bool _wasPressed;
        // Steady Aim: shake filter and the double press guard.
        private readonly SteadyAim.Aim _steadyAim = new SteadyAim.Aim();
        private float _steadyLastPress = -10f;
        private bool _guardBlock;
        private bool _pressLocked;

        // VR scrolling: drag with the trigger (1:1 + fling) and the stick, in panel pixels.
        private const float DragScrollSpeed = 1.15f;
        private bool _gestureScroll;
        private float _gestureY;
        private float _scrollVelocity;
        private float _pendingScroll;
        private int _hideFrames;

        /// <summary>Pixels the VR pointer / stick scrolled this frame (read once by the hovered pane).</summary>
        internal float TakeScroll()
        {
            float value = _pendingScroll;
            _pendingScroll = 0f;
            return value;
        }

        /// <summary>A trigger-drag scroll is going on (drag-scroll in the view stays out of it).</summary>
        internal bool GestureScrolling
        {
            get { return _gestureScroll; }
        }
        private Vector2 _pressPixel;

        internal bool Ok
        {
            get { return _ok; }
        }

        public bool IsOpen
        {
            get { return _open; }
        }

        public bool WantsKeyboard
        {
            get
            {
                // Read from our last frame. Never switch ImGui's current context
                // here: cimgui is shared with other mods (Veil), and switching it
                // in the middle of their frame broke their windows (EndChild assert).
                return _ok && _open && _wantsText;
            }
        }

        internal MenuConfig Config
        {
            get { return _config; }
        }

        internal IntPtr TextureId(Texture texture)
        {
            return _renderer != null ? _renderer.TextureId(texture) : IntPtr.Zero;
        }

        internal bool WorldMode
        {
            get { return _worldMode; }
        }

        internal bool Initialize(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            _menu = menu;
            _config = config;
            IntPtr previous = ImGui.GetCurrentContext();
            try
            {
                _context = ImGui.CreateContext();
                ImGui.SetCurrentContext(_context);
                ImGuiIOPtr io = ImGui.GetIO();
                unsafe
                {
                    io.NativePtr->IniFilename = null; // no imgui.ini next to the game exe
                    io.NativePtr->LogFilename = null;
                }
                // Never assert inside the game: recover from unbalanced Push/Pop and log instead.
                // ImGui requires at least one reporting channel to stay on (with all three off
                // it asserts in NewFrame), so errors go to ImGui's internal debug log, which is silent.
                io.ConfigErrorRecovery = true;
                io.ConfigErrorRecoveryEnableAssert = false;
                io.ConfigErrorRecoveryEnableDebugLog = false; // the log prints to the console every time: slow
                io.ConfigErrorRecoveryEnableTooltip = true;   // ImGui needs one channel on; a small tooltip is cheap
                io.ConfigDebugHighlightIdConflicts = false;   // its hover-time check ran every frame on hovered items
                io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;
                io.ConfigFlags |= ImGuiConfigFlags.NoMouseCursorChange;
                // Move by the title bar only, so dragging empty space scrolls the page instead.
                io.ConfigWindowsMoveFromTitleBarOnly = true;

                _renderer = new ImGuiRenderer();
                if (!_renderer.Ok) return false;
                BuildFonts(io, Mathf.Clamp(config.ImGuiScale.Value, 0.7f, 1.8f));
                _renderer.DetectFlip();

                _view = new ImGuiNonsenseView(this, menu, config);
                _ok = true;
                Plugin.Log?.LogInfo("Dear ImGui menu started.");
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Dear ImGui init failed: " + exception);
                _ok = false;
            }
            finally
            {
                ImGui.SetCurrentContext(previous); // give other mods their context back
            }
            return _ok;
        }

        // -----------------------------------------------------------------
        // IImGuiMenu
        // -----------------------------------------------------------------
        public void SetOpen(bool open)
        {
            if (!_ok || open == _open) return;
            _open = open;
            _grabbing = false;
            _virtualCursor = false;
            _relocks = 0;
            _hasSmooth = false;
            _wasPressed = false;
            _pressLocked = false;
            if (open)
            {
                _view.OnOpened();
                _view.RebuildNow();
                _worldMode = WantWorld();
                if (_worldMode)
                {
                    PlacePanel();
                    if (!_shownVrHint)
                    {
                        _shownVrHint = true;
                        _view.Toast("VR controls", "Trigger: click   ·   Grip: grab and move the panel   ·   Stick: scroll   ·   Bottom right: Floating / Wrist");
                    }
                }
                else UnlockCursor();
            }
            else
            {
                RestoreCursor();
                if (_panel != null) _panel.SetActive(false);
                if (_laser != null) _laser.enabled = false;
                _view.CloseKeyboard();
                HideKeyboard();
                _view.SaveLastPage();
            }
        }

        public void ShowPage(NonsensePage page)
        {
            if (_ok) _view.ShowPage(page);
        }

        public void Navigate(string tag, string title)
        {
            if (_ok) _view.Navigate(tag, title);
        }

        public void Rebuild()
        {
            if (_ok) _view.Rebuild();
        }

        public void Back()
        {
            if (_ok) _view.Back();
        }

        public void Toast(string title, string message)
        {
            if (_ok) _view.Toast(title, message);
        }

        public void Confirm(string title, string message, string confirmText, Action onConfirm)
        {
            if (_ok) _view.Confirm(title, message, confirmText, onConfirm);
        }

        /// <summary>The ◎ button: back to the default spot, and forget the saved wrist spot.</summary>
        internal void RecenterAndForget()
        {
            if (_config != null) _config.ImGuiWristSpot.Value = string.Empty;
            Recenter();
        }

        public void Recenter()
        {
            _hasWristPose = false;
            if (_ok && _worldMode) PlacePanel();
        }

        // -----------------------------------------------------------------
        // Frame
        // -----------------------------------------------------------------
        private void LateUpdate()
        {
            if (!_ok) return;
            // cimgui is shared with other mods: leave their current context as we found it.
            IntPtr previous = ImGui.GetCurrentContext();
            try
            {
                Frame();
            }
            finally
            {
                ImGui.SetCurrentContext(previous);
            }
        }

        private bool _wantsText;
        private float _nextErrorReport;

        /// <summary>Errors always reach the game log (once every 5 s), even with Debug Log off.</summary>
        private void ReportError(string where, Exception exception)
        {
            if (Time.unscaledTime < _nextErrorReport) return;
            _nextErrorReport = Time.unscaledTime + 5f;
            Debug.LogWarning("[Nonsense] Dear ImGui " + where + " error: " + exception);
        }

        private void Frame()
        {
            OverlayMod.ImGuiMode = _config.UseImGuiHuds;

            // Fonts are one atlas shared by the menu and overlay contexts.
            ImGui.SetCurrentContext(_context);
            float scale = Mathf.Clamp(_config.ImGuiScale.Value, 0.7f, 1.8f);
            if (Mathf.Abs(scale - _fontScale) > 0.01f || EffectiveFont() != _fontChoice || HudFontKey() != _hudFontKey)
            {
                BuildFonts(ImGui.GetIO(), scale);
                if (_overlayRenderer != null) _overlayRenderer.ShareFontFrom(_renderer);
                if (_kbRenderer != null) _kbRenderer.ShareFontFrom(_renderer);
            }

            PadNav.ImGuiOpen = false;
            if (_open) MenuFrame();
            OverlayFrame();
        }

        private void MenuFrame()
        {
            HookKeyboard();
            ImGui.SetCurrentContext(_context);
            ImGuiIOPtr io = ImGui.GetIO();

            bool world = WantWorld();
            if (world != _worldMode)
            {
                _worldMode = world;
                if (world)
                {
                    RestoreCursor();
                    PlacePanel();
                }
                else
                {
                    if (_panel != null) _panel.SetActive(false);
                    if (_laser != null) _laser.enabled = false;
                    HideKeyboard();
                    UnlockCursor();
                }
            }

            // Mods like Lock Cursor (or desktop look/fly) can grab the mouse
            // while the menu is open, which made the menu unclickable. Keep it
            // free; their wish is remembered and restored when the menu closes.
            if (!world)
            {
                if (!_cursorSaved) UnlockCursor();
                KeepCursorFree();
            }

            int width = world ? WorldWidth : Mathf.Max(64, Screen.width);
            int height = world ? WorldHeight : Mathf.Max(64, Screen.height);
            io.DisplaySize = new NVec2(width, height);
            io.DisplayFramebufferScale = NVec2.One;
            io.DeltaTime = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            io.MouseDrawCursor = world || _virtualCursor || (_config != null && _config.ImGuiSoftCursor.Value);

            ImGuiStyleBuilder.Apply(_config);
            if (world)
            {
                KeyboardInput(); // first: a hand on the keyboard is not the menu's
                FeedWorldInput(io, width, height);
            }
            else FeedScreenInput(io, height);
            FeedKeyboard(io);
            PadNav.ImGuiOpen = !world;
            FeedGamepad(io, !world && PadNav.ImGuiGamepad);

            ImGui.NewFrame();
            try
            {
                _view.Draw(width, height);
                if (world) DrawResizeGrip(width, height);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Dear ImGui view error: " + exception);
                ReportError("menu", exception);
            }
            ImGui.Render();
            _wantsText = io.WantTextInput;

            // The X (or a menu-style change) may have closed us during Draw:
            // don't re-show the panel, or it would hang there frozen.
            if (!_open)
            {
                if (_panel != null) _panel.SetActive(false);
                if (_laser != null) _laser.enabled = false;
                _grabbing = false;
                HideKeyboard();
                return;
            }

            _renderer.Render(ImGui.GetDrawData(), width, height);
            if (world)
            {
                UpdatePanel();
                KeyboardRender();
            }
        }

        // -----------------------------------------------------------------
        // Overlay layer (ImGui notifications + HUDs)
        // -----------------------------------------------------------------
        private const int OverlayWorldWidth = 1600;
        private const int OverlayWorldHeight = 900;

        private IntPtr _overlayContext;
        private ImGuiRenderer _overlayRenderer;
        private ImGuiOverlayView _overlay;
        private bool _overlayOnScreen;
        private GameObject _overlayQuad;
        private Material _overlayMaterial;
        private Mesh _overlayMesh;
        private bool _overlayMeshFlipped;

        public bool OverlayToasts
        {
            get { return _ok && _config != null && _config.UseImGuiNotifications; }
        }

        public void Notify(string title, string message)
        {
            if (!_ok) return;
            EnsureOverlay();
            if (_overlay != null) _overlay.Toast(title, message);
        }

        private void EnsureOverlay()
        {
            if (_overlayContext != IntPtr.Zero) return;
            IntPtr previous = ImGui.GetCurrentContext();
            try
            {
                CreateOverlay();
            }
            finally
            {
                ImGui.SetCurrentContext(previous);
            }
        }

        private void CreateOverlay()
        {
            ImGui.SetCurrentContext(_context);
            ImFontAtlasPtr shared = ImGui.GetIO().Fonts;
            _overlayContext = ImGui.CreateContext(shared);
            ImGui.SetCurrentContext(_overlayContext);
            ImGuiIOPtr io = ImGui.GetIO();
            unsafe
            {
                io.NativePtr->IniFilename = null;
                io.NativePtr->LogFilename = null;
            }
            io.ConfigErrorRecovery = true;
            io.ConfigErrorRecoveryEnableAssert = false;
            io.ConfigErrorRecoveryEnableDebugLog = false; // the log prints to the console every time: slow
            io.ConfigErrorRecoveryEnableTooltip = true;   // ImGui needs one channel on; a small tooltip is cheap
            io.ConfigDebugHighlightIdConflicts = false;   // its hover-time check ran every frame on hovered items
            io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;
            io.ConfigFlags |= ImGuiConfigFlags.NoMouseCursorChange | ImGuiConfigFlags.NoMouse;

            _overlayRenderer = new ImGuiRenderer();
            _overlayRenderer.ShareFontFrom(_renderer);
            _overlay = new ImGuiOverlayView(this, _config);
            ImGui.SetCurrentContext(_context);
        }

        private void OverlayFrame()
        {
            bool wanted = _config.UseImGuiNotifications || _config.UseImGuiHuds;
            if (wanted) EnsureOverlay();
            if (!wanted || _overlay == null || !_overlay.HasContent || !_overlayRenderer.Ok)
            {
                _overlayOnScreen = false;
                if (_overlayQuad != null && _overlayQuad.activeSelf) _overlayQuad.SetActive(false);
                return;
            }

            bool vr = NonsenseMenuBehaviour.IsVrActive();
            int width = vr ? OverlayWorldWidth : Mathf.Max(64, Screen.width);
            int height = vr ? OverlayWorldHeight : Mathf.Max(64, Screen.height);

            ImGui.SetCurrentContext(_overlayContext);
            ImGuiIOPtr io = ImGui.GetIO();
            io.DisplaySize = new NVec2(width, height);
            io.DisplayFramebufferScale = NVec2.One;
            io.DeltaTime = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            ImGuiStyleBuilder.Apply(_config);
            ImGui.NewFrame();
            try
            {
                _overlay.Draw(width, height);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Dear ImGui overlay error: " + exception);
            }
            ImGui.Render();
            _overlayRenderer.Render(ImGui.GetDrawData(), width, height);
            ImGui.SetCurrentContext(_context);

            _overlayOnScreen = !vr;
            if (vr) UpdateOverlayQuad();
            else if (_overlayQuad != null && _overlayQuad.activeSelf) _overlayQuad.SetActive(false);
        }

        /// <summary>Head-locked quad in VR, sized to sit inside your view like the 3D HUDs.</summary>
        private void UpdateOverlayQuad()
        {
            Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
            if (camera == null) return;
            bool flipped = Flipped();
            if (_overlayQuad == null)
            {
                _overlayQuad = new GameObject("NonsenseImGuiOverlay");
                _overlayQuad.AddComponent<MeshFilter>();
                var mr = _overlayQuad.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                _overlayMaterial = new Material(Shader.Find("UI/Default")) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 4000 };
                // Draw over hands and nearby objects, like a real HUD.
                _overlayMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
                mr.sharedMaterial = _overlayMaterial;
                _overlayMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                _overlayQuad.GetComponent<MeshFilter>().sharedMesh = _overlayMesh;
                _overlayMeshFlipped = !flipped;
            }
            if (_overlayMeshFlipped != flipped)
            {
                _overlayMeshFlipped = flipped;
                FillQuad(_overlayMesh, flipped);
            }
            if (_overlayQuad.transform.parent != camera.transform) _overlayQuad.transform.SetParent(camera.transform, false);

            const float distance = 0.6f;
            float fov = Mathf.Clamp(camera.fieldOfView, 50f, 120f);
            float h = 2f * distance * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * 0.62f;
            _overlayQuad.transform.localPosition = new Vector3(0f, 0f, distance);
            _overlayQuad.transform.localRotation = Quaternion.identity;
            _overlayQuad.transform.localScale = new Vector3(h * OverlayWorldWidth / OverlayWorldHeight, h, 1f);
            if (_overlayMaterial.mainTexture != _overlayRenderer.Target) _overlayMaterial.mainTexture = _overlayRenderer.Target;
            if (!_overlayQuad.activeSelf) _overlayQuad.SetActive(true);
        }

        /// <summary>A unit quad whose top edge shows ImGui's top row.</summary>
        private static void FillQuad(Mesh mesh, bool flipped)
        {
            float top = flipped ? 0f : 1f;
            float bottom = 1f - top;
            mesh.Clear();
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, bottom), new Vector2(1f, bottom),
                new Vector2(1f, top), new Vector2(0f, top)
            };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
        }

        private void Awake()
        {
            // No GUILayout here: skips IMGUI's extra layout pass every frame.
            useGUILayout = false;
        }

        private void OnGUI()
        {
            if (!_ok) return;
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            GUI.depth = -10000;
            Rect uv = Flipped() ? new Rect(0f, 1f, 1f, -1f) : new Rect(0f, 0f, 1f, 1f);
            var screen = new Rect(0f, 0f, Screen.width, Screen.height);

            // Overlay (HUDs, notifications) under the menu.
            if (_overlayOnScreen && _overlayRenderer != null && _overlayRenderer.Target != null)
            {
                GUI.DrawTextureWithTexCoords(screen, _overlayRenderer.Target, uv, true);
            }
            if (_open && !_worldMode && _renderer.Target != null)
            {
                if (_cursorSaved) KeepCursorFree(); // last word, after everyone's Update/LateUpdate
                GUI.DrawTextureWithTexCoords(screen, _renderer.Target, uv, true);
            }
        }

        private bool Flipped()
        {
            int mode = _config != null ? _config.ImGuiFlip.Value : 0;
            if (mode == 1) return false;
            if (mode == 2) return true;
            return _renderer.Flipped;
        }

        private bool WantWorld()
        {
            int mode = _config != null ? _config.ImGuiDisplay.Value : 0;
            if (mode == 1) return false;
            if (mode == 2) return true;
            // Wrist mode only makes sense in VR; on a flat screen it stays on-screen.
            if (mode == 3 || mode == 4) return NonsenseMenuBehaviour.IsVrActive();
            return NonsenseMenuBehaviour.IsVrActive();
        }

        /// <summary>
        /// Display = "On your left wrist" (3) or "Held on left wrist" (4): the
        /// panel rides on the chosen wrist (VR only).
        /// </summary>
        private bool WristMode
        {
            get
            {
                if (_config == null) return false;
                int mode = _config.ImGuiDisplay.Value;
                return (mode == 3 || mode == 4) && NonsenseMenuBehaviour.IsVrActive() && WristHand != null;
            }
        }

        /// <summary>Settings → Dear ImGui → Wrist hand: true = the panel rides on the right wrist.</summary>
        private bool WristOnRight
        {
            get { return _config != null && _config.ImGuiWristHand.Value == 1; }
        }

        /// <summary>The hand the wrist panel rides on.</summary>
        private Transform WristHand
        {
            get
            {
                if (GorillaTagger.Instance == null) return null;
                return WristOnRight ? GorillaTagger.Instance.rightHandTransform : GorillaTagger.Instance.leftHandTransform;
            }
        }

        /// <summary>
        /// The hand that aims the laser and clicks: the right hand, unless the
        /// wrist panel is on the right wrist, then the left.
        /// </summary>
        private bool PointWithLeft
        {
            get { return WristMode && WristOnRight; }
        }

        /// <summary>Thumbstick of the pointing hand (scroll, push/pull and resize).</summary>
        private Vector2 PointerStick()
        {
            return PointWithLeft ? VrInput.LeftStick() : VrInput.RightStick();
        }

        /// <summary>Display = "Held on left wrist": locked to the hand's position and rotation.</summary>
        private bool HeldWristMode
        {
            get { return WristMode && _config.ImGuiDisplay.Value == 4; }
        }

        /// <summary>Panel width multiplier for the current mount (watch is small, held is medium).</summary>
        private float MountSizeFactor
        {
            get { return HeldWristMode ? 0.75f : WristMode ? 0.5f : 1f; }
        }

        // -----------------------------------------------------------------
        // Fonts
        // -----------------------------------------------------------------
        private unsafe void BuildFonts(ImGuiIOPtr io, float scale)
        {
            _fontScale = scale;
            ImFontAtlasPtr fonts = io.Fonts;
            fonts.Clear();

            if (_glyphRanges == IntPtr.Zero)
            {
                // Latin + Latin Extended + general punctuation (• — … ·) + arrows.
                _glyphRanges = Ranges(0x0020, 0x024F, 0x2000, 0x206F, 0x2190, 0x21FF, 0x20A0, 0x20CF);
                // Symbols merged from Segoe UI Symbol: shapes, misc symbols, dingbats (✓ ★ ⚡).
                _symbolRanges = Ranges(0x2190, 0x21FF, 0x2300, 0x23FF, 0x25A0, 0x27BF);
            }

            string dir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            _fontChoice = EffectiveFont();
            FontBody = new ImFontPtr(IntPtr.Zero);
            if (_fontChoice == 0)
            {
                // Classic Dear ImGui pixel font (ProggyClean), crisp at multiples of 13 px.
                float pixel = 13f * Mathf.Max(1f, Mathf.Round(scale * 1.5f * 2f) / 2f);
                FontBody = AddDefault(fonts, pixel, true);
                FontBold = FontBody;
                FontTitle = AddDefault(fonts, pixel * 1.5f, false);
            }
            else
            {
                // Inter = the Primordial / Astral / Neverlose font (Medium body, SemiBold labels, Bold titles),
                // Bahnschrift = close to Panorama's Stratum, Tahoma = GoldSrc VGUI. Bahnschrift and Tahoma
                // ship with Windows and are only read from the Fonts folder, never bundled.
                string regular, bold, title;
                FaceFiles(_fontChoice, dir, out regular, out bold, out title);
                float body = (_fontChoice == 2 || _fontChoice == 5 ? 15f : _fontChoice == 6 ? 14f : 16f) * scale;
                FontBody = AddFont(fonts, regular, body, true);
                FontBold = AddFont(fonts, bold, body, true);
                FontTitle = AddFont(fonts, title, body * 1.4f, false);
            }
            if (FontBody.NativePtr == null) FontBody = fonts.AddFontDefault();
            if (FontBold.NativePtr == null) FontBold = FontBody;
            if (FontTitle.NativePtr == null) FontTitle = FontBold;

            // HUD fonts: their own face and size (Settings → Dear ImGui → Overlays).
            _hudFontKey = HudFontKey();
            int hudFace = _config != null ? _config.ImGuiHudFont.Value : 0;
            int face = hudFace == 0 ? _fontChoice : hudFace - 1; // 0 pixel, 1 segoe, 2 consolas, 3 inter
            int size = _config != null ? Mathf.Clamp(_config.ImGuiHudSize.Value, 0, 2) : 1;
            HudFont = new ImFontPtr(IntPtr.Zero);
            HudFontBold = new ImFontPtr(IntPtr.Zero);
            if (face == 0)
            {
                float pixel = size == 0 ? 13f : size == 1 ? 16f : 19.5f;
                HudFont = AddDefault(fonts, pixel, true);
                HudFontBold = HudFont;
            }
            else
            {
                float body = size == 0 ? 14f : size == 1 ? 17f : 21f;
                string regular, bold, title;
                FaceFiles(face, dir, out regular, out bold, out title);
                HudFont = AddFont(fonts, regular, body, true);
                HudFontBold = AddFont(fonts, bold, body, true);
            }
            if (HudFont.NativePtr == null) HudFont = FontBody;
            if (HudFontBold.NativePtr == null) HudFontBold = HudFont;

            fonts.Build();
            _renderer.BuildFont(io);
        }

        /// <summary>
        /// The font in use: 0 pixel, 1 Segoe UI, 2 Consolas, 3 Inter, 4 Bahnschrift, 5 Tahoma, 6 Verdana.
        /// A skin always brings its own font, like the C++ menu it copies.
        /// </summary>
        private int EffectiveFont()
        {
            // Settings → Fonts → Menu font, when one is picked, changes Dear ImGui too
            // (100 + its index; the game pixel font maps to ImGui's own pixel font).
            int menuFont = NonsenseFonts.MenuIndex;
            if (menuFont > 0) return menuFont == NonsenseFonts.Names.Length - 1 ? 0 : MenuFontBase + menuFont;
            if (_config == null) return 1;
            // The Font setting wins when you picked one; "Match the skin" lets the skin choose.
            ImGuiSkin skin = ImGuiSkin.For(_config);
            if (skin != null && !_config.ImGuiFontOverSkin.Value) return skin.Font;
            return Mathf.Clamp(_config.ImGuiFont.Value, 0, 6);
        }

        /// <summary>Font files (regular, bold, title) for a face; Segoe UI if the face is missing.</summary>
        private const int MenuFontBase = 100;

        // Windows font files for Settings → Fonts → Menu font (same order as NonsenseFonts.Names).
        private static readonly string[][] MenuFontFiles =
        {
            new[] { "segoeui.ttf", "segoeuib.ttf" }, new[] { "arial.ttf", "arialbd.ttf" },
            new[] { "verdana.ttf", "verdanab.ttf" }, new[] { "tahoma.ttf", "tahomabd.ttf" },
            new[] { "trebuc.ttf", "trebucbd.ttf" }, new[] { "bahnschrift.ttf", "bahnschrift.ttf" },
            new[] { "consola.ttf", "consolab.ttf" }, new[] { "cour.ttf", "courbd.ttf" },
            new[] { "georgia.ttf", "georgiab.ttf" }, new[] { "comic.ttf", "comicbd.ttf" },
            new[] { "impact.ttf", "impact.ttf" },
        };

        private static void FaceFiles(int face, string dir, out string regular, out string bold, out string title)
        {
            if (face >= MenuFontBase && face - MenuFontBase < MenuFontFiles.Length)
            {
                string[] files = MenuFontFiles[face - MenuFontBase];
                regular = Path.Combine(dir, files[0]);
                bold = title = Path.Combine(dir, files[1]);
                if (!File.Exists(regular)) regular = Path.Combine(dir, "segoeui.ttf");
                if (!File.Exists(bold)) bold = title = regular;
                return;
            }
            switch (face)
            {
                case 2:
                    regular = Path.Combine(dir, "consola.ttf");
                    bold = title = Path.Combine(dir, "consolab.ttf");
                    break;
                case 3:
                    regular = InterPath("Inter-Medium.otf");
                    bold = InterPath("Inter-SemiBold.ttf");
                    title = InterPath("Inter-Bold.ttf");
                    break;
                case 4:
                    // One variable font file; its default (regular) weight for everything.
                    regular = bold = title = Path.Combine(dir, "bahnschrift.ttf");
                    break;
                case 5:
                    regular = Path.Combine(dir, "tahoma.ttf");
                    bold = title = Path.Combine(dir, "tahomabd.ttf");
                    break;
                case 6:
                    // Skeet's font; ships with Windows, read from the Fonts folder.
                    regular = Path.Combine(dir, "verdana.ttf");
                    bold = title = Path.Combine(dir, "verdanab.ttf");
                    break;
                default:
                    regular = Path.Combine(dir, "segoeui.ttf");
                    bold = title = Path.Combine(dir, "segoeuib.ttf");
                    break;
            }
            if (!File.Exists(regular)) regular = Path.Combine(dir, "segoeui.ttf");
            if (!File.Exists(bold)) bold = Path.Combine(dir, "segoeuib.ttf");
            if (!File.Exists(title)) title = bold;
        }

        /// <summary>
        /// Path to a bundled Inter font file. The fonts live inside
        /// NonsenseMenu.dll and are written to BepInEx\cache once (like cimgui).
        /// </summary>
        private static string InterPath(string file)
        {
            string dir = Path.Combine(BepInEx.Paths.CachePath, "NonsenseMenu", "fonts");
            string path = Path.Combine(dir, file);
            try
            {
                using (Stream stream = typeof(ImGuiHost).Assembly.GetManifestResourceStream("NonsenseMenu." + file))
                {
                    if (stream == null) return path;
                    if (File.Exists(path) && new FileInfo(path).Length == stream.Length) return path;
                    Directory.CreateDirectory(dir);
                    using (FileStream output = File.Create(path)) stream.CopyTo(output);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Nonsense] Could not write font " + file + ": " + exception.Message);
            }
            return path;
        }

        private unsafe ImFontPtr AddFont(ImFontAtlasPtr fonts, string path, float size, bool withSymbols)
        {
            if (!File.Exists(path)) return new ImFontPtr(IntPtr.Zero);
            // Oversampled glyphs stay smooth when scaled or drawn on the VR panel.
            var main = new ImFontConfigPtr(ImGuiNative.ImFontConfig_ImFontConfig());
            main.OversampleH = 3;
            main.OversampleV = 2;
            main.PixelSnapH = false;
            main.RasterizerMultiply = 1.1f;
            ImFontPtr font = fonts.AddFontFromFileTTF(path, Mathf.Round(size), main, _glyphRanges);
            main.Destroy();

            // Always from the Windows Fonts folder (bundled fonts live in the cache folder).
            string symbols = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguisym.ttf");
            if (withSymbols && File.Exists(symbols))
            {
                ImFontConfig* raw = ImGuiNative.ImFontConfig_ImFontConfig();
                var cfg = new ImFontConfigPtr(raw);
                cfg.MergeMode = true;
                cfg.OversampleH = 2;
                cfg.OversampleV = 2;
                fonts.AddFontFromFileTTF(symbols, Mathf.Round(size), cfg, _symbolRanges);
                cfg.Destroy();
            }
            return font;
        }

        /// <summary>The built-in ProggyClean font at a given size, with symbols merged in.</summary>
        private unsafe ImFontPtr AddDefault(ImFontAtlasPtr fonts, float size, bool withSymbols)
        {
            var cfg = new ImFontConfigPtr(ImGuiNative.ImFontConfig_ImFontConfig());
            cfg.SizePixels = size;
            cfg.OversampleH = 1;
            cfg.OversampleV = 1;
            cfg.PixelSnapH = true;
            ImFontPtr font = fonts.AddFontDefault(cfg);
            cfg.Destroy();

            string symbols = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguisym.ttf");
            if (withSymbols && File.Exists(symbols))
            {
                var merge = new ImFontConfigPtr(ImGuiNative.ImFontConfig_ImFontConfig());
                merge.MergeMode = true;
                merge.PixelSnapH = true;
                fonts.AddFontFromFileTTF(symbols, size, merge, _symbolRanges);
                merge.Destroy();
            }
            return font;
        }

        /// <summary>Allocates a zero-terminated ImWchar range list that lives for the app.</summary>
        private static IntPtr Ranges(params int[] pairs)
        {
            IntPtr memory = Marshal.AllocHGlobal((pairs.Length + 1) * sizeof(ushort));
            for (int i = 0; i < pairs.Length; i++) Marshal.WriteInt16(memory, i * 2, (short)pairs[i]);
            Marshal.WriteInt16(memory, pairs.Length * 2, 0);
            return memory;
        }

        // -----------------------------------------------------------------
        // Input
        // -----------------------------------------------------------------
        private void FeedScreenInput(ImGuiIOPtr io, int height)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 p = mouse.position.ReadValue();
            if (_virtualCursor && Cursor.lockState == CursorLockMode.Locked)
            {
                // Locked cursor: steer ImGui's own pointer with the mouse movement.
                Vector2 delta = mouse.delta.ReadValue();
                _virtualPos = new Vector2(
                    Mathf.Clamp(_virtualPos.x + delta.x, 0f, Screen.width),
                    Mathf.Clamp(_virtualPos.y + delta.y, 0f, height));
                p = _virtualPos;
            }
            else
            {
                _virtualPos = p;
            }
            io.AddMousePosEvent(p.x, height - p.y);
            // Quick clicks: a press and release inside one frame still reach ImGui
            // (down now, up next frame), so fast clicking never gets lost.
            FeedButton(io, 0, mouse.leftButton);
            FeedButton(io, 1, mouse.rightButton);
            FeedButton(io, 2, mouse.middleButton);
            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f) io.AddMouseWheelEvent(0f, WheelNotches(wheel));
        }

        private static void FeedButton(ImGuiIOPtr io, int index, UnityEngine.InputSystem.Controls.ButtonControl button)
        {
            bool down = button.isPressed;
            if (!down && button.wasPressedThisFrame)
            {
                io.AddMouseButtonEvent(index, true);
                io.AddMouseButtonEvent(index, false);
                return;
            }
            io.AddMouseButtonEvent(index, down);
        }

        // VR clicking: how far the beam may wander during a press before it
        // becomes a scroll or a drag (canvas pixels), and how long the
        // trigger jolt is ignored. Small values turned clicks into scrolls.
        private const float ScrollStartPixels = 42f;
        private const float DragStartPixels = 56f;
        private const float PressSettleTime = 0.18f;
        private const float AimLookBack = 0.09f;
        private readonly Vector2[] _aimPixels = new Vector2[24];
        private readonly float[] _aimTimes = new float[24];
        private int _aimHead;
        private float _pressTime;

        private void RememberAim(float now, Vector2 pixel)
        {
            _aimHead = (_aimHead + 1) % _aimPixels.Length;
            _aimPixels[_aimHead] = pixel;
            _aimTimes[_aimHead] = now;
        }

        /// <summary>Where the beam was a moment before the trigger was pulled (the pull tips the hand).</summary>
        private Vector2 AimBeforePress(float now, Vector2 fallback)
        {
            for (int i = 0; i < _aimPixels.Length; i++)
            {
                int index = (_aimHead - i + _aimPixels.Length) % _aimPixels.Length;
                float age = now - _aimTimes[index];
                if (_aimTimes[index] <= 0f || age > 0.4f) break;
                if (age >= AimLookBack) return _aimPixels[index];
            }
            return fallback;
        }

        private void FeedWorldInput(ImGuiIOPtr io, int width, int height)
        {
            if (_panel == null || !_panel.activeSelf) return;

            Vector3 origin, direction;
            bool vr = NonsenseMenuBehaviour.IsVrActive();
            bool click = false;
            bool grip = false;
            Transform hand = null;
            bool left = PointWithLeft;
            Transform pointer = vr && GorillaTagger.Instance != null
                ? (left ? GorillaTagger.Instance.leftHandTransform : GorillaTagger.Instance.rightHandTransform)
                : null;
            if (pointer != null)
            {
                hand = pointer;
                Vector3 rawOrigin = hand.position + hand.forward * (0.04f * PlayerScale);
                Vector3 rawDirection = hand.forward;

                // Smoothing takes out hand shake and makes the beam glide (Steady Aim's
                // filter; Off = the old fixed rate). The press already aims where the
                // beam was just before the pull, so Steady Aim's hold-aim stays off here.
                if (!_hasSmooth)
                {
                    _steadyAim.Reset();
                    _hasSmooth = true;
                }
                _steadyAim.Update(rawOrigin, rawDirection, 0f, 14f, true);
                _smoothOrigin = _steadyAim.Origin;
                _smoothDirection = _steadyAim.Direction;
                origin = _smoothOrigin;
                direction = _smoothDirection;

                ControllerInputPoller poller = ControllerInputPoller.instance;
                click = poller != null && (left ? poller.leftControllerIndexFloat : poller.rightControllerIndexFloat) > 0.5f;
                click |= VrInput.Held(left ? VrButton.LeftTrigger : VrButton.RightTrigger);
                grip = poller != null && (left ? poller.leftControllerGripFloat : poller.rightControllerGripFloat) > 0.5f;
                grip |= VrInput.Held(left ? VrButton.LeftGrip : VrButton.RightGrip);
            }
            else
            {
                Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
                Mouse mouse = Mouse.current;
                if (camera == null || mouse == null) return;
                Ray ray = camera.ScreenPointToRay(mouse.position.ReadValue());
                origin = ray.origin;
                direction = ray.direction;
                click = mouse.leftButton.isPressed;
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f) io.AddMouseWheelEvent(0f, WheelNotches(wheel));
            }

            Transform t = _panel.transform;
            Vector3 hitWorld;
            Vector2 pixel;
            bool hit = RayToPanel(t, origin, direction, width, height, out hitWorld, out pixel);
            // Aiming at (or typing on) the VR keyboard: this hand leaves the menu alone.
            bool keyboard = KeyboardOwns(left, click);
            if (keyboard) hit = false;

            // Grip anywhere on the panel to pick it up; it follows the hand
            // (position and tilt) until you let go of the grip.
            if (hand != null)
            {
                if (grip && !_grabbing && hit)
                {
                    _grabbing = true;
                    _grabPosition = hand.InverseTransformPoint(t.position);
                    _grabRotation = Quaternion.Inverse(hand.rotation) * t.rotation;
                    if (GorillaTagger.Instance != null) GorillaTagger.Instance.StartVibration(PointWithLeft, 0.25f, 0.04f);
                }
                else if (!grip && _grabbing)
                {
                    _grabbing = false;
                    // Held on the wrist: wherever you let go becomes its new spot on the hand.
                    if (HeldWristMode) StoreWristPose();
                    // Save a stick resize once, on release (not every frame).
                    if (_liveSize > 0f)
                    {
                        _config.ImGuiPanelSize.Value = Mathf.Round(_liveSize * 100f) / 100f;
                        _liveSize = -1f;
                    }
                }
                if (_grabbing)
                {
                    // Right stick pushes the panel away / pulls it closer while held.
                    float push = PointerStick().y;
                    if (Mathf.Abs(push) > 0.2f)
                    {
                        Vector3 offset = _grabPosition;
                        float distance = Mathf.Clamp(offset.magnitude + push * Time.unscaledDeltaTime * 0.8f, 0.2f, 4f);
                        _grabPosition = offset.normalized * distance;
                    }
                    // Stick left/right while held resizes the panel; the size is saved.
                    float grow = PointerStick().x;
                    if (Mathf.Abs(grow) > 0.3f)
                    {
                        if (_liveSize < 0f) _liveSize = _config.ImGuiPanelSize.Value;
                        _liveSize = Mathf.Clamp(_liveSize + grow * Time.unscaledDeltaTime * 0.5f, MinPanelSize, 1.6f);
                        SizePanel(_liveSize * MountSizeFactor * PlayerScale);
                    }
                    t.position = hand.TransformPoint(_grabPosition);
                    t.rotation = hand.rotation * _grabRotation;
                    hit = RayToPanel(t, origin, direction, width, height, out hitWorld, out pixel) && !keyboard;
                }
            }

            // Clicks land where you aimed: pulling the trigger tips the hand a
            // little, so small drift while pressed is ignored. A bigger move
            // still drags (sliders, drag-to-scroll).
            // Resize grip: a press that starts on the bottom-right corner resizes
            // the panel instead of clicking.
            _gripHover = hit && !_grabbing && pixel.x > width - GripPixels && pixel.y > height - GripPixels;
            if (!_resizing && hit && click && !_wasPressed && !_grabbing && _gripHover && hand != null)
            {
                _resizing = true;
                _resizeAnchor = t.TransformPoint(new Vector3(-0.5f, 0.5f, 0f));
                if (_liveSize < 0f) _liveSize = _config.ImGuiPanelSize.Value;
            }
            if (_resizing)
            {
                if (click)
                {
                    ResizeTo(origin, direction);
                    hit = RayToPanel(t, origin, direction, width, height, out hitWorld, out pixel);
                }
                else
                {
                    _resizing = false;
                    if (_liveSize > 0f)
                    {
                        _config.ImGuiPanelSize.Value = Mathf.Round(_liveSize * 100f) / 100f;
                        _liveSize = -1f;
                    }
                    if (HeldWristMode) StoreWristPose();
                }
                _wasPressed = click;
                if (hit) io.AddMousePosEvent(pixel.x, pixel.y);
                io.AddMouseButtonEvent(0, false);
                if (vr) DrawLaser(origin, hitWorld, hit, true);
                return;
            }

            bool pressed = hit && click && !_grabbing;
            // Double press guard: a press right after the last one is ignored until let go.
            if (!click) _guardBlock = false;
            else if (pressed && !_wasPressed && !_guardBlock && !SteadyAim.AllowPress(ref _steadyLastPress)) _guardBlock = true;
            if (_guardBlock) pressed = false;
            float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            _pendingScroll = 0f;
            float now = Time.unscaledTime;
            if (pressed && !_wasPressed)
            {
                // Pulling the trigger tips the hand: aim where the beam was just
                // before the pull, not where the pull pushed it.
                _pressPixel = AimBeforePress(now, pixel);
                _pressTime = now;
                _pressLocked = true;
                _gestureScroll = false;
                _scrollVelocity = 0f;
            }
            else if (hit && !pressed)
            {
                RememberAim(now, pixel);
            }
            // The first moment of a press is the trigger jolt: never a scroll or drag.
            if (pressed && _pressLocked && now - _pressTime > PressSettleTime)
            {
                Vector2 moved = pixel - _pressPixel;
                if (Mathf.Abs(moved.y) > ScrollStartPixels && Mathf.Abs(moved.y) > Mathf.Abs(moved.x) * 1.2f)
                {
                    // Vertical drag (from a row or empty space): it scrolls the
                    // page instead of pressing what was under the beam. The press
                    // is let go off-panel so the row does not click.
                    _pressLocked = false;
                    _gestureScroll = true;
                    _gestureY = pixel.y;
                    _hideFrames = 2;
                }
                else if (moved.magnitude > DragStartPixels)
                {
                    _pressLocked = false; // sideways: sliders and other drags
                }
            }
            if (!pressed) _pressLocked = false;

            if (_gestureScroll)
            {
                if (pressed)
                {
                    float delta = (_gestureY - pixel.y) * DragScrollSpeed;
                    _gestureY = pixel.y;
                    _pendingScroll += delta;
                    _scrollVelocity = Mathf.Lerp(_scrollVelocity, delta / dt, 0.35f);
                }
                else
                {
                    _gestureScroll = false; // let go: the fling below carries on
                }
            }
            else if (!pressed && Mathf.Abs(_scrollVelocity) > 25f && hit)
            {
                // Fling: keeps gliding after you let go, slowing smoothly.
                _pendingScroll += _scrollVelocity * dt;
                _scrollVelocity *= Mathf.Exp(-3.2f * dt);
            }
            else if (!_gestureScroll)
            {
                _scrollVelocity = 0f;
            }
            _wasPressed = pressed;

            bool buttonDown = pressed && !_gestureScroll;
            if (_hideFrames > 0)
            {
                _hideFrames--;
                io.AddMousePosEvent(-float.MaxValue, -float.MaxValue);
            }
            else if (hit)
            {
                Vector2 send = pressed && _pressLocked ? _pressPixel : pixel;
                io.AddMousePosEvent(send.x, send.y);
            }
            else
            {
                io.AddMousePosEvent(-float.MaxValue, -float.MaxValue);
            }
            io.AddMouseButtonEvent(0, buttonDown);

            if (vr)
            {
                float stick = PointerStick().y;
                if (hit && !_grabbing && Mathf.Abs(stick) > 0.15f)
                {
                    // Direct and steady (no smoothing lag), faster the further you push.
                    float push = (Mathf.Abs(stick) - 0.15f) / 0.85f;
                    if (ImGui.IsPopupOpen(string.Empty, ImGuiPopupFlags.AnyPopupId))
                    {
                        io.AddMouseWheelEvent(0f, stick * dt * 7f); // dropdown lists scroll themselves
                    }
                    else
                    {
                        _pendingScroll -= Mathf.Sign(stick) * (300f + 1500f * push * push) * dt;
                        _scrollVelocity = 0f;
                    }
                }
                if (keyboard)
                {
                    if (_laser != null) _laser.enabled = false; // the keyboard draws this hand's beam
                }
                else DrawLaser(origin, hitWorld, hit, click || _grabbing);
            }
            else if (_laser != null)
            {
                _laser.enabled = false;
            }
        }

        /// <summary>
        /// Where a ray meets the panel, in ImGui pixels. The panel's
        /// transform is scaled (width × height), so the direction must go
        /// through InverseTransformVector (with scale), not
        /// InverseTransformDirection; mixing the two put the cursor too low.
        /// </summary>
        private static bool RayToPanel(Transform panel, Vector3 origin, Vector3 direction, int width, int height,
            out Vector3 hitWorld, out Vector2 pixel)
        {
            hitWorld = origin + direction * 1.5f;
            pixel = Vector2.zero;
            Vector3 lo = panel.InverseTransformPoint(origin);
            Vector3 ld = panel.InverseTransformVector(direction);
            if (Mathf.Abs(ld.z) < 1e-6f) return false;
            float t = -lo.z / ld.z;
            if (t <= 0f) return false;
            Vector3 p = lo + ld * t;
            if (Mathf.Abs(p.x) > 0.5f || Mathf.Abs(p.y) > 0.5f) return false;
            hitWorld = panel.TransformPoint(p);
            pixel = new Vector2((p.x + 0.5f) * width, (0.5f - p.y) * height);
            return true;
        }

        /// <summary>
        /// Input System scroll is either raw Windows units (120 per notch) or
        /// already normalised (1 per notch) depending on the game's settings.
        /// </summary>
        private static float WheelNotches(float raw)
        {
            float notches = Mathf.Abs(raw) >= 10f ? raw / 120f : raw;
            return Mathf.Clamp(notches, -4f, 4f);
        }

        private void HookKeyboard()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == _hookedKeyboard) return;
            if (_hookedKeyboard != null) _hookedKeyboard.onTextInput -= OnText;
            _hookedKeyboard = keyboard;
            if (keyboard != null) keyboard.onTextInput += OnText;
        }

        private void OnText(char c)
        {
            if (_open && !char.IsControl(c) && _chars.Count < 64) _chars.Enqueue(c);
        }

        private static readonly KeyValuePair<Key, ImGuiKey>[] KeyMap =
        {
            new KeyValuePair<Key, ImGuiKey>(Key.Tab, ImGuiKey.Tab),
            new KeyValuePair<Key, ImGuiKey>(Key.LeftArrow, ImGuiKey.LeftArrow),
            new KeyValuePair<Key, ImGuiKey>(Key.RightArrow, ImGuiKey.RightArrow),
            new KeyValuePair<Key, ImGuiKey>(Key.UpArrow, ImGuiKey.UpArrow),
            new KeyValuePair<Key, ImGuiKey>(Key.DownArrow, ImGuiKey.DownArrow),
            new KeyValuePair<Key, ImGuiKey>(Key.PageUp, ImGuiKey.PageUp),
            new KeyValuePair<Key, ImGuiKey>(Key.PageDown, ImGuiKey.PageDown),
            new KeyValuePair<Key, ImGuiKey>(Key.Home, ImGuiKey.Home),
            new KeyValuePair<Key, ImGuiKey>(Key.End, ImGuiKey.End),
            new KeyValuePair<Key, ImGuiKey>(Key.Delete, ImGuiKey.Delete),
            new KeyValuePair<Key, ImGuiKey>(Key.Backspace, ImGuiKey.Backspace),
            new KeyValuePair<Key, ImGuiKey>(Key.Enter, ImGuiKey.Enter),
            new KeyValuePair<Key, ImGuiKey>(Key.NumpadEnter, ImGuiKey.KeypadEnter),
            new KeyValuePair<Key, ImGuiKey>(Key.Escape, ImGuiKey.Escape),
            new KeyValuePair<Key, ImGuiKey>(Key.A, ImGuiKey.A),
            new KeyValuePair<Key, ImGuiKey>(Key.C, ImGuiKey.C),
            new KeyValuePair<Key, ImGuiKey>(Key.V, ImGuiKey.V),
            new KeyValuePair<Key, ImGuiKey>(Key.X, ImGuiKey.X),
            new KeyValuePair<Key, ImGuiKey>(Key.Z, ImGuiKey.Z),
            new KeyValuePair<Key, ImGuiKey>(Key.Y, ImGuiKey.Y)
        };

        private bool _padFed;

        /// <summary>
        /// Console-style control for the Dear ImGui skins: with Controller Play's
        /// highlight mode on, ImGui's own gamepad navigation moves its focus box
        /// (D-pad / left stick), the confirm button presses and the cancel
        /// button backs out. Confirm/cancel follow the pad family (Nintendo A
        /// is on the right).
        /// </summary>
        private void FeedGamepad(ImGuiIOPtr io, bool on)
        {
            Gamepad pad = on ? NonsenseMenu.Mods.Movement.GamepadInput.Pad : null;
            if (pad == null)
            {
                if (_padFed)
                {
                    io.ConfigFlags &= ~ImGuiConfigFlags.NavEnableGamepad;
                    io.BackendFlags &= ~ImGuiBackendFlags.HasGamepad;
                    for (int i = 0; i < PadKeys.Length; i++) io.AddKeyAnalogEvent(PadKeys[i], false, 0f);
                    _padFed = false;
                }
                return;
            }
            _padFed = true;
            io.ConfigFlags |= ImGuiConfigFlags.NavEnableGamepad;
            io.BackendFlags |= ImGuiBackendFlags.HasGamepad;

            var confirm = NonsenseMenu.Mods.Movement.GamepadInput.Confirm(pad);
            var cancel = NonsenseMenu.Mods.Movement.GamepadInput.Cancel(pad);
            // The two face buttons that are neither confirm nor cancel.
            var other1 = pad.buttonWest;
            var other2 = pad.buttonNorth;
            Vector2 ls = pad.leftStick.ReadValue();
            const float dz = 0.35f;

            PadKey(io, ImGuiKey.GamepadFaceDown, confirm != null && confirm.isPressed);
            PadKey(io, ImGuiKey.GamepadFaceRight, cancel != null && cancel.isPressed);
            PadKey(io, ImGuiKey.GamepadFaceLeft, other1.isPressed);
            PadKey(io, ImGuiKey.GamepadFaceUp, other2.isPressed);
            PadKey(io, ImGuiKey.GamepadDpadUp, pad.dpad.up.isPressed);
            PadKey(io, ImGuiKey.GamepadDpadDown, pad.dpad.down.isPressed);
            PadKey(io, ImGuiKey.GamepadDpadLeft, pad.dpad.left.isPressed);
            PadKey(io, ImGuiKey.GamepadDpadRight, pad.dpad.right.isPressed);
            PadKey(io, ImGuiKey.GamepadL1, pad.leftShoulder.isPressed);
            PadKey(io, ImGuiKey.GamepadR1, pad.rightShoulder.isPressed);
            PadKey(io, ImGuiKey.GamepadStart, pad.startButton.isPressed);
            PadKey(io, ImGuiKey.GamepadBack, pad.selectButton.isPressed);
            PadAnalog(io, ImGuiKey.GamepadL2, pad.leftTrigger.ReadValue());
            PadAnalog(io, ImGuiKey.GamepadR2, pad.rightTrigger.ReadValue());
            PadAnalog(io, ImGuiKey.GamepadLStickLeft, -ls.x, dz);
            PadAnalog(io, ImGuiKey.GamepadLStickRight, ls.x, dz);
            PadAnalog(io, ImGuiKey.GamepadLStickUp, ls.y, dz);
            PadAnalog(io, ImGuiKey.GamepadLStickDown, -ls.y, dz);
        }

        private static readonly ImGuiKey[] PadKeys =
        {
            ImGuiKey.GamepadFaceDown, ImGuiKey.GamepadFaceRight, ImGuiKey.GamepadFaceLeft, ImGuiKey.GamepadFaceUp,
            ImGuiKey.GamepadDpadUp, ImGuiKey.GamepadDpadDown, ImGuiKey.GamepadDpadLeft, ImGuiKey.GamepadDpadRight,
            ImGuiKey.GamepadL1, ImGuiKey.GamepadR1, ImGuiKey.GamepadL2, ImGuiKey.GamepadR2,
            ImGuiKey.GamepadStart, ImGuiKey.GamepadBack,
            ImGuiKey.GamepadLStickLeft, ImGuiKey.GamepadLStickRight, ImGuiKey.GamepadLStickUp, ImGuiKey.GamepadLStickDown
        };

        private static void PadKey(ImGuiIOPtr io, ImGuiKey key, bool down)
        {
            io.AddKeyAnalogEvent(key, down, down ? 1f : 0f);
        }

        private static void PadAnalog(ImGuiIOPtr io, ImGuiKey key, float v, float deadZone = 0.1f)
        {
            float a = v <= deadZone ? 0f : Mathf.Clamp01((v - deadZone) / (1f - deadZone));
            io.AddKeyAnalogEvent(key, a > 0.1f, a);
        }

        private void FeedKeyboard(ImGuiIOPtr io)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                io.AddKeyEvent(ImGuiKey.ModCtrl, keyboard.ctrlKey.isPressed);
                io.AddKeyEvent(ImGuiKey.ModShift, keyboard.shiftKey.isPressed);
                io.AddKeyEvent(ImGuiKey.ModAlt, keyboard.altKey.isPressed);
                for (int i = 0; i < KeyMap.Length; i++)
                {
                    io.AddKeyEvent(KeyMap[i].Value, keyboard[KeyMap[i].Key].isPressed);
                }
            }
            while (_chars.Count > 0) io.AddInputCharacter(_chars.Dequeue());
        }

        /// <summary>
        /// The game or a mod can hide or lock the cursor at any time (even later
        /// in the same frame). While the screen menu is open we undo that every
        /// frame and again right before drawing; what they wanted is restored
        /// when the menu closes. With "ImGui mouse cursor" on, ImGui draws its
        /// own pointer instead, so there is always one to see.
        /// </summary>
        private void KeepCursorFree()
        {
            // Only a Locked cursor blocks the menu ("Confined" still moves).
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                if (_virtualCursor) return; // someone re-locks every frame: we stopped fighting

                // Count how often something re-locks it. Unlocking every frame while
                // another script locks it every frame makes Windows re-clip the cursor
                // constantly, which stutters harder the faster you move the mouse.
                float now = Time.unscaledTime;
                if (now - _relockWindowStart > 1f)
                {
                    _relockWindowStart = now;
                    _relocks = 0;
                }
                if (++_relocks >= 6)
                {
                    _virtualCursor = true;
                    Plugin.Log?.LogInfo("Dear ImGui: the cursor keeps getting locked; using ImGui's own pointer.");
                    return;
                }
                _savedLock = Cursor.lockState;
                Cursor.lockState = CursorLockMode.None;
            }
            bool soft = _config != null && _config.ImGuiSoftCursor.Value;
            if (soft)
            {
                if (Cursor.visible) Cursor.visible = false;
                return;
            }
            if (!Cursor.visible)
            {
                _savedVisible = false;
                Cursor.visible = true;
            }
        }

        private void UnlockCursor()
        {
            if (_cursorSaved) return;
            _savedLock = Cursor.lockState;
            _savedVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _cursorSaved = true;
        }

        private void RestoreCursor()
        {
            if (!_cursorSaved) return;
            Cursor.lockState = _savedLock;
            Cursor.visible = _savedVisible;
            _cursorSaved = false;
        }

        // -----------------------------------------------------------------
        // World panel
        // -----------------------------------------------------------------
        private void EnsurePanel()
        {
            bool flipped = Flipped();
            if (_panel != null && _panelFlipped == flipped) return;
            _panelFlipped = flipped;

            if (_panel == null)
            {
                _panel = new GameObject("NonsenseImGuiPanel");
                if (Plugin.Root != null) _panel.transform.SetParent(Plugin.Root.transform, false);
                _panel.AddComponent<MeshFilter>();
                var renderer = _panel.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                Shader shader = Shader.Find("UI/Default");
                _panelMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3100 };
                renderer.sharedMaterial = _panelMaterial;

                _panelMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "Nonsense ImGui Panel" };
                _panel.GetComponent<MeshFilter>().sharedMesh = _panelMesh;
            }

            // Top edge shows ImGui's top row; which texture row that is depends on the API.
            FillQuad(_panelMesh, flipped);
        }

        private static float PlayerScale
        {
            get { return NonsenseMenu.Menu.MenuAnchor.PlayerScale; }
        }

        private void SizePanel(float widthMeters)
        {
            widthMeters *= CompactFactor;
            _panel.transform.localScale = new Vector3(widthMeters, widthMeters * WorldHeight / WorldWidth, 1f);
        }

        /// <summary>
        /// Opens the panel close in front of you, a little below eye level and
        /// tilted to face your eyes (Settings → Dear ImGui → Panel distance/size).
        /// </summary>
        private void PlacePanel()
        {
            EnsurePanel();
            if (WristMode) FollowWrist(true);
            else PlaceInFront(NonsenseMenuBehaviour.ResolveViewCamera());
            _panel.SetActive(true);
        }

        /// <summary>
        /// Wrist mount: the panel sits just above the back of your wrist hand,
        /// smaller, always turned toward your face, like a watch screen.
        /// </summary>
        private void FollowWrist(bool snap)
        {
            Transform hand = WristHand;
            Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
            if (hand == null || camera == null)
            {
                // Hand not ready: show it floating in front instead of nothing.
                PlaceInFront(camera);
                return;
            }

            float scale = PlayerScale;
            Vector3 head = camera.transform.position;

            if (HeldWristMode)
            {
                FollowHeldWrist(hand, head, scale, snap);
                return;
            }

            // Sit above the back of the hand, pulled toward you, and face your eyes.
            Vector3 toHead = (head - hand.position);
            toHead.y = 0f;
            toHead = toHead.sqrMagnitude > 0.0001f ? toHead.normalized : camera.transform.forward;
            Vector3 target = hand.position + Vector3.up * (0.16f * scale) - toHead * (0.02f * scale);
            Quaternion facing = Quaternion.LookRotation(target - head, Vector3.up);

            float k = WristFollow(snap);
            _panel.transform.position = Vector3.Lerp(_panel.transform.position, target, k);
            _panel.transform.rotation = Quaternion.Slerp(_panel.transform.rotation, facing, k);
            SizePanel(Mathf.Clamp(_config.ImGuiPanelSize.Value, MinPanelSize, 1.6f) * MountSizeFactor * scale);
        }

        /// <summary>
        /// Held-on-wrist mount: the panel is locked to the wrist hand like a
        /// tablet strapped to the forearm, so it tilts and turns with the wrist.
        /// The first time it opens it sits just above the hand, facing you;
        /// grip it with the right hand to move it, and the new spot is kept.
        /// </summary>
        private void FollowHeldWrist(Transform hand, Vector3 head, float scale, bool snap)
        {
            float width = Mathf.Clamp(_config.ImGuiPanelSize.Value, MinPanelSize, 1.6f) * MountSizeFactor * scale;
            SizePanel(width);

            if (!_hasWristPose && LoadWristPose()) snap = true;
            if (!_hasWristPose)
            {
                float height = _panel.transform.localScale.y;
                Vector3 toHead = head - hand.position;
                toHead.y = 0f;
                toHead = toHead.sqrMagnitude > 0.0001f ? toHead.normalized : Vector3.forward;
                // Bottom edge a few cm above the hand, nudged toward you, facing your eyes.
                Vector3 position = hand.position
                    + Vector3.up * (height * 0.5f + 0.05f * scale)
                    + toHead * (0.03f * scale);
                Quaternion rotation = Quaternion.LookRotation(position - head, Vector3.up);
                _panel.transform.SetPositionAndRotation(position, rotation);
                StoreWristPose(false);
                snap = true;
            }

            // Settings → Wrist smoothing: glides after the hand instead of
            // copying every bit of shake (0 = locked to the hand).
            Vector3 targetPosition = hand.TransformPoint(_wristLocalPosition);
            Quaternion targetRotation = hand.rotation * _wristLocalRotation;
            float k = WristFollow(snap);
            _panel.transform.SetPositionAndRotation(
                Vector3.Lerp(_panel.transform.position, targetPosition, k),
                Quaternion.Slerp(_panel.transform.rotation, targetRotation, k));
        }

        /// <summary>How far the wrist panel moves toward its spot this frame (1 = all the way).</summary>
        private float WristFollow(bool snap)
        {
            float smoothing = _config != null ? Mathf.Clamp01(_config.ImGuiWristSmoothing.Value) : 0.5f;
            if (snap || smoothing <= 0.01f) return 1f;
            float rate = Mathf.Lerp(40f, 6f, smoothing);
            return 1f - Mathf.Exp(-rate * Time.unscaledDeltaTime);
        }

        /// <summary>Drag from the grip: the top-left corner stays put, the bottom-right follows the beam.</summary>
        private void ResizeTo(Vector3 origin, Vector3 direction)
        {
            Transform t = _panel.transform;
            var plane = new Plane(t.forward, _resizeAnchor);
            float enter;
            if (!plane.Raycast(new Ray(origin, direction), out enter) || enter <= 0f) return;
            Vector3 corner = origin + direction * enter;
            float widthMeters = Vector3.Dot(corner - _resizeAnchor, t.right);
            float per = Mathf.Max(0.0001f, CompactFactor * MountSizeFactor * PlayerScale);
            _liveSize = Mathf.Clamp(widthMeters / per, MinPanelSize, 1.6f);
            SizePanel(_liveSize * MountSizeFactor * PlayerScale);
            Vector3 scale = t.localScale;
            t.position = _resizeAnchor + t.right * (scale.x * 0.5f) - t.up * (scale.y * 0.5f);
        }

        /// <summary>The corner grip, drawn over the menu on the VR panel.</summary>
        private void DrawResizeGrip(int width, int height)
        {
            ImDrawListPtr draw = ImGui.GetForegroundDrawList();
            bool lit = _resizing || _gripHover;
            Color accent = ImGuiStyleBuilder.Accent(_config);
            uint color = ImGuiStyleBuilder.U32(lit ? new Color(accent.r, accent.g, accent.b, 0.95f) : new Color(1f, 1f, 1f, 0.35f));
            float x = width - 8f, y = height - 8f;
            for (int i = 0; i < 3; i++)
            {
                float d = 12f + i * 12f;
                draw.AddLine(new NVec2(x - d, y), new NVec2(x, y - d), color, lit ? 3f : 2f);
            }
        }

        /// <summary>Remembers where the panel is relative to the wrist hand (and saves it when you moved it).</summary>
        private void StoreWristPose(bool save = true)
        {
            Transform hand = WristHand;
            if (hand == null || _panel == null) return;
            _wristLocalPosition = hand.InverseTransformPoint(_panel.transform.position);
            _wristLocalRotation = Quaternion.Inverse(hand.rotation) * _panel.transform.rotation;
            _hasWristPose = true;
            if (!save || _config == null) return;
            var c = System.Globalization.CultureInfo.InvariantCulture;
            Vector3 p = _wristLocalPosition;
            Quaternion q = _wristLocalRotation;
            _config.ImGuiWristSpot.Value = string.Join(";",
                (_config.ImGuiWristHand.Value).ToString(c),
                p.x.ToString("R", c), p.y.ToString("R", c), p.z.ToString("R", c),
                q.x.ToString("R", c), q.y.ToString("R", c), q.z.ToString("R", c), q.w.ToString("R", c));
        }

        /// <summary>The held wrist spot saved last time, for the same hand.</summary>
        private bool LoadWristPose()
        {
            if (_config == null) return false;
            string[] parts = (_config.ImGuiWristSpot.Value ?? string.Empty).Split(';');
            if (parts.Length != 8) return false;
            var c = System.Globalization.CultureInfo.InvariantCulture;
            var v = new float[8];
            for (int i = 0; i < 8; i++)
            {
                if (!float.TryParse(parts[i], System.Globalization.NumberStyles.Float, c, out v[i]) || float.IsNaN(v[i])) return false;
            }
            if (Mathf.RoundToInt(v[0]) != _config.ImGuiWristHand.Value) return false;
            var q = new Quaternion(v[4], v[5], v[6], v[7]);
            float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (m < 0.5f) return false;
            _wristLocalPosition = new Vector3(v[1], v[2], v[3]);
            _wristLocalRotation = new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m);
            _hasWristPose = true;
            return true;
        }

        /// <summary>Floating placement a set distance in front of the view.</summary>
        private void PlaceInFront(Camera camera)
        {
            Transform head = camera != null ? camera.transform : null;
            if (head == null) return;
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.01f) forward = head.forward;
            forward.Normalize();
            float scale = PlayerScale;
            float distance = Mathf.Clamp(_config.ImGuiPanelDistance.Value, 0.3f, 1.5f);
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            float height = Mathf.Clamp(_config.ImGuiPanelHeight.Value, -0.5f, 0.4f);
            float side = Mathf.Clamp(_config.ImGuiPanelSide.Value, -0.6f, 0.6f);
            Vector3 position = head.position + forward * (distance * scale) + Vector3.up * (height * scale) + right * (side * scale);
            _panel.transform.position = position;
            _panel.transform.rotation = Quaternion.LookRotation(position - head.position, Vector3.up);
            SizePanel(Mathf.Clamp(_config.ImGuiPanelSize.Value, MinPanelSize, 1.6f) * scale);
        }

        private void UpdatePanel()
        {
            EnsurePanel();
            if (WristMode && !_grabbing && !_resizing) FollowWrist(false);
            else if (!_grabbing && _liveSize < 0f)
            {
                // Settings → Menu size / Panel size apply right away, not only on reopen.
                float want = Mathf.Clamp(_config.ImGuiPanelSize.Value, MinPanelSize, 1.6f) * PlayerScale * _view.OpenScale;
                if (Mathf.Abs(_panel.transform.localScale.x - want * CompactFactor) > 0.002f) SizePanel(want);
            }
            if (!_panel.activeSelf) _panel.SetActive(true);
            if (_panelMaterial != null && _renderer.Target != null && _panelMaterial.mainTexture != _renderer.Target)
            {
                _panelMaterial.mainTexture = _renderer.Target;
            }
        }

        private void DrawLaser(Vector3 from, Vector3 to, bool hit, bool pressed)
        {
            PaintLaser(ref _laser, from, to, hit, pressed);
        }

        private void OnDestroy()
        {
            if (_hookedKeyboard != null) _hookedKeyboard.onTextInput -= OnText;
            RestoreCursor();
            if (_renderer != null) _renderer.Dispose();
            if (_panel != null) Destroy(_panel);
            if (_panelMaterial != null) Destroy(_panelMaterial);
            if (_panelMesh != null) Destroy(_panelMesh);
            if (_laser != null) Destroy(_laser.gameObject);
            DestroyKeyboard(); // borrows the menu's font atlas: before the menu context
            OverlayMod.ImGuiMode = false;
            if (_overlayRenderer != null) _overlayRenderer.Dispose();
            if (_overlayQuad != null) Destroy(_overlayQuad);
            if (_overlayMaterial != null) Destroy(_overlayMaterial);
            if (_overlayMesh != null) Destroy(_overlayMesh);
            // The overlay context borrows the menu's font atlas, so it goes first.
            if (_overlayContext != IntPtr.Zero)
            {
                ImGui.DestroyContext(_overlayContext);
                _overlayContext = IntPtr.Zero;
            }
            if (_context != IntPtr.Zero)
            {
                ImGui.DestroyContext(_context);
                _context = IntPtr.Zero;
            }
            if (_glyphRanges != IntPtr.Zero) Marshal.FreeHGlobal(_glyphRanges);
            if (_symbolRanges != IntPtr.Zero) Marshal.FreeHGlobal(_symbolRanges);
            _glyphRanges = _symbolRanges = IntPtr.Zero;
        }
    }
}
