// River and lake water: sky reflection with a Fresnel falloff, moving ripples from the noise
// texture, a sun glint, and haze.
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
            half4 frag(V i) : SV_Target
            {
                float3 toCam = GetCameraPositionWS() - i.positionWS;
                float dist = length(toCam);
                float3 view = toCam / dist;
                // Two ripple layers drifting with the flow, plus a slow large swell; calmer far away
                // so the surface doesn't shimmer at a distance.
                float2 p = i.positionOS.xz * _RippleScale;
                float2 t = _Time.y * _Flow.xz * _RippleScale;
                half a = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, p + t).r;
                half b = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, p * 1.7 - t * 0.6 + 0.37).r;
                half c2 = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, p * 0.23 + t * 0.3 + 0.71).r;
                half calm = saturate(1.3 - dist / 120.0);
                float2 slope = (float2(a - 0.5, b - 0.5) * 0.35 + (c2 - 0.5) * 0.12) * (0.35 + 0.65 * calm);
                float3 n = normalize(TransformObjectToWorldNormal(normalize(float3(slope.x, 1, slope.y))));
                half fres = pow(1 - saturate(dot(n, view)), 4) * 0.85 + 0.08;
                // The reflection is the same sky the dome shows (before the world sets it: the old tint).
                Light sun = GetMainLight();
                float3 r = reflect(-view, n);
                half3 sky = _DisxZenith.a > 0.5 ? DisxSky(normalize(float3(r.x, max(r.y, 0.0), r.z)), sun.direction, sun.color)
                    : lerp(_SkyColor.rgb * 1.08 + 0.04, _SkyColor.rgb * 0.78, saturate(r.y * 1.6));
                if (_ReflCentre.w > 0.0)
                {
                    // The cliffs, trees and sky round the pool: follow the reflected ray out to a sphere
                    // the size of the surroundings, so near banks sit where they should.
                    float3 o = i.positionWS - _ReflCentre.xyz;
                    float3 rd = normalize(float3(r.x, abs(r.y), r.z));
                    float bq = dot(o, rd), cq = dot(o, o) - _ReflCentre.w * _ReflCentre.w;
                    float3 dir = cq < 0.0 ? o + rd * (-bq + sqrt(max(bq * bq - cq, 0.0))) : rd;   // outside its reach: plain direction
                    half3 env = SAMPLE_TEXTURECUBE_LOD(_ReflCube, sampler_ReflCube, dir, 1.0 + (1.0 - calm) * 2.0).rgb;
                    sky = env / max(1.0 - 0.3 * env, 0.1);   // the picture was tone mapped: undo it
                }
                float3 h = normalize(sun.direction + view);
                half nh = saturate(dot(n, h));
                half glint = pow(nh, 260) * 3.5 + pow(nh, 40) * 0.12;
                // Looking down into the water: the bed shows through the shallows, warm stone and
                // sand with moving light on it, and the water darkens to its own colour with depth.
                // (Recipe: clarity, tint and foam in _DisxWater; 0 there means the material alone.)
                half clarity = _DisxWater.x > 0.0 ? _DisxWater.x : 0.5;
                half tintR = _DisxWater.x > 0.0 ? _DisxWater.y : 0.5;
                half foamR = _DisxWater.x > 0.0 ? _DisxWater.z : 0.7;
                half deep = smoothstep(0.0, lerp(0.35, 0.8, clarity), i.depth);
                half3 deepC = _Deep.rgb * lerp(half3(0.80, 0.95, 1.20), half3(0.85, 1.18, 1.0), tintR);
                half3 bed = lerp(half3(0.34, 0.31, 0.22), _ShallowColor.rgb * 1.3, 0.6);   // glacial turquoise over pale stone
                // Caustics: the ripples focus the sun into a moving net of light on the bed.
                float2 cp = i.positionOS.xz * 2.4;
                half n1 = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, cp + _Time.y * float2(0.05, 0.03)).r;
                half n2 = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, cp * 1.3 - _Time.y * float2(0.04, 0.05) + 0.5).r;
                half caustic = pow(saturate(1.0 - abs(n1 - n2) * 4.0), 8.0) * calm * saturate(1.0 - dist / 25.0);
                half shallow = (1.0 - deep) * (_Shore > 0.5 ? 1.0 : 0.0);
                bed *= 0.85 + caustic * 0.55 * saturate(sun.direction.y * 2.0);
                half3 body = lerp(lerp(_ShallowColor.rgb, deepC, deep), bed, shallow * 0.55);
                body *= 0.85 + 0.3 * c2;
                // Still water holds the sky: a little more reflection where it barely moves.
                half still = saturate(1.0 - length(_Flow.xz) * 4.0);
                fres = saturate(fres + still * 0.06);
                // Moving water: long streaks of brighter sky drawn out along the current.
                half streak = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, float2(p.x * 3.0, p.y * 0.5) + t * 1.6).r;
                fres = saturate(fres * (0.8 + 0.45 * streak * (1.0 - still) * calm + 0.2 * still));
                half3 col = lerp(body, sky, fres) + sun.color * glint;
                // A thin broken line of foam where the water meets the shore (none on still pools).
                if (_Shore > 0.5)
                {
                    half edge = 1 - saturate(i.depth / 0.04);
                    half foam = edge * smoothstep(0.5, 0.75, a * 0.6 + b * 0.6 - 0.1 + edge * 0.3) * (1.0 - still * 0.7);
                    col = lerp(col, half3(0.92, 0.95, 0.95), foam * 0.6 * foamR);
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
