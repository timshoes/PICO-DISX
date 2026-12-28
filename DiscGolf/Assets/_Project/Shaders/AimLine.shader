// The soft aim line: faint white dashes drifting toward the landing spot, fading at both ends.
Shader "DiscGolf/AimLine"
{
    Properties { _Color ("Colour", Color) = (1, 1, 1, 0.45) _Dashes ("Dashes per line", Float) = 24 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" }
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
            CBUFFER_START(UnityPerMaterial) half4 _Color; float _Dashes; CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.uv = v.uv; o.color = v.color; return o; }
            half4 frag(V i) : SV_Target
            {
                float dash = frac(i.uv.x * _Dashes - _Time.y * 1.2);
                half on = smoothstep(0.0, 0.15, dash) * smoothstep(0.75, 0.55, dash);
                half ends = smoothstep(0.0, 0.12, i.uv.x) * smoothstep(1.0, 0.9, i.uv.x);
                half across = 1 - abs(i.uv.y * 2 - 1);
                return half4(_Color.rgb * i.color.rgb, _Color.a * i.color.a * on * ends * saturate(across * 2));
            }
            ENDHLSL
        }
    }
}
