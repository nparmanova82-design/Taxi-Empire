using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.Audio
{
    /// <summary>The recorded engine of the car, and its horn, blinker and crashes, which are synthesised.</summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleAudio : MonoBehaviour
    {
        private const int Rate = Synth.Rate;

        [SerializeField, Range(0f, 1f)] private float engineVolume = 0.35f;

        private VehicleController vehicle;
        private VehicleLights lights;
        private AudioSource engine, load;
        private EngineSound sound;
        private string model;
        private float combustion = 1f;
        private AudioSource horn;
        private AudioSource effects;
        private AudioClip tick;
        private AudioClip crash;
        private bool lastBlink;

        private float loudness = 1f, boost;
        private int turbo;
        private AudioClip blowOff;

        /// <summary>Another horn, a throatier exhaust, the hiss of a turbo.</summary>
        public void Fit(int hornKind, int exhaust, int turboStage)
        {
            loudness = 1f + 0.18f * exhaust;
            turbo = turboStage;
            if (horn == null) return;
            AudioClip clip = Horn(hornKind);
            if (horn.clip == clip) return;
            horn.Stop();
            horn.clip = clip;
        }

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
            engine = CreateSource(null, true);
            load = CreateSource(null, true);
            horn = CreateSource(SharedHorn, true);
            horn.volume = 0.5f;
            effects = CreateSource(null, false);
            tick = Synth.Burst("Tick", 0.02f, 260f, 0.5f);
            crash = Synth.Burst("Crash", 0.45f, 9f, 0.9f);
            engine.volume = load.volume = 0f;
        }

        private void OnEnable() => vehicle.Collided += OnCollided;

        private void OnDisable() => vehicle.Collided -= OnCollided;

        private void Update()
        {
            RunEngine();

            // the turbo spins up under load and sighs when the driver lifts off
            boost = Mathf.MoveTowards(boost, vehicle.Throttle01 * vehicle.Rpm01, Time.deltaTime * 1.2f);
            if (turbo > 0 && boost > 0.35f && vehicle.Throttle01 < 0.1f)
            {
                effects.PlayOneShot(blowOff ??= Synth.Burst("BlowOff", 0.32f, 11f, 0.5f, 0.85f), 0.16f + 0.08f * turbo);
                boost = 0f;
            }

            bool blink = lights != null && lights.BlinkLit;
            if (blink != lastBlink) effects.PlayOneShot(tick, 0.35f);
            lastBlink = blink;
        }

        /// <summary>The engine this car really has: what is heard now, for tests.</summary>
        public EngineSound Engine => sound;

        private void RunEngine()
        {
            string id = vehicle.Definition != null ? vehicle.Definition.id : null;
            if (sound == null || id != model)
            {
                (model, sound) = (id, EngineSound.Of(id));
                (engine.clip, load.clip) = (sound.Idle, sound.Load);
                engine.volume = load.volume = 0f;
                engine.Play();
                load.Play();
            }
            float gas = vehicle.Throttle01, power = engineVolume * loudness * sound.Loud * (vehicle.EngineOn ? 1f : 0f), dt = Time.deltaTime;
            if (sound.Electric)
            {
                float speed = vehicle.SpeedKmh;
                engine.pitch = 0.45f + speed / 95f;
                engine.volume = Mathf.MoveTowards(engine.volume, power * Mathf.Clamp01(speed / 45f) * Mathf.Lerp(0.30f, 0.75f, gas), dt * 2f);
                load.volume = 0f;
                return;
            }
            // a hybrid creeps on its battery and starts the engine when it is asked for more
            if (sound.Hybrid) combustion = Mathf.MoveTowards(combustion, vehicle.SpeedKmh > 38f || gas > 0.75f ? 1f : 0f, dt * 1.4f);
            else combustion = 1f;
            float rpm = Mathf.Lerp(sound.IdleRpm, EngineSound.TopRpm, vehicle.Rpm01);
            rpm *= 1f + (Mathf.PerlinNoise(Time.time * 2.3f, 0.5f) - 0.5f) * Mathf.Lerp(0.05f, 0.01f, vehicle.Rpm01);   // it never turns quite evenly
            sound.Mix(rpm, gas, out float idlePitch, out float idleVolume, out float loadPitch, out float loadVolume);
            (engine.pitch, load.pitch) = (idlePitch, loadPitch);
            engine.volume = Mathf.MoveTowards(engine.volume, power * combustion * idleVolume * 0.85f, dt * 2f);
            load.volume = Mathf.MoveTowards(load.volume, power * combustion * loadVolume, dt * 2f);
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

        private static AudioClip sharedHorn;

        /// <summary>One horn sound for every car in the city.</summary>
        internal static AudioClip SharedHorn => sharedHorn != null ? sharedHorn : sharedHorn = CreateHornLoop();

        private static readonly AudioClip[] horns = new AudioClip[4];

        /// <summary>0 the usual horn, 1 a deep one, 2 lorry air horns, 3 a little tune.</summary>
        internal static AudioClip Horn(int kind)
        {
            if (kind <= 0 || kind >= horns.Length) return SharedHorn;
            if (horns[kind] != null) return horns[kind];
            float[] data = new float[kind == 3 ? Rate * 6 / 5 : Rate];
            int[] chord = kind == 1 ? new[] { 300, 375 } : new[] { 155, 196, 233, 311 };
            float[] tune = { 523.25f, 659.25f, 783.99f, 1046.5f, 783.99f, 1046.5f };
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate, sum = 0f;
                if (kind == 3)
                {
                    float at = t / 0.2f;
                    int note = Mathf.Min((int)at, tune.Length - 1);
                    float inside = (at - note) * 0.2f, shape = Mathf.Clamp01(inside / 0.012f) * Mathf.Clamp01((0.2f - inside) / 0.03f);
                    for (int h = 1; h < 6; h++) sum += Mathf.Sin(2f * Mathf.PI * tune[note] * h * inside) / h;
                    data[i] = (float)System.Math.Tanh(sum) * shape * 0.36f;
                    continue;
                }
                foreach (int hz in chord)
                    for (int h = 1; h < 8; h++) sum += Mathf.Sin(2f * Mathf.PI * hz * h * t + h) / Mathf.Pow(h, kind == 1 ? 1.4f : 0.9f);
                data[i] = (float)System.Math.Tanh(sum * (kind == 1 ? 0.7f : 0.5f)) * 0.42f;
            }
            return horns[kind] = Synth.Build("Horn_" + kind, data);
        }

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
