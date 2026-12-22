// Fresnel glow: a glowing outline that fades toward the middle of the body.
Shader "Nonsense/Chams/Fresnel"
{
    Properties
    {
        _Color ("Glow", Color) = (0.3,0.85,1,1)
        _Color2 ("Core", Color) = (0.3,0.85,1,1)
        _Intensity ("Glow", Float) = 1.6
        _RimPower ("Rim power", Float) = 2.2
        _Fill ("Fill", Float) = 0.12
        _Param ("Unused", Float) = 0
        _Speed ("Pulse", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 8
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst", Float) = 1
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
                float pulse = 1.0 + 0.25 * sin(_Time.y * _Speed * 6.2831853) * step(0.001, _Speed);
                float a = saturate((f * _Intensity + _Fill) * pulse);
                half3 c = lerp(_Color2.rgb, _Color.rgb, f) * (0.6 + f * _Intensity);
                return half4(c, a * _Color.a);
            }
            ENDHLSL
        }
    }
}
