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
                float3 h = normalize(sun.direction + view);
                half nh = saturate(dot(n, h));
                half glint = pow(nh, 260) * 3.5 + pow(nh, 40) * 0.12;
                // Looking down into the water: deeper means darker; the shallows show the bed.
                half deep = saturate(i.depth * 2.2);
                half3 body = lerp(_ShallowColor.rgb, _Deep.rgb, deep);
                body *= 0.85 + 0.3 * c2;
                half3 col = lerp(body, sky, fres) + sun.color * glint;
                // A thin broken line of foam where the water meets the shore.
                if (_Shore > 0.5)
                {
                    half edge = 1 - saturate(i.depth / 0.12);
                    half foam = edge * smoothstep(0.45, 0.7, a * 0.6 + b * 0.6 - 0.1 + edge * 0.3);
                    col = lerp(col, half3(0.92, 0.95, 0.95), foam * 0.7);
                }
                col = ApplyHaze(col, i.positionWS);
                col = DisxTonemap(col, i.positionCS);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
