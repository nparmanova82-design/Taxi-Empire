using System;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>Puts a different model on the player's car: physics, lights, cabin and everything that follows the car stay as they are.</summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class CarBody : MonoBehaviour
    {
        [SerializeField] private CarSkin skin;
        [SerializeField] private BoxCollider lower;

        public CarSkin Skin => skin;
        public VehicleDefinition Current => GetComponent<VehicleController>().Definition;

        public event Action Changed;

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
            foreach (Light lamp in lights.Headlamps)
            {
                Vector3 p = lamp.transform.localPosition;
                lamp.transform.localPosition = new Vector3(p.x, p.y, skin.nose + 0.07f);
            }
            if (lower != null)
            {
                float length = skin.nose + skin.tail - 0.14f;
                lower.size = new Vector3(lower.size.x, lower.size.y, length);
                lower.center = new Vector3(lower.center.x, lower.center.y, (skin.nose - skin.tail) * 0.5f);
            }
            var state = GetComponent<VehicleState>();
            if (state != null) state.Fuel = Mathf.Min(state.Fuel, model.tankLitres);
            Changed?.Invoke();
        }

#if UNITY_EDITOR
        public void Configure(CarSkin current, BoxCollider lowerBox) => (skin, lower) = (current, lowerBox);
#endif
    }
}
