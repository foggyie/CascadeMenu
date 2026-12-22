using System;
using System.Globalization;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Visual.Shaders;
using NonsenseMenu.Mods.Visual.World;
using NonsenseMenu.UI;
using UnityEngine;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// The World tab, laid out like a shader panel: five sub-tabs, each with
    /// several boxed cards side by side, and small uppercase sub-headers with
    /// divider lines inside each card. Every row reads <see cref="WorldFx.S"/>
    /// live, so presets repaint the page in place.
    /// </summary>
    internal static class WorldPage
    {
        internal const string Tag = "nonsense.world";

        private const string TabPresets = "Theme Presets";
        private const string TabLighting = "Lighting";
        private const string TabAtmosphere = "Atmosphere";
        private const string TabShaders = "Shaders";
        private const string TabSky = "Sky & Weather";

        private static readonly Color[] FogPalette =
        {
            new Color(0.72f, 0.78f, 0.86f, 1f), new Color(0.92f, 0.94f, 0.98f, 1f), new Color(0.16f, 0.20f, 0.28f, 1f),
            new Color(0.62f, 0.68f, 0.64f, 1f), new Color(1f, 0.74f, 0.50f, 1f), new Color(0.30f, 0.10f, 0.45f, 1f),
            new Color(0.85f, 0.55f, 0.65f, 1f), new Color(0.05f, 0.05f, 0.07f, 1f)
        };

        private static readonly Color[] TintPalette =
        {
            Color.white, new Color(1f, 0.90f, 0.78f, 1f), new Color(0.82f, 0.90f, 1f, 1f), new Color(0.90f, 1f, 0.92f, 1f),
            new Color(1f, 0.85f, 0.95f, 1f), new Color(0.85f, 0.75f, 1f, 1f), new Color(1f, 0.78f, 0.55f, 1f),
            new Color(0.60f, 0.95f, 1f, 1f)
        };

        private static readonly Color[] ToneShadowPalette =
        {
            new Color(0.20f, 0.45f, 0.75f, 1f), new Color(0.20f, 0.55f, 0.60f, 1f), new Color(0.50f, 0.20f, 0.90f, 1f),
            new Color(0.15f, 0.50f, 0.30f, 1f), new Color(0.70f, 0.20f, 0.40f, 1f), new Color(0.40f, 0.30f, 0.20f, 1f),
            new Color(0.10f, 0.10f, 0.30f, 1f), new Color(0.35f, 0.35f, 0.40f, 1f)
        };

        private static readonly Color[] AmbientPalette =
        {
            new Color(0.62f, 0.70f, 0.90f, 1f), new Color(1f, 0.80f, 0.60f, 1f), new Color(0.25f, 0.30f, 0.55f, 1f),
            new Color(0.55f, 0.85f, 0.60f, 1f), new Color(0.90f, 0.55f, 0.90f, 1f), new Color(0.30f, 0.26f, 0.22f, 1f),
            new Color(0.95f, 0.95f, 0.95f, 1f), new Color(0.10f, 0.10f, 0.14f, 1f)
        };

        private static readonly Color[] BoltPalette =
        {
            new Color(0.78f, 0.86f, 1f, 1f), Color.white, new Color(0.75f, 0.55f, 1f, 1f), new Color(1f, 0.9f, 0.5f, 1f),
            new Color(1f, 0.45f, 0.45f, 1f), new Color(0.45f, 1f, 0.7f, 1f), new Color(0.4f, 0.8f, 1f, 1f), new Color(1f, 0.5f, 0.9f, 1f)
        };

        private static readonly Color[] VignettePalette =
        {
            Color.black, new Color(0.10f, 0.05f, 0.15f, 1f), new Color(0.05f, 0.10f, 0.20f, 1f), new Color(0.25f, 0.05f, 0.05f, 1f),
            new Color(0.20f, 0.12f, 0.05f, 1f), new Color(0.05f, 0.15f, 0.10f, 1f), new Color(0.3f, 0.3f, 0.35f, 1f), Color.white
        };

        private static WorldFxSettings S
        {
            get { return WorldFx.S; }
        }

        internal static NonsensePage Build(NonsenseMenuBehaviour menu)
        {
            WorldFx.EnsureLoaded();

            var page = new NonsensePage("World", "Time, fog, shaders, weather and lightning", NonsenseIcon.Palette);
            page.Tag = Tag;

            // Theme Presets
            BuildOverview(page);
            BuildPresets(page);
            // Lighting
            BuildTime(page);
            BuildAmbient(page);
            // Atmosphere
            BuildRealFog(page);
            BuildFog(page);
            // Shaders
            BuildRealShaders(page);
            BuildColorCorrection(page);
            BuildToning(page);
            BuildLens(page);
            // Sky & Weather
            BuildWeather(page);
            BuildSplashes(page);
            BuildWetAndGlow(page);
            BuildLightning(page);
            // World mods (World FX, Shaders, fog and weather switches), each in the tab it belongs to.
            ModRegistry.AppendLayout(page, menu, "World", true);
            return page;
        }

        // -----------------------------------------------------------------
        // Theme Presets
        // -----------------------------------------------------------------

        private static void BuildOverview(NonsensePage page)
        {
            page.Section("World FX", "Everything here is local: only your game changes").InTab(TabPresets)
                .Toggle("Enable World FX", "Master switch. Off restores the game's own sky, fog and colors",
                    () => WorldFxMod.IsOn, WorldFxMod.SetOn)
                .LiveLabel("Status", "What is running right now", WorldFxMod.Status, () => WorldFxMod.IsOn)
                .LiveLabel("Time of day", "The game's lighting slot you are seeing",
                    () =>
                    {
                        WorldFxMod mod = WorldFxMod.Instance;
                        float t = mod != null && WorldFxMod.IsOn ? mod.Clock.LiveTime : -1f;
                        return t < 0f ? "Game default" : WorldTime.SlotName(t);
                    })
                .LiveLabel("Last error", "If something does not work, the reason shows here",
                    () => string.IsNullOrEmpty(WorldFxMod.LastError) ? "None" : WorldFxMod.LastError,
                    () => !string.IsNullOrEmpty(WorldFxMod.LastError))
                .Button("Reset everything", "Put every World FX value back to its default", "Reset",
                    WorldFxPresets.Reset, false);
        }

        private static void BuildPresets(NonsensePage page)
        {
            NonsenseSection section = page.Section("Presets", "One click looks. Turns World FX on").InTab(TabPresets);
            for (int i = 0; i < WorldFxPresets.Names.Length; i++)
            {
                int index = i;
                section.Button(WorldFxPresets.Names[i], WorldFxPresets.Descriptions[i], "Apply",
                    () => WorldFxPresets.Apply(index), true);
            }
        }

        // -----------------------------------------------------------------
        // Lighting
        // -----------------------------------------------------------------

        private static void BuildTime(NonsensePage page)
        {
            page.Section("Lighting Override", "Gorilla Tag's day cycle, smoothly blended").InTab(TabLighting)
                .Subheader("Time & Exposure")
                .Toggle("Clock Time", "Off follows the server clock like normal",
                    () => S.TimeOverride, v => { S.TimeOverride = v; Live(v); })
                .Dropdown("Clock", "Fixed time, your PC's clock, or a fast day-night loop", WorldTime.ModeNames,
                    () => S.TimeMode, v => { S.TimeMode = Mathf.Clamp(v, 0, 2); TimeOn(); })
                .Slider("Time", "Where in the day cycle you are", 0f, 1f,
                    () => S.TimeOfDay, v => { S.TimeOfDay = v; TimeOn(); }, WorldTime.SlotName)
                .Slider("Cycle length", "Real minutes for one full day in Fast cycle", 0.5f, 60f,
                    () => S.CycleMinutes, v => { S.CycleMinutes = v; TimeOn(); }, v => N(v, "0.#") + " min")
                .Slider("Exposure", "Overall brightness in stops", -3f, 1f,
                    () => S.Exposure, v => { S.Exposure = v; TimeOn(); }, v => N(v, "+0.00;-0.00;0"))
                .Subheader("Date & Season")
                .Toggle("Override season", "Season changes how long day and night last",
                    () => S.SeasonOverride, v => { S.SeasonOverride = v; Live(v); })
                .Dropdown("Season", "Pick one, or follow today's real date", WorldTime.SeasonNames,
                    () => S.Season, v => { S.Season = Mathf.Clamp(v, 0, 4); Live(); })
                .LiveLabel("Today", "Your real date and the season it maps to",
                    () => DateTime.Now.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture) + " · " +
                          WorldTime.SeasonFromDate(DateTime.Now));
        }

        private static void BuildAmbient(NonsensePage page)
        {
            page.Section("Environment", "Ambient light on players, props and cosmetics").InTab(TabLighting)
                .Subheader("Ambient")
                .Toggle("Ambient Colors", "Three-tone ambient light: sky, horizon and ground",
                    () => S.AmbientOverride, v => { S.AmbientOverride = v; Live(v); })
                .Slider("Strength", "How strongly the ambient colors light things", 0f, 3f,
                    () => S.AmbientIntensity, v => { S.AmbientIntensity = v; AmbientOn(); }, v => N(v, "0.00") + "x")
                .Subheader("Colors")
                .Swatches("Sky", "Light coming from above", AmbientPalette,
                    i => { S.AmbientSky = AmbientPalette[i]; AmbientOn(); })
                .Swatches("Horizon", "Light from the sides", AmbientPalette,
                    i => { S.AmbientEquator = AmbientPalette[i]; AmbientOn(); })
                .Swatches("Ground", "Bounce light from below", AmbientPalette,
                    i => { S.AmbientGround = AmbientPalette[i]; AmbientOn(); });
        }

        // -----------------------------------------------------------------
        // Atmosphere
        // -----------------------------------------------------------------

        private static void BuildFog(NonsensePage page)
        {
            page.Section("Game fog", "The game's own ground fog. Its Distance style only shows on surfaces whose shaders support Unity fog; Real fog above always shows").InTab(TabAtmosphere)
                .Toggle("Enable Fog", "Off puts the map's own fog back",
                    () => S.FogEnabled, v => { S.FogEnabled = v; Live(v); })
                .Dropdown("Fog Style", "Ground fog hugs the floor, distance fog fades the horizon", WorldLook.FogStyleNames,
                    () => S.FogStyle, v => { S.FogStyle = Mathf.Clamp(v, 0, 2); FogOn(); })
                .Subheader("Shape")
                .Slider("Density", "How thick the fog is", 0f, 1f,
                    () => S.FogDensity, v => { S.FogDensity = v; FogOn(); }, Pct)
                .Slider("Distance", "Metres until the fog is fully solid", 5f, 300f,
                    () => S.FogDistance, v => { S.FogDistance = v; FogOn(); }, v => N(v, "0") + " m")
                .Slider("Height", "World height the ground fog rises to", -20f, 120f,
                    () => S.FogHeight, v => { S.FogHeight = v; FogOn(); }, v => N(v, "0") + " m")
                .Slider("Height Fade", "How softly the fog top blends out", 1f, 80f,
                    () => S.FogHeightFade, v => { S.FogHeightFade = v; FogOn(); }, v => N(v, "0") + " m")
                .Subheader("Color")
                .ColorWheel("Atmosphere Color", "Fog tint",
                    () => S.FogColor, c => { S.FogColor = c; FogOn(); })
                .Swatches("Quick colors", "Mist, snow, storm, forest, sunset, neon, rose, void", FogPalette,
                    i => { S.FogColor = FogPalette[i]; FogOn(); });

            page.Section("Glow & Haze", "Soft colored light over the whole view").InTab(TabAtmosphere)
                .Toggle("Enable Haze", "Lifts the shadows with a soft glow, like sunlit air",
                    () => S.Haze, v => { S.Haze = v; Live(v); })
                .Slider("Amount", "How strong the haze is", 0f, 1f,
                    () => S.HazeAmount, v => { S.HazeAmount = v; HazeOn(); }, Pct)
                .Swatches("Haze color", "Color of the glow", TintPalette,
                    i => { S.HazeColor = TintPalette[i]; HazeOn(); });
        }

        // -----------------------------------------------------------------
        // Shaders
        // -----------------------------------------------------------------

        private static void BuildColorCorrection(NonsensePage page)
        {
            page.Section("Basic color layers", "Simple tint layers (no bloom or sharpening). Use Real shaders above when you can").InTab(TabShaders)
                .Toggle("Enable basic layers", "Turns the basic layers below on or off",
                    () => S.PostEnabled, v => { S.PostEnabled = v; Live(v); })
                .Subheader("Vibrance & Contrast")
                .Slider("Vibrance", "Deeper, more saturated color", 0f, 100f,
                    () => S.Vibrance, v => { S.Vibrance = v; GradeOn(); }, v => N(v, "0"))
                .Slider("Contrast", "Flatter (-) or punchier (+)", -100f, 100f,
                    () => S.Contrast, v => { S.Contrast = v; GradeOn(); }, Signed)
                .Subheader("White Balance")
                .Slider("Temperature", "Cool blue to warm orange", -100f, 100f,
                    () => S.Temperature, v => { S.Temperature = v; GradeOn(); }, Signed)
                .Slider("Tint", "Green to magenta", -100f, 100f,
                    () => S.Tint, v => { S.Tint = v; GradeOn(); }, Signed)
                .Subheader("Color Filter")
                .ColorWheel("Filter", "Multiplies the whole view by this color",
                    () => S.ColorFilter, c => { S.ColorFilter = c; GradeOn(); })
                .Swatches("Quick filters", "Neutral, warm, cold, forest, rose, violet, amber, ice", TintPalette,
                    i => { S.ColorFilter = TintPalette[i]; GradeOn(); });
        }

        private static void BuildToning(NonsensePage page)
        {
            page.Section("Color Grading", "Separate colors for shadows and highlights").InTab(TabShaders)
                .Toggle("Split Toning", "Teal-and-orange style grading",
                    () => S.SplitToning, v => { S.SplitToning = v; Live(v); })
                .Swatches("Shadows", "Color pushed into dark areas", ToneShadowPalette,
                    i => { S.SplitShadows = ToneShadowPalette[i]; SplitOn(); })
                .Swatches("Highlights", "Color pushed into bright areas", TintPalette,
                    i => { S.SplitHighlights = TintPalette[i]; SplitOn(); })
                .Slider("Balance", "Favor shadows (-) or highlights (+)", -100f, 100f,
                    () => S.SplitBalance, v => { S.SplitBalance = v; SplitOn(); }, Signed);
        }

        private static void BuildLens(NonsensePage page)
        {
            page.Section("Lens", "Camera effects at the edges of your view").InTab(TabShaders)
                .Subheader("Vignette")
                .Toggle("Enable Vignette", "Darkens the screen edges",
                    () => S.Vignette, v => { S.Vignette = v; Live(v); })
                .Slider("Strength", "How dark the edges get", 0f, 1f,
                    () => S.VignetteIntensity, v => { S.VignetteIntensity = v; VignetteOn(); }, Pct)
                .Swatches("Color", "Edge color", VignettePalette,
                    i => { S.VignetteColor = VignettePalette[i]; VignetteOn(); })
                .Subheader("Film")
                .Slider("Film Grain", "Moving cinematic noise", 0f, 1f,
                    () => S.FilmGrain, v => { S.FilmGrain = v; GradeOn(); }, Pct);
        }

        // -----------------------------------------------------------------
        // Real shaders (the Shaders mod: compiled post-processing)
        // -----------------------------------------------------------------

        private static PostLook L
        {
            get { return PostShadersMod.Instance != null ? PostShadersMod.Instance.Look : new PostLook(); }
        }

        /// <summary>A real-shader value changed here: run the Shaders mod and mark it Custom.</summary>
        private static void Real()
        {
            if (!PostShadersMod.IsOn) PostShadersMod.SetOn(true);
            PostShadersMod.Instance?.Touched();
        }

        private static string RealStatus()
        {
            if (!string.IsNullOrEmpty(PostShaders.Problem)) return PostShaders.Problem;
            if (!PostShadersMod.IsOn) return "Off";
            return PostShadersMod.Instance != null ? PostShadersMod.Instance.StatusText : "Off";
        }

        private static void BuildRealShaders(NonsensePage page)
        {
            page.Section("Real shaders", "ReShade-style: real bloom, sharpening, color grading and lens effects on the GPU").InTab(TabShaders)
                .Toggle("Enable real shaders", "Runs the compiled screen shaders (headset and monitor)",
                    () => PostShadersMod.IsOn, PostShadersMod.SetOn)
                .LiveLabel("Status", "Running, off, or what is missing", RealStatus,
                    () => !string.IsNullOrEmpty(PostShaders.Problem))
                .Dropdown("Look", "A finished look. Moving a slider below makes it Custom",
                    PostShadersMod.Presets,
                    () => PostShadersMod.Instance != null ? PostShadersMod.Instance.Preset : 0,
                    v =>
                    {
                        if (!PostShadersMod.IsOn) PostShadersMod.SetOn(true);
                        PostShadersMod.Instance?.ChoosePreset(v);
                    })
                .Subheader("Glow & Detail")
                .Slider("Bloom", "Glow around bright things (snow, sky, lights)", 0f, 3f,
                    () => L.BloomIntensity, v => { L.BloomIntensity = v; Real(); }, Pct)
                .Slider("Bloom threshold", "How bright something has to be to glow", 0.2f, 1.5f,
                    () => L.BloomThreshold, v => { L.BloomThreshold = v; Real(); }, v => N(v, "0.00"))
                .Slider("Bloom size", "Tight glow to big, soft glow", 0f, 1f,
                    () => L.BloomRadius, v => { L.BloomRadius = v; Real(); }, Pct)
                .Slider("Sharpen", "Crisper edges and detail, without halos", 0f, 1f,
                    () => L.Sharpen, v => { L.Sharpen = v; Real(); }, Pct)
                .Subheader("Color")
                .Slider("Exposure", "Overall brightness in stops", -2f, 2f,
                    () => L.Exposure, v => { L.Exposure = v; Real(); }, v => N(v, "+0.00;-0.00;0"))
                .Slider("Contrast", "Flatter to punchier", 0.5f, 1.6f,
                    () => L.Contrast, v => { L.Contrast = v; Real(); }, v => N(v, "0.00"))
                .Slider("Saturation", "Grey to very colorful", 0f, 2f,
                    () => L.Saturation, v => { L.Saturation = v; Real(); }, Pct)
                .Slider("Vibrance", "Boosts dull colors more than strong ones", -1f, 1f,
                    () => L.Vibrance, v => { L.Vibrance = v; Real(); }, Pct)
                .Slider("Temperature", "Cool blue to warm orange", -1f, 1f,
                    () => L.Temperature, v => { L.Temperature = v; Real(); }, v => Signed(v * 100f))
                .Slider("Tint", "Green to magenta", -1f, 1f,
                    () => L.Tint, v => { L.Tint = v; Real(); }, v => Signed(v * 100f))
                .Slider("Split toning", "Separate colors for shadows and highlights (colors come from the Look)", 0f, 1f,
                    () => L.SplitStrength, v => { L.SplitStrength = v; Real(); }, Pct)
                .Toggle("Filmic tone mapping", "Rolls off bright areas like a film camera (ACES)",
                    () => L.Tonemap, v => { L.Tonemap = v; Real(); })
                .Subheader("Lens")
                .Slider("Vignette", "Darker edges", 0f, 1f,
                    () => L.Vignette, v => { L.Vignette = v; Real(); }, Pct)
                .Slider("Chromatic aberration", "Color fringing toward the edges", 0f, 1f,
                    () => L.ChromaticAberration, v => { L.ChromaticAberration = v; Real(); }, Pct)
                .Slider("Film grain", "Fine moving noise", 0f, 1f,
                    () => L.FilmGrain, v => { L.FilmGrain = v; Real(); }, Pct);

            // Ray tracing: its own switch, the Look presets leave it alone.
            page.Section("Ray tracing", "Screen-space ray tracing (like ReShade RTGI): rays marched through the depth buffer").InTab(TabShaders)
                .Button("Epic (RTX) look", "One click: reflections, ray-traced light, sun rays and the punchy RTX-shader look", "Apply",
                    () => { if (!PostShadersMod.IsOn) PostShadersMod.SetOn(true); PostShadersMod.Instance?.ChoosePreset(7); })
                .Toggle("Enable ray tracing", "Reflections, bounce light and soft contact shadows. Turns on Real shaders too",
                    () => PostShadersMod.IsOn && L.RayTracing, v => { L.RayTracing = v; Ray(); })
                .Dropdown("Quality", "More rays = smoother light, slower. Low or Medium for VR", PostShadersMod.RayQualityNames,
                    () => L.RayQuality, v => { L.RayQuality = v; L.RayTracing = true; Ray(); })
                .Toggle("Temporal smoothing", "Blends each frame with the last ones like real ray-traced games: many more rays over time, no grain",
                    () => L.Temporal, v => { L.Temporal = v; Ray(); })
                .Dropdown("Ray resolution", "How many pixels the ray effects trace. Full is the sharpest and heaviest", PostShadersMod.RayResolutionNames,
                    () => L.RayResolution, v => { L.RayResolution = Mathf.Clamp(v, 0, PostShadersMod.RayResolutionNames.Length - 1); Ray(); })
                .Toggle("VR performance mode", "In VR: ray effects at a third of the size, at most Medium rays, fewer samples. Much smoother",
                    () => L.VrPerformance, v => { L.VrPerformance = v; Ray(); })
                .Slider("Bounce light", "Light picks up the color of what it bounced off", 0f, 2f,
                    () => L.RayBounce, v => { L.RayBounce = v; L.RayTracing = true; Ray(); }, Pct)
                .Slider("Ray-traced shadows", "Soft shadows in corners and under objects (ambient occlusion)", 0f, 1f,
                    () => L.RayShadows, v => { L.RayShadows = v; L.RayTracing = true; Ray(); }, Pct)
                .Slider("Reflections", "Floors mirror the world, strongest at low angles", 0f, 1.5f,
                    () => L.Reflections, v => { L.Reflections = v; L.RayTracing = true; Ray(); }, Pct)
                .Slider("Shiny walls", "0 = only floors reflect; higher = walls and objects too", 0f, 1f,
                    () => L.ReflectWalls, v => { L.ReflectWalls = v; L.RayTracing = true; Ray(); }, Pct)
                .Slider("Ray length", "Short = tight detail, long = room-scale light", 0.5f, 8f,
                    () => L.RayLength, v => { L.RayLength = v; L.RayTracing = true; Ray(); }, v => N(v, "0.0") + " m")
                .Subheader("Player shadows")
                .Slider("Player shadows", "Soft shadows under every player's body and hands (ray traced against each player)", 0f, 1f,
                    () => L.PlayerShadows, v => { L.PlayerShadows = v; Ray(); }, Pct)
                .Slider("Shadow softness", "Crisp to very soft edges", 0f, 1f,
                    () => L.ShadowSoftness, v => { L.ShadowSoftness = v; Ray(); }, Pct)
                .Subheader("Volumetric clouds")
                .Slider("Clouds", "Real 3D clouds in the sky, lit by the sun (0 = off)", 0f, 1f,
                    () => L.Clouds, v => { L.Clouds = v; Ray(); }, Pct)
                .Slider("Cloud height", "Height of the cloud base above the map", 60f, 600f,
                    () => L.CloudHeight, v => { L.CloudHeight = v; Ray(); }, v => N(v, "0") + " m")
                .Slider("Cloud thickness", "Thin wisps to towering clouds", 40f, 400f,
                    () => L.CloudThickness, v => { L.CloudThickness = v; Ray(); }, v => N(v, "0") + " m")
                .Slider("Wind", "How fast the clouds drift", 0f, 1f,
                    () => L.CloudSpeed, v => { L.CloudSpeed = v; Ray(); }, Pct)
                .Subheader("Depth of field")
                .Slider("Background blur", "Blurs what is out of focus, like a camera lens (best for the monitor view)", 0f, 1f,
                    () => L.FocusBlur, v => { L.FocusBlur = v; Ray(); }, Pct)
                .Toggle("Auto focus", "Focus on whatever is in the middle of the view",
                    () => L.AutoFocus, v => { L.AutoFocus = v; Ray(); })
                .Slider("Focus distance", "Distance kept sharp when auto focus is off", 0.3f, 30f,
                    () => L.FocusDistance, v => { L.FocusDistance = v; L.AutoFocus = false; Ray(); }, v => N(v, "0.0") + " m")
                .Subheader("Sun")
                .Slider("Sun rays", "Light shafts from the sun past trees and buildings", 0f, 1f,
                    () => L.SunRays, v => { L.SunRays = v; Ray(); }, Pct)
                .LiveLabel("Sun", "The light the sun rays come from",
                    () => L.SunRays <= 0.001f ? "Off" : PostShadersMod.Instance != null && PostShadersMod.Instance.NoSun ? "This map has no sun light" : "Found",
                    () => PostShadersMod.Instance != null && PostShadersMod.Instance.NoSun && L.SunRays > 0.001f);
        }

        /// <summary>A ray-tracing value changed: run Real shaders and save, without making the Look Custom.</summary>
        private static void Ray()
        {
            if (!PostShadersMod.IsOn) PostShadersMod.SetOn(true);
            PostShadersMod.Instance?.SaveNow();
        }

        private static void BuildRealFog(NonsensePage page)
        {
            page.Section("Real fog", "Fog from the scene depth (part of Real shaders): works on every map").InTab(TabAtmosphere)
                .Toggle("Enable real fog", "Turns on Real shaders too",
                    () => PostShadersMod.IsOn && L.Fog, v => { L.Fog = v; if (v) Real(); else PostShadersMod.Instance?.Touched(); })
                .Dropdown("Shape", "Fade the distance, hug the ground, or both", PostShadersMod.FogShapeNames,
                    () => L.FogShape, v => { L.FogShape = Mathf.Clamp(v, 0, 2); L.Fog = true; Real(); })
                .Subheader("Shape")
                .Slider("Density", "How thick the fog is", 0f, 1f,
                    () => L.FogDensity, v => { L.FogDensity = v; L.Fog = true; Real(); }, Pct)
                .Slider("Start", "Clear air around you before the fog begins", 0f, 60f,
                    () => L.FogStart, v => { L.FogStart = v; L.Fog = true; Real(); }, v => N(v, "0") + " m")
                .Slider("Distance", "How far until it is almost solid", 10f, 400f,
                    () => L.FogDistance, v => { L.FogDistance = v; L.Fog = true; Real(); }, v => N(v, "0") + " m")
                .Slider("Ground height", "World height the ground fog reaches (Ground / Both)", -10f, 80f,
                    () => L.FogHeight, v => { L.FogHeight = v; L.Fog = true; Real(); }, v => N(v, "0") + " m")
                .Slider("Ground softness", "How softly the top of the ground fog fades", 1f, 60f,
                    () => L.FogHeightFade, v => { L.FogHeightFade = v; L.Fog = true; Real(); }, v => N(v, "0") + " m")
                .Slider("Sky", "How much the fog covers the sky", 0f, 1f,
                    () => L.FogSky, v => { L.FogSky = v; L.Fog = true; Real(); }, Pct)
                .Subheader("Color")
                .ColorWheel("Fog color", "Color of the fog",
                    () => L.FogColor, c => { L.FogColor = c; L.Fog = true; Real(); })
                .Swatches("Quick colors", "Mist, snow, storm, forest, sunset, neon, rose, void", FogPalette,
                    i => { L.FogColor = FogPalette[i]; L.Fog = true; Real(); });
        }

        // -----------------------------------------------------------------
        // Sky & Weather
        // -----------------------------------------------------------------

        private static void BuildWeather(NonsensePage page)
        {
            page.Section("Weather", "Raycast weather: drops hit roofs, trees and the ground").InTab(TabSky)
                .Toggle("Enable Weather", "Falls around you wherever you go",
                    () => S.WeatherEnabled, v => { S.WeatherEnabled = v; Live(v); })
                .Dropdown("Preset", "What falls from the sky", WorldWeather.KindNames,
                    () => S.WeatherType, v => { S.WeatherType = Mathf.Clamp(v, 0, WorldWeather.KindNames.Length - 1); WeatherOn(); })
                .Subheader("Precipitation")
                .Slider("Intensity", "How much falls", 0.1f, 2.5f,
                    () => S.WeatherIntensity, v => { S.WeatherIntensity = v; WeatherOn(); }, v => N(v, "0.00") + "x")
                .Slider("Area", "Radius around you", 6f, 40f,
                    () => S.WeatherArea, v => { S.WeatherArea = v; WeatherOn(); }, v => N(v, "0") + " m")
                .Slider("Height", "Spawn height above your head", 6f, 45f,
                    () => S.WeatherHeight, v => { S.WeatherHeight = v; WeatherOn(); }, v => N(v, "0") + " m")
                .Slider("Speed", "Multiplier on the preset's fall speed", 0.25f, 3f,
                    () => S.WeatherSpeed, v => { S.WeatherSpeed = v; WeatherOn(); }, v => N(v, "0.00") + "x")
                .Slider("Size", "Drop and flake size", 0.25f, 3f,
                    () => S.WeatherSize, v => { S.WeatherSize = v; WeatherOn(); }, v => N(v, "0.00") + "x")
                .Subheader("Wind")
                .Slider("Wind Strength", "Pushes everything sideways", 0f, 15f,
                    () => S.WindStrength, v => { S.WindStrength = v; WeatherOn(); }, v => N(v, "0.0") + " m/s")
                .Slider("Wind Angle", "Direction the wind blows toward", 0f, 360f,
                    () => S.WindAngle, v => { S.WindAngle = v; WeatherOn(); }, v => N(v, "0") + "°")
                .Subheader("Collision")
                .Toggle("Collide With World", "Raycasts each drop so it stops on surfaces",
                    () => S.WeatherCollisions, v => { S.WeatherCollisions = v; WeatherOn(); })
                .Dropdown("Quality", "Exact raycasts every frame; Balanced caches them", WorldWeather.QualityNames,
                    () => S.CollisionQuality, v => { S.CollisionQuality = Mathf.Clamp(v, 0, 2); Live(); })
                .Toggle("Splashes", "Rain bursts into droplets where it lands",
                    () => S.Splashes, v => { S.Splashes = v; WeatherOn(); })
                .Subheader("Look")
                .Toggle("Custom Color", "Use your own color instead of the preset's",
                    () => S.CustomWeatherColor, v => { S.CustomWeatherColor = v; WeatherOn(); })
                .Swatches("Weather Color", "Tint for drops and flakes", TintPalette,
                    i => { S.WeatherColor = TintPalette[i]; S.CustomWeatherColor = true; WeatherOn(); })
                .Toggle("Hide Game Rain", "Stops Forest's built-in rain so only yours shows",
                    () => S.HideGameRain, v => { S.HideGameRain = v; WeatherOn(); })
                .Subheader("Sound")
                .Toggle("Enable Sound", "Generated rain and wind ambience",
                    () => S.WeatherSound, v => { S.WeatherSound = v; Live(v); })
                .Slider("Volume", "Ambience loudness", 0f, 1f,
                    () => S.WeatherVolume, v => { S.WeatherVolume = v; Live(); }, Pct)
                .Toggle("Muffle Indoors", "A ray up from your head checks for a roof",
                    () => S.IndoorMuffle, v => { S.IndoorMuffle = v; Live(v); });
        }

        private static void BuildSplashes(NonsensePage page)
        {
            page.Section("Step splashes", "Droplet orbs fly up wherever a gorilla's hand hits the ground, with ripples on floors").InTab(TabSky)
                .Toggle("Enable splashes", "Every step splashes (part of World FX)",
                    () => S.StepSplashes, v => { S.StepSplashes = v; Live(v); })
                .Dropdown("When", "On every step, or only once the ground is wet from rain", WorldSteps.WhenNames,
                    () => S.SplashWhen, v => { S.SplashWhen = Mathf.Clamp(v, 0, 1); S.StepSplashes = true; Live(); })
                .Toggle("Everyone's steps", "Other gorillas splash too (only you see it)",
                    () => S.SplashEveryone, v => { S.SplashEveryone = v; Live(); })
                .Slider("Splash size", "Smaller, finer drops to big splashes", 0.3f, 2.5f,
                    () => S.SplashSize, v => { S.SplashSize = v; S.StepSplashes = true; Live(); }, v => N(v, "0.00") + "x")
                .Toggle("Ripple rings", "A ring spreads out on the floor where you step",
                    () => S.SplashRipples, v => { S.SplashRipples = v; Live(); });
        }

        private static void BuildWetAndGlow(NonsensePage page)
        {
            page.Section("Wet streets & light glow", "GPU effects (Real shaders): wet ground with mirror puddles, smoky glow around every light").InTab(TabSky)
                .Button("Rainy night look", "One click: night rain, wet mirror streets, smoky glowing lights, splashes and the RTX shaders", "Apply",
                    () => WorldFxPresets.Apply(WorldFxPresets.RainyNight))
                .Subheader("Rain on the ground")
                .Toggle("Wet when it rains", "Rain (yours or the game's) soaks the ground: darker, shiny floors and puddles. Dries slowly after",
                    () => L.WetInRain, v => { L.WetInRain = v; Ray(); })
                .Slider("Wet ground", "Keep the ground wet even without rain (0 = only when it rains)", 0f, 1f,
                    () => L.Wetness, v => { L.Wetness = v; Ray(); }, Pct)
                .Slider("Puddles", "How much of the wet ground is mirror-like puddle", 0f, 1f,
                    () => L.Puddles, v => { L.Puddles = v; Ray(); }, Pct)
                .Toggle("Puddle ripples", "Raindrops ripple the reflections in puddles",
                    () => L.Ripples, v => { L.Ripples = v; Ray(); })
                .Subheader("Light glow")
                .Slider("Light glow", "Lit haze around every lamp and light, like light in fog or smoke (0 = off)", 0f, 1f,
                    () => L.LightGlow, v => { L.LightGlow = v; Ray(); }, Pct)
                .Slider("Smoke", "Clear haze to thick, swirling smoke around the lights", 0f, 1f,
                    () => L.LightSmoke, v => { L.LightSmoke = v; Ray(); }, Pct)
                .LiveLabel("Now", "Lights glowing and how wet the world is",
                    () =>
                    {
                        PostShadersMod mod = PostShadersMod.Instance;
                        if (mod == null || !PostShadersMod.IsOn) return "Real shaders are off";
                        string line = mod.GlowCount + " lights glowing · wet " + Mathf.RoundToInt(mod.WetNow * 100f) + "%";
                        return NonsenseMenu.Mods.Visual.Shaders.WetState.Raining ? line + " (raining)" : line;
                    });
        }

        private static void BuildLightning(NonsensePage page)
        {
            page.Section("Lightning", "Raycast bolts that strike the real ground").InTab(TabSky)
                .Toggle("Enable Lightning", "Random strikes around you",
                    () => S.LightningEnabled, v => { S.LightningEnabled = v; Live(v); })
                .Button("Strike now", "Trigger one bolt immediately", "Strike",
                    () =>
                    {
                        if (!WorldFxMod.IsOn) WorldFxMod.SetOn(true);
                        WorldFxMod.Instance?.Lightning.RequestStrike();
                    }, true)
                .Subheader("Bolt")
                .Slider("Interval", "Average seconds between strikes", 1f, 60f,
                    () => S.LightningInterval, v => { S.LightningInterval = v; LightningOn(); }, v => N(v, "0.#") + "s")
                .Slider("Distance", "How far away strikes can land", 10f, 250f,
                    () => S.LightningDistance, v => { S.LightningDistance = v; LightningOn(); }, v => N(v, "0") + " m")
                .Slider("Height", "Where the bolt starts in the sky", 30f, 300f,
                    () => S.LightningHeight, v => { S.LightningHeight = v; LightningOn(); }, v => N(v, "0") + " m")
                .Slider("Thickness", "Width of the main channel", 0.05f, 2f,
                    () => S.BoltThickness, v => { S.BoltThickness = v; LightningOn(); }, v => N(v, "0.00") + " m")
                .Slider("Jaggedness", "How crooked the bolt is", 0f, 1f,
                    () => S.Jaggedness, v => { S.Jaggedness = v; LightningOn(); }, Pct)
                .Stepper("Branches", "Forks off the main bolt", 0, 16,
                    () => S.Branches, v => { S.Branches = v; LightningOn(); })
                .Slider("Flash", "How bright the sky flashes", 0f, 3f,
                    () => S.FlashStrength, v => { S.FlashStrength = v; LightningOn(); }, v => N(v, "0.00") + "x")
                .Swatches("Bolt Color", "Color of the bolt, flash and sparks", BoltPalette,
                    i => { S.BoltColor = BoltPalette[i]; LightningOn(); })
                .Subheader("Sparks")
                .Toggle("Enable Sparks", "Bouncing sparks where it hits",
                    () => S.Sparks, v => { S.Sparks = v; LightningOn(); })
                .Stepper("Count", "Sparks per strike", 0, 120,
                    () => S.SparkCount, v => { S.SparkCount = v; LightningOn(); })
                .Subheader("Sound")
                .Toggle("Enable Thunder", "Arrives after the real speed-of-sound delay",
                    () => S.ThunderSound, v => { S.ThunderSound = v; Live(v); })
                .Slider("Volume", "Loudness of the rumble", 0f, 1f,
                    () => S.ThunderVolume, v => { S.ThunderVolume = v; Live(); }, Pct);
        }

        // -----------------------------------------------------------------

        private static void Dirty()
        {
            WorldFx.MarkDirty();
        }

        // Changing anything on this page makes it take effect: World FX itself
        // turns on, and so does the feature the control belongs to. (Before, a
        // slider did nothing until you found both the master switch and the
        // feature's own Enable toggle.) Switching something off never turns
        // World FX on.
        private static void Live(bool turnOn = true)
        {
            if (turnOn && !WorldFxMod.IsOn) WorldFxMod.SetOn(true);
            Dirty();
        }

        private static void TimeOn() { S.TimeOverride = true; Live(); }
        private static void AmbientOn() { S.AmbientOverride = true; Live(); }
        private static void FogOn() { S.FogEnabled = true; Live(); }
        private static void HazeOn() { S.Haze = true; Live(); }
        private static void GradeOn() { S.PostEnabled = true; Live(); }
        private static void SplitOn() { S.SplitToning = true; S.PostEnabled = true; Live(); }
        private static void VignetteOn() { S.Vignette = true; S.PostEnabled = true; Live(); }
        private static void WeatherOn() { S.WeatherEnabled = true; Live(); }
        private static void LightningOn() { S.LightningEnabled = true; Live(); }

        private static string N(float value, string format)
        {
            return value.ToString(format, CultureInfo.InvariantCulture);
        }

        private static string Pct(float value)
        {
            return Mathf.RoundToInt(value * 100f) + "%";
        }

        private static string Signed(float value)
        {
            int rounded = Mathf.RoundToInt(value);
            return rounded > 0 ? "+" + rounded : rounded.ToString(CultureInfo.InvariantCulture);
        }
    }
}
