using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NonsenseMenu.Mods.Tools
{
    /// <summary>
    /// Bundle Spawner: loads your own Unity asset bundles from a folder and
    /// spawns their models in the world: at your right or left hand, in
    /// front of you, behind you, or where you point (a laser shows the spot).
    /// Spawned things get real physics: gravity, bounce, colliders that hit
    /// the map and each other, and you can stand on or climb them. Grab them
    /// with grip and throw them. Only you see them.
    ///
    /// Bundles must be built with the game's Unity version (6000.2); put them
    /// in BepInEx/config/NonsenseMenu/Bundles.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Tools")]
    public sealed class BundleSpawnerMod : Mod
    {
        private static readonly string[] Spots = { "Right hand", "Left hand", "In front of you", "Behind you", "Where you point" };
        private static readonly string[] SpawnButtons = { "Off (menu button only)", "Right A", "Right B", "Left X", "Left Y", "Right stick click" };
        private static readonly string[] ColliderModes = { "Keep the bundle's", "Box around it", "Mesh (convex)" };

        // ---- settings ----
        private int _spot;
        private int _button = 2;
        private float _scale = 1f;
        private float _mass = 1f;
        private float _bounce = 0.2f;
        private float _friction = 0.6f;
        private bool _gravity = true;
        private bool _solid = true;
        private bool _pushMe;
        private int _colliders;
        private bool _grab = true;
        private float _throw = 1.2f;
        private bool _fixPink = true;
        private bool _keep;
        private int _max = 40;

        // ---- bundles ----
        private readonly List<string> _files = new List<string>();
        private int _fileIndex;
        private readonly Dictionary<string, AssetBundle> _loaded = new Dictionary<string, AssetBundle>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _prefabs = new List<string>();
        private int _prefabIndex;
        private string _prefabsOf;
        private string _status = "Press Rescan";

        // ---- spawned ----
        private sealed class Spawned
        {
            public GameObject Go;
            public Rigidbody Body;
            public Collider[] Colliders;
            public int Layer;
            public float Radius;
        }

        private readonly List<Spawned> _spawned = new List<Spawned>();
        private GameObject _root;
        private PhysicsMaterial _material;
        private LineRenderer _laser;

        private sealed class Holder
        {
            public bool Left;
            public Spawned Item;
            public Vector3 LocalPos;
            public Quaternion LocalRot;
            public bool WasGrip;
            public readonly Vector3[] Vel = new Vector3[6];
            public int VelAt;
            public Vector3 LastPos;
            public Quaternion LastRot;
            public Vector3 Spin;
        }

        private readonly Holder _leftHolder = new Holder { Left = true };
        private readonly Holder _rightHolder = new Holder { Left = false };

        // PC: carry what you look at.
        private Spawned _pcHeld;
        private float _pcDistance;

        public BundleSpawnerMod()
        {
            Name = "Bundle Spawner";
            isToggle = true;

            AddSetting(ModSetting.Info("folder", "Bundle folder", "Put your asset bundles here (built with Unity 6000.2)", () => ShortFolder));
            AddSetting(ModSetting.Button("open", "Open folder", "Opens the bundle folder in Explorer", "Open", OpenFolder));
            AddSetting(ModSetting.Button("rescan", "Rescan", "Looks for new bundle files", "Rescan", Rescan));
            AddSetting(ModSetting.Info("bundle", "Bundle", "The bundle file in use", () => _files.Count == 0 ? "(none found)" : (_fileIndex + 1) + "/" + _files.Count + "  " + Path.GetFileName(_files[_fileIndex])));
            AddSetting(ModSetting.Button("bprev", "Previous bundle", "Pick the previous bundle file", "Previous", () => StepBundle(-1)));
            AddSetting(ModSetting.Button("bnext", "Next bundle", "Pick the next bundle file", "Next", () => StepBundle(1)));
            AddSetting(ModSetting.Info("prefab", "Model", "The model from the bundle that gets spawned", () => _prefabs.Count == 0 ? _status : (_prefabIndex + 1) + "/" + _prefabs.Count + "  " + Path.GetFileNameWithoutExtension(_prefabs[_prefabIndex])));
            AddSetting(ModSetting.Button("pprev", "Previous model", "Pick the previous model in the bundle", "Previous", () => StepPrefab(-1)));
            AddSetting(ModSetting.Button("pnext", "Next model", "Pick the next model in the bundle", "Next", () => StepPrefab(1)));

            AddSetting(ModSetting.Dropdown("spot", "Spawn at", "Where new things appear. Where you point: a laser from your right hand (PC: the middle of the screen)",
                Spots, () => _spot, v => _spot = v));
            AddSetting(ModSetting.Dropdown("button", "Spawn button (VR)", "Controller button that spawns (PC: press G)",
                SpawnButtons, () => _button, v => _button = v));
            AddSetting(ModSetting.Button("spawn", "Spawn now", "Spawns the model right away", "Spawn", Spawn));

            AddSetting(ModSetting.Slider("scale", "Size", "How big spawned things are",
                0.05f, 10f, () => _scale, v => _scale = v, v => v.ToString("0.00") + "x"));
            AddSetting(ModSetting.Slider("mass", "Weight", "Heavier things are harder to knock around",
                0.1f, 50f, () => _mass, v => { _mass = v; ApplyPhysicsToAll(); }, v => v.ToString("0.0") + " kg"));
            AddSetting(ModSetting.Slider("bounce", "Bounciness", "0 = no bounce, 1 = super bouncy",
                0f, 1f, () => _bounce, v => { _bounce = v; ApplyPhysicsToAll(); }, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Slider("friction", "Friction", "How much things slide",
                0f, 1f, () => _friction, v => { _friction = v; ApplyPhysicsToAll(); }, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Toggle("gravity", "Gravity", "Off: things float where you leave them",
                () => _gravity, v => { _gravity = v; ApplyPhysicsToAll(); }));
            AddSetting(ModSetting.Dropdown("colliders", "Collider", "Keep the bundle's colliders, or give each model a box or a mesh collider (used when a model has none)",
                ColliderModes, () => _colliders, v => _colliders = v));
            AddSetting(ModSetting.Toggle("solid", "Climbable", "You can stand on, climb and hand-tap spawned things like the map",
                () => _solid, v => { _solid = v; ApplyPhysicsToAll(); }));
            AddSetting(ModSetting.Toggle("push", "Can push me", "Things can bump into your body (off: they pass through you but still hit the map)",
                () => _pushMe, v => { _pushMe = v; ApplyPhysicsToAll(); }));
            AddSetting(ModSetting.Toggle("grab", "Grab with grip", "Hold grip near a spawned thing to pick it up; let go to throw. PC: E picks up what you look at, left click throws",
                () => _grab, v => _grab = v));
            AddSetting(ModSetting.Slider("throw", "Throw power", "How hard things fly when you let go",
                0f, 3f, () => _throw, v => _throw = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Toggle("pink", "Fix pink materials", "Swaps shaders the game can't draw for its own lit shader",
                () => _fixPink, v => _fixPink = v));
            AddSetting(ModSetting.Stepper("max", "Max spawned", "The oldest one is removed past this",
                1, 200, () => _max, v => _max = v));
            AddSetting(ModSetting.Toggle("keep", "Keep when turned off", "Spawned things stay after you turn this off",
                () => _keep, v => _keep = v));
            AddSetting(ModSetting.Info("count", "Spawned", "How many are in the world", () => _spawned.Count.ToString()));
            AddSetting(ModSetting.Button("freeze", "Freeze all", "Stops every spawned thing where it is (grab one to wake it)", "Freeze", FreezeAll));
            AddSetting(ModSetting.Button("undo", "Remove last", "Removes the newest one", "Remove", RemoveLast));
            AddSetting(ModSetting.Button("clear", "Remove all", "Removes every spawned thing", "Clear", ClearAll));
        }

        // =================================================================
        // Folder and bundles
        // =================================================================
        private static string Folder
        {
            get
            {
                string root = !string.IsNullOrEmpty(Paths.ConfigPath)
                    ? Paths.ConfigPath
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BepInEx", "config");
                return Path.Combine(root, "NonsenseMenu", "Bundles");
            }
        }

        private static string ShortFolder { get { return "BepInEx/config/NonsenseMenu/Bundles"; } }

        private void OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = Folder, UseShellExecute = true });
            }
            catch (Exception e) { ModKit.Notify("Bundle Spawner", "Couldn't open the folder: " + e.Message); }
        }

        private void Rescan()
        {
            string keep = _files.Count > 0 ? _files[Mathf.Clamp(_fileIndex, 0, _files.Count - 1)] : null;
            _files.Clear();
            try
            {
                Directory.CreateDirectory(Folder);
                foreach (string f in Directory.GetFiles(Folder, "*", SearchOption.AllDirectories))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    // Bundles usually have no extension, or .bundle / .assetbundle / .unity3d.
                    if (ext == ".manifest" || ext == ".txt" || ext == ".md" || ext == ".png" || ext == ".jpg" || ext == ".json" || ext == ".meta") continue;
                    _files.Add(f);
                }
                _files.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception e) { _status = "Folder error: " + e.Message; }

            _fileIndex = keep != null ? Mathf.Max(0, _files.IndexOf(keep)) : 0;
            _prefabsOf = null;
            LoadPrefabList();
            if (_files.Count == 0) { _status = "No bundles: open the folder and add some"; ModKit.Notify("Bundle Spawner", "No bundles found. Put them in " + ShortFolder); }
        }

        private void StepBundle(int d)
        {
            if (_files.Count == 0) { Rescan(); return; }
            _fileIndex = ((_fileIndex + d) % _files.Count + _files.Count) % _files.Count;
            LoadPrefabList();
        }

        private void StepPrefab(int d)
        {
            if (_prefabs.Count == 0) return;
            _prefabIndex = ((_prefabIndex + d) % _prefabs.Count + _prefabs.Count) % _prefabs.Count;
        }

        private AssetBundle Bundle(string path)
        {
            AssetBundle bundle;
            if (_loaded.TryGetValue(path, out bundle) && bundle != null) return bundle;
            bundle = AssetBundle.LoadFromFile(path);
            if (bundle == null)
            {
                // Already loaded (by us earlier or another mod): find it by name.
                string name = Path.GetFileName(path);
                foreach (AssetBundle b in AssetBundle.GetAllLoadedAssetBundles())
                    if (b != null && string.Equals(b.name, name, StringComparison.OrdinalIgnoreCase)) { bundle = b; break; }
            }
            if (bundle != null) _loaded[path] = bundle;
            return bundle;
        }

        private void LoadPrefabList()
        {
            _prefabs.Clear();
            _prefabIndex = 0;
            if (_files.Count == 0) return;
            string path = _files[Mathf.Clamp(_fileIndex, 0, _files.Count - 1)];
            _prefabsOf = path;
            try
            {
                AssetBundle bundle = Bundle(path);
                if (bundle == null) { _status = "Not a bundle, or built with another Unity version"; return; }
                if (bundle.isStreamedSceneAssetBundle) { _status = "This bundle holds scenes, not models"; return; }
                foreach (string asset in bundle.GetAllAssetNames())
                {
                    string ext = Path.GetExtension(asset).ToLowerInvariant();
                    if (ext == ".prefab" || ext == ".fbx" || ext == ".obj" || ext == ".blend" || ext == ".dae" || ext == ".gltf" || ext == ".glb")
                        _prefabs.Add(asset);
                }
                if (_prefabs.Count == 0)
                {
                    // Odd naming: fall back to anything that loads as a GameObject.
                    foreach (string asset in bundle.GetAllAssetNames())
                        if (bundle.LoadAsset<GameObject>(asset) != null) _prefabs.Add(asset);
                }
                _status = _prefabs.Count == 0 ? "No models in this bundle" : "Ready";
            }
            catch (Exception e)
            {
                _status = "Couldn't read it: " + e.Message;
                Plugin.Log?.LogWarning("Bundle Spawner: " + e);
            }
        }

        // =================================================================
        // Lifetime
        // =================================================================
        public override void OnEnable()
        {
            if (_root == null)
            {
                _root = new GameObject("Nonsense_BundleSpawns");
                UnityEngine.Object.DontDestroyOnLoad(_root);
            }
            if (_files.Count == 0) Rescan();
        }

        public override void OnDisable()
        {
            Drop(_leftHolder, false);
            Drop(_rightHolder, false);
            _pcHeld = null;
            if (_laser != null) { UnityEngine.Object.Destroy(_laser.gameObject); _laser = null; }
            if (_keep) return;
            ClearAll();
            foreach (KeyValuePair<string, AssetBundle> pair in _loaded)
                if (pair.Value != null) pair.Value.Unload(true);
            _loaded.Clear();
            _prefabs.Clear();
            _prefabsOf = null;
            _status = "Press Rescan";
            _files.Clear();
        }

        // =================================================================
        // Spawning
        // =================================================================
        private void Spawn()
        {
            if (!Enabled) { ModKit.Notify("Bundle Spawner", "Turn on Bundle Spawner first"); return; }
            if (_files.Count == 0) Rescan();
            if (_files.Count == 0) return;
            if (_prefabsOf != _files[_fileIndex]) LoadPrefabList();
            if (_prefabs.Count == 0) { ModKit.Notify("Bundle Spawner", _status); return; }

            GameObject prefab;
            try { prefab = Bundle(_files[_fileIndex]).LoadAsset<GameObject>(_prefabs[_prefabIndex]); }
            catch (Exception e) { ModKit.Notify("Bundle Spawner", "Couldn't load: " + e.Message); return; }
            if (prefab == null) { ModKit.Notify("Bundle Spawner", "That model didn't load"); return; }

            Vector3 pos; Quaternion rot; Vector3 normal;
            if (!SpawnPose(out pos, out rot, out normal)) { ModKit.Notify("Bundle Spawner", "Nothing to point at there"); return; }

            GameObject go = UnityEngine.Object.Instantiate(prefab, pos, rot, _root != null ? _root.transform : null);
            go.name = "Spawn_" + prefab.name;
            go.transform.localScale = prefab.transform.localScale * (_scale * PlayerScale);
            go.SetActive(true);

            if (_fixPink) FixMaterials(go);
            Spawned s = Setup(go);

            // Sit on the surface you pointed at instead of half inside it.
            if (normal != Vector3.zero && s.Colliders.Length > 0)
            {
                Bounds b = WorldBounds(s);
                float extent = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z))));
                go.transform.position += normal * (extent - Vector3.Dot(b.center - go.transform.position, normal) + 0.01f);
            }

            _spawned.Add(s);
            while (_spawned.Count > Mathf.Max(1, _max)) Remove(_spawned[0]);
        }

        private static float PlayerScale
        {
            get { return GTPlayer.Instance != null ? Mathf.Max(0.05f, GTPlayer.Instance.scale) : 1f; }
        }

        private bool SpawnPose(out Vector3 pos, out Quaternion rot, out Vector3 normal)
        {
            pos = Vector3.zero; rot = Quaternion.identity; normal = Vector3.zero;
            Camera cam = ModKit.ViewCamera;
            if (cam == null) return false;
            Transform head = cam.transform;
            Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            flat.Normalize();
            Quaternion facing = Quaternion.LookRotation(flat, Vector3.up);
            float s = PlayerScale;
            GorillaTagger tagger = GorillaTagger.Instance;

            switch (_spot)
            {
                case 0:
                case 1:
                {
                    Transform hand = tagger != null ? (_spot == 1 ? tagger.leftHandTransform : tagger.rightHandTransform) : null;
                    if (hand == null || !ModKit.IsVr) { pos = head.position + head.forward * (0.6f * s); rot = facing; return true; }
                    pos = hand.position + hand.forward * (0.12f * s);
                    rot = facing;
                    return true;
                }
                case 2:
                    pos = head.position + flat * (0.9f * s);
                    rot = facing;
                    return true;
                case 3:
                    pos = head.position - flat * (0.9f * s);
                    rot = Quaternion.LookRotation(-flat, Vector3.up);
                    return true;
                default:
                {
                    Vector3 origin, dir;
                    PointRay(out origin, out dir);
                    RaycastHit hit;
                    if (!WorldRay(origin, dir, 60f * s, out hit)) return false;
                    pos = hit.point;
                    normal = hit.normal;
                    rot = facing;
                    return true;
                }
            }
        }

        private static void PointRay(out Vector3 origin, out Vector3 dir)
        {
            Camera cam = ModKit.ViewCamera;
            Transform hand = GorillaTagger.Instance != null ? GorillaTagger.Instance.rightHandTransform : null;
            if (ModKit.IsVr && hand != null) { origin = hand.position; dir = hand.forward; return; }
            origin = cam != null ? cam.transform.position : Vector3.zero;
            dir = cam != null ? cam.transform.forward : Vector3.forward;
        }

        /// <summary>The nearest real surface along a ray: skips you, triggers and things you hold.</summary>
        private bool WorldRay(Vector3 origin, Vector3 dir, float max, out RaycastHit best)
        {
            best = default(RaycastHit);
            RaycastHit[] hits = Physics.RaycastAll(origin, dir, max, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;
            foreach (RaycastHit h in hits)
            {
                if (h.collider == null || IsLocalPlayer(h.collider) || IsHeld(h.collider)) continue;
                if (h.distance < bestDist) { bestDist = h.distance; best = h; found = true; }
            }
            return found;
        }

        private static bool IsLocalPlayer(Collider c)
        {
            GorillaTagger t = GorillaTagger.Instance;
            if (t != null && (c == t.bodyCollider || c == t.headCollider)) return true;
            if (GTPlayer.Instance != null && c.transform.IsChildOf(GTPlayer.Instance.transform)) return true;
            if (VRRig.LocalRig != null && c.transform.IsChildOf(VRRig.LocalRig.transform)) return true;
            return false;
        }

        private bool IsHeld(Collider c)
        {
            return (_leftHolder.Item != null && _leftHolder.Item.Go != null && c.transform.IsChildOf(_leftHolder.Item.Go.transform))
                || (_rightHolder.Item != null && _rightHolder.Item.Go != null && c.transform.IsChildOf(_rightHolder.Item.Go.transform))
                || (_pcHeld != null && _pcHeld.Go != null && c.transform.IsChildOf(_pcHeld.Go.transform));
        }

        // =================================================================
        // Physics set-up
        // =================================================================
        private Spawned Setup(GameObject go)
        {
            var s = new Spawned { Go = go };

            var cols = new List<Collider>(go.GetComponentsInChildren<Collider>(true));
            bool replace = _colliders != 0 || cols.Count == 0;
            if (replace)
            {
                foreach (Collider c in cols) UnityEngine.Object.Destroy(c);
                cols.Clear();
                if (_colliders == 2) cols.AddRange(AddMeshColliders(go));
                if (cols.Count == 0) cols.Add(AddBox(go));
            }
            else
            {
                foreach (Collider c in cols)
                {
                    c.isTrigger = false;
                    var mc = c as MeshCollider;
                    if (mc != null) mc.convex = true;   // a moving body needs convex mesh colliders
                }
            }
            s.Colliders = cols.ToArray();

            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb == null) rb = go.AddComponent<Rigidbody>();
            foreach (Rigidbody extra in go.GetComponentsInChildren<Rigidbody>(true))
                if (extra != rb) UnityEngine.Object.Destroy(extra);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            s.Body = rb;

            Bounds b = WorldBounds(s);
            s.Radius = Mathf.Max(0.05f, b.extents.magnitude);

            ApplyPhysics(s);
            return s;
        }

        private static IEnumerable<Collider> AddMeshColliders(GameObject go)
        {
            var list = new List<Collider>();
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = true;
                list.Add(mc);
            }
            return list;
        }

        private static Collider AddBox(GameObject go)
        {
            var box = go.AddComponent<BoxCollider>();
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) { box.size = Vector3.one * 0.25f; return box; }
            Bounds world = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) world.Encapsulate(renderers[i].bounds);
            Transform t = go.transform;
            Vector3 center = t.InverseTransformPoint(world.center);
            Vector3 size = t.InverseTransformVector(world.size);
            box.center = center;
            box.size = new Vector3(Mathf.Max(0.02f, Mathf.Abs(size.x)), Mathf.Max(0.02f, Mathf.Abs(size.y)), Mathf.Max(0.02f, Mathf.Abs(size.z)));
            return box;
        }

        private static Bounds WorldBounds(Spawned s)
        {
            Bounds b = new Bounds(s.Go.transform.position, Vector3.zero);
            bool any = false;
            foreach (Collider c in s.Colliders)
            {
                if (c == null) continue;
                if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
            }
            if (!any)
                foreach (Renderer r in s.Go.GetComponentsInChildren<Renderer>())
                {
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
            return b;
        }

        private void ApplyPhysicsToAll()
        {
            foreach (Spawned s in _spawned) if (s.Go != null) ApplyPhysics(s);
        }

        private void ApplyPhysics(Spawned s)
        {
            if (_material == null) _material = new PhysicsMaterial("NonsenseBundle");
            _material.bounciness = _bounce;
            _material.dynamicFriction = _friction;
            _material.staticFriction = _friction;
            _material.bounceCombine = PhysicsMaterialCombine.Maximum;
            _material.frictionCombine = PhysicsMaterialCombine.Average;

            s.Body.mass = _mass;
            s.Body.useGravity = _gravity;
            s.Body.linearDamping = _gravity ? 0.05f : 1.5f;
            s.Body.angularDamping = 0.2f;

            s.Layer = PickLayer(s.Go.transform.position);
            if (!Held(s)) SetLayer(s.Go, s.Layer);

            foreach (Collider c in s.Colliders)
            {
                if (c == null) continue;
                c.sharedMaterial = _material;
                if (_solid && c.GetComponent<GorillaSurfaceOverride>() == null)
                {
                    try { c.gameObject.AddComponent<GorillaSurfaceOverride>(); } catch { }
                }
                IgnoreBody(c, !_pushMe);
            }
        }

        private static void IgnoreBody(Collider c, bool ignore)
        {
            GorillaTagger t = GorillaTagger.Instance;
            if (t == null) return;
            if (t.bodyCollider != null) Physics.IgnoreCollision(c, t.bodyCollider, ignore);
            if (t.headCollider != null) Physics.IgnoreCollision(c, t.headCollider, ignore);
        }

        private static void SetLayer(GameObject go, int layer)
        {
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        /// <summary>
        /// A layer that hits the map. Climbable: one of the layers your hands
        /// stand on (so the game treats it like ground). Checked against the
        /// ground under the spot, so it never falls through the floor.
        /// </summary>
        private int PickLayer(Vector3 at)
        {
            int ground = 0;
            RaycastHit hit;
            if (WorldRay(at + Vector3.up * 0.5f, Vector3.down, 50f, out hit)) ground = hit.collider.gameObject.layer;

            var candidates = new List<int>();
            if (_solid)
            {
                int named = LayerMask.NameToLayer("Gorilla Object");
                if (named >= 0) candidates.Add(named);
                int mask = GTPlayer.Instance != null ? GTPlayer.Instance.locomotionEnabledLayers.value : 0;
                for (int i = 0; i < 32; i++) if ((mask & (1 << i)) != 0 && !candidates.Contains(i)) candidates.Add(i);
            }
            candidates.Add(0);   // Default

            foreach (int layer in candidates)
                if (!Physics.GetIgnoreLayerCollision(layer, ground) && !Physics.GetIgnoreLayerCollision(layer, layer)) return layer;
            return 0;
        }

        private static void FixMaterials(GameObject go)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            if (lit == null) return;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.materials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (m == null || (m.shader != null && m.shader.isSupported && m.shader.name != "Hidden/InternalErrorShader")) continue;
                    Texture tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : (m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null);
                    Color col = m.HasProperty("_Color") ? m.GetColor("_Color") : (m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white);
                    var fixedMat = new Material(lit) { name = m.name + " (fixed)" };
                    if (tex != null) fixedMat.SetTexture("_BaseMap", tex);
                    fixedMat.SetColor("_BaseColor", col);
                    mats[i] = fixedMat;
                    changed = true;
                }
                if (changed) r.materials = mats;
            }
        }

        // =================================================================
        // Each frame: spawn button, laser, grabbing, lost things
        // =================================================================
        public override void Update()
        {
            try
            {
                Prune();
                if (SpawnPressed()) Spawn();
                UpdateLaser();
                if (ModKit.IsVr)
                {
                    _pcHeld = null;
                    if (_grab)
                    {
                        Hold(_leftHolder);
                        Hold(_rightHolder);
                    }
                }
                else if (_grab)
                {
                    PcCarry();
                }
                Rescue();
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Bundle Spawner: " + e.Message);
            }
        }

        private bool SpawnPressed()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.gKey.wasPressedThisFrame && !MenuTyping()) return true;
            switch (_button)
            {
                case 1: return VrInput.Pressed(VrButton.RightPrimary);
                case 2: return VrInput.Pressed(VrButton.RightSecondary);
                case 3: return VrInput.Pressed(VrButton.LeftPrimary);
                case 4: return VrInput.Pressed(VrButton.LeftSecondary);
                case 5: return VrInput.Pressed(VrButton.RightStick);
                default: return false;
            }
        }

        private static bool MenuTyping()
        {
            try { return NonsenseMenuBehaviour.Instance != null && NonsenseMenuBehaviour.Instance.AnyMenuOpen; }
            catch { return false; }
        }

        private void UpdateLaser()
        {
            bool show = _spot == 4 && ModKit.IsVr;
            if (!show) { if (_laser != null) _laser.positionCount = 0; return; }
            if (_laser == null)
            {
                _laser = ModKit.Line("BundleSpawnerLaser", _root != null ? _root.transform : null, 50, 0.006f);
            }
            Vector3 origin, dir;
            PointRay(out origin, out dir);
            RaycastHit hit;
            bool ok = WorldRay(origin, dir, 60f * PlayerScale, out hit);
            Vector3 end = ok ? hit.point : origin + dir * 3f;
            _laser.positionCount = 2;
            _laser.SetPosition(0, origin);
            _laser.SetPosition(1, end);
            Color c = ok ? new Color(0.4f, 1f, 0.6f, 0.9f) : new Color(1f, 0.4f, 0.4f, 0.6f);
            _laser.startColor = c;
            _laser.endColor = c;
            if (_laser.material != null) _laser.material.color = c;
        }

        private static bool Held(Spawned s) { return s != null && s.Body != null && s.Body.isKinematic && s.Go.layer == 2; }

        // ---- VR: grip to grab, let go to throw ---------------------------
        private void Hold(Holder h)
        {
            GorillaTagger tagger = GorillaTagger.Instance;
            ControllerInputPoller poller = ControllerInputPoller.instance;
            if (tagger == null) return;
            Transform hand = h.Left ? tagger.leftHandTransform : tagger.rightHandTransform;
            if (hand == null) return;
            float gripValue = poller != null ? (h.Left ? poller.leftControllerGripFloat : poller.rightControllerGripFloat) : 0f;
            bool grip = gripValue > (h.Item != null ? 0.35f : 0.6f);

            // Hand velocity, for throwing.
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            h.Vel[h.VelAt++ % h.Vel.Length] = (hand.position - h.LastPos) / dt;
            Quaternion dq = hand.rotation * Quaternion.Inverse(h.LastRot);
            dq.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            h.Spin = float.IsNaN(axis.x) ? Vector3.zero : axis * (angle * Mathf.Deg2Rad / dt);
            h.LastPos = hand.position;
            h.LastRot = hand.rotation;

            if (grip && !h.WasGrip && h.Item == null)
            {
                Spawned near = Nearest(hand.position, 0.12f * PlayerScale);
                if (near != null && near != Other(h).Item)
                {
                    h.Item = near;
                    h.LocalPos = hand.InverseTransformPoint(near.Go.transform.position);
                    h.LocalRot = Quaternion.Inverse(hand.rotation) * near.Go.transform.rotation;
                    near.Body.isKinematic = true;
                    SetLayer(near.Go, 2);   // your hands must not stand on what you hold
                    try { tagger.StartVibration(h.Left, 0.3f, 0.05f); } catch { }
                }
            }
            h.WasGrip = grip;

            if (h.Item == null) return;
            if (h.Item.Go == null) { h.Item = null; return; }
            if (!grip) { Drop(h, true); return; }
            h.Item.Go.transform.SetPositionAndRotation(hand.TransformPoint(h.LocalPos), hand.rotation * h.LocalRot);
        }

        private Holder Other(Holder h) { return h.Left ? _rightHolder : _leftHolder; }

        private void Drop(Holder h, bool throwIt)
        {
            Spawned s = h.Item;
            h.Item = null;
            if (s == null || s.Go == null) return;
            Release(s);
            if (!throwIt) return;
            Vector3 v = Vector3.zero;
            foreach (Vector3 sample in h.Vel) v += sample;
            v /= h.Vel.Length;
            s.Body.linearVelocity = v * _throw;
            s.Body.angularVelocity = h.Spin;
        }

        private void Release(Spawned s)
        {
            s.Body.isKinematic = false;
            s.Body.WakeUp();
            SetLayer(s.Go, s.Layer);
        }

        private Spawned Nearest(Vector3 point, float reach)
        {
            Spawned best = null;
            float bestDist = float.MaxValue;
            foreach (Spawned s in _spawned)
            {
                if (s.Go == null) continue;
                float d = float.MaxValue;
                foreach (Collider c in s.Colliders)
                {
                    if (c == null || !c.enabled) continue;
                    Vector3 closest = c.ClosestPoint(point);
                    d = Mathf.Min(d, (closest - point).magnitude);
                }
                if (d <= reach && d < bestDist) { bestDist = d; best = s; }
            }
            return best;
        }

        // ---- PC: E picks up what you look at, left click throws -----------
        private void PcCarry()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            Camera cam = ModKit.ViewCamera;
            if (kb == null || cam == null) return;

            if (kb.eKey.wasPressedThisFrame && !MenuTyping())
            {
                if (_pcHeld != null) { Release(_pcHeld); _pcHeld = null; }
                else
                {
                    RaycastHit[] hits = Physics.RaycastAll(cam.transform.position, cam.transform.forward, 6f * PlayerScale, ~0, QueryTriggerInteraction.Ignore);
                    float bestDist = float.MaxValue;
                    foreach (RaycastHit hit in hits)
                    {
                        Spawned s = Owner(hit.collider);
                        if (s == null || hit.distance >= bestDist) continue;
                        bestDist = hit.distance;
                        _pcHeld = s;
                        _pcDistance = Mathf.Max(0.6f * PlayerScale, hit.distance);
                    }
                    if (_pcHeld != null) { _pcHeld.Body.isKinematic = true; SetLayer(_pcHeld.Go, 2); }
                }
            }

            if (_pcHeld == null) return;
            if (_pcHeld.Go == null) { _pcHeld = null; return; }
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) _pcDistance = Mathf.Clamp(_pcDistance + Mathf.Sign(scroll) * 0.15f * PlayerScale, 0.4f * PlayerScale, 8f * PlayerScale);
            }
            Vector3 target = cam.transform.position + cam.transform.forward * _pcDistance;
            Transform t = _pcHeld.Go.transform;
            t.position = Vector3.Lerp(t.position, target, 1f - Mathf.Exp(-20f * Time.deltaTime));

            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !MenuTyping())
            {
                Spawned s = _pcHeld;
                _pcHeld = null;
                Release(s);
                s.Body.linearVelocity = cam.transform.forward * (12f * _throw * PlayerScale);
            }
        }

        private Spawned Owner(Collider c)
        {
            if (c == null) return null;
            foreach (Spawned s in _spawned)
                if (s.Go != null && c.transform.IsChildOf(s.Go.transform)) return s;
            return null;
        }

        // ---- housekeeping ------------------------------------------------
        private float _nextRescue;

        /// <summary>Things that fell out of the world come back in front of you.</summary>
        private void Rescue()
        {
            if (Time.unscaledTime < _nextRescue) return;
            _nextRescue = Time.unscaledTime + 1f;
            Camera cam = ModKit.ViewCamera;
            if (cam == null) return;
            foreach (Spawned s in _spawned)
            {
                if (s.Go == null || Held(s)) continue;
                Vector3 p = s.Go.transform.position;
                if (p.y > -150f && (p - cam.transform.position).sqrMagnitude < 2000f * 2000f) continue;
                s.Body.linearVelocity = Vector3.zero;
                s.Body.angularVelocity = Vector3.zero;
                s.Go.transform.position = cam.transform.position + cam.transform.forward * (1f * PlayerScale);
            }
        }

        private void Prune()
        {
            for (int i = _spawned.Count - 1; i >= 0; i--)
                if (_spawned[i].Go == null) _spawned.RemoveAt(i);
        }

        private void Remove(Spawned s)
        {
            if (_leftHolder.Item == s) _leftHolder.Item = null;
            if (_rightHolder.Item == s) _rightHolder.Item = null;
            if (_pcHeld == s) _pcHeld = null;
            if (s.Go != null) UnityEngine.Object.Destroy(s.Go);
            _spawned.Remove(s);
        }

        private void RemoveLast()
        {
            Prune();
            if (_spawned.Count > 0) Remove(_spawned[_spawned.Count - 1]);
        }

        private void ClearAll()
        {
            Prune();
            while (_spawned.Count > 0) Remove(_spawned[_spawned.Count - 1]);
        }

        private void FreezeAll()
        {
            foreach (Spawned s in _spawned)
            {
                if (s.Go == null || Held(s)) continue;
                s.Body.linearVelocity = Vector3.zero;
                s.Body.angularVelocity = Vector3.zero;
                s.Body.isKinematic = true;
            }
        }
    }
}
