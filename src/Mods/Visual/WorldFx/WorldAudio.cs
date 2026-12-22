using UnityEngine;

namespace NonsenseMenu.Mods.Visual.World
{
    /// <summary>
    /// Procedurally generated ambience so the mod ships no audio files:
    /// a rain bed (filtered noise plus droplet ticks), a wind bed for snow and
    /// a thunder clap (crack followed by a long low rumble).
    /// </summary>
    internal static class WorldAudio
    {
        private const int Rate = 44100;

        private static AudioClip _rain;
        private static AudioClip _wind;
        private static AudioClip _thunder;
        private static AudioClip _thunderFar;

        internal static AudioClip Rain
        {
            get { return _rain != null ? _rain : (_rain = BuildRain()); }
        }

        internal static AudioClip Wind
        {
            get { return _wind != null ? _wind : (_wind = BuildWind()); }
        }

        internal static AudioClip Thunder(bool far)
        {
            if (far) return _thunderFar != null ? _thunderFar : (_thunderFar = BuildThunder(7, 0.25f));
            return _thunder != null ? _thunder : (_thunder = BuildThunder(3, 1f));
        }

        private static AudioClip BuildRain()
        {
            const float seconds = 6f;
            int fade = Rate / 4;
            int count = (int)(Rate * seconds) + fade;
            var data = new float[count];
            var random = new System.Random(1337);

            float lp = 0f, lp2 = 0f, hp = 0f, prev = 0f;
            for (int i = 0; i < count; i++)
            {
                float white = (float)(random.NextDouble() * 2.0 - 1.0);
                // Soft hiss: band-limited noise.
                lp += 0.35f * (white - lp);
                lp2 += 0.08f * (white - lp2);
                hp = 0.97f * (hp + lp - prev);
                prev = lp;
                data[i] = hp * 0.32f + lp2 * 0.22f;
            }

            // Droplet ticks: short decaying blips scattered through the loop.
            int drops = (int)(seconds * 140f);
            for (int d = 0; d < drops; d++)
            {
                int start = random.Next(count);
                float amp = 0.05f + (float)random.NextDouble() * 0.16f;
                float freq = 1800f + (float)random.NextDouble() * 4200f;
                int length = 180 + random.Next(500);
                for (int j = 0; j < length; j++)
                {
                    int index = (start + j) % count;
                    float env = Mathf.Exp(-j / (length * 0.22f));
                    data[index] += Mathf.Sin(j * freq * 2f * Mathf.PI / Rate) * amp * env;
                }
            }

            float[] loop = Seam(data, fade);
            Normalize(loop, 0.7f);
            AudioClip clip = AudioClip.Create("NonsenseRain", loop.Length, 1, Rate, false);
            clip.SetData(loop, 0);
            return clip;
        }

        private static AudioClip BuildWind()
        {
            const float seconds = 8f;
            int fade = Rate / 2;
            int count = (int)(Rate * seconds) + fade;
            var data = new float[count];
            var random = new System.Random(4242);

            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < count; i++)
            {
                float white = (float)(random.NextDouble() * 2.0 - 1.0);
                lp += 0.02f * (white - lp);
                lp2 += 0.006f * (white - lp2);
                float t = i / (float)Rate;
                // Two slow gust cycles that loop exactly over the clip length.
                float gust = 0.55f + 0.30f * Mathf.Sin(t * 2f * Mathf.PI / seconds) +
                             0.15f * Mathf.Sin(t * 6f * Mathf.PI / seconds + 1.3f);
                data[i] = (lp * 2.2f + lp2 * 3f) * gust;
            }

            float[] loop = Seam(data, fade);
            Normalize(loop, 0.6f);
            AudioClip clip = AudioClip.Create("NonsenseWind", loop.Length, 1, Rate, false);
            clip.SetData(loop, 0);
            return clip;
        }

        private static AudioClip BuildThunder(int seed, float crack)
        {
            const float seconds = 5f;
            int count = (int)(Rate * seconds);
            var data = new float[count];
            var random = new System.Random(seed);

            float lp = 0f, lp2 = 0f, rumbleLp = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                float white = (float)(random.NextDouble() * 2.0 - 1.0);
                lp += 0.25f * (white - lp);
                lp2 += 0.012f * (white - lp2);
                rumbleLp += 0.004f * (lp2 - rumbleLp);

                // Sharp crack in the first ~150 ms.
                float crackEnv = crack * Mathf.Exp(-t * 22f);
                // Rumble swells, then rolls off with a few lumpy surges.
                float rumbleEnv = Mathf.Clamp01(t * 3f) * Mathf.Exp(-t * 0.75f) *
                                  (0.75f + 0.25f * Mathf.Sin(t * 5.1f + seed) * Mathf.Sin(t * 2.3f));

                data[i] = lp * crackEnv * 0.9f + (lp2 * 6f + rumbleLp * 18f) * rumbleEnv;
            }

            // Fade the tail out completely.
            int tail = Rate / 2;
            for (int i = 0; i < tail; i++) data[count - 1 - i] *= i / (float)tail;

            Normalize(data, 0.95f);
            AudioClip clip = AudioClip.Create("NonsenseThunder" + seed, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Makes a seamless loop: the buffer holds <paramref name="fade"/> extra
        /// samples past the loop end, which are crossfaded into the start, so the
        /// last kept sample flows straight into the first one.
        /// </summary>
        private static float[] Seam(float[] data, int fade)
        {
            int count = data.Length - fade;
            var loop = new float[count];
            System.Array.Copy(data, loop, count);
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                loop[i] = data[i] * k + data[count + i] * (1f - k);
            }
            return loop;
        }

        private static void Normalize(float[] data, float peak)
        {
            float max = 0.0001f;
            for (int i = 0; i < data.Length; i++)
            {
                float a = data[i] < 0f ? -data[i] : data[i];
                if (a > max) max = a;
            }
            float k = peak / max;
            for (int i = 0; i < data.Length; i++) data[i] *= k;
        }
    }
}
