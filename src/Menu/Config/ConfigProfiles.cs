using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using NonsenseMenu.Mods.Core;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// Named copies of your whole Nonsense config (mods, binds, look, layout).
    /// Save writes the current settings to Profiles/&lt;name&gt;.cfg; Load copies one
    /// back and re-applies it right away. The profile you are on is remembered.
    /// </summary>
    internal static class ConfigProfiles
    {
        private static MenuConfig _config;

        internal static string Folder
        {
            get
            {
                string root = !string.IsNullOrEmpty(Paths.ConfigPath)
                    ? Paths.ConfigPath
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BepInEx", "config");
                return Path.Combine(root, "NonsenseMenu", "Profiles");
            }
        }

        internal static void Initialize(MenuConfig config)
        {
            _config = config;
        }

        internal static string Current
        {
            get { return _config != null && !string.IsNullOrEmpty(_config.CurrentProfile.Value) ? _config.CurrentProfile.Value : "Default"; }
        }

        internal static List<string> List()
        {
            var names = new List<string>();
            try
            {
                if (Directory.Exists(Folder))
                {
                    foreach (string file in Directory.GetFiles(Folder, "*.cfg"))
                        names.Add(Path.GetFileNameWithoutExtension(file));
                }
            }
            catch { }
            if (!names.Contains(Current)) names.Add(Current);
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        internal static string Clean(string name)
        {
            name = (name ?? string.Empty).Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c.ToString(), string.Empty);
            if (name.Length > 32) name = name.Substring(0, 32);
            return name;
        }

        private static string PathOf(string name)
        {
            return Path.Combine(Folder, Clean(name) + ".cfg");
        }

        /// <summary>Saves everything as <paramref name="name"/> and makes it the current profile.</summary>
        internal static bool Save(string name, out string error)
        {
            error = null;
            name = Clean(name);
            if (_config == null || name.Length == 0) { error = "Type a name first."; return false; }
            try
            {
                Directory.CreateDirectory(Folder);
                _config.CurrentProfile.Value = name;
                ModRegistry.SaveAll();
                _config.File.Save();
                File.Copy(_config.File.ConfigFilePath, PathOf(name), true);
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        /// <summary>Loads a saved profile and applies it now (mods, binds, look).</summary>
        internal static bool Load(string name, out string error)
        {
            error = null;
            name = Clean(name);
            string path = PathOf(name);
            if (_config == null || !File.Exists(path)) { error = "That profile has not been saved yet."; return false; }
            try
            {
                File.Copy(path, _config.File.ConfigFilePath, true);
                _config.File.Reload();
                _config.CurrentProfile.Value = name;
                ModRegistry.ReloadFromConfig();
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        internal static bool Delete(string name, out string error)
        {
            error = null;
            try
            {
                string path = PathOf(name);
                if (File.Exists(path)) File.Delete(path);
                if (_config != null && string.Equals(Current, Clean(name), StringComparison.OrdinalIgnoreCase))
                    _config.CurrentProfile.Value = "Default";
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }
    }

    /// <summary>Mods you starred: shown as quick switches at the top of the menu.</summary>
    internal static class Favorites
    {
        private static MenuConfig _config;
        private static readonly List<string> Names = new List<string>();
        private static string _loaded;

        internal static void Initialize(MenuConfig config)
        {
            _config = config;
        }

        private static void Sync()
        {
            string value = _config != null ? _config.FavoriteMods.Value ?? string.Empty : string.Empty;
            if (value == _loaded) return;
            _loaded = value;
            Names.Clear();
            foreach (string part in value.Split('|'))
            {
                string name = part.Trim();
                if (name.Length > 0 && !Names.Contains(name)) Names.Add(name);
            }
        }

        internal static List<Mod> Mods()
        {
            Sync();
            var mods = new List<Mod>();
            for (int i = 0; i < Names.Count; i++)
            {
                Mod mod = ModRegistry.Find(Names[i]);
                if (mod != null) mods.Add(mod);
            }
            return mods;
        }

        internal static bool Contains(string modName)
        {
            Sync();
            return !string.IsNullOrEmpty(modName) && Names.Contains(modName);
        }

        internal static void Toggle(string modName)
        {
            if (_config == null || string.IsNullOrEmpty(modName)) return;
            Sync();
            if (!Names.Remove(modName)) Names.Add(modName);
            _config.FavoriteMods.Value = string.Join("|", Names.ToArray());
            _loaded = _config.FavoriteMods.Value;
        }
    }
}
