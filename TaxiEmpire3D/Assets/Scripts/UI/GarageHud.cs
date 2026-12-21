using System;
using TaxiEmpire.Core;
using TaxiEmpire.Economy;
using TaxiEmpire.Taxi;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>The dealership: every car from economy to luxury class, what it can do, and buy or choose buttons.</summary>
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

        public GameObject panel;
        public Button openButton, closeButton;
        public Text balance, status;
        public Row[] rows = Array.Empty<Row>();
        public VehicleController vehicle;

        private void Start()
        {
            Garage garage = Garage.Instance;
            garage.CanChange = () => vehicle.SpeedKmh < 3f && TaxiOrderManager.Instance.State == TripState.Free;
            openButton.onClick.AddListener(Toggle);
            closeButton.onClick.AddListener(() => panel.SetActive(false));
            for (int k = 0; k < rows.Length; k++)
            {
                int index = k;
                rows[k].action.onClick.AddListener(() => Act(index));
            }
            garage.Changed += Refresh;
            EconomyManager.Instance.Changed += Refresh;
            GameSettings.Changed += Refresh;
            panel.SetActive(false);
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= Refresh;
            if (Garage.Instance != null) Garage.Instance.Changed -= Refresh;
            if (EconomyManager.Instance != null) EconomyManager.Instance.Changed -= Refresh;
        }

        public void Toggle()
        {
            panel.SetActive(!panel.activeSelf);
            status.text = "";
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
            Keyboard keys = Keyboard.current;
            if (keys != null && keys.gKey.wasPressedThisFrame && !GameManager.InMenu && !GameManager.Instance.IsPaused) Toggle();
        }

        private void Act(int index)
        {
            Garage garage = Garage.Instance;
            if (index >= garage.Catalogue.Count) return;
            VehicleDefinition car = garage.Catalogue[index];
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
            BuyResult result = garage.Buy(car);
            switch (result)
            {
                case BuyResult.Bought:
                    Say(string.Format(Localization.Get("garage.bought"), car.displayName), Gold);
                    break;
                case BuyResult.NeedMoney:
                    Say(Localization.Get("notice.no_money"), Warning);
                    break;
                case BuyResult.NeedLevel:
                    Say(string.Format(Localization.Get("garage.from_level"), car.unlockLevel), Warning);
                    break;
            }
            Refresh();
        }

        private void Refresh()
        {
            if (!panel.activeSelf) return;
            Garage garage = Garage.Instance;
            EconomyManager economy = EconomyManager.Instance;
            balance.text = "$ " + economy.Cash.ToString("N0");
            for (int k = 0; k < rows.Length; k++)
            {
                Row row = rows[k];
                bool on = k < garage.Catalogue.Count;
                row.root.SetActive(on);
                if (!on) continue;
                VehicleDefinition car = garage.Catalogue[k];
                row.name.text = car.displayName;
                row.swatch.color = car.paint;
                row.kind.text = Localization.Get("vclass." + car.vehicleClass.ToString().ToLowerInvariant());
                row.stats.text = string.Format(Localization.Get("garage.stats"), Mathf.RoundToInt(car.maxSpeedKmh), Mathf.RoundToInt(car.powerHp),
                    car.zeroToHundred.ToString("0.0"), Mathf.RoundToInt(car.tankLitres));
                row.note.text = Localization.Get("garage.clients." + car.Rank);
                bool owned = garage.Owns(car), chosen = garage.Selected == car;
                bool locked = !owned && economy.Level < car.unlockLevel;
                row.action.interactable = !chosen && !locked;
                row.actionText.text = chosen ? Localization.Get("garage.chosen")
                    : owned ? Localization.Get("garage.choose")
                    : locked ? string.Format(Localization.Get("garage.from_level"), car.unlockLevel)
                    : Localization.Get("garage.buy") + "  $" + car.price.ToString("N0");
                // not enough money yet: dark red on the yellow button
                row.actionText.color = !owned && !locked && economy.Cash < car.price ? new Color(0.62f, 0.07f, 0.04f, 1f) : new Color(0.08f, 0.08f, 0.09f, 1f);
            }
        }
    }
}
