using UnityEngine;

namespace TaxiEmpire.Audio
{
    /// <summary>Small sound generator, so the game needs no audio files yet.</summary>
    internal static class Synth
    {
        public const int Rate = 22050;

        /// <summary>A burst of noise that dies away.</summary>
        public static AudioClip Burst(string name, float seconds, float decay, float gain, float brightness = 0.45f)
        {
            var random = new System.Random(7);
            float[] data = new float[Mathf.CeilToInt(seconds * Rate)];
            float smooth = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                smooth = Mathf.Lerp(smooth, (float)random.NextDouble() * 2f - 1f, brightness);
                data[i] = smooth * gain * Mathf.Exp(-decay * i / Rate);
            }
            return Build(name, data);
        }

        /// <summary>Endless noise; the end is blended into the beginning so the loop is not heard.</summary>
        public static AudioClip NoiseLoop(string name, float seconds, float brightness, float crackle, float gain)
        {
            var random = new System.Random(11);
            int length = Mathf.CeilToInt(seconds * Rate), fade = Rate / 2;
            float[] raw = new float[length + fade];
            float smooth = 0f, drop = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                smooth = Mathf.Lerp(smooth, (float)random.NextDouble() * 2f - 1f, brightness);
                if (random.NextDouble() < crackle) drop = (float)random.NextDouble() * 2f - 1f;
                drop *= 0.93f;
                raw[i] = (smooth + drop * 0.8f) * gain;
            }
            float[] data = new float[length];
            for (int i = 0; i < length; i++)
                data[i] = i < fade ? Mathf.Lerp(raw[length + i], raw[i], i / (float)fade) : raw[i];
            return Build(name, data);
        }

        /// <summary>Rubber dragged over asphalt: a low rough hiss.</summary>
        public static AudioClip TyreScrub()
        {
            var random = new System.Random(21);
            const int length = Rate * 4, fade = Rate / 2;
            float[] raw = new float[length + fade];
            float low = 0f, lower = 0f, grain = 1f, wish = 1f;
            var body = new Resonator(420f, 1.6f);
            for (int i = 0; i < raw.Length; i++)
            {
                float noise = (float)random.NextDouble() * 2f - 1f;
                if (i % 260 == 0) wish = 0.55f + 0.45f * (float)random.NextDouble();
                grain += (wish - grain) * 0.01f;
                low += (noise - low) * 0.22f;
                lower += (low - lower) * 0.22f;
                raw[i] = (lower * 0.9f + body.Next(noise) * 0.55f) * grain;
            }
            return Build("TyreScrub", Loop(raw, length, 0.6f));
        }

        /// <summary>
        /// The song of a sliding tyre: a soft reedy note whose pitch keeps wandering and trembling, as rubber sticks and slips,
        /// half hidden in noise of the same colour. No pure tones, so it does not whistle.
        /// </summary>
        public static AudioClip TyreSqueal()
        {
            var random = new System.Random(5);
            const int length = Rate * 5, fade = Rate / 2;
            float[] raw = new float[length + fade];
            var note = new[] { new Voicing(random, 610f), new Voicing(random, 742f) };   // two tyres never sing the same note
            var colour = new[] { new Resonator(650f, 9f), new Resonator(1290f, 7f), new Resonator(1980f, 5f) };
            float smooth = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float noise = (float)random.NextDouble() * 2f - 1f;
                float reeds = note[0].Next() + 0.7f * note[1].Next();
                float air = colour[0].Next(noise) + 0.55f * colour[1].Next(noise) + 0.28f * colour[2].Next(noise);
                float sum = (float)System.Math.Tanh(reeds * 0.55f + air * 1.1f);
                smooth += (sum - smooth) * 0.55f;   // no sharp edge
                raw[i] = smooth;
            }
            return Build("TyreSqueal", Loop(raw, length, 0.6f));
        }

        /// <summary>One rubbing tyre: a note with a few overtones and an unsteady pitch and strength.</summary>
        private sealed class Voicing
        {
            private readonly System.Random random;
            private readonly float pitch;
            private float drift, driftWish, tremble, strength = 1f, strengthWish = 1f;
            private double phase;
            private int i;

            public Voicing(System.Random random, float pitch) => (this.random, this.pitch) = (random, pitch);

            private float Any => (float)random.NextDouble() * 2f - 1f;

            public float Next()
            {
                if (i % 2600 == 0) driftWish = Any * 0.07f;
                if (i % 1500 == 0) strengthWish = 0.45f + 0.55f * (float)random.NextDouble();
                i++;
                drift += (driftWish - drift) * 0.0006f;
                strength += (strengthWish - strength) * 0.0012f;
                tremble += (Any * 0.35f - tremble) * 0.012f;
                phase += pitch * (1f + drift + tremble) / Rate;
                phase -= System.Math.Floor(phase);
                float w = (float)(phase * 2.0 * System.Math.PI);
                return (Mathf.Sin(w) + 0.42f * Mathf.Sin(2f * w + 0.6f) + 0.20f * Mathf.Sin(3f * w + 1.1f) + 0.08f * Mathf.Sin(4f * w)) * strength;
            }
        }

        /// <summary>A band-pass filter that lets one colour of the noise through.</summary>
        private struct Resonator
        {
            private readonly float a, b1, b2;
            private float x1, x2, y1, y2;

            public Resonator(float hertz, float narrow)
            {
                float w = 2f * Mathf.PI * hertz / Rate, alpha = Mathf.Sin(w) / (2f * narrow), a0 = 1f + alpha;
                (a, b1, b2) = (alpha / a0, -2f * Mathf.Cos(w) / a0, (1f - alpha) / a0);
                x1 = x2 = y1 = y2 = 0f;
            }

            public float Next(float x)
            {
                float y = a * (x - x2) - b1 * y1 - b2 * y2;
                (x2, x1, y2, y1) = (x1, x, y1, y);
                return y;
            }
        }

        /// <summary>Blends the spare end into the beginning and brings the sound to a given peak.</summary>
        private static float[] Loop(float[] raw, int length, float peak)
        {
            int fade = raw.Length - length;
            float[] data = new float[length];
            float top = 0.001f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)fade;
                data[i] = i < fade ? raw[length + i] * Mathf.Cos(t * Mathf.PI * 0.5f) + raw[i] * Mathf.Sin(t * Mathf.PI * 0.5f) : raw[i];
                top = Mathf.Max(top, Mathf.Abs(data[i]));
            }
            for (int i = 0; i < length; i++) data[i] *= peak / top;
            return data;
        }

        /// <summary>A side window bursting: a crack and a shower of little pieces falling on the road.</summary>
        public static AudioClip BrokenGlass()
        {
            var random = new System.Random(31);
            var data = new float[Rate * 3 / 2];
            for (int i = 0; i < Rate / 12; i++) data[i] = ((float)random.NextDouble() * 2f - 1f) * Mathf.Exp(-i / 260f) * 0.8f;
            for (int n = 0; n < 240; n++)
            {
                float when = Mathf.Pow((float)random.NextDouble(), 2.2f) * 1.1f, note = Mathf.Lerp(2600f, 9000f, (float)random.NextDouble());
                float loud = 0.22f * Mathf.Exp(-when * 2.6f) * (0.3f + (float)random.NextDouble()), fade = Mathf.Lerp(90f, 260f, (float)random.NextDouble());
                int from = (int)(when * Rate);
                for (int i = 0; i < Rate / 12 && from + i < data.Length; i++)
                    data[from + i] += Mathf.Sin(2f * Mathf.PI * note * i / Rate) * Mathf.Exp(-fade * i / Rate) * loud;
            }
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
            return Build("BrokenGlass", data);
        }

        /// <summary>The little motor in the door that moves the window.</summary>
        public static AudioClip WindowMotor()
        {
            var random = new System.Random(33);
            var data = new float[Rate];
            float low = 0f;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < data.Length; i++)
                {
                    float w = 2f * Mathf.PI * i / Rate;
                    low += ((float)random.NextDouble() * 2f - 1f - low) * 0.18f;
                    data[i] = (Mathf.Sin(w * 142f) * 0.30f + Mathf.Sin(w * 284f + 0.6f) * 0.16f + Mathf.Sin(w * 568f) * 0.06f) * (0.86f + 0.14f * Mathf.Sin(w * 23f)) + low * 0.34f;
                }
            return Build("WindowMotor", data);
        }

        public static AudioClip Swish()
        {
            var random = new System.Random(3);
            float[] data = new float[Rate / 3];
            float smooth = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)data.Length;
                smooth = Mathf.Lerp(smooth, (float)random.NextDouble() * 2f - 1f, 0.12f + 0.14f * t);
                data[i] = smooth * Mathf.Sin(t * Mathf.PI) * 0.9f + 0.05f * Mathf.Sin(i * 0.19f) * Mathf.Sin(t * Mathf.PI);
            }
            return Build("Swish", data);
        }

        public static AudioClip Chime(params float[] notes)
        {
            int step = Rate / 9;
            float[] data = new float[step * notes.Length + Rate / 2];
            for (int n = 0; n < notes.Length; n++)
                for (int i = n * step; i < data.Length; i++)
                {
                    float t = (i - n * step) / (float)Rate;
                    data[i] += Mathf.Sin(2f * Mathf.PI * notes[n] * t) * Mathf.Exp(-7f * t) * 0.35f;
                }
            return Build("Chime", data);
        }

        public static AudioClip Build(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
