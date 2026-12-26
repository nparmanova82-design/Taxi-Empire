using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.Traffic
{
    /// <summary>What a crash does to somebody else's car: the metal folds, windows burst and doors come off.</summary>
    [RequireComponent(typeof(NpcCar))]
    public sealed class NpcWreck : MonoBehaviour
    {
        public MeshFilter shell, glass;
        public int trimSlot = 1, glassSlot;
        public bool hasDoors = true;
        public float clear = 0.2f, belt = 0.95f, frontArch = 0.9f, rearArch = -0.9f;

        private readonly Vector3[] places = new Vector3[8];
        private Bodywork work;
        private float next;

        public float Depth => work != null ? work.Depth : 0f;
        public int DoorsLost => work != null ? work.DoorsLost : 0;
        public int PanesBroken => work != null ? work.PanesBroken : 0;

        /// <summary>A hit of so many m/s.</summary>
        public void Hit(Collision collision, float speed, Vector3 velocity)
        {
            if (speed < 2.5f || Time.time < next || Mathf.Abs(collision.GetContact(0).normal.y) > 0.7f) return;
            if (!shell.sharedMesh.isReadable) return;
            next = Time.time + 0.15f;   // one blow comes as several contacts
            work ??= new Bodywork(transform, shell, new[] { (glass, glassSlot) }, trimSlot, false, clear, belt, frontArch, rearArch) { Deepest = 0.24f, Reach = 0.65f };
            int count = CarDents.Places(transform, collision, places, out Vector3 inwards);
            work.Hit(places, count, inwards, speed, velocity, hasDoors);
        }

        /// <summary>Another car altogether, or the same one from the garage.</summary>
        public void Restore()
        {
            work?.Restore();
            work = null;
        }

        private void OnDestroy() => Restore();
    }
}
