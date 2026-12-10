using CascadeMenu.Menu;
using CascadeMenu.Mods.Core;
using CascadeMenu.Mods.Overlays;
using CascadeMenu.Patches;
using CascadeMenu.UI;
using UnityEngine;

namespace CascadeMenu.Mods.Player
{
    /// <summary>
    /// Shared rig state for Ghost and Invisible.
    ///
    /// Both work by pausing your local VRRig (the body other players see):
    ///  - Ghost: the rig freezes where you were, so everyone sees a still
    ///    gorilla there while you move around freely.
    ///  - Invisible: the rig is also moved far below the map, so nobody sees you.
    /// The Local Rig Guard patch is held while paused so the game does not tear
    /// the rig down, and everything is restored the moment both are released.
    /// </summary>
    internal static class RigState
    {
        internal static bool GhostRequested;
        internal static bool InvisibleRequested;

        private static bool _paused;
        private static VRRig _rig;
        private static Vector3 _frozenPosition;
        private static Quaternion _frozenRotation;
        private static float _since;

        internal static bool Paused { get { return _paused; } }
        internal static bool Invisible { get { return _paused && InvisibleRequested; } }
        internal static float Seconds { get { return _paused ? Time.time - _since : 0f; } }

        /// <summary>Called every frame by both mods (idempotent).</summary>
        internal static void Tick()
        {
            bool want = GhostRequested || InvisibleRequested;
            VRRig rig = LocalRig();

            if (want && !_paused && rig != null)
            {
                _rig = rig;
                _frozenPosition = rig.transform.position;
                _frozenRotation = rig.transform.rotation;
                LocalRigGuardPatches.Hold();
                rig.enabled = false;
                _paused = true;
                _since = Time.time;
            }
            else if (!want && _paused)
            {
                Resume();
                return;
            }

            if (!_paused || _rig == null) return;
            if (_rig.enabled) _rig.enabled = false; // something re-enabled it

            if (InvisibleRequested)
            {
                // Far below the map: out of everyone's view and reach.
                _rig.transform.position = new Vector3(_frozenPosition.x, -9000f, _frozenPosition.z);
            }
            else
            {
                _rig.transform.SetPositionAndRotation(_frozenPosition, _frozenRotation);
            }
        }

        internal static void Resume()
        {
            if (!_paused) return;
            _paused = false;
            if (_rig != null) _rig.enabled = true; // PostTick snaps it back to your real body
            _rig = null;
            LocalRigGuardPatches.Unhold();
        }

        private static VRRig LocalRig()
        {
            VRRig rig = VRRig.LocalRig;
            if (rig == null && GorillaTagger.Instance != null) rig = GorillaTagger.Instance.offlineVRRig;
            return rig;
        }

        internal static void Buzz(bool strong)
        {
            if (GorillaTagger.Instance == null) return;
            GorillaTagger.Instance.StartVibration(false, strong ? 0.45f : 0.25f, strong ? 0.12f : 0.06f);
            GorillaTagger.Instance.StartVibration(true, strong ? 0.45f : 0.25f, strong ? 0.12f : 0.06f);
        }
    }

    /// <summary>Common behaviour: a controller button with press / hold / always modes.</summary>
    public abstract class RigPauseMod : Mod
    {
        internal static readonly string[] ModeNames = { "Press to toggle", "Hold the button", "Always on" };

        private readonly VrBindSetting _bind;
        private int _mode;
        private bool _engaged;
        private bool _showHud = true;
        private bool _startedHud;

        internal VrButton Button { get { return _bind.Button; } }
        internal bool Engaged { get { return _engaged; } }

        private protected RigPauseMod(string name, VrButton defaultButton)
        {
            Name = name;
            isToggle = true;
            _bind = new VrBindSetting(this, defaultButton);
            _bind.AddTo(s => AddSetting(s));

            AddSetting(ModSetting.Dropdown("mode", "Activation",
                "Toggle with a press, only while holding, or always while the mod is on",
                ModeNames, () => _mode, v => { _mode = Mathf.Clamp(v, 0, ModeNames.Length - 1); _engaged = false; }));
            AddSetting(ModSetting.Toggle("hud", "Status HUD",
                "Show the Ghost / Invisible status pill while this mod is on",
                () => _showHud, v => _showHud = v));
            AddSetting(ModSetting.Info("state", "State", "Live status",
                () => !IsActive ? "Off" : (_engaged ? "ENGAGED" : "Ready · " + VrInput.Name(_bind.Button)),
                () => _engaged));
        }

        protected abstract void Request(bool on);

        public override void OnEnable()
        {
            _engaged = _mode == 2;
            Request(_engaged);
            if (_showHud) _startedHud = RigStateOverlay.Ensure(true);
        }

        public override void OnDisable()
        {
            _engaged = false;
            Request(false);
            RigState.Tick();
            if (_startedHud)
            {
                RigStateOverlay.Ensure(false);
                _startedHud = false;
            }
        }

        public override void Update()
        {
            bool before = _engaged;
            switch (_mode)
            {
                case 0:
                    if (_bind.Pressed()) _engaged = !_engaged;
                    break;
                case 1:
                    _engaged = _bind.Held();
                    break;
                default:
                    _engaged = true;
                    break;
            }

            if (_engaged != before)
            {
                RigState.Buzz(_engaged);
                ModKit.Notify(Name, _engaged ? Name + " on" : Name + " off");
            }

            Request(_engaged);
            RigState.Tick();
        }

    }

    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class GhostMod : RigPauseMod
    {
        internal static GhostMod Instance;

        public GhostMod() : base("Ghost", VrButton.RightSecondary)
        {
            Instance = this;
        }

        protected override void Request(bool on)
        {
            RigState.GhostRequested = on;
        }
    }

    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class InvisibleMod : RigPauseMod
    {
        internal static InvisibleMod Instance;

        public InvisibleMod() : base("Invisible", VrButton.RightPrimary)
        {
            Instance = this;
        }

        protected override void Request(bool on)
        {
            RigState.InvisibleRequested = on;
        }
    }

    /// <summary>Capsule HUD showing whether you are visible, a ghost or invisible.</summary>
    [PluginToggleable]
    [ModCategory("Overlays")]
    public sealed class RigStateOverlay : OverlayMod
    {
        private static RigStateOverlay _instance;

        public RigStateOverlay()
        {
            _instance = this;
            Name = "Ghost Status";
            DefaultAnchor = HudAnchor.TopCenter;
            DefaultSlot = 0;
            Design = HudDesign.Capsule;
            AccentColor = new Color(0.72f, 0.55f, 1f, 1f);
            BadgeIcon = CascadeIcon.Eye;
            CardWidth = 300f;
            CardHeight = 70f;
            FontSize = 18f;
            RefreshInterval = 0.1f;
        }

        /// <summary>Turns this HUD on/off for Ghost/Invisible. Returns true if it was switched on here.</summary>
        internal static bool Ensure(bool on)
        {
            if (_instance == null) return false;
            if (on)
            {
                if (_instance.IsActive) return false;
                ModRegistry.SetEffect(_instance, true);
                return _instance.IsActive;
            }
            bool stillNeeded = (GhostMod.Instance != null && GhostMod.Instance.IsActive) ||
                               (InvisibleMod.Instance != null && InvisibleMod.Instance.IsActive);
            if (!stillNeeded && _instance.IsActive) ModRegistry.SetEffect(_instance, false);
            return false;
        }

        protected override string Build()
        {
            if (RigState.Invisible)
            {
                return "<color=#B98CFF><b>INVISIBLE</b></color>  <color=#8E9BAE>" + Mathf.FloorToInt(RigState.Seconds) + "s</color>\n" +
                       "<size=80%>nobody can see you</size>";
            }
            if (RigState.Paused)
            {
                return "<color=#7FE7FF><b>GHOST</b></color>  <color=#8E9BAE>" + Mathf.FloorToInt(RigState.Seconds) + "s</color>\n" +
                       "<size=80%>your body is frozen behind you</size>";
            }

            string ghost = GhostMod.Instance != null && GhostMod.Instance.IsActive ? VrInput.Name(GhostMod.Instance.Button) : null;
            string invis = InvisibleMod.Instance != null && InvisibleMod.Instance.IsActive ? VrInput.Name(InvisibleMod.Instance.Button) : null;
            string hint = ghost != null && invis != null ? "Ghost: " + ghost + " · Invis: " + invis
                : ghost != null ? "Ghost: " + ghost
                : invis != null ? "Invisible: " + invis : "ready";
            return "<color=#6CFF9E><b>VISIBLE</b></color>\n<size=80%>" + hint + "</size>";
        }
    }
}
