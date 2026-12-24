using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>
    /// The outside of one car model: body, roof, glass, wheels and lamps, and where the shared cabin goes inside it.
    /// Every number is in the car's own space (metres, +Z forward); the defaults are the Karvon S1 the cabin was made for.
    /// </summary>
    public sealed class CarSkin : MonoBehaviour
    {
        [Tooltip("Front left, front right, rear left, rear right")]
        public Transform[] wheels = new Transform[4];
        public float wheelRadius = 0.33f;
        public Renderer body;
        public int headSlot, tailSlot;
        public GameObject signalLeft, signalRight;
        [Tooltip("The glow around lit lamps")]
        public Renderer headGlare, tailGlare;
        public Material tailGlow, brakeGlow;
        [Tooltip("Front end of the car, metres ahead of its centre")]
        public float nose = 2.31f;
        [Tooltip("Rear end, metres behind the centre (positive)")]
        public float tail = 2.33f;

        [Header("Shape")]
        public float halfWidth = 0.925f;
        public float belt = 0.90f, roof = 1.40f, clear = 0.19f, lampHeight = 0.61f;
        [Tooltip("Middle of the windscreen's lower and upper edge")]
        public Vector3 glassBase = new(0f, 0.90f, 1.00f), glassTop = new(0f, 1.40f, 0.24f);
        public float glassHalfWidth = 0.72f;
        [Tooltip("Where the glasshouse ends at the back (z, negative)")]
        public float glassRear = -1.74f;

        [Header("Cabin fit")]
        [Tooltip("Dashboard, seats and door panels, stretched to the body")]
        public Vector3 tubScale = Vector3.one, tubOffset;
        [Tooltip("Driver, steering wheel and the cabin camera, scaled evenly")]
        public float crewScale = 1f;
        public Vector3 crewOffset;

        public void ShowGlare(bool headlights, bool braking)
        {
            if (headGlare == null || tailGlare == null) return;
            headGlare.enabled = headlights;
            tailGlare.enabled = headlights || braking;
            tailGlare.sharedMaterial = braking ? brakeGlow : tailGlow;
        }

        /// <summary>Puts the shared cabin into this body.</summary>
        public void Fit(Transform tub, Transform crew)
        {
            if (tub != null)
            {
                tub.SetLocalPositionAndRotation(tubOffset, Quaternion.identity);
                tub.localScale = tubScale;
            }
            if (crew != null)
            {
                crew.SetLocalPositionAndRotation(crewOffset, Quaternion.identity);
                crew.localScale = Vector3.one * crewScale;
            }
        }
    }
}
