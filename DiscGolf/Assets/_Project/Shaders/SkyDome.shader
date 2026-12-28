// A sky that is part of the landscape (not the camera background), so the room can hide it. It uses
// the one sky function the haze and the water reflections use too, a crisp sun, and slow drifting
// cumulus lit from the sun's side: bright tops, soft blue-grey undersides, a silver edge near the sun.
Shader "DiscGolf/SkyDome"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.20, 0.45, 0.85, 1)
        _Horizon ("Horizon", Color) = (0.70, 0.82, 0.95, 1)
        _Ground ("Below horizon", Color) = (0.55, 0.62, 0.60, 1)
        _SunColor ("Sun", Color) = (1, 0.95, 0.85, 1)
        _CloudTex ("Cloud noise", 2D) = "black" {}
        _CloudAmount ("Clouds", Range(0, 1)) = 0.45
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+400" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_CloudTex); SAMPLER(sampler_CloudTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _Horizon, _Ground, _SunColor;
                float4 _CloudTex_ST;
                float _CloudAmount;
                float4 _HazeColor;
                float _HazeDistance;
            CBUFFER_END
            #include "LandscapeCommon.hlsl"
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                // Keep the sky at the far plane so everything draws in front of it.
                #if UNITY_REVERSED_Z
                o.positionCS.z = o.positionCS.w * 1e-6;
                #else
                o.positionCS.z = o.positionCS.w * (1 - 1e-6);
                #endif
                o.dir = TransformObjectToWorldDir(v.positionOS.xyz);
                return o;
            }

            half Clouds(float2 uv)
            {
                half n = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, uv).r * 0.55;
                n += SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, uv * 2.3 + 0.17).r * 0.30;
                n += SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, uv * 5.9 + 0.41).r * 0.15;
                // Spread the sum back out (three octaves average toward grey), so clouds form at all.
                return saturate((n - 0.5) * 2.4 + 0.5);
            }

            half4 frag(V i) : SV_Target
            {
                float3 d = normalize(i.dir);
                Light sun = GetMainLight();
                half3 sunTint = sun.color / max(max(sun.color.r, max(sun.color.g, sun.color.b)), 1e-3);
                half3 c;
                if (_DisxZenith.a > 0.5) c = DisxSky(d, sun.direction, sunTint);
                else c = d.y > 0 ? lerp(_Horizon.rgb, _Zenith.rgb, pow(saturate(d.y), 0.55)) : lerp(_Horizon.rgb, _Ground.rgb, saturate(-d.y * 6));
                float s = dot(d, sun.direction);
                // The sun itself: a small bright disc with a soft rim (no hard aliased edge).
                c += sunTint * (smoothstep(0.99955, 0.99975, s) * 9.0 + pow(saturate(s), 1200.0) * 2.0);
                if (d.y > 0.0)
                {
                    float cover = _DisxCloud > 0.0 ? _DisxCloud : _CloudAmount;
                    float2 uv = d.xz / (d.y + 0.12) * 0.11 + _Time.y * float2(0.0012, 0.0005);
                    half n = Clouds(uv);
                    half lo = 1.0 - cover;
                    half cloud = smoothstep(lo, lo + 0.18, n) * saturate(d.y * 5.0);
                    // Light from the sun's side: where the cloud thins toward the sun it is lit.
                    float2 toward = normalize(sun.direction.xz + 1e-4) * 0.035;
                    half n2 = Clouds(uv + toward);
                    half lit = saturate(0.6 + (n - n2) * 5.0 + saturate(sun.direction.y) * 0.15);
                    half thick = saturate((n - lo) * 3.0);
                    half3 shade = lerp(c * 0.55 + 0.30, half3(0.66, 0.70, 0.78), 0.5);
                    half3 cloudCol = lerp(shade, sunTint * 1.05, lit * (1.0 - thick * 0.35));
                    // A silver edge on the thin parts of the clouds near the sun.
                    cloudCol += sunTint * pow(saturate(s), 10.0) * (1.0 - thick) * 0.6;
                    c = lerp(c, cloudCol, cloud);
                }
                c = DisxTonemap(c, i.positionCS);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
