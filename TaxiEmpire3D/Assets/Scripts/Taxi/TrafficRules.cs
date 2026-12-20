using System;
using TaxiEmpire.City;
using TaxiEmpire.Economy;
using TaxiEmpire.People;
using TaxiEmpire.Traffic;
using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.Taxi
{
    /// <summary>Notices when the player runs a red light or knocks somebody over.</summary>
    public sealed class TrafficRules : MonoBehaviour
    {
        public VehicleController vehicle;

        private bool inside = true;

        public int RedLights { get; private set; }

        /// <summary>Message key and the fine.</summary>
        public event Action<string, int> Fined;

        private void OnEnable() => Pedestrian.Hit += OnPedestrian;

        private void OnDisable() => Pedestrian.Hit -= OnPedestrian;

        private void FixedUpdate()
        {
            CityMap map = CityMap.Instance;
            Vector3 nose = vehicle.transform.TransformPoint(0f, 0f, 1.2f);
            (int i, int j) = map.NearestNode(nose);
            Vector3 d = nose - map.Node(i, j);
            bool now = Mathf.Abs(d.x) < 8.6f && Mathf.Abs(d.z) < 8.6f;
            if (now && !inside) Entered(map, i, j, d);
            inside = now;
        }

        private void Entered(CityMap map, int i, int j, Vector3 offset)
        {
            if (!map.HasSignals(i, j) || vehicle.ForwardSpeed < 1.5f) return;
            Vector3 f = vehicle.transform.forward;
            int dir = Mathf.Abs(f.z) > Mathf.Abs(f.x) ? (f.z > 0f ? 0 : 2) : (f.x > 0f ? 1 : 3);
            // only count cars that arrive over the stop line, not from the pavement
            float side = Mathf.Abs(Vector3.Dot(offset, CityMap.RightOf(dir)));
            if (side > CityMap.RoadHalf || Vector3.Dot(offset, CityMap.Direction(dir)) > 0f) return;
            if (TrafficSignals.Instance.RedFor(i, j, dir) < 0.6f) return;
            RedLights++;
            Punish("notice.red_light", EconomyManager.Instance.config.redLightFine, 0.5f);
        }

        private void OnPedestrian(Pedestrian person) =>
            Punish("notice.pedestrian", EconomyManager.Instance.config.pedestrianFine, 1.5f);

        private void Punish(string key, int fine, float stars)
        {
            EconomyManager.Instance.Fine(fine);
            TaxiOrderManager.Instance.Violation(stars);
            Fined?.Invoke(key, fine);
        }
    }
}
