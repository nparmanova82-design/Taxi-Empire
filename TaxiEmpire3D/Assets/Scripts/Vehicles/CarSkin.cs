using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>The outside of one car model: body, roof, wheels and lamps. The cabin inside is shared by every model.</summary>
    public sealed class CarSkin : MonoBehaviour
    {
        [Tooltip("Front left, front right, rear left, rear right")]
        public Transform[] wheels = new Transform[4];
        public float wheelRadius = 0.33f;
        public Renderer body;
        public int headSlot, tailSlot;
        public GameObject signalLeft, signalRight;
        [Tooltip("Front end of the car, metres ahead of its centre")]
        public float nose = 2.31f;
        [Tooltip("Rear end, metres behind the centre (positive)")]
        public float tail = 2.33f;
    }
}
