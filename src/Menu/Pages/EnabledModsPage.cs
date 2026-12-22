using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.UI;
using UnityEngine;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// The "Enabled Mods" tab: everything that is on right now, grouped by
    /// category, with the usual switch on each mod so it can be turned off
    /// from here. It refreshes itself while you look at it.
    /// </summary>
    internal static class EnabledModsPage
    {
        internal const string Tag = "nonsense.enabled";
        internal const string Title = "Enabled Mods";

        private static int _builtVersion = -1;

        internal static NonsensePage Build(NonsenseMenuBehaviour menu)
        {
            var page = new NonsensePage(Title, "Everything that is on right now", NonsenseIcon.Check);
            page.Tag = Tag;
            _builtVersion = ArrayListData.Version;

            // Mods that are on, by category (in the sidebar's order).
            var order = new List<string>();
            var byCategory = new Dictionary<string, List<Mod>>();
            IReadOnlyList<Mod> mods = ModRegistry.DiscoveredMods;
            int count = 0;
            for (int i = 0; i < mods.Count; i++)
            {
                Mod mod = mods[i];
                if (mod == null || !mod.isToggle || !mod.Enabled || !mod.IsActive || mod.Name == "GunLib") continue;
                string category = ArrayListData.CategoryOf(mod);
                List<Mod> list;
                if (!byCategory.TryGetValue(category, out list))
                {
                    list = new List<Mod>();
                    byCategory[category] = list;
                    order.Add(category);
                }
                list.Add(mod);
                count++;
            }

            // Built-in features that are on (ESP, gun, fly...), shown as plain lines.
            var builtIn = new List<ArrayListData.Entry>();
            IReadOnlyList<ArrayListData.Entry> active = ArrayListData.Active;
            for (int i = 0; i < active.Count; i++)
            {
                if (ModRegistry.Find(active[i].Name) == null) builtIn.Add(active[i]);
            }

            int total = count + builtIn.Count;
            page.Section("Summary", total == 0 ? "Nothing is on" : total + (total == 1 ? " thing is on" : " things are on"))
                .Label("Mods on", "Mods switched on and running", count.ToString())
                .Label("Categories", "How many categories have something on", order.Count.ToString())
                .Button("Disable all", "Switch every mod off", "Disable", () =>
                {
                    ModRegistry.DisableAll();
                    menu.ShowToast("Enabled Mods", "Every mod is off.");
                    menu.QueueRebuild();
                }, false)
                .Toggle("ArrayList on screen", "Show this list in the corner of your screen",
                    () => menu.Config != null && menu.Config.ArrayListOn.Value,
                    value => { if (menu.Config != null) menu.Config.ArrayListOn.Value = value; })
                .Toggle("Watermark on screen", "Show Nonsense, version, FPS, ping and time",
                    () => menu.Config != null && menu.Config.WatermarkOn.Value,
                    value => { if (menu.Config != null) menu.Config.WatermarkOn.Value = value; });

            if (total == 0)
            {
                page.Section("Nothing on", "Switch a mod on in any tab and it shows up here")
                    .Label("Empty", "Your enabled mods, grouped by category, appear here", "0");
                return page;
            }

            order.Sort((a, b) => string.Compare(a, b, System.StringComparison.OrdinalIgnoreCase));
            for (int c = 0; c < order.Count; c++)
            {
                List<Mod> list = byCategory[order[c]];
                NonsenseSection section = page.Section(ModRegistry.DisplayName(order[c]), list.Count + " on");
                for (int i = 0; i < list.Count; i++) ModRegistry.AppendModRow(section, menu, list[i]);
            }

            if (builtIn.Count > 0)
            {
                NonsenseSection section = page.Section("Built-in", builtIn.Count + " on (change them on their own tabs)");
                for (int i = 0; i < builtIn.Count; i++) section.Label(builtIn[i].Name, builtIn[i].Category, "on");
            }
            return page;
        }

        /// <summary>While this tab is open, rebuild it when something is switched on or off.</summary>
        internal static void Tick(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            if (menu == null || config == null || config.LastPageTag.Value != Tag) return;
            if (ArrayListData.Version == _builtVersion) return;
            _builtVersion = ArrayListData.Version;
            menu.QueueRebuild();
        }
    }

    /// <summary>How many mods are on in each tab (for the count badges on tabs).</summary>
    internal static class PageStats
    {
        private struct Cached
        {
            public int Count;
            public float Time;
        }

        private static readonly Dictionary<NonsensePage, Cached> Cache = new Dictionary<NonsensePage, Cached>();

        internal static int EnabledCount(NonsensePage page)
        {
            if (page == null || page.Tag as string == EnabledModsPage.Tag) return 0;
            Cached cached;
            if (Cache.TryGetValue(page, out cached) && Time.unscaledTime - cached.Time < 0.5f) return cached.Count;
            if (Cache.Count > 200) Cache.Clear();

            int count = 0;
            for (int s = 0; s < page.Sections.Count; s++)
            {
                List<NonsenseRow> rows = page.Sections[s].Rows;
                for (int r = 0; r < rows.Count; r++)
                {
                    NonsenseModRow mod = rows[r] as NonsenseModRow;
                    if (mod == null || !mod.IsToggle || mod.GetEnabled == null) continue;
                    try { if (mod.GetEnabled()) count++; }
                    catch { }
                }
            }
            Cache[page] = new Cached { Count = count, Time = Time.unscaledTime };
            return count;
        }
    }
}
