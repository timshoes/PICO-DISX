// The one wind for grass, flowers, needles and leaves: gusts that travel across the land with the
// wind, broad slow swells and a quicker ripple, so a meadow moves in waves. Trunks and limbs never
// use it. _DisxWindWaves (recipe WindWaves, 0..1) blends from the old even sway to the waves.
#ifndef DISX_WIND_INCLUDED
#define DISX_WIND_INCLUDED
float _DisxWindWaves;

float DisxGust(float2 p, float2 dir, float t)
{
    float along = dot(p, dir);
    float across = dot(p, float2(-dir.y, dir.x));
    float swell = sin(along * 0.045 - t * 0.22 + sin(across * 0.02) * 1.5);
    float ripple = sin(along * 0.16 - t * 0.75 + across * 0.03);
    float waves = swell * 0.6 + ripple * 0.4;
    float even = sin(t * 0.35 + p.x * 0.01);
    return lerp(even, waves, _DisxWindWaves) * 0.5 + 0.5;
}
#endif
