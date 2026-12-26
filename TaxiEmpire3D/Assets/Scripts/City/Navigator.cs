using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.City
{
    /// <summary>GPS: keeps the route to the current target fresh and draws it on the road.</summary>
    public sealed class Navigator : MonoBehaviour
    {
        public static Navigator Instance { get; private set; }

        public VehicleController vehicle;
        public LineRenderer line;

        private float nextUpdate;
        private bool planned;

        public Route Route { get; } = new();
        public bool HasTarget { get; private set; }
        public RoadPoint Target { get; private set; }
        public TurnKind NextTurn { get; private set; }
        /// <summary>Metres to the next turn, or to the target when no turns are left.</summary>
        public float NextTurnDistance { get; private set; }
        public bool TurnAhead { get; private set; }
        public float Remaining => HasTarget ? Route.Length : 0f;

        public void SetTarget(in RoadPoint point)
        {
            Target = point;
            HasTarget = true;
            planned = false;
            nextUpdate = 0f;
            Refresh();
        }

        public void ClearTarget()
        {
            HasTarget = false;
            Route.Clear();
            line.positionCount = 0;
        }

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!HasTarget || Time.time < nextUpdate) return;
            nextUpdate = Time.time + 0.2f;
            Refresh();
        }

        private static bool InJunction(CityMap map, Vector3 position)
        {
            (int i, int j) = map.NearestNode(position);
            Vector3 d = position - map.Node(i, j);
            return Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.z)) < CityMap.JunctionHalf;
        }

        private void Refresh()
        {
            CityMap map = CityMap.Instance;
            Transform car = vehicle.transform;
            // Half-way through a bend the car points nowhere in particular: follow the planned curve until it is out.
            bool follow = planned && InJunction(map, car.position) && Route.Advance(car.position, 6f);
            if (!follow && !RoutePlanner.Find(map, car.position, car.forward, Target, Route)) return;
            planned = true;

            TurnAhead = Route.Turns.Count > 0;
            (NextTurnDistance, NextTurn) = TurnAhead ? Route.Turns[0] : (Route.Length, TurnKind.Straight);
            NextTurnDistance = Mathf.Max(0f, NextTurnDistance);

            line.positionCount = Route.Points.Count;
            for (int k = 0; k < Route.Points.Count; k++)
            {
                Vector3 p = Route.Points[k];
                p.y += 0.05f;
                line.SetPosition(k, k == 0 ? p + car.forward * 2.6f : p);
            }
        }
    }
}
