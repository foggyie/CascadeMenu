using System;
using System.Collections.Generic;
using GorillaTag.Rendering;
using UnityEngine;

namespace CascadeMenu.Mods.Visual
{
    /// <summary>
    /// Gorilla Tag merges map pieces into big combined meshes (one per
    /// material, "X (combined by EdMeshCombiner)") and switches the original
    /// pieces' renderers off. Switching a piece's GameObject off then changes
    /// nothing you can see: the combined mesh still draws it.
    ///
    /// To hide pieces, this switches off every combined mesh that contains one
    /// of them, and switches the other original pieces that shared those
    /// meshes back on, so the rest of the map looks the same. Restore() undoes
    /// all of it.
    /// </summary>
    internal sealed class CombinedMeshHider
    {
        private readonly HashSet<GameObject> _combinedOff = new HashSet<GameObject>();
        private readonly HashSet<Renderer> _sourcesOn = new HashSet<Renderer>();

        internal int CombinedHidden { get { return _combinedOff.Count; } }

        /// <summary>Hides every combined piece <paramref name="hide"/> says yes to.</summary>
        internal void Apply(Func<Transform, bool> hide)
        {
            foreach (EdMeshCombinerPrefab combiner in UnityEngine.Object.FindObjectsByType<EdMeshCombinerPrefab>(FindObjectsSortMode.None))
            {
                try { Apply(combiner, hide); }
                catch (Exception e) { Plugin.Log?.LogWarning("Combined mesh hider: " + e.Message); }
            }
        }

        private void Apply(EdMeshCombinerPrefab combiner, Func<Transform, bool> hide)
        {
            EdMeshCombinedPrefabData data = combiner != null ? combiner.combinedData : null;
            if (data == null || data.disabled == null || data.combined == null) return;

            // Materials of the pieces to hide: their combined meshes must go.
            var affected = new HashSet<Material>();
            var hidden = new HashSet<Renderer>();
            foreach (Renderer source in data.disabled)
            {
                if (source == null || !hide(source.transform)) continue;
                hidden.Add(source);
                AddMaterials(source, affected);
            }
            if (affected.Count == 0) return;

            // A piece switched back on draws all its materials, and a combined mesh
            // can hold several: widen the set until it is closed, or parts draw twice.
            bool grew = true;
            for (int pass = 0; grew && pass < 8; pass++)
            {
                grew = false;
                foreach (Renderer source in data.disabled)
                {
                    if (source == null || !Shares(source, affected)) continue;
                    grew |= AddMaterials(source, affected);
                }
                foreach (GameObject combined in data.combined)
                {
                    Renderer r = combined != null ? combined.GetComponent<Renderer>() : null;
                    if (r == null || !Shares(r, affected)) continue;
                    grew |= AddMaterials(r, affected);
                }
            }

            foreach (GameObject combined in data.combined)
            {
                if (combined == null || _combinedOff.Contains(combined)) continue;
                Renderer r = combined.GetComponent<Renderer>();
                if (r == null || !Shares(r, affected) || !combined.activeSelf) continue;
                combined.SetActive(false);
                _combinedOff.Add(combined);
            }
            foreach (Renderer source in data.disabled)
            {
                if (source == null || hidden.Contains(source) || source.enabled || _sourcesOn.Contains(source)) continue;
                if (!Shares(source, affected)) continue;
                source.enabled = true;
                _sourcesOn.Add(source);
            }
            foreach (Renderer source in hidden)
            {
                // One we switched on earlier that should now be hidden.
                if (_sourcesOn.Remove(source)) source.enabled = false;
            }
        }

        internal void Restore()
        {
            foreach (Renderer source in _sourcesOn) if (source != null) source.enabled = false;
            foreach (GameObject combined in _combinedOff) if (combined != null) combined.SetActive(true);
            _sourcesOn.Clear();
            _combinedOff.Clear();
        }

        private static bool AddMaterials(Renderer r, HashSet<Material> into)
        {
            bool added = false;
            foreach (Material m in r.sharedMaterials) if (m != null) added |= into.Add(m);
            return added;
        }

        private static bool Shares(Renderer r, HashSet<Material> materials)
        {
            foreach (Material m in r.sharedMaterials) if (m != null && materials.Contains(m)) return true;
            return false;
        }
    }
}
