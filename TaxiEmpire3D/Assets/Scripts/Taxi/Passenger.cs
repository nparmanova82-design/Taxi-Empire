using TaxiEmpire.People;
using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.Taxi
{
    /// <summary>The customer: waves at the kerb, walks to the rear door, rides in the back seat and walks away at the end.</summary>
    [RequireComponent(typeof(PersonAnimator))]
    public sealed class Passenger : MonoBehaviour
    {
        private static readonly Vector3 Seat = new(0.40f, -0.21f, -1.10f);
        private const float SeatScale = 0.90f;

        private PersonAnimator person;
        private Vector3? goal;
        private float leaveAt, floor;

        public bool Riding { get; private set; }

        private void Awake() => person = GetComponent<PersonAnimator>();

        public void Appear(Vector3 spot, Vector3 faceTo, Material outfit)
        {
            gameObject.SetActive(true);
            transform.SetParent(null, true);
            transform.localScale = Vector3.one;
            transform.SetPositionAndRotation(spot, Quaternion.LookRotation(Flat(faceTo - spot)));
            person.SetOutfit(outfit);
            person.Pose = PersonPose.Hail;
            person.Snap();
            Riding = false;
            goal = null;
            leaveAt = 0f;
        }

        /// <summary>Walks to a point; true once there.</summary>
        public bool WalkTo(Vector3 point)
        {
            goal = point;
            return Flat3(point - transform.position).magnitude < 0.25f;
        }

        public void WaitAndWave()
        {
            goal = null;
            person.Pose = PersonPose.Hail;
        }

        public void SitIn(Transform car)
        {
            Riding = true;
            goal = null;
            transform.SetParent(car, false);
            transform.localScale = Vector3.one * SeatScale;
            transform.SetLocalPositionAndRotation(Seat, Quaternion.identity);
            person.Pose = PersonPose.Sit;
            var body = car.GetComponent<CarBody>();
            floor = (body != null && body.Skin != null ? body.Skin.FloorHeight : CarDriver.FloorInKarvon) + 0.08f;
            PlaceFeet();
            person.Snap();
        }

        /// <summary>Feet on the cabin floor in front of the back seat.</summary>
        private void PlaceFeet()
        {
            Transform car = transform.parent;
            person.FootL = car.TransformPoint(new Vector3(Seat.x - 0.10f, floor, Seat.z + 0.40f));
            person.FootR = car.TransformPoint(new Vector3(Seat.x + 0.10f, floor, Seat.z + 0.43f));
            person.FootTurnL = car.rotation * Quaternion.Euler(0f, -5f, 0f);
            person.FootTurnR = car.rotation * Quaternion.Euler(0f, 7f, 0f);
            person.HasFeet = true;
        }

        public void GetOut(Vector3 door, Vector3 walkTo)
        {
            Riding = false;
            transform.SetParent(null, true);
            transform.localScale = Vector3.one;
            transform.SetPositionAndRotation(door, Quaternion.LookRotation(Flat(walkTo - door)));
            person.Pose = PersonPose.Walk;
            person.Snap();
            goal = walkTo;
            leaveAt = Time.time + 9f;
        }

        public void Vanish()
        {
            transform.SetParent(null, true);
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (leaveAt > 0f && Time.time > leaveAt)
            {
                leaveAt = 0f;
                Vanish();
                return;
            }
            if (Riding) PlaceFeet();
            if (goal is not { } point || Riding) return;
            Vector3 step = Flat3(point - transform.position);
            if (step.magnitude < 0.2f)
            {
                person.Pose = PersonPose.Idle;
                return;
            }
            person.Pose = PersonPose.Walk;
            person.Speed = 1.6f;
            Vector3 p = transform.position + step.normalized * (1.6f * Time.deltaTime);
            p.y = Mathf.MoveTowards(p.y, point.y, Time.deltaTime * 0.6f);
            transform.SetPositionAndRotation(p, Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(step), Time.deltaTime * 8f));
        }

        private static Vector3 Flat3(Vector3 v) => new(v.x, 0f, v.z);

        private static Vector3 Flat(Vector3 v) => v.x * v.x + v.z * v.z < 1e-4f ? Vector3.forward : Flat3(v);
    }
}
