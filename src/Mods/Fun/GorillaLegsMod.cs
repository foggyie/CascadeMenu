using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NonsenseMenu.Mods.Core;
using Photon.Pun;
using UnityEngine;

namespace NonsenseMenu.Mods.Fun
{
    /// <summary>
    /// Gorilla Legs: your arms are drawn lower so they look like legs.
    /// Only the look changes: your real hands, movement and hit boxes stay
    /// where they are.
    ///
    /// Idea and method adapted from GorillaLegs by PurpleMoonieee
    /// (github.com/PurpleMoonieee-Real/GorillaLegs, GPL-3.0): the shoulders are
    /// lowered, and the hand bones the skin is drawn with are swapped for hidden
    /// copies that follow the real hands, moved down. Players who also run
    /// GorillaLegs (or this) can see each other's legs through the same player
    /// property GorillaLegs uses.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Fun")]
    public sealed class GorillaLegsMod : Mod
    {
        // GorillaLegs' own marker, so both mods see each other.
        internal const string MarkerKey = "purplemoonieee_legs_visual_v1";

        internal static float Drop = 0.35f;
        internal static float TowardBody = 0.0465f;
        internal static bool ShowOthers = true;
        internal static bool ShareMine;
        internal static bool NormalAtComputer = true;

        private LegsDriver _driver;

        public GorillaLegsMod()
        {
            Name = "Gorilla Legs";
            isToggle = true;
            AddSetting(ModSetting.Slider("drop", "Leg length", "How far down your arms are drawn",
                0.05f, 0.5f, () => Drop, v => Drop = v, v => Mathf.RoundToInt(v * 100f) + " cm"));
            AddSetting(ModSetting.Slider("back", "Toward body", "Moves the drawn hands back toward your body",
                0f, 0.15f, () => TowardBody, v => TowardBody = v, v => Mathf.RoundToInt(v * 100f) + " cm"));
            AddSetting(ModSetting.Toggle("normalpc", "Normal hands at computer", "Puts your hands back while you're at the computer or the cosmetics wardrobe, so you can press buttons",
                () => NormalAtComputer, v => NormalAtComputer = v));
            AddSetting(ModSetting.Toggle("others", "Show other players' legs", "Shows legs on players who run Gorilla Legs too (only you see this)",
                () => ShowOthers, v => ShowOthers = v));
            AddSetting(ModSetting.Toggle("share", "Let others see mine", BanWarning.Short + " Tells players who run Gorilla Legs that you have legs on, so their game draws yours too. Off: only you see them (for example in a mirror)",
                () => ShareMine, v => { ShareMine = v; if (_driver != null) _driver.MarkDirty(); }));
            AddSetting(ModSetting.Info("credit", "Credit", "Based on GorillaLegs by PurpleMoonieee (GPL-3.0)", () => "GorillaLegs by PurpleMoonieee"));
        }

        public override void OnEnable()
        {
            if (_driver != null) return;
            var go = new GameObject("Nonsense_GorillaLegs");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _driver = go.AddComponent<LegsDriver>();
        }

        public override void OnDisable()
        {
            if (_driver == null) return;
            _driver.Shutdown();
            UnityEngine.Object.Destroy(_driver.gameObject);
            _driver = null;
        }
    }

    /// <summary>Runs after the game has posed the arms each frame.</summary>
    [DefaultExecutionOrder(10000)]
    internal sealed class LegsDriver : MonoBehaviour
    {
        private readonly Dictionary<VRRig, RigLegs> _rigs = new Dictionary<VRRig, RigLegs>();
        private readonly List<VRRig> _drop = new List<VRRig>();
        private float _nextScan;
        private float _nextMarker;
        private bool _markerSent;
        private bool _markerDirty = true;
        private static bool _warned; // once per game start

        private Transform[] _stations = new Transform[0];
        private float _nextStations;

        internal void MarkDirty() { _markerDirty = true; }

        private void LateUpdate()
        {
            try
            {
                VRRig local = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
                bool scan = Time.unscaledTime >= _nextScan;
                if (scan) _nextScan = Time.unscaledTime + 1f;

                foreach (KeyValuePair<VRRig, RigLegs> pair in _rigs) pair.Value.Seen = false;

                if (local != null) Apply(local, true, scan);
                if (GorillaLegsMod.ShowOthers && PhotonNetwork.InRoom)
                {
                    foreach (VRRig rig in VRRigCache.ActiveRigs)
                    {
                        if (rig == null || rig == local || rig.isOfflineVRRig) continue;
                        if (!HasMarker(rig)) continue;
                        Apply(rig, false, scan);
                    }
                }

                _drop.Clear();
                foreach (KeyValuePair<VRRig, RigLegs> pair in _rigs)
                    if (!pair.Value.Seen || pair.Key == null) _drop.Add(pair.Key);
                foreach (VRRig rig in _drop)
                {
                    RigLegs legs;
                    if (_rigs.TryGetValue(rig, out legs)) legs.Restore();
                    _rigs.Remove(rig);
                }

                UpdateMarker();
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Gorilla Legs: " + e.Message);
            }
        }

        private void Apply(VRRig rig, bool mine, bool scan)
        {
            RigLegs legs;
            if (!_rigs.TryGetValue(rig, out legs))
            {
                legs = RigLegs.Create(rig);
                if (legs == null) return;
                _rigs[rig] = legs;
            }
            else if (scan)
            {
                legs.Retarget();
            }
            legs.Seen = true;
            float drop = GorillaLegsMod.Drop;
            if (mine && GorillaLegsMod.NormalAtComputer && NearStation(rig)) drop = 0f;
            legs.Pose(drop, GorillaLegsMod.TowardBody);
        }

        // ---- computer / wardrobe -------------------------------------------

        private bool NearStation(VRRig rig)
        {
            if (Time.unscaledTime >= _nextStations)
            {
                _nextStations = Time.unscaledTime + 5f;
                var found = new List<Transform>();
                foreach (GorillaComputerTerminal t in FindObjectsByType<GorillaComputerTerminal>(FindObjectsSortMode.None))
                    if (t != null) found.Add(t.transform);
                foreach (CosmeticWardrobe w in FindObjectsByType<CosmeticWardrobe>(FindObjectsSortMode.None))
                    if (w != null) found.Add(w.transform);
                _stations = found.ToArray();
            }
            Vector3 head = rig.head != null && rig.head.rigTarget != null ? rig.head.rigTarget.position : rig.transform.position;
            foreach (Transform t in _stations)
                if (t != null && (t.position - head).sqrMagnitude < 2f * 2f) return true;
            return false;
        }

        // ---- the shared player property -------------------------------------

        private static MethodInfo _getRef;
        private static PropertyInfo _props;

        private static bool HasMarker(VRRig rig)
        {
            try
            {
                object player = rig.Creator;
                if (player == null) return false;
                if (_getRef == null)
                    _getRef = player.GetType().GetMethod("GetPlayerRef", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                object photon = _getRef != null ? _getRef.Invoke(player, null) : null;
                if (photon == null) return false;
                if (_props == null)
                    _props = photon.GetType().GetProperty("CustomProperties", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var dict = _props != null ? _props.GetValue(photon, null) as IDictionary : null;
                return dict != null && dict.Contains(GorillaLegsMod.MarkerKey);
            }
            catch
            {
                return false;
            }
        }

        private void UpdateMarker()
        {
            if (!PhotonNetwork.InRoom) { _markerSent = false; return; }
            bool want = GorillaLegsMod.ShareMine;
            // Check again every 10 s while sharing, in case a room change dropped it.
            bool due = want && Time.unscaledTime >= _nextMarker;
            if (!_markerDirty && want == _markerSent && !due) return;
            _nextMarker = Time.unscaledTime + 10f;
            _markerDirty = false;
            SetMarker(want);
        }

        private void SetMarker(bool on)
        {
            try
            {
                if (PhotonNetwork.LocalPlayer == null) return;
                bool has = PhotonNetwork.LocalPlayer.CustomProperties != null
                    && PhotonNetwork.LocalPlayer.CustomProperties.ContainsKey(GorillaLegsMod.MarkerKey);
                if (on == has) { _markerSent = on; return; }
                var table = new ExitGames.Client.Photon.Hashtable();
                table[GorillaLegsMod.MarkerKey] = on ? (object)"1" : null;   // null removes it
                PhotonNetwork.LocalPlayer.SetCustomProperties(table);
                _markerSent = on;
                if (on && !_warned)
                {
                    _warned = true;
                    ModKit.Notify("Gorilla Legs: ban risk", "\"Let others see mine\" sets a custom property. Players have reported bans for that. Turn it off to be safe.");
                }
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Gorilla Legs: " + e.Message);
            }
        }

        internal void Shutdown()
        {
            foreach (KeyValuePair<VRRig, RigLegs> pair in _rigs) pair.Value.Restore();
            _rigs.Clear();
            if (_markerSent || GorillaLegsMod.ShareMine) SetMarker(false);
        }

        private void OnDestroy()
        {
            foreach (KeyValuePair<VRRig, RigLegs> pair in _rigs) pair.Value.Restore();
            _rigs.Clear();
        }
    }

    /// <summary>One gorilla's lowered shoulders and stand-in hands.</summary>
    internal sealed class RigLegs
    {
        internal bool Seen;

        private VRRig _rig;
        private Transform _leftShoulder, _rightShoulder;
        private Vector3 _leftHome, _rightHome;
        private HandCopy _left, _right;
        private readonly Dictionary<Transform, Transform> _map = new Dictionary<Transform, Transform>();
        private readonly Dictionary<SkinnedMeshRenderer, Backup> _swapped = new Dictionary<SkinnedMeshRenderer, Backup>();

        private struct Backup
        {
            public Transform[] Bones;
            public Transform Root;
        }

        internal static RigLegs Create(VRRig rig)
        {
            GorillaIK ik = rig.GetComponent<GorillaIK>();
            if (ik == null || ik.leftHand == null || ik.rightHand == null || ik.leftUpperArm == null || ik.rightUpperArm == null)
                return null;

            var legs = new RigLegs { _rig = rig };
            legs._leftShoulder = ik.leftUpperArm.parent;
            legs._rightShoulder = ik.rightUpperArm.parent;
            if (legs._leftShoulder == null || legs._rightShoulder == null) return null;
            legs._leftHome = legs._leftShoulder.localPosition;
            legs._rightHome = legs._rightShoulder.localPosition;

            HashSet<Transform> bones = legs.SkinBones();
            legs._left = HandCopy.Build(ik.leftHand, bones, legs._map);
            legs._right = HandCopy.Build(ik.rightHand, bones, legs._map);
            legs.Retarget();
            return legs;
        }

        private HashSet<Transform> SkinBones()
        {
            var set = new HashSet<Transform>();
            foreach (SkinnedMeshRenderer smr in _rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null) continue;
                foreach (Transform b in smr.bones) if (b != null) set.Add(b);
                if (smr.rootBone != null) set.Add(smr.rootBone);
            }
            return set;
        }

        /// <summary>Points every skin that uses a hand bone at the copies (new cosmetics too).</summary>
        internal void Retarget()
        {
            if (_rig == null) return;
            foreach (SkinnedMeshRenderer smr in _rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || _swapped.ContainsKey(smr)) continue;
                Transform[] bones = smr.bones;
                bool uses = false;
                var copy = new Transform[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    Transform stand;
                    if (bones[i] != null && _map.TryGetValue(bones[i], out stand)) { copy[i] = stand; uses = true; }
                    else copy[i] = bones[i];
                }
                Transform root = smr.rootBone;
                Transform standRoot = null;
                bool rootUses = root != null && _map.TryGetValue(root, out standRoot);
                if (!uses && !rootUses) continue;
                _swapped[smr] = new Backup { Bones = bones, Root = root };
                smr.bones = copy;
                if (rootUses) smr.rootBone = standRoot;
            }
        }

        internal void Pose(float drop, float back)
        {
            if (_rig == null) return;
            Transform body = _rig.transform;
            float scale = Mathf.Max(0.01f, body.lossyScale.x);
            Vector3 down = body.up * (drop * scale);

            Lower(_leftShoulder, _leftHome, down);
            Lower(_rightShoulder, _rightHome, down);

            Vector3 offset = -down - body.forward * (drop > 0f ? back * scale : 0f);
            _left?.Follow(offset);
            _right?.Follow(offset);
        }

        private static void Lower(Transform shoulder, Vector3 home, Vector3 down)
        {
            if (shoulder == null) return;
            shoulder.localPosition = home;
            if (down.sqrMagnitude > 0f && shoulder.parent != null)
                shoulder.position = shoulder.parent.TransformPoint(home) - down;
        }

        internal void Restore()
        {
            foreach (KeyValuePair<SkinnedMeshRenderer, Backup> pair in _swapped)
            {
                if (pair.Key == null) continue;
                pair.Key.bones = pair.Value.Bones;
                pair.Key.rootBone = pair.Value.Root;
            }
            _swapped.Clear();
            if (_leftShoulder != null) _leftShoulder.localPosition = _leftHome;
            if (_rightShoulder != null) _rightShoulder.localPosition = _rightHome;
            _left?.Destroy();
            _right?.Destroy();
            _left = _right = null;
            _map.Clear();
        }
    }

    /// <summary>A hidden copy of one hand's bones that mirrors the real hand's pose.</summary>
    internal sealed class HandCopy
    {
        private Transform _source;
        private Transform _root;
        private readonly List<KeyValuePair<Transform, Transform>> _pairs = new List<KeyValuePair<Transform, Transform>>();

        internal static HandCopy Build(Transform hand, HashSet<Transform> skinBones, Dictionary<Transform, Transform> map)
        {
            var copy = new HandCopy { _source = hand };
            var go = new GameObject("__NonsenseLegs_" + hand.name) { hideFlags = HideFlags.HideInHierarchy };
            copy._root = go.transform;
            copy._root.SetParent(hand.parent, false);
            map[hand] = copy._root;
            copy._pairs.Add(new KeyValuePair<Transform, Transform>(hand, copy._root));

            foreach (Transform t in hand.GetComponentsInChildren<Transform>(true))
            {
                if (t == hand || !skinBones.Contains(t)) continue;
                copy.Ensure(t, map);
            }
            return copy;
        }

        // Makes copies of t and every parent up to the hand.
        private Transform Ensure(Transform t, Dictionary<Transform, Transform> map)
        {
            Transform stand;
            if (map.TryGetValue(t, out stand)) return stand;
            Transform parent = Ensure(t.parent, map);
            var go = new GameObject(t.name) { hideFlags = HideFlags.HideInHierarchy };
            stand = go.transform;
            stand.SetParent(parent, false);
            map[t] = stand;
            _pairs.Add(new KeyValuePair<Transform, Transform>(t, stand));
            return stand;
        }

        internal void Follow(Vector3 offset)
        {
            if (_source == null || _root == null) return;
            foreach (KeyValuePair<Transform, Transform> pair in _pairs)
            {
                if (pair.Key == null || pair.Value == null) continue;
                pair.Value.localPosition = pair.Key.localPosition;
                pair.Value.localRotation = pair.Key.localRotation;
                pair.Value.localScale = pair.Key.localScale;
            }
            _root.position = _source.position + offset;
        }

        internal void Destroy()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root.gameObject);
            _root = null;
            _pairs.Clear();
        }
    }
}
