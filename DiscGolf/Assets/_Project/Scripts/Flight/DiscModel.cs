using System.Collections.Generic;
using UnityEngine;

namespace DiscGolf.Flight
{
    /// <summary>
    /// One disc as an asset: its flight numbers, size, weight and air behaviour. Change a number here
    /// and the disc flies differently, in the game and in the aim line. The assets live in
    /// Resources/Discs and are named after the disc. Where each kind of number comes from is
    /// written in <see cref="DiscAero"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "DiscGolf/Disc", fileName = "Disc")]
    public class DiscModel : ScriptableObject
    {
        [Header("Flight numbers (what is printed on the disc)")]
        public float Speed = 5;
        public float Glide = 5, Turn = -1, Fade = 1;
        [Header("Physics")]
        public DiscAero Aero = new DiscAero();
        [TextArea(3, 10)] public string Sources;

        static readonly Dictionary<string, DiscAero> s_Cache = new Dictionary<string, DiscAero>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => s_Cache.Clear();

        /// <summary>The physics of a disc: its asset, or the built-in numbers when it has none.</summary>
        public static DiscAero For(DiscSpec spec)
        {
            string name = spec != null ? spec.Name : "Midrange";
            if (s_Cache.TryGetValue(name, out var aero) && aero != null) return aero;
            var asset = Resources.Load<DiscModel>("Discs/" + name);
            aero = asset != null ? asset.Aero : BuiltIn(name, spec != null ? spec.Speed : 5f);
            s_Cache[name] = aero;
            return aero;
        }

        public static DiscAero BuiltIn(string name, float speed)
        {
            switch (name)
            {
                case "Putter": return DiscAero.Putter();
                case "Midrange": return DiscAero.Midrange();
                case "Fairway driver": return DiscAero.FairwayDriver();
                case "Distance driver": return DiscAero.DistanceDriver();
            }
            return speed < 4 ? DiscAero.Putter() : speed < 6 ? DiscAero.Midrange() : speed < 9 ? DiscAero.FairwayDriver() : DiscAero.DistanceDriver();
        }
    }
}
