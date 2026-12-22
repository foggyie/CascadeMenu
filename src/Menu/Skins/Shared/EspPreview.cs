using System.Collections.Generic;
using NonsenseMenu.Mods.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// ESP preview: a camera that films your real gorilla (or the nearest
    /// player) from the front while the real ESP mods draw on it, so what you
    /// see is exactly what the ESP looks like.
    ///
    /// Your own ESP lives on a private layer that only this camera renders,
    /// so it never gets in your face in first person or in VR. The picture is
    /// shown inside the menu (the "Live preview" row on every menu style), or
    /// in its own window when detached.
    /// </summary>
    internal sealed class EspPreview : MonoBehaviour
    {
        private const int RtW = 640;
        private const int RtH = 480;

        private static EspPreview _instance;
        private static float _seen = -10f;

        internal static int Target;            // 0 = you, 1 = nearest player
        internal static float Turn;            // degrees around the gorilla
        internal static bool PretendInfected;
        internal static bool Detached;
        /// <summary>0 = studio (only the gorilla and its ESP, nothing in the way), 1 = the world around it.</summary>
        internal static int Background;

        internal static float Aspect { get { return RtW / (float)RtH; } }

        private bool _live;
        private RenderTexture _rt;
        private Camera _cam;
        private readonly Dictionary<Camera, bool> _maskedCameras = new Dictionary<Camera, bool>();
        private float _nextMaskCheck;
        private VRRig _layersRig;
        private int _rigLayers;
        private float _nextLayerScan;

        // Menus and other mod visuals are hidden while the preview camera renders.
        private readonly List<Renderer> _hideCache = new List<Renderer>();
        private readonly List<Renderer> _hidden = new List<Renderer>();
        private float _nextHideScan;

        // Detached window (PC) / panel (VR).
        private Rect _window = new Rect(60f, 90f, 480f, 360f);
        private bool _dragging;
        private bool _turning;
        private Vector2 _dragOffset;
        private GameObject _panel;
        private Material _panelMaterial;
        private Mesh _quadMesh;

        // ------------------------------------------------------------------
        // What the rest of the menu uses
        // ------------------------------------------------------------------

        /// <summary>The live picture. Asking for it keeps the preview running for a moment.</summary>
        internal static Texture Texture
        {
            get
            {
                Ensure();
                _seen = Time.unscaledTime;
                return _instance != null ? _instance._rt : null;
            }
        }

        /// <summary>The preview camera while it films you (the ESP draws on your rig for it), else null.</summary>
        internal static Camera SelfCamera
        {
            get { return _instance != null && _instance._live && Target == 0 ? _instance._cam : null; }
        }

        /// <summary>Layer your own ESP is drawn on: only the preview camera renders it.</summary>
        internal static int Layer
        {
            get
            {
                if (_layer >= 0) return _layer;
                for (int i = 31; i >= 8; i--)
                {
                    if (string.IsNullOrEmpty(LayerMask.LayerToName(i)))
                    {
                        _layer = i;
                        return i;
                    }
                }
                _layer = 31;
                return _layer;
            }
        }
        private static int _layer = -1;

        internal static void ToggleDetached()
        {
            Detached = !Detached;
            Ensure();
            if (_instance != null && Detached) _instance.PlacePanel();
        }

        /// <summary>VR: moves the detached panel back beside you.</summary>
        internal static void BringHere()
        {
            if (_instance != null) _instance.PlacePanel();
        }

        /// <summary>Drag on the picture: turn around the gorilla.</summary>
        internal static void DragTurn(float pixels)
        {
            Turn = Mathf.Repeat(Turn + pixels * 0.5f + 180f, 360f) - 180f;
        }

        private static void Ensure()
        {
            if (_instance != null || Plugin.Root == null) return;
            _instance = Plugin.Root.AddComponent<EspPreview>();
        }

        private static MenuConfig Config
        {
            get
            {
                NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
                return menu != null ? menu.Config : null;
            }
        }

        // ------------------------------------------------------------------
        // Lifecycle
        // ------------------------------------------------------------------

        private void Awake()
        {
            _rt = new RenderTexture(RtW, RtH, 24, RenderTextureFormat.ARGB32)
            {
                name = "Nonsense ESP Preview",
                hideFlags = HideFlags.HideAndDontSave,
                antiAliasing = 2
            };
            _rt.Create();

            var camObject = new GameObject("NonsenseEspPreviewCamera");
            DontDestroyOnLoad(camObject);
            _cam = camObject.AddComponent<Camera>();
            _cam.targetTexture = _rt;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.05f, 0.06f, 0.09f, 1f);
            _cam.fieldOfView = 40f;
            _cam.depth = -50f;
            _cam.allowHDR = false;
            _cam.enabled = false;

            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            RenderPipelineManager.endCameraRendering += OnEndCamera;
        }

        private void Update()
        {
            bool want = Detached || Time.unscaledTime - _seen < 0.4f;
            if (want != _live)
            {
                _live = want;
                _cam.enabled = want;
                if (want)
                {
                    _nextMaskCheck = 0f; // hide your own ESP from the game view straight away
                    OnStart();
                }
                else
                {
                    RestoreMasks();
                    if (_panel != null) _panel.SetActive(false);
                }
            }
            if (!_live) return;

            PlaceCamera();
            if (Time.unscaledTime >= _nextMaskCheck)
            {
                _nextMaskCheck = Time.unscaledTime + 0.5f;
                HideLayerFromOtherCameras();
            }

            bool vr = NonsenseMenuBehaviour.IsVrActive();
            if (Detached && vr)
            {
                EnsurePanel();
                if (!_panel.activeSelf)
                {
                    _panel.SetActive(true);
                    PlacePanel();
                }
            }
            else if (_panel != null && _panel.activeSelf) _panel.SetActive(false);
        }

        /// <summary>Starting a preview with every ESP part off turns on boxes and names, so there is something to see.</summary>
        private static void OnStart()
        {
            MenuConfig config = Config;
            if (config == null) return;
            bool any = config.EspEnabled.Value || config.EspSkeleton.Value || config.EspNames.Value ||
                       config.EspTracers.Value || config.EspChams.Value || config.EspMarker.Value;
            if (any) return;
            config.EspEnabled.Value = true;
            config.EspNames.Value = true;
            NonsenseMenu.Mods.Core.ModKit.Notify("ESP Preview", "Turned on Player Boxes and Names so the preview has something to show.");
        }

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

        private void PlaceCamera()
        {
            VRRig rig = PickRig();
            if (rig == null) return;
            Transform head = rig.headConstraint != null ? rig.headConstraint : rig.transform;
            float scale = rig.scaleFactor > 0.05f ? rig.scaleFactor : 1f;

            Vector3 forward = head.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) { forward = rig.transform.forward; forward.y = 0f; }
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward = Quaternion.Euler(0f, Turn, 0f) * forward.normalized;

            Vector3 chest = head.position - Vector3.up * 0.3f * scale;
            float distance = 1.9f * scale;
            float near = Mathf.Max(0.05f, distance - 0.6f * scale);

            int mask;
            if (Background == 0)
            {
                // Studio: only the layers the gorilla itself is drawn on (its body
                // can be on a mirror-only layer a normal camera skips), plus its ESP.
                mask = RigLayers(rig) | (1 << Layer);
                _cam.clearFlags = CameraClearFlags.SolidColor;
            }
            else
            {
                Camera main = NonsenseMenuBehaviour.ResolveViewCamera();
                mask = (main != null && main != _cam ? main.cullingMask : ~0) | RigLayers(rig) | (1 << Layer);
                _cam.clearFlags = CameraClearFlags.Skybox;
            }

            // A wall between you and the camera: move the camera in front of it.
            Vector3 start = chest + forward * 0.45f * scale;
            RaycastHit hit;
            if (Physics.Raycast(start, forward, out hit, distance, ~0, QueryTriggerInteraction.Ignore))
            {
                distance = Mathf.Max(0.5f * scale, hit.distance + 0.45f * scale - 0.08f);
                near = 0.05f;
            }

            _cam.transform.position = chest + forward * distance + Vector3.up * 0.15f * scale;
            _cam.transform.LookAt(chest);
            // Anything well in front of the gorilla (floating menus) is clipped away.
            _cam.nearClipPlane = near;
            _cam.farClipPlane = 120f;
            _cam.cullingMask = mask;
        }

        /// <summary>Every layer the gorilla's renderers use (rescanned every second).</summary>
        private int RigLayers(VRRig rig)
        {
            if (rig == _layersRig && Time.unscaledTime < _nextLayerScan && _rigLayers != 0) return _rigLayers;
            _layersRig = rig;
            _nextLayerScan = Time.unscaledTime + 1f;
            int layers = 0;
            foreach (Renderer r in rig.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null) layers |= 1 << r.gameObject.layer;
            }
            int mirror = LayerMask.NameToLayer("MirrorOnly");
            if (mirror >= 0) layers |= 1 << mirror;
            _rigLayers = layers != 0 ? layers : ~0;
            return _rigLayers;
        }

        private void HideLayerFromOtherCameras()
        {
            int bit = 1 << Layer;
            foreach (Camera camera in Camera.allCameras)
            {
                if (camera == null || camera == _cam || (camera.cullingMask & bit) == 0) continue;
                camera.cullingMask &= ~bit;
                _maskedCameras[camera] = true;
            }
        }

        private void RestoreMasks()
        {
            int bit = 1 << Layer;
            foreach (KeyValuePair<Camera, bool> pair in _maskedCameras)
            {
                if (pair.Key != null) pair.Key.cullingMask |= bit;
            }
            _maskedCameras.Clear();
        }

        // ------------------------------------------------------------------
        // Keep the menus out of the picture
        // ------------------------------------------------------------------

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _cam || Plugin.Root == null) return;
            if (Time.unscaledTime >= _nextHideScan)
            {
                _nextHideScan = Time.unscaledTime + 1f;
                _hideCache.Clear();
                foreach (Renderer r in Plugin.Root.GetComponentsInChildren<Renderer>(false))
                {
                    if (r != null && !IsEsp(r.transform)) _hideCache.Add(r);
                }
            }
            _hidden.Clear();
            for (int i = 0; i < _hideCache.Count; i++)
            {
                Renderer r = _hideCache[i];
                if (r == null || !r.enabled) continue;
                r.enabled = false;
                _hidden.Add(r);
            }
        }

        private void OnEndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _cam) return;
            for (int i = 0; i < _hidden.Count; i++)
            {
                if (_hidden[i] != null) _hidden[i].enabled = true;
            }
            _hidden.Clear();
        }

        private static bool IsEsp(Transform t)
        {
            for (int depth = 0; t != null && depth < 6; depth++, t = t.parent)
            {
                if (t.name.StartsWith("NonsenseEsp_", System.StringComparison.Ordinal)) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------
        // Detached: PC window
        // ------------------------------------------------------------------

        private void OnGUI()
        {
            if (!_live || !Detached || NonsenseMenuBehaviour.IsVrActive()) return;

            const float bar = 24f;
            _window.height = _window.width / Aspect + bar;
            Rect title = new Rect(_window.x, _window.y, _window.width, bar);
            Rect picture = new Rect(_window.x, _window.y + bar, _window.width, _window.height - bar);

            GUI.Box(title, GUIContent.none);
            GUI.Label(new Rect(title.x + 8f, title.y + 3f, 200f, bar), "ESP Preview");
            if (GUI.Button(new Rect(title.xMax - 26f, title.y + 2f, 24f, bar - 4f), "X")) Detached = false;
            if (GUI.Button(new Rect(title.xMax - 92f, title.y + 2f, 62f, bar - 4f), "Attach")) Detached = false;
            GUI.DrawTexture(picture, _rt, ScaleMode.StretchToFill, false);

            Event e = Event.current;
            if (e == null) return;
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (title.Contains(e.mousePosition) && e.mousePosition.x < title.xMax - 96f)
                {
                    _dragging = true;
                    _dragOffset = e.mousePosition - _window.position;
                    e.Use();
                }
                else if (picture.Contains(e.mousePosition))
                {
                    _turning = true;
                    e.Use();
                }
            }
            else if (e.type == EventType.MouseDrag)
            {
                if (_dragging) { _window.position = e.mousePosition - _dragOffset; e.Use(); }
                else if (_turning) { DragTurn(e.delta.x); e.Use(); }
            }
            else if (e.type == EventType.MouseUp)
            {
                _dragging = false;
                _turning = false;
            }
            else if (e.type == EventType.ScrollWheel && _window.Contains(e.mousePosition))
            {
                _window.width = Mathf.Clamp(_window.width - e.delta.y * 14f, 280f, 1400f);
                e.Use();
            }
        }

        // ------------------------------------------------------------------
        // Detached: VR panel
        // ------------------------------------------------------------------

        private void EnsurePanel()
        {
            if (_panel != null) return;
            _quadMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "Nonsense ESP Preview Quad" };
            _quadMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f)
            };
            _quadMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            _quadMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            _quadMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _quadMesh.RecalculateBounds();

            _panel = new GameObject("NonsenseEspPreviewPanel");
            if (Plugin.Root != null) _panel.transform.SetParent(Plugin.Root.transform, false);
            _panel.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
            var renderer = _panel.AddComponent<MeshRenderer>();
            _panelMaterial = new Material(Shader.Find("UI/Default")) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3140, mainTexture = _rt };
            renderer.sharedMaterial = _panelMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _panel.transform.localScale = new Vector3(0.48f, 0.48f / Aspect, 1f);
            _panel.SetActive(false);
        }

        private void PlacePanel()
        {
            if (_panel == null) return;
            Camera eye = NonsenseMenuBehaviour.ResolveViewCamera();
            if (eye == null) return;
            Vector3 forward = eye.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 pos = eye.transform.position + forward * 0.7f + right * 0.55f - Vector3.up * 0.05f;
            _panel.transform.position = pos;
            _panel.transform.rotation = Quaternion.LookRotation(pos - eye.transform.position, Vector3.up);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            RenderPipelineManager.endCameraRendering -= OnEndCamera;
            RestoreMasks();
            if (_cam != null) Destroy(_cam.gameObject);
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
            if (_panel != null) Destroy(_panel);
            if (_panelMaterial != null) Destroy(_panelMaterial);
            if (_quadMesh != null) Destroy(_quadMesh);
        }
    }
}
