using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Desktop;
using NonsenseMenu.Mods.Flight;
using NonsenseMenu.Mods.Fun;
using NonsenseMenu.Mods.Game;
using NonsenseMenu.Mods.Movement;
using NonsenseMenu.Mods.Performance;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Snake;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Visual;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// Small session store for page-only controls. Replace these values with your own
    /// mod settings when wiring Nonsense pages to real features.
    /// </summary>
    internal sealed class MenuState
    {
        private readonly Dictionary<string, bool> _bools = new Dictionary<string, bool>();
        private readonly Dictionary<string, float> _floats = new Dictionary<string, float>();
        private readonly Dictionary<string, int> _ints = new Dictionary<string, int>();

        public bool GetBool(string key, bool fallback = false)
        {
            bool value;
            return _bools.TryGetValue(key, out value) ? value : fallback;
        }

        public void SetBool(string key, bool value)
        {
            _bools[key] = value;
        }

        public float GetFloat(string key, float fallback = 0f)
        {
            float value;
            return _floats.TryGetValue(key, out value) ? value : fallback;
        }

        public void SetFloat(string key, float value)
        {
            _floats[key] = value;
        }

        public int GetInt(string key, int fallback = 0)
        {
            int value;
            return _ints.TryGetValue(key, out value) ? value : fallback;
        }

        public void SetInt(string key, int value)
        {
            _ints[key] = value;
        }
    }
}
