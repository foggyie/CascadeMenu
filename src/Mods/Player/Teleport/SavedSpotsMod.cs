using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NonsenseMenu.Mods.Core;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Named teleport spots. Your own saves (kept in
    /// BepInEx/config/NonsenseMenu/spots.txt) plus preset spots found in the
    /// maps you have loaded (the game's zone markers). Pick one with
    /// ◀ / ▶ and press Go; you never land inside a wall.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class SavedSpotsMod : Mod
    {
        private struct Spot
        {
            public string Name;
            public Vector3 Position;
            public bool Preset;
        }

        private readonly List<Spot> _mine = new List<Spot>();
        private readonly List<Spot> _presets = new List<Spot>();
        private int _selected;
        private bool _showPresets = true;
        private string _newName = string.Empty;
        private bool _loaded;
        private float _nextPresetScan;

        private static string FilePath
        {
            get { return Path.Combine(BepInEx.Paths.ConfigPath, "NonsenseMenu", "spots.txt"); }
        }

        public SavedSpotsMod()
        {
            Name = "Saved Spots";
            isToggle = false;
            AddSetting(ModSetting.Info("selected", "Spot", "The spot Go teleports to", Selected));
            AddSetting(ModSetting.Button("prev", "Previous spot", "Pick the spot before", "◀", () => Step(-1)));
            AddSetting(ModSetting.Button("next", "Next spot", "Pick the next spot", "▶", () => Step(1)));
            AddSetting(ModSetting.Button("go", "Go", "Teleport to the picked spot", "Go", Execute));
            AddSetting(ModSetting.Text("name", "Name", "Name for a new spot (empty = Spot N)", () => _newName, v => _newName = v ?? string.Empty));
            AddSetting(ModSetting.Button("save", "Save here", "Save where you are now under that name", "Save", SaveHere));
            AddSetting(ModSetting.Button("delete", "Delete spot", "Delete the picked spot (your own spots only)", "Delete", DeleteSelected));
            AddSetting(ModSetting.Toggle("presets", "Map presets", "Also list spots found in the loaded maps",
                () => _showPresets, v => { _showPresets = v; _selected = 0; }));
            AddSetting(ModSetting.Button("back", "Go back", "Back to where you were before the last teleport", "Back", SafeTeleport.Back));
        }

        public override void Execute()
        {
            List<Spot> all = All();
            if (all.Count == 0)
            {
                ModKit.Notify("Spots", "No spots yet: type a name and press Save here");
                return;
            }
            Spot spot = all[Mathf.Clamp(_selected, 0, all.Count - 1)];
            SafeTeleport.Go(TeleportToPositionMod.Unstuck(spot.Position));
            ModKit.Notify("Spots", "→ " + spot.Name);
        }

        // -----------------------------------------------------------------
        private List<Spot> All()
        {
            Load();
            if (_showPresets && Time.unscaledTime >= _nextPresetScan) ScanPresets();
            var all = new List<Spot>(_mine);
            if (_showPresets) all.AddRange(_presets);
            return all;
        }

        private string Selected()
        {
            List<Spot> all = All();
            if (all.Count == 0) return "None saved";
            _selected = Mathf.Clamp(_selected, 0, all.Count - 1);
            Spot s = all[_selected];
            return (_selected + 1) + "/" + all.Count + "  " + s.Name + (s.Preset ? " (map)" : string.Empty);
        }

        private void Step(int delta)
        {
            List<Spot> all = All();
            if (all.Count == 0) return;
            _selected = (_selected + delta + all.Count) % all.Count;
            ModKit.Notify("Spots", Selected());
        }

        private void SaveHere()
        {
            Load();
            string name = string.IsNullOrEmpty(_newName) || _newName.Trim().Length == 0
                ? "Spot " + (_mine.Count + 1)
                : _newName.Trim().Replace("|", "/");
            _mine.Add(new Spot { Name = name, Position = SafeTeleport.Here });
            _selected = _mine.Count - 1;
            _newName = string.Empty;
            Save();
            ModKit.Notify("Spots", "Saved \"" + name + "\"");
        }

        private void DeleteSelected()
        {
            List<Spot> all = All();
            if (all.Count == 0) return;
            Spot s = all[Mathf.Clamp(_selected, 0, all.Count - 1)];
            if (s.Preset)
            {
                ModKit.Notify("Spots", "Map presets cannot be deleted");
                return;
            }
            _mine.RemoveAt(Mathf.Clamp(_selected, 0, _mine.Count - 1));
            _selected = Mathf.Max(0, _selected - 1);
            Save();
            ModKit.Notify("Spots", "Deleted \"" + s.Name + "\"");
        }

        /// <summary>Preset spots: the game's zone markers in the loaded maps (walking into them is normal play).</summary>
        private void ScanPresets()
        {
            _nextPresetScan = Time.unscaledTime + 5f;
            _presets.Clear();
            var used = new HashSet<string>();
            GorillaSetZoneTrigger[] triggers = UnityEngine.Object.FindObjectsByType<GorillaSetZoneTrigger>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < triggers.Length; i++)
            {
                GorillaSetZoneTrigger t = triggers[i];
                if (t == null || !t.gameObject.scene.IsValid() || !t.gameObject.activeInHierarchy) continue;
                string name = Pretty(t.gameObject.name);
                if (!used.Add(name)) continue;
                _presets.Add(new Spot { Name = name, Position = t.transform.position, Preset = true });
            }
            _presets.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        }

        /// <summary>"TreeRoomSpawnForestZone" → "Tree Room Spawn Forest Zone".</summary>
        private static string Pretty(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Spot";
            var sb = new System.Text.StringBuilder(raw.Length + 8);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == '_') { sb.Append(' '); continue; }
                if (i > 0 && char.IsUpper(c) && char.IsLower(raw[i - 1])) sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        private void Load()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    string[] bits = line.Split('|');
                    if (bits.Length != 4) continue;
                    float x, y, z;
                    if (!float.TryParse(bits[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                        !float.TryParse(bits[2], NumberStyles.Float, CultureInfo.InvariantCulture, out y) ||
                        !float.TryParse(bits[3], NumberStyles.Float, CultureInfo.InvariantCulture, out z)) continue;
                    _mine.Add(new Spot { Name = bits[0], Position = new Vector3(x, y, z) });
                }
            }
            catch (Exception e) { Debug.LogWarning("[Nonsense] Could not read spots: " + e.Message); }
        }

        private void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var lines = new List<string>(_mine.Count);
                foreach (Spot s in _mine)
                {
                    lines.Add(s.Name + "|" + s.Position.x.ToString("0.###", CultureInfo.InvariantCulture) + "|" +
                              s.Position.y.ToString("0.###", CultureInfo.InvariantCulture) + "|" +
                              s.Position.z.ToString("0.###", CultureInfo.InvariantCulture));
                }
                File.WriteAllLines(FilePath, lines.ToArray());
            }
            catch (Exception e) { Debug.LogWarning("[Nonsense] Could not save spots: " + e.Message); }
        }
    }
}
