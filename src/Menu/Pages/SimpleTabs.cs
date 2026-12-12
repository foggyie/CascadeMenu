using System;
using System.Collections.Generic;
using CascadeMenu.UI;
using CascadeMenu.Mods.Core;

namespace CascadeMenu.Menu
{
    /// <summary>
    /// Simple tabs (Settings → Appearance → Simple tabs, on by default): every
    /// menu style shows the same main tabs — Movement, Visual, World, Fun, Client,
    /// Room, Enabled, Player, Settings, Mothership, Experimental — and the old pages become sub-tabs inside them.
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
            /// <summary>One page that stays itself (keeps its tag and live refresh), just renamed.</summary>
            public bool Keep;
            /// <summary>Pairs of (old page title, sub-tab name): pages that share one sub-tab.</summary>
            public string[] Join;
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
                Name = "Visual", Subtitle = "ESP, camera, filters and overlays", Icon = CascadeIcon.Eye,
                Pages = new[] { "Visual", "Overlays" },
                Categories = new[] { "Visual", "Overlays" }
            },
            new Tab
            {
                Name = "World", Subtitle = "Time, fog, shaders, weather and lightning", Icon = CascadeIcon.Palette,
                Pages = new[] { "World" },
                Categories = new[] { "World" },
                Keep = true
            },
            new Tab
            {
                Name = "Fun", Subtitle = "Toys, games and props", Icon = CascadeIcon.Sparkle,
                Pages = new[] { "Fun", "Snake", "PropForge" },
                Categories = new[] { "Fun", "Snake" }
            },
            new Tab
            {
                Name = "Client", Subtitle = "Tools, performance and the PC side", Icon = CascadeIcon.Wrench,
                Pages = new[] { "Tools", "Performance", "GunLib", "Utilities", "Profiler", "Debug Console" },
                Categories = new[] { "Tools", "Desktop", "Performance" },
                Join = new[] { "Utilities", "Debug", "Profiler", "Debug", "Debug Console", "Debug" }
            },
            new Tab
            {
                Name = "Room", Subtitle = "The room and its players", Icon = CascadeIcon.Person,
                Pages = new[] { "Player List" },
                Categories = new string[0],
                Keep = true
            },
            new Tab
            {
                Name = "Enabled", Subtitle = "Every mod that is on right now", Icon = CascadeIcon.Check,
                Pages = new[] { EnabledModsPage.Title },
                Categories = new string[0],
                Keep = true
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
            new Tab
            {
                Name = "Experimental", Subtitle = "Odd experiments (private lobbies only)", Icon = CascadeIcon.Bolt,
                Pages = new[] { "Experimental" },
                Categories = new[] { "Experimental" }
            },
        };

        /// <summary>The main tab names in order, shared by every menu style.</summary>
        internal static string[] TabNames()
        {
            var names = new string[Tabs.Length];
            for (int i = 0; i < Tabs.Length; i++) names[i] = Tabs[i].Name;
            return names;
        }

        /// <summary>
        /// The sub-tab names of one main tab, in display order, the same on every
        /// menu style. These are the mod categories this tab holds that have at
        /// least one mod right now (Room, Settings and Mothership have none).
        /// </summary>
        internal static List<string> SubTabNames(int tabIndex)
        {
            var list = new List<string>();
            if (tabIndex < 0 || tabIndex >= Tabs.Length) return list;
            foreach (string category in Tabs[tabIndex].Categories)
            {
                if (!list.Contains(category) && ModRegistry.CountIn(category) > 0) list.Add(category);
            }
            // Any discovered category that maps here but was not listed above.
            foreach (string category in ModRegistry.Categories())
            {
                if (list.Contains(category) || TabOfCategory(category) != tabIndex) continue;
                if (ModRegistry.CountIn(category) > 0) list.Add(category);
            }
            return list;
        }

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
            return FunTab;
        }

        /// <summary>Where leftovers go (the Fun tab).</summary>
        private static int FunTab
        {
            get
            {
                for (int t = 0; t < Tabs.Length; t++)
                    if (Tabs[t].Name == "Fun") return t;
                return 0;
            }
        }

        /// <summary>Rebuilds the sidebar as the main tabs. Pages that fit nowhere go under Fun.</summary>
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
                if (t == FunTab)
                {
                    // Leftovers (new mod categories, ...) land in Fun.
                    foreach (CascadePage page in pages)
                    {
                        if (used.Contains(page) || page.HiddenFromSidebar || Claimed(page.Title)) continue;
                        sources.Add(page);
                        used.Add(page);
                    }
                }
                if (sources.Count == 1 && Tabs[t].Keep)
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
                    // A section that names its own sub-tab keeps it.
                    // Pages joined into one sub-tab (Join) share it.
                    string joined = JoinedTab(tab, source.Title);
                    if (joined != null) copy.Tab = joined;
                    else copy.Tab = many && string.IsNullOrEmpty(section.Tab) ? source.Title : section.Tab;
                    page.Sections.Add(copy);
                }
            }
            if (page.Sections.Count == 0) page.Section("Empty").Label("Nothing here", "No pages for this tab yet", "-");
            return page;
        }

        private static string JoinedTab(Tab tab, string pageTitle)
        {
            if (tab.Join == null) return null;
            for (int i = 0; i + 1 < tab.Join.Length; i += 2)
            {
                if (string.Equals(tab.Join[i], pageTitle, StringComparison.OrdinalIgnoreCase)) return tab.Join[i + 1];
            }
            return null;
        }
    }
}
