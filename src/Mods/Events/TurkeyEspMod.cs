using System.Collections.Generic;
using CascadeMenu.Menu;
using CascadeMenu.Mods.Core;
using GorillaTagScripts.ScavengerHunt;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace CascadeMenu.Mods.Game
{
    /// <summary>
    /// Turkey ESP: every scavenger target (Tiny Turkeys and other hunts) gets
    /// a glowing beam and a label with its distance, visible through walls.
    /// Found ones turn grey (or hide).
    /// </summary>
    [PluginToggleable]
    [ModCategory("World")]
    public sealed class TurkeyEspMod : Mod
    {
        private sealed class Marker
        {
            public ScavengerTarget Target;
            public GameObject Root;
            public TextMeshPro Label;
            public LineRenderer Beam;
        }

        private readonly Dictionary<ScavengerTarget, Marker> _markers = new Dictionary<ScavengerTarget, Marker>();
        private readonly List<ScavengerTarget> _gone = new List<ScavengerTarget>();
        private readonly HashSet<ScavengerTarget> _seen = new HashSet<ScavengerTarget>();
        private Material _lineMat, _textMat;
        private float _nextScan;
        private ScavengerTarget[] _targets = new ScavengerTarget[0];

        private bool _showFound;
        private bool _beam = true;
        private float _size = 1f;
        private static readonly Color Missing = new Color(1f, 0.62f, 0.2f);   // turkey orange
        private static readonly Color Found = new Color(0.6f, 0.62f, 0.66f, 0.7f);

        public TurkeyEspMod()
        {
            Name = "Turkey ESP";
            isToggle = true;
            AddSetting(ModSetting.Toggle("found", "Show found ones", "Also mark turkeys you already found (grey)",
                () => _showFound, v => _showFound = v));
            AddSetting(ModSetting.Toggle("beam", "Beam", "A tall light beam above each turkey",
                () => _beam, v => _beam = v));
            AddSetting(ModSetting.Slider("size", "Label size", "How big the labels are", 0.5f, 2f,
                () => _size, v => _size = v, v => v.ToString("0.0") + "x"));
        }

        public override void OnDisable()
        {
            foreach (KeyValuePair<ScavengerTarget, Marker> pair in _markers) Destroy(pair.Value);
            _markers.Clear();
            if (_lineMat != null) Object.Destroy(_lineMat);
            if (_textMat != null) Object.Destroy(_textMat);
            _lineMat = _textMat = null;
        }

        public override void LateUpdate()
        {
            Camera camera = CascadeMenuBehaviour.ResolveViewCamera();
            if (camera == null) return;
            float now = Time.unscaledTime;
            if (now >= _nextScan)
            {
                _nextScan = now + 2f;
                _targets = Object.FindObjectsByType<ScavengerTarget>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            }

            ScavengerManager manager = ScavengerManager.Instance;
            Vector3 eye = camera.transform.position;
            _seen.Clear();
            for (int i = 0; i < _targets.Length; i++)
            {
                ScavengerTarget t = _targets[i];
                if (t == null || !t.gameObject.scene.IsValid()) continue;
                bool found = false;
                try { found = manager != null && manager.IsCollected(t); } catch { }
                if (found && !_showFound) continue;
                _seen.Add(t);

                Marker m;
                if (!_markers.TryGetValue(t, out m) || m.Root == null)
                {
                    m = Create(t);
                    if (m == null) continue;
                    _markers[t] = m;
                }

                Vector3 pos = t.transform.position;
                float dist = Vector3.Distance(eye, pos);
                Color color = found ? Found : Missing;

                // Label: same size on screen near or far.
                Vector3 labelPos = pos + Vector3.up * 0.45f;
                m.Label.transform.position = labelPos;
                Vector3 look = labelPos - eye;
                if (look.sqrMagnitude > 0.0001f) m.Label.transform.rotation = Quaternion.LookRotation(look, Vector3.up);
                m.Label.transform.localScale = Vector3.one * (0.012f * _size * Mathf.Clamp(dist / 4f, 0.5f, 6f));
                string name = Label(t);
                m.Label.text = "<b>" + name + "</b>\n<size=65%>" + Mathf.RoundToInt(dist) + " m" + (found ? " · found" : string.Empty) + "</size>";
                m.Label.color = color;

                m.Beam.enabled = _beam;
                if (_beam)
                {
                    m.Beam.SetPosition(0, pos);
                    m.Beam.SetPosition(1, pos + Vector3.up * 25f);
                    float width = Mathf.Clamp(dist * 0.004f, 0.02f, 0.4f);
                    m.Beam.startWidth = width;
                    m.Beam.endWidth = width * 0.2f;
                    m.Beam.startColor = new Color(color.r, color.g, color.b, 0.9f);
                    m.Beam.endColor = new Color(color.r, color.g, color.b, 0f);
                }
            }

            _gone.Clear();
            foreach (KeyValuePair<ScavengerTarget, Marker> pair in _markers) if (!_seen.Contains(pair.Key)) _gone.Add(pair.Key);
            for (int i = 0; i < _gone.Count; i++)
            {
                Destroy(_markers[_gone[i]]);
                _markers.Remove(_gone[i]);
            }
        }

        private Marker Create(ScavengerTarget target)
        {
            EnsureMaterials();
            var root = new GameObject("CascadeTurkeyEsp");
            if (Plugin.Root != null) root.transform.SetParent(Plugin.Root.transform, false);

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(root.transform, false);
            var label = labelGo.AddComponent<TextMeshPro>();
            if (CascadeMenu.UI.CascadeFonts.Visual != null) label.font = CascadeMenu.UI.CascadeFonts.Visual;
            label.fontSize = 36f;
            label.alignment = TextAlignmentOptions.Bottom;
            label.richText = true;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.outlineWidth = 0.24f;
            label.outlineColor = new Color32(10, 8, 6, 235);
            label.rectTransform.pivot = new Vector2(0.5f, 0f);
            label.rectTransform.sizeDelta = new Vector2(60f, 14f);
            if (_textMat == null && label.fontSharedMaterial != null)
            {
                _textMat = new Material(label.fontSharedMaterial);
                _textMat.renderQueue = 4500;
                if (_textMat.HasProperty("_ZTest")) _textMat.SetFloat("_ZTest", (float)CompareFunction.Always);
            }
            if (_textMat != null) label.fontSharedMaterial = _textMat;

            var beamGo = new GameObject("Beam");
            beamGo.transform.SetParent(root.transform, false);
            var beam = beamGo.AddComponent<LineRenderer>();
            beam.positionCount = 2;
            beam.useWorldSpace = true;
            beam.shadowCastingMode = ShadowCastingMode.Off;
            beam.receiveShadows = false;
            beam.numCapVertices = 2;
            if (_lineMat != null) beam.sharedMaterial = _lineMat;

            return new Marker { Target = target, Root = root, Label = label, Beam = beam };
        }

        private void EnsureMaterials()
        {
            if (_lineMat != null) return;
            Shader shader = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
            if (shader == null) return;
            _lineMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 4400 };
            _lineMat.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
        }

        private static string Label(ScavengerTarget t)
        {
            if (!string.IsNullOrEmpty(t.DisplayName)) return t.DisplayName;
            if (!string.IsNullOrEmpty(t.TargetName)) return t.TargetName;
            return "Turkey";
        }

        private static void Destroy(Marker m)
        {
            if (m != null && m.Root != null) Object.Destroy(m.Root);
        }
    }
}
