using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using NonsenseMenu.UI;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.InputSystem;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Visual;
using NonsenseMenu.Mods.Movement;
using NonsenseMenu.Mods.Overlays;

namespace NonsenseMenu.Mods.Core
{
    /// <summary>
    /// Discovers every <see cref="Mod"/> subclass in this assembly and turns it
    /// into menu rows automatically.
    ///
    /// Adding a new mod is one class:
    ///
    ///   [PluginToggleable]
    ///   public class MyMod : Mod
    ///   {
    ///       public MyMod() { Name = "My mod"; isToggle = true; }
    ///       public override void Update() { /* runs while enabled and active */ }
    ///   }
    ///
    /// ...and it appears on its namespace's page with an Enabled toggle, a
    /// keybind, a settings gear and an Active indicator. No registration call
    /// and no per-mod keybind code is needed.
    ///
    /// Categories come from the namespace: NonsenseMenu.Mods.Halloween -> "Halloween",
    /// NonsenseMenu.Mods.Super -> "Super", NonsenseMenu.Mods -> "General".
    /// </summary>
    internal static class ModRegistry
    {
        private const string BindSection = "Binds";
        private const string SettingsSection = "Mod settings";
        private const string EnabledSection = "EnabledMods";
        private const float FallbackDoublePressWindow = 0.3f;

        /// <summary>Tag prefix for a generated mod settings page.</summary>
        internal const string SettingsTagPrefix = "nonsense.modsettings.";

        private static readonly List<Mod> All = new List<Mod>();
        private static readonly List<string> CategoryList = new List<string>();

        // Sidebar order. Categories that are not listed here follow, sorted
        // alphabetically, so a namespace-only mod still gets a stable page.
        private static readonly string[] PreferredCategories =
        {
            "Overlays", "Movement", "Visual", "Fun", "Snake", "Tools", "Desktop",
            "Performance", "Game", "Player"
        };

        // Persistence for the generated per-mod rows.
        private static readonly Dictionary<Mod, ConfigEntry<string>> KeyEntries =
            new Dictionary<Mod, ConfigEntry<string>>();
        private static readonly Dictionary<Mod, ConfigEntry<string>> PressEntries =
            new Dictionary<Mod, ConfigEntry<string>>();
        private static readonly Dictionary<Mod, ConfigEntry<bool>> EnabledEntries =
            new Dictionary<Mod, ConfigEntry<bool>>();

        // Every mod's on/off controller bind (any button, stick click or stick push).
        private static readonly Dictionary<Mod, VrBindSetting> ControllerBinds =
            new Dictionary<Mod, VrBindSetting>();
        private static readonly Dictionary<Mod, ConfigEntry<string>> ControllerEntries =
            new Dictionary<Mod, ConfigEntry<string>>();

        // Mod option changes are coalesced so dragging a slider does not write
        // the config file every frame.
        private static readonly HashSet<Mod> DirtySettings = new HashSet<Mod>();
        private static float _nextSettingsFlush;

        // Saved enabled toggle mods are restored gradually AFTER Gorilla Tag's
        // GTPlayer, GorillaTagger, and main camera are ready so startup never
        // lags and mods don't silently fail OnEnable() while showing ON.
        private static readonly Queue<Mod> PendingRestore = new Queue<Mod>();
        private static readonly HashSet<Mod> PendingRestoreSet = new HashSet<Mod>();
        private static float _worldReadyAt = -1f;

        // Reused every frame so the input path does not allocate.
        private static readonly HashSet<Key> DoubleKeys = new HashSet<Key>();
        private static readonly HashSet<Key> PressedKeys = new HashSet<Key>();
        private static readonly Dictionary<Key, float> LastDoublePress = new Dictionary<Key, float>();

        private static MenuConfig _config;
        private static bool _loaded;
        private static bool _bindsApplied;

        /// <summary>
        /// Loads every mod and binds its saved key / press type. Called once by
        /// the plugin after the config file exists.
        /// </summary>
        internal static void Initialize(MenuConfig config)
        {
            Mod.TurnedOff -= SaveTurnedOff;
            Mod.TurnedOff += SaveTurnedOff;
            _config = config;
            EnsureLoaded();
            ApplyBinds();
        }

        /// <summary>Creates one instance of every concrete Mod subclass (once).</summary>
        internal static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;

            Type[] types;
            try
            {
                types = typeof(Mod).Assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types;
            }

            for (int i = 0; i < types.Length; i++)
            {
                Type type = types[i];
                if (type == null || type.IsAbstract || !typeof(Mod).IsAssignableFrom(type)) continue;
                if (type.GetConstructor(Type.EmptyTypes) == null) continue;

                try
                {
                    var mod = (Mod)Activator.CreateInstance(type);
                    if (mod == null) continue;
                    SourceOrder[mod] = i;
                    mod.ShowSettingsGear();
                    ControllerBinds[mod] = new VrBindSetting(mod, VrButton.None, true);
                    All.Add(mod);
                }
                catch (Exception exception)
                {
                    Plugin.Log?.LogWarning("Nonsense mod load failed for " + type.Name + ": " + exception.Message);
                }
            }

            All.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

            for (int i = 0; i < All.Count; i++)
            {
                string category = CategoryOf(All[i]);
                if (!CategoryList.Contains(category)) CategoryList.Add(category);
            }
            CategoryList.Sort(CompareCategories);

            Plugin.Log?.LogInfo("Nonsense mod registry: " + All.Count + " mod(s) in " +
                                CategoryList.Count + " categor" + (CategoryList.Count == 1 ? "y" : "ies") + ".");
        }

        /// <summary>Binds saved keys, press types, settings and deferred enabled states.</summary>
        private static void ApplyBinds()
        {
            if (_bindsApplied || _config == null) return;
            _bindsApplied = true;

            // Suspend BepInEx's per-Bind disk write so startup binds all 100+
            // mods in memory and flushes once instead of hundreds of file writes.
            bool previousSaveOnSet = _config.File.SaveOnConfigSet;
            _config.File.SaveOnConfigSet = false;
            int queuedRestore = 0;

            try
            {
                for (int i = 0; i < All.Count; i++)
                {
                    Mod mod = All[i];
                    string id = mod.GetType().Name;

                    ConfigEntry<string> keyEntry = _config.File.Bind(
                        BindSection,
                        id,
                        "None",
                        "Keyboard key for \"" + mod.Name + "\" (Input System name, e.g. F6). None = unbound.");

                    ConfigEntry<string> pressEntry = _config.File.Bind(
                        BindSection,
                        id + " Press",
                        "Single",
                        "Press type for \"" + mod.Name + "\": Single or Double.");

                    mod.Key = Keybinds.Parse(keyEntry.Value, Key.None);
                    mod.PressType = ParsePressType(pressEntry.Value);

                    KeyEntries[mod] = keyEntry;
                    PressEntries[mod] = pressEntry;

                    ConfigEntry<string> padEntry = _config.File.Bind(
                        BindSection,
                        id + " Controller",
                        "None",
                        "Controller button that turns \"" + mod.Name + "\" on and off " +
                        "(e.g. RightStick, LeftStickUp, RightPrimary). None = unbound.");
                    ControllerEntries[mod] = padEntry;
                    VrBindSetting pad;
                    if (ControllerBinds.TryGetValue(mod, out pad))
                    {
                        pad.Button = VrInput.Parse(padEntry.Value);
                        ConfigEntry<string> capturedEntry = padEntry;
                        VrBindSetting capturedPad = pad;
                        pad.Changed = () =>
                        {
                            try
                            {
                                capturedEntry.Value = VrInput.Format(capturedPad.Button);
                                if (_config != null) _config.File.Save();
                            }
                            catch (Exception exception)
                            {
                                Plugin.Log?.LogWarning("Nonsense could not save the controller bind: " + exception.Message);
                            }
                        };
                    }

                    ApplySettings(mod);

                    if (mod.isToggle)
                    {
                        ConfigEntry<bool> enabledEntry = _config.File.Bind(
                            EnabledSection,
                            id,
                            false,
                            "Whether \"" + mod.Name + "\" starts enabled when Nonsense loads.");
                        EnabledEntries[mod] = enabledEntry;
                        if (enabledEntry.Value && PendingRestoreSet.Add(mod))
                        {
                            PendingRestore.Enqueue(mod);
                            queuedRestore++;
                        }
                    }
                }
            }
            finally
            {
                _config.File.SaveOnConfigSet = previousSaveOnSet;
                try { _config.File.Save(); } catch { }
            }

            Plugin.Log?.LogInfo("Nonsense binds ready for " + All.Count + " mod(s)" +
                (queuedRestore > 0 ? " (" + queuedRestore + " saved mod(s) queued to restore once world loads)." : "."));
        }

        /// <summary>
        /// After a config profile was loaded: re-read every mod's key, press type,
        /// controller bind, settings and on/off state from the (reloaded) file.
        /// </summary>
        internal static void ReloadFromConfig()
        {
            if (_config == null) return;
            for (int i = 0; i < All.Count; i++)
            {
                Mod mod = All[i];
                try
                {
                    ConfigEntry<string> keyEntry;
                    if (KeyEntries.TryGetValue(mod, out keyEntry)) mod.Key = Keybinds.Parse(keyEntry.Value, Key.None);
                    ConfigEntry<string> pressEntry;
                    if (PressEntries.TryGetValue(mod, out pressEntry)) mod.PressType = ParsePressType(pressEntry.Value);
                    ConfigEntry<string> padEntry;
                    VrBindSetting pad;
                    if (ControllerEntries.TryGetValue(mod, out padEntry) && ControllerBinds.TryGetValue(mod, out pad))
                        pad.Button = VrInput.Parse(padEntry.Value);
                    ApplySettings(mod);
                    ConfigEntry<bool> enabledEntry;
                    if (mod.isToggle && EnabledEntries.TryGetValue(mod, out enabledEntry))
                    {
                        bool want = enabledEntry.Value;
                        bool on = mod.Enabled && mod.IsActive;
                        if (want != on) SetEffect(mod, want);
                    }
                }
                catch (Exception exception)
                {
                    Plugin.Log?.LogWarning("Nonsense could not reload \"" + mod.Name + "\": " + exception.Message);
                }
            }
        }

        private static void ProcessPendingRestore()
        {
            if (PendingRestore.Count == 0) return;

            bool worldReady = GTPlayer.Instance != null && GorillaTagger.Instance != null && Camera.main != null;
            if (!worldReady) return;

            if (_worldReadyAt < 0f)
            {
                _worldReadyAt = Time.unscaledTime;
                return;
            }

            // Wait briefly for Gorilla Tag's own scene scripts & local rig to settle.
            if (Time.unscaledTime - _worldReadyAt < 0.6f) return;

            // Restore up to 2 mods per frame to keep frame times completely smooth.
            int budget = 2;
            while (budget-- > 0 && PendingRestore.Count > 0)
            {
                Mod mod = PendingRestore.Dequeue();
                PendingRestoreSet.Remove(mod);
                if (mod == null) continue;

                // Respect if the user manually turned the mod off before restore ran.
                if (EnabledEntries.TryGetValue(mod, out ConfigEntry<bool> entry) && !entry.Value)
                    continue;

                // One-shot jobs never start by themselves at launch.
                if (!mod.RestoreOnLaunch)
                {
                    if (entry != null) entry.Value = false;
                    continue;
                }

                try
                {
                    // Clean cycle ensures OnEnable() executes fresh against the live world.
                    mod.SetEnabled(false);
                    mod.SetEnabled(true);
                    mod.SetActive(true);
                    if (entry != null) entry.Value = mod.Enabled && mod.IsActive;
                }
                catch (Exception ex)
                {
                    Plugin.Log?.LogWarning("Nonsense could not restore enabled state for \"" + mod.Name + "\": " + ex.Message);
                }
            }
        }

        private static ModPressType ParsePressType(string value)
        {
            ModPressType parsed;
            if (!string.IsNullOrEmpty(value) && Enum.TryParse(value.Trim(), true, out parsed))
            {
                return parsed;
            }
            return ModPressType.Single;
        }

        /// <summary>
        /// Restores every extra option a mod declared. The config section is
        /// shared; the key is "ClassName.SettingKey", so renaming a mod class
        /// starts a fresh entry instead of reading someone else's value.
        /// </summary>
        private static void ApplySettings(Mod mod)
        {
            if (_config == null || mod.Settings == null) return;

            string id = mod.GetType().Name;
            for (int i = 0; i < mod.Settings.Count; i++)
            {
                ModSetting setting = mod.Settings[i];
                if (setting == null || !setting.Saved) continue;

                try
                {
                    ConfigEntry<string> entry = _config.File.Bind(
                        SettingsSection,
                        id + "." + setting.Key,
                        setting.Serialize(),
                        setting.Title + " for \"" + mod.Name + "\".");

                    setting.Deserialize(entry.Value);
                }
                catch (Exception exception)
                {
                    Plugin.Log?.LogWarning("Nonsense could not load a setting for \"" + mod.Name + "\": " + exception.Message);
                }
            }
        }

        /// <summary>Writes every setting of one mod to the config file.</summary>
        internal static void SaveSettings(Mod mod)
        {
            if (_config == null || mod == null || mod.Settings == null) return;

            string id = mod.GetType().Name;
            bool changed = false;
            for (int i = 0; i < mod.Settings.Count; i++)
            {
                ModSetting setting = mod.Settings[i];
                if (setting == null || !setting.Saved) continue;

                try
                {
                    ConfigEntry<string> entry = _config.File.Bind(
                        SettingsSection,
                        id + "." + setting.Key,
                        setting.Serialize(),
                        setting.Title + " for \"" + mod.Name + "\".");

                    entry.Value = setting.Serialize();
                    changed = true;
                }
                catch (Exception exception)
                {
                    Plugin.Log?.LogWarning("Nonsense could not save a setting for \"" + mod.Name + "\": " + exception.Message);
                }
            }

            if (changed)
            {
                try
                {
                    _config.File.Save();
                }
                catch (Exception exception)
                {
                    Plugin.Log?.LogWarning("Nonsense could not save the settings file: " + exception.Message);
                }
            }
        }

        private static string PressName(ModPressType type)
        {
            return type == ModPressType.Double ? "double press" : "single press";
        }

        private static void MarkSettingsDirty(Mod mod)
        {
            if (mod != null) DirtySettings.Add(mod);
        }

        internal static bool HasDirtySettings => DirtySettings.Count > 0;

        /// <summary>Writes pending option changes at most once a second.</summary>
        private static void FlushSettings()
        {
            if (DirtySettings.Count == 0 || Time.unscaledTime < _nextSettingsFlush) return;
            if (_config != null && !_config.AutoSave.Value) return;
            _nextSettingsFlush = Time.unscaledTime + 1f;
            FlushSettingsImmediate();
        }

        /// <summary>Immediately writes all pending mod setting changes to disk.</summary>
        internal static void FlushSettingsImmediate()
        {
            if (DirtySettings.Count == 0) return;

            foreach (Mod mod in DirtySettings)
            {
                SaveSettings(mod);
            }
            DirtySettings.Clear();
        }

        /// <summary>Forces saving all settings and enabled states for every discovered mod.</summary>
        internal static void SaveAll()
        {
            if (_config == null) return;
            bool previousSaveOnSet = _config.File.SaveOnConfigSet;
            _config.File.SaveOnConfigSet = false;
            try
            {
                for (int i = 0; i < All.Count; i++)
                {
                    Mod mod = All[i];
                    if (mod == null) continue;
                    if (mod.isToggle && EnabledEntries.TryGetValue(mod, out ConfigEntry<bool> entry))
                    {
                        bool shouldStayEnabled = (mod.Enabled && mod.IsActive) || PendingRestoreSet.Contains(mod);
                        entry.Value = shouldStayEnabled;
                    }
                    SaveSettingsNoFlush(mod);
                }
                DirtySettings.Clear();
            }
            finally
            {
                _config.File.SaveOnConfigSet = previousSaveOnSet;
                try { _config.File.Save(); } catch { }
            }
        }

        private static void SaveSettingsNoFlush(Mod mod)
        {
            if (_config == null || mod == null || mod.Settings == null) return;

            string id = mod.GetType().Name;
            for (int i = 0; i < mod.Settings.Count; i++)
            {
                ModSetting setting = mod.Settings[i];
                if (setting == null || !setting.Saved) continue;
                try
                {
                    ConfigEntry<string> entry = _config.File.Bind(
                        SettingsSection,
                        id + "." + setting.Key,
                        setting.Serialize(),
                        setting.Title + " for \"" + mod.Name + "\".");
                    entry.Value = setting.Serialize();
                }
                catch { }
            }
        }

        /// <summary>
        /// Page name for a mod, from its attribute or its namespace. Flight
        /// mods share the Movement page ("Movement &amp; Flight").
        /// </summary>
        internal static string CategoryOf(Mod mod)
        {
            ModLayout.Place place;
            if (ModLayout.TryGet(mod, out place) && !string.IsNullOrEmpty(place.Page)) return place.Page;
            string raw = RawCategoryOf(mod);
            switch (raw)
            {
                case "Flight": return "Movement";
                case "Desktop": return "Tools";   // fewer tabs: Desktop is a card on Tools
                default: return raw;
            }
        }

        /// <summary>Tab title for a category key.</summary>
        internal static string DisplayName(string category)
        {
            return category == "Movement" ? "Movement & Flight" : category;
        }

        /// <summary>
        /// Group heading inside a page: the mod's own category when it was
        /// merged into another page (Flight), otherwise its source folder
        /// (e.g. World under Visual), otherwise the page itself.
        /// </summary>
        private static string GroupOf(Mod mod, string page)
        {
            string raw = RawCategoryOf(mod);
            if (raw != page) return raw;
            string space = mod.GetType().Namespace ?? string.Empty;
            int dot = space.LastIndexOf('.');
            string folder = dot >= 0 ? space.Substring(dot + 1) : space;
            if (string.IsNullOrEmpty(folder) || folder == "Mods" || folder == "Core") return page;
            return folder == page ? page : folder;
        }

        // Where each mod sits in the source (file and class order), so the
        // "Organized" order keeps related mods next to each other.
        private static readonly Dictionary<Mod, int> SourceOrder = new Dictionary<Mod, int>();

        /// <summary>
        /// The mods of one page, grouped and ordered by Settings → Mod order:
        /// 0 Organized (grouped, source order), 1 Alphabetical (flat A–Z),
        /// 2 Organized A–Z (grouped, A–Z inside each group).
        /// </summary>
        internal static List<KeyValuePair<string, List<Mod>>> OrderedIn(string category)
        {
            EnsureLoaded();
            int mode = _config != null ? _config.ModOrder.Value : 0;
            var mods = new List<Mod>();
            for (int i = 0; i < All.Count; i++)
            {
                if (CategoryOf(All[i]) == category) mods.Add(All[i]);
            }

            var result = new List<KeyValuePair<string, List<Mod>>>();
            if (mode == 1)
            {
                // All is already A–Z.
                result.Add(new KeyValuePair<string, List<Mod>>(string.Empty, mods));
                return result;
            }

            mods.Sort((a, b) => Source(a).CompareTo(Source(b)));
            var groups = new Dictionary<string, List<Mod>>();
            var order = new List<string>();
            for (int i = 0; i < mods.Count; i++)
            {
                string group = GroupOf(mods[i], category);
                List<Mod> list;
                if (!groups.TryGetValue(group, out list))
                {
                    list = new List<Mod>();
                    groups[group] = list;
                    order.Add(group);
                }
                list.Add(mods[i]);
            }

            // The page's own group first, then the others in source order.
            order.Sort((a, b) => a == category ? -1 : b == category ? 1 : 0);
            for (int i = 0; i < order.Count; i++)
            {
                List<Mod> list = groups[order[i]];
                if (mode == 2) list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
                result.Add(new KeyValuePair<string, List<Mod>>(order[i], list));
            }
            return result;
        }

        private static int Source(Mod mod)
        {
            int index;
            return SourceOrder.TryGetValue(mod, out index) ? index : int.MaxValue;
        }

        /// <summary>One group (sub-tab) of a page: its sub-groups, in menu order.</summary>
        internal sealed class LayoutGroup
        {
            public string Name;
            public int Order;
            public readonly List<KeyValuePair<string, List<Mod>>> Subs = new List<KeyValuePair<string, List<Mod>>>();
        }

        /// <summary>
        /// A page's mods organized by <see cref="ModLayout"/>: groups (sub-tabs)
        /// and sub-groups (sub-sub-tabs). Mod order follows Settings → Mod order.
        /// </summary>
        internal static List<LayoutGroup> LayoutIn(string category)
        {
            EnsureLoaded();
            int mode = _config != null ? _config.ModOrder.Value : 0;
            var mods = new List<Mod>();
            for (int i = 0; i < All.Count; i++)
            {
                if (CategoryOf(All[i]) == category) mods.Add(All[i]);
            }
            if (mode == 0) mods.Sort((a, b) => Order(a).CompareTo(Order(b)));
            // (All is already A–Z for the other modes.)

            var groups = new List<LayoutGroup>();
            for (int i = 0; i < mods.Count; i++)
            {
                ModLayout.Place place;
                bool known = ModLayout.TryGet(mods[i], out place);
                string groupName = known && !string.IsNullOrEmpty(place.Group) ? place.Group : "More";
                string subName = known ? place.Sub ?? string.Empty : string.Empty;
                int order = known ? place.Order : int.MaxValue;

                LayoutGroup group = groups.Find(g => g.Name == groupName);
                if (group == null)
                {
                    group = new LayoutGroup { Name = groupName, Order = order };
                    groups.Add(group);
                }
                group.Order = Math.Min(group.Order, order);
                int s = group.Subs.FindIndex(p => p.Key == subName);
                if (s < 0)
                {
                    group.Subs.Add(new KeyValuePair<string, List<Mod>>(subName, new List<Mod>()));
                    s = group.Subs.Count - 1;
                }
                group.Subs[s].Value.Add(mods[i]);
            }
            groups.Sort((a, b) => a.Order.CompareTo(b.Order));
            return groups;
        }

        private static int Order(Mod mod)
        {
            ModLayout.Place place;
            return ModLayout.TryGet(mod, out place) ? place.Order : 100000 + Source(mod);
        }

        /// <summary>
        /// Adds a page's mods as one section per group (each becomes a sub-tab);
        /// sub-groups become headings inside it (sub-sub-tabs in Dear ImGui).
        /// <paramref name="inTabs"/> puts every group under its own tab name
        /// (for pages like World that group sections by tab).
        /// </summary>
        internal static void AppendLayout(NonsensePage page, NonsenseMenuBehaviour menu, string category, bool inTabs)
        {
            List<LayoutGroup> groups = LayoutIn(category);
            for (int g = 0; g < groups.Count; g++)
            {
                LayoutGroup group = groups[g];
                NonsenseSection section = page.Section(group.Name, null);
                if (inTabs) section.InTab(group.Name);
                bool headers = group.Subs.Count > 1 || (group.Subs.Count == 1 && !string.IsNullOrEmpty(group.Subs[0].Key));
                for (int s = 0; s < group.Subs.Count; s++)
                {
                    string sub = group.Subs[s].Key;
                    if (headers) section.Subheader(string.IsNullOrEmpty(sub) ? "More" : sub);
                    List<Mod> list = group.Subs[s].Value;
                    for (int i = 0; i < list.Count; i++) AppendModRow(section, menu, list[i]);
                }
                if (section.Rows.Count == 0) page.Sections.Remove(section);
            }
        }

        /// <summary>Adds a page's mods to a section, with group sub-headers when there is more than one group.</summary>
        private static void AppendOrdered(NonsenseSection section, NonsenseMenuBehaviour menu, string category)
        {
            List<KeyValuePair<string, List<Mod>>> groups = OrderedIn(category);
            bool headers = groups.Count > 1;
            for (int g = 0; g < groups.Count; g++)
            {
                if (groups[g].Value.Count == 0) continue;
                if (headers && !string.IsNullOrEmpty(groups[g].Key)) section.Subheader(groups[g].Key);
                for (int i = 0; i < groups[g].Value.Count; i++)
                {
                    AppendModRow(section, menu, groups[g].Value[i]);
                }
            }
        }

        private static string RawCategoryOf(Mod mod)
        {
            if (mod == null) return "General";

            ModCategoryAttribute category = (ModCategoryAttribute)Attribute.GetCustomAttribute(
                mod.GetType(), typeof(ModCategoryAttribute));
            if (category != null && !string.IsNullOrEmpty(category.Name))
            {
                return category.Name;
            }

            string space = mod.GetType().Namespace ?? string.Empty;
            const string prefix = "NonsenseMenu.Mods";
            if (space.Length <= prefix.Length) return "General";
            if (!space.StartsWith(prefix, StringComparison.Ordinal)) return "General";

            string rest = space.Substring(prefix.Length).TrimStart('.');
            return string.IsNullOrEmpty(rest) ? "General" : rest;
        }

        private static int CompareCategories(string a, string b)
        {
            int orderA = Array.IndexOf(PreferredCategories, a);
            int orderB = Array.IndexOf(PreferredCategories, b);
            if (orderA < 0) orderA = PreferredCategories.Length;
            if (orderB < 0) orderB = PreferredCategories.Length;
            if (orderA != orderB) return orderA.CompareTo(orderB);
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Every discovered mod, for pages and overlays that list them.</summary>
        internal static IReadOnlyList<Mod> DiscoveredMods
        {
            get
            {
                EnsureLoaded();
                return All;
            }
        }

        /// <summary>Category pages, in discovery order (usually alphabetical).</summary>
        internal static List<string> Categories()
        {
            EnsureLoaded();
            return CategoryList;
        }

        internal static int CountIn(string category)
        {
            EnsureLoaded();
            int count = 0;
            for (int i = 0; i < All.Count; i++)
            {
                if (CategoryOf(All[i]) == category) count++;
            }
            return count;
        }

        internal static int EnabledCount
        {
            get
            {
                EnsureLoaded();
                int count = 0;
                for (int i = 0; i < All.Count; i++)
                {
                    if (All[i].Enabled) count++;
                }
                return count;
            }
        }

        internal static int ActiveCount
        {
            get
            {
                EnsureLoaded();
                int count = 0;
                for (int i = 0; i < All.Count; i++)
                {
                    if (All[i].IsActive) count++;
                }
                return count;
            }
        }

        /// <summary>Tag used by the sidebar tab for one module page.</summary>
        internal static string CategoryTag(string category)
        {
            return "nonsense.category." + (string.IsNullOrEmpty(category) ? "General" : category);
        }

        private static NonsenseIcon CategoryIcon(string category)
        {
            switch (category)
            {
                case "Overlays": return NonsenseIcon.Eye;
                case "Movement": return NonsenseIcon.Person;
                case "Visual": return NonsenseIcon.Eye;
                case "Fun": return NonsenseIcon.Sparkle;
                case "Snake": return NonsenseIcon.Sparkle;
                case "Tools": return NonsenseIcon.Gear;
                case "Flight": return NonsenseIcon.Recenter;
                case "Desktop": return NonsenseIcon.Sidebar;
                case "Performance": return NonsenseIcon.Sliders;
                case "Game": return NonsenseIcon.Gamepad;
                case "Player": return NonsenseIcon.Person;
                default: return NonsenseIcon.Layers;
            }
        }

        /// <summary>
        /// Builds one sidebar page for a single module category. Every mod in
        /// that category gets the usual one-switch row; the shared footer can
        /// disarm the whole registry.
        /// </summary>
        internal static void AppendCategoryMods(NonsensePage page, NonsenseMenuBehaviour menu, string category)
        {
            if (page == null) return;
            EnsureLoaded();

            // One section per group (sub-tab), sub-groups as headings inside.
            AppendLayout(page, menu, category, false);
        }

        internal static NonsensePage BuildCategoryPage(NonsenseMenuBehaviour menu, string category)
        {
            EnsureLoaded();

            int count = CountIn(category);
            var page = new NonsensePage(
                DisplayName(category),
                count + (count == 1 ? " mod in this module" : " mods in this module"),
                CategoryIcon(category));
            page.Tag = CategoryTag(category);

            AppendLayout(page, menu, category, false);
            if (page.Sections.Count == 0)
            {
                page.Section("Empty").Label("Nothing here", "No mods were discovered", "-");
            }
            return page;
        }

        /// <summary>
        /// Appends one compact mod row (state line, Enabled switch and optional
        /// settings gear) to an existing section. The Mods page and the Visual
        /// tab both use this so a mod has exactly one row implementation.
        /// </summary>
        internal static void AppendModRow(NonsenseSection section, NonsenseMenuBehaviour menu, Mod mod)
        {
            if (section == null || mod == null) return;

            Mod captured = mod;

            // One-shot action mods (especially keyboard-driven mods like Change Name,
            // Join Room Code, Custom Property) render their text fields / options inline
            // with a clean action Button instead of a toggle switch or hidden settings page.
            if (!captured.isToggle)
            {
                IReadOnlyList<ModSetting> settings = captured.Settings;
                for (int i = 0; i < settings.Count; i++)
                {
                    AddSettingRow(section, captured, settings[i]);
                }

                string btnText = ActionLabel(captured);
                if (string.IsNullOrEmpty(btnText) || btnText == "Run") btnText = "Apply";
                section.Button(
                    captured.Name,
                    "Click to run " + captured.Name,
                    btnText,
                    () => Trigger(captured),
                    true);
                return;
            }

            section.Mod(
                captured.Name,
                "Toggle mod",
                () => captured.Enabled,
                value => SetEffect(captured, value),
                () => captured.IsActive,
                () => Keybinds.Name(captured.Key),
                () =>
                {
                    if (menu != null) menu.BeginRebind(ModTarget(captured));
                },
                () => PressLabel(captured.PressType),
                () => CyclePress(captured),
                () => ActionLabel(captured),
                () => Trigger(captured),
                captured.isToggle,
                captured.HasSettings
                    ? (Action)(() =>
                    {
                        if (menu != null) menu.OpenModSettings(captured);
                    })
                    : null);
        }

        /// <summary>
        /// Turns a mod on or off from a plain feature toggle. On arms the mod
        /// and starts the effect in the same click; off stops the effect and
        /// disarms it, matching the other feature rows.
        /// </summary>
        internal static void SetEffect(Mod mod, bool value)
        {
            if (mod == null) return;
            if (value && ModdedRoomGuard.Refuse(mod)) return;

            try
            {
                if (value)
                {
                    mod.SetEnabled(true);
                    if (mod.isToggle) mod.SetActive(true);
                    else mod.ToggleActive();
                }
                else
                {
                    if (mod.isToggle) mod.SetActive(false);
                    mod.SetEnabled(false);
                }

                if (mod.isToggle && EnabledEntries.TryGetValue(mod, out ConfigEntry<bool> enabledEntry))
                {
                    enabledEntry.Value = mod.Enabled && mod.IsActive;
                    MarkSettingsDirty(mod);
                }
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Nonsense mod \"" + mod.Name + "\" failed to switch: " + exception);
            }
        }

        private static void SaveTurnedOff(Mod mod)
        {
            if (mod == null || !mod.isToggle) return;
            if (!EnabledEntries.TryGetValue(mod, out ConfigEntry<bool> entry) || !entry.Value) return;
            entry.Value = false;
            MarkSettingsDirty(mod);
        }

        /// <summary>Rebind target used by the menu for a mod's key row.</summary>
        private static string ModTarget(Mod mod)
        {
            return "mod:" + mod.GetType().Name;
        }

        internal static string SettingsTag(Mod mod)
        {
            return SettingsTagPrefix + (mod != null ? mod.GetType().Name : string.Empty);
        }

        internal static bool IsSettingsTag(string tag)
        {
            return !string.IsNullOrEmpty(tag) &&
                   tag.StartsWith(SettingsTagPrefix, StringComparison.Ordinal);
        }

        /// <summary>
        /// Builds the settings page behind a mod's gear. It contains the
        /// Enabled switch, the live Active state and any options the mod
        /// declares. The page is added to the existing window, so only one
        /// settings panel can be open and its scroll position survives value
        /// changes.
        /// </summary>
        internal static NonsensePage BuildSettingsPage(NonsenseMenuBehaviour menu, Mod mod)
        {
            if (mod == null) return null;

            var page = new NonsensePage(mod.Name + " settings",
                "Mod options", NonsenseIcon.Sliders);
            page.Tag = SettingsTag(mod);
            page.HiddenFromSidebar = true;

            Mod captured = mod;

            page.Section("State", "The row switch starts and stops this mod")
                .Toggle("Enabled", "Turn the mod on or off",
                    () => captured.Enabled,
                    value => SetEffect(captured, value))
                .LiveLabel("Active", captured.isToggle
                        ? "Effect currently running"
                        : "One-shot mods do not stay active",
                    () => captured.IsActive ? "ON" : "OFF",
                    () => captured.IsActive);

            if (captured.Settings != null && captured.Settings.Count > 0)
            {
                NonsenseSection options = page.Section("Options", "Settings declared by this mod");
                for (int i = 0; i < captured.Settings.Count; i++)
                {
                    AddSettingRow(options, captured, captured.Settings[i]);
                }
            }

            VrBindSetting pad;
            if (ControllerBinds.TryGetValue(captured, out pad))
            {
                VrBindSetting capturedPad = pad;
                page.Section("Controller bind", "A VR button that turns this mod on and off")
                    .Dropdown("Controller button",
                        "Any button, trigger, grip, stick click or stick push on either hand",
                        VrInput.ButtonNames,
                        () => Mathf.Clamp((int)capturedPad.Button, 0, VrInput.ButtonNames.Length - 1),
                        value => capturedPad.TrySet(VrInput.FromIndex(value)))
                    .LiveLabel("Button check",
                        "Which hand it is on, and whether it clashes with the menu, another mod or the game",
                        () => VrBinds.Describe(capturedPad.Button, capturedPad),
                        () => VrBinds.HasProblem(capturedPad.Button, capturedPad));
            }

            string category = CategoryOf(captured);
            page.Section("Module", "Back to this mod's tab")
                .Button("Back to " + category, "Return to the " + category + " module tab", "Back",
                    () => menu.OpenPage(CategoryTag(category), category), false);

            return page;
        }

        private static void AddSettingRow(NonsenseSection section, Mod mod, ModSetting setting)
        {
            if (setting == null) return;

            switch (setting.Kind)
            {
                case ModSettingKind.Toggle:
                    section.Toggle(setting.Title, setting.Description,
                        () => setting.GetBool(),
                        value =>
                        {
                            setting.SetBool(value);
                            MarkSettingsDirty(mod);
                        });
                    break;

                case ModSettingKind.Slider:
                    section.Slider(setting.Title, setting.Description,
                        setting.Min, setting.Max,
                        () => setting.GetFloat(),
                        value =>
                        {
                            setting.SetFloat(value);
                            MarkSettingsDirty(mod);
                        },
                        setting.Format ?? (value => value.ToString("0.##")));
                    break;

                case ModSettingKind.Stepper:
                    section.Stepper(setting.Title, setting.Description,
                        setting.MinInt, setting.MaxInt,
                        () => setting.GetInt(),
                        value =>
                        {
                            setting.SetInt(value);
                            MarkSettingsDirty(mod);
                        },
                        setting.Format == null ? null : (Func<int, string>)(value => setting.Format(value)));
                    break;

                case ModSettingKind.Dropdown:
                    section.Dropdown(setting.Title, setting.Description,
                        setting.Options,
                        () => Mathf.Clamp(setting.GetInt(), 0, Mathf.Max(0, setting.Options.Length - 1)),
                        value =>
                        {
                            setting.SetInt(value);
                            MarkSettingsDirty(mod);
                        });
                    break;

                case ModSettingKind.Info:
                    section.LiveLabel(setting.Title, setting.Description,
                        () => setting.GetText(),
                        () => setting.GetBool());
                    break;

                case ModSettingKind.Button:
                    section.Button(setting.Title, setting.Description,
                        setting.Options.Length > 0 ? setting.Options[0] : "Go",
                        () => setting.Press(), false);
                    break;

                case ModSettingKind.Color:
                    section.ColorWheel(setting.Title, setting.Description,
                        () => setting.GetColor(),
                        color =>
                        {
                            setting.SetColor(color);
                            MarkSettingsDirty(mod);
                        });
                    break;

                case ModSettingKind.Text:
                    section.TextField(setting.Title, setting.Description,
                        "Type here...", 200,
                        () => setting.GetText(),
                        value =>
                        {
                            setting.SetText(value);
                            MarkSettingsDirty(mod);
                        });
                    break;
            }
        }

        private static string PressLabel(ModPressType type)
        {
            return type == ModPressType.Double ? "Double" : "Single";
        }

        private static string ActionLabel(Mod mod)
        {
            if (!mod.isToggle) return "Run";
            if (!mod.Enabled) return "Locked";
            return mod.IsActive ? "Stop" : "Start";
        }

        /// <summary>Runs a one-shot mod with error reporting.</summary>
        private static void Run(Mod mod)
        {
            try
            {
                mod.Execute();
                Plugin.Log?.LogInfo("Nonsense mod executed: " + mod.Name);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Nonsense mod \"" + mod.Name + "\" failed: " + exception);
            }
        }

        /// <summary>Menu action button: toggles Active, or runs a one-shot.</summary>
        private static void Trigger(Mod mod)
        {
            // Turning a running toggle off is always allowed.
            if ((!mod.isToggle || !mod.IsActive) && ModdedRoomGuard.Refuse(mod)) return;

            try
            {
                if (mod.isToggle)
                {
                    if (!mod.Enabled)
                    {
                        NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
                        if (menu != null)
                        {
                            menu.ShowToast("Mod disabled", "Enable \"" + mod.Name + "\" before activating it.");
                        }
                        return;
                    }

                    mod.ToggleActive();
                }
                else
                {
                    // The menu's Run button works even before the mod is armed.
                    Run(mod);
                }
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Nonsense mod \"" + mod.Name + "\" action failed: " + exception);
            }
        }

        private static void CyclePress(Mod mod)
        {
            SetPressType(mod, mod.PressType == ModPressType.Double
                ? ModPressType.Single
                : ModPressType.Double);
        }

        /// <summary>Look up a discovered mod by its display name (case-insensitive).</summary>
        internal static Mod Find(string name)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(name)) return null;
            for (int i = 0; i < All.Count; i++)
            {
                if (string.Equals(All[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return All[i];
            }
            return null;
        }

        /// <summary>Look up a mod by its class name, used by "mod:TypeName" rebinds.</summary>
        internal static Mod FindByTypeName(string typeName)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(typeName)) return null;
            for (int i = 0; i < All.Count; i++)
            {
                if (string.Equals(All[i].GetType().Name, typeName, StringComparison.Ordinal))
                    return All[i];
            }
            return null;
        }

        internal static bool IsEnabledByName(string name)
        {
            Mod mod = Find(name);
            return mod != null && mod.Enabled;
        }

        internal static void SetEnabledByName(string name, bool value)
        {
            Mod mod = Find(name);
            if (mod == null) return;
            SetEffect(mod, value);
        }

        /// <summary>Stores a new key for a mod and writes it to the config file.</summary>
        internal static void SetKey(Mod mod, Key key)
        {
            if (mod == null) return;
            mod.Key = key;

            ConfigEntry<string> entry;
            if (KeyEntries.TryGetValue(mod, out entry))
            {
                try
                {
                    entry.Value = key.ToString();
                    if (_config != null) _config.File.Save();
                }
                catch (Exception exception)
                {
                    Plugin.Log?.LogWarning("Nonsense could not save the bind for \"" + mod.Name + "\": " + exception.Message);
                }
            }

            // A double-press sequence started on the old key must not carry over.
            LastDoublePress.Remove(key);
        }

        /// <summary>Stores the Single/Double choice for a mod and saves it.</summary>
        internal static void SetPressType(Mod mod, ModPressType type)
        {
            if (mod == null) return;
            mod.PressType = type;

            ConfigEntry<string> entry;
            if (PressEntries.TryGetValue(mod, out entry))
            {
                try
                {
                    entry.Value = type.ToString();
                    if (_config != null) _config.File.Save();
                }
                catch (Exception exception)
                {
                    Plugin.Log?.LogWarning("Nonsense could not save the press type for \"" + mod.Name + "\": " + exception.Message);
                }
            }
        }

        /// <summary>Turns a mod on or off, reporting failures instead of throwing into the UI.</summary>
        private static void SetEnabled(Mod mod, bool value)
        {
            try
            {
                mod.SetEnabled(value);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Nonsense mod \"" + mod.Name + "\" failed to switch: " + exception);
            }
        }

        internal static void DisableAll()
        {
            EnsureLoaded();
            ModdedRoomGuard.ClearSuspended();
            for (int i = 0; i < All.Count; i++)
            {
                try
                {
                    All[i].SetActive(false);
                    All[i].SetEnabled(false);
                    if (EnabledEntries.TryGetValue(All[i], out ConfigEntry<bool> entry))
                    {
                        entry.Value = false;
                    }
                }
                catch (Exception exception)
                {
                    Plugin.Log?.LogWarning("Nonsense mod disable failed: " + exception.Message);
                }
            }
            try { _config?.File?.Save(); } catch { }
        }

        /// <summary>
        /// Handles every mod keybind. Only key-down edges are used, so holding a
        /// key never repeats. Input is ignored while the player is typing in the
        /// menu search field or while the menu is waiting for a new bind.
        /// </summary>
        internal static void UpdateInput()
        {
            EnsureLoaded();
            ProcessPendingRestore();
            FlushSettings();
            if (All.Count == 0) return;

            NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
            if (menu != null && (menu.IsTyping || menu.IsRebinding)) return;

            UpdateControllerBinds();
            if (Keyboard.current == null) return;

            DoubleKeys.Clear();
            PressedKeys.Clear();

            // Keys claimed by an enabled Double-press mod suppress single-press
            // mods that share the same key, so one press can only mean one thing.
            for (int i = 0; i < All.Count; i++)
            {
                Mod mod = All[i];
                if (!mod.Enabled || mod.Key == Key.None) continue;
                if (mod.PressType == ModPressType.Double) DoubleKeys.Add(mod.Key);
            }

            for (int i = 0; i < All.Count; i++)
            {
                Mod mod = All[i];
                if (!mod.Enabled || mod.Key == Key.None) continue;

                Key key = mod.Key;
                if (PressedKeys.Contains(key)) continue;
                if (!Keybinds.Pressed(key)) continue;

                PressedKeys.Add(key);
                HandleKeyDown(key);
            }
        }

        /// <summary>
        /// Controller binds: a press flips the mod on or off (on works even
        /// when the mod is off, unlike the keyboard bind). Each bind only
        /// fires once per press, menu buttons never count, and Modded
        /// Protection still applies through <see cref="SetEffect"/>.
        /// </summary>
        private static void UpdateControllerBinds()
        {
            if (!VrInput.VrActive) return;
            for (int i = 0; i < All.Count; i++)
            {
                Mod mod = All[i];
                VrBindSetting pad;
                if (!ControllerBinds.TryGetValue(mod, out pad) || pad.Button == VrButton.None) continue;
                if (!pad.Pressed()) continue;

                try
                {
                    bool running = mod.isToggle ? (mod.Enabled && mod.IsActive) : false;
                    SetEffect(mod, !running);
                    if (mod.isToggle)
                    {
                        bool nowOn = mod.Enabled && mod.IsActive;
                        if (nowOn != running)
                        {
                            Notify(mod.Name, nowOn ? "On" : "Off");
                            if (GorillaTagger.Instance != null)
                                GorillaTagger.Instance.StartVibration(VrInput.HandOf(pad.Button) == "Left hand", 0.25f, 0.05f);
                        }
                    }
                }
                catch (Exception exception)
                {
                    Plugin.Log?.LogError("Nonsense mod \"" + mod.Name + "\" controller bind failed: " + exception);
                }
            }
        }

        private static void Notify(string title, string message)
        {
            NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
            if (menu != null) menu.ShowToast(title, message);
        }

        private static void HandleKeyDown(Key key)
        {
            float now = Time.unscaledTime;

            if (DoubleKeys.Contains(key))
            {
                float last;
                bool isDouble = LastDoublePress.TryGetValue(key, out last) &&
                                now - last <= CurrentDoublePressWindow();

                if (!isDouble)
                {
                    // First tap: remember it, but do nothing yet.
                    LastDoublePress[key] = now;
                    return;
                }

                // Consume the pair so a third tap starts a new sequence.
                LastDoublePress[key] = -1000f;

                for (int i = 0; i < All.Count; i++)
                {
                    Mod mod = All[i];
                    if (mod.Enabled && mod.Key == key && mod.PressType == ModPressType.Double)
                    {
                        ActivateFromBind(mod);
                    }
                }
                return;
            }

            for (int i = 0; i < All.Count; i++)
            {
                Mod mod = All[i];
                if (mod.Enabled && mod.Key == key && mod.PressType == ModPressType.Single)
                {
                    ActivateFromBind(mod);
                }
            }
        }

        private static float CurrentDoublePressWindow()
        {
            return _config != null ? _config.DoublePressWindow.Value : FallbackDoublePressWindow;
        }

        private static void ActivateFromBind(Mod mod)
        {
            if ((!mod.isToggle || !mod.IsActive) && ModdedRoomGuard.Refuse(mod)) return;

            try
            {
                mod.ToggleActive();
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Nonsense mod \"" + mod.Name + "\" keybind failed: " + exception);
            }
        }

        /// <summary>Called by <see cref="ModHost"/> every frame.</summary>
        internal static void Tick(bool late)
        {
            if (!late) ModdedRoomGuard.Tick(All);

            for (int i = 0; i < All.Count; i++)
            {
                Mod mod = All[i];
                if (!mod.Enabled) continue;

                // A toggle mod runs only while its effect is Active. One-shot
                // mods keep their per-frame hooks available once armed.
                if (mod.isToggle && !mod.IsActive) continue;

                try
                {
                    if (late) mod.LateUpdate();
                    else mod.Update();

                    // Success: reset failure tracking
                    mod._failureCount = 0;
                    mod._firstFailureTime = 0f;
                }
                catch (Exception exception)
                {
                    float now = UnityEngine.Time.time;
                    const float GracePeriod = 2f;

                    // Track first failure
                    if (mod._failureCount == 0)
                    {
                        mod._firstFailureTime = now;
                        Plugin.Log?.LogWarning($"Nonsense mod \"{mod.Name}\" threw: {exception}");
                    }

                    mod._failureCount++;

                    // Check if grace period expired
                    if (now - mod._firstFailureTime >= GracePeriod)
                    {
                        Plugin.Log?.LogError($"Nonsense mod \"{mod.Name}\" failed {mod._failureCount} times, disabling: {exception}");
                        
                        try 
                        { 
                            mod.SetEnabled(false); 
                        }
                        catch (Exception disableEx)
                        {
                            Plugin.Log?.LogError($"Failed to disable mod \"{mod.Name}\": {disableEx}");
                        }

                        try
                        {
                            ModKit.Notify(mod.Name, "Turned off after repeated errors. See the BepInEx log.");
                        }
                        catch (Exception notifyEx)
                        {
                            Plugin.Log?.LogError($"Failed to notify about mod \"{mod.Name}\" disable: {notifyEx}");
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Drives enabled mods. Lives on the plugin root so it survives map loads.
    /// </summary>
    internal sealed class ModHost : MonoBehaviour
    {
        private void Update()
        {
            ModRegistry.UpdateInput();
            ModRegistry.Tick(false);
            GameApi.VerifyWhenReady();
        }

        private void LateUpdate()
        {
            ModRegistry.Tick(true);
        }
    }
}
