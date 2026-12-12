using System;
using System.Collections.Generic;
using CascadeMenu.Mods.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CascadeMenu.Mods.Visual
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
        private string _scenes = string.Empty;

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
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 2f;
            try
            {
                // Walking the whole map is the expensive part: only when the loaded
                // maps change (a map loaded or unloaded), or now and then.
                string scenes = LoadedScenes();
                if (scenes != _scenes || Time.unscaledTime >= _nextFullWalk)
                {
                    _scenes = scenes;
                    _nextFullWalk = Time.unscaledTime + 30f;
                    _hidden.RemoveAll(go => go == null);
                    _forestFound = false;
                    for (int i = 0; i < SceneManager.sceneCount; i++)
                    {
                        Scene scene = SceneManager.GetSceneAt(i);
                        if (!scene.isLoaded) continue;
                        foreach (GameObject root in scene.GetRootGameObjects()) Walk(root.transform, _where == 1);
                    }
                }
                _combined.Apply(InScope);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Remove Gumdrops: " + e.Message);
            }
        }

        /// <summary>Walks the scene; inside the forest (or anywhere, for every map) gumdrops are switched off.</summary>
        private void Walk(Transform t, bool inScope)
        {
            if (t.name == ForestName)
            {
                inScope = true;
                _forestFound = true;
            }
            if (inScope && IsGumdrop(t.name))
            {
                Hide(t.gameObject);
                return;
            }
            for (int i = 0; i < t.childCount; i++) Walk(t.GetChild(i), inScope);
        }

        private float _nextFullWalk;

        internal static string LoadedScenes()
        {
            var b = new System.Text.StringBuilder();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded) b.Append(scene.handle).Append(',');
            }
            return b.ToString();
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
            _scenes = string.Empty;
            _nextFullWalk = 0f;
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
