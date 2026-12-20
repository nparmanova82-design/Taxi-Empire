using System;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    public enum WiperMode { Off, Slow, Fast }

    /// <summary>Two blades on the windscreen. The glass shader reads the same phase, so it is wiped exactly where they pass.</summary>
    public sealed class WiperController : MonoBehaviour
    {
        private static readonly int WiperState = Shader.PropertyToID("_WiperState");

        public Transform[] arms = Array.Empty<Transform>();
        public float restAngle = 4f, endAngle = 102f;
        public float slowPeriod = 1.9f, fastPeriod = 0.95f;

        private float phase, stopped = 1000f, period = 1.9f;

        public WiperMode Mode { get; private set; }
        public bool Moving { get; private set; }

        /// <summary>The blades just changed direction: time for a swish.</summary>
        public event Action Swept;

        public void Next() => Mode = (WiperMode)(((int)Mode + 1) % 3);

        public void SetMode(WiperMode mode) => Mode = mode;

        private void Update()
        {
            if (Mode != WiperMode.Off)
            {
                // change speed only at rest, so the blades never jump
                if (!Moving || phase < 0.02f) period = Mode == WiperMode.Fast ? fastPeriod : slowPeriod;
                Moving = true;
            }
            if (Moving)
            {
                float before = phase;
                phase += Time.deltaTime / period;
                stopped = 0f;
                if (before < 0.5f && phase >= 0.5f) Swept?.Invoke();
                if (phase >= 1f)
                {
                    Swept?.Invoke();
                    phase = Mode == WiperMode.Off ? 0f : phase - 1f;
                    Moving = Mode != WiperMode.Off;
                }
            }
            else stopped += Time.deltaTime;

            float angle = Mathf.Lerp(restAngle, endAngle, 0.5f - 0.5f * Mathf.Cos(phase * 2f * Mathf.PI));
            foreach (Transform arm in arms) arm.localRotation = Quaternion.Euler(0f, 0f, angle);
            Shader.SetGlobalVector(WiperState, new Vector4(phase, period, stopped, Moving ? 1f : 0f));
        }
    }
}
