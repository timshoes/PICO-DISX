using UnityEngine;

namespace DiscGolf.Throwing
{
    public enum ThrowType { Backhand, Forehand, Putt }

    public enum ThrowInputMode { Auto, Hands, Controller, Caddie }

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
        public float WobbleDegrees;       // how far off its spin axis the disc leaves, 0 = clean
        public bool OnTheGreen;           // a putter close to the basket: optional power never applies
        public float LateBy;              // tracked throws: how long after the hand's fastest point the fingers opened, s
        public float WristRps;            // tracked throws: the hand's own turn about the disc's axis, in the throw's sense
        public ThrowType Type;
        public ThrowInputMode Source;
        public bool IsPractice;           // ambiguous release: returned to hand, not counted

        public float Speed => Velocity.magnitude;

        public override string ToString() =>
            $"{Source} {Type} {Speed:0.0} m/s (raw {RawVelocity.magnitude:0.0}) spin {SpinRps:0.0} rps hyzer {HyzerDegrees:0}° nose {NoseDegrees:0}°" +
            (IsPractice ? " [practice]" : "");
    }
}
