using System;
using System.Globalization;
using TaxiEmpire.SaveSystem;
using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.Economy
{
    /// <summary>Seven presents for seven days of play: money on days one to six and a Chevrolet Tahoe on the seventh.
    /// Days do not have to follow each other; each calendar day with a visit opens the next present.</summary>
    public sealed class DailyGift : MonoBehaviour
    {
        public const int Days = 7;
        public const string CarId = "tahoe";
        /// <summary>Paid on the seventh day when the Tahoe is already in the garage.</summary>
        public const int CarOwnedMoney = 10000;
        public static readonly int[] Money = { 300, 500, 800, 1200, 1800, 2500, 0 };

        public static DailyGift Instance { get; private set; }

        /// <summary>Today's date; tests move it.</summary>
        public static Func<DateTime> Today = () => DateTime.Now.Date;

        private int taken;          // presents of the current round already taken, 0..7
        private string lastDay = "";

        public event Action Changed;

        private static string Key(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>True when today's present is still waiting.</summary>
        public bool Ready => lastDay != Key(Today());

        /// <summary>The present that comes next (0 = day one); a finished round starts again.</summary>
        public int Next => taken >= Days && Ready ? 0 : Mathf.Min(taken, Days - 1);

        /// <summary>How many presents of the round shown are taken.</summary>
        public int Taken => taken >= Days && Ready ? 0 : taken;

        public readonly struct Present
        {
            public readonly int Day, Money;
            public readonly VehicleDefinition Car;

            public Present(int day, int money, VehicleDefinition car) => (Day, Money, Car) = (day, money, car);
        }

        /// <summary>What day <paramref name="index"/> gives (the car only while it is not owned yet).</summary>
        public Present Gift(int index)
        {
            VehicleDefinition car = null;
            int money = Money[index];
            if (index == Days - 1)
            {
                Garage garage = Garage.Instance;
                car = garage != null ? garage.database.Find(CarId) : null;
                if (car == null || garage.Owns(car))
                {
                    car = null;
                    money = CarOwnedMoney;
                }
            }
            return new Present(index + 1, money, car);
        }

        /// <summary>Takes today's present; returns what it was, or a day of 0 when there is nothing to take.</summary>
        public Present Claim()
        {
            if (!Ready) return default;
            if (taken >= Days) taken = 0;
            Present gift = Gift(taken);
            if (gift.Car != null) Garage.Instance.Give(gift.Car);
            if (gift.Money > 0) EconomyManager.Instance.Earn(gift.Money);
            taken++;
            lastDay = Key(Today());
            Changed?.Invoke();
            if (SaveManager.Instance != null) SaveManager.Instance.Save();
            return gift;
        }

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        internal void Write(SaveData data)
        {
            data.giftDays = taken;
            data.giftDate = lastDay;
        }

        internal void Read(SaveData data)
        {
            taken = Mathf.Clamp(data.giftDays, 0, Days);
            lastDay = data.giftDate ?? "";
            Changed?.Invoke();
        }
    }
}
