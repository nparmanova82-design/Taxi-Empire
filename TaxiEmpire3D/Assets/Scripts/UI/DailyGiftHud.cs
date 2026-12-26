using System;
using TaxiEmpire.Core;
using TaxiEmpire.Economy;
using TaxiEmpire.Player;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>Seven cards of the daily present; opens by itself once a day when a present is waiting.</summary>
    public sealed class DailyGiftHud : MonoBehaviour
    {
        [Serializable]
        public sealed class Card
        {
            public Image back, icon, check;
            public Text day, prize;
        }

        private static readonly Color Gold = new(1f, 0.76f, 0.12f, 1f);
        private static readonly Color Taken = new(1f, 1f, 1f, 0.06f), Waiting = new(1f, 1f, 1f, 0.12f);

        public GameObject panel;
        public Button openButton, closeButton, claimButton;
        public Text claimText, status;
        public Image badge;
        public Card[] cards = Array.Empty<Card>();
        public GarageHud garage;

        /// <summary>Opens by itself when a present waits; tests that are not about presents switch it off.</summary>
        public static bool AutoOffer = true;

        private bool offered, byItself;
        private PlayerController player;
        private float blink;

        public bool IsOpen => panel.activeSelf;

        private void Start()
        {
            GameManager.AddCloser(closer = EscClose);
            openButton.onClick.AddListener(Toggle);
            closeButton.onClick.AddListener(() => panel.SetActive(false));
            claimButton.onClick.AddListener(Claim);
            DailyGift.Instance.Changed += Refresh;
            GameSettings.Changed += Refresh;
            panel.SetActive(false);
        }

        private void OnDestroy()
        {
            GameManager.RemoveCloser(closer);
            GameSettings.Changed -= Refresh;
            if (DailyGift.Instance != null) DailyGift.Instance.Changed -= Refresh;
        }

        private Func<bool> closer;

        private bool EscClose()
        {
            if (!IsOpen) return false;
            Toggle();
            return true;
        }

        public void Toggle()
        {
            panel.SetActive(!panel.activeSelf);
            status.text = "";
            Refresh();
        }

        private void Update()
        {
            DailyGift gift = DailyGift.Instance;
            bool ready = gift.Ready;
            badge.gameObject.SetActive(ready);
            if (ready)
            {
                blink += Time.unscaledDeltaTime;
                badge.transform.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin(blink * 6f));
            }
            if (GameManager.InMenu || GameManager.Instance == null || GameManager.Instance.IsPaused) return;
            // once a session, after the first car is chosen and the dealership is closed; never over the road of a
            // driver who is already on the way: then the blinking present on the screen is enough
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (player != null && player.Vehicle != null && player.Vehicle.SpeedKmh > 5f)
            {
                if (byItself) panel.SetActive(false);
                byItself = false;
                offered = true;
            }
            if (AutoOffer && !offered && ready && !Garage.Instance.ChoosingFirst && (garage == null || !garage.IsOpen))
            {
                offered = byItself = true;
                panel.SetActive(true);
                status.text = "";
                Refresh();
            }
        }

        private void Claim()
        {
            DailyGift.Present got = DailyGift.Instance.Claim();
            if (got.Day == 0) return;
            string text = got.Car != null ? string.Format(Localization.Get("gift.got_car"), got.Car.FullName)
                : string.Format(Localization.Get("gift.got_money"), got.Money.ToString("N0"));
            status.text = text;
            status.color = Gold;
            if (OrderHud.Instance != null) OrderHud.Instance.Notify(text);
            Refresh();
        }

        private void Refresh()
        {
            if (!panel.activeSelf) return;
            DailyGift gift = DailyGift.Instance;
            int taken = gift.Taken, next = gift.Next;
            bool ready = gift.Ready;
            for (int k = 0; k < cards.Length && k < DailyGift.Days; k++)
            {
                Card card = cards[k];
                DailyGift.Present p = gift.Gift(k);
                bool done = k < taken, today = ready && k == next;
                card.day.text = string.Format(Localization.Get("gift.day"), k + 1);
                card.prize.text = p.Car != null ? p.Car.FullName : "$ " + p.Money.ToString("N0");
                card.icon.sprite = p.Car != null ? carSprite : giftSprite;
                card.icon.color = done ? new Color(1f, 1f, 1f, 0.35f) : today || p.Car != null ? Gold : Color.white;
                card.back.color = today ? new Color(1f, 0.76f, 0.12f, 0.28f) : done ? Taken : Waiting;
                card.check.gameObject.SetActive(done);
            }
            claimButton.interactable = ready;
            claimText.text = Localization.Get(ready ? "gift.claim" : "gift.tomorrow");
        }

        public Sprite giftSprite, carSprite;
    }
}
