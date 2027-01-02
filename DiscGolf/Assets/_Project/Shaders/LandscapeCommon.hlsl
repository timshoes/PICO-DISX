// Shared light for every landscape shader: one sky, one land map, one haze, one tone curve.
// The including shader declares _HazeColor (rgb horizon, a strength) and _HazeDistance (m) in its
// CBUFFER, and includes URP's Core.hlsl and Lighting.hlsl first. The world generator sets the globals
// (WorldLight.cs); before it does, everything falls back to the old look.
#ifndef DISX_LANDSCAPE_COMMON
#define DISX_LANDSCAPE_COMMON

#ifndef DISX_COURSE_DECLARED
#define DISX_COURSE_DECLARED
float4x4 _DisxCourseFromWorld;
#endif

// Sky, set once per world from the recipe (linear colours).
half4 _DisxZenith;      // a: 1 once set
half4 _DisxHorizon;     // a: haze strength multiplier
half4 _DisxGroundSky;   // below the horizon
// Land map, baked at generation in course space: r sun reaching the ground past the big landforms,
// g how open the sky is, b nearness of water. Rect: (minX, minZ, 1/width, 1/depth).
TEXTURE2D(_DisxLandMap); SAMPLER(sampler_DisxLandMap);
float4 _DisxLandRect;
float _DisxLandOn;
float _DisxCloud;       // cloud cover 0..1 (0: not set, use the material)
float4 _DisxSurface;    // x: rock streaks, y: moss, z: wet ground, w: litter (0 when not set)
float4 _DisxWater;      // x: clarity, y: tint (0 blue .. 1 green), z: foam, w: rainbow (0 when not set)
float _DisxDebug;       // snapshots only: 1 albedo, 2 direct light, 3 sky light
float _DisxCloudShadow; // strength of drifting cloud shadows on the ground, 0..1 (0: off)
float2 _DisxCloudDrift; // cloud drift, m/s in world x,z
float4 _DisxLight;      // x: bounce light, y: specular sheen (0 off: Light tier), z: occlusion depth, w: 1 once set

half4 LandAt(float3 positionCourse)
{
    if (_DisxLandOn < 0.5) return half4(1, 1, 0, 1);
    float2 uv = (positionCourse.xz - _DisxLandRect.xy) * _DisxLandRect.zw;
    return SAMPLE_TEXTURE2D_LOD(_DisxLandMap, sampler_DisxLandMap, uv, 0);
}

half4 LandAtWorld(float3 positionWS)
{
    return LandAt(mul(_DisxCourseFromWorld, float4(positionWS, 1.0)).xyz);
}

// Sun light reaching a point: the real-time shadow near the player, the land map's mountain shadows
// everywhere (they agree where both exist; the land map is only softer).
half SunReach(half realtimeShadow, half4 land)
{
    return min(realtimeShadow, land.r);
}

// Sky light is weaker where the sky is half hidden (canyons, under the walls, deep forest).
half SkyOpen(half4 land)
{
    return lerp(0.55, 1.0, land.g);
}

// Drifting cloud shadows: soft, large (around 150 m), slow; 1 in sun, down to 1 - strength under
// a cloud. Value noise only, so it costs a few ALU and no texture. Multiply the sun light by it.
float DisxHash12(float2 p) { float3 p3 = frac(float3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
float DisxValueNoise(float2 p)
{
    float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(DisxHash12(i), DisxHash12(i + float2(1, 0)), f.x), lerp(DisxHash12(i + float2(0, 1)), DisxHash12(i + 1.0), f.x), f.y);
}
half DisxCloudShade(float3 positionWS)
{
    if (_DisxCloudShadow <= 0.0) return 1.0;
    float2 p = (positionWS.xz - _DisxCloudDrift * _Time.y) / 150.0;
    float n = DisxValueNoise(p) * 0.65 + DisxValueNoise(p * 2.7 + 5.2) * 0.35;
    float cover = _DisxCloud > 0.0 ? _DisxCloud : 0.4;
    half shade = smoothstep(1.0 - cover * 0.8, 1.0 - cover * 0.8 + 0.22, n);
    return 1.0 - shade * _DisxCloudShadow;
}

// 0 under a cloud, 1 in the open sun: DisxCloudShade rescaled, for things that should all but vanish
// in a cloud's shadow (shafts of light).
half DisxCloudSun(float3 positionWS)
{
    if (_DisxCloudShadow <= 0.0) return 1.0;
    return saturate((DisxCloudShade(positionWS) - (1.0 - _DisxCloudShadow)) / _DisxCloudShadow);
}

// Occlusion with the light that bounces about inside a crease: bright stone keeps more light (and
// its own colour) in its hollows than dark stone. A fitted curve (Jimenez et al. 2016), a few ALU.
half3 DisxMultiBounce(half ao, half3 albedo)
{
    half3 a = 2.0404 * albedo - 0.3324;
    half3 b = -4.7951 * albedo + 0.6417;
    half3 c = 2.7552 * albedo + 0.6903;
    return max(ao.xxx, ((ao * a + b) * ao + c) * ao);
}

// The one sky: gradient, sun glow and a pale band at the horizon. dir is world space, normalized.
half3 DisxSky(float3 dir, float3 toSun, half3 sunColor)
{
    half3 zen = _DisxZenith.a > 0.5 ? _DisxZenith.rgb : half3(0.20, 0.45, 0.85);
    half3 hor = _DisxZenith.a > 0.5 ? _DisxHorizon.rgb : half3(0.70, 0.82, 0.95);
    half3 gnd = _DisxZenith.a > 0.5 ? _DisxGroundSky.rgb : half3(0.55, 0.62, 0.60);
    float up = dir.y;
    half3 c = up > 0 ? lerp(hor, zen, pow(saturate(up), 0.5)) : lerp(hor, gnd, saturate(-up * 6));
    float s = saturate(dot(dir, toSun));
    // Glow around the sun: wide and faint, then tighter and brighter.
    c += sunColor * (pow(s, 8.0) * 0.10 + pow(s, 64.0) * 0.20);
    return c;
}

// A shader that draws no haze (and has no _HazeColor or main light) defines DISX_NO_HAZE first.
#ifndef DISX_NO_HAZE
// The haze at a point as a colour and an amount (0..1), so a cheap shader can work it out per vertex.
half4 HazeAt(float3 positionWS)
{
    float3 toP = positionWS - GetCameraPositionWS();
    float d = length(toP);
    // Thicker low down: valleys fill with haze, ridge tops stand clearer.
    float height = saturate(1.0 - (positionWS.y + 20.0) / 220.0);
    half strength = _HazeColor.a * (_DisxZenith.a > 0.5 ? _DisxHorizon.a : 1.0);
    float h = 1.0 - exp(-d / max(_HazeDistance, 1.0) * (0.6 + 0.8 * height));
    half3 tint;
    if (_DisxZenith.a > 0.5)
    {
        // The haze is the sky seen along the view: bluer near, paler far, brighter toward the sun.
        float3 v = toP / max(d, 1e-3);
        Light sun = GetMainLight();
        // The sun tint, not its intensity, so the haze toward the sun matches the sky dome beside it.
        half3 sunTint = sun.color / max(max(sun.color.r, sun.color.g), max(sun.color.b, 1e-3));
        half3 skyAlong = DisxSky(normalize(float3(v.x, max(v.y, 0.02), v.z)), sun.direction, sunTint);
        tint = lerp(skyAlong * half3(0.86, 0.94, 1.04), skyAlong, saturate(d / (_HazeDistance * 2.5)));
    }
    else
        tint = lerp(_HazeColor.rgb * half3(0.82, 0.92, 1.08), _HazeColor.rgb, saturate(d / (_HazeDistance * 2.5)));
    return half4(tint, saturate(h * strength));
}

half3 ApplyHaze(half3 color, float3 positionWS)
{
    half4 hz = HazeAt(positionWS);
    return lerp(color, hz.rgb, hz.a);
}
#endif

// The one tone curve: a soft shoulder so highlights roll off instead of clipping, then a fine
// dither (in roughly perceptual space) so the sky and haze gradients don't band on an 8-bit panel.
half3 DisxTonemap(half3 c, float4 positionCS)
{
    c = max(c, 0);
    c = c / (1.0 + c * 0.30);
    float n = frac(52.9829189 * frac(dot(positionCS.xy, float2(0.06711056, 0.00583715))));
    half3 s = sqrt(c) + (n - 0.5) / 255.0;
    s = max(s, 0);
    return s * s;
}
#endif
