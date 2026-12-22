// Glass: frosted, slightly bent view of what's behind, with a bright edge and reflections.
Shader "Nonsense/Chams/Glass"
{
    Properties
    {
        _Color ("Tint", Color) = (0.75,0.9,1,1)
        _Color2 ("Edge", Color) = (1,1,1,1)
        _Intensity ("Reflections", Float) = 0.6
        _RimPower ("Rim power", Float) = 2.5
        _Fill ("Tint amount", Float) = 0.35
        _Param ("Refraction", Float) = 0.04
        _Speed ("Unused", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 8
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst", Float) = 10
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+500" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Chams"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite Off ZTest [_ZTest] Cull [_Cull] Blend [_SrcBlend] [_DstBlend]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_local _ NONSENSE_XR
            #pragma vertex ChamsVert
            #pragma fragment Frag
            #include "NonsenseChams.hlsl"

            half4 Frag(ChamsVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float f = Fresnel(n, v, _RimPower);
                float3 nv = mul((float3x3)GetWorldToViewMatrix(), n);
                float2 uv = saturate(ScreenUV(i.positionCS) + nv.xy * _Param);
                half3 behind = _NonsenseGlassReady > 0.5 ? GlassBehind(uv) : half3(0.5, 0.55, 0.6);
                half3 body = lerp(behind, behind * _Color.rgb, saturate(_Fill)) + _Color.rgb * 0.06;
                half3 env = Environment(reflect(-v, n), 0.05) * _Intensity;
                half3 c = lerp(body, env, f * 0.65) + _Color2.rgb * pow(f, 3.0) * 0.8;
                return half4(c, _Color.a);
            }
            ENDHLSL
        }
    }
}
