using System;
using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.Rendering;

namespace NonsenseMenu.Mods.Visual.World
{
    /// <summary>
    /// Procedural lightning: a ray from the sky finds where the bolt actually
    /// lands, the main channel is built by midpoint displacement, branches fork
    /// off it, sparks burst from the impact point and bounce off the world, the
    /// screen flashes, and thunder arrives after the speed-of-sound delay.
    /// </summary>
    internal sealed class WorldLightning
    {
        private const float SpeedOfSound = 343f;
        private const float BoltLife = 0.55f;

        private sealed class Bolt
        {
            public readonly List<LineRenderer> Lines = new List<LineRenderer>();
            public float Born;
            public float Width;
        }

        private sealed class PendingThunder
        {
            public float At;
            public Vector3 Position;
            public float Distance;
        }

        private GameObject _root;
        private Material _boltMat;
        private Material _sparkMat;
        private ParticleSystem _sparks;
        private readonly List<LineRenderer> _pool = new List<LineRenderer>();
        private readonly List<Bolt> _bolts = new List<Bolt>();
        private readonly List<PendingThunder> _thunder = new List<PendingThunder>();
        private readonly List<AudioSource> _voices = new List<AudioSource>();
        private readonly List<Vector3> _points = new List<Vector3>(128);
        private readonly System.Random _random = new System.Random();

        private GameObject _flashQuad;
        private Material _flashMat;

        private float _nextStrike = -1f;
        private float _flash;          // 0..1 envelope
        private bool _strikeRequested;

        /// <summary>Current flash level (drives the exposure spike).</summary>
        internal float Flash
        {
            get { return _flash; }
        }

        internal int Strikes { get; private set; }

        internal void RequestStrike()
        {
            _strikeRequested = true;
        }

        internal void Update(WorldFxSettings s, bool active)
        {
            bool enabled = active && (s.LightningEnabled || _strikeRequested || _bolts.Count > 0 || _thunder.Count > 0);
            if (!enabled)
            {
                if (_root != null) Destroy();
                return;
            }

            if (_root == null) Build();
            if (_root == null) return;

            float now = Time.time;
            if (s.LightningEnabled)
            {
                if (_nextStrike < 0f) _nextStrike = now + Jitter(s.LightningInterval) * 0.5f;
                if (now >= _nextStrike)
                {
                    _nextStrike = now + Jitter(s.LightningInterval);
                    Strike(s);
                }
            }
            else
            {
                _nextStrike = -1f;
            }

            if (_strikeRequested)
            {
                _strikeRequested = false;
                Strike(s);
            }

            AnimateBolts(s, now);
            UpdateThunder(s, now);
            UpdateFlash(s);
        }

        internal void Destroy()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            if (_boltMat != null) UnityEngine.Object.Destroy(_boltMat);
            if (_sparkMat != null) UnityEngine.Object.Destroy(_sparkMat);
            if (_flashMat != null) UnityEngine.Object.Destroy(_flashMat);
            if (_flashQuad != null) UnityEngine.Object.Destroy(_flashQuad);
            _root = null;
            _boltMat = null;
            _sparkMat = null;
            _flashMat = null;
            _flashQuad = null;
            _sparks = null;
            _pool.Clear();
            _bolts.Clear();
            _thunder.Clear();
            _voices.Clear();
            _flash = 0f;
            _nextStrike = -1f;
        }

        private float Jitter(float interval)
        {
            return Mathf.Max(0.6f, interval) * (0.5f + (float)_random.NextDouble());
        }

        private float Rand(float min, float max)
        {
            return min + (float)_random.NextDouble() * (max - min);
        }

        private void Build()
        {
            try
            {
                _root = new GameObject("NonsenseWorldLightning");
                if (Plugin.Root != null) _root.transform.SetParent(Plugin.Root.transform, false);

                _boltMat = ModKit.UnlitMaterial(Color.white);
                _boltMat.renderQueue = 3100;

                var sparkObject = new GameObject("Sparks");
                sparkObject.transform.SetParent(_root.transform, false);
                _sparks = sparkObject.AddComponent<ParticleSystem>();
                _sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = _sparks.main;
                main.loop = false;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.3f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 9f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
                main.gravityModifier = 1.2f;
                main.maxParticles = 600;
                var emission = _sparks.emission;
                emission.rateOverTime = 0f;
                var shape = _sparks.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.15f;
                var collision = _sparks.collision;
                collision.enabled = true;
                collision.type = ParticleSystemCollisionType.World;
                collision.mode = ParticleSystemCollisionMode.Collision3D;
                collision.quality = ParticleSystemCollisionQuality.Medium;
                collision.collidesWith = Layers();
                collision.bounce = 0.45f;
                collision.dampen = 0.25f;
                collision.lifetimeLoss = 0.15f;
                var fade = _sparks.colorOverLifetime;
                fade.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
                fade.color = gradient;

                _sparkMat = ModKit.UnlitMaterial(Color.white, ModKit.SoftCircleTexture());
                _sparkMat.renderQueue = 3100;
                var renderer = sparkObject.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = _sparkMat;
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.03f;
                renderer.lengthScale = 1.5f;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("World FX: lightning setup failed: " + exception.Message);
                Destroy();
            }
        }

        private static int Layers()
        {
            return WorldWeather.CollisionLayers();
        }

        // -----------------------------------------------------------------
        // Strike
        // -----------------------------------------------------------------

        private void Strike(WorldFxSettings s)
        {
            Transform head = ModKit.Head;
            if (head == null) return;

            Vector3 center = head.position;
            float angle = Rand(0f, Mathf.PI * 2f);
            float distance = Rand(s.LightningDistance * 0.35f, s.LightningDistance);
            Vector3 flat = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
            Vector3 top = center + flat + Vector3.up * s.LightningHeight;

            // Raycast down to find what the bolt actually hits.
            Vector3 ground;
            bool hit;
            RaycastHit info;
            if (Physics.Raycast(top, Vector3.down, out info, s.LightningHeight + 300f, Layers(), QueryTriggerInteraction.Ignore))
            {
                ground = info.point;
                hit = true;
            }
            else
            {
                ground = new Vector3(top.x, center.y - 3f, top.z);
                hit = false;
            }

            var bolt = new Bolt { Born = Time.time, Width = Mathf.Max(0.02f, s.BoltThickness) };
            float length = Vector3.Distance(top, ground);
            float roughness = Mathf.Clamp01(s.Jaggedness);

            // Main channel.
            BuildChannel(top, ground, length * Mathf.Lerp(0.04f, 0.16f, roughness), 7);
            bolt.Lines.Add(Draw(bolt.Width, s.BoltColor));

            // Branches fork from points on the main channel and fall away from it.
            var main = new List<Vector3>(_points);
            int branches = Mathf.Clamp(s.Branches, 0, 16);
            for (int b = 0; b < branches && main.Count > 4; b++)
            {
                int index = _random.Next(1, Mathf.Max(2, main.Count * 3 / 4));
                Vector3 from = main[index];
                float remaining = Mathf.Max(4f, from.y - ground.y);
                Vector3 direction = (Vector3.down * Rand(0.6f, 1.2f) +
                                     new Vector3(Rand(-1f, 1f), 0f, Rand(-1f, 1f)).normalized * Rand(0.4f, 1.1f)).normalized;
                Vector3 to = from + direction * remaining * Rand(0.18f, 0.45f);
                BuildChannel(from, to, Vector3.Distance(from, to) * Mathf.Lerp(0.05f, 0.2f, roughness), 5);
                bolt.Lines.Add(Draw(bolt.Width * Rand(0.35f, 0.6f), s.BoltColor));
            }

            _bolts.Add(bolt);
            Strikes++;

            // Flash scales with how close the strike is.
            float closeness = Mathf.Clamp01(1f - distance / Mathf.Max(10f, s.LightningDistance * 1.25f));
            _flash = Mathf.Max(_flash, Mathf.Clamp01(0.45f + closeness * 0.55f));

            if (s.Sparks && hit && _sparks != null)
            {
                _sparks.transform.position = ground + Vector3.up * 0.2f;
                var sparkMain = _sparks.main;
                sparkMain.startColor = Color.Lerp(s.BoltColor, Color.white, 0.4f);
                _sparks.Emit(Mathf.Clamp(s.SparkCount, 0, 200));
            }

            if (s.ThunderSound)
            {
                float travel = Vector3.Distance(center, ground);
                _thunder.Add(new PendingThunder
                {
                    // Real delay, compressed a little so far strikes still feel connected.
                    At = Time.time + Mathf.Min(travel / SpeedOfSound, 3.5f) + 0.05f,
                    Position = ground,
                    Distance = travel
                });
            }
        }

        /// <summary>Midpoint displacement from a to b into <see cref="_points"/>.</summary>
        private void BuildChannel(Vector3 a, Vector3 b, float displacement, int depth)
        {
            _points.Clear();
            _points.Add(a);
            _points.Add(b);

            Vector3 axis = (b - a).normalized;
            Vector3 side = Vector3.Cross(axis, Vector3.up);
            if (side.sqrMagnitude < 0.001f) side = Vector3.right;
            side.Normalize();
            Vector3 side2 = Vector3.Cross(axis, side).normalized;

            float offset = displacement;
            for (int level = 0; level < depth; level++)
            {
                for (int i = _points.Count - 1; i > 0; i--)
                {
                    Vector3 mid = (_points[i] + _points[i - 1]) * 0.5f;
                    mid += side * Rand(-offset, offset) + side2 * Rand(-offset, offset);
                    _points.Insert(i, mid);
                }
                offset *= 0.55f;
                if (_points.Count > 120) break;
            }
        }

        private LineRenderer Draw(float width, Color color)
        {
            LineRenderer line = Rent();
            line.positionCount = _points.Count;
            for (int i = 0; i < _points.Count; i++) line.SetPosition(i, _points[i]);

            var curve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.85f, 0.7f), new Keyframe(1f, 0.25f));
            line.widthCurve = curve;
            line.widthMultiplier = width;
            // Bright core: push the color past 1 so bloom picks it up.
            Color hot = Color.Lerp(color, Color.white, 0.35f);
            line.startColor = hot;
            line.endColor = hot;
            line.enabled = true;
            return line;
        }

        private LineRenderer Rent()
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                if (_pool[i] != null && !_pool[i].enabled) return _pool[i];
            }

            LineRenderer line = ModKit.Line("Bolt", _root.transform, 10, 0.3f);
            line.sharedMaterial = _boltMat;
            line.numCapVertices = 2;
            line.numCornerVertices = 0;
            line.enabled = false;
            _pool.Add(line);
            return line;
        }

        private void AnimateBolts(WorldFxSettings s, float now)
        {
            for (int b = _bolts.Count - 1; b >= 0; b--)
            {
                Bolt bolt = _bolts[b];
                float age = now - bolt.Born;
                if (age >= BoltLife)
                {
                    for (int i = 0; i < bolt.Lines.Count; i++) if (bolt.Lines[i] != null) bolt.Lines[i].enabled = false;
                    _bolts.RemoveAt(b);
                    continue;
                }

                // Real strikes flicker: a few return strokes, then fade out.
                float t = age / BoltLife;
                bool on = t < 0.12f || (t > 0.2f && t < 0.3f) || (t > 0.42f && t < 0.5f) || t > 0.6f;
                float alpha = on ? (t > 0.6f ? 1f - (t - 0.6f) / 0.4f : 1f) : 0.15f;

                for (int i = 0; i < bolt.Lines.Count; i++)
                {
                    LineRenderer line = bolt.Lines[i];
                    if (line == null) continue;
                    Color c = line.startColor;
                    c.a = alpha;
                    line.startColor = c;
                    line.endColor = c;
                }

                if (on && t < 0.5f) _flash = Mathf.Max(_flash, 0.35f * (1f - t));
            }
        }

        private void UpdateThunder(WorldFxSettings s, float now)
        {
            for (int i = _thunder.Count - 1; i >= 0; i--)
            {
                PendingThunder pending = _thunder[i];
                if (now < pending.At) continue;
                _thunder.RemoveAt(i);
                if (!s.ThunderSound) continue;

                bool far = pending.Distance > 120f;
                AudioSource voice = Voice();
                if (voice == null) continue;
                voice.transform.position = pending.Position;
                voice.clip = WorldAudio.Thunder(far);
                voice.pitch = Rand(0.85f, 1.1f);
                float volume = s.ThunderVolume * Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(pending.Distance / 300f));
                voice.volume = Mathf.Clamp01(volume);
                voice.Play();
            }
        }

        private AudioSource Voice()
        {
            for (int i = 0; i < _voices.Count; i++)
            {
                if (_voices[i] != null && !_voices[i].isPlaying) return _voices[i];
            }
            if (_voices.Count >= 4) return _voices[0];

            var go = new GameObject("Thunder");
            go.transform.SetParent(_root.transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            // Mostly 2D so distant thunder is still heard, with a hint of direction.
            source.spatialBlend = 0.35f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 50f;
            source.maxDistance = 2000f;
            source.dopplerLevel = 0f;
            _voices.Add(source);
            return source;
        }

        // -----------------------------------------------------------------
        // Flash
        // -----------------------------------------------------------------

        private void UpdateFlash(WorldFxSettings s)
        {
            _flash = Mathf.MoveTowards(_flash, 0f, Time.deltaTime * 2.6f);
            float strength = Mathf.Max(0f, s.FlashStrength);
            float amount = _flash * strength;

            // A camera-attached overlay works even if post processing is stripped.
            Camera camera = ModKit.ViewCamera;
            if (amount <= 0.002f || camera == null)
            {
                if (_flashQuad != null) _flashQuad.SetActive(false);
                return;
            }

            if (_flashQuad == null)
            {
                _flashQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                _flashQuad.name = "NonsenseLightningFlash";
                Collider collider = _flashQuad.GetComponent<Collider>();
                if (collider != null) UnityEngine.Object.Destroy(collider);
                _flashMat = ModKit.UnlitMaterial(Color.white);
                _flashMat.renderQueue = 4500;
                Renderer renderer = _flashQuad.GetComponent<Renderer>();
                renderer.sharedMaterial = _flashMat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            if (_flashQuad.transform.parent != camera.transform)
            {
                _flashQuad.transform.SetParent(camera.transform, false);
                _flashQuad.transform.localPosition = new Vector3(0f, 0f, Mathf.Max(camera.nearClipPlane * 1.5f, 0.05f));
                _flashQuad.transform.localRotation = Quaternion.identity;
                _flashQuad.transform.localScale = new Vector3(3f, 3f, 1f);
                _flashQuad.layer = 0;
            }

            Color tint = Color.Lerp(s.BoltColor, Color.white, 0.6f);
            tint.a = Mathf.Clamp01(amount * 0.3f);
            _flashMat.color = tint;
            _flashQuad.SetActive(true);
        }
    }
}
