// Shared bits for the landscape shaders: distance haze toward the sky colour.
// The including shader declares _HazeColor (rgb horizon, a strength) and _HazeDistance (m) in its CBUFFER.
#ifndef DISX_LANDSCAPE_COMMON
#define DISX_LANDSCAPE_COMMON


half3 ApplyHaze(half3 color, float3 positionWS)
{
    float d = distance(positionWS, GetCameraPositionWS());
    float h = 1.0 - exp(-d / max(_HazeDistance, 1.0));
    return lerp(color, _HazeColor.rgb, saturate(h * _HazeColor.a));
}
#endif
