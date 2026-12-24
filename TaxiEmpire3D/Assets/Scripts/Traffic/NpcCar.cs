using TaxiEmpire.City;
using TaxiEmpire.People;
using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.Traffic
{
    /// <summary>One traffic car. Follows its lane as a kinematic body and turns into a loose physics body when hit.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class NpcCar : MonoBehaviour
    {
        private const float Accel = 2.3f, Comfort = 3f, MinGap = 2.2f, Headway = 1.25f;

        public float halfLength = 2.3f;
        public float wheelRadius = 0.33f;
        public Transform[] wheels = System.Array.Empty<Transform>();   // front pair first
        public Renderer body;
        public Material tailOn;
        public GameObject leftSignal, rightSignal;
        [Tooltip("Glow around the lamps: head, tail")]
        public Renderer glare;
        [Tooltip("Round lenses: head, tail")]
        public Renderer lenses;
        public Material brakeGlow;
        public CarDriver driver;

        private Rigidbody rigid;
        private Material[] litTail, darkTail;
        private bool tailLit;
        private Material[] darkGlare, litGlare;
        private float spin, steer, cruise;
        private float holdTime;

        public int I { get; private set; }
        public int J { get; private set; }
        public int Dir { get; private set; }
        public int Lane { get; private set; }
        public bool InJunction { get; private set; }
        public TurnKind Turn { get; private set; }
        public float S { get; private set; }
        public float Speed { get; private set; }
        public bool Crashed { get; private set; }
        public float CrashTime { get; private set; }
        public float StuckTime { get; private set; }
        public Vector3 Position => rigid.position;
        public Vector3 Forward => transform.forward;
        public Vector3 Velocity => Crashed ? rigid.linearVelocity : transform.forward * Speed;
        /// <summary>-1..1, how far the front wheels are turned.</summary>
        public float Steer01 => steer / 35f;

        /// <summary>Set by the manager: free metres ahead and the speed of whatever is there.</summary>
        public float Gap { get; set; } = float.MaxValue;
        public float LeadSpeed { get; set; }

        private float LegLength => InJunction ? JunctionPaths.Length(Lane, Turn) : CityMap.StraightLength;

        private void Awake()
        {
            rigid = GetComponent<Rigidbody>();
            if (driver != null) driver.Steer = () => Steer01;
            darkTail = lenses.sharedMaterials;
            litTail = new[] { darkTail[0], tailOn };
            darkGlare = glare.sharedMaterials;
            litGlare = new[] { darkGlare[0], brakeGlow };
        }

        /// <summary>Gives the pooled car a new colour.</summary>
        public void Paint(Renderer cabin, Material paint)
        {
            Material[] coat = body.sharedMaterials;
            Swap(coat, paint);
            body.sharedMaterials = coat;
            Material[] roof = cabin.sharedMaterials;
            Swap(roof, paint);
            cabin.sharedMaterials = roof;
        }

        private static void Swap(Material[] set, Material paint) => set[0] = paint;  // slot 0 is the paint

        /// <summary>Drivers are drawn only near the camera: through tinted glass nobody sees them further away.</summary>
        public void ShowDriver(bool show)
        {
            if (driver != null && driver.gameObject.activeSelf != show && (show || !driver.IsAngry)) driver.gameObject.SetActive(show);
        }

        public void Place(CityMap map, in RoadPoint at, int lane, float speed, System.Random random)
        {
            (I, J, Dir, Lane) = (at.I, at.J, at.Dir, lane);
            S = Mathf.Clamp(at.T - CityMap.JunctionHalf, 0f, CityMap.StraightLength - 1f);
            InJunction = false;
            Crashed = false;
            StuckTime = holdTime = 0f;
            Gap = float.MaxValue;
            Speed = speed;
            cruise = Mathf.Lerp(10.5f, 14.5f, (float)random.NextDouble());
            Turn = ChooseTurn(map, random);
            rigid.isKinematic = true;
            Evaluate(map, 0f, out Vector3 p, out Vector3 t);
            rigid.position = p;
            rigid.rotation = Quaternion.LookRotation(t);
            transform.SetPositionAndRotation(p, rigid.rotation);
        }

        private TurnKind ChooseTurn(CityMap map, System.Random random)
        {
            (int ni, int nj) = CityMap.Step1(I, J, Dir);
            bool straight = map.HasRoad(ni, nj, Dir), right = map.HasRoad(ni, nj, Dir + 1 & 3), left = map.HasRoad(ni, nj, Dir + 3 & 3);
            bool side = Lane == 0 ? left : right;
            TurnKind sideTurn = Lane == 0 ? TurnKind.Left : TurnKind.Right;
            if (straight && side) return random.NextDouble() < (Lane == 0 ? 0.24 : 0.34) ? sideTurn : TurnKind.Straight;
            if (straight) return TurnKind.Straight;
            if (side) return sideTurn;
            return right ? TurnKind.Right : TurnKind.Left;
        }

        /// <summary>Point of the planned path some metres ahead of the car's centre.</summary>
        public void Evaluate(CityMap map, float ahead, out Vector3 position, out Vector3 tangent)
        {
            float s = S + ahead;
            int i = I, j = J, dir = Dir, lane = Lane;
            bool junction = InJunction;
            if (!junction && s > CityMap.StraightLength)
            {
                s -= CityMap.StraightLength;
                (i, j) = CityMap.Step1(i, j, dir);
                junction = true;
            }
            if (junction)
            {
                float length = JunctionPaths.Length(lane, Turn);
                if (s <= length)
                {
                    JunctionPaths.Evaluate(lane, Turn, s, out Vector2 p, out Vector2 t);
                    position = map.Node(i, j) + CityMap.RightOf(dir) * p.x + CityMap.Direction(dir) * p.y;
                    tangent = CityMap.RightOf(dir) * t.x + CityMap.Direction(dir) * t.y;
                    return;
                }
                s -= length;
                dir = (dir + (int)Turn) & 3;
            }
            position = map.Position(new RoadPoint(i, j, dir, CityMap.JunctionHalf + s), JunctionPaths.LaneOffset(lane));
            tangent = CityMap.Direction(dir);
        }

        public void Tick(CityMap map, TrafficManager manager, float dt, System.Random random)
        {
            if (Crashed)
            {
                CrashTime += dt;
                bool blink = CrashTime % 0.8f < 0.4f;
                SetSignals(blink, blink);
                return;
            }

            float limit = cruise;
            if (Turn != TurnKind.Straight)
            {
                float turnSpeed = Turn == TurnKind.Right ? 4.6f : 6.2f;
                float left = InJunction ? 0f : CityMap.StraightLength - S;
                limit = Mathf.Min(limit, Mathf.Sqrt(turnSpeed * turnSpeed + 2f * 1.9f * left));
            }
            float gap = Gap, lead = LeadSpeed;
            if (!InJunction)
            {
                float toLine = CityMap.StraightLength - 0.6f - halfLength - S;
                if (toLine > -1.2f && manager.MustStop(this, toLine))
                {
                    if (toLine < gap) (gap, lead) = (Mathf.Max(toLine, 0.05f) + MinGap - 0.4f, 0f);
                    holdTime += dt;
                }
                else holdTime = 0f;
                // a left turn that never comes: go straight on instead
                (int ni, int nj) = CityMap.Step1(I, J, Dir);
                if (holdTime > 60f && Turn == TurnKind.Left && map.HasRoad(ni, nj, Dir)) (Turn, holdTime) = (TurnKind.Straight, 0f);
            }

            float acceleration = 1f - Mathf.Pow(Speed / Mathf.Max(limit, 0.5f), 4f);
            if (gap < 200f)
            {
                float wish = MinGap + Mathf.Max(0f, Speed * Headway + Speed * (Speed - lead) / (2f * Mathf.Sqrt(Accel * Comfort)));
                float ratio = wish / Mathf.Max(gap, 0.4f);
                acceleration -= ratio * ratio;
            }
            acceleration = Mathf.Clamp(acceleration * Accel, -8.5f, Accel);
            Speed = Mathf.Max(0f, Speed + acceleration * dt);
            if (Speed < 0.12f && acceleration <= 0.05f) Speed = 0f;
            StuckTime = Speed < 0.1f ? StuckTime + dt : 0f;

            S += Speed * dt;
            if (S >= LegLength) NextLeg(map, random);

            Evaluate(map, 0f, out Vector3 position, out _);
            Evaluate(map, 1.1f, out _, out Vector3 tangent);
            Quaternion target = Quaternion.LookRotation(tangent);
            float before = rigid.rotation.eulerAngles.y;
            Quaternion rotation = Quaternion.RotateTowards(rigid.rotation, target, 75f * dt * Mathf.Clamp01(Speed / 3f));
            rigid.MovePosition(position);
            rigid.MoveRotation(rotation);

            float yawRate = Mathf.DeltaAngle(before, rotation.eulerAngles.y) / dt;
            float wanted = Speed > 0.5f ? Mathf.Clamp(yawRate * Mathf.Deg2Rad * 2.7f / Speed * Mathf.Rad2Deg, -35f, 35f) : steer;
            steer = Mathf.Lerp(steer, wanted, 1f - Mathf.Exp(-8f * dt));
            SetTail(acceleration < -0.5f || Speed < 0.1f);
            bool on = Time.time % 0.8f < 0.4f && (InJunction || S > 22f);
            SetSignals(on && Turn == TurnKind.Left, on && Turn == TurnKind.Right);
        }

        private void NextLeg(CityMap map, System.Random random)
        {
            S -= LegLength;
            if (!InJunction)
            {
                (I, J) = CityMap.Step1(I, J, Dir);
                InJunction = true;
                return;
            }
            Dir = (Dir + (int)Turn) & 3;
            InJunction = false;
            Turn = ChooseTurn(map, random);
        }

        private void Update()
        {
            spin = Mathf.Repeat(spin + Speed * Time.deltaTime / wheelRadius * Mathf.Rad2Deg, 360f);
            for (int k = 0; k < wheels.Length; k++)
                wheels[k].localRotation = Quaternion.Euler(0f, (k < 2 ? steer : 0f) + (k % 2 == 1 ? 180f : 0f), 0f)
                                          * Quaternion.Euler(k % 2 == 1 ? -spin : spin, 0f, 0f);
        }

        private void SetTail(bool on)
        {
            if (on == tailLit) return;
            tailLit = on;
            lenses.sharedMaterials = on ? litTail : darkTail;
            glare.sharedMaterials = on ? litGlare : darkGlare;
        }

        private void SetSignals(bool left, bool right)
        {
            if (leftSignal.activeSelf != left) leftSignal.SetActive(left);
            if (rightSignal.activeSelf != right) rightSignal.SetActive(right);
        }

        private void OnCollisionEnter(Collision collision)
        {
            // whoever drives a car the player has just hit lets them know what they think of it
            if (driver != null && collision.relativeVelocity.magnitude > 1.2f && collision.rigidbody != null
                && collision.rigidbody.GetComponent<VehicleController>() != null)
            {
                driver.gameObject.SetActive(true);
                driver.Anger();
            }
            if (Crashed || collision.rigidbody == null || collision.relativeVelocity.magnitude < 1.5f) return;
            Crashed = true;
            CrashTime = 0f;
            rigid.isKinematic = false;
            rigid.linearVelocity = transform.forward * Speed;
            rigid.AddForceAtPosition(-collision.relativeVelocity * 0.35f, collision.GetContact(0).point, ForceMode.VelocityChange);
            rigid.linearVelocity = Vector3.ClampMagnitude(rigid.linearVelocity, 14f);
            Speed = 0f;
            SetTail(true);
        }
    }
}
