using TaxiEmpire.People;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>What moves in the cabin besides the steering wheel: pedals under the driver's foot, the selector P R N D and the handbrake.</summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class CabinControls : MonoBehaviour
    {
        // where the letters lie along the console and how far the lever leans at each, as modelled in Blender/build_vehicles.py
        private static readonly float[] Gate = { 0.420f, 0.370f, 0.320f, 0.270f };
        private const float LeverStep = 11f, HandbrakeAngle = 27f, ParkAfter = 4f;

        public CarDriver driver;
        public Transform pedalGas, pedalBrake, gearLever, gearMark, handbrake;

        private VehicleController vehicle;
        private VehicleState state;
        private float standing, lever, pulled, markZ;

        /// <summary>P, R, N or D: where the selector stands.</summary>
        public char Selector { get; private set; } = 'P';
        /// <summary>What the instruments show: P, R, N, D or D with the gear.</summary>
        public string GearText => Selector == 'D' && vehicle.Gear > 0 ? "D" + vehicle.Gear : Selector.ToString();
        /// <summary>0 released .. 1 pulled up.</summary>
        public float Handbrake01 => pulled;

        private void Awake()
        {
            vehicle = GetComponent<VehicleController>();
            state = GetComponent<VehicleState>();
            driver.Gas = () => vehicle.Throttle01;
            // a car held at a light stands on its brake
            driver.Brake = () => vehicle.IsBraking ? vehicle.Brake01 : Selector == 'D' && vehicle.SpeedKmh < 1f && vehicle.Throttle01 < 0.05f ? 0.35f : 0f;
            markZ = Gate[0];
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            bool still = vehicle.SpeedKmh < 1f && vehicle.Throttle01 < 0.05f;
            standing = still && !vehicle.IsBraking ? standing + dt : 0f;
            if (state != null && state.OutOfFuel) Selector = still ? 'P' : 'N';
            else if (vehicle.Gear < 0) Selector = 'R';
            else if (vehicle.Gear > 0) Selector = 'D';
            else if (standing > ParkAfter || (still && vehicle.HandbrakeOn)) Selector = 'P';

            int at = "PRND".IndexOf(Selector);
            lever = Mathf.MoveTowards(lever, at, dt * 9f);
            pulled = Mathf.MoveTowards(pulled, vehicle.HandbrakeOn || Selector == 'P' ? 1f : 0f, dt * 7f);
            // forward is P
            gearLever.localRotation = Quaternion.Euler((1.5f - lever) * LeverStep, 0f, 0f);
            Vector3 p = gearMark.localPosition;
            markZ = Gate[at];
            gearMark.localPosition = new Vector3(p.x, p.y, markZ);
            handbrake.localRotation = Quaternion.Euler(-HandbrakeAngle * pulled, 0f, 0f);
            pedalGas.localRotation = Quaternion.Euler(-CarDriver.PedalTravel * driver.GasPress, 0f, 0f);
            pedalBrake.localRotation = Quaternion.Euler(-CarDriver.PedalTravel * driver.BrakePress, 0f, 0f);
        }
    }
}
