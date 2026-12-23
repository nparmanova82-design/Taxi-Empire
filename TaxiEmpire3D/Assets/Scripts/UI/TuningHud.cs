using System;
using TaxiEmpire.Core;
using TaxiEmpire.Economy;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>The tuning shop beside the car: paint, rims and window film shown on the car while choosing,
    /// and three stages each of engine, brakes and suspension.</summary>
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
        private static readonly Color FactoryRim = new(0.72f, 0.73f, 0.75f, 1f);

        public GameObject panel;
        public Button openButton, closeButton;
        public Text title, balance, status;
        public Row[] rows = Array.Empty<Row>();
        public CarBody car;

        private readonly int[] choice = new int[CarTuning.Parts.Length];

        public bool IsOpen => panel.activeSelf;

        private void Start()
        {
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

        public void Open()
        {
            if (Garage.Instance.ChoosingFirst || Garage.Instance.Selected == null) return;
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
        }

        private void Step(int index, int delta)
        {
            TunePart part = CarTuning.Parts[index];
            int count = CarTuning.Options(part);
            choice[index] = (choice[index] + delta + count) % count;
            status.text = "";
            Preview();
            Refresh();
        }

        /// <summary>Shows the chosen looks on the car, with the parts that are really fitted.</summary>
        private void Preview()
        {
            CarTune fitted = Garage.Instance.TuneOf(Garage.Instance.Selected);
            var look = new CarTune
            {
                id = fitted.id, paint = choice[(int)TunePart.Paint], rims = choice[(int)TunePart.Rims], tint = choice[(int)TunePart.Tint],
                engine = fitted.engine, brakes = fitted.brakes, suspension = fitted.suspension,
            };
            car.ApplyTune(look);
        }

        private void Fit(int index)
        {
            Garage garage = Garage.Instance;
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
            TunePart.Brakes => string.Format(Localization.Get("tune.effect.brakes"), 8 * stage),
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
            for (int k = 0; k < rows.Length && k < CarTuning.Parts.Length; k++)
            {
                Row row = rows[k];
                TunePart part = CarTuning.Parts[k];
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
                int pick = choice[k];
                row.effect.text = "";
                row.value.text = pick == 0 ? Localization.Get("tune.factory") : Localization.Get($"tune.{key}.{pick}");
                row.swatch.gameObject.SetActive(part != TunePart.Tint);
                row.swatch.color = part == TunePart.Paint ? (pick > 0 ? CarTuning.Paints[pick - 1] : model.paint)
                    : pick > 0 ? CarTuning.Rims[pick - 1] : FactoryRim;
                bool same = pick == now;
                int cost = CarTuning.Price(model, part, pick);
                row.action.interactable = !same;
                row.actionText.text = same ? Localization.Get("tune.installed")
                    : cost == 0 ? Localization.Get("tune.restore") : Localization.Get("tune.install") + "  $" + cost.ToString("N0");
                row.actionText.color = !same && EconomyManager.Instance.Cash < cost ? new Color(0.62f, 0.07f, 0.04f, 1f) : DarkText;
            }
        }
    }
}
