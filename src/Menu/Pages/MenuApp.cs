using System.Collections.Generic;
using NonsenseMenu.UI;
using UnityEngine;
using NonsenseMenu.Mods.Sandbox;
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
using NonsenseMenu.Menu.Skins;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// Builds the page tree. Every open rebuilds it so live data (players, room)
    /// is fresh. Categories are declared in <see cref="FeatureCatalog"/>.
    /// </summary>
    internal static class MenuApp
    {
        /// <summary>
        /// Settings → Dear ImGui. Sub-headers split it into Look, Layout,
        /// Top bar, VR and Overlays (the ImGui menu shows those as sub-tabs).
        /// </summary>
        private static void BuildImGuiSettings(NonsensePage settings, MenuConfig config, NonsenseMenuBehaviour menu)
        {
            NonsenseSection s = settings.Section("Dear ImGui", "Look, layout and behaviour of the Dear ImGui menu style");
            s.LiveLabel("Status", "Whether Dear ImGui is running on this PC",
                    () => config.MenuStyle.Value != 2 ? "Not in use (pick it in Menu style)"
                        : ImGuiMenu.ImGuiBridge.IsOpen ? "Running" : (ImGuiMenu.ImGuiBridge.Problem ?? "Ready"),
                    () => ImGuiMenu.ImGuiBridge.IsOpen);

            s.Subheader("Look")
                .Dropdown("Skin", "Nonsense: the regular layout. Primordial: icon tabs along the bottom, sub-tabs on the left. " +
                              "Astral: gradient banner with stars, sub-tab dropdown. Neverlose: dark sidebar, pill switches, blue accent. " +
                              "Panorama: CS-style see-through panel, underlined tabs. VGUI: classic olive GoldSrc window. " +
                              "Skeet: gamesense look, rainbow line, icon tabs down the left, green accent. " +
                              "Each skin brings its own font and accent (pick Custom accent under Colors to override)",
                    ImGuiMenu.ImGuiSkin.Names,
                    () => config.ImGuiSkin.Value,
                    index => config.ImGuiSkin.Value = index)
                .Dropdown("Colors","Classic ImGui grey, follow the Nonsense theme, or your own accent color",
                    new[] { "Follow menu theme", "Custom accent", "Classic grey" },
                    () => config.ImGuiColorMode.Value,
                    index => config.ImGuiColorMode.Value = index)
                .Swatches("Accent", "Pick an accent (switches Colors to Custom accent)",
                    ImGuiAccentChoices,
                    index =>
                    {
                        config.ImGuiAccent.Value = "#" + ColorUtility.ToHtmlStringRGB(ImGuiAccentChoices[index]);
                        config.ImGuiColorMode.Value = 1;
                    })
                .ColorWheel("Accent color wheel", "Drag on the circle for any color (switches Colors to Custom accent)",
                    () =>
                    {
                        string hex = config.ImGuiAccent.Value ?? "#7C5CFF";
                        if (!hex.StartsWith("#")) hex = "#" + hex;
                        return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : new Color(0.49f, 0.36f, 1f, 1f);
                    },
                    color =>
                    {
                        config.ImGuiAccent.Value = "#" + ColorUtility.ToHtmlStringRGB(color);
                        config.ImGuiColorMode.Value = 1;
                    })
                .TextField("Accent hex", "Exact accent color, e.g. #7C5CFF", "#RRGGBB", 7,
                    () => config.ImGuiAccent.Value,
                    value =>
                    {
                        Color parsed;
                        string hex = value.StartsWith("#") ? value : "#" + value;
                        if (ColorUtility.TryParseHtmlString(hex, out parsed))
                        {
                            config.ImGuiAccent.Value = hex.ToUpperInvariant();
                            config.ImGuiColorMode.Value = 1;
                        }
                    })
                .Dropdown("Font", "The menu's font, in every skin. \"Match the skin\" lets skins like Skeet use their own. Segoe UI is smooth and sharp; Pixel is the classic (blocky) Dear ImGui font",
                    new[] { "Pixel (classic)", "Segoe UI", "Consolas", "Inter", "Bahnschrift", "Tahoma", "Verdana", "Match the skin" },
                    () => config.ImGuiFontOverSkin.Value ? Mathf.Clamp(config.ImGuiFont.Value, 0, 6) : 7,
                    index =>
                    {
                        if (index >= 7)
                        {
                            config.ImGuiFontOverSkin.Value = false;
                        }
                        else
                        {
                            config.ImGuiFont.Value = index;
                            config.ImGuiFontOverSkin.Value = true;
                        }
                    })
                .Slider("Text size", "Size of text and widgets (same as the A- / A+ buttons)",
                    0.7f, 1.8f,
                    () => config.ImGuiScale.Value,
                    value => config.ImGuiScale.Value = value,
                    value => Mathf.RoundToInt(value * 100f) + "%")
                .Toggle("Normal ImGui", "Just plain Dear ImGui: its own dark look, title bar, tabs on top, checkboxes and sliders. No skin, header, toolbar, cards or effects. Corner rounding, Accent color and Font below still apply",
                    () => config.ImGuiSimple.Value,
                    value => config.ImGuiSimple.Value = value)
                .Dropdown("Corners", "Round = soft corners; Sharp = 90 degree corners and edges everywhere",
                    new[] { "Round (soft)", "Sharp (90°)" },
                    () => config.ImGuiCorners.Value,
                    index => config.ImGuiCorners.Value = index)
                .Slider("Corner rounding", "How round the corners are when Corners is Round",
                    0f, 16f,
                    () => config.ImGuiRounding.Value,
                    value => config.ImGuiRounding.Value = value,
                    value => value < 0.5f ? "Sharp" : value.ToString("0") + " px")
                .Slider("Window opacity", "How see-through the ImGui window is",
                    0.4f, 1f,
                    () => config.ImGuiOpacity.Value,
                    value => config.ImGuiOpacity.Value = value,
                    value => Mathf.RoundToInt(value * 100f) + "%")
                .Dropdown("Spacing", "How tight or roomy rows and buttons are",
                    new[] { "Compact", "Normal", "Comfy" },
                    () => config.ImGuiDensity.Value,
                    index => config.ImGuiDensity.Value = index)
                .Toggle("Borders", "Outline windows, panels and popups",
                    () => config.ImGuiBorders.Value,
                    value => config.ImGuiBorders.Value = value)
                .Toggle("Tooltips", "Show a description when you hover a row",
                    () => config.ImGuiTooltips.Value,
                    value => config.ImGuiTooltips.Value = value)
                .Toggle("ImGui mouse cursor", "Draw ImGui's own pointer on PC (turn on if the mouse sometimes disappears)",
                    () => config.ImGuiSoftCursor.Value,
                    value => config.ImGuiSoftCursor.Value = value);

            string[] imguiImages = NonsenseBackgroundManager.ListImageNames(config.BackgroundImagePath.Value);
            s.Subheader("Background")
                .Dropdown("Background", "Solid is fully solid (ignores Window opacity). Clear is see-through, Frosted is milky glass (in VR there is nothing behind to blur), Image shows your picture",
                    new[] { "Solid (default)", "Clear", "Frosted glass", "Image" },
                    () => config.ImGuiBackground.Value,
                    index =>
                    {
                        config.ImGuiBackground.Value = index;
                        // Keep the macOS window's Surface preset in step (Settings > Background).
                        if (index == 0) { config.WindowSurfaceStyle.Value = 2; config.WindowSolidness.Value = 1.00f; }
                        else if (index == 1) { config.WindowSurfaceStyle.Value = 1; config.WindowSolidness.Value = 0.10f; }
                        else if (index == 2) { config.WindowSurfaceStyle.Value = 0; config.WindowSolidness.Value = 0.55f; }
                        if (index == 3 && NonsenseBackgroundManager.CurrentTexture == null)
                            NonsenseBackgroundManager.SyncFromConfig(config, true);
                    })
                .Button("Upload image", "Pick a PNG or JPG from your PC (switches Background to Image). Note: the file dialog opens through PowerShell",
                    "Browse...", () =>
                    {
                        config.ImGuiBackground.Value = 3;
                        menu.BrowseBackgroundImage();
                    }, true)
                .Dropdown("Image", "Pictures in BepInEx/config/NonsenseMenu/Backgrounds (shared with the macOS window)",
                    imguiImages,
                    () => NonsenseBackgroundManager.IndexOfImage(imguiImages, config.BackgroundImagePath.Value),
                    index =>
                    {
                        if (index < 0 || index >= imguiImages.Length) return;
                        menu.SelectBackgroundImage(imguiImages[index]);
                        if (!string.Equals(imguiImages[index], "None", System.StringComparison.OrdinalIgnoreCase))
                            config.ImGuiBackground.Value = 3;
                    })
                .Slider("Glass blur", "Frosted glass: how blurry the game behind the window is",
                    0f, 1f,
                    () => config.ImGuiGlassBlur.Value,
                    value => config.ImGuiGlassBlur.Value = value,
                    value => value < 0.1f ? "Clear glass" : value < 0.45f ? "Light" : value < 0.8f ? "Medium" : "Heavy")
                .Slider("Glass tint", "Frosted glass: how much menu color covers the blur",
                    0f, 0.9f,
                    () => config.ImGuiGlassTint.Value,
                    value => config.ImGuiGlassTint.Value = value,
                    value => Mathf.RoundToInt(value * 100f) + "%")
                .Toggle("Glass upside down fix", "Turn on if the game behind the frosted glass looks upside down",
                    () => config.ImGuiGlassFlip.Value,
                    value => config.ImGuiGlassFlip.Value = value)
                .Slider("Image frost", "How frosted your background picture is, from sharp to heavily frosted",
                    0f, 1f,
                    () => config.ImGuiBgFrost.Value,
                    value => config.ImGuiBgFrost.Value = value,
                    value => value < 0.01f ? "Sharp (no frost)" : value < 0.4f ? "Light frost" : value < 0.75f ? "Frosted" : "Heavy frost")
                .Slider("Image dim", "Darken the picture so text stays easy to read",
                    0f, 0.9f,
                    () => config.ImGuiBgDim.Value,
                    value => config.ImGuiBgDim.Value = value,
                    value => Mathf.RoundToInt(value * 100f) + "%");

            s.Subheader("Background effect")
                .Dropdown("Effect", "An animated layer behind the menu (works with every background)",
                    new[] { "None", "Liquid", "Smoke", "Flow lines", "Particles", "Aurora", "Starfield", "Synthwave grid", "Digital rain", "Bubbles", "Hex pulse" },
                    () => config.ImGuiBgEffect.Value,
                    index => config.ImGuiBgEffect.Value = index)
                .Toggle("Cycle effects", "Moves through every effect on its own, one every 20 seconds",
                    () => config.ImGuiBgEffectCycle.Value,
                    value => config.ImGuiBgEffectCycle.Value = value)
                .Toggle("Follows cursor", "The effect reacts when the mouse or VR pointer moves over the menu",
                    () => config.ImGuiBgEffectReact.Value,
                    value => config.ImGuiBgEffectReact.Value = value)
                .Slider("Effect strength", "How visible the effect is",
                    0.1f, 1f,
                    () => config.ImGuiBgEffectStrength.Value,
                    value => config.ImGuiBgEffectStrength.Value = value,
                    value => Mathf.RoundToInt(value * 100f) + "%")
                .Slider("Effect speed", "How fast the effect moves",
                    0.2f, 3f,
                    () => config.ImGuiBgEffectSpeed.Value,
                    value => config.ImGuiBgEffectSpeed.Value = value,
                    value => value.ToString("0.0") + "x");

            s.Subheader("Layout")
                .Dropdown("Tab layout", "Left sidebar is grouped (Main / Mods / System) and scrolls with wheel, stick or drag",
                    new[] { "Top (scrolling row)", "Left sidebar (grouped)", "Bottom", "Top (all tabs, in rows)" },
                    () => config.ImGuiTabs.Value,
                    index => config.ImGuiTabs.Value = index)
                .Toggle("Card layout", "Sections as boxes (two columns on a wide window), label on the left and the switch on the right",
                    () => config.ImGuiCards.Value,
                    value => config.ImGuiCards.Value = value)
                .Toggle("Clean header", "One slim top row (title, room, search, ⚙ menu, leave). Off: the old info line + toolbar",
                    () => config.ImGuiCleanHeader.Value,
                    value => config.ImGuiCleanHeader.Value = value)
                .Toggle("Mod tiles","Mods as a grid of tiles: switch or ▶ run, ⋮ settings and ☆ star on each; click a tile to toggle it",
                    () => config.ImGuiModTiles.Value,
                    value => config.ImGuiModTiles.Value = value)
                .Toggle("Smooth scroll", "Glide the page when you scroll instead of jumping",
                    () => config.ImGuiSmoothScroll.Value,
                    value => config.ImGuiSmoothScroll.Value = value)
                .Slider("Sidebar width", "Width of the left tab sidebar",
                    120f, 320f,
                    () => config.ImGuiSidebarWidth.Value,
                    value => config.ImGuiSidebarWidth.Value = value,
                    value => value.ToString("0") + " px")
                .Dropdown("Window size", "Size of the ImGui window on PC; picking one resizes it now",
                    new[] { "Small", "Medium", "Large", "Full screen" },
                    () => config.ImGuiWindowSize.Value,
                    index =>
                    {
                        config.ImGuiWindowSize.Value = index;
                        ImGuiMenu.ImGuiBridge.ResetWindow = true;
                    })
                .Toggle("Remember size and spot", "Reopen the PC window where you left it, at the size you dragged it to",
                    () => config.ImGuiRemember.Value,
                    value => config.ImGuiRemember.Value = value)
                .Button("Reset window", "Forget the saved spot and size and center the window", "Reset",
                    () =>
                    {
                        config.ImGuiWindowRect.Value = string.Empty;
                        ImGuiMenu.ImGuiBridge.ResetWindow = true;
                    }, false);

            s.Subheader("Opening")
                .Dropdown("Open position", "Where the PC window appears when you open the menu",
                    new[] { "Where I left it", "Center", "Left side", "Right side", "Top", "Bottom", "Under the mouse" },
                    () => config.ImGuiOpenSpot.Value,
                    index => config.ImGuiOpenSpot.Value = index)
                .Dropdown("Open animation", "How the menu appears (PC and VR)",
                    new[] { "Instant", "Fade", "Slide up", "Slide down", "Pop" },
                    () => config.ImGuiOpenAnim.Value,
                    index => config.ImGuiOpenAnim.Value = index)
                .Slider("Animation time", "How long the open animation takes",
                    0.05f, 1f,
                    () => config.ImGuiOpenTime.Value,
                    value => config.ImGuiOpenTime.Value = value,
                    value => value.ToString("0.00") + " s");

            s.Subheader("Top bar")
                .TextField("Title", "Text in the title bar", "Nonsense", 32,
                    () => config.ImGuiTitle.Value,
                    value => config.ImGuiTitle.Value = string.IsNullOrEmpty(value) ? "Nonsense" : value)
                .TextField("Your name", "Shown in the top bar (empty = your Gorilla Tag name)", "Your Gorilla Tag name", 24,
                    () => config.ImGuiName.Value,
                    value => config.ImGuiName.Value = value ?? string.Empty);
            InfoToggle(s, config, "Show name", "Your name", 1);
            InfoToggle(s, config, "Show room code", "The code of the room you are in", 2);
            InfoToggle(s, config, "Show region", "Server region next to the room code", 32);
            InfoToggle(s, config, "Show player count", "Players in the room / max players", 4);
            InfoToggle(s, config, "Show master", "Whether you are the room's master client", 512);
            InfoToggle(s, config, "Show ping", "Your ping to the server", 8);
            InfoToggle(s, config, "Show FPS", "Frames per second", 16);
            InfoToggle(s, config, "Show time", "The clock", 64);
            InfoToggle(s, config, "Show date", "Today's date", 128);
            InfoToggle(s, config, "Show version", "Nonsense version", 256);
            s.Toggle("24 hour clock", "15:04 instead of 3:04 PM",
                () => config.ImGui24h.Value,
                value => config.ImGui24h.Value = value);

            s.Subheader("VR")
                .Dropdown("Display", "Auto = on screen on PC, floating panel in VR. Wrist = rides on your left hand like a watch. Held = locked to your left hand like a tablet; grip it to move it",
                    new[] { "Auto", "Always on screen", "Always world panel", "On your left wrist", "Held on left wrist" },
                    () => config.ImGuiDisplay.Value,
                    index =>
                    {
                        config.ImGuiDisplay.Value = index;
                        ImGuiMenu.ImGuiBridge.Recenter();
                    })
                .Dropdown("Wrist hand", "Which wrist the wrist panel rides on. You point and click with the other hand",
                    new[] { "Left wrist", "Right wrist" },
                    () => config.ImGuiWristHand.Value,
                    index =>
                    {
                        config.ImGuiWristHand.Value = index;
                        ImGuiMenu.ImGuiBridge.Recenter();
                    })
                .Toggle("Compact VR panel", "Small panel laid out like the PC window, same text size. Off = the big full panel",
                    () => config.ImGuiVrCompact.Value,
                    value =>
                    {
                        config.ImGuiVrCompact.Value = value;
                        ImGuiMenu.ImGuiBridge.Recenter();
                    })
                .Slider("Wrist smoothing", "How smoothly the wrist panel follows your hand (0 = locked to it, takes out shake)",
                    0f, 1f,
                    () => config.ImGuiWristSmoothing.Value,
                    value => config.ImGuiWristSmoothing.Value = value,
                    value => value <= 0.01f ? "Off" : Mathf.RoundToInt(value * 100f) + "%")
                .Slider("Panel distance", "How close the VR panel opens in front of you",
                    0.3f, 1.5f,
                    () => config.ImGuiPanelDistance.Value,
                    value => config.ImGuiPanelDistance.Value = value,
                    value => value.ToString("0.00") + " m")
                .Slider("Panel height", "How high the VR panel opens compared to your eyes",
                    -0.5f, 0.4f,
                    () => config.ImGuiPanelHeight.Value,
                    value => config.ImGuiPanelHeight.Value = value,
                    value => (value >= 0f ? "+" : "") + value.ToString("0.00") + " m")
                .Slider("Panel side", "Open the VR panel to your left or right instead of straight ahead",
                    -0.6f, 0.6f,
                    () => config.ImGuiPanelSide.Value,
                    value => config.ImGuiPanelSide.Value = value,
                    value => Mathf.Abs(value) < 0.01f ? "Center" : (value < 0f ? "Left " : "Right ") + Mathf.Abs(value).ToString("0.00") + " m")
                .Button("Reopen panel here", "Move the VR panel to the spot set above, now", "Place",
                    () => ImGuiMenu.ImGuiBridge.Recenter(), false)
                .Slider("Panel size", "Width of the VR panel (saved). In VR: drag the grip in its bottom-right corner, or grip it and push the stick left/right",
                    0.25f, 1.6f,
                    () => config.ImGuiPanelSize.Value,
                    value => config.ImGuiPanelSize.Value = value,
                    value => value.ToString("0.00") + " m")
                .Dropdown("Image orientation", "Only change this if the panel shows upside down",
                    new[] { "Auto detect", "Normal", "Flipped" },
                    () => config.ImGuiFlip.Value,
                    index => config.ImGuiFlip.Value = index);

            s.Subheader("Overlays")
                .Toggle("Follow menu style", "With the Dear ImGui menu style, HUDs and notifications switch to ImGui automatically",
                    () => config.ImGuiOverlayFollow.Value,
                    value => config.ImGuiOverlayFollow.Value = value)
                .Toggle("ImGui notifications", "Draw every notification with Dear ImGui (any menu style)",
                    () => config.ImGuiNotifications.Value,
                    value => config.ImGuiNotifications.Value = value)
                .Dropdown("Notification position", "Where notifications spawn (more look options on the Notifications page)",
                    NotifyStyle.Places,
                    () => NotifyStyle.Place,
                    index => config.NotifyPlace.Value = Mathf.Clamp(index, 0, 8))
                .Toggle("ImGui HUDs", "Draw every HUD overlay with Dear ImGui instead of the 3D HUD cards (any menu style)",
                    () => config.ImGuiHuds.Value,
                    value => config.ImGuiHuds.Value = value)
                .Dropdown("HUD size", "Text size of the ImGui HUDs",
                    new[] { "Small", "Medium", "Large" },
                    () => config.ImGuiHudSize.Value,
                    index => config.ImGuiHudSize.Value = index)
                .Dropdown("HUD font", "Font of the ImGui HUDs",
                    new[] { "Same as menu", "Pixel", "Segoe UI", "Consolas" },
                    () => config.ImGuiHudFont.Value,
                    index => config.ImGuiHudFont.Value = index)
                .Dropdown("HUD spread", "How far HUDs sit from the middle of your view (Close keeps them in sight in VR)",
                    new[] { "Close", "Normal", "Screen edges" },
                    () => config.ImGuiHudSpread.Value,
                    index => config.ImGuiHudSpread.Value = index)
                .Dropdown("HUD look", "Card, see-through Glass, Minimal (text only, no box) or Primordial (used automatically with the Primordial skin)",
                    new[] { "Card", "Glass", "Minimal", "Primordial" },
                    () => config.ImGuiHudLook.Value,
                    index => config.ImGuiHudLook.Value = index)
                .Slider("HUD opacity", "How solid every HUD box is",
                    0.1f, 1f,
                    () => config.ImGuiHudOpacity.Value,
                    value => config.ImGuiHudOpacity.Value = value,
                    value => Mathf.RoundToInt(value * 100f) + "%")
                .Slider("HUD rounding", "Corner rounding of the HUD boxes",
                    0f, 16f,
                    () => config.ImGuiHudRounding.Value,
                    value => config.ImGuiHudRounding.Value = value,
                    value => value < 0.5f ? "Sharp" : value.ToString("0") + " px")
                .Swatches("HUD accent", "One accent for every HUD",
                    ImGuiAccentChoices,
                    index => config.ImGuiHudAccent.Value = "#" + ColorUtility.ToHtmlStringRGB(ImGuiAccentChoices[index]))
                .Button("HUD own colors", "Each HUD uses its own accent again", "Reset",
                    () => config.ImGuiHudAccent.Value = string.Empty, false);
        }

        private static void InfoToggle(NonsenseSection section, MenuConfig config, string title, string subtitle, int bit)
        {
            section.Toggle(title, subtitle + " (top bar)",
                () => (config.ImGuiInfoItems.Value & bit) != 0,
                value => config.ImGuiInfoItems.Value = value
                    ? config.ImGuiInfoItems.Value | bit
                    : config.ImGuiInfoItems.Value & ~bit);
        }

        /// <summary>Quick accent picks for the Dear ImGui menu.</summary>
        private static readonly Color[] ImGuiAccentChoices =
        {
            new Color(0.49f, 0.36f, 1f), new Color(0.26f, 0.62f, 1f), new Color(0.2f, 0.85f, 0.75f),
            new Color(0.35f, 0.9f, 0.45f), new Color(1f, 0.78f, 0.25f), new Color(1f, 0.48f, 0.25f),
            new Color(1f, 0.33f, 0.45f), new Color(0.95f, 0.4f, 0.85f), new Color(0.85f, 0.88f, 0.95f)
        };

        public static List<NonsensePage> Build(NonsenseMenuBehaviour menu, MenuConfig config, MenuState state)
        {
            var pages = new List<NonsensePage>();
            pages.Add(BuildHome(menu, config));
            pages.Add(EnabledModsPage.Build(menu));
            pages.Add(ThemesPage.Build(menu));
            pages.Add(GunLibPage.Build(menu, config));
            pages.Add(PlayerActions.BuildPlayersPage(menu));
            pages.Add(MothershipPage.Build());
            pages.Add(BuildNotifications(menu, config));
            pages.Add(BuildFun(menu, config));
            pages.Add(SandboxPage.Build(menu));
            pages.Add(BuildMovement(menu, config));
            pages.Add(BuildVisual(menu, config));
            pages.Add(WorldPage.Build(menu));
            pages.Add(CosmeticBrowser.BuildCategoriesPage(menu));
            pages.Add(CosmeticShop.BuildPage(menu));
            pages.Add(NonsenseMenu.Mods.Cosmetics.NewCosmetics.BuildPage(menu));

            // One sidebar tab per discovered module category (Overlays, Tools,
            // Flight, Desktop, Performance, Super, ...). Skip categories that
            // are already merged into Fun, Movement, and Visual above.
            List<string> categories = ModRegistry.Categories();
            for (int i = 0; i < categories.Count; i++)
            {
                string cat = categories[i];
                if (cat == "Fun" || cat == "Movement" || cat == "Visual" || cat == "World") continue;
                pages.Add(ModRegistry.BuildCategoryPage(menu, cat));
            }

            pages.Add(BuildUtilities(menu, config));
            pages.Add(ProfilerPage.Build(menu, config));
            if (config.DebugConsoleEnabled.Value)
            {
                pages.Add(NonsenseMenu.Mods.Tools.DebugConsole.BuildPage(menu, config));
            }
            pages.Add(BuildSettings(menu, config));
            pages.Add(BuildAbout());
            pages.Add(BuildGallery(menu, state));
            if (config.SimpleTabs.Value) SimpleTabs.Apply(pages);
            else if (config.FewerTabs.Value) TuckAway(pages, menu);
            return pages;
        }

        // -----------------------------------------------------------------
        // Fewer tabs: rarely used pages leave the sidebar and open from a hub
        // (Settings, Cosmetics or Home) instead. Nothing is removed.
        // -----------------------------------------------------------------
        private static readonly string[] SettingsHub = { "Themes", "Notifications", "Profiler", "Utilities", "Debug Console", "Controls", "About" };
        private static readonly string[] CosmeticsHub = { "Shop", "New Cosmetics" };
        private static readonly string[] HomeHub = { "GunLib", "PropForge" };

        private static void TuckAway(List<NonsensePage> pages, NonsenseMenuBehaviour menu)
        {
            NonsensePage settings = pages.Find(p => p.Title == "Settings");
            NonsensePage cosmetics = pages.Find(p => p.Title == "Cosmetics");
            NonsensePage home = pages.Find(p => p.Title == "Home");

            AddHub(pages, menu, settings, "More settings", "Themes, notifications, tools for the menu itself", SettingsHub);
            AddHub(pages, menu, cosmetics, "More", "The shop and what the last update added", CosmeticsHub);

            // Home lists every tucked-away page, so nothing is ever hard to find.
            var all = new List<string>(HomeHub);
            all.AddRange(CosmeticsHub);
            all.AddRange(SettingsHub);
            AddHub(pages, menu, home, "More pages", "Pages that are not in the sidebar (fewer tabs)", all.ToArray());
        }

        private static void AddHub(List<NonsensePage> pages, NonsenseMenuBehaviour menu, NonsensePage hub, string title, string description, string[] titles)
        {
            NonsenseSection section = null;
            for (int i = 0; i < titles.Length; i++)
            {
                NonsensePage page = pages.Find(p => p.Title == titles[i]);
                if (page == null || page == hub) continue;
                page.HiddenFromSidebar = true;
                if (hub == null) continue;
                if (section == null) section = hub.Section(title, description);
                string tag = page.Tag as string;
                string name = page.Title;
                section.Button(name, string.IsNullOrEmpty(page.Subtitle) ? "Open " + name : page.Subtitle, "Open",
                    () => menu.OpenPage(tag, name), true);
            }
        }

        // -----------------------------------------------------------------
        // Home
        // -----------------------------------------------------------------
        private static NonsensePage BuildHome(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            var home = new NonsensePage("Home", "Nonsense for Gorilla Tag", NonsenseIcon.Home);
            home.Section("Welcome", "A macOS Sequoia inspired interface, rebuilt for VR.")
                .Hero("Nonsense", "Dark glass, traffic lights and native-feeling controls", PluginInfo.DisplayVersion)
                .LiveLabel("Active mods", "Mods currently running in the background",
                    () => ModRegistry.ActiveCount + " active · " + ModRegistry.EnabledCount + " armed",
                    () => ModRegistry.ActiveCount > 0)
                .Button("Disable all active mods", "Emergency panic switch to disarm every running mod", "Panic Stop",
                    () =>
                    {
                        ModRegistry.DisableAll();
                        menu.ShowToast("Panic Stop", "All active mods have been disarmed.");
                    }, false)
                .Button("Re-center window", "Place the menu level, in front of you", "Recenter", menu.RecenterMenu, true)
                .Button("Send a notification", "Preview the Nonsense toast style", "Notify",
                    () => menu.ShowToast("Nonsense", "This is a notification."), false);

            // Live lobby details live here now; the Players tab is just the
            // roster and the per-player actions.
            PlayerActions.AppendRoomSection(home);

            home.Section("Appearance", "Seasonal presets and a custom palette")
                .Label("Current theme", "Applied to every tab and popup", menu.Theme.Name)
                .Button("Open Themes", "Presets, seasonal auto and the custom color picker", "Themes",
                    menu.OpenThemesPage, true);

            return home;
        }

        // -----------------------------------------------------------------
        // Notifications
        // -----------------------------------------------------------------
        private static NonsensePage BuildNotifications(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            var page = new NonsensePage("Notifications", "Pick which events pop up, and where", NonsenseIcon.Sparkle);
            page.Tag = "nonsense.notifications";

            page.Section("Player events", "Shown even while the menu is closed")
                .Toggle("Player joins", "Someone enters the room",
                    () => config.NotifyJoins.Value,
                    value => config.NotifyJoins.Value = value)
                .Toggle("Player leaves", "Someone leaves the room",
                    () => config.NotifyLeaves.Value,
                    value => config.NotifyLeaves.Value = value)
                .Toggle("You become master", "You are now hosting the room",
                    () => config.NotifyMaster.Value,
                    value => config.NotifyMaster.Value = value)
                .Toggle("Master changes", "Another player becomes the host",
                    () => config.NotifyMasterChanges.Value,
                    value => config.NotifyMasterChanges.Value = value)
                .Toggle("Room changes", "You join a different room or code",
                    () => config.NotifyRoom.Value,
                    value => config.NotifyRoom.Value = value)
                .Toggle("Modder alerts", "A joining player has spoof-flagged cosmetics",
                    () => config.NotifyModder.Value,
                    value => config.NotifyModder.Value = value);

            page.Section("Cosmetic alerts", "Special cosmetic detection")
                .Toggle("Special cosmetic found", "Show a card when a special cosmetic is detected",
                    () => config.CosmeticNotifications.Value,
                    value => config.CosmeticNotifications.Value = value)
                .Toggle("Cosmetic ESP", "Tag special cosmetic roles above players",
                    () => config.EspCosmeticTags.Value,
                    value =>
                    {
                        config.EspCosmeticTags.Value = value;
                        menu.QueueRebuild();
                    });

            // One look for every notification: Dear ImGui, the 3D card and the macOS window.
            page.Section("Look & placement", "Applies to every notification, in every menu style")
                .Dropdown("Position", "Where notifications spawn",
                    NotifyStyle.Places,
                    () => NotifyStyle.Place,
                    index => config.NotifyPlace.Value = Mathf.Clamp(index, 0, 8))
                .Dropdown("On hand (VR)", "In VR, pop notifications up just above a hand (like a watch) instead of in front of your face",
                    NotifyStyle.Hands,
                    () => NotifyStyle.Hand,
                    index => config.NotifyHand.Value = Mathf.Clamp(index, 0, 3))
                .Dropdown("Style", "Card, one-line Compact, Minimal with an accent bar, or see-through Glass",
                    NotifyStyle.Looks,
                    () => NotifyStyle.Look,
                    index => config.NotifyLook.Value = index)
                .Dropdown("Size", "How big notifications are",
                    NotifyStyle.Sizes,
                    () => Mathf.Clamp(config.NotifySize.Value, 0, 2),
                    index => config.NotifySize.Value = index)
                .Dropdown("Animation", "How they come in",
                    NotifyStyle.Animations,
                    () => NotifyStyle.Animation,
                    index => config.NotifyAnimation.Value = index)
                .Slider("Duration", "How long each one stays",
                    1.5f, 12f,
                    () => config.NotifyDuration.Value,
                    value => config.NotifyDuration.Value = value,
                    value => value.ToString("0.0") + " s")
                .Stepper("Max shown", "How many can be on screen at once",
                    1, 8,
                    () => NotifyStyle.Max,
                    value => config.NotifyMax.Value = value)
                .Toggle("Icon", "The round accent icon on the left",
                    () => config.NotifyIcon.Value,
                    value => config.NotifyIcon.Value = value)
                .Toggle("Timer bar", "A thin line that shrinks while it stays",
                    () => config.NotifyTimer.Value,
                    value => config.NotifyTimer.Value = value);

            page.Section("Colors", "Empty accent follows the menu; background presets or your own hex")
                .Swatches("Accent", "Pick the notification accent color",
                    ImGuiAccentChoices,
                    index => config.NotifyAccent.Value = "#" + ColorUtility.ToHtmlStringRGB(ImGuiAccentChoices[index]))
                .TextField("Accent hex", "Exact accent, e.g. #FF66CC (empty = menu accent)", "#RRGGBB", 7,
                    () => config.NotifyAccent.Value,
                    value =>
                    {
                        string hex = string.IsNullOrEmpty(value) ? string.Empty : (value.StartsWith("#") ? value : "#" + value);
                        Color parsed;
                        if (hex.Length == 0 || ColorUtility.TryParseHtmlString(hex, out parsed)) config.NotifyAccent.Value = hex.ToUpperInvariant();
                    })
                .Button("Use menu accent", "Follow the menu's accent color again", "Reset",
                    () => config.NotifyAccent.Value = string.Empty, false)
                .Dropdown("Background", "The card color",
                    NotifyStyle.BackgroundNames,
                    () => NotifyStyle.BackgroundIndex(),
                    index => config.NotifyBackground.Value = NotifyStyle.BackgroundValues[Mathf.Clamp(index, 0, NotifyStyle.BackgroundValues.Length - 1)])
                .Slider("Opacity", "How solid the card is",
                    0.3f, 1f,
                    () => config.NotifyOpacity.Value,
                    value => config.NotifyOpacity.Value = value,
                    value => Mathf.RoundToInt(value * 100f) + "%");

            page.Section("Try it", "See the current look right away")
                .Button("Test notification", "Show one notification with the current look", "Test",
                    () => StandaloneNotificationOverlay.Notify(
                        "Nonsense", "This is how notifications look now."), true)
                .Button("Test a stack", "Show three at once to see how they stack", "Test x3",
                    () =>
                    {
                        StandaloneNotificationOverlay.Notify("Player joined", "monke123 joined the room");
                        StandaloneNotificationOverlay.Notify("Master client", "You are now the master");
                        StandaloneNotificationOverlay.Notify("Mod enabled", "Walk Sim is on");
                    }, false)
                .Button("Reset look", "Put every notification style option back to default", "Reset",
                    () =>
                    {
                        config.NotifyPlace.Value = 8;
                        config.NotifyLook.Value = 0;
                        config.NotifySize.Value = 1;
                        config.NotifyAnimation.Value = 0;
                        config.NotifyDuration.Value = 4.5f;
                        config.NotifyMax.Value = 4;
                        config.NotifyIcon.Value = true;
                        config.NotifyTimer.Value = true;
                        config.NotifyAccent.Value = string.Empty;
                        config.NotifyBackground.Value = string.Empty;
                        config.NotifyOpacity.Value = 0.94f;
                    }, false);

            return page;
        }

        // -----------------------------------------------------------------
        // Fun
        // -----------------------------------------------------------------
        private static NonsensePage BuildFun(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            var fun = FeatureCatalog.BuildPage(config, "Fun", "Toys and whole-lobby actions", NonsenseIcon.Sparkle, menu);

            fun.Section("Lobby", "Client-side actions, applied immediately")
                .Button("Mark random player", "Lock the gun onto someone in the room", "Mark",
                    () =>
                    {
                        string name;
                        bool ok = FunActions.MarkRandom(out name);
                        menu.ShowToast("Mark", ok ? name + " marked." : "No player available.");
                    }, true)
                .Button("Clear selection", "Remove the list highlight and gun target", "Clear",
                    () =>
                    {
                        FunActions.ClearSelection();
                        menu.ShowToast("Selection", "Cleared.");
                    }, false)
                .Toggle("Teleport gun", "Aim anywhere and pull the trigger to teleport there",
                    () => ModRegistry.IsEnabledByName("Teleport Gun Enhanced"),
                    value => ModRegistry.SetEnabledByName("Teleport Gun Enhanced", value))
                .Button("Teleport to random player", "Move next to someone (client-side)", "Go",
                    () =>
                    {
                        NetPlayer player = FunActions.RandomPlayer();
                        if (player == null)
                        {
                            menu.ShowToast("Teleport", "No other players in this room.");
                            return;
                        }

                        bool moved = PlayerActions.TeleportTo(player);
                        menu.ShowToast("Teleport", moved
                            ? "Moved next to " + PlayerActions.SafeName(player)
                            : "That player's rig is not ready.");
                    }, false)
                .Button("Mute everyone", "Local manual mute for all players", "Mute",
                    () =>
                    {
                        int count = FunActions.MuteAll(true);
                        menu.ShowToast("Mute all", count + " player(s) muted.");
                        menu.RefreshPlayerList(true);
                    }, false)
                .Button("Unmute everyone", "Restore every manual mute", "Unmute",
                    () =>
                    {
                        int count = FunActions.MuteAll(false);
                        menu.ShowToast("Unmute all", count + " player(s) unmuted.");
                        menu.RefreshPlayerList(true);
                    }, false)
                .Button("Copy room code", "Clipboard: current room name", "Copy",
                    () => PlayerActions.Copy(FunActions.RoomName()), false)
                .Button("Copy all player names", "Clipboard: comma separated", "Copy",
                    () => PlayerActions.Copy(FunActions.AllNames()), false);

            Mod construction = ModRegistry.Find("Construction");
            if (construction != null)
            {
                Mod captured = construction;
                System.Action openSettings = captured.HasSettings && menu != null
                    ? (System.Action)(() => menu.OpenModSettings(captured))
                    : null;

                NonsenseSection constructionSection = fun.Section("Construction",
                        "Physics pieces, welding and demolition")
                    .Toggle(captured.Name,
                        "Aim with the grip; trigger builds, welds or fires",
                        () => captured.Enabled && captured.IsActive,
                        value => ModRegistry.SetEffect(captured, value),
                        true,
                        openSettings)
                    .Button("Undo last piece", "Remove the newest piece in the build", "Undo",
                        () => Construction.UndoForMenu(), false)
                    .Button("Clear build", "Delete every construction piece and weld", "Clear",
                        () => Construction.ClearAllForMenu(), false);

                if (menu != null)
                {
                    constructionSection.Button("Construction settings",
                        "Tool, piece, welding, explosion and input options", "Open",
                        () => menu.OpenModSettings(captured), false);
                }
            }

            ModRegistry.AppendCategoryMods(fun, menu, "Fun");
            return fun;
        }

        // -----------------------------------------------------------------
        // Movement
        // -----------------------------------------------------------------
        private static NonsensePage BuildMovement(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            var movement = FeatureCatalog.BuildPage(config, "Movement", "Flight, movement, stick mapping and gravity", NonsenseIcon.Sliders, menu);
            // Flight and Movement are one tab now; the tag keeps "Back to Movement" links working.
            movement.Title = ModRegistry.DisplayName("Movement");
            movement.Tag = ModRegistry.CategoryTag("Movement");

            // Tuning moved into dedicated pages: every switch above has a gear,
            // and these buttons give a second, obvious way in.
            movement.Section("Tuning", "Speed, direction, smoothing and keybinds")
                .Button("Flight settings", "Speed, stick mapping and direction", "Open",
                    () => menu.OpenModuleSettings("fly"), false)
                .Button("Acrobatics settings", "Smoothing and rotation controls", "Open",
                    () => menu.OpenModuleSettings("acrobatics"), false);

            ModRegistry.AppendCategoryMods(movement, menu, "Movement");
            return movement;
        }

        // -----------------------------------------------------------------
        // Visual
        // -----------------------------------------------------------------
        private static NonsensePage BuildVisual(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            var visual = FeatureCatalog.BuildPage(config, "Visual", "HUD, ESP and target markers", NonsenseIcon.Eye, menu);

            // Both rig overlays draw on remote gorilla rigs, so they live
            // together as plain feature toggles (gear opens the mod settings).
            var rigs = visual.Section("Player Tags",
                "Display-only labels and cards drawn above remote gorilla rigs");
            AddRigOverlayToggle(rigs, menu, "Name Tags",
                "Name plate above each player's gorilla rig");
            AddRigOverlayToggle(rigs, menu, "Player HUD",
                "Information card above each player's gorilla rig");

            // The talking panel follows the camera instead of a rig, so it
            // gets its own small section.
            AddRigOverlayToggle(rigs, menu, "Talking Players",
                "Speaker list with each player's color while they talk");

            NonsenseSection espPreview = visual.Section("ESP Preview", "Your real gorilla filmed from the front with the real ESP mods drawn on it. Only the preview sees the ESP on you");
            espPreview.Tab = "ESP Preview"; // its own sub-tab, not buried under the mod list
            espPreview
                .Image("Live preview", "Drag the picture to turn around the gorilla", () => EspPreview.Texture, EspPreview.Aspect, EspPreview.DragTurn)
                .Button("Detach preview", "Show the preview in its own window (PC) or panel (VR) instead of inside the menu", "Detach / Attach",
                    EspPreview.ToggleDetached, true)
                .Dropdown("Preview background", "Studio shows only the gorilla and its ESP (nothing can block it); World shows what is around it",
                    new[] { "Studio", "World" },
                    () => EspPreview.Background,
                    value => EspPreview.Background = Mathf.Clamp(value, 0, 1))
                .Dropdown("Preview gorilla", "Your own rig, or the nearest player in the room",
                    new[] { "You", "Nearest player" },
                    () => EspPreview.Target,
                    value => EspPreview.Target = Mathf.Clamp(value, 0, 1))
                .Slider("Turn gorilla", "Spin around the gorilla in the preview", -180f, 180f,
                    () => EspPreview.Turn,
                    value => EspPreview.Turn = value,
                    value => value.ToString("0") + " deg")
                .Toggle("Show as infected", "Preview the infected colour and INFECTED tag on yourself",
                    () => EspPreview.PretendInfected,
                    value => EspPreview.PretendInfected = value)
                .Button("Bring preview here", "VR: move the detached preview panel back beside you", "Move",
                    EspPreview.BringHere, false)
                .Toggle("Player Boxes", "Box ESP", () => config.EspEnabled.Value, value => config.EspEnabled.Value = value)
                .Dropdown("Box style", "3D box, 3D corners or 2D box",
                    new[] { "3D Box", "3D Corners", "2D Box" },
                    () => Mathf.Clamp(config.EspBoxStyle.Value, 0, 2),
                    value => config.EspBoxStyle.Value = Mathf.Clamp(value, 0, 2))
                .Toggle("Skeleton", "Bone lines", () => config.EspSkeleton.Value, value => config.EspSkeleton.Value = value)
                .Toggle("Tracers", "Lines to the player", () => config.EspTracers.Value, value => config.EspTracers.Value = value)
                .Toggle("Chams", "Through-wall body colour", () => config.EspChams.Value, value => config.EspChams.Value = value)
                .Toggle("Names", "Name above the head", () => config.EspNames.Value, value => config.EspNames.Value = value)
                .Toggle("Marker", "Diamond above the head", () => config.EspMarker.Value, value => config.EspMarker.Value = value)
                .Toggle("Match player color", "Colour the ESP with the gorilla's colour", () => config.EspMatchPlayerColor.Value, value => config.EspMatchPlayerColor.Value = value)
                .Slider("Line thickness", "Thickness of every ESP line", 0.4f, 3f,
                    () => config.EspLineWidth.Value,
                    value => config.EspLineWidth.Value = value,
                    value => value.ToString("0.00") + "x");

            visual.Section("ESP Panels", "Each visual mod has its own dedicated configuration panel")
                .Button("Box ESP panel", "3D Box, Corner Brackets, 2D Billboard & thickness", "Open",
                    () => menu.OpenModuleSettings("esp.box"), true)
                .Button("Skeleton ESP panel", "Bone chains, 3-joint finger skeletons & thickness", "Open",
                    () => menu.OpenModuleSettings("esp.skeleton"), false)
                .Button("Tracer ESP panel", "Hand or screen snaplines & thickness", "Open",
                    () => menu.OpenModuleSettings("esp.tracers"), false)
                .Button("Chams ESP panel", "Through-wall full-body shader & colors", "Open",
                    () => menu.OpenModuleSettings("esp.chams"), false)
                .Button("Name ESP panel", "Names, distance readout & [INFECTED] badge", "Open",
                    () => menu.OpenModuleSettings("esp.names"), false)
                .Button("Marker ESP panel", "Through-wall overhead diamond beacon", "Open",
                    () => menu.OpenModuleSettings("esp.marker"), false)
                .Button("All ESP master settings", "Global infected filter, color matching & range", "Open",
                    () => menu.OpenModuleSettings("esp"), false)
                .Button("HUD & Overlay settings", "Configure every in-world HUD and telemetry widget", "Open",
                    () => menu.OpenModuleSettings("hud"), false)
                .Button("Cosmetic ESP settings", "Special cosmetic roles, alerts & spoof checker", "Open",
                    () => menu.OpenModuleSettings("cosmetics"), false);

            ModRegistry.AppendCategoryMods(visual, menu, "Visual");
            return visual;
        }

        /// <summary>
        /// Adds a rig overlay as a plain feature row (toggle plus gear), the
        /// same shape as the ESP rows. The gear opens the full mod settings,
        /// while the toggle starts or stops the effect immediately.
        /// </summary>
        private static void AddRigOverlayToggle(
            NonsenseSection section,
            NonsenseMenuBehaviour menu,
            string modName,
            string subtitle)
        {
            if (section == null) return;

            Mod mod = ModRegistry.Find(modName);
            if (mod == null) return;

            Mod captured = mod;
            System.Action openSettings = null;
            if (captured.HasSettings && menu != null)
            {
                openSettings = () => menu.OpenModSettings(captured);
            }

            section.Toggle(
                captured.Name,
                subtitle,
                () => captured.Enabled && captured.IsActive,
                value => ModRegistry.SetEffect(captured, value),
                true,
                openSettings);
        }
        
        private static NonsensePage BuildUtilities(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            var utilities = FeatureCatalog.BuildPage(config, "Utilities", "Things", NonsenseIcon.Gear, menu);

            utilities.Section("BepInEx config", "Edits BepInEx/config/BepInEx.cfg directly")
                .Label("Config path", "Where BepInEx.cfg lives on disk", Util.GetBepInExCfgPath())
                .Toggle("Show console", "Asks to restart, then the console appears at startup",
                    () => Util.GetConsoleEnabled(),
                    value =>
                    {
                        Util.SetConsoleEnabled(value);

                        if (value)
                        {
                            // Offer the restart instead of just telling the player to do it.
                            menu.ShowConfirm(
                                "Restart required",
                                "The BepInEx console is only created at startup. Restart Gorilla Tag now with the console enabled?",
                                "Restart now",
                                () => Restart(menu, true));
                        }
                        else
                        {
                            menu.ShowToast("BepInEx.cfg", "Console disabled - restart to apply.");
                        }
                    })
                .Button("Restart with console", "Enables the console, quits and relaunches through Steam. Note: a hidden PowerShell command starts Steam again", "Restart",
                    () => menu.ShowConfirm(
                        "Restart with console",
                        "Gorilla Tag will close and relaunch through Steam in about 6 seconds with the BepInEx console visible.",
                        "Restart now",
                        () => Restart(menu, true)), false)
                .Button("Restart game", "Quit and relaunch through Steam. Note: a hidden PowerShell command starts Steam again", "Restart",
                    () => menu.ShowConfirm(
                        "Restart game",
                        "Gorilla Tag will close and relaunch through Steam in about 6 seconds.",
                        "Restart now",
                        () => Restart(menu, false)), false)
                .Button("Backup BepInEx.cfg", "Creates BepInEx.cfg.bak", "Backup",
                    () =>
                    {
                        bool ok = Util.BackupBepInExConfig();
                        menu.ShowToast("Backup", ok ? "Saved BepInEx.cfg.bak" : "BepInEx.cfg not found.");
                    }, false)
                .Button("Restore backup", "Overwrites BepInEx.cfg from the .bak", "Restore",
                    () =>
                    {
                        bool ok = Util.RestoreBepInExConfigBackup();
                        menu.ShowToast("Restore", ok ? "Restored from backup." : "No backup found.");
                    }, false);

            return utilities;
        }

        /// <summary>Restart helper shared by the Utilities buttons.</summary>
        private static void Restart(NonsenseMenuBehaviour menu, bool withConsole)
        {
            if (!Util.RestartGame(withConsole))
            {
                menu.ShowToast("Restart", "Could not start the relaunch. Quit and start the game manually.");
            }
        }

        // -----------------------------------------------------------------
        // Settings
        // -----------------------------------------------------------------
        private static NonsensePage BuildSettings(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            var settings = new NonsensePage("Settings", "Menu preferences, appearance, backgrounds and config", NonsenseIcon.Gear);

            // The few things everyone looks for, first. Each one works in every menu
            // style and on PC and in VR (the detailed controls are further down).
            string[] sizes = { "Small", "Medium", "Large" };
            float[] windowScale = { 0.8f, 1f, 1.25f };   // macOS window / handheld
            float[] panelSize = { 0.8f, 1.1f, 1.4f };    // Dear ImGui VR panel (metres)
            string[] textSizes = { "Small", "Medium", "Large", "Extra large" };
            float[] textScale = { 0.85f, 1f, 1.2f, 1.4f };
            var quick = settings.Section("Quick", "Menu size, text size, the HUD and which menu you use")
                .Dropdown("Menu size", "How big the menu is: the macOS window, the ImGui window on PC and the ImGui panel in VR",
                    sizes,
                    () =>
                    {
                        if (config.MenuStyle.Value == 2)
                        {
                            if (NonsenseMenuBehaviour.IsVrActive())
                                return config.ImGuiPanelSize.Value < 0.95f ? 0 : config.ImGuiPanelSize.Value < 1.25f ? 1 : 2;
                            return Mathf.Clamp(config.ImGuiWindowSize.Value, 0, 2);
                        }
                        return config.Scale.Value < 0.9f ? 0 : config.Scale.Value < 1.15f ? 1 : 2;
                    },
                    index =>
                    {
                        index = Mathf.Clamp(index, 0, 2);
                        config.Scale.Value = windowScale[index];
                        config.ImGuiPanelSize.Value = panelSize[index];
                        config.ImGuiWindowSize.Value = index;
                        ImGuiMenu.ImGuiBridge.ResetWindow = true;
                    })
                .Dropdown("Text size", "Size of the Dear ImGui text and widgets (the macOS window's text follows Menu size)",
                    textSizes,
                    () =>
                    {
                        float v = config.ImGuiScale.Value;
                        return v < 0.92f ? 0 : v < 1.1f ? 1 : v < 1.3f ? 2 : 3;
                    },
                    index => config.ImGuiScale.Value = textScale[Mathf.Clamp(index, 0, 3)])
                .Toggle("Main HUD", "The info box in the top-left of your view (Nonsense version, name, FPS, active mods)",
                    () => config.HudEnabled.Value,
                    value => config.HudEnabled.Value = value)
                .Dropdown("Menu style", "Pick which menu you use. Every style has the same tabs, mods and settings",
                    MenuStyles.Names,
                    () => config.MenuStyle.Value,
                    index => menu.SetMenuStyle(index));

            if (config.MenuStyle.Value == 2)
            {
                // Same as the Floating / Wrist switch in the VR panel's corner.
                quick.Dropdown("VR menu position", "Floating screen in front of you, or on your wrist (VR only)",
                        new[] { "Floating screen", "Left wrist", "Right wrist" },
                        () =>
                        {
                            int display = config.ImGuiDisplay.Value;
                            if (display != 3 && display != 4) return 0;
                            return config.ImGuiWristHand.Value == 1 ? 2 : 1;
                        },
                        index =>
                        {
                            if (index == 0) config.ImGuiDisplay.Value = 0;
                            else
                            {
                                config.ImGuiDisplay.Value = 4;
                                config.ImGuiWristHand.Value = index == 2 ? 1 : 0;
                            }
                            ImGuiMenu.ImGuiBridge.Recenter();
                        });
            }

            // Steady Aim: help for shaky hands, used by every menu style's laser.
            settings.Section("Steady Aim", "Easier clicking for shaky hands: a steadier laser, buttons that stay lit and no double presses")
                .Toggle("Shaky hands mode", "Turns everything below up to strong in one go (off: back to the light defaults)",
                    () => SteadyAim.Smooth >= 2 && SteadyAim.Help == 2 && SteadyAim.Guard == 2,
                    value => SteadyAim.ShakyHandsPreset(value))
                .Dropdown("Steady pointer", "Smooths hand shake out of the laser. Fast, deliberate moves still follow quickly",
                    SteadyAim.SmoothNames, () => SteadyAim.Smooth, index => SteadyAim.Smooth = index)
                .Toggle("Hold aim while clicking", "Pulling the trigger tips the controller: the laser stays still while you pull, so the click lands where you aimed",
                    () => SteadyAim.HoldAim, value => SteadyAim.HoldAim = value)
                .Dropdown("Button help", "The lit button stays lit until you clearly move off it, and a click just outside a button still counts",
                    SteadyAim.HelpNames, () => SteadyAim.Help, index => SteadyAim.Help = index)
                .Dropdown("Double press guard", "Ignores a second press right after the first, so a shaky trigger or finger doesn't flip a mod twice",
                    SteadyAim.GuardNames, () => SteadyAim.Guard, index => SteadyAim.Guard = index);

            settings.Section("Safety", "Mod permissions and crash protection")
                .Toggle("Crash Protection",
                    "Drop malformed network messages that crasher mods send (oversized RPCs, giant strings/arrays). Keep this on",
                    () => config.CrashProtection.Value,
                    value => config.CrashProtection.Value = value)
                .LiveLabel("Crashes blocked", "Malicious messages dropped this session",
                    () => NonsenseMenu.Patches.CrashGuardPatch.Dropped + " blocked",
                    () => NonsenseMenu.Patches.CrashGuardPatch.Dropped > 0)
                .Toggle("Limit outgoing events",
                    "Cap how many network events your game sends per second, so a mod bug can never flood the room",
                    () => config.LimitOutgoing.Value,
                    value => { config.LimitOutgoing.Value = value; NonsenseMenu.Patches.OutgoingEventLimiter.Enabled = value; })
                .Slider("Events per second", "Above this, the rest of the second's events are held back (normal play is far below)",
                    100f, 2000f,
                    () => config.MaxOutgoingPerSecond.Value,
                    value =>
                    {
                        int v = Mathf.RoundToInt(value / 50f) * 50;
                        config.MaxOutgoingPerSecond.Value = v;
                        NonsenseMenu.Patches.OutgoingEventLimiter.MaxPerSecond = v;
                    },
                    value => (Mathf.RoundToInt(value / 50f) * 50) + " / s")
                .LiveLabel("Events held back", "Outgoing events the limiter stopped this session",
                    () => NonsenseMenu.Patches.OutgoingEventLimiter.Blocked + " held back",
                    () => NonsenseMenu.Patches.OutgoingEventLimiter.Blocked > 0)
                .Toggle("Block analytics",
                    "Do not send the game's usage analytics (telemetry). Gameplay, login and purchases are not affected",
                    () => config.BlockAnalytics.Value,
                    value => { config.BlockAnalytics.Value = value; NonsenseMenu.Patches.AnalyticsOptOut.Enabled = value; })
                .Toggle("Modded Protection",
                    "Off: every mod works in public, private and modded lobbies. On: gameplay and ESP mods only run in modded lobbies",
                    () => config.ModdedProtection.Value,
                    value => config.ModdedProtection.Value = value)
                .LiveLabel("Room", "Where you are right now", ModdedRoomGuard.Status,
                    () => ModdedRoomGuard.InModdedRoom);

            // Rows below that only change one menu style are only built for that
            // style, so nothing on this page is a switch that does nothing.
            // (SetMenuStyle rebuilds the pages when you switch.)
            int menuStyle = config.MenuStyle.Value;
            bool styleWindow = menuStyle == 0;   // Nonsense Window (macOS)
            bool styleHandheld = menuStyle == 1; // Glass Handheld
            bool styleImGui = menuStyle == 2;    // Dear ImGui
            bool styleFateful = menuStyle == 4;  // Fateful

            // 1. General (Save, Window & World Placement)
            var general = settings.Section("General", "Auto-save, window controls, and world-space placement")
                .Toggle("Auto-save settings", "Automatically save menu, theme, and mod settings whenever changes occur",
                    () => config.AutoSave.Value,
                    value =>
                    {
                        config.AutoSave.Value = value;
                        if (value) menu.SaveAllSettings();
                    })
                .Slider("Auto-save interval", "Seconds between automatic saves when changes are pending",
                    2f, 60f,
                    () => config.AutoSaveInterval.Value,
                    value => config.AutoSaveInterval.Value = value,
                    value => Mathf.RoundToInt(value) + " s")
                .LiveLabel("Auto-save status", "Shows when your config was last auto-saved",
                    () => menu.AutoSaveStatusText(),
                    () => config.AutoSave.Value)
                .AddDual("Config actions", "Immediately save all settings or reset everything to defaults",
                    "Save Now", "Restore Defaults",
                    menu.SaveAllSettings, menu.RestoreDefaults, true)
                .Button("Re-center window", "Snap the menu level in front of you",
                    "Recenter", menu.RecenterMenu, false);

            // World placement of the macOS window / Glass Handheld (Dear ImGui has
            // its own Panel distance and size under Dear ImGui > VR).
            if (!styleImGui)
                general.Button("Reset window", "Size, distance and height back to default, then snap it in front of you at eye level",
                    "Reset", () =>
                    {
                        config.Scale.Value = 1f;
                        config.Distance.Value = 0.7f;
                        config.MenuHeight.Value = 1.25f;
                        config.MenuRaiseAbove.Value = 1.8f;
                        menu.RecenterMenu();
                        menu.ShowToast("Window reset", "Default size, at eye level in front of you.");
                    }, false)
                .Slider("Distance", "Spawn distance in front of your head",
                    0.4f, 1.6f,
                    () => config.Distance.Value,
                    value => config.Distance.Value = value,
                    value => value.ToString("0.00") + " m")
                .Slider("Menu height", "Fixed world height, no head bob",
                    0.8f, 2.2f,
                    () => config.MenuHeight.Value,
                    value => config.MenuHeight.Value = value,
                    value => value.ToString("0.00") + " m")
                .Slider("Raise above head height", "Only above this height does the menu spawn higher",
                    1f, 2.5f,
                    () => config.MenuRaiseAbove.Value,
                    value => config.MenuRaiseAbove.Value = value,
                    value => value.ToString("0.00") + " m")
                .Slider("Re-anchor distance", "Walk further than this and the menu comes back (0 = never, 100+ for teleports)",
                    0f, 500f,
                    () => config.MenuReanchorDistance.Value,
                    value => config.MenuReanchorDistance.Value = value,
                    value => value <= 0.01f ? "off" : value.ToString("0") + " m")
                .Toggle("Hold in hand (VR)", "The macOS window, Flow and Sketch sit above your other hand and go where it goes",
                    () => config.HoldMenu.Value,
                    value => config.HoldMenu.Value = value)
                .Toggle("Smooth follow", "Optional: glide after the head instead of staying put",
                    () => config.FollowHead.Value,
                    value => config.FollowHead.Value = value);

            // Dear ImGui menu style options (organized into sub-tabs by its sub-headers).
            if (styleImGui) BuildImGuiSettings(settings, config, menu);

            // 2. Appearance (Style, Scale, Sliders, RGB Rainbow)
            var appearance = settings.Section("Appearance", "Menu layout, UI scale, big sliders, animations and RGB mode")
                .Dropdown("Menu style", "Pick which menu you use (screen on PC, world panel in VR). Every style has the same tabs and mods",
                    MenuStyles.Names,
                    () => config.MenuStyle.Value,
                    index => menu.SetMenuStyle(index))
                .TextField("Menu name", "The name shown everywhere instead of Nonsense: menus, HUDs, watermark, notifications (empty = Nonsense)",
                    "Nonsense", 24,
                    () => MenuBrand.Name,
                    value => { MenuBrand.Set(value); menu.QueueRebuild(); })
                .Dropdown("Mod order", "How mods are listed on every tab",
                    new[] { "Organized (grouped)", "Alphabetical (A-Z)", "Organized + A-Z inside groups" },
                    () => config.ModOrder.Value,
                    index =>
                    {
                        config.ModOrder.Value = index;
                        menu.QueueRebuild();
                    })
                .Toggle("Simple tabs", "Every menu style shows the same 10 tabs: Movement, Visual, World, Player, Room, Fun, Tools, Guns, Enabled and Settings. Everything else becomes a sub-tab inside them",
                    () => config.SimpleTabs.Value,
                    value =>
                    {
                        config.SimpleTabs.Value = value;
                        menu.QueueRebuild();
                    })
                .Toggle("Wave backdrop box", "A dark see-through box behind the Wave menu's text (off: just the text, like the screenshot)",
                    () => config.WaveBackdrop.Value,
                    value => config.WaveBackdrop.Value = value)
                .Toggle("Fewer tabs", "(Only without Simple tabs) Themes, profiler, about, shop and other rarely used pages open from Settings, Cosmetics or Home instead of the sidebar",
                    () => config.FewerTabs.Value,
                    value =>
                    {
                        config.FewerTabs.Value = value;
                        menu.QueueRebuild();
                    })
                .Button("Setup guide", "Moving pictures of every menu: pick one, an ImGui skin or Simple mode, on your hand or in the world, and where notifications go", "Open",
                    () => menu.ShowWelcome(), false)
                .Slider("UI scale", "Scale the entire window smaller or larger (up to 2x)",
                    0.6f, 2f,
                    () => config.Scale.Value,
                    value => config.Scale.Value = value,
                    value => value.ToString("0.00") + "x")
                .Toggle("Animations", "Sidebar transitions, page fades and notifications",
                    () => config.Animations.Value,
                    value => config.Animations.Value = value)
                .Toggle("RGB Rainbow Mode", "Animate menu accent, outer glow, and sub-tab bar through the RGB spectrum",
                    () => menu.RgbAccentEnabled,
                    menu.SetRgbAccentEnabled)
                .Slider("RGB cycle speed", "Speed of the live RGB rainbow animation",
                    0.05f, 2.0f,
                    () => menu.RgbAccentSpeed,
                    menu.SetRgbAccentSpeed,
                    value => value.ToString("0.00") + "x");

            if (styleHandheld)
            {
                appearance
                    .Dropdown("Handheld mount", "Where the Glass Handheld menu attaches in VR",
                        new[] { "Wrist / Hand", "Floating In Front", "Wrist-Tap Toggle" },
                        () => config.HandheldAttach.Value,
                        index => config.HandheldAttach.Value = index)
                    .Toggle("Handheld aura glow", "Soft glowing halo behind the Glass Handheld menu",
                        () => config.HandheldAura.Value,
                        value => config.HandheldAura.Value = value);
            }
            if (styleWindow)
            {
                appearance
                    .Toggle("Big sliders", "Use full-width chunky sliders that are easy to grab in VR & PC",
                        () => config.BigSliders.Value,
                        value =>
                        {
                            config.BigSliders.Value = value;
                            menu.QueueRebuild();
                        })
                    .Button("Collapse sidebar", "Toggle the left navigation rail (expands content area)",
                        "Toggle", menu.ToggleSidebar, false);
            }
            if (styleFateful)
            {
                appearance
                    .Dropdown("Fateful accent", "Accent colour of the Fateful menu (selected tab, switches and buttons)",
                        FatefulPalette.PresetNames,
                        () => config.FatefulAccent.Value,
                        index => config.FatefulAccent.Value = Mathf.Clamp(index, 0, FatefulPalette.Presets.Length - 1))
                    .Dropdown("Fateful pointer hand", "Controller that points and clicks on the Fateful menu in VR",
                        new[] { "Left", "Right" },
                        () => config.FatefulPointer.Value,
                        index => config.FatefulPointer.Value = Mathf.Clamp(index, 0, 1))
                    .Slider("Fateful size", "Width of the Fateful menu in VR (meters)",
                        0.4f, 1.8f,
                        () => config.FatefulSize.Value,
                        value => config.FatefulSize.Value = value,
                        value => value.ToString("0.00") + " m");
            }

            // Fonts: the menu, and nametags + ESP text.
            var fonts = settings.Section("Fonts", "Pick fonts installed on your PC (missing ones fall back to the default)");
            {
                fonts.Dropdown("Menu font", "Text in every menu style, HUD, notification and pop-up, Dear ImGui included (Default keeps Dear ImGui's own font)",
                    NonsenseFonts.Names,
                    () => NonsenseFonts.MenuIndex,
                    index =>
                    {
                        config.MenuFont.Value = index;
                        NonsenseFonts.MenuIndex = index;
                        menu.QueueRebuild();
                    });
            }
            fonts.Dropdown("Nametag & ESP font", "Text above players: name tags, name badges and ESP names",
                    NonsenseFonts.Names,
                    () => NonsenseFonts.VisualIndex,
                    index =>
                    {
                        config.VisualFont.Value = index;
                        NonsenseFonts.ApplyVisual(index);
                    });

            // ArrayList + watermark: on-screen list of enabled mods, styled like the menu.
            settings.Section("ArrayList & watermark", "On-screen list of the mods that are on, and the menu watermark")
                .Toggle("ArrayList", "Show the mods that are on, in the corner of your screen",
                    () => config.ArrayListOn.Value,
                    value => config.ArrayListOn.Value = value)
                .Toggle("Watermark", "Show Nonsense, version, FPS, ping and time in the other corner",
                    () => config.WatermarkOn.Value,
                    value => config.WatermarkOn.Value = value)
                .Toggle("Show category", "Each mod's category after its name",
                    () => config.ArrayListCategory.Value,
                    value => config.ArrayListCategory.Value = value)
                .Dropdown("Side", "Where the list sits (the watermark takes the other corner)",
                    new[] { "List right, watermark left", "List left, watermark right" },
                    () => config.ArrayListSide.Value,
                    index => config.ArrayListSide.Value = index)
                .Dropdown("Size", "How big they are",
                    new[] { "Small", "Medium", "Large" },
                    () => config.ArrayListSize.Value,
                    index => config.ArrayListSize.Value = index)
                .Toggle("Rainbow", "Each row cycles through the rainbow",
                    () => config.ArrayListRainbow.Value,
                    value => config.ArrayListRainbow.Value = value);

            // Color line: a thin strip on one side of the menu (macOS window and Dear ImGui).
            settings.Section("Color line", "A thin color line along one side of the menu, in both the macOS window and Dear ImGui")
                .Toggle("Color line", "Show the line",
                    () => config.AccentLine.Value,
                    value => config.AccentLine.Value = value)
                .Dropdown("Side", "Which edge of the menu the line sits on",
                    new[] { "Top", "Bottom", "Left", "Right" },
                    () => config.AccentLineSide.Value,
                    index => config.AccentLineSide.Value = index)
                .Toggle("Touch the edges", "On: the line runs all the way to the corners. Off: it stops short with rounded ends",
                    () => config.AccentLineEdge.Value,
                    value => config.AccentLineEdge.Value = value)
                .Swatches("Color", "Pick a color for the line (turns Rainbow off)",
                    ImGuiAccentChoices,
                    index =>
                    {
                        config.AccentLineColor.Value = "#" + ColorUtility.ToHtmlStringRGB(ImGuiAccentChoices[index]);
                        config.AccentLineRainbow.Value = false;
                    })
                .TextField("Color hex", "Exact color, e.g. #FF66CC. Leave empty to use the menu accent", "#RRGGBB", 7,
                    () => config.AccentLineColor.Value,
                    value =>
                    {
                        string hex = string.IsNullOrEmpty(value) ? string.Empty : (value.StartsWith("#") ? value : "#" + value);
                        Color parsed;
                        if (hex.Length == 0 || ColorUtility.TryParseHtmlString(hex, out parsed))
                        {
                            config.AccentLineColor.Value = hex.ToUpperInvariant();
                            config.AccentLineRainbow.Value = false;
                        }
                    })
                .Toggle("Rainbow", "Cycle the line through the rainbow",
                    () => config.AccentLineRainbow.Value,
                    value => config.AccentLineRainbow.Value = value)
                .Slider("Thickness", "How thick the line is",
                    1f, 8f,
                    () => config.AccentLineThickness.Value,
                    value => config.AccentLineThickness.Value = value,
                    value => value.ToString("0") + " px");

            if (styleWindow) // Background, Orb Glow and Sub-Tabs only change the macOS window
            {
            // 3. Background (Custom PNG/JPG Upload via PowerShell + Clear / Frosted / Solid)
            string[] bgOptions = NonsenseBackgroundManager.ListImageNames(config.BackgroundImagePath.Value);
            settings.Section("Background", "Upload PNG/JPG wallpapers from BepInEx/config/NonsenseMenu/Backgrounds and adjust Clear, Frosted & Solid")
                .Dropdown("Surface preset", "Quick presets for window & background glass style (moving the slider switches to Custom Blend)",
                    new[] { "Frosted Glass", "Clear Transparent", "Solid Opaque", "Custom Blend" },
                    () => config.WindowSurfaceStyle.Value,
                    index =>
                    {
                        config.WindowSurfaceStyle.Value = index;
                        if (index == 0) config.WindowSolidness.Value = 0.55f;
                        else if (index == 1) config.WindowSolidness.Value = 0.10f;
                        else if (index == 2) config.WindowSolidness.Value = 1.00f;
                        // Same look in the Dear ImGui window. With a picture, keep
                        // showing it (frosted or sharp) instead of hiding it.
                        bool image = config.ImGuiBackground.Value == 3 && NonsenseBackgroundManager.CurrentTexture != null;
                        if (index == 0)
                        {
                            if (image) config.ImGuiBgFrost.Value = Mathf.Max(0.5f, config.ImGuiBgFrost.Value);
                            else config.ImGuiBackground.Value = 2;
                        }
                        else if (index == 1)
                        {
                            if (image) config.ImGuiBgFrost.Value = 0f;
                            else config.ImGuiBackground.Value = 1;
                        }
                        else if (index == 2) config.ImGuiBackground.Value = 0;
                    })
                .Slider("Clear ↔ Solid", "Smoothly dial how clear, frosted, or solid both the window and background picture are",
                    0f, 1f,
                    () => config.WindowSolidness.Value,
                    value =>
                    {
                        config.WindowSolidness.Value = value;
                        config.WindowSurfaceStyle.Value = 3;
                    },
                    value =>
                    {
                        int pct = Mathf.RoundToInt(value * 100f);
                        string tag = value < 0.25f ? "Clear" : (value <= 0.80f ? "Frosted" : "Solid");
                        return pct + "% · " + tag;
                    })
                .Button("Upload background image", "Opens Windows File Explorer dialog via PowerShell to load any PNG/JPG into memory",
                    "Browse...", menu.BrowseBackgroundImage, true)
                .Dropdown("Background image", "Images stored in BepInEx/config/NonsenseMenu/Backgrounds",
                    bgOptions,
                    () => NonsenseBackgroundManager.IndexOfImage(bgOptions, config.BackgroundImagePath.Value),
                    index =>
                    {
                        if (index >= 0 && index < bgOptions.Length)
                            menu.SelectBackgroundImage(bgOptions[index]);
                    })
                .AddDual("Backgrounds folder", "Open BepInEx/config/NonsenseMenu/Backgrounds in Explorer or refresh the list",
                    "Open Folder", "Refresh",
                    () => NonsenseBackgroundManager.OpenFolderInExplorer(),
                    () =>
                    {
                        NonsenseBackgroundManager.SyncFromConfig(config, true);
                        menu.QueueRebuild();
                        menu.ShowToast("Backgrounds", "Refreshed image list.");
                    }, false)
                .Button("Clear background", "Remove the custom background image",
                    "Clear", menu.ClearBackgroundImage, false)
                .LiveLabel("Loaded in memory", "Currently active background texture",
                    () => NonsenseBackgroundManager.CurrentName,
                    () => NonsenseBackgroundManager.CurrentTexture != null)
                .Slider("Background opacity", "Visibility of your uploaded PNG/JPG wallpaper inside the window",
                    0f, 1f,
                    () => config.BackgroundImageOpacity.Value,
                    value => config.BackgroundImageOpacity.Value = value,
                    value => Mathf.RoundToInt(value * 100f) + "%")
                .Slider("Panel & card opacity", "Transparency of the sidebar, backdrop, and cards over your background",
                    0.05f, 1f,
                    () => config.WindowPanelOpacity.Value,
                    value => config.WindowPanelOpacity.Value = value,
                    value => Mathf.RoundToInt(value * 100f) + "%")
                .Toggle("Dim top bar", "Keep a soft backdrop behind the titlebar for readability over bright images",
                    () => config.DimTopBar.Value,
                    value => config.DimTopBar.Value = value)
                .Toggle("Dim sidebar", "Keep a soft backdrop behind the left sidebar over bright images",
                    () => config.DimSidebar.Value,
                    value => config.DimSidebar.Value = value);

            // 5. Sub-Tabs (Icon + Color Underline Bar Customization)
            settings.Section("Sub-Tabs", "Customize the sub-tab bar style, icons, and underline color line")
                .Dropdown("Sub-tab bar style", "Choose sleek icon + color underline bar or classic pills",
                    new[] { "Icon + Color Bar Line", "Classic Pills" },
                    () => config.SubTabStyle.Value,
                    index =>
                    {
                        config.SubTabStyle.Value = index;
                        menu.QueueRebuild();
                    })
                .Toggle("Sub-tab icons", "Show a matching icon next to each sub-tab name",
                    () => config.SubTabShowIcons.Value,
                    value =>
                    {
                        config.SubTabShowIcons.Value = value;
                        menu.QueueRebuild();
                    })
                .Toggle("Sub-tab line follows theme accent", "Match the active sub-tab bar line to your theme accent (turn off for custom color)",
                    () => config.SubTabLineUseAccent.Value,
                    value => config.SubTabLineUseAccent.Value = value)
                .Swatches("Sub-tab line color", "Pick a custom color for the active sub-tab underline bar",
                    new[]
                    {
                        new Color(1f, 0.42f, 0.42f, 1f),
                        new Color(0.22f, 0.74f, 0.97f, 1f),
                        new Color(0.66f, 0.33f, 0.97f, 1f),
                        new Color(0.20f, 0.83f, 0.60f, 1f),
                        new Color(0.98f, 0.75f, 0.15f, 1f),
                        new Color(0.96f, 0.45f, 0.71f, 1f),
                        new Color(0.23f, 0.51f, 0.96f, 1f),
                        new Color(1f, 1f, 1f, 1f)
                    },
                    index =>
                    {
                        string[] hexes = { "#FF6B6B", "#38BDF8", "#A855F7", "#34D399", "#FBBF24", "#F472B6", "#3B82F6", "#FFFFFF" };
                        config.SubTabLineUseAccent.Value = false;
                        config.SubTabLineColor.Value = hexes[Mathf.Clamp(index, 0, hexes.Length - 1)];
                    })
                .TextField("Sub-tab line hex", "Custom #RRGGBB color for the sub-tab underline bar",
                    "#FF6B6B", 7,
                    () => config.SubTabLineColor.Value,
                    value =>
                    {
                        if (string.IsNullOrEmpty(value)) return;
                        string clean = value.StartsWith("#") ? value : "#" + value;
                        if (ColorUtility.TryParseHtmlString(clean, out _))
                        {
                            config.SubTabLineUseAccent.Value = false;
                            config.SubTabLineColor.Value = clean.ToUpperInvariant();
                        }
                    })
                .ColorWheel("Sub-tab line color wheel", "Drag on the circle to pick any custom color for the active sub-tab bar line",
                    () =>
                    {
                        string hex = config.SubTabLineColor.Value ?? "#FF6B6B";
                        if (!hex.StartsWith("#")) hex = "#" + hex;
                        return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : new Color(1f, 0.42f, 0.42f, 1f);
                    },
                    color =>
                    {
                        config.SubTabLineUseAccent.Value = false;
                        config.SubTabLineColor.Value = NonsenseThemePalette.ToHex(color);
                    },
                    () => "Sub-Tab Bar Line");
            }

            // 6. Modules & Alerts
            settings.Section("Modules", "Dedicated settings pages for built-in modules and room notifications")
                .Button("Notification settings", "Choose join, leave, master and room alerts plus toast position", "Open",
                    () => menu.OpenPage("nonsense.notifications", "Notifications"), false)
                .Button("Flight settings", "Speed, direction and stick mapping", "Open",
                    () => menu.OpenModuleSettings("fly"), false)
                .Button("Acrobatics settings", "Smoothing and rotation controls", "Open",
                    () => menu.OpenModuleSettings("acrobatics"), false)
                .Button("ESP master settings", "Infected/Non-infected filter, player color matching and range", "Open",
                    () => menu.OpenModuleSettings("esp"), false)
                .Button("HUD & Overlay settings", "Dedicated hub for every mod that has a HUD", "Open",
                    () => menu.OpenModuleSettings("hud"), true)
                .Button("Gun settings", "Gun behaviour and target ring", "Open",
                    () => menu.OpenModuleSettings("gun"), false)
                .Button("Cosmetic settings", "Cosmetic ESP, alerts and catalog", "Open",
                    () => menu.OpenModuleSettings("cosmetics"), false);

            NonsenseSection hudMods = settings.Section("HUD Mods", "Toggle or open the dedicated settings panel for any mod with a HUD");
            hudMods.Toggle("Main Nonsense HUD", "Top-left status pill (mod name, player name, FPS, ArrayList)",
                () => config.HudEnabled.Value,
                value => config.HudEnabled.Value = value,
                true,
                () => menu.OpenModuleSettings("hud"));
            ModuleSettings.AddHudModRow(hudMods, menu, "Player HUD", "3D telemetry card floating above each player");
            ModuleSettings.AddHudModRow(hudMods, menu, "Frosted Glass HUD", "Head or wrist frosted glass HUD with hand-to-target tracer beam");
            ModuleSettings.AddHudModRow(hudMods, menu, "Windows VR Overlay", "Bring Windows 10/11 apps into VR (HUD docked or stationary, laser, mouse & keyboard)");
            ModuleSettings.AddHudModRow(hudMods, menu, "Name Tags", "Clean overhead nameplate above each player");
            ModuleSettings.AddHudModRow(hudMods, menu, "Talking Players", "Live speaker list with player-colored badges");
            ModuleSettings.AddHudModRow(hudMods, menu, "Proximity Radar", "360° circular radar scanner with player blips");
            ModuleSettings.AddHudModRow(hudMods, menu, "Input Visualizer", "Live controller stick pads, triggers and buttons");
            ModuleSettings.AddHudModRow(hudMods, menu, "Compass", "Sliding cardinal heading strip at top of view");
            ModuleSettings.AddHudModRow(hudMods, menu, "Speedometer", "Digital velocity gauge with pace bar");
            ModuleSettings.AddHudModRow(hudMods, menu, "FPS Graph", "60-bar scrolling frame-rate histogram");
            ModuleSettings.AddHudModRow(hudMods, menu, "Clock", "Corner digital wall clock with date");
            ModuleSettings.AddHudModRow(hudMods, menu, "Crosshair", "Center-of-view dot, cross or ring reticle");
            ModuleSettings.AddHudModRow(hudMods, menu, "Session Stats", "Room population, region, FPS and uptime card");
            hudMods.Button("All HUD & Telemetry Settings", "Open the full HUD configuration hub (including all 20 telemetry readouts)", "Open Hub",
                () => menu.OpenModuleSettings("hud"), true);

            settings.Section("Input", "Bindings work on PC and in VR; values are saved to the config file.")
                .Dropdown("Menu hand", "Which controller hand opens the menu",
                    new[] { "Left hand", "Right hand" },
                    () => config.MenuHand.Value,
                    index =>
                    {
                        config.MenuHand.Value = index;
                        menu.ShowToast("Menu hand", index == 0
                            ? "Only the left controller opens the menu now."
                            : "Only the right controller opens the menu now.");
                    })
                .Dropdown("Open menu button", "Choose B/Y, Joystick Press (stick click), A/X, or both",
                    new[] { "Secondary (B / Y)", "Joystick Press (Stick Click)", "Primary (A / X)", "B/Y or Joystick Press", "Extra VR Bind Only" },
                    () => config.MenuOpenMode.Value,
                    index =>
                    {
                        config.MenuOpenMode.Value = index;
                        string[] labels = { "Secondary (B/Y)", "Joystick Press", "Primary (A/X)", "B/Y or Joystick Press", "Extra VR Bind Only" };
                        string clash = VrBinds.MenuConflicts();
                        menu.ShowToast(clash == null ? "Menu button" : "Button clash",
                            "Menu opens with " + labels[Mathf.Clamp(index, 0, labels.Length - 1)] + "." +
                            (clash == null ? string.Empty : " Clashes with: " + clash + "."));
                    })
                .Button("Menu key",
                    "Keyboard or controller bind (currently " +
                    Keybinds.Name(Keybinds.Parse(config.MenuKey.Value, UnityEngine.InputSystem.Key.F1)) + ")",
                    "Rebind", () => menu.BeginRebind("menu"), false)
                .Dropdown("Extra VR bind", "Optional second VR button that also toggles the menu",
                    VrInput.ButtonNames,
                    () => VrInput.IndexOf(config.MenuButton.Value),
                    index =>
                    {
                        config.MenuButton.Value = VrInput.Format(VrInput.FromIndex(index));
                        string clash = VrBinds.MenuConflicts();
                        if (clash != null) menu.ShowToast("Button clash", "Now also used by: " + clash + ". Those mods ignore it until you rebind them.");
                    })
                .LiveLabel("Menu buttons", "Every controller button that opens the menu right now",
                    VrBinds.MenuButtonsText)
                .LiveLabel("Bind check", "Mod controller binds that clash with the menu buttons",
                    () => VrBinds.MenuConflicts() ?? "No conflicts",
                    () => VrBinds.MenuConflicts() != null)
                .Label("Always available", "Insert also opens the menu", "F1 / Insert");

            settings.Section("Debug & Console", "Developer logs and in-game console viewer")
                .Toggle("Debug console tab", "Show the live BepInEx and plugin log console in the sidebar",
                    () => config.DebugConsoleEnabled.Value,
                    value =>
                    {
                        config.DebugConsoleEnabled.Value = value;
                        if (value) NonsenseMenu.Mods.Tools.DebugLogListener.Attach();
                        menu.QueueRebuild();
                    })
                .Dropdown("Console tab placement", "Sidebar section for the Debug Console tab",
                    new[] { "Debug", "System", "Tools", "Main", "Fun", "Movement", "Visual", "Cosmetics" },
                    () =>
                    {
                        string val = config.DebugConsolePlacement.Value;
                        string[] opts = new[] { "Debug", "System", "Tools", "Main", "Fun", "Movement", "Visual", "Cosmetics" };
                        int idx = System.Array.IndexOf(opts, val);
                        return idx >= 0 ? idx : 0;
                    },
                    index =>
                    {
                        string[] opts = new[] { "Debug", "System", "Tools", "Main", "Fun", "Movement", "Visual", "Cosmetics" };
                        config.DebugConsolePlacement.Value = opts[Mathf.Clamp(index, 0, opts.Length - 1)];
                        menu.QueueRebuild();
                    })
                .Toggle("Debug log (Plugin.Log)", "Master toggle: when ON, all Plugin.Log output prints; when OFF, none of it prints",
                    () => config.VerboseLogging.Value,
                    value =>
                    {
                        config.VerboseLogging.Value = value;
                        NonsenseLogger.Enabled = value;
                        if (value) Plugin.Log?.LogInfo("Plugin.Log debug logging enabled.");
                    })
                .Button("Open Debug Console", "Directly view captured logs", "Open",
                    () =>
                    {
                        config.DebugConsoleEnabled.Value = true;
                        menu.QueueRebuild();
                        menu.OpenPage(NonsenseMenu.Mods.Tools.DebugConsole.PageTag, NonsenseMenu.Mods.Tools.DebugConsole.PageTitle);
                    }, false);

            GroupSettingsTabs(settings);
            return settings;
        }

        /// <summary>
        /// Settings used to have one sub-tab per section (16+). They are grouped
        /// into five sub-tabs instead, in the macOS window and in Dear ImGui.
        /// </summary>
        private static void GroupSettingsTabs(NonsensePage settings)
        {
            for (int i = 0; i < settings.Sections.Count; i++)
            {
                NonsenseSection section = settings.Sections[i];
                if (!string.IsNullOrEmpty(section.Tab)) continue;
                section.Tab = SettingsTabFor(section.Title);
            }
        }

        private static string SettingsTabFor(string title)
        {
            switch (title)
            {
                case "Quick":
                case "Steady Aim":
                case "Safety":
                    return "Quick";
                case "General":
                case "Appearance":
                case "Dear ImGui":
                case "Fonts":
                case "Sub-Tabs":
                    return "Menu";
                case "Color line":
                case "Background":
                case "Orb Glow":
                    return "Look";
                case "ArrayList & watermark":
                case "HUD Mods":
                case "Modules":
                    return "HUD";
                default:
                    return "Advanced";
            }
        }

        // -----------------------------------------------------------------
        // About
        // -----------------------------------------------------------------
        private static NonsensePage BuildAbout()
        {
            var about = new NonsensePage("About", "Credits and controls", NonsenseIcon.Info);
            about.Section("Nonsense Menu", "A mod menu for Gorilla Tag.")
                .Hero("Nonsense Menu", "macOS Sequoia style for Gorilla Tag", PluginInfo.DisplayVersion)
                .Label("Built for", "Gorilla Tag + BepInEx", "VR / Desktop")
                .Label("Renderer", "World-space Unity Canvas", "No EventSystem")
                .Label("Game API", "Reflection targets for game data", GameApi.Summary);

            about.Section("Version", "This build and what it is running on")
                .Label("Nonsense", "Menu version", PluginInfo.DisplayVersion)
                .Label("Built", "Date this DLL was compiled", PluginInfo.BuildDate)
                .Label("Gorilla Tag", "Game version", "v" + Application.version)
                .Label("Unity", "Engine version", Application.unityVersion)
                .Label("Mods loaded", "Discovered by the mod registry", ModRegistry.DiscoveredMods.Count.ToString());

            NonsenseSection changes = about.Section("What's new in " + PluginInfo.DisplayVersion, "Highlights of this release");
            for (int i = 0; i < PluginInfo.Changes.Length; i++)
            {
                changes.Label(PluginInfo.Changes[i], string.Empty, string.Empty);
            }

            about.Section("Contributors", "People and tools behind this build")
                .Label("Maintainer", "Nonsense Menu project", "foggyie")
                .Label("Original window design", "Cascade UI, the Luau library the macOS window is based on", "cascadeui")
                .Label("AI assistance", "Themes, mod lifecycle, settings panels and docs", "OpenCode");

            about.Section("Links", "Opens in your desktop browser.")
                .Button("Open the original UI project", "Original themes, screenshots and docs",
                    "Open", () => Application.OpenURL("https://github.com/cascadeui/Cascade"), true)
                .Button("Open BepInEx docs", "Plugin framework documentation",
                    "Open", () => Application.OpenURL("https://docs.bepinex.dev/"), false);

            about.Section("Controls")
                .Label("Toggle menu", "Keyboard", "Menu key / Insert")
                .Label("Toggle menu", "VR controllers", "Left hand by default")
                .Label("Menu hand", "Settings > Input", "Left or right")
                .Label("Select", "Desktop", "Left click")
                .Label("Select", "VR", "Trigger or A")
                .Label("Scroll", "Desktop / VR", "Wheel / right stick")
                .Label("Joystick fly", "Keyboard", "F5")
                .Label("Fly axes", "Keyboard", "F6 / F7 / F8 / F9")
                .Label("Bindable VR buttons", "Settings > Input", "A/X, B/Y, trigger, grip, stick")
                .Label("Acrobatics", "Default", "right stick click")
                .Label("Mod switches", "Mods tab", "One toggle per mod")
                .Label("VR keyboard", "Shown while the search field is focused", "tap keys");

            return about;
        }

        // -----------------------------------------------------------------
        // Component gallery (kept as a living style guide)
        // -----------------------------------------------------------------
        private static NonsensePage BuildGallery(NonsenseMenuBehaviour menu, MenuState state)
        {
            var controls = new NonsensePage("Controls", "Every Nonsense component", NonsenseIcon.Layers);
            controls.Section("Inputs", "The full control gallery uses the same reusable UI kit.")
                .Toggle("Toggle switch", "Click anywhere on the row",
                    () => state.GetBool("galleryToggle", true), value => state.SetBool("galleryToggle", value))
                .Slider("Slider", "Drag the knob or click the track",
                    0f, 100f,
                    () => state.GetFloat("gallerySlider", 38f),
                    value => state.SetFloat("gallerySlider", value),
                    value => value.ToString("0") + "%")
                .Stepper("Stepper", "Minus and plus buttons",
                    0, 10,
                    () => state.GetInt("galleryStepper", 3),
                    value => state.SetInt("galleryStepper", value))
                .Radio("Radio group", "Mutually exclusive options",
                    new[] { "Low", "Medium", "High" },
                    () => state.GetInt("galleryRadio", 1),
                    value => state.SetInt("galleryRadio", value))
                .Dropdown("Dropdown", "Opens an overlay menu",
                    new[] { "Option one", "Option two", "Option three" },
                    () => state.GetInt("galleryDropdown", 0),
                    value => state.SetInt("galleryDropdown", value));

            controls.Section("Actions", "Buttons use accent gradients or a neutral border style.")
                .Button("Primary action", "Filled accent button", "Action",
                    () => menu.ShowToast("Primary action", "The gradient button was pressed."), true)
                .Button("Secondary action", "Bordered neutral button", "Action",
                    () => menu.ShowToast("Secondary action", "The bordered button was pressed."), false)
                .Label("Label row", "Read-only information", "Value")
                .Label("Another label", "Longer values are ellipsized when needed", "Nonsense " + PluginInfo.DisplayVersion);

            return controls;
        }
    }
}
