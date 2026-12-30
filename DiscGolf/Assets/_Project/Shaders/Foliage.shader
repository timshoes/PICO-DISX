// Foliage cards: needle, leaf and frond sprays (FoliageAtlas) on two-sided quads, cut out by alpha
// (alpha to coverage under MSAA, so edges stay soft in the headset). Tinted by vertex colour,
// lit like the landscape plus light through the leaves, swaying in the hole's wind (uv2.x metres;
// uv2.y flutter). Normals are the crown's (pointing out from the tree's centre), so a canopy
// shades as one rounded mass while its edges stay lacy. Built for Quest 2 / PICO 4 class GPUs.
// Recipe look (DisxLook.Foliage): _DisxFoliage x light through leaves, y crown depth. Drifting cloud
// shade from LandscapeCommon. LOD_FADE_CROSSFADE dissolves near trees through their coverage.
Shader "DiscGolf/Foliage"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Foliage cards", 2D) = "white" {}
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        _ColourDepth ("Colour gain", Range(0.5, 3)) = 1.5
        _Translucency ("Light through leaves", Range(0, 2)) = 0.8
        _HazeColor ("Haze colour (a: strength)", Color) = (0.70, 0.80, 0.92, 0.6)
        _HazeDistance ("Haze distance (m)", Float) = 2200
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float4x4 _DisxCourseFromWorld;
            #define DISX_COURSE_DECLARED
            float4 _DisxWind;
            float4 _DisxFoliage;   // x light through leaves, y crown depth, z grass sheen, w 1 once set (DisxLook.Foliage)
            CBUFFER_START(UnityPerMaterial)
                float _Cutoff;
                float _ColourDepth;
                float _Translucency;
                float4 _HazeColor;
                float _HazeDistance;
            CBUFFER_END

            #include "DisxWind.hlsl"
            float3 Sway(float3 positionWS, float2 sway)
            {
                if (sway.x <= 0.0) return positionWS;
                float3 pc = mul(_DisxCourseFromWorld, float4(positionWS, 1.0)).xyz;
                float2 w = _DisxWind.xz;
                float speed = length(w);
                float2 dir = speed > 0.01 ? w / speed : float2(0.8, 0.6);
                float t = _Time.y;
                float phase = dot(pc.xz, float2(0.13, 0.09));
                float gust = DisxGust(pc.xz, dir, t);
                float push = (0.35 + 0.65 * gust) * (0.6 + saturate(speed / 4.0));
                float wave = sin(t * 1.6 + phase) * 0.7 + sin(t * 4.1 + phase * 2.7) * 0.3;
                float2 off = dir * sway.x * push * (0.55 + wave * 0.6);
                // Flutter: the tips of sprays shiver on their own, a little up and down too.
                float flutter = sin(t * 7.3 + dot(pc, float3(1.7, 2.3, 1.9))) * sway.y;
                return positionWS + float3(off.x + flutter * 0.4, flutter, off.y - flutter * 0.3);
            }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "LandscapeCommon.hlsl"

            struct A
            {
                float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR;
                float2 uv : TEXCOORD0; float2 sway : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct V
            {
                float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2; half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = Sway(TransformObjectToWorld(v.positionOS.xyz), v.sway);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv; o.color = v.color;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                // Sharpen the coverage so alpha to coverage gives crisp but smooth edges.
                half a = saturate((tex.a - _Cutoff) / max(fwidth(tex.a), 1e-4) + 0.5);
                #if defined(LOD_FADE_CROSSFADE)
                    // Fade the near tree in or out through its coverage: with alpha to coverage the
                    // MSAA samples dissolve it smoothly instead of popping to the far pine.
                    half fade = unity_LODFade.x;
                    a *= fade >= 0 ? fade : 1.0 + fade;
                #endif
                // Without MSAA (alpha to coverage off) a lower cut showed a pale fringe of edge texels round
                // every spray, and alpha-tested edges shimmered; cut at the true edge.
                clip(tex.a - _Cutoff);
                half3 tint = i.color.rgb * _ColourDepth;
                half tl = dot(tint, half3(0.3, 0.55, 0.15));
                tint = lerp(tl.xxx, tint, 0.7);
                half3 albedo = tint * tex.rgb * 1.35;
                half4 look = _DisxFoliage.w > 0.5 ? (half4)_DisxFoliage : half4(0.6, 0.6, 0.4, 1.0);

                float3 n = normalize(i.normalWS);
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord);
                half4 land = LandAtWorld(i.positionWS);
                half cloud = DisxCloudShade(i.positionWS);
                // Needles shading needles: thinner than a shadow-map texel and moving in the wind, full-strength
                // self-shadow flickered across the crowns. Keep it soft; the crown depth term gives the shape.
                half selfShade = lerp(0.45, 1.0, sun.shadowAttenuation);
                half shadow = SunReach(selfShade, land) * cloud;
                // The crown shadows its own far side, which is just where light shines through: the
                // glow keeps some light there (the land map's mountain shade still stops it).
                half shadowThrough = min(land.r, 0.4 + 0.6 * sun.shadowAttenuation) * cloud;
                // Leaves wrap the light; the inside of a crown (vertex alpha: 0 deep in, 1 at the
                // outer tips) is in its own shade, deeper with the recipe's CrownDepth.
                half nl = dot(n, sun.direction);
                half ndl = saturate(nl * 0.55 + 0.45);
                half depth = i.color.a;
                half inside = lerp(lerp(0.6, 0.22, look.y), 1.0, depth);
                half3 direct = sun.color * ndl * shadow * inside;
                // Light through the leaves: looking toward the sun through the crown's far side, the
                // thin outer sprays glow (a wide soft lobe and a tight bright core); deep inside the
                // crown light has passed through too many needles. Multiplied by the albedo below,
                // so the glow is the leaf's own green, richer, not white.
                float3 viewDir = normalize(GetCameraPositionWS() - i.positionWS);
                half vl = saturate(dot(-viewDir, sun.direction));
                half vl2 = vl * vl;
                half lobe = vl2 * vl2 * 0.75 + vl2 * 0.25;
                half back = 0.35 + 0.65 * saturate(0.5 - 0.5 * nl);
                half through = lobe * back * _Translucency * look.x * 1.4 * shadowThrough * (0.3 + 0.7 * depth);
                direct += sun.color * through * half3(1.0, 1.05, 0.5);
                // Sky light: the crown hides the sky from its own inside and underside.
                half3 sky = SampleSH(n) * lerp(lerp(0.75, 0.35, look.y), 1.0, depth) * SkyOpen(land);
                half3 c = albedo * (direct + sky);
                c = ApplyHaze(c, i.positionWS);
                c = DisxTonemap(c, i.positionCS);
                return half4(c, a);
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 sway : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            V vertShadow(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v);
                float3 p = Sway(TransformObjectToWorld(v.positionOS.xyz), v.sway);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.uv = v.uv;
                return o;
            }
            half4 fragShadow(V i) : SV_Target { clip(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a - _Cutoff); return 0; }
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
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 sway : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vertDepth(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS = TransformWorldToHClip(Sway(TransformObjectToWorld(v.positionOS.xyz), v.sway)); o.uv = v.uv; return o; }
            half4 fragDepth(V i) : SV_Target { clip(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a - _Cutoff); return 0; }
            ENDHLSL
        }
    }
}
