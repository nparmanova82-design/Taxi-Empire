using System;
using TaxiEmpire.Audio;
using UnityEngine;

namespace TaxiEmpire.People
{
    /// <summary>The person at the wheel: holds the rim while it turns, and gets angry when somebody crashes into the car.</summary>
    [RequireComponent(typeof(PersonAnimator))]
    public sealed class CarDriver : MonoBehaviour
    {
        private const float GripLimit = 52f;    // past this the rim slides through the hands instead of crossing the arms
        // where the rim runs through the closed hand, as modelled in Blender/build_people.py (person's scale)
        private const float GripIn = 0.026f, GripDown = 0.082f;
        private const float GripAngle = 8f;     // hands a little above a quarter to three

        [Tooltip("Steering wheel centre in the car's space")]
        public Vector3 wheelCenter = new(-0.36f, 0.93f, 0.385f);
        public float wheelTilt = 22f;
        public float rimRadius = 0.172f;

        // feet, in the crew's space: how high the ankle is over the sole, the pedals as modelled in Blender/build_vehicles.py
        public const float PedalTravel = 10f, FloorInKarvon = 0.27f;
        private const float AnkleHeight = 0.0775f, AnkleToBall = 0.108f, FootPitch = 42f, PadThick = 0.018f;
        private static readonly Vector3 Hinge = new(0f, 0.41f, 0.690f), Pad = new(0f, 0.13f, 0.585f);   // y from the floor
        private const float GasX = -0.26f, BrakeX = -0.395f, RestX = -0.505f;

        [Tooltip("Height of the cabin floor in the crew's space")]
        public float floor = FloorInKarvon;
        [Tooltip("How far the pedals and the feet are moved along the car (traffic cars differ in length)")]
        public float reach;

        private PersonAnimator person;
        private Transform car;
        private float onBrake;
        private float handScale = 0.9f;
        private AudioSource horn;
        private float angryUntil, angrySince, nextAnger;

        /// <summary>-1..1 as the wheel is turned; set by whoever drives the car.</summary>
        public Func<float> Steer { get; set; }
        /// <summary>0..1, how far the driver wants each pedal; without them the feet just rest.</summary>
        public Func<float> Gas { get; set; }
        public Func<float> Brake { get; set; }
        /// <summary>Where the pedals are now, moved by the foot.</summary>
        public float GasPress { get; private set; }
        public float BrakePress { get; private set; }
        /// <summary>0 = the right foot is over the gas, 1 = over the brake.</summary>
        public float OnBrake => onBrake;
        /// <summary>True while the camera sits in this driver's head.</summary>
        public Func<bool> HideHead { get; set; }
        public bool IsAngry => Time.time < angryUntil;

        /// <summary>Raised whenever a driver starts being angry; tests and statistics listen.</summary>
        public static event Action<CarDriver> Angered;

        public PersonAnimator Person => person != null ? person : person = GetComponent<PersonAnimator>();

        private void Awake()
        {
            person = GetComponent<PersonAnimator>();
            // the car, or the part of it that holds the driver and the wheel (both are in the same space)
            car = transform.parent;
            handScale = transform.localScale.x;
        }

        private void OnEnable()
        {
            person.Pose = IsAngry ? PersonPose.Angry : PersonPose.Drive;
            PlaceHands();
            PlaceFeet(1f);
            person.Snap();
        }

        public void Dress(Material outfit) => person.SetOutfit(outfit);

        /// <summary>Somebody hit this car: a few seconds of shouting, a raised fist and the horn.</summary>
        public void Anger(float seconds = 3.6f)
        {
            if (Time.time < nextAnger) return;
            nextAnger = Time.time + 1.2f;
            if (!IsAngry) angrySince = Time.time;
            angryUntil = Time.time + seconds;
            person.Pose = PersonPose.Angry;
            Honk();
            Angered?.Invoke(this);
        }

        private void Honk()
        {
            if (horn == null)
            {
                horn = gameObject.AddComponent<AudioSource>();
                horn.clip = VehicleAudio.SharedHorn;
                horn.loop = true;
                horn.playOnAwake = false;
                horn.spatialBlend = 1f;
                horn.minDistance = 4f;
                horn.maxDistance = 70f;
                horn.rolloffMode = AudioRolloffMode.Linear;
                horn.volume = 0.55f;
            }
        }

        private void Update()
        {
            if (car == null) return;
            if (HideHead != null) person.HeadHidden = HideHead();
            bool angry = IsAngry;
            // whoever has the wheel sits, whatever happened before
            person.Pose = angry ? PersonPose.Angry : PersonPose.Drive;

            // two blasts of the horn: beep — beeeep
            if (horn != null)
            {
                float t = Time.time - angrySince;
                bool on = angry && (t < 0.32f || (t > 0.5f && t < 1.3f));
                if (on != horn.isPlaying)
                {
                    if (on) horn.Play();
                    else horn.Stop();
                }
            }

            PlaceHands();
            PlaceFeet(Time.deltaTime);
        }

        /// <summary>The right foot goes to the brake or the gas and pushes it; the left one stays on its rest.</summary>
        private void PlaceFeet(float dt)
        {
            if (car == null) return;
            float gas = Gas?.Invoke() ?? 0f, brake = Brake?.Invoke() ?? 0f;
            onBrake = Mathf.MoveTowards(onBrake, brake > 0.03f ? 1f : gas > 0.03f || Brake == null ? 0f : onBrake, dt * 8f);
            GasPress = Mathf.MoveTowards(GasPress, onBrake < 0.15f ? gas : 0f, dt * 7f);
            BrakePress = Mathf.MoveTowards(BrakePress, onBrake > 0.85f ? brake : 0f, dt * 7f);

            Vector3 right = Vector3.Lerp(Sole(GasX, GasPress), Sole(BrakeX, BrakePress), onBrake);
            // between the pedals the foot comes back a little
            right += new Vector3(0f, 0.01f, -0.045f) * Mathf.Sin(onBrake * Mathf.PI);
            person.FootR = car.TransformPoint(right);
            person.FootTurnR = car.rotation * Quaternion.Euler(-FootPitch + 6f * Mathf.Max(GasPress, BrakePress), 3f, 0f);
            person.FootL = car.TransformPoint(new Vector3(RestX, floor + 0.115f, 0.43f + reach));
            person.FootTurnL = car.rotation * Quaternion.Euler(-34f, -4f, 0f);
            person.HasFeet = true;
        }

        /// <summary>Ankle of a foot whose ball is on the pad of a pedal pressed this far.</summary>
        private Vector3 Sole(float x, float press)
        {
            Vector3 pad = Hinge + Quaternion.Euler(-PedalTravel * press, 0f, 0f) * (Pad - Hinge);
            Quaternion foot = Quaternion.Euler(-FootPitch + 6f * press, 0f, 0f);
            Vector3 ankle = pad - foot * new Vector3(0f, -(AnkleHeight + PadThick), AnkleToBall);
            return new Vector3(x, floor + Mathf.Max(ankle.y, AnkleHeight), ankle.z + reach);
        }

        private void PlaceHands()
        {
            if (car == null) return;
            float turn = Mathf.Clamp((Steer?.Invoke() ?? 0f) * 36f * 9f, -GripLimit, GripLimit);
            Quaternion rim = Quaternion.Euler(wheelTilt, 0f, 0f) * Quaternion.Euler(0f, 0f, -turn);
            (person.HandL, person.TurnL) = Grip(rim, -1f);
            (person.HandR, person.TurnR) = Grip(rim, 1f);
            person.HasHands = true;
        }

        /// <summary>Wrist position and turn of a hand closed round the rim, its thumb towards the top of the wheel.</summary>
        private (Vector3 wrist, Quaternion turn) Grip(Quaternion rim, float side)
        {
            float a = GripAngle * Mathf.Deg2Rad;
            Vector3 radial = rim * new Vector3(side * Mathf.Cos(a), Mathf.Sin(a), 0f);
            Vector3 along = rim * new Vector3(-side * Mathf.Sin(a), Mathf.Cos(a), 0f);   // up the rim: the hand's forward (thumb)
            Vector3 hold = wheelCenter + radial * rimRadius;
            // the hand turns round the rim towards its own arm, as a real one does, so the wrist stays straight
            Vector3 shoulder = car.InverseTransformPoint((side < 0f ? Person.upperArmL : Person.upperArmR).position);
            Vector3 toArm = Vector3.ProjectOnPlane(shoulder - hold, along).normalized;
            Vector3 fingers = -Vector3.ProjectOnPlane(toArm + radial * 0.45f + rim * Vector3.back * 0.3f, along).normalized;
            Quaternion hand = Quaternion.LookRotation(along, -fingers);
            Vector3 palm = hand * new Vector3(-side, 0f, 0f);
            Vector3 wrist = hold - fingers * (GripDown * handScale) - palm * (GripIn * handScale);
            return (car.TransformPoint(wrist), car.rotation * hand);
        }
    }
}
