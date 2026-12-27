// A sky that is part of the landscape (not the camera background), so the room can hide it:
// blue gradient to a pale horizon, a soft sun and slow drifting cloud wisps.
Shader "DiscGolf/SkyDome"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.20, 0.45, 0.85, 1)
        _Horizon ("Horizon", Color) = (0.70, 0.82, 0.95, 1)
        _Ground ("Below horizon", Color) = (0.55, 0.62, 0.60, 1)
        _SunColor ("Sun", Color) = (1, 0.95, 0.85, 1)
        _CloudTex ("Cloud noise", 2D) = "black" {}
        _CloudAmount ("Clouds", Range(0, 1)) = 0.45
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+400" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_CloudTex); SAMPLER(sampler_CloudTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _Horizon, _Ground, _SunColor;
                float4 _CloudTex_ST;
                float _CloudAmount;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                // Keep the sky at the far plane so everything draws in front of it.
                #if UNITY_REVERSED_Z
                o.positionCS.z = o.positionCS.w * 1e-6;
                #else
                o.positionCS.z = o.positionCS.w * (1 - 1e-6);
                #endif
                o.dir = TransformObjectToWorldDir(v.positionOS.xyz);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = d.y;
                half3 c = up > 0 ? lerp(_Horizon.rgb, _Zenith.rgb, pow(saturate(up), 0.55)) : lerp(_Horizon.rgb, _Ground.rgb, saturate(-up * 6));
                Light sun = GetMainLight();
                float s = saturate(dot(d, sun.direction));
                c += _SunColor.rgb * (pow(s, 900) * 6 + pow(s, 12) * 0.25);
                if (up > 0.0)
                {
                    float2 uv = d.xz / (up + 0.15) * 0.35 + _Time.y * float2(0.0015, 0.0007);
                    half n = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, uv).r * 0.65 + SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, uv * 2.7).r * 0.35;
                    half cloud = saturate((n - (1 - _CloudAmount)) * 3) * saturate(up * 4);
                    c = lerp(c, half3(1, 1, 1) * (0.92 + 0.08 * s), cloud * 0.85);
                }
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
