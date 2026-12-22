using System;
using System.IO;

namespace NonsenseMenu
{
    internal static class PluginInfo
    {
        public const string GUID = "com.nonsenseui.gorillatag";
        public const string NAME = "Nonsense Menu";

        /// <summary>
        /// The version BepInEx, the menu, the HUD and the About page show. It is
        /// made by the build (NonsenseVersion in NonsenseMenu.csproj): version.txt
        /// gives MAJOR.MINOR and the last number goes up with every commit (and
        /// while there are uncommitted changes), so it changes by itself.
        /// </summary>
        public const string VERSION = BuildVersion.Value;

        /// <summary>"v1.4.0", for headers and labels.</summary>
        public const string DisplayVersion = "v" + VERSION;

        /// <summary>What changed in this version, shown on the About page.</summary>
        public static readonly string[] Changes =
        {
            "Setup guide (Settings → Appearance → Setup guide): moving pictures of every menu, Dear ImGui in Simple mode or any skin, on your hand or in the world, notifications on your hand or fixed, then it gets everything ready",
            "Hold in hand for the macOS window, Flow and Sketch (VR)",
            "Ban warning on everything that sets a custom property: Custom Property and Publish to room need a second press, and Gorilla Legs sharing warns you",
            "New name: the menu is now called Nonsense. Your settings, profiles, backgrounds and sounds are copied over by themselves the first time it starts",
            "New menu style: Onyx, a clean desktop-client window (dark or light): sidebar sections and a profile card, config and config-group dropdowns, search with suggested keywords from what you use most, every sub-tab as a card with switches, slider tracks, dropdowns, colour pickers and ⋯ for a mod's settings",
            "Onyx Inventory: wear any cosmetic on yourself (only you see it) with a live preview gorilla you can spin, Unlock all, Take everything off, and change your colour with a picker or 0-9 sliders",
            "Onyx Configs: create, save, load, rename, duplicate, delete, groups (Main, Competitive...) and share codes you copy and import. Onyx Menu settings: raycast / cursor / touch pointer, float on hand / wrist / world panel, size and height with a ghost preview, render quality, auto hide, haptics, scale and fade animations, anchor hand",
            "New menu style: Synapse, held like the classic templates. Hold the menu button and it sits on your hand, let go and it drops away; touch buttons with your other finger. Disconnect / Return / search on top, big rounded rows with stars to pin favorites, < > on values, page arrows, six themes, a floating keyboard for search",
            "Shaders: diffuse lighting (sun + sky shading), area lights (place glowing panels; lamps as soft round lights), subsurface scattering (soft gorillas, light through hands and ears) and a Global illumination switch",
            "On-screen keyboard in every style: text boxes (menu name, room code...) open keys right in the menu you use, with Shift, symbols, Done and Cancel; Sketch gets Search; Flow's search keys show on PC too",
            "Steady Aim for shaky hands (Settings → Steady Aim): steadier laser, aim holds still while you pull the trigger, buttons stay lit until you clearly move off them, double press guard, one-switch Shaky hands mode",
            "Real dropdowns: Menu style and other choices open as one big list you tap once instead of stepping with < >",
            "Tidier tabs: sub-tabs no longer repeat their tab's name (Visual › ESP & Looks / HUDs, Player › You, Fun › Toys, Tools › Build & Inspect, Guns › All Guns / Gun Look & Aim); all safety switches together; Guns split into player and world guns",
            "Search and a Menu style list in every style: find any mod from anywhere, switch looks in one click (Ctrl+F or / on PC, on-screen keys in VR)",
            "New Guns tab: every gun mod and GunLib's settings in one place",
            "Flow: gear button on mods with settings opens them inside Flow; right-click adds Search and Menu style",
            "Click GUI, Aura, Orbit and Template: Hold In Hand and Touch To Press options, Disconnect button, search and style buttons in the header",
            "Notifications: one look everywhere. On PC they are drawn on the screen so you always see them; in VR they float in front of you over walls (or sit on your hand)",
            "Bundle Spawner: spawn models from your own asset bundles at your hand, in front, behind or where you point; real physics, map collisions, climbable, grab and throw",
            "New menu style: Template, the classic hand-held menu (italic title with page number, eight long buttons, side page arrows, - / + value buttons, six colour themes, rainbow)",
            "Wrist Menu: a watch on your wrist that opens when you look at it, with time, room, your starred mods, the scoreboard and music controls",
            "Gorilla Legs: your arms are drawn as legs (based on GorillaLegs by PurpleMoonieee); others running it can see yours if you allow it",
            "Performance Preset: Lite, Normal or Aggressive FPS boost in one switch, put back exactly when turned off",
            "Quest & Server Pop-ups: a notification when you finish a quest or the game posts an announcement",
            "Menu name: call the menu anything you like (Settings > Appearance > Menu name); every menu, HUD, watermark and notification shows it",
            "Menu font now changes every menu style, HUD, notification and pop-up, Dear ImGui included",
            "Version numbers update by themselves: 1.4.0, then 1.4.1, 1.4.2 ... with every update",
            "New menu styles: Click GUI (every tab a column side by side), Aura (gradient pill rows, icon rail, settings card) and Orbit (cards that curve around you in VR, with a dock and clock)",
            "Right-click menu on PC in almost every menu: turn on/off, settings, bind a key, copy name, next/previous value, back, recenter, close",
            "HUD Editor: move and resize any HUD with the mouse or the VR laser; spots are saved",
            "Error Log: newest errors and warnings, filters, Copy for bug report, optional pop-up for new errors",
            "Notifications can pop up on your pointer hand in VR",
            "Chams looks from Nonsense's shader bundle: Reflect (chrome), Glass, Fresnel glow, Hologram and Wireframe",
            "Frosted Glass UI: real blurred glass behind menu panels and HUDs",
            "Tidier menu: 9 main tabs (Tools now holds Mothership and Experimental), new mods grouped, long settings pages fold under More settings",
            "Controller support: auto-detects Xbox, PlayStation and Nintendo pads, console-style highlight in menus, HUD options, double-tap jump to fly",
            "VR simulation, VR input remap, WASD that moves where you look, and Hand Touch in first person",
            "Mute Hand Taps works again with the game's newer tap sounds: mute or turn down everyone's, other players' or only your own taps",
            "Fixes: chams no longer spam _MouthMap errors (the face is left alone); button clicker, window unlocker, fonts, texture randomizer and WASD drag fixed"
        };

        private static string _buildDate;

        /// <summary>When this DLL was built (its file date), e.g. "22 Nov 2026".</summary>
        public static string BuildDate
        {
            get
            {
                if (_buildDate != null) return _buildDate;
                try
                {
                    string path = typeof(PluginInfo).Assembly.Location;
                    _buildDate = !string.IsNullOrEmpty(path) && File.Exists(path)
                        ? File.GetLastWriteTime(path).ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture)
                        : "unknown";
                }
                catch (Exception)
                {
                    _buildDate = "unknown";
                }
                return _buildDate;
            }
        }
    }
}
