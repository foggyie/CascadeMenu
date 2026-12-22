using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace NonsenseMenu.Mods.Fun
{
    /// <summary>
    /// China Hat: a cone hat floating above the head, with its colour,
    /// quality (smoothness), size and glow brim all changeable. Only you
    /// see it (on yourself, or on everyone).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Fun")]
    public sealed class ChinaHatMod : Mod
    {
        private static readonly string[] ColorNames =
            { "Player color", "Rainbow", "White", "Black", "Red", "Orange", "Yellow", "Green", "Cyan", "Blue", "Purple", "Pink" };
        private static readonly Color[] Presets =
        {
            Color.white, Color.white, Color.white, new Color(0.08f, 0.08f, 0.1f), new Color(1f, 0.25f, 0.25f),
            new Color(1f, 0.55f, 0.15f), new Color(1f, 0.9f, 0.3f), new Color(0.3f, 1f, 0.45f), new Color(0.35f, 0.9f, 1f),
            new Color(0.3f, 0.5f, 1f), new Color(0.7f, 0.45f, 1f), new Color(1f, 0.45f, 0.8f)
        };
        private static readonly string[] Qualities = { "Low (12 sides)", "Medium (24)", "High (48)", "Ultra (96)" };
        private static readonly int[] Sides = { 12, 24, 48, 96 };
        private static readonly string[] Targets = { "Only me", "Everyone", "Everyone but me" };

        private int _color = 1;             // rainbow
        private int _quality = 2;           // high
        private int _target;
        private float _opacity = 0.85f;
        private float _radius = 0.32f;
        private float _height = 0.16f;
        private float _offset = 0.24f;
        private bool _brim = true;
        private bool _shading = true;
        private bool _spin;
        private bool _tilt;

        private sealed class Hat
        {
            public GameObject Root;
            public MeshRenderer Renderer;
            public LineRenderer Brim;
        }

        private readonly Dictionary<VRRig, Hat> _hats = new Dictionary<VRRig, Hat>();
        private readonly List<VRRig> _gone = new List<VRRig>();
        private readonly HashSet<VRRig> _seen = new HashSet<VRRig>();
        private Mesh _mesh;
        private string _meshKey;
        private Material _material, _brimMaterial;
        private float _spinAngle;

        public ChinaHatMod()
        {
            Name = "China Hat";
            isToggle = true;
            AddSetting(ModSetting.Dropdown("color", "Color", "Hat color (player color follows each player's fur)",
                ColorNames, () => _color, v => _color = v));
            AddSetting(ModSetting.Slider("opacity", "Opacity", "How see-through the hat is", 0.15f, 1f,
                () => _opacity, v => _opacity = v, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Dropdown("quality", "Quality", "How smooth the cone is (more sides = rounder)",
                Qualities, () => _quality, v => _quality = v));
            AddSetting(ModSetting.Toggle("shading", "Shading", "Lighter tip, darker brim, so the cone looks 3D",
                () => _shading, v => _shading = v));
            AddSetting(ModSetting.Toggle("brim", "Glow brim", "A bright ring around the edge",
                () => _brim, v => _brim = v));
            AddSetting(ModSetting.Slider("radius", "Width", "How wide the hat is", 0.12f, 0.7f,
                () => _radius, v => _radius = v, v => Mathf.RoundToInt(v * 100f) + " cm"));
            AddSetting(ModSetting.Slider("height", "Height", "How tall the cone is", 0.04f, 0.5f,
                () => _height, v => _height = v, v => Mathf.RoundToInt(v * 100f) + " cm"));
            AddSetting(ModSetting.Slider("offset", "Above head", "How far above the head it floats", 0.05f, 0.6f,
                () => _offset, v => _offset = v, v => Mathf.RoundToInt(v * 100f) + " cm"));
            AddSetting(ModSetting.Toggle("spin", "Spin", "Slowly spins (shows best with rainbow)",
                () => _spin, v => _spin = v));
            AddSetting(ModSetting.Toggle("tilt", "Tilt with head", "Off: stays level. On: leans with the head",
                () => _tilt, v => _tilt = v));
            AddSetting(ModSetting.Dropdown("who", "Who wears it", "Only you, everyone, or everyone but you (only you see it)",
                Targets, () => _target, v => _target = v));
        }

        public override void OnDisable()
        {
            foreach (KeyValuePair<VRRig, Hat> pair in _hats) Free(pair.Value);
            _hats.Clear();
            if (_mesh != null) Object.Destroy(_mesh);
            if (_material != null) Object.Destroy(_material);
            if (_brimMaterial != null) Object.Destroy(_brimMaterial);
            _mesh = null;
            _meshKey = null;
            _material = _brimMaterial = null;
        }

        public override void LateUpdate()
        {
            EnsureMesh();
            if (_mesh == null || !EnsureMaterials()) return;
            if (_spin) _spinAngle = Mathf.Repeat(_spinAngle + Time.unscaledDeltaTime * 60f, 360f);

            _seen.Clear();
            if (_target != 2 && VRRig.LocalRig != null) Wear(VRRig.LocalRig, 0);
            if (_target != 0)
            {
                List<VRRig> rigs = PlayerActions.GetRemoteRigs();
                for (int i = 0; i < rigs.Count; i++)
                {
                    VRRig rig = rigs[i];
                    if (rig != null && rig.gameObject.activeInHierarchy && rig != VRRig.LocalRig) Wear(rig, i + 1);
                }
            }

            _gone.Clear();
            foreach (KeyValuePair<VRRig, Hat> pair in _hats) if (!_seen.Contains(pair.Key)) _gone.Add(pair.Key);
            for (int i = 0; i < _gone.Count; i++)
            {
                Free(_hats[_gone[i]]);
                _hats.Remove(_gone[i]);
            }
        }

        private void Wear(VRRig rig, int index)
        {
            _seen.Add(rig);
            Hat hat;
            if (!_hats.TryGetValue(rig, out hat) || hat.Root == null)
            {
                hat = Create();
                _hats[rig] = hat;
            }

            Transform head = rig.headMesh != null ? rig.headMesh.transform : rig.transform;
            float scale = rig.scaleFactor > 0.01f ? rig.scaleFactor : 1f;
            Vector3 position = head.position + Vector3.up * (_offset * scale);
            Quaternion rotation = _tilt ? head.rotation : Quaternion.Euler(0f, head.eulerAngles.y, 0f);
            if (_spin) rotation = rotation * Quaternion.Euler(0f, _spinAngle, 0f);
            hat.Root.transform.SetPositionAndRotation(position, rotation);
            hat.Root.transform.localScale = new Vector3(_radius, _height, _radius) * scale;

            Color color = HatColor(rig, index);
            color.a = _opacity;
            hat.Renderer.sharedMaterial = _material;
            var block = new MaterialPropertyBlock();
            block.SetColor("_Color", color);
            hat.Renderer.SetPropertyBlock(block);

            hat.Brim.enabled = _brim;
            if (_brim)
            {
                int sides = Sides[Mathf.Clamp(_quality, 0, Sides.Length - 1)];
                if (hat.Brim.positionCount != sides) hat.Brim.positionCount = sides;
                float r = _radius * scale;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    hat.Brim.SetPosition(i, position + rotation * new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
                }
                Color glow = Color.Lerp(color, Color.white, 0.35f);
                glow.a = Mathf.Clamp01(_opacity + 0.15f);
                hat.Brim.startColor = hat.Brim.endColor = glow;
                hat.Brim.widthMultiplier = 0.012f * scale;
            }
        }

        private Color HatColor(VRRig rig, int index)
        {
            switch (_color)
            {
                case 0:
                    try { return rig.playerColor; } catch { return Color.white; }
                case 1:
                    return Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.12f + index * 0.17f, 1f), 0.75f, 1f);
                default:
                    return Presets[Mathf.Clamp(_color, 0, Presets.Length - 1)];
            }
        }

        // -----------------------------------------------------------------
        // Cone mesh (unit size: radius 1, height 1), rebuilt when quality changes
        // -----------------------------------------------------------------
        private void EnsureMesh()
        {
            string key = _quality + "|" + _shading;
            if (_mesh != null && _meshKey == key) return;
            if (_mesh != null) Object.Destroy(_mesh);
            _meshKey = key;

            int sides = Sides[Mathf.Clamp(_quality, 0, Sides.Length - 1)];
            var vertices = new List<Vector3>(sides * 2 + 2);
            var colors = new List<Color32>(sides * 2 + 2);
            var triangles = new List<int>(sides * 6);

            // Each side gets its own tip vertex so the shading follows the faces.
            Color32 tip = _shading ? new Color32(255, 255, 255, 255) : new Color32(235, 235, 235, 255);
            Color32 edge = _shading ? new Color32(150, 150, 160, 255) : new Color32(235, 235, 235, 255);
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                int baseIndex = vertices.Count;
                vertices.Add(new Vector3(0f, 1f, 0f));
                vertices.Add(new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)));
                vertices.Add(new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)));
                // Faces on the "lit" side are a little brighter.
                float lit = _shading ? 0.85f + 0.15f * Mathf.Cos((a0 + a1) * 0.5f - 0.8f) : 1f;
                colors.Add(Shade(tip, lit));
                colors.Add(Shade(edge, lit));
                colors.Add(Shade(edge, lit));
                triangles.Add(baseIndex);
                triangles.Add(baseIndex + 2);
                triangles.Add(baseIndex + 1);
            }

            _mesh = new Mesh { name = "Nonsense China Hat", hideFlags = HideFlags.HideAndDontSave };
            _mesh.SetVertices(vertices);
            _mesh.SetColors(colors);
            _mesh.SetTriangles(triangles, 0);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
        }

        private static Color32 Shade(Color32 c, float k)
        {
            return new Color32((byte)Mathf.Clamp(c.r * k, 0f, 255f), (byte)Mathf.Clamp(c.g * k, 0f, 255f),
                (byte)Mathf.Clamp(c.b * k, 0f, 255f), c.a);
        }

        private bool EnsureMaterials()
        {
            if (_material != null && _brimMaterial != null) return true;
            Shader shader = Shader.Find("UI/Default");
            if (shader == null) return false;
            // UI/Default: unlit, see-through, both sides drawn, color = _Color × vertex color.
            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3100 };
            _brimMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3101 };
            // Normal depth test (hidden behind walls like a real hat).
            _material.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
            _brimMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
            return true;
        }

        private Hat Create()
        {
            var root = new GameObject("NonsenseChinaHat");
            if (Plugin.Root != null) root.transform.SetParent(Plugin.Root.transform, false);
            root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = _material;

            var brimGo = new GameObject("Brim");
            brimGo.transform.SetParent(root.transform, false);
            var brim = brimGo.AddComponent<LineRenderer>();
            brim.useWorldSpace = true;
            brim.loop = true;
            brim.numCapVertices = 0;
            brim.shadowCastingMode = ShadowCastingMode.Off;
            brim.receiveShadows = false;
            brim.sharedMaterial = _brimMaterial;

            return new Hat { Root = root, Renderer = renderer, Brim = brim };
        }

        public override void Update()
        {
            // The mesh is shared: a new quality swaps it on every hat.
            if (_mesh == null) return;
            foreach (KeyValuePair<VRRig, Hat> pair in _hats)
            {
                MeshFilter filter = pair.Value.Root != null ? pair.Value.Root.GetComponent<MeshFilter>() : null;
                if (filter != null && filter.sharedMesh != _mesh) filter.sharedMesh = _mesh;
            }
        }

        private static void Free(Hat hat)
        {
            if (hat != null && hat.Root != null) Object.Destroy(hat.Root);
        }
    }
}
