using UnityEngine;

namespace TaxiEmpire.People
{
    public enum PersonPose { Idle, Walk, Hail, Sit, Fallen, Drive, Angry }

    /// <summary>Moves a person's joints by formula: no animation clips, so a crowd stays cheap.</summary>
    public sealed class PersonAnimator : MonoBehaviour
    {
        private const float Stride = 1.45f;  // metres per full left-right cycle

        public Renderer skin;
        [Tooltip("What this person does until somebody says otherwise")]
        public PersonPose startPose = PersonPose.Idle;
        [Tooltip("Arms and legs only: what drivers see of themselves")]
        public Mesh ownView;
        public Transform hips, chest, head;
        public Transform upperArmL, lowerArmL, upperArmR, lowerArmR;
        [Tooltip("Hands of drivers: bones of their own that lie along the rim")]
        public Transform handL, handR;
        public Transform thighL, shinL, footL, thighR, shinR, footR;

        private Vector3 shoulderL, shoulderR;
        private float phase, blend, hipHeight, idle, forearm;
        private PersonPose pose;
        private bool ready, told;

        /// <summary>World points the hands hold while driving; set every frame by <see cref="CarDriver"/>.</summary>
        public Vector3 HandL { get; set; }
        public Vector3 HandR { get; set; }
        /// <summary>How the hands are turned to lie along the rim.</summary>
        public Quaternion TurnL { get; set; } = Quaternion.identity;
        public Quaternion TurnR { get; set; } = Quaternion.identity;
        public bool HasHands { get; set; }
        /// <summary>World points of the ankles while seated: feet stay on the pedals or on the floor, whatever the car.</summary>
        public Vector3 FootL { get; set; }
        public Vector3 FootR { get; set; }
        public Quaternion FootTurnL { get; set; } = Quaternion.identity;
        public Quaternion FootTurnR { get; set; } = Quaternion.identity;
        public bool HasFeet { get; set; }
        /// <summary>The player's driver never lets go of the wheel; others shake a fist when they are angry.</summary>
        public bool KeepsHold { get; set; }

        [Tooltip("The looks this person can have: full meshes for close by, simple ones for further away")]
        public Mesh[] near = System.Array.Empty<Mesh>(), far = System.Array.Empty<Mesh>();
        public int look;

        // full faces cost the processor a lot, so only people this close have them
        private const float FullWithin = 9f, SimpleBeyond = 11f;
        private static Camera viewer;
        private bool full, headHidden;

        /// <summary>The detailed face is shown right now.</summary>
        public bool Detailed => full;

        /// <summary>Leaves only arms and legs, for the first-person camera that sits inside the head.</summary>
        public bool HeadHidden
        {
            get => headHidden;
            set
            {
                if (headHidden == value || ownView == null || skin is not SkinnedMeshRenderer body) return;
                headHidden = value;
                Wear(body);
            }
        }

        private void Wear(SkinnedMeshRenderer body)
        {
            Mesh wanted = headHidden ? ownView : near.Length == 0 ? body.sharedMesh : full ? near[look] : far[look];
            if (body.sharedMesh != wanted) body.sharedMesh = wanted;
        }

        private void ChooseDetail()
        {
            if (near.Length == 0 || skin is not SkinnedMeshRenderer body) return;
            if (viewer == null) viewer = Camera.main;
            if (viewer == null) return;
            float d = (viewer.transform.position - head.position).sqrMagnitude * Mathf.Pow(viewer.fieldOfView / 60f, 2f);
            full = d < (full ? SimpleBeyond * SimpleBeyond : FullWithin * FullWithin);
            Wear(body);
        }

        public PersonPose Pose
        {
            get => pose;
            set
            {
                told = true;
                if (pose == value) return;
                pose = value;
                blend = 0f;
            }
        }

        /// <summary>Metres per second while walking.</summary>
        public float Speed { get; set; }

        private void Awake() => Prepare();

        /// <summary>Also called by editor tools, where Awake does not run.</summary>
        public void Prepare()
        {
            if (ready) return;
            ready = true;
            // a build may wake the driver first: the pose already asked for must not be thrown away
            if (!told) pose = startPose;
            hipHeight = hips.localPosition.y;
            (shoulderL, shoulderR) = (upperArmL.localPosition, upperArmR.localPosition);
            if (handL != null) forearm = Vector3.Distance(handL.position, lowerArmL.position) / transform.lossyScale.x;
            phase = Random.value * 6.28f;
            idle = Random.value * 10f;
        }

        /// <summary>Other clothes, and another person in them.</summary>
        public void SetOutfit(Material material)
        {
            skin.sharedMaterial = material;
            if (near.Length > 0) SetLook(Random.Range(0, near.Length));
        }

        public void SetLook(int number)
        {
            look = number;
            if (skin is SkinnedMeshRenderer body) Wear(body);
        }

        /// <summary>Jumps straight into the current pose.</summary>
        public void Snap()
        {
            Prepare();
            blend = 1f;
            Apply(1f);
        }

        private void LateUpdate()
        {
            if (!skin.isVisible) return;
            ChooseDetail();
            blend = Mathf.Min(1f, blend + Time.deltaTime * 2.5f);
            Apply(1f - Mathf.Exp(-(6f + blend * 24f) * Time.deltaTime));
        }

        private void Apply(float k)
        {
            float t = Time.time + idle;
            float lift = 0f;
            switch (pose)
            {
                case PersonPose.Walk:
                    phase += Speed * Time.deltaTime / Stride * 2f * Mathf.PI;
                    float swing = Mathf.Sin(phase), reach = Mathf.Lerp(16f, 29f, Mathf.InverseLerp(0.6f, 1.8f, Speed));
                    Leg(thighL, shinL, footL, swing * reach, Mathf.Cos(phase), k);
                    Leg(thighR, shinR, footR, -swing * reach, -Mathf.Cos(phase), k);
                    Turn(upperArmL, swing * reach * 0.75f, 0f, -4f, k);
                    Turn(upperArmR, -swing * reach * 0.75f, 0f, 4f, k);
                    Turn(lowerArmL, -16f + swing * 7f, 0f, 0f, k);
                    Turn(lowerArmR, -16f - swing * 7f, 0f, 0f, k);
                    Turn(chest, 3f, swing * 5f, 0f, k);
                    Turn(head, -2f, -swing * 3f, 0f, k);
                    lift = Mathf.Abs(Mathf.Cos(phase)) * 0.022f - 0.018f;
                    break;
                case PersonPose.Sit:
                    Seated(-82f, 74f, 0f, k);
                    Turn(upperArmL, -32f, 0f, -5f, k);
                    Turn(upperArmR, -32f, 0f, 5f, k);
                    Turn(lowerArmL, -58f, 22f, 0f, k);
                    Turn(lowerArmR, -58f, -22f, 0f, k);
                    Turn(chest, -9f, 0f, 0f, k);
                    Turn(head, 7f, Mathf.Sin(t * 0.35f) * 24f, 0f, k);
                    break;
                case PersonPose.Drive:
                case PersonPose.Angry:
                    Behind(t, k);
                    break;
                case PersonPose.Fallen:
                    Leg(thighL, shinL, footL, 14f, 1f, k);
                    Leg(thighR, shinR, footR, 30f, 1f, k);
                    Turn(upperArmL, -50f, 0f, -70f, k);
                    Turn(upperArmR, -70f, 0f, 60f, k);
                    break;
                default:
                    float sway = Mathf.Sin(t * 0.9f);
                    Leg(thighL, shinL, footL, 0f, 0f, k);
                    Leg(thighR, shinR, footR, 2f, 0f, k);
                    Turn(upperArmL, 2f + sway, 0f, -5f, k);
                    Turn(lowerArmL, -12f, 0f, 0f, k);
                    bool hail = pose == PersonPose.Hail;
                    float wave = Mathf.Sin(t * 6.5f);
                    Turn(upperArmR, hail ? -14f : 2f - sway, 0f, hail ? 152f : 5f, k);
                    Turn(lowerArmR, hail ? -10f : -12f, 0f, hail ? wave * 24f : 0f, k);
                    Turn(chest, 1f, sway * 2f, 0f, k);
                    Turn(head, 0f, Mathf.Sin(t * 0.43f) * (hail ? 4f : 26f), 0f, k);
                    break;
            }
            Vector3 p = hips.localPosition;
            p.y = Mathf.Lerp(p.y, hipHeight + lift, k);
            hips.localPosition = p;
        }

        /// <summary>At the wheel: seated, leaning to it, both hands on the rim; angry drivers shake a fist and their head.</summary>
        private void Behind(float t, float k)
        {
            bool angry = pose == PersonPose.Angry;
            float shake = Mathf.Sin(t * 15f);
            Seated(-72f, 62f, -18f, k);
            Turn(chest, angry ? 19f + shake * 2f : 16f, 0f, 0f, k);
            Turn(head, angry ? -14f : -13f + Mathf.Sin(t * 0.31f) * 3f, angry ? Mathf.Sin(t * 9f) * 24f : Mathf.Sin(t * 0.23f) * 10f, 0f, k);
            if (!HasHands) return;
            Hold(upperArmL, lowerArmL, handL, HandL, TurnL, -1f, 1f);
            if (angry && !KeepsHold)
            {
                // fist up at the windscreen
                Turn(upperArmR, -128f + shake * 9f, 0f, 22f, k);
                Turn(lowerArmR, -78f + shake * 24f, 0f, 0f, k);
            }
            else
            {
                // back from the fist the hand travels to the rim; once there it never lags behind the wheel
                rightHeld = Mathf.MoveTowards(rightHeld, 1f, Time.deltaTime * 2.5f);
                Hold(upperArmR, lowerArmR, handR, HandR, TurnR, 1f, rightHeld >= 1f ? 1f : k);
                return;
            }
            rightHeld = 0f;
            if (handR != null) Turn(handR, 0f, 0f, 0f, k);
        }

        /// <summary>Legs of somebody sitting: to the given ankles, or simply bent when nobody set them.</summary>
        private void Seated(float thigh, float shin, float foot, float k)
        {
            if (HasFeet)
            {
                Step(thighL, shinL, footL, FootL, FootTurnL, -1f);
                Step(thighR, shinR, footR, FootR, FootTurnR, 1f);
                return;
            }
            Turn(thighL, thigh, -5f, 0f, k);
            Turn(thighR, thigh, 5f, 0f, k);
            Turn(shinL, shin, 0f, 0f, k);
            Turn(shinR, shin, 0f, 0f, k);
            Turn(footL, foot, 0f, 0f, k);
            Turn(footR, foot, 0f, 0f, k);
        }

        /// <summary>Two-bone leg: the knee bends up and a little outwards.</summary>
        private void Step(Transform thigh, Transform shin, Transform foot, Vector3 ankle, Quaternion turn, float side)
        {
            Vector3 hip = thigh.position, to = ankle - hip;
            float a = Vector3.Distance(hip, shin.position), b = Vector3.Distance(shin.position, foot.position);
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) + 0.01f, a + b - 0.003f);
            Vector3 dir = to.sqrMagnitude > 1e-6f ? to.normalized : transform.forward;
            Vector3 pole = transform.up + transform.right * (side * 0.16f);
            Vector3 bend = (pole - dir * Vector3.Dot(pole, dir)).normalized;
            float cos = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
            Vector3 knee = dir * cos + bend * Mathf.Sqrt(1f - cos * cos);
            Quaternion rest = thigh.parent.rotation;
            thigh.rotation = Quaternion.FromToRotation(rest * Vector3.down, knee) * rest;
            Vector3 lower = hip + dir * d - shin.position;
            rest = thigh.rotation;
            shin.rotation = Quaternion.FromToRotation(rest * Vector3.down, lower.normalized) * rest;
            foot.rotation = turn;
        }

        private float rightHeld = 1f;

        private void Hold(Transform upper, Transform lower, Transform hand, Vector3 wrist, Quaternion turn, float side, float k)
        {
            // for a far grip the shoulder comes forward too
            Vector3 joint = upper.parent.TransformPoint(side < 0f ? shoulderL : shoulderR), way = wrist - joint;
            float arm = (Vector3.Distance(upper.position, lower.position) / transform.lossyScale.x + forearm) * transform.lossyScale.x - 0.004f;
            upper.position = joint + way.normalized * Mathf.Clamp(way.magnitude - arm, 0f, 0.13f);
            Reach(upper, lower, wrist, side, k);
            if (hand == null) return;
            // the wrist joint sits exactly on the rim's grip even when the arm is a little too short or too long
            hand.position = Vector3.Lerp(hand.position, wrist, k);
            hand.rotation = Quaternion.Slerp(hand.rotation, turn, k);
        }

        /// <summary>Two-bone arm: the shoulder aims at the elbow, the elbow at the hand; elbows bend outwards and down.</summary>
        private void Reach(Transform upper, Transform lower, Vector3 target, float side, float k)
        {
            Vector3 shoulder = upper.position;
            float a = Vector3.Distance(shoulder, lower.position), b = forearm > 0f ? forearm * transform.lossyScale.x : a * 1.16f;
            Vector3 to = target - shoulder;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) + 0.01f, a + b - 0.002f);
            Vector3 dir = to.sqrMagnitude > 1e-6f ? to.normalized : transform.forward;
            Vector3 pole = transform.right * (side * 0.7f) - transform.up;
            Vector3 bend = pole - dir * Vector3.Dot(pole, dir);
            bend = bend.sqrMagnitude > 1e-6f ? bend.normalized : -transform.up;
            float cos = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
            Vector3 elbow = dir * cos + bend * Mathf.Sqrt(1f - cos * cos);

            Quaternion rest = upper.parent.rotation;
            upper.rotation = Quaternion.Slerp(upper.rotation, Quaternion.FromToRotation(rest * Vector3.down, elbow) * rest, k);
            Vector3 fore = target - lower.position;
            if (fore.sqrMagnitude < 1e-6f) return;
            rest = upper.rotation;
            lower.rotation = Quaternion.Slerp(lower.rotation, Quaternion.FromToRotation(rest * Vector3.down, fore.normalized) * rest, k);
        }

        /// <param name="forward">Thigh angle, forward positive.</param>
        /// <param name="advance">Above zero while the leg travels forward: that is when the knee bends.</param>
        private static void Leg(Transform thigh, Transform shin, Transform foot, float forward, float advance, float k)
        {
            float knee = 4f + 52f * Mathf.Max(0f, advance) * Mathf.Max(0f, advance);
            Turn(thigh, -forward - knee * 0.32f, 0f, 0f, k);
            Turn(shin, knee, 0f, 0f, k);
            Turn(foot, Mathf.Clamp(forward * 0.5f - knee * 0.3f, -20f, 14f), 0f, 0f, k);
        }

        private static void Turn(Transform joint, float x, float y, float z, float k) =>
            joint.localRotation = Quaternion.Slerp(joint.localRotation, Quaternion.Euler(x, y, z), k);
    }
}
