using System.Collections.Generic;
using TaxiEmpire.City;
using TaxiEmpire.Core;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;

namespace TaxiEmpire.People
{
    /// <summary>Keeps the pavements around the player populated. Fewer people at night and in the rain.</summary>
    public sealed class PedestrianManager : MonoBehaviour
    {
        private const float Near = 32f, Far = 95f, Forget = 115f;

        public static PedestrianManager Instance { get; private set; }

        public GameObject[] prefabs = System.Array.Empty<GameObject>();
        public Material[] outfits = System.Array.Empty<Material>();
        public VehicleController player;
        public int lowCount = 18, mediumCount = 40, highCount = 70;

        private readonly List<Pedestrian> active = new();
        private readonly List<Pedestrian> spare = new();
        private readonly System.Random random = new(99);
        private Camera view;
        private float nextSpawn;

        public IReadOnlyList<Pedestrian> Walkers => active;

        public Material RandomOutfit() => outfits[random.Next(outfits.Length)];

        private void Awake()
        {
            Instance = this;
            // walkers only need to feel cars, not the pavement under their feet, lamp posts or each other
            int people = LayerMask.NameToLayer("People");
            foreach (string other in new[] { "Default", "Props", "Trees", "People" })
                Physics.IgnoreLayerCollision(people, LayerMask.NameToLayer(other));
        }

        private void Start()
        {
            view = Camera.main;
            int wanted = Wanted();
            for (int k = 0; k < 500 && active.Count < wanted; k++) TrySpawn(6f, true);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private int Wanted()
        {
            int full = GameSettings.Graphics switch
            {
                GraphicsLevel.Low => lowCount, GraphicsLevel.Medium => mediumCount, _ => highCount,
            };
            float share = GameManager.IsWeb ? 0.65f : 1f;   // a browser has one processor core for everything
            if (TimeOfDay.Instance != null) share *= Mathf.Lerp(1f, 0.45f, TimeOfDay.Instance.Night);
            if (WeatherSystem.Instance != null) share *= Mathf.Lerp(1f, 0.6f, WeatherSystem.Instance.Rain);
            return Mathf.RoundToInt(full * share);
        }

        private void Update()
        {
            CityMap map = CityMap.Instance;
            Vector3 center = player.transform.position;
            int wanted = Wanted();
            for (int k = active.Count - 1; k >= 0; k--)
            {
                Pedestrian walker = active[k];
                walker.Tick(map, player, Time.deltaTime);
                float distance = Vector3.Distance(walker.transform.position, center);
                if (distance > Forget || (active.Count > wanted && distance > 40f && !Visible(walker.transform.position)))
                {
                    walker.gameObject.SetActive(false);
                    active.RemoveAt(k);
                    spare.Add(walker);
                }
            }
            if (active.Count >= wanted || Time.time < nextSpawn) return;
            nextSpawn = Time.time + 0.08f;
            TrySpawn(Near, false);
        }

        private void TrySpawn(float nearest, bool anywhere)
        {
            CityMap map = CityMap.Instance;
            Vector3 center = player.transform.position;
            (int ci, int cj) = map.NearestNode(center);
            int i = ci + random.Next(-1, 3) - 1, j = cj + random.Next(-1, 3) - 1, dir = random.Next(4), side = random.Next(2) * 2 - 1;
            if (!map.HasRoad(i, j, dir)) return;
            float t = random.Next(12, 66);
            Vector3 p = map.Node(i, j) + CityMap.Direction(dir) * t + CityMap.RightOf(dir) * (side * 10.2f);
            float distance = Vector3.Distance(p, center);
            if (distance < nearest || distance > Far || (!anywhere && distance < 75f && Visible(p))) return;

            Pedestrian walker;
            if (spare.Count > 0)
            {
                int pick = random.Next(spare.Count);
                walker = spare[pick];
                spare.RemoveAt(pick);
                walker.gameObject.SetActive(true);
            }
            else walker = Instantiate(prefabs[random.Next(prefabs.Length)], transform).GetComponent<Pedestrian>();
            walker.Place(map, i, j, dir, side, t, RandomOutfit(), random);
            active.Add(walker);
        }

        private bool Visible(Vector3 p)
        {
            if (view == null) return false;
            Vector3 v = view.WorldToViewportPoint(p + Vector3.up);
            return v.z > 0f && v.x is > -0.1f and < 1.1f && v.y is > -0.2f and < 1.2f;
        }
    }
}
