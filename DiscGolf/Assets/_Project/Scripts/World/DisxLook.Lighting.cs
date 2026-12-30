using UnityEngine;

namespace DiscGolf.World
{
    public static partial class DisxLook
    {
        static readonly int s_CloudShadow = Shader.PropertyToID("_DisxCloudShadow");
        static readonly int s_CloudDrift = Shader.PropertyToID("_DisxCloudDrift");
        static readonly int s_Light = Shader.PropertyToID("_DisxLight");

        /// <summary>
        /// Cloud shadows, bounce light, stone sheen and occlusion for every landscape shader. The sheen
        /// (GGX highlight and sky reflection) is the one costly part, so the Light tier (Quest 2) skips it.
        /// </summary>
        static partial void Lighting(WorldRecipe r)
        {
            r.ClampLighting();
            Shader.SetGlobalFloat(s_CloudShadow, r.CloudShadow);
            // The same way the sky's clouds drift (SkyDome moves its cloud layer toward -x, a little -z),
            // so the shadows on the land travel with the clouds overhead.
            Vector2 dir = new Vector2(-0.92f, -0.38f).normalized;
            Shader.SetGlobalVector(s_CloudDrift, new Vector4(dir.x * r.CloudDrift, dir.y * r.CloudDrift, 0f, 0f));
            float sheen = DeviceQuality.Current == DeviceQuality.Tier.Light ? 0f : r.StoneSheen;
            Shader.SetGlobalVector(s_Light, new Vector4(r.BounceLight, sheen, r.CreaseShade, 1f));
        }
    }
}
