using System;
using TaxiEmpire.City;
using TaxiEmpire.Core;
using TaxiEmpire.Economy;
using TaxiEmpire.Taxi;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>Everything about work: balance, offers, current trip, turn hints, station and messages.</summary>
    public sealed class OrderHud : MonoBehaviour
    {
        [Serializable]
        public sealed class OfferRow
        {
            public GameObject root;
            public Text title, route, details, price;
            public Button accept;
        }

        private static readonly Color Gold = new(1f, 0.76f, 0.12f, 1f);
        private static readonly Color Dim = new(1f, 1f, 1f, 0.18f);
        private static readonly Color Warning = new(1f, 0.45f, 0.35f, 1f);

        public VehicleController vehicle;
        public VehicleState state;
        public WiperController wipers;
        public ServiceStation station;
        public TrafficRules rules;

        [Header("Status")]
        public Text cash, rating, level;
        public Image xpBar;

        [Header("Order card")]
        public Text cardTitle, cardAddress, cardInfo;
        public Button cardButton;
        public Text cardButtonText;

        [Header("Offers")]
        public GameObject offersPanel;
        public OfferRow[] rows = Array.Empty<OfferRow>();
        public GameObject emptyText;
        public Button closeOffers;

        [Header("Navigation")]
        public GameObject hint;
        public Image hintIcon;
        public Text hintText;
        public Sprite[] turnSprites = Array.Empty<Sprite>();   // order of TurnKind
        public Sprite arrivalSprite;

        [Header("Result")]
        public GameObject resultPanel;
        public Text resultText;
        public Image[] stars = Array.Empty<Image>();
        public Button resultButton;

        [Header("Station")]
        public GameObject stationPanel;
        public Button fillButton, repairButton;
        public Text fillText, repairText;
        public GameObject helpPanel;
        public Button callButton;
        public Text callText;

        [Header("Messages")]
        public CanvasGroup toast;
        public Text toastText;
        public GameObject help;

        private float toastUntil, resultUntil, helpUntil;
        private bool lowFuelTold, emptyTold, wiperTold;

        public void Toast(string message, Color color)
        {
            toastText.text = message;
            toastText.color = color;
            toastUntil = Time.unscaledTime + 3.5f;
        }

        public void ToggleOffers()
        {
            if (TaxiOrderManager.Instance.State != TripState.Free) return;
            offersPanel.SetActive(!offersPanel.activeSelf);
            RefreshOffers();
        }

        /// <summary>The one on screen, for other panels that need to tell the driver something.</summary>
        public static OrderHud Instance { get; private set; }

        /// <summary>A short message in the usual place, in gold.</summary>
        public void Notify(string message) => Toast(message, Gold);

        private void Awake() => Instance = this;

        private void Start()
        {
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            EconomyManager economy = EconomyManager.Instance;
            orders.OffersChanged += RefreshOffers;
            orders.StateChanged += RefreshCard;
            orders.Completed += ShowResult;
            orders.Notice += OnNotice;
            station.Notice += OnNotice;
            rules.Fined += OnFined;
            economy.Changed += RefreshStatus;
            economy.LevelUp += OnLevelUp;
            GameSettings.Changed += RefreshAll;

            cardButton.onClick.AddListener(() =>
            {
                if (orders.State == TripState.Free) ToggleOffers();
                else orders.Cancel();
            });
            closeOffers.onClick.AddListener(() => offersPanel.SetActive(false));
            resultButton.onClick.AddListener(() => resultPanel.SetActive(false));
            fillButton.onClick.AddListener(station.ToggleFilling);
            repairButton.onClick.AddListener(station.Repair);
            callButton.onClick.AddListener(station.CallHelp);
            helpPanel.SetActive(false);
            for (int k = 0; k < rows.Length; k++)
            {
                int index = k;
                rows[k].accept.onClick.AddListener(() => AcceptRow(index));
            }
            offersPanel.SetActive(false);
            resultPanel.SetActive(false);
            stationPanel.SetActive(false);
            helpUntil = GameSettings.TouchControls ? 0f : Time.unscaledTime + 14f;
            RefreshAll();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            GameSettings.Changed -= RefreshAll;
            station.Notice -= OnNotice;
            rules.Fined -= OnFined;
            if (TaxiOrderManager.Instance != null)
            {
                TaxiOrderManager.Instance.OffersChanged -= RefreshOffers;
                TaxiOrderManager.Instance.StateChanged -= RefreshCard;
                TaxiOrderManager.Instance.Completed -= ShowResult;
                TaxiOrderManager.Instance.Notice -= OnNotice;
            }
            if (EconomyManager.Instance == null) return;
            EconomyManager.Instance.Changed -= RefreshStatus;
            EconomyManager.Instance.LevelUp -= OnLevelUp;
        }

        private void AcceptRow(int index)
        {
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            if (index < orders.Offers.Count && orders.Accept(orders.Offers[index])) offersPanel.SetActive(false);
        }

        private void Update()
        {
            ReadKeys();
            UpdateTrip();
            UpdateStation();
            toast.alpha = Mathf.MoveTowards(toast.alpha, Time.unscaledTime < toastUntil ? 1f : 0f, Time.unscaledDeltaTime * 4f);
            if (resultPanel.activeSelf && Time.unscaledTime > resultUntil) resultPanel.SetActive(false);
            bool showHelp = Time.unscaledTime < helpUntil;
            if (help.activeSelf != showHelp) help.SetActive(showHelp);

            if (state.LowFuel && !lowFuelTold) Toast(Localization.Get("notice.low_fuel"), Gold);
            lowFuelTold = state.LowFuel;
            if (state.OutOfFuel && !emptyTold) Toast(Localization.Get("notice.no_fuel"), Warning);
            emptyTold = state.OutOfFuel;
            bool needWipers = WeatherSystem.Instance.WindscreenWater > 0.35f;
            if (needWipers && !wiperTold && wipers.Mode == WiperMode.Off) Toast(Localization.Get("notice.wipers"), Color.white);
            wiperTold = needWipers;
        }

        private void ReadKeys()
        {
            Keyboard keys = Keyboard.current;
            if (keys == null || GameManager.Instance.IsPaused || GameManager.InMenu) return;
            if (keys.tabKey.wasPressedThisFrame || keys.oKey.wasPressedThisFrame) ToggleOffers();
            if (keys.fKey.wasPressedThisFrame && station.AtPumps) station.ToggleFilling();
            if (keys.eKey.wasPressedThisFrame) station.CallHelp();
            if (keys.f1Key.wasPressedThisFrame) helpUntil = help.activeSelf ? 0f : float.MaxValue;
            if (!offersPanel.activeSelf) return;
            if (keys.digit1Key.wasPressedThisFrame) AcceptRow(0);
            if (keys.digit2Key.wasPressedThisFrame) AcceptRow(1);
            if (keys.digit3Key.wasPressedThisFrame) AcceptRow(2);
            if (keys.digit4Key.wasPressedThisFrame) AcceptRow(3);
        }

        private void UpdateTrip()
        {
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            Navigator navigator = Navigator.Instance;
            bool driving = orders.State is TripState.ToPickup or TripState.ToDestination;
            if (hint.activeSelf != driving) hint.SetActive(driving);
            if (!driving) return;
            bool close = navigator.Remaining < 28f;
            hintIcon.sprite = navigator.TurnAhead ? turnSprites[(int)navigator.NextTurn] : close ? arrivalSprite : turnSprites[0];
            hintText.text = close ? Localization.Get("order.stop_here") : Localization.Distance(navigator.NextTurnDistance);
            cardInfo.text = Localization.Distance(navigator.Remaining) + "    " + Localization.Duration(orders.TimeLeft) + "    $" + orders.Current.Fare;
            cardInfo.color = orders.TimeLeft < 0f ? Warning : Color.white;
        }

        private void UpdateStation()
        {
            bool dry = station.NeedsHelp;
            if (helpPanel.activeSelf != dry) helpPanel.SetActive(dry);
            if (dry)
                callText.text = station.HelpIn >= 0f ? Localization.Get("service.coming") + "  " + Mathf.CeilToInt(station.HelpIn)
                    : Localization.Get("service.call") + "  $" + station.HelpPrice;
            bool at = station.AtPumps;
            if (stationPanel.activeSelf != at) stationPanel.SetActive(at);
            if (!at) return;
            fillText.text = station.Filling
                ? Localization.Get("service.stop") + "  " + Mathf.RoundToInt(state.Fuel01 * 100f) + "%"
                : Localization.Get("service.fill") + "  $" + station.FillPrice;
            repairText.text = Localization.Get("service.repair") + "  $" + station.RepairPrice;
            repairButton.interactable = station.RepairPrice > 0;
            fillButton.interactable = station.Filling || station.FillPrice > 0;
        }

        private void RefreshAll()
        {
            RefreshStatus();
            RefreshCard();
            RefreshOffers();
        }

        private void RefreshStatus()
        {
            EconomyManager economy = EconomyManager.Instance;
            cash.text = "$ " + economy.Cash.ToString("N0");
            rating.text = economy.Rating.ToString("0.0");
            level.text = Localization.Get("hud.level") + " " + economy.Level;
            xpBar.fillAmount = economy.Xp / (float)Mathf.Max(1, economy.XpToNext);
        }

        private void RefreshCard()
        {
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            if (orders.State == TripState.Free)
            {
                cardTitle.text = Localization.Get("order.free");
                cardAddress.text = Localization.Get("order.offers") + ": " + orders.Offers.Count;
                cardInfo.text = "";
                cardButtonText.text = Localization.Get("order.open");
                return;
            }
            offersPanel.SetActive(false);
            cardTitle.text = Localization.Get(orders.State switch
            {
                TripState.ToPickup => "order.pickup", TripState.Boarding => "order.boarding", _ => "order.driving",
            });
            cardAddress.text = CityMap.Instance.Address(orders.State == TripState.ToDestination ? orders.Current.To : orders.Current.From);
            cardButtonText.text = Localization.Get("order.cancel");
        }

        private void RefreshOffers()
        {
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            if (orders.State == TripState.Free) cardAddress.text = Localization.Get("order.offers") + ": " + orders.Offers.Count;
            if (!offersPanel.activeSelf) return;
            emptyText.SetActive(orders.Offers.Count == 0);
            for (int k = 0; k < rows.Length; k++)
            {
                bool on = k < orders.Offers.Count;
                rows[k].root.SetActive(on);
                if (!on) continue;
                TaxiOrder o = orders.Offers[k];
                rows[k].title.text = Localization.Get("class." + o.Class.ToString().ToLowerInvariant())
                                     + (o.Surge > 1.01f ? "  ×" + o.Surge.ToString("0.0#") : "");
                rows[k].route.text = CityMap.Instance.Address(o.From) + "  →  " + CityMap.Instance.Address(o.To);
                rows[k].details.text = Localization.Distance(o.PickupMetres) + " " + Localization.Get("order.to_client") + ",  "
                                       + Localization.Distance(o.TripMetres) + " " + Localization.Get("order.trip")
                                       + (o.SurgeKey != null ? ",  " + Localization.Get(o.SurgeKey) : "");
                rows[k].price.text = "$" + o.Fare;
                bool allowed = orders.CanTake(o);
                rows[k].accept.interactable = allowed;
                if (!allowed)
                {
                    int rank = EconomyManager.Instance.config.Find(o.Class).minRank;
                    rows[k].details.text = string.Format(Localization.Get("order.need_class"), Localization.Get("vclass." + (rank switch
                    {
                        1 => "comfort", 2 => "comfortplus", 3 => "business", _ => "premium",
                    })));
                }
            }
        }

        private void ShowResult(TripResult r)
        {
            resultPanel.SetActive(true);
            resultUntil = Time.unscaledTime + 9f;
            resultText.text = $"{Localization.Get("result.fare")}:  ${r.Fare}\n{Localization.Get("result.tip")}:  ${r.Tip}\n{Localization.Get("result.xp")}:  +{r.Xp}";
            for (int k = 0; k < stars.Length; k++) stars[k].color = r.Stars >= k + 0.5f ? Gold : Dim;
        }

        private void OnNotice(string key) => Toast(Localization.Get(key), Warning);

        private void OnFined(string key, int fine) =>
            Toast(Localization.Get(key) + "  " + Localization.Get("notice.fine") + " $" + fine, Warning);

        private void OnLevelUp(int now) => Toast(Localization.Get("notice.level") + ": " + now, Gold);
    }
}
