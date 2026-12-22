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

        private static readonly Regex Names = new Regex(@"^((?:Menu Name|Title) = )Cascade(?=\r?$)", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        private static readonly Regex Tags = new Regex(@"^([^#\r\n][^=\r\n]* = )cascade\.", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        private static readonly Regex HudIds = new Regex(@"^Cascade", RegexOptions.Multiline | RegexOptions.CultureInvariant);

        /// <summary>Copies what is there. True when the main settings file was copied (reload it).</summary>
        internal static bool Run(string newConfigFile)
        {
            string root = Paths.ConfigPath;
            if (string.IsNullOrEmpty(root)) return false;
            Try("folder", () => CopyFolder(Path.Combine(root, "CascadeMenu"), Path.Combine(root, "NonsenseMenu")));
            Try("known mods", () => CopyText(Path.Combine(root, "CascadeMenu_KnownMods.json"), Path.Combine(root, "NonsenseMenu_KnownMods.json"), null));
            Try("HUD layout", () => CopyText(Path.Combine(root, "CascadeMenu.HudLayout.txt"), Path.Combine(root, "NonsenseMenu.HudLayout.txt"), t => HudIds.Replace(t, "Nonsense")));
            bool copied = false;
            Try("settings", () => copied = CopyText(Path.Combine(root, OldGuid + ".cfg"), newConfigFile, Config));
            return copied;
        }

        /// <summary>Old default names and page tags in a settings file → the new ones. Names you chose stay.</summary>
        internal static string Config(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return Tags.Replace(Names.Replace(text, "${1}Nonsense"), "${1}nonsense.");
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
