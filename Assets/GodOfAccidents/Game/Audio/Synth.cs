using System;
using System.Collections.Generic;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>A sound as plain numbers. It can be made on any thread; only its clip belongs to the main one.</summary>
    public sealed class Sound
    {
        public string name; public float[] data;

        public AudioClip ToClip()
        {
            var c = AudioClip.Create(name, data.Length, 1, Synth.Rate, false);
            c.SetData(data, 0);
            return c;
        }
    }

    /// <summary>
    /// Tiny offline synthesiser. Every sound in the game is generated here at startup - wholly original audio.
    /// The long ones take a third of a second each on a good computer and more than a second on a phone, so they come in
    /// portions of about a millisecond: they answer null until the last answer is the sound. Nothing here may touch Unity's
    /// objects, because where there is a second thread it all happens there (<see cref="AudioDirector"/>).
    /// </summary>
    public static partial class Synth
    {
        public const int Rate = 22050;
        const int Portion = 4096;

        static Sound Clip(string name, float[] data, bool loop = false)
        {
            if (loop) Crossfade(data, Rate / 20);
            return new Sound { name = name, data = data };
        }

        /// <summary>A long loop cut into portions: what to do from one sample up to another.</summary>
        static IEnumerable<Sound> InPortions(int length, Action<int, int> work)
        {
            for (int from = 0; from < length; from += Portion) { work(from, Mathf.Min(length, from + Portion)); yield return null; }
        }

        static void Crossfade(float[] d, int n)
        {
            n = Mathf.Min(n, d.Length / 4);
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n;
                d[i] = d[i] * u + d[d.Length - n + i] * (1 - u);
            }
            Array.Resize(ref d, d.Length);
        }

        public static float[] Buffer(float seconds) => new float[Mathf.CeilToInt(seconds * Rate)];

        static void Normalize(float[] d, float peak = 0.9f)
        {
            float m = 0.0001f;
            foreach (var x in d) m = Mathf.Max(m, Mathf.Abs(x));
            float k = peak / m;
            for (int i = 0; i < d.Length; i++) d[i] *= k;
        }

        sealed class Rng { uint s; public Rng(uint seed) { s = seed * 2654435761u + 1; } public float Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xffffff) / (float)0x800000 - 1f; } }

        /// <summary>One-pole low-pass filter in place.</summary>
        static void LowPass(float[] d, float cutoff)
        {
            float rc = 1f / (2 * Mathf.PI * cutoff), dt = 1f / Rate, a = dt / (rc + dt), y = 0;
            for (int i = 0; i < d.Length; i++) { y += a * (d[i] - y); d[i] = y; }
        }

        static void HighPass(float[] d, float cutoff)
        {
            float rc = 1f / (2 * Mathf.PI * cutoff), dt = 1f / Rate, a = rc / (rc + dt), y = 0, px = 0;
            for (int i = 0; i < d.Length; i++) { float x = d[i]; y = a * (y + x - px); px = x; d[i] = y; }
        }

        public static float[] Noise(float seconds, uint seed)
        {
            var d = Buffer(seconds); var r = new Rng(seed);
            for (int i = 0; i < d.Length; i++) d[i] = r.Next();
            return d;
        }

        // ------------------------------------------------------------------ ambience

        public static IEnumerable<Sound> Wind()
        {
            var d = Noise(8, 1); yield return null;
            LowPass(d, 380); yield return null;
            LowPass(d, 600); yield return null;
            foreach (var _ in InPortions(d.Length, (from, to) =>
            {
                for (int i = from; i < to; i++) { float t = i / (float)Rate; d[i] *= 0.55f + 0.45f * Mathf.Sin(t * 0.8f) * Mathf.Sin(t * 0.33f + 1); }
            })) yield return null;
            Normalize(d, 0.7f); yield return Clip("wind", d, true);
        }

        public static IEnumerable<Sound> River()
        {
            var d = Noise(6, 2); yield return null;
            HighPass(d, 300); LowPass(d, 2400); yield return null;
            var r = new Rng(9);
            for (int k = 0; k < 160; k++)
            {
                int at = (int)((r.Next() * 0.5f + 0.5f) * (d.Length - 2000)); float f = 600 + (r.Next() * 0.5f + 0.5f) * 1400;
                for (int i = 0; i < 1200; i++) d[at + i] += Mathf.Sin(i * f * (1 + i / 3000f) * 2 * Mathf.PI / Rate) * Mathf.Exp(-i / 250f) * 0.25f;
                if (k % 6 == 5) yield return null;
            }
            Normalize(d, 0.6f); yield return Clip("river", d, true);
        }

        public static IEnumerable<Sound> Rain()
        {
            var d = Noise(5, 3); yield return null;
            HighPass(d, 900); yield return null;
            var r = new Rng(4);
            for (int k = 0; k < 900; k++)
            {
                int at = (int)((r.Next() * 0.5f + 0.5f) * (d.Length - 400));
                for (int i = 0; i < 300; i++) d[at + i] += r.Next() * Mathf.Exp(-i / 40f) * 0.8f;
                if (k % 24 == 23) yield return null;
            }
            LowPass(d, 6000); yield return null;
            Normalize(d, 0.6f); yield return Clip("rain", d, true);
        }

        public static IEnumerable<Sound> Fire()
        {
            var d = Noise(5, 5); yield return null;
            LowPass(d, 250);
            for (int i = 0; i < d.Length; i++) d[i] *= 0.6f;
            yield return null;
            var r = new Rng(6);
            for (int k = 0; k < 520; k++)
            {
                int at = (int)((r.Next() * 0.5f + 0.5f) * (d.Length - 600)); float amp = 0.3f + (r.Next() * 0.5f + 0.5f);
                for (int i = 0; i < 500; i++) d[at + i] += r.Next() * Mathf.Exp(-i / 35f) * amp;
                if (k % 14 == 13) yield return null;
            }
            Normalize(d, 0.75f); yield return Clip("fire", d, true);
        }

        public static IEnumerable<Sound> Crickets()
        {
            var d = Buffer(4);
            foreach (var _ in InPortions(d.Length, (from, to) =>
            {
                for (int i = from; i < to; i++)
                {
                    float t = i / (float)Rate;
                    float chirp = Mathf.Sin(t * 2 * Mathf.PI * 4600) * Mathf.Max(0, Mathf.Sin(t * 2 * Mathf.PI * 30)) * (Mathf.Sin(t * 2 * Mathf.PI * 0.9f) > 0.2f ? 1 : 0);
                    float chirp2 = Mathf.Sin(t * 2 * Mathf.PI * 5100) * Mathf.Max(0, Mathf.Sin(t * 2 * Mathf.PI * 26 + 1)) * (Mathf.Sin(t * 2 * Mathf.PI * 0.7f + 2) > 0.4f ? 1 : 0);
                    d[i] = chirp * 0.5f + chirp2 * 0.35f;
                }
            })) yield return null;
            Normalize(d, 0.35f); yield return Clip("crickets", d, true);
        }

        public static Sound Bird(int variant)
        {
            var d = Buffer(0.9f + variant * 0.1f);
            var r = new Rng((uint)(variant + 20));
            int notes = 3 + variant % 3;
            float pos = 0.02f;
            for (int n = 0; n < notes; n++)
            {
                float f0 = 2600 + (r.Next() * 0.5f + 0.5f) * 1800, f1 = f0 + r.Next() * 1200, len = 0.06f + (r.Next() * 0.5f + 0.5f) * 0.1f;
                int s0 = (int)(pos * Rate), sl = (int)(len * Rate);
                float ph = 0;
                for (int i = 0; i < sl && s0 + i < d.Length; i++)
                {
                    float u = i / (float)sl;
                    float f = Mathf.Lerp(f0, f1, u) + Mathf.Sin(u * 40) * 120;
                    ph += f * 2 * Mathf.PI / Rate;
                    d[s0 + i] += Mathf.Sin(ph) * Mathf.Sin(u * Mathf.PI);
                }
                pos += len + 0.03f + (r.Next() * 0.5f + 0.5f) * 0.06f;
            }
            Normalize(d, 0.5f); return Clip("bird" + variant, d);
        }

        // ------------------------------------------------------------------ effects

        static float[] Tone(float seconds, Func<float, float> f, Func<float, float> env, float harm2 = 0, float harm3 = 0)
        {
            var d = Buffer(seconds); float ph = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                ph += f(t) * 2 * Mathf.PI / Rate;
                d[i] = (Mathf.Sin(ph) + Mathf.Sin(ph * 2) * harm2 + Mathf.Sin(ph * 3) * harm3) * env(t);
            }
            return d;
        }

        public static Sound Click() { var d = Tone(0.06f, t => 1250, t => Mathf.Exp(-t * 90), 0.2f); Normalize(d, 0.4f); return Clip("click", d); }
        public static Sound Hover() { var d = Tone(0.05f, t => 1700, t => Mathf.Exp(-t * 120) * 0.5f); Normalize(d, 0.12f); return Clip("hover", d); }
        public static Sound Select()
        {
            var a = Tone(0.25f, t => t < 0.08f ? 880 : 1320, t => Mathf.Exp(-t * 14), 0.3f);
            Normalize(a, 0.4f); return Clip("select", a);
        }
        public static Sound Error() { var d = Tone(0.22f, t => 180, t => Mathf.Exp(-t * 14), 0.6f, 0.3f); Normalize(d, 0.35f); return Clip("error", d); }

        public static Sound Arpeggio(string name, float[] freqs, float noteLen, float decay, float peak = 0.55f)
        {
            var d = Buffer(freqs.Length * noteLen + decay * 1.2f);
            for (int n = 0; n < freqs.Length; n++)
            {
                int s0 = (int)(n * noteLen * Rate);
                float f = freqs[n];
                for (int i = 0; s0 + i < d.Length; i++)
                {
                    float t = i / (float)Rate;
                    float env = Mathf.Exp(-t / decay) * Mathf.Min(1, t * 200);
                    d[s0 + i] += (Mathf.Sin(t * f * 2 * Mathf.PI) + 0.35f * Mathf.Sin(t * f * 4 * Mathf.PI) + 0.12f * Mathf.Sin(t * f * 6 * Mathf.PI)) * env;
                }
            }
            Normalize(d, peak); return Clip(name, d);
        }

        public static IEnumerable<Sound> Bell(string name, float f0, float seconds)
        {
            float[] ratios = { 0.5f, 1f, 1.19f, 1.56f, 2f, 2.51f, 3.01f };
            float[] amps = { 0.4f, 1f, 0.5f, 0.35f, 0.3f, 0.15f, 0.1f };
            var d = Buffer(seconds);
            foreach (var _ in InPortions(d.Length, (from, to) =>
            {
                for (int i = from; i < to; i++)
                {
                    float t = i / (float)Rate; float s = 0;
                    for (int k = 0; k < ratios.Length; k++) s += Mathf.Sin(t * f0 * ratios[k] * 2 * Mathf.PI) * amps[k] * Mathf.Exp(-t * (0.8f + k * 0.6f));
                    d[i] = s * Mathf.Min(1, t * 400);
                }
            })) yield return null;
            Normalize(d, 0.6f); yield return Clip(name, d);
        }

        /// <summary>The last seconds of a round go by.</summary>
        public static Sound Tick()
        {
            var d = Tone(0.09f, t => 1480 - t * 2600, t => Mathf.Exp(-t * 62) * Mathf.Min(1, t * 1400), 0.25f, 0.12f);
            Normalize(d, 0.4f); return Clip("tick", d);
        }

        public static Sound Tok()
        {
            var n = Noise(0.18f, 11); LowPass(n, 1800);
            var t = Tone(0.18f, x => 260 - x * 400, x => Mathf.Exp(-x * 40));
            for (int i = 0; i < n.Length; i++) n[i] = n[i] * Mathf.Exp(-i / 300f) * 0.8f + t[i];
            Normalize(n, 0.6f); return Clip("tok", n);
        }

        public static Sound Whoosh()
        {
            var d = Noise(1.4f, 12);
            float y = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float u = i / (float)d.Length;
                float cutoff = 200 + Mathf.Sin(u * Mathf.PI) * 2200;
                float rc = 1f / (2 * Mathf.PI * cutoff), a = (1f / Rate) / (rc + 1f / Rate);
                y += a * (d[i] - y);
                d[i] = y * Mathf.Sin(u * Mathf.PI);
            }
            Normalize(d, 0.6f); return Clip("whoosh", d);
        }

        public static Sound Sparkle()
        {
            var r = new Rng(13);
            var d = Buffer(1.6f);
            for (int k = 0; k < 22; k++)
            {
                float f = 1800 + (r.Next() * 0.5f + 0.5f) * 3200;
                int s0 = (int)((k / 22f) * 0.8f * Rate);
                for (int i = 0; s0 + i < d.Length && i < Rate; i++)
                {
                    float t = i / (float)Rate;
                    d[s0 + i] += Mathf.Sin(t * f * 2 * Mathf.PI) * Mathf.Exp(-t * 7) * 0.4f;
                }
            }
            Normalize(d, 0.45f); return Clip("sparkle", d);
        }

        public static Sound Caw()
        {
            var d = Buffer(0.9f); float ph = 0, mph = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float seg = (t % 0.42f) / 0.3f;
                float env = seg < 1 ? Mathf.Sin(seg * Mathf.PI) : 0;
                float f = 620 - seg * 160;
                mph += f * 1.5f * 2 * Mathf.PI / Rate;
                ph += (f + Mathf.Sin(mph) * f * 1.8f) * 2 * Mathf.PI / Rate;
                d[i] = Mathf.Sin(ph) * env;
            }
            LowPass(d, 2600);
            Normalize(d, 0.45f); return Clip("caw", d);
        }

        public static Sound Thunder()
        {
            var d = Noise(4.5f, 14); LowPass(d, 140); LowPass(d, 180);
            var r = new Rng(15);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[i] *= Mathf.Exp(-t * 0.9f) * (1 + 0.6f * Mathf.Sin(t * 7 + r.Next() * 0.1f)) * Mathf.Min(1, t * 30);
            }
            Normalize(d, 0.9f); return Clip("thunder", d);
        }

        public static Sound Crash()
        {
            var d = Noise(1.2f, 16); LowPass(d, 900);
            for (int i = 0; i < d.Length; i++) d[i] *= Mathf.Exp(-i / (float)Rate * 4.5f);
            Normalize(d, 0.7f); return Clip("crash", d);
        }

        // ------------------------------------------------------------------ music

        static readonly float[] DMajorPent = { 293.66f, 329.63f, 369.99f, 440f, 493.88f, 587.33f, 659.25f, 739.99f, 880f };
        static readonly float[] DMinorPent = { 293.66f, 349.23f, 392f, 440f, 523.25f, 587.33f, 698.46f, 783.99f };

        /// <summary>One note of a chord, from one sample up to another.</summary>
        static void Pad(float[] d, int s0, int sl, float f, int from, int to)
        {
            for (int i = from; i < to; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1, t / 1.6f) * (i < sl ? 1 : Mathf.Max(0, 1 - (i - sl) / (float)Rate));
                float vib = 1 + Mathf.Sin(t * 4.5f) * 0.002f;
                d[s0 + i] += (Mathf.Sin(t * f * vib * 2 * Mathf.PI) * 0.6f + Mathf.Sin(t * f * 2.003f * 2 * Mathf.PI) * 0.18f) * env * 0.16f;
            }
        }

        /// <summary>One plucked note of the melody.</summary>
        static void Pluck(float[] d, int s0, float f, float fade, int from, int to)
        {
            for (int i = from; i < to; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Exp(-t * fade) * Mathf.Min(1, t * 300);
                d[s0 + i] += (Mathf.Sin(t * f * 2 * Mathf.PI) + 0.25f * Mathf.Sin(t * f * 4 * Mathf.PI) + 0.08f * Mathf.Sin(t * f * 6 * Mathf.PI)) * env * 0.22f;
            }
        }

        /// <summary>Generative ambient loop: soft pad chords plus a plucked, wandering pentatonic melody.</summary>
        public static IEnumerable<Sound> Music(string name, int mood, uint seed, float seconds = 32f)
        {
            var d = Buffer(seconds);
            var r = new Rng(seed);
            var scale = mood == 1 || mood == 2 ? DMinorPent : DMajorPent;
            float[][] chords = mood switch
            {
                2 => new[] { new[] { 146.83f, 174.61f, 220f }, new[] { 116.54f, 146.83f, 174.61f }, new[] { 130.81f, 164.81f, 196f }, new[] { 110f, 138.59f, 164.81f } },
                1 => new[] { new[] { 146.83f, 220f, 261.63f }, new[] { 116.54f, 174.61f, 233.08f }, new[] { 130.81f, 196f, 261.63f }, new[] { 98f, 146.83f, 196f } },
                3 => new[] { new[] { 146.83f, 185f, 220f, 277.18f }, new[] { 196f, 246.94f, 293.66f }, new[] { 164.81f, 207.65f, 246.94f }, new[] { 220f, 277.18f, 329.63f } },
                _ => new[] { new[] { 146.83f, 185f, 220f }, new[] { 196f, 246.94f, 293.66f }, new[] { 123.47f, 146.83f, 185f }, new[] { 164.81f, 220f, 277.18f } },
            };
            float chordLen = seconds / chords.Length;
            for (int c = 0; c < chords.Length; c++)
            {
                int s0 = (int)(c * chordLen * Rate), sl = (int)(chordLen * Rate);
                foreach (var f in chords[c])
                    foreach (var _ in InPortions(Mathf.Min(sl + Rate, d.Length - s0), (from, to) => Pad(d, s0, sl, f, from, to))) yield return null;
            }
            // melody
            float noteLen = mood == 1 ? 0.75f : mood == 2 ? 0.375f : 0.5f;
            int idx = 3;
            for (float t0 = 0.5f; t0 < seconds - 1; t0 += noteLen * (r.Next() > 0.4f ? 1 : 2))
            {
                if (r.Next() < (mood == 1 ? 0.1f : -0.3f)) continue;
                idx = Mathf.Clamp(idx + (int)Mathf.Round(r.Next() * 2.2f), 0, scale.Length - 1);
                float f = scale[idx] * (mood == 2 ? 0.5f : 1);
                int s0 = (int)(t0 * Rate);
                foreach (var _ in InPortions(Mathf.Min(Mathf.CeilToInt(Rate * 1.5f), d.Length - s0), (from, to) => Pluck(d, s0, f, mood == 2 ? 5 : 2.6f, from, to))) yield return null;
            }
            if (mood == 2)
                foreach (var _ in InPortions(d.Length, (from, to) =>
                {
                    for (int i = from; i < to; i++) { float t = i / (float)Rate; d[i] += Mathf.Sin(t * 73.4f * 2 * Mathf.PI) * Mathf.Max(0, Mathf.Sin(t * Mathf.PI * 2 * 1.5f)) * 0.12f; }
                })) yield return null;
            // gentle echo
            int delay = (int)(0.37f * Rate);
            for (int i = delay; i < d.Length; i++) d[i] += d[i - delay] * 0.28f;
            yield return null;
            Normalize(d, 0.55f); yield return null;
            yield return Clip(name, d, true);
        }
    }
}
