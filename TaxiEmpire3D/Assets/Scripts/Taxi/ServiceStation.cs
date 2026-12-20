using System;
using TaxiEmpire.Economy;
using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.Taxi
{
    /// <summary>Filling stations: fuel by the litre and quick repairs while the car stands at the pumps.</summary>
    public sealed class ServiceStation : MonoBehaviour
    {
        public static ServiceStation Instance { get; private set; }

        public VehicleController vehicle;
        public VehicleState state;
        [Tooltip("Centres of the pump areas")]
        public Vector3[] pumps = Array.Empty<Vector3>();
        public float radius = 14f;

        private float owed;

        public bool AtPumps { get; private set; }
        public bool Filling { get; private set; }

        private EconomyConfig Config => EconomyManager.Instance.config;
        public int FillPrice => Mathf.CeilToInt((vehicle.Definition.tankLitres - state.Fuel) * Config.fuelPrice);
        public int RepairPrice => Mathf.CeilToInt((1f - state.Condition) * Config.fullRepair);

        public event Action<string> Notice;

        public void ToggleFilling()
        {
            if (Filling) StopFilling();
            else if (AtPumps && FillPrice > 0 && EconomyManager.Instance.Cash > 0) Filling = true;
            else if (AtPumps && EconomyManager.Instance.Cash <= 0) Notice?.Invoke("notice.no_money");
        }

        public void Repair()
        {
            if (!AtPumps || RepairPrice <= 0) return;
            if (EconomyManager.Instance.TrySpend(RepairPrice)) state.Condition = 1f;
            else Notice?.Invoke("notice.no_money");
        }

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            AtPumps = false;
            if (vehicle.SpeedKmh < 3f)
                foreach (Vector3 pump in pumps)
                    if ((pump - vehicle.transform.position).sqrMagnitude < radius * radius) AtPumps = true;
            if (!Filling) return;
            if (!AtPumps)
            {
                StopFilling();
                return;
            }
            float litres = Mathf.Min(Config.litresPerSecond * Time.deltaTime, vehicle.Definition.tankLitres - state.Fuel);
            owed += litres * Config.fuelPrice;
            int due = Mathf.FloorToInt(owed);
            if (due > 0)
            {
                if (!EconomyManager.Instance.TrySpend(due))
                {
                    Filling = false;
                    owed = 0f;
                    Notice?.Invoke("notice.no_money");
                    return;
                }
                owed -= due;
            }
            state.Fuel += litres;
            if (state.Fuel >= vehicle.Definition.tankLitres - 0.01f) StopFilling();
        }

        private void StopFilling()
        {
            Filling = false;
            owed = 0f;
        }
    }
}
