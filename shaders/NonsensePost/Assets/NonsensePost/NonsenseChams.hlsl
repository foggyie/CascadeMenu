// Shared code for the Nonsense chams looks (Nonsense/Chams/*).
// Drawn on other players' rigs in place of their materials, usually through
// walls (_ZTest = Always). VR single-pass instanced sits behind the custom
// NONSENSE_XR keyword, like the screen shaders, so the bundle build can't strip it.
#ifndef NONSENSE_CHAMS_INCLUDED
#define NONSENSE_CHAMS_INCLUDED

#if defined(NONSENSE_XR)
    #define STEREO_INSTANCING_ON
#endif

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/EntityLighting.hlsl"

CBUFFER_START(UnityPerMaterial)
    half4 _Color;
    half4 _Color2;
    float _Intensity;
    float _RimPower;
    float _Fill;
    float _Param;     // look-specific: line density / thickness / refraction
    float _Speed;
CBUFFER_END

// Frosted copy of the scene (Nonsense glass pass). _NonsenseGlassReady = 1 when it's live.
TEXTURE2D_X(_NonsenseGlassTex);
SAMPLER(sampler_NonsenseGlassTex);
float _NonsenseGlassReady;

struct ChamsAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct ChamsVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS   : TEXCOORD1;
    UNITY_VERTEX_OUTPUT_STEREO
};

ChamsVaryings ChamsVert(ChamsAttributes v)
{
    ChamsVaryings o = (ChamsVaryings)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
    o.normalWS = TransformObjectToWorldNormal(v.normalOS);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    return o;
}

float Fresnel(float3 n, float3 v, float power)
{
    return pow(saturate(1.0 - abs(dot(n, v))), max(power, 0.01));
}

// A bright studio around the player, for when the map has no reflection probe.
half3 StudioEnv(float3 r)
{
    float y = r.y;
    half3 zenith = half3(0.55, 0.62, 0.75);
    half3 horizon = half3(0.95, 0.96, 1.0);
    half3 ground = half3(0.12, 0.12, 0.14);
    half3 c = y >= 0 ? lerp(horizon, zenith, saturate(y * 1.4)) : lerp(horizon * 0.6, ground, saturate(-y * 4.0));
    // Soft boxes: a band above and two side panels, like a product photo.
    c += 2.2 * exp(-pow((y - 0.42) * 9.0, 2.0));
    c += 1.2 * exp(-pow((r.x - 0.75) * 7.0, 2.0)) * saturate(y + 0.6);
    c += 0.8 * exp(-pow((r.z + 0.8) * 7.0, 2.0)) * saturate(y + 0.6);
    return c;
}

half3 Environment(float3 r, float roughness)
{
    half4 enc = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, r, roughness * 6.0);
    half3 probe = DecodeHDREnvironment(enc, unity_SpecCube0_HDR);
    half3 studio = StudioEnv(r);
    // A dark or missing probe: use the studio. A real one: mostly the map itself.
    float lum = dot(probe, half3(0.299, 0.587, 0.114));
    return lerp(studio, probe * 1.3 + studio * 0.25, saturate(lum * 3.0));
}

float2 ScreenUV(float4 positionCS)
{
    return GetNormalizedScreenSpaceUV(positionCS);
}

half3 GlassBehind(float2 uv)
{
    return SAMPLE_TEXTURE2D_X(_NonsenseGlassTex, sampler_NonsenseGlassTex, UnityStereoTransformScreenSpaceTex(uv)).rgb;
}

#endif
