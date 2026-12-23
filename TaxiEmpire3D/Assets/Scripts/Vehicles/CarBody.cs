using System;
using System.Collections.Generic;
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

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private readonly List<Material> owned = new();
        private CarTune tune;

        public CarSkin Skin => skin;
        public VehicleDefinition Current => GetComponent<VehicleController>().Definition;
        /// <summary>Driver, steering wheel and the cabin camera.</summary>
        public Transform Crew => crew;

        public event Action Changed;

        /// <summary>What is fitted to the car on the street.</summary>
        public CarTune Tune => tune;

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
            foreach (Material m in owned) Destroy(m);
            owned.Clear();
            originals.Clear();
            tune = null;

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
            float lowering = CarTuning.Lowering(tune);
            if (tub != null) tub.localPosition += Vector3.down * lowering;
            if (crew != null) crew.localPosition += Vector3.down * lowering;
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

        /// <summary>Puts paint, rims, window film and parts on the car. Null brings back the factory car.</summary>
        public void ApplyTune(CarTune value)
        {
            tune = value;
            var controller = GetComponent<VehicleController>();
            controller.TunePower = CarTuning.Power(tune);
            controller.TuneTopSpeed = CarTuning.TopSpeed(tune);
            controller.TuneBrakes = CarTuning.Brakes(tune);
            controller.TuneGrip = CarTuning.Grip(tune);
            if (skin == null) return;
            Fit();
            foreach (Renderer r in skin.GetComponentsInChildren<Renderer>(true))
            {
                Material[] set = r.sharedMaterials;
                bool changed = false;
                for (int k = 0; k < set.Length; k++)
                {
                    Material m = set[k];
                    if (m == null) continue;
                    string name = m.name.Replace(" (Tuned)", "");
                    Color? colour = null;
                    if (name.StartsWith("CarPaint", StringComparison.Ordinal))
                        colour = tune != null && tune.paint > 0 ? CarTuning.Paints[tune.paint - 1] : (Color?)null;
                    else if (name == "CarRim")
                        colour = tune != null && tune.rims > 0 ? CarTuning.Rims[tune.rims - 1] : (Color?)null;
                    else if (name == "CarGlass")
                    {
                        float dark = tune != null ? CarTuning.Tints[Mathf.Clamp(tune.tint, 0, CarTuning.Tints.Length - 1)] : 0f;
                        if (dark > 0f)
                        {
                            Color glass = Source(m).GetColor(BaseColor);
                            colour = new Color(glass.r * (1f - dark), glass.g * (1f - dark), glass.b * (1f - dark), Mathf.Lerp(glass.a, 0.96f, dark));
                        }
                    }
                    if (colour == null)
                    {
                        // back to the factory material
                        if (originals.TryGetValue(m, out Material first)) (set[k], changed) = (first, true);
                        continue;
                    }
                    if (!originals.ContainsKey(m))
                    {
                        var copy = new Material(m) { name = name + " (Tuned)" };
                        owned.Add(copy);
                        originals[copy] = m;
                        set[k] = m = copy;
                        changed = true;
                    }
                    m.SetColor(BaseColor, colour.Value);
                }
                if (changed) r.sharedMaterials = set;
            }
        }

        private readonly Dictionary<Material, Material> originals = new();

        private Material Source(Material m) => originals.TryGetValue(m, out Material first) ? first : m;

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
