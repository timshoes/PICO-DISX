// A soft shaft of sunlight: warm light added to what's behind, fading at the sides, the top and
// near the floor, with slow drifting dust.
Shader "DiscGolf/LightShaft"
{
    Properties
    {
        _Color ("Colour", Color) = (1.0, 0.82, 0.55, 1)
        _Strength ("Strength", Range(0, 1)) = 0.22
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+5" "RenderPipeline" = "UniversalPipeline" }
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
            CBUFFER_START(UnityPerMaterial) half4 _Color; float _Strength; CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.uv = v.uv; return o; }
            half4 frag(V i) : SV_Target
            {
                half side = sin(i.uv.x * 3.14159);
                side *= side;
                half len = smoothstep(0.0, 0.25, i.uv.y) * smoothstep(1.0, 0.6, i.uv.y);
                half dust = 0.8 + 0.2 * sin(i.uv.y * 40.0 + _Time.y * 0.7 + i.uv.x * 9.0);
                return half4(_Color.rgb * side * len * dust * _Strength, 0);
            }
            ENDHLSL
        }
    }
}
