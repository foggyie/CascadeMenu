using System.Collections.Generic;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace NonsenseMenu.Mods.Visual
{
    /// <summary>
    /// Outline ESP: a glowing line around every other player, nothing else.
    /// Their monkey keeps its normal look; only the outline is added (and it
    /// shows through walls if you want). Only you see it.
    ///
    /// Fast path (no per-frame CPU work): a pushed-out copy of the body mesh
    /// is built ONCE (all monkeys share the same body), then two extra
    /// skinned renderers are attached to each player's own bones, so the GPU
    /// poses them with the player:
    ///   1. the body, invisible, marks its pixels in the stencil buffer;
    ///   2. the pushed-out shell draws only where the body is NOT = the rim.
    /// Seam vertices share one normal so the rim never cracks into pieces.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class OutlineEspMod : Mod
    {
        private static readonly string[] OutlineColors = { "Player color", "Cyan", "White", "Red", "Green", "Purple", "Yellow", "Rainbow" };
        private static readonly Color[] OutlinePresets =
        {
            Color.white, new Color(0.35f, 0.9f, 1f), Color.white, new Color(1f, 0.25f, 0.25f),
            new Color(0.3f, 1f, 0.45f), new Color(0.7f, 0.45f, 1f), new Color(1f, 0.9f, 0.3f), Color.white
        };

        private const int StencilBit = 64;
        private const string ObjectName = "NonsenseOutline";

        private int _color = 2;             // white
        private float _thickness = 0.8f;    // centimetres
        private bool _glow;
        private bool _throughWalls = true;
        private float _maxDistance = 150f;
        private bool _gradient = true;
        private int _color2 = 1;            // cyan
        private bool _gradientMove = true;

        /// <summary>The pushed-out copies of one body mesh, shared by every player using it.</summary>
        private sealed class Shell
        {
            public Mesh Source, Hull, Glow;
            public Vector3[] Base, Direction;
            public float[] Height;          // 0 = feet, 1 = head (bind pose)
            public Color32[] Colors, GlowColors;
            public string Key;
            public float NextColors;
        }

        private sealed class Ghost
        {
            public SkinnedMeshRenderer Skin;
            public GameObject Root;
            public SkinnedMeshRenderer Mask, Hull, Glow;
            public MaterialPropertyBlock Block;
            public Shell Shell;
        }

        private readonly Dictionary<VRRig, Ghost> _ghosts = new Dictionary<VRRig, Ghost>();
        private readonly Dictionary<Mesh, Shell> _shells = new Dictionary<Mesh, Shell>();
        private readonly List<VRRig> _gone = new List<VRRig>();
        private readonly HashSet<VRRig> _seen = new HashSet<VRRig>();
        private Material _maskMat, _outlineMat, _glowMat;
        private bool _materialsThroughWalls;
        private float _nextScan;

        public OutlineEspMod()
        {
            Name = "Outline ESP";
            isToggle = true;
            AddSetting(ModSetting.Dropdown("color", "Outline color", "Color of the outline around each player",
                OutlineColors, () => _color, v => _color = v));
            AddSetting(ModSetting.Toggle("gradient", "Gradient", "Blend the outline from the first color (top) to a second color (bottom)",
                () => _gradient, v => _gradient = v));
            AddSetting(ModSetting.Dropdown("color2", "Gradient color", "Second color of the gradient",
                OutlineColors, () => _color2, v => _color2 = v));
            AddSetting(ModSetting.Toggle("gradientMove", "Moving gradient", "The gradient slowly flows up and down the body",
                () => _gradientMove, v => _gradientMove = v));
            AddSetting(ModSetting.Slider("thickness", "Outline thickness", "How thick the outline is",
                0.3f, 3f, () => _thickness, v => _thickness = v, v => v.ToString("0.0") + " cm"));
            AddSetting(ModSetting.Toggle("glow", "Glow", "A soft glow outside the outline",
                () => _glow, v => _glow = v));
            AddSetting(ModSetting.Toggle("walls", "Through walls", "See the outline through walls and the map",
                () => _throughWalls, v => _throughWalls = v));
            AddSetting(ModSetting.Slider("distance", "Max distance", "Only outline players this close",
                20f, 300f, () => _maxDistance, v => _maxDistance = v, v => Mathf.RoundToInt(v) + " m"));
        }

        public override void OnDisable()
        {
            foreach (KeyValuePair<VRRig, Ghost> pair in _ghosts) Free(pair.Value);
            _ghosts.Clear();
            foreach (KeyValuePair<Mesh, Shell> pair in _shells) FreeShell(pair.Value);
            _shells.Clear();
            foreach (KeyValuePair<VRRig, Baked> pair in _baked) FreeBaked(pair.Value);
            _baked.Clear();
            _checkAt = -1f;
            DestroyMaterials();
        }

        // -----------------------------------------------------------------
        // Materials: UI/Default has stencil, color mask and z-test properties.
        // -----------------------------------------------------------------
        private Material MakeMaterial(int queue, bool mask)
        {
            Shader shader = Shader.Find("UI/Default");
            if (shader == null) return null;
            var material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = queue };
            material.SetInt("_Stencil", StencilBit);
            material.SetInt("_StencilReadMask", StencilBit);
            material.SetInt("_StencilWriteMask", StencilBit);
            material.SetInt("_StencilComp", (int)(mask ? CompareFunction.Always : CompareFunction.NotEqual));
            material.SetInt("_StencilOp", (int)(mask ? StencilOp.Replace : StencilOp.Keep));
            material.SetInt("_ColorMask", mask ? 0 : 15); // the body mask is invisible
            material.SetInt("unity_GUIZTestMode", (int)(_throughWalls ? CompareFunction.Always : CompareFunction.LessEqual));
            return material;
        }

        private bool EnsureMaterials()
        {
            if (_maskMat != null && _materialsThroughWalls == _throughWalls) return true;
            // New materials: every attached renderer is rebuilt with them.
            foreach (KeyValuePair<VRRig, Ghost> pair in _ghosts) Free(pair.Value);
            _ghosts.Clear();
            DestroyMaterials();
            _materialsThroughWalls = _throughWalls;
            _maskMat = MakeMaterial(4000, true);
            _glowMat = MakeMaterial(4001, false);
            _outlineMat = MakeMaterial(4002, false);
            return _maskMat != null && _outlineMat != null && _glowMat != null;
        }

        private void DestroyMaterials()
        {
            if (_maskMat != null) Object.Destroy(_maskMat);
            if (_outlineMat != null) Object.Destroy(_outlineMat);
            if (_glowMat != null) Object.Destroy(_glowMat);
            _maskMat = _outlineMat = _glowMat = null;
        }

        // -----------------------------------------------------------------
        // Frame: only cheap bookkeeping, the GPU does the posing.
        // -----------------------------------------------------------------
        public override void LateUpdate()
        {
            if (!EnsureMaterials()) return;
            Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
            if (camera == null) return;
            Vector3 eye = camera.transform.position;
            float maxSq = _maxDistance * _maxDistance;
            float now = Time.unscaledTime;

            if (_bakeMode)
            {
                BakeFrame(eye, maxSq);
                return;
            }

            // Shell shape / colors follow the settings.
            foreach (KeyValuePair<Mesh, Shell> pair in _shells) UpdateShell(pair.Value, now);
            CheckVisible(now);

            bool scan = now >= _nextScan;
            if (scan) _nextScan = now + 0.25f;

            _seen.Clear();
            IReadOnlyList<RigContainer> rigs = VRRigCache.ActiveRigContainers;
            if (rigs != null)
            {
                int index = 0;
                for (int i = 0; i < rigs.Count; i++)
                {
                    RigContainer container = rigs[i];
                    VRRig rig = container != null ? container.Rig : null;
                    if (rig == null || rig.isOfflineVRRig || rig == VRRig.LocalRig || !rig.gameObject.activeInHierarchy) continue;
                    SkinnedMeshRenderer skin = rig.mainSkin;
                    if (skin == null || skin.sharedMesh == null) continue;
                    _seen.Add(rig);

                    Ghost ghost;
                    if (!_ghosts.TryGetValue(rig, out ghost) || ghost.Skin != skin || ghost.Root == null)
                    {
                        if (ghost != null) Free(ghost);
                        ghost = Attach(rig, skin);
                        if (ghost == null) continue;
                        _ghosts[rig] = ghost;
                    }

                    bool inRange = (rig.transform.position - eye).sqrMagnitude <= maxSq;
                    if (ghost.Root.activeSelf != inRange) ghost.Root.SetActive(inRange);
                    if (!inRange) { index++; continue; }

                    if (ghost.Glow != null && ghost.Glow.enabled != _glow) ghost.Glow.enabled = _glow;
                    Tint(ghost, rig, index);
                    index++;
                }
            }

            if (!scan) return;
            // Players who left.
            _gone.Clear();
            foreach (KeyValuePair<VRRig, Ghost> pair in _ghosts) if (!_seen.Contains(pair.Key)) _gone.Add(pair.Key);
            for (int i = 0; i < _gone.Count; i++)
            {
                Free(_ghosts[_gone[i]]);
                _ghosts.Remove(_gone[i]);
            }
        }

        // -----------------------------------------------------------------
        // Safety net: if the GPU outline never shows, use baking instead.
        // -----------------------------------------------------------------
        private bool _bakeMode;
        private float _checkAt = -1f;
        private bool _checked;

        private void CheckVisible(float now)
        {
            if (_checked || _ghosts.Count == 0) return;
            if (_checkAt < 0f) { _checkAt = now + 1.5f; return; }
            if (now < _checkAt) return;

            int bodies = 0, outlines = 0;
            foreach (KeyValuePair<VRRig, Ghost> pair in _ghosts)
            {
                Ghost g = pair.Value;
                if (g.Root == null || !g.Root.activeInHierarchy || g.Skin == null) continue;
                if (g.Skin.isVisible || g.Mask.isVisible) bodies++;
                if (g.Hull.isVisible) outlines++;
            }
            if (bodies == 0) { _checkAt = now + 1f; return; } // nobody on screen yet: check again later
            _checked = true;
            Debug.Log("[Nonsense] Outline ESP: GPU outline " + (outlines > 0 ? "visible" : "NOT visible") +
                      " (" + outlines + "/" + bodies + "), body scale " + BodyScale().ToString("0.0000"));
            if (outlines == 0)
            {
                _bakeMode = true;
                foreach (KeyValuePair<VRRig, Ghost> pair in _ghosts) Free(pair.Value);
                _ghosts.Clear();
                Debug.LogWarning("[Nonsense] Outline ESP: switched to baked outline.");
            }
        }

        private sealed class Baked
        {
            public SkinnedMeshRenderer Skin;
            public Mesh Body, Hull;
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public Vector3[] Pushed;
            public Color32[] Colors;
            public int[] Group;
            public Vector3[] GroupNormal;
            public int Count = -1;
            public bool Ready;
        }

        private readonly Dictionary<VRRig, Baked> _baked = new Dictionary<VRRig, Baked>();
        private int _bakeCursor;
        private const int BakesPerFrame = 3;

        /// <summary>Baked fallback: only a few players re-posed per frame (round robin), the rest reuse their last shape.</summary>
        private void BakeFrame(Vector3 eye, float maxSq)
        {
            _seen.Clear();
            IReadOnlyList<RigContainer> rigs = VRRigCache.ActiveRigContainers;
            if (rigs == null) return;
            int alive = 0, index = 0;
            for (int i = 0; i < rigs.Count; i++)
            {
                VRRig rig = rigs[i] != null ? rigs[i].Rig : null;
                if (rig == null || rig.isOfflineVRRig || rig == VRRig.LocalRig || !rig.gameObject.activeInHierarchy) continue;
                SkinnedMeshRenderer skin = rig.mainSkin;
                if (skin == null || skin.sharedMesh == null) continue;
                if ((rig.transform.position - eye).sqrMagnitude > maxSq) continue;
                _seen.Add(rig);

                Baked b;
                if (!_baked.TryGetValue(rig, out b) || b.Skin != skin)
                {
                    if (b != null) FreeBaked(b);
                    b = new Baked
                    {
                        Skin = skin,
                        Body = new Mesh { hideFlags = HideFlags.HideAndDontSave },
                        Hull = new Mesh { hideFlags = HideFlags.HideAndDontSave }
                    };
                    b.Body.MarkDynamic();
                    b.Hull.MarkDynamic();
                    _baked[rig] = b;
                }
                // About BakesPerFrame players re-posed each frame, taking turns.
                int slices = Mathf.Max(1, (_baked.Count + BakesPerFrame - 1) / BakesPerFrame);
                bool turn = !b.Ready || alive % slices == _bakeCursor % slices;
                if (turn) Rebake(b, skin, rig, index);
                alive++;
                if (b.Ready)
                {
                    Matrix4x4 matrix = skin.transform.localToWorldMatrix;
                    for (int s = 0; s < b.Body.subMeshCount; s++)
                    {
                        Graphics.DrawMesh(b.Body, matrix, _maskMat, 0, null, s, null, ShadowCastingMode.Off, false);
                        Graphics.DrawMesh(b.Hull, matrix, _outlineMat, 0, null, s, null, ShadowCastingMode.Off, false);
                    }
                }
                index++;
            }
            _bakeCursor++;

            _gone.Clear();
            foreach (KeyValuePair<VRRig, Baked> pair in _baked) if (!_seen.Contains(pair.Key)) _gone.Add(pair.Key);
            for (int i = 0; i < _gone.Count; i++)
            {
                FreeBaked(_baked[_gone[i]]);
                _baked.Remove(_gone[i]);
            }
        }

        private void Rebake(Baked b, SkinnedMeshRenderer skin, VRRig rig, int index)
        {
            skin.BakeMesh(b.Body);
            b.Body.GetVertices(b.Vertices);
            b.Body.GetNormals(b.Normals);
            int count = b.Vertices.Count;
            if (count == 0 || b.Normals.Count != count) return;
            if (count != b.Count)
            {
                b.Count = count;
                b.Pushed = new Vector3[count];
                b.Colors = new Color32[count];
                b.Group = new int[count];
                var groups = new Dictionary<Vector3Int, int>(count);
                for (int v = 0; v < count; v++)
                {
                    Vector3 p = b.Vertices[v];
                    var key = new Vector3Int(Mathf.RoundToInt(p.x * 10000f), Mathf.RoundToInt(p.y * 10000f), Mathf.RoundToInt(p.z * 10000f));
                    int g;
                    if (!groups.TryGetValue(key, out g)) { g = groups.Count; groups[key] = g; }
                    b.Group[v] = g;
                }
                b.GroupNormal = new Vector3[groups.Count];
                b.Hull.Clear();
                b.Hull.SetVertices(b.Vertices);
                b.Hull.subMeshCount = b.Body.subMeshCount;
                for (int s = 0; s < b.Body.subMeshCount; s++) b.Hull.SetTriangles(b.Body.GetTriangles(s), s, false);
                b.Hull.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
            }
            System.Array.Clear(b.GroupNormal, 0, b.GroupNormal.Length);
            for (int v = 0; v < count; v++) b.GroupNormal[b.Group[v]] += b.Normals[v];
            for (int g = 0; g < b.GroupNormal.Length; g++) b.GroupNormal[g].Normalize();

            float push = _thickness * 0.01f / Mathf.Max(0.01f, skin.transform.lossyScale.x);
            Vector3 up = skin.transform.InverseTransformDirection(Vector3.up).normalized;
            Bounds bounds = b.Body.bounds;
            Vector3 e = bounds.extents;
            float reach = Mathf.Abs(up.x) * e.x + Mathf.Abs(up.y) * e.y + Mathf.Abs(up.z) * e.z;
            float low = Vector3.Dot(bounds.center, up) - reach, span = Mathf.Max(0.0001f, reach * 2f);
            Color top = PresetColor(rig, index, _color);
            Color bottom = _gradient ? PresetColor(rig, index, _color2) : top;
            float shift = _gradientMove ? Time.unscaledTime * 0.35f : 0f;
            for (int v = 0; v < count; v++)
            {
                Vector3 p = b.Vertices[v];
                b.Pushed[v] = p + b.GroupNormal[b.Group[v]] * push;
                float t = (Vector3.Dot(p, up) - low) / span;
                if (_gradientMove) t = Mathf.PingPong(t + shift, 1f);
                b.Colors[v] = _gradient ? Color.Lerp(bottom, top, t) : top;
            }
            b.Hull.SetVertices(b.Pushed);
            b.Hull.SetColors(b.Colors);
            b.Ready = true;
        }

        private static void FreeBaked(Baked b)
        {
            if (b == null) return;
            if (b.Body != null) Object.Destroy(b.Body);
            if (b.Hull != null) Object.Destroy(b.Hull);
        }

        /// <summary>Per-player tint (player color / rainbow); preset colors live in the shell.</summary>
        private void Tint(Ghost ghost, VRRig rig, int index)
        {
            Color tint = Color.white;
            if (_color == 0 || _color == 7) tint = PresetColor(rig, index, _color);
            ghost.Block.SetColor("_Color", tint);
            ghost.Hull.SetPropertyBlock(ghost.Block);
            if (ghost.Glow != null) ghost.Glow.SetPropertyBlock(ghost.Block);
        }

        // -----------------------------------------------------------------
        // Attaching to a player
        // -----------------------------------------------------------------
        private Ghost Attach(VRRig rig, SkinnedMeshRenderer skin)
        {
            Shell shell = GetShell(skin, rig);
            if (shell == null) return null;
            try
            {
                var root = new GameObject(ObjectName);
                root.layer = skin.gameObject.layer;
                root.transform.SetParent(skin.transform.parent, false);
                root.transform.localPosition = skin.transform.localPosition;
                root.transform.localRotation = skin.transform.localRotation;
                root.transform.localScale = skin.transform.localScale;

                var ghost = new Ghost { Skin = skin, Root = root, Shell = shell, Block = new MaterialPropertyBlock() };
                ghost.Mask = Renderer(root, "Mask", skin, skin.sharedMesh, _maskMat);
                ghost.Hull = Renderer(root, "Outline", skin, shell.Hull, _outlineMat);
                ghost.Glow = Renderer(root, "Glow", skin, shell.Glow, _glowMat);
                ghost.Glow.enabled = _glow;
                return ghost;
            }
            catch (System.Exception exception)
            {
                LogOnceWarn("attach", exception);
                return null;
            }
        }

        private static SkinnedMeshRenderer Renderer(GameObject root, string name, SkinnedMeshRenderer skin, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.layer = skin.gameObject.layer;
            go.transform.SetParent(root.transform, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = skin.bones;
            smr.rootBone = skin.rootBone;
            smr.localBounds = skin.localBounds;
            smr.updateWhenOffscreen = false;
            smr.shadowCastingMode = ShadowCastingMode.Off;
            smr.receiveShadows = false;
            smr.lightProbeUsage = LightProbeUsage.Off;
            smr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            smr.skinnedMotionVectors = false;
            int subs = Mathf.Max(1, mesh.subMeshCount);
            var materials = new Material[subs];
            for (int i = 0; i < subs; i++) materials[i] = material;
            smr.sharedMaterials = materials;
            return smr;
        }

        // -----------------------------------------------------------------
        // Shell (built once per body mesh)
        // -----------------------------------------------------------------
        private Shell GetShell(SkinnedMeshRenderer skin, VRRig rig)
        {
            Mesh source = skin.sharedMesh;
            Shell shell;
            if (_shells.TryGetValue(source, out shell)) return shell;
            if (!source.isReadable)
            {
                LogOnceWarn("mesh", new System.Exception("body mesh is not readable"));
                return null;
            }

            // Remove the rig's own size so every monkey (big or small) gets the same thickness.
            float rigScale = rig.scaleFactor > 0.01f ? rig.scaleFactor : 1f;
            _bodyScale = Mathf.Max(0.0001f, skin.transform.lossyScale.x / rigScale);
            shell = new Shell { Source = source };
            shell.Base = source.vertices;
            Vector3[] normals = source.normals;
            int count = shell.Base.Length;
            if (count == 0 || normals.Length != count) return null;

            // Seams: vertices at one spot get one averaged normal.
            var groups = new Dictionary<Vector3Int, int>(count);
            var group = new int[count];
            const float grid = 10000f;
            for (int v = 0; v < count; v++)
            {
                Vector3 p = shell.Base[v];
                var key = new Vector3Int(Mathf.RoundToInt(p.x * grid), Mathf.RoundToInt(p.y * grid), Mathf.RoundToInt(p.z * grid));
                int g;
                if (!groups.TryGetValue(key, out g)) { g = groups.Count; groups[key] = g; }
                group[v] = g;
            }
            var sum = new Vector3[groups.Count];
            for (int v = 0; v < count; v++) sum[group[v]] += normals[v];
            shell.Direction = new Vector3[count];
            for (int v = 0; v < count; v++) shell.Direction[v] = sum[group[v]].normalized;

            // Head-to-feet position of each vertex, for the gradient.
            Vector3 up = skin.transform.InverseTransformDirection(rig.transform.up).normalized;
            float low = float.MaxValue, high = float.MinValue;
            for (int v = 0; v < count; v++)
            {
                float h = Vector3.Dot(shell.Base[v], up);
                if (h < low) low = h;
                if (h > high) high = h;
            }
            float span = Mathf.Max(0.0001f, high - low);
            shell.Height = new float[count];
            for (int v = 0; v < count; v++) shell.Height[v] = (Vector3.Dot(shell.Base[v], up) - low) / span;

            shell.Hull = Object.Instantiate(source);
            shell.Hull.name = "Nonsense Outline Shell";
            shell.Hull.hideFlags = HideFlags.HideAndDontSave;
            shell.Glow = Object.Instantiate(source);
            shell.Glow.name = "Nonsense Outline Glow";
            shell.Glow.hideFlags = HideFlags.HideAndDontSave;
            shell.Colors = new Color32[count];
            shell.GlowColors = new Color32[count];
            _shells[source] = shell;
            UpdateShell(shell, Time.unscaledTime);
            return shell;
        }

        /// <summary>Re-shapes the shell when the thickness changes; re-colors it for the gradient.</summary>
        private void UpdateShell(Shell shell, float now)
        {
            // Mesh units → world: the body's bind pose is in the renderer's space.
            string key = _thickness.ToString("0.00");
            if (shell.Key != key)
            {
                shell.Key = key;
                float push = _thickness * 0.01f / BodyScale();
                int count = shell.Base.Length;
                var hull = new Vector3[count];
                var glow = new Vector3[count];
                for (int v = 0; v < count; v++)
                {
                    hull[v] = shell.Base[v] + shell.Direction[v] * push;
                    glow[v] = shell.Base[v] + shell.Direction[v] * push * 2.4f;
                }
                shell.Hull.vertices = hull;
                shell.Glow.vertices = glow;
                shell.Hull.RecalculateBounds();
                shell.Glow.RecalculateBounds();
                shell.NextColors = 0f;
            }

            // Colors: once, or ~20 times a second while the gradient moves.
            if (now < shell.NextColors) return;
            shell.NextColors = _gradient && _gradientMove ? now + 0.05f : float.MaxValue;

            Color top = _color == 0 || _color == 7 ? Color.white : OutlinePresets[Mathf.Clamp(_color, 0, OutlinePresets.Length - 1)];
            Color bottom = !_gradient ? top
                : _color2 == 0 || _color2 == 7 ? Color.white : OutlinePresets[Mathf.Clamp(_color2, 0, OutlinePresets.Length - 1)];
            float shift = _gradientMove ? now * 0.35f : 0f;
            for (int v = 0; v < shell.Height.Length; v++)
            {
                float t = shell.Height[v];
                if (_gradientMove) t = Mathf.PingPong(t + shift, 1f);
                Color c = _gradient ? Color.Lerp(bottom, top, t) : top;
                shell.Colors[v] = c;
                shell.GlowColors[v] = new Color(c.r, c.g, c.b, 0.3f);
            }
            shell.Hull.colors32 = shell.Colors;
            shell.Glow.colors32 = shell.GlowColors;
            _lastColorKey = _color + "|" + _color2 + "|" + _gradient + "|" + _gradientMove;
        }

        private string _lastColorKey;

        private float _bodyScale = -1f;

        /// <summary>Mesh-to-world scale of a monkey body (the skin's own scale, as the baked version used).</summary>
        private float BodyScale()
        {
            return _bodyScale > 0f ? _bodyScale : 1f;
        }

        public override void Update()
        {
            // Color settings changed: re-color the shells now.
            string colorKey = _color + "|" + _color2 + "|" + _gradient + "|" + _gradientMove;
            if (colorKey != _lastColorKey)
            {
                foreach (KeyValuePair<Mesh, Shell> pair in _shells) pair.Value.NextColors = 0f;
                _lastColorKey = colorKey;
            }
        }

        // -----------------------------------------------------------------
        // Helpers
        // -----------------------------------------------------------------
        private static Color PresetColor(VRRig rig, int index, int choice)
        {
            switch (choice)
            {
                case 0: return Bright(RigColor(rig));
                case 7: return Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.15f + index * 0.13f, 1f), 0.8f, 1f);
                default: return OutlinePresets[Mathf.Clamp(choice, 0, OutlinePresets.Length - 1)];
            }
        }

        private static Color RigColor(VRRig rig)
        {
            try { return rig.playerColor; }
            catch { return Color.white; }
        }

        /// <summary>Player colors can be dark: lift them so the outline always pops.</summary>
        private static Color Bright(Color c)
        {
            float h, s, v;
            Color.RGBToHSV(c, out h, out s, out v);
            return Color.HSVToRGB(h, Mathf.Clamp01(s), Mathf.Max(v, 0.85f));
        }

        private static readonly HashSet<string> Logged = new HashSet<string>();

        private static void LogOnceWarn(string what, System.Exception exception)
        {
            if (!Logged.Add(what)) return;
            Debug.LogWarning("[Nonsense] Outline ESP " + what + ": " + exception.Message);
        }

        private static void Free(Ghost ghost)
        {
            if (ghost == null) return;
            if (ghost.Root != null) Object.Destroy(ghost.Root);
        }

        private static void FreeShell(Shell shell)
        {
            if (shell == null) return;
            if (shell.Hull != null) Object.Destroy(shell.Hull);
            if (shell.Glow != null) Object.Destroy(shell.Glow);
        }
    }
}
