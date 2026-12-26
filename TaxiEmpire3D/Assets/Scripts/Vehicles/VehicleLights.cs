using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    public enum TurnSignal { Off, Left, Right, Hazard }

    /// <summary>Headlights, brake lights and turn signals.</summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleLights : MonoBehaviour
    {
        private const float BlinkPeriod = 0.75f;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private Renderer bodyRenderer;
        [SerializeField] private int headlightSlot = 2;
        [SerializeField] private int taillightSlot = 3;
        [SerializeField] private Light[] headlights = System.Array.Empty<Light>();
        [SerializeField] private GameObject[] leftSignals = System.Array.Empty<GameObject>();
        [SerializeField] private GameObject[] rightSignals = System.Array.Empty<GameObject>();

        [Tooltip("Light thrown on the road ahead")]
        [SerializeField] private Renderer beam;

        private VehicleController vehicle;
        private CarBody body;
        private MaterialPropertyBlock headBlock;
        private MaterialPropertyBlock tailBlock;
        private float signalTime;
        private bool steeredIntoTurn;

        public bool HeadlightsOn { get; private set; }
        public TurnSignal Signal { get; private set; }
        /// <summary>True during the lit half of a blink.</summary>
        public bool BlinkLit => Signal != TurnSignal.Off && signalTime % BlinkPeriod < BlinkPeriod * 0.5f;

        /// <summary>The left or right lamps burn right now; the hazard lights use both sides.</summary>
        public bool LeftLit => (Signal is TurnSignal.Left or TurnSignal.Hazard) && BlinkLit;
        public bool RightLit => (Signal is TurnSignal.Right or TurnSignal.Hazard) && BlinkLit;

        /// <summary>White lamps at the back burn while the car is in reverse.</summary>
        public bool ReverseOn => vehicle.Gear < 0;

        private static readonly int GlowColor = Shader.PropertyToID("_Color");
        private static readonly Color FactoryLamp = new(1f, 0.96f, 0.86f);
        private Color lampColour = FactoryLamp, sunColour = Color.white;
        private MaterialPropertyBlock glowBlock;

        /// <summary>Other bulbs in the headlamps; null puts the factory ones back.</summary>
        public void SetLamps(Color? colour)
        {
            lampColour = colour ?? FactoryLamp;
            foreach (Light lamp in headlights) lamp.color = colour ?? sunColour;
            glowBlock ??= new MaterialPropertyBlock();
            void Glow(Renderer r)
            {
                if (r == null) return;
                if (colour == null)
                {
                    r.SetPropertyBlock(null);
                    return;
                }
                Color own = r.sharedMaterial.GetColor(GlowColor);
                glowBlock.SetColor(GlowColor, colour.Value * own.maxColorComponent);
                r.SetPropertyBlock(glowBlock);
            }
            Glow(beam);
            if (body != null && body.Skin != null) Glow(body.Skin.headGlare);
        }

        private const float FlashPeriod = 0.26f, FlashPower = 2.2f;
        private float flashing = -1f, lampPower = 60f, lampRange = 48f;
        private bool flashHeld;

        /// <summary>The high beam is on right now because the driver flashes it.</summary>
        public bool FlashLit => flashing >= 0f && flashing % FlashPeriod < FlashPeriod * 0.6f;

        /// <summary>The driver has just asked somebody ahead to make way.</summary>
        public event System.Action Flashed;

        /// <summary>A tap gives two flashes of the high beam; held down it keeps flashing.</summary>
        public void Flash(bool held)
        {
            if (held && !flashHeld)
            {
                if (flashing < 0f) flashing = 0f;
                Flashed?.Invoke();
            }
            flashHeld = held;
        }

        public void ToggleHeadlights() => HeadlightsOn = !HeadlightsOn;

        public void ToggleSignal(TurnSignal side)
        {
            Signal = Signal == side ? TurnSignal.Off : side;
            signalTime = 0f;
            steeredIntoTurn = false;
        }

        private void Awake()
        {
            vehicle = GetComponent<VehicleController>();
            body = GetComponent<CarBody>();
            headBlock = new MaterialPropertyBlock();
            tailBlock = new MaterialPropertyBlock();
            if (headlights.Length > 0) (lampPower, lampRange, sunColour) = (headlights[0].intensity, headlights[0].range, headlights[0].color);
        }

        private void Update()
        {
            signalTime += Time.deltaTime;
            CancelSignalAfterTurn();

            if (flashing >= 0f)
            {
                flashing += Time.deltaTime;
                if (flashing > FlashPeriod * 2f && !flashHeld) flashing = -1f;
            }
            bool flash = FlashLit, front = HeadlightsOn || flash;
            foreach (Light lamp in headlights)
            {
                lamp.enabled = front;
                lamp.intensity = lampPower * (flash ? FlashPower : 1f);
                lamp.range = lampRange * (flash ? 1.5f : 1f);
            }
            SetActive(leftSignals, LeftLit);
            SetActive(rightSignals, RightLit);

            Color head = lampColour * (flash ? 7f : HeadlightsOn ? 3f : 0.15f);
            float tailPower = vehicle.IsBraking ? 4f : HeadlightsOn ? 1.2f : 0.1f;
            SetEmission(headBlock, headlightSlot, head);
            SetEmission(tailBlock, taillightSlot, new Color(1f, 0.04f, 0.03f) * tailPower);
            CarSkin skin = body != null ? body.Skin : null;
            if (skin == null) return;
            skin.ShowGlare(HeadlightsOn, vehicle.IsBraking);
            if (skin.headGlare != null) skin.headGlare.enabled = front;
            skin.ShowReverse(ReverseOn);
        }

        /// <summary>The patch of light stays flat on the ground while the body dives and rolls.</summary>
        private void LateUpdate()
        {
            if (beam == null) return;
            CarSkin skin = body != null ? body.Skin : null;
            Vector3 ahead = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            bool on = (HeadlightsOn || FlashLit) && transform.up.y > 0.7f && ahead.sqrMagnitude > 0.01f;
            if (beam.enabled != on) beam.enabled = on;
            if (!on) return;
            Transform patch = beam.transform;
            Vector3 at = transform.position + ahead.normalized * ((skin != null ? skin.nose : 2.3f) + patch.localScale.y * 0.5f - 0.2f);
            at.y = transform.position.y + 0.14f;   // above the kerbs too
            patch.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.down, ahead));
        }

        /// <summary>Signals switch off by themselves once the wheel comes back, as in a real car.</summary>
        private void CancelSignalAfterTurn()
        {
            if (Signal is TurnSignal.Off or TurnSignal.Hazard) return;
            float yaw = vehicle.Body.angularVelocity.y * (Signal == TurnSignal.Right ? 1f : -1f);
            if (yaw > 0.35f) steeredIntoTurn = true;
            else if (steeredIntoTurn && yaw < 0.06f) Signal = TurnSignal.Off;
        }

        private void SetEmission(MaterialPropertyBlock block, int slot, Color color)
        {
            if (bodyRenderer == null) return;
            block.SetColor(EmissionColor, color);
            bodyRenderer.SetPropertyBlock(block, slot);
        }

        private static void SetActive(GameObject[] items, bool on)
        {
            foreach (GameObject item in items)
                if (item.activeSelf != on) item.SetActive(on);
        }

        /// <summary>Points the lights at a new body after the model changes.</summary>
        public void Rebind(Renderer body, int headSlot, int tailSlot, GameObject[] left, GameObject[] right)
        {
            if (bodyRenderer != null) bodyRenderer.SetPropertyBlock(null);
            foreach (GameObject item in leftSignals) if (item != null) item.SetActive(false);
            foreach (GameObject item in rightSignals) if (item != null) item.SetActive(false);
            bodyRenderer = body;
            headlightSlot = headSlot;
            taillightSlot = tailSlot;
            leftSignals = left;
            rightSignals = right;
            foreach (GameObject item in left) item.SetActive(false);
            foreach (GameObject item in right) item.SetActive(false);
        }

        public Light[] Headlamps => headlights;

#if UNITY_EDITOR
        public void Configure(Renderer body, int headSlot, int tailSlot, Light[] lamps,
            GameObject[] left, GameObject[] right, Renderer roadBeam)
        {
            beam = roadBeam;
            bodyRenderer = body;
            headlightSlot = headSlot;
            taillightSlot = tailSlot;
            headlights = lamps;
            leftSignals = left;
            rightSignals = right;
        }
#endif
    }
}
