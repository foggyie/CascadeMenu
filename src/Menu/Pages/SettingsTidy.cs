using System;
using System.Collections.Generic;
using System.Reflection;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// Makes a mod's settings page shorter and easier to read, in every menu
    /// style: the first few options show, the rest wait behind "More settings"
    /// (remembered per mod), and very long descriptions are cut to their first
    /// sentence. The rows themselves are untouched, so saving works as before.
    /// </summary>
    internal static class SettingsTidy
    {
        /// <summary>Options shown before "More settings".</summary>
        internal const int Shown = 5;
        private const int LongText = 90;

        private static readonly HashSet<string> Expanded = new HashSet<string>();
        private static FieldInfo _subtitle;

        /// <summary>Off in Settings: every option shows, with full descriptions.</summary>
        internal static bool Enabled = true;

        internal static NonsensePage Apply(NonsenseMenuBehaviour menu, Mod mod, NonsensePage page)
        {
            if (!Enabled || page == null || mod == null) return page;
            try
            {
                NonsenseSection options = page.Sections.Find(s => s.Title == "Options");
                if (options == null) return page;
                for (int i = 0; i < options.Rows.Count; i++) Shorten(options.Rows[i]);
                if (options.Rows.Count <= Shown + 1) return page;   // one extra isn't worth a button

                string id = mod.GetType().Name;
                bool open = Expanded.Contains(id);
                int index = page.Sections.IndexOf(options);
                var rest = new List<NonsenseRow>(options.Rows.GetRange(Shown, options.Rows.Count - Shown));
                options.Rows.RemoveRange(Shown, options.Rows.Count - Shown);

                Mod captured = mod;
                if (open)
                {
                    NonsenseSection more = new NonsenseSection("More settings", "Less common options");
                    more.Rows.AddRange(rest);
                    more.Button("Show fewer", "Hide the less common options again", "Fewer",
                        () => { Expanded.Remove(id); Refresh(menu, captured); }, false);
                    page.Sections.Insert(index + 1, more);
                }
                else
                {
                    options.Button("More settings", rest.Count + " more option" + (rest.Count == 1 ? "" : "s"), "Show",
                        () => { Expanded.Add(id); Refresh(menu, captured); }, false);
                }
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Settings tidy: " + e.Message);
            }
            return page;
        }

        private static void Refresh(NonsenseMenuBehaviour menu, Mod mod)
        {
            if (menu == null) return;
            menu.OpenModSettings(mod);   // macOS window and Dear ImGui
            menu.QueueRebuild();         // the other styles re-read their pages
        }

        /// <summary>Cuts a long description to its first sentence (or about 90 characters).</summary>
        internal static string Short(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= LongText) return text;
            int cut = -1;
            foreach (string stop in new[] { ". ", "; ", " (" , ": " })
            {
                int at = text.IndexOf(stop, 24, StringComparison.Ordinal);
                if (at > 0 && at <= LongText && (cut < 0 || at < cut)) cut = at;
            }
            if (cut > 0) return text.Substring(0, cut).TrimEnd(' ', ',', ':', ';') + (text[cut] == '.' ? "." : "");
            int space = text.LastIndexOf(' ', LongText);
            if (space < 40) space = LongText;
            return text.Substring(0, space).TrimEnd(' ', ',', ':', ';') + "…";
        }

        private static void Shorten(NonsenseRow row)
        {
            if (row == null || string.IsNullOrEmpty(row.Subtitle) || row.Subtitle.Length <= LongText) return;
            if (_subtitle == null) _subtitle = typeof(NonsenseRow).GetField("Subtitle", BindingFlags.Instance | BindingFlags.Public);
            if (_subtitle == null) return;
            _subtitle.SetValue(row, Short(row.Subtitle));
        }
    }
}
