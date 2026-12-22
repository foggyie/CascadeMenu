using System;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using UnityEngine;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// The name the menu shows (Settings → Appearance → Menu name). Every text
    /// on screen that says "Nonsense" shows this name instead: the menus, HUDs,
    /// watermark, notifications and Dear ImGui. Text set through TextMeshPro is
    /// renamed by <see cref="NonsenseMenu.Patches.MenuBrandTextPatch"/>, so no
    /// string needs changing at its source.
    /// </summary>
    internal static class MenuBrand
    {
        internal const string Default = "Nonsense";
        private const int MaxLength = 24;

        private static readonly Regex Word = new Regex(@"\bNonsense\b", RegexOptions.CultureInvariant);
        private static ConfigEntry<string> _entry;
        private static string _name = Default;

        /// <summary>The name in use (never empty).</summary>
        internal static string Name { get { return _name; } }

        /// <summary>A name other than Nonsense is set (texts get renamed).</summary>
        internal static bool Custom { get; private set; }

        /// <summary>Goes up on every rename (existing texts are updated then).</summary>
        internal static int Version { get; private set; }

        /// <summary>The name before the last rename (to find it in existing texts).</summary>
        internal static string Previous { get; private set; } = Default;

        internal static void Load(ConfigEntry<string> entry)
        {
            _entry = entry;
            if (entry != null) Apply(entry.Value, false);
        }

        /// <summary>Sets a new name (empty = back to Nonsense) and saves it.</summary>
        internal static void Set(string name)
        {
            Apply(name, true);
        }

        private static void Apply(string name, bool save)
        {
            string clean = Sanitize(name);
            if (clean == _name) return;
            Previous = _name;
            _name = clean;
            Custom = !string.Equals(clean, Default, StringComparison.Ordinal);
            Version++;
            if (save && _entry != null)
            {
                _entry.Value = clean == Default ? Default : clean;
                try { _entry.ConfigFile.Save(); } catch { }
            }
        }

        /// <summary>No rich-text tags or line breaks, at most 24 characters.</summary>
        internal static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name)) return Default;
            var sb = new System.Text.StringBuilder(name.Length);
            foreach (char c in name)
            {
                if (c == '<' || c == '>' || c == '\n' || c == '\r' || c == '\t' || c == '#') continue;
                sb.Append(c);
            }
            string s = sb.ToString().Trim();
            if (s.Length > MaxLength) s = s.Substring(0, MaxLength).Trim();
            return s.Length == 0 ? Default : s;
        }

        /// <summary>"Nonsense" → the chosen name (whole word only; "NonsenseMenu" stays).</summary>
        internal static string Rename(string text)
        {
            if (!Custom || string.IsNullOrEmpty(text) || text.IndexOf(Default, StringComparison.Ordinal) < 0) return text;
            // A name that itself contains "Nonsense" (e.g. "Nonsense X"): don't rename twice.
            if (_name.IndexOf(Default, StringComparison.Ordinal) >= 0 && text.IndexOf(_name, StringComparison.Ordinal) >= 0) return text;
            try
            {
                if (_name.EndsWith("Menu", StringComparison.OrdinalIgnoreCase))
                    text = text.Replace("Nonsense Menu", _name);
                return Word.Replace(text, _name.Replace("$", "$$"));
            }
            catch (Exception) { return text; }
        }

        /// <summary>Swaps an old name for the current one in text that was already renamed.</summary>
        internal static string Swap(string text, string from)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(from) || from == _name) return text;
            if (text.IndexOf(from, StringComparison.Ordinal) < 0) return text;
            if (text.IndexOf(_name, StringComparison.Ordinal) >= 0 && _name.IndexOf(from, StringComparison.Ordinal) >= 0) return text;
            try
            {
                return Regex.Replace(text, @"(?<![\w])" + Regex.Escape(from) + @"(?![\w])", _name.Replace("$", "$$"));
            }
            catch (Exception) { return text; }
        }

        /// <summary>Text that belongs to this mod (not the game's own UI or players' names).</summary>
        internal static bool IsOurs(Transform t)
        {
            if (t == null) return false;
            Transform root = t.root;
            if (Plugin.Root != null && root == Plugin.Root.transform) return true;
            string n = root.name;
            return n != null && n.StartsWith(Default, StringComparison.Ordinal);
        }
    }
}
