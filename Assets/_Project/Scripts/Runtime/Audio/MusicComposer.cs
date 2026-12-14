using System;
using UnityEngine;

namespace GTR.Audio
{
    /// <summary>
    /// The soundtrack: five original songs written as data (key, tempo, chords, groove) and
    /// played by a small synthesizer (drums, bass, chords, arpeggio, lead) into seamless loops.
    /// Melodies are built from a two-bar motif per song that is repeated, moved to fit each chord
    /// and varied, so they hum like a tune rather than wander. Runs on a worker thread.
    /// </summary>
    public static class MusicComposer
    {
        public const int MenuSong = 0;
        public const int SongCount = 5;

        private enum Lead { Square, Saw, EPiano }

        private sealed class Song
        {
            public string Title;
            public float Bpm;
            public int Key;             // MIDI note of the tonic in the bass octave
            public bool Minor;
            public int[][] Chords;      // per bar: chord tones as semitones above the key
            public int Seed;
            public float Swing;         // 0 = straight 16ths
            public string Kick, Snare, Hat;   // 16-step patterns per bar ('x' hit, 'o' soft)
            public string Bass;         // 16-step pattern: 'r' root, 'o' octave, 'f' fifth, '-' hold, '.' rest
            public Lead LeadSound;
            public float ArpLevel, PadLevel, LeadLevel;
            public int ArpRate = 4;     // arp notes per beat
        }

        // Chord tones (semitones above the key), one chord per bar.
        private static int[] Ch(params int[] tones) => tones;

        private static readonly Song[] Songs =
        {
            new Song
            {
                Title = "Showroom Lounge", Bpm = 96f, Key = 41, Minor = false, Seed = 5, Swing = 0.14f,
                // Imaj7  vi7  ii7  V7
                Chords = new[] { Ch(0, 4, 7, 11), Ch(9, 12, 16, 19), Ch(2, 5, 9, 12), Ch(7, 11, 14, 17) },
                Kick = "x.....x...x.....", Snare = "....x.......x...", Hat = "x.o.x.o.x.o.x.oo",
                Bass = "r--.f.o.r--.f-o.", LeadSound = Lead.EPiano, ArpLevel = 0.0f, PadLevel = 0.55f, LeadLevel = 0.5f,
            },
            new Song
            {
                Title = "Copperleaf Sunrise", Bpm = 138f, Key = 45, Minor = true, Seed = 11,
                // i  VI  III  VII
                Chords = new[] { Ch(0, 3, 7), Ch(-4, 0, 3), Ch(3, 7, 10), Ch(-2, 2, 5) },
                Kick = "x.......x.x.....", Snare = "....x.......x...", Hat = "x.x.x.x.x.x.x.x.",
                Bass = "r.r.r.r.r.r.o.r.", LeadSound = Lead.Square, ArpLevel = 0.25f, PadLevel = 0.35f, LeadLevel = 0.5f,
            },
            new Song
            {
                Title = "Neon Harbour", Bpm = 150f, Key = 40, Minor = true, Seed = 23,
                // i  iv  VII  III
                Chords = new[] { Ch(0, 3, 7), Ch(5, 8, 12), Ch(-2, 2, 5), Ch(3, 7, 10) },
                Kick = "x...x...x...x...", Snare = "....x.......x..o", Hat = "..x...x...x...x.",
                Bass = ".ro.ro.ro.ro.rof", LeadSound = Lead.Saw, ArpLevel = 0.35f, PadLevel = 0.3f, LeadLevel = 0.42f, ArpRate = 4,
            },
            new Song
            {
                Title = "Red Mesa Heat", Bpm = 124f, Key = 38, Minor = true, Seed = 37, Swing = 0.08f,
                // i7  IV7  i7  v7 (dorian funk)
                Chords = new[] { Ch(0, 3, 7, 10), Ch(5, 9, 12, 15), Ch(0, 3, 7, 10), Ch(7, 10, 14, 17) },
                Kick = "x..x..x...x..x..", Snare = "....x..o....x...", Hat = "xoxoxoxoxoxoxoxo",
                Bass = "r.ro..f.r.o.r-f.", LeadSound = Lead.Square, ArpLevel = 0.15f, PadLevel = 0.4f, LeadLevel = 0.48f, ArpRate = 2,
            },
            new Song
            {
                Title = "Night Oval", Bpm = 164f, Key = 36, Minor = true, Seed = 51,
                // i  VII  VI  V
                Chords = new[] { Ch(0, 3, 7), Ch(-2, 2, 5), Ch(-4, 0, 3), Ch(-5, -1, 2) },
                Kick = "x.....x...x.....", Snare = "....x.......x...", Hat = "x.xxx.xxx.xxx.xx",
                Bass = "r.o.r.o.r.o.r.of", LeadSound = Lead.Saw, ArpLevel = 0.3f, PadLevel = 0.32f, LeadLevel = 0.45f, ArpRate = 4,
            },
        };

        public static string Title(int song) => Songs[Mathf.Clamp(song, 0, Songs.Length - 1)].Title;

        /// <summary>A race song (any but the menu one).</summary>
        public static int RaceSong(int roll) => 1 + Mathf.Abs(roll) % (SongCount - 1);

        // ------------------------------------------------------------ arrangement

        private const int BarsPerSection = 8;
        private const int Sections = 4; // intro groove, + chords/arp, + lead, lead variation

        /// <summary>Renders a song to a seamless mono loop at <see cref="Synth.Rate"/>.</summary>
        public static float[] Compose(int index)
        {
            Song song = Songs[Mathf.Clamp(index, 0, Songs.Length - 1)];
            float beat = 60f / song.Bpm;
            float step = beat / 4f;
            int bars = BarsPerSection * Sections;
            int n = Mathf.RoundToInt(bars * 4 * beat * Synth.Rate);
            var mix = new float[n];
            var rnd = new System.Random(song.Seed);
            var noise = new Synth.Noise(song.Seed);

            int[] scale = song.Minor ? new[] { 0, 2, 3, 5, 7, 8, 10 } : new[] { 0, 2, 4, 5, 7, 9, 11 };
            Motif motif = Motif.Make(rnd, scale);
            Motif answer = Motif.Make(rnd, scale);

            for (int bar = 0; bar < bars; bar++)
            {
                int section = bar / BarsPerSection;
                int[] chord = song.Chords[bar % song.Chords.Length];
                float barStart = bar * 4 * beat;
                bool lastBarOfSection = bar % BarsPerSection == BarsPerSection - 1;

                // ---- drums
                for (int s = 0; s < 16; s++)
                {
                    float t = barStart + StepTime(s, step, song.Swing);
                    bool fill = lastBarOfSection && s >= 12 && section < Sections - 1;
                    char k = song.Kick[s], sn = song.Snare[s], h = song.Hat[s];
                    if (section == 0 && bar < 2) { if (k == 'x') Kick(mix, t, 0.8f); continue; }
                    if (k == 'x') Kick(mix, t, 1f);
                    if (fill) Snare(mix, t, 0.55f + 0.1f * (s - 12), ref noise);
                    else if (sn == 'x') Snare(mix, t, 0.85f, ref noise);
                    else if (sn == 'o') Snare(mix, t, 0.35f, ref noise);
                    if (h == 'x') Hat(mix, t, 0.32f, 0.035f, ref noise);
                    else if (h == 'o') Hat(mix, t, 0.18f, 0.03f, ref noise);
                }
                if (bar % BarsPerSection == 0 && bar > 0) Crash(mix, barStart, 0.5f, ref noise);

                // ---- bass
                int root = song.Key + chord[0];
                for (int s = 0; s < 16; s++)
                {
                    char c = song.Bass[s];
                    if (c == '.' || c == '-') continue;
                    int len = 1;
                    while (s + len < 16 && song.Bass[s + len] == '-') len++;
                    int note = c == 'o' ? root + 12 : c == 'f' ? root + 7 : root;
                    float t = barStart + StepTime(s, step, song.Swing);
                    Bass(mix, t, len * step * 0.92f, Midi(note), 0.36f);
                }

                // ---- chords (pad) from section 1
                if (section >= 1 && song.PadLevel > 0f)
                {
                    foreach (int tone in chord)
                        Pad(mix, barStart, 4 * beat, Midi(song.Key + 24 + tone), song.PadLevel * 0.2f, song.LeadSound == Lead.EPiano);
                }

                // ---- arpeggio from section 1
                if (section >= 1 && song.ArpLevel > 0f)
                {
                    int count = 4 * song.ArpRate;
                    float len = beat / song.ArpRate;
                    for (int a = 0; a < count; a++)
                    {
                        int tone = chord[a % chord.Length] + 12 * ((a / chord.Length) % 2);
                        Pluck(mix, barStart + a * len, len * 0.8f, Midi(song.Key + 36 + tone), song.ArpLevel * 0.3f);
                    }
                }

                // ---- lead from section 2: motif on even bars, answer on odd, varied in section 3
                if (section >= 2)
                {
                    Motif m = (bar % 2 == 0) ? motif : answer;
                    bool vary = section == 3;
                    int half = bar % 2;
                    foreach (Motif.Note note in m.Notes)
                    {
                        if (note.Bar != half) continue;
                        int degree = note.Degree + (vary && note.Strong ? 2 : 0);
                        int pitch = SnapToChord(ScaleNote(scale, degree), chord, note.Strong);
                        if (bar == bars - 1 && note.Step >= 8) pitch = 0; // end each lap of the song on the tonic
                        float t = barStart + StepTime(note.Step, step, song.Swing);
                        LeadNote(mix, t, note.Length * step * 0.9f, Midi(song.Key + 36 + pitch), song.LeadLevel * 0.5f, song.LeadSound);
                    }
                }
            }

            for (int i = 0; i < n; i++) mix[i] = Synth.Drive(mix[i] * 0.9f, 1.3f);
            Synth.RemoveDc(mix);
            Synth.Normalize(mix, 0.85f);
            return mix;
        }

        private static float StepTime(int s, float step, float swing) => s * step + ((s & 1) == 1 ? swing * step : 0f);

        private static float Midi(int note) => 440f * Mathf.Pow(2f, (note - 69) / 12f);

        private static int ScaleNote(int[] scale, int degree)
        {
            int octave = Mathf.FloorToInt(degree / (float)scale.Length);
            int i = degree - octave * scale.Length;
            return scale[i] + 12 * octave;
        }

        /// <summary>On strong beats the melody lands on a chord tone (nearest one).</summary>
        private static int SnapToChord(int pitch, int[] chord, bool strong)
        {
            if (!strong) return pitch;
            int best = pitch, bestD = 99;
            for (int o = -2; o <= 2; o++)
                foreach (int t in chord)
                {
                    int c = t + 12 * o;
                    int d = Mathf.Abs(c - pitch);
                    if (d < bestD) { bestD = d; best = c; }
                }
            return best;
        }

        private sealed class Motif
        {
            public struct Note
            {
                public int Bar, Step, Length, Degree;
                public bool Strong;
            }

            public Note[] Notes;

            /// <summary>Two bars: a rhythm from a few stock cells and a mostly stepwise line.</summary>
            public static Motif Make(System.Random rnd, int[] scale)
            {
                string[] cells = { "x-x-", "x---", "x.xx", "xx-x", "x--x", "-.x-", "x-.x" };
                var notes = new System.Collections.Generic.List<Note>();
                int degree = rnd.Next(0, 3) * 2; // start on 1st, 3rd or 5th
                for (int bar = 0; bar < 2; bar++)
                {
                    for (int beat = 0; beat < 4; beat++)
                    {
                        // Leave a breath at the end of the second bar.
                        if (bar == 1 && beat == 3) break;
                        string cell = cells[rnd.Next(cells.Length)];
                        for (int k = 0; k < 4; k++)
                        {
                            if (cell[k] != 'x') continue;
                            int len = 1;
                            while (k + len < 4 && cell[k + len] == '-') len++;
                            int move = rnd.Next(100) < 70 ? (rnd.Next(2) == 0 ? -1 : 1) : (rnd.Next(2) == 0 ? -2 : 2);
                            if (rnd.Next(100) < 12) move = rnd.Next(2) == 0 ? 4 : -3;
                            degree = Mathf.Clamp(degree + move, -2, 9);
                            notes.Add(new Note { Bar = bar, Step = beat * 4 + k, Length = len, Degree = degree, Strong = k == 0 });
                        }
                    }
                }
                return new Motif { Notes = notes.ToArray() };
            }
        }

        // ------------------------------------------------------------ instruments

        private static void Add(float[] mix, int i, float v)
        {
            int n = mix.Length;
            mix[((i % n) + n) % n] += v; // notes ringing past the end wrap to the start: seamless loop
        }

        private static void Kick(float[] mix, float t, float amp)
        {
            int start = Mathf.RoundToInt(t * Synth.Rate);
            int len = Mathf.RoundToInt(0.32f * Synth.Rate);
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float s = i / (float)Synth.Rate;
                float f = 45f + 95f * Mathf.Exp(-s * 28f);
                phase += f / Synth.Rate;
                float env = Mathf.Exp(-s * 9f) * Mathf.Min(1f, i / 20f);
                Add(mix, start + i, Mathf.Sin(2f * Mathf.PI * phase) * env * amp * 0.62f);
            }
        }

        private static void Snare(float[] mix, float t, float amp, ref Synth.Noise noise)
        {
            int start = Mathf.RoundToInt(t * Synth.Rate);
            int len = Mathf.RoundToInt(0.2f * Synth.Rate);
            var bp = Synth.Biquad.BandPass(2200f, 0.8f);
            for (int i = 0; i < len; i++)
            {
                float s = i / (float)Synth.Rate;
                float tone = Mathf.Sin(2f * Mathf.PI * 190f * s) * Mathf.Exp(-s * 30f);
                float hiss = bp.Process(noise.Next()) * Mathf.Exp(-s * 16f);
                Add(mix, start + i, (0.45f * tone + 1.5f * hiss) * amp * 0.55f);
            }
        }

        private static void Hat(float[] mix, float t, float amp, float seconds, ref Synth.Noise noise)
        {
            int start = Mathf.RoundToInt(t * Synth.Rate);
            int len = Mathf.RoundToInt(seconds * Synth.Rate * 2f);
            var hp = Synth.Biquad.HighPass(6500f);
            for (int i = 0; i < len; i++)
            {
                float s = i / (float)Synth.Rate;
                Add(mix, start + i, hp.Process(noise.Next()) * Mathf.Exp(-s / seconds * 3f) * amp * 0.5f);
            }
        }

        private static void Crash(float[] mix, float t, float amp, ref Synth.Noise noise)
        {
            int start = Mathf.RoundToInt(t * Synth.Rate);
            int len = Mathf.RoundToInt(1.4f * Synth.Rate);
            var hp = Synth.Biquad.HighPass(3500f);
            for (int i = 0; i < len; i++)
            {
                float s = i / (float)Synth.Rate;
                Add(mix, start + i, hp.Process(noise.Next()) * Mathf.Exp(-s * 2.6f) * amp * 0.3f);
            }
        }

        private static void Bass(float[] mix, float t, float seconds, float freq, float amp)
        {
            int start = Mathf.RoundToInt(t * Synth.Rate);
            int len = Mathf.RoundToInt((seconds + 0.03f) * Synth.Rate);
            float phase = 0f;
            Synth.Biquad lp = Synth.Biquad.LowPass(1200f, 1.4f);
            for (int i = 0; i < len; i++)
            {
                float s = i / (float)Synth.Rate;
                if ((i & 31) == 0) lp = RetuneLowPass(lp, 180f + 1400f * Mathf.Exp(-s * 14f), 1.4f);
                phase += freq / Synth.Rate;
                float saw = 2f * (phase - Mathf.Floor(phase)) - 1f;
                float sub = Mathf.Sin(2f * Mathf.PI * phase * 0.5f);
                float env = Mathf.Min(1f, i / 40f) * (s < seconds ? 1f : Mathf.Max(0f, 1f - (s - seconds) / 0.03f));
                Add(mix, start + i, (lp.Process(saw) * 0.8f + sub * 0.35f) * env * amp);
            }
        }

        /// <summary>A new low-pass that keeps the old one's sound continuous enough for a filter sweep.</summary>
        private static Synth.Biquad RetuneLowPass(Synth.Biquad old, float freq, float q)
        {
            Synth.Biquad fresh = Synth.Biquad.LowPass(freq, q);
            fresh.CopyStateFrom(old);
            return fresh;
        }

        private static void Pad(float[] mix, float t, float seconds, float freq, float amp, bool soft)
        {
            int start = Mathf.RoundToInt(t * Synth.Rate);
            int len = Mathf.RoundToInt((seconds + 0.25f) * Synth.Rate);
            float p1 = 0f, p2 = 0.33f, p3 = 0.66f;
            var lp = Synth.Biquad.LowPass(soft ? 1400f : 2000f, 0.7f);
            for (int i = 0; i < len; i++)
            {
                float s = i / (float)Synth.Rate;
                p1 += freq * 0.997f / Synth.Rate;
                p2 += freq / Synth.Rate;
                p3 += freq * 1.004f / Synth.Rate;
                float v = soft
                    ? Mathf.Sin(2f * Mathf.PI * p2) + 0.4f * Mathf.Sin(4f * Mathf.PI * p1)
                    : Saw(p1) + Saw(p2) + Saw(p3);
                float env = Mathf.Min(1f, s / 0.12f) * (s < seconds ? 1f : Mathf.Max(0f, 1f - (s - seconds) / 0.25f));
                Add(mix, start + i, lp.Process(v) * env * amp * (soft ? 1.2f : 0.5f));
            }
        }

        private static void Pluck(float[] mix, float t, float seconds, float freq, float amp)
        {
            int start = Mathf.RoundToInt(t * Synth.Rate);
            int len = Mathf.RoundToInt(seconds * Synth.Rate);
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float s = i / (float)Synth.Rate;
                phase += freq / Synth.Rate;
                float sq = (phase - Mathf.Floor(phase)) < 0.25f ? 1f : -1f; // 25% pulse
                float env = Mathf.Exp(-s * 18f) * Mathf.Min(1f, i / 30f);
                Add(mix, start + i, sq * env * amp);
            }
        }

        private static void LeadNote(float[] mix, float t, float seconds, float freq, float amp, Lead sound)
        {
            int start = Mathf.RoundToInt(t * Synth.Rate);
            int len = Mathf.RoundToInt((seconds + 0.06f) * Synth.Rate);
            float phase = 0f;
            var lp = Synth.Biquad.LowPass(sound == Lead.Saw ? 3200f : 4200f, 0.9f);
            for (int i = 0; i < len; i++)
            {
                float s = i / (float)Synth.Rate;
                float vib = 1f + 0.006f * Mathf.Sin(2f * Mathf.PI * 5.5f * s) * Mathf.Clamp01((s - 0.15f) * 4f);
                phase += freq * vib / Synth.Rate;
                float frac = phase - Mathf.Floor(phase);
                float v;
                switch (sound)
                {
                    case Lead.Saw: v = 2f * frac - 1f; break;
                    case Lead.EPiano:
                        float bell = Mathf.Exp(-s * 6f);
                        v = Mathf.Sin(2f * Mathf.PI * phase + 1.6f * bell * Mathf.Sin(2f * Mathf.PI * phase * 2f));
                        break;
                    default: v = frac < 0.5f ? 0.8f : -0.8f; break;
                }
                float decay = sound == Lead.EPiano ? Mathf.Exp(-s * 2.2f) : 1f - 0.25f * Mathf.Clamp01(s / 0.4f);
                float env = Mathf.Min(1f, i / 60f) * decay * (s < seconds ? 1f : Mathf.Max(0f, 1f - (s - seconds) / 0.06f));
                Add(mix, start + i, lp.Process(v) * env * amp);
            }
        }

        private static float Saw(float phase) => 2f * (phase - Mathf.Floor(phase)) - 1f;
    }
}
