using System;
using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using UnityEngine;
using UnityEngine.Playables;

namespace NonsenseMenu.Mods.Game
{
    /// <summary>
    /// The December 2026 item spawners (GlobalGameEntitySpawner): stations that
    /// put an item in your hand. This lists the spawners of the map you are in,
    /// lets you pick one, go to it, or have it put its item in your hand from
    /// where you are. It uses the spawner's own SpawnInHand, so the game's
    /// cooldown and the zone's checks still apply (no spamming).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class ItemSpawnerMod : Mod
    {
        private readonly List<GlobalGameEntitySpawner> _spawners = new List<GlobalGameEntitySpawner>();
        private float _nextFind;
        private int _picked = -1;   // -1 = always the nearest

        public ItemSpawnerMod()
        {
            Name = "Item Spawners";
            isToggle = false;
            AddSetting(ModSetting.Info("which", "Spawner", "The spawner the buttons use", PickedText));
            AddSetting(ModSetting.Button("next", "Next spawner", "Pick the next spawner in this map", "Next", () => Step(1)));
            AddSetting(ModSetting.Button("prev", "Previous spawner", "Pick the previous spawner", "Back", () => Step(-1)));
            AddSetting(ModSetting.Button("near", "Use the nearest", "Always use the spawner closest to you", "Nearest", () => _picked = -1));
            AddSetting(ModSetting.Button("hand", "Spawn in my hand", "Ask the spawner for its item, into your free hand", "Spawn", SpawnInHand));
            AddSetting(ModSetting.Button("go", "Go to spawner", "Teleport next to the spawner", "Go", GoTo));
            AddSetting(ModSetting.Info("all", "In this map", "Spawners found and what they give", ListText));
        }

        public override void Execute()
        {
            SpawnInHand();
        }

        private List<GlobalGameEntitySpawner> Spawners()
        {
            if (Time.unscaledTime >= _nextFind)
            {
                _nextFind = Time.unscaledTime + 2f;
                _spawners.Clear();
                foreach (GlobalGameEntitySpawner s in UnityEngine.Object.FindObjectsByType<GlobalGameEntitySpawner>(FindObjectsSortMode.InstanceID))
                {
                    if (s != null && s.isActiveAndEnabled) _spawners.Add(s);
                }
                if (_picked >= _spawners.Count) _picked = -1;
            }
            _spawners.RemoveAll(s => s == null);
            return _spawners;
        }

        private GlobalGameEntitySpawner Current()
        {
            List<GlobalGameEntitySpawner> all = Spawners();
            if (all.Count == 0) return null;
            if (_picked >= 0 && _picked < all.Count) return all[_picked];
            Vector3 here = SafeTeleport.Here;
            GlobalGameEntitySpawner best = null;
            float bestDistance = float.MaxValue;
            foreach (GlobalGameEntitySpawner s in all)
            {
                float d = (s.transform.position - here).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = s;
                }
            }
            return best;
        }

        private void Step(int by)
        {
            List<GlobalGameEntitySpawner> all = Spawners();
            if (all.Count == 0)
            {
                ModKit.Notify("Item Spawners", "No spawners in this map");
                return;
            }
            int from = _picked >= 0 ? _picked : all.IndexOf(Current());
            _picked = ((from + by) % all.Count + all.Count) % all.Count;
            ModKit.Notify("Item Spawners", PickedText());
        }

        private void SpawnInHand()
        {
            GlobalGameEntitySpawner spawner = Current();
            if (spawner == null)
            {
                ModKit.Notify("Item Spawners", "No spawners in this map");
                return;
            }
            GameEntityManager manager = GameEntityManager.activeManager;
            if (manager == null || !manager.IsZoneActive())
            {
                ModKit.Notify("Item Spawners", "Its zone isn't running here yet: go to it first");
                return;
            }
            try
            {
                spawner.SpawnInHand();
                ModKit.Notify("Item Spawners", "Asked " + Gives(spawner) + " for your hand (one per cooldown, needs a free hand)");
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Item Spawners: " + e.Message);
                ModKit.Notify("Item Spawners", "That spawner didn't answer");
            }
        }

        private void GoTo()
        {
            GlobalGameEntitySpawner spawner = Current();
            if (spawner == null)
            {
                ModKit.Notify("Item Spawners", "No spawners in this map");
                return;
            }
            Vector3 target = spawner.transform.position;
            Vector3 away = SafeTeleport.Here - target;
            away.y = 0f;
            target += (away.sqrMagnitude > 0.01f ? away.normalized : spawner.transform.forward) * 0.7f;
            RaycastHit hit;
            Vector3 feet = Physics.Raycast(target + Vector3.up * 0.5f, Vector3.down, out hit, 6f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? SafeTeleport.FeetAt(hit.point, hit.normal, 0.05f)
                : target;
            SafeTeleport.GoFeet(feet);
        }

        private static string Gives(GlobalGameEntitySpawner spawner)
        {
            var names = new List<string>();
            try
            {
                IReadOnlyList<GlobalGameEntitySpawner.WeightedSpawn> spawns = spawner.Spawns;
                if (spawns != null)
                {
                    for (int i = 0; i < spawns.Count && names.Count < 3; i++)
                    {
                        if (spawns[i].prefab != null && spawns[i].weight > 0f) names.Add(Clean(spawns[i].prefab.name));
                    }
                }
            }
            catch { }
            return names.Count > 0 ? string.Join(" / ", names) : Clean(spawner.name);
        }

        private static string Clean(string name)
        {
            return string.IsNullOrEmpty(name) ? "?" : name.Replace("(Clone)", string.Empty).Replace('_', ' ').Trim();
        }

        private string PickedText()
        {
            GlobalGameEntitySpawner s = Current();
            if (s == null) return "none in this map";
            float d = Vector3.Distance(s.transform.position, SafeTeleport.Here);
            string which = _picked >= 0 ? "#" + (_picked + 1) + " of " + _spawners.Count : "nearest";
            return Gives(s) + " (" + which + ", " + d.ToString("0") + " m)";
        }

        private string ListText()
        {
            List<GlobalGameEntitySpawner> all = Spawners();
            if (all.Count == 0) return "none";
            var parts = new List<string>();
            for (int i = 0; i < all.Count && i < 6; i++) parts.Add((i + 1) + ". " + Gives(all[i]));
            if (all.Count > 6) parts.Add("+" + (all.Count - 6) + " more");
            return string.Join("\n", parts);
        }
    }

    /// <summary>
    /// Cutscenes from the update that the game marks as skippable (a
    /// TimelineSkipper is set on them): skip to the end, now or every time one
    /// starts. Only changes your game.
    /// </summary>
    [PluginToggleable]
    [ModCategory("World")]
    public sealed class SkipCutscenesMod : Mod
    {
        private float _nextCheck;
        private int _skipped;

        public SkipCutscenesMod()
        {
            Name = "Skip Cutscenes";
            isToggle = true;
            AddSetting(ModSetting.Button("now", "Skip now", "Skip every skippable cutscene that is playing", "Skip",
                () => Notify(SkipAll())));
            AddSetting(ModSetting.Info("count", "Skipped", "Cutscenes skipped since turned on", () => _skipped.ToString()));
        }

        public override void OnEnable()
        {
            _skipped = 0;
        }

        public override void Update()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.5f;
            _skipped += SkipAll();
        }

        private static int SkipAll()
        {
            int count = 0;
            try
            {
                foreach (TimelineSkipper skipper in UnityEngine.Object.FindObjectsByType<TimelineSkipper>(FindObjectsSortMode.None))
                {
                    PlayableDirector director = skipper != null ? skipper.director : null;
                    if (director == null || director.state != PlayState.Playing) continue;
                    if (director.duration <= 0.1 || director.time >= director.duration - 0.1) continue;
                    skipper.SkipToEnd();
                    count++;
                }
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Skip Cutscenes: " + e.Message);
            }
            return count;
        }

        private static void Notify(int count)
        {
            ModKit.Notify("Skip Cutscenes", count > 0 ? "Skipped " + count : "No skippable cutscene is playing");
        }
    }
    /// <summary>
    /// Shared Blocks (Monke Blocks) from the update: the game's own "back to
    /// the lobby" return point, without needing the watch. Uses the game's
    /// SMBReturnWatchArea.TryReturnToLobby, so it only works where the game
    /// would offer it (in the shared / featured blocks rooms). Only moves you.
    /// </summary>
    [ModCategory("World")]
    public sealed class SharedBlocksReturnMod : Mod
    {
        public SharedBlocksReturnMod()
        {
            Name = "Back to Shared Blocks Lobby";
            isToggle = false;
            AddSetting(ModSetting.Info("where", "Available", "The game offers the return here",
                () => Available() ? "Yes" : "No: only inside Shared Blocks / featured builds"));
        }

        public override void Execute()
        {
            bool done = false;
            try { done = GorillaTagScripts.Builder.SMBReturnWatchArea.TryReturnToLobby(); }
            catch (Exception e) { Plugin.Log?.LogWarning("Shared Blocks return: " + e.Message); }
            ModKit.Notify("Shared Blocks", done ? "Back at the lobby" : "Only works inside Shared Blocks or a featured build");
        }

        private static bool Available()
        {
            try { return GorillaTagScripts.Builder.SMBReturnWatchArea.IsWatchActive; }
            catch { return false; }
        }
    }
}
