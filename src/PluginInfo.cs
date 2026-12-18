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
