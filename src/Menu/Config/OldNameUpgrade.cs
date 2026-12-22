using System;
using System.IO;
using System.Text.RegularExpressions;
using BepInEx;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// This menu used to be called "Cascade". The first start under the new name
    /// copies the old settings, profiles, backgrounds, sounds and HUD layout to
    /// the new file names. The old files are left where they are, and nothing
    /// that already exists under the new name is touched. This is the only place
    /// that still needs the old name.
    /// </summary>
    internal static class OldNameUpgrade
    {
        internal const string OldGuid = "com.cascadeui.gorillatag";
        /// <summary>Share codes made before the rename still import.</summary>
        internal const string OldSharePrefix = "CASCADECFG1:";

        // Settings still on an old default text (menu name, board heading and text, room code...).
        private static readonly Regex Names = new Regex(@"^([^#\r\n][^=\r\n]* = )(Cascade|CASCADE|CascadeMenu|Hello from Cascade|HELLO FROM CASCADE)(?=\r?$)", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        private static readonly Regex Tags = new Regex(@"^([^#\r\n][^=\r\n]* = )cascade\.", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        private static readonly Regex HudIds = new Regex(@"^Cascade", RegexOptions.Multiline | RegexOptions.CultureInvariant);

        /// <summary>Copies what is there. True when the main settings file changed (reload it).</summary>
        internal static bool Run(string newConfigFile)
        {
            string root = Paths.ConfigPath;
            if (string.IsNullOrEmpty(root)) return false;
            Try("folder", () => CopyFolder(Path.Combine(root, "CascadeMenu"), Path.Combine(root, "NonsenseMenu")));
            Try("known mods", () => CopyText(Path.Combine(root, "CascadeMenu_KnownMods.json"), Path.Combine(root, "NonsenseMenu_KnownMods.json"), null));
            Try("HUD layout", () => CopyText(Path.Combine(root, "CascadeMenu.HudLayout.txt"), Path.Combine(root, "NonsenseMenu.HudLayout.txt"), t => HudIds.Replace(t, "Nonsense")));
            bool copied = false;
            Try("settings", () => copied = CopyText(Path.Combine(root, OldGuid + ".cfg"), newConfigFile, Config));
            bool repaired = false;
            Try("saved texts", () => repaired = RepairOnce(root, newConfigFile));
            return copied || repaired;
        }

        /// <summary>
        /// 1.4.11 and 1.4.12 carried some old default texts over unchanged. Fixed
        /// one time only, so typing the old name on purpose later is left alone.
        /// </summary>
        private static bool RepairOnce(string root, string configFile)
        {
            string folder = Path.Combine(root, "NonsenseMenu"), done = Path.Combine(folder, "rename-done.txt");
            if (File.Exists(done)) return false;
            bool changed = File.Exists(configFile) && Rewrite(configFile);
            string profiles = Path.Combine(folder, "Profiles");
            if (Directory.Exists(profiles))
                foreach (string file in Directory.GetFiles(profiles, "*.cfg")) Rewrite(file);
            Directory.CreateDirectory(folder);
            File.WriteAllText(done, "The old menu name was replaced in your saved settings. Keep this file.");
            return changed;
        }

        private static bool Rewrite(string file)
        {
            string text = File.ReadAllText(file), fixedText = Config(text);
            if (fixedText == text) return false;
            File.WriteAllText(file, fixedText);
            return true;
        }

        /// <summary>Old default names and page tags in a settings file → the new ones. Names you chose stay.</summary>
        internal static string Config(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            text = Names.Replace(text, m => m.Groups[1].Value + m.Groups[2].Value.Replace("Cascade", "Nonsense").Replace("CASCADE", "NONSENSE"));
            return Tags.Replace(text, "${1}nonsense.");
        }

        private static bool CopyText(string from, string to, Func<string, string> change)
        {
            if (!File.Exists(from) || File.Exists(to)) return false;
            string text = File.ReadAllText(from);
            File.WriteAllText(to, change != null ? change(text) : text);
            return true;
        }

        private static void CopyFolder(string from, string to)
        {
            if (!Directory.Exists(from) || Directory.Exists(to)) return;
            // Built under another name first, so a copy that was cut short is never taken for a finished one.
            string part = to + ".copying";
            if (Directory.Exists(part)) Directory.Delete(part, true);
            CopyInto(from, part, 0);
            Directory.Move(part, to);
        }

        private static void CopyInto(string from, string to, int depth)
        {
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from))
            {
                string target = Path.Combine(to, Path.GetFileName(file));
                if (file.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase)) CopyText(file, target, Config);
                else File.Copy(file, target, true);
            }
            if (depth > 16) return;
            foreach (string dir in Directory.GetDirectories(from))
                CopyInto(dir, Path.Combine(to, Path.GetFileName(dir)), depth + 1);
        }

        private static void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Always?.LogWarning("Could not carry over the old " + what + ": " + e.Message); }
        }
    }
}
