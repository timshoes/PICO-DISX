using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>
    /// Nature sounds made in code, like the landscape: no recorded files. Loops crossfade their
    /// ends so they repeat without a click. All clips are mono; position comes from the AudioSource.
    /// </summary>
    public static class AudioSynth
    {
        public const int Rate = 22050;

        static float[] Noise(int n, System.Random r)
        {
            var s = new float[n];
            for (int i = 0; i < n; i++) s[i] = (float)r.NextDouble() * 2f - 1f;
            return s;
        }

        static void LowPass(float[] s, float cutoffHz)
        {
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * cutoffHz / Rate), y = 0f;
            for (int i = 0; i < s.Length; i++) { y += a * (s[i] - y); s[i] = y; }
        }

        static void HighPass(float[] s, float cutoffHz)
        {
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * cutoffHz / Rate), y = 0f;
            for (int i = 0; i < s.Length; i++) { y += a * (s[i] - y); s[i] -= y; }
        }

        static void Normalize(float[] s, float peak)
        {
            float m = 1e-6f;
            foreach (var v in s) m = Mathf.Max(m, Mathf.Abs(v));
            for (int i = 0; i < s.Length; i++) s[i] *= peak / m;
        }

        /// <summary>Makes the clip loop seamlessly by folding its last second over its start.</summary>
        static float[] Loopable(float[] s, int fade)
        {
            int n = s.Length - fade;
            var o = new float[n];
            for (int i = 0; i < n; i++) o[i] = s[i];
            for (int i = 0; i < fade; i++)
            {
                float t = i / (float)fade;
                o[i] = s[i] * Mathf.Sqrt(t) + s[n + i] * Mathf.Sqrt(1f - t);
            }
            return o;
        }

        static AudioClip Make(string name, float[] s)
        {
            var c = AudioClip.Create(name, s.Length, 1, Rate, false);
            c.SetData(s, 0);
            return c;
        }

        /// <summary>A waterfall: a deep, steady roar with a hiss of spray on top.</summary>
        public static AudioClip Waterfall(int seed)
        {
            var r = new System.Random(seed);
            int n = Rate * 7;
            var lo = Noise(n, r); LowPass(lo, 350f); LowPass(lo, 500f);
            var hi = Noise(n, r); HighPass(hi, 1800f); LowPass(hi, 6000f);
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float surge = 0.85f + 0.15f * Mathf.Sin(t * 1.3f + 0.7f) * Mathf.Sin(t * 0.37f);
                s[i] = (lo[i] * 2.2f + hi[i] * 0.35f) * surge;
            }
            Normalize(s, 0.8f);
            return Make("Waterfall", Loopable(s, Rate));
        }

        /// <summary>A river: a soft rush with bubbling and gurgles that come and go.</summary>
        public static AudioClip River(int seed)
        {
            var r = new System.Random(seed);
            int n = Rate * 9;
            var bed = Noise(n, r); HighPass(bed, 200f); LowPass(bed, 2500f);
            var s = new float[n];
            for (int i = 0; i < n; i++) s[i] = bed[i] * 0.35f;
            // Bubbles: short rising sine blips.
            int bubbles = 140;
            for (int b = 0; b < bubbles; b++)
            {
                int at = r.Next(n - Rate / 8);
                float f0 = 300f + (float)r.NextDouble() * 900f, len = 0.02f + (float)r.NextDouble() * 0.06f, amp = 0.15f + (float)r.NextDouble() * 0.35f;
                int m = (int)(len * Rate);
                float ph = 0f;
                for (int i = 0; i < m; i++)
                {
                    float t = i / (float)m;
                    ph += 2f * Mathf.PI * f0 * (1f + t * 0.8f) / Rate;
                    s[at + i] += Mathf.Sin(ph) * amp * Mathf.Sin(t * Mathf.PI) * (1f - t);
                }
            }
            Normalize(s, 0.7f);
            return Make("River", Loopable(s, Rate));
        }

        /// <summary>Wind in the trees: rustle that swells in slow gusts.</summary>
        public static AudioClip Wind(int seed)
        {
            var r = new System.Random(seed);
            int n = Rate * 12;
            var leaves = Noise(n, r); HighPass(leaves, 600f); LowPass(leaves, 4500f);
            var air = Noise(n, r); LowPass(air, 180f); LowPass(air, 250f);
            var s = new float[n];
            float g1 = (float)r.NextDouble() * 6f, g2 = (float)r.NextDouble() * 6f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float gust = Mathf.Clamp01(0.35f + 0.4f * Mathf.Sin(t * 0.52f + g1) + 0.25f * Mathf.Sin(t * 1.31f + g2));
                s[i] = leaves[i] * (0.15f + 0.6f * gust * gust) + air[i] * 3f * (0.4f + 0.6f * gust);
            }
            Normalize(s, 0.6f);
            return Make("Wind", Loopable(s, Rate * 2));
        }

        /// <summary>A short bird call: a few whistled notes that sweep, from one of several voices.</summary>
        public static AudioClip Bird(int seed)
        {
            var r = new System.Random(seed);
            int voice = seed % 3;
            int notes = 2 + r.Next(4);
            float gap = 0.05f + (float)r.NextDouble() * 0.08f;
            float noteLen = voice == 0 ? 0.09f : voice == 1 ? 0.16f : 0.06f;
            int n = (int)(Rate * (notes * (noteLen + gap) + 0.1f));
            var s = new float[n];
            float baseF = voice == 0 ? 3200f : voice == 1 ? 2300f : 4200f;
            int at = 0;
            for (int k = 0; k < notes; k++)
            {
                float f0 = baseF * (0.85f + 0.3f * (float)r.NextDouble());
                float sweep = voice == 1 ? -0.35f : 0.5f * ((float)r.NextDouble() - 0.3f);
                int m = (int)(noteLen * Rate);
                float ph = 0f;
                for (int i = 0; i < m && at + i < n; i++)
                {
                    float t = i / (float)m;
                    float f = f0 * (1f + sweep * t) * (1f + 0.03f * Mathf.Sin(t * 60f));
                    ph += 2f * Mathf.PI * f / Rate;
                    float env = Mathf.Sin(t * Mathf.PI); env *= env;
                    s[at + i] += (Mathf.Sin(ph) + 0.18f * Mathf.Sin(ph * 2f)) * env;
                }
                at += (int)((noteLen + gap) * Rate);
            }
            Normalize(s, 0.5f);
            return Make("Bird " + seed, s);
        }

        /// <summary>The disc cutting through air: a soft looped whoosh; pitch and volume follow its speed.</summary>
        public static AudioClip Whoosh(int seed)
        {
            var r = new System.Random(seed);
            int n = Rate * 3;
            var s = Noise(n, r); HighPass(s, 400f); LowPass(s, 2200f); LowPass(s, 3000f);
            for (int i = 0; i < n; i++) s[i] *= 0.8f + 0.2f * Mathf.Sin(i / (float)Rate * 37f); // the spin
            Normalize(s, 0.6f);
            return Make("Whoosh", Loopable(s, Rate / 2));
        }

        /// <summary>
        /// A celebration: a rising run of bell tones (bigger scores, more notes and a brighter top),
        /// with a soft shimmer underneath. level 2 birdie or better, 1 par, 0 over par.
        /// </summary>
        public static AudioClip Celebration(int level, bool eagle)
        {
            float[] scale = { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f, 1568f };
            int notes = level == 2 ? (eagle ? 6 : 5) : level == 1 ? 3 : 2;
            float gap = level == 2 ? 0.11f : 0.14f;
            int n = (int)(Rate * (notes * gap + 1.6f));
            var s = new float[n];
            for (int k = 0; k < notes; k++)
            {
                int at = (int)(k * gap * Rate);
                float f = scale[k];
                for (int i = at; i < n; i++)
                {
                    float t = (i - at) / (float)Rate;
                    float e = Mathf.Exp(-3.2f * t) * (k == notes - 1 ? 1f : 0.7f);
                    if (e < 0.002f) break;
                    s[i] += e * (Mathf.Sin(2f * Mathf.PI * f * t) + 0.35f * Mathf.Sin(2f * Mathf.PI * f * 2.76f * t) * Mathf.Exp(-6f * t));
                }
            }
            if (level == 2)
            {
                var r = new System.Random(7);
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate;
                    s[i] += ((float)r.NextDouble() * 2f - 1f) * 0.05f * Mathf.Exp(-1.5f * t) * Mathf.Sin(2f * Mathf.PI * 9f * t) ;
                }
            }
            Normalize(s, 0.75f);
            return Make("Celebration", s);
        }

        /// <summary>Basket chains: many small metal strikes with bright, inharmonic rings that fade.</summary>
        public static AudioClip Chains(int seed)
        {
            var r = new System.Random(seed);
            int n = (int)(Rate * 1.6f);
            var s = new float[n];
            float[] partials = { 1f, 2.76f, 5.40f, 8.93f };
            int strikes = 26;
            for (int k = 0; k < strikes; k++)
            {
                float when = Mathf.Pow((float)r.NextDouble(), 2.2f) * 0.7f;
                int at = (int)(when * Rate);
                float f0 = 900f + (float)r.NextDouble() * 1600f;
                float amp = (1f - when) * (0.4f + 0.6f * (float)r.NextDouble());
                float decay = 6f + (float)r.NextDouble() * 6f;
                for (int i = at; i < n; i++)
                {
                    float t = (i - at) / (float)Rate;
                    float e = Mathf.Exp(-decay * t) * amp;
                    if (e < 0.002f) break;
                    float v = 0f;
                    for (int p = 0; p < partials.Length; p++) v += Mathf.Sin(2f * Mathf.PI * f0 * partials[p] * t) / (p + 1);
                    s[i] += v * e;
                }
            }
            // A dull thud of the disc landing in the tray.
            for (int i = 0; i < Rate / 6 && i < n; i++)
            {
                float t = i / (float)Rate;
                s[i] += Mathf.Sin(2f * Mathf.PI * 140f * t) * Mathf.Exp(-30f * t) * 0.8f;
            }
            Normalize(s, 0.8f);
            return Make("Chains", s);
        }
    }
}
