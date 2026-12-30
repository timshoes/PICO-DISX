// A sky that is part of the landscape (not the camera background), so the room can hide it. It uses
// the one sky function the haze and the water reflections use too, a crisp sun, and slow drifting
// cumulus lit from the sun's side: bright tops, soft blue-grey undersides, a silver edge near the sun.
// On top of the shared sky, the dome alone adds the light the air scatters (deeper blue a quarter
// turn from the sun, a whitish glow round it). The first fades out at the horizon and the second stays
// near the sun (never below 25 degrees), so the distant haze still meets the sky exactly.
// The clouds drift with the wind that moves the cloud shadows on the ground.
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
            // Look settings from the recipe (DisxLook.Water.cs); x of _DisxWaterSky is 1 once set.
            float4 _DisxSkyLook;    // x sky scattering, y sun glow, z sun size, w cloud billow
            float4 _DisxWaterSky;   // x set, y detail (0 on the Light tier)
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
                bool lookSet = _DisxWaterSky.x > 0.5;
                half scatter = lookSet ? _DisxSkyLook.x : 0.5;
                half glow = lookSet ? _DisxSkyLook.y : 0.5;
                half sunSize = lookSet ? _DisxSkyLook.z : 1.0;
                half billow = lookSet ? _DisxSkyLook.w : 0.5;
                half detail = lookSet ? _DisxWaterSky.y : 1.0;
                float s = dot(d, sun.direction);
                half up = saturate(d.y);
                half3 c;
                if (_DisxZenith.a > 0.5)
                {
                    c = DisxSky(d, sun.direction, sunTint);
                    // Air scatters blue light most toward and away from the sun and least a quarter turn
                    // from it (the 1 + cos^2 law), so the blue is deepest there. Faded out toward the
                    // horizon, where the distant haze has to meet the sky exactly.
                    half ray = 0.75 * (1.0 + s * s);   // 0.75 at 90 degrees .. 1.5 at the sun
                    c *= lerp(1.0, 0.82 + 0.16 * ray, saturate(d.y * 3.0) * scatter);   // 0.94 .. 1.06
                    // Larger particles scatter forward: a whitish glow hugging the sun (Henyey-Greenstein,
                    // g 0.78), stronger low in the sky where the light crosses more air.
                    half hg = 0.3916 / pow(max(1.6084 - 1.56 * s, 1e-3), 1.5);
                    c += sunTint * hg * 0.012 * glow * (0.6 + 0.8 * (1.0 - up));
                }
                else c = d.y > 0 ? lerp(_Horizon.rgb, _Zenith.rgb, pow(saturate(d.y), 0.55)) : lerp(_Horizon.rgb, _Ground.rgb, saturate(-d.y * 6));
                half3 skyC = c;
                // The sun: a disc of about 2.8 degrees at the default size (the real one is 0.5; this
                // reads in a headset), a little darker at its rim as the real sun is, and an edge soft
                // over a few pixels so it never stair-steps.
                float rr = sqrt(max(1.0 - s, 0.0) / (0.0003 * sunSize * sunSize));   // 0 centre, 1 rim
                half disc = saturate((1.0 - rr) * 6.0);
                half limb = 1.0 - 0.45 * (1.0 - sqrt(saturate(1.0 - rr * rr)));
                c += sunTint * (disc * limb * 9.0 + pow(saturate(s), 1200.0) * 2.0);
                if (d.y > 0.0)
                {
                    float cover = _DisxCloud > 0.0 ? _DisxCloud : _CloudAmount;
                    // A flat layer of cloud about 700 m up, drifting with the same wind as the cloud
                    // shadows on the ground (_DisxCloudDrift, m/s), so the two move together.
                    float2 drift = dot(_DisxCloudDrift, _DisxCloudDrift) > 1e-6 ? -_DisxCloudDrift * (0.11 / 700.0) : float2(0.0012, 0.0005);
                    float2 uv = d.xz / (d.y + 0.12) * 0.11 + _Time.y * drift;
                    // Warp the lookup by a slow, larger noise: curled, billowing shapes instead of
                    // plain noise blobs (one texture read; off on the Light tier).
                    half wv = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, uv * 0.6 + 0.29).r;
                    uv += (wv - 0.5) * (0.06 + 0.10 * billow) * detail;
                    half n = Clouds(uv);
                    half lo = 1.0 - cover;
                    // Puffy clouds have crisper edges; soft ones fray out.
                    half cloud = smoothstep(lo, lo + lerp(0.24, 0.11, billow), n) * saturate(d.y * 5.0);
                    // Light from the sun's side: where the cloud thins toward the sun it is lit.
                    float2 toward = normalize(sun.direction.xz + 1e-4) * 0.035;
                    half n2 = Clouds(uv + toward);
                    half lit = saturate(0.6 + (n - n2) * 5.0 + saturate(sun.direction.y) * 0.15);
                    half thick = saturate((n - lo) * 3.0);
                    // Shaded sides take the blue of the sky round them; thick middles go a little grey.
                    half3 shade = lerp(skyC * 0.55 + 0.30, half3(0.66, 0.70, 0.78), 0.5) * (1.0 - thick * 0.22 * billow);
                    half3 cloudCol = lerp(shade, sunTint * 1.05, lit * (1.0 - thick * 0.35));
                    // A silver edge on the thin parts of the clouds near the sun, and the sun glowing
                    // through where a thin cloud crosses it.
                    cloudCol += sunTint * (1.0 - thick) * (pow(saturate(s), 10.0) * 0.6 + pow(saturate(s), 300.0) * 2.0);
                    // Far clouds sit behind more air: they fade toward the sky colour near the horizon.
                    half far = 1.0 - saturate(d.y * 3.0);
                    cloudCol = lerp(cloudCol, skyC, far * far * 0.6);
                    c = lerp(c, cloudCol, cloud);
                }
                c = DisxTonemap(c, i.positionCS);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
