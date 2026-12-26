using System;
using TaxiEmpire.Core;
using TaxiEmpire.Player;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>Driving HUD and the pause menu with settings.</summary>
    public sealed class HudController : MonoBehaviour
    {
        [Serializable]
        public sealed class View
        {
            [Header("Driving")]
            public GameObject drivingGroup;
            public GameObject dial;
            public Text speed;
            public Text gear;
            public Image rpmBar;
            public Image leftSignal;
            public Image rightSignal;
            public Image headlights;
            public Button leftSignalButton;
            public Button rightSignalButton;
            public Image hazard;
            public Button hazardButton;
            public Button headlightsButton;
            public Image wipers;
            public Button wipersButton;
            public Image window;
            public Button windowButton;
            public Button cameraButton;
            public Text fps;
            public Button pauseButton;

            [Header("Pause")]
            public GameObject pausePanel;
            public Button resumeButton;
            public Button recoverButton;
            public Slider sensitivity;
            public Slider volume;
            public Button schemeButton;
            public Text schemeValue;
            public Button graphicsButton;
            public Text graphicsValue;
            public Button touchButton;
            public Text touchValue;
            public Button quitButton;
            public Button menuButton;
            public Button languageButton;
            public Text languageValue;
        }

        private static readonly Color Idle = new(1f, 1f, 1f, 0.85f);
        private static readonly Color Amber = new(1f, 0.62f, 0.08f, 1f);
        private static readonly Color HazardRed = new(1f, 0.25f, 0.18f, 1f);
        private static readonly Color LampBlue = new(0.35f, 0.75f, 1f, 1f);

        [SerializeField] private PlayerController player;
        [SerializeField] private View view;

        private int shownSpeed = -1;
        private int shownGear = int.MinValue;
        private int frames;
        private float framesSince;

        private void Start()
        {
            view.leftSignalButton.onClick.AddListener(() => player.Lights.ToggleSignal(TurnSignal.Left));
            view.rightSignalButton.onClick.AddListener(() => player.Lights.ToggleSignal(TurnSignal.Right));
            view.hazardButton.onClick.AddListener(() => player.Lights.ToggleSignal(TurnSignal.Hazard));
            view.headlightsButton.onClick.AddListener(() => player.Lights.ToggleHeadlights());
            view.wipersButton.onClick.AddListener(() => player.Wipers.Next());
            view.windowButton.onClick.AddListener(() => player.Window.Toggle());
            view.cameraButton.onClick.AddListener(player.NextCamera);
            view.pauseButton.onClick.AddListener(() => GameManager.Instance.SetPaused(true));
            view.resumeButton.onClick.AddListener(() => GameManager.Instance.SetPaused(false));
            view.recoverButton.onClick.AddListener(() =>
            {
                player.RecoverVehicle();
                GameManager.Instance.SetPaused(false);
            });

            view.sensitivity.SetValueWithoutNotify(GameSettings.SteeringSensitivity);
            view.volume.SetValueWithoutNotify(GameSettings.Volume);
            view.sensitivity.onValueChanged.AddListener(v => GameSettings.SteeringSensitivity = v);
            view.volume.onValueChanged.AddListener(v => GameSettings.Volume = v);
            view.schemeButton.onClick.AddListener(() => GameSettings.Steering = Next(GameSettings.Steering));
            view.graphicsButton.onClick.AddListener(() => GameSettings.Graphics = Next(GameSettings.Graphics));
            view.touchButton.onClick.AddListener(() => GameSettings.TouchControls = !GameSettings.TouchControls);
            view.quitButton.onClick.AddListener(Application.Quit);
            view.menuButton.onClick.AddListener(() => StartMenu.Instance.BackToMenu());
            view.quitButton.gameObject.SetActive(!GameManager.IsWeb);
            view.languageButton.onClick.AddListener(() => GameSettings.Language = Next(GameSettings.Language));

            GameManager.Instance.PauseChanged += ShowPause;
            GameSettings.Changed += RefreshSettings;
            ShowPause(GameManager.Instance.IsPaused);
            RefreshSettings();
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= RefreshSettings;
            if (GameManager.Instance != null) GameManager.Instance.PauseChanged -= ShowPause;
            PlayerPrefs.Save();
        }

        private void Update()
        {
            VehicleController car = player.Vehicle;
            int speed = Mathf.RoundToInt(car.SpeedKmh);
            if (speed != shownSpeed)
            {
                shownSpeed = speed;
                view.speed.text = speed.ToString();
            }
            int gear = player.Cabin.Selector * 10 + Mathf.Max(0, car.Gear);
            if (gear != shownGear)
            {
                shownGear = gear;
                view.gear.text = player.Cabin.GearText;
            }
            view.rpmBar.fillAmount = Mathf.Lerp(view.rpmBar.fillAmount, 0.05f + car.Rpm01 * 0.95f, Time.deltaTime * 12f);

            VehicleLights lights = player.Lights;
            view.leftSignal.color = lights.LeftLit ? Amber : Idle;
            view.rightSignal.color = lights.RightLit ? Amber : Idle;
            view.hazard.color = lights.Signal == TurnSignal.Hazard && lights.BlinkLit ? HazardRed : Idle;
            view.headlights.color = lights.HeadlightsOn ? LampBlue : Idle;
            view.wipers.color = player.Wipers.Mode switch { WiperMode.Off => Idle, WiperMode.Slow => LampBlue, _ => Amber };

            // in the cabin the real instruments are right in front of the driver
            bool dial = player.Camera.Mode != CameraMode.Cabin;
            // the switch of the driver's window is there when one sits behind the wheel
            if (view.windowButton.gameObject.activeSelf == dial) view.windowButton.gameObject.SetActive(!dial);
            view.window.color = player.Window.Open > 0.02f ? LampBlue : Idle;
            if (view.dial.activeSelf != dial) view.dial.SetActive(dial);

            frames++;
            float span = Time.unscaledTime - framesSince;
            if (span < 0.5f) return;
            if (view.fps.gameObject.activeSelf) view.fps.text = Mathf.RoundToInt(frames / span) + " FPS";
            (frames, framesSince) = (0, Time.unscaledTime);
        }

        public void ToggleFps() => view.fps.gameObject.SetActive(!view.fps.gameObject.activeSelf);

        private void ShowPause(bool paused)
        {
            view.pausePanel.SetActive(paused);
            view.drivingGroup.SetActive(!paused && !GameManager.InMenu);   // the start menu keeps it hidden
            if (!paused) PlayerPrefs.Save();
        }

        private void RefreshSettings()
        {
            view.schemeValue.text = Localization.Get(GameSettings.Steering == SteeringScheme.Wheel
                ? "scheme.wheel" : "scheme.arrows");
            view.graphicsValue.text = Localization.Get("graphics." + GameSettings.Graphics.ToString().ToLowerInvariant());
            view.touchValue.text = Localization.Get(GameSettings.TouchControls ? "common.on" : "common.off");
            view.languageValue.text = Localization.Get("language.name");
        }

        private static T Next<T>(T value) where T : Enum
        {
            T[] all = (T[])Enum.GetValues(typeof(T));
            return all[(Array.IndexOf(all, value) + 1) % all.Length];
        }

#if UNITY_EDITOR
        public void Configure(PlayerController owner, View references)
        {
            player = owner;
            view = references;
        }
#endif
    }
}
