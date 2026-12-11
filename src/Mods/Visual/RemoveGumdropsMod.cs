using System;
using System.Collections.Generic;
using CascadeMenu.Mods.Core;
using UnityEngine;

namespace CascadeMenu.Mods.Visual
{
    /// <summary>
    /// Removes the gumdrops of the 2026 holiday forest (Winter1 and the rest of
    /// 2026_Holiday_Forest): every object whose name has "gumdrop" in it is
    /// switched off, so you don't see or bump into them. Only on your game;
    /// turning it off puts them back.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class RemoveGumdropsMod : Mod
    {
        private const string ForestPath = "Environment Objects/LocalObjects_Prefab/Forest/2026_Holiday_Forest";

        private readonly List<GameObject> _hidden = new List<GameObject>();
        private int _where;     // 0 = holiday forest, 1 = every map
        private float _nextScan;

        public RemoveGumdropsMod()
        {
            Name = "Remove Gumdrops";
            isToggle = true;
            AddSetting(ModSetting.Dropdown("where", "Where",
                "Only the 2026 holiday forest, or gumdrops in every map",
                new[] { "Holiday forest", "Every map" },
                () => _where, v => { _where = v; _nextScan = 0f; }));
            AddSetting(ModSetting.Info("count", "Removed", "Gumdrops switched off", () => _hidden.Count.ToString()));
        }

        public override void OnEnable()
        {
            _nextScan = 0f;
        }

        public override void OnDisable()
        {
            foreach (GameObject go in _hidden) if (go != null) go.SetActive(true);
            _hidden.Clear();
        }

        public override void Update()
        {
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 3f;
            _hidden.RemoveAll(go => go == null);
            try
            {
                if (_where == 0)
                {
                    GameObject forest = GameObject.Find(ForestPath);
                    if (forest != null) HideUnder(forest.transform);
                }
                else
                {
                    foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    {
                        if (r == null) continue;
                        Transform top = TopGumdrop(r.transform);
                        if (top != null) Hide(top.gameObject);
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Remove Gumdrops: " + e.Message);
            }
        }

        /// <summary>Walks the forest; a gumdrop (or the Gumdrops group) is switched off whole.</summary>
        private void HideUnder(Transform t)
        {
            if (IsGumdrop(t.name))
            {
                Hide(t.gameObject);
                return;
            }
            for (int i = 0; i < t.childCount; i++) HideUnder(t.GetChild(i));
        }

        /// <summary>The highest parent that is still a gumdrop, or null when it isn't one.</summary>
        private static Transform TopGumdrop(Transform t)
        {
            Transform found = null;
            for (Transform p = t; p != null; p = p.parent)
            {
                if (IsGumdrop(p.name)) found = p;
            }
            return found;
        }

        private static bool IsGumdrop(string name)
        {
            return name != null && name.IndexOf("gumdrop", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void Hide(GameObject go)
        {
            if (!go.activeSelf) return;
            if (go.GetComponentInChildren<VRRig>(true) != null) return;
            if (Plugin.Root != null && go.transform.IsChildOf(Plugin.Root.transform)) return;
            go.SetActive(false);
            _hidden.Add(go);
        }
    }
}
