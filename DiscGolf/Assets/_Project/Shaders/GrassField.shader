// The grass round the player: a field of real blades that travels with the player. Each blade has
// a fixed place in the world (the field wraps round the eye, so nothing slides as you walk); its
// root sits on the ground mesh's own triangles (height grid _DisxHeight), and the grass map
// (_DisxGrassMap: rgb ground colour, a blade length) decides where it grows and how long: short on
// fairways, long in the rough, none on paths, rock, sand, water or tee pads. One draw call.
// The object sits at the course root, so object space is course space.
Shader "DiscGolf/GrassField"
{
    Properties
    {
        _HazeColor ("Haze colour (a: strength)", Color) = (0.70, 0.80, 0.92, 0.6)
        _HazeDistance ("Haze distance (m)", Float) = 2200
        _ColourDepth ("Colour depth (gain after squaring)", Range(0.5, 3)) = 1.7
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+5" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _HazeColor;
                float _HazeDistance;
                float _ColourDepth;
            CBUFFER_END
            #include "LandscapeCommon.hlsl"
            #include "DisxWind.hlsl"
            float4 _DisxWind;
            TEXTURE2D(_DisxHeight);
            TEXTURE2D(_DisxGrassMap); SAMPLER(sampler_DisxGrassMap);
            float4 _DisxHeightGrid;   // minX, minZ, cell size, 1
            float4 _DisxHeightSize;   // nx, nz (cells)
            float4 _DisxGrassRect;    // minX, minZ, 1/width, 1/depth
            float4 _DisxField;        // x: field size (m), y: radius (m), z: blade length (m), w: blade spacing (m)
            float4 _DisxFoliage;      // x light through blades, y crown depth, z sheen, w 1 once set (DisxLook.Foliage)
            float4 _DisxGrassLook;    // x bend strength, w 1 once set
            float4 _DisxGrassPush;    // a resting or rolling disc: world xyz, w radius (0: none)

            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 root : TEXCOORD1;
                half3 tip : TEXCOORD2;
                half t : TEXCOORD3;
                half2 sheen : TEXCOORD4;   // x: gust brightening, y: near fade of the shine
                half3 normalWS : TEXCOORD5; // the blade's own face (two-sided: flipped to the eye)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float H(int i, int j)
            {
                i = clamp(i, 0, (int)_DisxHeightSize.x); j = clamp(j, 0, (int)_DisxHeightSize.y);
                return LOAD_TEXTURE2D_LOD(_DisxHeight, int2(i, j), 0).r;
            }

            // The ground mesh's height: the same cell split along the shorter diagonal.
            float GroundY(float2 p)
            {
                float2 g = (p - _DisxHeightGrid.xy) / _DisxHeightGrid.z;
                int2 c = (int2)floor(g);
                float2 f = g - c;
                float a = H(c.x, c.y), b = H(c.x + 1, c.y), cc = H(c.x, c.y + 1), e = H(c.x + 1, c.y + 1);
                if (abs(a - e) < abs(b - cc))
                    return f.x < f.y ? a + (e - cc) * f.x + (cc - a) * f.y : a + (b - a) * f.x + (e - b) * f.y;
                return f.x + f.y < 1.0 ? a + (b - a) * f.x + (cc - a) * f.y : e + (cc - e) * (1.0 - f.x) + (b - e) * (1.0 - f.y);
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float S = _DisxField.x;
                float3 cam = TransformWorldToObject(GetCameraPositionWS());
                float2 local = v.positionOS.xz;
                float2 cell = local + S * round((cam.xz - local) / S);   // this blade's fixed place in the world
                float h1 = Hash(cell), h2 = Hash(cell + 17.31), h3 = Hash(cell - 5.7);
                float2 base = cell + (float2(h1, h2) - 0.5) * _DisxField.w;
                float dist = length(base - cam.xz);
                half4 m = SAMPLE_TEXTURE2D_LOD(_DisxGrassMap, sampler_DisxGrassMap, (base - _DisxGrassRect.xy) * _DisxGrassRect.zw, 0);
                float len = m.a * _DisxField.z * (0.55 + 0.9 * h3) * (1.0 - smoothstep(_DisxField.y * 0.6, _DisxField.y, dist));
                if (_DisxDebug > 6.5) { len = 0.08 + m.a * 0.6; m = half4(m.a, 0, 1 - m.a, 1); }   // snapshots only: every blade, red
                float t = v.uv.y;
                float ang = h2 * 6.2832;
                float2 dir = float2(cos(ang), sin(ang));
                float2 side = float2(-dir.y, dir.x);
                float width = 0.012 + 0.012 * h1;
                float gy = GroundY(base);
                float3 p = float3(base.x, gy - 0.02, base.y);
                p.xz += side * v.uv.x * width * (1.0 - t * 0.85);
                float lean = 0.3 + 0.5 * h1;
                p.xz += dir * t * t * len * lean;
                p.y += t * len * (1.0 - 0.25 * lean);
                // Wind: gusts running across the field bend the blades over (tips most).
                float2 w = _DisxWind.xz; float speed = length(w);
                float2 wd = speed > 0.01 ? w / speed : float2(0.8, 0.6);
                float gust = DisxGust(base, wd, _Time.y);
                float push = (0.35 + 0.65 * gust) * (0.6 + saturate(speed / 4.0));
                float flutter = sin(_Time.y * 2.1 + h3 * 6.28) * 0.25;
                p.xz += wd * t * t * len * (0.45 * push + flutter * 0.3);
                p.y -= t * t * len * 0.15 * push;
                // Bent away from the player's feet (only while the eye is at standing height above
                // this ground, so high snapshot cameras don't flatten a ring) and from a disc lying
                // in the grass. Vertex only: a few ALU, no extra pass.
                float bendK = _DisxGrassLook.w > 0.5 ? _DisxGrassLook.x : 0.7;
                float2 away = base - cam.xz;
                float dPlayer = length(away);
                float2 bend = away / max(dPlayer, 1e-3) * (1.0 - smoothstep(0.2, 0.65, dPlayer)) * (1.0 - smoothstep(2.0, 2.6, cam.y - gy));
                if (_DisxGrassPush.w > 0.0)
                {
                    float3 disc = TransformWorldToObject(_DisxGrassPush.xyz);
                    float3 rel = float3(base.x, gy, base.y) - disc;
                    bend += rel.xz / max(length(rel.xz), 1e-3) * (1.0 - smoothstep(_DisxGrassPush.w * 0.5, _DisxGrassPush.w, length(rel)));
                }
                bend /= max(1.0, length(bend));
                p.xz += bend * bendK * t * len * 0.8;
                p.y -= length(bend) * bendK * t * t * len * 0.55;
                if (len < 0.01) p = float3(base.x, -1000.0, base.y);   // no grass here: a blade of no size, out of sight
                o.positionWS = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                // The blade's own face: across is its width, along leans more toward the tip.
                float3 across = float3(side.x, 0.0, side.y);
                float k = 0.3 + lean * 1.4 * t;
                float3 along = float3(dir.x * k, 1.0, dir.y * k);
                o.normalWS = (half3)TransformObjectToWorldDir(cross(across, along));
                half3 g = m.rgb;
                o.root = g * 0.6;
                o.tip = lerp(g * (1.0 + 0.15 * h1), h3 > 0.95 ? half3(0.70, 0.68, 0.40) : half3(0.44, 0.62, 0.26), 0.1 + 0.15 * h3);   // sunlit tips, a few dry ones
                o.t = t;
                o.sheen = half2(saturate((gust - 0.5) * 2.2) * _DisxWindWaves,
                    1.0 - smoothstep(_DisxField.y * 0.3, _DisxField.y * 0.75, dist));   // shine only near: no far sparkle
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                half3 base = lerp(i.root, i.tip, i.t);
                half3 albedo = base * base * _ColourDepth;
                albedo = lerp(albedo, albedo * 1.3 + half3(0.02, 0.025, 0.015), i.sheen.x * 0.7 * i.t);
                half4 look = _DisxFoliage.w > 0.5 ? (half4)_DisxFoliage : half4(0.6, 0.6, 0.4, 1.0);
                half4 land = LandAtWorld(i.positionWS);
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord);
                float3 viewDir = normalize(GetCameraPositionWS() - i.positionWS);
                // Two-sided blade: its face turned toward the eye. The field still shades mostly as
                // one soft surface (half up), each blade adding its own lean, so blades read apart.
                half3 nb = normalize(i.normalWS);
                nb = dot(nb, (half3)viewDir) < 0 ? -nb : nb;
                half3 n = normalize(nb * 0.55 + half3(0, 0.45, 0));
                half ndl = saturate(dot(n, sun.direction) * 0.6 + 0.4);
                half shadow = SunReach(sun.shadowAttenuation, land) * DisxCloudShade(i.positionWS);
                // Light through the blades toward the sun: a wide soft lobe and a brighter core,
                // strongest at the thin tips, in the blade's own green (multiplied by albedo below).
                half vl = saturate(dot(-viewDir, sun.direction));
                half vl2 = vl * vl;
                half back = 0.4 + 0.6 * saturate(0.5 - 0.5 * dot(nb, sun.direction));
                half through = (vl2 * vl2 * 0.7 + vl2 * 0.3) * back * look.x * 0.75 * shadow * i.t;
                half3 direct = sun.color * (ndl * shadow + through * half3(0.95, 1.05, 0.45));
                half3 sky = SampleSH(half3(0, 1, 0)) * lerp(0.45, 1.05, i.t) * SkyOpen(land);
                half3 c = albedo * (direct + sky);
                // A soft shine on the blades (off on Light): low power and only near, so no sparkle.
                if (look.z > 0.001)   // the same for every pixel: Light skips it entirely
                {
                    half3 h = normalize(sun.direction + (half3)viewDir);
                    half spec = pow(saturate(dot(nb, h)), 12.0) * look.z * 0.3 * shadow * i.t * i.sheen.y;
                    c += sun.color * spec * half3(0.85, 0.95, 0.75);
                }
                c = ApplyHaze(c, i.positionWS);
                c = DisxTonemap(c, i.positionCS);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
