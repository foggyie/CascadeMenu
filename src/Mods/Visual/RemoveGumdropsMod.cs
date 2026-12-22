using System;
using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NonsenseMenu.Mods.Visual
{
    /// <summary>
    /// Removes the gumdrops of the 2026 holiday forest (Winter1 and the rest of
    /// 2026_Holiday_Forest): every object whose name has "gumdrop" in it is
    /// switched off, and the map's combined meshes that drew them are swapped
    /// for the pieces without them (see <see cref="CombinedMeshHider"/>). Only
    /// on your game; turning it off puts them back.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class RemoveGumdropsMod : Mod
    {
        private const string ForestName = "2026_Holiday_Forest";

        private readonly List<GameObject> _hidden = new List<GameObject>();
        private readonly CombinedMeshHider _combined = new CombinedMeshHider();
        private int _where;     // 0 = holiday forest, 1 = every map
        private float _nextScan;
        private bool _forestFound;
        private readonly SceneWalker _walker = new SceneWalker();
        private bool _walkFoundForest;

        public RemoveGumdropsMod()
        {
            Name = "Remove Gumdrops";
            isToggle = true;
            AddSetting(ModSetting.Dropdown("where", "Where",
                "Only the 2026 holiday forest, or gumdrops in every map",
                new[] { "Holiday forest", "Every map" },
                () => _where, v => { _where = v; Restore(); _nextScan = 0f; }));
            AddSetting(ModSetting.Info("count", "Removed", "Gumdrops switched off, and combined meshes swapped", StatusText));
        }

        public override void OnEnable()
        {
            _nextScan = 0f;
        }

        public override void OnDisable()
        {
            Restore();
        }

        public override void Update()
        {
            try
            {
                // The map is searched a few thousand objects per frame (no hitch),
                // again whenever a map loads or unloads, and now and then.
                bool wasBusy = _walker.Busy;
                if (!wasBusy) _walkFoundForest = false;
                bool finished = _walker.Tick(Visit, _where == 1);
                if (finished)
                {
                    _forestFound = _walkFoundForest;
                    _hidden.RemoveAll(go => go == null);
                }
                if (Time.unscaledTime >= _nextScan)
                {
                    _nextScan = Time.unscaledTime + 2f;
                    _combined.Apply(InScope);
                }
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Remove Gumdrops: " + e.Message);
            }
        }

        /// <summary>One object of the walk: inside the forest (or anywhere, for every map) gumdrops are switched off.</summary>
        private SceneWalker.Visit Visit(Transform t, bool inScope)
        {
            string name = t.name;
            if (name == ForestName)
            {
                inScope = true;
                _walkFoundForest = true;
            }
            if (inScope && IsGumdrop(name))
            {
                Hide(t.gameObject);
                return new SceneWalker.Visit { Descend = false };
            }
            return new SceneWalker.Visit { Descend = true, ChildFlag = inScope };
        }

        internal static string LoadedScenes()
        {
            return SceneWalker.LoadedScenes();
        }

        /// <summary>This one object is a gumdrop in scope (parents are checked by the caller).</summary>
        private bool InScope(Transform t)
        {
            if (!IsGumdrop(t.name)) return false;
            if (_where == 1) return true;
            for (Transform p = t.parent; p != null; p = p.parent)
            {
                if (p.name == ForestName) return true;
            }
            return false;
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

        private void Restore()
        {
            foreach (GameObject go in _hidden) if (go != null) go.SetActive(true);
            _hidden.Clear();
            _combined.Restore();
            _walker.Reset();
        }

        private string StatusText()
        {
            if (!Enabled) return "off";
            string where = _where == 0 && !_forestFound ? "holiday forest not loaded, " : string.Empty;
            string skipped = _combined.Skipped > 0 ? ", " + _combined.Skipped + " left (part of a huge shared mesh)" : string.Empty;
            return where + _hidden.Count + " gumdrops off, " + _combined.CombinedHidden + " combined meshes swapped" + skipped;
        }
    }
}
