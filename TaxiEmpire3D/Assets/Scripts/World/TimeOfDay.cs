using System;
using UnityEngine;

namespace TaxiEmpire.World
{
    /// <summary>Clock, sun, sky, fog and everything that glows after dark.</summary>
    [DefaultExecutionOrder(-70)]
    public sealed class TimeOfDay : MonoBehaviour
    {
        [Serializable]
        public struct GlowMaterial
        {
            public Material material;
            public Color color;        // linear, full strength at night
            [Range(0f, 1f)] public float dayShare;
        }

        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int NightGlow = Shader.PropertyToID("_NightGlow");
        private static readonly int RainSky = Shader.PropertyToID("_RainSkyColor");

        public static TimeOfDay Instance { get; private set; }

        public Light sun;
        public Material sky;
        public GlowMaterial[] glow = Array.Empty<GlowMaterial>();
        [Tooltip("Game minutes per real second")]
        public float flow = 1f;
        [SerializeField, Range(0f, 24f)] private float hour = 15.5f;

        private float shownNight = -1f;
        private Material skyCopy;
        private Color[] originalGlow;

        public bool Flowing { get; set; } = true;
        /// <summary>0..24.</summary>
        public float Hour => hour;
        /// <summary>0 by day, 1 in full darkness.</summary>
        public float Night { get; private set; }
        public float SunHeight { get; private set; }
        public string Clock => $"{(int)hour:00}:{(int)(hour * 60f) % 60:00}";

        public void SetHour(float value)
        {
            hour = Mathf.Repeat(value, 24f);
            Apply();
        }

        private void Awake()
        {
            Instance = this;
            skyCopy = new Material(sky);
            RenderSettings.skybox = skyCopy;
            originalGlow = new Color[glow.Length];
            for (int k = 0; k < glow.Length; k++) originalGlow[k] = glow[k].material.GetColor(EmissionColor);
        }

        private void Start() => Apply();

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            // shared materials are project assets: leave them as they were
            for (int k = 0; k < glow.Length; k++)
                if (glow[k].material != null) glow[k].material.SetColor(EmissionColor, originalGlow[k]);
            Shader.SetGlobalFloat(NightGlow, 0f);
            Destroy(skyCopy);
        }

        private void Update()
        {
            if (Flowing) hour = Mathf.Repeat(hour + flow * Time.deltaTime / 60f, 24f);
            Apply();
        }

        private void Apply()
        {
            if (skyCopy == null) return;
            WeatherSystem weather = WeatherSystem.Instance;
            float overcast = weather != null ? weather.Overcast : 0f;
            float haze = weather != null ? weather.Fog : 0f;
            float rain = weather != null ? weather.Rain : 0f;

            // Sunrise about 5:40, sunset about 19:20, highest at 12:30.
            float turn = (hour - 12.5f) / 24f * 2f * Mathf.PI;
            Vector3 sunDir = new Vector3(Mathf.Sin(turn) * 0.94f, Mathf.Cos(turn) * 0.86f + 0.17f, -0.42f).normalized;
            SunHeight = Mathf.Asin(sunDir.y) * Mathf.Rad2Deg;
            float day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-7f, 14f, SunHeight));
            float golden = Mathf.Exp(-Mathf.Pow((SunHeight - 4f) / 8.5f, 2f)) * (1f - overcast * 0.85f);
            Night = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-5f, 8f, SunHeight - overcast * 2.5f));

            Color zenith = Mix3(new Color(0.006f, 0.010f, 0.026f), new Color(0.10f, 0.25f, 0.62f), new Color(0.13f, 0.20f, 0.42f), day, golden);
            Color horizon = Mix3(new Color(0.022f, 0.028f, 0.048f), new Color(0.50f, 0.66f, 0.86f), new Color(0.98f, 0.50f, 0.24f), day, golden);
            float grey = Mathf.Lerp(0.020f, Mathf.Lerp(0.52f, 0.34f, rain), day);
            var dull = new Color(grey * 0.95f, grey, grey * 1.07f);
            zenith = Color.Lerp(zenith, dull * 0.82f, Mathf.Max(overcast * 0.92f, haze));
            horizon = Color.Lerp(horizon, dull * 1.08f, Mathf.Max(overcast * 0.85f, haze));

            // One directional light plays the sun by day and the moon by night; it fades out between the two.
            bool isSun = SunHeight > -2.5f;
            float sunPower = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-2f, 12f, SunHeight));
            float moonPower = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-3f, -12f, SunHeight));
            Vector3 moonDir = new Vector3(-0.45f, 0.72f, 0.52f).normalized;
            Vector3 lightDir = isSun ? new Vector3(sunDir.x, Mathf.Max(sunDir.y, 0.06f), sunDir.z).normalized : moonDir;
            float dim = Mathf.Lerp(1f, 0.10f, Mathf.Max(overcast * 0.95f, haze));
            Color warm = Color.Lerp(new Color(1f, 0.95f, 0.87f), new Color(1f, 0.56f, 0.26f), golden);
            sun.transform.rotation = Quaternion.LookRotation(-lightDir);
            sun.color = isSun ? warm : new Color(0.55f, 0.68f, 1f);
            sun.intensity = (isSun ? Mathf.Lerp(0f, 2.5f, sunPower) : 0.16f * moonPower) * dim;
            sun.shadowStrength = Mathf.Lerp(0.90f, 0.6f, overcast);
            sun.shadows = sun.intensity > 0.02f ? LightShadows.Soft : LightShadows.None;

            // these three are read as gamma colours, the values here are linear light
            RenderSettings.ambientSkyColor = (Color.Lerp(new Color(0.045f, 0.058f, 0.095f), (zenith * 0.50f + horizon * 0.50f) * 1.35f, day) * Mathf.Lerp(1f, 1.25f, overcast)).gamma;
            RenderSettings.ambientEquatorColor = (Color.Lerp(new Color(0.040f, 0.044f, 0.060f), horizon * 0.70f + new Color(0.05f, 0.05f, 0.04f), day)).gamma;
            RenderSettings.ambientGroundColor = (Color.Lerp(new Color(0.030f, 0.028f, 0.030f), new Color(0.23f, 0.21f, 0.185f) + horizon * 0.06f, day)).gamma;

            RenderSettings.fogColor = Color.Lerp(horizon, zenith, 0.12f) * 0.94f;
            RenderSettings.fogStartDistance = Mathf.Lerp(Mathf.Lerp(150f, 25f, rain), 4f, haze);
            RenderSettings.fogEndDistance = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(900f, 720f, overcast), 420f, rain), 120f, haze);

            skyCopy.SetColor("_Zenith", zenith);
            skyCopy.SetColor("_Horizon", horizon);
            skyCopy.SetColor("_SunColor", warm * (1f - Mathf.Max(overcast * 0.97f, haze)) * Mathf.Clamp01(day * 1.5f));
            skyCopy.SetVector("_SunDir", sunDir);
            skyCopy.SetVector("_MoonDir", moonDir);
            skyCopy.SetColor("_CloudLight", Color.Lerp(Color.Lerp(new Color(0.030f, 0.036f, 0.052f), new Color(0.98f, 0.98f, 1f), day), horizon * 1.15f, golden * 0.75f) * Mathf.Lerp(1f, 0.60f, overcast));
            skyCopy.SetColor("_CloudShade", Color.Lerp(new Color(0.014f, 0.018f, 0.028f), new Color(0.50f, 0.56f, 0.66f), day) * Mathf.Lerp(1f, 0.62f, overcast));
            skyCopy.SetFloat("_Coverage", Mathf.Max(0.30f, overcast));
            skyCopy.SetFloat("_Stars", Mathf.Clamp01(Night * 1.4f - 0.4f) * (1f - Mathf.Max(overcast, haze)));
            Shader.SetGlobalColor(RainSky, horizon * 1.1f + new Color(0.03f, 0.03f, 0.04f));

            if (Mathf.Abs(Night - shownNight) < 0.004f) return;
            shownNight = Night;
            Shader.SetGlobalFloat(NightGlow, Night);
            foreach (GlowMaterial g in glow) g.material.SetColor(EmissionColor, g.color * Mathf.Lerp(g.dayShare, 1f, Night));
        }

        private static Color Mix3(Color night, Color noon, Color dusk, float day, float golden) =>
            Color.Lerp(Color.Lerp(night, noon, day), dusk, golden * 0.8f);
    }
}
