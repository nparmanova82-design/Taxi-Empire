using System;
using TaxiEmpire.Audio;
using TaxiEmpire.City;
using TaxiEmpire.Core;
using TaxiEmpire.Economy;
using TaxiEmpire.Taxi;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>The menu of the tuning centre. It opens by itself when the car stops inside a bay; anywhere else the
    /// button only shows the way there. Everything is tried on the real car before it is paid for.</summary>
    public sealed class TuningHud : MonoBehaviour
    {
        [Serializable]
        public sealed class Row
        {
            public Text name, value, effect;
            public Image swatch;
            public Button previous, next, action;
            public Text actionText;
        }

        private static readonly Color Gold = new(1f, 0.76f, 0.12f, 1f);
        private static readonly Color Warning = new(1f, 0.45f, 0.35f, 1f);
        private static readonly Color DarkText = new(0.08f, 0.08f, 0.09f, 1f);
        private static readonly Color Soft = new(0.20f, 0.24f, 0.31f, 1f);
        private static readonly Color FactoryRim = new(0.72f, 0.73f, 0.75f, 1f);

        public GameObject panel;
        public Button openButton, closeButton;
        public Button[] tabs = Array.Empty<Button>();
        public Text title, balance, status;
        public Row[] rows = Array.Empty<Row>();
        public CarBody car;

        private readonly int[] choice = new int[CarTuning.Parts.Length];
        private VehicleController vehicle;
        private bool greeted;
        private float hornUntil;
        private int page;

        public bool IsOpen => panel.activeSelf;
        public int Page => page;

        /// <summary>The car stands inside a bay of the centre, with nobody waiting for a ride.</summary>
        private bool InBay => TuningCentre.Instance != null && TuningCentre.Instance.Inside(car.transform.position);
        private bool Ready => InBay && vehicle.SpeedKmh < 3f && TaxiOrderManager.Instance.State == TripState.Free;

        private void Start()
        {
            vehicle = car.GetComponent<VehicleController>();
            GameManager.AddCloser(closer = EscClose);
            if (openButton != null) openButton.onClick.AddListener(Toggle);
            closeButton.onClick.AddListener(Close);
            for (int k = 0; k < rows.Length; k++)
            {
                int index = k;
                rows[k].previous.onClick.AddListener(() => Step(index, -1));
                rows[k].next.onClick.AddListener(() => Step(index, 1));
                rows[k].action.onClick.AddListener(() => Fit(index));
            }
            for (int k = 0; k < tabs.Length; k++)
            {
                int index = k;
                tabs[k].onClick.AddListener(() => ShowPage(index));
            }
            Garage.Instance.CanTune = () => Ready;
            Garage.Instance.Changed += Refresh;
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
            if (!IsOpen) return false;
            Close();
            return true;
        }

        public void Toggle()
        {
            if (panel.activeSelf) Close();
            else Open();
        }

        public void ShowPage(int index)
        {
            page = Mathf.Clamp(index, 0, CarTuning.Parts.Length / CarTuning.PerPage - 1);
            Refresh();
        }

        public void Open()
        {
            if (Garage.Instance.ChoosingFirst || Garage.Instance.Selected == null) return;
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            if (!InBay)
            {
                bool free = orders.State == TripState.Free;
                if (free && TuningCentre.Instance != null) Navigator.Instance.SetTarget(TuningCentre.Instance.entrance);
                orders.Tell(free ? "tune.go" : "tune.busy");
                return;
            }
            if (!Ready)
            {
                orders.Tell(orders.State == TripState.Free ? "garage.stop_first" : "tune.busy");
                return;
            }
            CarTune fitted = Garage.Instance.TuneOf(Garage.Instance.Selected);
            for (int k = 0; k < choice.Length; k++) choice[k] = fitted.Get(CarTuning.Parts[k]);
            status.text = "";
            panel.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            if (!panel.activeSelf) return;
            panel.SetActive(false);
            // whatever was only being looked at comes off again
            car.ApplyTune(Garage.Instance.TuneOf(Garage.Instance.Selected));
        }

        private void Update()
        {
            if (GameManager.InMenu || GameManager.Instance == null || GameManager.Instance.IsPaused) return;
            Keyboard keys = Keyboard.current;
            if (keys != null && keys.uKey.wasPressedThisFrame) Toggle();
            if (!InBay)
            {
                greeted = false;
                if (IsOpen) Close();
            }
            else if (!greeted && Ready)
            {
                greeted = true;
                if (!IsOpen) Open();
            }
            else if (IsOpen && vehicle.SpeedKmh > 6f) Close();
        }

        private void LateUpdate()
        {
            // a short sample of the horn being tried; the player's own key is read earlier in the frame
            if (Time.time < hornUntil) car.GetComponent<VehicleAudio>().SetHorn(true);
        }

        private int PartOf(int row) => page * CarTuning.PerPage + row;

        private void Step(int row, int delta)
        {
            int index = PartOf(row);
            TunePart part = CarTuning.Parts[index];
            int count = CarTuning.Options(part);
            choice[index] = (choice[index] + delta + count) % count;
            status.text = "";
            Preview();
            if (part == TunePart.Horn) hornUntil = Time.time + (choice[index] == 3 ? 1.2f : 0.7f);
            Refresh();
        }

        /// <summary>Shows the chosen looks on the car, with the mechanics that are really fitted.</summary>
        private void Preview()
        {
            CarTune look = Garage.Instance.TuneOf(Garage.Instance.Selected).Copy();
            for (int k = 0; k < choice.Length; k++)
                if (!CarTuning.IsUpgrade(CarTuning.Parts[k])) look.Set(CarTuning.Parts[k], choice[k]);
            car.ApplyTune(look);
        }

        private void Fit(int row)
        {
            Garage garage = Garage.Instance;
            int index = PartOf(row);
            TunePart part = CarTuning.Parts[index];
            int value = CarTuning.IsUpgrade(part) ? garage.TuneOf(garage.Selected).Get(part) + 1 : choice[index];
            switch (garage.Tune(part, value))
            {
                case TuneResult.Fitted:
                    Say(Localization.Get("tune.fitted"), Gold);
                    if (CarTuning.IsUpgrade(part)) choice[index] = value;
                    Preview();
                    break;
                case TuneResult.NeedMoney:
                    Say(Localization.Get("notice.no_money"), Warning);
                    break;
                case TuneResult.NotHere:
                    Say(Localization.Get("garage.stop_first"), Warning);
                    break;
            }
            Refresh();
        }

        private void Say(string text, Color color)
        {
            status.text = text;
            status.color = color;
        }

        private static string Effect(TunePart part, int stage) => part switch
        {
            TunePart.Engine => string.Format(Localization.Get("tune.effect.engine"), 8 * stage, 3 * stage),
            TunePart.Turbo => string.Format(Localization.Get("tune.effect.engine"), 6 * stage, 2 * stage),
            TunePart.Gearbox => string.Format(Localization.Get("tune.effect.engine"), 3 * stage, 2 * stage),
            TunePart.Brakes => string.Format(Localization.Get("tune.effect.brakes"), 8 * stage),
            TunePart.Tyres => string.Format(Localization.Get("tune.effect.tyres"), 5 * stage),
            TunePart.Suspension => string.Format(Localization.Get("tune.effect.suspension"), 4 * stage, Mathf.RoundToInt(16 * stage / 10f)),
            _ => "",
        };

        private void Refresh()
        {
            if (!panel.activeSelf) return;
            Garage garage = Garage.Instance;
            VehicleDefinition model = garage.Selected;
            if (model == null) return;
            CarTune fitted = garage.TuneOf(model);
            title.text = Localization.Get("tune.title") + " — " + model.FullName;
            balance.text = "$ " + EconomyManager.Instance.Cash.ToString("N0");
            for (int k = 0; k < tabs.Length; k++)
            {
                tabs[k].image.color = k == page ? Gold : Soft;
                tabs[k].GetComponentInChildren<Text>().color = k == page ? DarkText : Color.white;
            }
            for (int k = 0; k < rows.Length; k++)
            {
                Row row = rows[k];
                int index = PartOf(k);
                TunePart part = CarTuning.Parts[index];
                string key = part.ToString().ToLowerInvariant();
                row.name.text = Localization.Get("tune." + key);
                bool upgrade = CarTuning.IsUpgrade(part);
                row.previous.gameObject.SetActive(!upgrade);
                row.next.gameObject.SetActive(!upgrade);
                int now = fitted.Get(part);
                if (upgrade)
                {
                    row.swatch.gameObject.SetActive(false);
                    row.value.text = now == 0 ? Localization.Get("tune.stock") : string.Format(Localization.Get("tune.stage"), now, CarTuning.Stages);
                    row.effect.text = now > 0 ? Effect(part, now) : "";
                    bool max = now >= CarTuning.Stages;
                    int price = max ? 0 : CarTuning.Price(model, part, now + 1);
                    row.action.interactable = !max;
                    row.actionText.text = max ? Localization.Get("tune.max") : string.Format(Localization.Get("tune.upgrade"), now + 1) + "  $" + price.ToString("N0");
                    row.actionText.color = !max && EconomyManager.Instance.Cash < price ? new Color(0.62f, 0.07f, 0.04f, 1f) : DarkText;
                    continue;
                }
                int pick = choice[index];
                row.effect.text = "";
                row.value.text = pick > 0 ? Localization.Get($"tune.{key}.{pick}") : Localization.Get(Absent(part) ? "tune.none" : "tune.factory");
                Color? swatch = CarTuning.Colour(part, pick) ?? (part == TunePart.Paint ? model.paint : part == TunePart.Rims ? FactoryRim : (Color?)null);
                row.swatch.gameObject.SetActive(swatch != null);
                if (swatch != null) row.swatch.color = swatch.Value;
                bool same = pick == now;
                int cost = CarTuning.Price(model, part, pick);
                row.action.interactable = !same;
                row.actionText.text = same ? Localization.Get("tune.installed")
                    : cost == 0 ? Localization.Get("tune.restore") : Localization.Get("tune.install") + "  $" + cost.ToString("N0");
                row.actionText.color = !same && EconomyManager.Instance.Cash < cost ? new Color(0.62f, 0.07f, 0.04f, 1f) : DarkText;
            }
        }

        /// <summary>Parts a car leaves the factory without.</summary>
        private static bool Absent(TunePart part) => part is TunePart.Spoiler or TunePart.BodyKit or TunePart.Neon;
    }
}
