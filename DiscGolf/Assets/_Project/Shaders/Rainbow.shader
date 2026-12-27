// A faint rainbow: the spectrum across the band, fading at the ends, added to what's behind.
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
            CBUFFER_START(UnityPerMaterial) float _Strength; CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.uv = v.uv; return o; }
            half4 frag(V i) : SV_Target
            {
                float h = i.uv.y * 0.8; // 0 outer (red) .. inner (violet)
                half3 c = saturate(half3(abs(h * 6 - 3) - 1, 2 - abs(h * 6 - 2), 2 - abs(h * 6 - 4)));
                half fade = sin(i.uv.y * 3.14159) * smoothstep(0, 0.2, i.uv.x) * smoothstep(1, 0.8, i.uv.x);
                // Strongest low in the mist, fading toward the top of the bow.
                fade *= lerp(1.0, 0.25, sin(i.uv.x * 3.14159));
                return half4(c * fade * _Strength, 0);
            }
            ENDHLSL
        }
    }
}
