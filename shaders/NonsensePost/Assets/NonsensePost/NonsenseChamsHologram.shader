// Hologram: scan lines rolling up the body, a bright rim and a little flicker.
Shader "Nonsense/Chams/Hologram"
{
    Properties
    {
        _Color ("Color", Color) = (0.25,0.95,1,1)
        _Color2 ("Rim", Color) = (0.8,1,1,1)
        _Intensity ("Brightness", Float) = 1.2
        _RimPower ("Rim power", Float) = 2
        _Fill ("Fill", Float) = 0.18
        _Param ("Lines per metre", Float) = 40
        _Speed ("Scroll speed", Float) = 0.6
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

            float Hash(float x) { return frac(sin(x * 91.3458) * 47453.5453); }

            half4 Frag(ChamsVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float f = Fresnel(n, v, _RimPower);
                float t = _Time.y;
                float line_ = frac(i.positionWS.y * _Param - t * _Speed);
                float scan = smoothstep(0.0, 0.15, line_) * smoothstep(0.5, 0.35, line_);
                float sweep = exp(-pow(frac(i.positionWS.y * 0.6 - t * 0.35) - 0.5, 2.0) * 300.0);
                float flicker = 0.88 + 0.12 * Hash(floor(t * 18.0));
                float a = saturate((_Fill + scan * 0.35 + f * 0.9 + sweep * 0.6) * flicker * _Intensity);
                half3 c = _Color.rgb * (0.7 + scan * 0.5 + sweep) + _Color2.rgb * f;
                return half4(c * flicker, a * _Color.a);
            }
            ENDHLSL
        }
    }
}
