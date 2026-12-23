using System;
using TaxiEmpire.Core;
using UnityEngine;

namespace TaxiEmpire.World
{
    public enum WeatherKind { Clear, Cloudy, Rain, Fog, Snow }

    /// <summary>Smoothly moves between weather states; wets the streets and the windscreen.</summary>
    [DefaultExecutionOrder(-75)]
    public sealed class WeatherSystem : MonoBehaviour
    {
        private static readonly int Wetness = Shader.PropertyToID("_Wetness");
        private static readonly int RainAmount = Shader.PropertyToID("_RainAmount");
        private static readonly int GlassRain = Shader.PropertyToID("_GlassRain");
        private static readonly int GlassWet = Shader.PropertyToID("_GlassWet");
        private static readonly int WetNoise = Shader.PropertyToID("_WetNoise");
        private static readonly int SnowId = Shader.PropertyToID("_Snow");

        public static WeatherSystem Instance { get; private set; }

        public Texture2D noise;
        public ParticleSystem rainDrops;
        public float maxDrops = 2600f;
        public ParticleSystem snowFlakes;
        public float maxFlakes = 1500f;

        /// <summary>Today's date, for snow in winter; tests move it.</summary>
        public static Func<DateTime> Today = () => DateTime.Now.Date;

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
        /// <summary>How hard it snows, and how much snow lies on the ground (0..1).</summary>
        public float Snowfall { get; private set; }
        public float SnowCover { get; private set; }
        /// <summary>Tyre grip on the current surface.</summary>
        public float Grip => Mathf.Min(Mathf.Lerp(1f, 0.80f, GroundWetness), Mathf.Lerp(1f, 0.70f, SnowCover));
        public static bool Winter => Today().Month is 12 or 1 or 2;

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
                Snowfall = SnowCover = kind == WeatherKind.Snow ? 1f : 0f;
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
            Shader.SetGlobalFloat(SnowId, 0f);
        }

        private static (float overcast, float rain, float fog) Goal(WeatherKind kind) => kind switch
        {
            WeatherKind.Cloudy => (0.85f, 0f, 0f), WeatherKind.Rain => (1f, 1f, 0.05f), WeatherKind.Fog => (0.7f, 0f, 1f),
            WeatherKind.Snow => (0.9f, 0f, 0.3f), _ => (0.12f, 0f, 0f),
        };

        private void Update()
        {
            if (Automatic && Time.time > nextChange)
            {
                float roll = UnityEngine.Random.value;
                // in winter it snows instead of raining
                WeatherKind wet = Winter ? WeatherKind.Snow : WeatherKind.Rain;
                Set(roll < 0.40f ? WeatherKind.Clear : roll < 0.64f ? WeatherKind.Cloudy : roll < 0.92f ? wet : WeatherKind.Fog);
            }

            float dt = Time.deltaTime;
            (float overcast, float rain, float fog) = Goal(Kind);
            Overcast = Mathf.MoveTowards(Overcast, overcast, dt / 7f);
            // rain starts only once the clouds have gathered
            Rain = Mathf.MoveTowards(Rain, Overcast > 0.7f ? rain : 0f, dt / 6f);
            Fog = Mathf.MoveTowards(Fog, fog, dt / 9f);
            GroundWetness = Mathf.MoveTowards(GroundWetness, Rain > 0.05f ? 1f : 0f, dt / (Rain > 0.05f ? 14f : 55f));
            WindscreenWater = Mathf.MoveTowards(WindscreenWater, Rain, dt / (Rain > WindscreenWater ? 5f : 22f));
            Snowfall = Mathf.MoveTowards(Snowfall, Kind == WeatherKind.Snow && Overcast > 0.6f ? 1f : 0f, dt / 6f);
            // snow settles in about a minute and takes a few minutes to melt
            SnowCover = Mathf.MoveTowards(SnowCover, Snowfall > 0.05f ? 1f : 0f, dt / (Snowfall > 0.05f ? 60f : 200f));
            Publish();

            float quality = GameSettings.Graphics switch { GraphicsLevel.Low => 0.35f, GraphicsLevel.Medium => 0.65f, _ => 1f };
            if (snowFlakes != null)
            {
                ParticleSystem.EmissionModule flakes = snowFlakes.emission;
                flakes.rateOverTime = Snowfall * maxFlakes * quality;
                if (view != null) snowFlakes.transform.position = view.position + Flat(view.forward) * 6f + Vector3.up * 9f;
            }
            if (rainDrops == null) return;
            ParticleSystem.EmissionModule emission = rainDrops.emission;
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
            Shader.SetGlobalFloat(SnowId, SnowCover);
        }
    }
}
