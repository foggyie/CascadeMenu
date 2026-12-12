using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using CascadeMenu.Mods.Core;
using GorillaTagScripts.Subscription;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CascadeMenu.Mods.Visual
{
    /// <summary>
    /// Hides the VIM subscription gift stuff (gift screens, help page, the gift
    /// watch, the gift aura on players) and world signs about it or about
    /// appreciation week. Only hidden on your screen; turning it off brings
    /// everything back.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class HideVimMod : Mod
    {
        private static readonly Regex Words = new Regex(@"\bVIM\b|APPRECIATION", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Scene objects: the VIM Week build in City (City_Pretty/12_11_VIM_Week/...),
        // VIM signs, logos, stripes, neon, confetti, snow globes.
        private static readonly Regex EventGroup = new Regex(@"VIM_?Week|\d+_\d+_VIM", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex VimName = new Regex(@"(^|[_ ]|For)VIM([_ A-Z]|$)", RegexOptions.CultureInvariant);
        // Never these: they run game areas (VIM experiences, zone triggers) rather than decorate.
        private static readonly Regex Keep = new Regex(@"Experience|Exp\d|Trigger|Zone|Detector|Manager|Dig", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly List<GameObject> _hiddenObjects = new List<GameObject>();
        private readonly List<Behaviour> _hiddenBehaviours = new List<Behaviour>();
        private readonly List<Renderer> _hiddenRenderers = new List<Renderer>();
        private float _nextScan;
        private bool _signs = true;
        private bool _decor = true;
        private float _nextDecorScan;
        private string _scenes = string.Empty;
        private readonly CombinedMeshHider _combined = new CombinedMeshHider();
        private int _found;

        public HideVimMod()
        {
            Name = "Hide VIM / Appreciation Week";
            isToggle = true;
            AddSetting(ModSetting.Toggle("signs", "Hide signs too",
                "Also hide world text that mentions VIM or appreciation week",
                () => _signs, v => { _signs = v; if (Enabled) { RestoreAll(); _nextScan = 0f; } }));
            AddSetting(ModSetting.Toggle("decor", "Hide VIM Week decorations",
                "The VIM Week area in City, VIM signs, logos, stripes and confetti",
                () => _decor, v => { _decor = v; if (Enabled) { RestoreAll(); _nextScan = 0f; _nextDecorScan = 0f; } }));
            AddSetting(ModSetting.Info("found", "Hidden", "How many VIM pieces are hidden", () => _found + " things"));
        }

        public override void OnEnable()
        {
            _nextScan = 0f;
            _nextDecorScan = 0f;
        }

        public override void OnDisable()
        {
            RestoreAll();
        }

        public override void Update()
        {
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 5f;
            try { Scan(); }
            catch (Exception e) { Plugin.Log?.LogWarning("Hide VIM: " + e.Message); }
            _found = _hiddenObjects.Count + _hiddenBehaviours.Count + _hiddenRenderers.Count + _combined.CombinedHidden;
        }

        private void Scan()
        {
            HideWhole(UnityEngine.Object.FindObjectsByType<VIMGiftScreen>(FindObjectsSortMode.None));
            HideWhole(UnityEngine.Object.FindObjectsByType<VIMGiftHelpPage>(FindObjectsSortMode.None));
            HideWhole(UnityEngine.Object.FindObjectsByType<VIMGiftWatch>(FindObjectsSortMode.None));

            // The gift aura sits on player rigs: never switch a rig off, only the effect.
            foreach (VIMGiftFX fx in UnityEngine.Object.FindObjectsByType<VIMGiftFX>(FindObjectsSortMode.None))
            {
                if (fx == null) continue;
                if (IsSafeToHide(fx.gameObject))
                {
                    Hide(fx.gameObject);
                    continue;
                }
                foreach (ParticleSystem ps in fx.GetComponentsInChildren<ParticleSystem>(false))
                {
                    if (ps == null || !ps.gameObject.activeSelf || !IsSafeToHide(ps.gameObject)) continue;
                    Hide(ps.gameObject);
                }
                if (fx.enabled)
                {
                    fx.enabled = false;
                    _hiddenBehaviours.Add(fx);
                }
            }

            string scenes = RemoveGumdropsMod.LoadedScenes();
            if (_decor && (scenes != _scenes || Time.unscaledTime >= _nextDecorScan))
            {
                // Walking every scene object is the expensive part: only when the
                // loaded maps change, or now and then.
                _scenes = scenes;
                _nextDecorScan = Time.unscaledTime + 30f;
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    Scene scene = SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded) continue;
                    foreach (GameObject root in scene.GetRootGameObjects()) HideDecor(root.transform, false);
                }
            }
            // Most of the VIM Week build is drawn by the map's combined meshes
            // (each combiner is only looked at once).
            if (_decor) _combined.Apply(IsVimDecor);

            if (!_signs) return;
            foreach (TMP_Text text in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
            {
                if (text == null || !text.enabled) continue;
                if (text.canvas != null && text.canvas.renderMode != RenderMode.WorldSpace) continue;
                if (IsOurs(text.transform)) continue;
                string s = text.text;
                if (string.IsNullOrEmpty(s) || !Words.IsMatch(s)) continue;
                text.enabled = false;
                _hiddenBehaviours.Add(text);
            }
        }

        /// <summary>
        /// Walks the scene. A VIM Week group is hidden whole (or, when it is too big
        /// to switch off safely, piece by piece); other VIM pieces one by one.
        /// </summary>
        private void HideDecor(Transform t, bool insideEvent)
        {
            if (!t.gameObject.activeSelf || IsOurs(t)) return;
            string name = t.name;
            bool eventGroup = EventGroup.IsMatch(name);
            bool vimPiece = VimName.IsMatch(name) && !Keep.IsMatch(name);
            if (eventGroup || vimPiece || (insideEvent && !Keep.IsMatch(name)))
            {
                if (IsSafeToHide(t.gameObject))
                {
                    Hide(t.gameObject);
                    return;
                }
                insideEvent |= eventGroup;
            }
            for (int i = 0; i < t.childCount; i++) HideDecor(t.GetChild(i), insideEvent);
        }

        /// <summary>This one object is the VIM Week build or a VIM decoration (parents are checked by the caller).</summary>
        private static bool IsVimDecor(Transform t)
        {
            string name = t.name;
            // Cheap test first: almost nothing in a map has "vim" in its name.
            if (name.IndexOf("VIM", StringComparison.OrdinalIgnoreCase) < 0) return false;
            if (EventGroup.IsMatch(name)) return true;
            return VimName.IsMatch(name) && !Keep.IsMatch(name);
        }

        private void HideWhole<T>(T[] found) where T : Component
        {
            if (found == null) return;
            foreach (T c in found)
            {
                if (c == null) continue;
                if (IsSafeToHide(c.gameObject))
                {
                    Hide(c.gameObject);
                    continue;
                }
                // Shares an object with something that must stay: hide only what it draws.
                foreach (Renderer r in c.GetComponentsInChildren<Renderer>(false))
                {
                    if (r == null || !r.enabled || r.GetComponentInParent<VRRig>() != null) continue;
                    r.enabled = false;
                    _hiddenRenderers.Add(r);
                }
            }
        }

        private void Hide(GameObject go)
        {
            if (!go.activeSelf) return;
            go.SetActive(false);
            _hiddenObjects.Add(go);
        }

        /// <summary>Not a player, not the camera, not the menu, not a big chunk of the map.</summary>
        private static bool IsSafeToHide(GameObject go)
        {
            if (go.GetComponentInChildren<VRRig>(true) != null) return false;
            if (go.GetComponentInChildren<Camera>(true) != null) return false;
            if (go.GetComponentInChildren<GorillaLocomotion.GTPlayer>(true) != null) return false;
            if (go.GetComponentInChildren<Collider>(true) != null && go.GetComponentsInChildren<Renderer>(true).Length > 40) return false;
            return !IsOurs(go.transform);
        }

        private static bool IsOurs(Transform t)
        {
            return Plugin.Root != null && t.IsChildOf(Plugin.Root.transform);
        }

        private void RestoreAll()
        {
            foreach (GameObject go in _hiddenObjects) if (go != null) go.SetActive(true);
            foreach (Behaviour b in _hiddenBehaviours) if (b != null) b.enabled = true;
            foreach (Renderer r in _hiddenRenderers) if (r != null) r.enabled = true;
            _hiddenObjects.Clear();
            _hiddenBehaviours.Clear();
            _hiddenRenderers.Clear();
            _combined.Restore();
            _scenes = string.Empty;
            _found = 0;
        }
    }
}
