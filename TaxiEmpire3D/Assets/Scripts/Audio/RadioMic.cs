using System;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace TaxiEmpire.Audio
{
    /// <summary>The player's microphone at 8 kHz, in the browser (TaxiMic.jslib) or through Unity elsewhere.</summary>
    public static class RadioMic
    {
        public const int Rate = 8000;

        public enum Status { Idle, Asking, Live, Refused }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int TaxiMic_Start();
        [DllImport("__Internal")] private static extern void TaxiMic_Stop();
        [DllImport("__Internal")] private static extern int TaxiMic_State();
        [DllImport("__Internal")] private static extern int TaxiMic_Read(float[] buffer, int max);

        public static Status State => TaxiMic_State() switch { 1 => Status.Asking, 2 => Status.Live, -1 => Status.Refused, _ => Status.Idle };
        public static bool Start() => TaxiMic_Start() == 1;
        public static void Stop() => TaxiMic_Stop();
        public static int Read(float[] buffer) => TaxiMic_Read(buffer, buffer.Length);
#else
        private const int DeviceRate = 16000;
        private static AudioClip clip;
        private static int readAt;
        private static float[] scratch = Array.Empty<float>();

        public static Status State => Microphone.devices.Length == 0 ? Status.Refused : clip != null ? Status.Live : Status.Idle;

        public static bool Start()
        {
            if (Microphone.devices.Length == 0) return false;
            if (clip == null)
            {
                clip = Microphone.Start(null, true, 4, DeviceRate);
                readAt = 0;
            }
            return clip != null;
        }

        public static void Stop()
        {
            if (clip == null) return;
            Microphone.End(null);
            UnityEngine.Object.Destroy(clip);
            clip = null;
        }

        /// <summary>Copies what was recorded since the last call, halved to 8 kHz.</summary>
        public static int Read(float[] buffer)
        {
            if (clip == null) return 0;
            int at = Microphone.GetPosition(null);
            int available = (at - readAt + clip.samples) % clip.samples;
            available = Mathf.Min(available, buffer.Length * 2) & ~1;
            if (available <= 0) return 0;
            if (scratch.Length < available) scratch = new float[available];
            if (readAt + available <= clip.samples) clip.GetData(scratch, readAt);
            else
            {
                var head = new float[clip.samples - readAt];
                var tail = new float[available - head.Length];
                clip.GetData(head, readAt);
                clip.GetData(tail, 0);
                head.CopyTo(scratch, 0);
                tail.CopyTo(scratch, head.Length);
            }
            readAt = (readAt + available) % clip.samples;
            for (int k = 0; k < available / 2; k++) buffer[k] = (scratch[2 * k] + scratch[2 * k + 1]) * 0.5f;
            return available / 2;
        }
#endif

        // ------------------------------------------------------------ G.711 mu-law: one byte a sample
        public static byte Encode(float sample)
        {
            int pcm = Mathf.Clamp((int)(sample * 32767f), -32635, 32635);
            int sign = pcm < 0 ? 0x80 : 0;
            if (sign != 0) pcm = -pcm;
            pcm += 0x84;
            int exponent = 7;
            for (int mask = 0x4000; (pcm & mask) == 0 && exponent > 0; mask >>= 1) exponent--;
            int mantissa = (pcm >> (exponent + 3)) & 0x0F;
            return (byte)~(sign | (exponent << 4) | mantissa);
        }

        public static float Decode(byte value)
        {
            int u = ~value & 0xFF;
            int sign = u & 0x80, exponent = (u >> 4) & 0x07, mantissa = u & 0x0F;
            int pcm = ((mantissa << 3) + 0x84) << exponent;
            pcm -= 0x84;
            return (sign != 0 ? -pcm : pcm) / 32768f;
        }
    }
}
