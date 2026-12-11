using System;
using System.Collections.Generic;
using CascadeMenu.Mods.Player;
using CascadeMenu.Mods.Tools;
using CascadeMenu.Mods.Visual;
using CascadeMenu.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CascadeMenu.Menu.Skins
{
    /// <summary>
    /// ESP preview window: a live copy of a real gorilla rig (yours, or the
    /// nearest player) standing in a hidden studio, filmed by its own camera,
    /// with the ESP drawn on top exactly as the current settings would draw it:
    /// box (3D, corners or 2D), skeleton, tracer, chams, name and marker.
    ///
    /// On PC it is a draggable window whose chips switch each ESP part on and
    /// off; in VR it is a panel beside you, controlled from the menu.
    /// Nothing is networked: the rig copy is baked meshes far below the map.
    /// </summary>
    internal sealed class EspPreview : MonoBehaviour
    {
        private const int TexW = 360;
        private const int TexH = 300;
        private const int Bar = 18;            // title bar height (pixels)
        private const int Chips = 20;          // chip row height at the bottom
        private const int ViewH = TexH - Bar - Chips;
        private static readonly Vector3 StudioOrigin = new Vector3(0f, -9000f, 0f);

        private static EspPreview _instance;

        internal static bool IsOpen { get { return _instance != null && _instance._open; } }
        internal static int Target;            // 0 = you, 1 = nearest player
        internal static float Turn;            // extra yaw in degrees
        internal static bool PretendInfected;

        private static readonly string[] ChipNames = { "BOX", "BONES", "TRACER", "CHAMS", "NAME", "MARKER" };
        private static readonly Color DefaultBoxColor = new Color(0.36f, 1f, 0.62f, 0.88f);
        private static readonly Color InfectedColor = new Color(1f, 0.23f, 0.12f, 0.94f);
        private static readonly Color[] PresetColors =
        {
            new Color(0.1f, 0.85f, 1f, 1f),
            new Color(0.25f, 1f, 0.35f, 1f),
            new Color(1f, 0.48f, 0.12f, 1f),
            new Color(1f, 0.18f, 0.78f, 1f)
        };
        private static readonly int[] EdgeCorners =
        {
            0,1, 1,2, 2,3, 3,0, 4,5, 5,6, 6,7, 7,4, 0,4, 1,5, 2,6, 3,7
        };

        private bool _open;
        private WavePixels _pixels;
        private RenderTexture _rt;
        private Camera _cam;
        private GameObject _studio;
        private readonly List<GameObject> _copies = new List<GameObject>();
        private readonly List<Mesh> _bakedMeshes = new List<Mesh>();
        private readonly List<Renderer> _copyRenderers = new List<Renderer>();
        private Material _chamMaterial;
        private bool _chamsShown;
        private float _nextBake;
        private float _nextDraw;
        private VRRig _rig;
        private string _status = string.Empty;

        // PC window
        private Rect _window = new Rect(60f, 80f, TexW * 1.5f, TexH * 1.5f);
        private bool _dragging;
        private Vector2 _dragOffset;
        private bool _turning;
        private float _turnStartX;
        private float _turnStart;

        // VR panel
        private GameObject _panel;
        private Material _viewMaterial;
        private Material _overlayMaterial;
        private Mesh _quadMesh;

        private readonly Vector3[] _corners = new Vector3[8];

        internal static void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        internal static void Open()
        {
            if (_instance == null)
            {
                if (Plugin.Root == null) return;
                _instance = Plugin.Root.AddComponent<EspPreview>();
            }
            _instance.SetOpen(true);
        }

        internal static void Close()
        {
            if (_instance != null) _instance.SetOpen(false);
        }

        /// <summary>Moves the VR panel back beside your head.</summary>
        internal static void BringHere()
        {
            if (_instance != null && _instance._open) _instance.PlacePanel();
        }

        private static MenuConfig Config
        {
            get
            {
                CascadeMenuBehaviour menu = CascadeMenuBehaviour.Instance;
                return menu != null ? menu.Config : null;
            }
        }

        private void SetOpen(bool open)
        {
            if (open == _open) return;
            _open = open;
            if (open)
            {
                Build();
                _nextBake = 0f;
                _nextDraw = 0f;
                _cam.enabled = true;
                if (CascadeMenuBehaviour.IsVrActive())
                {
                    PlacePanel();
                    _panel.SetActive(true);
                }
            }
            else
            {
                if (_cam != null) _cam.enabled = false;
                if (_panel != null) _panel.SetActive(false);
                ClearCopies();
                _dragging = false;
                _turning = false;
            }
        }

        // ------------------------------------------------------------------
        // Setup
        // ------------------------------------------------------------------

        private void Build()
        {
            if (_pixels != null) return;
            _pixels = new WavePixels(TexW, TexH);
            _rt = new RenderTexture(TexW * 2, ViewH * 2, 24, RenderTextureFormat.ARGB32)
            {
                name = "Cascade ESP Preview",
                hideFlags = HideFlags.HideAndDontSave,
                antiAliasing = 1
            };
            _rt.Create();

            _studio = new GameObject("CascadeEspPreviewStudio");
            _studio.transform.position = StudioOrigin;
            DontDestroyOnLoad(_studio);

            var camObject = new GameObject("CascadeEspPreviewCamera");
            camObject.transform.SetParent(_studio.transform, false);
            _cam = camObject.AddComponent<Camera>();
            _cam.targetTexture = _rt;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.06f, 0.07f, 0.1f, 1f);
            _cam.cullingMask = 1 << StudioLayer();
            _cam.fieldOfView = 34f;
            _cam.nearClipPlane = 0.05f;
            _cam.farClipPlane = 20f;
            _cam.allowHDR = false;
            _cam.allowMSAA = false;
            _cam.depth = -50f;
            _cam.enabled = false;

            Shader ui = Shader.Find("UI/Default");
            _chamMaterial = new Material(ui) { hideFlags = HideFlags.HideAndDontSave };

            _quadMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "Cascade ESP Preview Quad" };
            _quadMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f)
            };
            _quadMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            _quadMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            _quadMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _quadMesh.RecalculateBounds();

            float aspect = TexW / (float)TexH;
            _panel = new GameObject("CascadeEspPreviewPanel");
            if (Plugin.Root != null) _panel.transform.SetParent(Plugin.Root.transform, false);
            _panel.transform.localScale = new Vector3(0.42f * aspect, 0.42f, 1f);

            // The camera picture fills the view area between the title bar and the chips.
            _viewMaterial = new Material(ui) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3140, mainTexture = _rt };
            GameObject view = Quad("View", _viewMaterial);
            float top = Bar / (float)TexH, bottom = Chips / (float)TexH;
            view.transform.localPosition = new Vector3(0f, (bottom - top) * 0.5f, 0.001f);
            view.transform.localScale = new Vector3(1f, 1f - top - bottom, 1f);

            _overlayMaterial = new Material(ui) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3141, mainTexture = _pixels.Texture };
            Quad("Overlay", _overlayMaterial);
            _panel.SetActive(false);
        }

        private GameObject Quad(string name, Material material)
        {
            var quad = new GameObject(name);
            quad.transform.SetParent(_panel.transform, false);
            quad.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
            var renderer = quad.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return quad;
        }

        // An unnamed layer, so the studio camera sees only the rig copy.
        private static int _studioLayer = -1;
        private static int StudioLayer()
        {
            if (_studioLayer >= 0) return _studioLayer;
            for (int i = 31; i >= 8; i--)
            {
                if (string.IsNullOrEmpty(LayerMask.LayerToName(i)))
                {
                    _studioLayer = i;
                    return i;
                }
            }
            _studioLayer = 31;
            return _studioLayer;
        }

        private void PlacePanel()
        {
            Camera eye = CascadeMenuBehaviour.ResolveViewCamera();
            if (eye == null || _panel == null) return;
            Vector3 forward = eye.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 pos = eye.transform.position + forward * 0.75f + right * 0.5f - Vector3.up * 0.05f;
            _panel.transform.position = pos;
            _panel.transform.rotation = Quaternion.LookRotation(pos - eye.transform.position, Vector3.up);
        }

        // ------------------------------------------------------------------
        // Rig copy
        // ------------------------------------------------------------------

        private VRRig PickRig()
        {
            VRRig local = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
            if (Target == 0 || local == null) return local;

            VRRig best = null;
            float bestDist = float.MaxValue;
            List<VRRig> rigs = PlayerActions.GetRemoteRigs();
            for (int i = 0; i < rigs.Count; i++)
            {
                VRRig rig = rigs[i];
                if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                float d = (rig.transform.position - local.transform.position).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = rig; }
            }
            return best ?? local;
        }

        private Transform HeadOf(VRRig rig)
        {
            return rig.headConstraint != null ? rig.headConstraint : rig.transform;
        }

        private Quaternion Facing(VRRig rig)
        {
            Vector3 forward = HeadOf(rig).forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) { forward = rig.transform.forward; forward.y = 0f; }
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            return Quaternion.LookRotation(forward.normalized, Vector3.up);
        }

        /// <summary>A point on the live rig, moved into the studio (rig facing +Z).</summary>
        private Vector3 ToStudio(Vector3 world)
        {
            Transform head = HeadOf(_rig);
            Quaternion yaw = Quaternion.Euler(0f, 180f + Turn, 0f) * Quaternion.Inverse(Facing(_rig));
            return StudioOrigin + yaw * (world - head.position);
        }

        private void ClearCopies()
        {
            for (int i = 0; i < _copies.Count; i++) if (_copies[i] != null) Destroy(_copies[i]);
            for (int i = 0; i < _bakedMeshes.Count; i++) if (_bakedMeshes[i] != null) Destroy(_bakedMeshes[i]);
            _copies.Clear();
            _bakedMeshes.Clear();
            _copyRenderers.Clear();
            _chamsShown = false;
        }

        private void Bake()
        {
            ClearCopies();
            _rig = PickRig();
            if (_rig == null)
            {
                _status = "NO RIG YET";
                return;
            }
            _status = string.Empty;

            Transform head = HeadOf(_rig);
            Quaternion yaw = Quaternion.Euler(0f, 180f + Turn, 0f) * Quaternion.Inverse(Facing(_rig));
            int layer = StudioLayer();
            float limit = 3f * Mathf.Max(0.2f, _rig.scaleFactor);

            Renderer[] renderers = _rig.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < renderers.Length && _copies.Count < 160; i++)
            {
                Renderer source = renderers[i];
                if (source == null || !source.enabled || source is ParticleSystemRenderer || source is LineRenderer) continue;
                if (source.gameObject.layer == 5) continue; // name tags, UI
                if ((source.transform.position - head.position).sqrMagnitude > limit * limit) continue;

                Mesh mesh = null;
                bool baked = false;
                var skinned = source as SkinnedMeshRenderer;
                if (skinned != null)
                {
                    if (skinned.sharedMesh == null) continue;
                    mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                    try { skinned.BakeMesh(mesh, true); }
                    catch { Destroy(mesh); continue; }
                    baked = true;
                }
                else if (source is MeshRenderer)
                {
                    MeshFilter filter = source.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) continue;
                    mesh = filter.sharedMesh;
                }
                else continue;

                var copy = new GameObject("RigCopy");
                copy.layer = layer;
                copy.transform.SetParent(_studio.transform, false);
                copy.transform.position = StudioOrigin + yaw * (source.transform.position - head.position);
                copy.transform.rotation = yaw * source.transform.rotation;
                copy.transform.localScale = baked ? Vector3.one : source.transform.lossyScale;
                copy.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = copy.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                _copies.Add(copy);
                _copyRenderers.Add(renderer);
                if (baked) _bakedMeshes.Add(mesh);
            }
        }

        // ------------------------------------------------------------------
        // Frame
        // ------------------------------------------------------------------

        private void LateUpdate()
        {
            if (!_open || _pixels == null) return;
            MenuConfig config = Config;
            if (config == null) return;

            float now = Time.unscaledTime;
            if (now >= _nextBake || _rig == null)
            {
                _nextBake = now + 0.2f;
                Bake();
            }

            // The camera looks at the copy's chest from the front.
            float scale = _rig != null && _rig.scaleFactor > 0.05f ? _rig.scaleFactor : 1f;
            Vector3 chest = StudioOrigin + Vector3.down * 0.35f * scale;
            _cam.transform.position = chest + new Vector3(0f, 0.1f * scale, -2.3f * scale);
            _cam.transform.LookAt(chest);

            ApplyChams(config);

            if (now < _nextDraw) return;
            _nextDraw = now + 1f / 30f;
            DrawOverlay(config);
            _pixels.Upload();

            if (_panel != null && _panel.activeSelf && !CascadeMenuBehaviour.IsVrActive()) _panel.SetActive(false);
        }

        private Color MainColor(MenuConfig config, bool infected, bool box)
        {
            if (config.EspInfectedColor.Value && infected) return InfectedColor;
            if (config.EspMatchPlayerColor.Value && _rig != null)
            {
                Color.RGBToHSV(PlayerActions.GetRigColor(_rig), out float h, out float s, out float v);
                if (v < 0.38f) v = 0.38f;
                if (s > 0.12f && s < 0.45f) s = 0.45f;
                return Color.HSVToRGB(h, s, v);
            }
            int idx = config.EspColorIndex.Value;
            if (box && idx == 0) return DefaultBoxColor;
            if (idx == 4) return CascadeTheme.Active != null ? (Color)CascadeTheme.Active.Accent : PresetColors[0];
            if (idx == 5) return Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.22f, 1f), 0.85f, 1f);
            return PresetColors[Mathf.Clamp(idx, 0, PresetColors.Length - 1)];
        }

        private bool Infected()
        {
            if (PretendInfected) return true;
            if (_rig == null) return false;
            try
            {
                NetPlayer player = GunLibController.GetPlayerFromRig(_rig);
                return PlayerActions.IsInfected(_rig, player);
            }
            catch { return false; }
        }

        private void ApplyChams(MenuConfig config)
        {
            bool want = config.EspChams.Value && _rig != null;
            if (want)
            {
                Color c = MainColor(config, Infected(), false);
                c.a = Mathf.Clamp(PlayerChamsEspMod.Opacity, 0.15f, 1f);
                _chamMaterial.color = c;
            }
            if (want == _chamsShown) return;
            _chamsShown = want;
            if (want)
            {
                for (int i = 0; i < _copyRenderers.Count; i++)
                {
                    Renderer r = _copyRenderers[i];
                    if (r == null) continue;
                    var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                    for (int m = 0; m < mats.Length; m++) mats[m] = _chamMaterial;
                    r.sharedMaterials = mats;
                }
            }
            else _nextBake = 0f; // re-bake to get the real materials back
        }

        // Studio point -> overlay pixel (y down). False when behind the camera.
        private bool Project(Vector3 studio, out Vector2 pixel)
        {
            Vector3 v = _cam.WorldToViewportPoint(studio);
            pixel = new Vector2(v.x * TexW, Bar + (1f - v.y) * ViewH);
            return v.z > 0.01f;
        }

        private void DrawOverlay(MenuConfig config)
        {
            WavePixels px = _pixels;
            px.Clear();

            Color32 frame = new Color32(14, 16, 22, 255);
            Color32 accent = CascadeTheme.Active != null ? (Color32)(Color)CascadeTheme.Active.Accent : new Color32(90, 170, 255, 255);
            px.Fill(0, 0, TexW, Bar, frame);
            px.Fill(0, TexH - Chips, TexW, Chips, frame);
            px.Text("ESP PREVIEW", 6, 5, 1, new Color32(235, 240, 255, 255), accent);
            string who = Target == 0 ? "YOU" : "NEAREST";
            px.Text(who, TexW - 56 - WavePixels.TextWidth(who, 1), 5, 1, new Color32(150, 160, 180, 255));
            px.Fill(TexW - 16, 3, 12, 12, new Color32(200, 60, 60, 255));
            px.Text("X", TexW - 12, 5, 1, new Color32(255, 255, 255, 255));
            px.Outline(0, 0, TexW, TexH, 1, accent);

            bool[] states = ChipStates(config);
            for (int i = 0; i < ChipNames.Length; i++)
            {
                Rect r = ChipRect(i);
                Color32 back = states[i] ? accent : new Color32(40, 44, 56, 255);
                px.Fill((int)r.x, (int)r.y, (int)r.width, (int)r.height, back);
                Color32 ink = states[i] ? new Color32(10, 12, 18, 255) : new Color32(150, 160, 180, 255);
                int tw = WavePixels.TextWidth(ChipNames[i], 1);
                px.Text(ChipNames[i], (int)(r.x + (r.width - tw) * 0.5f), (int)r.y + 4, 1, ink);
            }

            if (_rig == null)
            {
                string msg = string.IsNullOrEmpty(_status) ? "LOADING" : _status;
                px.Text(msg, (TexW - WavePixels.TextWidth(msg, 2)) / 2, Bar + ViewH / 2 - 6, 2, new Color32(200, 205, 220, 255));
                return;
            }

            bool infected = Infected();
            float thick = Mathf.Clamp(config.EspLineWidth.Value, 0.4f, 3f);
            int t = Mathf.Max(1, Mathf.RoundToInt(1.5f * thick));

            ComputeCorners();

            if (config.EspTracers.Value)
            {
                Color c = MainColor(config, infected, false);
                c.a = 0.85f;
                Vector2 from;
                switch (config.EspTracerOrigin.Value)
                {
                    case 0: from = new Vector2(TexW - 30, Bar + ViewH); break;
                    case 1: from = new Vector2(30, Bar + ViewH); break;
                    case 3: from = new Vector2(TexW * 0.5f, Bar + ViewH * 0.5f); break;
                    default: from = new Vector2(TexW * 0.5f, Bar + ViewH); break;
                }
                Vector2 to;
                if (Project((_corners[0] + _corners[2]) * 0.5f, out to)) Line(from, to, t, c);
            }

            if (config.EspEnabled.Value) DrawBox(config, infected, t);
            if (config.EspSkeleton.Value) DrawSkeleton(config, infected, t);
            if (config.EspMarker.Value) DrawMarker(config, infected, t);
            if (config.EspNames.Value) DrawName(config, infected);
        }

        private void ComputeCorners()
        {
            // Same bone-based frame as the real box: upright, turned with the head.
            float scale = _rig.scaleFactor > 0.05f ? _rig.scaleFactor : 1f;
            Transform head = HeadOf(_rig);
            Quaternion rotation = Facing(_rig);
            Quaternion inverse = Quaternion.Inverse(rotation);
            Vector3 origin = head.position;
            Vector3 min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 max = -min;
            int count = 0;

            Transform[] bones = _rig.mainSkin != null ? _rig.mainSkin.bones : null;
            if (bones != null)
            {
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] == null) continue;
                    Vector3 local = inverse * (bones[i].position - origin);
                    if (local.sqrMagnitude > 9f * scale * scale) continue;
                    min = Vector3.Min(min, local);
                    max = Vector3.Max(max, local);
                    count++;
                }
            }
            Include(ref min, ref max, ref count, Vector3.zero);
            if (_rig.leftHandTransform != null) Include(ref min, ref max, ref count, inverse * (_rig.leftHandTransform.position - origin));
            if (_rig.rightHandTransform != null) Include(ref min, ref max, ref count, inverse * (_rig.rightHandTransform.position - origin));
            if (count < 4)
            {
                Include(ref min, ref max, ref count, new Vector3(-0.3f, -0.75f, -0.22f) * scale);
                Include(ref min, ref max, ref count, new Vector3(0.3f, 0.05f, 0.22f) * scale);
            }
            Vector3 pad = new Vector3(0.12f, 0.08f, 0.12f) * scale;
            min -= pad;
            max += pad;
            max.y += 0.08f * scale;
            if (max.y - min.y < 0.7f * scale) min.y = max.y - 0.7f * scale;

            Vector3[] local8 =
            {
                new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z),
                new Vector3(max.x, min.y, max.z), new Vector3(min.x, min.y, max.z),
                new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z),
                new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z)
            };
            for (int i = 0; i < 8; i++) _corners[i] = ToStudio(origin + rotation * local8[i]);
        }

        private static void Include(ref Vector3 min, ref Vector3 max, ref int count, Vector3 p)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
            count++;
        }

        private void DrawBox(MenuConfig config, bool infected, int t)
        {
            Color c = MainColor(config, infected, true);
            c.a = 0.9f;
            int style = Mathf.Clamp(config.EspBoxStyle.Value, 0, 2);
            var p = new Vector2[8];
            for (int i = 0; i < 8; i++) if (!Project(_corners[i], out p[i])) return;

            if (style == 2)
            {
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                for (int i = 0; i < 8; i++)
                {
                    x0 = Mathf.Min(x0, p[i].x); x1 = Mathf.Max(x1, p[i].x);
                    y0 = Mathf.Min(y0, p[i].y); y1 = Mathf.Max(y1, p[i].y);
                }
                Line(new Vector2(x0, y0), new Vector2(x1, y0), t, c);
                Line(new Vector2(x1, y0), new Vector2(x1, y1), t, c);
                Line(new Vector2(x1, y1), new Vector2(x0, y1), t, c);
                Line(new Vector2(x0, y1), new Vector2(x0, y0), t, c);
                return;
            }

            for (int e = 0; e < 12; e++)
            {
                Vector2 a = p[EdgeCorners[e * 2]], b = p[EdgeCorners[e * 2 + 1]];
                if (style == 0) Line(a, b, t, c);
                else
                {
                    // Corner brackets: the first and last quarter of each edge.
                    Line(a, Vector2.Lerp(a, b, 0.25f), t, c);
                    Line(Vector2.Lerp(a, b, 0.75f), b, t, c);
                }
            }
        }

        private void DrawSkeleton(MenuConfig config, bool infected, int t)
        {
            if (_rig.mainSkin == null) return;
            Transform[] bones = _rig.mainSkin.bones;
            if (bones == null) return;
            Color c = MainColor(config, infected, false);
            c.a = 0.95f;
            bool fingers = config.EspSkeletonFingers.Value;
            var set = new HashSet<Transform>(bones);
            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = bones[i];
                if (bone == null || bone.parent == null || !set.Contains(bone.parent)) continue;
                if (!fingers && IsFinger(bone.name)) continue;
                Vector2 a, b;
                if (Project(ToStudio(bone.parent.position), out a) && Project(ToStudio(bone.position), out b))
                    Line(a, b, t, c);
            }
        }

        private static bool IsFinger(string name)
        {
            string n = name.ToLowerInvariant();
            return n.Contains("finger") || n.Contains("thumb") || n.Contains("index") || n.Contains("middle");
        }

        private void DrawMarker(MenuConfig config, bool infected, int t)
        {
            Color c = MainColor(config, infected, false);
            c.a = 0.95f;
            float scale = _rig.scaleFactor > 0.05f ? _rig.scaleFactor : 1f;
            Vector3 top = HeadOf(_rig).position + Vector3.up * 0.5f * scale;
            float r = 0.07f * scale, h = 0.1f * scale;
            Vector3[] pts =
            {
                top + Vector3.up * h, top - Vector3.up * h,
                top + Vector3.right * r, top - Vector3.right * r,
                top + Vector3.forward * r, top - Vector3.forward * r
            };
            var p = new Vector2[6];
            for (int i = 0; i < 6; i++) if (!Project(ToStudio(pts[i]), out p[i])) return;
            for (int side = 2; side < 6; side++)
            {
                Line(p[0], p[side], t, c);
                Line(p[1], p[side], t, c);
            }
            Line(p[2], p[4], t, c); Line(p[4], p[3], t, c); Line(p[3], p[5], t, c); Line(p[5], p[2], t, c);
        }

        private void DrawName(MenuConfig config, bool infected)
        {
            string name = "GORILLA";
            try
            {
                NetPlayer player = GunLibController.GetPlayerFromRig(_rig);
                if (player != null) name = PlayerActions.SafeName(player);
                else if (!string.IsNullOrEmpty(_rig.playerNameVisible)) name = _rig.playerNameVisible;
            }
            catch { }
            name = (name ?? "GORILLA").ToUpperInvariant();
            if (config.EspShowDistance.Value)
            {
                float dist = 12f;
                VRRig local = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
                if (local != null && local != _rig) dist = Vector3.Distance(local.transform.position, _rig.transform.position);
                name += " [" + Mathf.RoundToInt(dist) + "M]";
            }
            if (infected && config.EspShowInfectedTag.Value) name += " [INFECTED]";

            float scale = _rig.scaleFactor > 0.05f ? _rig.scaleFactor : 1f;
            Vector2 at;
            if (!Project(ToStudio(HeadOf(_rig).position + Vector3.up * 0.3f * scale), out at)) return;
            Color c = MainColor(config, infected, false);
            name = WavePixels.Fit(name, 1, TexW - 8);
            int w = WavePixels.TextWidth(name, 1);
            int x = Mathf.Clamp((int)at.x - w / 2, 4, TexW - w - 4);
            int y = Mathf.Clamp((int)at.y - 4, Bar + 2, Bar + ViewH - 10);
            _pixels.Fill(x - 2, y - 2, w + 4, 11, new Color32(0, 0, 0, 150));
            _pixels.Text(name, x, y, 1, (Color32)c);
        }

        private void Line(Vector2 a, Vector2 b, int t, Color color)
        {
            Color32 c = color;
            float len = Vector2.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len));
            int half = t / 2;
            for (int i = 0; i <= steps; i++)
            {
                Vector2 p = Vector2.Lerp(a, b, i / (float)steps);
                int x = Mathf.RoundToInt(p.x) - half, y = Mathf.RoundToInt(p.y) - half;
                if (y < Bar || y + t > Bar + ViewH) continue; // stay inside the picture
                _pixels.Fill(x, y, t, t, c);
            }
        }

        // ------------------------------------------------------------------
        // Chips
        // ------------------------------------------------------------------

        private static bool[] ChipStates(MenuConfig config)
        {
            return new[]
            {
                config.EspEnabled.Value, config.EspSkeleton.Value, config.EspTracers.Value,
                config.EspChams.Value, config.EspNames.Value, config.EspMarker.Value
            };
        }

        private static Rect ChipRect(int i)
        {
            float w = (TexW - 8f) / ChipNames.Length;
            return new Rect(4f + i * w + 1f, TexH - Chips + 4f, w - 2f, Chips - 8f);
        }

        private static void FlipChip(int i)
        {
            MenuConfig config = Config;
            if (config == null) return;
            switch (i)
            {
                case 0: config.EspEnabled.Value = !config.EspEnabled.Value; break;
                case 1: config.EspSkeleton.Value = !config.EspSkeleton.Value; break;
                case 2: config.EspTracers.Value = !config.EspTracers.Value; break;
                case 3: config.EspChams.Value = !config.EspChams.Value; break;
                case 4: config.EspNames.Value = !config.EspNames.Value; break;
                case 5: config.EspMarker.Value = !config.EspMarker.Value; break;
            }
        }

        // ------------------------------------------------------------------
        // PC window
        // ------------------------------------------------------------------

        private void OnGUI()
        {
            if (!_open || _pixels == null || CascadeMenuBehaviour.IsVrActive()) return;

            float k = _window.width / TexW;
            _window.height = TexH * k;
            Rect view = new Rect(_window.x, _window.y + Bar * k, _window.width, ViewH * k);
            GUI.DrawTexture(view, _rt, ScaleMode.StretchToFill, false);
            GUI.DrawTexture(_window, _pixels.Texture, ScaleMode.StretchToFill, true);

            Event e = Event.current;
            if (e == null) return;
            Vector2 local = (e.mousePosition - _window.position) / k;

            if (e.type == EventType.MouseDown && e.button == 0 && _window.Contains(e.mousePosition))
            {
                if (local.y < Bar && local.x > TexW - 18) { Close(); e.Use(); return; }
                if (local.y < Bar)
                {
                    _dragging = true;
                    _dragOffset = e.mousePosition - _window.position;
                    e.Use();
                    return;
                }
                for (int i = 0; i < ChipNames.Length; i++)
                {
                    if (ChipRect(i).Contains(local)) { FlipChip(i); e.Use(); return; }
                }
                // Drag on the picture to turn the gorilla.
                _turning = true;
                _turnStartX = e.mousePosition.x;
                _turnStart = Turn;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag)
            {
                if (_dragging) { _window.position = e.mousePosition - _dragOffset; e.Use(); }
                else if (_turning)
                {
                    Turn = Mathf.Repeat(_turnStart + (e.mousePosition.x - _turnStartX) * 0.6f + 180f, 360f) - 180f;
                    _nextBake = 0f;
                    e.Use();
                }
            }
            else if (e.type == EventType.MouseUp)
            {
                _dragging = false;
                _turning = false;
            }
            else if (e.type == EventType.ScrollWheel && _window.Contains(e.mousePosition))
            {
                float size = Mathf.Clamp(_window.width - e.delta.y * 12f, TexW, TexW * 3f);
                _window.width = size;
                e.Use();
            }
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            ClearCopies();
            if (_studio != null) Destroy(_studio);
            if (_panel != null) Destroy(_panel);
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
            if (_pixels != null) Destroy(_pixels.Texture);
            if (_chamMaterial != null) Destroy(_chamMaterial);
            if (_viewMaterial != null) Destroy(_viewMaterial);
            if (_overlayMaterial != null) Destroy(_overlayMaterial);
            if (_quadMesh != null) Destroy(_quadMesh);
        }
    }
}
