// Small animals: butterflies, birds, a squirrel and a rabbit. Vertex colour lit by the sun and the
// sky, seen from both sides. Wings flap in the vertex shader (no bones): a vertex off the body's
// centre line folds up and down about it; uv.x is the flap speed, uv.y the phase, colour alpha the
// flap size (0 for animals without wings). Every few seconds a wing beat pauses into a glide.
Shader "DiscGolf/Critter"
{
    Properties
    {
        _HazeColor ("Haze colour (a: strength)", Color) = (0.70, 0.80, 0.92, 0.6)
        _HazeDistance ("Haze distance (m)", Float) = 2200
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _HazeColor;
                float _HazeDistance;
            CBUFFER_END
            #include "LandscapeCommon.hlsl"
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half3 color : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = v.positionOS.xyz;
                float3 n = v.normalOS;
                if (v.color.a > 0.01)
                {
                    float glide = lerp(0.12, 1.0, step(-0.45, sin(_Time.y * 0.5 + v.uv.y * 1.7)));
                    float a = (0.35 + sin(_Time.y * v.uv.x + v.uv.y) * glide) * v.color.a * 1.1;
                    float ax = abs(p.x), sx = p.x >= 0 ? 1.0 : -1.0;
                    p.y += ax * sin(a);
                    p.x = sx * ax * cos(a);
                    n = normalize(float3(-sx * sin(a), cos(a), 0));
                }
                o.positionWS = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(n);
                o.color = v.color.rgb;
                return o;
            }
            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                Light sun = GetMainLight();
                float3 n = normalize(i.normalWS) * (front ? 1.0 : -1.0);
                half ndl = saturate(dot(n, sun.direction));
                half4 land = LandAtWorld(i.positionWS);
                half3 col = i.color * (SampleSH(n) * SkyOpen(land) + sun.color * ndl * land.r);
                col = ApplyHaze(col, i.positionWS);
                col = DisxTonemap(col, i.positionCS);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
