using UnityEngine;

namespace GOA.Game
{
    /// <summary>The slapstick: slide whistles, coconuts, goats and frogs, all made from the same few waves as everything else.</summary>
    public static partial class Synth
    {
        static float Saw(float phase) { float u = phase / (2 * Mathf.PI); return 2 * (u - Mathf.Floor(u + 0.5f)); }

        static void AddAt(float[] into, float[] what, float at, float gain = 1)
        {
            int s0 = (int)(at * Rate);
            for (int i = 0; i < what.Length && s0 + i < into.Length; i++) into[s0 + i] += what[i] * gain;
        }

        /// <summary>A buzzing throat shaped by two resonances: good enough for a goat, a grumble or a giggle.</summary>
        static float[] Voice(float seconds, System.Func<float, float> pitch, System.Func<float, float> env, float form1, float form2, float breath, uint seed)
        {
            var d = Buffer(seconds); var r = new Rng(seed);
            float ph = 0, a1 = 0, b1 = 0, a2 = 0, b2 = 0;
            float w1 = 2 * Mathf.PI * form1 / Rate, w2 = 2 * Mathf.PI * form2 / Rate;
            const float R1 = 0.965f, R2 = 0.955f;
            float c1 = 2 * R1 * Mathf.Cos(w1), c2 = 2 * R2 * Mathf.Cos(w2);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                ph += pitch(t) * 2 * Mathf.PI / Rate;
                float x = (Saw(ph) * (1 - breath) + r.Next() * breath) * env(t);
                float y1 = x * 0.06f + c1 * a1 - R1 * R1 * b1; b1 = a1; a1 = y1;
                float y2 = x * 0.05f + c2 * a2 - R2 * R2 * b2; b2 = a2; a2 = y2;
                d[i] = y1 + y2 * 0.7f + x * 0.05f;
            }
            return d;
        }

        static float Hump(float t, float len) => t < 0 || t > len ? 0 : Mathf.Sin(t / len * Mathf.PI);

        public static Sound Boing()
        {
            var d = Tone(0.75f, t => 210 + 260 * t + Mathf.Sin(t * 2 * Mathf.PI * 15) * 95 * Mathf.Exp(-t * 3.2f), t => Mathf.Exp(-t * 5) * Mathf.Min(1, t * 300), 0.45f, 0.2f);
            Normalize(d, 0.5f); return Clip("boing", d);
        }

        /// <summary>A slide whistle: up they go, and down again.</summary>
        public static Sound Whee()
        {
            var d = Tone(0.85f, t => (t < 0.38f ? Mathf.Lerp(520, 1650, Mathf.SmoothStep(0, 1, t / 0.38f)) : Mathf.Lerp(1650, 430, Mathf.SmoothStep(0, 1, (t - 0.38f) / 0.47f))) * (1 + Mathf.Sin(t * 2 * Mathf.PI * 11) * 0.012f),
                t => Mathf.Min(1, t * 40) * Mathf.Clamp01((0.85f - t) * 9), 0.12f);
            var n = Noise(0.85f, 31); HighPass(n, 1500);
            for (int i = 0; i < d.Length; i++) d[i] += n[i] * 0.05f * Mathf.Clamp01((0.85f - i / (float)Rate) * 9);
            Normalize(d, 0.36f); return Clip("whee", d);
        }

        /// <summary>The morning paper: it spins in faster and faster, slaps down on the table, and one corner settles.</summary>
        public static Sound Paper()
        {
            const float Slap = 0.6f;
            var d = Buffer(0.95f);
            var flap = Noise(Slap, 52); HighPass(flap, 900); LowPass(flap, 5200);
            float turn = 0;
            for (int i = 0; i < flap.Length; i++)
            {
                float u = i / (float)flap.Length;
                turn += Mathf.Lerp(7, 24, u * u) * 2 * Mathf.PI / Rate;
                flap[i] *= Mathf.Pow(0.5f + 0.5f * Mathf.Sin(turn), 2.2f) * Mathf.Lerp(0.12f, 0.5f, u);
            }
            AddAt(d, flap, 0);
            var slap = Noise(0.3f, 53); LowPass(slap, 3400);
            for (int i = 0; i < slap.Length; i++) slap[i] *= 1.5f * Mathf.Exp(-i / (float)Rate * 34);
            AddAt(d, slap, Slap);
            AddAt(d, Tone(0.26f, t => 118 - t * 130, t => Mathf.Exp(-t * 20), 0.3f), Slap, 0.9f);
            var rustle = Noise(0.14f, 54); HighPass(rustle, 2200);
            for (int i = 0; i < rustle.Length; i++) rustle[i] *= 0.12f * Hump(i / (float)Rate, 0.14f);
            AddAt(d, rustle, Slap + 0.17f);
            Normalize(d, 0.45f); return Clip("paper", d);
        }

        /// <summary>A dozen pigeons going up at once: many soft wings, each with its own beat.</summary>
        public static Sound Flutter()
        {
            var d = Buffer(1.25f);
            var r = new Rng(55);
            for (int k = 0; k < 11; k++)
            {
                float from = Mathf.Abs(r.Next()) * 0.22f, beats = 11 + Mathf.Abs(r.Next()) * 5, len = 0.6f + Mathf.Abs(r.Next()) * 0.35f, soft = 1500 + Mathf.Abs(r.Next()) * 1500;
                var wing = Noise(len, (uint)(60 + k)); HighPass(wing, 420); LowPass(wing, soft);
                for (int i = 0; i < wing.Length; i++) { float t = i / (float)Rate; wing[i] *= Mathf.Pow(Mathf.Max(0, Mathf.Sin(t * beats * 2 * Mathf.PI)), 1.6f) * Mathf.Exp(-t * 3.4f); }
                AddAt(d, wing, from, 0.5f);
            }
            Normalize(d, 0.4f); return Clip("flutter", d);
        }

        public static Sound Bonk()
        {
            var d = Tone(0.32f, t => 640 - t * 260, t => Mathf.Exp(-t * 26), 0.1f, 0.35f);
            AddAt(d, Tone(0.2f, t => 1130, t => Mathf.Exp(-t * 45)), 0, 0.5f);
            AddAt(d, Tone(0.2f, t => 170 - t * 200, t => Mathf.Exp(-t * 24)), 0, 0.8f);
            var n = Noise(0.02f, 32); AddAt(d, n, 0, 0.35f);
            Normalize(d, 0.62f); return Clip("bonk", d);
        }

        public static Sound Thud()
        {
            var d = Tone(0.34f, t => 128 - t * 170, t => Mathf.Exp(-t * 15) * Mathf.Min(1, t * 400), 0.3f);
            var n = Noise(0.34f, 33); LowPass(n, 700);
            for (int i = 0; i < d.Length; i++) d[i] += n[i] * 1.3f * Mathf.Exp(-i / (float)Rate * 26);
            Normalize(d, 0.62f); return Clip("thud", d);
        }

        /// <summary>Something round on a hard lane: a rumble with a knock in it at every turn. How fast it goes is a matter of the pitch.</summary>
        public static Sound Rolling()
        {
            const float Len = 1.5f;
            var d = Noise(Len, 71); LowPass(d, 420); HighPass(d, 60);
            var grit = Noise(Len, 72); HighPass(grit, 1400); LowPass(grit, 4200);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, turn = 0.62f + 0.38f * Mathf.Sin(t / Len * 2 * Mathf.PI * 9) + 0.18f * Mathf.Sin(t / Len * 2 * Mathf.PI * 23);
                d[i] = (d[i] * 2.4f + grit[i] * 0.12f) * turn;
            }
            for (int k = 0; k < 9; k++)
            {
                var knock = Tone(0.09f, t => 190 - t * 500, t => Mathf.Exp(-t * 60), 0.4f);
                AddAt(d, knock, (k + 0.3f) * Len / 9, k % 3 == 0 ? 0.32f : 0.18f);
            }
            Normalize(d, 0.6f); return Clip("roll", d, true);
        }

        /// <summary>It leaves the hand, fast.</summary>
        public static Sound Whip()
        {
            var d = Noise(0.26f, 73); float y = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, u = t / 0.26f, cut = Mathf.Lerp(700, 3600, Mathf.Sin(u * Mathf.PI)), rc = 1f / (2 * Mathf.PI * cut), a = (1f / Rate) / (rc + 1f / Rate);
                y += a * (d[i] - y); d[i] = y * Hump(t, 0.26f);
            }
            HighPass(d, 350); Normalize(d, 0.42f); return Clip("whip", d);
        }

        /// <summary>Into the river with it.</summary>
        public static Sound Plop()
        {
            var d = Buffer(0.55f);
            AddAt(d, Tone(0.16f, t => 260 + 2600 * t * t * 18, t => Mathf.Min(1, t * 200) * Mathf.Exp(-t * 20), 0.12f), 0.03f, 0.9f);
            AddAt(d, Tone(0.1f, t => 520 + 1800 * t, t => Mathf.Min(1, t * 200) * Mathf.Exp(-t * 34)), 0.17f, 0.35f);
            var n = Noise(0.5f, 74); HighPass(n, 900); LowPass(n, 5200);
            for (int i = 0; i < n.Length; i++) { float t = i / (float)Rate; n[i] *= Mathf.Min(1, t * 120) * Mathf.Exp(-t * 11) * 0.55f; }
            AddAt(d, n, 0);
            Normalize(d, 0.5f); return Clip("plop", d);
        }

        public static Sound Slip()
        {
            var d = Buffer(0.62f);
            AddAt(d, Tone(0.3f, t => Mathf.Lerp(700, 2100, t / 0.3f), t => Mathf.Min(1, t * 60) * Mathf.Clamp01((0.3f - t) * 20), 0.1f), 0, 0.5f);
            AddAt(d, Tone(0.3f, t => 130 - t * 170, t => Mathf.Exp(-t * 15), 0.3f), 0.31f, 1.2f);
            var n = Noise(0.3f, 34); LowPass(n, 900);
            for (int i = 0; i < n.Length; i++) n[i] *= Mathf.Exp(-i / (float)Rate * 22);
            AddAt(d, n, 0.31f, 1.4f);
            Normalize(d, 0.5f); return Clip("slip", d);
        }

        public static Sound Splat()
        {
            var d = Noise(0.42f, 35);
            float y = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, cut = 300 + 2600 * Mathf.Exp(-t * 18), rc = 1f / (2 * Mathf.PI * cut), a = (1f / Rate) / (rc + 1f / Rate);
                y += a * (d[i] - y); d[i] = y * Mathf.Exp(-t * 11) * (1 + 0.5f * Mathf.Sin(t * 2 * Mathf.PI * 34));
            }
            AddAt(d, Tone(0.2f, t => 210 - t * 500, t => Mathf.Exp(-t * 22)), 0, 0.35f);
            Normalize(d, 0.55f); return Clip("splat", d);
        }

        public static Sound Baa()
        {
            var d = Voice(0.85f, t => 330 - t * 45 + Mathf.Sin(t * 2 * Mathf.PI * 19) * 14, t => Hump(t, 0.85f) * (0.62f + 0.38f * Mathf.Sin(t * 2 * Mathf.PI * 19)), 760, 1750, 0.12f, 36);
            Normalize(d, 0.42f); return Clip("baa", d);
        }

        public static Sound Oink()
        {
            var d = Buffer(0.5f);
            for (int k = 0; k < 2; k++)
                AddAt(d, Voice(0.2f, t => 150 + t * 240, t => Hump(t, 0.2f) * (0.5f + 0.5f * Mathf.Sin(t * 2 * Mathf.PI * 46)), 520, 1350, 0.45f, (uint)(37 + k)), k * 0.25f);
            Normalize(d, 0.45f); return Clip("oink", d);
        }

        public static Sound Buzz()
        {
            var d = Buffer(1.7f); float a = 0, b = 0, c = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, wob = 1 + 0.09f * Mathf.Sin(t * 2 * Mathf.PI * 3.1f) + 0.05f * Mathf.Sin(t * 2 * Mathf.PI * 7.3f);
                a += 205 * wob * 2 * Mathf.PI / Rate; b += 231 * (2 - wob) * 2 * Mathf.PI / Rate; c += 187 * wob * 2 * Mathf.PI / Rate;
                d[i] = (Saw(a) + Saw(b) * 0.8f + Saw(c) * 0.7f) * Mathf.Min(1, t * 6) * Mathf.Clamp01((1.7f - t) * 2.2f);
            }
            LowPass(d, 1900);
            Normalize(d, 0.32f); return Clip("buzz", d);
        }

        public static Sound Ribbit(int kind)
        {
            float k = 1 + kind * 0.22f;
            var d = Buffer(0.42f);
            for (int n = 0; n < 2; n++)
                AddAt(d, Tone(0.17f, t => (430 + n * 130 + t * 900) * k, t => Hump(t, 0.17f) * (0.45f + 0.55f * Mathf.Sign(Mathf.Sin(t * 2 * Mathf.PI * 62))), 0.5f, 0.35f), n * 0.2f);
            LowPass(d, 3200);
            Normalize(d, 0.42f); return Clip("ribbit" + kind, d);
        }

        /// <summary>A few people laughing, each at their own pitch and a little out of step.</summary>
        public static Sound Laugh(int kind)
        {
            var d = Buffer(1.35f);
            float[] low = kind == 0 ? new[] { 165f, 245f, 310f } : new[] { 215f, 285f, 140f };
            for (int v = 0; v < 3; v++)
            {
                float f = low[v], at = 0.03f + v * 0.07f, step = 0.165f + v * 0.012f;
                int ha = 5 + (v + kind) % 2;
                for (int h = 0; h < ha; h++)
                {
                    float u = h / (float)ha, top = f * (1.18f - 0.3f * u);
                    AddAt(d, Voice(0.13f, t => top * (1.1f - t * 1.1f), t => Mathf.Min(1, t * 55) * Mathf.Clamp01((0.13f - t) * 14), 780, 1240, 0.16f, (uint)(50 + v * 9 + h)), at + h * step, (1 - u * 0.6f) * (v == 0 ? 1 : 0.75f));
                }
            }
            Normalize(d, 0.4f); return Clip("laugh" + kind, d);
        }

        public static Sound Grumble()
        {
            var d = Buffer(0.8f);
            for (int k = 0; k < 3; k++)
            {
                float f = 128 - k * 9;
                AddAt(d, Voice(0.2f, t => f + Mathf.Sin(t * 30) * 12, t => Hump(t, 0.2f), 430, 980, 0.08f, (uint)(80 + k)), k * 0.24f);
            }
            Normalize(d, 0.4f); return Clip("grumble", d);
        }

        public static Sound Ghost()
        {
            var d = Tone(1.6f, t => 330 + 190 * Mathf.Sin(t / 1.6f * Mathf.PI) + Mathf.Sin(t * 2 * Mathf.PI * 5.5f) * 14, t => Hump(t, 1.6f), 0.16f);
            var n = Noise(1.6f, 90); LowPass(n, 900);
            for (int i = 0; i < d.Length; i++) d[i] += n[i] * 0.25f * Hump(i / (float)Rate, 1.6f);
            Normalize(d, 0.3f); return Clip("ghost", d);
        }

        /// <summary>Two brass chords, the second one held: something was knocked over properly.</summary>
        public static Sound Tada()
        {
            var d = Buffer(1.5f);
            void Chord(float at, float len, float[] fs)
            {
                foreach (var f in fs)
                {
                    float ph = 0; int s0 = (int)(at * Rate), n = (int)(len * Rate);
                    for (int i = 0; i < n && s0 + i < d.Length; i++)
                    {
                        float t = i / (float)Rate; ph += f * (1 + Mathf.Sin(t * 34) * 0.004f) * 2 * Mathf.PI / Rate;
                        d[s0 + i] += Saw(ph) * Mathf.Min(1, t * 45) * Mathf.Clamp01((len - t) * 6);
                    }
                }
            }
            Chord(0, 0.16f, new[] { 392f, 493.88f, 587.33f });
            Chord(0.2f, 1.2f, new[] { 523.25f, 659.25f, 783.99f, 1046.5f });
            LowPass(d, 2700);
            Normalize(d, 0.42f); return Clip("tada", d);
        }

        /// <summary>One wooden note; a run plays it higher and higher.</summary>
        public static Sound Mallet()
        {
            var d = Tone(0.36f, t => 523.25f, t => Mathf.Exp(-t * 13) * Mathf.Min(1, t * 900), 0.08f, 0.02f);
            AddAt(d, Tone(0.1f, t => 523.25f * 3.93f, t => Mathf.Exp(-t * 60)), 0, 0.4f);
            Normalize(d, 0.42f); return Clip("mallet", d);
        }

        public static Sound Coins()
        {
            var d = Buffer(1.1f); var r = new Rng(95);
            for (int k = 0; k < 15; k++)
            {
                float f = 2300 + (r.Next() * 0.5f + 0.5f) * 1900, at = k * 0.052f + (r.Next() * 0.5f + 0.5f) * 0.03f;
                AddAt(d, Tone(0.3f, t => f, t => Mathf.Exp(-t * 18)), at, 0.5f);
                AddAt(d, Tone(0.2f, t => f * 1.52f, t => Mathf.Exp(-t * 26)), at, 0.35f);
            }
            Normalize(d, 0.34f); return Clip("coins", d);
        }

        public static Sound Rumble()
        {
            var d = Noise(2.2f, 96); LowPass(d, 95); LowPass(d, 130);
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; d[i] *= Mathf.Min(1, t * 9) * Mathf.Exp(-Mathf.Max(0, t - 0.7f) * 2.1f) * (1 + 0.45f * Mathf.Sin(t * 2 * Mathf.PI * 11)); }
            Normalize(d, 0.85f); return Clip("rumble", d);
        }

        /// <summary>Barrels: a hollow roll that knocks as it goes.</summary>
        public static Sound Barrels()
        {
            var d = Noise(1.9f, 97); LowPass(d, 240);
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; d[i] *= Mathf.Min(1, t * 8) * Mathf.Clamp01((1.9f - t) * 1.4f) * (0.6f + 0.4f * Mathf.Sin(t * 2 * Mathf.PI * 8.5f)); }
            var r = new Rng(98);
            for (int k = 0; k < 11; k++) { float f = 175 + (r.Next() * 0.5f + 0.5f) * 90; AddAt(d, Tone(0.16f, t => f - t * 160, t => Mathf.Exp(-t * 30), 0.4f), 0.05f + k * 0.15f + r.Next() * 0.03f, 0.34f); }
            Normalize(d, 0.7f); return Clip("barrels", d);
        }

        /// <summary>Something coming down from very high up.</summary>
        public static Sound Falling()
        {
            var d = Tone(1.5f, t => Mathf.Lerp(2300, 330, Mathf.Pow(t / 1.5f, 0.8f)) * (1 + Mathf.Sin(t * 60) * 0.01f), t => Mathf.Min(1, t * 5) * Mathf.Clamp01((1.5f - t) * 14) * (0.4f + 0.6f * t / 1.5f), 0.1f);
            Normalize(d, 0.28f); return Clip("falling", d);
        }

        public static Sound Boom()
        {
            var d = Noise(1.6f, 99); LowPass(d, 260);
            for (int i = 0; i < d.Length; i++) d[i] *= Mathf.Exp(-i / (float)Rate * 3.6f);
            AddAt(d, Tone(0.9f, t => 74 - t * 34, t => Mathf.Exp(-t * 5), 0.3f), 0, 0.5f);
            Normalize(d, 0.85f); return Clip("boom", d);
        }

        public static Sound Pop()
        {
            var d = Tone(0.1f, t => 420 + t * 5200, t => Mathf.Exp(-t * 42) * Mathf.Min(1, t * 900));
            Normalize(d, 0.32f); return Clip("pop", d);
        }

        /// <summary>"Yoo-hoo": how one person calls another over.</summary>
        public static Sound Hail()
        {
            var d = Buffer(0.75f);
            AddAt(d, Tone(0.24f, t => 1046 + Mathf.Sin(t * 40) * 9, t => Hump(t, 0.24f), 0.1f), 0);
            AddAt(d, Tone(0.42f, t => 830 + Mathf.Sin(t * 40) * 8, t => Hump(t, 0.42f), 0.1f), 0.28f);
            Normalize(d, 0.34f); return Clip("hail", d);
        }

        /// <summary>A jig nobody can stand still to: a fiddle line over a drum, two rounds.</summary>
        public static Sound Jig()
        {
            const float Beat = 0.142f;
            // degrees of a D major scale, 6/8, sixteen bars of three quavers
            int[] tune = { 0, 2, 4, 7, 4, 2, 1, 3, 5, 8, 5, 3, 2, 4, 7, 9, 7, 4, 5, 3, 1, 0, 0, -99, 7, 9, 11, 9, 7, 4, 5, 7, 9, 7, 5, 3, 4, 2, 0, 2, 4, 7, 5, 3, 1, 0, 0, -99 };
            int[] steps = { 0, 2, 4, 5, 7, 9, 11 };
            var d = Buffer(tune.Length * Beat);
            void Put(float[] what, float at, float gain) { int s0 = (int)(at * Rate); for (int i = 0; i < what.Length; i++) d[(s0 + i) % d.Length] += what[i] * gain; }
            for (int n = 0; n < tune.Length; n++)
            {
                if (tune[n] > -50)
                {
                    int g = tune[n];
                    float f = 587.33f * Mathf.Pow(2, (steps[g % 7] + 12 * (g / 7)) / 12f), ph = 0;
                    int s0 = (int)(n * Beat * Rate), len = (int)(Beat * 1.05f * Rate);
                    for (int i = 0; i < len; i++)
                    {
                        float t = i / (float)Rate; ph += f * (1 + Mathf.Sin(t * 36) * 0.006f) * 2 * Mathf.PI / Rate;
                        d[(s0 + i) % d.Length] += (Saw(ph) * 0.5f + Mathf.Sin(ph) * 0.5f) * Mathf.Min(1, t * 90) * Mathf.Clamp01((len - i) / (0.03f * Rate)) * (n % 3 == 0 ? 0.6f : 0.42f);
                    }
                }
                if (n % 3 == 0) Put(Tone(0.2f, t => (n % 6 == 0 ? 105 : 150) - t * 160, t => Mathf.Exp(-t * 20)), n * Beat, 0.9f);
                else if (n % 3 == 2) { var c = Noise(0.05f, (uint)(120 + n)); HighPass(c, 2500); for (int i = 0; i < c.Length; i++) c[i] *= Mathf.Exp(-i / (float)Rate * 70); Put(c, n * Beat, 0.35f); }
            }
            LowPass(d, 4200);
            Normalize(d, 0.42f); return Clip("jig", d);
        }
    }
}
