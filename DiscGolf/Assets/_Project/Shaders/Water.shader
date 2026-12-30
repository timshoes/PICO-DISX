// River and lake water: sky reflection with a Fresnel falloff, moving ripples from the noise
// texture, a sun glint, and haze. Looking down into shallow water you see the bed through it,
// shifted by refraction and coloured by the water it crosses (no depth or opaque texture: the
// depth comes from the mesh's vertex colour, read from the ground when the water is built).
Shader "DiscGolf/Water"
{
    Properties
    {
        _Deep ("Deep colour", Color) = (0.08, 0.22, 0.24, 1)
        _SkyColor ("Reflected sky", Color) = (0.62, 0.78, 0.95, 1)
        _RippleTex ("Ripple noise", 2D) = "gray" {}
        _RippleScale ("Ripple scale (1/m)", Float) = 0.18
        _Flow ("Flow (m/s, xz)", Vector) = (0, 0.25, 0, 0)
        _HazeColor ("Haze colour (a: strength)", Color) = (0.70, 0.80, 0.92, 0.6)
        _HazeDistance ("Haze distance (m)", Float) = 2200
        _Shore ("Shallows and foam from vertex colour (0 off)", Float) = 0
        _ShallowColor ("Shallow colour", Color) = (0.55, 0.62, 0.42, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_RippleTex); SAMPLER(sampler_RippleTex);
            // A pool's picture of its surroundings (WorldReflect.cs), set per renderer; w is its reach (0: none).
            TEXTURECUBE(_ReflCube); SAMPLER(sampler_ReflCube);
            float4 _ReflCentre;
            // Look settings from the recipe (DisxLook.Water.cs); before they are set (x of _DisxWaterSky
            // is 0) the defaults below, which match the recipe's.
            float4 _DisxWaterLook;   // x ripples, y gusts, z caustics, w waterfall whiteness
            float4 _DisxWaterSky;    // x set, y detail (0 on the Light tier)
            CBUFFER_START(UnityPerMaterial)
                half4 _Deep, _SkyColor;
                float4 _RippleTex_ST;
                float _RippleScale;
                float4 _Flow;
                float4 _HazeColor;
                float _HazeDistance;
                float _Shore;
                half4 _ShallowColor;
            CBUFFER_END
            #include "LandscapeCommon.hlsl"
            struct A { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 positionOS : TEXCOORD1; half depth : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.positionOS = v.positionOS.xyz;
                o.depth = _Shore > 0.5 ? v.color.r : 1;
                return o;
            }

            // Clouds in the reflection of water that has no picture of its own (streams, the far lake):
            // the sky's cover and drift, from cheap value noise (the pattern needn't match the dome's,
            // the ripples break it up anyway).
            half3 ReflectedClouds(half3 sky, float3 d, half3 sunTint)
            {
                float2 drift = dot(_DisxCloudDrift, _DisxCloudDrift) > 1e-6 ? _DisxCloudDrift : float2(2.0, 0.8);
                float2 q = (d.xz / (d.y + 0.12) - drift * (_Time.y / 700.0)) * 0.9;
                float n = DisxValueNoise(q) * 0.6 + DisxValueNoise(q * 2.7 + 3.1) * 0.4;
                float cover = _DisxCloud > 0.0 ? _DisxCloud : 0.42;
                half cl = smoothstep(1.0 - cover, 1.15 - cover, n) * saturate(d.y * 5.0);
                half3 cloudC = lerp(sky * 0.5 + 0.35, sunTint, 0.55);
                return lerp(sky, cloudC, cl * 0.9);
            }

            half4 frag(V i) : SV_Target
            {
                float3 toCam = GetCameraPositionWS() - i.positionWS;
                float dist = length(toCam);
                float3 view = toCam / dist;
                bool lookSet = _DisxWaterSky.x > 0.5;
                half ripples = lookSet ? _DisxWaterLook.x : 0.4;
                half gusts = lookSet ? _DisxWaterLook.y : 0.5;
                half causticAmt = lookSet ? _DisxWaterLook.z : 0.6;
                half detail = lookSet ? _DisxWaterSky.y : 1.0;
                // Still water barely moves; the current ruffles streams more.
                half still = saturate(1.0 - length(_Flow.xz) * 4.0);
                // Two ripple layers drifting with the flow, plus a slow large swell; calmer far away
                // so the surface doesn't shimmer at a distance.
                float2 p = i.positionOS.xz * _RippleScale;
                float2 t = _Time.y * _Flow.xz * _RippleScale;
                half a = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, p + t).r;
                half b = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, p * 1.7 - t * 0.6 + 0.37).r;
                half c2 = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, p * 0.23 + t * 0.3 + 0.71).r;
                half calm = saturate(1.3 - dist / 120.0);
                half rip = 0.4 + 1.5 * ripples;   // 1 at the default
                // Pools: a soft swell that bends the reflection a little (it was a strong marbling).
                half swell = lerp(0.35, 0.07, still) * rip;
                float2 slope = (float2(a - 0.5, b - 0.5) * swell + (c2 - 0.5) * 0.12 * rip) * (0.35 + 0.65 * calm);
                // Gradients for the branch below, taken outside it so its noise stays mip-filtered (no sparkle).
                float2 dpx = ddx(p), dpy = ddy(p), dwx = ddx(i.positionWS.xz) * 0.035, dwy = ddy(i.positionWS.xz) * 0.035;
                if (detail > 0.5)
                {
                    // Cat's paws: patches of fine ripples that drift across with the breeze.
                    float2 drift = dot(_DisxCloudDrift, _DisxCloudDrift) > 1e-6 ? _DisxCloudDrift * 0.4 : float2(0.6, 0.25);
                    float2 gp = (i.positionWS.xz - drift * _Time.y) * 0.035;
                    float2 fp = p * 5.3 + _Time.y * float2(0.21, -0.15);
                    half g = SAMPLE_TEXTURE2D_GRAD(_RippleTex, sampler_RippleTex, gp, dwx, dwy).r;
                    half f1 = SAMPLE_TEXTURE2D_GRAD(_RippleTex, sampler_RippleTex, fp, dpx * 5.3, dpy * 5.3).r;
                    half f2 = SAMPLE_TEXTURE2D_GRAD(_RippleTex, sampler_RippleTex, fp * 1.31 + 0.53, dpx * 6.94, dpy * 6.94).r;
                    half paw = (0.25 + smoothstep(0.48, 0.72, g) * 0.75 * gusts) * saturate(1.0 - dist / 35.0);
                    slope += float2(f1 - 0.5, f2 - 0.5) * 0.16 * paw * rip;
                }
                float3 n = normalize(TransformObjectToWorldNormal(normalize(float3(slope.x, 1, slope.y))));
                // Fresnel (Schlick, water's 2 percent straight down, a touch broader for the ripples):
                // straight down you see into the water, at a low angle it is a mirror.
                half fres = 0.03 + 0.97 * pow(1.0 - saturate(dot(n, view)), 4.0);
                Light sun = GetMainLight();
                half3 sunTint = sun.color / max(max(sun.color.r, max(sun.color.g, sun.color.b)), 1e-3);
                float3 r = reflect(-view, n);
                half3 sky;
                if (_ReflCentre.w > 0.0)
                {
                    // The cliffs, trees and sky round the pool: follow the reflected ray out to a sphere
                    // the size of the surroundings, so near banks sit where they should.
                    float3 o = i.positionWS - _ReflCentre.xyz;
                    float3 rd = normalize(float3(r.x, abs(r.y), r.z));
                    float bq = dot(o, rd), cq = dot(o, o) - _ReflCentre.w * _ReflCentre.w;
                    float3 dir = cq < 0.0 ? o + rd * (-bq + sqrt(max(bq * bq - cq, 0.0))) : rd;   // outside its reach: plain direction
                    // Sharper on still pools near by, softer where the surface is busy or far.
                    half lod = lerp(1.0, 0.4, detail * still) + (1.0 - calm) * 2.0;
                    half3 env = SAMPLE_TEXTURECUBE_LOD(_ReflCube, sampler_ReflCube, dir, lod).rgb;
                    sky = env / max(1.0 - 0.3 * env, 0.1);   // the picture was tone mapped: undo it
                }
                else if (_DisxZenith.a > 0.5)
                {
                    // The same sky the dome shows, with its clouds (not on the Light tier).
                    float3 ru = normalize(float3(r.x, max(r.y, 0.0), r.z));
                    sky = DisxSky(ru, sun.direction, sun.color);
                    if (detail > 0.5) sky = ReflectedClouds(sky, ru, sunTint);
                }
                else sky = lerp(_SkyColor.rgb * 1.08 + 0.04, _SkyColor.rgb * 0.78, saturate(r.y * 1.6));   // before the world sets the sky
                // Sun on the water: not where a cliff or a passing cloud shades it.
                half sunVis = LandAtWorld(i.positionWS).r * DisxCloudShade(i.positionWS);
                float3 h = normalize(sun.direction + view);
                half nh = saturate(dot(n, h));
                // A sharp glint near by, broader and dimmer far away so distant ripples don't flicker.
                half sp = lerp(70.0, 260.0, calm);
                half glint = (pow(nh, sp) * 3.5 * (0.45 + 0.55 * calm) + pow(nh, 40) * 0.12) * sunVis;
                // Looking down into the water: the bed shows through the shallows, warm stone and
                // sand with moving light on it, and the water takes its own colour with depth.
                // (Recipe: clarity, tint and foam in _DisxWater; 0 there means the material alone.)
                half clarity = _DisxWater.x > 0.0 ? _DisxWater.x : 0.5;
                half tintR = _DisxWater.x > 0.0 ? _DisxWater.y : 0.5;
                half foamR = _DisxWater.x > 0.0 ? _DisxWater.z : 0.7;
                half3 deepC = _Deep.rgb * lerp(half3(0.80, 0.95, 1.20), half3(0.85, 1.18, 1.0), tintR);
                half shoreOn = _Shore > 0.5 ? 1.0 : 0.0;
                // Depth in metres (vertex colour: 0 at the bank, 1 at about 0.9 m or more); the middle
                // of a pool counts as deep.
                half depthM = i.depth * 0.9 + smoothstep(0.75, 1.0, i.depth) * 1.5;
                // Refraction: the bed is seen along the bent ray, so it sits below the surface in both
                // eyes and wavers with the ripples.
                float3 refr = refract(-view, n, 0.75);
                float2 bedXZ = i.positionWS.xz + refr.xz * (depthM / max(-refr.y, 0.25));
                // Light goes down and back up through the water, a longer way at a low angle; red is
                // lost first, then green, so clear shallows turn teal and deep water its own colour.
                half path = depthM / max(view.y, 0.15) * lerp(2.6, 0.7, clarity);
                half3 trans = exp(-path * half3(1.6, 0.75, 0.55)) * shoreOn;
                // Caustics: the ripples focus the sun into a moving net of light on the bed.
                float2 cp = bedXZ * 2.4;
                half n1 = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, cp + _Time.y * float2(0.05, 0.03)).r;
                half n2 = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, cp * 1.3 - _Time.y * float2(0.04, 0.05) + 0.5).r;
                half caustic = pow(saturate(1.0 - abs(n1 - n2) * 4.0), 8.0) * calm * saturate(1.0 - dist / 25.0);
                half3 bed = lerp(half3(0.34, 0.31, 0.22), _ShallowColor.rgb * 1.3, 0.6);   // glacial turquoise over pale stone
                bed *= 0.8 + 0.4 * (n1 + n2) * 0.5;   // pebbles and silt
                bed *= (0.7 + 0.3 * sunVis) * (0.85 + caustic * causticAmt * 0.9 * sunVis * saturate(sun.direction.y * 2.0));
                // Light scattered back from inside the water: the shallow colour, the deep colour further down.
                half3 scatterC = lerp(_ShallowColor.rgb * 0.8, deepC, saturate(1.0 - exp(-path * 0.8)));
                half3 body = lerp(scatterC, bed, trans);
                body *= 0.85 + 0.3 * c2;
                // Still water holds the sky: a little more reflection where it barely moves.
                fres = saturate(fres + still * 0.06);
                // Moving water: long streaks of brighter sky drawn out along the current.
                half streak = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, float2(p.x * 3.0, p.y * 0.5) + t * 1.6).r;
                fres = saturate(fres * (0.8 + 0.45 * streak * (1.0 - still) * calm + 0.2 * still));
                // The last few centimetres against the bank are a wet film, not a mirror.
                fres *= lerp(1.0, lerp(0.55, 1.0, saturate(i.depth / 0.06)), shoreOn);
                half3 col = lerp(body, sky, fres) + sun.color * glint;
                // A thin broken line of foam where the water meets the shore, lapping slowly in and out
                // (barely any on still pools).
                if (_Shore > 0.5)
                {
                    half lap = 0.5 + 0.5 * sin(_Time.y * 0.9 + c2 * 6.2832);
                    half edge = 1 - saturate(i.depth / lerp(0.03, 0.05, lap * (1.0 - still * 0.6)));
                    half foam = edge * smoothstep(0.5, 0.75, a * 0.6 + b * 0.6 - 0.1 + edge * 0.3) * (1.0 - still * 0.7);
                    col = lerp(col, half3(0.92, 0.95, 0.95) * (0.75 + 0.25 * sunVis), foam * 0.6 * foamR);
                    // A wet, mossy margin so the water meets the bank instead of ending in a hard line.
                    half bank = 1.0 - saturate(i.depth / 0.07);
                    col = lerp(col, half3(0.16, 0.20, 0.10) * (0.8 + 0.4 * c2), bank * bank * 0.75);
                }
                col = ApplyHaze(col, i.positionWS);
                col = DisxTonemap(col, i.positionCS);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
