// Blur passes for the frosted-glass copy of the scene (_NonsenseGlassTex).
// Pass 0 Down: 5-tap box down-sample. Pass 1 Blur H, Pass 2 Blur V: 9-tap Gaussian.
Shader "Hidden/Nonsense/GlassBlur"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_local _ NONSENSE_XR
        #if defined(NONSENSE_XR)
            #define STEREO_INSTANCING_ON
        #endif
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        float4 _SourceTexel;   // xy = 1/size of the source

        half3 Src(float2 uv)
        {
            return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb;
        }

        half4 FragDown(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            float2 t = _SourceTexel.xy;
            half3 c = Src(uv) * 4.0;
            c += Src(uv + float2(-t.x, -t.y));
            c += Src(uv + float2( t.x, -t.y));
            c += Src(uv + float2(-t.x,  t.y));
            c += Src(uv + float2( t.x,  t.y));
            return half4(c * 0.125, 1.0);
        }

        half3 Gauss(float2 uv, float2 step_)
        {
            half3 c = Src(uv) * 0.2270270270;
            c += (Src(uv + step_ * 1.3846153846) + Src(uv - step_ * 1.3846153846)) * 0.3162162162;
            c += (Src(uv + step_ * 3.2307692308) + Src(uv - step_ * 3.2307692308)) * 0.0702702703;
            return c;
        }

        half4 FragBlurH(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            return half4(Gauss(input.texcoord, float2(_SourceTexel.x, 0)), 1.0);
        }

        half4 FragBlurV(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            return half4(Gauss(input.texcoord, float2(0, _SourceTexel.y)), 1.0);
        }
        ENDHLSL

        Pass { Name "Down" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDown
            ENDHLSL }
        Pass { Name "BlurH" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBlurH
            ENDHLSL }
        Pass { Name "BlurV" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBlurV
            ENDHLSL }
    }
}
