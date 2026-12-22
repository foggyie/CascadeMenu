using System;
using NonsenseMenu.Mods.Core;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.Rendering;

namespace NonsenseMenu.Mods.Visual.World
{
    /// <summary>
    /// Local weather that follows you around: rain, snow, ash, petals and
    /// leaves. Drops use the particle collision module against the same layers
    /// you walk on, so they really stop on roofs, branches and the ground
    /// (rain splashes, snow settles). A ray straight up from your head decides
    /// whether you are under cover, which muffles the ambience.
    /// </summary>
    internal sealed class WorldWeather
    {
        private struct Kind
        {
            public string Name;
            public bool Streak;       // stretched along velocity (rain) or a flake
            public float Rate;        // particles per second for an 18 m radius
            public float Speed;       // fall speed in m/s
            public float Size;        // metres
            public Color Color;
            public float Noise;       // flutter strength
            public bool Splash;
            public bool Settle;       // stays where it lands for a while
            public bool Spin;
            public int Sound;         // 0 none, 1 rain bed, 2 wind bed
            public float SoundLevel;
            public bool Orb;          // round glassy droplets instead of soft dots
        }

        private static readonly Kind[] Kinds =
        {
            new Kind { Name = "Rain", Streak = true, Rate = 1100f, Speed = 9f, Size = 0.02f,
                Color = new Color(0.74f, 0.82f, 0.95f, 0.55f), Splash = true, Sound = 1, SoundLevel = 0.8f },
            new Kind { Name = "Downpour", Streak = true, Rate = 2600f, Speed = 12f, Size = 0.024f,
                Color = new Color(0.70f, 0.78f, 0.92f, 0.6f), Splash = true, Sound = 1, SoundLevel = 1f },
            new Kind { Name = "Drizzle", Streak = true, Rate = 420f, Speed = 6f, Size = 0.012f,
                Color = new Color(0.80f, 0.86f, 0.96f, 0.4f), Splash = true, Sound = 1, SoundLevel = 0.45f },
            new Kind { Name = "Snow", Streak = false, Rate = 650f, Speed = 1.3f, Size = 0.055f,
                Color = new Color(1f, 1f, 1f, 0.92f), Noise = 0.5f, Settle = true, Sound = 2, SoundLevel = 0.35f },
            new Kind { Name = "Blizzard", Streak = false, Rate = 2200f, Speed = 2.6f, Size = 0.045f,
                Color = new Color(0.95f, 0.97f, 1f, 0.85f), Noise = 1.1f, Settle = true, Sound = 2, SoundLevel = 1f },
            new Kind { Name = "Ash", Streak = false, Rate = 450f, Speed = 0.7f, Size = 0.04f,
                Color = new Color(0.42f, 0.40f, 0.38f, 0.85f), Noise = 0.8f, Settle = true, Sound = 2, SoundLevel = 0.2f },
            new Kind { Name = "Cherry petals", Streak = false, Rate = 140f, Speed = 0.9f, Size = 0.08f,
                Color = new Color(1f, 0.72f, 0.82f, 1f), Noise = 1f, Settle = true, Spin = true, Sound = 2, SoundLevel = 0.15f },
            new Kind { Name = "Autumn leaves", Streak = false, Rate = 110f, Speed = 1.1f, Size = 0.11f,
                Color = new Color(0.95f, 0.55f, 0.18f, 1f), Noise = 1.2f, Settle = true, Spin = true, Sound = 2, SoundLevel = 0.25f },
            new Kind { Name = "Droplet orbs", Streak = false, Rate = 750f, Speed = 6.5f, Size = 0.045f,
                Color = new Color(0.84f, 0.92f, 1f, 0.9f), Splash = true, Sound = 1, SoundLevel = 0.75f, Orb = true },
        };

        internal static readonly string[] KindNames = BuildNames();
        internal static readonly string[] QualityNames = { "Low (fast)", "Balanced", "Exact raycast" };

        private static string[] BuildNames()
        {
            var names = new string[Kinds.Length];
            for (int i = 0; i < Kinds.Length; i++) names[i] = Kinds[i].Name;
            return names;
        }

        internal static bool IsRainy(int kind)
        {
            return kind >= 0 && kind < Kinds.Length && Kinds[kind].Sound == 1;
        }

        private GameObject _root;
        private ParticleSystem _main;
        private ParticleSystem _splash;
        private Material _mainMat;
        private Material _splashMat;
        private AudioSource _audio;
        private AudioLowPassFilter _lowPass;
        private int _configHash;
        private float _cover;              // 0 open sky .. 1 under a roof
        private float _nextCoverCheck;
        private bool _gameRainHidden;

        internal int ParticleCount
        {
            get { return _main != null ? _main.particleCount : 0; }
        }

        internal bool Covered
        {
            get { return _cover > 0.5f; }
        }

        internal void Update(WorldFxSettings s, bool active)
        {
            UpdateGameRain(active && s.HideGameRain);

            if (!active || !s.WeatherEnabled)
            {
                Destroy();
                return;
            }

            Transform head = ModKit.Head;
            if (head == null) return;

            if (_root == null) Build();
            if (_root == null) return;

            Kind kind = Kinds[Mathf.Clamp(s.WeatherType, 0, Kinds.Length - 1)];
            Configure(s, kind);

            // Follow the head; offset upwind so blown drops land around you.
            float fall = Mathf.Max(0.2f, kind.Speed * s.WeatherSpeed);
            Vector3 wind = Wind(s);
            float travel = s.WeatherHeight / fall;
            Vector3 position = head.position + Vector3.up * s.WeatherHeight - wind * travel;
            _root.transform.position = position;

            UpdateCover(head.position);
            UpdateAudio(s, kind);
        }

        internal void Destroy()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            if (_mainMat != null) UnityEngine.Object.Destroy(_mainMat);
            if (_splashMat != null) UnityEngine.Object.Destroy(_splashMat);
            _root = null;
            _main = null;
            _splash = null;
            _mainMat = null;
            _splashMat = null;
            _audio = null;
            _lowPass = null;
            _configHash = 0;
        }

        internal void Restore()
        {
            Destroy();
            UpdateGameRain(false);
        }

        private static Vector3 Wind(WorldFxSettings s)
        {
            float angle = s.WindAngle * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * s.WindStrength;
        }

        private void Build()
        {
            try
            {
                _root = new GameObject("NonsenseWorldWeather");
                if (Plugin.Root != null) _root.transform.SetParent(Plugin.Root.transform, false);
                _root.SetActive(false);

                _main = _root.AddComponent<ParticleSystem>();
                _main.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                var splashObject = new GameObject("Splash");
                splashObject.transform.SetParent(_root.transform, false);
                // Hemisphere shapes emit along +Z; point that up.
                splashObject.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                _splash = splashObject.AddComponent<ParticleSystem>();
                _splash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ConfigureSplash();

                _mainMat = ModKit.UnlitMaterial(Color.white, ModKit.SoftCircleTexture());
                _mainMat.renderQueue = 3000;
                _splashMat = ModKit.UnlitMaterial(Color.white, ModKit.SoftCircleTexture());
                _splashMat.renderQueue = 3000;

                var renderer = _root.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = _mainMat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.sortMode = ParticleSystemSortMode.None;

                var splashRenderer = splashObject.GetComponent<ParticleSystemRenderer>();
                splashRenderer.sharedMaterial = _splashMat;
                splashRenderer.renderMode = ParticleSystemRenderMode.Stretch;
                splashRenderer.velocityScale = 0.03f;
                splashRenderer.lengthScale = 1f;
                splashRenderer.shadowCastingMode = ShadowCastingMode.Off;
                splashRenderer.receiveShadows = false;

                var audioObject = new GameObject("Ambience");
                audioObject.transform.SetParent(_root.transform, false);
                _audio = audioObject.AddComponent<AudioSource>();
                _audio.loop = true;
                _audio.playOnAwake = false;
                _audio.spatialBlend = 0f;
                _audio.volume = 0f;
                _lowPass = audioObject.AddComponent<AudioLowPassFilter>();
                _lowPass.cutoffFrequency = 8000f;

                _configHash = 0;
                _root.SetActive(true);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("World FX: weather setup failed: " + exception.Message);
                Destroy();
            }
        }

        private void ConfigureSplash()
        {
            var main = _splash.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.32f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 1.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.026f);
            main.gravityModifier = 0.9f;
            main.maxParticles = 2500;

            var emission = _splash.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 2, 4) });

            var shape = _splash.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.02f;

            var fade = _splash.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
        }

        private void Configure(WorldFxSettings s, Kind kind)
        {
            int layers = CollisionLayers();
            int hash = Hash(s, layers);
            if (hash == _configHash) return;
            _configHash = hash;

            float areaScale = (s.WeatherArea / 18f) * (s.WeatherArea / 18f);
            float fall = Mathf.Max(0.2f, kind.Speed * s.WeatherSpeed);
            float lifetime = (s.WeatherHeight + 8f) / fall + (kind.Settle ? 4f : 0f);
            float rate = kind.Rate * areaScale * Mathf.Max(0f, s.WeatherIntensity);
            int max = Mathf.Clamp(Mathf.CeilToInt(rate * lifetime * 1.1f), 64, 12000);
            Color color = s.CustomWeatherColor ? s.WeatherColor : kind.Color;
            if (s.CustomWeatherColor) color.a = kind.Color.a;

            var main = _main.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = lifetime;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(kind.Size * s.WeatherSize * 0.7f, kind.Size * s.WeatherSize * 1.3f);
            main.startColor = color;
            main.gravityModifier = 0f;
            main.maxParticles = max;
            main.startRotation = kind.Spin ? new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f) : new ParticleSystem.MinMaxCurve(0f);

            var emission = _main.emission;
            emission.enabled = true;
            emission.rateOverTime = rate;

            var shape = _main.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(s.WeatherArea * 2f, 0.5f, s.WeatherArea * 2f);
            shape.rotation = Vector3.zero;

            Vector3 wind = Wind(s);
            var velocity = _main.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(wind.x * 0.85f, wind.x * 1.15f);
            velocity.y = new ParticleSystem.MinMaxCurve(-fall * 1.1f, -fall * 0.9f);
            velocity.z = new ParticleSystem.MinMaxCurve(wind.z * 0.85f, wind.z * 1.15f);

            var noise = _main.noise;
            noise.enabled = kind.Noise > 0f;
            if (noise.enabled)
            {
                noise.strength = kind.Noise * Mathf.Lerp(1f, 1.6f, Mathf.Clamp01(s.WindStrength / 10f));
                noise.frequency = 0.35f;
                noise.scrollSpeed = 0.25f;
                noise.quality = ParticleSystemNoiseQuality.Low;
                noise.damping = true;
            }

            var rotation = _main.rotationOverLifetime;
            rotation.enabled = kind.Spin;
            if (kind.Spin) rotation.z = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);

            if (_mainMat != null) _mainMat.mainTexture = kind.Orb ? WorldSteps.DropletTexture() : ModKit.SoftCircleTexture();

            var renderer = _root.GetComponent<ParticleSystemRenderer>();
            if (kind.Streak)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.035f;
                renderer.lengthScale = 2f;
            }
            else
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
            }

            var collision = _main.collision;
            collision.enabled = s.WeatherCollisions;
            if (s.WeatherCollisions)
            {
                collision.type = ParticleSystemCollisionType.World;
                collision.mode = ParticleSystemCollisionMode.Collision3D;
                collision.collidesWith = layers;
                collision.quality = s.CollisionQuality <= 0 ? ParticleSystemCollisionQuality.Low
                    : (s.CollisionQuality == 1 ? ParticleSystemCollisionQuality.Medium : ParticleSystemCollisionQuality.High);
                collision.voxelSize = 0.5f;
                collision.radiusScale = 0.4f;
                // Static map geometry only: moving colliders are mostly players and triggers.
                collision.enableDynamicColliders = false;
                collision.maxCollisionShapes = 256;
                collision.bounce = 0f;
                collision.dampen = 1f;
                collision.lifetimeLoss = kind.Settle ? 0f : 1f;
                collision.sendCollisionMessages = false;
            }

            var sub = _main.subEmitters;
            bool splash = s.WeatherCollisions && s.Splashes && kind.Splash;
            if (sub.subEmittersCount == 0)
            {
                sub.AddSubEmitter(_splash, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing);
            }
            sub.enabled = splash;
            if (splash)
            {
                var splashMain = _splash.main;
                Color splashColor = color;
                splashColor.a = Mathf.Min(1f, color.a + 0.2f);
                splashMain.startColor = splashColor;
            }

            if (!_main.isPlaying) _main.Play(true);
        }

        private static int _layers;
        private static float _layersAt = -10f;

        /// <summary>
        /// Surfaces you can stand on, minus anything trigger-like. Particle
        /// collisions also hit trigger colliders, and Gorilla Tag has huge
        /// invisible zone triggers; drops hitting those died high in the air.
        /// </summary>
        internal static int CollisionLayers()
        {
            if (Time.unscaledTime - _layersAt < 2f && _layers != 0) return _layers;
            _layersAt = Time.unscaledTime;

            GTPlayer player = GTPlayer.Instance;
            int mask = player != null && player.locomotionEnabledLayers.value != 0
                ? player.locomotionEnabledLayers.value
                : Physics.DefaultRaycastLayers;

            string[] blocked =
            {
                "Ignore Raycast", "UI", "TransparentFX", "Gorilla Trigger", "GorillaTrigger",
                "Gorilla Boundary", "Zone", "Trigger", "GorillaInteractable", "Gorilla Head", "Gorilla Body Collider",
                "GorillaHand", "Gorilla Hand", "Bake", "MirrorOnly", "NoMirror"
            };
            for (int i = 0; i < blocked.Length; i++)
            {
                int layer = LayerMask.NameToLayer(blocked[i]);
                if (layer >= 0) mask &= ~(1 << layer);
            }
            _layers = mask != 0 ? mask : Physics.DefaultRaycastLayers;
            return _layers;
        }

        private static int Hash(WorldFxSettings s, int layers)
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + s.WeatherType;
                h = h * 31 + s.WeatherIntensity.GetHashCode();
                h = h * 31 + s.WeatherArea.GetHashCode();
                h = h * 31 + s.WeatherHeight.GetHashCode();
                h = h * 31 + s.WeatherSpeed.GetHashCode();
                h = h * 31 + s.WeatherSize.GetHashCode();
                h = h * 31 + s.WindStrength.GetHashCode();
                h = h * 31 + s.WindAngle.GetHashCode();
                h = h * 31 + (s.WeatherCollisions ? 1 : 0);
                h = h * 31 + s.CollisionQuality;
                h = h * 31 + (s.Splashes ? 1 : 0);
                h = h * 31 + (s.CustomWeatherColor ? 1 : 0);
                h = h * 31 + s.WeatherColor.GetHashCode();
                h = h * 31 + layers;
                return h == 0 ? 1 : h;
            }
        }

        private void UpdateCover(Vector3 head)
        {
            if (Time.unscaledTime < _nextCoverCheck) return;
            _nextCoverCheck = Time.unscaledTime + 0.25f;

            bool covered = Physics.Raycast(head + Vector3.up * 0.3f, Vector3.up, 60f, CollisionLayers(),
                QueryTriggerInteraction.Ignore);
            _cover = covered ? 1f : 0f;
        }

        private void UpdateAudio(WorldFxSettings s, Kind kind)
        {
            if (_audio == null) return;

            AudioClip clip = kind.Sound == 1 ? WorldAudio.Rain : (kind.Sound == 2 ? WorldAudio.Wind : null);
            bool play = s.WeatherSound && clip != null && s.WeatherVolume > 0.001f;
            if (!play)
            {
                if (_audio.isPlaying) _audio.Stop();
                return;
            }

            if (_audio.clip != clip)
            {
                _audio.clip = clip;
                _audio.time = UnityEngine.Random.Range(0f, clip.length * 0.9f);
            }
            if (!_audio.isPlaying) _audio.Play();

            bool muffled = s.IndoorMuffle && _cover > 0.5f;
            float target = s.WeatherVolume * kind.SoundLevel * Mathf.Clamp(s.WeatherIntensity, 0.2f, 1.6f) * (muffled ? 0.5f : 1f);
            float dt = Time.unscaledDeltaTime;
            _audio.volume = Mathf.MoveTowards(_audio.volume, Mathf.Clamp01(target), dt * 0.8f);
            if (_lowPass != null)
            {
                float cutoff = muffled ? 750f : 9000f;
                _lowPass.cutoffFrequency = Mathf.Lerp(_lowPass.cutoffFrequency, cutoff, 1f - Mathf.Exp(-dt * 4f));
            }
        }

        /// <summary>Uses the game's own local weather override to stop its built-in rain.</summary>
        private void UpdateGameRain(bool hide)
        {
            if (hide == _gameRainHidden) return;
            try
            {
                BetterDayNightManager mgr = BetterDayNightManager.instance;
                if (mgr == null) return;
                if (hide) mgr.SetFixedWeather(BetterDayNightManager.WeatherType.None, true);
                else mgr.ClearFixedWeather(true);
                _gameRainHidden = hide;
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("World FX: game rain toggle failed: " + exception.Message);
                _gameRainHidden = hide;
            }
        }
    }
}
