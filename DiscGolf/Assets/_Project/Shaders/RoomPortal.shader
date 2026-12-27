// The player's room as seen in the game. Over passthrough it writes "nothing" (alpha 0) plus depth,
// so the real room shows and the landscape behind it is hidden. Inside the opened wedge (an angle
// around the chosen direction, seen from the player) it dissolves away to reveal the landscape.
// Without passthrough (PICO emulator) it draws a plain stand-in room instead.
Shader "DiscGolf/RoomPortal"
{
    Properties
    {
        _BaseColor ("Stand-in room colour", Color) = (0.86, 0.84, 0.80, 1)
        _GlowColor ("Direction glow", Color) = (0.55, 0.95, 1.0, 1)
        _Origin ("Wedge origin (world)", Vector) = (0, 0, 0, 0)
        _Dir ("Wedge direction (world, xz)", Vector) = (0, 0, 1, 0)
        _Reveal ("Opened half-angle (degrees)", Float) = 0
        _Feather ("Edge softness (degrees)", Float) = 12
        _Glow ("Direction glow strength", Range(0, 1)) = 0
        _GlowHalfAngle ("Glow half-angle (degrees)", Float) = 100
        _StandIn ("Draw a stand-in room (no passthrough)", Float) = 0
        _NoReveal ("Never dissolve (furniture)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry-50" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Portal"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _GlowColor;
                float4 _Origin;
                float4 _Dir;
                float _Reveal;
                float _Feather;
                float _Glow;
                float _GlowHalfAngle;
                float _StandIn;
                float _NoReveal;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            // Interleaved gradient noise: a stable dither for the dissolving edge.
            float Dither(float2 pixel)
            {
                return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 v = i.positionWS.xz - _Origin.xz;
                float len = length(v);
                float2 d = normalize(_Dir.xz);
                float angle = len < 0.35 ? 180.0 : degrees(acos(clamp(dot(v / max(len, 1e-4), d), -1.0, 1.0)));

                if (_NoReveal < 0.5)
                {
                    // 0 inside the opened wedge, 1 outside, softened over _Feather degrees.
                    float keep = saturate((angle - _Reveal) / max(_Feather, 0.01) + 0.5);
                    clip(keep - Dither(i.positionCS.xy) - 0.001);
                }

                // A soft band showing where the landscape will open while choosing the direction.
                float glow = _Glow * saturate((_GlowHalfAngle - angle) / 20.0) * (0.55 + 0.45 * sin(_Time.y * 3.0));
                if (_StandIn > 0.5)
                {
                    float3 n = normalize(i.normalWS);
                    half3 c = _BaseColor.rgb * (0.72 + 0.28 * abs(n.y)) * (0.92 + 0.08 * abs(n.x));
                    c = lerp(c, _GlowColor.rgb, glow * 0.6);
                    return half4(c, 1);
                }
                // Over passthrough: transparent (the real room shows), with the glow laid over it.
                return half4(_GlowColor.rgb * glow * 0.5, glow * 0.5);
            }
            ENDHLSL
        }
    }
}
