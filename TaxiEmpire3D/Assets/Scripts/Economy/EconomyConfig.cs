using System;
using UnityEngine;

namespace TaxiEmpire.Economy
{
    public enum OrderClass { Economy, Comfort, Business, Station, Urgent, Vip, ComfortPlus }

    /// <summary>Every number of the economy in one place, editable in the inspector.</summary>
    [CreateAssetMenu(menuName = "Taxi Empire/Economy Config", fileName = "EconomyConfig")]
    public sealed class EconomyConfig : ScriptableObject
    {
        [Serializable]
        public struct Tariff
        {
            public OrderClass orderClass;
            [Min(1)] public int unlockLevel;
            public float baseFare, perKm;
            [Tooltip("How often this kind of order appears")]
            public float weight;
            [Tooltip("Expected average speed, km/h: lower gives more time")]
            public float paceKmh;
            [Tooltip("Lowest car rank these clients ride in: 0 economy, 1 comfort, 2 business, 3 premium, 4 luxury")]
            public int minRank;
        }

        public Tariff[] tariffs =
        {
            // 0.7: an economy shift earns about $3,000 an hour, so the first comfort car comes after some 40 minutes;
            // each class above pays roughly 1.6 times the one below (the server uses the same numbers)
            new() { orderClass = OrderClass.Economy, unlockLevel = 1, baseFare = 15f, perKm = 42f, weight = 5f, paceKmh = 16f },
            new() { orderClass = OrderClass.Station, unlockLevel = 1, baseFare = 22f, perKm = 50f, weight = 2f, paceKmh = 17f },
            new() { orderClass = OrderClass.Urgent, unlockLevel = 2, baseFare = 30f, perKm = 75f, weight = 2f, paceKmh = 25f },
            new() { orderClass = OrderClass.Comfort, unlockLevel = 2, baseFare = 30f, perKm = 68f, weight = 3f, paceKmh = 17f, minRank = 1 },
            new() { orderClass = OrderClass.ComfortPlus, unlockLevel = 3, baseFare = 42f, perKm = 85f, weight = 3f, paceKmh = 17.5f, minRank = 2 },
            new() { orderClass = OrderClass.Business, unlockLevel = 5, baseFare = 55f, perKm = 105f, weight = 3f, paceKmh = 18f, minRank = 3 },
            new() { orderClass = OrderClass.Vip, unlockLevel = 9, baseFare = 100f, perKm = 175f, weight = 3f, paceKmh = 19f, minRank = 4 },
        };

        [Header("Start")]
        public int startCash = 300;

        [Header("Experience")]
        public int xpPerOrder = 20;
        public float xpPerKm = 18f;
        public int xpLevelBase = 60;

        [Header("Tips and fines")]
        [Range(0f, 1f)] public float bestTip = 0.25f;
        public int redLightFine = 30;
        public int pedestrianFine = 120;

        [Header("Service")]
        public float fuelPrice = 1.2f;
        public float litresPerSecond = 6f;
        public int fullRepair = 250;
        [Tooltip("Petrol brought to a car that ran dry")]
        public int fuelHelp = 40;
        public float fuelHelpLitres = 8f;

        public Tariff Find(OrderClass kind) => Array.Find(tariffs, t => t.orderClass == kind);

        /// <summary>Experience needed to reach a level from the previous one.</summary>
        public int XpFor(int level) => Mathf.RoundToInt(xpLevelBase * Mathf.Pow(level - 1, 1.25f));
    }
}
