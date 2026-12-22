using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx.Configuration;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.UI;
using GorillaNetworking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    internal sealed partial class OnyxMenu
    {
        // -----------------------------------------------------------------
        // Line builders (for this menu's own pages)
        // -----------------------------------------------------------------
        private static PageLine Choice(string label, string[] options, Func<int> get, Action<int> set)
        {
            int count = options.Length;
            Func<int> index = () => Mathf.Clamp(get(), 0, count - 1);
            Action<int> pick = i => set(((i % count) + count) % count);
            return new PageLine
            {
                Label = label, Kind = LineKind.Value, Options = options, Selected = index, Choose = i => pick(i),
                Value = () => options[index()], Dec = () => pick(index() - 1), Inc = () => pick(index() + 1), Click = () => pick(index() + 1)
            };
        }

        private static PageLine Switch(string label, Func<bool> get, Action<bool> set)
        {
            return new PageLine { Label = label, Kind = LineKind.Off, IsOn = get, Click = () => set(!get()) };
        }

        private static PageLine Switch(string label, ConfigEntry<bool> entry)
        {
            return Switch(label, () => entry != null && entry.Value, v => { if (entry != null) entry.Value = v; });
        }

        private static PageLine Slider(string label, float min, float max, Func<float> get, Action<float> set, Func<float, string> format, bool whole = false)
        {
            return new PageLine
            {
                Label = label, Kind = LineKind.Value, SliderGet = get, SliderSet = set, Min = min, Max = max, Whole = whole,
                Value = () => format(get()),
                Dec = () => set(Mathf.Clamp(get() - (max - min) / 20f, min, max)),
                Inc = () => set(Mathf.Clamp(get() + (max - min) / 20f, min, max))
            };
        }

        private static PageLine Act(string label, string value, Action click)
        {
            return new PageLine { Label = label, Kind = LineKind.Action, Value = () => value, Click = click };
        }

        private static PageLine Info(string label, Func<string> value)
        {
            return new PageLine { Label = label, Kind = LineKind.Info, Value = value };
        }

        private void Toast(string title, string text)
        {
            try { _menu.ShowToast(title, text); } catch { }
        }

        // -----------------------------------------------------------------
        // Menu settings
        // -----------------------------------------------------------------
        private List<Card> MenuCards()
        {
            if (_cardCache.TryGetValue("menu", out List<Card> cached)) return cached;
            var ci = CultureInfo.InvariantCulture;
            var cards = new List<Card>
            {
                new Card
                {
                    Title = "Interaction", Note = "VR",
                    Lines = new List<PageLine>
                    {
                        Choice("Pointer", InteractNames, () => Interact, v => { _interact.Value = v; _pokeDown = false; HideLaser(); }),
                        Choice("Anchor hand", new[] { "Left hand", "Right hand" }, () => RightAnchor ? 1 : 0, v => _anchor.Value = v),
                        Info("Steady pointer, button help", () => "Settings \u203A Steady Aim"),
                    }
                },
                new Card
                {
                    Title = "Placement", Note = "a ghost shows the new spot",
                    Lines = new List<PageLine>
                    {
                        Choice("Menu type", PlaceNames, () => PlaceMode, v => { _place.Value = v; _placed = false; _grabbing = false; }),
                        Slider("Menu size", 0.4f, 1.8f, () => ShownSize, SetPendingSize, v => Mathf.RoundToInt(v * 100f).ToString(ci) + "%"),
                        Slider("Height offset", -0.4f, 0.4f, () => ShownHeight, SetPendingHeight, v => (v >= 0f ? "+" : "") + Mathf.RoundToInt(v * 100f).ToString(ci) + " cm"),
                        Act("Recenter", "Recenter", RecenterPanel),
                    }
                },
                new Card
                {
                    Title = "Display",
                    Lines = new List<PageLine>
                    {
                        Choice("Theme", ThemeNames, () => _theme.Value, v => _theme.Value = v),
                        Choice("Accent", AccentNames, () => Mathf.Max(0, Array.IndexOf(AccentHex, AccentHexNow.ToUpperInvariant())), v => _accent.Value = AccentHex[v]),
                        new PageLine { Label = "Custom accent", Kind = LineKind.Value, ColorGet = () => Accent, ColorSet = c => _accent.Value = ColorUtility.ToHtmlStringRGB(c), Value = () => "#" + AccentHexNow },
                        Choice("Render quality", QualityNames, () => Quality, v => _quality.Value = v),
                        Choice("Auto hide", HideNames, () => _autoHide.Value, v => _autoHide.Value = v),
                    }
                },
                new Card
                {
                    Title = "Feel",
                    Lines = new List<PageLine>
                    {
                        Switch("Haptics", _haptics),
                        Switch("Scale animation", _scaleAnim),
                        Switch("Fade animation", _fadeAnim),
                    }
                },
                new Card
                {
                    Title = "Menu style",
                    Lines = new List<PageLine>
                    {
                        Choice("Style", MenuStyles.Names, () => Style, v => { if (v != Style) _menu.SetMenuStyle(v); }),
                        Act("Open the full settings", "Open", () => { int s = TabIndex("Settings"); if (s >= 0) Go(View.Tab, s); }),
                    }
                },
            };
            _cardCache["menu"] = cards;
            return cards;
        }

        private static int TabIndex(string name)
        {
            for (int i = 0; i < SimpleTabs.Tabs.Length; i++)
                if (string.Equals(SimpleTabs.Tabs[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        // -----------------------------------------------------------------
        // A mod's own settings (the three dots)
        // -----------------------------------------------------------------
        private void OpenMod(Mod mod)
        {
            if (mod == null) return;
            if (_view != View.Mod) _modBack = _view;
            _mod = mod;
            Go(View.Mod);
        }

        private List<Card> ModCards()
        {
            Mod mod = _mod;
            if (mod == null) return new List<Card>();
            Pages();
            string key = "mod|" + mod.Name;
            if (_cardCache.TryGetValue(key, out List<Card> cached)) return cached;
            var cards = new List<Card>
            {
                new Card
                {
                    Title = mod.Name,
                    Lines = new List<PageLine>
                    {
                        Switch("Enabled", () => mod.Enabled, v => ModRegistry.SetEffect(mod, v)),
                        Switch("Pin to favorites", () => Favorites.Contains(mod.Name), v => Favorites.Toggle(mod.Name)),
                    }
                }
            };
            try
            {
                NonsensePage page = ModRegistry.BuildSettingsPage(_menu, mod);
                if (page != null)
                {
                    List<PageLine> lines = Lines(page, null);
                    lines.RemoveAll(l => l == null || string.Equals(l.Label, mod.Name, StringComparison.OrdinalIgnoreCase) && l.Kind != LineKind.Header);
                    cards.AddRange(SplitByHeaders("Settings", lines));
                }
            }
            catch (Exception e) { Plugin.Log?.LogWarning("Onyx mod settings: " + e.Message); }
            _cardCache[key] = cards;
            return cards;
        }

        // -----------------------------------------------------------------
        // Search
        // -----------------------------------------------------------------
        private string _query = string.Empty;
        private string _resultsFor;
        private List<Card> _resultCards = new List<Card>();
        private static readonly string[] PopularWords = { "Fly", "Speed", "ESP", "Platforms", "Tag", "Ghost", "Noclip", "Arms", "Night", "Rainbow", "Gun", "Tracers" };
        private readonly Dictionary<string, int> _uses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private string _usesLoaded;

        private void StartSearch()
        {
            Go(View.Search);
            // PC: just type. VR: the keyboard opens.
            if (!_screen) OpenSearchKeys();
        }

        private void OpenSearchKeys()
        {
            _edit = new TextEdit("Search", _query, 32, "Search mods and settings", q => { _query = q; _scroll = 0f; }, true);
            _pop = Pop.Keys;
            _dirty = true;
        }

        private void OpenText(PageLine line)
        {
            TextEdit edit = TextEdit.From(line);
            if (edit == null) return;
            _edit = edit;
            _pop = Pop.Keys;
            _dirty = true;
        }

        private void OpenKeys(string title, string text, string placeholder, Action<string> done)
        {
            _edit = new TextEdit(title, text, 32, placeholder, done);
            _pop = Pop.Keys;
            _dirty = true;
        }

        private void FinishKeys(bool save)
        {
            TextEdit edit = _edit;
            _edit = null;
            if (_pop == Pop.Keys) _pop = Pop.None;
            if (edit != null && save && !edit.Live) edit.Apply();
            _cardCache.Clear();
            _pokeDown = true;
            _dirty = true;
        }

        private void ReadSearchTyping()
        {
            if (_view != View.Search || _edit != null || !_screen) return;
            string q = _query ?? string.Empty;
            if (MenuSearch.ReadText(ref q, 32)) { _query = q; _scroll = 0f; _dirty = true; }
        }

        private List<Card> SearchCards()
        {
            ReadSearchTyping();
            string q = (_query ?? string.Empty).Trim();
            if (q.Length == 0) return SuggestionCards();
            if (q == _resultsFor) return _resultCards;
            _resultsFor = q;
            var found = new List<PageLine>();
            try { MenuSearch.Find(Pages(), q, found); }
            catch (Exception e) { Plugin.Log?.LogWarning("Onyx search: " + e.Message); }
            foreach (PageLine l in found)
            {
                if (l == null || l.TextSet == null) continue;
                PageLine text = l;
                text.Click = () => OpenText(text);
            }
            _resultCards = SplitByHeaders("Results", found);
            if (_resultCards.Count == 0)
                _resultCards.Add(new Card { Title = "No matches", Lines = new List<PageLine> { Info("Try another word", () => "") } });
            return _resultCards;
        }

        private void LoadUses()
        {
            string raw = _usage != null ? _usage.Value ?? "" : "";
            if (raw == _usesLoaded) return;
            _usesLoaded = raw;
            _uses.Clear();
            foreach (string part in raw.Split('|'))
            {
                int eq = part.LastIndexOf('=');
                if (eq <= 0) continue;
                if (int.TryParse(part.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) _uses[part.Substring(0, eq)] = n;
            }
        }

        private void CountUse(string mod)
        {
            if (_usage == null || string.IsNullOrEmpty(mod)) return;
            LoadUses();
            _uses.TryGetValue(mod, out int n);
            _uses[mod] = n + 1;
            var parts = new List<string>();
            foreach (var kv in _uses) parts.Add(kv.Key.Replace("|", "").Replace("=", "") + "=" + kv.Value.ToString(CultureInfo.InvariantCulture));
            _usage.Value = string.Join("|", parts.ToArray());
            _usesLoaded = _usage.Value;
        }

        private List<string> TopUsed(int count)
        {
            LoadUses();
            var list = new List<KeyValuePair<string, int>>(_uses);
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            var names = new List<string>();
            foreach (var kv in list) { if (ModRegistry.Find(kv.Key) != null) names.Add(kv.Key); if (names.Count >= count) break; }
            return names;
        }

        private List<Card> SuggestionCards()
        {
            // Keywords: what you use most, then popular words that match something.
            var words = new List<string>();
            foreach (string n in TopUsed(6)) words.Add(n);
            foreach (string w in PopularWords)
            {
                if (words.Count >= 14) break;
                bool any = false;
                foreach (Mod m in ModRegistry.DiscoveredMods) if (m != null && m.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) { any = true; break; }
                if (any && !words.Contains(w)) words.Add(w);
            }
            var cards = new List<Card>
            {
                new Card
                {
                    Title = "Suggested", Note = _screen ? "or just start typing" : "or tap the search box",
                    Measure = w => ChipsHeight(words, w),
                    Draw = (x, y, w) => DrawChips(words, x, y, w, word => { _query = word; _scroll = 0f; _dirty = true; })
                }
            };
            var used = new List<PageLine>();
            foreach (string name in TopUsed(8))
            {
                Mod mod = ModRegistry.Find(name);
                if (mod == null) continue;
                Mod m = mod;
                used.Add(new PageLine { Label = m.Name, Kind = LineKind.Off, IsOn = () => m.Enabled, Click = () => ModRegistry.SetEffect(m, !m.Enabled) });
            }
            if (used.Count > 0) cards.Add(new Card { Title = "You use these most", Lines = used });
            return cards;
        }

        private float ChipsHeight(List<string> words, float w)
        {
            float x = 0f, rows = 1f;
            foreach (string word in words)
            {
                float cw = Measure(word, 12.5f) + 26f;
                if (x + cw > w && x > 0f) { rows++; x = 0f; }
                x += cw + 8f;
            }
            return rows * 38f + 4f;
        }

        private void DrawChips(List<string> words, float x0, float y0, float w, Action<string> pick)
        {
            Pal p = P;
            float x = 0f, y = 4f;
            for (int i = 0; i < words.Count; i++)
            {
                string word = words[i];
                float cw = Measure(word, 12.5f) + 26f;
                if (x + cw > w && x > 0f) { y += 38f; x = 0f; }
                Image chip = Field(_scrollRoot, "Chip" + i, x0 + x, y0 + y, cw, 30f, p);
                Lbl(_scrollRoot, "ChipT" + i, Esc(word), 12.5f, p.Text, x0 + x, y0 + y, cw, 30f, TextAlignmentOptions.Center);
                string captured = word;
                AddScrollHit(x0 + x, y0 + y, cw, 30f, () => pick(captured), chip, p.Field, p.Hover);
                x += cw + 8f;
            }
        }

        // -----------------------------------------------------------------
        // Configs
        // -----------------------------------------------------------------
        private string _groupFilter = string.Empty;   // "" = Global (every config)
        private const string SharePrefix = "NONSENSECFG1:";

        private string CurrentConfig { get { return _config != null ? _config.CurrentProfile.Value ?? "" : ""; } }

        private List<string> GroupNames()
        {
            var list = new List<string>();
            string raw = _groupsEntry != null ? _groupsEntry.Value ?? "" : "";
            foreach (string part in raw.Split('|'))
            {
                string g = part.Trim();
                if (g.Length > 0 && !list.Contains(g)) list.Add(g);
            }
            return list;
        }

        private void SaveGroups(List<string> groups) { if (_groupsEntry != null) _groupsEntry.Value = string.Join("|", groups.ToArray()); }

        private Dictionary<string, string> GroupMap()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string raw = _groupMap != null ? _groupMap.Value ?? "" : "";
            foreach (string part in raw.Split('|'))
            {
                int eq = part.IndexOf('=');
                if (eq > 0) map[part.Substring(0, eq)] = part.Substring(eq + 1);
            }
            return map;
        }

        private void SaveMap(Dictionary<string, string> map)
        {
            var parts = new List<string>();
            foreach (var kv in map) if (!string.IsNullOrEmpty(kv.Value)) parts.Add(kv.Key + "=" + kv.Value);
            if (_groupMap != null) _groupMap.Value = string.Join("|", parts.ToArray());
        }

        private void SetGroup(string config, string group)
        {
            Dictionary<string, string> map = GroupMap();
            if (string.IsNullOrEmpty(group)) map.Remove(config); else map[config] = group;
            SaveMap(map);
            _cardCache.Clear();
        }

        private List<string> ConfigsInFilter()
        {
            List<string> all = ConfigProfiles.List();
            if (string.IsNullOrEmpty(_groupFilter)) return all;
            Dictionary<string, string> map = GroupMap();
            return all.FindAll(n => map.TryGetValue(n, out string g) && string.Equals(g, _groupFilter, StringComparison.OrdinalIgnoreCase));
        }

        private static string ConfigPath(string name) { return Path.Combine(ConfigProfiles.Folder, ConfigProfiles.Clean(name) + ".cfg"); }

        private void SaveCurrent()
        {
            string cur = CurrentConfig;
            if (string.IsNullOrEmpty(cur)) { NewConfig(); return; }
            if (ConfigProfiles.Save(cur, out string error)) Toast("Config saved", cur);
            else Toast("Could not save", error);
            _cardCache.Clear();
        }

        private void NewConfig()
        {
            OpenKeys("New config", "", "Name your config", name =>
            {
                name = ConfigProfiles.Clean(name);
                if (name.Length == 0) return;
                if (ConfigProfiles.Save(name, out string error))
                {
                    if (!string.IsNullOrEmpty(_groupFilter)) SetGroup(name, _groupFilter);
                    Toast("Config created", name);
                }
                else Toast("Could not save", error);
                _cardCache.Clear();
            });
        }

        private void LoadConfig(string name)
        {
            if (ConfigProfiles.Load(name, out string error)) Toast("Config loaded", name);
            else Toast("Could not load", error);
            _cardCache.Clear();
            _pages = null;
        }

        private void RenameConfig(string name)
        {
            OpenKeys("Rename " + name, name, "New name", next =>
            {
                next = ConfigProfiles.Clean(next);
                if (next.Length == 0 || string.Equals(next, name, StringComparison.OrdinalIgnoreCase)) return;
                try
                {
                    string from = ConfigPath(name), to = ConfigPath(next);
                    if (File.Exists(to)) { Toast("Name taken", next + " already exists"); return; }
                    if (File.Exists(from)) File.Move(from, to);
                    Dictionary<string, string> map = GroupMap();
                    if (map.TryGetValue(name, out string g)) { map.Remove(name); map[next] = g; SaveMap(map); }
                    if (string.Equals(CurrentConfig, name, StringComparison.OrdinalIgnoreCase)) _config.CurrentProfile.Value = next;
                    Toast("Renamed", name + " \u2192 " + next);
                }
                catch (Exception e) { Toast("Could not rename", e.Message); }
                _cardCache.Clear();
            });
        }

        private void DuplicateConfig(string name)
        {
            try
            {
                string from = ConfigPath(name);
                if (!File.Exists(from)) { Toast("Save it first", "Press Save, then duplicate"); return; }
                string next = UniqueName(name + " copy");
                File.Copy(from, ConfigPath(next));
                Dictionary<string, string> map = GroupMap();
                if (map.TryGetValue(name, out string g)) SetGroup(next, g);
                Toast("Duplicated", next);
            }
            catch (Exception e) { Toast("Could not duplicate", e.Message); }
            _cardCache.Clear();
        }

        private static string UniqueName(string name)
        {
            name = ConfigProfiles.Clean(name);
            if (!File.Exists(ConfigPath(name))) return name;
            for (int i = 2; i < 100; i++)
            {
                string n = ConfigProfiles.Clean(name + " (" + i + ")");
                if (!File.Exists(ConfigPath(n))) return n;
            }
            return name + " " + DateTime.Now.Ticks;
        }

        private void DeleteConfig(string name)
        {
            if (ConfigProfiles.Delete(name, out string error)) { SetGroup(name, null); Toast("Deleted", name); }
            else Toast("Could not delete", error);
            _cardCache.Clear();
        }

        /// <summary>Copies a config as a share code (paste it to a friend, they press Import).</summary>
        private void ShareConfig(string name)
        {
            try
            {
                string path = ConfigPath(name);
                if (!File.Exists(path)) { Toast("Save it first", "Press Save, then share"); return; }
                string text = File.ReadAllText(path);
                string code = SharePrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(ConfigProfiles.Clean(name) + "\n" + text));
                GUIUtility.systemCopyBuffer = code;
                Toast("Share code copied", name + ": paste it to a friend, they press Import");
            }
            catch (Exception e) { Toast("Could not share", e.Message); }
        }

        private void ImportConfig()
        {
            try
            {
                string code = (GUIUtility.systemCopyBuffer ?? "").Trim();
                if (code.StartsWith(OldNameUpgrade.OldSharePrefix, StringComparison.Ordinal))
                    code = SharePrefix + code.Substring(OldNameUpgrade.OldSharePrefix.Length);
                if (!code.StartsWith(SharePrefix, StringComparison.Ordinal)) { Toast("Nothing to import", "Copy a Nonsense share code first"); return; }
                string decoded = Encoding.UTF8.GetString(Convert.FromBase64String(code.Substring(SharePrefix.Length)));
                int nl = decoded.IndexOf('\n');
                if (nl <= 0 || decoded.Length > 2 * 1024 * 1024) { Toast("Not a config", "That share code is broken"); return; }
                string body = OldNameUpgrade.Config(decoded.Substring(nl + 1));
                if (body.IndexOf('[') < 0 || body.IndexOf('=') < 0) { Toast("Not a config", "That share code is broken"); return; }
                string name = UniqueName(decoded.Substring(0, nl));
                Directory.CreateDirectory(ConfigProfiles.Folder);
                File.WriteAllText(ConfigPath(name), body);
                if (!string.IsNullOrEmpty(_groupFilter)) SetGroup(name, _groupFilter);
                Toast("Config imported", name + ": press Load to use it");
            }
            catch (Exception e) { Toast("Could not import", e.Message); }
            _cardCache.Clear();
        }

        private void NewGroup()
        {
            OpenKeys("New group", "", "e.g. Competitive", name =>
            {
                name = (name ?? "").Replace("|", "").Replace("=", "").Trim();
                if (name.Length == 0) return;
                List<string> groups = GroupNames();
                if (!groups.Contains(name)) groups.Add(name);
                SaveGroups(groups);
                _groupFilter = name;
                _cardCache.Clear();
            });
        }

        private void DeleteGroup(string group)
        {
            List<string> groups = GroupNames();
            groups.Remove(group);
            SaveGroups(groups);
            Dictionary<string, string> map = GroupMap();
            var keys = new List<string>(map.Keys);
            foreach (string k in keys) if (string.Equals(map[k], group, StringComparison.OrdinalIgnoreCase)) map.Remove(k);
            SaveMap(map);
            if (string.Equals(_groupFilter, group, StringComparison.OrdinalIgnoreCase)) _groupFilter = string.Empty;
            Toast("Group deleted", group + ": its configs are still in Global");
            _cardCache.Clear();
        }

        private void OpenConfigChoice(Rect box)
        {
            List<string> names = ConfigsInFilter();
            var options = new List<string>(names) { "Manage configs..." };
            int sel = names.FindIndex(n => string.Equals(n, CurrentConfig, StringComparison.OrdinalIgnoreCase));
            OpenList(string.IsNullOrEmpty(_groupFilter) ? "Configs" : _groupFilter + " configs", options.ToArray(), sel, i =>
            {
                if (i >= names.Count) Go(View.Configs);
                else LoadConfig(names[i]);
            }, box);
        }

        private void OpenGroupChoice(Rect box)
        {
            List<string> groups = GroupNames();
            var options = new List<string> { "Global" };
            options.AddRange(groups);
            options.Add("+ New group");
            int sel = string.IsNullOrEmpty(_groupFilter) ? 0 : groups.IndexOf(_groupFilter) + 1;
            OpenList("Config group", options.ToArray(), sel, i =>
            {
                if (i == 0) _groupFilter = string.Empty;
                else if (i <= groups.Count) _groupFilter = groups[i - 1];
                else NewGroup();
                _cardCache.Clear();
            }, box);
        }

        private List<Card> ConfigCards()
        {
            if (_cardCache.TryGetValue("configs", out List<Card> cached)) return cached;
            List<string> names = ConfigsInFilter();
            Dictionary<string, string> map = GroupMap();
            var cards = new List<Card>
            {
                new Card
                {
                    Title = string.IsNullOrEmpty(_groupFilter) ? "All configs" : _groupFilter,
                    Note = names.Count + (names.Count == 1 ? " config" : " configs"),
                    Measure = w => Mathf.Max(1, names.Count) * 46f,
                    Draw = (x, y, w) => DrawConfigRows(names, map, x, y, w)
                },
                new Card
                {
                    Title = "New & share",
                    Lines = new List<PageLine>
                    {
                        Act("Create a new config", "Create", NewConfig),
                        Act("Save what you have now", "Save", SaveCurrent),
                        Act("Import a share code", "Paste", ImportConfig),
                        Info("Share codes", () => "\u22EF on a config \u203A Share"),
                    }
                }
            };
            var groupLines = new List<PageLine> { Act("Global (every config)", string.IsNullOrEmpty(_groupFilter) ? "Showing" : "Show", () => { _groupFilter = ""; _cardCache.Clear(); }) };
            foreach (string g in GroupNames())
            {
                string group = g;
                int count = 0;
                foreach (var kv in map) if (string.Equals(kv.Value, group, StringComparison.OrdinalIgnoreCase)) count++;
                bool showing = string.Equals(_groupFilter, group, StringComparison.OrdinalIgnoreCase);
                groupLines.Add(Act(group + "  (" + count + ")", showing ? "Showing" : "Show", () => { _groupFilter = group; _cardCache.Clear(); }));
            }
            groupLines.Add(Act("New group", "Create", NewGroup));
            if (!string.IsNullOrEmpty(_groupFilter))
            {
                string g = _groupFilter;
                groupLines.Add(Act("Delete group " + g, "Delete", () => DeleteGroup(g)));
            }
            cards.Add(new Card { Title = "Groups", Lines = groupLines });
            _cardCache["configs"] = cards;
            return cards;
        }

        private void DrawConfigRows(List<string> names, Dictionary<string, string> map, float x, float y, float w)
        {
            Pal p = P;
            Color acc = Accent;
            if (names.Count == 0)
            {
                Lbl(_scrollRoot, "CfgNone", "No configs here yet: press Create.", 13f, p.Sub, x, y, w, 40f, TextAlignmentOptions.MidlineLeft);
                return;
            }
            for (int i = 0; i < names.Count; i++)
            {
                string name = names[i];
                float ry = y + i * 46f;
                bool current = string.Equals(name, CurrentConfig, StringComparison.OrdinalIgnoreCase);
                string group = map.TryGetValue(name, out string g) ? g : "";
                Lbl(_scrollRoot, "CfN" + i, Esc(name), 13.5f, p.Text, x, ry + 4f, w - 230f, 20f, TextAlignmentOptions.MidlineLeft, current);
                string sub = (current ? "<color=#" + AccentHexNow + ">In use</color>" : "") + (current && group.Length > 0 ? "  \u00B7  " : "") + Esc(group);
                Lbl(_scrollRoot, "CfS" + i, sub.Length > 0 ? sub : "No group", 11f, p.Sub, x, ry + 23f, w - 230f, 16f, TextAlignmentOptions.MidlineLeft);
                float bx = x + w - 34f;
                Image dots = NonsenseUI.Image(NonsenseUI.TopLeft("CfD" + i, _scrollRoot, bx, ry + 7f, 30f, 30f), NonsenseSprites.Rounded(8), new Color(0f, 0f, 0f, 0f));
                Icon(_scrollRoot, "CfDI" + i, FlowIcons.Get("dots"), bx + 7f, ry + 14f, 16f, p.Sub);
                string captured = name;
                float dy = ry;
                AddScrollHit(bx, ry + 7f, 30f, 30f, () => ConfigMenu(captured, ScrollToPanel(new Rect(bx - 150f, dy + 7f, 180f, 30f))), dots, dots.color, p.Hover);
                bx -= 78f;
                Image save = Field(_scrollRoot, "CfSv" + i, bx, ry + 8f, 70f, 28f, p);
                Lbl(_scrollRoot, "CfSvT" + i, "Save", 12f, p.Text, bx, ry + 8f, 70f, 28f, TextAlignmentOptions.Center);
                AddScrollHit(bx, ry + 8f, 70f, 28f, () => { if (ConfigProfiles.Save(captured, out string err)) Toast("Config saved", captured); else Toast("Could not save", err); _cardCache.Clear(); }, save, p.Field, p.Hover);
                bx -= 78f;
                Image load = NonsenseUI.Image(NonsenseUI.TopLeft("CfL" + i, _scrollRoot, bx, ry + 8f, 70f, 28f), NonsenseSprites.Rounded(8), current ? new Color(acc.r, acc.g, acc.b, 0.16f) : acc);
                Lbl(_scrollRoot, "CfLT" + i, current ? "Loaded" : "Load", 12f, current ? acc : Color.white, bx, ry + 8f, 70f, 28f, TextAlignmentOptions.Center, true);
                AddScrollHit(bx, ry + 8f, 70f, 28f, () => LoadConfig(captured), load, load.color, Color.Lerp(load.color, Color.white, 0.15f));
                if (i < names.Count - 1)
                    NonsenseUI.Image(NonsenseUI.TopLeft("CfLn" + i, _scrollRoot, x, ry + 45f, w, 1f), NonsenseSprites.White(), p.Edge, Image.Type.Simple);
            }
        }

        private void ConfigMenu(string name, Rect box)
        {
            List<string> groups = GroupNames();
            var options = new List<string> { "Rename", "Duplicate", "Share (copy code)", "Move to group...", "Delete" };
            OpenList(name, options.ToArray(), -1, i =>
            {
                switch (i)
                {
                    case 0: RenameConfig(name); break;
                    case 1: DuplicateConfig(name); break;
                    case 2: ShareConfig(name); break;
                    case 3:
                        var g = new List<string> { "No group (Global)" };
                        g.AddRange(groups);
                        OpenList("Move " + name, g.ToArray(), -1, j => SetGroup(name, j == 0 ? null : groups[j - 1]), box);
                        break;
                    case 4: DeleteConfig(name); break;
                }
            }, box);
        }

        // -----------------------------------------------------------------
        // Inventory: wear cosmetics (only you see them) and your colour
        // -----------------------------------------------------------------
        private bool _inInventory;
        private int _savedPreviewTarget, _savedPreviewBg;
        private int _invCat = -1;                 // -1 = all
        private string _invQuery = string.Empty;
        private int _invLimit = 36;
        private List<CosmeticsController.CosmeticItem> _invItems;
        private string _invKey;
        private float _invAt = -10f;

        private void EnterInventory()
        {
            if (_inInventory) return;
            _inInventory = true;
            _savedPreviewTarget = EspPreview.Target;
            _savedPreviewBg = EspPreview.Background;
            EspPreview.Target = 0;
            EspPreview.Background = 0;
        }

        private void LeaveInventory()
        {
            if (!_inInventory) return;
            _inInventory = false;
            EspPreview.Target = _savedPreviewTarget;
            EspPreview.Background = _savedPreviewBg;
        }

        private string InventorySignature()
        {
            if (_view != View.Inventory) return "";
            var sb = new StringBuilder();
            sb.Append(_invCat).Append(_invQuery).Append(_invLimit).Append(CosmeticBrowser.OwnedFilter).Append(SpoofOn ? 1 : 0)
              .Append(ColorUtility.ToHtmlStringRGB(ShownColor()));
            CosmeticsController c = CosmeticBrowser.GetController();
            if (c != null) { try { sb.Append(WornKey(c)); } catch { } }
            return sb.ToString();
        }

        private static Mod SpoofMod { get { return ModRegistry.Find("Spoof All Cosmetics"); } }
        private static bool SpoofOn { get { Mod m = SpoofMod; return m != null && m.Enabled; } }

        private List<CosmeticsController.CosmeticItem> InventoryItems()
        {
            CosmeticsController c = CosmeticBrowser.GetController();
            if (c == null || c.allCosmetics == null) return null;
            string key = _invCat + "|" + CosmeticBrowser.OwnedFilter + "|" + _invQuery + "|" + c.allCosmetics.Count + "|" + SpoofOn;
            if (key == _invKey && _invItems != null && Time.unscaledTime - _invAt < 10f) return _invItems;
            _invKey = key;
            _invAt = Time.unscaledTime;
            bool all = _invCat < 0 || _invCat >= CosmeticBrowser.Categories.Length;
            List<CosmeticsController.CosmeticItem> items;
            try { items = CosmeticBrowser.Collect(c, all ? CosmeticsController.CosmeticCategory.None : CosmeticBrowser.Categories[_invCat], all); }
            catch { items = new List<CosmeticsController.CosmeticItem>(); }
            string q = (_invQuery ?? "").Trim();
            if (q.Length > 0) items = items.FindAll(i => CosmeticBrowser.DisplayName(i).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (i.itemName ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
            _invItems = items;
            return items;
        }

        private static string WornKey(CosmeticsController c)
        {
            var sb = new StringBuilder();
            AppendSet(sb, c.tryOnSet);
            sb.Append('/');
            AppendSet(sb, c.currentWornSet);
            return sb.ToString();
        }

        private static void AppendSet(StringBuilder sb, CosmeticsController.CosmeticSet set)
        {
            if (set == null || set.items == null) return;
            foreach (CosmeticsController.CosmeticItem i in set.items) if (!i.isNullItem) sb.Append(i.itemName).Append(',');
        }

        private static bool InSet(CosmeticsController.CosmeticSet set, string id)
        {
            if (set == null || set.items == null) return false;
            foreach (CosmeticsController.CosmeticItem i in set.items) if (!i.isNullItem && i.itemName == id) return true;
            return false;
        }

        private static bool IsWorn(CosmeticsController c, CosmeticsController.CosmeticItem item)
        {
            try { return InSet(c.tryOnSet, item.itemName) || InSet(c.currentWornSet, item.itemName); }
            catch { return false; }
        }

        private List<Card> InventoryCards()
        {
            var cards = new List<Card>();
            cards.Add(new Card
            {
                Title = "Preview", Note = "drag to spin",
                Measure = w => Mathf.Min(w * 0.75f, 300f) + 92f,
                Draw = DrawPreview
            });
            cards.Add(new Card
            {
                Title = "Cosmetics", Note = "tap to wear or take off",
                Measure = CosmeticsHeight,
                Draw = DrawCosmetics
            });
            var ci = CultureInfo.InvariantCulture;
            cards.Add(new Card
            {
                Title = "Your color", Note = "everyone sees this",
                Lines = new List<PageLine>
                {
                    new PageLine { Label = "Color", Kind = LineKind.Value, ColorGet = ShownColor, ColorSet = QueueColor, Value = () => "#" + ColorUtility.ToHtmlStringRGB(ShownColor()) },
                    Slider("Red", 0f, 9f, () => Mathf.Round(ShownColor().r * 9f), v => SetChannel(0, v / 9f), v => Mathf.RoundToInt(v).ToString(ci), true),
                    Slider("Green", 0f, 9f, () => Mathf.Round(ShownColor().g * 9f), v => SetChannel(1, v / 9f), v => Mathf.RoundToInt(v).ToString(ci), true),
                    Slider("Blue", 0f, 9f, () => Mathf.Round(ShownColor().b * 9f), v => SetChannel(2, v / 9f), v => Mathf.RoundToInt(v).ToString(ci), true),
                }
            });
            return cards;
        }

        private void DrawPreview(float x, float y, float w)
        {
            Pal p = P;
            float ph = Mathf.Min(w * 0.75f, 300f);
            NonsenseUI.Image(NonsenseUI.TopLeft("PvB", _scrollRoot, x, y + 4f, w, ph), NonsenseSprites.Rounded(10), p.Field);
            RectTransform r = NonsenseUI.TopLeft("Pv", _scrollRoot, x + 2f, y + 6f, w - 4f, ph - 4f);
            RawImage raw = r.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            try { raw.texture = EspPreview.Texture; } catch { }
            _hits.Add(new Hit { X = x, Y = y + 4f, Bw = w, Bh = ph, Scroll = true, Turn = dx => EspPreview.DragTurn(dx) });

            float by = y + ph + 14f, bw = (w - 8f) * 0.5f;
            Color acc = Accent;
            bool spoof = SpoofOn;
            Image unlock = NonsenseUI.Image(NonsenseUI.TopLeft("PvU", _scrollRoot, x, by, bw, 32f), NonsenseSprites.Rounded(8), spoof ? acc : new Color(acc.r, acc.g, acc.b, 0.16f));
            Lbl(_scrollRoot, "PvUT", spoof ? "Unlock all: on" : "Unlock all", 12f, spoof ? Color.white : acc, x, by, bw, 32f, TextAlignmentOptions.Center, true);
            AddScrollHit(x, by, bw, 32f, () => { Mod m = SpoofMod; if (m != null) ModRegistry.SetEffect(m, !m.Enabled); _invKey = null; }, unlock, unlock.color, Color.Lerp(unlock.color, Color.white, 0.15f));
            Image off = Field(_scrollRoot, "PvO", x + bw + 8f, by, bw, 32f, p);
            Lbl(_scrollRoot, "PvOT", "Take everything off", 12f, p.Text, x + bw + 8f, by, bw, 32f, TextAlignmentOptions.Center);
            AddScrollHit(x + bw + 8f, by, bw, 32f, TakeAllOff, off, p.Field, p.Hover);
            Lbl(_scrollRoot, "PvNote", "Only you see these (other players see what you own).", 11f, p.Sub, x, by + 40f, w, 18f, TextAlignmentOptions.MidlineLeft);
        }

        private const float TileH = 104f, ChipRowH = 38f;

        private float CosmeticsHeight(float w)
        {
            List<CosmeticsController.CosmeticItem> items = InventoryItems();
            float chips = ChipsHeight(CategoryChips(), w);
            int shown = items == null ? 0 : Mathf.Min(items.Count, _invLimit);
            int cols = Mathf.Max(2, (int)(w / 150f));
            float grid = items == null ? 40f : Mathf.Ceil(shown / (float)cols) * (TileH + 8f);
            float more = items != null && items.Count > _invLimit ? 44f : 0f;
            return chips + ChipRowH + 44f + grid + more + 6f;
        }

        private List<string> CategoryChips()
        {
            var list = new List<string> { "All" };
            foreach (var cat in CosmeticBrowser.Categories) list.Add(CosmeticBrowser.Friendly(cat));
            return list;
        }

        private void DrawCosmetics(float x, float y, float w)
        {
            Pal p = P;
            Color acc = Accent;
            CosmeticsController c = CosmeticBrowser.GetController();

            // Category chips (the selected one filled).
            List<string> chips = CategoryChips();
            float cx = 0f, cy = 4f;
            for (int i = 0; i < chips.Count; i++)
            {
                string word = chips[i];
                float cw = Measure(word, 12.5f) + 26f;
                if (cx + cw > w && cx > 0f) { cy += 38f; cx = 0f; }
                bool sel = (i - 1) == _invCat || (i == 0 && _invCat < 0);
                Image chip = sel ? NonsenseUI.Image(NonsenseUI.TopLeft("IcC" + i, _scrollRoot, x + cx, y + cy, cw, 30f), NonsenseSprites.Rounded(9), acc)
                                 : Field(_scrollRoot, "IcC" + i, x + cx, y + cy, cw, 30f, p);
                Lbl(_scrollRoot, "IcCT" + i, Esc(word), 12.5f, sel ? Color.white : p.Text, x + cx, y + cy, cw, 30f, TextAlignmentOptions.Center, sel);
                int idx = i - 1;
                AddScrollHit(x + cx, y + cy, cw, 30f, () => { _invCat = idx; _invLimit = 36; }, chip, chip.color, sel ? chip.color : p.Hover);
                cx += cw + 8f;
            }
            float ry = y + ChipsHeight(chips, w);

            // Owned filter + search box.
            string[] owned = CosmeticBrowser.OwnedFilterNames;
            float ox = x;
            for (int i = 0; i < owned.Length; i++)
            {
                float ow = Measure(owned[i], 12f) + 22f;
                bool sel = CosmeticBrowser.OwnedFilter == i;
                Image b = NonsenseUI.Image(NonsenseUI.TopLeft("IcO" + i, _scrollRoot, ox, ry, ow, 28f), NonsenseSprites.Rounded(8), sel ? new Color(acc.r, acc.g, acc.b, 0.18f) : new Color(0f, 0f, 0f, 0f));
                Lbl(_scrollRoot, "IcOT" + i, owned[i], 12f, sel ? acc : p.Sub, ox, ry, ow, 28f, TextAlignmentOptions.Center, sel);
                int f = i;
                AddScrollHit(ox, ry, ow, 28f, () => { CosmeticBrowser.OwnedFilter = f; _invLimit = 36; }, b, b.color, p.Hover);
                ox += ow + 4f;
            }
            float sw = Mathf.Max(140f, w - (ox - x) - 10f), sx = x + w - sw;
            Image sf = Field(_scrollRoot, "IcS", sx, ry, sw, 28f, p);
            Icon(_scrollRoot, "IcSI", FlowIcons.Get("search"), sx + 8f, ry + 7f, 14f, p.Sub);
            string q = string.IsNullOrEmpty(_invQuery) ? "<color=#" + ColorUtility.ToHtmlStringRGB(p.Faint) + ">Find a cosmetic</color>" : Esc(_invQuery);
            Lbl(_scrollRoot, "IcST", q, 12f, p.Text, sx + 28f, ry, sw - 36f, 28f, TextAlignmentOptions.MidlineLeft);
            AddScrollHit(sx, ry, sw, 28f, () =>
            {
                _edit = new TextEdit("Find a cosmetic", _invQuery, 24, "Name of the cosmetic", s => { _invQuery = s; _invLimit = 36; }, true);
                _pop = Pop.Keys;
                _dirty = true;
            }, sf, p.Field, p.Hover);
            ry += ChipRowH + 6f;

            List<CosmeticsController.CosmeticItem> items = InventoryItems();
            if (c == null || items == null)
            {
                Lbl(_scrollRoot, "IcNone", "Cosmetics are not loaded yet: log in, then come back.", 13f, p.Sub, x, ry, w, 40f, TextAlignmentOptions.MidlineLeft);
                return;
            }
            Lbl(_scrollRoot, "IcCount", items.Count + (items.Count == 1 ? " item" : " items"), 11f, p.Faint, x, ry, w, 30f, TextAlignmentOptions.MidlineLeft);
            ry += 34f;

            int cols = Mathf.Max(2, (int)(w / 150f));
            float tw = (w - (cols - 1) * 8f) / cols;
            int shown = Mathf.Min(items.Count, _invLimit);
            for (int i = 0; i < shown; i++)
            {
                CosmeticsController.CosmeticItem item = items[i];
                float tx = x + (i % cols) * (tw + 8f), ty = ry + (i / cols) * (TileH + 8f);
                bool worn = IsWorn(c, item);
                bool ownedItem = false;
                try { ownedItem = CosmeticBrowser.IsOwned(c, item); } catch { }
                Image tile = worn ? NonsenseUI.Image(NonsenseUI.TopLeft("It" + i, _scrollRoot, tx, ty, tw, TileH), NonsenseSprites.Rounded(10), new Color(acc.r, acc.g, acc.b, 0.18f))
                                  : Field(_scrollRoot, "It" + i, tx, ty, tw, TileH, p);
                if (worn) NonsenseUI.Outline(NonsenseUI.TopLeft("ItE" + i, _scrollRoot, tx, ty, tw, TileH), acc, 10, 2);
                Sprite pic = null;
                try { pic = item.itemPicture; } catch { }
                if (pic != null)
                {
                    Image im = NonsenseUI.Image(NonsenseUI.TopLeft("ItP" + i, _scrollRoot, tx + (tw - 52f) * 0.5f, ty + 8f, 52f, 52f), pic, Color.white, Image.Type.Simple);
                    im.preserveAspect = true;
                    im.raycastTarget = false;
                }
                Lbl(_scrollRoot, "ItN" + i, Esc(CosmeticBrowser.DisplayName(item)), 11.5f, p.Text, tx + 6f, ty + 62f, tw - 12f, 18f, TextAlignmentOptions.Center);
                string state = worn ? "Wearing" : ownedItem ? "Owned" : item.canTryOn ? "Try on" : "Not in shop";
                Lbl(_scrollRoot, "ItS" + i, state, 10.5f, worn ? acc : p.Sub, tx + 6f, ty + 80f, tw - 12f, 16f, TextAlignmentOptions.Center, worn);
                CosmeticsController.CosmeticItem captured = item;
                AddScrollHit(tx, ty, tw, TileH, () => Wear(captured), tile, tile.color, worn ? tile.color : p.Hover);
            }
            if (items.Count > _invLimit)
            {
                float my = ry + Mathf.Ceil(shown / (float)cols) * (TileH + 8f) + 4f;
                Image more = Field(_scrollRoot, "IcMore", x, my, w, 34f, p);
                Lbl(_scrollRoot, "IcMoreT", "Show more (" + (items.Count - _invLimit) + " left)", 12.5f, p.Text, x, my, w, 34f, TextAlignmentOptions.Center);
                AddScrollHit(x, my, w, 34f, () => _invLimit += 36, more, p.Field, p.Hover);
            }
        }

        private void Wear(CosmeticsController.CosmeticItem item)
        {
            bool ok = CosmeticBrowser.TryOn(item);
            if (!ok) Toast("Can't wear that", CosmeticBrowser.DisplayName(item) + " can't be put on right now" + (SpoofOn ? "" : " (try Unlock all)"));
            _dirty = true;
        }

        private void TakeAllOff()
        {
            CosmeticsController c = CosmeticBrowser.GetController();
            if (c == null) return;
            try
            {
                var worn = new List<CosmeticsController.CosmeticItem>();
                if (c.tryOnSet != null && c.tryOnSet.items != null)
                    foreach (CosmeticsController.CosmeticItem i in c.tryOnSet.items) if (!i.isNullItem) worn.Add(i);
                // Pressing a worn item again takes it off, like in the wardrobe.
                foreach (CosmeticsController.CosmeticItem i in worn) CosmeticBrowser.TryOn(i);
                Toast("Taken off", worn.Count + (worn.Count == 1 ? " item" : " items"));
            }
            catch (Exception e) { Plugin.Log?.LogWarning("Onyx take off: " + e.Message); }
            _dirty = true;
        }

        // ---- your colour (the same as the in-game computer) -------------------------
        private Color _pendingColor;
        private bool _colorDirty;
        private float _nextColorSend, _colorHoldUntil;

        private Color ShownColor() { return Time.unscaledTime < _colorHoldUntil ? _pendingColor : MyColor(); }

        private void QueueColor(Color c)
        {
            _pendingColor = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
            _colorDirty = true;
            _colorHoldUntil = Time.unscaledTime + 1.2f;
            _dirty = true;
        }

        private void SetChannel(int ch, float v)
        {
            Color c = ShownColor();
            v = Mathf.Clamp01(v);
            if (ch == 0) c.r = v; else if (ch == 1) c.g = v; else c.b = v;
            QueueColor(c);
        }

        private void FlushColor()
        {
            if (!_colorDirty || Time.unscaledTime < _nextColorSend) return;
            _nextColorSend = Time.unscaledTime + 0.2f;
            _colorDirty = false;
            Color c = _pendingColor;
            try { if (GorillaComputer.instance != null) GorillaComputer.instance.UpdateColor(c.r, c.g, c.b); }
            catch (Exception e) { Plugin.Log?.LogWarning("Onyx colour: " + e.Message); }
        }
    }
}
