using System;
using NonsenseMenu.Mods.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NonsenseMenu.Mods.Visual.Shaders
{
    /// <summary>
    /// Real screen shaders, like ReShade: bloom, sharpening, color grading,
    /// ACES tone mapping, vignette, chromatic aberration and film grain, run on
    /// the GPU over the finished camera image (headset and desktop view). Only
    /// you see it. Needs the shader bundle (shaders\build-shaders.ps1).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class PostShadersMod : Mod
    {
        private static readonly string[] PresetNames =
        {
            "Custom", "Frosted Dusk", "Vivid", "Cinematic", "Soft Glow", "Crisp & Clean", "Neon Night", "Epic (RTX)"
        };

        private readonly PostPass _pass = new PostPass();
        private readonly PostLook _look = new PostLook();
        private bool _hooked;
        private int _preset = 1;
        private string _status = "Off";
        private int _applied;

        internal static PostShadersMod Instance { get; private set; }

        internal static readonly string[] RayQualityNames = { "Low (3 rays)", "Medium (5 rays)", "High (8 rays)", "Ultra (12 rays)", "Max (16 rays)" };
        internal static readonly string[] RayResolutionNames = { "Auto (VR third, monitor half)", "Full (heaviest)", "Half", "Third (fastest)" };

        /// <summary>Sun rays are on but the map has no sun light.</summary>
        internal bool NoSun { get { return _pass.NoSun; } }

        /// <summary>Lights glowing this frame, and how wet the world is (0..1).</summary>
        internal int GlowCount { get { return _pass.GlowCount; } }
        internal float WetNow { get { return _pass.WetNow; } }

        internal static readonly string[] FogShapeNames = { "Distance (everything far away)", "Ground (low, below a height)", "Both" };

        internal static string[] Presets { get { return PresetNames; } }
        internal PostLook Look { get { return _look; } }
        internal int Preset { get { return _preset; } }
        internal string StatusText { get { return _status; } }

        internal static bool IsOn
        {
            get { return Instance != null && Instance.IsActive; }
        }

        internal static void SetOn(bool value)
        {
            if (Instance != null) ModRegistry.SetEffect(Instance, value);
        }

        /// <summary>Picks a preset (0 = Custom keeps the current values).</summary>
        internal void ChoosePreset(int index)
        {
            _preset = Mathf.Clamp(index, 0, PresetNames.Length - 1);
            if (_preset > 0) ApplyPreset(_preset);
            SaveLater();
        }

        /// <summary>A value was changed from outside (the World page): it is Custom now.</summary>
        internal void Touched()
        {
            _preset = 0;
            SaveLater();
        }

        /// <summary>Saves the settings (changed from the World page) without touching the preset.</summary>
        internal void SaveNow()
        {
            SaveLater();
        }

        private void SaveLater()
        {
            try { ModRegistry.SaveSettings(this); } catch { }
        }

        public PostShadersMod()
        {
            Instance = this;
            Name = "Shaders (ReShade-style)";
            isToggle = true;
            _pass.Look = _look;
            ApplyPreset(_preset);

            AddSetting(ModSetting.Info("ps_status", "Status", "Whether the shaders are running", () => _status,
                () => !string.IsNullOrEmpty(PostShaders.Problem)));
            AddSetting(ModSetting.Dropdown("ps_preset", "Preset", "A finished look; moving any slider below makes it Custom",
                PresetNames, () => _preset, v =>
                {
                    _preset = v;
                    if (v > 0) ApplyPreset(v);
                }));

            // Glow
            Slider("ps_bloom", "Bloom", "Glow around bright things (snow, sky, lights)", 0f, 3f, () => _look.BloomIntensity, v => _look.BloomIntensity = v, Pct);
            Slider("ps_bloom_threshold", "Bloom threshold", "How bright something has to be to glow", 0.2f, 1.5f, () => _look.BloomThreshold, v => _look.BloomThreshold = v, F2);
            Slider("ps_bloom_radius", "Bloom size", "Small, tight glow to big, soft glow", 0f, 1f, () => _look.BloomRadius, v => _look.BloomRadius = v, Pct);

            // Detail
            Slider("ps_sharpen", "Sharpen", "Crisper edges and detail (contrast-adaptive, no halos)", 0f, 1f, () => _look.Sharpen, v => _look.Sharpen = v, Pct);

            // Color
            Slider("ps_exposure", "Exposure", "Overall brightness in stops", -2f, 2f, () => _look.Exposure, v => _look.Exposure = v, v => (v >= 0 ? "+" : "") + v.ToString("0.00"));
            Slider("ps_contrast", "Contrast", "Flatter to punchier", 0.5f, 1.6f, () => _look.Contrast, v => _look.Contrast = v, F2);
            Slider("ps_saturation", "Saturation", "Grey to very colorful", 0f, 2f, () => _look.Saturation, v => _look.Saturation = v, Pct);
            Slider("ps_vibrance", "Vibrance", "Boosts dull colors more than already-strong ones", -1f, 1f, () => _look.Vibrance, v => _look.Vibrance = v, Pct);
            Slider("ps_temperature", "Temperature", "Cool blue to warm orange", -1f, 1f, () => _look.Temperature, v => _look.Temperature = v, Signed);
            Slider("ps_tint", "Tint", "Green to magenta", -1f, 1f, () => _look.Tint, v => _look.Tint = v, Signed);
            Slider("ps_split", "Split toning", "How strongly shadows and highlights get their own color (set by the preset)", 0f, 1f, () => _look.SplitStrength, v => _look.SplitStrength = v, Pct);
            AddSetting(ModSetting.Toggle("ps_tonemap", "Filmic tone mapping (ACES)", "Rolls off bright areas like a film camera",
                () => _look.Tonemap, v => { _look.Tonemap = v; _preset = 0; }));

            // Lens
            Slider("ps_vignette", "Vignette", "Darker edges, draws the eye to the middle", 0f, 1f, () => _look.Vignette, v => _look.Vignette = v, Pct);
            Slider("ps_ca", "Chromatic aberration", "Color fringing toward the edges", 0f, 1f, () => _look.ChromaticAberration, v => _look.ChromaticAberration = v, Pct);
            Slider("ps_grain", "Film grain", "Fine moving noise", 0f, 1f, () => _look.FilmGrain, v => _look.FilmGrain = v, Pct);

            // Fog (from the scene depth: works on every map)
            AddSetting(ModSetting.Toggle("ps_fog", "Fog", "Real distance fog worked out from the scene depth, so it works on every map",
                () => _look.Fog, v => { _look.Fog = v; if (_applied > 0) _preset = 0; }));
            AddSetting(ModSetting.Dropdown("ps_fog_shape", "Fog shape", "Fade the distance, hug the ground, or both",
                FogShapeNames, () => _look.FogShape, v => { _look.FogShape = Mathf.Clamp(v, 0, 2); if (_applied > 0) _preset = 0; }));
            Slider("ps_fog_density", "Fog density", "How thick the fog is", 0f, 1f, () => _look.FogDensity, v => _look.FogDensity = v, Pct);
            Slider("ps_fog_start", "Fog start", "Clear air around you before the fog begins", 0f, 60f, () => _look.FogStart, v => _look.FogStart = v, M);
            Slider("ps_fog_distance", "Fog distance", "How far until the fog is almost solid", 10f, 400f, () => _look.FogDistance, v => _look.FogDistance = v, M);
            Slider("ps_fog_height", "Ground fog height", "World height the ground fog reaches (Ground / Both)", -10f, 80f, () => _look.FogHeight, v => _look.FogHeight = v, M);
            Slider("ps_fog_fade", "Ground fog softness", "How softly the top of the ground fog fades out", 1f, 60f, () => _look.FogHeightFade, v => _look.FogHeightFade = v, M);
            Slider("ps_fog_sky", "Fog in the sky", "How much the fog color covers the sky (Distance / Both)", 0f, 1f, () => _look.FogSky, v => _look.FogSky = v, Pct);
            Slider("ps_fog_r", "Fog red", "Fog color: red", 0f, 1f, () => _look.FogColor.r, v => _look.FogColor.r = v, Pct);
            Slider("ps_fog_g", "Fog green", "Fog color: green", 0f, 1f, () => _look.FogColor.g, v => _look.FogColor.g = v, Pct);
            Slider("ps_fog_b", "Fog blue", "Fog color: blue", 0f, 1f, () => _look.FogColor.b, v => _look.FogColor.b = v, Pct);

            // Ray tracing (screen space). Its own switch: the Look presets leave it alone.
            AddSetting(ModSetting.Toggle("ps_rt", "Ray tracing", "Screen-space ray tracing: rays marched through the depth buffer give bounce light and soft contact shadows",
                () => _look.RayTracing, v => _look.RayTracing = v));
            AddSetting(ModSetting.Dropdown("ps_rt_quality", "Ray quality", "More rays = smoother light, slower. Low or Medium for VR",
                RayQualityNames, () => _look.RayQuality, v => _look.RayQuality = Mathf.Clamp(v, 0, RayQualityNames.Length - 1)));
            AddSetting(ModSetting.Slider("ps_rt_bounce", "Bounce light", "Color bleeding: light picks up the color of what it bounced off", 0f, 2f,
                () => _look.RayBounce, v => _look.RayBounce = v, Pct));
            AddSetting(ModSetting.Slider("ps_rt_shadows", "Ray-traced shadows", "Soft contact shadows in corners and under objects (ambient occlusion)", 0f, 1f,
                () => _look.RayShadows, v => _look.RayShadows = v, Pct));
            AddSetting(ModSetting.Slider("ps_rt_reflect", "Reflections", "Ray-traced reflections: floors mirror the world, strongest at low angles", 0f, 1.5f,
                () => _look.Reflections, v => _look.Reflections = v, Pct));
            AddSetting(ModSetting.Slider("ps_rt_walls", "Shiny walls", "0 = only floors reflect; higher = walls and objects shine too", 0f, 1f,
                () => _look.ReflectWalls, v => _look.ReflectWalls = v, Pct));
            AddSetting(ModSetting.Slider("ps_rt_length", "Ray length", "How far rays look for surfaces: short = tight detail, long = room-scale light", 0.5f, 8f,
                () => _look.RayLength, v => _look.RayLength = v, v => v.ToString("0.0") + " m"));
            AddSetting(ModSetting.Slider("ps_sunrays", "Sun rays", "Light shafts streaming from the sun past trees and buildings", 0f, 1f,
                () => _look.SunRays, v => _look.SunRays = v, Pct));

            // Lighting: global illumination, diffuse light, area lights, subsurface scattering.
            AddSetting(ModSetting.Toggle("ps_gi", "Global illumination", "Light bounces off surfaces and tints what is near them (one-bounce GI from the ray tracing). Turns ray tracing on",
                () => _look.RayTracing && _look.RayBounce > 0.01f,
                v =>
                {
                    if (v) { _look.RayTracing = true; if (_look.RayBounce < 0.3f) _look.RayBounce = 1f; }
                    else _look.RayBounce = 0f;
                }));
            AddSetting(ModSetting.Slider("ps_diffuse", "Diffuse lighting", "Real sun and sky shading on every surface: sides facing the sun brighten, the others fall into soft shade (0 = off)", 0f, 1f,
                () => _look.Diffuse, v => _look.Diffuse = v, Pct));
            AddSetting(ModSetting.Slider("ps_diffuse_soft", "Light softness", "Hard edge between light and shade, or a soft, wrapped one", 0f, 1f,
                () => _look.DiffuseSoftness, v => _look.DiffuseSoftness = v, Pct));
            AddSetting(ModSetting.Slider("ps_sky_fill", "Sky light", "Cool light from the sky above that fills in the shade", 0f, 1f,
                () => _look.SkyFill, v => _look.SkyFill = v, Pct));

            AddSetting(ModSetting.Slider("ps_area", "Area lights", "Soft light from glowing panels you place (below) and, if on, from the map's lamps (0 = off)", 0f, 2f,
                () => _look.AreaLights, v => _look.AreaLights = v, Pct));
            AddSetting(ModSetting.Toggle("ps_area_lamps", "Lamps as area lights", "The map's lamps light the walls and floor around them as round area lights",
                () => _look.LampAreaLights, v => _look.LampAreaLights = v));
            AddSetting(ModSetting.Slider("ps_area_lamp_size", "Lamp size", "Bigger = softer, wider light from each lamp", 0.05f, 1f,
                () => _look.LampSize, v => _look.LampSize = v, v => Mathf.RoundToInt(v * 100f) + " cm"));
            AddSetting(ModSetting.Button("ps_area_add", "Place area light", "A glowing panel at your right hand, shining where your hand points (PC: in front of you). Up to " + AreaLights.Max + "; the oldest goes",
                "Place", () => { AreaLights.AddAtHand(); if (_look.AreaLights < 0.01f) _look.AreaLights = 1f; }));
            AddSetting(ModSetting.Dropdown("ps_area_color", "Panel color", "Color of the next panel (Update applies it to the newest)",
                AreaLights.ColorNames, () => AreaLights.NewColor, v => AreaLights.NewColor = Mathf.Clamp(v, 0, AreaLights.ColorNames.Length - 1)));
            AddSetting(ModSetting.Color("ps_area_custom", "Custom panel color", "Used when Panel color is Custom",
                () => AreaLights.CustomColor, v => AreaLights.CustomColor = v));
            AddSetting(ModSetting.Slider("ps_area_w", "Panel width", "Width of the next panel", 0.1f, 4f,
                () => AreaLights.NewWidth, v => AreaLights.NewWidth = v, v => v.ToString("0.0") + " m"));
            AddSetting(ModSetting.Slider("ps_area_h", "Panel height", "Height of the next panel", 0.1f, 4f,
                () => AreaLights.NewHeight, v => AreaLights.NewHeight = v, v => v.ToString("0.0") + " m"));
            AddSetting(ModSetting.Slider("ps_area_bright", "Panel brightness", "How bright the next panel is", 0.2f, 6f,
                () => AreaLights.NewBrightness, v => AreaLights.NewBrightness = v, F2));
            AddSetting(ModSetting.Toggle("ps_area_two", "Shine both ways", "The panel lights both sides (off: only the side it faces)",
                () => AreaLights.NewTwoSided, v => AreaLights.NewTwoSided = v));
            AddSetting(ModSetting.Toggle("ps_area_show", "Show the panels", "Draw the glowing panels themselves (off: only their light)",
                () => AreaLights.ShowPanels, v => { AreaLights.ShowPanels = v; AreaLights.Refresh(); }));
            AddSetting(ModSetting.Button("ps_area_update", "Update newest panel", "Give the newest panel the color, size and brightness above", "Update",
                AreaLights.UpdateLast));
            AddSetting(ModSetting.Button("ps_area_undo", "Remove last panel", "Takes away the newest area light", "Remove", AreaLights.RemoveLast));
            AddSetting(ModSetting.Button("ps_area_clear", "Remove all panels", "Takes away every area light you placed", "Clear", AreaLights.RemoveAll));
            AddSetting(ModSetting.Info("ps_area_count", "Area lights placed", "Panels in the world right now", () => AreaLights.Count + " / " + AreaLights.Max));

            AddSetting(ModSetting.Slider("ps_sss", "Subsurface scattering", "Light soaks into skin and fur: softer shading, a warm glow at the shadow edge and light shining through thin parts (0 = off)", 0f, 1f,
                () => _look.Subsurface, v => _look.Subsurface = v, Pct));
            AddSetting(ModSetting.Toggle("ps_sss_players", "Only on players", "On: gorillas only (bodies and hands). Off: every surface (snow, leaves, wax look)",
                () => _look.SubsurfacePlayersOnly, v => _look.SubsurfacePlayersOnly = v));
            AddSetting(ModSetting.Slider("ps_sss_radius", "Scatter distance", "How far light spreads under the surface", 0f, 1f,
                () => _look.SubsurfaceRadius, v => _look.SubsurfaceRadius = v, Pct));
            AddSetting(ModSetting.Slider("ps_sss_trans", "Translucency", "The sun glowing through ears, hands and leaves when it is behind them", 0f, 1f,
                () => _look.Translucency, v => _look.Translucency = v, Pct));
            AddSetting(ModSetting.Color("ps_sss_color", "Scatter color", "The color light takes on under the surface (warm red for skin)",
                () => _look.SubsurfaceColor, v => _look.SubsurfaceColor = v));

            // Player shadows and depth of field.
            AddSetting(ModSetting.Slider("ps_pshadow", "Player shadows", "Soft shadows under every player's body and hands, falling from the sun when there is one", 0f, 1f,
                () => _look.PlayerShadows, v => _look.PlayerShadows = v, Pct));
            AddSetting(ModSetting.Slider("ps_pshadow_soft", "Shadow softness", "Crisp to very soft edges", 0f, 1f,
                () => _look.ShadowSoftness, v => _look.ShadowSoftness = v, Pct));
            AddSetting(ModSetting.Slider("ps_dof", "Depth of field", "Blurs what is out of focus, like a camera lens (best for the monitor view)", 0f, 1f,
                () => _look.FocusBlur, v => _look.FocusBlur = v, Pct));
            AddSetting(ModSetting.Toggle("ps_dof_auto", "Auto focus", "Focus on whatever is in the middle of the view",
                () => _look.AutoFocus, v => _look.AutoFocus = v));
            AddSetting(ModSetting.Slider("ps_dof_dist", "Focus distance", "Distance kept sharp when auto focus is off", 0.3f, 30f,
                () => _look.FocusDistance, v => _look.FocusDistance = v, M));

            // Volumetric clouds and VR performance.
            AddSetting(ModSetting.Slider("ps_clouds", "Volumetric clouds", "Real 3D clouds in the sky, lit by the sun (0 = off)", 0f, 1f,
                () => _look.Clouds, v => _look.Clouds = v, Pct));
            AddSetting(ModSetting.Slider("ps_cloud_height", "Cloud height", "Height of the cloud base above the map", 60f, 600f,
                () => _look.CloudHeight, v => _look.CloudHeight = v, M));
            AddSetting(ModSetting.Slider("ps_cloud_thick", "Cloud thickness", "Thin wisps to towering clouds", 40f, 400f,
                () => _look.CloudThickness, v => _look.CloudThickness = v, M));
            AddSetting(ModSetting.Slider("ps_cloud_speed", "Wind", "How fast the clouds drift", 0f, 1f,
                () => _look.CloudSpeed, v => _look.CloudSpeed = v, Pct));
            // Light glow and rain.
            AddSetting(ModSetting.Slider("ps_glow", "Light glow", "Smoky lit haze around every lamp and light, like light in fog (0 = off)", 0f, 1f,
                () => _look.LightGlow, v => _look.LightGlow = v, Pct));
            AddSetting(ModSetting.Slider("ps_glow_smoke", "Glow smoke", "Clear haze to thick, swirling smoke around the lights", 0f, 1f,
                () => _look.LightSmoke, v => _look.LightSmoke = v, Pct));
            AddSetting(ModSetting.Toggle("ps_wet_rain", "Wet when it rains", "Rain soaks the ground: darker, shiny floors and mirror puddles. Dries slowly after",
                () => _look.WetInRain, v => _look.WetInRain = v));
            AddSetting(ModSetting.Slider("ps_wet", "Wet ground", "Keep the ground wet even without rain (0 = only when it rains)", 0f, 1f,
                () => _look.Wetness, v => _look.Wetness = v, Pct));
            AddSetting(ModSetting.Slider("ps_puddles", "Puddles", "How much of the wet ground is mirror-like puddle", 0f, 1f,
                () => _look.Puddles, v => _look.Puddles = v, Pct));
            AddSetting(ModSetting.Toggle("ps_ripples", "Puddle ripples", "Raindrops ripple the puddle reflections",
                () => _look.Ripples, v => _look.Ripples = v));
            AddSetting(ModSetting.Info("ps_glow_status", "Lights & rain", "How many lights are glowing and how wet the world is",
                () => !IsActive ? "-" : _pass.GlowCount + " lights glowing · wet " + Mathf.RoundToInt(_pass.WetNow * 100f) + "%" +
                      (WetState.Raining ? " (raining)" : string.Empty)));

            AddSetting(ModSetting.Toggle("ps_temporal", "Temporal smoothing", "Blends each frame with the last ones like real ray-traced games: many more rays per pixel over time, no grain",
                () => _look.Temporal, v => _look.Temporal = v));
            AddSetting(ModSetting.Dropdown("ps_rt_res", "Ray resolution", "How many pixels the ray effects trace. Full is the sharpest and heaviest",
                RayResolutionNames, () => _look.RayResolution, v => _look.RayResolution = Mathf.Clamp(v, 0, RayResolutionNames.Length - 1)));
            AddSetting(ModSetting.Toggle("ps_vr_perf", "VR performance mode", "In VR: ray effects at a third of the size, at most Medium rays, fewer samples. Much smoother; turn off only on a very fast GPU",
                () => _look.VrPerformance, v => _look.VrPerformance = v));

            AddSetting(ModSetting.Button("ps_reset", "Reset to preset", "Put every slider back to the chosen preset", "Reset",
                () => ApplyPreset(_preset > 0 ? _preset : 1)));
        }

        private void Slider(string key, string title, string description, float min, float max,
            Func<float> get, Action<float> set, Func<float, string> format)
        {
            AddSetting(ModSetting.Slider(key, title, description, min, max, get, v =>
            {
                set(v);
                // Settings are loaded from the config at start: don't flip to Custom then.
                if (_applied > 0) _preset = 0;
            }, format));
        }

        private static string Pct(float v) { return Mathf.RoundToInt(v * 100f) + "%"; }
        private static string F2(float v) { return v.ToString("0.00"); }
        private static string M(float v) { return Mathf.RoundToInt(v) + " m"; }
        private static string Signed(float v) { return (v >= 0 ? "+" : "") + Mathf.RoundToInt(v * 100f); }

        public override void OnEnable()
        {
            _applied++;
            _pass.Failure = null; // turning it back on retries after an error
            if (PostShaders.Shader == null)
            {
                _status = PostShaders.Problem;
                ModKit.Notify("Shaders", PostShaders.Problem);
                return;
            }
            if (CompatibilityMode())
            {
                _status = "The game renders in URP compatibility mode, which this pass doesn't support yet.";
                Plugin.Log?.LogWarning("[Shaders] " + _status);
                ModKit.Notify("Shaders", _status);
                return;
            }
            if (!_hooked)
            {
                RenderPipelineManager.beginCameraRendering += OnBeginCamera;
                _hooked = true;
            }
            _status = "Running";
        }

        public override void OnDisable()
        {
            if (_hooked)
            {
                RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
                _hooked = false;
            }
            _pass.Dispose();
            _status = string.IsNullOrEmpty(PostShaders.Problem) ? "Off" : PostShaders.Problem;
        }

        /// <summary>True when URP runs without the render graph (then RecordRenderGraph is never called).</summary>
        private static bool CompatibilityMode()
        {
            try
            {
                RenderGraphSettings settings;
                return GraphicsSettings.TryGetRenderPipelineSettings(out settings) && settings != null &&
                       settings.enableRenderCompatibilityMode;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            try
            {
                if (camera == null || camera.cameraType != CameraType.Game || camera.targetTexture != null) return;
                UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
                if (data == null || data.renderType != CameraRenderType.Base) return;
                ScriptableRenderer renderer = data.scriptableRenderer;
                if (renderer == null || !_pass.Ready(PostShaders.Shader)) return;
                if (_pass.Failure != null)
                {
                    _status = "Stopped after an error (turn off and on to retry): " + _pass.Failure;
                    return;
                }
                renderer.EnqueuePass(_pass);
            }
            catch (Exception exception)
            {
                _status = "Error: " + exception.Message;
                Plugin.Log?.LogError("[Shaders] " + exception);
                RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
                _hooked = false;
            }
        }

        private void ApplyPreset(int index)
        {
            PostLook l = _look;
            PostLook d = new PostLook();
            // Start from defaults so presets never stack oddly.
            l.BloomIntensity = d.BloomIntensity; l.BloomThreshold = d.BloomThreshold; l.BloomSoftness = d.BloomSoftness;
            l.BloomRadius = d.BloomRadius; l.BloomTint = d.BloomTint; l.Sharpen = d.Sharpen; l.Exposure = d.Exposure;
            l.Contrast = d.Contrast; l.Saturation = d.Saturation; l.Vibrance = d.Vibrance; l.Temperature = d.Temperature;
            l.Tint = d.Tint; l.ShadowTint = d.ShadowTint; l.HighlightTint = d.HighlightTint; l.SplitStrength = d.SplitStrength;
            l.Vignette = d.Vignette; l.VignetteColor = d.VignetteColor; l.ChromaticAberration = d.ChromaticAberration;
            l.FilmGrain = d.FilmGrain; l.Tonemap = d.Tonemap;
            l.Fog = d.Fog; l.FogColor = d.FogColor; l.FogDensity = d.FogDensity; l.FogStart = d.FogStart;
            l.FogDistance = d.FogDistance; l.FogShape = d.FogShape; l.FogHeight = d.FogHeight;
            l.FogHeightFade = d.FogHeightFade; l.FogSky = d.FogSky;

            switch (index)
            {
                case 1: // Frosted Dusk: orange sky, violet-blue snow, glowing and crisp
                    l.BloomIntensity = 0.85f; l.BloomThreshold = 0.72f; l.BloomRadius = 0.8f;
                    l.BloomTint = new Color(1f, 0.92f, 1f, 1f);
                    l.Sharpen = 0.45f; l.Exposure = 0.08f; l.Contrast = 1.14f;
                    l.Saturation = 1.28f; l.Vibrance = 0.35f; l.Temperature = -0.12f; l.Tint = 0.12f;
                    l.ShadowTint = PostPass.TintFrom(new Color(0.34f, 0.3f, 0.95f));
                    l.HighlightTint = PostPass.TintFrom(new Color(1f, 0.72f, 0.5f));
                    l.SplitStrength = 0.45f;
                    l.Vignette = 0.3f; l.VignetteColor = new Color(0.08f, 0.04f, 0.16f, 1f);
                    l.ChromaticAberration = 0.12f; l.FilmGrain = 0.04f;
                    l.Fog = true; l.FogShape = 2; l.FogColor = new Color(0.5f, 0.46f, 0.78f, 1f);
                    l.FogDensity = 0.35f; l.FogStart = 8f; l.FogDistance = 140f;
                    l.FogHeight = 6f; l.FogHeightFade = 14f; l.FogSky = 0.12f;
                    break;
                case 2: // Vivid
                    l.BloomIntensity = 0.5f; l.Sharpen = 0.5f; l.Contrast = 1.15f; l.Saturation = 1.35f; l.Vibrance = 0.45f;
                    l.Vignette = 0.15f;
                    break;
                case 3: // Cinematic: teal shadows, orange highlights
                    l.BloomIntensity = 0.45f; l.Sharpen = 0.3f; l.Contrast = 1.2f; l.Saturation = 1.05f;
                    l.ShadowTint = PostPass.TintFrom(new Color(0.2f, 0.55f, 0.65f));
                    l.HighlightTint = PostPass.TintFrom(new Color(1f, 0.66f, 0.38f));
                    l.SplitStrength = 0.55f; l.Tonemap = true; l.Exposure = 0.2f;
                    l.Vignette = 0.4f; l.FilmGrain = 0.2f; l.ChromaticAberration = 0.15f;
                    break;
                case 4: // Soft Glow
                    l.BloomIntensity = 1.4f; l.BloomThreshold = 0.6f; l.BloomRadius = 1f; l.Sharpen = 0.1f;
                    l.Contrast = 0.98f; l.Saturation = 1.1f; l.Temperature = 0.1f; l.Vignette = 0.2f;
                    break;
                case 5: // Crisp & Clean
                    l.BloomIntensity = 0.2f; l.Sharpen = 0.8f; l.Contrast = 1.1f; l.Saturation = 1.1f; l.Vibrance = 0.2f;
                    l.Vignette = 0f;
                    break;
                case 6: // Neon Night
                    l.BloomIntensity = 1.6f; l.BloomThreshold = 0.55f; l.Sharpen = 0.35f; l.Contrast = 1.22f;
                    l.Saturation = 1.5f; l.Vibrance = 0.4f; l.Exposure = -0.1f;
                    l.ShadowTint = PostPass.TintFrom(new Color(0.55f, 0.2f, 0.95f));
                    l.HighlightTint = PostPass.TintFrom(new Color(0.2f, 0.95f, 1f));
                    l.SplitStrength = 0.6f; l.Vignette = 0.45f; l.VignetteColor = new Color(0.1f, 0f, 0.2f, 1f);
                    l.ChromaticAberration = 0.3f;
                    l.Fog = true; l.FogShape = 0; l.FogColor = new Color(0.28f, 0.12f, 0.45f, 1f);
                    l.FogDensity = 0.45f; l.FogStart = 4f; l.FogDistance = 90f; l.FogSky = 0.3f;
                    break;
                case 7: // Epic (RTX): the "RTX shaders" look. Shiny reflective floors,
                        // ray-traced light, sun shafts, filmic and punchy, bright and crisp.
                    l.BloomIntensity = 0.9f; l.BloomThreshold = 0.75f; l.BloomRadius = 0.85f;
                    l.BloomTint = new Color(1f, 0.95f, 0.88f, 1f);
                    l.Sharpen = 0.6f; l.Exposure = 0.35f; l.Contrast = 1.16f;
                    l.Saturation = 1.3f; l.Vibrance = 0.4f; l.Temperature = 0.08f;
                    l.ShadowTint = PostPass.TintFrom(new Color(0.35f, 0.45f, 0.9f));
                    l.HighlightTint = PostPass.TintFrom(new Color(1f, 0.82f, 0.6f));
                    l.SplitStrength = 0.3f; l.Tonemap = true;
                    l.Vignette = 0.22f; l.ChromaticAberration = 0.06f;
                    // This one look also switches the ray tracing on.
                    l.RayTracing = true; l.RayBounce = 1.1f; l.RayShadows = 0.5f; l.RayLength = 2.5f;
                    l.Reflections = 0.9f; l.ReflectWalls = 0.1f; l.SunRays = 0.7f;
                    l.PlayerShadows = 0.9f; l.ShadowSoftness = 0.45f;
                    l.Clouds = 0.5f;
                    l.LightGlow = 0.45f; l.LightSmoke = 0.6f;
                    // Lighting: sun + sky shading, lamps as soft area lights, soft gorillas.
                    l.Diffuse = 0.5f; l.DiffuseSoftness = 0.35f; l.SkyFill = 0.5f;
                    l.AreaLights = 1f; l.LampAreaLights = true;
                    l.Subsurface = 0.5f; l.SubsurfacePlayersOnly = true;
                    break;
            }
        }
    }
}
