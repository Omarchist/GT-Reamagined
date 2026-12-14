using UnityEngine;

namespace GTR.Audio
{
    /// <summary>Menu blips and the rain loop, synthesized.</summary>
    public static class MenuSounds
    {
        /// <summary>Clips in <see cref="UiSound"/> order.</summary>
        public static AudioClip[] Make() => new[]
        {
            Synth.Clip("UI move", Blip(new[] { 1320f }, 0.045f, 0.35f)),
            Synth.Clip("UI change", Blip(new[] { 990f, 1320f }, 0.04f, 0.4f)),
            Synth.Clip("UI confirm", Blip(new[] { 880f, 1320f, 1760f }, 0.055f, 0.5f)),
            Synth.Clip("UI back", Blip(new[] { 1175f, 784f }, 0.06f, 0.45f)),
        };

        /// <summary>Square-ish beeps, one per note, like an old console menu.</summary>
        private static float[] Blip(float[] notes, float noteSeconds, float level)
        {
            int per = Mathf.RoundToInt(noteSeconds * Synth.Rate);
            var data = new float[per * notes.Length];
            var lp = Synth.Biquad.LowPass(5000f);
            for (int k = 0; k < notes.Length; k++)
            {
                float phase = 0f;
                for (int i = 0; i < per; i++)
                {
                    phase += notes[k] / Synth.Rate;
                    float t = i / (float)per;
                    float env = Mathf.Min(1f, t * 30f) * (1f - t);
                    float sq = Mathf.Sin(2f * Mathf.PI * phase) + 0.3f * Mathf.Sin(6f * Mathf.PI * phase);
                    data[k * per + i] = lp.Process(sq) * env * level;
                }
            }
            Synth.Fade(data, 0.001f, 0.005f);
            return data;
        }

        public static float[] RainLoop()
        {
            int n = 2 * Synth.Rate;
            var ex = new float[n];
            var noise = new Synth.Noise(77);
            for (int i = 0; i < n; i++)
            {
                float x = noise.Next() * 0.5f;
                // Individual drops: short ticks at random.
                if (noise.Next01() < 0.004f) x += noise.Next() * 3f;
                ex[i] = x;
            }
            var hp = Synth.Biquad.HighPass(400f);
            var lp = Synth.Biquad.LowPass(5200f);
            var bp = Synth.Biquad.BandPass(2400f, 1.2f);
            float[] loop = Synth.Loop(ex, x =>
            {
                float y = hp.Process(x);
                return lp.Process(y) * 0.7f + bp.Process(y) * 0.6f;
            });
            Synth.RemoveDc(loop);
            Synth.Normalize(loop, 0.6f);
            return loop;
        }
    }
}
