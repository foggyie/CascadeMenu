using System;
using NonsenseMenu.Mods.Core;
using UnityEngine;

namespace NonsenseMenu.Mods.Visual.World
{
    /// <summary>
    /// Master switch for the World tab: time and season, ambient light, fog,
    /// screen shaders, raycast weather and lightning. All of it is local to
    /// your game. Turning it off (or Panic Stop) restores what the game had.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class WorldFxMod : Mod
    {
        internal static WorldFxMod Instance { get; private set; }

        private readonly WorldTime _time = new WorldTime();
        private readonly WorldLook _look = new WorldLook();
        private readonly WorldGrade _grade = new WorldGrade();
        private readonly WorldWeather _weather = new WorldWeather();
        private readonly WorldLightning _lightning = new WorldLightning();
        private readonly WorldSteps _steps = new WorldSteps();

        internal WorldTime Clock { get { return _time; } }
        internal WorldLightning Lightning { get { return _lightning; } }

        /// <summary>Last subsystem failure, shown on the World page.</summary>
        internal static string LastError { get; private set; } = string.Empty;

        public WorldFxMod()
        {
            Name = "World FX";
            isToggle = true;
            Instance = this;
        }

        public override void OnEnable()
        {
            WorldFx.EnsureLoaded();
            LastError = string.Empty;
        }

        public override void Update()
        {
            Guard("time", () => _time.Update(WorldFx.S));
        }

        public override void LateUpdate()
        {
            WorldFxSettings s = WorldFx.S;
            Guard("weather", () => _weather.Update(s, true));
            Guard("lightning", () => _lightning.Update(s, true));
            Guard("splashes", () => _steps.Update(s, true));
            _grade.FlashStops = s.PostEnabled ? _lightning.Flash * Mathf.Max(0f, s.FlashStrength) * 1.4f : 0f;
            Guard("shaders", () => _grade.Update(s));
            Guard("fog", () => _look.Update(s));
        }

        public override void OnDisable()
        {
            Guard("restore lightning", () => _lightning.Destroy());
            WorldSteps.Listening = false;
            Guard("restore splashes", () => _steps.Destroy());
            Guard("restore weather", () => _weather.Restore());
            _grade.FlashStops = 0f;
            Guard("restore shaders", () => _grade.Destroy());
            Guard("restore fog", () => _look.Restore());
            Guard("restore time", () => _time.Restore());
            WorldFx.SaveNow();
        }

        private float _nextErrorLog;

        /// <summary>
        /// One failing subsystem must not stop the others. Failures go to the
        /// Unity log (always on, unlike the Debug Log toggle) and the page.
        /// </summary>
        private void Guard(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                LastError = what + ": " + exception.GetType().Name + " " + exception.Message;
                if (Time.unscaledTime < _nextErrorLog) return;
                _nextErrorLog = Time.unscaledTime + 5f;
                Debug.LogWarning("[Nonsense World FX] " + what + " failed: " + exception);
            }
        }

        // -----------------------------------------------------------------
        // Helpers used by the World page
        // -----------------------------------------------------------------

        internal static bool IsOn
        {
            get { return Instance != null && Instance.IsActive; }
        }

        internal static void SetOn(bool value)
        {
            if (Instance != null) ModRegistry.SetEffect(Instance, value);
        }

        internal static string Status()
        {
            if (!IsOn) return "Off";
            WorldFxMod mod = Instance;
            string text;
            if (!WorldFx.S.PostEnabled) text = "Shaders off";
            else if (mod._grade.Active) text = "Shaders on (" + mod._grade.LayerCount + " layers, " + (mod._grade.Hdr ? "HDR" : "LDR") + ")";
            else text = "Shaders idle";

            if (WorldFx.S.WeatherEnabled)
            {
                text += " · " + mod._weather.ParticleCount + " drops" + (mod._weather.Covered ? " (covered)" : string.Empty);
            }
            if (WorldFx.S.LightningEnabled) text += " · " + mod._lightning.Strikes + " strikes";
            if (WorldFx.S.StepSplashes) text += " · " + mod._steps.Splashes + " splashes";
            return text;
        }
    }

    /// <summary>One-click looks. Each starts from defaults so presets never stack oddly.</summary>
    internal static class WorldFxPresets
    {
        internal static readonly string[] Names =
        {
            "Vibrant Day", "Golden Hour", "Stormy Night", "Snowy Morning",
            "Foggy Forest", "Neon Dream", "Cinematic", "Moody", "Cherry Blossom", "Autumn", "Frosted Dusk",
            "Rainy Night (RTX)"
        };

        /// <summary>Index of the Rainy Night preset (the World page button uses it).</summary>
        internal const int RainyNight = 11;

        internal static readonly string[] Descriptions =
        {
            "Bright noon sun with deep, punchy color",
            "Warm sunset glow and soft golden haze",
            "Night downpour, lightning and dark blue fog",
            "Early light, falling snow and cold air",
            "Thick low fog, drizzle and muted greens",
            "Purple-cyan night with a strong glow",
            "Teal shadows, orange highlights, grain and vignette",
            "Dark, cold and contrasty",
            "Pink petals drifting on a soft spring day",
            "Falling leaves and a warm, hazy afternoon",
            "Orange dusk sky over deep blue-purple snow, crisp and saturated",
            "Night rain: wet mirror streets, smoky glowing lights, splashing steps, RTX shaders"
        };

        internal static void Apply(int index)
        {
            var s = new WorldFxSettings();
            WorldFxSettings old = WorldFx.S;
            // Keep the user's audio and performance choices.
            s.WeatherVolume = old.WeatherVolume;
            s.ThunderVolume = old.ThunderVolume;
            s.CollisionQuality = old.CollisionQuality;
            s.WeatherSound = old.WeatherSound;
            s.ThunderSound = old.ThunderSound;

            switch (index)
            {
                case 0: // Vibrant Day
                    Time(s, 12.5f);
                    s.Vibrance = 65f; s.Contrast = 15f; s.Exposure = 0.15f; s.Temperature = 6f;
                    break;
                case 1: // Golden Hour
                    Time(s, 18.5f);
                    s.Vibrance = 45f; s.Contrast = 10f; s.Temperature = 40f; s.Tint = 6f;
                    s.ColorFilter = new Color(1f, 0.92f, 0.82f, 1f);
                    s.Haze = true; s.HazeAmount = 0.22f; s.HazeColor = new Color(1f, 0.75f, 0.45f, 1f);
                    s.FogEnabled = true; s.FogStyle = 1; s.FogColor = new Color(1f, 0.74f, 0.5f, 1f); s.FogDensity = 0.25f; s.FogDistance = 140f;
                    s.Vignette = true; s.VignetteIntensity = 0.25f;
                    break;
                case 2: // Stormy Night
                    Time(s, 22f);
                    s.Vibrance = 20f; s.Contrast = 25f; s.Exposure = -0.4f; s.Temperature = -30f;
                    s.FogEnabled = true; s.FogStyle = 2; s.FogColor = new Color(0.16f, 0.2f, 0.28f, 1f); s.FogDensity = 0.6f; s.FogDistance = 70f;
                    s.WeatherEnabled = true; s.WeatherType = 1; s.WindStrength = 4f; s.WindAngle = 60f;
                    s.HideGameRain = true;
                    s.LightningEnabled = true; s.LightningInterval = 7f;
                    s.Vignette = true; s.VignetteIntensity = 0.4f;
                    break;
                case 3: // Snowy Morning
                    Time(s, 8f);
                    s.Vibrance = 15f; s.Temperature = -35f; s.Exposure = 0.25f;
                    s.Haze = true; s.HazeAmount = 0.18f; s.HazeColor = new Color(0.85f, 0.92f, 1f, 1f);
                    s.FogEnabled = true; s.FogStyle = 2; s.FogColor = new Color(0.86f, 0.9f, 0.98f, 1f); s.FogDensity = 0.5f; s.FogDistance = 80f;
                    s.WeatherEnabled = true; s.WeatherType = 3; s.WindStrength = 1f;
                    s.SeasonOverride = true; s.Season = 0;
                    break;
                case 4: // Foggy Forest
                    Time(s, 7f);
                    s.Vibrance = 10f; s.Contrast = -15f; s.Temperature = -10f;
                    s.ColorFilter = new Color(0.9f, 1f, 0.92f, 1f);
                    s.FogEnabled = true; s.FogStyle = 0; s.FogColor = new Color(0.62f, 0.68f, 0.64f, 1f);
                    s.FogDensity = 0.9f; s.FogDistance = 35f; s.FogHeight = 8f; s.FogHeightFade = 10f;
                    s.WeatherEnabled = true; s.WeatherType = 2; s.WindStrength = 0.5f;
                    break;
                case 5: // Neon Dream
                    Time(s, 21f);
                    s.Vibrance = 85f; s.Contrast = 20f; s.Exposure = 0.2f;
                    s.SplitToning = true; s.SplitShadows = new Color(0.55f, 0.2f, 0.95f, 1f); s.SplitHighlights = new Color(0.2f, 0.95f, 1f, 1f);
                    s.Haze = true; s.HazeAmount = 0.25f; s.HazeColor = new Color(0.8f, 0.4f, 1f, 1f);
                    s.FogEnabled = true; s.FogStyle = 1; s.FogColor = new Color(0.3f, 0.1f, 0.45f, 1f); s.FogDensity = 0.35f;
                    break;
                case 6: // Cinematic
                    Time(s, 16f);
                    s.Vibrance = 30f; s.Contrast = 25f;
                    s.SplitToning = true; s.SplitShadows = new Color(0.2f, 0.5f, 0.6f, 1f); s.SplitHighlights = new Color(1f, 0.65f, 0.35f, 1f);
                    s.Vignette = true; s.VignetteIntensity = 0.35f; s.FilmGrain = 0.3f;
                    break;
                case 7: // Moody
                    Time(s, 19.5f);
                    s.Vibrance = 10f; s.Contrast = 45f; s.Exposure = -0.3f; s.Temperature = -25f;
                    s.ColorFilter = new Color(0.85f, 0.9f, 1f, 1f);
                    s.Vignette = true; s.VignetteIntensity = 0.5f; s.FilmGrain = 0.35f;
                    break;
                case 8: // Cherry Blossom
                    Time(s, 11f);
                    s.Vibrance = 40f; s.Tint = 15f; s.Exposure = 0.25f;
                    s.ColorFilter = new Color(1f, 0.94f, 0.97f, 1f);
                    s.Haze = true; s.HazeAmount = 0.2f; s.HazeColor = new Color(1f, 0.8f, 0.9f, 1f);
                    s.WeatherEnabled = true; s.WeatherType = 6; s.WindStrength = 1.2f;
                    s.SeasonOverride = true; s.Season = 1;
                    break;
                case 9: // Autumn
                    Time(s, 15f);
                    s.Vibrance = 40f; s.Temperature = 28f;
                    s.ColorFilter = new Color(1f, 0.93f, 0.84f, 1f);
                    s.FogEnabled = true; s.FogStyle = 1; s.FogColor = new Color(0.9f, 0.7f, 0.5f, 1f); s.FogDensity = 0.2f; s.FogDistance = 120f;
                    s.WeatherEnabled = true; s.WeatherType = 7; s.WindStrength = 2f;
                    s.SeasonOverride = true; s.Season = 3;
                    break;
                case 10: // Frosted Dusk: warm sky, cold violet shadows, falling snow
                    Time(s, 17.6f);
                    s.Vibrance = 72f; s.Contrast = 28f; s.Exposure = 0.1f;
                    s.Temperature = -18f; s.Tint = 14f;
                    s.SplitToning = true; s.SplitBalance = -15f;
                    s.SplitShadows = new Color(0.32f, 0.28f, 0.9f, 1f);
                    s.SplitHighlights = new Color(1f, 0.68f, 0.45f, 1f);
                    s.Haze = true; s.HazeAmount = 0.14f; s.HazeColor = new Color(0.72f, 0.66f, 1f, 1f);
                    s.FogEnabled = true; s.FogStyle = 1; s.FogColor = new Color(0.42f, 0.4f, 0.7f, 1f);
                    s.FogDensity = 0.22f; s.FogDistance = 110f;
                    s.WeatherEnabled = true; s.WeatherType = 3; s.WindStrength = 0.8f;
                    s.SeasonOverride = true; s.Season = 0;
                    s.Vignette = true; s.VignetteIntensity = 0.3f;
                    // The real shaders have the matching look (bloom, sharpening, depth fog).
                    if (NonsenseMenu.Mods.Visual.Shaders.PostShadersMod.Instance != null &&
                        NonsenseMenu.Mods.Visual.Shaders.PostShaders.Shader != null)
                    {
                        NonsenseMenu.Mods.Visual.Shaders.PostShadersMod.SetOn(true);
                        NonsenseMenu.Mods.Visual.Shaders.PostShadersMod.Instance.ChoosePreset(1);
                    }
                    break;
                case 11: // Rainy Night (RTX): GTA-style wet night streets
                    Time(s, 21.5f);
                    s.Vibrance = 35f; s.Contrast = 18f; s.Exposure = -0.1f; s.Temperature = -12f;
                    s.FogEnabled = true; s.FogStyle = 1; s.FogColor = new Color(0.18f, 0.2f, 0.28f, 1f);
                    s.FogDensity = 0.35f; s.FogDistance = 90f;
                    s.WeatherEnabled = true; s.WeatherType = 0; s.WeatherIntensity = 1.2f;
                    s.WindStrength = 1.5f; s.WindAngle = 40f; s.HideGameRain = true;
                    s.StepSplashes = true; s.SplashWhen = 0; s.SplashEveryone = true; s.SplashRipples = true;
                    s.Vignette = true; s.VignetteIntensity = 0.3f;
                    if (NonsenseMenu.Mods.Visual.Shaders.PostShadersMod.Instance != null &&
                        NonsenseMenu.Mods.Visual.Shaders.PostShaders.Shader != null)
                    {
                        NonsenseMenu.Mods.Visual.Shaders.PostShadersMod.SetOn(true);
                        NonsenseMenu.Mods.Visual.Shaders.PostShadersMod.Instance.ChoosePreset(7);
                        var look = NonsenseMenu.Mods.Visual.Shaders.PostShadersMod.Instance.Look;
                        look.LightGlow = 0.6f; look.LightSmoke = 0.65f;
                        look.WetInRain = true; look.Puddles = 0.7f; look.Ripples = true;
                        look.SunRays = 0f; look.Clouds = 0.7f;
                        NonsenseMenu.Mods.Visual.Shaders.PostShadersMod.Instance.SaveNow();
                    }
                    break;
            }

            WorldFx.Replace(s);
            if (!WorldFxMod.IsOn) WorldFxMod.SetOn(true);
            ModKit.Notify("World FX", Names[Mathf.Clamp(index, 0, Names.Length - 1)] + " applied");
        }

        internal static void Reset()
        {
            WorldFx.Replace(new WorldFxSettings());
            ModKit.Notify("World FX", "Reset to defaults");
        }

        private static void Time(WorldFxSettings s, float hour)
        {
            s.TimeOverride = true;
            s.TimeMode = 0;
            s.TimeOfDay = WorldTime.CycleFromHour(BetterDayNightManager.instance, hour);
        }
    }
}
