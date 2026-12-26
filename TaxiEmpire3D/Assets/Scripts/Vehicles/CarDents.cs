using System;
using System.Collections.Generic;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>What crashes do to the player's car: dents, broken windows, lost doors. A full repair at the service station makes it whole again.</summary>
    [RequireComponent(typeof(VehicleController), typeof(CarBody), typeof(VehicleState))]
    public sealed class CarDents : MonoBehaviour
    {
        private const float SlowestHit = 3.5f;

        private VehicleController vehicle;
        private VehicleState state;
        private CarBody car;
        private Bodywork work;
        private readonly Vector3[] places = new Vector3[8];

        /// <summary>The deepest dent, metres.</summary>
        public float Depth => work != null ? work.Depth : 0f;
        public int DoorsLost => work != null ? work.DoorsLost : 0;
        public int PanesBroken => work != null ? work.PanesBroken : 0;

        private void Awake()
        {
            vehicle = GetComponent<VehicleController>();
            state = GetComponent<VehicleState>();
            car = GetComponent<CarBody>();
        }

        private void OnEnable()
        {
            vehicle.Collided += OnCollided;
            car.Changed += Straighten;
            state.Repaired += Straighten;
        }

        private void OnDisable()
        {
            vehicle.Collided -= OnCollided;
            car.Changed -= Straighten;
            state.Repaired -= Straighten;
        }

        private void OnDestroy() => Straighten();

        private void Straighten()
        {
            work?.Restore();
            work = null;
        }

        private void OnCollided(Collision collision)
        {
            float hit = collision.relativeVelocity.magnitude;
            if (hit < SlowestHit || car.Skin == null) return;
            ContactPoint contact = collision.GetContact(0);
            if (Mathf.Abs(contact.normal.y) > 0.7f) return;   // landed on something, not hit it
            if (work == null && !Open()) return;
            int count = Places(transform, collision, places, out Vector3 inwards);
            work.Hit(places, count, inwards, hit - SlowestHit + 2f, vehicle.Body.linearVelocity, hit > 9f);
        }

        /// <summary>Where two bodies met, in the space of one of them, and which way the metal goes.</summary>
        internal static int Places(Transform car, Collision collision, Vector3[] into, out Vector3 inwards)
        {
            // the whole patch where they met, not one corner of it
            int count = Mathf.Min(collision.contactCount, into.Length);
            Vector3 at = Vector3.zero;
            for (int c = 0; c < count; c++)
            {
                into[c] = car.InverseTransformPoint(collision.GetContact(c).point);
                at += into[c] / count;
            }
            inwards = Vector3.ProjectOnPlane(car.InverseTransformDirection(collision.GetContact(0).normal), Vector3.up).normalized;
            if (Vector3.Dot(inwards, new Vector3(0f, at.y, 0f) - at) < 0f) inwards = -inwards;
            return count;
        }

        private bool Open()
        {
            CarSkin skin = car.Skin;
            var shell = skin.body.GetComponent<MeshFilter>();
            if (!shell.sharedMesh.isReadable) return false;
            var glass = new List<(MeshFilter, int)>();
            foreach (string name in new[] { "Cabin", "DriverWindow", "Windshield" })
            {
                Transform part = skin.transform.Find(name);
                if (part == null || !part.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
                int slot = Slot(part.GetComponent<Renderer>(), name == "Cabin" ? "CarGlass" : null);
                if (slot >= 0 && filter.sharedMesh.vertexCount > 0) glass.Add((filter, slot));
            }
            work = new Bodywork(transform, shell, glass, Mathf.Max(0, Slot(skin.body, "CarTrim")), true, skin.clear, skin.belt,
                skin.wheels[0].localPosition.z - skin.wheelRadius - 0.09f, skin.wheels[2].localPosition.z + skin.wheelRadius + 0.07f);
            return true;
        }

        internal static int Slot(Renderer r, string material) =>
            material == null ? 0 : Array.FindIndex(r.sharedMaterials, m => m != null && m.name.StartsWith(material, StringComparison.Ordinal));
    }
}
