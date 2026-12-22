using UnityEngine;
using NonsenseMenu.Menu;
using NonsenseMenu.Patches;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Visual;
using NonsenseMenu.Mods.Movement;
using NonsenseMenu.Mods.Flight;

namespace NonsenseMenu.Mods.Game
{
    /// <summary>
    /// Installs the gameplay patches and creates the controller that runs the
    /// hand-link and joystick-fly features. The UI only writes config values.
    /// </summary>
    internal static class GameplayMods
    {
        private static bool _initialized;

        internal static void Initialize(MenuConfig config, GameObject host)
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;

            OutgoingEventLimiter.Enabled = config.LimitOutgoing.Value;
            OutgoingEventLimiter.MaxPerSecond = config.MaxOutgoingPerSecond.Value;
            AnalyticsOptOut.Enabled = config.BlockAnalytics.Value;
            PatchManager.Install();

            JoystickFlyController controller = host.AddComponent<JoystickFlyController>();
            controller.Initialize(config);

            AcrobaticsController acrobatics = host.AddComponent<AcrobaticsController>();
            acrobatics.Initialize(config);

            NoclipController noclip = host.AddComponent<NoclipController>();
            noclip.Initialize(config);

            GunLibController gun = host.AddComponent<GunLibController>();
            gun.Initialize(config);
            Plugin.Log?.LogInfo("Nonsense gun library created (thin beam + target ring).");

            VisualsController visuals = host.AddComponent<VisualsController>();
            visuals.Initialize(config);

            // Drives every Mod subclass found by ModRegistry.
            host.AddComponent<ModHost>();
            ModRegistry.Initialize(config);
            NonsenseMenu.Menu.ConfigProfiles.Initialize(config);
            NonsenseMenu.Menu.Favorites.Initialize(config);
            NonsenseMenu.Menu.NotifyStyle.Config = config;
            NonsenseMenu.UI.NonsenseFonts.MenuIndex = config.MenuFont.Value;
            NonsenseMenu.UI.NonsenseFonts.VisualIndex = config.VisualFont.Value;

            // The gun predates the mod system, so its thin Mod wrapper needs the
            // config after the registry created every mod instance.
            GunLibMod.EnsureBound(config);
        }

        internal static void Shutdown()
        {
            PatchManager.Uninstall();
            _initialized = false;
        }
    }
}
