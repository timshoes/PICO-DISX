using UnityEngine;

namespace DiscGolf.Throwing
{
    public enum ThrowType { Backhand, Forehand, Putt }

    public enum ThrowInputMode { Auto, Hands, Controller, Caddie }

    /// <summary>How much putting help the player gets near the basket. Long throws play the same.</summary>
    public enum GameDifficulty { Easy, Medium, Hard }

    /// <summary>
    /// Everything DiscFlight needs to launch a disc. Every input mode (hands, controller,
    /// Caddie aim-and-flick) produces one of these, so flight never knows how the throw was made.
    /// </summary>
    public struct ThrowRelease
    {
        public Vector3 Position;
        public Vector3 Velocity;          // world space, m/s, after forgiveness
        public Vector3 RawVelocity;       // world space, m/s, before arm-speed scale and aim assist
        public float SpinRps;             // revolutions per second, positive = clockwise seen from above
        public float HyzerDegrees;        // positive = hyzer (outside edge down), negative = anhyzer
        public float NoseDegrees;         // positive = nose up
        public ThrowType Type;
        public ThrowInputMode Source;
        public bool IsPractice;           // ambiguous release: returned to hand, not counted
        public float PuttAssist;          // 0..1 putting help applied (0 = none)

        public float Speed => Velocity.magnitude;

        public override string ToString() =>
            $"{Source} {Type} {Speed:0.0} m/s (raw {RawVelocity.magnitude:0.0}) spin {SpinRps:0.0} rps hyzer {HyzerDegrees:0}° nose {NoseDegrees:0}°" +
            (PuttAssist > 0f ? $" putt assist {PuttAssist * 100f:0}%" : "") +
            (IsPractice ? " [practice]" : "");
    }
}
