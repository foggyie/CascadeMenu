using System.Collections.Generic;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace NonsenseMenu.Mods.Visual
{
    /// <summary>
    /// Pulse Radar: a sonar ping. Press the bind (or let it auto-ping) and a
    /// glowing ring races outward from you along the ground. Every player the
    /// wave passes lights up with a diamond and a beam you can see through
    /// walls, which fade out over a couple of seconds, like a real sonar return.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class PulseRadarMod : Mod
    {
        private const int RingPoints = 64;
        private const int MaxBlips = 20;

        private readonly VrBindSetting _bind;
        private float _range = 40f;
        private float _speed = 30f;
        private float _autoInterval = 5f;
        private float _blipLife = 2.5f;
        private Color _color = new Color(0.25f, 1f, 0.85f, 1f);

        private bool _pinging;
        private float _pingStart;
        private Vector3 _origin;
        private float _nextAuto;
        private readonly HashSet<VRRig> _hit = new HashSet<VRRig>();

        private sealed class Blip
        {
            public VRRig Rig;
            public float Born;
            public LineRenderer Diamond;
            public LineRenderer Beam;
        }

        private readonly List<Blip> _blips = new List<Blip>();
        private GameObject _root;
        private LineRenderer _ring;
        private Material _overlay;

        public PulseRadarMod()
        {
            Name = "Pulse Radar";
            isToggle = true;
            _bind = new VrBindSetting(this, VrButton.None);
            _bind.AddTo(s => AddSetting(s), "Ping button");
            AddSetting(ModSetting.Slider("range", "Range", "How far the wave travels", 10f, 120f,
                () => _range, v => _range = v, v => v.ToString("0") + " m"));
            AddSetting(ModSetting.Slider("speed", "Wave speed", "How fast the ring expands", 8f, 80f,
                () => _speed, v => _speed = v, v => v.ToString("0") + " m/s"));
            AddSetting(ModSetting.Slider("auto", "Auto ping", "Ping by itself every few seconds (0 = off)", 0f, 15f,
                () => _autoInterval, v => _autoInterval = v, v => v < 0.5f ? "Off" : v.ToString("0") + " s"));
            AddSetting(ModSetting.Slider("life", "Blip time", "How long a found player stays lit", 0.5f, 6f,
                () => _blipLife, v => _blipLife = v, v => v.ToString("0.0") + " s"));
        }

        public override void OnEnable()
        {
            _nextAuto = Time.time + 0.5f;
        }

        public override void OnDisable()
        {
            if (_root != null) Object.Destroy(_root);
            if (_overlay != null) Object.Destroy(_overlay);
            if (_ringMat != null) Object.Destroy(_ringMat);
            _ringMat = null;
            _root = null;
            _overlay = null;
            _ring = null;
            _blips.Clear();
            _pinging = false;
        }

        public override void Update()
        {
            if (_bind.Pressed()) Ping();
            if (_autoInterval >= 0.5f && Time.time >= _nextAuto) Ping();

            if (_root == null) return;
            UpdateWave();
            UpdateBlips();
        }

        private void Ping()
        {
            _nextAuto = Time.time + Mathf.Max(0.5f, _autoInterval);
            Ensure();
            Transform head = ModKit.Head;
            _origin = head != null ? head.position : Vector3.zero;
            RaycastHit hit;
            if (Physics.Raycast(_origin, Vector3.down, out hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                _origin.y = hit.point.y + 0.05f;
            else
                _origin.y -= 1f;
            _pingStart = Time.time;
            _pinging = true;
            _hit.Clear();
            if (GorillaTagger.Instance != null) GorillaTagger.Instance.StartVibration(true, 0.2f, 0.05f);
        }

        private void UpdateWave()
        {
            if (!_pinging)
            {
                if (_ring != null) _ring.enabled = false;
                return;
            }

            float radius = (Time.time - _pingStart) * _speed;
            if (radius > _range)
            {
                _pinging = false;
                _ring.enabled = false;
                return;
            }

            float fade = 1f - radius / _range;
            for (int i = 0; i < RingPoints; i++)
            {
                float a = i * Mathf.PI * 2f / RingPoints;
                _ring.SetPosition(i, _origin + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
            Color c = _color;
            c.a = 0.85f * fade;
            _ring.startColor = c;
            _ring.endColor = c;
            _ring.startWidth = _ring.endWidth = 0.06f + radius * 0.004f;
            _ring.enabled = true;

            // Light up every player the wavefront has reached.
            List<VRRig> rigs = PlayerActions.GetRemoteRigs();
            if (rigs == null) return;
            for (int i = 0; i < rigs.Count; i++)
            {
                VRRig rig = rigs[i];
                if (rig == null || _hit.Contains(rig)) continue;
                Vector3 flat = rig.transform.position - _origin;
                flat.y = 0f;
                if (flat.magnitude <= radius)
                {
                    _hit.Add(rig);
                    AddBlip(rig);
                }
            }
        }

        private void AddBlip(VRRig rig)
        {
            if (_blips.Count >= MaxBlips) RemoveBlip(0);
            var blip = new Blip { Rig = rig, Born = Time.time };
            blip.Diamond = Line("Diamond", 5, true);
            blip.Beam = Line("Beam", 2, false);
            _blips.Add(blip);
        }

        private void UpdateBlips()
        {
            Camera camera = ModKit.ViewCamera;
            for (int i = _blips.Count - 1; i >= 0; i--)
            {
                Blip blip = _blips[i];
                float age = Time.time - blip.Born;
                if (blip.Rig == null || !blip.Rig.gameObject.activeInHierarchy || age > _blipLife)
                {
                    RemoveBlip(i);
                    continue;
                }

                Transform head = blip.Rig.headConstraint != null ? blip.Rig.headConstraint : blip.Rig.transform;
                Vector3 top = head.position + Vector3.up * 0.55f;
                float fade = 1f - age / _blipLife;
                float pop = Mathf.Clamp01(age * 6f);
                float size = 0.18f * pop * (1f + 0.15f * Mathf.Sin(age * 10f));
                Vector3 right = camera != null ? camera.transform.right : Vector3.right;

                blip.Diamond.SetPosition(0, top + Vector3.up * size);
                blip.Diamond.SetPosition(1, top + right * size);
                blip.Diamond.SetPosition(2, top - Vector3.up * size);
                blip.Diamond.SetPosition(3, top - right * size);
                blip.Diamond.SetPosition(4, top + Vector3.up * size);
                blip.Beam.SetPosition(0, head.position - Vector3.up * 0.6f);
                blip.Beam.SetPosition(1, top - Vector3.up * size);

                Color c = _color;
                c.a = 0.95f * fade;
                blip.Diamond.startColor = blip.Diamond.endColor = c;
                c.a = 0.45f * fade;
                blip.Beam.startColor = blip.Beam.endColor = c;
            }
        }

        private void RemoveBlip(int index)
        {
            Blip blip = _blips[index];
            if (blip.Diamond != null) Object.Destroy(blip.Diamond.gameObject);
            if (blip.Beam != null) Object.Destroy(blip.Beam.gameObject);
            _blips.RemoveAt(index);
        }

        private void Ensure()
        {
            if (_root != null) return;
            _root = new GameObject("NonsensePulseRadar");
            if (Plugin.Root != null) _root.transform.SetParent(Plugin.Root.transform, false);

            // Through-walls lines: no depth test.
            Shader shader = Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("GUI/Text Shader") ?? Shader.Find("Sprites/Default");
            _overlay = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _overlay.SetInt("_ZTest", (int)CompareFunction.Always);
            _overlay.SetInt("_ZWrite", 0);
            _overlay.SetInt("_Cull", (int)CullMode.Off);
            _overlay.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            _overlay.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            _overlay.renderQueue = 4100;

            _ringMat = ModKit.UnlitMaterial(Color.white); // the wave itself respects walls
            _ring = Line("Wave", RingPoints, true);
            _ring.sharedMaterial = _ringMat;
            _ring.enabled = false;
        }

        private Material _ringMat;

        private LineRenderer Line(string name, int points, bool loop)
        {
            LineRenderer line = ModKit.Line(name, _root.transform, 40, 0.025f, loop);
            // ModKit.Line makes its own material; drop it so blips do not leak one each.
            if (line.sharedMaterial != null) Object.Destroy(line.sharedMaterial);
            line.positionCount = points;
            line.sharedMaterial = _overlay;
            return line;
        }
    }
}
