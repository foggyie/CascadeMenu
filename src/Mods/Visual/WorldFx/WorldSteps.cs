using System;
using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace NonsenseMenu.Mods.Visual.World
{
    /// <summary>
    /// Step splashes: every time a gorilla's hand slaps a surface (yours and,
    /// if you like, everyone else's), a burst of glassy droplet orbs flies up
    /// and bounces on the ground, with a ripple ring on floors. Bigger when the
    /// world is wet. The taps come from the game's own hand-tap effect
    /// (VRRig.SetHandEffectData), so the spot and speed are exactly the game's.
    /// Only drawn in your game.
    /// </summary>
    internal sealed class WorldSteps
    {
        internal static readonly string[] WhenNames = { "Every step", "Only when wet (rain)" };

        /// <summary>Set while splashes are on, so the tap patch does nothing otherwise.</summary>
        internal static volatile bool Listening;

        private struct Tap
        {
            public Vector3 Position;
            public Vector3 Normal;
            public float Speed;
            public float Scale;
            public bool Local;
        }

        private static readonly Queue<Tap> Pending = new Queue<Tap>(64);
        private const int MaxPending = 64;

        /// <summary>Called by the hand-tap patch (main thread).</summary>
        internal static void Enqueue(Vector3 position, Vector3 normal, float speed, float scale, bool local)
        {
            if (!Listening || Pending.Count >= MaxPending) return;
            Pending.Enqueue(new Tap { Position = position, Normal = normal, Speed = speed, Scale = scale, Local = local });
        }

        private GameObject _root;
        private ParticleSystem _drops;
        private ParticleSystem _rings;
        private Material _dropMat;
        private Material _ringMat;
        private int _splashes;

        internal int Splashes { get { return _splashes; } }

        internal void Update(WorldFxSettings s, bool active)
        {
            bool on = active && s.StepSplashes;
            Listening = on;
            if (!on)
            {
                Pending.Clear();
                Destroy();
                return;
            }

            float wet = Shaders.WetState.Auto();
            if (s.SplashWhen == 1 && wet < 0.15f)
            {
                Pending.Clear();
                return;
            }

            if (_root == null) Build();
            if (_root == null) { Pending.Clear(); return; }

            Transform head = ModKit.Head;
            Vector3 eye = head != null ? head.position : Vector3.zero;
            while (Pending.Count > 0)
            {
                Tap tap = Pending.Dequeue();
                if (!tap.Local && !s.SplashEveryone) continue;
                if (head != null && (tap.Position - eye).sqrMagnitude > 30f * 30f) continue;
                Splash(tap, s, wet);
            }
        }

        internal void Destroy()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            if (_dropMat != null) UnityEngine.Object.Destroy(_dropMat);
            if (_ringMat != null) UnityEngine.Object.Destroy(_ringMat);
            _root = null;
            _drops = null;
            _rings = null;
            _dropMat = null;
            _ringMat = null;
        }

        private void Splash(Tap tap, WorldFxSettings s, float wet)
        {
            Vector3 normal = tap.Normal.sqrMagnitude > 0.0001f ? tap.Normal.normalized : Vector3.up;
            float scale = Mathf.Clamp(tap.Scale, 0.05f, 3f) * Mathf.Clamp(s.SplashSize, 0.2f, 3f);
            float speed01 = Mathf.InverseLerp(0.3f, 4f, tap.Speed);
            int count = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(5f, 13f, speed01) * (1f + wet * 0.8f) * Mathf.Sqrt(s.SplashSize)), 2, 30);

            // Two directions along the surface, for the sideways spray.
            Vector3 side = Vector3.Cross(normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 side2 = Vector3.Cross(normal, side);

            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                float a = UnityEngine.Random.value * Mathf.PI * 2f;
                Vector3 spread = (side * Mathf.Cos(a) + side2 * Mathf.Sin(a)) * UnityEngine.Random.Range(0.4f, 1.2f);
                float up = Mathf.Lerp(1.1f, 2.6f, speed01) * UnityEngine.Random.Range(0.6f, 1.15f);
                ep.position = tap.Position + normal * (0.02f * scale) + spread * (0.03f * scale);
                ep.velocity = (normal * up + spread * Mathf.Lerp(0.6f, 1.4f, speed01)) * Mathf.Sqrt(scale);
                ep.startSize = UnityEngine.Random.Range(0.016f, 0.042f) * scale * (1f + wet * 0.3f);
                ep.startLifetime = UnityEngine.Random.Range(0.45f, 0.85f);
                ep.startColor = new Color(0.82f, 0.9f, 1f, 0.9f);
                _drops.Emit(ep, 1);
            }

            // A ripple ring on floors (not on walls or ceilings).
            if (s.SplashRipples && normal.y > 0.7f)
            {
                var ring = new ParticleSystem.EmitParams();
                ring.position = tap.Position + normal * 0.012f;
                ring.velocity = Vector3.zero;
                ring.startSize = Mathf.Lerp(0.35f, 0.75f, speed01) * scale * (1f + wet * 0.5f);
                ring.startLifetime = Mathf.Lerp(0.55f, 0.85f, wet);
                ring.startColor = new Color(0.85f, 0.93f, 1f, Mathf.Lerp(0.45f, 0.75f, wet));
                _rings.Emit(ring, 1);
            }
            _splashes++;
        }

        private void Build()
        {
            try
            {
                _root = new GameObject("NonsenseStepSplashes");
                if (Plugin.Root != null) _root.transform.SetParent(Plugin.Root.transform, false);

                // Droplet orbs: glassy balls that fly up, fall and bounce on the ground.
                _drops = _root.AddComponent<ParticleSystem>();
                _drops.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = _drops.main;
                main.loop = false;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.gravityModifier = 1f;
                main.maxParticles = 700;
                main.startSpeed = 0f;
                var emission = _drops.emission;
                emission.enabled = false;
                var shape = _drops.shape;
                shape.enabled = false;
                var size = _drops.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.55f));
                var fade = _drops.colorOverLifetime;
                fade.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
                fade.color = gradient;
                var collision = _drops.collision;
                collision.enabled = true;
                collision.type = ParticleSystemCollisionType.World;
                collision.mode = ParticleSystemCollisionMode.Collision3D;
                collision.collidesWith = WorldWeather.CollisionLayers();
                collision.quality = ParticleSystemCollisionQuality.Low;
                collision.enableDynamicColliders = false;
                collision.bounce = 0.28f;
                collision.dampen = 0.45f;
                collision.lifetimeLoss = 0.35f;
                collision.radiusScale = 0.5f;

                _dropMat = ModKit.UnlitMaterial(Color.white, DropletTexture());
                _dropMat.renderQueue = 3000;
                var dropRenderer = _root.GetComponent<ParticleSystemRenderer>();
                dropRenderer.sharedMaterial = _dropMat;
                dropRenderer.renderMode = ParticleSystemRenderMode.Billboard;
                dropRenderer.shadowCastingMode = ShadowCastingMode.Off;
                dropRenderer.receiveShadows = false;
                dropRenderer.sortMode = ParticleSystemSortMode.None;

                // Ripple rings lying flat on the floor, growing and fading.
                var ringObject = new GameObject("Ripples");
                ringObject.transform.SetParent(_root.transform, false);
                _rings = ringObject.AddComponent<ParticleSystem>();
                _rings.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var ringMain = _rings.main;
                ringMain.loop = false;
                ringMain.playOnAwake = false;
                ringMain.simulationSpace = ParticleSystemSimulationSpace.World;
                ringMain.gravityModifier = 0f;
                ringMain.maxParticles = 120;
                ringMain.startSpeed = 0f;
                var ringEmission = _rings.emission;
                ringEmission.enabled = false;
                var ringShape = _rings.shape;
                ringShape.enabled = false;
                var ringSize = _rings.sizeOverLifetime;
                ringSize.enabled = true;
                ringSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.15f, 1f, 1f));
                var ringFade = _rings.colorOverLifetime;
                ringFade.enabled = true;
                var ringGradient = new Gradient();
                ringGradient.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                ringFade.color = ringGradient;

                _ringMat = ModKit.UnlitMaterial(Color.white, RingTexture());
                _ringMat.renderQueue = 3000;
                var ringRenderer = ringObject.GetComponent<ParticleSystemRenderer>();
                ringRenderer.sharedMaterial = _ringMat;
                ringRenderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
                ringRenderer.shadowCastingMode = ShadowCastingMode.Off;
                ringRenderer.receiveShadows = false;

                _drops.Play(true);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("World FX: step splashes setup failed: " + exception.Message);
                Destroy();
            }
        }

        // -----------------------------------------------------------------
        // Textures (built once)
        // -----------------------------------------------------------------

        private static Texture2D _droplet;
        private static Texture2D _ring;

        /// <summary>A glassy water orb: see-through middle, brighter rim, a white highlight.</summary>
        internal static Texture2D DropletTexture()
        {
            if (_droplet != null) return _droplet;
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "NonsenseDroplet",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float disc = Mathf.Clamp01((1f - r) / 0.12f);
                    float hx = u + 0.32f, hy = v - 0.34f;
                    float spec = Mathf.Exp(-(hx * hx + hy * hy) * 55f);
                    float rim = Mathf.Pow(Mathf.Clamp01(r), 4f);
                    float bright = Mathf.Clamp01(0.72f + rim * 0.3f + spec);
                    float alpha = disc * Mathf.Clamp01(0.38f + rim * 0.5f + spec * 0.9f);
                    pixels[y * size + x] = new Color32(
                        (byte)(bright * 255f), (byte)(Mathf.Clamp01(bright + 0.04f) * 255f), (byte)(Mathf.Clamp01(bright + 0.1f) * 255f),
                        (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            _droplet = texture;
            return _droplet;
        }

        /// <summary>A thin soft ring for puddle ripples.</summary>
        private static Texture2D RingTexture()
        {
            if (_ring != null) return _ring;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "NonsenseRipple",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float d = (r - 0.82f) / 0.07f;
                    float inner = (r - 0.55f) / 0.05f;
                    float alpha = Mathf.Exp(-d * d) + 0.35f * Mathf.Exp(-inner * inner);
                    if (r > 1f) alpha = 0f;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            _ring = texture;
            return _ring;
        }
    }
}

namespace NonsenseMenu.Patches
{
    using System.Reflection;
    using NonsenseMenu.Mods.Visual.World;
    using HarmonyLib;
    using UnityEngine;

    /// <summary>
    /// Every gorilla's hand tap (local and remote) goes through here with the
    /// exact spot, speed and surface direction; Step Splashes reads it. Only
    /// reads the values the game just worked out; changes nothing.
    /// </summary>
    [HarmonyPatch(typeof(VRRig), "SetHandEffectData")]
    internal static class StepSplashPatch
    {
        private static FieldInfo _position;

        [HarmonyPostfix]
        private static void Postfix(VRRig __instance, object[] __args)
        {
            if (!WorldSteps.Listening || __args == null || __args.Length < 8) return;
            try
            {
                if (!(__args[2] is bool down) || !down) return;      // down taps only
                object context = __args[0];
                if (context == null) return;
                if (_position == null) _position = AccessTools.Field(context.GetType(), "position");
                if (_position == null) return;
                Vector3 position = (Vector3)_position.GetValue(context);
                float speed = __args[6] is float s ? s : 1f;
                Vector3 normal = __args[7] is Vector3 n ? n : Vector3.up;
                float scale = __instance != null ? __instance.scaleFactor : 1f;
                WorldSteps.Enqueue(position, normal, speed, scale, __instance != null && __instance == VRRig.LocalRig);
            }
            catch
            {
                // A changed game signature just means no splashes.
            }
        }
    }
}
