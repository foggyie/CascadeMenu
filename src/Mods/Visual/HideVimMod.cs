using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using CascadeMenu.Mods.Core;
using GorillaTagScripts.Subscription;
using TMPro;
using UnityEngine;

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

        private readonly List<GameObject> _hiddenObjects = new List<GameObject>();
        private readonly List<Behaviour> _hiddenBehaviours = new List<Behaviour>();
        private readonly List<Renderer> _hiddenRenderers = new List<Renderer>();
        private float _nextScan;
        private bool _signs = true;
        private int _found;

        public HideVimMod()
        {
            Name = "Hide VIM / Appreciation Week";
            isToggle = true;
            AddSetting(ModSetting.Toggle("signs", "Hide signs too",
                "Also hide world text that mentions VIM or appreciation week",
                () => _signs, v => { _signs = v; if (Enabled) { RestoreAll(); _nextScan = 0f; } }));
            AddSetting(ModSetting.Info("found", "Hidden", "How many VIM pieces are hidden", () => _found + " things"));
        }

        public override void OnEnable()
        {
            _nextScan = 0f;
        }

        public override void OnDisable()
        {
            RestoreAll();
        }

        public override void Update()
        {
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 2f;
            try { Scan(); }
            catch (Exception e) { Plugin.Log?.LogWarning("Hide VIM: " + e.Message); }
            _found = _hiddenObjects.Count + _hiddenBehaviours.Count + _hiddenRenderers.Count;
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
            _found = 0;
        }
    }
}
