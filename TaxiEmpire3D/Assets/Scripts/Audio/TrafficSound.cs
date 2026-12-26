using System.Collections.Generic;
using TaxiEmpire.Core;
using TaxiEmpire.Traffic;
using UnityEngine;

namespace TaxiEmpire.Audio
{
    /// <summary>Lends the engine voices to the few traffic cars closest to the player.</summary>
    public sealed class TrafficSound : MonoBehaviour
    {
        private const float Reach = 32f;

        private sealed class Voice
        {
            public AudioSource Source;
            public NpcCar Car;
            public EngineSound Engine;
        }

        private readonly List<Voice> voices = new();
        private readonly List<(float distance, NpcCar car)> near = new();
        private Transform ears;
        private float next;

        public int Sounding
        {
            get
            {
                int n = 0;
                foreach (Voice v in voices)
                    if (v.Car != null && v.Source.isPlaying) n++;
                return n;
            }
        }

        private void Start()
        {
            for (int k = 0; k < (GameManager.IsWeb ? 3 : 5); k++)
            {
                var go = new GameObject("Engine_" + k);
                go.transform.SetParent(transform, false);
                var source = go.AddComponent<AudioSource>();
                source.loop = true;
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0.6f;
                source.rolloffMode = AudioRolloffMode.Linear;
                (source.minDistance, source.maxDistance) = (2.5f, Reach);
                source.volume = 0f;
                voices.Add(new Voice { Source = source });
            }
        }

        private void Update()
        {
            TrafficManager traffic = TrafficManager.Instance;
            if (traffic == null) return;
            if (Time.time >= next)
            {
                next = Time.time + 0.3f;
                Share(traffic);
            }
            foreach (Voice v in voices)
            {
                if (v.Car == null)
                {
                    v.Source.volume = Mathf.MoveTowards(v.Source.volume, 0f, Time.deltaTime * 1.5f);
                    if (v.Source.volume <= 0f && v.Source.isPlaying) v.Source.Stop();
                    continue;
                }
                v.Source.transform.position = v.Car.transform.position;
                // four gears are enough for somebody else's car
                float speed = v.Car.Speed, inGear = speed < 0.3f ? 0f : 0.25f + speed % 4.6f / 4.6f * 0.75f;
                float pitch = v.Engine.Electric ? 0.4f + speed * 0.05f : Mathf.Lerp(1f, 2.3f, inGear);
                v.Source.pitch = Mathf.Lerp(v.Source.pitch, pitch, 1f - Mathf.Exp(-5f * Time.deltaTime));
                float loud = v.Engine.Loud * (v.Engine.Electric ? speed * 0.02f : 0.30f + 0.16f * inGear);
                v.Source.volume = Mathf.MoveTowards(v.Source.volume, v.Car.Crashed ? 0f : loud, Time.deltaTime * 0.8f);
            }
        }

        private void Share(TrafficManager traffic)
        {
            if (ears == null)
            {
                if (Camera.main == null) return;
                ears = Camera.main.transform;
            }
            near.Clear();
            foreach (NpcCar car in traffic.Cars)
            {
                float d = (car.transform.position - ears.position).sqrMagnitude;
                if (d < Reach * Reach) near.Add((d, car));
            }
            near.Sort((a, b) => a.distance.CompareTo(b.distance));
            if (near.Count > voices.Count) near.RemoveRange(voices.Count, near.Count - voices.Count);
            foreach (Voice v in voices)
            {
                int at = near.FindIndex(n => n.car == v.Car);
                if (at >= 0) near.RemoveAt(at);
                else v.Car = null;
            }
            foreach (Voice v in voices)
            {
                if (near.Count == 0) break;
                if (v.Car != null || v.Source.volume > 0.02f) continue;
                (v.Car, v.Engine) = (near[0].car, EngineSound.Of(near[0].car.engine));
                near.RemoveAt(0);
                v.Source.clip = v.Engine.Idle;
                v.Source.volume = 0f;
                v.Source.time = Random.value * v.Source.clip.length * 0.9f;
                v.Source.Play();
            }
        }
    }
}
