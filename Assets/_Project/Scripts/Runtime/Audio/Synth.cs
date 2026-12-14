using System;
using UnityEngine;

namespace GTR.Audio
{
    /// <summary>
    /// Small sound-synthesis helpers. Every sound in the game is made here in code at load time,
    /// so there are no recorded samples to license and the look stays "made by us".
    /// </summary>
    public static class Synth
    {
        /// <summary>Sample rate of every generated clip. Low on purpose: it is part of the retro sound.</summary>
        public const int Rate = 22050;

        /// <summary>A deterministic random source (xorshift) so a sound is the same every run.</summary>
        public struct Noise
        {
            private uint _state;

            public Noise(int seed) { _state = (uint)seed * 2654435761u + 0x9E3779B9u; if (_state == 0) _state = 1; }

            /// <summary>-1..1</summary>
            public float Next()
            {
                _state ^= _state << 13;
                _state ^= _state >> 17;
                _state ^= _state << 5;
                return (_state & 0xFFFFFF) / 8388608f - 1f;
            }

            /// <summary>0..1</summary>
            public float Next01() => 0.5f * (Next() + 1f);
        }

        /// <summary>Two-pole resonant filter (RBJ cookbook biquad).</summary>
        public struct Biquad
        {
            private float _b0, _b1, _b2, _a1, _a2, _x1, _x2, _y1, _y2;

            public static Biquad BandPass(float freq, float q) => Make(freq, q, 0);
            public static Biquad LowPass(float freq, float q = 0.707f) => Make(freq, q, 1);
            public static Biquad HighPass(float freq, float q = 0.707f) => Make(freq, q, 2);

            private static Biquad Make(float freq, float q, int kind)
            {
                float w = 2f * Mathf.PI * Mathf.Clamp(freq, 10f, Rate * 0.45f) / Rate;
                float cos = Mathf.Cos(w), alpha = Mathf.Sin(w) / (2f * Mathf.Max(0.05f, q));
                float b0, b1, b2;
                switch (kind)
                {
                    case 0: b0 = alpha; b1 = 0f; b2 = -alpha; break;
                    case 1: b0 = (1f - cos) * 0.5f; b1 = 1f - cos; b2 = b0; break;
                    default: b0 = (1f + cos) * 0.5f; b1 = -(1f + cos); b2 = b0; break;
                }
                float a0 = 1f + alpha;
                return new Biquad
                {
                    _b0 = b0 / a0, _b1 = b1 / a0, _b2 = b2 / a0,
                    _a1 = -2f * cos / a0, _a2 = (1f - alpha) / a0,
                };
            }

            /// <summary>Takes over another filter's memory (for sweeping a filter's frequency).</summary>
            public void CopyStateFrom(Biquad other)
            {
                _x1 = other._x1; _x2 = other._x2; _y1 = other._y1; _y2 = other._y2;
            }

            public float Process(float x)
            {
                float y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
                _x2 = _x1; _x1 = x;
                _y2 = _y1; _y1 = y;
                return y;
            }
        }

        /// <summary>One-pole low-pass, cheap smoothing.</summary>
        public struct OnePole
        {
            private float _k, _y;
            public OnePole(float freq) { _k = 1f - Mathf.Exp(-2f * Mathf.PI * freq / Rate); _y = 0f; }
            public float Process(float x) => _y += _k * (x - _y);
        }

        public static void Normalize(float[] data, float peak = 0.9f)
        {
            float max = 1e-6f;
            for (int i = 0; i < data.Length; i++) max = Mathf.Max(max, Mathf.Abs(data[i]));
            float k = peak / max;
            for (int i = 0; i < data.Length; i++) data[i] *= k;
        }

        /// <summary>Removes any DC offset (keeps loops from clicking).</summary>
        public static void RemoveDc(float[] data)
        {
            double sum = 0;
            for (int i = 0; i < data.Length; i++) sum += data[i];
            float mean = (float)(sum / Math.Max(1, data.Length));
            for (int i = 0; i < data.Length; i++) data[i] -= mean;
        }

        /// <summary>Short fades at both ends (one-shots).</summary>
        public static void Fade(float[] data, float inSeconds, float outSeconds)
        {
            int a = Mathf.Min(data.Length, Mathf.RoundToInt(inSeconds * Rate));
            int b = Mathf.Min(data.Length, Mathf.RoundToInt(outSeconds * Rate));
            for (int i = 0; i < a; i++) data[i] *= i / (float)a;
            for (int i = 0; i < b; i++) data[data.Length - 1 - i] *= i / (float)b;
        }

        /// <summary>
        /// Makes a seamless loop: the excitation (one loop long) runs through the filter twice and
        /// the second pass is kept, so the filter's state at the end matches its start.
        /// </summary>
        public static float[] Loop(float[] excitation, Func<float, float> filter)
        {
            int n = excitation.Length;
            var loop = new float[n];
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < n; i++)
                {
                    float y = filter(excitation[i]);
                    if (pass == 1) loop[i] = y;
                }
            return loop;
        }

        public static AudioClip Clip(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, Mathf.Max(1, data.Length), 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Soft saturation.</summary>
        public static float Drive(float x, float amount) => (float)Math.Tanh(x * amount) / (float)Math.Tanh(amount);
    }
}
