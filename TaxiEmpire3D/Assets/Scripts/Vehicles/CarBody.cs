using System;
using System.Collections.Generic;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>
    /// Puts a different model on the player's car. Physics, lights and the cabin stay; the cabin, the wipers,
    /// the lamps and the colliders are moved to fit the new body.
    /// </summary>
    [RequireComponent(typeof(VehicleController)), DisallowMultipleComponent]
    public sealed class CarBody : MonoBehaviour
    {
        /// <summary>The Karvon numbers the shared cabin and the wipers were made for.</summary>
        private const float KarvonGlassHalfWidth = 0.72f, KarvonGlassLength = 0.91f, KarvonHalfWidth = 0.925f;
        private static readonly float[] WiperX = { -0.50f, 0.08f };

        [SerializeField] private CarSkin skin;
        [SerializeField] private BoxCollider lower, upper, shelter;
        [SerializeField] private Transform tub, crew;
        [SerializeField] private WiperController wipers;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), GlowColor = Shader.PropertyToID("_Color");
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
            // the cabin stays with the next car: its own materials go back on before the copies are thrown away
            foreach (Transform inside in new[] { tub, crew })
                if (inside != null)
                    foreach (Renderer r in inside.GetComponentsInChildren<Renderer>(true)) Dress(r, (_, _, _) => null);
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
            controller.TuneStiffness = CarTuning.Stiffness(tune);
            controller.SetUpChassis();
            if (skin == null) return;
            Fit();
            foreach (Transform part in skin.transform)
                if (part.name.StartsWith("Tune_", StringComparison.Ordinal)) part.gameObject.SetActive(IsFitted(part.name));
            foreach (Renderer r in skin.GetComponentsInChildren<Renderer>(true)) Dress(r, SkinColour);
            foreach (Transform inside in new[] { tub, crew })
                if (inside != null)
                    foreach (Renderer r in inside.GetComponentsInChildren<Renderer>(true)) Dress(r, CabinColour);
            GetComponent<VehicleLights>().SetLamps(CarTuning.Colour(TunePart.Lights, tune?.lights ?? 0));
            var sounds = GetComponent<TaxiEmpire.Audio.VehicleAudio>();
            if (sounds != null) sounds.Fit(tune?.horn ?? 0, tune?.exhaust ?? 0, tune?.turbo ?? 0);
        }

        /// <summary>Tune_Spoiler_2 is on the car when the second spoiler is; Tune_Neon with any colour.</summary>
        private bool IsFitted(string name)
        {
            if (tune == null) return false;
            string[] words = name.Split('_');
            int value = tune.Get((TunePart)Enum.Parse(typeof(TunePart), words[1]));
            return words.Length > 2 ? value.ToString() == words[2] : value > 0;
        }

        private Color? SkinColour(Renderer r, string name, Material m)
        {
            if (tune == null) return null;
            if (name.StartsWith("CarPaint", StringComparison.Ordinal))
                return (r.name == "Cabin" ? CarTuning.Colour(TunePart.Roof, tune.roof) : null) ?? CarTuning.Colour(TunePart.Paint, tune.paint);
            switch (name)
            {
                case "CarRim": return CarTuning.Colour(TunePart.Rims, tune.rims);
                case "NeonTube": return CarTuning.Colour(TunePart.Neon, tune.neon) * 2.4f;
                case "NeonPool": return CarTuning.Colour(TunePart.Neon, tune.neon) * 1.5f;
                case "CarGlass":
                    float dark = CarTuning.Tints[Mathf.Clamp(tune.tint, 0, CarTuning.Tints.Length - 1)];
                    if (dark <= 0f) return null;
                    Color glass = Source(m).GetColor(BaseColor);
                    return new Color(glass.r * (1f - dark), glass.g * (1f - dark), glass.b * (1f - dark), Mathf.Lerp(glass.a, 0.96f, dark));
                default: return null;
            }
        }

        private Color? CabinColour(Renderer r, string name, Material m)
        {
            if (tune == null || name is not ("CarSeat" or "CarSeatLeather")) return null;
            return r.name == "SteeringWheel" ? CarTuning.Colour(TunePart.Wheel, tune.wheel)
                : r.transform.IsChildOf(tub) ? CarTuning.Colour(TunePart.Seats, tune.seats) : null;
        }

        /// <summary>Gives the materials the wanted colours on copies of their own; no colour means the factory material.</summary>
        private void Dress(Renderer r, Func<Renderer, string, Material, Color?> wanted)
        {
            Material[] set = r.sharedMaterials;
            bool changed = false;
            for (int k = 0; k < set.Length; k++)
            {
                Material m = set[k];
                if (m == null) continue;
                string name = m.name.Replace(" (Tuned)", "");
                Color? colour = wanted(r, name, m);
                if (colour == null)
                {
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
                m.SetColor(m.HasProperty(BaseColor) ? BaseColor : GlowColor, colour.Value);
            }
            if (changed) r.sharedMaterials = set;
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
