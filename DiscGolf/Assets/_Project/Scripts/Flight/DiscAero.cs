using System;

namespace DiscGolf.Flight
{
    /// <summary>
    /// What a disc weighs and how the air acts on it. Plain numbers, so it can be stored in an asset
    /// (<see cref="DiscModel"/>), written as JSON and tested without Unity.
    ///
    /// WHERE THE NUMBERS COME FROM. Three labels are used, and only these:
    ///   PUBLISHED  measured, for the object named.
    ///   ESTIMATED  worked out from published data for something else (often a Frisbee), or from theory.
    ///   TUNED      chosen so the whole flight matches the disc's flight numbers and known distances.
    /// A Frisbee is not a golf disc: it is wider, blunter and deeper, so it lifts and drags more.
    /// The one wind-tunnel study of golf discs we know of (Kamaruddin, Potts and Crowther 2018,
    /// putter, midrange and driver) could not be opened, so NO coefficient below is a published
    /// golf-disc value. Only the midrange's spin inertia is.
    ///
    ///   [H]  Hummel 2003, MS thesis, UC Davis (Frisbee): model form; damping table 3-2; and, in its
    ///        appendix, the Potts and Crowther 2002 Frisbee wind-tunnel table used for the curve shapes.
    ///   [K]  Koch et al. 2024, AIP Advances 14, 105125: Discraft Buzzz, 175 g, spin inertia
    ///        12.9 +- 0.4 kg cm2; release speeds and spins of real players.
    /// </summary>
    [Serializable]
    public class DiscAero
    {
        /// <summary>kg.</summary>
        public double Mass = 0.175;
        /// <summary>m. ESTIMATED: typical of the type (golf discs are 21 to 22 cm).</summary>
        public double Diameter = 0.217;
        /// <summary>kg m2 about the axis. PUBLISHED for the midrange [K]; ESTIMATED for the others from it, more for wide rims.</summary>
        public double SpinInertia = 1.29e-3;
        /// <summary>kg m2 about a diameter. ESTIMATED: 0.52 of the spin inertia, the ratio measured on a Frisbee [H, table 3-1].</summary>
        public double TiltInertia = 0.67e-3;

        /// <summary>Lift when flat to the air. TUNED (Frisbee 0.15 to 0.33 [H]; a golf disc is thinner).</summary>
        public double Lift0 = 0.15;
        /// <summary>Lift gained per radian of nose-up. ESTIMATED between a flat round wing in theory (1.8) and a Frisbee (1.9 to 3.0 [H]).</summary>
        public double LiftSlope = 2.2;
        /// <summary>Least drag. TUNED for distance (Frisbee 0.08 to 0.18 [H]; a sharp golf disc drags less).</summary>
        public double Drag0 = 0.07;
        /// <summary>Drag gained per radian squared away from zero lift. ESTIMATED from the lift it costs (Frisbee 0.7 to 2.7 [H]).</summary>
        public double DragSlope = 2.0;
        /// <summary>Pitching moment when flat to the air, + = nose up. The lower it is, the more high-speed turn. TUNED to the Turn number (Frisbee -0.006 to -0.08 [H]).</summary>
        public double Moment0 = -0.01;
        /// <summary>Pitching moment gained per radian of nose-up. Makes low-speed fade. TUNED to the Fade number (Frisbee 0.13 to 0.43 [H]).</summary>
        public double MomentSlope = 0.1;
        /// <summary>Extra pitching moment at large angles, per radian cubed. TUNED from 0.66, which fits the shape of the Frisbee table [H].</summary>
        public double MomentCubic = 0.66;

        /// <summary>Resistance to tilting, per (rate x diameter / 2 speed). ESTIMATED from short Frisbee flights [H, table 3-2: 5e-3 s at about 13 m/s].</summary>
        public double TiltDamping = 0.5;
        /// <summary>Loss of spin, same units. ESTIMATED from a long Frisbee flight [H, table 3-2: 3.4e-5 s at about 13 m/s]: about 3 percent a second.</summary>
        public double SpinDamping = 0.0034;

        // Stalled, edge-on or tumbling: blend to a flat round plate. ESTIMATED; the Frisbee table
        // ends at 30 degrees and still climbs there, so the blend starts a little before.
        const double StallStart = 25 * Math.PI / 180, StallEnd = 50 * Math.PI / 180;
        const double PlateDrag = 1.15, PlateMoment = 0.08;

        /// <summary>Lift, drag and pitching moment coefficients at an angle of attack in radians (-90 to 90 degrees).</summary>
        public void Coefficients(double alpha, out double cl, out double cd, out double cm)
        {
            // The attached curves are held at their edge values through the blend.
            double a = Math.Max(-StallEnd, Math.Min(StallEnd, alpha));
            double a0 = -Lift0 / LiftSlope;
            cl = Lift0 + LiftSlope * a;
            cd = Drag0 + DragSlope * (a - a0) * (a - a0);
            cm = Moment0 + MomentSlope * a + MomentCubic * a * a * a;
            double t = (Math.Abs(alpha) - StallStart) / (StallEnd - StallStart);
            if (t <= 0) return;
            if (t > 1) t = 1;
            t = t * t * (3 - 2 * t);
            double s = Math.Sin(alpha), c = Math.Cos(alpha);
            cl += (PlateDrag * s * c * 1.2 - cl) * t;
            cd += (Drag0 + (PlateDrag - Drag0) * s * s - cd) * t;
            cm += (PlateMoment * 2 * s * c - cm) * t;
        }

        /// <summary>A disc from its size, weight and rim (share of the mass far out: 0.5 = flat plate, 1 = hoop).</summary>
        static DiscAero Make(double grams, double cm, double rim, double lift0, double liftSlope, double drag0, double dragSlope, double moment0, double momentSlope, double momentCubic)
        {
            double m = grams / 1000, r = cm / 200, spin = rim * m * r * r;
            return new DiscAero
            {
                Mass = m, Diameter = cm / 100, SpinInertia = spin, TiltInertia = 0.52 * spin,
                Lift0 = lift0, LiftSlope = liftSlope, Drag0 = drag0, DragSlope = dragSlope,
                Moment0 = moment0, MomentSlope = momentSlope, MomentCubic = momentCubic,
            };
        }

        // The four discs of the starter bag. Tuned with flat throws (no hyzer, 9 degrees up, nose 2 down) at
        // 18, 22, 24 and 26 m/s, and again 12 percent faster (the putter at 25 m/s), spinning 40 rpm for every m/s.
        //                                         grams  cm    rim    lift       drag        pitching moment
        public static DiscAero Putter() =>         Make(173, 21.2, 0.60,  0.151, 2.3, 0.0645, 2.1, -0.0037, 0.110, 0.68);
        public static DiscAero Midrange() =>       Make(177, 21.7, 0.626, 0.155, 2.3, 0.062, 2.0, -0.0069, 0.244, 0.90);
        public static DiscAero FairwayDriver() =>  Make(174, 21.2, 0.66,  0.194, 2.2, 0.051, 1.9, -0.0003, 0.259, 0.74);
        public static DiscAero DistanceDriver() => Make(171, 21.1, 0.70,  0.193, 2.1, 0.040, 1.8, 0.0028, 0.220, 0.00);
    }
}
