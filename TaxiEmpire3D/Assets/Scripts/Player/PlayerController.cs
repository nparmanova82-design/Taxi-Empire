using TaxiEmpire.Audio;
using TaxiEmpire.City;
using TaxiEmpire.Core;
using TaxiEmpire.People;
using TaxiEmpire.Taxi;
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
        public CabinControls Cabin { get; private set; }
        public PowerWindow Window { get; private set; }
        public CameraController Camera => cameraController;

        public void NextCamera() => cameraController.NextMode();

        /// <summary>Puts the car on its wheels; from a field, a slope or the river it comes back to the nearest lane.</summary>
        public void RecoverVehicle()
        {
            CityMap map = CityMap.Instance;
            Transform car = vehicle.transform;
            if (map == null || map.OnCarriageway(car.position))
            {
                vehicle.Recover();
                return;
            }
            Vector3 flat = Vector3.ProjectOnPlane(car.forward, Vector3.up);
            RoadPoint at = map.Project(car.position, flat.sqrMagnitude > 0.01f ? flat : Vector3.forward);
            if (map.OnSpur(at)) at.T = Mathf.Clamp(at.T, 12f, map.SpurLength - 12f);
            vehicle.Teleport(map.Position(at, 3f) + Vector3.up * 0.6f, Quaternion.LookRotation(map.Heading(at)));
        }

        private const float WaterLine = -1.4f;
        private float sunk;

        /// <summary>A car in the river comes back to the road by itself.</summary>
        private void WatchRiver()
        {
            sunk = vehicle.transform.position.y < WaterLine ? sunk + Time.deltaTime : 0f;
            if (sunk < 1.6f) return;
            sunk = 0f;
            RecoverVehicle();
            if (TaxiOrderManager.Instance != null) TaxiOrderManager.Instance.Tell("notice.river");
        }

        private void Awake()
        {
            lights = vehicle.GetComponent<VehicleLights>();
            sounds = vehicle.GetComponent<VehicleAudio>();
            wipers = vehicle.GetComponent<WiperController>();
            Cabin = vehicle.GetComponent<CabinControls>();
            Window = vehicle.GetComponent<PowerWindow>();
            var driver = vehicle.GetComponentInChildren<CarDriver>(true);
            if (driver == null) return;
            driver.Steer = () => vehicle.Steer01;
            driver.Person.KeepsHold = true;
            // the cabin camera sits where the driver's head is
            driver.HideHead = () => cameraController.Mode == CameraMode.Cabin;
        }

        private void Update()
        {
            WatchRiver();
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

            if (keys.vKey.wasPressedThisFrame) NextCamera();
            if (keys.qKey.wasPressedThisFrame) wipers.Next();
            if (keys.jKey.wasPressedThisFrame) Window.Toggle();
            lights.Flash(keys.kKey.isPressed);
            if (keys.f3Key.wasPressedThisFrame) touch.GetComponent<HudController>().ToggleFps();
            if (keys.f11Key.wasPressedThisFrame) GameManager.Instance.ToggleFullScreen();
            if (keys.lKey.wasPressedThisFrame) lights.ToggleHeadlights();
            if (keys.zKey.wasPressedThisFrame) lights.ToggleSignal(TurnSignal.Left);
            if (keys.xKey.wasPressedThisFrame) lights.ToggleSignal(TurnSignal.Hazard);
            if (keys.cKey.wasPressedThisFrame) lights.ToggleSignal(TurnSignal.Right);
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
            if (pad.dpad.down.wasPressedThisFrame) lights.ToggleSignal(TurnSignal.Hazard);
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
