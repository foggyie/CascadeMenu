using System.Collections.Generic;
using System.Globalization;
using System.Text;
using CascadeMenu.Menu;
using CascadeMenu.Mods.Core;
using CascadeMenu.Mods.Player;
using CascadeMenu.UI;
using GorillaLocomotion;
using UnityEngine;

namespace CascadeMenu.Mods.Fun
{
    // All of these are local-only: only you see them, nothing is sent to
    // other players, so they are safe in public lobbies.

    // -------------------------------------------------------------------------
    // Speed Lines
    // -------------------------------------------------------------------------

    /// <summary>
    /// Anime speed lines: white streaks rush past the edge of your view when
    /// you move fast, stronger the faster you go. Nothing when standing still.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class SpeedLinesMod : Mod
    {
        private const int Count = 36;

        private static readonly string[] Styles = { "White", "Accent blue", "Rainbow" };

        private float _threshold = 6f;
        private float _intensity = 1f;
        private int _style;

        private GameObject _root;
        private readonly LineRenderer[] _lines = new LineRenderer[Count];
        private readonly float[] _angle = new float[Count];
        private readonly float[] _phase = new float[Count];
        private readonly float[] _speed = new float[Count];
        private float _strength;

        public SpeedLinesMod()
        {
            Name = "Speed Lines";
            isToggle = true;
            AddSetting(ModSetting.Slider("threshold", "Start speed", "How fast you need to go before lines appear",
                2f, 15f, () => _threshold, v => _threshold = v, v => v.ToString("0.0") + " m/s"));
            AddSetting(ModSetting.Slider("intensity", "Intensity", "How bold the lines are",
                0.3f, 2f, () => _intensity, v => _intensity = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Dropdown("style", "Color", "Line color", Styles, () => _style, v => _style = v));
        }

        public override void OnEnable()
        {
            _strength = 0f;
        }

        public override void OnDisable()
        {
            if (_root != null) Object.Destroy(_root);
            _root = null;
        }

        public override void Update()
        {
            Camera camera = ModKit.ViewCamera;
            GTPlayer player = GTPlayer.Instance;
            if (camera == null || player == null || player.playerRigidBody == null) return;
            Ensure(camera);

            float speed = player.playerRigidBody.linearVelocity.magnitude;
            float target = Mathf.Clamp01((speed - _threshold) / (_threshold * 1.5f + 2f));
            _strength = Mathf.Lerp(_strength, target, 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));

            bool show = _strength > 0.02f;
            if (_root.activeSelf != show) _root.SetActive(show);
            if (!show) return;

            float t = Time.unscaledTime;
            for (int i = 0; i < Count; i++)
            {
                // Each streak flies from far ahead toward you along the edge of the view.
                float life = Mathf.Repeat(t * _speed[i] + _phase[i], 1f);
                float radius = 0.55f + 0.25f * Mathf.Sin(_phase[i] * 17f);
                Vector3 dir = new Vector3(Mathf.Cos(_angle[i]) * radius, Mathf.Sin(_angle[i]) * radius * 0.75f, 0f);
                float zFar = Mathf.Lerp(3f, 0.4f, life);
                float length = Mathf.Lerp(0.4f, 1.4f, _strength);
                LineRenderer line = _lines[i];
                line.SetPosition(0, dir * (1f + zFar * 0.15f) + Vector3.forward * zFar);
                line.SetPosition(1, dir * (1f + (zFar - length) * 0.15f) + Vector3.forward * Mathf.Max(0.2f, zFar - length));

                float fade = Mathf.Sin(life * Mathf.PI);
                Color c = _style == 1 ? new Color(0.55f, 0.85f, 1f) : _style == 2 ? ModKit.Hsv(Mathf.Repeat(i * 0.07f + t * 0.2f, 1f)) : Color.white;
                c.a = Mathf.Clamp01(0.55f * fade * _strength * _intensity);
                line.startColor = c;
                c.a *= 0.1f;
                line.endColor = c;
                line.startWidth = 0.012f * _intensity;
                line.endWidth = 0.002f;
            }
        }

        private void Ensure(Camera camera)
        {
            if (_root != null && _root.transform.parent == camera.transform) return;
            if (_root != null) Object.Destroy(_root);
            _root = new GameObject("CascadeSpeedLines");
            _root.transform.SetParent(camera.transform, false);
            Material shared = ModKit.UnlitMaterial(Color.white);
            for (int i = 0; i < Count; i++)
            {
                LineRenderer line = ModKit.Line("Streak", _root.transform, 300, 0.01f);
                if (line.sharedMaterial != null) Object.Destroy(line.sharedMaterial);
                line.sharedMaterial = shared;
                line.useWorldSpace = false;
                line.positionCount = 2;
                line.numCapVertices = 0;
                _lines[i] = line;
                _angle[i] = Random.Range(0f, Mathf.PI * 2f);
                _phase[i] = Random.value;
                _speed[i] = Random.Range(1.4f, 2.6f);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Starfield
    // -------------------------------------------------------------------------

    /// <summary>
    /// A twinkling star sky around you, with the odd shooting star. Hidden
    /// behind walls and mountains, so it only shows where you can see sky.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class StarfieldMod : Mod
    {
        private const int Count = 420;
        private const float Radius = 90f;

        private BillboardCloud _cloud;
        private readonly Vector3[] _dirs = new Vector3[Count];
        private readonly float[] _size = new float[Count];
        private readonly Color[] _tint = new Color[Count];
        private LineRenderer _shooter;
        private float _nextShooter;
        private float _shooterStart = -10f;
        private Vector3 _shootFrom, _shootTo;
        private float _brightness = 1f;
        private bool _shooting = true;

        public StarfieldMod()
        {
            Name = "Starfield";
            isToggle = true;
            AddSetting(ModSetting.Slider("bright", "Brightness", "How bright the stars are",
                0.2f, 1.5f, () => _brightness, v => _brightness = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Toggle("shoot", "Shooting stars", "A shooting star now and then",
                () => _shooting, v => _shooting = v));
        }

        public override void OnEnable()
        {
            _cloud = new BillboardCloud("CascadeStarfield", Count, true);
            if (Plugin.Root != null) _cloud.Root.transform.SetParent(Plugin.Root.transform, false);
            for (int i = 0; i < Count; i++)
            {
                Vector3 d = Random.onUnitSphere;
                d.y = Mathf.Abs(d.y) * 0.95f + 0.05f; // upper sky only
                _dirs[i] = d.normalized;
                _size[i] = Random.Range(0.25f, 0.85f) * (Random.value < 0.08f ? 2f : 1f);
                float warm = Random.value;
                _tint[i] = warm < 0.15f ? new Color(1f, 0.85f, 0.7f) : warm < 0.3f ? new Color(0.75f, 0.85f, 1f) : Color.white;
            }
            _nextShooter = Time.unscaledTime + 4f;
        }

        public override void OnDisable()
        {
            if (_cloud != null) _cloud.Destroy();
            _cloud = null;
            if (_shooter != null) Object.Destroy(_shooter.gameObject);
            _shooter = null;
        }

        public override void Update()
        {
            if (_cloud == null) return;
            Vector3 center = ModKit.HeadPosition;
            float t = Time.unscaledTime;

            _cloud.Begin();
            for (int i = 0; i < Count; i++)
            {
                float twinkle = 0.6f + 0.4f * Mathf.Sin(t * (1.3f + (i % 7) * 0.4f) + i * 2.1f);
                Color c = _tint[i];
                c.a = Mathf.Clamp01(twinkle * _brightness);
                _cloud.Add(center + _dirs[i] * Radius, _size[i], c);
            }
            _cloud.End(ModKit.ViewCamera);

            UpdateShooter(center, t);
        }

        private void UpdateShooter(Vector3 center, float t)
        {
            if (_shooting && t >= _nextShooter)
            {
                _nextShooter = t + Random.Range(5f, 14f);
                _shooterStart = t;
                Vector3 a = Random.onUnitSphere;
                a.y = Mathf.Abs(a.y) * 0.5f + 0.4f;
                Vector3 side = Vector3.Cross(a, Vector3.up).normalized;
                _shootFrom = a.normalized * (Radius * 0.9f);
                _shootTo = _shootFrom + (side - Vector3.up * 0.4f).normalized * 30f;
                if (_shooter == null)
                {
                    _shooter = ModKit.Line("CascadeShootingStar", Plugin.Root != null ? Plugin.Root.transform : null, 241, 0.25f);
                    _shooter.positionCount = 2;
                }
            }
            if (_shooter == null) return;

            float age = t - _shooterStart;
            bool live = age >= 0f && age < 0.9f;
            _shooter.enabled = live;
            if (!live) return;
            float head = Mathf.Clamp01(age / 0.7f);
            float tail = Mathf.Clamp01((age - 0.25f) / 0.65f);
            _shooter.SetPosition(0, center + Vector3.Lerp(_shootFrom, _shootTo, head));
            _shooter.SetPosition(1, center + Vector3.Lerp(_shootFrom, _shootTo, tail));
            Color c = new Color(1f, 1f, 1f, 0.9f * _brightness * (1f - age / 0.9f));
            _shooter.startColor = c;
            c.a = 0f;
            _shooter.endColor = c;
        }
    }

    // -------------------------------------------------------------------------
    // Tap Ripples
    // -------------------------------------------------------------------------

    /// <summary>
    /// Every time your hand slaps a surface, a glowing ring ripples out from
    /// the spot, sized by how hard you hit it. Great for seeing your runs.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class TapRipplesMod : Mod
    {
        private const int Points = 40;
        private const int Pool = 16;

        private static readonly string[] Styles = { "Cyan", "Hand colors (L pink / R blue)", "Rainbow", "Speed heat" };

        private sealed class Ripple
        {
            public LineRenderer Line;
            public Vector3 Point;
            public Vector3 Normal;
            public float Born = -10f;
            public float Size;
            public Color Color;
        }

        private readonly Ripple[] _ripples = new Ripple[Pool];
        private int _next;
        private GameObject _root;
        private Material _material;
        private bool _wasLeft, _wasRight;
        private Vector3 _lastLeft, _lastRight;
        private float _life = 0.8f;
        private float _scale = 1f;
        private int _style;

        public TapRipplesMod()
        {
            Name = "Tap Ripples";
            isToggle = true;
            AddSetting(ModSetting.Dropdown("style", "Color", "Ripple color", Styles, () => _style, v => _style = v));
            AddSetting(ModSetting.Slider("size", "Size", "How big the ripples get",
                0.4f, 3f, () => _scale, v => _scale = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Slider("life", "Duration", "How long each ripple lasts",
                0.3f, 2f, () => _life, v => _life = v, v => v.ToString("0.0") + " s"));
        }

        public override void OnDisable()
        {
            if (_root != null) Object.Destroy(_root);
            if (_material != null) Object.Destroy(_material);
            _root = null;
            _material = null;
            for (int i = 0; i < Pool; i++) _ripples[i] = null;
        }

        public override void Update()
        {
            GorillaTagger tagger = GorillaTagger.Instance;
            GTPlayer player = GTPlayer.Instance;
            if (tagger == null || player == null) return;
            Ensure();

            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Check(true, tagger.leftHandTransform, player, ref _wasLeft, ref _lastLeft, dt);
            Check(false, tagger.rightHandTransform, player, ref _wasRight, ref _lastRight, dt);
            Animate();
        }

        private void Check(bool left, Transform hand, GTPlayer player, ref bool was, ref Vector3 last, float dt)
        {
            if (hand == null) return;
            Vector3 pos = hand.position;
            float handSpeed = (pos - last).magnitude / dt;
            last = pos;

            bool touching;
            try { touching = player.IsHandTouching(left); }
            catch { touching = false; }

            if (touching && !was) Spawn(left, pos, handSpeed, player);
            was = touching;
        }

        private void Spawn(bool left, Vector3 handPos, float handSpeed, GTPlayer player)
        {
            // Find the surface just past the hand so the ring lies flat on it.
            Vector3 point = handPos;
            Vector3 normal = Vector3.up;
            Vector3 head = ModKit.HeadPosition;
            Vector3 toHand = handPos - head;
            int mask;
            try { mask = player.locomotionEnabledLayers.value; }
            catch { mask = Physics.DefaultRaycastLayers; }
            RaycastHit hit;
            if (toHand.sqrMagnitude > 0.0001f &&
                Physics.Raycast(head, toHand.normalized, out hit, toHand.magnitude + 0.25f, mask, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                normal = hit.normal;
            }
            else if (Physics.Raycast(handPos + Vector3.up * 0.15f, Vector3.down, out hit, 0.4f, mask, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                normal = hit.normal;
            }

            Ripple r = _ripples[_next];
            _next = (_next + 1) % Pool;
            r.Point = point + normal * 0.01f;
            r.Normal = normal;
            r.Born = Time.time;
            r.Size = Mathf.Lerp(0.25f, 1.1f, Mathf.Clamp01(handSpeed / 6f)) * _scale;
            switch (_style)
            {
                case 1: r.Color = left ? new Color(1f, 0.45f, 0.75f) : new Color(0.4f, 0.7f, 1f); break;
                case 2: r.Color = ModKit.Hsv(Mathf.Repeat(Time.time * 0.3f, 1f)); break;
                case 3: r.Color = Color.Lerp(new Color(0.3f, 0.9f, 1f), new Color(1f, 0.35f, 0.2f), Mathf.Clamp01(handSpeed / 6f)); break;
                default: r.Color = new Color(0.35f, 0.95f, 1f); break;
            }
        }

        private void Animate()
        {
            float now = Time.time;
            for (int i = 0; i < Pool; i++)
            {
                Ripple r = _ripples[i];
                float age = (now - r.Born) / Mathf.Max(0.1f, _life);
                if (age < 0f || age > 1f)
                {
                    if (r.Line.enabled) r.Line.enabled = false;
                    continue;
                }
                r.Line.enabled = true;
                float ease = 1f - (1f - age) * (1f - age);
                float radius = r.Size * ease;
                Vector3 a = Vector3.Cross(r.Normal, Mathf.Abs(r.Normal.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
                Vector3 b = Vector3.Cross(r.Normal, a);
                for (int p = 0; p < Points; p++)
                {
                    float ang = p * Mathf.PI * 2f / Points;
                    r.Line.SetPosition(p, r.Point + (a * Mathf.Cos(ang) + b * Mathf.Sin(ang)) * radius);
                }
                Color c = r.Color;
                c.a = 0.9f * (1f - age);
                r.Line.startColor = c;
                r.Line.endColor = c;
                r.Line.startWidth = r.Line.endWidth = Mathf.Lerp(0.035f, 0.008f, age);
            }
        }

        private void Ensure()
        {
            if (_root != null) return;
            _root = new GameObject("CascadeTapRipples");
            if (Plugin.Root != null) _root.transform.SetParent(Plugin.Root.transform, false);
            _material = ModKit.UnlitMaterial(Color.white);
            for (int i = 0; i < Pool; i++)
            {
                LineRenderer line = ModKit.Line("Ripple", _root.transform, 60, 0.02f, true);
                if (line.sharedMaterial != null) Object.Destroy(line.sharedMaterial);
                line.sharedMaterial = _material;
                line.positionCount = Points;
                line.alignment = LineAlignment.TransformZ;
                line.enabled = false;
                _ripples[i] = new Ripple { Line = line };
            }
        }
    }

    // -------------------------------------------------------------------------
    // Bubble Blower
    // -------------------------------------------------------------------------

    /// <summary>
    /// Blow soap bubbles from your hand. They float up, wobble, shimmer with
    /// rainbow colors and pop after a while. Hold the bind (or leave Auto on).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Fun")]
    public sealed class BubbleBlowerMod : Mod
    {
        private const int Max = 90;

        private struct Bubble
        {
            public Vector3 Position;
            public Vector3 Velocity;
            public float Born;
            public float Life;
            public float Size;
            public float Seed;
        }

        private static readonly string[] Hands = { "Right hand", "Left hand", "Both hands" };

        private readonly VrBindSetting _bind;
        private readonly List<Bubble> _bubbles = new List<Bubble>(Max);
        private BillboardCloud _cloud;
        private bool _auto = true;
        private float _rate = 6f;
        private int _hand;
        private float _spawnCarry;

        public BubbleBlowerMod()
        {
            Name = "Bubble Blower";
            isToggle = true;
            _bind = new VrBindSetting(this, VrButton.RightGrip);
            _bind.AddTo(s => AddSetting(s), "Blow button");
            AddSetting(ModSetting.Toggle("auto", "Auto blow", "Blow a gentle stream without pressing anything",
                () => _auto, v => _auto = v));
            AddSetting(ModSetting.Dropdown("hand", "From", "Which hand the bubbles come from", Hands, () => _hand, v => _hand = v));
            AddSetting(ModSetting.Slider("rate", "Bubbles per second", "How many bubbles while blowing",
                1f, 25f, () => _rate, v => _rate = v, v => v.ToString("0")));
        }

        public override void OnEnable()
        {
            _cloud = new BillboardCloud("CascadeBubbles", Max, true);
            if (Plugin.Root != null) _cloud.Root.transform.SetParent(Plugin.Root.transform, false);
            _bubbles.Clear();
        }

        public override void OnDisable()
        {
            if (_cloud != null) _cloud.Destroy();
            _cloud = null;
            _bubbles.Clear();
        }

        public override void Update()
        {
            if (_cloud == null) return;
            float dt = Time.deltaTime;
            float now = Time.time;

            bool blowing = _bind.Held();
            float rate = blowing ? _rate * 2f : _auto ? _rate * 0.4f : 0f;
            _spawnCarry += rate * dt;
            while (_spawnCarry >= 1f)
            {
                _spawnCarry -= 1f;
                Spawn(now);
            }

            _cloud.Begin();
            for (int i = _bubbles.Count - 1; i >= 0; i--)
            {
                Bubble b = _bubbles[i];
                float age = now - b.Born;
                if (age > b.Life)
                {
                    _bubbles.RemoveAt(i);
                    continue;
                }
                b.Velocity += new Vector3(Mathf.Sin(now * 1.7f + b.Seed) * 0.25f, 0.18f, Mathf.Cos(now * 1.3f + b.Seed) * 0.25f) * dt;
                b.Velocity *= 1f - 0.9f * dt;
                b.Position += b.Velocity * dt;
                _bubbles[i] = b;

                float popIn = Mathf.Clamp01(age * 5f);
                float popOut = age > b.Life - 0.12f ? 1f + (age - (b.Life - 0.12f)) * 4f : 1f;
                float wobble = 1f + 0.06f * Mathf.Sin(now * 9f + b.Seed);
                Color rim = ModKit.Hsv(Mathf.Repeat(b.Seed * 0.1f + now * 0.15f, 1f), 0.45f, 1f, 0.32f * popIn);
                if (age > b.Life - 0.12f) rim.a *= 0.4f;
                _cloud.Add(b.Position, b.Size * popIn * popOut * wobble, rim);
                _cloud.Add(b.Position + new Vector3(-0.3f, 0.3f, 0f) * b.Size * 0.35f, b.Size * 0.18f * popIn, new Color(1f, 1f, 1f, 0.55f * popIn));
            }
            _cloud.End(ModKit.ViewCamera);
        }

        private void Spawn(float now)
        {
            if (_bubbles.Count >= Max) _bubbles.RemoveAt(0);
            GorillaTagger tagger = GorillaTagger.Instance;
            if (tagger == null) return;
            bool left = _hand == 1 || (_hand == 2 && Random.value < 0.5f);
            Transform hand = left ? tagger.leftHandTransform : tagger.rightHandTransform;
            if (hand == null) return;
            _bubbles.Add(new Bubble
            {
                Position = hand.position + hand.forward * 0.08f,
                Velocity = hand.forward * Random.Range(0.4f, 1.1f) + Random.insideUnitSphere * 0.25f + Vector3.up * 0.2f,
                Born = now,
                Life = Random.Range(2.5f, 5.5f),
                Size = Random.Range(0.05f, 0.14f),
                Seed = Random.Range(0f, 100f)
            });
        }
    }

    // -------------------------------------------------------------------------
    // Buddy (pet)
    // -------------------------------------------------------------------------

    /// <summary>
    /// A little glowing buddy that floats over your shoulder, bobs along,
    /// looks at whoever is closest and does a happy spin when you jump.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Fun")]
    public sealed class BuddyPetMod : Mod
    {
        private static readonly string[] Colors = { "Mint", "Sunny", "Bubblegum", "Sky", "Rainbow" };
        private static readonly Color[] Palette =
        {
            new Color(0.45f, 1f, 0.75f), new Color(1f, 0.85f, 0.35f), new Color(1f, 0.5f, 0.8f), new Color(0.45f, 0.75f, 1f), Color.white
        };

        private GameObject _root;
        private Transform _body, _eyeL, _eyeR;
        private Renderer _bodyRenderer;
        private Vector3 _velocity;
        private float _spin;
        private bool _wasGrounded = true;
        private int _color;
        private float _size = 1f;
        private bool _leftSide;

        public BuddyPetMod()
        {
            Name = "Buddy";
            isToggle = true;
            AddSetting(ModSetting.Dropdown("color", "Color", "Your buddy's color", Colors, () => _color, v => _color = v));
            AddSetting(ModSetting.Slider("size", "Size", "How big your buddy is",
                0.5f, 2.5f, () => _size, v => _size = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Toggle("left", "Left shoulder", "Float over your left shoulder instead of the right",
                () => _leftSide, v => _leftSide = v));
        }

        public override void OnDisable()
        {
            if (_root != null) Object.Destroy(_root);
            _root = null;
        }

        public override void Update()
        {
            Transform head = ModKit.Head;
            if (head == null) return;
            Ensure(head.position);

            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            float t = Time.time;

            // Spring toward a spot beside and above your head.
            Vector3 flatRight = Vector3.ProjectOnPlane(head.right, Vector3.up).normalized;
            Vector3 flatFwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            Vector3 target = head.position + flatRight * (_leftSide ? -0.45f : 0.45f) * _size + Vector3.up * (0.25f + 0.05f * Mathf.Sin(t * 2.2f)) + flatFwd * 0.15f;
            Vector3 toTarget = target - _root.transform.position;
            if (toTarget.sqrMagnitude > 25f) _root.transform.position = target; // teleported: catch up instantly
            _velocity += toTarget * 40f * dt;
            _velocity *= Mathf.Exp(-7f * dt);
            _root.transform.position += _velocity * dt;

            // Jump = happy spin.
            GTPlayer player = GTPlayer.Instance;
            if (player != null)
            {
                bool grounded = player.BodyOnGround || player.IsGroundedHand;
                if (_wasGrounded && !grounded) _spin = 1f;
                _wasGrounded = grounded;
            }
            _spin = Mathf.Max(0f, _spin - dt * 1.6f);

            // Look at the nearest player (or you).
            Vector3 look = head.position;
            float best = 6f * 6f;
            List<VRRig> rigs = PlayerActions.GetRemoteRigs();
            if (rigs != null)
            {
                for (int i = 0; i < rigs.Count; i++)
                {
                    if (rigs[i] == null) continue;
                    float d = (rigs[i].transform.position - _root.transform.position).sqrMagnitude;
                    if (d < best)
                    {
                        best = d;
                        look = rigs[i].headConstraint != null ? rigs[i].headConstraint.position : rigs[i].transform.position;
                    }
                }
            }
            Vector3 dir = look - _root.transform.position;
            if (dir.sqrMagnitude > 0.0001f)
            {
                Quaternion face = Quaternion.LookRotation(dir.normalized, Vector3.up);
                _root.transform.rotation = Quaternion.Slerp(_root.transform.rotation, face, 1f - Mathf.Exp(-6f * dt));
            }
            float spinAngle = (1f - _spin) * 360f * (_spin > 0f ? 1f : 0f);
            _body.localRotation = Quaternion.Euler(0f, spinAngle, 0f);

            // Squash and stretch with the bob, blink now and then.
            float squash = 1f + 0.06f * Mathf.Sin(t * 4.4f);
            float s = 0.12f * _size;
            _body.localScale = new Vector3(s / Mathf.Sqrt(squash), s * squash, s / Mathf.Sqrt(squash));
            bool blink = Mathf.Repeat(t, 3.7f) < 0.12f;
            Vector3 eye = blink ? new Vector3(0.22f, 0.04f, 0.1f) : new Vector3(0.2f, 0.26f, 0.1f);
            _eyeL.localScale = eye;
            _eyeR.localScale = eye;

            Color c = _color >= Palette.Length - 1 ? ModKit.Hsv(Mathf.Repeat(t * 0.12f, 1f), 0.6f, 1f) : Palette[_color];
            if (_bodyRenderer != null) _bodyRenderer.sharedMaterial.color = c;
        }

        private void Ensure(Vector3 near)
        {
            if (_root != null) return;
            _root = new GameObject("CascadeBuddy");
            if (Plugin.Root != null) _root.transform.SetParent(Plugin.Root.transform, true);
            _root.transform.position = near + Vector3.up * 0.3f;

            _body = ModKit.Primitive("Body", PrimitiveType.Sphere, _root.transform, Vector3.one * 0.12f).transform;
            _bodyRenderer = _body.GetComponent<Renderer>();
            _eyeL = ModKit.Primitive("EyeL", PrimitiveType.Sphere, _body, new Vector3(0.2f, 0.26f, 0.1f)).transform;
            _eyeR = ModKit.Primitive("EyeR", PrimitiveType.Sphere, _body, new Vector3(0.2f, 0.26f, 0.1f)).transform;
            _eyeL.localPosition = new Vector3(-0.18f, 0.1f, 0.45f);
            _eyeR.localPosition = new Vector3(0.18f, 0.1f, 0.45f);
            ModKit.Paint(_eyeL.gameObject, new Color(0.08f, 0.08f, 0.12f));
            ModKit.Paint(_eyeR.gameObject, new Color(0.08f, 0.08f, 0.12f));
        }
    }
}

namespace CascadeMenu.Mods.Overlays
{
    /// <summary>
    /// Nearby Players: the closest players with their distance and an arrow
    /// pointing toward them from where you are looking. Looks great as an
    /// ImGui HUD (Settings → Dear ImGui → Overlays → ImGui HUDs).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Overlays")]
    public sealed class NearbyPlayersOverlay : OverlayMod
    {
        private static readonly string[] Arrows = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" };

        private readonly List<KeyValuePair<float, VRRig>> _sorted = new List<KeyValuePair<float, VRRig>>();
        private readonly StringBuilder _text = new StringBuilder(256);
        private int _rows = 5;

        public NearbyPlayersOverlay()
        {
            Name = "Nearby Players";
            DefaultAnchor = HudAnchor.MidRight;
            DefaultSlot = 0;
            Design = HudDesign.WindowCard;
            AccentColor = new Color(0.55f, 0.9f, 0.6f, 1f);
            BadgeIcon = CascadeIcon.Person;
            CardWidth = 300f;
            CardHeight = 150f;
            FontSize = 16f;
            RefreshInterval = 0.2f;
            AddSetting(ModSetting.Stepper("rows", "Players shown", "How many of the closest players to list",
                1, 10, () => _rows, v => _rows = v));
        }

        public override void Update() { }

        protected override string Build()
        {
            Transform head = ModKit.Head;
            List<VRRig> rigs = PlayerActions.GetRemoteRigs();
            if (head == null || rigs == null || rigs.Count == 0) return "<color=#8E9BAE>Nobody nearby</color>";

            _sorted.Clear();
            for (int i = 0; i < rigs.Count; i++)
            {
                VRRig rig = rigs[i];
                if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                _sorted.Add(new KeyValuePair<float, VRRig>(Vector3.Distance(head.position, rig.transform.position), rig));
            }
            if (_sorted.Count == 0) return "<color=#8E9BAE>Nobody nearby</color>";
            _sorted.Sort((a, b) => a.Key.CompareTo(b.Key));

            _text.Length = 0;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            int shown = Mathf.Min(_rows, _sorted.Count);
            for (int i = 0; i < shown; i++)
            {
                VRRig rig = _sorted[i].Value;
                Vector3 to = Vector3.ProjectOnPlane(rig.transform.position - head.position, Vector3.up);
                float angle = Vector3.SignedAngle(fwd, to, Vector3.up);
                int slot = Mathf.RoundToInt(Mathf.Repeat(angle, 360f) / 45f) % 8;
                string name = rig.Creator != null ? PlayerActions.SafeName(rig.Creator) : "Player";
                if (name.Length > 14) name = name.Substring(0, 14);
                float d = _sorted[i].Key;
                string col = d < 3f ? "#FF7A6B" : d < 10f ? "#FFD36B" : "#8BE39A";
                if (i > 0) _text.Append('\n');
                _text.Append("<color=").Append(col).Append("><b>").Append(Arrows[slot]).Append(' ')
                     .Append(d.ToString("0.0", CultureInfo.InvariantCulture)).Append(" m</b></color>  ").Append(name);
            }
            if (_sorted.Count > shown) _text.Append("\n<color=#8E9BAE>+").Append(_sorted.Count - shown).Append(" more</color>");
            return _text.ToString();
        }
    }
}
