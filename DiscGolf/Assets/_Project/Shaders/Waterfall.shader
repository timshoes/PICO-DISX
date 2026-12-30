// Falling water: glassy and thin at the lip, turning white as air is beaten into it on the way
// down; streaks racing down the sheet at slightly different speeds, thinner at the edges, lit by
// the sun only where the sun reaches it (cliff and cloud shadows), blue-grey sky light in shade.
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
            // Look settings from the recipe (DisxLook.Water.cs); x of _DisxWaterSky is 1 once set.
            float4 _DisxWaterLook;   // w: how white the water turns as it falls
            float4 _DisxWaterSky;    // x set
            CBUFFER_START(UnityPerMaterial)
                float4 _NoiseTex_ST;
                half4 _Color;
                float _Speed;
                float4 _HazeColor;
                float _HazeDistance;
            CBUFFER_END
            #include "LandscapeCommon.hlsl"
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; half3 normalWS : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half whiteR = _DisxWaterSky.x > 0.5 ? _DisxWaterLook.w : 0.7;
                // Each column of water falls at its own speed, so the sheet never slides as one picture.
                half lane = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(i.uv.x * 2.0, 0.37)).r;
                float t = _Time.y * _Speed * (0.8 + 0.4 * lane);
                half a = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(i.uv.x * 3.0, i.uv.y * 0.6 + t)).r;
                half b = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(i.uv.x * 7.0 + 0.3, i.uv.y * 1.3 + t * 1.7)).r;
                half streak = saturate((a * 0.6 + b * 0.4 - 0.35) * 2.2);
                // uv.y grows from the lip downward: the further the water has fallen, the more air it
                // holds and the whiter and more broken it is.
                half aer = saturate(i.uv.y * 1.6) * (0.4 + 0.6 * whiteR);
                half froth = saturate(streak * (0.55 + 0.6 * aer) + aer * 0.45);
                half edge = smoothstep(0.0, 0.25, i.uv.x) * smoothstep(1.0, 0.75, i.uv.x);
                Light sun = GetMainLight();
                half sunVis = LandAtWorld(i.positionWS).r * DisxCloudShade(i.positionWS);
                half ndl = abs(dot(normalize(i.normalWS), sun.direction));   // seen from either side
                half3 skyLight = SampleSH(half3(0, 1, 0));
                // White water scatters light every way: sky light plus the sun where it reaches.
                half3 white = _Color.rgb * (skyLight * 0.9 + sun.color * sunVis * (0.30 + 0.45 * ndl) + 0.08);
                // Glassy water near the lip: darker, holding a little sky, the rock showing through.
                half3 glassy = skyLight * 0.55 + half3(0.04, 0.07, 0.07);
                half3 c = lerp(glassy, white, froth);
                c = ApplyHaze(c, i.positionWS);
                c = DisxTonemap(c, i.positionCS);
                return half4(c, saturate((0.28 + froth * 0.72) * edge));
            }
            ENDHLSL
        }
    }
}
