using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Visual;
using NonsenseMenu.Mods.Overlays;
namespace NonsenseMenu.Mods.Movement
{
    /// <summary>
    /// One-switch wrapper around the existing noclip controller. Enabling walks
    /// through walls; disabling restores every collider the controller cached.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Movement")]
    public sealed class Noclip : Mod
    {
        public Noclip()
        {
            Name = "Noclip";
            isToggle = true;
        }

        public override void OnEnable()
        {
            NoclipController.SetActive(true);
            Plugin.Log?.LogInfo("Nonsense Noclip active.");
        }

        public override void OnDisable()
        {
            NoclipController.SetActive(false);
            Plugin.Log?.LogInfo("Nonsense Noclip stopped.");
        }
    }
}
