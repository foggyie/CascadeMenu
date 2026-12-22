using System;
using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using UnityEngine;

namespace NonsenseMenu.Mods.Visual
{
    /// <summary>
    /// Scrambles the look of the map: every environment renderer gets a random
    /// colour tint and (optionally) a random texture pulled from the textures
    /// already in the scene, so the world looks remixed without shipping any art.
    ///
    /// Colours go through a <see cref="MaterialPropertyBlock"/> per renderer.
    /// Textures swap whole materials between objects (each renderer's own
    /// materials are remembered and put back when you turn it off). Swapping
    /// only the texture slot didn't work on most of the map: Gorilla Tag
    /// combines map meshes onto shared atlas materials, so a lone texture
    /// swap was ignored. No material is edited or copied, and re-roll picks a
    /// fresh random set. Nothing is networked.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class TextureRandomizerMod : Mod
    {
        // Common colour / main-texture property names across Gorilla Tag's
        // built-in, URP and custom shaders. Unknown names in a block are ignored.
        private static readonly int[] ColorIds =
        {
            Shader.PropertyToID("_Color"),
            Shader.PropertyToID("_BaseColor"),
            Shader.PropertyToID("_BaseColorFactor"),
            Shader.PropertyToID("_TintColor"),
        };
        private static readonly int[] TexIds =
        {
            Shader.PropertyToID("_MainTex"),
            Shader.PropertyToID("_BaseMap"),
            Shader.PropertyToID("_BaseColorMap"),
            Shader.PropertyToID("_BaseTex"),
        };

        private readonly List<Renderer> _touched = new List<Renderer>();
        private readonly HashSet<int> _seen = new HashSet<int>();
        private readonly List<Material> _pool = new List<Material>();
        private readonly HashSet<int> _poolSeen = new HashSet<int>();
        private readonly Dictionary<Renderer, Material[]> _original = new Dictionary<Renderer, Material[]>();
        private readonly SceneWalker _walker = new SceneWalker();
        private MaterialPropertyBlock _block;

        private int _mode = 2;      // 0 colours, 1 textures, 2 both
        private int _where;         // 0 map only (skip rigs), 1 everything
        private float _intensity = 1f;
        private int _seed = 1;
        private bool _finished;

        public TextureRandomizerMod()
        {
            Name = "Texture Randomizer";
            isToggle = true;
            AddSetting(ModSetting.Dropdown("mode", "Randomize",
                "Tint colours, swap textures, or both",
                new[] { "Colours", "Textures (swap materials)", "Both" },
                () => _mode, v => { _mode = v; Reapply(); }));
            AddSetting(ModSetting.Dropdown("where", "Scope",
                "Only the map, or every model including gorillas (local view only)",
                new[] { "Map only", "Everything" },
                () => _where, v => { _where = v; Rescan(); }));
            AddSetting(ModSetting.Slider("intensity", "Intensity",
                "How strong the colour tint is", 0f, 1f,
                () => _intensity, v => { _intensity = v; Reapply(); },
                v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Button("reroll", "Shuffle",
                "Pick a fresh random set", "Re-roll", ReRoll));
            AddSetting(ModSetting.Info("count", "Scrambled",
                "Renderers affected, and textures in the pool", StatusText));
        }

        public override void OnEnable()
        {
            _block = _block ?? new MaterialPropertyBlock();
            Rescan();
        }

        public override void OnDisable()
        {
            Restore();
        }

        public override void Update()
        {
            try
            {
                bool done = _walker.Tick(Visit, _where == 1);
                if (done && !_finished)
                {
                    _finished = true;
                    _touched.RemoveAll(r => r == null);
                    Reapply();   // early renderers now see the full texture pool
                }
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Texture Randomizer: " + e.Message);
            }
        }

        private SceneWalker.Visit Visit(Transform t, bool insideRig)
        {
            if (Plugin.Root != null && t.IsChildOf(Plugin.Root.transform))
                return new SceneWalker.Visit { Descend = false };

            bool rigHere = insideRig || t.GetComponent<VRRig>() != null;
            if (!(_where == 0 && rigHere))
            {
                var renderer = t.GetComponent<Renderer>();
                if (Eligible(renderer) && _seen.Add(renderer.GetInstanceID()))
                {
                    CollectMaterials(renderer);
                    _touched.Add(renderer);
                    Paint(renderer);
                }
            }
            return new SceneWalker.Visit { Descend = true, ChildFlag = rigHere };
        }

        private static bool Eligible(Renderer renderer)
        {
            if (renderer == null) return false;
            if (renderer is ParticleSystemRenderer) return false;
            if (renderer is SpriteRenderer) return false;
            int layer = renderer.gameObject.layer;
            if (layer == 5) return false;                 // UI
            if (renderer.GetComponent<Canvas>() != null) return false;
            return renderer.sharedMaterial != null;
        }

        private void CollectMaterials(Renderer renderer)
        {
            Material[] mats = renderer.sharedMaterials;
            if (mats == null) return;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null || !Swappable(m)) continue;
                if (_poolSeen.Add(m.GetInstanceID())) _pool.Add(m);
            }
        }

        /// <summary>Solid surface materials only (no sky, UI, particles or see-through effects).</summary>
        private static bool Swappable(Material m)
        {
            try
            {
                Shader shader = m.shader;
                if (shader == null) return false;
                string n = shader.name.ToLowerInvariant();
                if (n.Contains("skybox") || n.Contains("ui/") || n.Contains("hidden") || n.Contains("particle") ||
                    n.Contains("sprite") || n.Contains("text") || n.Contains("water") || n.Contains("glass")) return false;
                return m.renderQueue < 2500;   // opaque / cutout, not transparent
            }
            catch
            {
                return false;
            }
        }

        private void Paint(Renderer renderer)
        {
            if (renderer == null || _block == null) return;
            var rng = new System.Random(_seed ^ renderer.GetInstanceID());

            renderer.GetPropertyBlock(_block);

            if (_mode == 1) _block.Clear();
            if (_mode == 0 || _mode == 2)
            {
                Color tint = Color.HSVToRGB((float)rng.NextDouble(), 0.65f, 1f);
                Color c = Color.Lerp(Color.white, tint, Mathf.Clamp01(_intensity));
                for (int i = 0; i < ColorIds.Length; i++) _block.SetColor(ColorIds[i], c);
            }

            renderer.SetPropertyBlock(_block);

            if ((_mode == 1 || _mode == 2) && _pool.Count > 0)
            {
                Material[] original;
                if (!_original.TryGetValue(renderer, out original))
                {
                    original = renderer.sharedMaterials;
                    _original[renderer] = original;
                }
                var swapped = new Material[original.Length];
                for (int i = 0; i < swapped.Length; i++)
                {
                    Material pick = _pool[rng.Next(_pool.Count)];
                    swapped[i] = pick != null && original[i] != null && Swappable(original[i]) ? pick : original[i];
                }
                try { renderer.sharedMaterials = swapped; } catch { }
            }
            else
            {
                PutBack(renderer);
            }
        }

        private void Reapply()
        {
            if (!Enabled || _block == null) return;
            _touched.RemoveAll(r => r == null);
            foreach (Renderer r in _touched) Paint(r);
        }

        private void ReRoll()
        {
            _seed = Environment.TickCount | 1;
            Reapply();
        }

        private void Rescan()
        {
            Restore();
            if (!Enabled) return;
            _block = _block ?? new MaterialPropertyBlock();
            _finished = false;
            _walker.Reset();
        }

        private void PutBack(Renderer renderer)
        {
            Material[] original;
            if (renderer == null || !_original.TryGetValue(renderer, out original)) return;
            try { renderer.sharedMaterials = original; } catch { }
            _original.Remove(renderer);
        }

        private void Restore()
        {
            var empty = new MaterialPropertyBlock();
            foreach (Renderer r in _touched)
            {
                if (r == null) continue;
                try { r.SetPropertyBlock(empty); } catch { }
            }
            foreach (var pair in _original)
            {
                if (pair.Key == null) continue;
                try { pair.Key.sharedMaterials = pair.Value; } catch { }
            }
            _original.Clear();
            _touched.Clear();
            _seen.Clear();
            _pool.Clear();
            _poolSeen.Clear();
            _walker.Reset();
            _finished = false;
        }

        private string StatusText()
        {
            if (!Enabled) return "off";
            string busy = _walker.Busy ? " (scanning)" : string.Empty;
            return _touched.Count + " objects, " + _pool.Count + " materials" + busy;
        }
    }
}
