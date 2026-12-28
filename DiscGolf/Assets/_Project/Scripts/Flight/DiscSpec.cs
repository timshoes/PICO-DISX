using System;
using UnityEngine;

namespace DiscGolf.Flight
{
    /// <summary>The four standard flight numbers plus how the disc looks.</summary>
    [Serializable]
    public class DiscSpec
    {
        public string Name = "Midrange";
        [Range(1, 14)] public float Speed = 5;
        [Range(1, 7)] public float Glide = 5;
        [Range(-5, 1)] public float Turn = -1;
        [Range(0, 5)] public float Fade = 1;
        [Tooltip("Mass in grams (shown on the bag label).")]
        public float Weight = 175;
        public Color Color = Color.white;

        public DiscSpec() { }

        public DiscSpec(string name, float speed, float glide, float turn, float fade, float weight, Color color)
        {
            Name = name; Speed = speed; Glide = glide; Turn = turn; Fade = fade; Weight = weight; Color = color;
        }

        public string FlightNumbers => $"{Speed:0} | {Glide:0} | {Turn:0} | {Fade:0}";

        /// <summary>The starter bag from the design doc.</summary>
        public static DiscSpec[] StarterBag() => new[]
        {
            new DiscSpec("Putter",          2, 3,  0, 1, 173, new Color(0.95f, 0.85f, 0.25f)),
            new DiscSpec("Midrange",        5, 5, -1, 1, 177, new Color(0.30f, 0.75f, 0.95f)),
            new DiscSpec("Fairway driver",  7, 5, -1, 2, 174, new Color(0.95f, 0.45f, 0.30f)),
            new DiscSpec("Distance driver",12, 5, -1, 3, 171, new Color(0.75f, 0.40f, 0.95f)),
        };
    }
}
