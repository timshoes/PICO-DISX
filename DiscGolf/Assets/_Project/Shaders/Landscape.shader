// The valley: per-vertex colour (grass, meadow, dirt, granite, red sandstone, baked by the builder)
// plus fine detail from a tiling noise texture, lit by the sun with shadows and sky light, with
// distance haze. Built for Quest 2 / PICO 4 class GPUs.
Shader "DiscGolf/Landscape"
{
    Properties
    {
        _DetailTex ("Detail noise", 2D) = "gray" {}
        _DetailScale ("Detail scale (1/m)", Float) = 0.35
        _DetailStrength ("Detail strength", Range(0, 1)) = 0.35
        _HazeColor ("Haze colour (a: strength)", Color) = (0.70, 0.80, 0.92, 0.6)
        _HazeDistance ("Haze distance (m)", Float) = 2200
        _Smoothness ("Smoothness", Range(0, 1)) = 0.1
        [NoScaleOffset] _Grain ("Surface grain (array)", 2DArray) = "" {}
        [NoScaleOffset] _Bumps ("Surface bumps (array)", 2DArray) = "" {}
        _BumpStrength ("Bump strength", Range(0, 2)) = 0.9
        _ColourDepth ("Colour depth (gain after squaring)", Range(0.5, 3)) = 1.7
        _ZBias ("Depth pull toward the eye, for things laid flat on the ground", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Offset [_ZBias], [_ZBias]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #pragma shader_feature_local _SURFACES
            #pragma multi_compile _ _DISX_LITE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_DetailTex); SAMPLER(sampler_DetailTex);
            TEXTURE2D_ARRAY(_Grain); SAMPLER(sampler_Grain);
            TEXTURE2D_ARRAY(_Bumps);
            float4x4 _DisxCourseFromWorld;
            #define DISX_COURSE_DECLARED
            float4 _DisxWind;   // xz: the wind, world space (m/s); set by the game
            CBUFFER_START(UnityPerMaterial)
                float4 _DetailTex_ST;
                float _DetailScale;
                float _DetailStrength;
                float4 _HazeColor;
                float _HazeDistance;
                float _Smoothness;
                float _BumpStrength;
                float _ColourDepth;
            CBUFFER_END
            #include "LandscapeCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 sway : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float2 flags : TEXCOORD3;      // x: no strata, y: surface id (0 auto from colour, 1-9 a layer, 10 none)
                float3 positionCourse : TEXCOORD4;
                half sheen : TEXCOORD5;        // how far a gust has bent this blade over (0..1)
                half cloud : TEXCOORD6;        // drifting cloud shadow on the sun (1 open sun); per vertex, the clouds are ~150 m
            #if defined(_DISX_LITE)
                half4 haze : TEXCOORD7;        // Light tier: haze colour and amount, per vertex
                half3 sh : TEXCOORD8;          // Light tier: sky light, per vertex (no bumps to bend it)
            #endif
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            #include "DisxWind.hlsl"

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.sheen = 0;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                if (v.sway.x > 0.0)
                {
                    // Wind: a slow sway and a quicker flutter, out of step from place to place, with gusts.
                    float3 pc = mul(_DisxCourseFromWorld, float4(o.positionWS, 1.0)).xyz;
                    float2 w = _DisxWind.xz;
                    float speed = length(w);
                    float2 dir = speed > 0.01 ? w / speed : float2(0.8, 0.6);
                    float t = _Time.y;
                    float phase = dot(pc.xz, float2(0.13, 0.09));
                    float gust = DisxGust(pc.xz, dir, t);
                    // Bent blades show their paler sides: a gust reads as a lighter wave running over the grass.
                    o.sheen = saturate((gust - 0.5) * 2.2) * _DisxWindWaves * saturate(v.sway.x * 30.0);
                    float push = (0.35 + 0.65 * gust) * (0.6 + saturate(speed / 4.0));
                    float wave = sin(t * 1.6 + phase) * 0.7 + sin(t * 4.1 + phase * 2.7) * 0.3;
                    float2 off = dir * v.sway.x * push * (0.55 + wave * 0.6);
                    o.positionWS += float3(off.x, 0, off.y);
                }
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionOS = v.positionOS.xyz;
                o.color = v.color;
                o.flags = v.uv;
                o.positionCourse = mul(_DisxCourseFromWorld, float4(o.positionWS, 1.0)).xyz;
                o.cloud = DisxCloudShade(o.positionWS);
            #if defined(_DISX_LITE)
                o.haze = HazeAt(o.positionWS);
                o.sh = SampleSH(o.normalWS);
            #endif
                return o;
            }

            // Cheap value noise in course space, for variation larger than the detail texture.
            half Patch(float2 p) { return SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, p).r; }

        #if defined(_SURFACES)
            // Metres per repeat of each scanned surface, in layer order (see SurfaceAtlas.cs).
            static const float Repeat[9] = { 3.0, 2.0, 3.5, 2.5, 6.0, 7.0, 5.0, 2.2, 1.8 };
            // How strongly each scan shows (grain contrast) and how deep its bumps read.
            static const float Contrast[9] = { 1.7, 1.4, 1.55, 1.35, 1.7, 1.6, 1.7, 1.7, 1.7 };
            static const float Depth[9] = { 1.0, 0.7, 1.1, 1.1, 1.3, 1.3, 1.3, 1.8, 0.9 };

            // One scanned surface, projected from above and from the side that faces most toward
            // the surface (two samples, not three: a phone GPU budget). Returns the grain (about 1 on
            // average) and adds its bumps to the course-space normal.
            half3 Surface(float3 p, float3 nC, float layer, half bump, half far, inout float3 pert, float3 dpx, float3 dpy)
            {
                // Far away the same scan, seven times larger: cliffs and meadows keep their grain at
                // a hundred metres instead of blurring to one colour, and the repeat stops showing.
                float s = 1.0 / (Repeat[(int)layer] * (far > 0.5 ? 7.0 : 1.0));
                float3 an = abs(nC);
                half wTop = an.y * an.y; wTop *= wTop;
                half side = max(an.x, an.z);
                half wSide = side * side; wSide *= wSide;
                half sum = wTop + wSide; wTop /= sum; wSide /= sum;
                // A weak second projection is not worth drawing: on gently rolling ground the side
                // view is stretched along the contours and showed as faint lines. Give its share to
                // the other, so the grain never dims where one is skipped.
                if (wSide < 0.12) { wTop = 1.0; wSide = 0.0; }
                else if (wTop < 0.12) { wTop = 0.0; wSide = 1.0; }
                else { half s2 = saturate((wSide - 0.12) / 0.76); wSide = s2; wTop = 1.0 - s2; }
                bool xSide = an.x > an.z;
                half3 g = 0;
                if (wTop > 0.02)
                {
                    float2 uv = p.xz * s;
                    // Gradients from the fragment's top level: these samples sit inside branches, and
                    // derivatives taken there are undefined along the edges of a branch (trail seams).
                    float2 ux = dpx.xz * s, uy = dpy.xz * s;
                    float2 ux2 = float2(ux.x * 0.80 - ux.y * 0.60, ux.x * 0.60 + ux.y * 0.80) * 0.77;
                    float2 uy2 = float2(uy.x * 0.80 - uy.y * 0.60, uy.x * 0.60 + uy.y * 0.80) * 0.77;
                    // A second look at the same scan, turned and shifted, blended in in patches tens of
                    // metres across: the repeat stops reading as rows across a meadow.
                    float2 uv2 = float2(uv.x * 0.80 - uv.y * 0.60, uv.x * 0.60 + uv.y * 0.80) * 0.77 + 0.37;
                    half mixW = saturate((SAMPLE_TEXTURE2D_GRAD(_DetailTex, sampler_DetailTex, p.xz * 0.045, dpx.xz * 0.045, dpy.xz * 0.045).r - 0.5) * 4.0 + 0.5);
                    half3 gA = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Grain, sampler_Grain, uv, layer, ux, uy).rgb;
                    half3 gB = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Grain, sampler_Grain, uv2, layer, ux2, uy2).rgb;
                    // Take out each scan's own blotches (anything larger than about a fifth of a repeat):
                    // repeated every few metres they lined up into rows across the meadows. The big
                    // light and dark patches come from the course-wide noise instead.
                    gA += 0.4 - SAMPLE_TEXTURE2D_ARRAY_LOD(_Grain, sampler_Grain, uv, layer, 6.0).rgb;
                    gB += 0.4 - SAMPLE_TEXTURE2D_ARRAY_LOD(_Grain, sampler_Grain, uv2, layer, 6.0).rgb;
                    // Keep the grain's contrast where the two are mixed half and half.
                    half k = rsqrt(mixW * mixW + (1.0 - mixW) * (1.0 - mixW));
                    g += (0.4 + (lerp(gA, gB, mixW) - 0.4) * k) * wTop;
                    if (bump > 0.01)
                    {
                        half2 b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Bumps, sampler_Grain, uv, layer, ux, uy).rg * 2.0 - 1.0;
                        pert += float3(b.x, 0, b.y) * wTop;
                    }
                }
                if (wSide > 0.02)
                {
                    float2 uv = (xSide ? p.zy : p.xy) * s;
                    float2 sx = (xSide ? dpx.zy : dpx.xy) * s, sy = (xSide ? dpy.zy : dpy.xy) * s;
                    g += SAMPLE_TEXTURE2D_ARRAY_GRAD(_Grain, sampler_Grain, uv, layer, sx, sy).rgb * wSide;
                    if (bump > 0.01)
                    {
                        half2 b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Bumps, sampler_Grain, uv, layer, sx, sy).rg * 2.0 - 1.0;
                        pert += (xSide ? float3(0, b.y, b.x) : float3(b.x, b.y, 0)) * wSide;
                    }
                }
                int li = (int)layer;
                pert *= Depth[li];
                return max(1.0 + (g * 2.5 - 1.0) * Contrast[li], 0.05);
            }

            // Near and far scales of the scan, cross-faded over a band instead of switched at one
            // distance: a hard switch was a ring that moved with the player across trails and meadows.
            half3 SurfaceAt(float3 p, float3 nC, float layer, half bump, half farW, inout float3 pert, float3 dpx, float3 dpy)
            {
                if (farW < 0.01) return Surface(p, nC, layer, bump, 0.0, pert, dpx, dpy);
                if (farW > 0.99) return Surface(p, nC, layer, bump, 1.0, pert, dpx, dpy);
                float3 pa = 0, pb = 0;
                half3 a = Surface(p, nC, layer, bump, 0.0, pa, dpx, dpy);
                half3 b = Surface(p, nC, layer, bump, 1.0, pb, dpx, dpy);
                pert += lerp(pa, pb, farW);
                return lerp(a, b, farW);
            }
        #endif

        #if defined(_DISX_LITE)
            // Light tier (Quest 2): the same land in about a third of the work. Measured on Quest 2 the
            // full ground was most of a 24 ms frame. Kept: the painted colour, the two detail scales, the
            // big patches, sandstone bands, one scanned surface, sun, shadow, clouds, sky light, bounce,
            // haze and the tone curve. Dropped: bumps, the near/far scan blend, the second scan look,
            // streaks, flakes, moss, wet ground, pebbles and the sheen. Haze and sky light come from the
            // vertex, where they change slowly anyway.
            half4 FragLite(Varyings i)
            {
                float3 n = normalize(i.normalWS);
                float3 p = i.positionCourse;
                half3 base = i.color.rgb;
                half foliage = saturate((base.g - max(base.r, base.b) * 1.08) * 9.0);
                half sand = saturate((base.r - base.g * 1.2) * 7.0) * saturate((base.r - base.b * 1.5) * 7.0) * (1.0 - saturate(i.flags.x));
                float steep = saturate((0.75 - n.y) * 3.0);
                float2 uv = lerp(p.xz * _DetailScale, float2(p.x + p.z, p.y) * _DetailScale * 0.5, steep);
                half d1 = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, uv).r;
                half d2 = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, uv * 0.13).r;
                half detail = (d1 * 0.6 + d2 * 0.4) * 2.0 - 1.0;
                half big = Patch(p.xz * 0.006) * 2.0 - 1.0;
                half3 albedo = base * base * _ColourDepth;
                half aLum = dot(albedo, half3(0.3, 0.55, 0.15));
                albedo = lerp(aLum.xxx, albedo, 0.62);
                albedo *= 1.0 + big * 0.10;
                albedo.r += big * 0.035 * (foliage + 0.3);
                albedo.b -= big * 0.02 * foliage;
                float warp = (d2 * 2.0 - 1.0) * 1.6 + big * 2.5;
                half strata = sin(p.y * 2.6 + warp) * 0.5 + 0.5;
                half3 banded = albedo * lerp(0.80, 1.16, strata);
                banded = lerp(banded, banded * half3(1.08, 0.95, 0.86), strata * 0.5);
                albedo = lerp(albedo, banded, sand);
                half3 bleedAlb = albedo;
                albedo = lerp(albedo, albedo * 1.3 + half3(0.02, 0.025, 0.015), i.sheen * 0.7);
                half notPad = i.flags.y > 9.5 ? 0.0 : 1.0;
                half wall = saturate((0.8 - n.y) * 2.5);

            #if defined(_SURFACES)
                float id = floor(i.flags.y + 0.5);
                albedo *= 1.0 + detail * _DetailStrength * (id > 9.5 ? 0.12 : 0.35);
                if (id < 9.5)
                {
                    float3 nC = mul((float3x3)_DisxCourseFromWorld, n);
                    float layer;
                    if (id > 0.5) layer = id - 1.0;
                    else
                    {
                        half mx = max(base.r, max(base.g, base.b)), mn = min(base.r, min(base.g, base.b));
                        half grey = saturate((0.28 - (mx - mn) / max(mx, 1e-3)) * 5.0);
                        half green = saturate((base.g - max(base.r, base.b) * 1.04) * 10.0);
                        half jitter = big * 0.25;
                        half dryTan = (base.r > base.g * 1.06 && mx > 0.42) ? 1.0 : 0.0;
                        half t = max(steep * 1.6 - 0.2, grey * (1.0 - green) * 0.9);
                        layer = t > 0.5 ? (sand > 0.45 ? 5.0 : (green > 0.25 ? 6.0 : 4.0))
                                        : ((sand > 0.45 + jitter || dryTan > 0.5) ? 2.0 : (green > 0.3 + jitter ? 0.0 : (mx < 0.36 ? 3.0 : 2.0)));
                    }
                    int li = (int)layer;
                    float s = 1.0 / Repeat[li];
                    float3 an = abs(nC);
                    half side = max(an.x, an.z);
                    // Seen from above or from the side, with a short blend between (two samples only there).
                    half wSide = saturate((side - an.y) * 4.0 + 0.5);
                    float3 dpx = ddx(p), dpy = ddy(p);
                    half3 g = 0;
                    if (wSide < 0.99)
                        { float2 tuv = p.xz * s; g += (SAMPLE_TEXTURE2D_ARRAY_GRAD(_Grain, sampler_Grain, p.xz * s, layer, dpx.xz * s, dpy.xz * s).rgb + 0.4 - SAMPLE_TEXTURE2D_ARRAY_LOD(_Grain, sampler_Grain, tuv, layer, 6.0).rgb) * (1.0 - wSide); }
                    if (wSide > 0.01)
                    {
                        bool xSide = an.x > an.z;
                        float2 suv = (xSide ? p.zy : p.xy) * s;
                        float2 sx = (xSide ? dpx.zy : dpx.xy) * s, sy = (xSide ? dpy.zy : dpy.xy) * s;
                        g += SAMPLE_TEXTURE2D_ARRAY_GRAD(_Grain, sampler_Grain, suv, layer, sx, sy).rgb * wSide;   // as the full shader: walls keep their own blotches
                    }
                    albedo *= max(1.0 + (g * 2.5 - 1.0) * Contrast[li], 0.05);
                }
            #else
                albedo *= 1.0 + detail * _DetailStrength * lerp(1.0, 1.35, sand);
            #endif
                half4 land = LandAt(p);
                half midN = Patch(p.xz * 0.031 + 0.3) * 0.6 + Patch(p.xz * 0.083 + 0.7) * 0.4;
                albedo *= 1.0 + (midN - 0.5) * 0.45 * (1.0 - wall) * notPad;

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord);
                half ndlRaw = dot(n, sun.direction);
                half ndl = lerp(saturate(ndlRaw), saturate(ndlRaw * 0.6 + 0.4), foliage * 0.8);
                half cloud = i.cloud;
                half shadow = SunReach(sun.shadowAttenuation, land) * cloud;
                half ao = lerp(0.45, 1.0, i.color.a);
                half3 direct = sun.color * ndl * shadow;
                half3 sky = i.sh * ao * lerp(0.75, 1.1, saturate(n.y * 0.5 + 0.5)) * SkyOpen(land);
                half3 bounce;
                if (_DisxLight.w > 0.5)
                {
                    half enclosed = 1.0 - land.g;
                    half seeLand = saturate(0.5 - 0.5 * n.y) + enclosed * 0.5;
                    half3 nbr = lerp(half3(0.20, 0.20, 0.14), min(bleedAlb, 0.9), 0.5 + 0.5 * enclosed);
                    half feed = max(land.r, enclosed * 0.6) * cloud * saturate(sun.direction.y + 0.15);
                    bounce = nbr * sun.color * (feed * seeLand * _DisxLight.x) * ao;
                }
                else bounce = half3(0.30, 0.24, 0.17) * saturate(-n.y * 0.7 + 0.3) * 0.35 * ao;
                half3 c = albedo * (direct + sky + bounce);
                c = lerp(c, i.haze.rgb, i.haze.a);
                c = DisxTonemap(c, i.positionCS);
                return half4(c, 1);
            }
        #endif

            half4 frag(Varyings i) : SV_Target
            {
            #if defined(_DISX_LITE)
                return FragLite(i);
            #endif
                float3 n = normalize(i.normalWS);
                float3 p = i.positionCourse;
                float3 dpx = ddx(p), dpy = ddy(p);
                half3 base = i.color.rgb;
                // What is this surface? Read from its baked colour: foliage is green-led, sandstone
                // red-led. Everything else (granite, dirt, wood) gets the plain treatment.
                half foliage = saturate((base.g - max(base.r, base.b) * 1.08) * 9.0);
                // uv.x = 1 marks surfaces that are red but not layered rock (sequoia bark, wood).
                half sand = saturate((base.r - base.g * 1.2) * 7.0) * saturate((base.r - base.b * 1.5) * 7.0) * (1.0 - saturate(i.flags.x));
                float steep = saturate((0.75 - n.y) * 3.0);

                // Detail: two scales of noise in the course's own space (no swimming when the course
                // moves). Steep faces sample the side plane.
                float2 uvTop = p.xz * _DetailScale;
                float2 uvSide = float2(p.x + p.z, p.y) * _DetailScale * 0.5;
                float2 uv = lerp(uvTop, uvSide, steep);
                half d1 = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, uv).r;
                half d2 = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, uv * 0.13).r;
                half detail = (d1 * 0.6 + d2 * 0.4) * 2.0 - 1.0;

                // Big soft patches (tens of metres) so a meadow or a forest is never one flat colour:
                // drier yellow-green, lusher blue-green, sun-bleached rock.
                half big = Patch(p.xz * 0.006) * 2.0 - 1.0;
                // The builder paints in display colours; light works in linear ones. Squaring (about
                // gamma 2) restores the depth of colour a real meadow or cliff has, instead of pastel.
                half3 albedo = base * base * _ColourDepth;
                half aLum = dot(albedo, half3(0.3, 0.55, 0.15));
                albedo = lerp(aLum.xxx, albedo, 0.62);   // nature is greyer than paint
                albedo *= 1.0 + big * 0.10;
                albedo.r += big * 0.035 * (foliage + 0.3);
                albedo.b -= big * 0.02 * foliage;

                // Sandstone: horizontal strata, warped so they wander like the real thing, plus a
                // darker desert-varnish streak running down the steep faces.
                float warp = (d2 * 2.0 - 1.0) * 1.6 + big * 2.5;
                half strata = sin(p.y * 2.6 + warp) * 0.5 + 0.5;
                half fine = sin(p.y * 9.0 + warp * 2.0) * 0.5 + 0.5;
                half3 banded = albedo * lerp(0.80, 1.16, strata) * lerp(0.94, 1.04, fine);
                banded = lerp(banded, banded * half3(1.08, 0.95, 0.86), strata * 0.5);
                half varnish = saturate((Patch(float2((p.x + p.z) * 0.08, p.y * 0.012)) - 0.45) * 3.0) * steep;
                banded *= 1.0 - varnish * 0.32;
                albedo = lerp(albedo, banded, sand);
                // The colour this stretch of land bounces onto its shaded neighbours (before fine grain).
                half3 bleedAlb = albedo;
                albedo = lerp(albedo, albedo * 1.3 + half3(0.02, 0.025, 0.015), i.sheen * 0.7);
                if (_DisxDebug > 3.5 && _DisxDebug < 4.5) return half4(sqrt(albedo), 1);

            #if defined(_SURFACES)
                // Scanned surfaces. Objects say what they are (uv.y); the ground is read from its
                // colour and slope: green is meadow, red is desert dirt or sandstone, grey or steep is
                // rock, the rest forest floor.
                float id = floor(i.flags.y + 0.5);
                albedo *= id > 9.5 ? 1.0 + (SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, (p.xz + p.y) * 2.3).r + SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, (p.xz + p.y) * 7.9).r - 1.0) * 0.12 : 1.0 + detail * _DetailStrength * 0.35;   // plain grey pads: a light, fine grain only (Tim)
                if (id < 9.5)
                {
                    float3 nC = normalize(mul((float3x3)_DisxCourseFromWorld, n));
                    float dist = length(GetCameraPositionWS() - i.positionWS);
                    half bump = _BumpStrength * saturate(1.6 - dist / 45.0);
                    half far = saturate((dist - 62.0 - big * 25.0) / 16.0);
                    float layerA, layerB; half t;
                    if (id > 0.5) { layerA = id - 1.0; layerB = layerA; t = 0; }
                    else
                    {
                        half mx = max(base.r, max(base.g, base.b)), mn = min(base.r, min(base.g, base.b));
                        half grey = saturate((0.28 - (mx - mn) / max(mx, 1e-3)) * 5.0);
                        half green = saturate((base.g - max(base.r, base.b) * 1.04) * 10.0);
                        half red = sand;
                        half jitter = big * 0.25;
                        half dryTan = (base.r > base.g * 1.06 && mx > 0.42) ? 1.0 : 0.0;   // pale warm ground is desert, not forest litter
                        // Forest litter only where the ground is really dark: a mid-tone between grass and
                        // pale soil took it too, and showed as a thin dark crack along every edge.
                        layerA = (red > 0.45 + jitter || dryTan > 0.5) ? 2.0 : (green > 0.3 + jitter ? 0.0 : (mx < 0.36 ? 3.0 : 2.0));
                        layerB = red > 0.45 ? 5.0 : (green > 0.25 ? 6.0 : 4.0);
                        half tBase = max(steep * 1.6 - 0.2, grey * (1.0 - green) * 0.9);
                        // The jitter only moves an edge that is there: on open meadow it used to blend in
                        // a tenth of the ledged rock scan, whose ledges showed as lines across the grass.
                        t = saturate(tBase + jitter * 0.4 * saturate(tBase * 5.0));
                    }
                    float3 pert = 0;
                    half3 g = 1;
                    if (_DisxDebug > 5.5) return half4(layerA / 8.0, t, far, 1);
                    if (t < 0.98) g = SurfaceAt(p, nC, layerA, bump, far, pert, dpx, dpy);
                    if (t > 0.02)
                    {
                        float3 pertB = 0;
                        half3 gB = SurfaceAt(p, nC, layerB, bump, far, pertB, dpx, dpy);
                        // Height blend: across a seam the rock shows first on its own high (bright)
                        // grains and the soil or grass keeps the hollows, instead of a soft cross-fade.
                        // No change at either end of the blend, so there is no edge where it starts.
                        half hd = dot(gB - g, half3(0.333, 0.333, 0.333));
                        half tH = saturate(t + hd * t * (1.0 - t) * 2.5);
                        g = t < 0.98 ? lerp(g, gB, tH) : gB;
                        pert = lerp(pert, pertB, tH);
                    }
                    if (_DisxDebug > 4.5) return half4(sqrt(g * 0.4), 1);
                    albedo *= g;
                    nC = normalize(nC + (pert - nC * dot(pert, nC)) * bump);
                    n = normalize(mul(transpose((float3x3)_DisxCourseFromWorld), nC));
                }
            #else
                albedo *= 1.0 + detail * _DetailStrength * lerp(1.0, 1.35, sand);
            #endif

                // Weather on the rock and ground (all recipe settings; 0 when the game has not set them).
                half4 land = LandAt(p);
                // What the weather left, kept for the specular sheen below.
                half rockK = 0, greyK = 0, wetK = 0, streakK = 0, mossK = 0, padK = 0;
                {
                    half bmx = max(base.r, max(base.g, base.b)), bmn = min(base.r, min(base.g, base.b));
                    half greyRock = saturate((0.28 - (bmx - bmn) / max(bmx, 1e-3)) * 5.0) * (1.0 - foliage);
                    half notPad = i.flags.y > 9.5 ? 0.0 : 1.0;   // tee pads stay plain grey (Tim)
                    half rock = max(greyRock, sand) * notPad;
                    half upFace = saturate((n.y - 0.5) * 4.0);
                    half wall = saturate((0.8 - n.y) * 2.5);
                    // Water stains: long dark streaks down the walls, where rain runs off the rim.
                    half sN = Patch(float2((p.x + p.z) * 0.11, p.y * 0.0035 + (p.x - p.z) * 0.0011));
                    half streak = saturate((sN - 0.5) * 4.5) * wall * rock * _DisxSurface.x;
                    albedo *= 1.0 - streak * lerp(0.5, 0.35, sand);
                    // Paler flakes where granite sheets have peeled away.
                    half flake = saturate((Patch(p.xz * 0.021 + p.y * 0.017) - 0.62) * 5.0) * greyRock * wall;
                    albedo *= 1.0 + flake * 0.2;
                    // Moss on the tops of rocks and ledges, more in shade and near water.
                    half damp = saturate((1.0 - land.r) * 0.6 + land.b * 0.8 + (1.0 - land.g) * 0.4);
                    half mN = Patch(p.xz * 0.19 + p.y * 0.07);
                    half moss = saturate((mN + damp * 0.45 - 0.62) * 5.0) * upFace * rock * _DisxSurface.y;
                    albedo = lerp(albedo, half3(0.075, 0.115, 0.035) * (0.8 + detail * 0.4), moss * 0.85);
                    // Damp ground beside streams and pools: darker and a little richer.
                    half wet = smoothstep(0.55, 0.95, land.b) * (1.0 - wall) * (1.0 - foliage * 0.6) * _DisxSurface.z;
                    half wl = dot(albedo, half3(0.3, 0.55, 0.15));
                    albedo = lerp(wl.xxx, albedo, 1.0 + wet * 0.3) * (1.0 - wet * 0.38);
                    // Patches a few metres to tens of metres across on open ground (the scans no longer
                    // carry their own blotches): thicker and thinner grass, drier and damper soil.
                    half midN = Patch(p.xz * 0.031 + 0.3) * 0.6 + Patch(p.xz * 0.083 + 0.7) * 0.4;
                    albedo *= 1.0 + (midN - 0.5) * 0.45 * (1.0 - wall) * notPad;
                    // Pebbles and litter on bare ground, only near the eye (no far-off sparkle).
                    float distE = length(GetCameraPositionWS() - i.positionWS);
                    half bare = (1.0 - foliage) * (1.0 - wall) * (1.0 - greyRock) * saturate(1.0 - distE / 30.0) * _DisxSurface.w * notPad;
                    half pb = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, p.xz * 1.9).r;
                    half pc = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, p.xz * 0.83 + 0.5).r;
                    albedo *= 1.0 + bare * (saturate((pb - 0.7) * 7.0) * 0.45 - saturate((pc - 0.74) * 7.0) * 0.4);
                    rockK = rock; greyK = greyRock; wetK = wet; streakK = streak; mossK = moss; padK = 1.0 - notPad;
                }

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord);
                half ndlRaw = dot(n, sun.direction);
                // Foliage wraps the light (leaves scatter it), rock and ground take it straight.
                half ndl = lerp(saturate(ndlRaw), saturate(ndlRaw * 0.6 + 0.4), foliage * 0.8);
                // Real-time shadow near the player, the landforms' shadow everywhere, and the drifting
                // shadows of the clouds.
                half cloud = i.cloud;
                half shadow = SunReach(sun.shadowAttenuation, land) * cloud;
                // The 30 Dec light settings (bounce, sheen, occlusion); until the world sets them, the old look.
                bool lookOn = _DisxLight.w > 0.5;
                half occl = lookOn ? _DisxLight.z : 0.0;
                half ao = lerp(0.45, 1.0, i.color.a);
                // Micro-shadowing: a crease that hides most of the sky hides most of a low sun too, so
                // joints, cracks and the feet of rocks stay dark in sunlight instead of glowing flat.
                half micro = saturate(abs(ndlRaw) + 2.0 * ao * ao - 1.0);
                half3 direct = sun.color * ndl * shadow * lerp(1.0, micro, occl * (1.0 - foliage * 0.7));
                // Sunlight through leaves when looking toward the sun.
                float3 viewDir = normalize(GetCameraPositionWS() - i.positionWS);
                half through = pow(saturate(dot(-viewDir, sun.direction)), 4.0) * foliage * 0.45 * shadow;
                direct += sun.color * through * half3(0.9, 1.0, 0.45);

                // Sky light: more from above, less in hollows (baked occlusion in vertex alpha). In a
                // crease light also bounces about inside: pale and red stone keep more (and redder)
                // light in their hollows than dark soil.
                half3 aoSky = lookOn ? DisxMultiBounce(ao, min(albedo, 0.9)) : ao.xxx;
                half3 sky = SampleSH(n) * aoSky * lerp(0.75, 1.1, saturate(n.y * 0.5 + 0.5)) * SkyOpen(land);
                half3 bounce;
                if (lookOn)
                {
                    // One bounce of sunlight off the land around, in the colour of what it left: a red
                    // canyon fills its shade with warm red, a meadow with a soft green-brown. Walls and
                    // overhangs see the ground; in a canyon or slot the walls also see each other, so the
                    // bounce stays there even where the floor itself is in shade.
                    half enclosed = 1.0 - land.g;
                    half seeLand = saturate(0.5 - 0.5 * n.y) + enclosed * 0.5;
                    half3 nbr = lerp(half3(0.20, 0.20, 0.14), min(bleedAlb, 0.9), 0.5 + 0.5 * enclosed);
                    half feed = max(land.r, enclosed * 0.6) * cloud * saturate(sun.direction.y + 0.15);
                    bounce = nbr * sun.color * (feed * seeLand * _DisxLight.x) * ao;
                }
                else bounce = half3(0.30, 0.24, 0.17) * saturate(-n.y * 0.7 + 0.3) * 0.35 * ao;

                // Specular anti-aliasing input: how fast the normal turns across a pixel (bumps, far relief).
                float3 dndx = ddx(n), dndy = ddy(n);
                half nVar = 0.25 * (dot(dndx, dndx) + dot(dndy, dndy));
                half3 spec = 0;
                if (_DisxLight.y > 0.001)
                {
                    // Sheen: a GGX sun highlight and a Fresnel reflection of the sky. Granite has a soft
                    // sheen, sandstone less, rain streaks and wet ground by the water more; moss, grass
                    // and the tee pads hardly any.
                    half rough = lerp(0.82, lerp(0.7, 0.55, greyK), rockK);
                    rough = lerp(rough, 0.45, streakK);
                    rough = lerp(rough, 0.28, wetK);
                    rough = lerp(rough, 0.9, max(mossK, foliage));
                    half specW = (1.0 - foliage * 0.75) * (1.0 - padK * 0.8) * _DisxLight.y;
                    // Widen the highlight where the normal varies within a pixel, so it never sparkles.
                    half alpha = rough * rough;
                    half a2 = saturate(alpha * alpha + min(2.0 * nVar, 0.18));
                    alpha = sqrt(a2);
                    float3 hv = normalize(sun.direction + viewDir);
                    half nh = saturate(dot(n, hv)), lh = saturate(dot(sun.direction, hv));
                    float dd = nh * nh * (a2 - 1.0) + 1.0001;   // float: squared, it is too small for half
                    half sTerm = min(a2 / (dd * dd * max(0.1, lh * lh) * (alpha * 4.0 + 2.0)), 16.0);
                    const half f0 = 0.04;
                    spec = sun.color * (sTerm * f0 * saturate(ndlRaw) * shadow);
                    // The sky in the surface, strongest at grazing angles. Rough stone reflects a blurred
                    // sky (its smooth normal); only smooth wet ground takes the bumps into the reflection.
                    half nv = saturate(dot(n, viewDir));
                    half fres = (f0 + (1.0 - f0) * pow(1.0 - nv, 5.0)) * (1.0 - rough) * (1.0 - rough);
                    float3 nEnv = normalize(lerp(normalize(i.normalWS), n, saturate(1.4 - rough * 2.0)));
                    float3 rv = reflect(-viewDir, nEnv);
                    half3 env = DisxSky(normalize(float3(rv.x, max(rv.y, 0.02), rv.z)), sun.direction, sun.color * cloud);
                    // Specular occlusion: creases and shut-in places see less of the sky (Lagarde 2014).
                    half so = saturate(pow(nv + ao, exp2(-16.0 * alpha - 1.0)) - 1.0 + ao) * SkyOpen(land);
                    spec = (spec + env * (fres * so)) * specW;
                }
                half3 c = albedo * (direct + sky + bounce) + spec;
                if (_DisxDebug > 0.5) return half4(_DisxDebug < 1.5 ? sqrt(albedo) : (_DisxDebug < 2.5 ? sqrt(direct * 0.4) : sqrt(sky)), 1);

                // A little grade: richer colour, gentle shoulder on the highlights.
                half luma = dot(c, half3(0.299, 0.587, 0.114));
                c = lerp(luma.xxx, c, 1.0);
                c = ApplyHaze(c, i.positionWS);
                c = DisxTonemap(c, i.positionCS);
                return half4(c, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; };
            V vertShadow(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 fragShadow(V i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Offset [_ZBias], [_ZBias]
            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vertDepth(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half4 fragDepth(V i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
