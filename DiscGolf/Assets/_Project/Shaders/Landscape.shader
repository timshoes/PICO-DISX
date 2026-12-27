// The valley: per-vertex colour (grass, meadow, dirt, granite, red sandstone, baked by the builder)
// plus fine detail from a tiling noise texture, lit by the sun with shadows and sky light, with
// distance haze. Built for Quest 2 / PICO 4 class GPUs.
Shader "DiscGolf/Landscape"
{
    Properties
    {
        _DetailTex ("Detail noise", 2D) = "gray" {}
        _DetailScale ("Detail scale (1/m)", Float) = 0.35
        _DetailStrength ("Detail strength", Range(0, 1)) = 0.35
        _HazeColor ("Haze colour (a: strength)", Color) = (0.70, 0.80, 0.92, 0.6)
        _HazeDistance ("Haze distance (m)", Float) = 2200
        _Smoothness ("Smoothness", Range(0, 1)) = 0.1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_DetailTex); SAMPLER(sampler_DetailTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _DetailTex_ST;
                float _DetailScale;
                float _DetailStrength;
                float4 _HazeColor;
                float _HazeDistance;
                float _Smoothness;
            CBUFFER_END
            #include "LandscapeCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionOS = v.positionOS.xyz;
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                // Detail: two scales of noise in the course's own space, so it doesn't swim when the
                // course moves. Steep faces sample the side plane.
                float steep = saturate((0.75 - n.y) * 3.0);
                float2 uvTop = i.positionOS.xz * _DetailScale;
                float2 uvSide = float2(i.positionOS.x + i.positionOS.z, i.positionOS.y) * _DetailScale * 0.5;
                half d1 = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, lerp(uvTop, uvSide, steep)).r;
                half d2 = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, lerp(uvTop, uvSide, steep) * 0.13).r;
                half detail = (d1 * 0.6 + d2 * 0.4) * 2.0 - 1.0;
                half3 albedo = i.color.rgb * (1.0 + detail * _DetailStrength);

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord);
                half ndl = saturate(dot(n, sun.direction));
                half3 direct = sun.color * ndl * sun.shadowAttenuation;
                half3 sky = SampleSH(n);
                // A little extra darkening in hollows (baked in vertex alpha as occlusion).
                half ao = lerp(0.55, 1.0, i.color.a);
                half3 c = albedo * (direct + sky * ao);
                c = ApplyHaze(c, i.positionWS);
                return half4(c, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; };
            V vertShadow(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 fragShadow(V i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vertDepth(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half4 fragDepth(V i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
