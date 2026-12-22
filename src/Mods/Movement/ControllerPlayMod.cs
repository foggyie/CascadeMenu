using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace NonsenseMenu.Mods.Movement
{
    /// <summary>
    /// Controller Play: play Gorilla Tag on PC with an Xbox (360 / One / Series)
    /// controller, as a gorilla that moves like a VR player.
    ///
    /// "Play as" picks what the pad drives:
    ///   VR Simulation (default): the pad pretends to be two VR controllers
    ///   and the game's own arm physics moves you. Buttons are set in VR
    ///   Simulation's settings.
    ///   Walk Sim + Hand Touch: Walk Sim moves the body and animates the arms;
    ///   the pad works like this:
    ///   LS move (click to run) · RS look · A jump (hold = higher) · B down (fly)
    ///   LB / RB hold the left / right hand out (aimed at the screen centre)
    ///   LT / RT grip / trigger for a held hand · D-pad reach · Back = menu
    /// While a menu is open on PC the pad drives it. "Highlight" (default)
    /// works like a console: the D-pad / left stick moves a selection box from
    /// button to button, A presses, B goes back, RS scrolls, and holding A
    /// while pushing LS left/right drags a slider. "Cursor" moves a pointer.
    ///
    /// The controller type (Xbox 360, Xbox One/Series, PlayStation, Nintendo)
    /// is detected, and button names and the on-screen controller follow it.
    /// The on-screen controller's look, size, corner and opacity can be set.
    /// Turning Controller Play off also turns off what it switched on.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Movement")]
    public sealed class ControllerPlayMod : Mod
    {
        private int _overlayMode = 1;
        private int _playAs;   // 0 VR Simulation, 1 Walk Sim + Hand Touch, 2 nothing
        private float _cursorSpeed = 1f;
        private float _deadZone = 0.18f;
        private bool _invertY;
        private bool _rumble = true;

        private int _menuControl;   // 0 highlight (console), 1 cursor
        private int _hudStyle = ControllerOverlay.StyleAuto;
        private float _hudSize = 1f;
        private int _hudCorner;
        private float _hudOpacity = 1f;
        private bool _hudLegend = true;
        private bool _nintendoRight = true;

        private ControllerOverlay _overlay;
        private Mod _turnedOnWalk, _turnedOnHands, _turnedOnSim;

        private string[] _walkLegend;
        private PadFamily _walkLegendFor = (PadFamily)(-1);
        private bool _wasConnected;
        private PadFamily _lastFamily = (PadFamily)(-1);
        private bool _mouseDown, _escapeDown;
        private bool _menuWasOpen;
        private bool _dragging;
        private bool _upWas, _downWas, _leftWas, _rightWas;
        private float _nextScroll;

        public ControllerPlayMod()
        {
            Name = "Controller Play (Xbox)";
            isToggle = true;
            AddSetting(ModSetting.Info("status", "Controller",
                "The controller Nonsense is reading and the type it detected (Xbox, PlayStation, Nintendo or other)",
                () =>
                {
                    Gamepad pad = Gamepad.current;
                    if (pad == null) return "None found: plug in a controller";
                    string n = string.IsNullOrEmpty(pad.displayName) ? pad.name : pad.displayName;
                    return GamepadInput.FamilyName(GamepadInput.Family) + "  ·  " + n;
                },
                () => Gamepad.current == null));
            AddSetting(ModSetting.Info("how", "Buttons",
                "What each button does depends on Play as: the on-screen controller lists them",
                () => _playAs == 0 ? "VR Simulation layout (change it in VR Simulation)"
                    : "LS move · RS look · " + GamepadInput.Label("A") + " jump · " + GamepadInput.Label("LB") + "/" + GamepadInput.Label("RB") + " hands · " + GamepadInput.Label("Back") + " menu"));
            AddSetting(ModSetting.Dropdown("playas", "Play as",
                "VR Simulation: the pad acts as VR controllers and the game's arm physics moves you. Walk Sim: the body walks and the arms are animated to match",
                new[] { "VR Simulation", "Walk Sim + Hand Touch", "Just the pad" },
                () => _playAs, v => { _playAs = Mathf.Clamp(v, 0, 2); if (IsActive) SwitchMods(); }));
            AddSetting(ModSetting.Dropdown("menuctl", "Menu control",
                "Highlight: like a console, the D-pad or left stick moves a selection box between buttons and the confirm button presses it (hold confirm and push the stick left/right to drag a slider). Cursor: the left stick moves a mouse pointer",
                new[] { "Highlight (console)", "Cursor" },
                () => _menuControl, v => { _menuControl = Mathf.Clamp(v, 0, 1); }));
            AddSetting(ModSetting.Toggle("nintendoa", "Nintendo: A on the right confirms",
                "On a Nintendo controller, the right face button (A) presses and the bottom one (B) goes back, like on a Switch. Off: the bottom button confirms, like Xbox",
                () => _nintendoRight, v => { _nintendoRight = v; GamepadInput.NintendoConfirmRight = v; }));
            AddSetting(ModSetting.Dropdown("overlay", "On-screen controller",
                "Show the controller in the corner: never, while you use it, or always",
                new[] { "Off", "When used", "Always" },
                () => _overlayMode, v => { _overlayMode = Mathf.Clamp(v, 0, 2); if (_overlay != null) { _overlay.Mode = _overlayMode; _overlay.ShowNow(); } }));
            AddSetting(ModSetting.Dropdown("hudstyle", "Controller look",
                "Which controller the on-screen HUD draws. Auto matches the controller you plugged in",
                ControllerOverlay.StyleNames,
                () => _hudStyle, v => { _hudStyle = Mathf.Clamp(v, 0, ControllerOverlay.StyleNames.Length - 1); ShowHud(); }));
            AddSetting(ModSetting.Slider("hudsize", "HUD size",
                "How big the on-screen controller is", 0.5f, 1.6f,
                () => _hudSize, v => { _hudSize = v; ShowHud(); }, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Dropdown("hudcorner", "HUD corner",
                "Which corner of the screen the on-screen controller sits in",
                ControllerOverlay.CornerNames,
                () => _hudCorner, v => { _hudCorner = Mathf.Clamp(v, 0, 3); ShowHud(); }));
            AddSetting(ModSetting.Slider("hudopacity", "HUD opacity",
                "How see-through the on-screen controller is", 0.3f, 1f,
                () => _hudOpacity, v => { _hudOpacity = v; ShowHud(); }, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Toggle("hudlegend", "Show button list",
                "List what each button does next to the on-screen controller",
                () => _hudLegend, v => { _hudLegend = v; ShowHud(); }));
            AddSetting(ModSetting.Toggle("invert", "Invert look up/down",
                "Push the right stick up to look down",
                () => _invertY, v => { _invertY = v; GamepadInput.InvertY = v; }));
            AddSetting(ModSetting.Slider("dead", "Stick dead zone",
                "Ignore small stick movements (raise it if you drift while not touching the stick)", 0.05f, 0.4f,
                () => _deadZone, v => { _deadZone = v; GamepadInput.DeadZone = v; }, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Slider("cursor", "Menu cursor speed",
                "How fast the left stick moves the cursor in menus", 0.4f, 2.5f,
                () => _cursorSpeed, v => _cursorSpeed = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Toggle("rumble", "Vibration",
                "A light buzz when a hand lands on the ground",
                () => _rumble, v => { _rumble = v; GamepadInput.Rumble = v; if (!v) GamepadInput.StopRumble(); }));
            AddSetting(ModSetting.Info("tip", "Tip",
                "Arm speed, jump power and the button layout are in VR Simulation; walk speed and natural motion in Walk Sim. VR Input Remap swaps and inverts VR controls",
                () => "More in VR Simulation / Walk Sim / VR Input Remap"));
        }

        public override void OnEnable()
        {
            GamepadInput.Enabled = true;
            GamepadInput.DeadZone = _deadZone;
            GamepadInput.InvertY = _invertY;
            GamepadInput.Rumble = _rumble;
            GamepadInput.NintendoConfirmRight = _nintendoRight;
            _wasConnected = Gamepad.current != null;
            _lastFamily = GamepadInput.Family;
            SwitchMods();
            if (_overlay == null) _overlay = ControllerOverlay.Create();
            _overlay.Mode = _overlayMode;
            ConfigureHud();
            _overlay.gameObject.SetActive(true);
            _overlay.ShowNow();
            ModKit.Notify("Controller Play", _wasConnected
                ? GamepadInput.FamilyName(GamepadInput.Family) + " controller ready. " + GamepadInput.Label("Back") + " opens the menu."
                : "Plug in a controller to play (Xbox, PlayStation or Nintendo).");
        }

        public override void OnDisable()
        {
            ReleaseVirtualButtons();
            EndMenuControl();
            GamepadInput.StopRumble();
            GamepadInput.Enabled = false;
            TurnOffOurs();
            if (_overlay != null) _overlay.gameObject.SetActive(false);
        }

        private void ConfigureHud()
        {
            if (_overlay != null) _overlay.Configure(_hudStyle, _hudSize, _hudCorner, _hudOpacity, _hudLegend);
        }

        private void ShowHud()
        {
            ConfigureHud();
            if (_overlay != null) _overlay.ShowNow();
        }

        /// <summary>Walk Sim's button list, in the plugged-in controller's names.</summary>
        private string[] WalkLegend()
        {
            PadFamily f = GamepadInput.Family;
            if (_walkLegend != null && f == _walkLegendFor) return _walkLegend;
            _walkLegendFor = f;
            string a = GamepadInput.Label("A", f), b = GamepadInput.Label("B", f);
            string ok = GamepadInput.Label(f == PadFamily.Nintendo && GamepadInput.NintendoConfirmRight ? "B" : "A", f);
            string no = GamepadInput.Label(f == PadFamily.Nintendo && GamepadInput.NintendoConfirmRight ? "A" : "B", f);
            _walkLegend = new[]
            {
                "<b>LS</b>  Move  ·  click to run",
                "<b>RS</b>  Look around",
                "<b>" + a + "</b>  Jump (hold = higher, double tap = fly)   <b>" + b + "</b>  Down (fly)",
                "<b>" + GamepadInput.Label("LB", f) + " / " + GamepadInput.Label("RB", f) + "</b>  Hold left / right hand out",
                "<b>" + GamepadInput.Label("LT", f) + " / " + GamepadInput.Label("RT", f) + "</b>  Grip / trigger  ·  <b>D-pad</b> reach",
                "<b>" + GamepadInput.Label("Back", f) + "</b>  Menu  ·  in menus: D-pad select, " + ok + " press, " + no + " back, RS scroll",
            };
            return _walkLegend;
        }

        /// <summary>Turns on what "Play as" asks for, and back off what we turned on before.</summary>
        private void SwitchMods()
        {
            TurnOffOurs();
            if (_playAs == 0)
            {
                _turnedOnSim = TurnOn<VRSimMod>();
            }
            else if (_playAs == 1)
            {
                _turnedOnWalk = TurnOn<WalkSimMod>();
                _turnedOnHands = TurnOn<HandTouchMod>();
            }
        }

        private void TurnOffOurs()
        {
            if (_turnedOnWalk != null && _turnedOnWalk.Enabled) ModRegistry.SetEffect(_turnedOnWalk, false);
            if (_turnedOnHands != null && _turnedOnHands.Enabled) ModRegistry.SetEffect(_turnedOnHands, false);
            if (_turnedOnSim != null && _turnedOnSim.Enabled) ModRegistry.SetEffect(_turnedOnSim, false);
            _turnedOnWalk = _turnedOnHands = _turnedOnSim = null;
        }

        /// <summary>Switches a mod on if it's off; returns it only when we did (so we switch it back).</summary>
        private static Mod TurnOn<T>() where T : Mod
        {
            foreach (Mod mod in ModRegistry.DiscoveredMods)
            {
                if (!(mod is T)) continue;
                if (mod.Enabled || mod.IsActive) return null;
                ModRegistry.SetEffect(mod, true);
                return mod.IsActive ? mod : null;
            }
            return null;
        }

        public override void Update()
        {
            GamepadInput.Tick();
            Gamepad pad = GamepadInput.Pad;

            bool connected = pad != null;
            if (connected != _wasConnected)
            {
                _wasConnected = connected;
                ModKit.Notify("Controller Play", connected
                    ? GamepadInput.FamilyName(GamepadInput.Family) + " controller connected."
                    : "Controller disconnected.");
                if (_overlay != null) _overlay.ShowNow();
            }
            if (connected && GamepadInput.Family != _lastFamily)
            {
                // A different kind of controller: names and HUD follow it.
                _lastFamily = GamepadInput.Family;
                if (_overlay != null) _overlay.ShowNow();
            }

            MenuDrive(pad);
            if (_overlay != null)
            {
                ConfigureHud();
                VRSimMod sim = VRSimMod.Instance;
                bool simOn = sim != null && sim.IsActive;
                _overlay.SetLegend(simOn ? sim.Legend() : WalkLegend());
                _overlay.Tick(pad, HandTouchMod.AimedByPad || VRSimMod.Aiming);
            }
        }

        /// <summary>
        /// On PC with a menu open, the pad drives it.
        /// Highlight (console): the D-pad / LS moves a selection box from
        /// button to button (skins that list their buttons), the confirm
        /// button presses, cancel goes back, RS scrolls; hold confirm and push
        /// LS left/right to drag a slider. Dear ImGui skins use ImGui's own
        /// gamepad navigation. Anything else, or "Cursor": LS moves a pointer.
        /// </summary>
        private void MenuDrive(Gamepad pad)
        {
            PadNav.ImGuiGamepad = false;
            NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
            bool open = pad != null && menu != null && menu.AnyMenuOpen && !NonsenseMenuBehaviour.IsVrActive();
            if (!open)
            {
                ReleaseVirtualButtons();
                EndMenuControl();
                _menuWasOpen = false;
                return;
            }
            bool firstFrame = !_menuWasOpen;
            _menuWasOpen = true;

            ButtonControl confirm = GamepadInput.Confirm(pad);
            ButtonControl cancel = GamepadInput.Cancel(pad);
            bool up = Edge(pad.dpad.up.isPressed, ref _upWas);
            bool down = Edge(pad.dpad.down.isPressed, ref _downWas);
            bool left = Edge(pad.dpad.left.isPressed, ref _leftWas);
            bool right = Edge(pad.dpad.right.isPressed, ref _rightWas);
            float dt = Time.unscaledDeltaTime;
            Vector2 stick = GamepadInput.LeftStick;
            float pxPerSec = 1300f * _cursorSpeed * Screen.height / 1080f;

            bool highlight = _menuControl == 0;
            IPadNavSource source = highlight ? PadNav.Active : null;
            bool handled = false;
            if (source != null)
            {
                PadNavigator nav = PadNavigator.Get();
                // Hold confirm + push sideways: drag (sliders, scrubbers).
                bool drag = confirm != null && confirm.isPressed && (_dragging || Mathf.Abs(stick.x) > 0.25f);
                if (drag)
                {
                    _dragging = true;
                    GamepadInput.MoveCursor(new Vector2(stick.x, 0f) * pxPerSec * 0.45f * dt);
                    handled = true;
                }
                else
                {
                    if (_dragging) { _dragging = false; nav.Rewarp(); }
                    handled = nav.Drive(source, stick, up, down, left, right);
                }
            }
            else if (_dragging || PadNavigator.Exists)
            {
                _dragging = false;
                PadNavigator.Get().Hide();
            }

            if (!handled && highlight && PadNav.ImGuiOpen)
            {
                // Dear ImGui: its own focus box, fed from the pad by the host.
                PadNav.ImGuiGamepad = true;
                if (_mouseDown) { _mouseDown = false; GamepadInput.SetMouseButton(false); }
                bool esc = cancel != null && cancel.isPressed;
                if (esc != _escapeDown) { _escapeDown = esc; GamepadInput.SetEscape(esc); }
                Scroll();
                return;
            }

            if (!handled)
            {
                if (firstFrame)
                {
                    // Start in the middle of the screen, where the menus open.
                    Mouse mouse = Mouse.current;
                    if (mouse != null) { try { mouse.WarpCursorPosition(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)); } catch { } }
                }
                GamepadInput.MoveCursor(stick * pxPerSec * dt);
            }

            bool a = confirm != null && confirm.isPressed;
            if (a != _mouseDown) { _mouseDown = a; GamepadInput.SetMouseButton(a); }
            bool b = cancel != null && cancel.isPressed;
            if (b != _escapeDown) { _escapeDown = b; GamepadInput.SetEscape(b); }
            Scroll();
        }

        private void Scroll()
        {
            float rs = GamepadInput.RightStick.y;
            if (Mathf.Abs(rs) > 0.3f && Time.unscaledTime >= _nextScroll)
            {
                GamepadInput.Scroll(Mathf.Sign(rs));
                _nextScroll = Time.unscaledTime + Mathf.Lerp(0.22f, 0.06f, Mathf.Abs(rs));
            }
        }

        private static bool Edge(bool now, ref bool was)
        {
            bool pressed = now && !was;
            was = now;
            return pressed;
        }

        private void EndMenuControl()
        {
            _dragging = false;
            PadNav.ImGuiGamepad = false;
            if (PadNavigator.Exists) PadNavigator.Get().Hide();
        }

        private void ReleaseVirtualButtons()
        {
            if (_mouseDown) { _mouseDown = false; GamepadInput.SetMouseButton(false); }
            if (_escapeDown) { _escapeDown = false; GamepadInput.SetEscape(false); }
        }
    }
}
