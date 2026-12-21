using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.Audio
{
    /// <summary>Engine, horn, blinker and crash sounds, synthesised at start so no audio files are needed yet.</summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleAudio : MonoBehaviour
    {
        private const int Rate = Synth.Rate;

        [SerializeField, Range(0f, 1f)] private float engineVolume = 0.35f;

        private VehicleController vehicle;
        private VehicleLights lights;
        private AudioSource engine;
        private AudioSource horn;
        private AudioSource effects;
        private AudioClip tick;
        private AudioClip crash;
        private bool lastBlink;

        public void SetHorn(bool on)
        {
            if (horn == null || horn.isPlaying == on) return;
            if (on) horn.Play();
            else horn.Stop();
        }

        private void Awake()
        {
            vehicle = GetComponent<VehicleController>();
            lights = GetComponent<VehicleLights>();
            engine = CreateSource(CreateEngineLoop(), true);
            horn = CreateSource(CreateHornLoop(), true);
            horn.volume = 0.5f;
            effects = CreateSource(null, false);
            tick = Synth.Burst("Tick", 0.02f, 260f, 0.5f);
            crash = Synth.Burst("Crash", 0.45f, 9f, 0.9f);
            engine.volume = 0f;
            engine.Play();
        }

        private void OnEnable() => vehicle.Collided += OnCollided;

        private void OnDisable() => vehicle.Collided -= OnCollided;

        private void Update()
        {
            engine.pitch = Mathf.Lerp(0.55f, 2.3f, vehicle.Rpm01);
            float volume = engineVolume * Mathf.Lerp(0.45f, 1f, vehicle.Throttle01);
            engine.volume = Mathf.MoveTowards(engine.volume, volume, Time.deltaTime * 2f);

            bool blink = lights != null && lights.BlinkLit;
            if (blink != lastBlink) effects.PlayOneShot(tick, 0.35f);
            lastBlink = blink;
        }

        private void OnCollided(Collision collision)
        {
            float hit = collision.relativeVelocity.magnitude;
            if (hit > 2f) effects.PlayOneShot(crash, Mathf.Clamp01(hit / 14f));
        }

        private AudioSource CreateSource(AudioClip clip, bool loop)
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
            source.spatialBlend = 0.6f;
            source.minDistance = 6f;
            source.maxDistance = 90f;
            return source;
        }

        /// <summary>One second of a four-cylinder firing pattern; every partial is a whole number of Hz, so it loops cleanly.</summary>
        private static AudioClip CreateEngineLoop()
        {
            int[] hz = { 28, 56, 84, 112, 168, 224, 336 };
            float[] gain = { 0.20f, 0.42f, 0.16f, 0.26f, 0.12f, 0.08f, 0.04f };
            float[] data = new float[Rate];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate, sum = 0f;
                for (int k = 0; k < hz.Length; k++) sum += gain[k] * Mathf.Sin(2f * Mathf.PI * hz[k] * t + k * 0.7f);
                data[i] = (float)System.Math.Tanh(sum * 1.8f) * 0.6f;
            }
            return Synth.Build("Engine", data);
        }

        private static AudioClip sharedHorn;

        /// <summary>One horn sound for every car in the city.</summary>
        internal static AudioClip SharedHorn => sharedHorn != null ? sharedHorn : sharedHorn = CreateHornLoop();

        private static AudioClip CreateHornLoop()
        {
            float[] data = new float[Rate];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float low = Mathf.Sin(2f * Mathf.PI * 400f * t) + 0.4f * Mathf.Sin(2f * Mathf.PI * 1200f * t);
                float high = Mathf.Sin(2f * Mathf.PI * 500f * t) + 0.4f * Mathf.Sin(2f * Mathf.PI * 1500f * t);
                data[i] = (float)System.Math.Tanh(low + high) * 0.4f;
            }
            return Synth.Build("Horn", data);
        }
    }
}
