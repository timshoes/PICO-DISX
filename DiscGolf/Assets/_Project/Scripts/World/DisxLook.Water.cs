using UnityEngine;

namespace DiscGolf.World
{
    public static partial class DisxLook
    {
        static readonly int s_WaterLook = Shader.PropertyToID("_DisxWaterLook"),
            s_SkyLook = Shader.PropertyToID("_DisxSkyLook"),
            s_WaterSky = Shader.PropertyToID("_DisxWaterSky");

        // Water.shader, Waterfall.shader, Mist.shader and SkyDome.shader read these; before they are
        // set (x of _DisxWaterSky is 0) the shaders use the same defaults as the recipe.
        static partial void Water(WorldRecipe r)
        {
            r.ClampWaterSky();
            // Light tier (Quest 2): no cat's-paw ripples on the water and no cloud warp in the sky.
            float detail = DeviceQuality.Current == DeviceQuality.Tier.Light ? 0f : 1f;
            // x: ripples, y: gusts, z: caustics, w: waterfall whiteness.
            Shader.SetGlobalVector(s_WaterLook, new Vector4(r.WaterRipples, r.WaterGusts, r.WaterCaustics, r.WaterfallWhite));
            // x: sky scattering, y: sun glow, z: sun size, w: cloud billow.
            Shader.SetGlobalVector(s_SkyLook, new Vector4(r.SkyScatter, r.SunGlow, r.SunSize, r.CloudBillow));
            // x: set, y: detail (0 Light, 1 Full and Ultra).
            Shader.SetGlobalVector(s_WaterSky, new Vector4(1f, detail, 0f, 0f));
        }
    }
}
