using System;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>What the driver (player, AI or network) is asking the car to do.</summary>
    public struct VehicleInput
    {
        public float Throttle;   // 0..1
        public float Brake;      // 0..1, also reverses once the car has stopped
        public float Steer;      // -1..1
        public bool Handbrake;
    }

    /// <summary>WheelCollider car physics with an automatic gearbox. Knows nothing about who drives it.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class VehicleController : MonoBehaviour
    {
        [Serializable]
        public sealed class Wheel
        {
            public WheelCollider collider;
            public Transform visual;
            public bool front;
        }

        private const float IdleRpm = 850f;
        private const float RedlineRpm = 6200f;
        private const float StoppedSpeed = 0.8f;

        // Top of each gear as a share of max speed.
        private static readonly float[] GearTops = { 0.16f, 0.30f, 0.47f, 0.66f, 0.86f, 1.1f };

        [SerializeField] private VehicleDefinition definition;
        [SerializeField] private Wheel[] wheels = Array.Empty<Wheel>();
        [SerializeField] private Transform steeringWheel;
        [SerializeField] private Vector3 centerOfMass = new(0f, 0.38f, 0.05f);

        [Header("Steering")]
        [SerializeField, Range(10f, 45f)] private float steerAngleSlow = 36f;
        [SerializeField, Range(2f, 20f)] private float steerAngleFast = 7f;
        [SerializeField] private float steerSpeed = 130f;

        [Header("Stability")]
        [Tooltip("Newtons per full difference in suspension travel, for a car of 1200 kg")]
        [SerializeField] private float antiRoll = 6500f;
        [SerializeField] private float downforce = 1.0f;

        // Tyres: how much grip a car of average handling has along and across the wheel.
        private const float GripAlong = 1.2f, GripAcross = 1.32f;
        private const float SlipLimit = 0.34f;   // past this ABS lets go of the brake and traction control of the throttle

        private Rigidbody body;
        private VehicleInput input;
        private float steerAngle;
        private float rearGrip = 1f;
        private float baseSideStiffness = 1f;
        private float rollStiffness, dragArea = 0.4f;
        private float[] brakeRelease = { 1f, 1f, 1f, 1f }, throttleRelease = { 1f, 1f, 1f, 1f };
        private Quaternion steeringWheelRest;

        public VehicleDefinition Definition => definition;
        public Rigidbody Body => body;
        /// <summary>Signed speed along the car's nose, m/s.</summary>
        public float ForwardSpeed { get; private set; }
        public float SpeedKmh => Mathf.Abs(ForwardSpeed) * 3.6f;
        public float Rpm { get; private set; } = IdleRpm;
        public float Rpm01 => Mathf.InverseLerp(IdleRpm, RedlineRpm, Rpm);
        /// <summary>-1 reverse, 0 neutral, 1.. forward.</summary>
        public int Gear { get; private set; }
        public float Throttle01 { get; private set; }
        public bool IsBraking { get; private set; }
        /// <summary>How hard the brake pedal is pressed, 0..1.</summary>
        public float Brake01 => IsBraking ? Mathf.Max(input.Brake, input.Throttle > 0.05f && ForwardSpeed < 0f ? input.Throttle : 0f) : 0f;
        public bool IsGrounded { get; private set; }
        public bool HandbrakeOn => input.Handbrake;
        /// <summary>-1..1, as the driver turns the wheel.</summary>
        public float Steer01 => steerAngle / steerAngleSlow;
        /// <summary>Engine strength, lowered by an empty tank or damage.</summary>
        public float PowerScale { get; set; } = 1f;
        /// <summary>Off when the tank is empty.</summary>
        public bool EngineOn { get; set; } = true;
        /// <summary>Road grip, lowered by rain.</summary>
        public float SurfaceGrip { get; set; } = 1f;
        /// <summary>Tuning: engine stages add power and a little top speed, brake and suspension stages bite harder.</summary>
        public float TunePower { get; set; } = 1f;
        public float TuneTopSpeed { get; set; } = 1f;
        public float TuneBrakes { get; set; } = 1f;
        public float TuneGrip { get; set; } = 1f;
        public float TuneStiffness { get; set; } = 1f;

        /// <summary>How hard each tyre slides, 0 grips .. 1 full skid; same order as <see cref="Wheels"/>.</summary>
        public float[] Skid { get; } = new float[4];
        /// <summary>Where each tyre touches the road; valid while that wheel is grounded.</summary>
        public WheelHit[] Contacts { get; } = new WheelHit[4];
        /// <summary>Is the brake being pulsed right now to keep the wheels turning.</summary>
        public bool AbsActive { get; private set; }
        /// <summary>Speed and spin before the current physics step: what the car had when it hit something.</summary>
        public Vector3 VelocityBefore { get; private set; }
        public Vector3 SpinBefore { get; private set; }

        public event Action<Collision> Collided;

        public void SetInput(in VehicleInput value)
        {
            input.Throttle = Mathf.Clamp01(value.Throttle);
            input.Brake = Mathf.Clamp01(value.Brake);
            input.Steer = Mathf.Clamp(value.Steer, -1f, 1f);
            input.Handbrake = value.Handbrake;
        }

        /// <summary>Puts the car back on its wheels where it stands.</summary>
        public void Recover()
        {
            Vector3 flat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
            Teleport(transform.position + Vector3.up * 0.8f, Quaternion.LookRotation(flat));
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            body.linearVelocity = VelocityBefore = Vector3.zero;
            body.angularVelocity = SpinBefore = Vector3.zero;
            body.position = position;
            body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            if (definition == null)
            {
                Debug.LogError($"{name}: no VehicleDefinition assigned", this);
                enabled = false;
                return;
            }

            SetUpChassis();
            body.maxDepenetrationVelocity = 2.5f;   // a car that ends up inside another one is eased out, not thrown over
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            foreach (Wheel wheel in wheels) wheel.collider.ConfigureVehicleSubsteps(5f, 12, 15);
            if (steeringWheel != null) steeringWheelRest = steeringWheel.localRotation;
        }

        /// <summary>Weight, springs, dampers and tyres of the current model: a light hatchback is lively, a limousine
        /// floats, a tall SUV leans. Better suspension from the tuning shop makes the car stiffer.</summary>
        public void SetUpChassis()
        {
            if (body == null || definition == null) return;
            float mass = definition.massKg;
            CarSkin shape = definition.skin != null ? definition.skin.GetComponent<CarSkin>() : null;
            float height = shape != null ? shape.roof : 1.4f, width = shape != null ? shape.halfWidth * 2f : 1.8f;
            body.mass = mass;
            body.centerOfMass = new Vector3(0f, centerOfMass.y * height / 1.4f, centerOfMass.z);
            dragArea = 0.5f * 1.2f * (definition.vehicleClass == VehicleClass.Suv ? 0.36f : 0.31f) * width * height;

            float bounce = definition.vehicleClass switch   // how often the body would bob on its springs, times a second
            {
                VehicleClass.Economy => 1.75f, VehicleClass.Luxury => 1.35f, VehicleClass.Premium => 1.45f, VehicleClass.Suv => 1.55f, _ => 1.65f,
            };
            float stiffer = TuneStiffness;
            float corner = mass * 0.25f, omega = bounce * 2f * Mathf.PI;
            float spring = corner * omega * omega * stiffer;
            float damper = 2f * 0.45f * Mathf.Sqrt(spring * corner);
            rollStiffness = antiRoll * mass / 1200f * stiffer;
            baseSideStiffness = GripAcross * definition.handling;
            foreach (Wheel wheel in wheels)
            {
                JointSpring s = wheel.collider.suspensionSpring;
                (s.spring, s.damper) = (spring, damper);
                wheel.collider.suspensionSpring = s;
                wheel.collider.mass = Mathf.Lerp(14f, 30f, Mathf.InverseLerp(800f, 2700f, mass));
                SetStiffness(wheel.collider, GripAlong * definition.handling, baseSideStiffness);
            }
        }

        private void FixedUpdate()
        {
            ForwardSpeed = Vector3.Dot(body.linearVelocity, transform.forward);
            ResolvePedals(out float drive, out float brake);
            ApplySteering();
            ApplyWheels(drive, brake);
            ApplyStability();
            UpdateGearbox(drive);
            VelocityBefore = body.linearVelocity;
            SpinBefore = body.angularVelocity;
        }

        private void LateUpdate()
        {
            foreach (Wheel wheel in wheels)
            {
                if (wheel.visual == null) continue;
                wheel.collider.GetWorldPose(out Vector3 position, out Quaternion rotation);
                wheel.visual.SetPositionAndRotation(position, rotation);
            }
            if (steeringWheel != null)
                steeringWheel.localRotation = steeringWheelRest * Quaternion.Euler(0f, 0f, -steerAngle * 9f);
        }

        /// <summary>Turns two pedals into drive (-1..1) and brake (0..1), like a mobile automatic.</summary>
        private void ResolvePedals(out float drive, out float brake)
        {
            drive = 0f;
            brake = 0f;
            bool gas = input.Throttle > 0.05f;
            bool stop = input.Brake > 0.05f;

            if (gas && stop) brake = input.Brake;
            else if (stop)
            {
                if (ForwardSpeed > StoppedSpeed) brake = input.Brake;
                else drive = -input.Brake;
            }
            else if (gas)
            {
                if (ForwardSpeed < -StoppedSpeed) brake = input.Throttle;
                else drive = input.Throttle;
            }
            else
            {
                // Engine braking, and a firm hold so a parked car does not creep.
                brake = Mathf.Abs(ForwardSpeed) < 0.4f ? 0.5f : 0.045f;
            }

            Throttle01 = Mathf.Abs(drive);
            IsBraking = stop && drive >= 0f && brake > 0.05f;
        }

        private void ApplySteering()
        {
            float speed01 = Mathf.Clamp01(SpeedKmh / 130f);
            float limit = Mathf.Lerp(steerAngleSlow, steerAngleFast, Mathf.Sqrt(speed01));
            steerAngle = Mathf.MoveTowards(steerAngle, input.Steer * limit, steerSpeed * Time.fixedDeltaTime);
        }

        private void ApplyWheels(float drive, float brake)
        {
            float maxSpeed = definition.maxSpeedKmh * TuneTopSpeed / 3.6f * (drive < 0f ? 0.18f : 1f);
            float speed = Mathf.Abs(ForwardSpeed);
            float gripForce = definition.massKg * (27.78f / definition.zeroToHundred) * 1.35f * TunePower;
            float powerForce = definition.powerHp * TunePower * 745.7f / Mathf.Max(speed, 1f);
            float force = Mathf.Min(gripForce, powerForce) * PowerScale * Mathf.Clamp01((maxSpeed - speed) * 0.5f) * drive;
            float brakeForce = definition.massKg * definition.brakeDeceleration * TuneBrakes * brake;

            int powered = definition.drivetrain == Drivetrain.All ? 4 : 2;
            IsGrounded = false;
            AbsActive = false;
            rearGrip = Mathf.MoveTowards(rearGrip, input.Handbrake ? 0.5f : 1f, Time.fixedDeltaTime * 3f);
            float grip = SurfaceGrip * TuneGrip;

            for (int k = 0; k < wheels.Length; k++)
            {
                Wheel wheel = wheels[k];
                WheelCollider c = wheel.collider;
                bool down = c.GetGroundHit(out WheelHit hit);
                Contacts[k] = hit;
                bool locked = !wheel.front && input.Handbrake;
                float slip = down ? Mathf.Abs(hit.forwardSlip) : 0f;
                float ease = Time.fixedDeltaTime * 8f;
                // ABS: a wheel about to lock is let go for a moment
                bool abs = brake > 0.1f && !locked && speed > 2.5f && slip > SlipLimit;
                brakeRelease[k] = abs ? 0.25f : Mathf.MoveTowards(brakeRelease[k], 1f, ease);
                AbsActive |= abs;
                // traction control; the cheap cars have none and spin their wheels
                bool spinning = definition.vehicleClass != VehicleClass.Economy && Mathf.Abs(drive) > 0.1f && slip > SlipLimit;
                throttleRelease[k] = spinning ? 0.35f : Mathf.MoveTowards(throttleRelease[k], 1f, ease * 0.5f);
                Skid[k] = !down ? 0f : Mathf.Max(
                    speed > 1.5f ? Mathf.InverseLerp(0.20f, 0.55f, Mathf.Abs(hit.sidewaysSlip)) : 0f,
                    speed > 1.5f || Mathf.Abs(c.rpm) > 60f ? Mathf.InverseLerp(0.38f, 0.95f, slip) : 0f);
                bool isPowered = definition.drivetrain == Drivetrain.All
                                 || (definition.drivetrain == Drivetrain.Front) == wheel.front;

                c.steerAngle = wheel.front ? steerAngle : 0f;
                c.motorTorque = isPowered ? force * c.radius / powered * throttleRelease[k] : 0f;
                c.brakeTorque = brakeForce * c.radius * (wheel.front ? 0.32f : 0.18f) * brakeRelease[k];
                if (locked) c.brakeTorque = definition.massKg * 4f * c.radius;
                // the rear holds a little better than the front, so a car driven too fast pushes wide instead of spinning
                SetStiffness(c, GripAlong * definition.handling * grip, baseSideStiffness * grip * (wheel.front ? 1f : 1.06f * rearGrip));
                IsGrounded |= down;
            }
        }

        private void ApplyStability()
        {
            for (int i = 0; i + 1 < wheels.Length; i += 2)
                ApplyAntiRoll(wheels[i].collider, wheels[i + 1].collider);

            body.AddForce(-body.linearVelocity * (dragArea * body.linearVelocity.magnitude));
            if (IsGrounded)
                body.AddForce(-transform.up * (downforce * ForwardSpeed * ForwardSpeed));
        }

        private void ApplyAntiRoll(WheelCollider left, WheelCollider right)
        {
            float l = Compression(left, out bool leftDown);
            float r = Compression(right, out bool rightDown);
            float force = (l - r) * rollStiffness;
            if (leftDown) body.AddForceAtPosition(left.transform.up * force, left.transform.position);
            if (rightDown) body.AddForceAtPosition(right.transform.up * -force, right.transform.position);
        }

        /// <summary>0 = fully extended, 1 = fully compressed.</summary>
        private static float Compression(WheelCollider wheel, out bool grounded)
        {
            grounded = wheel.GetGroundHit(out WheelHit hit);
            if (!grounded) return 0f;
            float travel = -wheel.transform.InverseTransformPoint(hit.point).y - wheel.radius;
            return 1f - Mathf.Clamp01(travel / wheel.suspensionDistance);
        }

        private void UpdateGearbox(float drive)
        {
            float share = SpeedKmh / definition.maxSpeedKmh;
            if (ForwardSpeed < -0.3f || (drive < 0f && ForwardSpeed < StoppedSpeed)) Gear = -1;
            else if (SpeedKmh < 1f && drive <= 0f) Gear = 0;
            else
            {
                int gear = Mathf.Max(Gear, 1);
                while (gear < GearTops.Length && share > GearTops[gear - 1]) gear++;
                while (gear > 1 && share < GearTops[gear - 2] * 0.82f) gear--;
                Gear = gear;
            }

            float top = Gear > 0 ? GearTops[Gear - 1] : 0.2f;
            float target = Gear == 0
                ? Mathf.Lerp(IdleRpm, RedlineRpm * 0.6f, input.Throttle)
                : Mathf.Lerp(IdleRpm, RedlineRpm, Mathf.Clamp01(share / top)) + Throttle01 * 350f;
            if (!EngineOn) target = 0f;
            Rpm = Mathf.Lerp(Rpm, target, 1f - Mathf.Exp(-9f * Time.fixedDeltaTime));
        }

        private static void SetStiffness(WheelCollider wheel, float forward, float sideways)
        {
            WheelFrictionCurve f = wheel.forwardFriction;
            f.stiffness = forward;
            wheel.forwardFriction = f;
            WheelFrictionCurve s = wheel.sidewaysFriction;
            s.stiffness = sideways;
            wheel.sidewaysFriction = s;
        }

        private void OnCollisionEnter(Collision collision) => Collided?.Invoke(collision);

#if UNITY_EDITOR
        public void Configure(VehicleDefinition data, Wheel[] wheelSet, Transform steering)
        {
            definition = data;
            wheels = wheelSet;
            steeringWheel = steering;
        }
#endif

        public Wheel[] Wheels => wheels;

        /// <summary>Another model on the same chassis: new numbers, new wheels where the new body has them.</summary>
        public void ChangeModel(VehicleDefinition data, Transform[] visuals, float radius)
        {
            definition = data;
            for (int k = 0; k < wheels.Length && k < visuals.Length; k++)
            {
                WheelCollider c = wheels[k].collider;
                wheels[k].visual = visuals[k];
                c.radius = radius;
                // the collider sits at the top of the suspension; at rest the wheel hangs half the travel below it
                c.transform.position = visuals[k].position + transform.up * (c.suspensionDistance * 0.5f);
            }
            if (body == null) return;
            SetUpChassis();
        }
    }
}
