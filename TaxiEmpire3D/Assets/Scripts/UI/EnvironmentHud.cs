using System;
using TaxiEmpire.Core;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>Clock with a weather icon, and the panel where the player sets both.</summary>
    public sealed class EnvironmentHud : MonoBehaviour
    {
        private static readonly Color Chosen = new(1f, 0.76f, 0.12f, 1f);
        private static readonly Color Plain = new(1f, 1f, 1f, 0.16f);

        public Button openButton, closeButton;
        public Text clock;
        public Image weatherIcon;
        public Sprite[] weatherSprites = Array.Empty<Sprite>();   // order of WeatherKind
        public GameObject panel;
        public Slider hour;
        public Text hourValue;
        public Button[] weatherButtons = Array.Empty<Button>();
        public Button flowButton, automaticButton;
        public Text flowValue, automaticValue;

        private int shownMinute = -1;

        public bool IsOpen => panel.activeSelf;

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
            Refresh();
        }

        private void Start()
        {
            GameManager.AddCloser(closer = EscClose);
            panel.SetActive(false);
            openButton.onClick.AddListener(Toggle);
            closeButton.onClick.AddListener(Toggle);
            hour.onValueChanged.AddListener(v => TimeOfDay.Instance.SetHour(v));
            for (int k = 0; k < weatherButtons.Length; k++)
            {
                var kind = (WeatherKind)k;
                weatherButtons[k].onClick.AddListener(() =>
                {
                    WeatherSystem.Instance.Automatic = false;  // a manual choice stays until the player changes it
                    WeatherSystem.Instance.Set(kind);
                });
            }
            flowButton.onClick.AddListener(() =>
            {
                TimeOfDay.Instance.Flowing = !TimeOfDay.Instance.Flowing;
                Refresh();
            });
            automaticButton.onClick.AddListener(() =>
            {
                WeatherSystem.Instance.Automatic = !WeatherSystem.Instance.Automatic;
                Refresh();
            });
            WeatherSystem.Instance.Changed += OnWeather;
            GameSettings.Changed += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            GameManager.RemoveCloser(closer);
            GameSettings.Changed -= Refresh;
            if (WeatherSystem.Instance != null) WeatherSystem.Instance.Changed -= OnWeather;
        }

        private void OnWeather(WeatherKind kind) => Refresh();

        private void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys != null && keys.tKey.wasPressedThisFrame && !GameManager.Instance.IsPaused && !GameManager.InMenu) Toggle();
            TimeOfDay time = TimeOfDay.Instance;
            int minute = (int)(time.Hour * 60f);
            if (minute == shownMinute) return;
            shownMinute = minute;
            clock.text = time.Clock;
            hourValue.text = time.Clock;
            hour.SetValueWithoutNotify(time.Hour);
        }

        private void Refresh()
        {
            WeatherSystem weather = WeatherSystem.Instance;
            weatherIcon.sprite = weatherSprites[(int)weather.Kind];
            for (int k = 0; k < weatherButtons.Length; k++)
                weatherButtons[k].image.color = k == (int)weather.Kind ? Chosen : Plain;
            flowValue.text = Localization.Get(TimeOfDay.Instance.Flowing ? "common.on" : "common.off");
            automaticValue.text = Localization.Get(weather.Automatic ? "common.on" : "common.off");
        }
    }
}
