using System;
using TaxiEmpire.Audio;
using UnityEngine;

namespace TaxiEmpire.People
{
    /// <summary>The person at the wheel: holds the rim while it turns, and gets angry when somebody crashes into the car.</summary>
    [RequireComponent(typeof(PersonAnimator))]
    public sealed class CarDriver : MonoBehaviour
    {
        private const float GripLimit = 100f;   // past this the hands stay put instead of crossing

        [Tooltip("Steering wheel centre in the car's space")]
        public Vector3 wheelCenter = new(-0.36f, 0.93f, 0.385f);
        public float wheelTilt = 22f;
        public float rimRadius = 0.172f;
        [Tooltip("Angry face shown above the car")]
        public Transform bubble;

        private PersonAnimator person;
        private Transform car;
        private AudioSource horn;
        private float angryUntil, angrySince, nextAnger;
        private Vector3 bubbleScale = Vector3.one;

        /// <summary>-1..1 as the wheel is turned; set by whoever drives the car.</summary>
        public Func<float> Steer { get; set; }
        /// <summary>True while the camera sits in this driver's head.</summary>
        public Func<bool> HideHead { get; set; }
        public bool IsAngry => Time.time < angryUntil;

        /// <summary>Raised whenever a driver starts being angry; tests and statistics listen.</summary>
        public static event Action<CarDriver> Angered;

        public PersonAnimator Person => person;

        private void Awake()
        {
            person = GetComponent<PersonAnimator>();
            car = transform.parent;
            if (bubble != null)
            {
                bubbleScale = bubble.localScale;
                bubble.gameObject.SetActive(false);
            }
        }

        private void OnEnable()
        {
            person.Pose = IsAngry ? PersonPose.Angry : PersonPose.Drive;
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
            if (bubble != null) bubble.gameObject.SetActive(true);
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
            if (!angry && person.Pose == PersonPose.Angry)
            {
                person.Pose = PersonPose.Drive;
                if (bubble != null) bubble.gameObject.SetActive(false);
            }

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

            float turn = Mathf.Clamp((Steer?.Invoke() ?? 0f) * 36f * 9f, -GripLimit, GripLimit);
            Quaternion rim = Quaternion.Euler(wheelTilt, 0f, 0f) * Quaternion.Euler(0f, 0f, -turn);
            person.HandL = car.TransformPoint(wheelCenter + rim * new Vector3(-rimRadius, 0f, -0.03f));
            person.HandR = car.TransformPoint(wheelCenter + rim * new Vector3(rimRadius, 0f, -0.03f));
            person.HasHands = true;
        }

        private void LateUpdate()
        {
            if (bubble == null || !bubble.gameObject.activeSelf) return;
            Camera view = Camera.main;
            if (view != null) bubble.rotation = view.transform.rotation;
            float t = Time.time - angrySince;
            float pop = t < 0.18f ? Mathf.SmoothStep(0.2f, 1.15f, t / 0.18f) : 1f + Mathf.Sin(t * 10f) * 0.06f;
            bubble.localScale = bubbleScale * pop;
        }
    }
}
