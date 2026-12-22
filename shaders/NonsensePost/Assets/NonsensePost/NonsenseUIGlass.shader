// Frosted glass for Nonsense's menu panels and HUDs: the blurred scene behind
// the panel (_NonsenseGlassTex, made by the Nonsense glass pass), tinted, with
// a little grain and a soft light along the top edge. Works like UI/Default
// otherwise (sprite alpha, vertex color, stencil masks).
// _Overlay = 1 for screen-overlay canvases (PC menus), drawn after the camera.
Shader "Nonsense/UI/Glass"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _GlassTint ("Glass tint", Color) = (0.08,0.09,0.12,1)
        _TintAmount ("Tint amount", Float) = 0.45
        _Brightness ("Brightness", Float) = 1
        _Grain ("Grain", Float) = 0.025
        _Overlay ("Screen overlay", Float) = 0
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" "RenderPipeline" = "UniversalPipeline" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Glass"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_local _ NONSENSE_XR
            #pragma vertex Vert
            #pragma fragment Frag
            #if defined(NONSENSE_XR)
                #define STEREO_INSTANCING_ON
            #endif
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D_X(_NonsenseGlassTex);
            SAMPLER(sampler_NonsenseGlassTex);
            float _NonsenseGlassReady;
            float4 _NonsenseGlassScreen;   // camera target width, height, 1/w, 1/h

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _GlassTint;
                float _TintAmount;
                float _Brightness;
                float _Grain;
                float _Overlay;
                float4 _MainTex_ST;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 local : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color * _Color;
                o.uv = v.uv;
                o.local = v.uv;
                return o;
            }

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 sprite = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                // A see-through panel still turns into solid glass; fades (alpha toward 0) still work.
                half alpha = sprite.a * smoothstep(0.0, 0.35, i.color.a);
                clip(alpha - 0.001);

                float2 uv;
                if (_Overlay > 0.5)
                {
                    // Screen overlay: pixel position on the back buffer (top-down) to the copy's UV.
                    uv = i.positionCS.xy * _NonsenseGlassScreen.zw;
                    uv.y = 1.0 - uv.y;
                }
                else
                {
                    uv = GetNormalizedScreenSpaceUV(i.positionCS);
                }
                uv = saturate(uv);

                half3 behind = _NonsenseGlassReady > 0.5
                    ? SAMPLE_TEXTURE2D_X(_NonsenseGlassTex, sampler_NonsenseGlassTex, UnityStereoTransformScreenSpaceTex(uv)).rgb
                    : _GlassTint.rgb;
                half3 tint = lerp(_GlassTint.rgb, i.color.rgb * _GlassTint.rgb * 2.0, 0.35);
                half3 c = lerp(behind * _Brightness, tint, saturate(_TintAmount));
                c += (Hash(i.positionCS.xy) - 0.5) * _Grain;
                return half4(c, alpha);
            }
            ENDHLSL
        }
    }
}
