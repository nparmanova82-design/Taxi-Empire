using System;
using System.Collections.Generic;
using System.Linq;
using TaxiEmpire.Core;
using TaxiEmpire.Economy;
using TaxiEmpire.Taxi;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>The dealership: four tabs from economy to premium, what each car can do, and buy or choose buttons.
    /// A new career opens it once to take its first car for free.</summary>
    public sealed class GarageHud : MonoBehaviour
    {
        [Serializable]
        public sealed class Row
        {
            public GameObject root;
            public Image swatch;
            public Text name, kind, stats, note;
            public Button action;
            public Text actionText;
        }

        private static readonly Color Gold = new(1f, 0.76f, 0.12f, 1f);
        private static readonly Color Warning = new(1f, 0.45f, 0.35f, 1f);
        private static readonly Color TabOn = new(1f, 0.76f, 0.12f, 1f), TabOff = new(1f, 1f, 1f, 0.12f);

        public GameObject panel;
        public Button openButton, closeButton, tuneButton;
        public Text title, balance, status;
        public TuningHud tuning;
        public Button[] tabs = Array.Empty<Button>();
        public Row[] rows = Array.Empty<Row>();
        public VehicleController vehicle;

        private readonly List<VehicleDefinition> shown = new();
        private int tab;
        private bool offered;

        public bool IsOpen => panel.activeSelf;

        /// <summary>Which tab a class belongs to: start, comfort, comfort+, business (with SUVs), premium (with luxury).</summary>
        public static int TabOf(VehicleClass kind) => kind switch
        {
            VehicleClass.Economy => 0, VehicleClass.Comfort => 1, VehicleClass.ComfortPlus => 2, VehicleClass.Business or VehicleClass.Suv => 3, _ => 4,
        };

        private void Start()
        {
            GameManager.AddCloser(closer = EscClose);
            Garage garage = Garage.Instance;
            garage.CanChange = () => vehicle.SpeedKmh < 3f && TaxiOrderManager.Instance.State == TripState.Free;
            openButton.onClick.AddListener(Toggle);
            closeButton.onClick.AddListener(Close);
            if (tuneButton != null)
                tuneButton.onClick.AddListener(() =>
                {
                    Close();
                    tuning.Open();
                });
            for (int k = 0; k < rows.Length; k++)
            {
                int index = k;
                rows[k].action.onClick.AddListener(() => Act(index));
            }
            for (int k = 0; k < tabs.Length; k++)
            {
                int index = k;
                tabs[k].onClick.AddListener(() => ShowTab(index));
            }
            garage.Changed += Refresh;
            EconomyManager.Instance.Changed += Refresh;
            GameSettings.Changed += Refresh;
            panel.SetActive(false);
        }

        private void OnDestroy()
        {
            GameManager.RemoveCloser(closer);
            GameSettings.Changed -= Refresh;
            if (Garage.Instance != null) Garage.Instance.Changed -= Refresh;
            if (EconomyManager.Instance != null) EconomyManager.Instance.Changed -= Refresh;
        }

        private Func<bool> closer;

        private bool EscClose()
        {
            // the first car must be chosen: Esc then pauses as usual
            if (!IsOpen || Garage.Instance.ChoosingFirst) return false;
            Close();
            return true;
        }

        public void Toggle()
        {
            if (panel.activeSelf) Close();
            else Open(Garage.Instance.Selected != null ? TabOf(Garage.Instance.Selected.vehicleClass) : 0);
        }

        public void Open(int startTab)
        {
            panel.SetActive(true);
            status.text = "";
            ShowTab(Garage.Instance.ChoosingFirst ? 0 : startTab);
        }

        private void Close()
        {
            panel.SetActive(false);
            // closing the first-car offer keeps the car the career started in
            if (Garage.Instance.ChoosingFirst) Garage.Instance.KeepStarter();
        }

        private void ShowTab(int index)
        {
            tab = Garage.Instance.ChoosingFirst ? 0 : Mathf.Clamp(index, 0, 3);
            Refresh();
        }

        /// <summary>The panel covers the usual messages, so it shows its own.</summary>
        private void Say(string text, Color color)
        {
            status.text = text;
            status.color = color;
        }

        private void Update()
        {
            if (GameManager.InMenu || GameManager.Instance == null || GameManager.Instance.IsPaused) return;
            // a new career: offer the three economy cars once the menu is gone
            if (!offered && Garage.Instance.ChoosingFirst)
            {
                offered = true;
                Open(0);
            }
            Keyboard keys = Keyboard.current;
            if (keys != null && keys.gKey.wasPressedThisFrame) Toggle();
        }

        private void Act(int index)
        {
            Garage garage = Garage.Instance;
            if (index >= shown.Count) return;
            VehicleDefinition car = shown[index];
            if (garage.ChoosingFirst)
            {
                if (garage.TakeFirst(car))
                {
                    panel.SetActive(false);
                    if (OrderHud.Instance != null) OrderHud.Instance.Notify(string.Format(Localization.Get("garage.first_taken"), car.FullName));
                }
                return;
            }
            if (!garage.CanChange())
            {
                Say(Localization.Get("garage.stop_first"), Warning);
                return;
            }
            if (garage.Owns(car))
            {
                garage.Select(car);
                return;
            }
            switch (garage.Buy(car))
            {
                case BuyResult.Bought:
                    Say(string.Format(Localization.Get("garage.bought"), car.FullName), Gold);
                    break;
                case BuyResult.NeedMoney:
                    Say(Localization.Get("notice.no_money"), Warning);
                    break;
                case BuyResult.NeedLevel:
                    Say(string.Format(Localization.Get("garage.from_level"), car.unlockLevel), Warning);
                    break;
                case BuyResult.NotForSale:
                    Say(Localization.Get("garage.gift_only"), Warning);
                    break;
            }
            Refresh();
        }

        private void Refresh()
        {
            if (!panel.activeSelf) return;
            Garage garage = Garage.Instance;
            EconomyManager economy = EconomyManager.Instance;
            bool first = garage.ChoosingFirst;
            title.text = Localization.Get(first ? "garage.first_title" : "garage.title");
            if (tuneButton != null) tuneButton.gameObject.SetActive(!first);
            balance.text = "$ " + economy.Cash.ToString("N0");
            for (int k = 0; k < tabs.Length; k++)
            {
                tabs[k].gameObject.SetActive(!first || k == 0);
                tabs[k].GetComponent<Image>().color = k == tab ? TabOn : TabOff;
                tabs[k].GetComponentInChildren<Text>().color = k == tab ? new Color(0.08f, 0.08f, 0.09f, 1f) : Color.white;
            }
            shown.Clear();
            shown.AddRange(garage.Catalogue.Where(c => TabOf(c.vehicleClass) == tab && (!first || Array.IndexOf(Garage.FirstCars, c.id) >= 0))
                .OrderBy(c => c.gift ? 1 : 0).ThenBy(c => c.price));
            for (int k = 0; k < rows.Length; k++)
            {
                Row row = rows[k];
                bool on = k < shown.Count;
                row.root.SetActive(on);
                if (!on) continue;
                VehicleDefinition car = shown[k];
                row.name.text = car.FullName;
                row.swatch.color = car.paint;
                row.kind.text = Localization.Get("vclass." + car.vehicleClass.ToString().ToLowerInvariant());
                row.stats.text = string.Format(Localization.Get("garage.stats"), Mathf.RoundToInt(car.maxSpeedKmh), Mathf.RoundToInt(car.powerHp),
                    car.zeroToHundred.ToString("0.0"), Mathf.RoundToInt(car.tankLitres));
                row.note.text = Localization.Get("garage.clients." + car.Rank);
                bool owned = garage.Owns(car), chosen = garage.Selected == car && !first;
                bool locked = !first && !owned && (car.gift || economy.Level < car.unlockLevel);
                row.action.interactable = !chosen && !locked;
                row.actionText.text = first ? Localization.Get("garage.take_free")
                    : chosen ? Localization.Get("garage.chosen")
                    : owned ? Localization.Get("garage.choose")
                    : car.gift ? Localization.Get("garage.gift_only")
                    : locked ? string.Format(Localization.Get("garage.from_level"), car.unlockLevel)
                    : Localization.Get("garage.buy") + "  $" + car.price.ToString("N0");
                // not enough money yet: dark red on the yellow button
                row.actionText.color = !first && !owned && !locked && economy.Cash < car.price ? new Color(0.62f, 0.07f, 0.04f, 1f) : new Color(0.08f, 0.08f, 0.09f, 1f);
            }
        }
    }
}
