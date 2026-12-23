using TaxiEmpire.Audio;
using TaxiEmpire.Core;
using TaxiEmpire.People;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TaxiEmpire.Player
{
    /// <summary>Merges touch, keyboard and gamepad into one VehicleInput for the active car.</summary>
    public sealed class PlayerController : MonoBehaviour
    {
        [SerializeField] private VehicleController vehicle;
        [SerializeField] private CameraController cameraController;
        [SerializeField] private MobileControls touch;

        private VehicleLights lights;
        private VehicleAudio sounds;
        private WiperController wipers;
        private float keySteer;

        public VehicleController Vehicle => vehicle;
        public VehicleLights Lights => lights;
        public WiperController Wipers => wipers;
        public CameraController Camera => cameraController;

        public void NextCamera() => cameraController.NextMode();

        public void RecoverVehicle() => vehicle.Recover();

        private void Awake()
        {
            lights = vehicle.GetComponent<VehicleLights>();
            sounds = vehicle.GetComponent<VehicleAudio>();
            wipers = vehicle.GetComponent<WiperController>();
            var driver = vehicle.GetComponentInChildren<CarDriver>(true);
            if (driver == null) return;
            driver.Steer = () => vehicle.Steer01;
            // the cabin camera sits where the driver's head is
            driver.HideHead = () => cameraController.Mode == CameraMode.Cabin;
        }

        private void Update()
        {
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;

            bool pausePressed = (keys != null && keys.escapeKey.wasPressedThisFrame)
                                || (pad != null && pad.startButton.wasPressedThisFrame);
            GameManager game = GameManager.Instance;
            if (GameManager.InMenu) pausePressed = false;
            // Esc first closes an open panel (map, tuning, dealership...); only then it pauses
            if (pausePressed && game != null && !game.IsPaused && GameManager.CloseOpenPanel()) pausePressed = false;
            if (pausePressed && game != null) game.SetPaused(!game.IsPaused);
            if ((game != null && game.IsPaused) || GameManager.InMenu)
            {
                vehicle.SetInput(default);
                sounds.SetHorn(false);
                return;
            }

            VehicleInput input = touch != null ? touch.Read() : default;
            bool horn = touch != null && touch.Horn;
            if (keys != null) AddKeyboard(keys, ref input, ref horn);
            if (pad != null) AddGamepad(pad, ref input, ref horn);
            vehicle.SetInput(input);
            sounds.SetHorn(horn);
        }

        private void AddKeyboard(Keyboard keys, ref VehicleInput input, ref bool horn)
        {
            float target = 0f;
            if (keys.aKey.isPressed || keys.leftArrowKey.isPressed) target -= 1f;
            if (keys.dKey.isPressed || keys.rightArrowKey.isPressed) target += 1f;
            keySteer = Mathf.MoveTowards(keySteer, target, Time.deltaTime * 3.5f * GameSettings.SteeringSensitivity);
            input.Steer += keySteer;

            if (keys.wKey.isPressed || keys.upArrowKey.isPressed) input.Throttle = 1f;
            if (keys.sKey.isPressed || keys.downArrowKey.isPressed) input.Brake = 1f;
            input.Handbrake |= keys.spaceKey.isPressed;
            horn |= keys.hKey.isPressed;

            if (keys.cKey.wasPressedThisFrame) NextCamera();
            if (keys.vKey.wasPressedThisFrame) wipers.Next();
            if (keys.f3Key.wasPressedThisFrame) touch.GetComponent<HudController>().ToggleFps();
            if (keys.f11Key.wasPressedThisFrame) GameManager.Instance.ToggleFullScreen();
            if (keys.lKey.wasPressedThisFrame) lights.ToggleHeadlights();
            if (keys.qKey.wasPressedThisFrame) lights.ToggleSignal(TurnSignal.Left);
            if (keys.eKey.wasPressedThisFrame) lights.ToggleSignal(TurnSignal.Right);
            if (keys.rKey.wasPressedThisFrame) RecoverVehicle();
        }

        private void AddGamepad(Gamepad pad, ref VehicleInput input, ref bool horn)
        {
            input.Steer += pad.leftStick.x.ReadValue() * GameSettings.SteeringSensitivity;
            input.Throttle = Mathf.Max(input.Throttle, pad.rightTrigger.ReadValue());
            input.Brake = Mathf.Max(input.Brake, pad.leftTrigger.ReadValue());
            input.Handbrake |= pad.buttonSouth.isPressed;
            horn |= pad.leftStickButton.isPressed;
            if (pad.buttonNorth.wasPressedThisFrame) NextCamera();
            if (pad.buttonWest.wasPressedThisFrame) lights.ToggleHeadlights();
            if (pad.buttonEast.wasPressedThisFrame) wipers.Next();
            input.Steer = Mathf.Clamp(input.Steer, -1f, 1f);
            if (pad.leftShoulder.wasPressedThisFrame) lights.ToggleSignal(TurnSignal.Left);
            if (pad.rightShoulder.wasPressedThisFrame) lights.ToggleSignal(TurnSignal.Right);
        }

#if UNITY_EDITOR
        public void Configure(VehicleController car, CameraController cam, MobileControls controls)
        {
            vehicle = car;
            cameraController = cam;
            touch = controls;
        }
#endif
    }
}
