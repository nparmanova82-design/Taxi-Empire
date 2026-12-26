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

        private const float HelpTime = 7f;
        private float helpAt = -1f;

        /// <summary>The tank is dry and the car stands: somebody can bring petrol.</summary>
        public bool NeedsHelp => state.OutOfFuel && vehicle.SpeedKmh < 5f && !AtPumps;
        /// <summary>Seconds until the canister arrives, negative when nobody was called.</summary>
        public float HelpIn => helpAt < 0f ? -1f : Mathf.Max(0f, helpAt - Time.time);
        public int HelpPrice => Mathf.Min(Config.fuelHelp, EconomyManager.Instance.Cash);

        /// <summary>Calls for a canister of petrol. A driver without money still gets it: nobody stays on the road for good.</summary>
        public void CallHelp()
        {
            if (!NeedsHelp || helpAt >= 0f) return;
            helpAt = Time.time + HelpTime;
        }

        private void UpdateHelp()
        {
            if (helpAt < 0f) return;
            if (!state.OutOfFuel) helpAt = -1f;
            else if (Time.time >= helpAt)
            {
                helpAt = -1f;
                if (HelpPrice > 0) EconomyManager.Instance.TrySpend(HelpPrice);
                state.Fuel = Mathf.Min(Config.fuelHelpLitres, vehicle.Definition.tankLitres);
                Notice?.Invoke("notice.fuel_brought");
            }
        }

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
            UpdateHelp();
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
