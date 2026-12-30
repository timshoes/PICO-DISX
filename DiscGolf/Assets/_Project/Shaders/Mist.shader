// Spray drifting off waterfalls: a soft, broken puff lit by the sky and the sun, glowing when the
// sun is behind it (light scatters forward through fine droplets), and thinning out close to the
// eye so a puff never fills the view. Its wisps slowly turn as it drifts; it takes the same haze and
// tone curve as the land, and only glows where the sun reaches (not in a cliff's or a cloud's shadow).
Shader "DiscGolf/Mist"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Near ("Fade in from (m)", Float) = 1.5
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
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Near;
                float4 _HazeColor;
                float _HazeDistance;
            CBUFFER_END
            #include "LandscapeCommon.hlsl"
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; float3 positionWS : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv; o.color = v.color;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                float2 d = i.uv * 2 - 1;
                half a = saturate(1 - dot(d, d));
                a = a * a * a;
                // Break the round blob into wisps that slowly turn and change (each puff has its own phase).
                float ph = i.color.a * 40.0 + _Time.y * 0.3;
                half w = sin(d.x * 5.1 + d.y * 3.7 + ph) * sin(d.y * 6.3 - d.x * 2.9 - ph * 0.7);
                a *= 0.68 + 0.32 * w;
                Light sun = GetMainLight();
                half sunVis = LandAtWorld(i.positionWS).r * DisxCloudShade(i.positionWS);
                float3 toCam = GetCameraPositionWS() - i.positionWS;
                float dist = length(toCam);
                half fwd = pow(saturate(dot(toCam / dist, -sun.direction)), 6.0);   // sun behind the spray
                half3 lit = SampleSH(half3(0, 1, 0)) * 1.1 + sun.color * sunVis * (0.35 + 1.2 * fwd);
                a *= saturate((dist - _Near) / (_Near * 4.0));   // thin out right in front of the eye
                half3 c = _Color.rgb * i.color.rgb * lit;
                c = ApplyHaze(c, i.positionWS);
                c = DisxTonemap(c, i.positionCS);
                return half4(c, a * i.color.a * _Color.a);
            }
            ENDHLSL
        }
    }
}
