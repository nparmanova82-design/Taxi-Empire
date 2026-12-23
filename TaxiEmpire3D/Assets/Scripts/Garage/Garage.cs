using System;
using System.Collections.Generic;
using TaxiEmpire.Economy;
using TaxiEmpire.SaveSystem;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    public enum BuyResult { Bought, AlreadyOwned, NeedLevel, NeedMoney, NotHere, NotForSale }

    public enum TuneResult { Fitted, AlreadyFitted, NeedMoney, NotHere, NotInOrder }

    /// <summary>The cars the driver owns, which one is out on the street, and the dealership that sells the rest.</summary>
    [DefaultExecutionOrder(-50)]
    public sealed class Garage : MonoBehaviour
    {
        public static Garage Instance { get; private set; }

        public VehicleDatabase database;
        public CarBody car;
        public string starter = "matiz";

        /// <summary>A new career takes one of these for free.</summary>
        public static readonly string[] FirstCars = { "matiz", "nexia2", "spark" };

        /// <summary>Cars that left the dealership (0.6 and 0.7) and what a career that owned them drives now.</summary>
        private static readonly Dictionary<string, string> Renamed = new()
        {
            ["bahor_c4"] = "nexia3", ["lochin_b6"] = "malibu1", ["qoya_x5"] = "songplus", ["tulpor_p7"] = "mercedes_w221", ["shohona_l9"] = "mercedes_s",
            ["tico"] = "matiz", ["nexia1"] = "nexia2", ["equinox"] = "songplus", ["bmw5"] = "mercedes_w221", ["mercedes_e"] = "mercedes_w221",
            ["bmw7"] = "mercedes_s",
        };

        private readonly List<string> owned = new();
        private readonly Dictionary<string, CarTune> tunes = new();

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
            Wear(model);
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
            Wear(model);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Puts a car on the street with its own paint and parts.</summary>
        private void Wear(VehicleDefinition model)
        {
            car.Wear(model);
            car.ApplyTune(model != null && tunes.TryGetValue(model.id, out CarTune t) ? t : null);
        }

        /// <summary>What is fitted to a car (a new, factory record if nothing yet).</summary>
        public CarTune TuneOf(VehicleDefinition model)
        {
            if (model == null) return new CarTune();
            if (!tunes.TryGetValue(model.id, out CarTune t)) t = new CarTune { id = model.id };
            return t;
        }

        /// <summary>Fits option <paramref name="value"/> of <paramref name="part"/> to the car on the street.
        /// Engine, brakes and suspension go up one stage at a time and never back.</summary>
        public TuneResult Tune(TunePart part, int value)
        {
            VehicleDefinition model = Selected;
            if (model == null) return TuneResult.NotHere;
            CarTune t = TuneOf(model);
            int now = t.Get(part);
            if (value == now) return TuneResult.AlreadyFitted;
            if (CarTuning.IsUpgrade(part) && value != now + 1) return TuneResult.NotInOrder;
            if (value < 0 || value >= CarTuning.Options(part)) return TuneResult.NotInOrder;
            if (!CanChange()) return TuneResult.NotHere;
            if (!EconomyManager.Instance.TrySpend(CarTuning.Price(model, part, value))) return TuneResult.NeedMoney;
            t.Set(part, value);
            tunes[model.id] = t;
            car.ApplyTune(t);
            Changed?.Invoke();
            if (SaveManager.Instance != null) SaveManager.Instance.Save();
            return TuneResult.Fitted;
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
            data.tunes = new List<CarTune>(tunes.Values);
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
            tunes.Clear();
            if (data.tunes != null)
                foreach (CarTune t in data.tunes)
                    if (t != null && !string.IsNullOrEmpty(t.id) && database.Find(t.id) != null)
                    {
                        t.paint = Mathf.Clamp(t.paint, 0, CarTuning.Options(TunePart.Paint) - 1);
                        t.rims = Mathf.Clamp(t.rims, 0, CarTuning.Options(TunePart.Rims) - 1);
                        t.tint = Mathf.Clamp(t.tint, 0, CarTuning.Options(TunePart.Tint) - 1);
                        t.engine = Mathf.Clamp(t.engine, 0, CarTuning.Stages);
                        t.brakes = Mathf.Clamp(t.brakes, 0, CarTuning.Stages);
                        t.suspension = Mathf.Clamp(t.suspension, 0, CarTuning.Stages);
                        tunes[t.id] = t;
                    }
            if (owned.Count == 0) owned.Add(starter);
            string selected = Renamed.TryGetValue(data.selectedCar ?? "", out string renamed) ? renamed : data.selectedCar;
            VehicleDefinition chosen = database.Find(selected);
            Wear(Owns(chosen) ? chosen : database.Find(owned[0]));
            Changed?.Invoke();
        }
    }
}
