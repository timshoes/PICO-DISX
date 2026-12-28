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
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float flags : TEXCOORD3;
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
                o.flags = v.uv.x;
                return o;
            }

            // Cheap value noise in course space, for variation larger than the detail texture.
            half Patch(float2 p) { return SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, p).r; }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 p = i.positionOS;
                half3 base = i.color.rgb;
                // What is this surface? Read from its baked colour: foliage is green-led, sandstone
                // red-led. Everything else (granite, dirt, wood) gets the plain treatment.
                half foliage = saturate((base.g - max(base.r, base.b) * 1.08) * 9.0);
                // uv.x = 1 marks surfaces that are red but not layered rock (sequoia bark, wood).
                half sand = saturate((base.r - base.g * 1.2) * 7.0) * saturate((base.r - base.b * 1.5) * 7.0) * (1.0 - saturate(i.flags));
                float steep = saturate((0.75 - n.y) * 3.0);

                // Detail: two scales of noise in the course's own space (no swimming when the course
                // moves). Steep faces sample the side plane.
                float2 uvTop = p.xz * _DetailScale;
                float2 uvSide = float2(p.x + p.z, p.y) * _DetailScale * 0.5;
                float2 uv = lerp(uvTop, uvSide, steep);
                half d1 = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, uv).r;
                half d2 = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, uv * 0.13).r;
                half detail = (d1 * 0.6 + d2 * 0.4) * 2.0 - 1.0;

                // Big soft patches (tens of metres) so a meadow or a forest is never one flat colour:
                // drier yellow-green, lusher blue-green, sun-bleached rock.
                half big = Patch(p.xz * 0.006) * 2.0 - 1.0;
                half3 albedo = base;
                albedo *= 1.0 + big * 0.10;
                albedo.r += big * 0.035 * (foliage + 0.3);
                albedo.b -= big * 0.02 * foliage;

                // Sandstone: horizontal strata, warped so they wander like the real thing, plus a
                // darker desert-varnish streak running down the steep faces.
                float warp = (d2 * 2.0 - 1.0) * 1.6 + big * 2.5;
                half strata = sin(p.y * 2.6 + warp) * 0.5 + 0.5;
                half fine = sin(p.y * 9.0 + warp * 2.0) * 0.5 + 0.5;
                half3 banded = albedo * lerp(0.80, 1.16, strata) * lerp(0.94, 1.04, fine);
                banded = lerp(banded, banded * half3(1.08, 0.95, 0.86), strata * 0.5);
                half varnish = saturate((Patch(float2((p.x + p.z) * 0.08, p.y * 0.012)) - 0.45) * 3.0) * steep;
                banded *= 1.0 - varnish * 0.32;
                albedo = lerp(albedo, banded, sand);

                albedo *= 1.0 + detail * _DetailStrength * lerp(1.0, 1.35, sand);

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord);
                half ndlRaw = dot(n, sun.direction);
                // Foliage wraps the light (leaves scatter it), rock and ground take it straight.
                half ndl = lerp(saturate(ndlRaw), saturate(ndlRaw * 0.6 + 0.4), foliage * 0.8);
                half shadow = sun.shadowAttenuation;
                half3 direct = sun.color * ndl * shadow;
                // Sunlight through leaves when looking toward the sun.
                float3 viewDir = normalize(GetCameraPositionWS() - i.positionWS);
                half through = pow(saturate(dot(-viewDir, sun.direction)), 4.0) * foliage * 0.45 * shadow;
                direct += sun.color * through * half3(0.9, 1.0, 0.45);

                // Sky light: more from above, less in hollows (baked occlusion in vertex alpha), and a
                // warm bounce from the ground on faces turned down.
                half ao = lerp(0.45, 1.0, i.color.a);
                half3 sky = SampleSH(n) * ao * lerp(0.75, 1.1, saturate(n.y * 0.5 + 0.5));
                half3 bounce = half3(0.30, 0.24, 0.17) * saturate(-n.y * 0.7 + 0.3) * 0.35 * ao;
                half3 c = albedo * (direct + sky + bounce);

                // A little grade: richer colour, gentle shoulder on the highlights.
                half luma = dot(c, half3(0.299, 0.587, 0.114));
                c = lerp(luma.xxx, c, 1.08);
                c = c / (1.0 + c * 0.30) * 1.0;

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
