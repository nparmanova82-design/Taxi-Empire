using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    public enum TurnSignal { Off, Left, Right }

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
        }

        private void Update()
        {
            signalTime += Time.deltaTime;
            CancelSignalAfterTurn();

            foreach (Light lamp in headlights) lamp.enabled = HeadlightsOn;
            SetActive(leftSignals, Signal == TurnSignal.Left && BlinkLit);
            SetActive(rightSignals, Signal == TurnSignal.Right && BlinkLit);

            Color head = new Color(1f, 0.96f, 0.86f) * (HeadlightsOn ? 3f : 0.15f);
            float tailPower = vehicle.IsBraking ? 4f : HeadlightsOn ? 1.2f : 0.1f;
            SetEmission(headBlock, headlightSlot, head);
            SetEmission(tailBlock, taillightSlot, new Color(1f, 0.04f, 0.03f) * tailPower);
            CarSkin skin = body != null ? body.Skin : null;
            if (skin != null) skin.ShowGlare(HeadlightsOn, vehicle.IsBraking);
        }

        /// <summary>The patch of light stays flat on the ground while the body dives and rolls.</summary>
        private void LateUpdate()
        {
            if (beam == null) return;
            CarSkin skin = body != null ? body.Skin : null;
            Vector3 ahead = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            bool on = HeadlightsOn && transform.up.y > 0.7f && ahead.sqrMagnitude > 0.01f;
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
            if (Signal == TurnSignal.Off) return;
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
