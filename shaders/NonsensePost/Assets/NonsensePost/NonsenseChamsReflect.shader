// Chrome: the player mirrors the map (or a studio when the map has no probe).
Shader "Nonsense/Chams/Reflect"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Color2 ("Rim", Color) = (1,1,1,1)
        _Intensity ("Shine", Float) = 1
        _RimPower ("Rim power", Float) = 3
        _Fill ("Unused", Float) = 0
        _Param ("Roughness", Float) = 0.08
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
                float3 r = reflect(-v, n);
                float f = Fresnel(n, v, _RimPower);
                half3 env = Environment(r, saturate(_Param));
                half3 c = env * _Color.rgb * (0.55 + 0.45 * f) * _Intensity + _Color2.rgb * f * 0.35;
                return half4(c, _Color.a);
            }
            ENDHLSL
        }
    }
}
