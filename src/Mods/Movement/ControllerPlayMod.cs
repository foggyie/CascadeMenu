using CascadeMenu.Menu;
using CascadeMenu.Mods.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CascadeMenu.Mods.Movement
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
    /// While a menu is open on PC the pad drives it: LS moves the cursor,
    /// A clicks, B goes back, RS scrolls.
    ///
    /// An on-screen controller in the bottom-left shows every input live.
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

        private ControllerOverlay _overlay;
        private Mod _turnedOnWalk, _turnedOnHands, _turnedOnSim;

        private static readonly string[] WalkLegend =
        {
            "<b>LS</b>  Move  ·  click to run",
            "<b>RS</b>  Look around",
            "<b>A</b>  Jump (hold = higher)   <b>B</b>  Down (fly)",
            "<b>LB / RB</b>  Hold left / right hand out",
            "<b>LT / RT</b>  Grip / trigger  ·  <b>D-pad</b> reach",
            "<b>BACK</b>  Menu  ·  in menus: LS cursor, A click, B back, RS scroll",
        };
        private bool _wasConnected;
        private bool _mouseDown, _escapeDown;
        private bool _menuWasOpen;
        private float _nextScroll;

        public ControllerPlayMod()
        {
            Name = "Controller Play (Xbox)";
            isToggle = true;
            AddSetting(ModSetting.Info("status", "Controller", "The Xbox controller Cascade is reading",
                () =>
                {
                    Gamepad pad = Gamepad.current;
                    if (pad == null) return "None found: plug in an Xbox controller";
                    return string.IsNullOrEmpty(pad.displayName) ? pad.name : pad.displayName;
                },
                () => Gamepad.current == null));
            AddSetting(ModSetting.Info("how", "Buttons",
                "What each button does depends on Play as: the on-screen controller lists them",
                () => _playAs == 0 ? "VR Simulation layout (change it in VR Simulation)" : "LS move · RS look · A jump · LB/RB hands · Back menu"));
            AddSetting(ModSetting.Dropdown("playas", "Play as",
                "VR Simulation: the pad acts as VR controllers and the game's arm physics moves you. Walk Sim: the body walks and the arms are animated to match",
                new[] { "VR Simulation", "Walk Sim + Hand Touch", "Just the pad" },
                () => _playAs, v => { _playAs = Mathf.Clamp(v, 0, 2); if (IsActive) SwitchMods(); }));
            AddSetting(ModSetting.Dropdown("overlay", "On-screen controller",
                "Show the controller in the corner: never, while you use it, or always",
                new[] { "Off", "When used", "Always" },
                () => _overlayMode, v => { _overlayMode = Mathf.Clamp(v, 0, 2); if (_overlay != null) { _overlay.Mode = _overlayMode; _overlay.ShowNow(); } }));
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
            _wasConnected = Gamepad.current != null;
            SwitchMods();
            if (_overlay == null) _overlay = ControllerOverlay.Create();
            _overlay.Mode = _overlayMode;
            _overlay.gameObject.SetActive(true);
            _overlay.ShowNow();
            ModKit.Notify("Controller Play", _wasConnected
                ? "Controller ready. Back opens the menu."
                : "Plug in an Xbox controller to play.");
        }

        public override void OnDisable()
        {
            ReleaseVirtualButtons();
            GamepadInput.StopRumble();
            GamepadInput.Enabled = false;
            TurnOffOurs();
            if (_overlay != null) _overlay.gameObject.SetActive(false);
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
                ModKit.Notify("Controller Play", connected ? "Controller connected." : "Controller disconnected.");
                if (_overlay != null) _overlay.ShowNow();
            }

            MenuDrive(pad);
            if (_overlay != null)
            {
                VRSimMod sim = VRSimMod.Instance;
                bool simOn = sim != null && sim.IsActive;
                _overlay.SetLegend(simOn ? sim.Legend() : WalkLegend);
                _overlay.Tick(pad, HandTouchMod.AimedByPad || VRSimMod.Aiming);
            }
        }

        /// <summary>
        /// On PC with a menu open, the pad is the mouse: LS moves the cursor,
        /// A clicks, B is Escape (back / close), RS scrolls.
        /// </summary>
        private void MenuDrive(Gamepad pad)
        {
            CascadeMenuBehaviour menu = CascadeMenuBehaviour.Instance;
            bool open = pad != null && menu != null && menu.AnyMenuOpen && !CascadeMenuBehaviour.IsVrActive();
            if (!open)
            {
                ReleaseVirtualButtons();
                _menuWasOpen = false;
                return;
            }
            if (!_menuWasOpen)
            {
                // Start in the middle of the screen, where the menus open.
                _menuWasOpen = true;
                Mouse mouse = Mouse.current;
                if (mouse != null) { try { mouse.WarpCursorPosition(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)); } catch { } }
            }

            float dt = Time.unscaledDeltaTime;
            Vector2 stick = GamepadInput.LeftStick;
            float pxPerSec = 1300f * _cursorSpeed * Screen.height / 1080f;
            GamepadInput.MoveCursor(stick * pxPerSec * dt);

            bool a = pad.buttonSouth.isPressed;
            if (a != _mouseDown) { _mouseDown = a; GamepadInput.SetMouseButton(a); }
            bool b = pad.buttonEast.isPressed;
            if (b != _escapeDown) { _escapeDown = b; GamepadInput.SetEscape(b); }

            float rs = GamepadInput.RightStick.y;
            if (Mathf.Abs(rs) > 0.3f && Time.unscaledTime >= _nextScroll)
            {
                GamepadInput.Scroll(Mathf.Sign(rs));
                _nextScroll = Time.unscaledTime + Mathf.Lerp(0.22f, 0.06f, Mathf.Abs(rs));
            }
        }

        private void ReleaseVirtualButtons()
        {
            if (_mouseDown) { _mouseDown = false; GamepadInput.SetMouseButton(false); }
            if (_escapeDown) { _escapeDown = false; GamepadInput.SetEscape(false); }
        }
    }
}
