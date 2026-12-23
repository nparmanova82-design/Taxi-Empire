using System;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>
    /// Puts a different model on the player's car. Physics, lights and the cabin stay; the cabin, the wipers,
    /// the lamps and the colliders are moved to fit the new body.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class CarBody : MonoBehaviour
    {
        /// <summary>The Karvon numbers the shared cabin and the wipers were made for.</summary>
        private const float KarvonGlassHalfWidth = 0.72f, KarvonGlassLength = 0.91f, KarvonHalfWidth = 0.925f;
        private static readonly float[] WiperX = { -0.50f, 0.08f };

        [SerializeField] private CarSkin skin;
        [SerializeField] private BoxCollider lower, upper, shelter;
        [SerializeField] private Transform tub, crew;
        [SerializeField] private WiperController wipers;

        public CarSkin Skin => skin;
        public VehicleDefinition Current => GetComponent<VehicleController>().Definition;
        /// <summary>Driver, steering wheel and the cabin camera.</summary>
        public Transform Crew => crew;

        public event Action Changed;

        /// <summary>Where an eye at <paramref name="karvonEye"/> in the Karvon cabin is in this body.</summary>
        public Vector3 CabinEye(Vector3 karvonEye) => crew == null ? karvonEye : crew.localPosition + karvonEye * crew.localScale.x;

        public void Wear(VehicleDefinition model)
        {
            if (model == null || model.skin == null || model == Current) return;
            var controller = GetComponent<VehicleController>();
            int layer = gameObject.layer;
            CarSkin next = Instantiate(model.skin, transform).GetComponent<CarSkin>();
            next.name = "Skin";
            next.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (Transform t in next.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            if (skin != null) Destroy(skin.gameObject);
            skin = next;

            controller.ChangeModel(model, skin.wheels, skin.wheelRadius);
            var lights = GetComponent<VehicleLights>();
            lights.Rebind(skin.body, skin.headSlot, skin.tailSlot, new[] { skin.signalLeft }, new[] { skin.signalRight });
            Fit();
            var state = GetComponent<VehicleState>();
            if (state != null) state.Fuel = Mathf.Min(state.Fuel, model.tankLitres);
            Changed?.Invoke();
        }

        /// <summary>Moves the cabin, the wipers, the lamps and the colliders to the current body.</summary>
        public void Fit()
        {
            if (skin == null) return;
            skin.Fit(tub, crew);
            var lights = GetComponent<VehicleLights>();
            if (lights != null)
                foreach (Light lamp in lights.Headlamps)
                {
                    float side = Mathf.Sign(lamp.transform.localPosition.x);
                    lamp.transform.localPosition = new Vector3(side * 0.6f * skin.halfWidth / KarvonHalfWidth, skin.lampHeight, skin.nose + 0.07f);
                }
            float bottom = skin.clear + 0.08f, top = skin.belt + 0.03f;
            if (lower != null)
            {
                lower.size = new Vector3(skin.halfWidth * 2f - 0.07f, top - bottom, skin.nose + skin.tail - 0.14f);
                lower.center = new Vector3(0f, (top + bottom) * 0.5f, (skin.nose - skin.tail) * 0.5f);
            }
            if (upper != null)
            {
                float front = skin.glassBase.z - 0.15f;
                upper.size = new Vector3(skin.glassHalfWidth * 1.75f, skin.roof - skin.belt, front - skin.glassRear);
                upper.center = new Vector3(0f, (skin.roof + skin.belt) * 0.5f + 0.02f, (front + skin.glassRear) * 0.5f);
            }
            if (shelter != null)
            {
                shelter.size = new Vector3(skin.halfWidth * 2f - 0.25f, skin.roof - skin.clear - 0.25f, skin.glassBase.z - skin.glassRear);
                shelter.center = new Vector3(0f, (skin.roof + skin.clear) * 0.5f, (skin.glassBase.z + skin.glassRear) * 0.5f);
            }
            PlaceWipers();
        }

        private void PlaceWipers()
        {
            if (wipers == null) return;
            Vector3 along = skin.glassTop - skin.glassBase;
            Vector3 slope = along.normalized;
            Vector3 normal = Vector3.Cross(Vector3.right, slope);
            float wide = skin.glassHalfWidth / KarvonGlassHalfWidth;
            float size = Mathf.Clamp(along.magnitude / KarvonGlassLength, 0.8f, 1.2f);
            for (int k = 0; k < wipers.arms.Length && k < WiperX.Length; k++)
            {
                Transform pivot = wipers.arms[k].parent;
                Vector3 at = new Vector3(WiperX[k] * wide, skin.glassBase.y + 0.005f, skin.glassBase.z + 0.045f) + slope * 0.03f + normal * 0.03f;
                pivot.SetLocalPositionAndRotation(at, Quaternion.LookRotation(normal, slope));
                pivot.localScale = Vector3.one * Mathf.Min(size, wide * 1.05f);
            }
        }

#if UNITY_EDITOR
        public void Configure(CarSkin current, BoxCollider lowerBox, BoxCollider upperBox, BoxCollider rainShelter, Transform tubRoot,
            Transform crewRoot, WiperController wiperSet)
        {
            (skin, lower, upper, shelter, tub, crew, wipers) = (current, lowerBox, upperBox, rainShelter, tubRoot, crewRoot, wiperSet);
            Fit();
        }
#endif
    }
}
