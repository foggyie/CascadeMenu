using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace NonsenseMenu.Mods.Visual.Shaders
{
    /// <summary>Every value the screen shader uses (edited by the Shaders mod).</summary>
    internal sealed class PostLook
    {
        public float BloomIntensity = 0.6f;
        public float BloomThreshold = 0.8f;
        public float BloomSoftness = 0.5f;
        public float BloomRadius = 1f;          // 0..1: how many blur levels
        public Color BloomTint = Color.white;
        public float Sharpen = 0.35f;
        public float Exposure = 0f;             // stops
        public float Contrast = 1.08f;
        public float Saturation = 1.15f;
        public float Vibrance = 0.25f;
        public float Temperature = 0f;          // -1 cool .. +1 warm
        public float Tint = 0f;                 // -1 green .. +1 magenta
        public Color ShadowTint = new Color(0.5f, 0.5f, 0.5f, 1f);
        public Color HighlightTint = new Color(0.5f, 0.5f, 0.5f, 1f);
        public float SplitStrength = 0f;
        public float Vignette = 0.2f;
        public Color VignetteColor = Color.black;
        public float ChromaticAberration = 0f;
        public float FilmGrain = 0f;
        public bool Tonemap = false;

        // Depth fog (real distance from the scene depth, works on every map).
        public bool Fog = false;
        public Color FogColor = new Color(0.62f, 0.66f, 0.82f, 1f);
        public float FogDensity = 0.4f;         // 0..1
        public float FogStart = 6f;             // metres before fog starts
        public float FogDistance = 120f;        // metres to (almost) solid at density 1
        public int FogShape = 0;                // 0 distance, 1 ground (below a height), 2 both
        public float FogHeight = 8f;            // world height the ground fog reaches
        public float FogHeightFade = 12f;       // softness of the ground fog top
        public float FogSky = 0.2f;             // how much the sky is fogged

        // Screen-space ray tracing (rays marched through the depth buffer).
        // Not touched by the Look presets: it is its own switch.
        public bool RayTracing = false;
        public int RayQuality = 1;              // 0 low .. 3 ultra
        public float RayBounce = 0.8f;          // bounce light (GI) strength, 0..2
        public float RayShadows = 0.45f;        // ray-traced ambient occlusion, 0..1
        public float Reflections = 0.7f;        // ray-traced reflections on glossy surfaces, 0..1.5
        public float ReflectWalls = 0f;         // 0 = only floors shine .. 1 = every surface
        public float RayLength = 2.5f;          // metres a ray travels
        public float SunRays = 0f;              // light shafts from the sun, 0..1

        // Player shadows: traced against sphere stand-ins for every player's body and hands.
        public float PlayerShadows = 0f;        // 0..1 darkness
        public float ShadowSoftness = 0.5f;     // 0 crisp .. 1 very soft

        // Depth of field.
        public float FocusBlur = 0f;            // 0 off .. 1 strong background blur
        public float FocusDistance = 3f;        // metres kept sharp (when auto focus is off)
        public bool AutoFocus = true;           // focus on whatever is in the middle of the view

        // Volumetric clouds.
        public float Clouds = 0f;               // coverage: 0 off .. 1 overcast
        public float CloudHeight = 160f;        // world height of the cloud base (m)
        public float CloudThickness = 140f;     // how tall the cloud layer is (m)
        public float CloudSpeed = 0.3f;         // wind

        // Light glow: smoky lit haze around every nearby lamp.
        public float LightGlow = 0f;            // 0 off .. 1 strong
        public float LightSmoke = 0.6f;         // 0 clear haze .. 1 thick swirling smoke

        // Rain: wet floors and mirror puddles (needs no ray tracing switch).
        public bool WetInRain = true;           // soak in while it rains, dry out after
        public float Wetness = 0f;              // minimum wetness, even without rain
        public float Puddles = 0.6f;            // how much of the ground is puddle
        public bool Ripples = true;             // raindrop ripples in the puddles

        // Lighting: relights the (mostly baked) maps from the depth normals.
        // Its own controls: the Look presets leave it alone (except Epic).
        public float Diffuse = 0f;              // diffuse sun + sky shading, 0 off .. 1 full
        public float DiffuseSoftness = 0.3f;    // 0 hard light/shadow edge .. 1 very soft (wrap)
        public float SkyFill = 0.5f;            // blue light from the sky above, 0..1
        public float AreaLights = 0f;           // brightness of placed area light panels, 0 off .. 2
        public bool LampAreaLights = false;     // the map's lamps light surfaces as round area lights
        public float LampSize = 0.25f;          // radius of a lamp's light (m)
        public float Subsurface = 0f;           // subsurface scattering, 0 off .. 1
        public bool SubsurfacePlayersOnly = true;
        public float SubsurfaceRadius = 0.5f;   // how far light bleeds under the surface, 0..1
        public float Translucency = 0.5f;       // sun shining through thin parts, 0..1
        public Color SubsurfaceColor = new Color(1f, 0.38f, 0.26f, 1f);

        internal bool LightingOn
        {
            get { return Diffuse > 0.001f || (AreaLights > 0.001f && (Shaders.AreaLights.Count > 0 || LampAreaLights)) || Subsurface > 0.001f; }
        }

        /// <summary>In VR: ray effects at a third of the size, fewer rays and samples.</summary>
        public bool VrPerformance = true;

        /// <summary>Rays per pixel and steps per ray for each quality level.</summary>
        internal static readonly Vector2Int[] RayBudget =
        {
            new Vector2Int(3, 6), new Vector2Int(5, 8), new Vector2Int(8, 10), new Vector2Int(12, 14), new Vector2Int(16, 18)
        };

        /// <summary>Blend each frame with the last ones: many more rays per pixel over time, no grain.</summary>
        public bool Temporal = true;

        /// <summary>Ray effect resolution: 0 auto (VR third, monitor half), 1 full, 2 half, 3 third.</summary>
        public int RayResolution = 0;
    }

    /// <summary>
    /// URP render-graph pass: bloom (prefilter, dual-filter down/up chain) then
    /// one final pass with sharpening, color grading and lens effects. Works on
    /// the camera's color texture, so it applies to the headset view and the
    /// desktop view alike.
    /// </summary>
    internal sealed class PostPass : ScriptableRenderPass
    {
        private const int PassPrefilter = 0, PassDown = 1, PassUp = 2, PassFinal = 3, PassTrace = 4, PassDenoise = 5, PassReflect = 6, PassFocus = 7, PassClouds = 8, PassTemporal = 9;
        private const int MaxLevels = 7;

        private static readonly int IdSourceTexel = Shader.PropertyToID("_SourceTexel");
        private static readonly int IdBloom = Shader.PropertyToID("_Bloom");
        private static readonly int IdBloomTint = Shader.PropertyToID("_BloomTint");
        private static readonly int IdGrade = Shader.PropertyToID("_Grade");
        private static readonly int IdWhiteBalance = Shader.PropertyToID("_WhiteBalance");
        private static readonly int IdShadowTint = Shader.PropertyToID("_ShadowTint");
        private static readonly int IdHighlightTint = Shader.PropertyToID("_HighlightTint");
        private static readonly int IdLens = Shader.PropertyToID("_Lens");
        private static readonly int IdVignetteColor = Shader.PropertyToID("_VignetteColor");
        private static readonly int IdMisc = Shader.PropertyToID("_Misc");
        private static readonly int IdHigherTex = Shader.PropertyToID("_HigherTex");
        private static readonly int IdBloomTex = Shader.PropertyToID("_BloomTex");
        private static readonly int IdFogColor = Shader.PropertyToID("_FogColor");
        private static readonly int IdFogShape = Shader.PropertyToID("_FogShape");
        private static readonly int IdFogMode = Shader.PropertyToID("_FogMode");
        private static readonly int IdTrace = Shader.PropertyToID("_Trace");
        private static readonly int IdTraceMix = Shader.PropertyToID("_TraceMix");
        private static readonly int IdTraceTex = Shader.PropertyToID("_TraceTex");
        private static readonly int IdPerf = Shader.PropertyToID("_Perf");
        private static readonly int IdHistoryTex = Shader.PropertyToID("_HistoryTex");
        private static readonly int IdPrevVP = Shader.PropertyToID("_PrevVP");
        private static readonly int IdCurVP = Shader.PropertyToID("_CurVP");
        private static readonly int IdTemporal = Shader.PropertyToID("_Temporal");
        private static readonly int IdClouds = Shader.PropertyToID("_Clouds");
        private static readonly int IdCloudSun = Shader.PropertyToID("_CloudSun");
        private static readonly int IdCloudLight = Shader.PropertyToID("_CloudLight");
        private static readonly int IdCloudTex = Shader.PropertyToID("_CloudTex");
        private static readonly int IdCloudNoise = Shader.PropertyToID("_CloudNoise");
        private static readonly int IdCasters =Shader.PropertyToID("_Casters");
        private static readonly int IdCasterInfo = Shader.PropertyToID("_CasterInfo");
        private static readonly int IdShadowLight = Shader.PropertyToID("_ShadowLight");
        private static readonly int IdFocus = Shader.PropertyToID("_Focus");
        private static readonly int IdReflect =Shader.PropertyToID("_Reflect");
        private static readonly int IdReflectMix = Shader.PropertyToID("_ReflectMix");
        private static readonly int IdReflectTex = Shader.PropertyToID("_ReflectTex");
        private static readonly int IdSunDir = Shader.PropertyToID("_SunDir");
        private static readonly int IdSunColor = Shader.PropertyToID("_SunColor");
        private static readonly int IdGlowPos = Shader.PropertyToID("_GlowPos");
        private static readonly int IdGlowCol = Shader.PropertyToID("_GlowCol");
        private static readonly int IdGlowInfo = Shader.PropertyToID("_GlowInfo");
        private static readonly int IdWet = Shader.PropertyToID("_Wet");
        private static readonly int IdLight0 = Shader.PropertyToID("_Light0");
        private static readonly int IdLight1 = Shader.PropertyToID("_Light1");
        private static readonly int IdLight2 = Shader.PropertyToID("_Light2");
        private static readonly int IdAreaPos = Shader.PropertyToID("_AreaPos");
        private static readonly int IdAreaX = Shader.PropertyToID("_AreaX");
        private static readonly int IdAreaY = Shader.PropertyToID("_AreaY");
        private static readonly int IdAreaCol = Shader.PropertyToID("_AreaCol");
        private static readonly int IdAreaInfo = Shader.PropertyToID("_AreaInfo");
        private static readonly int IdSss = Shader.PropertyToID("_Sss");
        private static readonly int IdSssColor = Shader.PropertyToID("_SssColor");
        private readonly Vector4[] _areaPos = new Vector4[Shaders.AreaLights.Max];
        private readonly Vector4[] _areaX = new Vector4[Shaders.AreaLights.Max];
        private readonly Vector4[] _areaY = new Vector4[Shaders.AreaLights.Max];
        private readonly Vector4[] _areaCol = new Vector4[Shaders.AreaLights.Max];
        private readonly GlowLights _glow = new GlowLights();

        /// <summary>How many lamps are glowing right now (for the status line).</summary>
        internal int GlowCount { get; private set; }
        /// <summary>Current wetness 0..1 (for the status line).</summary>
        internal float WetNow { get; private set; }

        // One material per blit: each one keeps its own _SourceTexel for the
        // level it reads, since all of them run later in the same frame.
        private readonly Material[] _down = new Material[MaxLevels + 1];
        private readonly Material[] _up = new Material[MaxLevels + 1];
        private Material _final;
        private Material _trace;
        private Material _denoise;
        private Material _reflect;
        private Material _focus;
        private Material _clouds;
        // One temporal material per effect: each keeps its own size and blend settings.
        private readonly Material[] _temporal = new Material[3];
        private readonly TemporalHistory _history = new TemporalHistory();
        private Shader _shader;
        private readonly PlayerCasters _casters = new PlayerCasters();

        // The sun for sun rays: looked up now and then, not every frame.
        private Light _sun;
        private float _nextSunSearch;

        internal PostLook Look = new PostLook();

        private sealed class ExtraData
        {
            public TextureHandle Source;
            public TextureHandle Extra;
            public int ExtraId;
            public TextureHandle Extra2;
            public int Extra2Id;
            public TextureHandle Extra3;
            public int Extra3Id;
            public TextureHandle Extra4;
            public int Extra4Id;
            public Material Material;
            public int Pass;
        }

        internal PostPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        internal bool Ready(Shader shader)
        {
            if (shader == null) return false;
            if (_shader == shader && _final != null) return true;
            Dispose();
            _shader = shader;
            for (int i = 0; i <= MaxLevels; i++)
            {
                _down[i] = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                _up[i] = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            _final = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _trace = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _denoise = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _reflect = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _focus = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _clouds = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            for (int i = 0; i < _temporal.Length; i++)
                _temporal[i] = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            return true;
        }

        // VR draws both eyes in one instanced pass. The shader's VR variant sits
        // behind its own keyword so the bundle build can't strip it.
        private const string StereoKeyword = "NONSENSE_XR";
        private bool _stereo;

        private void SetStereo(bool on)
        {
            if (on == _stereo) return;
            _stereo = on;
            for (int i = 0; i <= MaxLevels; i++)
            {
                Toggle(_down[i], on);
                Toggle(_up[i], on);
            }
            Toggle(_final, on);
            Toggle(_trace, on);
            Toggle(_denoise, on);
            Toggle(_reflect, on);
            Toggle(_focus, on);
            Toggle(_clouds, on);
            for (int i = 0; i < _temporal.Length; i++) Toggle(_temporal[i], on);
        }

        private static void Toggle(Material m, bool on)
        {
            if (m == null) return;
            if (on) m.EnableKeyword(StereoKeyword);
            else m.DisableKeyword(StereoKeyword);
        }

        internal void Dispose()
        {
            for (int i = 0; i <= MaxLevels; i++)
            {
                if (_down[i] != null) Object.Destroy(_down[i]);
                if (_up[i] != null) Object.Destroy(_up[i]);
                _down[i] = _up[i] = null;
            }
            if (_final != null) Object.Destroy(_final);
            if (_trace != null) Object.Destroy(_trace);
            if (_denoise != null) Object.Destroy(_denoise);
            if (_reflect != null) Object.Destroy(_reflect);
            if (_focus != null) Object.Destroy(_focus);
            if (_clouds != null) Object.Destroy(_clouds);
            _final = _trace = _denoise = _reflect = _focus = _clouds = null;
            for (int i = 0; i < _temporal.Length; i++)
            {
                if (_temporal[i] != null) Object.Destroy(_temporal[i]);
                _temporal[i] = null;
            }
            _history.Dispose();
            _shader = null;
            _stereo = false;
        }

        /// <summary>Set when recording threw: the pass stops (no more frames) instead of risking a crash.</summary>
        internal string Failure;

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_final == null || Failure != null) return;
            try
            {
                Record(renderGraph, frameData);
            }
            catch (System.Exception exception)
            {
                // An exception escaping here leaves URP's render graph half-built, and the
                // next frames crash Unity. Stop the effect and say why instead.
                Failure = exception.GetType().Name + ": " + exception.Message;
                Plugin.Always?.LogError("[Shaders] Stopped to protect the game: " + exception);
            }
        }

        private void Record(RenderGraph renderGraph, ContextContainer frameData)
        {
            // Fog, ray tracing and sun rays read the scene depth: ask URP to keep a depth texture.
            float wet = WetState.Get(Look);
            WetNow = wet;
            bool needDepth = Look.Fog || Look.RayTracing || Look.SunRays > 0.001f ||
                             Look.PlayerShadows > 0.001f || Look.FocusBlur > 0.001f || Look.Clouds > 0.001f ||
                             Look.LightGlow > 0.001f || wet > 0.001f || Look.LightingOn;
            ConfigureInput(needDepth ? ScriptableRenderPassInput.Depth : ScriptableRenderPassInput.None);
            UniversalResourceData resources = frameData.Get<UniversalResourceData>();
            UniversalCameraData camera = frameData.Get<UniversalCameraData>();
            if (resources.isActiveTargetBackBuffer) return;

            TextureHandle source = resources.activeColorTexture;
            if (!source.IsValid()) return;
            SetStereo(camera.xr != null && camera.xr.enabled && camera.xr.singlePassEnabled);

            RenderTextureDescriptor target = camera.cameraTargetDescriptor;
            int width = Mathf.Max(1, target.width);
            int height = Mathf.Max(1, target.height);
            PostLook look = Look;

            TextureDesc baseDesc = renderGraph.GetTextureDesc(source);
            baseDesc.clearBuffer = false;
            baseDesc.msaaSamples = MSAASamples.None;
            baseDesc.bindTextureMS = false;
            baseDesc.filterMode = FilterMode.Bilinear;
            baseDesc.wrapMode = TextureWrapMode.Clamp;
            baseDesc.sizeMode = TextureSizeMode.Explicit;

            // ---- Bloom chain ------------------------------------------------
            TextureHandle bloom = TextureHandle.nullHandle;
            if (look.BloomIntensity > 0.001f)
            {
                int levels = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(3f, MaxLevels, Mathf.Clamp01(look.BloomRadius))), 2, MaxLevels);
                var mips = new TextureHandle[MaxLevels + 1];
                int w = width, h = height;
                TextureHandle previous = source;
                int built = 0;
                for (int i = 0; i < levels; i++)
                {
                    int nw = Mathf.Max(1, w / 2), nh = Mathf.Max(1, h / 2);
                    if (nw < 8 || nh < 8) break;
                    TextureDesc d = baseDesc;
                    d.width = nw;
                    d.height = nh;
                    d.name = "Nonsense Bloom " + i;
                    mips[i] = renderGraph.CreateTexture(d);

                    Material m = _down[i];
                    m.SetVector(IdSourceTexel, new Vector4(1f / w, 1f / h, w, h));
                    m.SetVector(IdBloom, new Vector4(look.BloomThreshold, Mathf.Max(0.01f, look.BloomThreshold * look.BloomSoftness), 0f, 20f));
                    RenderGraphUtils.AddBlitPass(renderGraph,
                        new RenderGraphUtils.BlitMaterialParameters(previous, mips[i], m, i == 0 ? PassPrefilter : PassDown),
                        "Nonsense Bloom Down " + i);

                    previous = mips[i];
                    w = nw;
                    h = nh;
                    built++;
                }

                // Up: blur each smaller level and add it onto the next larger one.
                TextureHandle current = built > 0 ? mips[built - 1] : TextureHandle.nullHandle;
                for (int i = built - 2; i >= 0; i--)
                {
                    TextureDesc d = renderGraph.GetTextureDesc(mips[i]);
                    d.name = "Nonsense Bloom Up " + i;
                    TextureHandle up = renderGraph.CreateTexture(d);
                    TextureDesc small = renderGraph.GetTextureDesc(current);
                    Material m = _up[i];
                    m.SetVector(IdSourceTexel, new Vector4(1f / small.width, 1f / small.height, small.width, small.height));
                    AddExtraPass(renderGraph, "Nonsense Bloom Up " + i, current, mips[i], IdHigherTex, up, m, PassUp);
                    current = up;
                }
                bloom = current;
            }

            TextureHandle depth = needDepth ? resources.cameraDepthTexture : TextureHandle.nullHandle;
            if (needDepth && !depth.IsValid()) depth = TextureHandle.nullHandle;

            // VR performance mode: both eyes are drawn, so the ray effects run at a
            // third of the size, ray counts are capped at Medium and the per-pixel
            // loops (sun rays, denoise, clouds) take fewer samples.
            bool perf = _stereo && look.VrPerformance;
            int div;
            switch (look.RayResolution)
            {
                case 1: div = 1; break;
                case 2: div = 2; break;
                case 3: div = 3; break;
                default: div = perf ? 3 : 2; break;
            }
            int quality = Mathf.Clamp(look.RayQuality, 0, PostLook.RayBudget.Length - 1);
            if (perf) quality = Mathf.Min(quality, 1);
            Vector2Int budget = PostLook.RayBudget[quality];
            int lowW = Mathf.Max(8, width / div), lowH = Mathf.Max(8, height / div);
            // z: frame index, so the ray noise changes every frame for the temporal blend.
            float frame = look.Temporal ? Time.frameCount % 64 : 0f;
            var perfVector = new Vector4(perf ? 14f : 28f, perf ? 1f : 2f, frame, 0f);
            _denoise.SetVector(IdPerf, perfVector);
            _final.SetVector(IdPerf, perfVector);
            _trace.SetVector(IdPerf, perfVector);
            _reflect.SetVector(IdPerf, perfVector);
            _clouds.SetVector(IdPerf, perfVector);
            if (look.Temporal) _history.Begin(camera, _stereo);

            TextureDesc lowDesc = baseDesc;
            lowDesc.width = lowW;
            lowDesc.height = lowH;
            lowDesc.format = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat; // alpha carries AO / amount / transmittance
            _denoise.SetVector(IdSourceTexel, new Vector4(1f / lowW, 1f / lowH, lowW, lowH));

            // ---- Ray tracing (reduced size, then a depth-aware denoise) --------
            TextureHandle traced = TextureHandle.nullHandle;
            if (look.RayTracing && depth.IsValid())
            {
                lowDesc.name = "Nonsense Trace";
                TextureHandle raw = renderGraph.CreateTexture(lowDesc);
                lowDesc.name = "Nonsense Trace Denoised";
                traced = renderGraph.CreateTexture(lowDesc);

                float length = Mathf.Clamp(look.RayLength, 0.25f, 12f);
                _trace.SetVector(IdSourceTexel, new Vector4(1f / width, 1f / height, width, height));
                _trace.SetVector(IdTrace, new Vector4(budget.x, budget.y, length, Mathf.Max(0.25f, length * 0.5f)));

                AddExtraPass(renderGraph, "Nonsense Trace", source, TextureHandle.nullHandle, 0, raw, _trace, PassTrace, depth);
                AddExtraPass(renderGraph, "Nonsense Denoise", raw, TextureHandle.nullHandle, 0, traced, _denoise, PassDenoise, depth);
                traced = Accumulate(renderGraph, TemporalHistory.Trace, traced, lowDesc, depth, 0.1f, 1.25f, look);
            }

            // ---- Reflections (reduced size, softened by the same depth-aware blur) --
            TextureHandle reflected = TextureHandle.nullHandle;
            bool rtReflect = look.RayTracing && look.Reflections > 0.001f;
            // Wet ground reflects even with the ray tracing switch off.
            Vector4 wetVector = new Vector4(wet, Mathf.Clamp01(look.Puddles), Time.unscaledTime, look.Ripples ? 1f : 0f);
            _reflect.SetVector(IdWet, wetVector);
            _final.SetVector(IdWet, depth.IsValid() ? wetVector : Vector4.zero);
            if (CloudNoise.Texture != null)
            {
                _reflect.SetTexture(IdCloudNoise, CloudNoise.Texture);
                _final.SetTexture(IdCloudNoise, CloudNoise.Texture);
            }
            if ((rtReflect || wet > 0.01f) && depth.IsValid())
            {
                lowDesc.name = "Nonsense Reflect";
                TextureHandle raw = renderGraph.CreateTexture(lowDesc);
                lowDesc.name = "Nonsense Reflect Soft";
                reflected = renderGraph.CreateTexture(lowDesc);

                _reflect.SetVector(IdSourceTexel, new Vector4(1f / width, 1f / height, width, height));
                _reflect.SetVector(IdReflect, new Vector4(look.Reflections, Mathf.Clamp01(look.ReflectWalls), 12 + budget.y * 2, 30f));

                AddExtraPass(renderGraph, "Nonsense Reflect", source, TextureHandle.nullHandle, 0, raw, _reflect, PassReflect, depth);
                AddExtraPass(renderGraph, "Nonsense Reflect Soften", raw, TextureHandle.nullHandle, 0, reflected, _denoise, PassDenoise, depth);
                // Reflections change with the view: a faster blend so they don't trail.
                reflected = Accumulate(renderGraph, TemporalHistory.Reflect, reflected, lowDesc, depth, 0.2f, 1.0f, look);
            }

            // ---- Volumetric clouds (reduced size; soft, so it upscales cleanly) ----
            TextureHandle clouds = TextureHandle.nullHandle;
            Vector4 sunDir = CloudSunDirection();
            if (look.Clouds > 0.001f && depth.IsValid())
            {
                int cdiv = look.RayResolution == 0 ? (perf ? 4 : 2) : div;
                TextureDesc cd = lowDesc;
                cd.width = Mathf.Max(8, width / cdiv);
                cd.height = Mathf.Max(8, height / cdiv);
                cd.name = "Nonsense Clouds";
                clouds = renderGraph.CreateTexture(cd);

                if (_windFrame != Time.frameCount) // once per frame, however many cameras render
                {
                    _windFrame = Time.frameCount;
                    _cloudWind += Time.deltaTime * Mathf.Clamp01(look.CloudSpeed) * 0.01f;
                    if (_cloudWind > 1000f) _cloudWind -= 1000f;
                }
                int steps = CloudSteps[quality];
                Color sunColor = _sun != null && _sun.isActiveAndEnabled
                    ? _sun.color.linear * Mathf.Clamp(_sun.intensity, 0.6f, 2f) * 1.3f
                    : new Color(1.35f, 1.3f, 1.22f);
                _clouds.SetTexture(IdCloudNoise, CloudNoise.Texture);
                _clouds.SetVector(IdSourceTexel, new Vector4(1f / cd.width, 1f / cd.height, cd.width, cd.height));
                _clouds.SetVector(IdClouds, CloudVector(look));
                _clouds.SetVector(IdCloudSun, new Vector4(sunDir.x, sunDir.y, sunDir.z, perf ? Mathf.Min(steps, 14) : steps));
                _clouds.SetVector(IdCloudLight, new Vector4(sunColor.r, sunColor.g, sunColor.b, 1f));
                AddExtraPass(renderGraph, "Nonsense Clouds", source, TextureHandle.nullHandle, 0, clouds, _clouds, PassClouds, depth);
                clouds = Accumulate(renderGraph, TemporalHistory.Clouds, clouds, cd, depth, 0.1f, 1.5f, look);
            }

            // ---- Final --------------------------------------------------------
            TextureDesc finalDesc = baseDesc;
            finalDesc.width = width;
            finalDesc.height = height;
            finalDesc.name = "Nonsense Post";
            TextureHandle result = renderGraph.CreateTexture(finalDesc);

            SetFinal(look, width, height, traced.IsValid(), depth.IsValid());
            float reflectStrength = Mathf.Max(rtReflect ? Mathf.Clamp(look.Reflections, 0f, 1.5f) : 0f, wet);
            _final.SetVector(IdReflectMix, new Vector4(reflectStrength, 0f, 0f, reflected.IsValid() ? 1f : 0f));

            // Light glow: the nearest lamps around the camera (also the round area lights).
            int glowCount = 0;
            int lampCount = 0;
            bool lamps = look.LampAreaLights && look.AreaLights > 0.001f && depth.IsValid();
            if (lamps)
            {
                Vector3 lampEye = camera.camera != null ? camera.camera.transform.position : Vector3.zero;
                lampCount = _glow.Collect(lampEye, perf ? 30f : 45f);
                if (perf) lampCount = Mathf.Min(lampCount, 6);
            }
            if (look.LightGlow > 0.001f && depth.IsValid() && CloudNoise.Texture != null)
            {
                Vector3 glowEye = camera.camera != null ? camera.camera.transform.position : Vector3.zero;
                glowCount = _glow.Collect(glowEye, perf ? 30f : 45f);
                // VR performance mode: the 6 nearest lamps only (the glow loops per pixel, per eye).
                if (perf) glowCount = Mathf.Min(glowCount, 6);
            }
            GlowCount = glowCount;
            _final.SetVectorArray(IdGlowPos, _glow.Positions);
            _final.SetVectorArray(IdGlowCol, _glow.Colors);
            _final.SetVector(IdGlowInfo, new Vector4(glowCount, Mathf.Clamp01(look.LightGlow) * 0.5f, perf ? 0f : Mathf.Clamp01(look.LightSmoke), Time.unscaledTime));
            _final.SetVector(IdClouds, clouds.IsValid() ? CloudVector(look) : Vector4.zero);
            // No bloom: _BloomTex is a black texture (the final pass adds nothing).
            if (!bloom.IsValid()) bloom = renderGraph.defaultResources.blackTexture;
            // Player shadows: refreshed every frame from the rigs (only those near the camera).
            Vector3 eye = camera.camera != null ? camera.camera.transform.position : Vector3.zero;
            bool sssPlayers = look.Subsurface > 0.001f && look.SubsurfacePlayersOnly;
            int casterCount = depth.IsValid() && (look.PlayerShadows > 0.001f || sssPlayers) ? _casters.Collect(eye) : 0;
            _final.SetVectorArray(IdCasters, _casters.Spheres);
            _final.SetVector(IdCasterInfo, new Vector4(look.PlayerShadows > 0.001f ? casterCount : 0, Mathf.Clamp01(look.PlayerShadows),
                Mathf.Clamp01(look.ShadowSoftness), sssPlayers ? casterCount : 0));
            SetLighting(look, depth.IsValid(), lampCount);
            _final.SetVector(IdShadowLight, ShadowLight());

            AddExtraPass(renderGraph, "Nonsense Post", source, bloom, IdBloomTex, result, _final, PassFinal, depth,
                traced, IdTraceTex, reflected, IdReflectTex, clouds, IdCloudTex);

            // ---- Depth of field (last, on the finished image) --------------------
            if (look.FocusBlur > 0.001f && depth.IsValid())
            {
                finalDesc.name = "Nonsense Focus";
                TextureHandle focused = renderGraph.CreateTexture(finalDesc);
                float maxBlur = Mathf.Clamp01(look.FocusBlur) * 14f * (height / 1080f);
                _focus.SetVector(IdSourceTexel, new Vector4(1f / width, 1f / height, width, height));
                _focus.SetVector(IdFocus, new Vector4(maxBlur, Mathf.Max(0.2f, look.FocusDistance), look.AutoFocus ? 1f : 0f, 0f));
                AddExtraPass(renderGraph, "Nonsense Focus", result, TextureHandle.nullHandle, 0, focused, _focus, PassFocus, depth);
                result = focused;
            }

            resources.cameraColor = result;
        }

        /// <summary>
        /// Temporal accumulation: blends this frame's result into last frame's
        /// (reprojected by camera motion, clamped to the current neighbourhood).
        /// Returns the accumulated texture, or <paramref name="current"/> when off.
        /// </summary>
        private TextureHandle Accumulate(RenderGraph renderGraph, int effect, TextureHandle current, TextureDesc desc,
            TextureHandle depth, float newWeight, float clampWidth, PostLook look)
        {
            if (!look.Temporal || !current.IsValid()) return current;
            TextureHandle read, write;
            bool valid = _history.Get(renderGraph, effect, desc, out read, out write);
            Material m = _temporal[effect];
            m.SetVector(IdSourceTexel, new Vector4(1f / desc.width, 1f / desc.height, desc.width, desc.height));
            m.SetVector(IdTemporal, new Vector4(newWeight, valid ? 1f : 0f, clampWidth, 0f));
            m.SetMatrixArray(IdPrevVP, _history.PrevMatrices);
            m.SetMatrixArray(IdCurVP, _history.CurMatrices);
            AddExtraPass(renderGraph, "Nonsense Temporal " + effect, current, read, IdHistoryTex, write, m, PassTemporal, depth);
            return write;
        }

        private static readonly int[] CloudSteps = { 12, 16, 24, 32, 48 };

        private float _cloudWind;
        private int _windFrame = -1;

        private Vector4 CloudVector(PostLook look)
        {
            return new Vector4(Mathf.Clamp01(look.Clouds), look.CloudHeight, Mathf.Max(20f, look.CloudThickness), _cloudWind);
        }

        /// <summary>Real sun direction for lighting the clouds (a high default when there is no sun).</summary>
        private Vector4 CloudSunDirection()
        {
            Light sun = _sun != null && _sun.isActiveAndEnabled ? _sun : FindSun();
            Vector3 l = sun != null ? -sun.transform.forward : new Vector3(0.35f, 0.75f, 0.2f);
            if (l.y < 0.05f) l.y = 0.05f;
            l.Normalize();
            return new Vector4(l.x, l.y, l.z, 0f);
        }

        /// <summary>A blit that can also read up to four more textures (bloom, trace, reflections, clouds) and the scene depth.</summary>
        private static void AddExtraPass(RenderGraph renderGraph, string name, TextureHandle source, TextureHandle extra,
            int extraId, TextureHandle destination, Material material, int pass,
            TextureHandle depth = default(TextureHandle), TextureHandle extra2 = default(TextureHandle), int extra2Id = 0,
            TextureHandle extra3 = default(TextureHandle), int extra3Id = 0,
            TextureHandle extra4 = default(TextureHandle), int extra4Id = 0)
        {
            using (var builder = renderGraph.AddRasterRenderPass<ExtraData>(name, out ExtraData data))
            {
                data.Source = source;
                data.Extra = extra;
                data.ExtraId = extra.IsValid() ? extraId : 0;
                data.Extra2 = extra2;
                data.Extra2Id = extra2.IsValid() ? extra2Id : 0;
                data.Extra3 = extra3;
                data.Extra3Id = extra3.IsValid() ? extra3Id : 0;
                if (extra3.IsValid()) builder.UseTexture(extra3, AccessFlags.Read);
                data.Extra4 = extra4;
                data.Extra4Id = extra4.IsValid() ? extra4Id : 0;
                if (extra4.IsValid()) builder.UseTexture(extra4, AccessFlags.Read);
                data.Material = material;
                data.Pass = pass;
                builder.UseTexture(source, AccessFlags.Read);
                if (extra.IsValid()) builder.UseTexture(extra, AccessFlags.Read);
                if (extra2.IsValid()) builder.UseTexture(extra2, AccessFlags.Read);
                if (depth.IsValid())
                {
                    // _CameraDepthTexture is a global set by URP: let this pass read it.
                    builder.UseTexture(depth, AccessFlags.Read);
                    builder.UseAllGlobalTextures(true);
                }
                builder.SetRenderAttachment(destination, 0, AccessFlags.Write);
                builder.SetRenderFunc((ExtraData d, RasterGraphContext context) =>
                {
                    if (d.ExtraId != 0) d.Material.SetTexture(d.ExtraId, (RTHandle)d.Extra);
                    if (d.Extra2Id != 0) d.Material.SetTexture(d.Extra2Id, (RTHandle)d.Extra2);
                    if (d.Extra3Id != 0) d.Material.SetTexture(d.Extra3Id, (RTHandle)d.Extra3);
                    if (d.Extra4Id != 0) d.Material.SetTexture(d.Extra4Id, (RTHandle)d.Extra4);
                    Blitter.BlitTexture(context.cmd, d.Source, new Vector4(1f, 1f, 0f, 0f), d.Material, d.Pass);
                });
            }
        }

        private void SetFinal(PostLook look, int width, int height, bool traced, bool hasDepth)
        {
            Material f = _final;
            f.SetVector(IdTraceMix, new Vector4(Mathf.Clamp(look.RayBounce, 0f, 2f), Mathf.Clamp01(look.RayShadows), 0f, traced ? 1f : 0f));
            Light sun = hasDepth && look.SunRays > 0.001f ? FindSun() : null;
            if (sun != null)
            {
                Vector3 toSun = -sun.transform.forward;
                Color sc = sun.color.linear * Mathf.Clamp(sun.intensity, 0.3f, 2f);
                f.SetVector(IdSunDir, new Vector4(toSun.x, toSun.y, toSun.z, Mathf.Clamp01(look.SunRays) * 1.5f));
                f.SetVector(IdSunColor, new Vector4(sc.r, sc.g, sc.b, 1f));
            }
            else
            {
                f.SetVector(IdSunDir, Vector4.zero);
            }

            Material m = _final;
            m.SetVector(IdSourceTexel, new Vector4(1f / width, 1f / height, width, height));
            m.SetVector(IdBloom, new Vector4(look.BloomThreshold, look.BloomSoftness, look.BloomIntensity, 20f));
            m.SetVector(IdBloomTint, look.BloomTint);
            m.SetVector(IdGrade, new Vector4(look.Exposure, look.Contrast, look.Saturation, look.Vibrance));
            m.SetVector(IdWhiteBalance, WhiteBalance(look.Temperature, look.Tint));
            m.SetVector(IdShadowTint, new Vector4(look.ShadowTint.r, look.ShadowTint.g, look.ShadowTint.b, look.SplitStrength));
            m.SetVector(IdHighlightTint, new Vector4(look.HighlightTint.r, look.HighlightTint.g, look.HighlightTint.b, look.SplitStrength));
            m.SetVector(IdLens, new Vector4(look.Sharpen, look.ChromaticAberration, look.Vignette, look.FilmGrain));
            m.SetVector(IdVignetteColor, look.VignetteColor);
            m.SetVector(IdMisc, new Vector4(look.Tonemap ? 1f : 0f, Time.unscaledTime, 1f, 0f));

            Color fog = look.FogColor.linear;
            m.SetVector(IdFogColor, new Vector4(fog.r, fog.g, fog.b, look.Fog ? Mathf.Clamp01(look.FogDensity) : 0f));
            m.SetVector(IdFogShape, new Vector4(Mathf.Max(0f, look.FogStart), Mathf.Max(1f, look.FogDistance),
                look.FogHeight, Mathf.Max(0.1f, look.FogHeightFade)));
            float heightWeight = look.FogShape == 1 ? 1f : look.FogShape == 2 ? 0.6f : 0f;
            float sky = look.FogShape == 1 ? 0f : Mathf.Clamp01(look.FogSky);
            m.SetVector(IdFogMode, new Vector4(heightWeight, sky, 0f, 0f));
        }

        /// <summary>Diffuse sun + sky, area lights and subsurface scattering for the final pass.</summary>
        private void SetLighting(PostLook look, bool hasDepth, int lampCount)
        {
            Material f = _final;
            bool on = hasDepth && look.LightingOn;
            if (!on)
            {
                f.SetVector(IdLight0, Vector4.zero);
                f.SetVector(IdAreaInfo, Vector4.zero);
                f.SetVector(IdSss, Vector4.zero);
                return;
            }
            // The sun (or a soft high light when the map has none).
            Light sun = _sun != null && _sun.isActiveAndEnabled ? _sun : FindSun();
            Vector3 l = sun != null ? -sun.transform.forward : new Vector3(0.35f, 0.8f, 0.25f);
            if (l.y < 0.08f) l.y = 0.08f;   // a sun below the horizon still lights a little from low down
            l.Normalize();
            Color sc = sun != null ? sun.color.linear * Mathf.Clamp(sun.intensity, 0.4f, 1.6f) : new Color(1f, 0.95f, 0.88f);
            Color sky = RenderSettings.ambientSkyColor.linear;
            if (sky.maxColorComponent < 0.05f) sky = new Color(0.45f, 0.58f, 0.85f);
            f.SetVector(IdLight0, new Vector4(l.x, l.y, l.z, Mathf.Clamp01(look.Diffuse)));
            f.SetVector(IdLight1, new Vector4(sc.r, sc.g, sc.b, Mathf.Clamp01(look.DiffuseSoftness) * 0.8f));
            f.SetVector(IdLight2, new Vector4(sky.r, sky.g, sky.b, Mathf.Clamp01(look.SkyFill)));

            int panels = look.AreaLights > 0.001f ? Shaders.AreaLights.Fill(_areaPos, _areaX, _areaY, _areaCol) : 0;
            f.SetVectorArray(IdAreaPos, _areaPos);
            f.SetVectorArray(IdAreaX, _areaX);
            f.SetVectorArray(IdAreaY, _areaY);
            f.SetVectorArray(IdAreaCol, _areaCol);
            f.SetVector(IdAreaInfo, new Vector4(panels, Mathf.Clamp(look.AreaLights, 0f, 2f), lampCount, Mathf.Clamp(look.LampSize, 0.05f, 1.5f)));

            Color ss = look.SubsurfaceColor.linear;
            f.SetVector(IdSss, new Vector4(Mathf.Clamp01(look.Subsurface), Mathf.Clamp01(look.SubsurfaceRadius),
                Mathf.Clamp01(look.Translucency), look.SubsurfacePlayersOnly ? 1f : 0f));
            f.SetVector(IdSssColor, new Vector4(ss.r, ss.g, ss.b, 1f));
        }

        /// <summary>
        /// Where player shadows fall from: the sun when it is up, else straight
        /// overhead with a slight tilt (soft shadows right under each player).
        /// </summary>
        private Vector4 ShadowLight()
        {
            Light sun = _sun != null && _sun.isActiveAndEnabled ? _sun : FindSun();
            Vector3 l = sun != null ? -sun.transform.forward : Vector3.zero;
            // A low sun would stretch shadows across the whole map: keep it fairly high.
            if (l.y < 0.35f) l = new Vector3(0.12f, 1f, 0.08f);
            l.y = Mathf.Max(l.y, 0.6f);
            l.Normalize();
            return new Vector4(l.x, l.y, l.z, 0f);
        }

        /// <summary>True when sun rays are on but this map has no sun light to cast them from.</summary>
        internal bool NoSun { get; private set; }

        /// <summary>The map's sun: RenderSettings.sun, else the brightest active directional light.</summary>
        private Light FindSun()
        {
            if (_sun != null && _sun.isActiveAndEnabled && Time.unscaledTime < _nextSunSearch) return _sun;
            _nextSunSearch = Time.unscaledTime + 3f;
            Light best = RenderSettings.sun;
            if (best == null || !best.isActiveAndEnabled)
            {
                best = null;
                foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (light == null || light.type != LightType.Directional || !light.isActiveAndEnabled) continue;
                    if (best == null || light.intensity > best.intensity) best = light;
                }
            }
            _sun = best;
            NoSun = best == null;
            return best;
        }

        /// <summary>Simple temperature/tint multiplier, kept close to 1 so it never blows out.</summary>
        private static Vector4 WhiteBalance(float temperature, float tint)
        {
            float t = Mathf.Clamp(temperature, -1f, 1f) * 0.18f;
            float g = Mathf.Clamp(tint, -1f, 1f) * 0.12f;
            Vector3 c = new Vector3(1f + t, 1f - g, 1f - t);
            float luma = 0.2126f * c.x + 0.7152f * c.y + 0.0722f * c.z;
            c /= Mathf.Max(0.01f, luma);
            return new Vector4(c.x, c.y, c.z, 1f);
        }

        /// <summary>Turns a picked color into a tint where 0.5 grey means "no change".</summary>
        internal static Color TintFrom(Color color)
        {
            float luma = 0.2126f * color.r + 0.7152f * color.g + 0.0722f * color.b;
            float k = 0.5f / Mathf.Max(0.05f, luma);
            return new Color(color.r * k, color.g * k, color.b * k, 1f);
        }
    }
}
