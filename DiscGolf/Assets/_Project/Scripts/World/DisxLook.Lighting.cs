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
            SetLiteGround(DeviceQuality.Current == DeviceQuality.Tier.Light);
        }

        /// <summary>
        /// The cheaper ground shader (Landscape.shader, _DISX_LITE): on for the Light tier. Measured on
        /// Quest 2 (2 Jan 2027) the full ground took most of a 24 ms frame at 72 Hz's 13.9 ms budget.
        /// </summary>
        public static void SetLiteGround(bool on)
        {
            if (on) Shader.EnableKeyword(LiteKeyword); else Shader.DisableKeyword(LiteKeyword);
        }
        public const string LiteKeyword = "_DISX_LITE";
    }
}
