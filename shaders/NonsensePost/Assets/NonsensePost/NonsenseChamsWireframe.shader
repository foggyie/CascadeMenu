// Wireframe ESP: every triangle edge of the player's mesh, crisp at any distance.
// A geometry shader gives each triangle its corner weights; the fragment draws
// a line where one of them is near zero, a fixed number of pixels wide.
Shader "Nonsense/Chams/Wireframe"
{
    Properties
    {
        _Color ("Lines", Color) = (0.3,1,0.6,1)
        _Color2 ("Fill", Color) = (0.3,1,0.6,1)
        _Intensity ("Brightness", Float) = 1.3
        _RimPower ("Rim power", Float) = 3
        _Fill ("Fill", Float) = 0.06
        _Param ("Line width (px)", Float) = 1.2
        _Speed ("Unused", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 8
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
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
            #pragma require geometry
            #pragma multi_compile_local _ NONSENSE_XR
            #pragma vertex Vert
            #pragma geometry Geom
            #pragma fragment Frag
            #include "NonsenseChams.hlsl"

            // The vertex stage keeps the eye as plain data: only the geometry
            // stage may write the render-target slice.
            struct V2G
            {
                float4 positionCS : TEXCOORD3;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                nointerpolation uint eye : TEXCOORD2;
            };

            struct G2F
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 bary       : TEXCOORD2;
            #if defined(UNITY_STEREO_INSTANCING_ENABLED)
                uint slice : SV_RenderTargetArrayIndex;
            #endif
            };

            V2G Vert(ChamsAttributes v)
            {
                V2G o = (V2G)0;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
            #if defined(UNITY_STEREO_INSTANCING_ENABLED)
                o.eye = unity_StereoEyeIndex;
            #else
                o.eye = 0;
            #endif
                return o;
            }

            [maxvertexcount(3)]
            void Geom(triangle V2G p[3], inout TriangleStream<G2F> stream)
            {
                [unroll] for (int k = 0; k < 3; k++)
                {
                    G2F o;
                    o.positionCS = p[k].positionCS;
                    o.positionWS = p[k].positionWS;
                    o.normalWS = p[k].normalWS;
                    o.bary = k == 0 ? float3(1, 0, 0) : (k == 1 ? float3(0, 1, 0) : float3(0, 0, 1));
                #if defined(UNITY_STEREO_INSTANCING_ENABLED)
                    o.slice = p[0].eye;
                #endif
                    stream.Append(o);
                }
            }

            half4 Frag(G2F i) : SV_Target
            {
                float3 d = fwidth(i.bary);
                float3 px = i.bary / max(d, 1e-5);
                float edge = 1.0 - saturate(min(px.x, min(px.y, px.z)) - _Param + 0.5);
                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float f = Fresnel(n, v, _RimPower);
                float a = saturate(edge * _Intensity + _Fill + f * _Fill * 2.0);
                half3 c = lerp(_Color2.rgb, _Color.rgb * _Intensity, edge);
                return half4(c, a * _Color.a);
            }
            ENDHLSL
        }
    }
}
