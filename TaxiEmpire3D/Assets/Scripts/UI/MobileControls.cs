using TaxiEmpire.Core;
using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.UI
{
    /// <summary>All driving controls on the touch screen, read once per frame by the player.</summary>
    public sealed class MobileControls : MonoBehaviour
    {
        [SerializeField] private GameObject[] touchOnly = System.Array.Empty<GameObject>();
        [SerializeField] private SteeringWheelControl wheel;
        [SerializeField] private GameObject arrows;
        [SerializeField] private HoldButton left;
        [SerializeField] private HoldButton right;
        [SerializeField] private HoldButton gas;
        [SerializeField] private HoldButton brake;
        [SerializeField] private HoldButton handbrake;
        [SerializeField] private HoldButton horn;

        public bool Horn => horn.IsHeld;

        public VehicleInput Read()
        {
            bool useWheel = GameSettings.Steering == SteeringScheme.Wheel;
            return new VehicleInput
            {
                Throttle = gas.Value,
                Brake = brake.Value,
                Steer = useWheel ? wheel.Value : right.Value - left.Value,
                Handbrake = handbrake.IsHeld,
            };
        }

        private void OnEnable()
        {
            GameSettings.Changed += ApplyScheme;
            ApplyScheme();
        }

        private void OnDisable() => GameSettings.Changed -= ApplyScheme;

        private void ApplyScheme()
        {
            bool useWheel = GameSettings.Steering == SteeringScheme.Wheel;
            bool visible = GameSettings.TouchControls;
            foreach (GameObject item in touchOnly) item.SetActive(visible);
            wheel.gameObject.SetActive(visible && useWheel);
            arrows.SetActive(visible && !useWheel);
        }

#if UNITY_EDITOR
        public void Configure(SteeringWheelControl wheelControl, GameObject arrowGroup, HoldButton leftArrow,
            HoldButton rightArrow, HoldButton gasPedal, HoldButton brakePedal, HoldButton hand, HoldButton hornButton)
        {
            wheel = wheelControl;
            arrows = arrowGroup;
            left = leftArrow;
            right = rightArrow;
            gas = gasPedal;
            brake = brakePedal;
            handbrake = hand;
            horn = hornButton;
            touchOnly = new[] { gas.gameObject, brake.gameObject, handbrake.gameObject, horn.gameObject };
        }
#endif
    }
}
