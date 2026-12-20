using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    public enum VehicleClass { Economy, Comfort, Business, Premium, Suv, Luxury }

    public enum Drivetrain { Front, Rear, All }

    /// <summary>All tunable data of one car. Logic lives in <see cref="VehicleController"/>.</summary>
    [CreateAssetMenu(menuName = "Taxi Empire/Vehicle", fileName = "Vehicle")]
    public sealed class VehicleDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string id = "karvon_s1";
        public string displayName = "Karvon S1";
        public VehicleClass vehicleClass = VehicleClass.Economy;
        public GameObject prefab;
        public Sprite icon;

        [Header("Economy")]
        [Min(0)] public int price = 8000;
        [Min(0)] public int serviceCost = 120;
        [Min(1)] public int unlockLevel = 1;
        [Min(1)] public int passengerSeats = 4;

        [Header("Performance")]
        [Min(20f)] public float maxSpeedKmh = 175f;
        [Min(20f)] public float powerHp = 112f;
        [Tooltip("Seconds from 0 to 100 km/h")]
        [Min(1.5f)] public float zeroToHundred = 10.5f;
        [Tooltip("Full-brake deceleration, m/s²")]
        [Range(4f, 13f)] public float brakeDeceleration = 8.5f;
        [Tooltip("Tyre grip multiplier")]
        [Range(0.5f, 2f)] public float handling = 1f;
        [Min(500f)] public float massKg = 1250f;
        public Drivetrain drivetrain = Drivetrain.Front;

        [Header("Fuel")]
        [Min(5f)] public float tankLitres = 48f;
        [Min(1f)] public float litresPer100Km = 7.2f;
    }
}
