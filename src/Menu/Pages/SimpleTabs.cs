using System;
using System.Collections.Generic;
using NonsenseMenu.UI;
using NonsenseMenu.Mods.Core;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// Simple tabs (Settings → Appearance → Simple tabs, on by default): every
    /// menu style shows the same ten main tabs — Movement, Visual, World,
    /// Player, Room, Fun, Tools, Guns, Enabled, Settings — and the old pages
    /// become sub-tabs inside them (Mothership and Experimental live under Tools).
    /// The old pages stay in the list (hidden) so links to them keep working.
    /// </summary>
    internal static class SimpleTabs
    {
        internal sealed class Tab
        {
            public string Name;
            public string Subtitle;
            public NonsenseIcon Icon;
            /// <summary>Old page titles that become this tab's sub-tabs, in order.</summary>
            public string[] Pages;
            /// <summary>Mod categories shown on this tab (handheld and Wave menus).</summary>
            public string[] Categories;
            /// <summary>One page that stays itself (keeps its tag and live refresh), just renamed.</summary>
            public bool Keep;
            /// <summary>Pairs of (old page title, sub-tab name): pages that share one sub-tab.</summary>
            public string[] Join;
            /// <summary>
            /// Pairs of (old page title, sub-tab name): the sub-tab a page becomes,
            /// renamed so it never repeats the tab's own name ("Visual › Visual").
            /// Sections that name their own sub-tab keep it.
            /// </summary>
            public string[] Rename;
        }

        internal static readonly Tab[] Tabs =
        {
            new Tab
            {
                Name = "Movement", Subtitle = "Movement and flight", Icon = NonsenseIcon.Sliders,
                Pages = new[] { "Movement & Flight", "Movement", "Flight" },
                Categories = new[] { "Movement", "Flight" }
            },
            new Tab
            {
                Name = "Visual", Subtitle = "ESP, camera, filters and overlays", Icon = NonsenseIcon.Eye,
                Pages = new[] { "Visual", "Overlays" },
                Categories = new[] { "Visual", "Overlays" },
                Rename = new[] { "Visual", "ESP & Looks", "Overlays", "HUDs" }
            },
            new Tab
            {
                Name = "World", Subtitle = "Time, fog, shaders, weather and lightning", Icon = NonsenseIcon.Palette,
                Pages = new[] { "World" },
                Categories = new[] { "World" },
                Keep = true
            },
            new Tab
            {
                Name = "Player", Subtitle = "You, your game and your cosmetics", Icon = NonsenseIcon.Gamepad,
                Pages = new[] { "Player", "Game", "Cosmetics", "Shop", "New Cosmetics" },
                Categories = new[] { "Player", "Game" },
                Rename = new[] { "Player", "You" }
            },
            new Tab
            {
                Name = "Room", Subtitle = "The room and its players", Icon = NonsenseIcon.Person,
                Pages = new[] { "Player List" },
                Categories = new string[0],
                Keep = true
            },
            new Tab
            {
                Name = "Fun", Subtitle = "Toys, games and props", Icon = NonsenseIcon.Sparkle,
                Pages = new[] { "Fun", "Snake", "PropForge" },
                Categories = new[] { "Fun", "Snake" },
                Rename = new[] { "Fun", "Toys" }
            },
            new Tab
            {
                Name = "Tools", Subtitle = "Tools, performance, debug, account and experiments", Icon = NonsenseIcon.Wrench,
                Pages = new[] { "Tools", "Performance", "Utilities", "Profiler", "Debug Console", "Mothership", "Experimental" },
                Categories = new[] { "Tools", "Desktop", "Performance", "Experimental" },
                Join = new[] { "Utilities", "Debug", "Profiler", "Debug", "Debug Console", "Debug" },
                Rename = new[] { "Tools", "Build & Inspect" }
            },
            new Tab
            {
                Name = "Guns", Subtitle = "Every gun mod and GunLib's look and aim", Icon = NonsenseIcon.Cursor,
                Pages = new[] { "Guns", "GunLib" },
                Categories = new[] { "Guns" },
                Rename = new[] { "Guns", "All Guns", "GunLib", "Gun Look & Aim" }
            },
            new Tab
            {
                Name = "Enabled", Subtitle = "Every mod that is on right now", Icon = NonsenseIcon.Check,
                Pages = new[] { EnabledModsPage.Title },
                Categories = new string[0],
                Keep = true
            },
            new Tab
            {
                Name = "Settings", Subtitle = "Menu settings, themes and more", Icon = NonsenseIcon.Gear,
                Pages = new[] { "Settings", "Home", "Themes", "Notifications", "About", "Controls" },
                Categories = new string[0]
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
        internal static void Apply(List<NonsensePage> pages)
        {
            var used = new HashSet<NonsensePage>();
            var merged = new List<NonsensePage>();
            for (int t = 0; t < Tabs.Length; t++)
            {
                var sources = new List<NonsensePage>();
                foreach (string title in Tabs[t].Pages)
                {
                    NonsensePage source = pages.Find(p => !used.Contains(p) && !p.HiddenFromSidebar &&
                                                         string.Equals(p.Title, title, StringComparison.OrdinalIgnoreCase));
                    if (source == null) continue;
                    sources.Add(source);
                    used.Add(source);
                }
                if (t == FunTab)
                {
                    // Leftovers (new mod categories, ...) land in Fun.
                    foreach (NonsensePage page in pages)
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

            foreach (NonsensePage page in used) page.HiddenFromSidebar = true;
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
        private static NonsensePage Merge(Tab tab, List<NonsensePage> sources)
        {
            var page = new NonsensePage(tab.Name, tab.Subtitle, tab.Icon) { Tag = "nonsense.tab." + tab.Name.ToLowerInvariant() };
            bool many = sources.Count > 1;
            foreach (NonsensePage source in sources)
            {
                foreach (NonsenseSection section in source.Sections)
                {
                    var copy = new NonsenseSection(section.Title, section.Description);
                    copy.Rows.AddRange(section.Rows);
                    // Several old pages: one sub-tab each. One page: keep its own sub-tabs.
                    // A section that names its own sub-tab keeps it.
                    // Pages joined into one sub-tab (Join) share it.
                    string joined = JoinedTab(tab, source.Title);
                    if (joined != null) copy.Tab = joined;
                    else copy.Tab = many && string.IsNullOrEmpty(section.Tab) ? Pair(tab.Rename, source.Title) ?? source.Title : section.Tab;
                    page.Sections.Add(copy);
                }
            }
            if (page.Sections.Count == 0) page.Section("Empty").Label("Nothing here", "No pages for this tab yet", "-");
            return page;
        }

        private static string JoinedTab(Tab tab, string pageTitle)
        {
            return Pair(tab.Join, pageTitle);
        }

        /// <summary>The value paired with <paramref name="key"/> in a (key, value, key, value...) list, or null.</summary>
        private static string Pair(string[] pairs, string key)
        {
            if (pairs == null) return null;
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                if (string.Equals(pairs[i], key, StringComparison.OrdinalIgnoreCase)) return pairs[i + 1];
            }
            return null;
        }
    }
}
