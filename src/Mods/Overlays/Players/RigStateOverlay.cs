using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Patches;
using NonsenseMenu.UI;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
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
            BadgeIcon = NonsenseIcon.Eye;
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
