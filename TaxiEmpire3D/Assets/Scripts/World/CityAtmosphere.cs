using System.Collections.Generic;
using TaxiEmpire.City;
using TaxiEmpire.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace TaxiEmpire.World
{
    /// <summary>Real lights under the nearest street lamps, and reflections that follow the player.</summary>
    public sealed class CityAtmosphere : MonoBehaviour
    {
        public Transform focus;
        public Light[] lampLights = System.Array.Empty<Light>();
        public ReflectionProbe probe;
        public float lampIntensity = 42f;
        [Tooltip("Layer of the light patches that only exist at night")]
        public int nightLayer;

        private readonly List<(float distance, int index)> nearest = new();
        private Camera view;
        private float nextProbe, probeNight = -1f, probeRain = -1f;
        private Vector3 probeAt;

        private void Start() => view = Camera.main;

        private void LateUpdate()
        {
            float night = TimeOfDay.Instance.Night;
            if (view != null)
            {
                int bit = 1 << nightLayer;
                view.cullingMask = night > 0.02f ? view.cullingMask | bit : view.cullingMask & ~bit;
            }
            int wanted = GameSettings.Graphics switch { GraphicsLevel.Low => 2, GraphicsLevel.Medium => 4, _ => lampLights.Length };
            PlaceLamps(night > 0.03f ? Mathf.Min(wanted, lampLights.Length) : 0, lampIntensity * night);
            UpdateProbe(night);
        }

        private void PlaceLamps(int count, float power)
        {
            nearest.Clear();
            Vector3 center = focus.position + focus.forward * 14f;
            Vector3[] lamps = CityMap.Instance.lamps;
            if (count > 0)
                for (int k = 0; k < lamps.Length; k++)
                {
                    float d = (lamps[k] - center).sqrMagnitude;
                    if (d < 70f * 70f) nearest.Add((d, k));
                }
            nearest.Sort((a, b) => a.distance.CompareTo(b.distance));
            // the farthest lights fade out before the next lamp takes over, so none of them pops
            float reach = count < nearest.Count ? Mathf.Sqrt(nearest[count].distance) : 70f;
            for (int k = 0; k < lampLights.Length; k++)
            {
                bool on = k < count && k < nearest.Count;
                if (lampLights[k].enabled != on) lampLights[k].enabled = on;
                if (!on) continue;
                lampLights[k].transform.position = lamps[nearest[k].index];
                lampLights[k].intensity = power * Mathf.SmoothStep(0f, 1f, (reach - Mathf.Sqrt(nearest[k].distance)) / 10f);
            }
        }

        private void UpdateProbe(float night)
        {
            WeatherSystem weather = WeatherSystem.Instance;
            float wet = weather.Overcast + weather.Fog;
            float interval = GameSettings.Graphics switch { GraphicsLevel.Low => 12f, GraphicsLevel.Medium => 4f, _ => 1.2f };
            bool moved = (focus.position - probeAt).sqrMagnitude > 64f;
            bool changed = Mathf.Abs(night - probeNight) > 0.04f || Mathf.Abs(wet - probeRain) > 0.05f;
            if (Time.unscaledTime < nextProbe || (!moved && !changed)) return;
            nextProbe = Time.unscaledTime + interval;
            (probeNight, probeRain, probeAt) = (night, wet, focus.position);
            probe.transform.position = focus.position + Vector3.up * 2.2f;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.RenderProbe();
        }
    }
}
