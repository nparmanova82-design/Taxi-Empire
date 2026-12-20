using TaxiEmpire.World;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>What wears and runs out: fuel, condition, odometer.</summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleState : MonoBehaviour
    {
        private VehicleController vehicle;

        public float Fuel { get; set; }
        public float Fuel01 => Fuel / vehicle.Definition.tankLitres;
        public bool LowFuel => Fuel01 < 0.12f;
        /// <summary>1 = like new, 0 = wreck.</summary>
        public float Condition { get; set; } = 1f;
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
            // City driving in the game is short, so fuel burns four times faster than in life.
            float load = 0.55f + vehicle.Throttle01 * 1.3f;
            float litres = km * vehicle.Definition.litresPer100Km / 100f * load + 0.8f / 3600f * Time.fixedDeltaTime;
            Fuel = Mathf.Max(0f, Fuel - litres * 4f);
            Temperature = Mathf.MoveTowards(Temperature, 0.5f + vehicle.Throttle01 * 0.05f, Time.fixedDeltaTime * 0.004f);

            // Out of fuel the car still crawls, so the player can never get stuck for good.
            vehicle.PowerScale = Fuel <= 0f ? 0.12f : Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(Condition * 2f));
            vehicle.SurfaceGrip = WeatherSystem.Instance != null ? WeatherSystem.Instance.Grip : 1f;
        }

        private void OnCollided(Collision collision)
        {
            float hit = collision.relativeVelocity.magnitude;
            if (hit > 3f) Condition = Mathf.Max(0.05f, Condition - hit * 0.006f);
        }
    }
}
