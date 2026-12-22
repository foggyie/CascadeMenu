using BepInEx.Configuration;
using UnityEngine;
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
    internal sealed class MenuConfig
    {
        // The underlying file is shared with the mod registry, which binds one
        // key and one press type per discovered mod under its own section.
        public readonly ConfigFile File;

        public readonly ConfigEntry<string> ThemePreset;
        public readonly ConfigEntry<bool> ThemeAuto;
        public readonly ConfigEntry<string> CustomPalette;
        public readonly ConfigEntry<int> GunAccentIndex;
        public readonly ConfigEntry<int> UiMode;
        public readonly ConfigEntry<int> MenuStyle;
        public readonly ConfigEntry<float> WaveSize;
        public readonly ConfigEntry<bool> WaveBackdrop;
        public readonly ConfigEntry<int> WavePointer;
        public readonly ConfigEntry<float> FlowSize;
        public readonly ConfigEntry<int> FlowPointer;
        public readonly ConfigEntry<int> FlowAccent;
        public readonly ConfigEntry<int> FlowTheme;
        public readonly ConfigEntry<string> FlowCustomAccent;
        public readonly ConfigEntry<int> FlowSurface;
        public readonly ConfigEntry<float> FlowBrightness;
        public readonly ConfigEntry<float> FlowOpacity;
        public readonly ConfigEntry<float> FlowRoundness;
        public readonly ConfigEntry<float> FlowTextSize;
        public readonly ConfigEntry<int> FlowDensity;
        public readonly ConfigEntry<float> FlowSidebarWidth;
        public readonly ConfigEntry<bool> FlowSidebarRight;
        public readonly ConfigEntry<bool> FlowShowPills;
        public readonly ConfigEntry<bool> FlowShowIcons;
        public readonly ConfigEntry<bool> FlowShowCounts;
        public readonly ConfigEntry<bool> FlowShowShortcuts;
        public readonly ConfigEntry<bool> FlowCategoryColors;
        public readonly ConfigEntry<string> FlowClasses;
        public readonly ConfigEntry<float> FlowWidth;
        public readonly ConfigEntry<float> FlowHeight;
        public readonly ConfigEntry<int> FlowBeamStyle;
        public readonly ConfigEntry<float> FlowBeamWidth;
        public readonly ConfigEntry<float> FlowDotSize;
        public readonly ConfigEntry<bool> FlowPcDot;
        public readonly ConfigEntry<bool> FlowHandheld;
        public readonly ConfigEntry<float> FlowHandSize;
        public readonly ConfigEntry<string> FlowSavedPose;
        public readonly ConfigEntry<float> SketchSize;
        public readonly ConfigEntry<int> SketchPointer;
        public readonly ConfigEntry<string> SketchSavedSpot;
        public readonly ConfigEntry<float> FatefulSize;
        public readonly ConfigEntry<int> FatefulPointer;
        public readonly ConfigEntry<int> FatefulAccent;
        public readonly ConfigEntry<int> ModOrder;
        public readonly ConfigEntry<bool> SetupDone;
        public readonly ConfigEntry<bool> HoldMenu;
        public readonly ConfigEntry<int> ImGuiTabs;
        public readonly ConfigEntry<int> ImGuiWindowSize;
        public readonly ConfigEntry<string> ImGuiName;
        public readonly ConfigEntry<bool> ImGuiRemember;
        public readonly ConfigEntry<string> ImGuiWindowRect;
        public readonly ConfigEntry<int> ImGuiInfoItems;
        public readonly ConfigEntry<bool> ImGui24h;
        public readonly ConfigEntry<int> ImGuiToastPosition;
        public readonly ConfigEntry<int> ImGuiHudSize;
        public readonly ConfigEntry<int> ImGuiHudFont;
        public readonly ConfigEntry<int> ImGuiHudSpread;
        public readonly ConfigEntry<bool> ImGuiSmoothScroll;
        public readonly ConfigEntry<int> ImGuiBackground;
        public readonly ConfigEntry<float> ImGuiBgDim;
        public readonly ConfigEntry<bool> ImGuiBgBlur;
        public readonly ConfigEntry<float> ImGuiBgFrost;
        public readonly ConfigEntry<int> ImGuiBgEffect;
        public readonly ConfigEntry<bool> ImGuiBgEffectReact;
        public readonly ConfigEntry<float> ImGuiBgEffectStrength;
        public readonly ConfigEntry<float> ImGuiBgEffectSpeed;
        public readonly ConfigEntry<bool> ImGuiBgEffectCycle;
        public readonly ConfigEntry<int> ImGuiWristHand;
        public readonly ConfigEntry<float> ImGuiWristSmoothing;
        public readonly ConfigEntry<bool> ImGuiVrCompact;
        public readonly ConfigEntry<string> ImGuiWristSpot;
        public readonly ConfigEntry<float> ImGuiGlassBlur;
        public readonly ConfigEntry<float> ImGuiGlassTint;
        public readonly ConfigEntry<bool> ImGuiGlassFlip;
        public readonly ConfigEntry<bool> ImGuiCards;
        public readonly ConfigEntry<bool> ImGuiSimple;
        public readonly ConfigEntry<bool> ImGuiModTiles;
        public readonly ConfigEntry<bool> ImGuiCleanHeader;
        public readonly ConfigEntry<int> ImGuiSkin;
        public readonly ConfigEntry<bool> FewerTabs;
        public readonly ConfigEntry<bool> SimpleTabs;
        public readonly ConfigEntry<int> ImGuiCorners;
        public readonly ConfigEntry<int> ImGuiStyleVersion;
        public readonly ConfigEntry<string> CurrentProfile;
        public readonly ConfigEntry<string> FavoriteMods;
        public readonly ConfigEntry<bool> ImGuiOverlayFollow;
        public readonly ConfigEntry<bool> AccentLine;
        public readonly ConfigEntry<int> AccentLineSide;
        public readonly ConfigEntry<bool> AccentLineEdge;
        public readonly ConfigEntry<string> AccentLineColor;
        public readonly ConfigEntry<bool> AccentLineRainbow;
        public readonly ConfigEntry<float> AccentLineThickness;

        /// <summary>HUDs drawn with ImGui: the toggle, or automatically while the ImGui menu style is picked.</summary>
        public bool UseImGuiHuds
        {
            get { return ImGuiHuds.Value || (ImGuiOverlayFollow.Value && MenuStyle.Value == 2); }
        }

        /// <summary>Notifications drawn with ImGui: the toggle, or automatically with the ImGui menu style.</summary>
        public bool UseImGuiNotifications
        {
            get { return ImGuiNotifications.Value || (ImGuiOverlayFollow.Value && MenuStyle.Value == 2); }
        }

        /// <summary>The color line's color right now (rainbow cycles).</summary>
        public Color AccentLineColorNow(Color fallback)
        {
            if (AccentLineRainbow.Value) return Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.12f, 1f), 0.75f, 1f);
            Color parsed;
            string hex = AccentLineColor.Value ?? string.Empty;
            if (hex.Length > 0 && !hex.StartsWith("#")) hex = "#" + hex;
            return hex.Length > 1 && ColorUtility.TryParseHtmlString(hex, out parsed) ? parsed : fallback;
        }
        public readonly ConfigEntry<string> ImGuiTitle;
        public readonly ConfigEntry<int> ImGuiDensity;
        public readonly ConfigEntry<string> ImGuiCollapsedSections;
        public readonly ConfigEntry<bool> ImGuiBorders;
        public readonly ConfigEntry<bool> ImGuiTooltips;
        public readonly ConfigEntry<bool> ImGuiSoftCursor;
        public readonly ConfigEntry<float> ImGuiSidebarWidth;
        public readonly ConfigEntry<float> ImGuiRounding;
        public readonly ConfigEntry<int> ImGuiColorMode;
        public readonly ConfigEntry<int> ImGuiFont;
        public readonly ConfigEntry<bool> ImGuiFontOverSkin;
        public readonly ConfigEntry<string> ImGuiAccent;
        public readonly ConfigEntry<float> ImGuiOpacity;
        public readonly ConfigEntry<float> ImGuiScale;
        public readonly ConfigEntry<int> ImGuiDisplay;
        public readonly ConfigEntry<float> ImGuiPanelDistance;
        public readonly ConfigEntry<int> ImGuiOpenSpot;
        public readonly ConfigEntry<int> ImGuiOpenAnim;
        public readonly ConfigEntry<float> ImGuiOpenTime;
        public readonly ConfigEntry<float> ImGuiPanelHeight;
        public readonly ConfigEntry<float> ImGuiPanelSide;
        public readonly ConfigEntry<float> ImGuiPanelSize;
        public readonly ConfigEntry<bool> ImGuiNotifications;
        public readonly ConfigEntry<bool> ImGuiHuds;
        public readonly ConfigEntry<int> ImGuiFlip;
        public readonly ConfigEntry<int> HandheldAttach;
        public readonly ConfigEntry<bool> HandheldAura;
        public readonly ConfigEntry<bool> BigSliders;
        public readonly ConfigEntry<int> SubTabStyle;
        public readonly ConfigEntry<bool> SubTabShowIcons;
        public readonly ConfigEntry<bool> SubTabLineUseAccent;
        public readonly ConfigEntry<string> SubTabLineColor;
        public readonly ConfigEntry<bool> RgbAccentEnabled;
        public readonly ConfigEntry<float> RgbAccentSpeed;
        public readonly ConfigEntry<int> RgbTargetMode;
        public readonly ConfigEntry<int> WindowSurfaceStyle;
        public readonly ConfigEntry<float> WindowSolidness;
        public readonly ConfigEntry<string> BackgroundImagePath;
        public readonly ConfigEntry<float> BackgroundImageOpacity;
        public readonly ConfigEntry<float> WindowPanelOpacity;
        public readonly ConfigEntry<bool> DimTopBar;
        public readonly ConfigEntry<bool> DimSidebar;
        public readonly ConfigEntry<float> Scale;
        public readonly ConfigEntry<float> Distance;
        public readonly ConfigEntry<bool> FollowHead;
        public readonly ConfigEntry<bool> Animations;
        public readonly ConfigEntry<bool> HandLinkBlock;
        public readonly ConfigEntry<bool> JoystickFly;
        public readonly ConfigEntry<float> FlySpeed;
        public readonly ConfigEntry<float> FlyVerticalSpeed;
        public readonly ConfigEntry<float> FlyAcceleration;
        public readonly ConfigEntry<float> FlyDeadzone;
        public readonly ConfigEntry<int> FlyDirection;
        public readonly ConfigEntry<bool> FlyInvertVertical;
        public readonly ConfigEntry<bool> FlyInvertForward;
        public readonly ConfigEntry<bool> FlyInvertStrafe;
        public readonly ConfigEntry<bool> FlyForwardHorizontal;
        public readonly ConfigEntry<int> FlyStickLayout;

        // Acrobatics (body rotation)
        public readonly ConfigEntry<bool> Acrobatics;
        public readonly ConfigEntry<float> AcrobaticsSmoothing;

        // Persistent noclip (collision pass-through)
        public readonly ConfigEntry<bool> Noclip;

        // Cosmetic spoof checker
        public readonly ConfigEntry<bool> CosmeticCheck;

        // Input / keybinds
        public readonly ConfigEntry<int> MenuHand;
        public readonly ConfigEntry<int> MenuOpenMode;
        public readonly ConfigEntry<string> MenuKey;
        public readonly ConfigEntry<string> MenuButton;
        public readonly ConfigEntry<string> AcrobaticsKey;
        public readonly ConfigEntry<string> AcrobaticsButton;

        // Global double-press window for every mod keybind.
        public readonly ConfigEntry<float> DoublePressWindow;

        // Notifications (join / leave / master / room events)
        public readonly ConfigEntry<bool> NotifyJoins;
        public readonly ConfigEntry<bool> NotifyLeaves;
        public readonly ConfigEntry<bool> NotifyMaster;
        public readonly ConfigEntry<bool> NotifyMasterChanges;
        public readonly ConfigEntry<bool> NotifyRoom;
        public readonly ConfigEntry<bool> NotifyModder;
        public readonly ConfigEntry<int> NotificationPosition;

        // Notification look (every notification: ImGui, the 3D card, the macOS window)
        public readonly ConfigEntry<int> NotifyPlace;
        public readonly ConfigEntry<int> NotifyHand;
        public readonly ConfigEntry<int> NotifyLook;
        public readonly ConfigEntry<string> NotifyAccent;
        public readonly ConfigEntry<string> NotifyBackground;
        public readonly ConfigEntry<float> NotifyOpacity;
        public readonly ConfigEntry<int> NotifySize;
        public readonly ConfigEntry<float> NotifyDuration;
        public readonly ConfigEntry<int> NotifyMax;
        public readonly ConfigEntry<bool> NotifyIcon;
        public readonly ConfigEntry<bool> NotifyTimer;
        public readonly ConfigEntry<int> NotifyAnimation;

        // Dear ImGui HUD look
        public readonly ConfigEntry<int> ImGuiHudLook;
        public readonly ConfigEntry<float> ImGuiHudOpacity;
        public readonly ConfigEntry<float> ImGuiHudRounding;
        public readonly ConfigEntry<string> ImGuiHudAccent;

        // Last visited tab, persisted so reopening lands on the same page.
        public readonly ConfigEntry<string> LastPageTag;
        public readonly ConfigEntry<string> LastPageTitle;
        public readonly ConfigEntry<string> CollapsedSections;
        public readonly ConfigEntry<bool> ModdedProtection;
        public readonly ConfigEntry<bool> CrashProtection;
        public readonly ConfigEntry<bool> LimitOutgoing;
        public readonly ConfigEntry<int> MaxOutgoingPerSecond;
        public readonly ConfigEntry<bool> BlockAnalytics;

        public readonly ConfigEntry<bool> HudEnabled;
        public readonly ConfigEntry<bool> HudModName;
        public readonly ConfigEntry<bool> HudPlayerName;
        public readonly ConfigEntry<bool> HudFps;
        public readonly ConfigEntry<bool> HudArrayList;

        // ArrayList + watermark (styled like the menu you use)
        public readonly ConfigEntry<bool> ArrayListOn;
        public readonly ConfigEntry<bool> WatermarkOn;
        public readonly ConfigEntry<int> ArrayListSide;
        public readonly ConfigEntry<bool> ArrayListRainbow;
        public readonly ConfigEntry<int> ArrayListSize;
        public readonly ConfigEntry<bool> ArrayListCategory;
        public readonly ConfigEntry<int> MenuFont;
        public readonly ConfigEntry<string> MenuName;
        public readonly ConfigEntry<int> VisualFont;

        public readonly ConfigEntry<bool> GunEnabled;
        public readonly ConfigEntry<bool> GunSticky;
        public readonly ConfigEntry<bool> GunShowMarker;
        public readonly ConfigEntry<int> GunModule;

        // GunLib grip / aim (Job 4)
        public readonly ConfigEntry<bool> GunActive;
        public readonly ConfigEntry<bool> GunRequireGrip;
        public readonly ConfigEntry<int> GunGripHand;
        public readonly ConfigEntry<int> GunBeamHand;
        public readonly ConfigEntry<int> GunPcGrip;
        public readonly ConfigEntry<string> GunPcGripKey;
        public readonly ConfigEntry<bool> GunBeamEnabled;
        public readonly ConfigEntry<bool> GunUseThemeColor;
        public readonly ConfigEntry<string> GunBeamColor;
        public readonly ConfigEntry<float> GunBeamWidth;
        public readonly ConfigEntry<string> GunRingColor;
        public readonly ConfigEntry<float> GunRingSize;
        public readonly ConfigEntry<float> GunMaxDistance;

        // Placement / anchoring
        public readonly ConfigEntry<float> MenuHeight;
        public readonly ConfigEntry<float> MenuRaiseAbove;
        public readonly ConfigEntry<float> MenuReanchorDistance;

        // Visuals
        public readonly ConfigEntry<bool> EspEnabled;
        public readonly ConfigEntry<bool> EspNames;
        public readonly ConfigEntry<bool> EspTracers;
        public readonly ConfigEntry<bool> EspSkeleton;
        public readonly ConfigEntry<bool> EspSkeletonFingers;
        public readonly ConfigEntry<bool> EspChams;
        public readonly ConfigEntry<bool> EspMarker;
        public readonly ConfigEntry<bool> EspMatchPlayerColor;
        public readonly ConfigEntry<bool> EspShowDistance;
        public readonly ConfigEntry<int> EspTracerOrigin;
        public readonly ConfigEntry<int> EspBoxStyle;
        public readonly ConfigEntry<float> EspLineWidth;
        public readonly ConfigEntry<int> EspFilterMode;
        public readonly ConfigEntry<bool> EspInfectedColor;
        public readonly ConfigEntry<bool> EspShowInfectedTag;
        public readonly ConfigEntry<bool> EspCosmeticTags;
        public readonly ConfigEntry<bool> CosmeticNotifications;
        public readonly ConfigEntry<int> EspColorIndex;
        public readonly ConfigEntry<float> EspRange;
        public readonly ConfigEntry<bool> HandTapIndicator;

        // Debug
        public readonly ConfigEntry<bool> VerboseLogging;
        public readonly ConfigEntry<bool> DebugConsoleEnabled;
        public readonly ConfigEntry<string> DebugConsolePlacement;

        // Auto-save
        public readonly ConfigEntry<bool> AutoSave;
        public readonly ConfigEntry<float> AutoSaveInterval;
        internal bool IsDirty;

        public MenuConfig(ConfigFile config)
        {
            File = config;
            File.SettingChanged += (_, __) => IsDirty = true;

            bool previousSaveOnSet = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
            AutoSave = config.Bind(
                "Window",
                "Auto Save",
                true,
                "Automatically save menu, theme, and mod settings to disk whenever changes are made.");

            AutoSaveInterval = config.Bind(
                "Window",
                "Auto Save Interval",
                10f,
                new ConfigDescription("Seconds between automatic saves when changes are pending", new AcceptableValueRange<float>(2f, 60f)));

            ThemePreset = config.Bind(
                "Appearance",
                "Theme Preset",
                "Default",
                "Name of a preset in NonsenseThemePreset.All, or \"Custom\" for the saved palette.");

            ThemeAuto = config.Bind(
                "Appearance",
                "Auto Seasonal Theme",
                false,
                "When enabled, the theme is chosen from today's date at startup and when the menu opens.");

            CustomPalette = config.Bind(
                "Appearance",
                "Custom Palette",
                string.Empty,
                "Internal: seventeen #RRGGBB colors used by the saved Custom theme.");

            GunAccentIndex = config.Bind(
                "Appearance",
                "Gun Beam Accent",
                0,
                new ConfigDescription("Index into the preset accent colors used by the target gun beam", new AcceptableValueRange<int>(0, 31)));

            UiMode = config.Bind(
                "Window",
                "UI Mode",
                0,
                new ConfigDescription("0 = Auto, 1 = Force PC (screen), 2 = Force VR (world)",
                    new AcceptableValueRange<int>(0, 2)));

            MenuStyle = config.Bind(
                "Window",
                "Menu Style",
                0,
                new ConfigDescription("0 = Nonsense Window (macOS), 1 = Glass Handheld (Wrist & Dot), 2 = Dear ImGui, 3 = Wave, 4 = Fateful, 5 = Flow, 6 = Sketch, 7 = Click GUI, 8 = Aura, 9 = Orbit, 10 = Template, 11 = Synapse, 12 = Onyx",
                    new AcceptableValueRange<int>(0, 12)));

            WaveSize = config.Bind("Wave", "Size", 0.9f,
                new ConfigDescription("Width of the Wave menu in VR (meters)", new AcceptableValueRange<float>(0.4f, 1.8f)));
            WaveBackdrop = config.Bind("Wave", "Backdrop Box", false, "Dark see-through box behind the Wave menu's text");
            WavePointer = config.Bind("Wave", "Pointer Hand", 1,
                new ConfigDescription("Hand that points and clicks on the Wave menu: 0 = Left, 1 = Right", new AcceptableValueRange<int>(0, 1)));

            FlowSize = config.Bind("Flow", "Size", 1.0f,
                new ConfigDescription("Width of the Flow menu in VR (meters)", new AcceptableValueRange<float>(0.4f, 2.0f)));
            FlowPointer = config.Bind("Flow", "Pointer Hand", 1,
                new ConfigDescription("Hand that points and clicks on the Flow menu: 0 = Left, 1 = Right", new AcceptableValueRange<int>(0, 1)));
            FlowAccent = config.Bind("Flow", "Accent", 0,
                new ConfigDescription("Flow's accent colour: 0 = Red, 1 = Blue, 2 = Purple, 3 = Green, 4 = Orange, 5 = Custom (see Custom Accent)",
                    new AcceptableValueRange<int>(0, 5)));
            FlowTheme = config.Bind("Flow", "Theme", 0,
                new ConfigDescription("Last theme preset applied: 0 = Crimson, 1 = Midnight, 2 = Glass, 3 = Mono, 4 = Forest, 5 = Sunset",
                    new AcceptableValueRange<int>(0, 5)));
            FlowCustomAccent = config.Bind("Flow", "Custom Accent", "#E5484D", "Hex colour used when Accent = 5 (Custom)");
            FlowSurface = config.Bind("Flow", "Surface", 0,
                new ConfigDescription("Background and card tint: 0 = Charcoal, 1 = Navy, 2 = Plum, 3 = Pine, 4 = Black",
                    new AcceptableValueRange<int>(0, 4)));
            FlowBrightness = config.Bind("Flow", "Brightness", 1.0f,
                new ConfigDescription("Brightness of the background and cards", new AcceptableValueRange<float>(0.6f, 1.8f)));
            FlowOpacity = config.Bind("Flow", "Opacity", 1.0f,
                new ConfigDescription("How solid the panel is (lower = see-through glass)", new AcceptableValueRange<float>(0.35f, 1.0f)));
            FlowRoundness = config.Bind("Flow", "Roundness", 1.0f,
                new ConfigDescription("Corner roundness: 0 = square, 1 = default, 2 = extra round", new AcceptableValueRange<float>(0f, 2f)));
            FlowTextSize = config.Bind("Flow", "Text Size", 1.0f,
                new ConfigDescription("Text size multiplier", new AcceptableValueRange<float>(0.85f, 1.25f)));
            FlowDensity = config.Bind("Flow", "Density", 1,
                new ConfigDescription("Row spacing: 0 = Compact, 1 = Normal, 2 = Roomy", new AcceptableValueRange<int>(0, 2)));
            FlowSidebarWidth = config.Bind("Flow", "Sidebar Width", 280f,
                new ConfigDescription("Sidebar width in menu units", new AcceptableValueRange<float>(220f, 360f)));
            FlowSidebarRight = config.Bind("Flow", "Sidebar On Right", false, "Put the sidebar on the right side");
            FlowShowPills = config.Bind("Flow", "Show Status Pills", true, "Show the mods-on / fps / room pills in the header");
            FlowShowIcons = config.Bind("Flow", "Show Icons", true, "Show icons next to sidebar items");
            FlowShowCounts = config.Bind("Flow", "Show Counts", true, "Show counts next to sidebar items");
            FlowShowShortcuts = config.Bind("Flow", "Show Shortcuts", true, "Show the Shortcuts card on the Quick page");
            FlowCategoryColors = config.Bind("Flow", "Category Colours", false, "Give each feature category its own colour (sidebar icons, counts and Quick chips)");
            FlowClasses = config.Bind("Flow", "Classes", "", "Saved mod classes (loadouts): Name=Mod|Mod;Name=Mod|Mod");
            FlowWidth = config.Bind("Flow", "Window Width", 1060f,
                new ConfigDescription("Flow window width in menu units (drag the right edge or corner grip to change)", new AcceptableValueRange<float>(860f, 1700f)));
            FlowHeight = config.Bind("Flow", "Window Height", 780f,
                new ConfigDescription("Flow window height in menu units (drag the bottom edge or corner grip to change)", new AcceptableValueRange<float>(600f, 1150f)));
            FlowBeamStyle = config.Bind("Flow", "Beam Colour", 0,
                new ConfigDescription("VR pointer beam colour: 0 = White, 1 = Accent", new AcceptableValueRange<int>(0, 1)));
            FlowBeamWidth = config.Bind("Flow", "Beam Width", 1.0f,
                new ConfigDescription("VR pointer beam thickness", new AcceptableValueRange<float>(0.5f, 2.0f)));
            FlowDotSize = config.Bind("Flow", "Dot Size", 1.0f,
                new ConfigDescription("Size of the pointer dot on the panel", new AcceptableValueRange<float>(0.5f, 2.0f)));
            FlowHandheld = config.Bind("Flow", "Handheld", false, "VR: use the small handheld size for the Flow menu (grab it with grip to carry it in your hand)");
            FlowHandSize = config.Bind("Flow", "Handheld Size", 0.36f,
                new ConfigDescription("VR: width of the handheld Flow menu (meters)", new AcceptableValueRange<float>(0.2f, 0.7f)));
            FlowSavedPose = config.Bind("Flow", "Saved Spot", "",
                "VR: where you last left the Flow menu, relative to your head and the way you face (x,y,z,qx,qy,qz,qw). Empty = in front of you. Recenter clears it.");
            SketchSize = config.Bind("Sketch", "Size", 0.75f,
                new ConfigDescription("Width of the Sketch menu in VR (meters)", new AcceptableValueRange<float>(0.4f, 1.6f)));
            SketchPointer = config.Bind("Sketch", "Pointer Hand", 1,
                new ConfigDescription("Hand that points at the Sketch menu: 0 = left, 1 = right", new AcceptableValueRange<int>(0, 1)));
            SketchSavedSpot = config.Bind("Sketch", "Saved Spot", "",
                "VR: where you last left the Sketch menu, relative to your head (x,y,z,qx,qy,qz,qw). Empty = in front of you.");
            FlowPcDot = config.Bind("Flow", "Dot Cursor On PC", false, "On PC, replace the mouse cursor with the pointer dot while over the Flow window");

            FatefulSize = config.Bind("Fateful", "Size", 0.9f,
                new ConfigDescription("Width of the Fateful menu in VR (meters)", new AcceptableValueRange<float>(0.4f, 1.8f)));
            FatefulPointer = config.Bind("Fateful", "Pointer Hand", 1,
                new ConfigDescription("Hand that points and clicks on the Fateful menu: 0 = Left, 1 = Right", new AcceptableValueRange<int>(0, 1)));
            FatefulAccent = config.Bind("Fateful", "Accent", 0,
                new ConfigDescription("Fateful's accent colour: 0 = Blue, 1 = Indigo, 2 = Purple, 3 = Rose, 4 = Orange, 5 = Yellow, 6 = Green, 7 = Cyan",
                    new AcceptableValueRange<int>(0, 7)));

            ModOrder = config.Bind("Window", "Mod Order", 0,
                new ConfigDescription("0 = Organized (grouped like the source), 1 = Alphabetical, 2 = Organized groups sorted A-Z",
                    new AcceptableValueRange<int>(0, 2)));
            SetupDone = config.Bind("Window", "First Run Done", false,
                "Set after you pick a menu style on the first-launch welcome screen. Set to false to see it again.");

            ImGuiTabs = config.Bind("Dear ImGui", "Tab Layout", 1,
                new ConfigDescription("0 = Top (one scrolling row), 1 = Left sidebar (grouped, scrollable), 2 = Bottom, 3 = Top (all tabs in rows)",
                    new AcceptableValueRange<int>(0, 3)));
            ImGuiWindowSize = config.Bind("Dear ImGui", "Window Size", 1,
                new ConfigDescription("PC window size: 0 = Small, 1 = Medium, 2 = Large, 3 = Full screen",
                    new AcceptableValueRange<int>(0, 3)));
            ImGuiName = config.Bind("Dear ImGui", "Your Name", string.Empty,
                "Name shown at the top of the ImGui menu (empty = your Gorilla Tag name)");
            ImGuiRemember = config.Bind("Dear ImGui", "Remember Window", true,
                "Save where the PC window is and how big it is, and reopen it the same way");
            ImGuiWindowRect = config.Bind("Dear ImGui", "Saved Window", string.Empty,
                "Internal: x,y,width,height of the PC window the last time you moved or resized it");
            ImGuiInfoItems = config.Bind("Dear ImGui", "Info Line Items", 1 | 2 | 4 | 8 | 16 | 64 | 256,
                "Bit mask: 1 name, 2 room, 4 players, 8 ping, 16 FPS, 32 region, 64 time, 128 date, 256 version, 512 master");
            ImGui24h = config.Bind("Dear ImGui", "24 Hour Clock", false, "Show the time as 15:04 instead of 3:04 PM");
            ImGuiToastPosition = config.Bind("Dear ImGui", "Notification Position", 2,
                new ConfigDescription("Where notifications appear: 0 = Top, 1 = Middle, 2 = Lower, 3 = Bottom",
                    new AcceptableValueRange<int>(0, 3)));
            ImGuiHudSize = config.Bind("Dear ImGui", "HUD Size", 1,
                new ConfigDescription("ImGui HUD text size: 0 = Small, 1 = Medium, 2 = Large",
                    new AcceptableValueRange<int>(0, 2)));
            ImGuiHudFont = config.Bind("Dear ImGui", "HUD Font", 0,
                new ConfigDescription("ImGui HUD font: 0 = Same as menu, 1 = Pixel, 2 = Segoe UI, 3 = Consolas",
                    new AcceptableValueRange<int>(0, 3)));
            ImGuiHudSpread = config.Bind("Dear ImGui", "HUD Spread", 1,
                new ConfigDescription("How far ImGui HUDs sit from the center: 0 = Close, 1 = Normal, 2 = Screen edges",
                    new AcceptableValueRange<int>(0, 2)));
            ImGuiSmoothScroll = config.Bind("Dear ImGui", "Smooth Scroll", true,
                "Glide the page when you scroll instead of jumping");
            ImGuiBackground = config.Bind("Dear ImGui", "Background", 0,
                new ConfigDescription("Window background: 0 = Solid (default), 1 = Clear, 2 = Frosted, 3 = Image",
                    new AcceptableValueRange<int>(0, 3)));
            ImGuiBgDim = config.Bind("Dear ImGui", "Background Image Dim", 0.45f,
                new ConfigDescription("How much the background image is darkened so text stays readable",
                    new AcceptableValueRange<float>(0f, 0.9f)));
            ImGuiBgBlur = config.Bind("Dear ImGui", "Background Image Frosted", false,
                "Old on/off frost switch (replaced by Background Image Frost)");
            ImGuiBgFrost = config.Bind("Dear ImGui", "Background Image Frost", ImGuiBgBlur.Value ? 0.5f : 0f,
                new ConfigDescription("How frosted the background image is: 0 = sharp, 1 = heavily frosted",
                    new AcceptableValueRange<float>(0f, 1f)));
            ImGuiBgEffect = config.Bind("Dear ImGui", "Background Effect", 0,
                new ConfigDescription("Animated layer behind the menu: 0 = None, 1 = Liquid, 2 = Smoke, 3 = Flow lines, 4 = Particles, 5 = Aurora, 6 = Starfield, 7 = Synthwave grid, 8 = Digital rain, 9 = Bubbles, 10 = Hex pulse",
                    new AcceptableValueRange<int>(0, 10)));
            ImGuiBgEffectReact = config.Bind("Dear ImGui", "Background Effect Follows Cursor", true,
                "The background effect reacts to the mouse / VR pointer moving over the menu");
            ImGuiBgEffectStrength = config.Bind("Dear ImGui", "Background Effect Strength", 0.6f,
                new ConfigDescription("How visible the background effect is",
                    new AcceptableValueRange<float>(0.1f, 1f)));
            ImGuiBgEffectCycle = config.Bind("Dear ImGui", "Background Effect Cycle", false,
                "Moves through every background effect on its own, one every 20 seconds");
            ImGuiBgEffectSpeed = config.Bind("Dear ImGui", "Background Effect Speed", 1f,
                new ConfigDescription("How fast the background effect moves",
                    new AcceptableValueRange<float>(0.2f, 3f)));
            ImGuiGlassBlur = config.Bind("Dear ImGui", "Glass Blur", 0.6f,
                new ConfigDescription("Frosted glass: how blurry the game behind the window is (0 = clear glass, 1 = heavy)",
                    new AcceptableValueRange<float>(0f, 1f)));
            ImGuiGlassTint = config.Bind("Dear ImGui", "Glass Tint", 0.35f,
                new ConfigDescription("Frosted glass: how much of the menu color is laid over the blur",
                    new AcceptableValueRange<float>(0f, 0.9f)));
            ImGuiGlassFlip = config.Bind("Dear ImGui", "Glass Flip", false,
                "Turn on if the game behind the frosted glass shows upside down");
            ImGuiCards = config.Bind("Dear ImGui", "Card Layout", true,
                "Sections as cards (two columns on wide windows) with the label on the left and the switch or control on the right");
            SimpleTabs = config.Bind("Menu", "Simple Tabs", true,
                "Every menu shows the same 7 tabs (Movement, Visual, Fun, Client, Room, Player, Settings); the other pages become sub-tabs");
            FewerTabs = config.Bind("Menu", "Fewer Tabs", true,
                "Rarely used pages (themes, profiler, about, shop...) open from Settings, Cosmetics or Home instead of the sidebar");
            ImGuiSkin = config.Bind("Dear ImGui", "Skin", 1,
                new ConfigDescription("0 = Nonsense, 1 = Primordial, 2 = Astral, 3 = Neverlose, 4 = Panorama, 5 = VGUI, 6 = Skeet (each brings its own frame, panels, widgets and font)",
                    new AcceptableValueRange<int>(0, 6)));
            ImGuiCleanHeader = config.Bind("Dear ImGui", "Clean Header", true,
                "One slim top row (title, room, search, settings menu, leave) instead of the info line and toolbar");
            ImGuiModTiles = config.Bind("Dear ImGui", "Mod Tiles", true,
                "Mods as a grid of compact tiles (switch, run, settings and star on each tile) instead of list rows");
            ImGuiSimple = config.Bind("Dear ImGui", "Normal ImGui", false,
                "Plain Dear ImGui: its own dark style and widgets, a title bar and tabs, nothing extra. Rounding, accent color and font still apply");
            ImGuiCorners = config.Bind("Dear ImGui", "Corners", 0,
                new ConfigDescription("0 = Round (soft), 1 = Sharp (90 degree corners and edges)",
                    new AcceptableValueRange<int>(0, 1)));
            ImGuiOverlayFollow = config.Bind("Dear ImGui", "Overlays Follow Menu Style", true,
                "When the Dear ImGui menu style is picked, HUDs and notifications switch to ImGui too");
            AccentLine = config.Bind("Color Line", "Enabled", true,
                "A thin color line along one side of the menu (ImGui and macOS window)");
            AccentLineSide = config.Bind("Color Line", "Side", 0,
                new ConfigDescription("0 = Top, 1 = Bottom, 2 = Left, 3 = Right", new AcceptableValueRange<int>(0, 3)));
            AccentLineEdge = config.Bind("Color Line", "Touch Edges", false,
                "On: the line runs edge to edge. Off: it stops short of the corners");
            AccentLineColor = config.Bind("Color Line", "Color", "",
                "#RRGGBB, or empty to use the menu accent color");
            AccentLineRainbow = config.Bind("Color Line", "Rainbow", false,
                "Cycle the line through the rainbow");
            AccentLineThickness = config.Bind("Color Line", "Thickness", 3f,
                new ConfigDescription("Line thickness in pixels", new AcceptableValueRange<float>(1f, 8f)));
            ImGuiTitle = config.Bind("Dear ImGui", "Title", "Nonsense", "Text in the ImGui title bar");            ImGuiDensity = config.Bind("Dear ImGui", "Density", 0,
                new ConfigDescription("Spacing: 0 = Compact, 1 = Normal, 2 = Comfy", new AcceptableValueRange<int>(0, 2)));
            ImGuiCollapsedSections = config.Bind("Dear ImGui", "Toggled Settings Sections", string.Empty,
                "Internal: Settings sections you opened or minimized (they start minimized, except Quick)");
            ImGuiBorders = config.Bind("Dear ImGui", "Borders", true, "Draw borders around windows, panels and popups");
            ImGuiTooltips = config.Bind("Dear ImGui", "Tooltips", true, "Show descriptions when you hover a row");
            ImGuiSoftCursor = config.Bind("Dear ImGui", "ImGui Mouse Cursor", false,
                "Draw ImGui's own mouse pointer on PC (use this if the Windows cursor sometimes disappears)");
            ImGuiSidebarWidth = config.Bind("Dear ImGui", "Sidebar Width", 190f,
                new ConfigDescription("Width of the left tab sidebar", new AcceptableValueRange<float>(120f, 320f)));
            ImGuiRounding = config.Bind("Dear ImGui", "Rounding", 8f,
                new ConfigDescription("0 = sharp corners, up to 16 = very round",
                    new AcceptableValueRange<float>(0f, 16f)));
            CurrentProfile = config.Bind("Profiles", "Current Profile", "Default", "The config profile you are on (Profiles folder)");
            FavoriteMods = config.Bind("Menu", "Favorite Mods", string.Empty, "Starred mods shown at the top of the menu (names separated by |)");
            ImGuiStyleVersion = config.Bind("Dear ImGui", "Style Version", 1, "Internal: which one-time look updates were applied");
            if (ImGuiStyleVersion.Value < 2)
            {
                // Rounder look: the old default corner rounding (4) becomes the new one (8).
                if (System.Math.Abs(ImGuiRounding.Value - 4f) < 0.01f) ImGuiRounding.Value = 8f;
                ImGuiStyleVersion.Value = 2;
            }
            ImGuiColorMode = config.Bind("Dear ImGui", "Colors", 2,
                new ConfigDescription("0 = follow the menu theme, 1 = custom accent color, 2 = classic ImGui grey",
                    new AcceptableValueRange<int>(0, 2)));
            ImGuiFont = config.Bind("Dear ImGui", "Font", 1,
                new ConfigDescription("0 = Pixel (classic ImGui), 1 = Segoe UI, 2 = Consolas, 3 = Inter, 4 = Bahnschrift, 5 = Tahoma, 6 = Verdana (skins other than Nonsense bring their own font)",
                    new AcceptableValueRange<int>(0, 6)));
            ImGuiFontOverSkin = config.Bind("Dear ImGui", "Font Over Skin", false,
                "When true, Font is used in every skin; when false a skin (Skeet, Neverlose...) brings its own font.");
            ImGuiAccent = config.Bind("Dear ImGui", "Accent Color", "#7C5CFF",
                "Custom accent (#RRGGBB) used when Color Mode is 1.");
            ImGuiOpacity = config.Bind("Dear ImGui", "Window Opacity", 0.97f,
                new ConfigDescription("Background opacity of the ImGui window",
                    new AcceptableValueRange<float>(0.4f, 1f)));
            ImGuiScale = config.Bind("Dear ImGui", "Text Scale", 1f,
                new ConfigDescription("Size of text and widgets",
                    new AcceptableValueRange<float>(0.7f, 1.8f)));
            if (ImGuiStyleVersion.Value < 3)
            {
                // Smooth look: the pixel font becomes Segoe UI and tiny text gets readable.
                if (ImGuiFont.Value == 0) ImGuiFont.Value = 1;
                if (ImGuiScale.Value < 0.9f) ImGuiScale.Value = 0.9f;
                ImGuiStyleVersion.Value = 3;
            }
            if (ImGuiStyleVersion.Value < 4)
            {
                // Compact look: tighter spacing, and reopen at the new, smaller window size.
                if (ImGuiDensity.Value == 1) ImGuiDensity.Value = 0; // leave Comfy alone
                ImGuiWindowRect.Value = string.Empty;
                ImGuiStyleVersion.Value = 4;
            }
            ImGuiDisplay = config.Bind("Dear ImGui", "Display", 0,
                new ConfigDescription("0 = Auto (screen on PC, world panel in VR), 1 = Always screen, 2 = Always world panel, 3 = On your left wrist, 4 = Held on your left wrist (moves with the hand like a tablet)",
                    new AcceptableValueRange<int>(0, 4)));
            ImGuiPanelDistance = config.Bind("Dear ImGui", "Panel Distance", 0.5f,
                new ConfigDescription("How far in front of you the VR panel opens (meters)",
                    new AcceptableValueRange<float>(0.3f, 1.5f)));
            ImGuiOpenSpot = config.Bind("Dear ImGui", "Open Position", 0,
                new ConfigDescription("Where the PC window opens: 0 = Where you left it, 1 = Center, 2 = Left, 3 = Right, 4 = Top, 5 = Bottom, 6 = Under the mouse",
                    new AcceptableValueRange<int>(0, 6)));
            ImGuiOpenAnim = config.Bind("Dear ImGui", "Open Animation", 2,
                new ConfigDescription("How the menu opens: 0 = Instant, 1 = Fade, 2 = Slide up, 3 = Slide down, 4 = Pop",
                    new AcceptableValueRange<int>(0, 4)));
            ImGuiOpenTime = config.Bind("Dear ImGui", "Open Animation Time", 0.22f,
                new ConfigDescription("How long the open animation takes (seconds)",
                    new AcceptableValueRange<float>(0.05f, 1f)));
            ImGuiPanelHeight = config.Bind("Dear ImGui", "Panel Height", -0.1f,
                new ConfigDescription("Height of the VR panel compared to your eyes (meters, minus = lower)",
                    new AcceptableValueRange<float>(-0.5f, 0.4f)));
            ImGuiPanelSide = config.Bind("Dear ImGui", "Panel Side", 0f,
                new ConfigDescription("Moves the VR panel left (minus) or right (plus) of straight ahead (meters)",
                    new AcceptableValueRange<float>(-0.6f, 0.6f)));
            ImGuiPanelSize = config.Bind("Dear ImGui", "Panel Size", 0.85f,
                new ConfigDescription("Width of the VR panel (meters); the wrist panel is smaller",
                    new AcceptableValueRange<float>(0.25f, 1.6f)));
            ImGuiVrCompact = config.Bind("Dear ImGui", "Compact VR Panel", true,
                "In VR, lay the menu out like the PC window (smaller panel, same text size) instead of the big full panel");
            ImGuiWristSpot = config.Bind("Dear ImGui", "Held Wrist Spot", string.Empty,
                "Where you last put the held wrist panel, relative to the hand (saved automatically)");
            ImGuiWristSmoothing = config.Bind("Dear ImGui", "Wrist Smoothing", 0.5f,
                new ConfigDescription("How smoothly the wrist panel follows your hand: 0 = locked, 1 = very smooth",
                    new AcceptableValueRange<float>(0f, 1f)));
            ImGuiWristHand = config.Bind("Dear ImGui", "Wrist Hand", 0,
                new ConfigDescription("Which wrist the wrist panel rides on: 0 = Left, 1 = Right. The other hand points and clicks",
                    new AcceptableValueRange<int>(0, 1)));
            ImGuiNotifications = config.Bind("Dear ImGui", "ImGui Notifications", false,
                "Draw every notification/toast with Dear ImGui (works with any menu style)");
            ImGuiHuds = config.Bind("Dear ImGui", "ImGui HUDs", false,
                "Draw every HUD overlay with Dear ImGui instead of the 3D HUD cards (works with any menu style)");
            ImGuiFlip = config.Bind("Dear ImGui", "Flip Image", 0,
                new ConfigDescription("Only if the panel shows upside down: 0 = auto detect, 1 = force normal, 2 = force flipped",
                    new AcceptableValueRange<int>(0, 2)));

            HandheldAttach = config.Bind(
                "Window",
                "Handheld Mount",
                0,
                new ConfigDescription("0 = Wrist / Hand, 1 = Floating In Front, 2 = Wrist-Tap Toggle",
                    new AcceptableValueRange<int>(0, 2)));

            HoldMenu = config.Bind(
                "Window",
                "Hold Menu In Hand",
                false,
                "VR: the macOS window, Flow and Sketch sit above your other hand at a smaller size and go where it goes (off: they stay in the world)");

            HandheldAura = config.Bind(
                "Window",
                "Handheld Aura Glow",
                true,
                "Show the soft glowing halo behind the Glass Handheld wrist menu.");

            BigSliders = config.Bind(
                "Appearance",
                "Big Sliders",
                true,
                "Use wide, chunky easy-to-grab sliders across the menu (great for VR).");

            SubTabStyle = config.Bind(
                "Appearance",
                "Sub-Tab Style",
                0,
                new ConfigDescription("0 = Icon + Color Bar Line, 1 = Classic Pills",
                    new AcceptableValueRange<int>(0, 1)));

            SubTabShowIcons = config.Bind(
                "Appearance",
                "Sub-Tab Icons",
                true,
                "Show an icon beside each sub-tab name.");

            SubTabLineUseAccent = config.Bind(
                "Appearance",
                "Sub-Tab Line Follow Accent",
                true,
                "Use the active theme's accent color for the sub-tab underline bar (off = use custom color).");

            SubTabLineColor = config.Bind(
                "Appearance",
                "Sub-Tab Line Color",
                "#FF6B6B",
                "Custom #RRGGBB hex color for the active sub-tab underline bar.");

            RgbAccentEnabled = config.Bind(
                "Appearance",
                "RGB Rainbow Mode",
                false,
                "Smoothly cycle the menu accent, glow, and sub-tab underline bar through the RGB rainbow.");

            RgbAccentSpeed = config.Bind(
                "Appearance",
                "RGB Cycle Speed",
                0.35f,
                new ConfigDescription("How fast the RGB rainbow cycles", new AcceptableValueRange<float>(0.05f, 2.0f)));

            RgbTargetMode = config.Bind(
                "Appearance",
                "RGB Target Mode",
                0,
                new ConfigDescription("0 = Accent + Glow + Sub-Tab Bar, 1 = Full Neon (Accent + Borders + Active), 2 = Glow & Sub-Tab Bar Only",
                    new AcceptableValueRange<int>(0, 2)));

            WindowSurfaceStyle = config.Bind(
                "Appearance",
                "Window Surface Style",
                0,
                new ConfigDescription("0 = Frosted Preset, 1 = Clear Preset, 2 = Solid Preset, 3 = Custom Clear-to-Solid Blend",
                    new AcceptableValueRange<int>(0, 3)));

            WindowSolidness = config.Bind(
                "Appearance",
                "Window Clear To Solid",
                0.55f,
                new ConfigDescription("Continuous blend from 0% (crystal clear) through 50% (frosted) to 100% (solid opaque)",
                    new AcceptableValueRange<float>(0f, 1f)));

            BackgroundImagePath = config.Bind(
                "Appearance",
                "Background Image",
                string.Empty,
                "Filename inside BepInEx/config/NonsenseMenu/Backgrounds/ (or full path) to a PNG/JPG/JPEG menu background image.");

            BackgroundImageOpacity = config.Bind(
                "Appearance",
                "Background Image Opacity",
                0.82f,
                new ConfigDescription("Opacity of the custom uploaded background image", new AcceptableValueRange<float>(0f, 1f)));

            WindowPanelOpacity = config.Bind(
                "Appearance",
                "Panel & Card Opacity",
                0.78f,
                new ConfigDescription("Opacity of the window backdrop, sidebar, and cards over the background", new AcceptableValueRange<float>(0.05f, 1f)));

            DimTopBar = config.Bind(
                "Appearance",
                "Dim Top Bar",
                true,
                "Keep a soft dark/tinted header behind the titlebar so text stays crisp over custom backgrounds.");

            DimSidebar = config.Bind(
                "Appearance",
                "Dim Sidebar",
                true,
                "Keep a soft backdrop behind the left sidebar so tab names stay readable over custom backgrounds.");

            Scale = config.Bind(
                "Window",
                "UI Scale",
                1f,
                new ConfigDescription("Scales the whole window", new AcceptableValueRange<float>(0.6f, 2f)));

            Distance = config.Bind(
                "Window",
                "Distance",
                0.7f,
                new ConfigDescription("Distance in front of you when the menu spawns (0.6-0.8 is comfortable)", new AcceptableValueRange<float>(0.4f, 1.6f)));

            FollowHead = config.Bind(
                "Window",
                "Follow Head",
                false,
                "When enabled, smoothly follow the head. Off by default: the menu stays in world space after spawning.");

            Animations = config.Bind(
                "UI",
                "Animations",
                true,
                "Animate the sidebar, page fades and notifications.");

            HandLinkBlock = config.Bind(
                "Gameplay",
                "Block Hand Link",
                true,
                "Prevent other players from grabbing and moving you with GTPlayer hand links.");

            JoystickFly = config.Bind(
                "Gameplay",
                "Joystick Fly",
                false,
                "Arms double-tap A in VR (or the Flying toggle) to fly with the left stick.");

            FlySpeed = config.Bind(
                "Gameplay",
                "Fly Speed",
                6.5f,
                new ConfigDescription("Fly speed in metres per second", new AcceptableValueRange<float>(1.5f, 15f)));

            FlyVerticalSpeed = config.Bind(
                "Gameplay",
                "Fly Vertical Speed",
                4.5f,
                new ConfigDescription("Vertical speed from the left stick (m/s)", new AcceptableValueRange<float>(1.5f, 12f)));

            FlyAcceleration = config.Bind(
                "Gameplay", "Fly Acceleration", 8f,
                new ConfigDescription("How quickly flight reaches the requested speed (m/s²)", new AcceptableValueRange<float>(1f, 30f)));
            FlyDeadzone = config.Bind(
                "Gameplay", "Fly Stick Deadzone", 0.18f,
                new ConfigDescription("Ignore stick movement below this amount", new AcceptableValueRange<float>(0.05f, 0.4f)));
            FlyDirection = config.Bind(
                "Gameplay", "Fly Direction", 0,
                new ConfigDescription("0 = head/camera direction, 1 = right controller direction", new AcceptableValueRange<int>(0, 1)));

            FlyInvertVertical = config.Bind(
                "Gameplay",
                "Fly Invert Up/Down",
                true,
                "Reverse the up/down stick direction. On by default because some SteamVR bindings report the stick Y axis reversed.");

            FlyInvertForward = config.Bind(
                "Gameplay",
                "Fly Invert Forward/Back",
                false,
                "Reverse the forward/back stick direction.");

            FlyInvertStrafe = config.Bind(
                "Gameplay",
                "Fly Invert Strafe",
                false,
                "Reverse the left/right strafe direction.");

            FlyForwardHorizontal = config.Bind(
                "Gameplay",
                "Fly Forward Is Flat",
                false,
                "Fly forward along the floor instead of diving when looking down.");

            FlyStickLayout = config.Bind(
                "Gameplay",
                "Fly Stick Layout",
                0,
                new ConfigDescription(
                    "0 = left stick up/down + right stick forward. 1 = left stick forward + right stick up/down.",
                    new AcceptableValueRange<int>(0, 1)));

            Acrobatics = config.Bind(
                "Gameplay",
                "Acrobatics",
                false,
                "VR only: arm the mod here (or with its bind), then double-tap A in game " +
                "to engage body rotation with your head. The menu stays level.");

            AcrobaticsSmoothing = config.Bind(
                "Gameplay",
                "Acrobatics Smoothing",
                5f,
                new ConfigDescription(
                    "How quickly the body follows the head rotation (higher = snappier)",
                    new AcceptableValueRange<float>(1f, 20f)));

            Noclip = config.Bind(
                "Gameplay",
                "Noclip",
                false,
                "Walk through walls and props. Collisions are restored when it is turned off.");

            HudEnabled = config.Bind(
                "Visual",
                "HUD Enabled",
                true,
                "Show the compact Nonsense HUD in front of the player.");

            HudModName = config.Bind(
                "Visual",
                "HUD Mod Name",
                true,
                "Show the Nonsense mod name in the HUD.");

            HudPlayerName = config.Bind(
                "Visual",
                "HUD Player Name",
                true,
                "Show the local player name in the HUD.");

            HudFps = config.Bind(
                "Visual",
                "HUD FPS",
                true,
                "Show the current FPS in the HUD.");

            HudArrayList = config.Bind(
                "Visual",
                "HUD ArrayList",
                true,
                "Show the active mods and targets in the HUD.");
            ArrayListOn = config.Bind("ArrayList", "Enabled", true, "On-screen list of the mods that are on, styled like your menu");
            WatermarkOn = config.Bind("ArrayList", "Watermark", true, "Menu name, version, FPS, ping and time in the corner");
            ArrayListSide = config.Bind("ArrayList", "Side", 0, new ConfigDescription("0 = list on the right (watermark left), 1 = list on the left (watermark right)", new AcceptableValueRange<int>(0, 1)));
            ArrayListRainbow = config.Bind("ArrayList", "Rainbow", false, "Each row cycles through the rainbow");
            ArrayListSize = config.Bind("ArrayList", "Size", 1, new ConfigDescription("0 Small, 1 Medium, 2 Large", new AcceptableValueRange<int>(0, 2)));
            MenuFont = config.Bind("Fonts", "Menu Font", 0, new ConfigDescription("Font of every menu, HUD and notification (0 = default Segoe UI; Dear ImGui has its own)", new AcceptableValueRange<int>(0, 11)));
            MenuName = config.Bind("Window", "Menu Name", "Nonsense", "The name shown in every menu, HUD, watermark and notification instead of Nonsense");
            VisualFont = config.Bind("Fonts", "Nametag And ESP Font", 0, new ConfigDescription("Font of nametags and ESP text (0 = default Segoe UI)", new AcceptableValueRange<int>(0, 11)));
            ArrayListCategory = config.Bind("ArrayList", "Show Category", true, "Show each mod's category (Movement, Visual...) after its name");

            GunEnabled = config.Bind(
                "Utility",
                "Gun Enabled",
                true,
                "Enable the thin player-targeting gun library.");

            GunSticky = config.Bind(
                "Utility",
                "Gun Sticky Target",
                true,
                "Keep the gun locked to a player briefly when the aim slips.");

            GunShowMarker = config.Bind(
                "Utility",
                "Gun Target Ring",
                true,
                "Draw a ring around the locked player.");

            GunModule = config.Bind(
                "Utility",
                "Gun Module",
                0,
                new ConfigDescription("0 = Select, 1 = Mark, 2 = Copy Name", new AcceptableValueRange<int>(0, 2)));

            GunActive = config.Bind(
                "GunLib",
                "Gun Active",
                true,
                "Internal: the Job 2 Active state of the gun. Enabled arms it; Active starts the beam.");

            GunRequireGrip = config.Bind(
                "GunLib",
                "Require Grip",
                true,
                "When on, the gun only aims and fires while the chosen grip is held. Releasing grip hides the beam and ring immediately.");

            GunGripHand = config.Bind(
                "GunLib",
                "Grip Hand",
                0,
                new ConfigDescription("VR grip that arms the gun. 0 = Right, 1 = Left, 2 = Either.",
                    new AcceptableValueRange<int>(0, 2)));

            GunBeamHand = config.Bind(
                "GunLib",
                "Beam Hand",
                2,
                new ConfigDescription("Hand the beam comes from. 0 = Right, 1 = Left, 2 = Hand holding grip.",
                    new AcceptableValueRange<int>(0, 2)));

            GunPcGrip = config.Bind(
                "GunLib",
                "PC Grip Input",
                0,
                new ConfigDescription("Desktop stand-in for grip. 0 = Right mouse, 1 = Left mouse, 2 = Middle mouse, 3 = Keyboard key.",
                    new AcceptableValueRange<int>(0, 3)));

            GunPcGripKey = config.Bind(
                "GunLib",
                "PC Grip Key",
                "LeftAlt",
                "Keyboard key used when PC Grip Input is set to Keyboard key (Input System name).");

            GunBeamEnabled = config.Bind(
                "GunLib",
                "Beam Visible",
                true,
                "Draw the thin beam. Turning it off keeps targeting and the ring.");

            GunUseThemeColor = config.Bind(
                "GunLib",
                "Use Theme Colors",
                true,
                "Take the beam and ring color from the active Nonsense theme. Turn off to use the hex colors below.");

            GunBeamColor = config.Bind(
                "GunLib",
                "Beam Color",
                "#4DB2FF",
                "Beam color as #RRGGBB when Use Theme Colors is off.");

            GunBeamWidth = config.Bind(
                "GunLib",
                "Beam Width",
                0.006f,
                new ConfigDescription("Beam start width in metres", new AcceptableValueRange<float>(0.001f, 0.03f)));

            GunRingColor = config.Bind(
                "GunLib",
                "Ring Color",
                "#4DB2FF",
                "Target ring color as #RRGGBB when Use Theme Colors is off.");

            GunRingSize = config.Bind(
                "GunLib",
                "Ring Size",
                0.38f,
                new ConfigDescription("Target ring radius in metres", new AcceptableValueRange<float>(0.12f, 0.9f)));

            GunMaxDistance = config.Bind(
                "GunLib",
                "Max Distance",
                300f,
                new ConfigDescription("Maximum aim distance in metres", new AcceptableValueRange<float>(3f, 1000f)));
            // The old 80 m cap: a saved value at the old default becomes the new long range.
            if (Mathf.Abs(GunMaxDistance.Value - 30f) < 0.01f) GunMaxDistance.Value = 300f;

            // -----------------------------------------------------------------
            // Placement: the menu spawns as a world object in front of the head.
            // -----------------------------------------------------------------
            MenuHeight = config.Bind(
                "Placement",
                "Menu Height",
                1.25f,
                new ConfigDescription(
                    "Fixed world height of the menu centre in metres. The menu does not bob with your head.",
                    new AcceptableValueRange<float>(0.8f, 2.2f)));

            MenuRaiseAbove = config.Bind(
                "Placement",
                "Menu Raise Above",
                1.8f,
                new ConfigDescription(
                    "Head height threshold. Only when your head is above this does the menu spawn higher (by the difference).",
                    new AcceptableValueRange<float>(1f, 2.8f)));

            if (ImGuiStyleVersion.Value < 4)
            {
                // The window opened too high: the old default (1.5 m) becomes eye level (1.25 m).
                if (System.Math.Abs(MenuHeight.Value - 1.5f) < 0.01f) MenuHeight.Value = 1.25f;
                ImGuiStyleVersion.Value = 4;
            }

            MenuReanchorDistance = config.Bind(
                "Placement",
                "Menu Re-anchor Distance",
                100f,
                new ConfigDescription(
                    "Move the menu back in front of you when you walk further than this (metres). 0 disables it. Set high for teleportation.",
                    new AcceptableValueRange<float>(0f, 500f)));

            // -----------------------------------------------------------------
            // Visuals
            // -----------------------------------------------------------------
            EspEnabled = config.Bind(
                "Visual",
                "ESP Enabled",
                false,
                "Draw a box around other players. Independent of names, tracers, chams and markers.");

            EspNames = config.Bind(
                "Visual",
                "ESP Names",
                true,
                "Show player names above each player.");

            EspTracers = config.Bind(
                "Visual",
                "ESP Tracers",
                false,
                "Draw a line from your hand to every tracked player.");

            EspSkeleton = config.Bind(
                "Visual",
                "ESP Skeleton",
                false,
                "Draw a bone skeleton (head, spine, shoulders, arms, hands and legs) on every tracked player.");

            EspSkeletonFingers = config.Bind(
                "Visual",
                "ESP Skeleton Fingers",
                true,
                "Draw individual finger bone chains (thumb, index, middle) on the ESP skeleton.");

            EspChams = config.Bind("Visual", "ESP Chams", false, "Highlight player bodies through walls.");
            EspMarker = config.Bind("Visual", "ESP Marker", false, "Show a through-wall diamond above each player.");
            EspMatchPlayerColor = config.Bind(
                "Visual",
                "ESP Match Player Color",
                true,
                "Color ESP boxes, tracers, skeletons, markers, names and chams with each player's gorilla color.");
            EspShowDistance = config.Bind(
                "Visual",
                "ESP Show Distance",
                true,
                "Append distance in metres to ESP player names.");
            EspTracerOrigin = config.Bind(
                "Visual",
                "ESP Tracer Origin",
                0,
                new ConfigDescription("0 = Right hand, 1 = Left hand, 2 = Screen bottom, 3 = Screen center", new AcceptableValueRange<int>(0, 3)));
            EspBoxStyle = config.Bind(
                "Visual",
                "ESP Box Style",
                0,
                new ConfigDescription("0 = 3D Box, 1 = 3D Corner Box, 2 = 2D Billboard Box", new AcceptableValueRange<int>(0, 2)));
            EspLineWidth = config.Bind(
                "Visual",
                "ESP Line Width",
                1f,
                new ConfigDescription("Line thickness multiplier for boxes, skeletons and tracers", new AcceptableValueRange<float>(0.4f, 3f)));
            EspFilterMode = config.Bind(
                "Visual",
                "ESP Player Filter",
                0,
                new ConfigDescription("0 = All players, 1 = Infected / Tagged only, 2 = Not Infected (Survivors) only", new AcceptableValueRange<int>(0, 2)));
            EspInfectedColor = config.Bind(
                "Visual",
                "ESP Highlight Infected",
                true,
                "Highlight infected / tagged players in fiery red-orange so they stand out from survivors.");
            EspShowInfectedTag = config.Bind(
                "Visual",
                "ESP Show Infected Tag",
                true,
                "Append [INFECTED] or [TAGGED] badge to infected players' ESP name tags.");
            EspCosmeticTags = config.Bind("Visual", "Cosmetic ESP", false, "Show special cosmetic role tags above players.");
            CosmeticNotifications = config.Bind("Visual", "Cosmetic Notifications", false, "Show a standalone Nonsense notification when a special cosmetic is detected.");
            EspColorIndex = config.Bind(
                "Visual", "ESP Highlight Color", 0,
                new ConfigDescription("0 = cyan, 1 = green, 2 = orange, 3 = magenta, 4 = theme accent, 5 = rainbow", new AcceptableValueRange<int>(0, 5)));

            EspRange = config.Bind(
                "Visual",
                "ESP Range",
                30f,
                new ConfigDescription("Maximum ESP distance in metres", new AcceptableValueRange<float>(3f, 80f)));

            HandTapIndicator = config.Bind(
                "Visual",
                "Hand Tap Indicator",
                true,
                "Show a TAP badge in the player list when a player taps their hands together.");

            CosmeticCheck = config.Bind(
                "Visual",
                "Cosmetic Spoof Check",
                true,
                "List every worn cosmetic with its category and flag unknown, duplicate or special cosmetics on the player page.");

            // -----------------------------------------------------------------
            // Input / keybinds
            // -----------------------------------------------------------------
            MenuHand = config.Bind(
                "Input",
                "Menu Hand",
                0,
                new ConfigDescription(
                    "Controller hand that opens the menu. 0 = left hand only, 1 = right hand only.",
                    new AcceptableValueRange<int>(0, 1)));

            MenuOpenMode = config.Bind(
                "Input",
                "Menu Open Mode",
                0,
                new ConfigDescription(
                    "0 = Secondary (B/Y), 1 = Joystick Press (Stick Click), 2 = Primary (A/X), 3 = B/Y or Joystick Press, 4 = Extra VR Bind Only.",
                    new AcceptableValueRange<int>(0, 4)));

            MenuKey = config.Bind(
                "Input",
                "Menu Key",
                "F1",
                "Keyboard key (Input System name, e.g. F1, Insert, F4) that toggles the menu.");

            MenuButton = config.Bind(
                "Input",
                "Menu Button",
                "None",
                "Controller button that also toggles the menu: None, LeftPrimary, LeftSecondary, " +
                "LeftTrigger, LeftGrip, LeftStick, RightPrimary, RightSecondary, RightTrigger, RightGrip, RightStick, " +
                "or a stick push: LeftStickUp/Down/Left/Right, RightStickUp/Down/Left/Right.");

            AcrobaticsKey = config.Bind(
                "Input",
                "Acrobatics Key",
                "Delete",
                "Keyboard key that toggles acrobatics on PC (Input System name, e.g. Delete, F6).");

            AcrobaticsButton = config.Bind(
                "Input",
                "Acrobatics Button",
                "RightStick",
                "Controller button that toggles acrobatics: None, LeftPrimary, LeftSecondary, " +
                "LeftTrigger, LeftGrip, LeftStick, RightPrimary, RightSecondary, RightTrigger, RightGrip, RightStick, " +
                "or a stick push: LeftStickUp/Down/Left/Right, RightStickUp/Down/Left/Right.");

            DoublePressWindow = config.Bind(
                "Input",
                "Double Press Window",
                0.3f,
                new ConfigDescription(
                    "Maximum time between two presses for a mod set to Double press. " +
                    "A single tap outside this window does nothing.",
                    new AcceptableValueRange<float>(0.1f, 1f)));

            // -----------------------------------------------------------------
            // Notifications: a visible list of events, shown even when the menu
            // is closed. Bottom-right by default so the card is easy to see
            // without covering the top of the view.
            // -----------------------------------------------------------------
            NotifyJoins = config.Bind(
                "Notifications",
                "Player Joins",
                true,
                "Show a notification when someone joins the room.");

            NotifyLeaves = config.Bind(
                "Notifications",
                "Player Leaves",
                true,
                "Show a notification when someone leaves the room.");

            NotifyMaster = config.Bind(
                "Notifications",
                "You Become Master",
                true,
                "Show a notification when you become the master client.");

            NotifyMasterChanges = config.Bind(
                "Notifications",
                "Master Changes",
                true,
                "Show a notification when another player becomes the master client.");

            NotifyRoom = config.Bind(
                "Notifications",
                "Room Changes",
                true,
                "Show a notification when you join a different room.");

            NotifyModder = config.Bind(
                "Notifications",
                "Modder Alerts",
                false,
                "Show a notification when a joining player has spoof-flagged cosmetics.");

            NotificationPosition = config.Bind(
                "Notifications",
                "Position",
                0,
                new ConfigDescription(
                    "Where the notification card appears. 0 = bottom right (default), 1 = top right, 2 = bottom left.",
                    new AcceptableValueRange<int>(0, 2)));

            int oldPlace = NotificationPosition.Value == 1 ? 2 : NotificationPosition.Value == 2 ? 6 : 8;
            NotifyPlace = config.Bind("Notification Style", "Position", oldPlace, new ConfigDescription(
                "Where notifications appear: 0 top left, 1 top, 2 top right, 3 left, 4 center, 5 right, 6 bottom left, 7 bottom, 8 bottom right",
                new AcceptableValueRange<int>(0, 8)));
            NotifyHand = config.Bind("Notification Style", "On Hand", 0, new ConfigDescription(
                "VR: show notifications above a hand instead of in front of you. 0 off, 1 pointer hand (the one that doesn't open the menu), 2 left, 3 right",
                new AcceptableValueRange<int>(0, 3)));
            NotifyLook = config.Bind("Notification Style", "Look", 0, new ConfigDescription(
                "0 Card, 1 Compact (one line), 2 Minimal (accent bar), 3 Glass", new AcceptableValueRange<int>(0, 3)));
            NotifyAccent = config.Bind("Notification Style", "Accent Color", string.Empty, "Hex like #7C5CFF. Empty = the menu accent");
            NotifyBackground = config.Bind("Notification Style", "Background Color", string.Empty, "Hex like #15161C. Empty = the menu theme");
            NotifyOpacity = config.Bind("Notification Style", "Opacity", 0.94f, new ConfigDescription("How solid the card is", new AcceptableValueRange<float>(0.3f, 1f)));
            NotifySize = config.Bind("Notification Style", "Size", 1, new ConfigDescription("0 Small, 1 Medium, 2 Large", new AcceptableValueRange<int>(0, 2)));
            NotifyDuration = config.Bind("Notification Style", "Duration", 4.5f, new ConfigDescription("Seconds a notification stays", new AcceptableValueRange<float>(1.5f, 12f)));
            NotifyMax = config.Bind("Notification Style", "Max Shown", 4, new ConfigDescription("How many show at once", new AcceptableValueRange<int>(1, 8)));
            NotifyIcon = config.Bind("Notification Style", "Icon", true, "Show the round accent icon");
            NotifyTimer = config.Bind("Notification Style", "Timer Bar", true, "A thin line showing how long it stays");
            NotifyAnimation = config.Bind("Notification Style", "Animation", 0, new ConfigDescription("0 Slide, 1 Fade, 2 Pop", new AcceptableValueRange<int>(0, 2)));
            ImGuiHudLook = config.Bind("Dear ImGui", "HUD Look", 0, new ConfigDescription("0 Card, 1 Glass, 2 Minimal (text only), 3 Primordial", new AcceptableValueRange<int>(0, 3)));
            ImGuiHudOpacity = config.Bind("Dear ImGui", "HUD Opacity", 1f, new ConfigDescription("Background strength of every HUD", new AcceptableValueRange<float>(0.1f, 1f)));
            ImGuiHudRounding = config.Bind("Dear ImGui", "HUD Rounding", 8f, new ConfigDescription("HUD corner rounding", new AcceptableValueRange<float>(0f, 16f)));
            ImGuiHudAccent = config.Bind("Dear ImGui", "HUD Accent", string.Empty, "Hex like #7C5CFF for every HUD. Empty = each HUD's own color");

            LastPageTag = config.Bind(
                "Session",
                "Last Page Tag",
                string.Empty,
                "Internal: tag of the tab that was open when the menu closed.");

            LastPageTitle = config.Bind(
                "Session",
                "Last Page Title",
                string.Empty,
                "Internal: title of the tab that was open when the menu closed.");

            CollapsedSections = config.Bind(
                "Session",
                "Collapsed Sections",
                string.Empty,
                "Internal: section headers folded with their arrow, separated by '|'.");

            LimitOutgoing = config.Bind("Safety", "Limit Outgoing Events", true,
                "Cap how many network events your game sends per second (stops a mod bug from flooding the room)");
            MaxOutgoingPerSecond = config.Bind("Safety", "Max Outgoing Events Per Second", 500,
                new ConfigDescription("Events per second before the limiter holds the rest back", new AcceptableValueRange<int>(100, 2000)));
            BlockAnalytics = config.Bind("Safety", "Block Analytics", true,
                "Do not send the game's usage analytics (telemetry). Gameplay, login and purchases are unaffected");

            CrashProtection = config.Bind(
                "Safety",
                "Crash Protection",
                true,
                "Drop malformed network messages used by crasher mods (oversized RPCs, giant strings/arrays). Leave on.");

            ModdedProtection = config.Bind(
                "Safety",
                "Modded Protection",
                false,
                "Off: every mod works in public, private and modded lobbies. " +
                "On: movement, flight, teleport, gun, network and ESP mods only run in modded lobbies " +
                "(or when not in a room) and pause in public and private ones.");

            VerboseLogging = config.Bind(
                "Debug",
                "Verbose Logging",
                false,
                "Master switch for all Plugin.Log output. When off, no Plugin.Log messages print.");
            NonsenseLogger.Enabled = VerboseLogging.Value;

            DebugConsoleEnabled = config.Bind(
                "Debug",
                "Debug Console Tab",
                true,
                "Show the in-menu log console tab.");

            DebugConsolePlacement = config.Bind(
                "Debug",
                "Console Section",
                "Debug",
                "Sidebar section the Debug Console tab appears in: Main, Fun, Movement, Visual, Cosmetics, Tools, Debug, System.");

                SteadyAim.Bind(config);
            }
            finally
            {
                // Keep instant writes off: every slider drag / window move used to
                // rewrite the whole .cfg on the spot, which froze the game for a
                // moment. Changes are batched by Auto Save (and saved on quit).
                config.SaveOnConfigSet = false;
                try { config.Save(); } catch { }
                IsDirty = false;
            }
        }

        public void ResetDefaults()
        {
            ThemePreset.Value = "Default";
            ThemeAuto.Value = false;
            CustomPalette.Value = string.Empty;
            GunAccentIndex.Value = 0;
            UiMode.Value = 0;
            MenuStyle.Value = 0;
            FatefulSize.Value = 0.9f;
            FatefulPointer.Value = 1;
            FatefulAccent.Value = 0;
            HandheldAttach.Value = 0;
            HoldMenu.Value = false;
            HandheldAura.Value = true;
            BigSliders.Value = true;
            SubTabStyle.Value = 0;
            SubTabShowIcons.Value = true;
            SubTabLineUseAccent.Value = true;
            SubTabLineColor.Value = "#FF6B6B";
            RgbAccentEnabled.Value = false;
            RgbAccentSpeed.Value = 0.35f;
            RgbTargetMode.Value = 0;
            WindowSurfaceStyle.Value = 0;
            WindowSolidness.Value = 0.55f;
            BackgroundImagePath.Value = string.Empty;
            BackgroundImageOpacity.Value = 0.82f;
            WindowPanelOpacity.Value = 0.78f;
            DimTopBar.Value = true;
            DimSidebar.Value = true;
            Scale.Value = 1f;
            Distance.Value = 0.7f;
            FollowHead.Value = false;
            Animations.Value = true;
            HandLinkBlock.Value = true;
            JoystickFly.Value = false;
            FlySpeed.Value = 6.5f;
            FlyVerticalSpeed.Value = 4.5f;
            FlyAcceleration.Value = 8f;
            FlyDeadzone.Value = 0.18f;
            FlyDirection.Value = 0;
            FlyInvertVertical.Value = true;
            FlyInvertForward.Value = false;
            FlyInvertStrafe.Value = false;
            FlyForwardHorizontal.Value = false;
            FlyStickLayout.Value = 0;
            Acrobatics.Value = false;
            AcrobaticsSmoothing.Value = 5f;
            Noclip.Value = false;
            HudEnabled.Value = true;
            HudModName.Value = true;
            HudPlayerName.Value = true;
            HudFps.Value = true;
            HudArrayList.Value = true;
            GunEnabled.Value = true;
            GunSticky.Value = true;
            GunShowMarker.Value = true;
            GunModule.Value = 0;
            GunActive.Value = true;
            GunRequireGrip.Value = true;
            GunGripHand.Value = 0;
            GunBeamHand.Value = 2;
            GunPcGrip.Value = 0;
            GunPcGripKey.Value = "LeftAlt";
            GunBeamEnabled.Value = true;
            GunUseThemeColor.Value = true;
            GunBeamColor.Value = "#4DB2FF";
            GunBeamWidth.Value = 0.006f;
            GunRingColor.Value = "#4DB2FF";
            GunRingSize.Value = 0.38f;
            GunMaxDistance.Value = 300f;
            MenuHeight.Value = 1.25f;
            MenuRaiseAbove.Value = 1.8f;
            MenuReanchorDistance.Value = 100f;
            EspEnabled.Value = false;
            EspNames.Value = true;
            EspTracers.Value = false;
            EspSkeleton.Value = false;
            EspSkeletonFingers.Value = true;
            EspChams.Value = false;
            EspMarker.Value = false;
            EspMatchPlayerColor.Value = true;
            EspShowDistance.Value = true;
            EspTracerOrigin.Value = 0;
            EspBoxStyle.Value = 0;
            EspLineWidth.Value = 1f;
            EspFilterMode.Value = 0;
            EspInfectedColor.Value = true;
            EspShowInfectedTag.Value = true;
            EspCosmeticTags.Value = false;
            CosmeticNotifications.Value = false;
            EspColorIndex.Value = 0;
            EspRange.Value = 30f;
            HandTapIndicator.Value = true;
            CosmeticCheck.Value = true;
            MenuHand.Value = 0;
            MenuOpenMode.Value = 0;
            MenuKey.Value = "F1";
            MenuButton.Value = "None";
            AcrobaticsKey.Value = "Delete";
            AcrobaticsButton.Value = "RightStick";
            DoublePressWindow.Value = 0.3f;
            NotifyJoins.Value = true;
            NotifyLeaves.Value = true;
            NotifyMaster.Value = true;
            NotifyMasterChanges.Value = true;
            NotifyRoom.Value = true;
            NotifyModder.Value = false;
            NotificationPosition.Value = 0;
            LastPageTag.Value = string.Empty;
            LastPageTitle.Value = string.Empty;
            VerboseLogging.Value = false;
            NonsenseLogger.Enabled = false;
            DebugConsoleEnabled.Value = true;
            DebugConsolePlacement.Value = "Debug";
            AutoSave.Value = true;
            AutoSaveInterval.Value = 10f;
            IsDirty = true;
        }
    }
}
