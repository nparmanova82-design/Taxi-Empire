using System;
using TaxiEmpire.Core;
using UnityEngine;

namespace TaxiEmpire.World
{
    public enum WeatherKind { Clear, Cloudy, Rain, Fog }

    /// <summary>Smoothly moves between weather states; wets the streets and the windscreen.</summary>
    [DefaultExecutionOrder(-75)]
    public sealed class WeatherSystem : MonoBehaviour
    {
        private static readonly int Wetness = Shader.PropertyToID("_Wetness");
        private static readonly int RainAmount = Shader.PropertyToID("_RainAmount");
        private static readonly int GlassRain = Shader.PropertyToID("_GlassRain");
        private static readonly int GlassWet = Shader.PropertyToID("_GlassWet");
        private static readonly int WetNoise = Shader.PropertyToID("_WetNoise");

        public static WeatherSystem Instance { get; private set; }

        public Texture2D noise;
        public ParticleSystem rainDrops;
        public float maxDrops = 2600f;

        private float nextChange;
        private Transform view;

        public WeatherKind Kind { get; private set; }
        /// <summary>When on, the weather changes by itself every few minutes.</summary>
        public bool Automatic { get; set; } = true;
        public float Overcast { get; private set; } = 0.12f;
        public float Rain { get; private set; }
        public float Fog { get; private set; }
        public float GroundWetness { get; private set; }
        public float WindscreenWater { get; private set; }
        /// <summary>Tyre grip on the current surface.</summary>
        public float Grip => Mathf.Lerp(1f, 0.80f, GroundWetness);

        public event Action<WeatherKind> Changed;

        /// <param name="instant">Skips the transition, for menus and loading.</param>
        public void Set(WeatherKind kind, bool instant = false)
        {
            Kind = kind;
            nextChange = Time.time + UnityEngine.Random.Range(150f, 300f);
            if (instant)
            {
                (Overcast, Rain, Fog) = Goal(kind);
                GroundWetness = WindscreenWater = Rain;
                Publish();
            }
            Changed?.Invoke(kind);
        }

        private void Awake()
        {
            Instance = this;
            Shader.SetGlobalTexture(WetNoise, noise);
            Publish();
        }

        private void Start()
        {
            view = Camera.main != null ? Camera.main.transform : null;
            nextChange = Time.time + 240f;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Shader.SetGlobalFloat(Wetness, 0f);
            Shader.SetGlobalFloat(GlassWet, 0f);
        }

        private static (float overcast, float rain, float fog) Goal(WeatherKind kind) => kind switch
        {
            WeatherKind.Cloudy => (0.85f, 0f, 0f), WeatherKind.Rain => (1f, 1f, 0.05f), WeatherKind.Fog => (0.7f, 0f, 1f), _ => (0.12f, 0f, 0f),
        };

        private void Update()
        {
            if (Automatic && Time.time > nextChange)
            {
                float roll = UnityEngine.Random.value;
                Set(roll < 0.42f ? WeatherKind.Clear : roll < 0.68f ? WeatherKind.Cloudy : roll < 0.92f ? WeatherKind.Rain : WeatherKind.Fog);
            }

            float dt = Time.deltaTime;
            (float overcast, float rain, float fog) = Goal(Kind);
            Overcast = Mathf.MoveTowards(Overcast, overcast, dt / 7f);
            // rain starts only once the clouds have gathered
            Rain = Mathf.MoveTowards(Rain, Overcast > 0.7f ? rain : 0f, dt / 6f);
            Fog = Mathf.MoveTowards(Fog, fog, dt / 9f);
            GroundWetness = Mathf.MoveTowards(GroundWetness, Rain > 0.05f ? 1f : 0f, dt / (Rain > 0.05f ? 14f : 55f));
            WindscreenWater = Mathf.MoveTowards(WindscreenWater, Rain, dt / (Rain > WindscreenWater ? 5f : 22f));
            Publish();

            if (rainDrops == null) return;
            ParticleSystem.EmissionModule emission = rainDrops.emission;
            float quality = GameSettings.Graphics switch { GraphicsLevel.Low => 0.35f, GraphicsLevel.Medium => 0.65f, _ => 1f };
            emission.rateOverTime = Rain * maxDrops * quality;
            if (view != null) rainDrops.transform.position = view.position + Flat(view.forward) * 7f + Vector3.up * 11f;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z).normalized;

        private void Publish()
        {
            Shader.SetGlobalFloat(Wetness, GroundWetness);
            Shader.SetGlobalFloat(RainAmount, Rain);
            Shader.SetGlobalFloat(GlassRain, Rain);
            Shader.SetGlobalFloat(GlassWet, WindscreenWater);
        }
    }
}
