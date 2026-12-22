// Nonsense screen shaders (ReShade-style post-processing for Gorilla Tag).
//
// Built into an AssetBundle with the same Unity version as the game
// (6000.2.9f1) by shaders/build-shaders.ps1, then embedded in NonsenseMenu.dll.
// Driven by a URP render-graph pass (src/Mods/Visual/Shaders/PostPass.cs).
//
// Pass 0  Bloom prefilter  bright parts only (soft threshold), half size
// Pass 1  Bloom down       dual-filter downsample
// Pass 2  Bloom up         dual-filter upsample, added to the next larger level (_HigherTex)
// Pass 3  Final            sharpen, chromatic aberration, bloom, ray-traced light,
//                          sun rays, fog, exposure, white balance, contrast,
//                          saturation/vibrance, split toning, ACES, vignette, grain
// Pass 4  Trace            screen-space ray tracing at half size: rays from every
//                          pixel are marched through the depth buffer; rgb = bounce
//                          light (one-bounce GI), a = how open the sky is (AO)
// Pass 5  Denoise          depth-aware blur of the trace (no smearing across edges)
// Pass 6  Reflect          screen-space ray-traced reflections (glossy floors), half size
// Pass 7  Focus            depth of field (golden-angle disc, no foreground/background bleeding)
// Pass 8  Clouds           volumetric clouds: ray-marched 3D noise slab, sun-lit, reduced size
// Pass 9  Temporal         accumulates trace / reflections / clouds over frames (reprojected, clamped)
// Player shadows (in Final): rays toward the light tested against body/hand spheres
// Light glow (in Final): smoky lit haze around every nearby lamp, integrated
//                        analytically along each view ray, swirled by 3D noise
// Rain (Reflect + Final): wet floors darken and turn glossy, puddles mirror and ripple
// Lighting (in Final): diffuse sun + sky shading from depth normals (relights baked maps),
//                      rectangular area lights (exact Lambert polygon irradiance), lamps as
//                      round area lights, subsurface scattering (wrapped, tinted terminator,
//                      soft skin blur, translucency) on players or everything
Shader "Hidden/Nonsense/Post"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        HLSLINCLUDE
        #pragma target 4.5
        // VR (single-pass instanced). A custom keyword, because Unity strips
        // STEREO_INSTANCING_ON from a bundle built without XR enabled.
        #pragma multi_compile_local _ NONSENSE_XR
        #if defined(NONSENSE_XR)
            #define STEREO_INSTANCING_ON
        #endif

        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        TEXTURE2D_X(_HigherTex);
        TEXTURE2D_X(_BloomTex);

        float4 _SourceTexel;      // xy = 1/size of the texture being read, zw = size
        float4 _Bloom;            // x threshold, y knee, z intensity, w clamp
        float4 _BloomTint;        // rgb
        float4 _Grade;            // x exposure (stops), y contrast, z saturation, w vibrance
        float4 _WhiteBalance;     // rgb multiplier
        float4 _ShadowTint;       // rgb tint (0.5 = neutral), a strength
        float4 _HighlightTint;    // rgb tint (0.5 = neutral), a strength
        float4 _Lens;             // x sharpen, y chromatic aberration, z vignette, w grain
        float4 _VignetteColor;    // rgb
        float4 _Misc;             // x tonemap on/off, y time, z vignette roundness, w unused
        float4 _FogColor;         // rgb linear color, a density (0 = off)
        float4 _FogShape;         // x start (m), y distance (m), z height (world y), w height fade (m)
        float4 _FogMode;          // x height weight (0 distance only .. 1 ground only), y sky amount
        float4 _Trace;            // x rays per pixel, y steps per ray, z ray length (m), w thickness (m)
        float4 _TraceMix;         // x bounce light strength, y occlusion strength, z unused, w trace on (1/0)
        float4 _SunDir;           // xyz direction toward the sun (world), w sun ray strength
        float4 _SunColor;         // rgb linear

        float4 _Reflect;          // x strength, y walls (0 = floors only), z steps, w max distance (m)
        float4 _ReflectMix;       // x strength, w reflections on (1/0)

        // Player shadows: every player's body and hands as spheres (xyz centre, w radius).
        #define NONSENSE_MAX_CASTERS 48
        float4 _Casters[NONSENSE_MAX_CASTERS];
        float4 _CasterInfo;       // x count (shadows), y strength, z softness, w count (subsurface player mask)
        float4 _ShadowLight;      // xyz direction toward the light the shadows fall from
        float4 _Focus;            // x max blur (pixels), y focus distance (m), z auto focus (1/0)

        float4 _Perf;             // x sun ray samples, y denoise radius (1 VR, 2 desktop)
        float4 _Clouds;           // x coverage (0 = off), y base height (world m), z thickness (m), w wind offset
        float4 _CloudSun;         // xyz direction toward the sun, w ray-march steps
        float4 _CloudLight;       // rgb sun color for the clouds

        // Light glow: the nearest lamps (point / spot lights).
        #define NONSENSE_MAX_LIGHTS 16
        float4 _GlowPos[NONSENSE_MAX_LIGHTS];   // xyz world position, w reach (m)
        float4 _GlowCol[NONSENSE_MAX_LIGHTS];   // rgb linear color x brightness
        float4 _GlowInfo;         // x count, y strength, z smoke (0 clear haze .. 1 thick swirls), w time
        float4 _Wet;              // x wetness 0..1, y puddles 0..1, z time, w ripples (1/0)

        // Lighting.
        float4 _Light0;           // xyz direction toward the sun (world), w diffuse strength (0 = off)
        float4 _Light1;           // rgb sun color (linear), w wrap (softness of the light/shadow edge)
        float4 _Light2;           // rgb sky color (linear), w sky fill amount
        #define NONSENSE_MAX_AREA 4
        float4 _AreaPos[NONSENSE_MAX_AREA];     // xyz centre, w two-sided (1/0)
        float4 _AreaX[NONSENSE_MAX_AREA];       // xyz half-width axis (world)
        float4 _AreaY[NONSENSE_MAX_AREA];       // xyz half-height axis (world), w reach (m)
        float4 _AreaCol[NONSENSE_MAX_AREA];     // rgb linear color x brightness
        float4 _AreaInfo;         // x panel count, y strength, z lamps used as round area lights, w lamp radius (m)
        float4 _Sss;              // x subsurface strength, y scatter (wrap), z translucency, w players only (1/0)
        float4 _SssColor;         // rgb scatter color (linear)

        TEXTURE2D_X(_TraceTex);
        TEXTURE2D_X(_ReflectTex);
        TEXTURE2D_X(_CloudTex);
        TEXTURE3D(_CloudNoise);
        SAMPLER(sampler_CloudNoise);

        half3 SampleSrc(float2 uv)
        {
            return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb;
        }

        // ---- Depth helpers -----------------------------------------------
        // Explicit LOD 0: safe inside loops (no derivatives), and point-sampled.
        float DepthAt(float2 uv)
        {
            return SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, UnityStereoTransformScreenSpaceTex(uv), 0).r;
        }

        bool IsSky(float raw)
        {
        #if UNITY_REVERSED_Z
            return raw <= 1e-5;
        #else
            return raw >= 1.0 - 1e-5;
        #endif
        }

        float3 WorldAt(float2 uv)
        {
            return ComputeWorldSpacePosition(uv, DepthAt(uv), UNITY_MATRIX_I_VP);
        }

        // Interleaved gradient noise: well spread per pixel, cheap.
        float Ign(float2 pixel)
        {
            return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
        }

        // Noise that changes every frame (_Perf.z = frame index), so the temporal
        // pass sees new ray directions each frame and averages them together.
        float Noise(float2 pixel)
        {
            return Ign(pixel + 5.588238 * _Perf.z);
        }

        // ---- Temporal accumulation ------------------------------------------
        // Blends this frame's (denoised) result with the history, reprojected by
        // the camera motion, and clamped to this frame's neighbourhood so moving
        // things don't ghost. _SourceTexel: xy = 1/size of the textures here.
        TEXTURE2D_X(_HistoryTex);
        float4x4 _PrevVP[2];
        float4x4 _CurVP[2];
        float4 _Temporal;         // x weight of the new frame, y history valid (1/0), z clamp width

        half4 FragTemporal(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            half4 cur = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
            if (_Temporal.y < 0.5) return cur;

        #if defined(UNITY_STEREO_INSTANCING_ENABLED)
            uint view = unity_StereoEyeIndex;
        #else
            uint view = 0;
        #endif
            float3 p = ComputeWorldSpacePosition(uv, DepthAt(uv), UNITY_MATRIX_I_VP);
            // Where this point was last frame, as an offset (same matrix convention both frames).
            float2 moved = ComputeNormalizedDeviceCoordinates(p, _PrevVP[view]) - ComputeNormalizedDeviceCoordinates(p, _CurVP[view]);
            float2 huv = uv + moved;
            if (any(huv < 0.0) || any(huv > 1.0)) return cur;
            half4 hist = SAMPLE_TEXTURE2D_X_LOD(_HistoryTex, sampler_LinearClamp, huv, 0);

            // Variance clip against the 3x3 neighbourhood of this frame.
            half4 m1 = 0.0, m2 = 0.0;
            [unroll] for (int y = -1; y <= 1; y++)
            {
                [unroll] for (int x = -1; x <= 1; x++)
                {
                    half4 s = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + float2(x, y) * _SourceTexel.xy, 0);
                    m1 += s;
                    m2 += s * s;
                }
            }
            m1 /= 9.0;
            half4 sigma = sqrt(max(m2 / 9.0 - m1 * m1, 0.0));
            hist = clamp(hist, m1 - sigma * _Temporal.z, m1 + sigma * _Temporal.z);
            return lerp(hist, cur, _Temporal.x);
        }

        // Surface normal from the depth buffer (needs _SourceTexel.xy = 1/full size):
        // take the flatter side on each axis so edges don't get a smeared normal.
        float3 NormalAt(float2 uv, float3 p)
        {
            float2 t = _SourceTexel.xy;
            float3 pr = WorldAt(uv + float2(t.x, 0.0)) - p;
            float3 pl = p - WorldAt(uv - float2(t.x, 0.0));
            float3 pu = WorldAt(uv + float2(0.0, t.y)) - p;
            float3 pd = p - WorldAt(uv - float2(0.0, t.y));
            float3 dx = dot(pr, pr) < dot(pl, pl) ? pr : pl;
            float3 dy = dot(pu, pu) < dot(pd, pd) ? pu : pd;
            float3 n = normalize(cross(dy, dx));
            if (dot(n, GetCameraPositionWS() - p) < 0.0) n = -n;
            return n;
        }

        // ---- Ray-traced reflections (screen space) --------------------------
        // _SourceTexel: xy = 1/full size, zw = full size.
        // rgb = what the reflected ray hit, a = how much of it to show.
        half4 FragReflect(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            float raw = DepthAt(uv);
            if (IsSky(raw)) return 0.0;

            float3 p = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
            float3 n = NormalAt(uv, p);
            float3 v = normalize(p - GetCameraPositionWS());

            // Floors are glossy; walls only as much as the "walls" setting says.
            half floorish = smoothstep(0.55, 0.85, n.y);
            half shiny = lerp(_Reflect.y, 1.0, floorish);

            // Rain: wet floors, and puddles (noise blobs on the ground) that mirror and ripple.
            half puddle = 0.0;
            if (_Wet.x > 0.001 && floorish > 0.01)
            {
                half pn = SAMPLE_TEXTURE3D_LOD(_CloudNoise, sampler_CloudNoise, float3(p.xz * 0.09, 0.37), 0).r;
                half cut = 0.66 - 0.32 * _Wet.y;
                puddle = floorish * smoothstep(cut, cut + 0.08, pn) * _Wet.x;
                if (_Wet.w > 0.5 && puddle > 0.01)
                {
                    half2 rn = SAMPLE_TEXTURE3D_LOD(_CloudNoise, sampler_CloudNoise, float3(p.xz * 1.7, frac(_Wet.z * 0.35)), 0).rg - 0.5;
                    n = normalize(n + float3(rn.x, 0.0, rn.y) * 0.09 * puddle);
                }
                shiny = max(shiny, max(puddle, floorish * _Wet.x * 0.8));
            }
            if (shiny < 0.01) return 0.0;

            float3 r = reflect(v, n);
            half fresnel = 0.04 + 0.96 * pow(1.0 - saturate(dot(n, -v)), 5.0);
            int steps = max(4, (int)_Reflect.z);
            float maxDist = _Reflect.w;
            float eye = LinearEyeDepth(raw, _ZBufferParams);
            float3 origin = p + n * (0.02 + eye * 0.002);
            float jitter = Noise(uv * _SourceTexel.zw);

            float prev = 0.0;
            [loop] for (int s = 0; s < steps; s++)
            {
                float f = ((float)s + jitter) / (float)steps;
                float dist = maxDist * f * f + 0.05;
                float3 q = origin + r * dist;
                float4 clip = mul(UNITY_MATRIX_VP, float4(q, 1.0));
                if (clip.w <= 0.0) break;
                float2 uq = ComputeNormalizedDeviceCoordinates(q, UNITY_MATRIX_VP);
                if (any(uq < 0.0) || any(uq > 1.0)) break;
                float sraw = DepthAt(uq);
                if (IsSky(sraw)) { prev = dist; continue; }
                float behind = clip.w - LinearEyeDepth(sraw, _ZBufferParams);
                if (behind > 0.0 && behind < max(0.35, dist * 0.25))
                {
                    // Binary refine between the last miss and this hit: sharp contact.
                    float a = prev, b = dist;
                    [unroll] for (int k = 0; k < 5; k++)
                    {
                        float m = 0.5 * (a + b);
                        float3 qm = origin + r * m;
                        float wm = mul(UNITY_MATRIX_VP, float4(qm, 1.0)).w;
                        float2 um = ComputeNormalizedDeviceCoordinates(qm, UNITY_MATRIX_VP);
                        if (wm - LinearEyeDepth(DepthAt(um), _ZBufferParams) > 0.0) b = m; else a = m;
                    }
                    float2 hit = ComputeNormalizedDeviceCoordinates(origin + r * b, UNITY_MATRIX_VP);
                    half edge = saturate(min(min(hit.x, 1.0 - hit.x), min(hit.y, 1.0 - hit.y)) * 10.0);
                    half fade = 1.0 - saturate(b / maxDist);
                    half facing = smoothstep(-0.35, 0.15, dot(r, v)); // rays back at the camera hit things off-screen
                    half base = saturate(0.35 + 0.6 * puddle + 0.2 * _Wet.x * floorish);
                    half amount = edge * fade * facing * shiny * lerp(base, 1.0, fresnel);
                    return half4(SampleSrc(hit), amount);
                }
                prev = dist;
            }
            return 0.0;
        }

        // ---- Volumetric clouds ----------------------------------------------
        // A slab of 3D-noise clouds above the map, ray-marched per pixel (at reduced
        // size), lit by the sun with a short shadow march toward it.
        float CloudDensity(float3 p)
        {
            float h = (p.y - _Clouds.y) / _Clouds.z;
            if (h <= 0.0 || h >= 1.0) return 0.0;
            float3 q = p * 0.0022 + float3(_Clouds.w, 0.0, _Clouds.w * 0.4);
            half2 n = SAMPLE_TEXTURE3D_LOD(_CloudNoise, sampler_CloudNoise, q, 0).rg;
            // Flat-ish bottoms, rounded tops.
            float shapeH = saturate(h * 6.0) * saturate((1.0 - h) * 2.0);
            float d = saturate((n.r * shapeH - (1.0 - _Clouds.x)) * 3.5);
            // Wispy edges: erode thin parts with the detail noise.
            return saturate(d - n.g * 0.4 * (1.0 - d));
        }

        float PhaseHG(float cosT, float g)
        {
            float g2 = g * g;
            return (1.0 - g2) / pow(max(1.0 + g2 - 2.0 * g * cosT, 1e-4), 1.5); // x 4pi: isotropic = 1
        }

        // _SourceTexel: xy = 1/size, zw = size of this (reduced) target. rgb light, a transmittance.
        half4 FragClouds(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            float3 cam = GetCameraPositionWS();
            float3 dir = normalize(ComputeWorldSpacePosition(uv, UNITY_RAW_FAR_CLIP_VALUE, UNITY_MATRIX_I_VP) - cam);
            if (dir.y < 0.01) return half4(0.0, 0.0, 0.0, 1.0);

            float bottom = _Clouds.y, top = _Clouds.y + _Clouds.z;
            float t0 = max(0.0, (bottom - cam.y) / dir.y);
            float t1 = (top - cam.y) / dir.y;
            if (t1 <= t0) return half4(0.0, 0.0, 0.0, 1.0);
            t1 = min(t1, t0 + _Clouds.z * 4.0);   // low angles: cap the path

            int steps = max(4, (int)_CloudSun.w);
            float stepLen = (t1 - t0) / (float)steps;
            float t = t0 + stepLen * Noise(uv * _SourceTexel.zw);
            float3 L = _CloudSun.xyz;
            float cosT = dot(dir, L);
            float phase = lerp(PhaseHG(cosT, 0.55), PhaseHG(cosT, -0.2), 0.35);
            half3 ambient = SampleSrc(uv) * 0.55 + 0.22;   // clouds pick up the sky's own color
            const float sigma = 0.04;

            half transmit = 1.0;
            half3 light = 0.0;
            [loop] for (int i = 0; i < steps; i++)
            {
                float3 p = cam + dir * t;
                float d = CloudDensity(p);
                if (d > 0.01)
                {
                    float toSun = CloudDensity(p + L * 15.0) + CloudDensity(p + L * 45.0) + CloudDensity(p + L * 100.0);
                    float sunT = exp(-toSun * 35.0 * sigma);
                    float powder = 1.0 - exp(-d * stepLen * sigma * 2.0);
                    half3 lit = _CloudLight.rgb * sunT * phase * lerp(1.0, powder * 2.0, 0.35) + ambient * 0.45;
                    float a = exp(-d * stepLen * sigma);
                    light += transmit * lit * (1.0 - a);
                    transmit *= a;
                    if (transmit < 0.03) break;
                }
                t += stepLen;
            }
            // Thin out toward the horizon and far away.
            half fade = saturate(dir.y * 7.0) * saturate(1.0 - t0 / 6000.0);
            return half4(light * fade, lerp(1.0, transmit, fade));
        }

        // ---- Depth of field -------------------------------------------------
        // Runs last on the finished image. _SourceTexel: xy = 1/size.
        float EyeAt(float2 uv)
        {
            float raw = DepthAt(uv);
            return IsSky(raw) ? _ProjectionParams.z : LinearEyeDepth(raw, _ZBufferParams);
        }

        half4 FragFocus(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            half3 src = SampleSrc(uv);
            float focus = _Focus.z > 0.5 ? clamp(EyeAt(float2(0.5, 0.5)), 0.3, 200.0) : _Focus.y;
            float eye = EyeAt(uv);
            float coc = saturate(abs(eye - focus) / max(eye, 0.01)) * _Focus.x;
            if (coc < 0.5) return half4(src, 1.0);

            half3 sum = src;
            half weights = 1.0;
            const int taps = 24;
            [unroll] for (int j = 0; j < taps; j++)
            {
                float angle = (float)j * 2.39996323;      // golden angle: an even disc
                float radius = sqrt(((float)j + 0.5) / (float)taps) * coc;
                float2 tap = uv + float2(cos(angle), sin(angle)) * radius * _SourceTexel.xy;
                float tapEye = EyeAt(tap);
                // Behind us: blurred by our own size. In front: only as far as its own blur reaches,
                // so sharp foreground never smears onto the background and vice versa.
                float tapCoc = tapEye >= eye - 0.05 ? coc : saturate(abs(tapEye - focus) / max(tapEye, 0.01)) * _Focus.x;
                half w = saturate(tapCoc - radius + 1.0);
                sum += SampleSrc(tap) * w;
                weights += w;
            }
            return half4(sum / weights, 1.0);
        }

        // ---- Ray tracing (screen space) ------------------------------------
        // _SourceTexel here: xy = 1/full size (for depth neighbours), zw = full size.
        half4 FragTrace(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            float raw = DepthAt(uv);
            if (IsSky(raw)) return half4(0.0, 0.0, 0.0, 1.0);

            float3 p = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
            float eye = LinearEyeDepth(raw, _ZBufferParams);
            float3 n = NormalAt(uv, p);

            float3 tx = normalize(abs(n.y) < 0.99 ? cross(n, float3(0.0, 1.0, 0.0)) : cross(n, float3(1.0, 0.0, 0.0)));
            float3 ty = cross(n, tx);

            int rays = max(1, (int)_Trace.x);
            int steps = max(1, (int)_Trace.y);
            float len = _Trace.z;
            float thick = _Trace.w;
            float2 pixel = uv * _SourceTexel.zw;
            float n0 = Noise(pixel);
            float n1 = Noise(pixel + float2(37.0, 17.0));
            float3 origin = p + n * (0.02 + eye * 0.002);

            half3 bounce = 0.0;
            half occlusion = 0.0;
            [loop] for (int r = 0; r < rays; r++)
            {
                // R2 sequence offset by the pixel noise: cosine-weighted hemisphere.
                float2 xi = frac(float2(n0, n1) + (float)r * float2(0.7548776662, 0.5698402910));
                float phi = 6.2831853 * xi.x;
                float sinT = sqrt(xi.y);
                float3 dir = tx * (cos(phi) * sinT) + ty * (sin(phi) * sinT) + n * sqrt(1.0 - xi.y);

                [loop] for (int s = 0; s < steps; s++)
                {
                    float f = ((float)s + n1) / (float)steps;
                    float dist = len * max(f * f, 0.01);   // denser steps close to the surface
                    float3 q = origin + dir * dist;
                    float4 clip = mul(UNITY_MATRIX_VP, float4(q, 1.0));
                    if (clip.w <= 0.0) break;
                    float2 uq = ComputeNormalizedDeviceCoordinates(q, UNITY_MATRIX_VP);
                    if (any(uq < 0.0) || any(uq > 1.0)) break;

                    float sraw = DepthAt(uq);
                    if (IsSky(sraw)) continue;
                    float behind = clip.w - LinearEyeDepth(sraw, _ZBufferParams);
                    if (behind > 0.01 && behind < thick)
                    {
                        half near = 1.0 - saturate(dist / len);
                        occlusion += near;
                        bounce += SampleSrc(uq) * lerp(0.5, 1.0, near);
                        break;
                    }
                }
            }
            bounce /= (half)rays;
            occlusion /= (half)rays;
            return half4(bounce, 1.0 - occlusion);
        }

        // _SourceTexel here: xy = 1/size of the trace texture.
        half4 FragDenoise(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            float raw = DepthAt(uv);
            half4 center = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
            if (IsSky(raw)) return center;
            float eye = LinearEyeDepth(raw, _ZBufferParams);
            float tolerance = eye * 0.04 + 0.05;

            half4 sum = 0.0;
            float weights = 0.0;
            int radius = (int)_Perf.y;   // 2 = 5x5 (desktop), 1 = 3x3 (VR)
            float spread = radius > 1 ? 1.5 : 2.0;
            [loop] for (int y = -radius; y <= radius; y++)
            {
                [loop] for (int x = -radius; x <= radius; x++)
                {
                    float2 o = float2(x, y) * _SourceTexel.xy * spread;
                    float2 u = uv + o;
                    half4 s = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, u, 0);
                    float e = LinearEyeDepth(DepthAt(u), _ZBufferParams);
                    float w = exp(-abs(e - eye) / tolerance) * exp(-(float)(x * x + y * y) * 0.18);
                    sum += s * w;
                    weights += w;
                }
            }
            return sum / max(weights, 1e-4);
        }

        // ---- Bloom ------------------------------------------------------
        half4 FragPrefilter(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            float2 t = _SourceTexel.xy;
            // 4-tap box: smoother than a single tap, fewer flickering sparkles.
            half3 c = SampleSrc(uv + float2(-t.x, -t.y)) + SampleSrc(uv + float2(t.x, -t.y))
                    + SampleSrc(uv + float2(-t.x, t.y)) + SampleSrc(uv + float2(t.x, t.y));
            c *= 0.25;
            c = min(c, _Bloom.w);

            half brightness = Max3(c.r, c.g, c.b);
            half knee = max(_Bloom.y, 1e-4);
            half soft = clamp(brightness - _Bloom.x + knee, 0.0, 2.0 * knee);
            soft = soft * soft / (4.0 * knee + 1e-4);
            half contribution = max(soft, brightness - _Bloom.x) / max(brightness, 1e-4);
            return half4(c * contribution, 1.0);
        }

        half4 FragDown(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            float2 t = _SourceTexel.xy * 0.5;
            half3 c = SampleSrc(uv) * 4.0;
            c += SampleSrc(uv - t);
            c += SampleSrc(uv + t);
            c += SampleSrc(uv + float2(t.x, -t.y));
            c += SampleSrc(uv - float2(t.x, -t.y));
            return half4(c * 0.125, 1.0);
        }

        half4 FragUp(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            float2 t = _SourceTexel.xy * 0.5;
            half3 c = SampleSrc(uv + float2(-t.x * 2.0, 0.0));
            c += SampleSrc(uv + float2(-t.x, t.y)) * 2.0;
            c += SampleSrc(uv + float2(0.0, t.y * 2.0));
            c += SampleSrc(uv + float2(t.x, t.y)) * 2.0;
            c += SampleSrc(uv + float2(t.x * 2.0, 0.0));
            c += SampleSrc(uv + float2(t.x, -t.y)) * 2.0;
            c += SampleSrc(uv + float2(0.0, -t.y * 2.0));
            c += SampleSrc(uv + float2(-t.x, -t.y)) * 2.0;
            c /= 12.0;
            half3 higher = SAMPLE_TEXTURE2D_X_LOD(_HigherTex, sampler_LinearClamp, uv, 0).rgb;
            return half4(c + higher, 1.0);
        }

        // ---- Final ------------------------------------------------------
        half3 AcesFitted(half3 x)
        {
            // Narkowicz ACES approximation.
            const half a = 2.51, b = 0.03, c = 2.43, d = 0.59, e = 0.14;
            return saturate((x * (a * x + b)) / (x * (c * x + d) + e));
        }

        float Hash(float2 p)
        {
            p = frac(p * float2(443.897, 441.423));
            p += dot(p, p.yx + 19.19);
            return frac((p.x + p.y) * p.x);
        }

        // ---- Lighting helpers -----------------------------------------------
        // One edge of Lambert's polygon formula: the exact diffuse light from a
        // flat polygon light is a sum over its edges, so a rectangle costs 4 terms.
        float EdgeTerm(float3 a, float3 b, float3 n)
        {
            float d = clamp(dot(a, b), -0.9999, 0.9999);
            float3 cr = cross(a, b);
            float len = length(cr);
            return len > 1e-6 ? acos(d) * dot(cr / len, n) : 0.0;
        }

        // Form factor (0..1) from a rectangle (centre c, half axes ax, ay) to a
        // surface at p facing n. Parts below the surface's horizon are clamped away.
        float RectLight(float3 p, float3 n, float3 c, float3 ax, float3 ay)
        {
            float3 v0 = normalize(c - ax - ay - p);
            float3 v1 = normalize(c + ax - ay - p);
            float3 v2 = normalize(c + ax + ay - p);
            float3 v3 = normalize(c - ax + ay - p);
            float s = EdgeTerm(v0, v1, n) + EdgeTerm(v1, v2, n) + EdgeTerm(v2, v3, n) + EdgeTerm(v3, v0, n);
            float side = dot(cross(ax, ay), p - c) >= 0.0 ? 1.0 : -1.0;
            return max(0.0, -s * side) * 0.15915494;   // 1 / (2 pi)
        }

        // 1 on (and just around) a player's body and hands, else 0.
        half PlayerMask(float3 p)
        {
            half m = 0.0;
            int count = min((int)_CasterInfo.w, NONSENSE_MAX_CASTERS);
            [loop] for (int i = 0; i < count; i++)
            {
                float4 caster = _Casters[i];
                float d = length(p - caster.xyz) - caster.w;
                m = max(m, 1.0 - smoothstep(0.0, caster.w * 0.6 + 0.06, d));
            }
            return m;
        }

        half4 FragFinal(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            float2 t = _SourceTexel.xy;
            float2 fromCenter = uv - 0.5;

            // Chromatic aberration: red and blue pushed apart toward the edges.
            half3 c;
            float2 ca = fromCenter * dot(fromCenter, fromCenter) * _Lens.y * 0.06;
            if (_Lens.y > 0.001)
            {
                c.r = SampleSrc(uv - ca).r;
                c.g = SampleSrc(uv).g;
                c.b = SampleSrc(uv + ca).b;
            }
            else
            {
                c = SampleSrc(uv);
            }

            // Sharpen (contrast-adaptive, CAS-like): stronger on soft detail,
            // weaker where there is already a hard edge, so no halos.
            if (_Lens.x > 0.001)
            {
                half3 n = SampleSrc(uv + float2(0.0, -t.y));
                half3 s = SampleSrc(uv + float2(0.0, t.y));
                half3 e = SampleSrc(uv + float2(t.x, 0.0));
                half3 w = SampleSrc(uv + float2(-t.x, 0.0));
                half3 mn = min(c, min(min(n, s), min(e, w)));
                half3 mx = max(c, max(max(n, s), max(e, w)));
                half3 amp = sqrt(saturate(min(mn, 2.0 - mx) / max(mx, 1e-4)));
                half peak = -1.0 / lerp(8.0, 4.5, saturate(_Lens.x));
                half3 weight = amp * peak;
                c = saturate((c + (n + s + e + w) * weight) / (1.0 + 4.0 * weight));
            }

            // Lighting: relight the surface from its depth normal. Most maps are
            // baked (flat, unlit-looking materials), so the image itself is the
            // surface color and the new light scales and adds to it.
            if (_Light0.w > 0.001 || _AreaInfo.x > 0.5 || _AreaInfo.z > 0.5 || _Sss.x > 0.001)
            {
                float lraw = DepthAt(uv);
                if (!IsSky(lraw) && LinearEyeDepth(lraw, _ZBufferParams) < 150.0)
                {
                    float3 p = ComputeWorldSpacePosition(uv, lraw, UNITY_MATRIX_I_VP);
                    float3 n = NormalAt(uv, p);
                    float3 V = normalize(GetCameraPositionWS() - p);
                    float3 L = _Light0.xyz;
                    half sss = 0.0;
                    if (_Sss.x > 0.001) sss = _Sss.x * (_Sss.w > 0.5 ? PlayerMask(p) : 1.0);

                    // Subsurface: light spreads a little under the surface, so skin and fur
                    // look soft. A small depth-aware blur, kept on the same surface.
                    if (sss > 0.001)
                    {
                        float leye = LinearEyeDepth(lraw, _ZBufferParams);
                        float2 r = t * (1.0 + 3.0 * _Sss.y) * saturate(2.0 / max(leye, 0.5)) * 2.0;
                        half3 sum = c;
                        half wsum = 1.0;
                        [unroll] for (int k = 0; k < 4; k++)
                        {
                            float2 o = float2(k == 0 ? 1.0 : k == 1 ? -1.0 : 0.0, k == 2 ? 1.0 : k == 3 ? -1.0 : 0.0) * r;
                            float e = LinearEyeDepth(DepthAt(uv + o), _ZBufferParams);
                            half w = exp(-abs(e - leye) * 30.0);
                            sum += SampleSrc(uv + o) * w;
                            wsum += w;
                        }
                        c = lerp(c, sum / wsum, saturate(sss * 0.6));
                    }
                    half3 albedo = saturate(c * 1.5 + 0.04);

                    // Diffuse lighting: sun (wrapped Lambert) + sky from above, normalised
                    // so a typical surface keeps its brightness while shapes gain shading.
                    if (_Light0.w > 0.001)
                    {
                        float ndl = dot(n, L);
                        half wrap = _Light1.w;
                        half lambert = saturate((ndl + wrap) / (1.0 + wrap));
                        half3 sunDiff = lambert.xxx;
                        if (sss > 0.001)
                        {
                            // Light bleeds past the shadow edge and picks up the scatter color.
                            half sw = _Sss.y;
                            half soft = saturate((ndl + sw) / (1.0 + sw));
                            half3 bleed = soft * lerp(_SssColor.rgb, 1.0, lambert);
                            sunDiff = lerp(sunDiff, max(sunDiff, bleed), saturate(sss));
                        }
                        half3 sky = lerp(_Light2.rgb * 0.45, _Light2.rgb, n.y * 0.5 + 0.5) * _Light2.w;
                        half3 lit = _Light1.rgb * sunDiff + sky;
                        half3 typical = _Light1.rgb * 0.5 + _Light2.rgb * 0.8 * _Light2.w;
                        half norm = max(dot(typical, half3(0.2126, 0.7152, 0.0722)), 0.05);
                        half3 relit = clamp(lit / norm, 0.15, 2.5);
                        c = lerp(c, c * relit, saturate(_Light0.w));
                    }

                    // Translucency: the sun shining through thin parts (ears, hands, leaves).
                    if (sss > 0.001 && _Sss.z > 0.001)
                    {
                        half back = pow(saturate(dot(V, -L)), 3.0);
                        half away = saturate(0.5 - dot(n, L) * 0.5);
                        c += _SssColor.rgb * _Light1.rgb * albedo * (back * away * _Sss.z * sss * 0.9);
                    }

                    // Area lights: placed panels (exact rectangle light) and lamps (round lights).
                    half3 area = 0.0;
                    int ac = min((int)_AreaInfo.x, NONSENSE_MAX_AREA);
                    [loop] for (int i = 0; i < ac; i++)
                    {
                        float3 ctr = _AreaPos[i].xyz;
                        float3 toP = p - ctr;
                        float dist = length(toP);
                        float reach = _AreaY[i].w;
                        if (dist > reach) continue;
                        float3 ax = _AreaX[i].xyz;
                        float3 ay = _AreaY[i].xyz;
                        if (_AreaPos[i].w < 0.5 && dot(toP, cross(ax, ay)) <= 0.0) continue;   // behind a one-sided panel
                        half fade = saturate(1.0 - dist / reach);
                        area += _AreaCol[i].rgb * (RectLight(p, n, ctr, ax, ay) * fade * fade * 3.0);
                    }
                    int lc = min((int)_AreaInfo.z, NONSENSE_MAX_LIGHTS);
                    float lr = max(_AreaInfo.w, 0.02);
                    [loop] for (int j = 0; j < lc; j++)
                    {
                        float3 d = _GlowPos[j].xyz - p;
                        float reach = _GlowPos[j].w;
                        float dl2 = dot(d, d);
                        if (dl2 > reach * reach) continue;
                        float dl = sqrt(max(dl2, 1e-4));
                        // Sphere light: solid angle x cosine, softened at the horizon by its size.
                        float sinA = saturate(lr / dl);
                        float ndl = dot(n, d / dl);
                        half e = sinA * sinA * saturate((ndl + sinA) / (1.0 + sinA));
                        half fade = saturate(1.0 - dl / reach);
                        area += _GlowCol[j].rgb * (min(e, 1.0) * fade * fade * 2.0);
                    }
                    c += albedo * min(area * _AreaInfo.y, 8.0);
                }
            }

            // Bloom.
            half3 bloom = SAMPLE_TEXTURE2D_X_LOD(_BloomTex, sampler_LinearClamp, uv, 0).rgb;
            c += bloom * _BloomTint.rgb * _Bloom.z;

            // Ray-traced light: darken where rays hit something close (AO), and
            // add the light bounced off what they hit, colored by this surface.
            if (_TraceMix.w > 0.5)
            {
                half4 tr = SAMPLE_TEXTURE2D_X_LOD(_TraceTex, sampler_LinearClamp, uv, 0);
                half ao = lerp(1.0, tr.a, _TraceMix.y);
                half3 albedo = saturate(c * 1.6 + 0.12);
                c = c * ao + tr.rgb * albedo * _TraceMix.x * ao;
            }

            // Rain: wet ground is darker (the reflections below then sit on top).
            if (_Wet.x > 0.001)
            {
                float wraw = DepthAt(uv);
                if (!IsSky(wraw) && LinearEyeDepth(wraw, _ZBufferParams) < 80.0)
                {
                    float3 wp = ComputeWorldSpacePosition(uv, wraw, UNITY_MATRIX_I_VP);
                    float3 wn = NormalAt(uv, wp);
                    half wf = smoothstep(0.55, 0.85, wn.y) * _Wet.x;
                    c *= lerp(1.0, 0.7, wf);
                }
            }

            // Reflections: glossy surfaces mirror what their reflected ray hit.
            if (_ReflectMix.w > 0.5)
            {
                half4 rf = SAMPLE_TEXTURE2D_X_LOD(_ReflectTex, sampler_LinearClamp, uv, 0);
                half a = saturate(rf.a * _ReflectMix.x);
                c = c * (1.0 - a * 0.55) + rf.rgb * a;
            }

            // Player shadows, traced analytically: a ray from this surface toward
            // the light is tested against every body/hand sphere. Soft penumbra
            // that widens with height, fading out for players far above.
            if (_CasterInfo.x > 0.5)
            {
                float sraw = DepthAt(uv);
                // Only near the camera: nobody sees a player's shadow 20 m away, and it saves VR time.
                if (!IsSky(sraw) && LinearEyeDepth(sraw, _ZBufferParams) < 20.0)
                {
                    float3 p = ComputeWorldSpacePosition(uv, sraw, UNITY_MATRIX_I_VP);
                    float3 n = NormalAt(uv, p);
                    float3 L = _ShadowLight.xyz;
                    half facing = saturate(dot(n, L) * 2.5);
                    if (facing > 0.01)
                    {
                        half shade = 0.0;
                        int count = min((int)_CasterInfo.x, NONSENSE_MAX_CASTERS);
                        [loop] for (int i = 0; i < count; i++)
                        {
                            float4 caster = _Casters[i];
                            float3 toC = caster.xyz - p;
                            float r = caster.w;
                            float along = dot(toC, L);
                            // The surface must be clearly below the sphere along the light:
                            // a player's own skin (at or above its sphere) never self-shadows.
                            if (along < r * 1.05 || along > 3.0) continue;
                            float d = length(toC - L * along);
                            // Penumbra grows with the gap between player and ground.
                            float soft = r * 0.15 + (along - r) * (0.04 + 0.3 * _CasterInfo.z);
                            half s = 1.0 - smoothstep(r * 0.85 - soft, r + soft, d);
                            s *= 1.0 - smoothstep(1.6, 3.0, along);
                            shade = max(shade, s);
                        }
                        // Darker core, slightly cool like real shade (lit by the blue sky only).
                        half k = saturate(shade * facing * _CasterInfo.y);
                        c = lerp(c, c * half3(0.10, 0.12, 0.17), k);
                    }
                }
            }

            // Volumetric clouds, only where the sky shows.
            if (_Clouds.x > 0.001 && IsSky(DepthAt(uv)))
            {
                half4 cl = SAMPLE_TEXTURE2D_X_LOD(_CloudTex, sampler_LinearClamp, uv, 0);
                c = c * cl.a + cl.rgb;
            }

            // Depth fog: real distance (and optional height) from the scene depth,
            // so it works on every map whatever shaders the map uses.
            if (_FogColor.a > 0.001)
            {
                float raw = DepthAt(uv);
            #if UNITY_REVERSED_Z
                bool sky = raw <= 1e-5;
            #else
                bool sky = raw >= 1.0 - 1e-5;
            #endif
                half fog;
                if (sky)
                {
                    fog = _FogMode.y * _FogColor.a;
                }
                else
                {
                    float eye = LinearEyeDepth(raw, _ZBufferParams);
                    float d = max(0.0, eye - _FogShape.x);
                    fog = 1.0 - exp(-d * 3.0 * _FogColor.a / max(_FogShape.y, 1.0));
                    if (_FogMode.x > 0.001)
                    {
                        float3 world = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                        half below = saturate((_FogShape.z - world.y) / max(_FogShape.w, 0.01));
                        fog *= lerp(1.0, below, _FogMode.x);
                    }
                }
                c = lerp(c, _FogColor.rgb, saturate(fog));
            }

            // Light glow: lit haze around every nearby lamp. Along this pixel's view
            // ray (camera to the surface), the light scattered by the air from a
            // point light is the integral of 1/(h^2 + (t - t0)^2), which has a
            // closed form, so no ray march is needed. Walls in front of a lamp end
            // the ray early, so they block its glow. 3D noise turns it into smoke.
            if (_GlowInfo.x > 0.5)
            {
                float graw = DepthAt(uv);
                float3 o = GetCameraPositionWS();
                float3 dv = ComputeWorldSpacePosition(uv, graw, UNITY_MATRIX_I_VP) - o;
                float dl = max(length(dv), 1e-4);
                float L = IsSky(graw) ? 400.0 : dl;
                float3 vdir = dv / dl;
                half3 glow = 0.0;
                int count = min((int)_GlowInfo.x, NONSENSE_MAX_LIGHTS);
                [loop] for (int i = 0; i < count; i++)
                {
                    float reach = _GlowPos[i].w;
                    float3 ol = _GlowPos[i].xyz - o;
                    float t0 = dot(ol, vdir);
                    float h = sqrt(max(dot(ol, ol) - t0 * t0, 1e-4));
                    if (h > reach) continue;
                    h = max(h, 0.05);
                    float scatter = min((atan((L - t0) / h) + atan(t0 / h)) / h, 12.0);
                    half fall = saturate(1.0 - h / reach);
                    fall *= fall;
                    half smoke = 1.0;
                    if (_GlowInfo.z > 0.001)
                    {
                        float3 q = o + vdir * clamp(t0, 0.0, L);
                        float3 nq = q * 0.33 + float3(_GlowInfo.w * 0.031, _GlowInfo.w * 0.052, _GlowInfo.w * 0.017);
                        half sn = SAMPLE_TEXTURE3D_LOD(_CloudNoise, sampler_CloudNoise, nq, 0).r;
                        smoke = lerp(1.0, saturate(sn * 2.4 - 0.3), _GlowInfo.z);
                    }
                    glow += _GlowCol[i].rgb * (scatter * fall * smoke);
                }
                c += min(glow * _GlowInfo.y, 6.0);
            }

            // Sun rays: march from this pixel toward the sun on screen and
            // count how much open sky lies on the way (light shafts).
            if (_SunDir.w > 0.001)
            {
                float3 sunPos = GetCameraPositionWS() + _SunDir.xyz * 1000.0;
                float4 sclip = mul(UNITY_MATRIX_VP, float4(sunPos, 1.0));
                float2 suv = sclip.w > 0.0 ? ComputeNormalizedDeviceCoordinates(sunPos, UNITY_MATRIX_VP) : float2(-9.0, -9.0);
                // Skip the whole march when the sun is nowhere near the view.
                if (sclip.w > 0.0 && length(suv - 0.5) < 1.15)
                {
                    int samples = max(8, (int)_Perf.x);
                    float2 delta = (suv - uv) / (float)samples;
                    float jitter = Ign(uv * _SourceTexel.zw);
                    // Same shaft length whatever the sample count (VR uses fewer).
                    half fall = pow(0.93, 28.0 / (float)samples);
                    half light = 0.0, decay = 1.0;
                    [loop] for (int i = 0; i < samples; i++)
                    {
                        float2 p = uv + delta * ((float)i + jitter);
                        if (any(p < 0.0) || any(p > 1.0)) break;
                        light += (IsSky(DepthAt(p)) ? 1.0 : 0.0) * decay;
                        decay *= fall;
                    }
                    light *= (1.0 - fall) / max(1.0 - pow(fall, (float)samples), 1e-3); // / sum of the series
                    half2 aspect = half2(_SourceTexel.z * _SourceTexel.y, 1.0);
                    half nearSun = exp(-length((uv - suv) * aspect) * 2.2);
                    half onScreen = saturate(1.6 - length(suv - 0.5) * 1.4);
                    c += _SunColor.rgb * saturate(light) * nearSun * onScreen * _SunDir.w;
                }
            }

            // Exposure and white balance (linear light).
            c *= exp2(_Grade.x);
            c *= _WhiteBalance.rgb;

            if (_Misc.x > 0.5) c = AcesFitted(c * 0.8);

            // Grade in display space so the sliders feel even.
            half3 g = LinearToSRGB(max(c, 0.0));
            g = (g - 0.5) * _Grade.y + 0.5;

            half luma = dot(g, half3(0.2126, 0.7152, 0.0722));
            g = lerp(luma.xxx, g, _Grade.z);
            // Vibrance: boost dull colors more than already-saturated ones.
            half sat = Max3(g.r, g.g, g.b) - Min3(g.r, g.g, g.b);
            g = lerp(luma.xxx, g, 1.0 + _Grade.w * (1.0 - saturate(sat)));

            // Split toning: tint the shadows and the highlights separately.
            half l = saturate(luma);
            half sw = (1.0 - smoothstep(0.0, 0.6, l)) * _ShadowTint.a;
            half hw = smoothstep(0.4, 1.0, l) * _HighlightTint.a;
            g = lerp(g, g * _ShadowTint.rgb * 2.0, sw);
            g = lerp(g, g * _HighlightTint.rgb * 2.0, hw);

            // Vignette.
            float2 v = fromCenter * float2(lerp(1.0, _SourceTexel.z * _SourceTexel.y, _Misc.z), 1.0);
            half vignette = saturate(pow(saturate(dot(v, v) * 2.2), 1.4) * _Lens.z * 1.6);
            g = lerp(g, g * _VignetteColor.rgb, vignette);

            // Film grain.
            if (_Lens.w > 0.001)
            {
                float n = Hash(uv * _SourceTexel.zw + frac(_Misc.y) * 117.0) - 0.5;
                g += n * _Lens.w * 0.12;
            }

            c = SRGBToLinear(max(g, 0.0));
            return half4(c, 1.0);
        }
        ENDHLSL

        Pass { Name "Prefilter" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragPrefilter
            ENDHLSL }
        Pass { Name "Down" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDown
            ENDHLSL }
        Pass { Name "Up" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragUp
            ENDHLSL }
        Pass { Name "Final" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragFinal
            ENDHLSL }
        Pass { Name "Trace" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragTrace
            ENDHLSL }
        Pass { Name "Denoise" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDenoise
            ENDHLSL }
        Pass { Name "Reflect" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragReflect
            ENDHLSL }
        Pass { Name "Focus" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragFocus
            ENDHLSL }
        Pass { Name "Clouds" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragClouds
            ENDHLSL }
        Pass { Name "Temporal" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragTemporal
            ENDHLSL }
    }
    Fallback Off
}
