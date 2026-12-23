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
        [SerializeField] private float antiRoll = 9000f;
        [SerializeField] private float downforce = 1.6f;

        private Rigidbody body;
        private VehicleInput input;
        private float steerAngle;
        private float rearGrip = 1f;
        private float baseSideStiffness = 1f;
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
        public bool IsGrounded { get; private set; }
        public bool HandbrakeOn => input.Handbrake;
        /// <summary>-1..1, as the driver turns the wheel.</summary>
        public float Steer01 => steerAngle / steerAngleSlow;
        /// <summary>Engine strength, lowered by an empty tank or damage.</summary>
        public float PowerScale { get; set; } = 1f;
        /// <summary>Road grip, lowered by rain.</summary>
        public float SurfaceGrip { get; set; } = 1f;
        /// <summary>Tuning: engine stages add power and a little top speed, brake and suspension stages bite harder.</summary>
        public float TunePower { get; set; } = 1f;
        public float TuneTopSpeed { get; set; } = 1f;
        public float TuneBrakes { get; set; } = 1f;
        public float TuneGrip { get; set; } = 1f;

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
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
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

            body.mass = definition.massKg;
            body.centerOfMass = centerOfMass;
            body.maxDepenetrationVelocity = 2.5f;   // a car that ends up inside another one is eased out, not thrown over
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            baseSideStiffness = 1.7f * definition.handling;

            foreach (Wheel wheel in wheels)
            {
                SetStiffness(wheel.collider, 1.6f * definition.handling, baseSideStiffness);
                wheel.collider.ConfigureVehicleSubsteps(5f, 12, 15);
            }
            if (steeringWheel != null) steeringWheelRest = steeringWheel.localRotation;
        }

        private void FixedUpdate()
        {
            ForwardSpeed = Vector3.Dot(body.linearVelocity, transform.forward);
            ResolvePedals(out float drive, out float brake);
            ApplySteering();
            ApplyWheels(drive, brake);
            ApplyStability();
            UpdateGearbox(drive);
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
            rearGrip = Mathf.MoveTowards(rearGrip, input.Handbrake ? 0.5f : 1f, Time.fixedDeltaTime * 3f);

            foreach (Wheel wheel in wheels)
            {
                WheelCollider c = wheel.collider;
                bool isPowered = definition.drivetrain == Drivetrain.All
                                 || (definition.drivetrain == Drivetrain.Front) == wheel.front;

                c.steerAngle = wheel.front ? steerAngle : 0f;
                c.motorTorque = isPowered ? force * c.radius / powered : 0f;
                c.brakeTorque = brakeForce * c.radius * (wheel.front ? 0.32f : 0.18f);
                if (!wheel.front && input.Handbrake) c.brakeTorque = definition.massKg * 4f * c.radius;
                SetStiffness(c, 1.6f * definition.handling * SurfaceGrip * TuneGrip,
                    baseSideStiffness * SurfaceGrip * TuneGrip * (wheel.front ? 1f : rearGrip));
                IsGrounded |= c.isGrounded;
            }
        }

        private void ApplyStability()
        {
            for (int i = 0; i + 1 < wheels.Length; i += 2)
                ApplyAntiRoll(wheels[i].collider, wheels[i + 1].collider);

            if (IsGrounded)
                body.AddForce(-transform.up * (downforce * ForwardSpeed * ForwardSpeed));
        }

        private void ApplyAntiRoll(WheelCollider left, WheelCollider right)
        {
            float l = Compression(left, out bool leftDown);
            float r = Compression(right, out bool rightDown);
            float force = (l - r) * antiRoll;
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
            body.mass = data.massKg;
            baseSideStiffness = 1.7f * data.handling;
            foreach (Wheel wheel in wheels) SetStiffness(wheel.collider, 1.6f * data.handling, baseSideStiffness);
        }
    }
}
