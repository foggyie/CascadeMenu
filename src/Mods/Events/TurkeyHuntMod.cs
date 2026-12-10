using System.Collections.Generic;
using CascadeMenu.Mods.Core;
using CascadeMenu.Mods.Player;
using GorillaTagScripts.ScavengerHunt;
using UnityEngine;

namespace CascadeMenu.Mods.Game
{
    /// <summary>
    /// Scavenger hunts (the Tiny Turkeys of the Thanksgiving event and any
    /// other hunt the game has loaded). Every target is listed by the game's
    /// ScavengerManager; collecting goes through the same Collect() call a
    /// grab does, so it saves to your account like a normal find.
    /// </summary>
    [PluginToggleable]
    [ModCategory("World")]
    public sealed class TurkeyHuntMod : Mod
    {
        private readonly Queue<ScavengerTarget> _queue = new Queue<ScavengerTarget>();
        private float _nextCollect;
        private int _cursor;
        private float _gap = 0.4f;

        public TurkeyHuntMod()
        {
            Name = "Turkey Hunt";
            isToggle = false;
            AddSetting(ModSetting.Info("progress", "Found", "Targets found / total, per hunt", Progress));
            AddSetting(ModSetting.Button("all", "Collect all", "Collect every target that is not found yet (one by one)",
                "Collect all", CollectAll));
            AddSetting(ModSetting.Button("next", "Go to next", "Teleport to the next target you have not found",
                "Go", GoToNext));
            AddSetting(ModSetting.Button("here", "Collect nearest", "Collect the closest target you have not found",
                "Collect", CollectNearest));
            AddSetting(ModSetting.Slider("gap", "Delay between finds", "Seconds between each collect (saves are sent one at a time)",
                0.2f, 2f, () => _gap, v => _gap = v, v => v.ToString("0.0") + " s"));
        }

        public override void Execute()
        {
            CollectAll();
        }

        public override void Update()
        {
            if (_queue.Count == 0 || Time.unscaledTime < _nextCollect) return;
            _nextCollect = Time.unscaledTime + _gap;
            ScavengerTarget target = _queue.Dequeue();
            if (Collect(target) && _queue.Count == 0) ModKit.Notify("Turkey Hunt", "All targets collected. " + Progress());
        }

        // -----------------------------------------------------------------
        // FindObjectsOfTypeAll scans every object in the game: only every few seconds.
        private static ScavengerTarget[] _all = new ScavengerTarget[0];
        private static float _nextFind;
        private string _progress = string.Empty;
        private float _nextProgress;

        private static ScavengerTarget[] AllTargets()
        {
            if (Time.unscaledTime >= _nextFind)
            {
                _nextFind = Time.unscaledTime + 3f;
                _all = Object.FindObjectsByType<ScavengerTarget>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            }
            return _all;
        }

        private static List<ScavengerTarget> Targets(bool missingOnly)
        {
            var list = new List<ScavengerTarget>();
            ScavengerManager manager = ScavengerManager.Instance;
            ScavengerTarget[] all = AllTargets();
            for (int i = 0; i < all.Length; i++)
            {
                ScavengerTarget t = all[i];
                if (t == null || !t.gameObject.scene.IsValid()) continue; // skip prefabs / assets
                if (missingOnly && manager != null && Safe(() => manager.IsCollected(t))) continue;
                list.Add(t);
            }
            return list;
        }

        private static bool Safe(System.Func<bool> f)
        {
            try { return f(); } catch { return false; }
        }

        /// <summary>The "Found" row is drawn every frame: rebuild its text once a second.</summary>
        private string Progress()
        {
            if (Time.unscaledTime < _nextProgress && _progress.Length > 0) return _progress;
            _nextProgress = Time.unscaledTime + 1f;
            _progress = BuildProgress();
            return _progress;
        }

        private string BuildProgress()
        {
            ScavengerManager manager = ScavengerManager.Instance;
            if (manager == null) return "Hunt not loaded yet";
            var total = new Dictionary<string, int>();
            var found = new Dictionary<string, int>();
            List<ScavengerTarget> all = Targets(false);
            for (int i = 0; i < all.Count; i++)
            {
                string hunt = string.IsNullOrEmpty(all[i].HuntName) ? "Hunt" : all[i].HuntName;
                int n;
                total.TryGetValue(hunt, out n);
                total[hunt] = n + 1;
                if (Safe(() => manager.IsCollected(all[i])))
                {
                    found.TryGetValue(hunt, out n);
                    found[hunt] = n + 1;
                }
            }
            if (total.Count == 0) return "No targets in the loaded maps";
            var parts = new List<string>();
            foreach (KeyValuePair<string, int> pair in total)
            {
                int f;
                found.TryGetValue(pair.Key, out f);
                parts.Add(pair.Key + ": " + f + "/" + pair.Value);
            }
            return string.Join("  ·  ", parts.ToArray());
        }

        private void CollectAll()
        {
            if (ScavengerManager.Instance == null)
            {
                ModKit.Notify("Turkey Hunt", "The hunt has not loaded yet (log in first)");
                return;
            }
            List<ScavengerTarget> missing = Targets(true);
            if (missing.Count == 0)
            {
                ModKit.Notify("Turkey Hunt", "Nothing left to collect in the loaded maps. " + Progress());
                return;
            }
            _queue.Clear();
            for (int i = 0; i < missing.Count; i++) _queue.Enqueue(missing[i]);
            _nextCollect = 0f;
            ModKit.Notify("Turkey Hunt", "Collecting " + missing.Count + " target(s)...");
        }

        private void CollectNearest()
        {
            ScavengerTarget nearest = Nearest();
            if (nearest == null)
            {
                ModKit.Notify("Turkey Hunt", "Nothing left to collect nearby");
                return;
            }
            if (Collect(nearest)) ModKit.Notify("Turkey Hunt", "Collected " + Label(nearest) + ". " + Progress());
        }

        private void GoToNext()
        {
            List<ScavengerTarget> missing = Targets(true);
            if (missing.Count == 0)
            {
                ModKit.Notify("Turkey Hunt", "Nothing left to find in the loaded maps");
                return;
            }
            _cursor = (_cursor + 1) % missing.Count;
            ScavengerTarget target = missing[_cursor];
            Vector3 spot = target.transform.position;
            SafeTeleport.Go(SafeTeleport.Landing(spot + Vector3.up * 0.2f, Vector3.up, 0.6f));
            ModKit.Notify("Turkey Hunt", "→ " + Label(target) + " (" + (_cursor + 1) + "/" + missing.Count + ")" +
                                         (target.gameObject.activeInHierarchy ? string.Empty : " (hidden in this map)"));
        }

        private static ScavengerTarget Nearest()
        {
            Vector3 here = SafeTeleport.Here;
            ScavengerTarget best = null;
            float bestSq = float.MaxValue;
            List<ScavengerTarget> missing = Targets(true);
            for (int i = 0; i < missing.Count; i++)
            {
                float d = (missing[i].transform.position - here).sqrMagnitude;
                if (d < bestSq) { bestSq = d; best = missing[i]; }
            }
            return best;
        }

        private static bool Collect(ScavengerTarget target)
        {
            ScavengerManager manager = ScavengerManager.Instance;
            if (target == null || manager == null) return false;
            try
            {
                if (manager.IsCollected(target)) return false;
                manager.Collect(target);
                return true;
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("[Cascade] Turkey Hunt: could not collect " + Label(target) + ": " + exception.Message);
                return false;
            }
        }

        private static string Label(ScavengerTarget t)
        {
            if (t == null) return "?";
            if (!string.IsNullOrEmpty(t.DisplayName)) return t.DisplayName;
            return !string.IsNullOrEmpty(t.TargetName) ? t.TargetName : t.name;
        }
    }
}
