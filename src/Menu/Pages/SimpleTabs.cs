using System;
using System.Collections.Generic;
using CascadeMenu.UI;

namespace CascadeMenu.Menu
{
    /// <summary>
    /// Simple tabs (Settings → Appearance → Simple tabs, on by default): every
    /// menu style shows the same 7 main tabs — Movement, Visual, Fun, Client,
    /// Room, Player, Settings — and the old pages become sub-tabs inside them.
    /// The old pages stay in the list (hidden) so links to them keep working.
    /// </summary>
    internal static class SimpleTabs
    {
        internal sealed class Tab
        {
            public string Name;
            public string Subtitle;
            public CascadeIcon Icon;
            /// <summary>Old page titles that become this tab's sub-tabs, in order.</summary>
            public string[] Pages;
            /// <summary>Mod categories shown on this tab (handheld and Wave menus).</summary>
            public string[] Categories;
        }

        internal static readonly Tab[] Tabs =
        {
            new Tab
            {
                Name = "Movement", Subtitle = "Movement and flight", Icon = CascadeIcon.Sliders,
                Pages = new[] { "Movement & Flight", "Movement", "Flight" },
                Categories = new[] { "Movement", "Flight" }
            },
            new Tab
            {
                Name = "Visual", Subtitle = "ESP, overlays, world and shaders", Icon = CascadeIcon.Eye,
                Pages = new[] { "Visual", "World", "Overlays" },
                Categories = new[] { "Visual", "Overlays", "World" }
            },
            new Tab
            {
                Name = "Fun", Subtitle = "Toys, games and props", Icon = CascadeIcon.Sparkle,
                Pages = new[] { "Fun", "Snake", "PropForge", "Events" },
                Categories = new[] { "Fun", "Snake", "Events" }
            },
            new Tab
            {
                Name = "Client", Subtitle = "Tools, performance and the PC side", Icon = CascadeIcon.Wrench,
                Pages = new[] { "Tools", "Desktop", "Performance", "GunLib", "Utilities", EnabledModsPage.Title, "Profiler", "Debug Console" },
                Categories = new[] { "Tools", "Desktop", "Performance" }
            },
            new Tab
            {
                Name = "Room", Subtitle = "The room and its players", Icon = CascadeIcon.Person,
                Pages = new[] { "Player List" },
                Categories = new string[0]
            },
            new Tab
            {
                Name = "Player", Subtitle = "You, your game and your cosmetics", Icon = CascadeIcon.Gamepad,
                Pages = new[] { "Player", "Game", "Cosmetics", "Shop", "New Cosmetics" },
                Categories = new[] { "Player", "Game" }
            },
            new Tab
            {
                Name = "Settings", Subtitle = "Menu settings, themes and more", Icon = CascadeIcon.Gear,
                Pages = new[] { "Settings", "Home", "Themes", "Notifications", "About", "Controls" },
                Categories = new string[0]
            },
            new Tab
            {
                Name = "Mothership", Subtitle = "Gorilla Tag's own account backend", Icon = CascadeIcon.Cube,
                Pages = new[] { "Mothership" },
                Categories = new string[0]
            },
        };

        /// <summary>The tab (by index) a mod category belongs to; leftovers go to Fun. -1 = never shown.</summary>
        internal static int TabOfCategory(string category)
        {
            if (string.Equals(category, "PhotonBots", StringComparison.OrdinalIgnoreCase)) return -1;
            for (int t = 0; t < Tabs.Length; t++)
            {
                foreach (string c in Tabs[t].Categories)
                {
                    if (string.Equals(c, category, StringComparison.OrdinalIgnoreCase)) return t;
                }
            }
            return 2;
        }

        /// <summary>Rebuilds the sidebar as the 7 tabs. Pages that fit nowhere go under Fun.</summary>
        internal static void Apply(List<CascadePage> pages)
        {
            var used = new HashSet<CascadePage>();
            var merged = new List<CascadePage>();
            for (int t = 0; t < Tabs.Length; t++)
            {
                var sources = new List<CascadePage>();
                foreach (string title in Tabs[t].Pages)
                {
                    CascadePage source = pages.Find(p => !used.Contains(p) && !p.HiddenFromSidebar &&
                                                         string.Equals(p.Title, title, StringComparison.OrdinalIgnoreCase));
                    if (source == null) continue;
                    sources.Add(source);
                    used.Add(source);
                }
                if (t == 2)
                {
                    // Leftovers (new mod categories, ...) land in Fun.
                    foreach (CascadePage page in pages)
                    {
                        if (used.Contains(page) || page.HiddenFromSidebar || Claimed(page.Title)) continue;
                        sources.Add(page);
                        used.Add(page);
                    }
                }
                if (sources.Count == 1 && t == 4)
                {
                    // The live player list stays itself (it refreshes by its tag), just renamed.
                    sources[0].Title = Tabs[t].Name;
                    used.Remove(sources[0]);
                    pages.Remove(sources[0]);
                    merged.Add(sources[0]);
                    continue;
                }
                merged.Add(Merge(Tabs[t], sources));
            }

            foreach (CascadePage page in used) page.HiddenFromSidebar = true;
            pages.InsertRange(0, merged);
        }

        private static bool Claimed(string title)
        {
            foreach (Tab tab in Tabs)
            {
                foreach (string name in tab.Pages)
                {
                    if (string.Equals(name, title, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            return false;
        }

        /// <summary>One main tab: each old page becomes a sub-tab (its cards stay together under it).</summary>
        private static CascadePage Merge(Tab tab, List<CascadePage> sources)
        {
            var page = new CascadePage(tab.Name, tab.Subtitle, tab.Icon) { Tag = "cascade.tab." + tab.Name.ToLowerInvariant() };
            bool many = sources.Count > 1;
            foreach (CascadePage source in sources)
            {
                foreach (CascadeSection section in source.Sections)
                {
                    var copy = new CascadeSection(section.Title, section.Description);
                    copy.Rows.AddRange(section.Rows);
                    // Several old pages: one sub-tab each. One page: keep its own sub-tabs.
                    copy.Tab = many ? source.Title : section.Tab;
                    page.Sections.Add(copy);
                }
            }
            if (page.Sections.Count == 0) page.Section("Empty").Label("Nothing here", "No pages for this tab yet", "-");
            return page;
        }
    }
}
