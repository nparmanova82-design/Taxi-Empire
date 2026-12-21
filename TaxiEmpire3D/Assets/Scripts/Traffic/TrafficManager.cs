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
        public int lowCount = 18, mediumCount = 32, highCount = 46;

        private readonly List<NpcCar> active = new();
        private readonly List<NpcCar> spare = new();
        private readonly List<Obstacle> obstacles = new();
        private readonly System.Random random = new(4711);
        private Camera view;
        private int tick;
        private int wanted;

        public IReadOnlyList<NpcCar> Cars => active;

        private void Awake() => Instance = this;

        private void Start()
        {
            view = Camera.main;
            GameSettings.Changed += ApplyLevel;
            ApplyLevel();
            for (int k = 0; k < 400 && active.Count < wanted; k++) TrySpawn(18f, true);
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= ApplyLevel;
            if (Instance == this) Instance = null;
        }

        private void ApplyLevel()
        {
            wanted = GameSettings.Graphics switch
            {
                GraphicsLevel.Low => lowCount, GraphicsLevel.Medium => mediumCount, _ => highCount,
            };
            if (GameManager.IsWeb) wanted = wanted * 2 / 3;   // a browser has one processor core for everything
            while (active.Count > wanted) Retire(active[^1]);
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
                if (distance > Forget || (hopeless && distance > 30f && !Visible(car.Position)) || (car.Crashed && car.CrashTime > 40f))
                    Retire(car);
            }
            if (active.Count < wanted && tick % 4 == 0) TrySpawn(Near, false);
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
                if (oi == ni && oj == nj && CityMap.StraightLength - other.S < 8f + other.Speed * 2.4f && other.Speed > 0.8f) return true;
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
                if (other != car && !other.InJunction && other.I == ni && other.J == nj && other.Dir == dir && other.Lane == car.Lane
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
            car.Paint(car.transform.Find("Cabin").GetComponent<Renderer>(), paints[random.Next(paints.Length)]);
            if (car.driver != null && PedestrianManager.Instance != null) car.driver.Dress(PedestrianManager.Instance.RandomOutfit());
            return car;
        }

        private void Retire(NpcCar car)
        {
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
