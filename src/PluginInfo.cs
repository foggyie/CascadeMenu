using System;
using System.IO;

namespace CascadeMenu
{
    internal static class PluginInfo
    {
        public const string GUID = "com.cascadeui.gorillatag";
        public const string NAME = "Cascade Menu";

        /// <summary>
        /// The one place the version lives. BepInEx, the menu, the HUD and the
        /// About page all read it from here; the DLL's file version comes from
        /// &lt;Version&gt; in CascadeMenu.csproj, so keep the two in step.
        /// </summary>
        public const string VERSION = "1.3.0";

        /// <summary>"v1.2.0", for headers and labels.</summary>
        public const string DisplayVersion = "v" + VERSION;

        /// <summary>What changed in this version, shown on the About page.</summary>
        public static readonly string[] Changes =
        {
            "Menu name: call the menu anything you like (Settings > Appearance > Menu name); every menu, HUD, watermark and notification shows it",
            "Menu font now changes every menu style, HUD, notification and pop-up, not just the macOS window",
            "New menu styles: Click GUI (every tab a column side by side), Aura (gradient pill rows, icon rail, settings card) and Orbit (cards that curve around you in VR, with a dock and clock)",
            "Right-click menu on PC in almost every menu: turn on/off, settings, bind a key, copy name, next/previous value, back, recenter, close",
            "HUD Editor: move and resize any HUD with the mouse or the VR laser; spots are saved",
            "Error Log: newest errors and warnings, filters, Copy for bug report, optional pop-up for new errors",
            "Notifications can pop up on your pointer hand in VR",
            "Chams looks from Cascade's shader bundle: Reflect (chrome), Glass, Fresnel glow, Hologram and Wireframe",
            "Frosted Glass UI: real blurred glass behind menu panels and HUDs",
            "Tidier menu: 9 main tabs (Tools now holds Mothership and Experimental), new mods grouped, long settings pages fold under More settings",
            "Controller support: auto-detects Xbox, PlayStation and Nintendo pads, console-style highlight in menus, HUD options, double-tap jump to fly",
            "VR simulation, VR input remap, WASD that moves where you look, and Hand Touch in first person",
            "Fixes: chams no longer spam _MouthMap errors (the face is left alone); button clicker, window unlocker, fonts, texture randomizer and WASD drag fixed",
            "New menu style: Fateful (faithful recreation of Fateful's dark window with logo header, scrolling icon tabs, category pills, fast momentum scrolling, search field, floating window bar and minimised tile; screen on PC, laser world panel in VR)",
            "New menu style: Dear ImGui (built in). Tabs top/left/bottom, round or sharp, custom colors; screen on PC, laser world panel in VR",
            "Updated for the Nov 2026 game update: Snake Hard mode support, AI avoids the new walls",
            "New: Ghost Radar, Snake Wall Breaker, Banana Mail HUD, Mark Mail Read, Catch Assist",
            "Every mod can take a controller bind: any button, trigger, grip, stick click or stick push (up/down/left/right)",
            "Ghost and Invisible, each on a controller button you choose (press, hold or always)",
            "Button checker: clear left/right button names, refuses binds that open the menu, flags shared ones",
            "Speedrun Ghost: race a glowing replay of your best run, with a live timer HUD",
            "Checkpoint: hold to save a spot, tap to warp back, with a light-beam marker",
            "Pulse Radar: sonar wave that lights up players through walls",
            "Air Time and G-Force HUDs, plus a Ghost Status HUD",
            "Walk Sim climbing, standing stance and planted hand steps",
            "Overlays stack without overlapping; Modded Protection is one switch"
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
