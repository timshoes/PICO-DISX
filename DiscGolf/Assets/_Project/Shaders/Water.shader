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
            CBUFFER_END
            #include "LandscapeCommon.hlsl"
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 positionOS : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.positionOS = v.positionOS.xyz;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                float2 p = i.positionOS.xz * _RippleScale;
                float2 t = _Time.y * _Flow.xz * _RippleScale;
                half a = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, p + t).r;
                half b = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, p * 1.7 - t * 0.6 + 0.37).r;
                float2 slope = float2(a - 0.5, b - 0.5) * 0.35;
                float3 n = normalize(TransformObjectToWorldNormal(normalize(float3(slope.x, 1, slope.y))));
                float3 view = normalize(GetCameraPositionWS() - i.positionWS);
                half fres = pow(1 - saturate(dot(n, view)), 4) * 0.85 + 0.12;
                Light sun = GetMainLight();
                float3 h = normalize(sun.direction + view);
                half glint = pow(saturate(dot(n, h)), 220) * 3;
                half3 c = lerp(_Deep.rgb, _SkyColor.rgb, fres) + sun.color * glint;
                c = ApplyHaze(c, i.positionWS);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
