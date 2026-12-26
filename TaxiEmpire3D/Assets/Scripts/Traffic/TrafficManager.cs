using System.Collections.Generic;
using TaxiEmpire.City;
using TaxiEmpire.Core;
using TaxiEmpire.People;
using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.Traffic
{
    public interface IRoadUser
    {
        Vector3 Position { get; }
        Vector3 Forward { get; }
        Vector3 Velocity { get; }
    }

    /// <summary>Keeps a pool of cars driving around the player and tells each one what is in its way.</summary>
    public sealed class TrafficManager : MonoBehaviour
    {
        private const float Near = 60f, Far = 190f, Forget = 225f;
        private static float DriverDistance => GameSettings.Graphics == GraphicsLevel.Low ? 40f : GameManager.IsWeb ? 60f : 85f;

        private struct Obstacle
        {
            public Vector3 Position, Velocity;
            public float Radius;
            public NpcCar Car;
        }

        public static TrafficManager Instance { get; private set; }

        /// <summary>Other players' cars in the shared city: traffic gives way to them as to the player.</summary>
        public static readonly List<IRoadUser> Others = new();

        public GameObject[] prefabs = System.Array.Empty<GameObject>();
        public Material[] paints = System.Array.Empty<Material>();
        public VehicleController player;
        public GameObject busPrefab;
        [Tooltip("Buses on every line")]
        public int busesPerLine = 2;
        public int lowCount = 30, mediumCount = 58, highCount = 88;

        private readonly List<NpcCar> active = new();
        private readonly List<NpcCar> spare = new();
        private readonly List<NpcCar> buses = new();
        private readonly List<Obstacle> obstacles = new();
        private readonly System.Random random = new(4711);
        private Camera view;
        private int tick;
        private int wanted;

        /// <summary>Everybody on the road, the buses included.</summary>
        public IReadOnlyList<NpcCar> Cars => active;
        public IReadOnlyList<NpcCar> Buses => buses;
        private int Count => active.Count - buses.Count;

        private void Awake() => Instance = this;

        private void Start()
        {
            view = Camera.main;
            GameSettings.Changed += ApplyLevel;
            player.GetComponent<VehicleLights>().Flashed += OnFlashed;
            ApplyLevel();
            for (int line = 0; busPrefab != null && line < Bus.Lines.Length; line++)
            {
                List<(int i, int j, int dir)> way = new(Bus.Stretches(line));
                for (int k = 0; k < busesPerLine; k++)
                {
                    NpcCar car = Instantiate(busPrefab, transform).GetComponent<NpcCar>();
                    car.name = $"Bus_{line}_{k}";
                    car.bus.line = line;
                    car.bus.ShowLine();
                    car.Register(random.Next(SignAtlas.Plates));
                    if (car.driver != null && PedestrianManager.Instance != null) car.driver.Dress(PedestrianManager.Instance.RandomOutfit());
                    buses.Add(car);
                    active.Add(car);
                    (int i, int j, int dir) = way[k * way.Count / busesPerLine];
                    car.Place(CityMap.Instance, new RoadPoint(i, j, dir, 24f), 1, 6f, random);
                }
            }
            FillQueues(true);
            for (int k = 0; k < 2500 && Count < wanted; k++) TrySpawn(18f, true);
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= ApplyLevel;
            if (player != null) player.GetComponent<VehicleLights>().Flashed -= OnFlashed;
            if (Instance == this) Instance = null;
        }

        private void ApplyLevel()
        {
            wanted = GameSettings.Graphics switch
            {
                GraphicsLevel.Low => lowCount, GraphicsLevel.Medium => mediumCount, _ => highCount,
            };
            if (GameManager.IsWeb) wanted = wanted * 3 / 4;   // a browser has one processor core for everything
            for (int k = active.Count - 1; k >= 0 && Count > wanted; k--)
                if (active[k].bus == null) Retire(active[k]);
        }

        private void FixedUpdate()
        {
            CityMap map = CityMap.Instance;
            tick++;
            if (tick % 5 == 1) CollectObstacles();
            for (int k = active.Count - 1; k >= 0; k--)
            {
                NpcCar car = active[k];
                if (k % 5 == tick % 5 && !car.Crashed) LookAhead(map, car);
                car.Tick(map, this, Time.fixedDeltaTime, random);

                float distance = Flat(car.Position, player.transform.position);
                if (k % 5 == tick % 5) car.ShowDriver(distance < DriverDistance);
                bool hopeless = (car.Crashed && car.CrashTime > 12f) || car.StuckTime > 70f;
                if ((distance > Forget && car.bus == null) || (hopeless && distance > 30f && !Visible(car.Position)) || (car.Crashed && car.CrashTime > 40f))
                    Retire(car);
            }
            // most tries fail (no street there, in view, too close to another car), so a few of them each step
            for (int k = 0; k < 4 && Count < wanted; k++) TrySpawn(Near, false);
            if (tick % 50 == 0) FillQueues(false);
        }

        // ------------------------------------------------------------ flashing lights
        private void OnFlashed() => Ahead(55f)?.GiveWay(CityMap.Instance, this);

        /// <summary>The car in front of the player that would see flashing lights in its mirror.</summary>
        public NpcCar Ahead(float reach)
        {
            Vector3 from = player.transform.position, way = player.transform.forward, side = player.transform.right;
            NpcCar found = null;
            foreach (NpcCar car in active)
            {
                Vector3 d = car.Position - from;
                float along = Vector3.Dot(d, way);
                if (along < 2f || along > reach || Mathf.Abs(d.y) > 6f || Vector3.Dot(car.Forward, way) < 0.6f) continue;
                if (Mathf.Abs(Vector3.Dot(d, side)) > 1.7f + along * 0.02f) continue;
                (found, reach) = (car, along);
            }
            return found;
        }

        /// <summary>Is there room beside a car to change to the other lane?</summary>
        public bool LaneFree(NpcCar car, int lane)
        {
            foreach (NpcCar other in active)
            {
                if (other == car || other.InJunction || other.OnForecourt || other.Lane != lane || other.I != car.I || other.J != car.J || other.Dir != car.Dir) continue;
                float gap = other.S - car.S, room = car.halfLength + other.halfLength;
                if (gap > -room - 4f - Mathf.Max(0f, other.Speed - car.Speed) * 2f && gap < room + 5f) return false;
            }
            Vector3 d = player.transform.position - car.Position, way = CityMap.Direction(car.Dir), right = CityMap.RightOf(car.Dir);
            float along = Vector3.Dot(d, way), side = Vector3.Dot(d, right) * (lane == 1 ? 1f : -1f);
            return !(side is > 1.2f and < 4.5f && along is > -9f and < 6f);
        }

        // ------------------------------------------------------------ filling stations
        private const float QueueStep = 6.4f;
        private static int QueueLength => GameSettings.Graphics == GraphicsLevel.Low ? 2 : 3;

        private int Visitors(Forecourt station)
        {
            int n = 0;
            foreach (NpcCar car in active)
                if (car.Visit == station) n++;
            return n;
        }

        /// <summary>The station a car on a new stretch turns off to, if it feels like it and the queue is short.</summary>
        public Forecourt StationFor(NpcCar car)
        {
            foreach (Forecourt station in CityMap.Instance.forecourts)
                if (station.road.I == car.I && station.road.J == car.J && station.road.Dir == car.Dir)
                    return Visitors(station) <= QueueLength && random.Next(100) < 50 ? station : null;
            return null;
        }

        /// <summary>A little queue already stands at the pumps when the player gets there.</summary>
        private void FillQueues(bool anywhere)
        {
            CityMap map = CityMap.Instance;
            Vector3 center = player.transform.position;
            foreach (Forecourt station in map.forecourts)
            {
                float metres = station.pump - QueueStep * random.Next(QueueLength);
                if (Flat(station.path[0], center) > 170f || Visitors(station) >= QueueLength || metres < 1f) continue;
                Vector3 p = station.At(metres, out _);
                float distance = Flat(p, center);
                if (distance < 9f || (!anywhere && distance < 120f && Visible(p))) continue;
                bool free = true;
                foreach (NpcCar other in active)
                    if (Flat(other.Position, p) < 6f) free = false;
                if (!free) continue;
                NpcCar car = Take();
                car.PlaceAt(map, station, metres, random);
                active.Add(car);
            }
        }

        /// <summary>May a car leave the station now, or is somebody coming along the outer lane?</summary>
        public bool StreetBusy(NpcCar car)
        {
            Forecourt station = car.Visit;
            float back = station.back - CityMap.JunctionHalf;
            foreach (NpcCar other in active)
                if (other != car && !other.InJunction && !other.OnForecourt && other.Lane == 1 && other.I == car.I && other.J == car.J && other.Dir == car.Dir
                    && other.S > back - 8f - other.Speed * 2.6f && other.S < back + other.halfLength + 3f) return true;
            Vector3 merge = CityMap.Instance.Position(new RoadPoint(car.I, car.J, car.Dir, station.back), JunctionPaths.OuterLane), way = CityMap.Direction(car.Dir);
            Vector3 d = player.transform.position - merge;
            float along = Vector3.Dot(d, way), side = Mathf.Abs(Vector3.Dot(d, CityMap.RightOf(car.Dir))), speed = Vector3.Dot(player.Body.linearVelocity, way);
            return side < 2.4f && along < 5f && along > -7f - Mathf.Max(0f, speed) * 2.6f;
        }

        // ------------------------------------------------------------ rules of the road
        /// <summary>Must this car wait at the stop line?</summary>
        public bool MustStop(NpcCar car, float toLine)
        {
            CityMap map = CityMap.Instance;
            (int ni, int nj) = CityMap.Step1(car.I, car.J, car.Dir);
            if (map.HasSignals(ni, nj))
            {
                SignalLight light = TrafficSignals.Instance.Get(ni, nj, car.Dir);
                if (light is SignalLight.Red or SignalLight.RedAmber) return true;
                if (light == SignalLight.Amber && toLine > car.Speed * car.Speed / (2f * 4.2f)) return true;
            }
            if (toLine > 14f) return false;
            if (car.Turn == TurnKind.Left && OncomingTraffic(map, ni, nj, car.Dir)) return true;
            return ExitBlocked(car, ni, nj);
        }

        private bool OncomingTraffic(CityMap map, int ni, int nj, int dir)
        {
            int opposite = (dir + 2) & 3;
            foreach (NpcCar other in active)
            {
                if (other.Dir != opposite || other.Crashed || other.Turn == TurnKind.Left) continue;
                if (other.InJunction)
                {
                    if (other.I == ni && other.J == nj && other.S < 12f) return true;
                    continue;
                }
                (int oi, int oj) = CityMap.Step1(other.I, other.J, other.Dir);
                if (oi == ni && oj == nj && !other.OnForecourt && other.ToEnd < 8f + other.Speed * 2.4f && other.Speed > 0.8f) return true;
            }
            // the player counts too
            Vector3 d = player.transform.position - map.Node(ni, nj);
            float along = -Vector3.Dot(d, CityMap.Direction(opposite)), side = Vector3.Dot(d, CityMap.RightOf(opposite));
            float speed = Vector3.Dot(player.Body.linearVelocity, CityMap.Direction(opposite));
            return side is > 0f and < 6f && speed > 1f && along > -6f && along < 10f + speed * 2.6f;
        }

        /// <summary>Do not enter a junction that cannot be left again.</summary>
        private bool ExitBlocked(NpcCar car, int ni, int nj)
        {
            int dir = (car.Dir + (int)car.Turn) & 3;
            foreach (NpcCar other in active)
                if (other != car && !other.InJunction && !other.OnForecourt && other.I == ni && other.J == nj && other.Dir == dir && other.Lane == car.Lane
                    && other.S < 7.5f && other.Speed < 1.5f)
                    return true;
            return false;
        }

        private void CollectObstacles()
        {
            obstacles.Clear();
            foreach (NpcCar car in active)
            {
                Vector3 f = car.Forward * (car.halfLength * 0.55f);
                obstacles.Add(new Obstacle { Position = car.Position + f, Velocity = car.Velocity, Radius = 1.1f, Car = car });
                obstacles.Add(new Obstacle { Position = car.Position - f, Velocity = car.Velocity, Radius = 1.1f, Car = car });
                if (car.bus == null) continue;
                foreach (float along in new[] { -0.76f, 0f, 0.76f })
                    obstacles.Add(new Obstacle { Position = car.Position + car.Forward * (car.halfLength * along), Velocity = car.Velocity, Radius = 1.15f, Car = car });
            }
            foreach (IRoadUser other in Others)
            {
                Vector3 of = other.Forward * 1.3f;
                obstacles.Add(new Obstacle { Position = other.Position + of, Velocity = other.Velocity, Radius = 1.15f });
                obstacles.Add(new Obstacle { Position = other.Position - of, Velocity = other.Velocity, Radius = 1.15f });
            }
            Vector3 pf = player.transform.forward * 1.3f;
            obstacles.Add(new Obstacle { Position = player.transform.position + pf, Velocity = player.Body.linearVelocity, Radius = 1.15f });
            obstacles.Add(new Obstacle { Position = player.transform.position - pf, Velocity = player.Body.linearVelocity, Radius = 1.15f });
            PedestrianManager people = PedestrianManager.Instance;
            if (people == null) return;
            foreach (Pedestrian person in people.Walkers)
                if (person.OnRoad)
                    obstacles.Add(new Obstacle { Position = person.transform.position, Velocity = person.Velocity, Radius = 0.55f });
        }

        /// <summary>Walks along the planned path and measures the free distance.</summary>
        private void LookAhead(CityMap map, NpcCar car)
        {
            float range = Mathf.Clamp(8f + car.Speed * 2.4f, 10f, 42f);
            car.Gap = float.MaxValue;
            float reach = range + car.halfLength + 3f;
            Vector3 at = car.Position;   // asking the physics engine for it every time is slow
            for (float d = car.halfLength + 0.4f; d < range + car.halfLength; d += 1.6f)
            {
                car.Evaluate(map, d, out Vector3 p, out Vector3 tangent);
                foreach (Obstacle o in obstacles)
                {
                    if (o.Car == car) continue;
                    Vector3 toward = o.Position - at;
                    if (toward.x * toward.x + toward.z * toward.z > reach * reach) continue;
                    float r = o.Radius + 0.85f, dx = o.Position.x - p.x, dz = o.Position.z - p.z;
                    if (dx * dx + dz * dz > r * r) continue;
                    car.Gap = Mathf.Max(0f, d - car.halfLength - 0.2f);
                    car.LeadSpeed = Mathf.Max(0f, Vector3.Dot(o.Velocity, tangent));
                    return;
                }
            }
        }

        // ------------------------------------------------------------ pool
        private void TrySpawn(float nearest, bool anywhere)
        {
            CityMap map = CityMap.Instance;
            Vector3 center = player.transform.position;
            if (map.HasSpur && random.Next(3) == 0 && TrySpawnInMountains(map, center, nearest, anywhere)) return;
            (int ci, int cj) = map.NearestNode(center);
            int i = ci + random.Next(-3, 4), j = cj + random.Next(-3, 4), dir = random.Next(4);
            if (!map.HasRoad(i, j, dir)) return;
            int lane = random.Next(2);
            var at = new RoadPoint(i, j, dir, random.Next(14, 58));
            Vector3 p = map.Position(at, JunctionPaths.LaneOffset(lane));
            float distance = Flat(p, center);
            if (distance < nearest || distance > Far || (!anywhere && distance < 150f && Visible(p))) return;
            foreach (NpcCar other in active)
                if (Flat(other.Position, p) < 11f) return;
            NpcCar car = Take();
            car.Place(map, at, lane, 8f, random);
            active.Add(car);
        }

        /// <summary>Cars on the mountain road, both ways: fewer than in a street, but never an empty road.</summary>
        private bool TrySpawnInMountains(CityMap map, Vector3 center, float nearest, bool anywhere)
        {
            float here = map.NearestSpur(center, out float away);
            if (away > 150f) return false;
            int up = 0;
            foreach (NpcCar other in active)
                if (other.InMountains) up++;
            if (up >= (GameSettings.Graphics == GraphicsLevel.Low ? 8 : GameManager.IsWeb ? 11 : 16)) return false;
            float metres = Mathf.Clamp(here + random.Next(-450, 451), 30f, map.SpurLength - 40f);
            RoadPoint at = random.Next(2) == 0 ? new RoadPoint(CityMap.SpurI, CityMap.SpurJ, 1, metres) : new RoadPoint(CityMap.SpurI + 1, CityMap.SpurJ, 3, map.SpurLength - metres);
            Vector3 p = map.Lane(at, JunctionPaths.SpurLane, out _);
            float distance = Flat(p, center);
            if (distance < nearest || distance > Far || (!anywhere && distance < 150f && Visible(p))) return false;
            foreach (NpcCar other in active)
                if (Flat(other.Position, p) < 26f) return false;
            NpcCar car = Take();
            car.Place(map, at, 1, 7f, random);
            active.Add(car);
            return true;
        }

        private NpcCar Take()
        {
            NpcCar car;
            if (spare.Count > 0)
            {
                int pick = random.Next(spare.Count);
                car = spare[pick];
                spare.RemoveAt(pick);
                car.gameObject.SetActive(true);
            }
            else car = Instantiate(prefabs[random.Next(prefabs.Length)], transform).GetComponent<NpcCar>();
            car.Paint(paints[random.Next(paints.Length)]);
            car.Register(random.Next(SignAtlas.Plates));
            if (car.driver != null && PedestrianManager.Instance != null) car.driver.Dress(PedestrianManager.Instance.RandomOutfit());
            return car;
        }

        private void Retire(NpcCar car)
        {
            if (car.bus != null)
            {
                // a broken-down bus goes on with its line somewhere else
                List<(int i, int j, int dir)> way = new(Bus.Stretches(car.bus.line));
                for (int k = 0; k < 40; k++)
                {
                    (int i, int j, int dir) = way[random.Next(way.Count)];
                    var at = new RoadPoint(i, j, dir, 24f);
                    if (Flat(CityMap.Instance.Position(at), player.transform.position) < 230f) continue;
                    car.Place(CityMap.Instance, at, 1, 6f, random);
                    return;
                }
                return;
            }
            active.Remove(car);
            car.gameObject.SetActive(false);
            spare.Add(car);
        }

        private bool Visible(Vector3 p)
        {
            if (view == null) return false;
            Vector3 v = view.WorldToViewportPoint(p + Vector3.up);
            return v.z > 0f && v.x is > -0.1f and < 1.1f && v.y is > -0.2f and < 1.2f;
        }

        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }
}
