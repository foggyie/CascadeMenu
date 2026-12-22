using System;
using System.Collections.Generic;
using NonsenseMenu.UI;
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

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// One toggleable mod. Adding a new toggle to the menu is a single line in
    /// <see cref="FeatureCatalog.Build"/>.
    /// </summary>
    internal sealed class Feature
    {
        public readonly string Category;   // "Fun", "Movement", "Visual"
        public readonly string Section;    // card inside the page
        public readonly string Title;
        public readonly string Subtitle;
        public readonly Func<bool> Get;
        public readonly Action<bool> Set;
        public readonly Func<bool> Enabled;

        /// <summary>Module settings key opened by the gear next to this toggle.</summary>
        public readonly string SettingsKey;

        public Feature(string category, string section, string title, string subtitle, Func<bool> get, Action<bool> set, Func<bool> enabled = null, string settingsKey = null)
        {
            Category = category;
            Section = section;
            Title = title;
            Subtitle = subtitle;
            Get = get;
            Set = set;
            Enabled = enabled;
            SettingsKey = settingsKey;
        }
    }

    /// <summary>
    /// Declarative list of every toggle in the menu, grouped into category pages.
    ///
    /// Usage:
    ///   FeatureCatalog.BuildPage(config, "Movement", "...", NonsenseIcon.Sliders, menu);
    ///
    /// To add a mod, append one <c>new Feature(...)</c> below; the page, section
    /// and toggle row are created automatically. A SettingsKey adds a small gear
    /// that opens the matching page from <see cref="ModuleSettings"/>.
    /// </summary>
    internal static class FeatureCatalog
    {
        internal static List<Feature> Build(MenuConfig config)
        {
            return new List<Feature>
            {
                // ---------------------------------------------------------
                // Fun
                // ---------------------------------------------------------
                new Feature("Fun", "Toys", "Target gun", "Thin client-side player gun",
                    () => NonsenseMenu.Mods.Tools.GunLibMod.IsArmed(config),
                    value => NonsenseMenu.Mods.Tools.GunLibMod.SetArmed(config, value),
                    settingsKey: "gun"),
                FeatureOf("Fun", "Toys", "Gun target ring", "Draw a ring on the locked player", config.GunShowMarker, settings: "gun"),

                // ---------------------------------------------------------
                // Movement
                // ---------------------------------------------------------
                FeatureOf("Movement", "Joystick fly", "Joystick fly (master)", "Toggle to fly with the sticks", config.JoystickFly, settings: "fly"),
                FeatureOf("Movement", "Gravity", "Block hand link", "Stop other players pulling you around", config.HandLinkBlock),
                new Feature("Movement", "Acrobatics", "Body rotation", "Toggle body rotation on or off",
                    () => config.Acrobatics.Value,
                    value => NonsenseMenu.Mods.Movement.AcrobaticsController.SetActive(value),
                    settingsKey: "acrobatics"),
                new Feature("Movement", "Noclip", "Noclip", "Walk through walls and props",
                    () => config.Noclip.Value,
                    value => NonsenseMenu.Mods.Movement.NoclipController.SetActive(value)),

                // ---------------------------------------------------------
                // Visual (switches only; each visual mod has its own gear panel)
                // ---------------------------------------------------------
                FeatureOf("Visual", "ESP", "ESP Box", "3D, corner or 2D box around each player", config.EspEnabled, settings: "esp.box"),
                FeatureOf("Visual", "ESP", "ESP Skeleton", "Bone skeleton and animated finger joints on each player", config.EspSkeleton, settings: "esp.skeleton"),
                FeatureOf("Visual", "ESP", "ESP Names", "Name, distance and infected badge above each player", config.EspNames, settings: "esp.names"),
                FeatureOf("Visual", "ESP", "ESP Tracers", "Snapline from your hand or screen to each player", config.EspTracers, settings: "esp.tracers"),
                FeatureOf("Visual", "ESP", "ESP Chams", "Highlight player bodies through walls", config.EspChams, settings: "esp.chams"),
                FeatureOf("Visual", "ESP", "ESP Marker", "Through-wall diamond beacon above each player", config.EspMarker, settings: "esp.marker"),
                FeatureOf("Visual", "ESP", "Match Player Color", "Color ESP with each player's gorilla color", config.EspMatchPlayerColor, settings: "esp"),
                FeatureOf("Visual", "ESP", "Highlight Infected", "Color infected / tagged players in fiery red-orange", config.EspInfectedColor, settings: "esp"),
                FeatureOf("Visual", "Cosmetics", "Cosmetic ESP", "Show recognized special cosmetic roles above players", config.EspCosmeticTags, settings: "cosmetics"),
                FeatureOf("Visual", "Cosmetics", "Cosmetic Notifications", "Show a standalone toast when a role cosmetic is detected", config.CosmeticNotifications, settings: "cosmetics"),
                FeatureOf("Visual", "ESP", "Hand Tap Badge", "Show TAP in the player list", config.HandTapIndicator, settings: "esp"),
            };
        }

        /// <summary>Builds a whole category page from the catalog.</summary>
        internal static NonsensePage BuildPage(
            MenuConfig config,
            string category,
            string subtitle,
            NonsenseIcon icon,
            NonsenseMenuBehaviour menu)
        {
            var page = new NonsensePage(category, subtitle, icon);
            Apply(page, config, category, menu);
            return page;
        }

        /// <summary>Adds every catalog toggle of <paramref name="category"/> to a page.</summary>
        internal static void Apply(NonsensePage page, MenuConfig config, string category, NonsenseMenuBehaviour menu)
        {
            List<Feature> features = Build(config);
            string currentSection = null;
            NonsenseSection section = null;

            for (int i = 0; i < features.Count; i++)
            {
                Feature feature = features[i];
                if (feature.Category != category) continue;

                if (section == null || feature.Section != currentSection)
                {
                    currentSection = feature.Section;
                    section = page.Section(feature.Section, null);
                }

                Feature captured = feature;
                Action openSettings = null;
                if (!string.IsNullOrEmpty(captured.SettingsKey) && menu != null)
                {
                    string key = captured.SettingsKey;
                    openSettings = () => menu.OpenModuleSettings(key);
                }

                section.Toggle(captured.Title, captured.Subtitle, captured.Get, captured.Set, true, openSettings);
            }
        }

        private static Feature FeatureOf(
            string category,
            string section,
            string title,
            string subtitle,
            BepInEx.Configuration.ConfigEntry<bool> entry,
            Func<bool> enabled = null,
            string settings = null)
        {
            return new Feature(category, section, title, subtitle, () => entry.Value, value => entry.Value = value, enabled, settings);
        }
    }
}
