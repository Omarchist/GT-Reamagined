using System.Collections.Generic;
using GTR.Vehicles;
using UnityEngine;

namespace GTR.Audio
{
    /// <summary>
    /// Engine sounds, synthesized from the car's cylinder count and layout. Each engine gets
    /// three short seamless loops, made at a fixed rpm and pitched to the live rpm by CarAudio
    /// (like the sampled engines of late-90s racers):
    ///   Low  on throttle at <see cref="LowRpm"/>, High on throttle at <see cref="HighRpm"/>,
    ///   Off  lifted (overrun) at <see cref="OffRpm"/>.
    /// The firing pattern makes the character: an even inline four buzzes, a cross-plane V8
    /// burbles (uneven pulses from its two banks), a flat four drums (unequal headers),
    /// a V12 howls (twelve even pulses per cycle).
    /// </summary>
    public static class EngineSound
    {
        public const float LowRpm = 2000f, HighRpm = 5500f, OffRpm = 3500f;

        public sealed class Set
        {
            public AudioClip Low, High, Off;
        }

        private struct Voice
        {
            public float[] Angles, Amps;   // firing events in one 720° cycle
            public float Jitter;           // random timing error, degrees
            public float Irregular;        // random pulse strength
            public float F1, F2, F3;       // exhaust, second, intake/mechanical resonances (Hz)
            public float A0, A1, A2, A3;   // mix of direct thump and the three resonances
            public float Bright;           // final low-pass on throttle
            public float Pops;             // chance per event of an overrun pop
        }

        private static readonly Dictionary<string, Set> Cache = new Dictionary<string, Set>();

        public static string KeyOf(CarSpec spec) =>
            $"{Mathf.Clamp(spec.cylinders, 1, 16)}{spec.engineLayout}{(spec.turbo ? "T" : "")}{Mathf.RoundToInt(spec.peakPowerPS / 100f)}";

        /// <summary>The engine loops for a car (made once per engine type and shared).</summary>
        public static Set For(CarSpec spec)
        {
            string key = KeyOf(spec);
            if (Cache.TryGetValue(key, out Set set)) return set;
            Voice v = VoiceFor(spec);
            int seed = key.GetHashCode();
            set = new Set
            {
                Low = Synth.Clip($"Engine {key} low", Render(v, LowRpm, true, seed)),
                High = Synth.Clip($"Engine {key} high", Render(v, HighRpm, true, seed + 1)),
                Off = Synth.Clip($"Engine {key} off", Render(v, OffRpm, false, seed + 2)),
            };
            Cache[key] = set;
            return set;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Cache.Clear();

        private static Voice VoiceFor(CarSpec spec)
        {
            int cyl = Mathf.Clamp(spec.cylinders, 1, 16);
            var v = new Voice
            {
                Angles = new float[cyl], Amps = new float[cyl],
                Jitter = 2f, Irregular = 0.06f,
                F1 = 170f, F2 = 450f, F3 = 1400f,
                A0 = 0.6f, A1 = 1.0f, A2 = 0.45f, A3 = 0.12f,
                Bright = 3200f, Pops = 0.0f,
            };
            for (int i = 0; i < cyl; i++)
            {
                v.Angles[i] = i * 720f / cyl;
                v.Amps[i] = 1f;
            }

            switch (spec.engineLayout)
            {
                case EngineLayout.V when cyl == 8:
                    // Cross-plane V8: even crank spacing, but each bank's exhaust pulses arrive unevenly.
                    float[] pattern = { 1.0f, 0.62f, 0.86f, 0.70f, 0.96f, 0.58f, 0.90f, 0.72f };
                    for (int i = 0; i < cyl; i++) v.Amps[i] = pattern[i];
                    v.Jitter = 7f; v.Irregular = 0.10f;
                    v.F1 = 105f; v.F2 = 300f; v.F3 = 900f;
                    v.A0 = 0.9f; v.A1 = 1.0f; v.A2 = 0.35f; v.A3 = 0.06f;
                    v.Bright = 2400f; v.Pops = 0.05f;
                    break;
                case EngineLayout.V:
                    // V10/V12 and V6: many even pulses, bright and smooth.
                    v.F1 = cyl >= 10 ? 220f : 160f; v.F2 = cyl >= 10 ? 640f : 440f; v.F3 = 1900f;
                    v.A0 = 0.35f; v.A1 = 0.9f; v.A2 = 0.7f; v.A3 = 0.22f;
                    v.Jitter = 1.5f; v.Irregular = 0.04f; v.Bright = 4200f; v.Pops = 0.01f;
                    break;
                case EngineLayout.Flat:
                    // Unequal-length headers: pulses bunch in pairs and alternate in strength.
                    for (int i = 0; i < cyl; i++)
                    {
                        v.Angles[i] += (i % 2 == 1) ? 22f : 0f;
                        v.Amps[i] = (i % 2 == 1) ? 0.68f : 1f;
                    }
                    v.F1 = 135f; v.F2 = 360f; v.F3 = 1100f;
                    v.A0 = 0.8f; v.A1 = 1.0f; v.A2 = 0.4f; v.A3 = 0.08f;
                    v.Jitter = 4f; v.Irregular = 0.08f; v.Bright = 2600f; v.Pops = 0.03f;
                    break;
                default:
                    if (cyl >= 6)
                    {
                        // Straight six: smooth, silky, a little nasal.
                        v.F1 = 150f; v.F2 = 520f; v.F3 = 1600f;
                        v.A0 = 0.45f; v.A1 = 0.9f; v.A2 = 0.6f; v.A3 = 0.16f;
                        v.Jitter = 1.5f; v.Irregular = 0.04f; v.Bright = 3600f;
                    }
                    else if (cyl <= 3)
                    {
                        v.F1 = 150f; v.F2 = 420f; v.Jitter = 4f; v.Irregular = 0.1f; v.Bright = 2600f;
                    }
                    break;
            }

            if (spec.turbo)
            {
                // A turbo muffles the exhaust a little.
                v.Bright *= 0.8f; v.A2 *= 0.85f; v.Pops += 0.02f;
            }
            // Big power: a little more bark.
            float power = Mathf.InverseLerp(80f, 600f, spec.peakPowerPS);
            v.Bright *= Mathf.Lerp(0.85f, 1.15f, power);
            v.A1 *= Mathf.Lerp(0.9f, 1.1f, power);
            return v;
        }

        /// <summary>One loop (about half a second) of the engine at a fixed rpm.</summary>
        private static float[] Render(Voice v, float rpm, bool onThrottle, int seed)
        {
            float cycleSeconds = 120f / rpm;
            int cycles = Mathf.Max(4, Mathf.RoundToInt(0.5f / cycleSeconds));
            int n = Mathf.RoundToInt(cycles * cycleSeconds * Synth.Rate);
            float perCycle = n / (float)cycles;
            var excitation = new float[n];
            var noise = new Synth.Noise(seed);

            int pulseWidth = Mathf.Max(3, Mathf.RoundToInt(0.0007f * Synth.Rate));
            float breath = onThrottle ? 0.4f : 0.16f;
            for (int c = 0; c < cycles; c++)
            {
                for (int e = 0; e < v.Angles.Length; e++)
                {
                    float angle = v.Angles[e] + noise.Next() * v.Jitter;
                    float amp = v.Amps[e] * (1f + noise.Next() * v.Irregular);
                    if (!onThrottle)
                    {
                        // Overrun: weak, ragged pulses with the odd pop.
                        amp *= 0.35f + 0.25f * noise.Next01();
                        if (noise.Next01() < v.Pops) amp += 1.4f + noise.Next01();
                    }
                    float start = (c + angle / 720f) * perCycle;
                    int s0 = Mathf.FloorToInt(start);
                    for (int k = 0; k < pulseWidth * 4; k++)
                    {
                        int idx = ((s0 + k) % n + n) % n;
                        float t = k / (float)pulseWidth;
                        // Sharp pressure pulse followed by a small rarefaction, plus a puff of gas noise.
                        float shape = t < 1f ? Mathf.Sin(Mathf.PI * t) : -0.18f * Mathf.Exp(-(t - 1f) * 1.2f);
                        float gas = noise.Next() * breath * Mathf.Exp(-t * 0.6f);
                        excitation[idx] += amp * shape + gas * amp;
                    }
                }
            }

            var lp0 = Synth.Biquad.LowPass(v.F1 * 1.4f, 0.7f);
            var bp1 = Synth.Biquad.BandPass(v.F1, 2.2f);
            var bp2 = Synth.Biquad.BandPass(v.F2, 2.8f);
            var bp3 = Synth.Biquad.BandPass(v.F3, 1.6f);
            var rasp = Synth.Biquad.BandPass(v.F3 * 1.9f, 1.1f);
            var tone = Synth.Biquad.LowPass(onThrottle ? v.Bright : v.Bright * 0.55f, 0.8f);
            float a0 = v.A0, a1 = v.A1, a2 = onThrottle ? v.A2 : v.A2 * 0.6f, a3 = onThrottle ? v.A3 : v.A3 * 0.3f;
            float drive = onThrottle ? 2.2f : 1.4f;
            float[] loop = Synth.Loop(excitation, x =>
            {
                float y = lp0.Process(x) * a0 + bp1.Process(x) * a1 * 2.5f + bp2.Process(x) * a2 * 2.5f + bp3.Process(x) * a3 * 9f + rasp.Process(x) * a3 * 5f;
                return tone.Process(Synth.Drive(y * 0.6f, drive));
            });
            Synth.RemoveDc(loop);
            Synth.Normalize(loop, onThrottle ? 0.9f : 0.7f);
            return loop;
        }

        // ------------------------------------------------------------ other car sounds

        private static AudioClip _turbo, _blowOff, _squeal, _rumble, _wind, _scrape, _shift;
        private static AudioClip[] _impacts;

        /// <summary>Turbo whistle, pitched by boost.</summary>
        public static AudioClip Turbo => _turbo != null ? _turbo : (_turbo = Synth.Clip("Turbo", TurboLoop()));
        /// <summary>Blow-off valve "pssh" when lifting on boost.</summary>
        public static AudioClip BlowOff => _blowOff != null ? _blowOff : (_blowOff = Synth.Clip("Blow off", BlowOffShot()));
        /// <summary>Tyre squeal loop.</summary>
        public static AudioClip Squeal => _squeal != null ? _squeal : (_squeal = Synth.Clip("Tyre squeal", SquealLoop()));
        /// <summary>Tyres on grass/gravel.</summary>
        public static AudioClip Rumble => _rumble != null ? _rumble : (_rumble = Synth.Clip("Off-road rumble", NoiseLoop(1.0f, 120f, 900f, 3)));
        /// <summary>Wind past the car.</summary>
        public static AudioClip Wind => _wind != null ? _wind : (_wind = Synth.Clip("Wind", NoiseLoop(1.5f, 180f, 1400f, 5)));
        /// <summary>Metal scraping along a barrier or another car.</summary>
        public static AudioClip Scrape => _scrape != null ? _scrape : (_scrape = Synth.Clip("Scrape", ScrapeLoop()));
        /// <summary>Gearbox clunk.</summary>
        public static AudioClip Shift => _shift != null ? _shift : (_shift = Synth.Clip("Shift", ShiftShot()));

        public static AudioClip Impact(int i)
        {
            if (_impacts == null)
            {
                _impacts = new AudioClip[3];
                for (int k = 0; k < 3; k++) _impacts[k] = Synth.Clip($"Impact {k}", ImpactShot(40 + k));
            }
            return _impacts[Mathf.Abs(i) % _impacts.Length];
        }

        private static float[] TurboLoop()
        {
            int n = Synth.Rate; // 1 s
            var data = new float[n];
            var noise = new Synth.Noise(11);
            var bp = Synth.Biquad.BandPass(2600f, 6f);
            // Whole number of cycles per loop so the tones loop cleanly.
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Synth.Rate;
                data[i] = 0.55f * Mathf.Sin(2f * Mathf.PI * 1300f * t) + 0.2f * Mathf.Sin(2f * Mathf.PI * 2600f * t)
                          + 0.5f * noise.Next();
            }
            float[] loop = Synth.Loop(data, x => bp.Process(x) * 0.5f + x * 0.35f);
            Synth.RemoveDc(loop);
            Synth.Normalize(loop, 0.6f);
            return loop;
        }

        private static float[] BlowOffShot()
        {
            int n = Mathf.RoundToInt(0.45f * Synth.Rate);
            var data = new float[n];
            var noise = new Synth.Noise(12);
            var hp = Synth.Biquad.HighPass(1500f);
            var bp = Synth.Biquad.BandPass(3200f, 1.2f);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float env = Mathf.Min(1f, t * 40f) * Mathf.Pow(1f - t, 1.8f);
                float x = noise.Next() * env;
                data[i] = hp.Process(x) * 0.6f + bp.Process(x) * 1.2f;
            }
            Synth.Normalize(data, 0.8f);
            return data;
        }

        private static float[] SquealLoop()
        {
            int n = Synth.Rate; // 1 s
            var ex = new float[n];
            var noise = new Synth.Noise(13);
            float p1 = 0f, p2 = 0f, p3 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                // Slow wobble with whole cycles per loop.
                float wob = Mathf.Sin(2f * Mathf.PI * 3f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 7f * t) * 0.3f;
                p1 += (820f + 60f * wob) / Synth.Rate;
                p2 += (1240f + 90f * wob) / Synth.Rate;
                p3 += (1630f - 70f * wob) / Synth.Rate;
                ex[i] = 0.5f * Mathf.Sin(2f * Mathf.PI * p1) + 0.3f * Mathf.Sin(2f * Mathf.PI * p2)
                        + 0.15f * Mathf.Sin(2f * Mathf.PI * p3) + 0.35f * noise.Next();
            }
            // Whole cycles of every tone and wobble per second, so the phases close on the seam.
            var bp = Synth.Biquad.BandPass(1100f, 0.9f);
            float[] loop = Synth.Loop(ex, x => bp.Process(x) * 0.8f + x * 0.4f);
            Synth.RemoveDc(loop);
            Synth.Normalize(loop, 0.7f);
            return loop;
        }

        private static float[] NoiseLoop(float seconds, float low, float high, int seed)
        {
            int n = Mathf.RoundToInt(seconds * Synth.Rate);
            var ex = new float[n];
            var noise = new Synth.Noise(seed);
            for (int i = 0; i < n; i++) ex[i] = noise.Next();
            var hp = Synth.Biquad.HighPass(low);
            var lp = Synth.Biquad.LowPass(high);
            var lp2 = Synth.Biquad.LowPass(high);
            float[] loop = Synth.Loop(ex, x => lp2.Process(lp.Process(hp.Process(x))));
            Synth.RemoveDc(loop);
            Synth.Normalize(loop, 0.7f);
            return loop;
        }

        private static float[] ScrapeLoop()
        {
            int n = Synth.Rate;
            var ex = new float[n];
            var noise = new Synth.Noise(14);
            for (int i = 0; i < n; i++)
            {
                // Crackly grinding: noise bursts with random density.
                float g = noise.Next01() < 0.08f ? noise.Next() * 2f : noise.Next() * 0.3f;
                ex[i] = g;
            }
            var bp1 = Synth.Biquad.BandPass(1800f, 2.5f);
            var bp2 = Synth.Biquad.BandPass(3700f, 3f);
            var bp3 = Synth.Biquad.BandPass(420f, 1.5f);
            float[] loop = Synth.Loop(ex, x => bp1.Process(x) + 0.6f * bp2.Process(x) + 0.5f * bp3.Process(x));
            Synth.RemoveDc(loop);
            Synth.Normalize(loop, 0.6f);
            return loop;
        }

        private static float[] ImpactShot(int seed)
        {
            int n = Mathf.RoundToInt(0.5f * Synth.Rate);
            var data = new float[n];
            var noise = new Synth.Noise(seed);
            var lp = Synth.Biquad.LowPass(900f);
            var bp = Synth.Biquad.BandPass(260f + seed * 7f, 3f);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Synth.Rate;
                float env = Mathf.Exp(-t * 14f);
                float body = Mathf.Sin(2f * Mathf.PI * (70f + 30f * Mathf.Exp(-t * 30f)) * t) * Mathf.Exp(-t * 18f);
                float x = noise.Next() * env;
                data[i] = 1.2f * body + lp.Process(x) * 1.4f + bp.Process(x) * 2f + 0.3f * x * Mathf.Exp(-t * 60f);
            }
            Synth.Fade(data, 0.001f, 0.05f);
            Synth.Normalize(data, 0.9f);
            return data;
        }

        private static float[] ShiftShot()
        {
            int n = Mathf.RoundToInt(0.12f * Synth.Rate);
            var data = new float[n];
            var noise = new Synth.Noise(15);
            var bp = Synth.Biquad.BandPass(1400f, 4f);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Synth.Rate;
                float env = Mathf.Exp(-t * 60f);
                data[i] = (bp.Process(noise.Next()) * 2f + Mathf.Sin(2f * Mathf.PI * 180f * t) * 0.6f) * env;
            }
            Synth.Fade(data, 0.0005f, 0.02f);
            Synth.Normalize(data, 0.6f);
            return data;
        }
    }
}
