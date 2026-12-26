using System;
using TaxiEmpire.World;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>What wears and runs out: fuel, condition, odometer.</summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleState : MonoBehaviour
    {
        private const float Burn = 20f;

        private VehicleController vehicle;
        private float condition = 1f;

        /// <summary>The car is like new again.</summary>
        public event Action Repaired;

        public float Fuel { get; set; }
        public float Fuel01 => Fuel / vehicle.Definition.tankLitres;
        public bool LowFuel => Fuel01 < 0.15f;
        /// <summary>The tank is dry: the engine is off until somebody brings petrol.</summary>
        public bool OutOfFuel => Fuel <= 0f;
        /// <summary>1 = like new, 0 = wreck.</summary>
        public float Condition
        {
            get => condition;
            set
            {
                bool mended = value >= 0.999f && condition < 0.999f;
                condition = value;
                if (mended) Repaired?.Invoke();
            }
        }
        public float OdometerKm { get; set; } = 48210f;
        /// <summary>Coolant, 0 cold .. 0.5 normal.</summary>
        public float Temperature { get; private set; } = 0.2f;

        private void Awake()
        {
            vehicle = GetComponent<VehicleController>();
            Fuel = vehicle.Definition.tankLitres * 0.65f;
        }

        private void OnEnable() => vehicle.Collided += OnCollided;

        private void OnDisable() => vehicle.Collided -= OnCollided;

        private void FixedUpdate()
        {
            float km = Mathf.Abs(vehicle.ForwardSpeed) * Time.fixedDeltaTime / 1000f;
            OdometerKm += km;
            // the map is small, so a tank has to be small too: about twenty kilometres, half an hour of driving
            float load = 0.55f + vehicle.Throttle01 * 1.3f;
            float litres = km * vehicle.Definition.litresPer100Km / 100f * load + 0.8f / 3600f * Time.fixedDeltaTime;
            Fuel = Mathf.Max(0f, Fuel - litres * Burn);
            Temperature = Mathf.MoveTowards(Temperature, 0.5f + vehicle.Throttle01 * 0.05f, Time.fixedDeltaTime * 0.004f);

            vehicle.EngineOn = !OutOfFuel;
            vehicle.PowerScale = OutOfFuel ? 0f : Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(Condition * 2f));
            vehicle.SurfaceGrip = WeatherSystem.Instance != null ? WeatherSystem.Instance.Grip : 1f;
        }

        private void OnCollided(Collision collision)
        {
            float hit = collision.relativeVelocity.magnitude;
            if (hit > 3f) Condition = Mathf.Max(0.05f, Condition - hit * 0.006f);
        }
    }
}
