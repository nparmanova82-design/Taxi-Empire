using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.Player
{
    public enum CameraMode { Chase, Far, Hood, Cabin }

    /// <summary>Third- and first-person cameras that follow the active car.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraController : MonoBehaviour
    {
        [SerializeField] private VehicleController target;
        [SerializeField] private Vector3 hoodOffset = new(0f, 1.18f, 0.95f);
        [SerializeField] private Vector3 cabinOffset = new(-0.36f, 1.222f, -0.27f);
        [SerializeField] private LayerMask obstacles = ~0;
        [SerializeField] private float yawSmoothTime = 0.16f;
        [SerializeField] private RearMirror mirror;
        [Tooltip("Draw distance per layer, 0 = up to the far plane")]
        [SerializeField] private float[] layerDistances = new float[32];

        private Camera cam;
        private float yaw;
        private float yawVelocity;
        private float height;
        private float orbitYaw;
        private float orbitPitch;
        private Vector3 sway;
        private float orbitIdle;
        private float pullIn = 1f;

        public CameraMode Mode { get; private set; } = CameraMode.Chase;

        public void NextMode()
        {
            Mode = (CameraMode)(((int)Mode + 1) % 4);
            Snap();
        }

        public void SetMode(CameraMode mode)
        {
            Mode = mode;
            orbitYaw = orbitPitch = 0f;
            Snap();
        }

        /// <summary>Look around by dragging; outside the car the view drifts back once the finger is lifted.</summary>
        public void AddOrbit(float yawDegrees, float pitchDegrees)
        {
            float limit = Mode == CameraMode.Cabin ? 140f : 180f;
            orbitYaw = Mathf.Clamp(orbitYaw + yawDegrees, -limit, limit);
            orbitPitch = Mathf.Clamp(orbitPitch - pitchDegrees, -32f, 38f);
            orbitIdle = 0f;
        }

        private CarBody body;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            if (target != null) body = target.GetComponent<CarBody>();
            cam.layerCullDistances = layerDistances;
        }

        private void Start() => Snap();

        private void Snap()
        {
            if (target == null) return;
            yaw = target.transform.eulerAngles.y;
            height = target.transform.position.y;
            yawVelocity = 0f;
            pullIn = 1f;
            bool inside = Mode == CameraMode.Cabin;
            if (mirror != null) mirror.Active = inside;
            if (cam != null) cam.nearClipPlane = inside ? 0.04f : 0.12f;
        }

        private void LateUpdate()
        {
            if (target == null || Time.deltaTime <= 0f) return;

            orbitIdle += Time.deltaTime;
            float wait = Mode == CameraMode.Cabin ? 2.5f : 1.5f;
            if (orbitIdle > wait && target.SpeedKmh > 4f)
            {
                float back = 1f - Mathf.Exp(-3f * Time.deltaTime);
                orbitYaw = Mathf.Lerp(orbitYaw, 0f, back);
                orbitPitch = Mathf.Lerp(orbitPitch, 0f, back);
            }

            if (Mode is CameraMode.Chase or CameraMode.Far) FollowBehind();
            else RideInside();

            float speed01 = Mathf.Clamp01(target.SpeedKmh / 160f);
            float fov = Mode is CameraMode.Chase or CameraMode.Far ? 58f : 66f;
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov + speed01 * 12f, 1f - Mathf.Exp(-4f * Time.deltaTime));
        }

        private void FollowBehind()
        {
            Transform car = target.transform;
            float distance = Mode == CameraMode.Far ? 9.5f : 6.2f;
            float rise = Mode == CameraMode.Far ? 3.8f : 2.3f;

            yaw = Mathf.SmoothDampAngle(yaw, car.eulerAngles.y, ref yawVelocity, yawSmoothTime);
            // Height is smoothed separately so bumps do not shake the picture.
            height = Mathf.Lerp(height, car.position.y, 1f - Mathf.Exp(-8f * Time.deltaTime));

            Vector3 pivot = new(car.position.x, height + 1.3f, car.position.z);
            Vector3 offset = Quaternion.Euler(Mathf.Max(orbitPitch, -8f), yaw + orbitYaw, 0f) * new Vector3(0f, rise - 1.3f, -distance);

            float free = 1f;
            if (Physics.SphereCast(pivot, 0.3f, offset.normalized, out RaycastHit hit, offset.magnitude,
                    obstacles, QueryTriggerInteraction.Ignore))
                free = Mathf.Clamp(hit.distance / offset.magnitude, 0.25f, 1f);
            pullIn = free < pullIn ? free : Mathf.MoveTowards(pullIn, free, Time.deltaTime * 1.5f);

            Vector3 position = pivot + offset * pullIn;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(pivot - position));
        }

        private void RideInside()
        {
            Transform car = target.transform;
            bool cabin = Mode == CameraMode.Cabin;
            Vector3 offset = cabin ? (body != null ? body.CabinEye(cabinOffset) : cabinOffset) : HoodOffset();
            if (cabin)
            {
                // the driver's head leans a little with the car and turns over the shoulder
                Vector3 pull = car.InverseTransformDirection(target.Body.angularVelocity) * -0.012f;
                sway = Vector3.Lerp(sway, new Vector3(Mathf.Clamp(pull.y * target.SpeedKmh * 0.12f, -0.03f, 0.03f), 0f, 0f), 1f - Mathf.Exp(-4f * Time.deltaTime));
                offset += sway + new Vector3(Mathf.Sin(orbitYaw * Mathf.Deg2Rad) * 0.06f, 0f, 0f);
            }
            transform.SetPositionAndRotation(car.TransformPoint(offset),
                car.rotation * Quaternion.Euler((cabin ? 7f : 2f) + orbitPitch, orbitYaw, 0f));
        }

        /// <summary>Just behind the windscreen, a little above the bonnet of whichever car it is.</summary>
        private Vector3 HoodOffset()
        {
            CarSkin skin = body != null ? body.Skin : null;
            return skin == null ? hoodOffset : new Vector3(0f, skin.belt + hoodOffset.y - 0.90f, skin.glassBase.z + hoodOffset.z - 1.00f);
        }

#if UNITY_EDITOR
        public void Configure(VehicleController car, LayerMask obstacleMask, RearMirror rear, float[] distances)
        {
            mirror = rear;
            layerDistances = distances;
            target = car;
            obstacles = obstacleMask;
        }
#endif
    }
}
