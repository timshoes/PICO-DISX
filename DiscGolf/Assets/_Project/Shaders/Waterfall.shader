// Falling water: white streaks racing down a sheet, thinner at the edges, brighter in the sun.
Shader "DiscGolf/Waterfall"
{
    Properties
    {
        _NoiseTex ("Noise", 2D) = "gray" {}
        _Color ("Water", Color) = (0.86, 0.92, 0.96, 1)
        _Speed ("Fall speed", Float) = 1.6
        _HazeColor ("Haze colour (a: strength)", Color) = (0.70, 0.80, 0.92, 0.6)
        _HazeDistance ("Haze distance (m)", Float) = 2200
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _NoiseTex_ST;
                half4 _Color;
                float _Speed;
                float4 _HazeColor;
                float _HazeDistance;
            CBUFFER_END
            #include "LandscapeCommon.hlsl"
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
            half4 frag(V i) : SV_Target
            {
                float t = _Time.y * _Speed;
                half a = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(i.uv.x * 3.0, i.uv.y * 0.6 + t)).r;
                half b = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(i.uv.x * 7.0 + 0.3, i.uv.y * 1.3 + t * 1.7)).r;
                half streak = saturate((a * 0.6 + b * 0.4 - 0.35) * 2.2);
                half edge = smoothstep(0.0, 0.25, i.uv.x) * smoothstep(1.0, 0.75, i.uv.x);
                Light sun = GetMainLight();
                half3 c = _Color.rgb * (0.75 + 0.35 * sun.color.r) + streak * 0.25;
                c = ApplyHaze(c, i.positionWS);
                c = DisxTonemap(c, i.positionCS);
                return half4(c, saturate((0.35 + streak * 0.65) * edge));
            }
            ENDHLSL
        }
    }
}
