// A shaft of sunlight: a soft column of brighter air added to what's behind it. The quad turns about
// its own long axis to face the viewer (so it never shows as a flat card edge-on), fades out when
// seen end-on, near the floor, at the top and when the viewer stands inside it, and carries slow
// drifting dust. The axis points at the sun; the world places a few where light is broken up.
Shader "DiscGolf/LightShaft"
{
    Properties
    {
        _Color ("Colour", Color) = (1.0, 0.92, 0.78, 1)
        _Strength ("Strength", Range(0, 1)) = 0.16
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
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half fade : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 baseWS = TransformObjectToWorld(float3(0, 0, 0));
                float3 axisWS = TransformObjectToWorldDir(float3(0, 1, 0));
                float len = length(TransformObjectToWorldDir(float3(0, 1, 0)) * 1.0);
                float3 alongWS = baseWS + axisWS * v.positionOS.y;
                float3 toCam = GetCameraPositionWS() - alongWS;
                float3 side = cross(axisWS, toCam);
                float sl = length(side);
                side = sl > 1e-4 ? side / sl : float3(1, 0, 0);
                float3 p = alongWS + side * v.positionOS.x;
                o.positionCS = TransformWorldToHClip(p);
                o.uv = v.uv;
                float3 view = normalize(toCam);
                // End-on, a shaft is a bright blob: fade it. Standing in it, fade it too.
                half endOn = 1.0 - smoothstep(0.75, 0.97, abs(dot(view, axisWS)));
                half inside = smoothstep(1.5, 5.0, length(toCam));
                o.fade = endOn * inside;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half side = sin(i.uv.x * 3.14159);
                side *= side;
                half len = smoothstep(0.0, 0.2, i.uv.y) * smoothstep(1.0, 0.45, i.uv.y);
                half dust = 0.82 + 0.18 * sin(i.uv.y * 37.0 + _Time.y * 0.6 + i.uv.x * 7.0);
                return half4(_Color.rgb * side * len * dust * _Strength * i.fade, 0);
            }
            ENDHLSL
        }
    }
}
