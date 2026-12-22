using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Logging;
using NonsenseMenu.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR;
using Object = UnityEngine.Object;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Desktop;
using NonsenseMenu.Mods.Flight;
using NonsenseMenu.Mods.Fun;
using NonsenseMenu.Mods.Game;
using NonsenseMenu.Mods.Movement;
using NonsenseMenu.Mods.Performance;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Snake;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Visual;

using NonsenseMenu.ImGuiMenu;
namespace NonsenseMenu.Menu
{
    internal sealed class NonsenseMenuBehaviour : MonoBehaviour, IPadNavSource
    {
        private const float PressCooldown = 0.15f;

        private static NonsenseMenuBehaviour _instance;

        private MenuConfig _config;

        private MenuState _menuState;

        private List<NonsensePage> _pages;

        private NonsenseTheme _theme;

        // The custom palette editor mutates this object and applies it to the
        // live theme. It is saved as one string in the config file.
        private NonsenseThemePalette _customPalette;

        private int _customColorIndex;

        private bool _themeLogged;

        private float _rgbHue;

        private float _nextRgbTick;

        private GameObject _canvasObject;

        private Canvas _canvas;

        private RectTransform _canvasRect;

        private CanvasScaler _canvasScaler;

        private bool _screenMode;

        private float _nextModeCheck;

        // The window opens centered, at its authored size. Move these if the
        // menu should open somewhere else (the offset is in canvas units).
        public static readonly Vector2 DefaultWindowOffset = Vector2.zero;
        public const float MenuWindowScale = 1f;

        private NonsenseWindow _window;
        private NonsenseHandheldMenu _handheldMenu;
        private NonsenseMenu.Menu.Skins.WaveMenu _waveMenu;
        private NonsenseMenu.Menu.Skins.FatefulMenu _fatefulMenu;
        private NonsenseMenu.Menu.Skins.FlowMenu _flowMenu;
        private NonsenseMenu.Menu.Skins.SketchMenu _sketchMenu;
        private NonsenseMenu.Menu.Skins.SynapseMenu _synapseMenu;
        private NonsenseMenu.Menu.Skins.OnyxMenu _onyxMenu;

        /// <summary>True while the VR menu button (hand button or extra bind) is held down (Synapse: hold to open).</summary>
        internal bool MenuHeld { get; private set; }

        // The window can be dragged by its titlebar. The offset is kept in
        // canvas units so it survives window rebuilds, and resets on open or
        // when the menu is re-centered.
        private Vector2 _windowOffset;

        private Quaternion _windowRotation = Quaternion.identity;

        private bool _windowDragging;

        private Vector3 _windowDragGrab;

        private float _windowDragDepth = 0.75f;

        private Quaternion _windowDragStartRotation;

        private Quaternion _windowHandStart;

        private bool _windowDragWithHand;

        // Smoothed targets while dragging, so the window glides after the hand
        // instead of snapping to it frame by frame.
        private Vector3 _windowDragTarget;

        private Quaternion _windowRotationTarget = Quaternion.identity;

        private bool _wasRightDown;

        private bool _windowRolling;

        private Quaternion _windowRollStart;

        private float _windowRollMouseX;

        // Live first/third person view of another player. The overlay is a
        // sibling of the window so it survives window rebuilds while the player
        // list changes underneath it.
        private NonsenseSpectateOverlay _spectateOverlay;

        private CanvasGroup _windowGroup;

        private LineRenderer _pointerLine;

        private Material _pointerMaterial;

        private GameObject _menuCursorObj;

        private Sprite _menuCursorSprite;

        private Material _menuCursorMaterial;

        private bool _desktopPointer;

        private Keyboard _keyboard;

        private bool _textSubscribed;

        private bool _open;

        private bool _rebuildQueued;

        private bool _scrollTopQueued;

        private bool _snap = true;
        private Vector3 _lastView;
        private bool _hasLastView;

        private int _lastPage;

        private float _lastScroll = 1f;

        private string _shopQuery = string.Empty;

        private bool _shopQueryDirty;

        private float _shopQueryTime;

        private bool _previousToggle;

        private bool _previousDown;

        private NonsenseInteractable _hovered;

        private NonsenseInteractable _pressed;

        private NonsenseInteractable _draggingSlider;

        private Vector3 _hitPoint;

        private Vector3 _smoothPointerOrigin;

        private Vector3 _smoothPointerDirection = Vector3.forward;

        private Vector3 _smoothHit;

        private bool _pointerSmoothed;

        private bool _hitSmoothed;

        private bool _cursorSaved;

        private CursorLockMode _savedCursorLock;

        private bool _savedCursorVisible;

        private string _pendingToastTitle;

        private string _pendingToastMessage;

        private static Camera _lastViewCamera;

        private static Camera _cachedCamera;

        private static int _cachedFrame = -1;

        private float _lastPlayerListCheck;

        private string _playerListSignature;

        private bool _playerListDirty;

        // Room event tracking for join / leave / master notifications. The
        // roster is diffed on a timer so toasts also appear while the menu is
        // closed (they use StandaloneNotificationOverlay then).
        private readonly HashSet<string> _knownPlayers = new HashSet<string>();

        private readonly Dictionary<string, string> _knownPlayerNames = new Dictionary<string, string>();

        private string _knownRoom = string.Empty;

        private string _knownMaster = string.Empty;

        private bool _roomEventsReady;

        private float _nextRoomEventCheck;

        // Last visited tab, kept here and mirrored into the config file so it
        // survives a menu close/open and even a game restart.
        private string _lastPageTag = string.Empty;

        private string _lastPageTitle = string.Empty;

        // Which bind is currently waiting for a key press ("menu" / "acrobatics").
        private string _rebindTarget;

        // When the rebind wait gives up, so a stray click cannot leave the menu
        // listening for a key forever.
        private float _rebindDeadline;

        private float _nextAutoSaveAt;
        private float _lastSaveTimestamp = -1f;

        internal static bool IsMenuOpen
        {
            get
            {
                if ((object)_instance != null)
                {
                    return _instance._open;
                }
                return false;
            }
        }

        internal static NonsenseMenuBehaviour Instance => _instance;

        /// <summary>Any menu style open (the main menu, Dear ImGui, handheld, Wave or Fateful).</summary>
        internal bool AnyMenuOpen =>
            _open || ImGuiBridge.IsOpen || (_handheldMenu != null && _handheldMenu.IsOpen) ||
            (_waveMenu != null && _waveMenu.IsOpen) || (_fatefulMenu != null && _fatefulMenu.IsOpen) ||
            (_flowMenu != null && _flowMenu.IsOpen) || (_sketchMenu != null && _sketchMenu.IsOpen) ||
            (_synapseMenu != null && _synapseMenu.IsOpen) || (_onyxMenu != null && _onyxMenu.IsOpen) ||
            NonsenseMenu.Menu.Skins.PanelSkin.AnyOpen;

        internal MenuConfig Config => _config;

        /// <summary>
        /// True while the search field is focused. Mod keybinds pause so typing
        /// a query cannot toggle effects.
        /// </summary>
        internal bool IsTyping
        {
            get
            {
                return (_open && _window != null && _window.IsTyping) || ImGuiBridge.WantsKeyboard ||
                       (_fatefulMenu != null && _fatefulMenu.IsTyping) ||
                       (_flowMenu != null && _flowMenu.IsTyping) ||
                       (_sketchMenu != null && _sketchMenu.IsTyping) ||
                       (_synapseMenu != null && _synapseMenu.IsTyping) ||
                       (_onyxMenu != null && _onyxMenu.IsTyping) ||
                       (_handheldMenu != null && _handheldMenu.IsTyping) ||
                       NonsenseMenu.Menu.Skins.PanelSkin.AnyTyping;
            }
        }

        /// <summary>True while a settings row is waiting for the next key press.</summary>
        internal bool IsRebinding
        {
            get { return _rebindTarget != null; }
        }

        private void Start()
        {
            _instance = this;
            _config = new MenuConfig(Plugin.Instance.Config);
            GameplayMods.Initialize(_config, base.gameObject);
            Plugin.Root.AddComponent<StandaloneNotificationOverlay>().Initialize(_config);
            Plugin.Root.AddComponent<HudOverlay>().Initialize(_config);
            Plugin.Root.AddComponent<ArrayListOverlay>().Initialize(_config);
            _handheldMenu = Plugin.Root.AddComponent<NonsenseHandheldMenu>();
            _handheldMenu.Initialize(this, _config);
            _waveMenu = Plugin.Root.AddComponent<NonsenseMenu.Menu.Skins.WaveMenu>();
            _waveMenu.Initialize(this, _config);
            _fatefulMenu = Plugin.Root.AddComponent<NonsenseMenu.Menu.Skins.FatefulMenu>();
            _fatefulMenu.Initialize(this, _config);
            _flowMenu = Plugin.Root.AddComponent<NonsenseMenu.Menu.Skins.FlowMenu>();
            _flowMenu.Initialize(this, _config);
            _sketchMenu = Plugin.Root.AddComponent<NonsenseMenu.Menu.Skins.SketchMenu>();
            _sketchMenu.Initialize(this, _config);
            _synapseMenu = Plugin.Root.AddComponent<NonsenseMenu.Menu.Skins.SynapseMenu>();
            _synapseMenu.Initialize(this, _config);
            _onyxMenu = Plugin.Root.AddComponent<NonsenseMenu.Menu.Skins.OnyxMenu>();
            _onyxMenu.Initialize(this, _config);
            NonsenseMenu.Menu.Skins.PanelSkin.CreateAll(Plugin.Root, this, _config);
            Plugin.Root.AddComponent<NonsenseMenu.Menu.Skins.WaveNotify>().Initialize(_config);
            NonsenseMenu.Menu.Skins.PageLines.PopOut = PopOut;
            MenuBrand.Load(_config.MenuName);
            Plugin.Root.AddComponent<UiSync>();
            _menuState = new MenuState();
            _lastPageTag = _config.LastPageTag.Value;
            _lastPageTitle = _config.LastPageTitle.Value;
            _pages = MenuApp.Build(this, _config, _menuState);
            EnsureTheme();
            BuildCanvas();
            BuildPointer();
            Plugin.Log.LogInfo("Nonsense menu ready. " + Keybinds.Name(Keybinds.Parse(_config.MenuKey.Value, Key.F1)) +
                               " or Insert on keyboard, secondary button on the chosen hand in VR.");
        }

        private void BuildCanvas()
        {
            _canvasObject = new GameObject("NonsenseMenu_Canvas", new Type[] { typeof(RectTransform), typeof(Canvas) });
            Object.DontDestroyOnLoad(_canvasObject);
            _canvasRect = (RectTransform)_canvasObject.transform;
            _canvasRect.sizeDelta = new Vector2(2000f, 1200f);
            _canvasRect.localScale = Vector3.one * 0.001f;
            _canvas = _canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 100;
            _canvas.worldCamera = ResolveViewCamera();
            _canvasScaler = _canvasObject.GetComponent<CanvasScaler>();
            if (_canvasScaler == null)
            {
                _canvasScaler = _canvasObject.AddComponent<CanvasScaler>();
            }
            _canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _canvasScaler.referenceResolution = new Vector2(1920f, 1080f);
            _canvasScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            _canvasScaler.matchWidthOrHeight = 0.5f;
            _canvasScaler.enabled = false;
            ApplyUiMode(log: true);
        }

        private void ApplyUiMode(bool log)
        {
            bool flag = IsVrActive();
            int num = (_config != null) ? _config.UiMode.Value : 0;
            bool flag2 = num switch
            {
                1 => true,
                2 => false,
                _ => !flag,
            };
            if (flag2 == _screenMode && !log)
            {
                return;
            }
            _screenMode = flag2;
            if (_canvas == null || _canvasRect == null)
            {
                return;
            }
            if (flag2)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.worldCamera = null;
                _canvasRect.anchorMin = Vector2.zero;
                _canvasRect.anchorMax = Vector2.one;
                _canvasRect.pivot = new Vector2(0.5f, 0.5f);
                _canvasRect.offsetMin = Vector2.zero;
                _canvasRect.offsetMax = Vector2.zero;
                _canvasRect.localRotation = Quaternion.identity;
                _canvasRect.localScale = Vector3.one;
                _canvasRect.localPosition = Vector3.zero;
                if (_canvasScaler != null)
                {
                    _canvasScaler.enabled = true;
                }
            }
            else
            {
                _canvas.renderMode = RenderMode.WorldSpace;
                if (_canvasScaler != null)
                {
                    _canvasScaler.enabled = false;
                }
                _canvasRect.anchorMin = _canvasRect.anchorMax = new Vector2(0.5f, 0.5f);
                _canvasRect.pivot = new Vector2(0.5f, 0.5f);
                _canvasRect.sizeDelta = new Vector2(2000f, 1200f);
                _canvasRect.localScale = Vector3.one * 0.001f;
                _canvas.worldCamera = ResolveViewCamera();
                _snap = true;
            }
            if (log)
            {
                string text = num switch
                {
                    1 => "forced PC",
                    2 => "forced VR",
                    _ => "auto",
                };
                Plugin.Log.LogInfo("Nonsense UI mode: " + (_screenMode ? "PC screen-space" : "VR world-space") + " (" + text + ", headset " + (flag ? "active" : "not active") + ").");
            }
        }

        internal static bool IsVrActive()
        {
            try
            {
                if (XRSettings.isDeviceActive)
                {
                    return true;
                }
                string loadedDeviceName = XRSettings.loadedDeviceName;
                if (!string.IsNullOrEmpty(loadedDeviceName) && loadedDeviceName.IndexOf("None", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return true;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("Nonsense XR detection failed: " + ex.Message);
            }
            return false;
        }

        private void BuildPointer()
        {
            _pointerMaterial = new Material(FindShader(new string[] { "Sprites/Default", "UI/Default", "Unlit/Color" }))
            {
                color = Color.white
            };
            _pointerMaterial.renderQueue = 4100;
            GameObject gameObject = new GameObject("NonsensePointerLine");
            gameObject.transform.SetParent(base.transform, false);
            _pointerLine = gameObject.AddComponent<LineRenderer>();
            _pointerLine.positionCount = 2;
            _pointerLine.useWorldSpace = true;
            _pointerLine.startWidth = 0.0022f;
            _pointerLine.endWidth = 0.0012f;
            _pointerLine.numCapVertices = 6;
            _pointerLine.numCornerVertices = 2;
            _pointerLine.alignment = LineAlignment.View;
            _pointerLine.shadowCastingMode = ShadowCastingMode.Off;
            _pointerLine.receiveShadows = false;
            _pointerLine.material = _pointerMaterial;
            _pointerLine.sortingOrder = 310;
            _pointerLine.enabled = false;

            BuildMenuArrowCursor();
        }

        private void BuildMenuArrowCursor()
        {
            if (_menuCursorObj != null) return;

            Vector2 pivot;
            Texture2D tex = Win32DesktopBridge.ExtractSystemArrowCursor(out pivot);
            if (tex == null)
            {
                tex = BuildFallbackArrowCursorTexture();
                pivot = new Vector2(0.05f, 0.95f);
            }

            _menuCursorSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, 100f);

            _menuCursorObj = new GameObject("NonsenseMenuArrowCursor");
            _menuCursorObj.transform.SetParent(base.transform, false);
            Canvas c = _menuCursorObj.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            c.sortingOrder = 520;

            RectTransform crt = _menuCursorObj.GetComponent<RectTransform>();
            crt.sizeDelta = new Vector2(28f, 28f);
            crt.pivot = pivot;
            crt.localScale = Vector3.one * 0.00095f;

            Image img = crt.gameObject.AddComponent<Image>();
            img.sprite = _menuCursorSprite;
            img.color = Color.white;
            img.raycastTarget = false;

            Shader uiShader = FindShader(new string[] { "UI/Default", "Sprites/Default" });
            if (uiShader != null)
            {
                _menuCursorMaterial = new Material(uiShader);
                _menuCursorMaterial.renderQueue = 4500;
                if (_menuCursorMaterial.HasProperty("_ZTest"))
                    _menuCursorMaterial.SetFloat("_ZTest", (float)CompareFunction.Always);
                img.material = _menuCursorMaterial;
            }

            _menuCursorObj.SetActive(false);
        }

        private static Texture2D BuildFallbackArrowCursorTexture()
        {
            string[] mask =
            {
                "B...............",
                "BB..............",
                "BWB.............",
                "BWWB............",
                "BWWWB...........",
                "BWWWWB..........",
                "BWWWWWB.........",
                "BWWWWWWB........",
                "BWWWWWWWB.......",
                "BWWWWWWWWB......",
                "BWWWWWWBBBB.....",
                "BWWBWWB.........",
                "BWB.BWWB........",
                "BB..BWWB........",
                "B....BWWB.......",
                ".....BBBB......."
            };
            int w = 16, h = 16;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            for (int y = 0; y < h; y++)
            {
                string row = mask[h - 1 - y];
                for (int x = 0; x < w; x++)
                {
                    char ch = row[x];
                    Color col = ch == 'W' ? Color.white : (ch == 'B' ? Color.black : Color.clear);
                    tex.SetPixel(x, y, col);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Shader FindShader(params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                Shader shader = Shader.Find(names[i]);
                if (shader != null)
                {
                    return shader;
                }
            }
            return Shader.Find("UI/Default");
        }

        internal static Camera ResolveViewCamera()
        {
            if (_cachedFrame == Time.frameCount && _cachedCamera != null)
            {
                return _cachedCamera;
            }
            Camera main = Camera.main;
            if (XRSettings.isDeviceActive)
            {
                _cachedFrame = Time.frameCount;
                _cachedCamera = main;
                return main;
            }
            Camera camera = main;
            float num = (main != null) ? main.depth : float.NegativeInfinity;
            foreach (Camera camera2 in Camera.allCameras)
            {
                if (camera2 != null && camera2.isActiveAndEnabled && camera2.targetTexture == null && camera2 != main)
                {
                    string text = camera2.name.ToLowerInvariant();
                    if (!text.Contains("ui") && !text.Contains("hud") && !text.Contains("cursor") && !text.Contains("overlay"))
                    {
                        if (text.Contains("third") || text.Contains("thirdperson") || text.Contains("spectator") || text.Contains("tp camera"))
                        {
                            camera = camera2;
                            break;
                        }
                        if (camera2.depth > num + 0.001f)
                        {
                            num = camera2.depth;
                            camera = camera2;
                        }
                    }
                }
            }
            if (camera != _lastViewCamera)
            {
                _lastViewCamera = camera;
                Plugin.Log.LogInfo("Nonsense view camera: " + ((camera != null) ? (camera.name + " (depth " + camera.depth + ")") : "none"));
            }
            _cachedFrame = Time.frameCount;
            _cachedCamera = camera;
            if (camera == null)
            {
                return main;
            }
            return camera;
        }

        private void Update()
        {
            SubscribeTextInput();
            SpoofState.Tick();

            // A rebind row is waiting for the next key press. The menu keeps
            // responding (pointer, scrolling, buttons) while we listen; only the
            // global shortcuts and the toggle key are suppressed so the new bind
            // cannot also open/close the menu.
            if (_rebindTarget != null)
            {
                UpdateRebind();
            }

            if (Time.unscaledTime >= _nextModeCheck)
            {
                _nextModeCheck = Time.unscaledTime + 1f;
                ApplyUiMode(false);
            }
            if (_rebuildQueued)
            {
                _rebuildQueued = false;
                if (_open)
                {
                    RebuildWindow();
                }
                ImGuiBridge.Rebuild();
            }
            if (_shopQueryDirty && Time.unscaledTime - _shopQueryTime >= 0.18f)
            {
                _shopQueryDirty = false;
                if (_open)
                {
                    RebuildWindow();
                }
                ImGuiBridge.Rebuild();
            }
            if (_rebindTarget == null)
            {
                HandleToggleInput();
            }
            if (_imguiPopout && !ImGuiBridge.IsOpen) _imguiPopout = false;
            EnforceOneMenu();

            // Runs even when the menu is closed so join/leave/master alerts are
            // visible in game.
            UpdateRoomNotifications();
            NonsenseMenu.Mods.Cosmetics.NewCosmetics.Tick(); // notices cosmetics a game update added
            EnabledModsPage.Tick(this, _config);
            TickWelcome();
            ImGuiBridge.EnsureOverlays(this, _config);
            TickAutoSave();
            PollBackgroundImagePicker();

            if (!_open)
            {
                return;
            }
            if (_window == null)
            {
                CloseMenu();
                return;
            }

            // The rig is destroyed when its owner leaves the room. Close the
            // feed and put the menu back instead of showing a frozen frame.
            if (_spectateOverlay != null && !SpectateController.IsActive)
            {
                StopSpectating();
                ShowToast("Spectate ended", "That player's rig is no longer available.");
            }

            if (_rebindTarget == null)
            {
                HandleKeyboardShortcuts();
            }
            if (!_open)
            {
                // The laser and arrow cursor belong to the Nonsense window. Wave,
                // Handheld, Dear ImGui, Fateful and Flow have their own pointers,
                // so never let this one linger on top of theirs.
                HidePointer();
                return;
            }
            if (_desktopPointer)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            UpdateCanvasTransform(forceSnap: false);
            UpdateRgbTheme();
            UpdateInteraction();
            HandleScroll();
            UpdateLivePlayerList();
        }

        /// <summary>
        /// Diffs the room roster and master client every half second and turns
        /// the changes into notifications. Each event has its own config toggle,
        /// shown on the Notifications page.
        /// </summary>
        private void UpdateRoomNotifications()
        {
            if (Time.unscaledTime < _nextRoomEventCheck)
            {
                return;
            }
            _nextRoomEventCheck = Time.unscaledTime + 0.5f;

            NetworkSystem system = NetworkSystem.Instance;
            if (system == null || !system.InRoom)
            {
                _roomEventsReady = false;
                _knownPlayers.Clear();
                _knownPlayerNames.Clear();
                _knownRoom = string.Empty;
                _knownMaster = string.Empty;
                return;
            }

            NetPlayer local = PlayerActions.LocalPlayer();
            string localId = local != null && !string.IsNullOrEmpty(local.UserId) ? local.UserId : "local";
            bool localMaster = system.IsMasterClient;
            NetPlayer master = system.MasterClient;
            string masterId = master != null && !string.IsNullOrEmpty(master.UserId)
                ? master.UserId
                : (localMaster ? localId : string.Empty);
            string room = system.RoomName ?? string.Empty;
            List<NetPlayer> players = PlayerActions.GetPlayers();

            if (!_roomEventsReady || room != _knownRoom)
            {
                bool changed = _roomEventsReady && room != _knownRoom;
                _roomEventsReady = true;
                _knownRoom = room;
                _knownMaster = masterId;
                _knownPlayers.Clear();
                _knownPlayerNames.Clear();
                RememberPlayers(players);
                if (changed && _config != null && _config.NotifyRoom.Value && !RoomScanner.Running)
                {
                    ShowToast("Room changed", string.IsNullOrEmpty(room) ? "Joined a new room." : room);
                }
                return;
            }

            // A room scan hops between rooms: keep quiet meanwhile.
            bool joinsEnabled = _config != null && _config.NotifyJoins.Value && !RoomScanner.Running;
            bool leavesEnabled = _config != null && _config.NotifyLeaves.Value && !RoomScanner.Running;
            bool modderAlerts = _config != null && _config.NotifyModder.Value;
            var current = new HashSet<string>();
            var joinedNames = new List<string>();
            var joinedPlayers = new List<NetPlayer>();
            for (int i = 0; i < players.Count; i++)
            {
                NetPlayer player = players[i];
                if (player == null || string.IsNullOrEmpty(player.UserId)) continue;
                current.Add(player.UserId);
                _knownPlayerNames[player.UserId] = PlayerActions.SafeName(player);
                if (!_knownPlayers.Contains(player.UserId))
                {
                    joinedNames.Add(PlayerActions.SafeName(player));
                    joinedPlayers.Add(player);
                }
            }

            var leftNames = new List<string>();
            foreach (string id in _knownPlayers)
            {
                if (current.Contains(id)) continue;
                string name;
                leftNames.Add(_knownPlayerNames.TryGetValue(id, out name) && !string.IsNullOrEmpty(name) ? name : id);
            }

            _knownPlayers.Clear();
            foreach (string id in current) _knownPlayers.Add(id);

            if (joinsEnabled && joinedNames.Count > 0)
            {
                ShowToast(
                    joinedNames.Count == 1 ? "Player joined" : "Players joined",
                    DescribeNames(joinedNames));
            }

            if (leavesEnabled && leftNames.Count > 0)
            {
                ShowToast(
                    leftNames.Count == 1 ? "Player left" : "Players left",
                    DescribeNames(leftNames));
            }

            if (modderAlerts && joinedPlayers.Count > 0)
            {
                for (int i = 0; i < joinedPlayers.Count; i++)
                {
                    string summary;
                    if (!PlayerActions.IsFlaggedModder(joinedPlayers[i], out summary)) continue;
                    ShowToast("Possible modder", PlayerActions.SafeName(joinedPlayers[i]) + " - " + summary + ".");
                    break;
                }
            }

            if (masterId != _knownMaster)
            {
                bool hadMaster = !string.IsNullOrEmpty(_knownMaster);
                _knownMaster = masterId;
                if (!hadMaster || _config == null) return;
                if (localMaster && _config.NotifyMaster.Value)
                {
                    ShowToast("You are master client", "You now host this room.");
                }
                else if (!localMaster && _config.NotifyMasterChanges.Value)
                {
                    string name = master != null ? PlayerActions.SafeName(master) : "Another player";
                    ShowToast("Master changed", name + " is now the master client.");
                }
            }
        }

        private void RememberPlayers(List<NetPlayer> players)
        {
            for (int i = 0; i < players.Count; i++)
            {
                NetPlayer player = players[i];
                if (player == null || string.IsNullOrEmpty(player.UserId)) continue;
                _knownPlayers.Add(player.UserId);
                _knownPlayerNames[player.UserId] = PlayerActions.SafeName(player);
            }
        }

        private static string DescribeNames(List<string> names)
        {
            const int max = 4;
            int shown = Mathf.Min(max, names.Count);
            string text = string.Join(", ", names.GetRange(0, shown).ToArray());
            if (names.Count > shown) text += " and " + (names.Count - shown) + " more";
            return text;
        }

        private readonly PlayerListWatcher _playerListWatcher = new PlayerListWatcher();

        private void UpdateLivePlayerList()
        {
            if (_window == null)
            {
                return;
            }
            if (Time.unscaledTime - _lastPlayerListCheck < 0.75f)
            {
                return;
            }
            _lastPlayerListCheck = Time.unscaledTime;
            // Leavers hide their own row (NonsensePlayerView); only newcomers who
            // stayed a couple of seconds, or a new room, rebuild the list. Quick
            // join-and-leave churn no longer refreshes the page.
            if (_playerListWatcher.ShouldRebuild())
            {
                _playerListDirty = true;
            }
            NonsensePage currentPage = _window.CurrentPage;
            if (currentPage == null)
            {
                return;
            }
            string userId;
            if (PlayerActions.IsPlayerPage(currentPage, out userId))
            {
                if (!PlayerActions.PlayerExists(userId))
                {
                    ShowToast("Player left", "That player is no longer in this room.");
                    GoToPlayersPage();
                }
                return;
            }
            if (!PlayerActions.IsPlayerListPage(currentPage) || !_playerListDirty)
            {
                return;
            }
            _playerListDirty = false;
            float scrollNormalized = _window.ScrollNormalized;
            RefreshPlayerList(silent: true);
            if (_window != null)
            {
                _window.ScrollTo(scrollNormalized);
            }
        }

        /// <summary>
        /// Only the menu of the chosen style may be open. A profile load, Reset
        /// Defaults or a config edit can change the style while another menu is
        /// up; that menu is closed here instead of being left stranded.
        /// </summary>
        private void EnforceOneMenu()
        {
            if (_config == null || !_config.SetupDone.Value) return; // welcome screen uses the window
            int style = Mathf.Clamp(_config.MenuStyle.Value, 0, MenuStyles.Names.Length - 1);
            if (style != 2 && ImGuiBridge.IsOpen && !_imguiPopout) ImGuiBridge.SetOpen(false);
            if (style != 3 && _waveMenu != null && _waveMenu.IsOpen) _waveMenu.SetOpen(false);
            if (style != 4 && _fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
            if (style != 5 && _flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
            if (style != 6 && _sketchMenu != null && _sketchMenu.IsOpen) _sketchMenu.SetOpen(false);
            if (style != 11 && _synapseMenu != null && _synapseMenu.IsOpen) _synapseMenu.SetOpen(false);
            if (style != 12 && _onyxMenu != null && _onyxMenu.IsOpen) _onyxMenu.SetOpen(false);
            NonsenseMenu.Menu.Skins.PanelSkin.CloseOthers(style);
            if (style != 0 && _open && !_welcomeActive) CloseMenu();
            if (style != 1 && _handheldMenu != null && _handheldMenu.IsOpen) _handheldMenu.SetOpen(false);
        }

        private void HandleToggleInput()
        {
            bool useRightHand = _config != null && _config.MenuHand.Value == 1;
            int openMode = _config != null ? _config.MenuOpenMode.Value : 0;
            ControllerInputPoller poller = ControllerInputPoller.instance;

            bool handPressed = false;
            if (openMode == 0 || openMode == 3) // Secondary (B/Y)
            {
                handPressed |= VrInput.Held(useRightHand ? VrButton.RightSecondary : VrButton.LeftSecondary);
                if (poller != null)
                {
                    handPressed |= useRightHand
                        ? poller.rightControllerSecondaryButton
                        : poller.leftControllerSecondaryButton;
                }
            }
            if (openMode == 1 || openMode == 3) // Joystick Press (Stick Click)
            {
                handPressed |= VrInput.Held(useRightHand ? VrButton.RightStick : VrButton.LeftStick);
            }
            if (openMode == 2) // Primary (A/X)
            {
                handPressed |= VrInput.Held(useRightHand ? VrButton.RightPrimary : VrButton.LeftPrimary);
                if (poller != null)
                {
                    handPressed |= useRightHand
                        ? poller.rightControllerPrimaryButton
                        : poller.leftControllerPrimaryButton;
                }
            }

            bool keyPressed = false;
            if (Keyboard.current != null)
            {
                Key menuKey = Keybinds.Parse(_config != null ? _config.MenuKey.Value : "F1", Key.F1);
                keyPressed = Keybinds.Pressed(menuKey) || Keyboard.current.insertKey.wasPressedThisFrame;
            }

            // Optional extra VR bind: any of the face buttons, trigger, grip or stick.
            bool buttonPressed = _config != null &&
                VrInput.Pressed(VrInput.Parse(_config.MenuButton.Value));

            // Xbox controller (Controller Play): the Back / View button.
            bool padPressed = NonsenseMenu.Mods.Movement.GamepadInput.MenuHeld;

            bool flag3 = handPressed || keyPressed || buttonPressed || padPressed;
            MenuHeld = handPressed || (_config != null && VrInput.Held(VrInput.Parse(_config.MenuButton.Value)));
            bool anyOpen = _open || ImGuiBridge.IsOpen || (_handheldMenu != null && _handheldMenu.IsOpen) ||
                           (_waveMenu != null && _waveMenu.IsOpen) || (_fatefulMenu != null && _fatefulMenu.IsOpen) ||
                           (_flowMenu != null && _flowMenu.IsOpen) || (_sketchMenu != null && _sketchMenu.IsOpen) ||
            (_synapseMenu != null && _synapseMenu.IsOpen) || (_onyxMenu != null && _onyxMenu.IsOpen) ||
            NonsenseMenu.Menu.Skins.PanelSkin.AnyOpen;
            if (flag3 && !_previousToggle && anyOpen && _config != null && _config.SetupDone.Value)
            {
                // The menu button closes EVERY menu that is open, whatever the style,
                // so a menu left open by a style change can always be closed.
                if (_open) CloseMenu();
                if (ImGuiBridge.IsOpen) ImGuiBridge.SetOpen(false);
                if (_handheldMenu != null && _handheldMenu.IsOpen) _handheldMenu.SetOpen(false);
                    if (_waveMenu != null && _waveMenu.IsOpen) _waveMenu.SetOpen(false);
                if (_fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
                if (_flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
                if (_sketchMenu != null && _sketchMenu.IsOpen) _sketchMenu.SetOpen(false);
                if (_synapseMenu != null && _synapseMenu.IsOpen) _synapseMenu.SetOpen(false);
                if (_onyxMenu != null && _onyxMenu.IsOpen) _onyxMenu.SetOpen(false);
                NonsenseMenu.Menu.Skins.PanelSkin.CloseAll();
            }
            else if (flag3 && !_previousToggle)
            {
                if (_config != null && !_config.SetupDone.Value)
                {
                    // Until a style is picked, the menu button opens the chooser.
                    if (_open) CloseMenu();
                    else ShowWelcome();
                }
                else if (_config != null && _config.MenuStyle.Value == 2)
                {
                    // Dear ImGui style: screen overlay on PC, world panel in VR.
                    if (_open) CloseMenu();
                    if (_handheldMenu != null && _handheldMenu.IsOpen) _handheldMenu.SetOpen(false);
                    if (_waveMenu != null && _waveMenu.IsOpen) _waveMenu.SetOpen(false);
                    if (_fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
                    if (_flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
                    ImGuiBridge.Toggle(this, _config);
                }
                else if (_config != null && _config.MenuStyle.Value == 3 && _waveMenu != null)
                {
                    if (_open) CloseMenu();
                    if (_fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
                    if (_flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
                    _waveMenu.Toggle();
                }
                else if (_config != null && _config.MenuStyle.Value == 4 && _fatefulMenu != null)
                {
                    if (_open) CloseMenu();
                    if (_flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
                    _fatefulMenu.Toggle();
                }
                else if (_config != null && _config.MenuStyle.Value == 5 && _flowMenu != null)
                {
                    if (_open) CloseMenu();
                    if (_waveMenu != null && _waveMenu.IsOpen) _waveMenu.SetOpen(false);
                    if (_fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
                    if (_handheldMenu != null && _handheldMenu.IsOpen) _handheldMenu.SetOpen(false);
                    _flowMenu.Toggle();
                }
                else if (_config != null && _config.MenuStyle.Value == 6 && _sketchMenu != null)
                {
                    if (_open) CloseMenu();
                    if (_waveMenu != null && _waveMenu.IsOpen) _waveMenu.SetOpen(false);
                    if (_fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
                    if (_flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
                    if (_handheldMenu != null && _handheldMenu.IsOpen) _handheldMenu.SetOpen(false);
                    _sketchMenu.Toggle();
                }
                else if (_config != null && _config.MenuStyle.Value == NonsenseMenu.Menu.Skins.SynapseMenu.Style && _synapseMenu != null)
                {
                    if (_open) CloseMenu();
                    if (ImGuiBridge.IsOpen) ImGuiBridge.SetOpen(false);
                    if (_waveMenu != null && _waveMenu.IsOpen) _waveMenu.SetOpen(false);
                    if (_fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
                    if (_flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
                    if (_sketchMenu != null && _sketchMenu.IsOpen) _sketchMenu.SetOpen(false);
                    if (_handheldMenu != null && _handheldMenu.IsOpen) _handheldMenu.SetOpen(false);
                    NonsenseMenu.Menu.Skins.PanelSkin.CloseAll();
                    _synapseMenu.Toggle();
                }
                else if (_config != null && _config.MenuStyle.Value == NonsenseMenu.Menu.Skins.OnyxMenu.Style && _onyxMenu != null)
                {
                    if (_open) CloseMenu();
                    if (ImGuiBridge.IsOpen) ImGuiBridge.SetOpen(false);
                    if (_waveMenu != null && _waveMenu.IsOpen) _waveMenu.SetOpen(false);
                    if (_fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
                    if (_flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
                    if (_sketchMenu != null && _sketchMenu.IsOpen) _sketchMenu.SetOpen(false);
                    if (_synapseMenu != null && _synapseMenu.IsOpen) _synapseMenu.SetOpen(false);
                    if (_handheldMenu != null && _handheldMenu.IsOpen) _handheldMenu.SetOpen(false);
                    NonsenseMenu.Menu.Skins.PanelSkin.CloseAll();
                    _onyxMenu.Toggle();
                }
                else if (_config != null && NonsenseMenu.Menu.Skins.PanelSkin.For(_config.MenuStyle.Value) != null)
                {
                    if (_open) CloseMenu();
                    if (ImGuiBridge.IsOpen) ImGuiBridge.SetOpen(false);
                    if (_waveMenu != null && _waveMenu.IsOpen) _waveMenu.SetOpen(false);
                    if (_fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
                    if (_flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
                    if (_sketchMenu != null && _sketchMenu.IsOpen) _sketchMenu.SetOpen(false);
                    if (_synapseMenu != null && _synapseMenu.IsOpen) _synapseMenu.SetOpen(false);
                    if (_onyxMenu != null && _onyxMenu.IsOpen) _onyxMenu.SetOpen(false);
                    if (_handheldMenu != null && _handheldMenu.IsOpen) _handheldMenu.SetOpen(false);
                    NonsenseMenu.Menu.Skins.PanelSkin.CloseOthers(_config.MenuStyle.Value);
                    NonsenseMenu.Menu.Skins.PanelSkin.For(_config.MenuStyle.Value).Toggle();
                }
                else if (_config != null && _config.MenuStyle.Value == 1 && _handheldMenu != null)
                {
                    if (_open) CloseMenu();
                    if (_fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
                    if (_flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
                    _handheldMenu.Toggle();
                }
                else if (_open)
                {
                    CloseMenu();
                }
                else
                {
                    if (_handheldMenu != null && _handheldMenu.IsOpen) _handheldMenu.SetOpen(false);
                    if (_waveMenu != null && _waveMenu.IsOpen) _waveMenu.SetOpen(false);
                    if (_fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
                    if (_flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
                    if (_sketchMenu != null && _sketchMenu.IsOpen) _sketchMenu.SetOpen(false);
                    if (_synapseMenu != null && _synapseMenu.IsOpen) _synapseMenu.SetOpen(false);
                    if (_onyxMenu != null && _onyxMenu.IsOpen) _onyxMenu.SetOpen(false);
                    NonsenseMenu.Menu.Skins.PanelSkin.CloseAll();
                    OpenMenu();
                }
            }
            _previousToggle = flag3;
        }

        private void HandleKeyboardShortcuts()
        {
            Keyboard current = Keyboard.current;
            if (current == null)
            {
                return;
            }
            if (!current.escapeKey.wasPressedThisFrame)
            {
                if (_window == null) return;

                if ((current.enterKey.wasPressedThisFrame || current.numpadEnterKey.wasPressedThisFrame) &&
                    _window.TextFieldFocused)
                {
                    _window.CommitTextField();
                    return;
                }

                if (current.backspaceKey.wasPressedThisFrame && _window.IsTyping)
                {
                    _window.HandleBackspace();
                }
                return;
            }
            if (_window != null && _window.IsTyping)
            {
                _window.BlurInput();
                return;
            }
            CloseMenu();
        }

        private void OpenMenu()
        {
            if (_open)
            {
                return;
            }
            _pages = MenuApp.Build(this, _config, _menuState);
            EnsureTheme();
            RefreshAutoTheme();
            int page = ResolveSavedPage();
            _windowOffset = DefaultWindowOffset;
            _windowRotation = Quaternion.identity;
            _open = true;
            BuildWindow(page);
            if (_window == null)
            {
                _open = false;
                return;
            }
            _window.ScrollTo(_lastScroll);
            Plugin.Log.LogInfo("Nonsense menu opened.");
            base.StopAllCoroutines();
            _window.gameObject.SetActive(true);
            _windowGroup.alpha = 0f;
            _window.transform.localScale = Vector3.one * (MenuWindowScale * 0.97f);
            _hovered = null;
            _pressed = null;
            _draggingSlider = null;
            _previousDown = IsSelectHeld();
            _pointerSmoothed = false;
            _hitSmoothed = false;
            _snap = true;
            UpdateCanvasTransform(forceSnap: true);
            UnlockCursor();
            _playerListSignature = PlayerActions.PlayerSignature();
            _playerListWatcher.MarkBuilt();
            _playerListDirty = false;
            _lastPlayerListCheck = Time.unscaledTime;
            if (_pendingToastTitle != null)
            {
                _window.ShowToast(_pendingToastTitle, _pendingToastMessage);
                _pendingToastTitle = null;
                _pendingToastMessage = null;
            }
            base.StartCoroutine(OpenAnimation());
        }

        /// <summary>
        /// Finds (or rebuilds) the tab that was open when the menu closed.
        ///
        /// Static pages are matched by tag first, then by title. Dynamic pages
        /// (cosmetic categories and per-player pages) do not exist in a freshly
        /// built page list, so they are rebuilt from their tag before falling
        /// back to the Players tab.
        /// </summary>
        private int ResolveSavedPage()
        {
            string tag = _lastPageTag ?? string.Empty;
            string title = _lastPageTitle ?? string.Empty;

            if (!string.IsNullOrEmpty(tag))
            {
                int index = _pages.FindIndex((NonsensePage p) => (p.Tag as string) == tag);
                if (index >= 0)
                {
                    return index;
                }

                // Module settings page (Flight settings, HUD settings, ...).
                if (ModuleSettings.IsSettingsTag(tag))
                {
                    string key = tag.Substring(ModuleSettings.TagPrefix.Length);
                    _pages.Add(ModuleSettings.Build(key, this, _config));
                    return _pages.Count - 1;
                }

                // Generated mod settings page (gear on a mod row).
                if (ModRegistry.IsSettingsTag(tag))
                {
                    string typeName = tag.Substring(ModRegistry.SettingsTagPrefix.Length);
                    Mod settingsMod = ModRegistry.FindByTypeName(typeName);
                    if (settingsMod != null && settingsMod.HasSettings)
                    {
                        _pages.Add(SettingsTidy.Apply(this, settingsMod, ModRegistry.BuildSettingsPage(this, settingsMod)));
                        return _pages.Count - 1;
                    }
                }

                // Cosmetic category tab (Hats, Badges, All cosmetics, ...).
                if (tag.StartsWith(CosmeticBrowser.CategoryTagPrefix, StringComparison.Ordinal))
                {
                    string key = tag.Substring(CosmeticBrowser.CategoryTagPrefix.Length);
                    _pages.Add(CosmeticBrowser.BuildCategoryPage(this, key));
                    return _pages.Count - 1;
                }

                // Per-player page: rebuild it if that player is still here.
                if (tag.StartsWith(PlayerActions.PlayerTagPrefix, StringComparison.Ordinal))
                {
                    string userId = tag.Substring(PlayerActions.PlayerTagPrefix.Length);
                    NetPlayer player = PlayerActions.FindPlayer(userId);
                    if (player != null)
                    {
                        _pages.Add(PlayerActions.BuildPlayerPage(this, player));
                        return _pages.Count - 1;
                    }
                }

                // Report page: same idea, kept only while the player is present.
                if (tag.StartsWith(PlayerActions.ReportTagPrefix, StringComparison.Ordinal))
                {
                    string userId = tag.Substring(PlayerActions.ReportTagPrefix.Length);
                    NetPlayer player = PlayerActions.FindPlayer(userId);
                    if (player != null)
                    {
                        _pages.Add(PlayerActions.BuildReportPage(this, player));
                        return _pages.Count - 1;
                    }
                }
            }

            if (!string.IsNullOrEmpty(title))
            {
                int byTitle = _pages.FindIndex((NonsensePage p) => p.Title == title);
                if (byTitle >= 0)
                {
                    return byTitle;
                }
            }

            int players = _pages.FindIndex((NonsensePage p) => (p.Tag as string) == PlayerActions.PlayersTag);
            if (players >= 0)
            {
                return players;
            }
            return Mathf.Clamp(_lastPage, 0, Mathf.Max(0, _pages.Count - 1));
        }

        private void CloseMenu()
        {
            if (!_open)
            {
                return;
            }

            // Never leave a feed running behind a closed menu.
            if (_spectateOverlay != null)
            {
                StopSpectating();
            }

            _open = false;
            _welcomeActive = false;
            Plugin.Log.LogInfo("Nonsense menu closed.");
            if (_window != null)
            {
                _lastPage = _window.PageIndex;
            }
            if (_window != null)
            {
                _lastScroll = _window.ScrollNormalized;
            }
            SaveCurrentTab();
            ModRegistry.FlushSettingsImmediate();
            try { _config?.File?.Save(); } catch { }
            _shopQuery = string.Empty;
            _shopQueryDirty = false;
            _rebindTarget = null;
            CosmeticShop.Query = string.Empty;
            if (_window != null)
            {
                _window.BlurSearch();
                _window.CloseDropdown();
                _window.CloseDisconnectConfirmation();
                _window.CloseConfirm();
            }
            if (Mouse.current != null)
            {
                Cursor.visible = true;
            }
            RestoreCursor();
            HidePointer();
            if (_hovered != null && _hovered.IsAlive)
            {
                Action<bool> hover = _hovered.Hover;
                if (hover != null)
                {
                    hover(false);
                }
            }
            if (_pressed != null && _pressed.IsAlive)
            {
                Action release = _pressed.Release;
                if (release != null)
                {
                    release();
                }
            }
            _hovered = null;
            _pressed = null;
            _draggingSlider = null;
            _pointerSmoothed = false;
            _hitSmoothed = false;
            _previousDown = false;
            base.StopAllCoroutines();
            if (_window != null)
            {
                base.StartCoroutine(CloseAnimation());
            }
        }

        private IEnumerator OpenAnimation()
        {
            float time = 0f;
            const float duration = 0.16f;
            while (time < duration && _open && _window != null)
            {
                time += Time.unscaledDeltaTime;
                float num = Mathf.Clamp01(time / duration);
                float num2 = num * num * (3f - 2f * num);
                if (_windowGroup != null)
                {
                    _windowGroup.alpha = num2;
                }
                if (_window != null)
                {
                    _window.transform.localScale = Vector3.one * (MenuWindowScale * Mathf.Lerp(0.97f, 1f, num2));
                }
                yield return null;
            }
            if (_open && _windowGroup != null)
            {
                _windowGroup.alpha = 1f;
            }
            if (_open && _window != null)
            {
                _window.transform.localScale = Vector3.one * MenuWindowScale;
            }
        }

        private IEnumerator CloseAnimation()
        {
            float time = 0f;
            const float duration = 0.12f;
            while (time < duration && !_open && _window != null)
            {
                time += Time.unscaledDeltaTime;
                float num = Mathf.Clamp01(time / duration);
                if (_windowGroup != null)
                {
                    _windowGroup.alpha = 1f - num;
                }
                if (_window != null)
                {
                    _window.transform.localScale = Vector3.one * (MenuWindowScale * Mathf.Lerp(1f, 0.97f, num));
                }
                yield return null;
            }
            if (!_open && _window != null)
            {
                _window.gameObject.SetActive(false);
                _window.transform.localScale = Vector3.one * MenuWindowScale;
                if (_windowGroup != null)
                {
                    _windowGroup.alpha = 1f;
                }
            }
        }

        private NonsenseTheme EnsureTheme()
        {
            if (_theme == null)
            {
                _theme = NonsenseTheme.FromConfig(_config);

                _customPalette = NonsenseThemePalette.Parse(_config.CustomPalette.Value);
                if (_customPalette == null)
                {
                    _customPalette = NonsenseThemePalette.FromPreset(
                        NonsenseThemePreset.Find(_config.ThemePreset.Value) ?? NonsenseThemePreset.Default);
                }
            }

            if (!_themeLogged)
            {
                _themeLogged = true;
                Plugin.Log?.LogInfo("Nonsense theme: " + _theme.Name +
                                    " (" + (_theme.IsDark ? "dark" : "light") +
                                    (_config != null && _config.ThemeAuto.Value ? ", auto seasonal" : string.Empty) +
                                    (_theme.ContrastAdjusted ? ", text auto-adjusted for contrast" : string.Empty) + ").");
            }
            return _theme;
        }

        /// <summary>The one live theme instance. It is mutated, never replaced.</summary>
        internal NonsenseTheme Theme
        {
            get { return EnsureTheme(); }
        }

        internal bool ThemeAuto
        {
            get { return _config != null && _config.ThemeAuto.Value; }
        }

        internal bool RgbAccentEnabled
        {
            get { return _config != null && _config.RgbAccentEnabled.Value; }
        }

        internal float RgbAccentSpeed
        {
            get { return _config != null ? _config.RgbAccentSpeed.Value : 0.35f; }
        }

        internal int RgbTargetMode
        {
            get { return _config != null ? _config.RgbTargetMode.Value : 0; }
        }

        internal void SetRgbAccentEnabled(bool enabled)
        {
            if (_config == null) return;
            _config.RgbAccentEnabled.Value = enabled;
            if (!enabled)
            {
                // Restore the saved static theme cleanly when turning RGB off
                if (_config.ThemeAuto.Value)
                {
                    NonsenseThemePreset seasonal = NonsenseThemePreset.ForDate(DateTime.Now) ?? NonsenseThemePreset.Default;
                    _theme?.Apply(seasonal);
                }
                else if (string.Equals(_config.ThemePreset.Value, "Custom", StringComparison.OrdinalIgnoreCase) && _customPalette != null)
                {
                    _theme?.Apply(NonsenseTheme.CustomPreset(_customPalette));
                }
                else
                {
                    NonsenseThemePreset preset = NonsenseThemePreset.Find(_config.ThemePreset.Value) ?? NonsenseThemePreset.Default;
                    _theme?.Apply(preset);
                }
                ApplyThemeLive();
            }
        }

        internal void SetRgbAccentSpeed(float speed)
        {
            if (_config != null) _config.RgbAccentSpeed.Value = Mathf.Clamp(speed, 0.05f, 2.0f);
        }

        internal void SetRgbTargetMode(int mode)
        {
            if (_config == null) return;
            _config.RgbTargetMode.Value = Mathf.Clamp(mode, 0, 2);
            if (!_config.RgbAccentEnabled.Value) return;

            // Reset base theme roles first so switching out of Full Neon restores normal borders
            if (string.Equals(_config.ThemePreset.Value, "Custom", StringComparison.OrdinalIgnoreCase) && _customPalette != null)
                _theme?.Apply(NonsenseTheme.CustomPreset(_customPalette));
            else
                _theme?.Apply(NonsenseThemePreset.Find(_config.ThemePreset.Value) ?? NonsenseThemePreset.Default);
        }

        private void UpdateRgbTheme()
        {
            if (_config == null || !_config.RgbAccentEnabled.Value || _theme == null) return;

            float now = Time.unscaledTime;
            if (now < _nextRgbTick) return;
            _nextRgbTick = now + 0.033f; // ~30 Hz smooth rainbow update with negligible CPU cost

            float speed = Mathf.Clamp(_config.RgbAccentSpeed.Value, 0.05f, 2.0f);
            _rgbHue = (_rgbHue + 0.033f * speed * 0.45f) % 1f;

            Color rgb = Color.HSVToRGB(_rgbHue, 0.82f, 1f);
            _theme.ApplyRgbAccent(rgb, _config.RgbTargetMode.Value);
            UpdatePointerColor();
        }

        internal void BrowseBackgroundImage()
        {
            if (NonsenseBackgroundManager.StartBrowseDialog())
            {
                ShowToast("Image picker", "Choose a PNG or JPG image in the Windows dialog.");
            }
            else
            {
                ShowToast("Image picker", "A file dialog is already open.");
            }
        }

        internal void SelectBackgroundImage(string name)
        {
            if (_config == null) return;
            string clean = string.Equals(name, "None", StringComparison.OrdinalIgnoreCase) ? string.Empty : (name ?? string.Empty);
            _config.BackgroundImagePath.Value = clean;
            NonsenseBackgroundManager.SyncFromConfig(_config, true);
            LinkImGuiBackground(clean.Length > 0);
        }

        /// <summary>
        /// One background for both menus: picking or uploading a picture
        /// shows it in the ImGui window too, and removing it goes back to solid.
        /// </summary>
        private void LinkImGuiBackground(bool hasImage)
        {
            if (_config == null) return;
            if (hasImage) _config.ImGuiBackground.Value = 3;
            else if (_config.ImGuiBackground.Value == 3) _config.ImGuiBackground.Value = 0;
        }

        internal void ClearBackgroundImage()
        {
            if (_config == null) return;
            _config.BackgroundImagePath.Value = string.Empty;
            LinkImGuiBackground(false);
            NonsenseBackgroundManager.SyncFromConfig(_config, true);
            ShowToast("Background", "Cleared custom background image.");
            QueueRebuild();
        }

        private void PollBackgroundImagePicker()
        {
            if (_config == null) return;
            string pickedName;
            string error;
            if (!NonsenseBackgroundManager.TryConsumePendingPick(out pickedName, out error)) return;

            if (!string.IsNullOrEmpty(error))
            {
                ShowToast("Background", "Picker failed: " + error);
                return;
            }
            if (string.IsNullOrEmpty(pickedName)) return;

            _config.BackgroundImagePath.Value = pickedName;
            NonsenseBackgroundManager.SyncFromConfig(_config, true);
            LinkImGuiBackground(true);
            ShowToast("Background loaded", "Loaded \"" + pickedName + "\" into memory.");
            QueueRebuild();
        }

        /// <summary>Opens the appearance tab (presets and the custom picker).</summary>
        public void OpenThemesPage()
        {
            if (ImGuiBridge.IsOpen)
            {
                ImGuiBridge.ShowPage(ThemesPage.Build(this));
                return;
            }
            if (!_open || _window == null)
            {
                return;
            }

            int index = _window.Pages.FindIndex((NonsensePage p) => (p.Tag as string) == ThemesPage.Tag);
            if (index < 0)
            {
                _window.Pages.Add(ThemesPage.Build(this));
                index = _window.Pages.Count - 1;
            }
            _window.NavigateTo(index, recordHistory: true);
        }

        internal NonsenseThemePalette CustomPalette
        {
            get
            {
                EnsureTheme();
                return _customPalette;
            }
        }

        internal int CustomColorIndex
        {
            get { return _customColorIndex; }
            set { _customColorIndex = Mathf.Clamp(value, 0, NonsenseThemePalette.Count - 1); }
        }

        /// <summary>Applies a preset immediately, without rebuilding the window.</summary>
        internal void SelectThemePreset(string name)
        {
            NonsenseThemePreset preset = NonsenseThemePreset.Find(name) ?? NonsenseThemePreset.Default;

            _config.ThemeAuto.Value = false;
            _config.ImGuiColorMode.Value = 0; // Dear ImGui follows the picked theme
            _config.ThemePreset.Value = preset.Name;
            _customPalette = preset.Palette.Clone();
            _config.CustomPalette.Value = _customPalette.Serialize();

            bool adjusted = _theme.Apply(preset);
            SaveThemeConfig();
            ApplyThemeLive();

            Plugin.Log?.LogInfo("Nonsense theme changed to " + _theme.Name + ".");
            if (adjusted)
            {
                ShowToast("Low contrast",
                    "The text color was switched automatically so it stays readable on this background.");
            }
        }

        internal void SetThemeAuto(bool enabled)
        {
            _config.ThemeAuto.Value = enabled;

            if (enabled)
            {
                NonsenseThemePreset seasonal = NonsenseThemePreset.ForDate(DateTime.Now) ?? NonsenseThemePreset.Default;
                _theme.Apply(seasonal);
                ApplyThemeLive();
                ShowToast("Seasonal theme", "Using " + seasonal.Name + " for today's date.");
            }
            else
            {
                SelectThemePreset(_config.ThemePreset.Value);
            }
            SaveThemeConfig();
        }

        /// <summary>Re-checks the date when auto mode is on (startup and each open).</summary>
        private void RefreshAutoTheme()
        {
            if (_config == null || !_config.ThemeAuto.Value || _theme == null) return;

            NonsenseThemePreset seasonal = NonsenseThemePreset.ForDate(DateTime.Now) ?? NonsenseThemePreset.Default;
            if (string.Equals(_theme.Name, seasonal.Name, StringComparison.Ordinal)) return;

            _theme.Apply(seasonal);
            ApplyThemeLive();
        }

        internal Color CustomColor(int index)
        {
            return CustomPalette[Mathf.Clamp(index, 0, NonsenseThemePalette.Count - 1)];
        }

        internal float GetCustomChannel(int index, int channel)
        {
            Color color = CustomColor(index);
            return channel == 0 ? color.r : channel == 1 ? color.g : color.b;
        }

        internal void SetCustomColor(int index, Color color)
        {
            NonsenseThemePalette palette = CustomPalette;
            palette[index] = color;
            ApplyCustomPalette(palette, saveFile: false);
        }

        internal void SetCustomChannel(int index, int channel, float value)
        {
            Color color = CustomColor(index);
            value = Mathf.Clamp01(value);
            if (channel == 0) color.r = value;
            else if (channel == 1) color.g = value;
            else color.b = value;
            SetCustomColor(index, color);
        }

        internal string CustomHex(int index)
        {
            return NonsenseThemePalette.ToHex(CustomColor(index));
        }

        internal void SetCustomHex(string value)
        {
            Color color;
            if (string.IsNullOrEmpty(value)) return;
            if (!value.StartsWith("#")) value = "#" + value;
            if (!ColorUtility.TryParseHtmlString(value, out color)) return;
            SetCustomColor(_customColorIndex, color);
        }

        /// <summary>Applies an edited palette live and marks the theme as Custom.</summary>
        internal void ApplyCustomPalette(NonsenseThemePalette palette, bool saveFile)
        {
            if (palette == null) return;

            _customPalette = palette;
            _config.ThemeAuto.Value = false;
            _config.ThemePreset.Value = "Custom";
            _config.CustomPalette.Value = palette.Serialize();

            _theme.Apply(NonsenseTheme.CustomPreset(palette));
            ApplyThemeLive();
            if (saveFile) SaveThemeConfig();
        }

        /// <summary>Resets the editor palette to the currently selected preset.</summary>
        internal void ResetCustomToPreset()
        {
            NonsenseThemePreset preset = NonsenseThemePreset.Find(_config.ThemePreset.Value);
            if (preset == null || string.Equals(preset.Name, "Custom", StringComparison.Ordinal))
            {
                preset = NonsenseThemePreset.Default;
            }

            _customPalette = preset.Palette.Clone();
            _config.CustomPalette.Value = _customPalette.Serialize();
            ApplyCustomPalette(_customPalette, saveFile: true);
            ShowToast("Reset to preset", "Custom colors reset to " + preset.Name + ".");
        }

        internal void ResetCustomAll()
        {
            _customPalette = NonsenseThemePreset.DefaultPalette.Clone();
            _config.CustomPalette.Value = _customPalette.Serialize();
            _config.ThemePreset.Value = NonsenseThemePreset.Default.Name;
            _config.ThemeAuto.Value = false;
            _theme.Apply(NonsenseThemePreset.Default);
            SaveThemeConfig();
            ApplyThemeLive();
            ShowToast("Reset all", "The default theme and palette are restored.");
        }

        internal void SaveCustomTheme()
        {
            ApplyCustomPalette(CustomPalette, saveFile: true);
            ShowToast("Custom theme saved", "Your palette is now the active theme.");
        }

        private void SaveThemeConfig()
        {
            if (_config == null) return;
            try
            {
                _config.File.Save();
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Nonsense could not save the theme: " + exception.Message);
            }
        }

        /// <summary>
        /// Pushes a theme change into the live UI. Static graphics are repainted
        /// by the binding cache; this only refreshes the few widgets that keep
        /// their own state, plus the 3D pointer.
        /// </summary>
        // True while Dear ImGui is open as a pop-out beside the Wave or handheld menu.
        private bool _imguiPopout;

        /// <summary>
        /// Opens <paramref name="page"/> in the Dear ImGui window next to the
        /// Wave or handheld menu, for things too big for them (typing, colour
        /// pickers, pictures, long lists). The simple menu stays open.
        /// </summary>
        internal void PopOut(NonsensePage page)
        {
            if (_config == null) return;
            if (!ImGuiBridge.Ensure(this, _config))
            {
                ShowToast("Full view unavailable", ImGuiBridge.Problem ?? "Dear ImGui could not start on this PC.");
                return;
            }
            _imguiPopout = true;
            if (!ImGuiBridge.IsOpen) ImGuiBridge.Toggle(this, _config);
            if (page != null) ImGuiBridge.Navigate(page.Tag as string, page.Title);
        }

        internal void SetMenuStyle(int style)
        {
            _imguiPopout = false;
            if (_config == null) return;
            style = Mathf.Clamp(style, 0, MenuStyles.Names.Length - 1);
            _config.MenuStyle.Value = style;
            NonsenseMenu.Menu.Skins.PanelSkin.CloseOthers(style);
            if (style != 3 && _waveMenu != null) _waveMenu.SetOpen(false);
            if (style != 4 && _fatefulMenu != null) _fatefulMenu.SetOpen(false);
            if (style != 5 && _flowMenu != null) _flowMenu.SetOpen(false);
            if (style != 6 && _sketchMenu != null) _sketchMenu.SetOpen(false);
            if (style != 11 && _synapseMenu != null) _synapseMenu.SetOpen(false);
            if (style != 12 && _onyxMenu != null) _onyxMenu.SetOpen(false);
            // Settings only lists rows for the style in use: rebuild it for the new one.
            QueueRebuild();

            if (NonsenseMenu.Menu.Skins.PanelSkin.For(style) != null)
            {
                ImGuiBridge.SetOpen(false);
                CloseMenu();
                if (_handheldMenu != null) _handheldMenu.SetOpen(false);
                NonsenseMenu.Menu.Skins.PanelSkin.For(style).SetOpen(true);
            }
            else if (style == 12)
            {
                ImGuiBridge.SetOpen(false);
                CloseMenu();
                if (_handheldMenu != null) _handheldMenu.SetOpen(false);
                if (_onyxMenu != null) _onyxMenu.SetOpen(true);
            }
            else if (style == 11)
            {
                ImGuiBridge.SetOpen(false);
                CloseMenu();
                if (_handheldMenu != null) _handheldMenu.SetOpen(false);
                if (_synapseMenu != null) _synapseMenu.SetOpen(true);
            }
            else if (style == 6)
            {
                ImGuiBridge.SetOpen(false);
                CloseMenu();
                if (_handheldMenu != null) _handheldMenu.SetOpen(false);
                if (_sketchMenu != null) _sketchMenu.SetOpen(true);
            }
            else if (style == 5)
            {
                ImGuiBridge.SetOpen(false);
                CloseMenu();
                if (_handheldMenu != null) _handheldMenu.SetOpen(false);
                if (_flowMenu != null) _flowMenu.SetOpen(true);
            }
            else if (style == 4)
            {
                ImGuiBridge.SetOpen(false);
                CloseMenu();
                if (_handheldMenu != null) _handheldMenu.SetOpen(false);
                if (_fatefulMenu != null) _fatefulMenu.SetOpen(true);
            }
            else if (style == 3)
            {
                ImGuiBridge.SetOpen(false);
                CloseMenu();
                if (_handheldMenu != null) _handheldMenu.SetOpen(false);
                if (_waveMenu != null) _waveMenu.SetOpen(true);
            }
            else if (style == 2)
            {
                CloseMenu();
                if (_handheldMenu != null) _handheldMenu.SetOpen(false);
                if (!ImGuiBridge.IsOpen) ImGuiBridge.Toggle(this, _config);
                if (!ImGuiBridge.IsOpen)
                {
                    // Could not start (logged + toasted): fall back to the window.
                    _config.MenuStyle.Value = 0;
                    OpenMenu();
                }
            }
            else if (style == 1)
            {
                ImGuiBridge.SetOpen(false);
                CloseMenu();
                if (_handheldMenu != null) _handheldMenu.SetOpen(true);
            }
            else
            {
                ImGuiBridge.SetOpen(false);
                if (_handheldMenu != null) _handheldMenu.SetOpen(false);
                OpenMenu();
            }
        }

        private const string WelcomeTag = "nonsense.welcome";
        private bool _welcomeShown;

        /// <summary>
        /// First-launch chooser: macOS Nonsense Window, Dear ImGui or Glass
        /// Handheld. Shown once when the game is ready; the pick is saved in
        /// "First Run Done" so it never appears again (Settings can reopen it).
        /// </summary>
        private bool _welcomeActive; // the chooser is up in the window (whatever the style)

        internal void ShowWelcome()
        {
            _welcomeShown = true;
            _welcomeActive = true;
            ImGuiBridge.SetOpen(false);
            if (_handheldMenu != null && _handheldMenu.IsOpen) _handheldMenu.SetOpen(false);
            if (_waveMenu != null && _waveMenu.IsOpen) _waveMenu.SetOpen(false);
            if (_fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
            if (_flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
            if (_sketchMenu != null && _sketchMenu.IsOpen) _sketchMenu.SetOpen(false);
            if (_synapseMenu != null && _synapseMenu.IsOpen) _synapseMenu.SetOpen(false);
            if (_onyxMenu != null && _onyxMenu.IsOpen) _onyxMenu.SetOpen(false);
            NonsenseMenu.Menu.Skins.PanelSkin.CloseAll();
            if (!_open) OpenMenu();
            if (_window == null) return;

            NonsensePage page = BuildWelcomePage();
            int index = _window.Pages.FindIndex((NonsensePage p) => (p.Tag as string) == WelcomeTag);
            if (index >= 0) _window.Pages[index] = page;
            else
            {
                _window.Pages.Add(page);
                index = _window.Pages.Count - 1;
            }
            _window.NavigateTo(index, recordHistory: false);
        }

        private NonsensePage BuildWelcomePage()
        {
            var page = new NonsensePage("Welcome to Nonsense", "Pick how your menu looks", NonsenseIcon.Sparkle)
            {
                Tag = WelcomeTag,
                HiddenFromSidebar = true
            };
            page.Section("Choose your menu", "You only see this once. Change it any time in Settings → Appearance → Menu style.")
                .Hero("Nonsense " + PluginInfo.DisplayVersion, "Same mods and settings in every style", "Pick one", NonsenseIcon.Sparkle)
                .Button("macOS Nonsense Window", "Rounded macOS-style window with a sidebar, glass and animations", "Use this",
                    () => ChooseStyle(0))
                .Button("Dear ImGui", "Classic ImGui panel with tabs: on screen with the mouse on PC, laser panel in VR", "Use this",
                    () => ChooseStyle(2))
                .Button("Glass Handheld", "Small wrist and dot menu for VR", "Use this",
                    () => ChooseStyle(1), false)
                .Button("Wave", "Retro pixel menu: tabs on the left, NAME [ON] lines you click with the pointer", "Use this",
                    () => ChooseStyle(3), false)
                .Button("Fateful", "Dark glass menu with a floating window bar, icon sidebar and smooth rows", "Use this",
                    () => ChooseStyle(4), false)
                .Button("Flow", "Dark feature-rich panel: left sidebar with live counts, toggle switches and sliders, grab to move, two-hand grip to resize", "Use this",
                    () => ChooseStyle(5), false)
                .Button("Sketch", "Settings board like the game's own screens: hand-drawn white frame, X / check toggles, paged rows", "Use this",
                    () => ChooseStyle(6), false)
                .Button("Click GUI", "Every tab is its own column side by side, like a block-game client: fold groups, click mods, scroll each column", "Use this",
                    () => ChooseStyle(7), false)
                .Button("Aura", "Dark menu with a soft gradient: icon rail, big pill rows that light up, settings card beside it", "Use this",
                    () => ChooseStyle(8), false)
                .Button("Orbit", "Cards that curve around you in VR with a dock of tabs and a clock underneath", "Use this",
                    () => ChooseStyle(9), false)
                .Button("Template", "The classic hand-held menu: big italic title with the page number, eight long buttons, side page arrows and colour themes", "Use this",
                    () => ChooseStyle(10), false)
                .Button("Synapse", "Hold it in your hand like the classic templates: big rounded rows, stars for favorites, page arrows, touch to press", "Use this",
                    () => ChooseStyle(11), false)
                .Button("Onyx", "Clean desktop-client window: sidebar sections, config and group dropdowns, cards with switches, sliders, dropdowns and colour pickers; Inventory, Configs and a dark / light theme", "Use this",
                    () => ChooseStyle(12), false);
            return page;
        }

        private void ChooseStyle(int style)
        {
            if (_config == null) return;
            _config.SetupDone.Value = true;
            _welcomeActive = false;
            try { _config.File.Save(); } catch { }

            string[] names = { "macOS Nonsense Window", "Glass Handheld", "Dear ImGui", "Wave", "Fateful", "Flow", "Sketch", "Click GUI", "Aura", "Orbit", "Template", "Synapse", "Onyx" };
            if (style == 0)
            {
                _config.MenuStyle.Value = 0;
                if (_window != null) _window.NavigateTo(0, recordHistory: false);
            }
            else
            {
                SetMenuStyle(style);
            }
            ShowToast("Menu style saved", names[Mathf.Clamp(_config.MenuStyle.Value, 0, names.Length - 1)] +
                                          ". Change it any time in Settings → Appearance.");
        }

        private void TickWelcome()
        {
            if (_welcomeShown || _config == null || _config.SetupDone.Value) return;
            if (GorillaTagger.Instance == null || Time.realtimeSinceStartup < 6f) return;
            if (ResolveViewCamera() == null) return;
            ShowWelcome();
        }

        /// <summary>Pages for the Dear ImGui menu (same builder as the Nonsense window).</summary>
        internal List<NonsensePage> BuildPagesForImGui()
        {
            return MenuApp.Build(this, _config, _menuState);
        }

        internal void CloseImGuiMenu()
        {
            ImGuiBridge.SetOpen(false);
        }

        private void ApplyThemeLive()
        {
            if (_window != null) _window.ApplyTheme();
            if (_handheldMenu != null) _handheldMenu.ApplyThemeColors();
            UpdatePointerColor();
        }

        private void BuildWindow(int page)
        {
            if (_canvasRect == null)
            {
                return;
            }
            if (_window != null)
            {
                _window.gameObject.SetActive(false);
                Object.Destroy(_window.gameObject);
                _window = null;
                _windowGroup = null;
            }
            _hovered = null;
            _pressed = null;
            _draggingSlider = null;
            _theme = EnsureTheme();
            GameObject gameObject = new GameObject("NonsenseWindow", new Type[] { typeof(RectTransform) });
            RectTransform rectTransform = (RectTransform)gameObject.transform;
            rectTransform.SetParent(_canvasRect, false);
            rectTransform.localScale = Vector3.one;
            rectTransform.localRotation = Quaternion.identity;
            _windowGroup = gameObject.AddComponent<CanvasGroup>();
            _windowGroup.alpha = 1f;
            _window = gameObject.AddComponent<NonsenseWindow>();
            _window.CloseRequested = CloseMenu;
            _window.RecenterRequested = RecenterMenu;
            _window.Initialize(_canvas, _canvasRect, this, _config, _menuState, _theme, _pages, page);
            _window.SetWindowPosition(_windowOffset);
            _window.SetWindowRotation(_windowRotation);
            if (!_open)
            {
                gameObject.SetActive(false);
            }
            UpdatePointerColor();
        }

        /// <summary>Remembers the window position so a rebuilt window opens where it was left.</summary>
        internal void SetWindowOffset(Vector2 offset)
        {
            _windowOffset = offset;
        }

        private void RebuildWindow()
        {
            int page = (_window != null) ? _window.PageIndex : _lastPage;
            float normalized = (_window != null) ? _window.ScrollNormalized : 1f;
            string text = (_window != null) ? _window.SearchQuery : string.Empty;
            bool flag = _window != null && _window.SearchFocused;
            page = RefreshPagesKeeping(page);
            BuildWindow(page);
            if (_open && _window != null)
            {
                _window.gameObject.SetActive(true);
                if (_windowGroup != null)
                {
                    _windowGroup.alpha = 1f;
                }
                _window.transform.localScale = Vector3.one * MenuWindowScale;
                UpdateCanvasTransform(forceSnap: false);
                if (!string.IsNullOrEmpty(text) || flag)
                {
                    _window.SetSearch(text, flag);
                }
                if (_scrollTopQueued)
                {
                    _scrollTopQueued = false;
                    _window.ScrollTo(1f);
                }
                else
                {
                    _window.ScrollTo(normalized);
                }
            }
            ApplySpectateVisibility();
            if (_pendingToastTitle != null && _open && _window != null)
            {
                _window.ShowToast(_pendingToastTitle, _pendingToastMessage);
                _pendingToastTitle = null;
                _pendingToastMessage = null;
            }
        }

        /// <summary>
        /// Builds the pages again so changed content shows (shop Next / Prev,
        /// shop search, live lists). Stays on the same page, and keeps pages
        /// opened on the fly (mod settings, a player, a cosmetic category).
        /// </summary>
        private int RefreshPagesKeeping(int page)
        {
            List<NonsensePage> old = _window != null ? _window.Pages : _pages;
            NonsensePage current = old != null && page >= 0 && page < old.Count ? old[page] : null;
            List<NonsensePage> fresh;
            try
            {
                fresh = MenuApp.Build(this, _config, _menuState);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Nonsense could not rebuild pages: " + exception.Message);
                return page;
            }
            if (old != null)
            {
                for (int i = 0; i < old.Count; i++)
                {
                    NonsensePage extra = old[i];
                    if (extra == null || fresh.FindIndex(p => SamePage(p, extra)) >= 0) continue;
                    // Cosmetic sections rebuild too (owned / in-cart labels stay current).
                    string extraTag = extra.Tag as string;
                    if (!string.IsNullOrEmpty(extraTag) && extraTag.StartsWith(CosmeticBrowser.CategoryTagPrefix, StringComparison.Ordinal))
                    {
                        try { extra = CosmeticBrowser.BuildCategoryPage(this, extraTag.Substring(CosmeticBrowser.CategoryTagPrefix.Length)); }
                        catch { }
                    }
                    fresh.Add(extra);
                }
            }
            _pages = fresh;
            if (current == null) return Mathf.Clamp(page, 0, Mathf.Max(0, fresh.Count - 1));
            int index = fresh.FindIndex(p => SamePage(p, current));
            return index >= 0 ? index : Mathf.Clamp(page, 0, Mathf.Max(0, fresh.Count - 1));
        }

        private static bool SamePage(NonsensePage a, NonsensePage b)
        {
            if (a == null || b == null) return false;
            string tagA = a.Tag as string, tagB = b.Tag as string;
            if (!string.IsNullOrEmpty(tagA) || !string.IsNullOrEmpty(tagB)) return tagA == tagB;
            return a.Title == b.Title;
        }

        public void QueueRebuild()
        {
            _rebuildQueued = true;
        }

        /// <summary>Rebuild and jump back to the top of the page (used by pagers).</summary>
        public void QueueRebuildTop()
        {
            _scrollTopQueued = true;
            _rebuildQueued = true;
        }

        /// <summary>
        /// Starts listening for the next keyboard key or controller button so a
        /// settings row can change a bind. <paramref name="target"/> is "menu",
        /// "acrobatics", "gungrip", or "mod:TypeName" for an auto-generated mod row.
        /// </summary>
        internal void BeginRebind(string target)
        {
            if (string.IsNullOrEmpty(target))
            {
                return;
            }

            // Stop the search field from eating the key we are about to capture.
            if (_window != null)
            {
                _window.BlurSearch();
            }

            // The trigger/grip that pressed this button is still held; do not
            // treat it as the newly chosen bind.
            VrInput.PrimeHeld();

            _rebindTarget = target;
            _rebindDeadline = Time.unscaledTime + 6f;

            if (IsModTarget(target))
            {
                ShowToast("Rebind", "Press a keyboard key for " + RebindLabel(target) + ". Escape clears it.");
            }
            else if (target == "gungrip")
            {
                ShowToast("Rebind", "Press a keyboard key for the desktop grip. Escape cancels.");
            }
            else
            {
                ShowToast("Rebind", "Press a key or controller button for " + RebindLabel(target) + ".");
            }
        }

        private static bool IsModTarget(string target)
        {
            return !string.IsNullOrEmpty(target) &&
                   target.StartsWith("mod:", StringComparison.Ordinal);
        }

        private static string RebindLabel(string target)
        {
            if (IsModTarget(target))
            {
                Mod mod = ModRegistry.FindByTypeName(target.Substring(4));
                return mod != null ? mod.Name : "this mod";
            }
            return target == "acrobatics" ? "acrobatics"
                : target == "gungrip" ? "the desktop grip"
                : "the menu";
        }

        private void UpdateRebind()
        {
            if (_rebindTarget == null)
            {
                return;
            }

            if (Time.unscaledTime > _rebindDeadline)
            {
                _rebindTarget = null;
                ShowToast("Rebind cancelled", "No key or button pressed, the old bind is unchanged.");
                return;
            }

            Key pressed = Keybinds.CapturePressed();
            bool modTarget = IsModTarget(_rebindTarget);
            bool gripTarget = _rebindTarget == "gungrip";
            Mod mod = modTarget ? ModRegistry.FindByTypeName(_rebindTarget.Substring(4)) : null;

            if (pressed == Key.Escape)
            {
                string clearedLabel = RebindLabel(_rebindTarget);
                _rebindTarget = null;

                if (modTarget && mod != null)
                {
                    // Mod binds use Escape to clear instead of cancel.
                    ModRegistry.SetKey(mod, Key.None);
                    ShowToast("Bind cleared", clearedLabel + " is now unbound.");
                    RefreshPlayerList(true);
                }
                else
                {
                    ShowToast("Rebind cancelled", "The old bind is unchanged.");
                }
                return;
            }

            if (pressed != Key.None)
            {
                if (modTarget)
                {
                    if (mod != null)
                    {
                        ModRegistry.SetKey(mod, pressed);
                    }

                    string modLabel = RebindLabel(_rebindTarget);
                    _rebindTarget = null;
                    ShowToast("Rebind saved", modLabel + " is now " + Keybinds.Name(pressed) + ".");
                    RefreshPlayerList(true);
                    return;
                }

                if (_rebindTarget == "acrobatics")
                {
                    _config.AcrobaticsKey.Value = pressed.ToString();
                }
                else if (gripTarget)
                {
                    // Save the key and switch the desktop grip to keyboard mode
                    // so the new bind actually drives the gun.
                    _config.GunPcGripKey.Value = pressed.ToString();
                    _config.GunPcGrip.Value = 3;
                }
                else
                {
                    _config.MenuKey.Value = pressed.ToString();
                }

                string keyLabel = RebindLabel(_rebindTarget);
                _rebindTarget = null;
                ShowToast("Rebind saved", keyLabel + " is now " + Keybinds.Name(pressed) + ".");

                // Rebuild the page list so the settings row shows the new key
                // straight away (not just after the next menu close/open).
                RefreshPlayerList(true);
                return;
            }

            // Mod binds are keyboard only; a VR trigger is used to click the
            // Bind button and must not become the bind itself. The desktop grip
            // key is keyboard only for the same reason.
            if (modTarget || gripTarget)
            {
                return;
            }

            VrButton vrButton;
            if (!VrInput.CapturePressed(out vrButton))
            {
                return;
            }

            if (_rebindTarget == "acrobatics")
            {
                _config.AcrobaticsButton.Value = VrInput.Format(vrButton);
            }
            else
            {
                _config.MenuButton.Value = VrInput.Format(vrButton);
            }

            string buttonLabel = RebindLabel(_rebindTarget);
            _rebindTarget = null;
            ShowToast("Rebind saved", buttonLabel + " is now " + VrInput.Name(vrButton) + ".");
            RefreshPlayerList(true);
        }

        internal void SetShopQuery(string query)
        {
            query = query ?? string.Empty;
            if (query == _shopQuery)
            {
                return;
            }
            _shopQuery = query;
            CosmeticShop.Query = query;
            _shopQueryDirty = true;
            _shopQueryTime = Time.unscaledTime;
        }

        internal void NotifyPageChanged(NonsensePage page)
        {
            SaveTab(page);
            MenuEvents.RaisePageChanged();

            if (page != null && page.Tag as string == "nonsense.shop")
            {
                return;
            }
            if (CosmeticShop.Query.Length == 0 && _shopQuery.Length == 0)
            {
                return;
            }
            CosmeticShop.Query = string.Empty;
            _shopQuery = string.Empty;
            _shopQueryDirty = false;
            _rebuildQueued = true;
        }

        /// <summary>Stores the tab that is currently visible.</summary>
        private void SaveCurrentTab()
        {
            NonsensePage page = (_window != null) ? _window.CurrentPage : null;
            SaveTab(page);
        }

        /// <summary>Mirrors a tab title/tag into the config file.</summary>
        private void SaveTab(NonsensePage page)
        {
            _lastPageTitle = (page != null) ? (page.Title ?? string.Empty) : string.Empty;
            _lastPageTag = (page != null) ? ((page.Tag as string) ?? string.Empty) : string.Empty;

            if (_config == null)
            {
                return;
            }
            try
            {
                _config.LastPageTag.Value = _lastPageTag;
                _config.LastPageTitle.Value = _lastPageTitle;
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Nonsense could not save the last tab: " + exception.Message);
            }
        }

        public void RefreshPlayerList()
        {
            RefreshPlayerList(silent: false);
        }

        public void RefreshPlayerList(bool silent)
        {
            if (ImGuiBridge.Rebuild())
            {
                return;
            }
            float normalized = (_window != null) ? _window.ScrollNormalized : 1f;
            string text = (_window != null) ? _window.SearchQuery : string.Empty;
            bool flag = _window != null && _window.SearchFocused;
            _pages = MenuApp.Build(this, _config, _menuState);
            // Tag first: keeps cosmetic categories, player pages and module
            // settings pages alive instead of jumping back to Players.
            int num = ResolveSavedPage();
            if (num < 0)
            {
                num = 0;
            }
            if (!_open || _window == null)
            {
                _lastPage = num;
                return;
            }
            BuildWindow(num);
            if (_window != null)
            {
                _window.gameObject.SetActive(true);
                if (_windowGroup != null)
                {
                    _windowGroup.alpha = 1f;
                }
                _window.transform.localScale = Vector3.one * MenuWindowScale;
                UpdateCanvasTransform(forceSnap: false);
                if (!string.IsNullOrEmpty(text) || flag)
                {
                    _window.SetSearch(text, flag);
                }
                _window.ScrollTo(normalized);
            }
            ApplySpectateVisibility();
            _playerListSignature = PlayerActions.PlayerSignature();
            _playerListWatcher.MarkBuilt();
            _playerListDirty = false;
            if (!silent)
            {
                int count = PlayerActions.GetPlayers().Count;
                ShowToast("Player list", (count == 0) ? "No other players in this room." : ("Found " + count + ((count == 1) ? " other player." : " other players.")));
            }
        }

        private void GoToPlayersPage()
        {
            if (_window != null)
            {
                int num = _window.Pages.FindIndex((NonsensePage p) => p.Tag as string == "nonsense.players");
                if (num >= 0)
                {
                    _window.NavigateTo(num, recordHistory: false);
                }
            }
        }

        /// <summary>
        /// Opens the live spectate window for one player.
        ///
        /// Only the feed camera moves: the local player, hands and game camera
        /// stay exactly where they are, so this is safe in VR and nothing about
        /// the local position is sent to the server.
        /// </summary>
        internal void StartSpectating(NetPlayer player)
        {
            if (!_open || _window == null || _canvasRect == null || _theme == null || player == null)
            {
                return;
            }

            VRRig rig = PlayerActions.FindRigObject(player);
            if (rig == null)
            {
                ShowToast("Spectate", "That player's rig is not ready yet.");
                return;
            }

            if (_spectateOverlay != null) StopSpectating();

            string name = PlayerActions.SafeName(player);
            SpectateController controller = SpectateController.Begin(rig, _canvas);
            if (controller == null)
            {
                ShowToast("Spectate", "Could not start the spectate camera.");
                return;
            }

            if (_window != null)
            {
                _window.CloseDropdown();
                _window.CloseConfirm();
                _window.BlurSearch();

                // Hide before registering: OnDisable closes the dropdown, which
                // also clears every Overlay interactable. Registering first
                // would lose the spectate buttons immediately.
                _window.gameObject.SetActive(false);
            }

            _spectateOverlay = NonsenseSpectateOverlay.Create(
                _canvasRect, _theme, controller, name, StopSpectating);
            _spectateOverlay.SetPosition(_windowOffset);
            _spectateOverlay.RegisterWith(_window);
            _spectateOverlay.transform.SetAsLastSibling();

            _hovered = null;
            _pressed = null;
            _draggingSlider = null;
            Plugin.Log.LogInfo("Spectating " + name + ".");
        }

        /// <summary>Closes the spectate feed and restores the menu window.</summary>
        internal void StopSpectating()
        {
            if (_spectateOverlay != null)
            {
                _spectateOverlay.Dispose();
                Object.Destroy(_spectateOverlay.gameObject);
                _spectateOverlay = null;
            }

            SpectateController.StopActive();

            if (_window != null && _open)
            {
                _window.gameObject.SetActive(true);
                _window.transform.localScale = Vector3.one * MenuWindowScale;
            }

            _hovered = null;
            _pressed = null;
            _draggingSlider = null;
        }

        /// <summary>
        /// A rebuild replaces the window (and its interactable list), so the
        /// spectate buttons must attach to the new window and the new window
        /// must be hidden again.
        /// </summary>
        private void ApplySpectateVisibility()
        {
            if (_spectateOverlay == null || _window == null) return;

            _window.gameObject.SetActive(false);
            _spectateOverlay.RegisterWith(_window);
            _spectateOverlay.transform.SetAsLastSibling();
        }

        public void OpenPlayerPage(NetPlayer player)
        {
            if (player != null && ImGuiBridge.IsOpen)
            {
                PlayerActions.Select(player.UserId);
                ImGuiBridge.ShowPage(PlayerActions.BuildPlayerPage(this, player));
                return;
            }
            if (!_open || _window == null || player == null)
            {
                return;
            }
            PlayerActions.Select(player.UserId);
            string tag = PlayerActions.PlayerTag(player.UserId);
            NonsensePage nonsensePage = PlayerActions.BuildPlayerPage(this, player);
            int num = _window.Pages.FindIndex((NonsensePage p) => p.Tag as string == tag);
            if (num >= 0)
            {
                _window.Pages[num] = nonsensePage;
            }
            else
            {
                _window.Pages.Add(nonsensePage);
                num = _window.Pages.Count - 1;
            }
            if (num == _window.PageIndex)
            {
                _window.SetPage(num, animate: false);
                return;
            }
            _window.NavigateTo(num, recordHistory: true);
        }

        public void OpenPlayerCustomPropsPage(NetPlayer player)
        {
            if (player != null && ImGuiBridge.IsOpen)
            {
                ImGuiBridge.ShowPage(PlayerActions.BuildCustomPropsPage(this, player));
                return;
            }
            if (!_open || _window == null || player == null)
            {
                return;
            }
            string tag = PlayerActions.CustomPropsTag(player.UserId);
            NonsensePage nonsensePage = PlayerActions.BuildCustomPropsPage(this, player);
            int num = _window.Pages.FindIndex((NonsensePage p) => p.Tag as string == tag);
            if (num >= 0)
            {
                _window.Pages[num] = nonsensePage;
            }
            else
            {
                _window.Pages.Add(nonsensePage);
                num = _window.Pages.Count - 1;
            }
            if (num == _window.PageIndex)
            {
                _window.SetPage(num, animate: false);
                return;
            }
            _window.NavigateTo(num, recordHistory: true);
        }


        public void OpenReportPage(NetPlayer player)
        {
            if (player != null && ImGuiBridge.IsOpen)
            {
                ImGuiBridge.ShowPage(PlayerActions.BuildReportPage(this, player));
                return;
            }
            if (!_open || _window == null || player == null)
            {
                return;
            }
            string tag = PlayerActions.ReportTag(player.UserId);
            NonsensePage nonsensePage = PlayerActions.BuildReportPage(this, player);
            int num = _window.Pages.FindIndex((NonsensePage p) => p.Tag as string == tag);
            if (num >= 0)
            {
                _window.Pages[num] = nonsensePage;
            }
            else
            {
                _window.Pages.Add(nonsensePage);
                num = _window.Pages.Count - 1;
            }
            if (num == _window.PageIndex)
            {
                _window.SetPage(num, animate: false);
                return;
            }
            _window.NavigateTo(num, recordHistory: true);
        }



        public void RefreshPlayerPage(NetPlayer player)
        {
            if (player != null && ImGuiBridge.IsOpen)
            {
                ImGuiBridge.ShowPage(PlayerActions.BuildPlayerPage(this, player));
                return;
            }
            if (!_open || _window == null || player == null)
            {
                return;
            }
            string tag = PlayerActions.PlayerTag(player.UserId);
            int num = _window.Pages.FindIndex((NonsensePage p) => p.Tag as string == tag);
            if (num >= 0)
            {
                _window.Pages[num] = PlayerActions.BuildPlayerPage(this, player);
                if (num == _window.PageIndex)
                {
                    _window.SetPage(num, animate: false);
                }
            }
        }

        /// <summary>
        /// Opens a page by tag, falling back to its title. Used by module settings
        /// pages to return to their module tab.
        /// </summary>
        public void OpenPage(string tag, string fallbackTitle)
        {
            if (ImGuiBridge.Navigate(tag, fallbackTitle))
            {
                return;
            }
            if (!_open || _window == null)
            {
                return;
            }

            int index = -1;
            if (!string.IsNullOrEmpty(tag))
            {
                index = _window.Pages.FindIndex((NonsensePage p) => (p.Tag as string) == tag);
            }
            if (index < 0 && !string.IsNullOrEmpty(fallbackTitle))
            {
                index = _window.Pages.FindIndex((NonsensePage p) => p.Title == fallbackTitle);
            }
            if (index >= 0)
            {
                _window.NavigateTo(index, recordHistory: true);
            }
        }

        /// <summary>
        /// Opens (or refreshes) the settings page for a module and selects it.
        /// The page is added on demand so the sidebar is not cluttered with one
        /// tab per slider group.
        /// </summary>
        /// <summary>
        /// Opens (or refreshes) the settings page for a generated mod and
        /// selects it. Only one such page is visible at a time because the page
        /// replaces the current view instead of opening a floating panel.
        /// </summary>
        public void OpenModSettings(Mod mod)
        {
            if (mod != null && ImGuiBridge.IsOpen)
            {
                ImGuiBridge.ShowPage(SettingsTidy.Apply(this, mod, ModRegistry.BuildSettingsPage(this, mod)));
                return;
            }
            if (!_open || _window == null || mod == null) return;

            NonsensePage page = SettingsTidy.Apply(this, mod, ModRegistry.BuildSettingsPage(this, mod));
            if (page == null) return;

            string tag = ModRegistry.SettingsTag(mod);
            int index = _window.Pages.FindIndex((NonsensePage p) => (p.Tag as string) == tag);
            if (index >= 0)
            {
                _window.Pages[index] = page;
            }
            else
            {
                _window.Pages.Add(page);
                index = _window.Pages.Count - 1;
            }

            if (index == _window.PageIndex)
            {
                _window.SetPage(index, animate: false);
                return;
            }
            _window.NavigateTo(index, recordHistory: true);
        }

        public void OpenModuleSettings(string key)
        {
            if (!string.IsNullOrEmpty(key) && ImGuiBridge.IsOpen)
            {
                ImGuiBridge.ShowPage(ModuleSettings.Build(key, this, _config));
                return;
            }
            if (!_open || _window == null || string.IsNullOrEmpty(key))
            {
                return;
            }

            string tag = ModuleSettings.Tag(key);
            NonsensePage page = ModuleSettings.Build(key, this, _config);
            int index = _window.Pages.FindIndex((NonsensePage p) => (p.Tag as string) == tag);
            if (index >= 0)
            {
                _window.Pages[index] = page;
            }
            else
            {
                _window.Pages.Add(page);
                index = _window.Pages.Count - 1;
            }

            if (index == _window.PageIndex)
            {
                _window.SetPage(index, animate: false);
                return;
            }
            _window.NavigateTo(index, recordHistory: true);
        }

        public void OpenCosmeticsPage()
        {
            if (ImGuiBridge.Navigate("nonsense.cosmetics", "Cosmetics"))
            {
                return;
            }
            if (!_open || _window == null)
            {
                return;
            }
            int num = _window.Pages.FindIndex((NonsensePage p) => p.Tag as string == "nonsense.cosmetics");
            if (num < 0)
            {
                num = _window.Pages.FindIndex((NonsensePage p) => p.Title == "Cosmetics");
            }
            if (num >= 0)
            {
                _window.NavigateTo(num, recordHistory: true);
            }
        }

        public void OpenCosmeticsShop()
        {
            if (ImGuiBridge.Navigate("nonsense.shop", null))
            {
                return;
            }
            if (!_open || _window == null)
            {
                return;
            }
            int num = _window.Pages.FindIndex((NonsensePage p) => p.Tag as string == "nonsense.shop");
            if (num >= 0)
            {
                _window.NavigateTo(num, recordHistory: true);
            }
        }

        public void OpenCosmeticsCategory(string categoryKey)
        {
            if (ImGuiBridge.IsOpen)
            {
                ImGuiBridge.ShowPage(CosmeticBrowser.BuildCategoryPage(this, categoryKey));
                return;
            }
            if (!_open || _window == null)
            {
                return;
            }
            string tag = CosmeticBrowser.CategoryTag(categoryKey);
            NonsensePage nonsensePage = CosmeticBrowser.BuildCategoryPage(this, categoryKey);
            int num = _window.Pages.FindIndex((NonsensePage p) => p.Tag as string == tag);
            if (num >= 0)
            {
                _window.Pages[num] = nonsensePage;
            }
            else
            {
                _window.Pages.Add(nonsensePage);
                num = _window.Pages.Count - 1;
            }
            if (num == _window.PageIndex)
            {
                _window.SetPage(num, animate: false);
                return;
            }
            _window.NavigateTo(num, recordHistory: true);
        }



        /// <summary>The macOS window is open.</summary>
        internal bool WindowOpen { get { return _open; } }

        private void OpenWindowRightClick(NonsenseInteractable target)
        {
            var items = new List<RightClickMenu.Item>();
            string title = null;
            if (target != null)
            {
                string name = NonsenseMenu.Menu.Skins.PageLines.Clean(target.TipTitle);
                Mod mod = string.IsNullOrEmpty(name) ? null : ModRegistry.Find(name);
                if (mod != null)
                {
                    title = mod.Name;
                    items.AddRange(RightClickMenu.ForMod(this, mod, null, () => OpenModSettings(mod)));
                }
                else
                {
                    title = name;
                    if (target.Click != null && target.Enabled) items.Add(RightClickMenu.Row("Select", target.Click));
                    if (!string.IsNullOrEmpty(name)) items.Add(RightClickMenu.Row("Copy text", () => GUIUtility.systemCopyBuffer = name));
                }
                items.Add(RightClickMenu.Line());
            }
            items.Add(RightClickMenu.Row("Back", GoBack));
            items.Add(RightClickMenu.StyleRow(this));
            items.Add(RightClickMenu.Row("Re-center window", RecenterMenu));
            items.Add(RightClickMenu.Row("Close menu", CloseMenu, true));
            RightClickMenu.Show(title, items);
        }

        public void GoBack()
        {
            if (ImGuiBridge.Back())
            {
                return;
            }
            if (_window != null)
            {
                _window.GoBack();
            }
        }

        public void RecenterMenu()
        {
            ImGuiBridge.Recenter();
            _snap = true;
            _windowOffset = DefaultWindowOffset;
            _windowRotation = Quaternion.identity;
            _windowDragging = false;
            _windowRolling = false;
            if (_window != null)
            {
                _window.SetWindowPosition(DefaultWindowOffset);
                _window.SetWindowRotation(Quaternion.identity);
            }
            if (_open)
            {
                UpdateCanvasTransform(forceSnap: true);
            }
            if (_window != null)
            {
                _window.ScrollToTop();
            }
        }

        public void ToggleSidebar()
        {
            if (_window != null)
            {
                _window.ToggleSidebar();
            }
        }

        /// <summary>
        /// Every notification goes the same way (Wave pixel lines or ImGui
        /// notifications only when you picked them), so PC and VR show the
        /// same cards whether a menu is open or not.
        /// </summary>
        public void ShowToast(string title, string message)
        {
            StandaloneNotificationOverlay.Notify(title, message);
        }

        public void ShowConfirm(string title, string message, string confirmText, Action onConfirm)
        {
            if (ImGuiBridge.Confirm(title, message, confirmText, onConfirm))
            {
                return;
            }
            if (!_open || _window == null)
            {
                return;
            }
            _window.ShowConfirm(title, message, confirmText, onConfirm);
        }

        internal string AutoSaveStatusText()
        {
            if (_config == null || !_config.AutoSave.Value) return "Off";
            if (_lastSaveTimestamp < 0f) return "On · Waiting for changes";
            int ago = Mathf.Max(0, Mathf.RoundToInt(Time.unscaledTime - _lastSaveTimestamp));
            return ago <= 2 ? "On · Saved just now" : "On · Saved " + ago + "s ago";
        }

        private void TickAutoSave()
        {
            if (_config == null) return;

            bool hasPending = _config.IsDirty || ModRegistry.HasDirtySettings;
            if (!hasPending) return;

            if (_nextAutoSaveAt <= 0f)
            {
                // Config writes are batched (no instant save per change), so even
                // with Auto Save off pending changes still reach the disk, less often.
                float interval = _config.AutoSave.Value ? Mathf.Clamp(_config.AutoSaveInterval.Value, 2f, 60f) : 30f;
                _nextAutoSaveAt = Time.unscaledTime + interval;
                return;
            }

            if (Time.unscaledTime >= _nextAutoSaveAt)
            {
                PerformSaveSilent();
            }
        }

        private void PerformSaveSilent()
        {
            if (_config == null) return;
            ModRegistry.FlushSettingsImmediate();
            try
            {
                _config.File.Save();
                _config.IsDirty = false;
                _lastSaveTimestamp = Time.unscaledTime;
                _nextAutoSaveAt = 0f;
            }
            catch { }
        }

        public void SaveAllSettings()
        {
            ModRegistry.SaveAll();
            if (_config != null)
            {
                try
                {
                    _config.File.Save();
                    _config.IsDirty = false;
                    _lastSaveTimestamp = Time.unscaledTime;
                    _nextAutoSaveAt = 0f;
                }
                catch { }
            }
            ShowToast("Settings saved", "All menu, theme, and mod settings saved to disk.");
        }

        public void RestoreDefaults()
        {
            _config.ResetDefaults();
            try { _config.File.Save(); } catch { }
            _pendingToastTitle = "Settings restored";
            _pendingToastMessage = "Nonsense defaults have been reapplied.";
            QueueRebuild();
            RecenterMenu();
        }

        private void UpdateCanvasTransform(bool forceSnap)
        {
            if (_screenMode)
            {
                _snap = false;
                return;
            }
            Camera camera = ResolveViewCamera();
            if (camera == null)
            {
                return;
            }
            _canvas.worldCamera = camera;
            float num = Mathf.Max(0.3f, _config.Distance.Value);
            float num2 = XRSettings.isDeviceActive ? 0.00145f : 0.0013f;
            float num3 = Mathf.Clamp(num / 0.95f, 0.35f, 1.7f);
            _canvasRect.localScale = Vector3.one * (_config.Scale.Value * num2 * num3 * MenuAnchor.PlayerScale);
            // A teleport (map change, teleport mods): the view jumped several metres
            // in one frame, so bring the menu along instead of leaving it behind.
            Vector3 viewPosition = camera.transform.position;
            bool teleported = _hasLastView && (viewPosition - _lastView).sqrMagnitude > 6f * 6f;
            _lastView = viewPosition;
            _hasLastView = true;
            if (forceSnap || _snap || teleported)
            {
                SnapCanvasPose(camera);
                _snap = false;
                return;
            }
            if (_config.FollowHead.Value)
            {
                Vector3 position;
                Quaternion rotation;
                MenuAnchor.GetPose(_config, camera, out position, out rotation);
                float t = 1f - Mathf.Exp(-9f * Time.unscaledDeltaTime);
                _canvasRect.position = Vector3.Lerp(_canvasRect.position, position, t);
                _canvasRect.rotation = Quaternion.Slerp(_canvasRect.rotation, rotation, t);
                return;
            }
            if (MenuAnchor.NeedsReanchor(_config, _canvasRect.position, camera.transform.position))
            {
                SnapCanvasPose(camera);
            }
        }

        private void SnapCanvasPose(Camera camera)
        {
            Vector3 position;
            Quaternion rotation;
            MenuAnchor.GetPose(_config, camera, out position, out rotation);
            _canvasRect.position = position;
            _canvasRect.rotation = rotation;
        }

        private void UpdateInteraction()
        {
            Vector3 vector;
            bool flag = UpdatePointer(out vector);
            // The right-click pop-up is on top: the window ignores the mouse meanwhile.
            if (_desktopPointer && RightClickMenu.Busy) flag = false;
            _hitPoint = vector;
            NonsenseInteractable nonsenseInteractable = flag ? _window.HitTest(vector) : null;
            nonsenseInteractable = SteadyHover(vector, flag, nonsenseInteractable);
            if (nonsenseInteractable != _hovered)
            {
                if (_hovered != null && _hovered.IsAlive)
                {
                    Action<bool> hover = _hovered.Hover;
                    if (hover != null)
                    {
                        hover(false);
                    }
                }
                _hovered = nonsenseInteractable;
                if (_hovered != null)
                {
                    Action<bool> hover2 = _hovered.Hover;
                    if (hover2 != null)
                    {
                        hover2(true);
                    }
                }
            }
            _window.UpdateTooltip(flag ? _hovered : null, vector);
            bool flag2 = IsSelectHeld();
            bool downEdge = flag2 && !_previousDown;

            // macOS-style window grab: press the empty part of the titlebar to
            // move it. In VR the window follows the live controller ray directly
            // at any speed (never stuck on plane misses or canvas edges), and
            // scrolling / right-stick up & down moves it forward and backward.
            Transform hand = GorillaTagger.Instance != null ? GorillaTagger.Instance.rightHandTransform : null;
            if (downEdge && flag && nonsenseInteractable == null && _window.IsTitlebarPoint(vector))
            {
                _windowDragging = true;
                _windowDragGrab = _window.RootRect.InverseTransformPoint(vector);
                _windowDragStartRotation = _window.RootRect.rotation;
                _windowDragTarget = _window.RootRect.position;
                _windowRotationTarget = _window.RootRect.rotation;
                _windowHandStart = hand != null ? hand.rotation : Quaternion.identity;
                _windowDragWithHand = !_desktopPointer && hand != null;

                Vector3 startOrigin;
                Vector3 startDir;
                bool startDesktop;
                if (GetPointerRay(out startOrigin, out startDir, out startDesktop))
                {
                    _windowDragDepth = Mathf.Clamp(Vector3.Distance(startOrigin, vector), 0.35f, 2.5f);
                }
                else
                {
                    _windowDragDepth = Mathf.Clamp(_config != null ? _config.Distance.Value : 0.75f, 0.35f, 2.5f);
                }
            }
            if (_windowDragging)
            {
                if (!flag2)
                {
                    _windowDragging = false;
                    _windowDragWithHand = false;
                    _windowOffset = _window.WindowPosition;
                    _windowRotation = _window.WindowRotation;
                }
                else
                {
                    float dt = Time.unscaledDeltaTime;
                    float rotationT = 1f - Mathf.Exp(-24f * dt);
                    float moveT = 1f - Mathf.Exp(-28f * dt);

                    // Allow scroll wheel (PC) or right thumbstick Y (VR) to move
                    // the held menu smoothly forward and backward.
                    float depthInput = 0f;
                    if (Mouse.current != null)
                    {
                        float scrollY = Mouse.current.scroll.ReadValue().y;
                        if (Mathf.Abs(scrollY) > 0.01f)
                        {
                            depthInput += Mathf.Sign(scrollY) * 0.09f;
                        }
                    }
                    float stickY = VrInput.RightStick().y;
                    if (Mathf.Abs(stickY) > 0.15f)
                    {
                        depthInput += stickY * dt * 1.25f;
                    }

                    if (Mathf.Abs(depthInput) > 0.0001f)
                    {
                        if (_screenMode)
                        {
                            // In flat 2D screen mode, push/pull adjusts UI scale cleanly.
                            if (_config != null)
                            {
                                _config.Scale.Value = Mathf.Clamp(_config.Scale.Value + depthInput * 0.35f, 0.6f, 2f);
                            }
                        }
                        else
                        {
                            _windowDragDepth = Mathf.Clamp(_windowDragDepth + depthInput, 0.35f, 2.5f);
                        }
                    }

                    if (_windowDragWithHand && hand != null)
                    {
                        // Drive VR drag directly from the live hand ray + depth so
                        // swinging your hand quickly never loses the plane or sticks.
                        Quaternion delta = hand.rotation * Quaternion.Inverse(_windowHandStart);
                        _windowRotationTarget = delta * _windowDragStartRotation;
                        _window.RootRect.rotation = Quaternion.Slerp(
                            _window.RootRect.rotation, _windowRotationTarget, rotationT);

                        Vector3 liveOrigin = hand.position + hand.forward * 0.04f;
                        Vector3 liveDir = hand.forward;
                        Vector3 desiredGrabWorld = liveOrigin + liveDir * _windowDragDepth;

                        Vector3 grabOffset = _window.RootRect.rotation *
                            Vector3.Scale(_windowDragGrab, _window.RootRect.lossyScale);
                        _windowDragTarget = desiredGrabWorld - grabOffset;
                        _window.RootRect.position = Vector3.Lerp(
                            _window.RootRect.position, _windowDragTarget, moveT);

                        _windowOffset = _window.WindowPosition;
                        _windowRotation = _window.WindowRotation;
                    }
                    else if (_screenMode && Mouse.current != null && _canvasRect != null)
                    {
                        // Direct screen-space projection in PC overlay mode: never drops out.
                        Vector2 localPoint;
                        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                            _canvasRect, Mouse.current.position.ReadValue(), null, out localPoint))
                        {
                            Vector3 desiredWorld = _canvasRect.TransformPoint(new Vector3(localPoint.x, localPoint.y, 0f));
                            Vector3 grabOffset = _window.RootRect.rotation *
                                Vector3.Scale(_windowDragGrab, _window.RootRect.lossyScale);
                            _windowDragTarget = desiredWorld - grabOffset;
                            _window.RootRect.position = Vector3.Lerp(
                                _window.RootRect.position, _windowDragTarget, moveT);
                            _window.ClampToCanvas();
                            _windowOffset = _window.WindowPosition;
                            _windowRotation = _window.WindowRotation;
                        }
                    }
                    else
                    {
                        // World-space PC drag: follow live camera ray at _windowDragDepth.
                        Vector3 rayOrigin;
                        Vector3 rayDir;
                        bool rayDesktop;
                        if (GetPointerRay(out rayOrigin, out rayDir, out rayDesktop))
                        {
                            Vector3 desiredGrabWorld = rayOrigin + rayDir * _windowDragDepth;
                            Vector3 grabOffset = _window.RootRect.rotation *
                                Vector3.Scale(_windowDragGrab, _window.RootRect.lossyScale);
                            _windowDragTarget = desiredGrabWorld - grabOffset;
                            _window.RootRect.position = Vector3.Lerp(
                                _window.RootRect.position, _windowDragTarget, moveT);
                            _windowOffset = _window.WindowPosition;
                            _windowRotation = _window.WindowRotation;
                        }
                    }
                }
            }

            // PC alternative for the same idea: right-drag the titlebar to roll
            // the window in its own plane.
            if (_desktopPointer && Mouse.current != null)
            {
                bool rightDown = Mouse.current.rightButton.isPressed;
                // Right-click a row (or empty space in the window): the right-click menu.
                if (rightDown && !_wasRightDown && flag && !_windowRolling &&
                    (nonsenseInteractable != null || (_window.ContainsPoint(vector) && !_window.IsTitlebarPoint(vector))))
                    OpenWindowRightClick(nonsenseInteractable);
                if (rightDown && !_wasRightDown && nonsenseInteractable == null &&
                    _window.IsTitlebarPoint(vector))
                {
                    _windowRolling = true;
                    _windowRollStart = _window.WindowRotation;
                    _windowRotationTarget = _windowRollStart;
                    _windowRollMouseX = Mouse.current.position.ReadValue().x;
                }
                if (_windowRolling)
                {
                    if (!rightDown)
                    {
                        _windowRolling = false;
                        _windowOffset = _window.WindowPosition;
                        _windowRotation = _window.WindowRotation;
                    }
                    else
                    {
                        float dx = Mouse.current.position.ReadValue().x - _windowRollMouseX;
                        _windowRotationTarget = _windowRollStart * Quaternion.Euler(0f, 0f, -dx * 0.3f);
                        float t = 1f - Mathf.Exp(-20f * Time.unscaledDeltaTime);
                        _window.SetWindowRotation(Quaternion.Slerp(
                            _window.WindowRotation, _windowRotationTarget, t));
                        _windowRotation = _window.WindowRotation;
                    }
                }
                _wasRightDown = rightDown;
            }

            if (downEdge && !_windowDragging)
            {
                NonsenseInteractable nonsenseInteractable2 = nonsenseInteractable;
                if (nonsenseInteractable2 == null || !_window.IsSearchInteraction(nonsenseInteractable2))
                {
                    _window.BlurSearch();
                }
                if (nonsenseInteractable2 != null && nonsenseInteractable2.Enabled && Time.unscaledTime - nonsenseInteractable2.LastActivated >= 0.15f &&
                    SteadyAim.AllowPress(ref _steadyLastPress))
                {
                    nonsenseInteractable2.LastActivated = Time.unscaledTime;
                    _pressed = nonsenseInteractable2;
                    Action press = nonsenseInteractable2.Press;
                    if (press != null)
                    {
                        press();
                    }
                    if (nonsenseInteractable2.IsSlider)
                    {
                        Action<Vector3> dragWorld = nonsenseInteractable2.DragWorld;
                        if (dragWorld != null)
                        {
                            dragWorld(vector);
                        }
                        _draggingSlider = nonsenseInteractable2;
                    }
                    else
                    {
                        Action click = nonsenseInteractable2.Click;
                        if (click != null)
                        {
                            click();
                        }
                    }
                }
            }
            if (flag2 && _draggingSlider != null && flag && _open)
            {
                Action<Vector3> dragWorld2 = _draggingSlider.DragWorld;
                if (dragWorld2 != null)
                {
                    dragWorld2(vector);
                }
            }
            if (!flag2 && _previousDown)
            {
                if (_pressed != null)
                {
                    Action release = _pressed.Release;
                    if (release != null)
                    {
                        release();
                    }
                }
                _pressed = null;
                _draggingSlider = null;
            }
            _previousDown = flag2;
        }

        /// <summary>
        /// Hides this window style's pointer renderers (the VR laser and the
        /// arrow sprite it would otherwise park on the menu). Other styles own
        /// the pointer while they are open, so this also runs every frame the
        /// Nonsense window is closed.
        /// </summary>
        internal void HidePointer()
        {
            if (_pointerLine != null && _pointerLine.enabled) _pointerLine.enabled = false;
            if (_menuCursorObj != null && _menuCursorObj.activeSelf) _menuCursorObj.SetActive(false);
        }

        private bool UpdatePointer(out Vector3 hit)
        {
            hit = Vector3.zero;
            _desktopPointer = false;
            Vector3 vector;
            Vector3 vector2;
            bool flag;
            if (!GetPointerRay(out vector, out vector2, out flag))
            {
                HidePointer();
                return false;
            }
            _desktopPointer = flag;
            if (!flag)
            {
                SmoothPointerRay(ref vector, ref vector2);
            }
            else
            {
                _pointerSmoothed = false;
                _hitSmoothed = false;
            }
            bool flag2 = false;

            // Use the plane the visible window actually lies on. The menu
            // window can be tilted by dragging it, and while spectating the
            // feed window is the one on screen.
            Transform planeTransform = _spectateOverlay != null
                ? _spectateOverlay.transform
                : (_window != null ? (Transform)_window.RootRect : (Transform)_canvasRect);
            Plane plane = new Plane(-planeTransform.forward, planeTransform.position);
            Ray ray = new Ray(vector, vector2);
            float num;
            if (plane.Raycast(ray, out num) && num > 0f && num < 6f)
            {
                Vector3 point = ray.GetPoint(num);

                // The window can be dragged, so gate on its actual rect instead
                // of the old fixed canvas-centre box. While spectating the menu
                // window is hidden, so its feed window counts too.
                bool insideMenu = _window != null && (_windowDragging || _draggingSlider != null || _window.ContainsPoint(point));
                bool insideFeed = _spectateOverlay != null && _spectateOverlay.ContainsPoint(point);
                if (insideMenu || insideFeed)
                {
                    hit = SmoothMenuHit(plane, point);
                    flag2 = true;
                }
            }
            if (!flag2)
            {
                _hitSmoothed = false;
            }
            Vector3 front = -planeTransform.forward;
            Vector3 cursorPoint = flag2 ? (hit + front * (0.006f * MenuAnchor.PlayerScale)) : Vector3.zero;
            if (_pointerLine != null)
            {
                bool showLine = !_desktopPointer;
                _pointerLine.enabled = showLine;
                if (showLine)
                {
                    float size = MenuAnchor.PlayerScale;
                    _pointerLine.widthMultiplier = size;
                    Vector3 end = flag2 ? cursorPoint : vector + vector2 * (2f * size);
                    _pointerLine.SetPosition(0, vector);
                    _pointerLine.SetPosition(1, end);
                }
            }
            if (_menuCursorObj != null)
            {
                bool showArrow = flag2 && !_desktopPointer && XRSettings.isDeviceActive &&
                                 _config != null && _config.MenuStyle.Value == 0;
                _menuCursorObj.SetActive(showArrow);
                if (showArrow)
                {
                    _menuCursorObj.transform.position = cursorPoint;
                    _menuCursorObj.transform.rotation = planeTransform.rotation;
                    float scale = (_config != null ? _config.Scale.Value : 1f) * 0.00095f * MenuAnchor.PlayerScale;
                    _menuCursorObj.transform.localScale = Vector3.one * scale;
                }
            }
            return flag2;
        }

        // Steady Aim (Settings → Steady Aim): shake filter, hold-aim while clicking,
        // sticky hover and the double press guard.
        private readonly SteadyAim.Aim _steadyAim = new SteadyAim.Aim();
        private float _steadyLastPress = -10f;

        private void SmoothPointerRay(ref Vector3 origin, ref Vector3 direction)
        {
            ControllerInputPoller poller = ControllerInputPoller.instance;
            float trigger = poller != null ? Mathf.Max(poller.rightControllerIndexFloat, poller.rightControllerPrimaryButton ? 1f : 0f) : 0f;
            if (!_pointerSmoothed)
            {
                _steadyAim.Reset();
                _pointerSmoothed = true;
            }
            bool dragging = _draggingSlider != null || _windowDragging;
            _steadyAim.Update(origin, direction, trigger, _draggingSlider != null ? 28f : 16f, dragging);
            _smoothPointerOrigin = _steadyAim.Origin;
            _smoothPointerDirection = _steadyAim.Direction;
            origin = _smoothPointerOrigin;
            direction = _smoothPointerDirection;
        }

        /// <summary>Keeps the lit control lit while the pointer is still near it (Button help).</summary>
        private NonsenseInteractable SteadyHover(Vector3 point, bool onWindow, NonsenseInteractable hit)
        {
            float share = SteadyAim.HelpShare;
            if (!onWindow || share <= 0f || _hovered == null || ReferenceEquals(hit, _hovered)) return hit;
            if (_draggingSlider != null || !_hovered.IsAlive || !_hovered.Enabled || _hovered.Rect == null) return hit;
            if (hit != null && hit.LayerRank > _hovered.LayerRank) return hit;
            // A control inside the lit one (a button on a row) always takes over.
            if (hit != null && hit.Rect != null && _hovered.Contains(hit.Rect.TransformPoint(hit.Rect.rect.center))) return hit;
            Vector3 local = _hovered.Rect.InverseTransformPoint(point);
            Rect r = _hovered.Rect.rect;
            float pad = SteadyAim.Pad(r, share, 18f);
            bool near = local.x >= r.xMin - pad && local.x <= r.xMax + pad && local.y >= r.yMin - pad && local.y <= r.yMax + pad;
            return near ? _hovered : hit;
        }

        private Vector3 SmoothMenuHit(Plane plane, Vector3 point)
        {
            if (_desktopPointer || !_hitSmoothed)
            {
                _smoothHit = point;
                _hitSmoothed = true;
                return point;
            }
            float num = _draggingSlider != null ? 32f : 22f;
            float t = 1f - Mathf.Exp(-num * Time.unscaledDeltaTime);

            // Interpolating in world space keeps the point on the window plane
            // even when the window is tilted; a plain Lerp on a plane stays on
            // that plane.
            _smoothHit = Vector3.Lerp(_smoothHit, point, t);
            return plane.ClosestPointOnPlane(_smoothHit);
        }

        private bool GetPointerRay(out Vector3 origin, out Vector3 direction, out bool desktop)
        {
            origin = Vector3.zero;
            direction = Vector3.forward;
            desktop = false;
            if (XRSettings.isDeviceActive && GorillaTagger.Instance != null && GorillaTagger.Instance.rightHandTransform != null)
            {
                Transform hand = GorillaTagger.Instance.rightHandTransform;
                origin = hand.position + hand.forward * 0.04f;
                direction = hand.forward;
                return true;
            }
            Camera camera = ResolveViewCamera();
            if (camera == null)
            {
                return false;
            }
            if (_screenMode && Mouse.current != null && _canvasRect != null)
            {
                Vector2 screenPos = Mouse.current.position.ReadValue();
                Vector2 local;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screenPos, null, out local))
                {
                    Vector3 world = _canvasRect.TransformPoint(new Vector3(local.x, local.y, 0f));
                    origin = world - _canvasRect.forward * 0.5f;
                    direction = _canvasRect.forward;
                    desktop = true;
                    return true;
                }
            }
            if (Mouse.current != null)
            {
                Ray ray = camera.ScreenPointToRay(Mouse.current.position.ReadValue());
                origin = ray.origin;
                direction = ray.direction;
                desktop = true;
                return true;
            }
            origin = camera.transform.position;
            direction = camera.transform.forward;
            desktop = true;
            return true;
        }

        private bool IsSelectHeld()
        {
            ControllerInputPoller instance = ControllerInputPoller.instance;
            return (Mouse.current != null && Mouse.current.leftButton.isPressed) || (instance != null && (instance.rightControllerIndexFloat > 0.5f || instance.rightControllerPrimaryButton));
        }

        private void HandleScroll()
        {
            // While dragging the window, scroll / stick Y moves the window
            // forward & backward instead of scrolling the page behind it.
            if (_windowDragging) return;

            if (Mouse.current != null)
            {
                float y = Mouse.current.scroll.ReadValue().y;
                if (Mathf.Abs(y) > 0.01f)
                {
                    float num = (Mathf.Abs(y) > 10f) ? (y * 0.001f) : (Mathf.Sign(y) * 0.06f);
                    num = Mathf.Clamp(num, -0.1f, 0.1f);
                    if (_window.SidebarScrollable && _window.SidebarContains(Mouse.current.position.ReadValue()))
                    {
                        _window.ScrollSidebar(num * 1.6f);
                    }
                    else
                    {
                        _window.Scroll(num);
                    }
                }
            }
            // VR / controller stick. VrInput reads the Input System XR device
            // first, so this works with SteamVR/OpenXR where the game's poller
            // may not report the stick.
            float stickY = VrInput.RightStick().y;
            if (Mathf.Abs(stickY) > 0.25f)
            {
                // In VR the stick scrolls whichever pane the beam is over:
                // the tab list on the left edge, otherwise the page body.
                bool overSidebar = false;
                if (_window.SidebarScrollable && _window.RootRect != null)
                {
                    Vector3 local = _window.RootRect.InverseTransformPoint(_hitPoint);
                    overSidebar = Mathf.Abs(local.z) < 40f && local.x < -215f;
                }
                if (overSidebar)
                {
                    _window.ScrollSidebar(stickY * 1.6f * Time.unscaledDeltaTime * 0.85f);
                }
                else
                {
                    _window.Scroll(stickY * Time.unscaledDeltaTime * 0.85f);
                }
            }
        }

        private void UpdatePointerColor()
        {
            NonsenseTheme theme = _theme;
            Color color = theme != null ? (Color)theme.Pointer : new Color(0.3f, 0.65f, 1f);

            if (_pointerLine != null)
            {
                _pointerLine.startColor = new Color(color.r, color.g, color.b, 0.9f);
                _pointerLine.endColor = new Color(color.r, color.g, color.b, 0.2f);
            }
        }

        private void SubscribeTextInput()
        {
            Keyboard current = Keyboard.current;
            if (current == null)
            {
                if (_keyboard != null)
                {
                    _keyboard.onTextInput -= OnTextInput;
                    _keyboard = null;
                }
                _textSubscribed = false;
                return;
            }
            if (_keyboard == current && _textSubscribed)
            {
                return;
            }
            if (_keyboard != null)
            {
                _keyboard.onTextInput -= OnTextInput;
            }
            _keyboard = current;
            _keyboard.onTextInput += OnTextInput;
            _textSubscribed = true;
        }

        private void OnTextInput(char character)
        {
            // While rebinding, the next key belongs to the bind, not the search box.
            if (_rebindTarget != null)
            {
                return;
            }
            if (_open && _window != null)
            {
                _window.HandleTextInput(character);
            }
        }

        private void UnlockCursor()
        {
            if (_cursorSaved)
            {
                return;
            }
            _savedCursorLock = Cursor.lockState;
            _savedCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _cursorSaved = true;
        }

        private void RestoreCursor()
        {
            if (!_cursorSaved)
            {
                return;
            }
            Cursor.lockState = _savedCursorLock;
            Cursor.visible = _savedCursorVisible;
            _cursorSaved = false;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && _config != null && _config.AutoSave.Value)
            {
                PerformSaveSilent();
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && _config != null && _config.AutoSave.Value)
            {
                PerformSaveSilent();
            }
        }

        private void OnApplicationQuit()
        {
            PerformSaveSilent();
        }

        /// <summary>Closes every menu that is open, whatever the style (e.g. for the HUD Editor).</summary>
        internal void CloseAllMenus()
        {
            if (_open) CloseMenu();
            if (ImGuiBridge.IsOpen) ImGuiBridge.SetOpen(false);
            if (_handheldMenu != null && _handheldMenu.IsOpen) _handheldMenu.SetOpen(false);
            if (_waveMenu != null && _waveMenu.IsOpen) _waveMenu.SetOpen(false);
            if (_fatefulMenu != null && _fatefulMenu.IsOpen) _fatefulMenu.SetOpen(false);
            if (_flowMenu != null && _flowMenu.IsOpen) _flowMenu.SetOpen(false);
            if (_sketchMenu != null && _sketchMenu.IsOpen) _sketchMenu.SetOpen(false);
            if (_synapseMenu != null && _synapseMenu.IsOpen) _synapseMenu.SetOpen(false);
            if (_onyxMenu != null && _onyxMenu.IsOpen) _onyxMenu.SetOpen(false);
            NonsenseMenu.Menu.Skins.PanelSkin.CloseAll();
        }

        // Controller highlight navigation (PadNav) for the macOS window skin.
        private void OnEnable() { PadNav.Register(this); }

        bool IPadNavSource.PadNavOpen { get { return _open && _screenMode && _window != null && _window.gameObject.activeInHierarchy; } }

        void IPadNavSource.PadNavTargets(List<Rect> screenRects)
        {
            if (_window != null) _window.PadNavTargets(screenRects);
        }

        private void OnDestroy()
        {
            PadNav.Unregister(this);
            PerformSaveSilent();
            if (_instance == this)
            {
                _instance = null;
            }
            GameplayMods.Shutdown();
            base.StopAllCoroutines();
            if (_keyboard != null)
            {
                _keyboard.onTextInput -= OnTextInput;
                _keyboard = null;
            }
            RestoreCursor();
            if (_canvasObject != null)
            {
                Object.Destroy(_canvasObject);
            }
            if (_pointerMaterial != null)
            {
                Object.Destroy(_pointerMaterial);
            }
            if (_menuCursorMaterial != null)
            {
                Object.Destroy(_menuCursorMaterial);
            }
            if (_menuCursorObj != null)
            {
                Object.Destroy(_menuCursorObj);
            }
            if (_menuCursorSprite != null && _menuCursorSprite.texture != null)
            {
                Object.Destroy(_menuCursorSprite.texture);
            }

            // Release cached sprites and icons
            NonsenseSprites.ReleaseAll();
            NonsenseIcons.ReleaseAll();
        }

    }
}
