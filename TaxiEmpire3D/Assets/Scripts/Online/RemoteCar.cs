using System.Collections.Generic;
using TaxiEmpire.People;
using TaxiEmpire.Traffic;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace TaxiEmpire.Online
{
    /// <summary>Another player's taxi: drawn a little in the past and smoothly between the server's snapshots.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class RemoteCar : MonoBehaviour, IRoadUser
    {
        private const float Delay = 0.15f, CabinDistance = 45f, JumpMetres = 30f, ApartMetres = 7f;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        private struct Snapshot
        {
            public float Time, Yaw, Speed;
            public Vector3 Position;
            public int Lights;
        }

        public CarDriver driver;
        public GameObject cabin;
        public Transform tub, crew;
        public Text label;
        public Transform labelRoot;

        private readonly List<Snapshot> snapshots = new();
        private Rigidbody rigid;
        private CarSkin skin;
        private string model;
        private float spin, lastYaw, yawRate;
        private int lights = -1;
        private MaterialPropertyBlock headBlock, tailBlock;
        private Collider box;
        private bool ghost;

        public Vector3 Position => rigid.position;
        public Vector3 Forward => transform.forward;
        public Vector3 Velocity { get; private set; }
        public string DriverName { get; private set; }

        private void Awake()
        {
            rigid = GetComponent<Rigidbody>();
            box = GetComponent<Collider>();
            headBlock = new MaterialPropertyBlock();
            tailBlock = new MaterialPropertyBlock();
            if (driver != null) driver.Steer = () => Mathf.Clamp(yawRate / 60f, -1f, 1f);
        }

        private void OnEnable() => TrafficManager.Others.Add(this);

        private void OnDisable() => TrafficManager.Others.Remove(this);

        public void Setup(string name, string car, VehicleDatabase database)
        {
            DriverName = name;
            if (label != null) label.text = name;
            Wear(car, database);
        }

        private void Wear(string car, VehicleDatabase database)
        {
            if (car == model) return;
            VehicleDefinition data = database.Find(car) ?? database.Find("matiz");
            if (data == null || data.skin == null) return;
            model = car;
            if (skin != null) Destroy(skin.gameObject);
            skin = Instantiate(data.skin, transform).GetComponent<CarSkin>();
            skin.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (Transform t in skin.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = gameObject.layer;
            skin.signalLeft.SetActive(false);
            skin.signalRight.SetActive(false);
            skin.Fit(tub, crew);
            var box = GetComponent<BoxCollider>();
            box.size = new Vector3(skin.halfWidth * 2f, skin.roof - skin.clear, skin.nose + skin.tail);
            box.center = new Vector3(0f, (skin.roof + skin.clear) * 0.5f, (skin.nose - skin.tail) * 0.5f);
            if (labelRoot != null) labelRoot.localPosition = new Vector3(0f, skin.roof + 0.9f, 0f);
            lights = -1;
        }

        public void Push(CarSnapshot s, VehicleDatabase database)
        {
            Wear(s.car, database);
            var snap = new Snapshot { Time = Time.time, Position = new Vector3(s.x, s.y, s.z), Yaw = s.r, Speed = s.v / 3.6f, Lights = s.l };
            // a new start or a tow: appear there at once instead of sliding through the city
            if (snapshots.Count > 0 && (snap.Position - snapshots[^1].Position).sqrMagnitude > JumpMetres * JumpMetres) snapshots.Clear();
            if (snapshots.Count == 0)
            {
                Ghost(true);
                rigid.position = snap.Position;
                rigid.rotation = Quaternion.Euler(0f, snap.Yaw, 0f);
                transform.SetPositionAndRotation(snap.Position, rigid.rotation);
            }
            snapshots.Add(snap);
            if (snapshots.Count > 12) snapshots.RemoveAt(0);
        }

        private void FixedUpdate()
        {
            if (snapshots.Count == 0) return;
            float at = Time.time - Delay;
            Snapshot a = snapshots[0], b = snapshots[^1];
            for (int k = 0; k + 1 < snapshots.Count; k++)
                if (snapshots[k].Time <= at && snapshots[k + 1].Time >= at)
                {
                    (a, b) = (snapshots[k], snapshots[k + 1]);
                    break;
                }
            Vector3 position;
            float yaw;
            if (at >= b.Time)
            {
                // nothing newer yet: carry on for a moment at the last speed
                float ahead = Mathf.Min(at - b.Time, 0.3f);
                yaw = b.Yaw;
                position = b.Position + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (b.Speed * ahead);
            }
            else
            {
                float t = b.Time > a.Time ? Mathf.Clamp01((at - a.Time) / (b.Time - a.Time)) : 1f;
                position = Vector3.Lerp(a.Position, b.Position, t);
                yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, t);
            }
            Velocity = (position - rigid.position) / Time.fixedDeltaTime;
            yawRate = Mathf.Lerp(yawRate, Mathf.DeltaAngle(lastYaw, yaw) / Time.fixedDeltaTime, 0.2f);
            lastYaw = yaw;
            rigid.MovePosition(position);
            rigid.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
            if (ghost && FarFromPlayer(position)) Ghost(false);
            ShowLights(b.Lights);
            spin += b.Speed / Mathf.Max(0.2f, skin != null ? skin.wheelRadius : 0.33f) * Mathf.Rad2Deg * Time.fixedDeltaTime;
        }

        private void LateUpdate()
        {
            Camera view = Camera.main;
            if (view == null) return;
            float distance = Vector3.Distance(view.transform.position, transform.position);
            bool near = distance < CabinDistance;
            if (cabin != null && cabin.activeSelf != near) cabin.SetActive(near);
            if (driver != null && driver.gameObject.activeSelf != near) driver.gameObject.SetActive(near);
            if (labelRoot != null)
            {
                labelRoot.rotation = view.transform.rotation;
                labelRoot.localScale = Vector3.one * Mathf.Clamp(distance * 0.0006f, 0.004f, 0.05f);   // about the same size on screen
            }
            if (skin == null) return;
            for (int k = 0; k < skin.wheels.Length; k++)
                skin.wheels[k].localRotation = Quaternion.Euler(spin, 0f, 0f);
        }

        /// <summary>
        /// A car that appears where the player already stands would throw the player's car into the air,
        /// so the two pass through each other until they are apart.
        /// </summary>
        private void Ghost(bool on)
        {
            ghost = on;
            VehicleController player = MultiplayerClient.Instance != null ? MultiplayerClient.Instance.player : null;
            if (player == null || box == null) return;
            foreach (Collider part in player.GetComponentsInChildren<Collider>())
                if (part is not WheelCollider) Physics.IgnoreCollision(box, part, on);
        }

        private static bool FarFromPlayer(Vector3 position)
        {
            VehicleController player = MultiplayerClient.Instance != null ? MultiplayerClient.Instance.player : null;
            if (player == null) return true;
            Vector3 d = player.transform.position - position;
            return new Vector2(d.x, d.z).magnitude > ApartMetres;
        }

        private void ShowLights(int bits)
        {
            if (bits == lights || skin == null || skin.body == null) return;
            lights = bits;
            headBlock.SetColor(EmissionColor, new Color(1f, 0.96f, 0.86f) * ((bits & 32) != 0 ? 7f : (bits & 1) != 0 ? 3f : 0.15f));
            tailBlock.SetColor(EmissionColor, new Color(1f, 0.04f, 0.03f) * ((bits & 2) != 0 ? 4f : (bits & 1) != 0 ? 1.2f : 0.1f));
            skin.body.SetPropertyBlock(headBlock, skin.headSlot);
            skin.body.SetPropertyBlock(tailBlock, skin.tailSlot);
            skin.ShowGlare((bits & 33) != 0, (bits & 2) != 0);
            skin.ShowReverse((bits & 4) != 0);
            if (skin.signalLeft != null) skin.signalLeft.SetActive((bits & 8) != 0);
            if (skin.signalRight != null) skin.signalRight.SetActive((bits & 16) != 0);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (driver == null || collision.rigidbody == null || collision.relativeVelocity.magnitude < 1.2f) return;
            if (collision.rigidbody.GetComponent<VehicleController>() == null) return;
            driver.gameObject.SetActive(true);
            driver.Anger();
        }
    }
}
