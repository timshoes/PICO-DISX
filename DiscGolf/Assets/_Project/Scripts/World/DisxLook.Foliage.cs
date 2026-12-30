using UnityEngine;

namespace DiscGolf.World
{
    public static partial class DisxLook
    {
        static readonly int s_Foliage = Shader.PropertyToID("_DisxFoliage"), s_GrassLook = Shader.PropertyToID("_DisxGrassLook");

        // Foliage.shader and GrassField.shader read these. w = 1 marks them as set (shaders fall back
        // to the defaults before). The grass sheen is off on Light (Quest 2), to keep it cheap.
        static partial void Foliage(WorldRecipe r)
        {
            r.ClampFoliage();
            bool light = DeviceQuality.Current == DeviceQuality.Tier.Light;
            // x: light through leaves, y: crown depth, z: grass sheen, w: set.
            Shader.SetGlobalVector(s_Foliage, new Vector4(r.LeafGlow, r.CrownDepth, light ? 0f : r.GrassSheen, 1f));
            // x: grass bend strength (y, z: reserved), w: set.
            Shader.SetGlobalVector(s_GrassLook, new Vector4(r.GrassBend, 0f, 0f, 1f));
        }
    }
}
