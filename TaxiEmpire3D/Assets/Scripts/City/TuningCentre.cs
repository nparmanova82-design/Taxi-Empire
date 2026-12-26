using UnityEngine;

namespace TaxiEmpire.City
{
    /// <summary>The tuning centre: a car is served when it stands inside one of the three bays. The transform is the building's own space, the street at +Z.</summary>
    public sealed class TuningCentre : MonoBehaviour
    {
        public static TuningCentre Instance { get; private set; }

        [Tooltip("Where the navigator leads")]
        public RoadPoint entrance;
        [Tooltip("The bays inside the building")]
        public Vector3 low = new(-5.3f, -1f, -13.5f), high = new(12.3f, 4f, -4.2f);

        /// <summary>The middle of a bay, 0..2, and the way a car looks after driving in.</summary>
        public Vector3 Bay(int k, out Vector3 heading)
        {
            heading = -transform.forward;
            return transform.TransformPoint(new Vector3(9.4f - 6f * k, 0f, -8.6f));
        }

        public bool Inside(Vector3 position)
        {
            Vector3 p = transform.InverseTransformPoint(position);
            return p.x > low.x && p.x < high.x && p.z > low.z && p.z < high.z && p.y > low.y && p.y < high.y;
        }

        public bool Near(Vector3 position) => (position - transform.position).sqrMagnitude < 34f * 34f;

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
