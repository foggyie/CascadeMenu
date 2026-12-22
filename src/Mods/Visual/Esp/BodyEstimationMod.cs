using System.Collections.Generic;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.Rendering;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.UI;

namespace NonsenseMenu.Mods.Visual
{
    /// <summary>
    /// Procedural full-body estimation for Gorilla Tag players.
    /// Estimates spine, pelvis, shoulders, elbows, hips, knees and ground-aware
    /// feet from each player's head and hand poses plus their movement, with an
    /// optional velocity arrow and head ring.
    ///
    /// Per-frame work is allocation free: point buffers are reused, players
    /// beyond <see cref="_maxDistance"/> skip raycasts entirely, and visuals
    /// are hidden (not destroyed) while out of range.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class BodyEstimationMod : Mod
    {
        private static readonly string[] ColorModes = { "Fur color", "Theme accent", "Rainbow" };
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly Color FallbackColor = new Color(0.25f, 0.78f, 1f, 0.92f);
        private static readonly Color VelocityColor = new Color(0.25f, 0.95f, 1f, 0.92f);

        private const int JointCount = 9;
        private const int RingSegments = 20;
        private const float TwoPi = Mathf.PI * 2f;

        // ---- Settings -----------------------------------------------------
        private bool _showOthers = true;
        private bool _showLocal = true;
        private float _maxDistance = 40f;
        private int _colorMode = 0;
        private bool _showJoints = true;
        private bool _showHeadRing = true;
        private bool _showVelocity = true;
        private bool _throughWalls = true;
        private float _thickness = 1.0f;

        // ---- Runtime ------------------------------------------------------
        private GameObject _root;
        private Material _lineMat;
        private Material _jointMat;
        private Mesh _sphereMesh;
        private bool _shaderMissing;
        private int _groundMask;
        private float _nextMaskRefresh;

        private readonly Dictionary<VRRig, RigBodyVisual> _visuals = new Dictionary<VRRig, RigBodyVisual>();
        private readonly HashSet<VRRig> _seen = new HashSet<VRRig>();
        private readonly List<VRRig> _stale = new List<VRRig>();

        // Reused point buffers (no per-frame arrays).
        private readonly Vector3[] _p4 = new Vector3[4];
        private readonly Vector3[] _arrow = new Vector3[5];
        private readonly Vector3[] _ring = new Vector3[RingSegments];
        private readonly Vector3[] _joints = new Vector3[JointCount];

        private sealed class RigBodyVisual
        {
            public GameObject Container;
            public LineRenderer SpineLine;      // Head -> Neck -> Chest -> Pelvis
            public LineRenderer LeftArmLine;    // Neck -> LShoulder -> LElbow -> LHand
            public LineRenderer RightArmLine;   // Neck -> RShoulder -> RElbow -> RHand
            public LineRenderer LeftLegLine;    // Pelvis -> LHip -> LKnee -> LFoot
            public LineRenderer RightLegLine;   // Pelvis -> RHip -> RKnee -> RFoot
            public LineRenderer VelocityLine;   // Chest -> tip, with an arrowhead
            public LineRenderer HeadRing;       // Halo around the head
            public Transform[] JointDots;       // Neck, Chest, Pelvis, LElbow, RElbow, LKnee, RKnee, LFoot, RFoot
            public Renderer[] JointRenderers;
            public MaterialPropertyBlock PropBlock;

            public Vector3 PrevHeadPos;
            public Vector3 SmoothVel;
            public float GaitPhase;
            public bool Initialized;
            public bool Visible = true;
            public bool JointsShown = true;
            public float Hue;
        }

        public BodyEstimationMod()
        {
            Name = "Body Estimation";
            isToggle = true;

            // Who
            AddSetting(ModSetting.Toggle("showOthers", "Show on other players",
                "Estimate full body posture on remote players in the room",
                () => _showOthers, v => _showOthers = v));

            AddSetting(ModSetting.Toggle("showLocal", "Show on yourself",
                "Estimate your own body (visible when looking down or in third person)",
                () => _showLocal, v => _showLocal = v));

            AddSetting(ModSetting.Slider("maxDistance", "Max distance",
                "Players farther than this are hidden and cost nothing",
                5f, 120f, () => _maxDistance, v => _maxDistance = v, v => v.ToString("0") + " m"));

            // Look
            AddSetting(ModSetting.Dropdown("colorMode", "Color",
                "Each player's fur color, the menu theme accent, or a rainbow",
                ColorModes, () => _colorMode, v => _colorMode = Mathf.Clamp(v, 0, ColorModes.Length - 1)));

            AddSetting(ModSetting.Slider("thickness", "Line thickness",
                "Thickness of the bones and joint markers",
                0.5f, 2.5f, () => _thickness, v => _thickness = v, v => v.ToString("0.0") + "x"));

            AddSetting(ModSetting.Toggle("showJoints", "Joint markers",
                "Small spheres on the estimated knees, elbows, pelvis and feet",
                () => _showJoints, v => _showJoints = v));

            AddSetting(ModSetting.Toggle("showHeadRing", "Head ring",
                "A halo around each player's head (not drawn on yourself)",
                () => _showHeadRing, v => _showHeadRing = v));

            AddSetting(ModSetting.Toggle("showVelocity", "Velocity arrow",
                "Arrow from the torso showing where each player is heading",
                () => _showVelocity, v => _showVelocity = v));

            AddSetting(ModSetting.Toggle("throughWalls", "See through walls",
                "Draw bodies over map geometry so they stay visible everywhere",
                () => _throughWalls, v =>
                {
                    _throughWalls = v;
                    ApplyMaterialDepth();
                }));
        }

        public override void OnEnable()
        {
            _shaderMissing = false;
            EnsureResources();
        }

        public override void OnDisable()
        {
            CleanupAll();
        }

        public override void LateUpdate()
        {
            if (_root == null || _lineMat == null)
            {
                if (_shaderMissing) return;
                EnsureResources();
                if (_root == null || _lineMat == null) return;
            }

            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.1f);
            if (Time.unscaledTime >= _nextMaskRefresh)
            {
                _nextMaskRefresh = Time.unscaledTime + 1f;
                _groundMask = ResolveGroundMask();
            }

            Vector3 viewer = ModKit.HeadPosition;
            float maxDistSq = _maxDistance * _maxDistance;
            _seen.Clear();

            if (_showOthers)
            {
                List<VRRig> remotes = PlayerActions.GetRemoteRigs();
                if (remotes != null)
                {
                    for (int i = 0; i < remotes.Count; i++)
                    {
                        VRRig rig = remotes[i];
                        if (!IsRigUsable(rig) || rig == VRRig.LocalRig) continue;
                        _seen.Add(rig);
                        bool inRange = (rig.transform.position - viewer).sqrMagnitude <= maxDistSq;
                        UpdateRigBody(rig, dt, false, inRange);
                    }
                }
            }

            if (_showLocal)
            {
                VRRig localRig = VRRig.LocalRig;
                if (localRig == null && GorillaTagger.Instance != null)
                    localRig = GorillaTagger.Instance.offlineVRRig;
                if (IsRigUsable(localRig) && _seen.Add(localRig))
                {
                    UpdateRigBody(localRig, dt, true, true);
                }
            }

            _stale.Clear();
            foreach (var kv in _visuals)
            {
                if (kv.Key == null || !_seen.Contains(kv.Key)) _stale.Add(kv.Key);
            }

            for (int i = 0; i < _stale.Count; i++)
            {
                VRRig dead = _stale[i];
                RigBodyVisual vis;
                if (_visuals.TryGetValue(dead, out vis))
                {
                    if (vis != null && vis.Container != null) Object.Destroy(vis.Container);
                    _visuals.Remove(dead);
                }
            }
        }

        private void UpdateRigBody(VRRig rig, float dt, bool isLocal, bool inRange)
        {
            RigBodyVisual vis;
            if (!_visuals.TryGetValue(rig, out vis) || vis == null || vis.Container == null)
            {
                if (!inRange) return; // nothing to hide yet, and nothing worth building
                vis = CreateRigVisual(rig);
                _visuals[rig] = vis;
            }

            if (!inRange)
            {
                SetVisible(vis, false);
                vis.Initialized = false; // fresh velocity when they come back
                return;
            }
            SetVisible(vis, true);

            float scale = rig.scaleFactor > 0.05f ? rig.scaleFactor : 1f;

            // Head & orientation
            Transform headTr = rig.headMesh != null ? rig.headMesh.transform
                : (rig.headConstraint != null ? rig.headConstraint : rig.transform);
            Vector3 headPos = headTr != null ? headTr.position : rig.transform.position + Vector3.up * (0.45f * scale);

            Vector3 forward = headTr != null ? headTr.forward : rig.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = rig.transform.forward;
                forward.y = 0f;
            }
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward.Normalize();

            Vector3 up = Vector3.up;
            Vector3 right = Vector3.Cross(up, forward).normalized;

            Vector3 leftHand = ResolveHandPos(rig, true, isLocal, headPos - right * (0.35f * scale) - up * (0.28f * scale));
            Vector3 rightHand = ResolveHandPos(rig, false, isLocal, headPos + right * (0.35f * scale) - up * (0.28f * scale));

            // Velocity. Rigs are pooled and reassigned to new players, so a big
            // one-frame jump means "new owner / teleport": reset instead of
            // producing a huge fake velocity.
            if (!vis.Initialized || (headPos - vis.PrevHeadPos).sqrMagnitude > 4f)
            {
                vis.PrevHeadPos = headPos;
                vis.SmoothVel = Vector3.zero;
                vis.GaitPhase = 0f;
                vis.Initialized = true;
            }

            Vector3 rawVel = (headPos - vis.PrevHeadPos) / dt;
            vis.PrevHeadPos = headPos;
            vis.SmoothVel = Vector3.Lerp(vis.SmoothVel, rawVel, 1f - Mathf.Exp(-12f * dt));

            Vector3 horizVel = new Vector3(vis.SmoothVel.x, 0f, vis.SmoothVel.z);
            float horizSpeed = horizVel.magnitude;

            // Torso with forward lean from horizontal velocity
            Vector3 leanOffset = Vector3.ClampMagnitude(horizVel * 0.035f, 0.14f * scale);
            Vector3 neckPos = headPos - up * (0.14f * scale);
            Vector3 chestPos = neckPos - up * (0.19f * scale) - leanOffset * 0.45f;
            Vector3 pelvisPos = chestPos - up * (0.24f * scale) - leanOffset;

            // Shoulders & 2-bone elbow IK
            Vector3 lShoulder = neckPos - right * (0.17f * scale) - up * (0.04f * scale);
            Vector3 rShoulder = neckPos + right * (0.17f * scale) - up * (0.04f * scale);
            Vector3 lElbow = EstimateJointMidpoint(lShoulder, leftHand, (-right * 0.55f - forward * 0.45f - up * 0.25f).normalized, 0.34f * scale, 0.34f * scale);
            Vector3 rElbow = EstimateJointMidpoint(rShoulder, rightHand, (right * 0.55f - forward * 0.45f - up * 0.25f).normalized, 0.34f * scale, 0.34f * scale);

            // Hips
            Vector3 lHip = pelvisPos - right * (0.12f * scale);
            Vector3 rHip = pelvisPos + right * (0.12f * scale);

            // Ground probe beneath the pelvis: grounded stride vs airborne tuck
            float legLength = 0.62f * scale;
            bool grounded = false;
            float groundY = pelvisPos.y - legLength;
            RaycastHit groundHit;
            if (Physics.Raycast(pelvisPos + up * (0.08f * scale), Vector3.down, out groundHit, legLength + 0.38f * scale, _groundMask, QueryTriggerInteraction.Ignore))
            {
                grounded = true;
                groundY = groundHit.point.y + 0.03f * scale;
            }

            // Gait phase (wrapped so it never loses precision)
            if (horizSpeed > 0.25f)
            {
                vis.GaitPhase = Mathf.Repeat(vis.GaitPhase + horizSpeed * dt * (grounded ? 3.4f : 1.4f), TwoPi);
            }
            else
            {
                // Relax toward a neutral stance (sin = 0)
                vis.GaitPhase = Mathf.Lerp(vis.GaitPhase, Mathf.Round(vis.GaitPhase / Mathf.PI) * Mathf.PI, 1f - Mathf.Exp(-6f * dt));
            }

            Vector3 moveDir = horizSpeed > 0.25f ? horizVel / horizSpeed : forward;
            float strideAmp = Mathf.Clamp(horizSpeed * 0.075f, 0f, 0.28f * scale);
            float liftAmp = grounded ? Mathf.Clamp(horizSpeed * 0.045f, 0f, 0.16f * scale) : 0.18f * scale;

            float sinL = Mathf.Sin(vis.GaitPhase);
            float sinR = -sinL; // opposite leg, half a cycle later

            Vector3 lFoot = ComputeFootPos(lHip, moveDir, forward, sinL, strideAmp, liftAmp, legLength, grounded, groundY, _groundMask, scale, vis.SmoothVel.y);
            Vector3 rFoot = ComputeFootPos(rHip, moveDir, forward, sinR, strideAmp, liftAmp, legLength, grounded, groundY, _groundMask, scale, vis.SmoothVel.y);

            Vector3 kneeHint = (forward * 0.85f + moveDir * 0.25f).normalized;
            Vector3 lKnee = EstimateJointMidpoint(lHip, lFoot, (kneeHint - right * 0.18f).normalized, 0.32f * scale, 0.32f * scale);
            Vector3 rKnee = EstimateJointMidpoint(rHip, rFoot, (kneeHint + right * 0.18f).normalized, 0.32f * scale, 0.32f * scale);

            // Colors & thickness
            Color bodyColor = ResolveBodyColor(rig, vis);
            Color accentColor = Color.Lerp(bodyColor, Color.white, 0.35f);
            float width = 0.014f * _thickness * scale;

            // Your own head segment would sit right in your eyes, so start at the neck.
            if (isLocal)
            {
                _p4[0] = neckPos; _p4[1] = neckPos; _p4[2] = chestPos; _p4[3] = pelvisPos;
            }
            else
            {
                _p4[0] = headPos; _p4[1] = neckPos; _p4[2] = chestPos; _p4[3] = pelvisPos;
            }
            ApplyLine(vis.SpineLine, width * 1.25f, bodyColor, _p4, 4);

            _p4[0] = neckPos; _p4[1] = lShoulder; _p4[2] = lElbow; _p4[3] = leftHand;
            ApplyLine(vis.LeftArmLine, width, bodyColor, _p4, 4);
            _p4[0] = neckPos; _p4[1] = rShoulder; _p4[2] = rElbow; _p4[3] = rightHand;
            ApplyLine(vis.RightArmLine, width, bodyColor, _p4, 4);
            _p4[0] = pelvisPos; _p4[1] = lHip; _p4[2] = lKnee; _p4[3] = lFoot;
            ApplyLine(vis.LeftLegLine, width * 1.05f, bodyColor, _p4, 4);
            _p4[0] = pelvisPos; _p4[1] = rHip; _p4[2] = rKnee; _p4[3] = rFoot;
            ApplyLine(vis.RightLegLine, width * 1.05f, bodyColor, _p4, 4);

            // Head ring (remote players only)
            bool ring = _showHeadRing && !isLocal;
            if (vis.HeadRing.enabled != ring) vis.HeadRing.enabled = ring;
            if (ring)
            {
                float radius = 0.17f * scale;
                Vector3 center = headPos + up * (0.03f * scale);
                for (int i = 0; i < RingSegments; i++)
                {
                    float a = i * (TwoPi / RingSegments);
                    _ring[i] = center + (right * Mathf.Cos(a) + forward * Mathf.Sin(a)) * radius;
                }
                ApplyLine(vis.HeadRing, width * 0.8f, accentColor, _ring, RingSegments, 1f);
            }

            // Velocity arrow (hidden on yourself, where it points through your view)
            bool showVel = _showVelocity && !isLocal && vis.SmoothVel.sqrMagnitude > 0.12f;
            if (vis.VelocityLine.enabled != showVel) vis.VelocityLine.enabled = showVel;
            if (showVel)
            {
                Vector3 shaft = Vector3.ClampMagnitude(vis.SmoothVel * 0.28f, 1.8f * scale);
                Vector3 tip = chestPos + shaft;
                Vector3 dir = shaft.normalized;
                Vector3 side = Vector3.Cross(dir, Vector3.up);
                if (side.sqrMagnitude < 0.001f) side = right;
                side.Normalize();
                float head = Mathf.Min(0.09f * scale, shaft.magnitude * 0.35f);
                _arrow[0] = chestPos;
                _arrow[1] = tip;
                _arrow[2] = tip - dir * head + side * head * 0.6f;
                _arrow[3] = tip;
                _arrow[4] = tip - dir * head - side * head * 0.6f;
                ApplyLine(vis.VelocityLine, width * 0.85f, VelocityColor, _arrow, 5, 1f);
            }

            // Joint dots
            if (vis.JointsShown != _showJoints)
            {
                vis.JointsShown = _showJoints;
                for (int i = 0; i < vis.JointDots.Length; i++)
                {
                    if (vis.JointDots[i] != null) vis.JointDots[i].gameObject.SetActive(_showJoints);
                }
            }

            if (_showJoints)
            {
                _joints[0] = neckPos; _joints[1] = chestPos; _joints[2] = pelvisPos;
                _joints[3] = lElbow; _joints[4] = rElbow;
                _joints[5] = lKnee; _joints[6] = rKnee;
                _joints[7] = lFoot; _joints[8] = rFoot;

                Vector3 dotScale = Vector3.one * (0.036f * _thickness * scale);
                vis.PropBlock.SetColor(ColorId, accentColor);

                for (int i = 0; i < vis.JointDots.Length; i++)
                {
                    Transform dot = vis.JointDots[i];
                    if (dot == null) continue;
                    dot.SetPositionAndRotation(_joints[i], Quaternion.identity);
                    dot.localScale = dotScale;
                    if (vis.JointRenderers[i] != null) vis.JointRenderers[i].SetPropertyBlock(vis.PropBlock);
                }
            }
        }

        private static void SetVisible(RigBodyVisual vis, bool visible)
        {
            if (vis.Visible == visible) return;
            vis.Visible = visible;
            if (vis.Container != null) vis.Container.SetActive(visible);
        }

        private static Vector3 ComputeFootPos(
            Vector3 hip,
            Vector3 moveDir,
            Vector3 forward,
            float phaseSin,
            float strideAmp,
            float liftAmp,
            float legLength,
            bool grounded,
            float baseGroundY,
            int groundMask,
            float scale,
            float verticalVel)
        {
            Vector3 horizOffset = moveDir * (phaseSin * strideAmp);
            Vector3 foot;

            if (grounded)
            {
                float lift = Mathf.Max(0f, phaseSin) * liftAmp;
                foot = new Vector3(hip.x + horizOffset.x, baseGroundY + lift, hip.z + horizOffset.z);

                // Snap a planted foot to angled floors / branches
                RaycastHit footHit;
                if (lift < 0.02f * scale &&
                    Physics.Raycast(new Vector3(foot.x, hip.y, foot.z), Vector3.down, out footHit, legLength + 0.35f * scale, groundMask, QueryTriggerInteraction.Ignore))
                {
                    foot.y = footHit.point.y + 0.03f * scale;
                }
            }
            else
            {
                // Airborne tuck: knees pull up when rising, extend when falling
                float airTuck = Mathf.Clamp(verticalVel * 0.04f, -0.10f * scale, 0.22f * scale);
                float dangleY = hip.y - (legLength - 0.12f * scale - airTuck) + phaseSin * 0.06f * scale;
                foot = new Vector3(
                    hip.x + horizOffset.x - forward.x * (0.06f * scale),
                    dangleY,
                    hip.z + horizOffset.z - forward.z * (0.06f * scale));
            }

            // Keep the foot within anatomical reach of the hip
            Vector3 delta = foot - hip;
            float maxReach = legLength * 1.04f;
            if (delta.sqrMagnitude > maxReach * maxReach)
                foot = hip + delta.normalized * maxReach;

            return foot;
        }

        private static Vector3 EstimateJointMidpoint(Vector3 root, Vector3 end, Vector3 bendHint, float upperLen, float lowerLen)
        {
            Vector3 toEnd = end - root;
            float rawDist = toEnd.magnitude;
            float dist = Mathf.Clamp(rawDist, 0.02f, (upperLen + lowerLen) * 0.995f);
            Vector3 dir = rawDist > 0.0001f ? toEnd / rawDist : Vector3.down;

            // Law of cosines for the 2-bone bend
            float cosAngle = Mathf.Clamp((upperLen * upperLen + dist * dist - lowerLen * lowerLen) / (2f * upperLen * dist), -1f, 1f);
            float along = upperLen * cosAngle;
            float perp = Mathf.Sqrt(Mathf.Max(0f, upperLen * upperLen - along * along));

            Vector3 orthoHint = bendHint - dir * Vector3.Dot(bendHint, dir);
            if (orthoHint.sqrMagnitude < 0.0001f) orthoHint = Vector3.Cross(dir, Vector3.right);
            if (orthoHint.sqrMagnitude < 0.0001f) orthoHint = Vector3.Cross(dir, Vector3.forward);
            orthoHint.Normalize();

            return root + dir * along + orthoHint * perp;
        }

        private static Vector3 ResolveHandPos(VRRig rig, bool left, bool isLocal, Vector3 fallback)
        {
            if (isLocal && GorillaTagger.Instance != null)
            {
                Transform hand = left ? GorillaTagger.Instance.leftHandTransform : GorillaTagger.Instance.rightHandTransform;
                if (hand != null) return hand.position;
            }

            Transform rigHand = left ? rig.leftHandTransform : rig.rightHandTransform;
            if (rigHand != null) return rigHand.position;

            return fallback;
        }

        private Color ResolveBodyColor(VRRig rig, RigBodyVisual vis)
        {
            switch (_colorMode)
            {
                case 1:
                    if (NonsenseTheme.Active != null)
                    {
                        Color accent = NonsenseTheme.Active.Accent;
                        accent.a = 0.92f;
                        return accent;
                    }
                    return FallbackColor;
                case 2:
                    return Color.HSVToRGB(Mathf.Repeat(Time.time * 0.15f + vis.Hue, 1f), 0.85f, 1f) * new Color(1f, 1f, 1f, 0.92f);
                default:
                    if (rig != null)
                    {
                        Color c = rig.playerColor;
                        if (c.r + c.g + c.b > 0.08f)
                        {
                            c.a = 0.92f;
                            return c;
                        }
                    }
                    return FallbackColor;
            }
        }

        private static void ApplyLine(LineRenderer lr, float width, Color color, Vector3[] points, int count, float endTaper = 0.85f)
        {
            if (lr == null) return;
            if (!lr.enabled) lr.enabled = true;
            if (lr.positionCount != count) lr.positionCount = count;
            lr.startWidth = width;
            lr.endWidth = width * endTaper;
            lr.startColor = color;
            lr.endColor = color;
            lr.SetPositions(points);
        }

        private RigBodyVisual CreateRigVisual(VRRig rig)
        {
            var vis = new RigBodyVisual
            {
                Container = new GameObject("BodyEst_" + (rig != null ? rig.GetInstanceID().ToString() : "Rig")),
                PropBlock = new MaterialPropertyBlock(),
                Hue = rig != null ? Mathf.Repeat(rig.GetInstanceID() * 0.1618f, 1f) : 0f
            };
            vis.Container.transform.SetParent(_root.transform, false);
            Transform parent = vis.Container.transform;

            vis.SpineLine = CreateLine(parent, "Spine", 4, false);
            vis.LeftArmLine = CreateLine(parent, "LeftArm", 4, false);
            vis.RightArmLine = CreateLine(parent, "RightArm", 4, false);
            vis.LeftLegLine = CreateLine(parent, "LeftLeg", 4, false);
            vis.RightLegLine = CreateLine(parent, "RightLeg", 4, false);
            vis.VelocityLine = CreateLine(parent, "Velocity", 5, false);
            vis.HeadRing = CreateLine(parent, "HeadRing", RingSegments, true);
            vis.VelocityLine.enabled = false;
            vis.HeadRing.enabled = false;

            vis.JointDots = new Transform[JointCount];
            vis.JointRenderers = new Renderer[JointCount];
            for (int i = 0; i < JointCount; i++)
            {
                var dot = new GameObject("Joint_" + i);
                dot.transform.SetParent(parent, false);
                var mf = dot.AddComponent<MeshFilter>();
                mf.sharedMesh = _sphereMesh;
                var mr = dot.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _jointMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                dot.SetActive(_showJoints);
                vis.JointDots[i] = dot.transform;
                vis.JointRenderers[i] = mr;
            }
            vis.JointsShown = _showJoints;

            return vis;
        }

        private LineRenderer CreateLine(Transform parent, string name, int count, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = loop;
            lr.positionCount = count;
            lr.numCapVertices = loop ? 0 : 3;
            lr.numCornerVertices = 2;
            lr.alignment = LineAlignment.View;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.lightProbeUsage = LightProbeUsage.Off;
            lr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            lr.sharedMaterial = _lineMat;
            return lr;
        }

        private void EnsureResources()
        {
            if (_root == null)
            {
                _root = new GameObject("NonsenseBodyEstimationRoot");
                if (Plugin.Root != null) _root.transform.SetParent(Plugin.Root.transform, false);
                else Object.DontDestroyOnLoad(_root);
            }

            if (_lineMat == null)
            {
                Shader shader = Shader.Find("Hidden/Internal-Colored");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader == null) shader = Shader.Find("Unlit/Color");
                if (shader == null)
                {
                    _shaderMissing = true;
                    Plugin.Log?.LogWarning("Body Estimation: no usable line shader found.");
                    return;
                }

                _lineMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                _jointMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                ApplyMaterialDepth();
            }

            if (_sphereMesh == null)
            {
                GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                MeshFilter mf = temp.GetComponent<MeshFilter>();
                if (mf != null) _sphereMesh = mf.sharedMesh;
                Object.Destroy(temp);
            }

            _groundMask = ResolveGroundMask();
        }

        private void ApplyMaterialDepth()
        {
            ConfigureMat(_lineMat, _throughWalls);
            ConfigureMat(_jointMat, _throughWalls);
        }

        private static void ConfigureMat(Material mat, bool throughWalls)
        {
            if (mat == null) return;
            mat.renderQueue = throughWalls ? 4010 : 3000;
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)CullMode.Off);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", throughWalls ? 0 : 1);
            if (mat.HasProperty("_ZTest")) mat.SetInt("_ZTest", (int)(throughWalls ? CompareFunction.Always : CompareFunction.LessEqual));
        }

        /// <summary>
        /// Only the layers you can stand on. The old mask included player body
        /// and hand colliders, so feet could plant on a gorilla instead of the floor.
        /// </summary>
        private static int ResolveGroundMask()
        {
            GTPlayer player = GTPlayer.Instance;
            if (player != null && player.locomotionEnabledLayers.value != 0)
                return player.locomotionEnabledLayers.value;
            return Physics.DefaultRaycastLayers & ~LayerMask.GetMask("UI", "Ignore Raycast");
        }

        private static bool IsRigUsable(VRRig rig)
        {
            return rig != null && rig.gameObject.activeInHierarchy;
        }

        private void CleanupAll()
        {
            foreach (var kv in _visuals)
            {
                if (kv.Value != null && kv.Value.Container != null) Object.Destroy(kv.Value.Container);
            }
            _visuals.Clear();
            _stale.Clear();
            _seen.Clear();

            if (_root != null)
            {
                Object.Destroy(_root);
                _root = null;
            }
            if (_lineMat != null)
            {
                Object.Destroy(_lineMat);
                _lineMat = null;
            }
            if (_jointMat != null)
            {
                Object.Destroy(_jointMat);
                _jointMat = null;
            }
        }
    }
}
