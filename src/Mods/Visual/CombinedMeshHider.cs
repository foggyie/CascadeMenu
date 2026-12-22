using System;
using System.Collections.Generic;
using GorillaTag.Rendering;
using UnityEngine;

namespace NonsenseMenu.Mods.Visual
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
    ///
    /// Cheap on purpose: each combiner is looked at once (maps are static),
    /// name checks are cached per object, and a swap that would switch on a
    /// huge number of pieces is skipped (that would cost frame rate).
    /// </summary>
    internal sealed class CombinedMeshHider
    {
        /// <summary>More pieces than this switched back on for one swap costs too many draw calls.</summary>
        private const int MaxPiecesPerSwap = 400;

        // Shared by every hider (Remove Gumdrops, Hide VIM): a combined mesh comes
        // back only when no hider needs it off, and a piece goes back off only
        // when no hider needs it on.
        private static readonly Dictionary<GameObject, int> CombinedOffBy = new Dictionary<GameObject, int>();
        private static readonly Dictionary<Renderer, int> SourceOnBy = new Dictionary<Renderer, int>();

        private readonly HashSet<GameObject> _combinedOff = new HashSet<GameObject>();
        private readonly HashSet<Renderer> _sourcesOn = new HashSet<Renderer>();
        private readonly HashSet<EdMeshCombinerPrefab> _done = new HashSet<EdMeshCombinerPrefab>();
        private readonly Dictionary<Transform, bool> _answers = new Dictionary<Transform, bool>();
        private int _skipped;
        private float _nextFind;

        internal int CombinedHidden { get { return _combinedOff.Count; } }
        internal int Skipped { get { return _skipped; } }

        /// <summary>
        /// Hides every combined piece <paramref name="hide"/> says yes to. <paramref name="hide"/>
        /// is asked about one object at a time (not its parents); the answer for
        /// a parent is reused for all its children.
        /// </summary>
        internal void Apply(Func<Transform, bool> hide)
        {
            if (Time.unscaledTime < _nextFind) return;
            _nextFind = Time.unscaledTime + 5f;
            _done.RemoveWhere(c => c == null);
            foreach (EdMeshCombinerPrefab combiner in UnityEngine.Object.FindObjectsByType<EdMeshCombinerPrefab>(FindObjectsSortMode.None))
            {
                if (combiner == null || !_done.Add(combiner)) continue;
                try { Apply(combiner, hide); }
                catch (Exception e) { Plugin.Log?.LogWarning("Combined mesh hider: " + e.Message); }
            }
            _answers.Clear(); // only needed while walking one batch
        }

        /// <summary>Asks <paramref name="hide"/> about the object and its parents, remembering answers.</summary>
        private bool Hidden(Transform t, Func<Transform, bool> hide)
        {
            if (t == null) return false;
            bool answer;
            if (_answers.TryGetValue(t, out answer)) return answer;
            answer = hide(t) || Hidden(t.parent, hide);
            _answers[t] = answer;
            return answer;
        }

        private void Apply(EdMeshCombinerPrefab combiner, Func<Transform, bool> hide)
        {
            EdMeshCombinedPrefabData data = combiner.combinedData;
            if (data == null || data.disabled == null || data.combined == null) return;

            // Materials of the pieces to hide: their combined meshes must go.
            var affected = new HashSet<Material>();
            var hidden = new HashSet<Renderer>();
            foreach (Renderer source in data.disabled)
            {
                if (source == null || !Hidden(source.transform, hide)) continue;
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

            var turnOn = new List<Renderer>();
            foreach (Renderer source in data.disabled)
            {
                if (source == null || hidden.Contains(source)) continue;
                if (source.enabled && !SourceOnBy.ContainsKey(source)) continue;
                if (Shares(source, affected)) turnOn.Add(source);
            }
            if (turnOn.Count > MaxPiecesPerSwap)
            {
                // Hiding these few would mean drawing hundreds of pieces one by one.
                _skipped += hidden.Count;
                Plugin.Log?.LogInfo("Combined mesh hider: skipped " + hidden.Count + " pieces in " + combiner.name +
                                    " (would switch on " + turnOn.Count + " pieces)");
                return;
            }

            foreach (GameObject combined in data.combined)
            {
                if (combined == null || _combinedOff.Contains(combined)) continue;
                Renderer r = combined.GetComponent<Renderer>();
                if (r == null || !Shares(r, affected)) continue;
                int count;
                CombinedOffBy.TryGetValue(combined, out count);
                if (count == 0 && !combined.activeSelf) continue; // off for another reason: not ours
                combined.SetActive(false);
                CombinedOffBy[combined] = count + 1;
                _combinedOff.Add(combined);
            }
            foreach (Renderer source in turnOn)
            {
                if (!_sourcesOn.Add(source)) continue;
                int count;
                SourceOnBy.TryGetValue(source, out count);
                SourceOnBy[source] = count + 1;
                source.enabled = true;
            }
        }

        internal void Restore()
        {
            foreach (Renderer source in _sourcesOn)
            {
                if (source == null) continue;
                if (Release(SourceOnBy, source)) source.enabled = false;
            }
            foreach (GameObject combined in _combinedOff)
            {
                if (combined == null) continue;
                if (Release(CombinedOffBy, combined)) combined.SetActive(true);
            }
            _sourcesOn.Clear();
            _combinedOff.Clear();
            _done.Clear();
            _answers.Clear();
            _skipped = 0;
            _nextFind = 0f;
        }

        /// <summary>One hider lets go; true when it was the last one.</summary>
        private static bool Release<T>(Dictionary<T, int> counts, T key)
        {
            int count;
            if (!counts.TryGetValue(key, out count)) return true;
            if (count <= 1)
            {
                counts.Remove(key);
                return true;
            }
            counts[key] = count - 1;
            return false;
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
