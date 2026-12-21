using System;
using System.Collections.Generic;
using TaxiEmpire.Economy;
using TaxiEmpire.SaveSystem;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    public enum BuyResult { Bought, AlreadyOwned, NeedLevel, NeedMoney, NotHere }

    /// <summary>The cars the driver owns, which one is out on the street, and the dealership that sells the rest.</summary>
    [DefaultExecutionOrder(-50)]
    public sealed class Garage : MonoBehaviour
    {
        public static Garage Instance { get; private set; }

        public VehicleDatabase database;
        public CarBody car;
        public string starter = "karvon_s1";

        private readonly List<string> owned = new();

        public IReadOnlyList<VehicleDefinition> Catalogue => database.Vehicles;
        public VehicleDefinition Selected => car.Current;
        public event Action Changed;

        public bool Owns(VehicleDefinition model) => model != null && owned.Contains(model.id);

        /// <summary>Changing cars happens at a standstill and between trips.</summary>
        public Func<bool> CanChange { get; set; } = () => true;

        public BuyResult Buy(VehicleDefinition model)
        {
            if (Owns(model)) return BuyResult.AlreadyOwned;
            if (EconomyManager.Instance.Level < model.unlockLevel) return BuyResult.NeedLevel;
            if (!CanChange()) return BuyResult.NotHere;
            if (!EconomyManager.Instance.TrySpend(model.price)) return BuyResult.NeedMoney;
            owned.Add(model.id);
            Select(model);
            if (SaveManager.Instance != null) SaveManager.Instance.Save();
            return BuyResult.Bought;
        }

        public bool Select(VehicleDefinition model)
        {
            if (!Owns(model) || !CanChange()) return false;
            car.Wear(model);
            Changed?.Invoke();
            return true;
        }

        private void Awake()
        {
            Instance = this;
            owned.Add(starter);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        internal void Write(SaveData data)
        {
            data.ownedCars = new List<string>(owned);
            data.selectedCar = Selected != null ? Selected.id : starter;
        }

        internal void Read(SaveData data)
        {
            owned.Clear();
            owned.Add(starter);
            if (data.ownedCars != null)
                foreach (string id in data.ownedCars)
                    if (!owned.Contains(id) && database.Find(id) != null) owned.Add(id);
            VehicleDefinition chosen = database.Find(data.selectedCar);
            car.Wear(Owns(chosen) ? chosen : database.Find(starter));
            Changed?.Invoke();
        }
    }
}
