// Shared bits for the landscape shaders: aerial perspective toward the sky colour.
// The including shader declares _HazeColor (rgb horizon, a strength) and _HazeDistance (m) in its CBUFFER.
#ifndef DISX_LANDSCAPE_COMMON
#define DISX_LANDSCAPE_COMMON

half3 ApplyHaze(half3 color, float3 positionWS)
{
    float3 toP = positionWS - GetCameraPositionWS();
    float d = length(toP);
    // Thicker low down: valleys fill with haze, ridge tops stand clearer.
    float height = saturate(1.0 - (positionWS.y + 20.0) / 220.0);
    float h = 1.0 - exp(-d / max(_HazeDistance, 1.0) * (0.6 + 0.8 * height));
    // Near haze is bluer (the sky scattering in), far haze paler toward the horizon.
    half3 tint = lerp(_HazeColor.rgb * half3(0.82, 0.92, 1.08), _HazeColor.rgb, saturate(d / (_HazeDistance * 2.5)));
    return lerp(color, tint, saturate(h * _HazeColor.a));
}
#endif
