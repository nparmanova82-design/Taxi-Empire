using System;
using System.Collections.Generic;
using TaxiEmpire.Economy;
using TaxiEmpire.SaveSystem;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    public enum BuyResult { Bought, AlreadyOwned, NeedLevel, NeedMoney, NotHere, NotForSale }

    /// <summary>The cars the driver owns, which one is out on the street, and the dealership that sells the rest.</summary>
    [DefaultExecutionOrder(-50)]
    public sealed class Garage : MonoBehaviour
    {
        public static Garage Instance { get; private set; }

        public VehicleDatabase database;
        public CarBody car;
        public string starter = "matiz";

        /// <summary>A new career takes one of these for free.</summary>
        public static readonly string[] FirstCars = { "tico", "matiz", "nexia1" };

        /// <summary>The cars of version 0.6 and what a career that owned them drives now.</summary>
        private static readonly Dictionary<string, string> Renamed = new()
        {
            ["bahor_c4"] = "nexia3", ["lochin_b6"] = "malibu1", ["qoya_x5"] = "equinox", ["tulpor_p7"] = "bmw5", ["shohona_l9"] = "mercedes_s",
        };

        private readonly List<string> owned = new();

        /// <summary>True until a new career has taken its first car.</summary>
        public bool ChoosingFirst { get; private set; } = true;

        public IReadOnlyList<VehicleDefinition> Catalogue => database.Vehicles;
        public VehicleDefinition Selected => car.Current;
        public event Action Changed;

        public bool Owns(VehicleDefinition model) => model != null && owned.Contains(model.id);

        /// <summary>Changing cars happens at a standstill and between trips.</summary>
        public Func<bool> CanChange { get; set; } = () => true;

        /// <summary>The first car of a career: one of the economy cars, for free.</summary>
        public bool TakeFirst(VehicleDefinition model)
        {
            if (!ChoosingFirst || model == null || Array.IndexOf(FirstCars, model.id) < 0) return false;
            owned.Clear();
            owned.Add(model.id);
            ChoosingFirst = false;
            car.Wear(model);
            Changed?.Invoke();
            if (SaveManager.Instance != null) SaveManager.Instance.Save();
            return true;
        }

        /// <summary>Keeps the car the career started in; called when the first-car offer is closed.</summary>
        public void KeepStarter()
        {
            if (!ChoosingFirst) return;
            ChoosingFirst = false;
            Changed?.Invoke();
        }

        /// <summary>A present: the car joins the garage without money or level.</summary>
        public bool Give(VehicleDefinition model)
        {
            if (model == null || Owns(model)) return false;
            owned.Add(model.id);
            Changed?.Invoke();
            if (SaveManager.Instance != null) SaveManager.Instance.Save();
            return true;
        }

        public BuyResult Buy(VehicleDefinition model)
        {
            if (Owns(model)) return BuyResult.AlreadyOwned;
            if (model.gift) return BuyResult.NotForSale;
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
            data.firstCar = !ChoosingFirst;
        }

        internal void Read(SaveData data)
        {
            owned.Clear();
            if (data.ownedCars != null)
                foreach (string saved in data.ownedCars)
                {
                    string id = Renamed.TryGetValue(saved, out string now) ? now : saved;
                    if (!owned.Contains(id) && database.Find(id) != null) owned.Add(id);
                }
            ChoosingFirst = !data.firstCar;
            if (owned.Count == 0) owned.Add(starter);
            string selected = Renamed.TryGetValue(data.selectedCar ?? "", out string renamed) ? renamed : data.selectedCar;
            VehicleDefinition chosen = database.Find(selected);
            car.Wear(Owns(chosen) ? chosen : database.Find(owned[0]));
            Changed?.Invoke();
        }
    }
}
