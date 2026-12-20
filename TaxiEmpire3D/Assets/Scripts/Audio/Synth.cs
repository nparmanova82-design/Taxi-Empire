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
