using System.Collections.Generic;
using UnityEngine;

namespace TaxiEmpire.Audio
{
    /// <summary>
    /// The voice of an engine: two loops cut out of recordings of real cars, one standing and one pulling, held at an even speed by
    /// Tools/make_engine_loops.py. Every model has loops of its own in Resources/Engines; who recorded them is in Audio/CREDITS.md.
    /// </summary>
    public sealed class EngineSound
    {
        private readonly struct Kind
        {
            public readonly float Idle, Load, Loud;
            public readonly bool Hybrid;

            /// <param name="idle">Turns a minute in the idle loop.</param>
            /// <param name="load">Turns a minute in the pulling loop.</param>
            public Kind(float idle, float load, float loud, bool hybrid = false) => (Idle, Load, Loud, Hybrid) = (idle, load, loud, hybrid);
        }

        private const string Silent = "leapmotor";   // electric: only what one hears of the road and the gears

        private static readonly Dictionary<string, Kind> Kinds = new()
        {
            ["matiz"] = new Kind(860f, 2300f, 0.86f),
            ["spark"] = new Kind(900f, 2050f, 0.82f),
            ["nexia2"] = new Kind(850f, 2000f, 1.0f),
            ["nexia3"] = new Kind(810f, 1850f, 0.86f),
            ["lacetti"] = new Kind(800f, 1800f, 0.94f),
            ["gentra"] = new Kind(780f, 2000f, 0.92f),
            ["cobalt"] = new Kind(820f, 1700f, 0.92f),
            ["onix"] = new Kind(840f, 1600f, 0.84f),
            ["monza"] = new Kind(760f, 1750f, 0.86f),
            ["malibu1"] = new Kind(640f, 1700f, 0.94f),
            ["malibu2"] = new Kind(720f, 1600f, 1.0f),
            ["champion"] = new Kind(860f, 1300f, 0.66f, hybrid: true),
            ["chazor"] = new Kind(900f, 1750f, 0.64f, hybrid: true),
            ["songplus"] = new Kind(690f, 1500f, 0.68f, hybrid: true),
            ["mercedes_w221"] = new Kind(640f, 1950f, 1.05f),
            ["mercedes_s"] = new Kind(620f, 1500f, 1.05f),
            ["maybach"] = new Kind(600f, 1650f, 0.88f),
            ["phantom"] = new Kind(560f, 1450f, 0.8f),
            ["aurus"] = new Kind(680f, 1600f, 1.0f),
            ["tahoe"] = new Kind(580f, 1600f, 1.2f),
            ["bus"] = new Kind(650f, 1000f, 1.1f),
            [Silent] = new Kind(1f, 1f, 0.55f),
        };

        /// <summary>Recordings do not bear being played much faster than they were made: the engine is heard turning this fast at the red line.</summary>
        public const float TopRpm = 4000f;

        private static readonly Dictionary<string, EngineSound> Made = new();

        private float loadRpm;

        public AudioClip Idle { get; private set; }
        public AudioClip Load { get; private set; }
        public float Loud { get; private set; }
        public float IdleRpm { get; private set; }
        public bool Electric { get; private set; }
        public bool Hybrid { get; private set; }

        /// <summary>Every car has a voice of its own; an unknown one sounds like a Cobalt.</summary>
        public static EngineSound Of(string id)
        {
            if (id == null || !Kinds.ContainsKey(id)) id = "cobalt";
            if (Made.TryGetValue(id, out EngineSound sound) && sound.Idle != null) return sound;
            Kind k = Kinds[id];
            sound = new EngineSound { Loud = k.Loud, IdleRpm = k.Idle, loadRpm = k.Load, Electric = id == Silent, Hybrid = k.Hybrid };
            sound.Idle = Resources.Load<AudioClip>("Engines/" + id + "_idle");
            sound.Load = sound.Electric ? sound.Idle : Resources.Load<AudioClip>("Engines/" + id + "_load");
            return Made[id] = sound;
        }

        public static IEnumerable<string> Known => Kinds.Keys;

        /// <summary>Pitch and volume of both loops for an engine turning at `rpm` with the pedal at `gas` (0..1).</summary>
        public void Mix(float rpm, float gas, out float idlePitch, out float idleVolume, out float loadPitch, out float loadVolume)
        {
            idlePitch = Mathf.Clamp(rpm / IdleRpm, 0.5f, 2f);
            loadPitch = Mathf.Clamp(rpm / loadRpm, 0.5f, 3f);
            float high = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(IdleRpm * 1.15f, Mathf.Max(loadRpm * 0.95f, IdleRpm * 1.5f), rpm));
            idleVolume = Mathf.Sqrt(1f - high) * Mathf.Lerp(0.80f, 1f, gas);
            loadVolume = Mathf.Sqrt(high) * Mathf.Lerp(0.42f, 1f, gas);
        }
    }
}
