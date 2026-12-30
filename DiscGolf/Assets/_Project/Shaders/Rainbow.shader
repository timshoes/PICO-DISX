// A real rainbow: drawn where the view is 40 to 42 degrees from the point opposite the sun, as in
// nature, so it only shows with the sun behind you, sits in the right place from every tee and
// never sits wrong in the sky. The mesh is only the mist it can appear in (its uv fades the edges).
// Red outside, violet inside, a brighter sky inside the bow and a faint second bow at 51 degrees.
Shader "DiscGolf/Rainbow"
{
    Properties { _Strength ("Strength", Range(0, 1)) = 0.28 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            // (_HazeColor and _HazeDistance are only here because LandscapeCommon expects them.)
            CBUFFER_START(UnityPerMaterial) float _Strength; float4 _HazeColor; float _HazeDistance; CBUFFER_END
            #include "LandscapeCommon.hlsl"   // _DisxWater (w: rainbow strength from the recipe), the land map, cloud shade
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                return o;
            }
            half3 Spectrum(half h)   // 0 red .. 1 violet
            {
                return saturate(half3(abs(h * 6 - 3) - 1, 2 - abs(h * 6 - 2), 2 - abs(h * 6 - 4)) * half3(1, 0.9, 1));
            }
            half4 frag(V i) : SV_Target
            {
                Light sun = GetMainLight();
                float3 view = normalize(i.positionWS - GetCameraPositionWS());
                float ang = degrees(acos(clamp(dot(view, -sun.direction), -1.0, 1.0)));
                // Primary: red at 42.3, violet at 40.6 degrees, softened by the size of the sun.
                half h1 = saturate((42.6 - ang) / 2.3);
                half band1 = smoothstep(44.2, 42.0, ang) * smoothstep(38.6, 41.0, ang);   // soft edges: the drops are many sizes
                half3 bow = lerp(Spectrum(h1 * 0.85), half3(0.55, 0.55, 0.55), 0.35) * band1 * 0.75;
                // The sky is brighter inside the bow (Alexander's dark band lies outside).
                bow += half3(0.9, 0.95, 1.0) * smoothstep(41.0, 33.0, ang) * 0.06;
                // Secondary: colours reversed, 50.5 to 53.5 degrees, much fainter.
                half h2 = saturate((ang - 50.4) / 3.0);
                half band2 = smoothstep(49.6, 51.0, ang) * smoothstep(54.6, 52.8, ang);
                bow += Spectrum(h2 * 0.85) * band2 * 0.18;
                half mist = smoothstep(0.0, 0.35, i.uv.x) * smoothstep(1.0, 0.65, i.uv.x) * smoothstep(0.0, 0.2, i.uv.y) * smoothstep(1.0, 0.45, i.uv.y);
                // Only where the spray is thick: the bow comes and goes along its length, drifting.
                mist *= 0.55 + 0.45 * sin(i.uv.x * 9.0 + _Time.y * 0.35) * sin(i.uv.x * 4.3 - i.uv.y * 3.0 + _Time.y * 0.21);
                half s = _Strength * (_DisxWater.w > 0.0 ? _DisxWater.w * 1.2 : 1.0);
                // A bow needs sunlit drops: it fades while a cloud's shadow passes over the spray, and
                // mostly goes where a cliff shades it (kept a little so a seed never loses it entirely).
                s *= lerp(0.3, 1.0, LandAtWorld(i.positionWS).r) * DisxCloudShade(i.positionWS);
                return half4(bow * mist * s * sun.color, 0);
            }
            ENDHLSL
        }
    }
}
