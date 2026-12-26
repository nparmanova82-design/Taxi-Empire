using System.Collections.Generic;
using TaxiEmpire.City;
using TaxiEmpire.Traffic;
using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.People
{
    /// <summary>People at the bus stops around the player: they wait under the roof, get on when a bus opens its doors, and others get off.</summary>
    public sealed class BusStopCrowd : MonoBehaviour
    {
        private const float Reach = 85f;

        private enum Mood { Waiting, ToDoor, Leaving }

        private sealed class Rider
        {
            public PersonAnimator Person;
            public int Stop;
            public Mood Mood;
            public Vector3 Goal;
            public float Pause;
        }

        public GameObject[] prefabs = System.Array.Empty<GameObject>();
        public VehicleController player;
        public int perStop = 3;

        private readonly List<Rider> riders = new();
        private readonly List<PersonAnimator> spare = new();
        private readonly Dictionary<int, float> quiet = new();   // when new people may turn up at a stop
        private readonly HashSet<Bus> emptied = new();
        private readonly System.Random random = new(31);
        private float nextLook;

        public int Waiting(int stop)
        {
            int n = 0;
            foreach (Rider r in riders)
                if (r.Stop == stop && r.Mood != Mood.Leaving) n++;
            return n;
        }

        private void Update()
        {
            CityMap map = CityMap.Instance;
            if (TrafficManager.Instance == null) return;
            if (Time.time > nextLook)
            {
                nextLook = Time.time + 0.4f;
                Gather(map);
                foreach (NpcCar car in TrafficManager.Instance.Buses) Serve(map, car.bus, car);
            }
            for (int k = riders.Count - 1; k >= 0; k--)
            {
                Rider r = riders[k];
                Transform t = r.Person.transform;
                if ((t.position - player.transform.position).sqrMagnitude > (Reach + 25f) * (Reach + 25f))
                {
                    Dismiss(k);
                    continue;
                }
                if (r.Mood == Mood.Waiting || (r.Pause -= Time.deltaTime) > 0f) continue;
                Vector3 way = r.Goal - t.position;
                way.y = 0f;
                if (way.magnitude < 0.25f)
                {
                    Dismiss(k);
                    continue;
                }
                r.Person.Pose = PersonPose.Walk;
                r.Person.Speed = 1.35f;
                t.position += way.normalized * Mathf.Min(way.magnitude, 1.35f * Time.deltaTime);
                t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(way), 1f - Mathf.Exp(-8f * Time.deltaTime));
            }
        }

        private void Gather(CityMap map)
        {
            for (int s = 0; s < map.busStops.Length; s++)
            {
                Vector3 at = map.Position(map.busStops[s], 8.7f);
                if ((at - player.transform.position).sqrMagnitude > Reach * Reach) continue;
                if (quiet.TryGetValue(s, out float until) && Time.time < until) continue;
                quiet[s] = Time.time + 6f + random.Next(9);
                int wanted = 1 + (s * 7 + 3) % perStop;
                for (int k = Waiting(s); k < wanted; k++)
                {
                    Vector3 way = CityMap.Direction(map.busStops[s].Dir), side = CityMap.RightOf(map.busStops[s].Dir);
                    Vector3 spot = at + way * (-3.0f + 1.25f * k + (float)random.NextDouble() * 0.4f) + side * (-0.55f + (float)random.NextDouble() * 0.5f);
                    spot.y = CityMap.WalkHeight;
                    Rider r = Call(spot, Quaternion.LookRotation(-side + way * ((float)random.NextDouble() - 0.7f)), s);
                    (r.Mood, r.Person.Pose) = (Mood.Waiting, PersonPose.Idle);
                    r.Person.Snap();
                }
            }
        }

        private void Serve(CityMap map, Bus bus, NpcCar car)
        {
            if (!bus.Boarding)
            {
                emptied.Remove(bus);
                return;
            }
            if (!emptied.Add(bus)) return;
            for (int s = 0; s < map.busStops.Length; s++)
            {
                RoadPoint stop = map.busStops[s];
                if (stop.I != car.I || stop.J != car.J || stop.Dir != car.Dir) continue;
                quiet[s] = Time.time + 14f + random.Next(10);
                Vector3 side = CityMap.RightOf(stop.Dir), way = CityMap.Direction(stop.Dir);
                int n = 0;
                foreach (Rider r in riders)
                {
                    if (r.Stop != s || r.Mood != Mood.Waiting) continue;
                    (r.Mood, r.Goal, r.Pause) = (Mood.ToDoor, bus.Door(0) + side * 0.25f, 0.8f * n++);
                }
                if ((car.Position - player.transform.position).sqrMagnitude > Reach * Reach) return;
                for (int k = 0; k < 1 + random.Next(2); k++)
                {
                    Vector3 door = bus.Door(1) + side * (0.7f + 0.6f * k);
                    door.y = CityMap.WalkHeight;
                    Rider r = Call(door, Quaternion.LookRotation(side), s);
                    (r.Mood, r.Pause) = (Mood.Leaving, 0.4f + k);
                    r.Goal = map.Position(new RoadPoint(stop.I, stop.J, stop.Dir, k == 0 ? 14f : 66f), 9.9f) + way * 0.1f;
                }
            }
        }

        private Rider Call(Vector3 at, Quaternion facing, int stop)
        {
            PersonAnimator person;
            if (spare.Count > 0)
            {
                int pick = random.Next(spare.Count);
                person = spare[pick];
                spare.RemoveAt(pick);
                person.gameObject.SetActive(true);
            }
            else person = Instantiate(prefabs[random.Next(prefabs.Length)], transform).GetComponent<PersonAnimator>();
            if (PedestrianManager.Instance != null) person.SetOutfit(PedestrianManager.Instance.RandomOutfit());
            person.transform.SetPositionAndRotation(at, facing);
            var rider = new Rider { Person = person, Stop = stop };
            riders.Add(rider);
            return rider;
        }

        private void Dismiss(int k)
        {
            riders[k].Person.gameObject.SetActive(false);
            spare.Add(riders[k].Person);
            riders.RemoveAt(k);
        }
    }
}
