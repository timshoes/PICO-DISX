// Plain see-through colour from the vertex colour and _Color: the disc tracer, the comfort tunnel,
// the celebration sparks and the impact puffs. No lighting. _ZTest 8 (Always) draws over everything
// (the tunnel). _NearFade (m, 0 = off) fades a particle out as it nears the eye, so a puff never
// fills the view as a flat card: a cheap stand-in for soft particles (no depth texture on mobile VR).
Shader "DiscGolf/Glow"
{
    Properties { _Color ("Colour", Color) = (1, 1, 1, 1) _MainTex ("Shape (white if none)", 2D) = "white" {} [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth test", Float) = 4 _NearFade ("Fade near the eye (m, 0 off)", Float) = 0 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+30" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _Color; float _ZTest; float4 _MainTex_ST; float _NearFade; CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws); o.color = v.color; o.uv = v.uv;
                // Per vertex, so it costs nothing per pixel; off (1) when _NearFade is 0.
                float d = distance(ws, GetCameraPositionWS());
                o.color.a *= _NearFade > 0 ? (half)saturate((d - 0.25) / _NearFade) : (half)1;
                return o;
            }
            half4 frag(V i) : SV_Target { return _Color * i.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv); }
            ENDHLSL
        }
    }
}
