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
        [Tooltip("Slot of the tail lamps in the renderer of the lenses")]
        public int tailSlot = 1;
        [Tooltip("Slot of the paint in the body")]
        public int paintSlot;
        [Tooltip("The number plates; every car gets a number of its own")]
        public MeshFilter plates;
        [Tooltip("Whose engine it has: an id of the dealership, or bus")]
        public string engine = "cobalt";
        public CarDriver driver;
        [Tooltip("Buses drive a line of their own and keep their colours")]
        public Bus bus;

        private Rigidbody rigid;
        private Forecourt visit;
        private float visited, fuelling;
        private bool served;
        private Material tailOff;
        private NpcWreck wreck;
        private Mesh firstPlate;
        private Renderer platesShown;
        private float shift, shiftFrom, shiftLength;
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

        /// <summary>The filling station this car is going to or standing at, and how far it is along its way through it.</summary>
        public Forecourt Visit => visit;
        public bool OnForecourt { get; private set; }
        public float Visited => visited;
        public bool Fuelling => fuelling > 0f && !served;
        /// <summary>On the road into the mountains or on its turning circle.</summary>
        public bool InMountains { get; private set; }
        /// <summary>Metres to the end of this stretch.</summary>
        public float ToEnd => InJunction ? 0f : straight - S;

        private float straight = CityMap.StraightLength;

        private static bool AtCamp(int i, int j) => i == CityMap.SpurI + 1 && j == CityMap.SpurJ;

        /// <summary>How long the stretch from a junction is for traffic, and where on it the lanes begin.</summary>
        private static float Stretch(CityMap map, int i, int j, int dir, out float start)
        {
            bool spur = map.OnSpur(new RoadPoint(i, j, dir, 0f));
            start = spur && dir == 3 ? JunctionPaths.CampEdge : CityMap.JunctionHalf;
            return spur ? map.SpurLength - CityMap.JunctionHalf - JunctionPaths.CampEdge : CityMap.StraightLength;
        }

        private float LegLength => InJunction ? AtCamp(I, J) ? JunctionPaths.CampLength : JunctionPaths.Length(Lane, Turn) : straight;

        private void Enter(CityMap map)
        {
            straight = Stretch(map, I, J, Dir, out _);
            InMountains = AtCamp(I, J) || map.OnSpur(new RoadPoint(I, J, Dir, 0f));
        }

        private void Awake()
        {
            rigid = GetComponent<Rigidbody>();
            if (driver != null) driver.Steer = () => Steer01;
            tailOff = lenses.sharedMaterials[tailSlot];
            wreck = GetComponent<NpcWreck>();
            if (plates != null) (firstPlate, platesShown) = (plates.sharedMesh, plates.GetComponent<Renderer>());
            darkGlare = glare.sharedMaterials;
            litGlare = new[] { darkGlare[0], brakeGlow };
        }

        /// <summary>Gives the pooled car a new colour.</summary>
        public void Paint(Material paint)
        {
            if (bus != null) return;
            Material[] coat = body.sharedMaterials;
            coat[paintSlot] = paint;
            body.sharedMaterials = coat;
        }

        /// <summary>One of the numbers in the picture of plates.</summary>
        public void Register(int number)
        {
            if (plates != null) SignAtlas.ShowPlate(plates, firstPlate, number);
        }

        /// <summary>Drivers are drawn only near the camera: through tinted glass nobody sees them further away.</summary>
        public void ShowDriver(bool show)
        {
            if (platesShown != null && platesShown.enabled != show) platesShown.enabled = show;
            if (driver != null && driver.gameObject.activeSelf != show && (show || !driver.IsAngry)) driver.gameObject.SetActive(show);
        }

        public void Place(CityMap map, in RoadPoint at, int lane, float speed, System.Random random)
        {
            (I, J, Dir, Lane) = (at.I, at.J, at.Dir, lane);
            Enter(map);
            Stretch(map, I, J, Dir, out float start);
            S = Mathf.Clamp(at.T - start, 0f, straight - 1f);
            InJunction = OnForecourt = Yielding = false;
            shift = 0f;
            visit = null;
            visited = fuelling = 0f;
            served = false;
            Crashed = false;
            if (wreck != null) wreck.Restore();
            StuckTime = holdTime = 0f;
            Gap = float.MaxValue;
            Speed = speed;
            cruise = Mathf.Lerp(10.5f, 14.5f, (float)random.NextDouble());
            Turn = ChooseTurn(map, random);
            if (bus != null) bus.NewLeg(map, this);
            Settle(map);
        }

        /// <summary>Puts the car straight into the queue of a filling station.</summary>
        public void PlaceAt(CityMap map, Forecourt station, float metres, System.Random random)
        {
            Place(map, station.road, 1, 0f, random);
            visit = station;
            visited = metres;
            OnForecourt = true;
            served = metres > station.pump + 1f;
            Settle(map);
        }

        /// <summary>From here the car will turn off to fill up.</summary>
        public void PlanVisit(Forecourt station) => (visit, visited, fuelling, served) = (station, 0f, 0f, false);

        private void Settle(CityMap map)
        {
            rigid.isKinematic = true;
            Evaluate(map, 0f, out Vector3 p, out Vector3 t);
            rigid.position = p;
            rigid.rotation = Quaternion.LookRotation(t);
            transform.SetPositionAndRotation(p, rigid.rotation);
        }

        private TurnKind ChooseTurn(CityMap map, System.Random random)
        {
            (int ni, int nj) = CityMap.Step1(I, J, Dir);
            if (AtCamp(ni, nj)) return TurnKind.UTurn;
            if (bus != null) return bus.TurnAt(ni, nj, Dir);
            // only the outer lane goes up into the mountains: the road there has one lane each way
            bool Open(int dir) => Lane == 1 ? map.HasArm(ni, nj, dir & 3) : map.HasRoad(ni, nj, dir & 3);
            bool straight = Open(Dir), right = Open(Dir + 1), left = Open(Dir + 3);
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
            if (visit != null && !junction)
            {
                Stretch(map, i, j, dir, out float begin);
                float d = OnForecourt ? visited + ahead : s - (visit.road.T - begin);
                if (d >= 0f)
                {
                    if (d <= visit.Length)
                    {
                        position = visit.At(d, out tangent);
                        return;
                    }
                    s = visit.back - begin + d - visit.Length;
                }
            }
            if (!junction && s > straight)
            {
                s -= straight;
                (i, j) = CityMap.Step1(i, j, dir);
                junction = true;
            }
            if (junction)
            {
                bool camp = AtCamp(i, j);
                float length = camp ? JunctionPaths.CampLength : JunctionPaths.Length(lane, Turn);
                if (s <= length)
                {
                    Vector2 p, t;
                    if (camp)
                    {
                        JunctionPaths.EvaluateCamp(s, out p, out t);
                        Vector3 top = map.SpurAt(map.SpurLength, out Vector3 up);
                        up = new Vector3(up.x, 0f, up.z).normalized;
                        Vector3 across = Vector3.Cross(Vector3.up, up);
                        position = top + across * p.x + up * p.y;
                        tangent = across * t.x + up * t.y;
                        return;
                    }
                    JunctionPaths.Evaluate(lane, Turn, s, out p, out t);
                    position = map.Node(i, j) + CityMap.RightOf(dir) * p.x + CityMap.Direction(dir) * p.y;
                    tangent = CityMap.RightOf(dir) * t.x + CityMap.Direction(dir) * t.y;
                    return;
                }
                s -= length;
                dir = (dir + (int)Turn) & 3;
            }
            float length1 = Stretch(map, i, j, dir, out float from), offset = JunctionPaths.LaneOffset(lane);
            var at = new RoadPoint(i, j, dir, from + s);
            // the two city lanes become one on the mountain road
            if (map.OnSpur(at)) offset = Mathf.Lerp(offset, JunctionPaths.SpurLane, Mathf.Clamp01((dir == 1 ? s : length1 - s) / 45f));
            // on the way from one lane to the other
            float slope = 0f;
            if (shift != 0f && !InJunction && i == I && j == J && dir == Dir)
            {
                float t = Mathf.Clamp01((s - shiftFrom) / shiftLength);
                offset += shift * (1f - t * t * (3f - 2f * t));
                slope = -shift * 6f * t * (1f - t) / shiftLength;
            }
            position = map.Lane(at, offset, out tangent);
            if (slope != 0f) tangent = (tangent + CityMap.RightOf(dir) * slope).normalized;
        }

        /// <summary>Somebody behind has flashed this car: it gets out of the way at the next corner.</summary>
        public bool Yielding { get; private set; }

        /// <summary>
        /// Turns off to the left if there is a street, otherwise to the right, and signals at once. Where the next corner has no
        /// side street the car moves over to the other lane and turns off at the first one that has.
        /// </summary>
        public bool GiveWay(CityMap map, TrafficManager manager)
        {
            if (Yielding) return true;
            if (Crashed || InJunction || OnForecourt || InMountains || bus != null) return false;
            visit = null;
            Yielding = true;
            holdTime = 0f;
            cruise = Mathf.Max(cruise, 14f);
            TurnOff(map, manager);
            if (Turn == TurnKind.Straight && Lane == 0) ChangeLane(1, manager);
            return true;
        }

        private void TurnOff(CityMap map, TrafficManager manager)
        {
            (int ni, int nj) = CityMap.Step1(I, J, Dir);
            bool left = map.HasRoad(ni, nj, (Dir + 3) & 3), right = map.HasRoad(ni, nj, (Dir + 1) & 3);
            if (!left && !right) return;
            Turn = left ? TurnKind.Left : TurnKind.Right;
            ChangeLane(left ? 0 : 1, manager);   // left turns belong to the inner lane
        }

        /// <summary>Changes over if there is room beside the car and before the corner; otherwise it turns from where it is.</summary>
        private void ChangeLane(int wish, TrafficManager manager)
        {
            if (wish == Lane || ToEnd < 20f || shift != 0f || !manager.LaneFree(this, wish)) return;
            (shift, shiftFrom, shiftLength) = (JunctionPaths.LaneOffset(Lane) - JunctionPaths.LaneOffset(wish), S, Mathf.Min(26f, ToEnd - 3f));
            Lane = wish;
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

            float limit = bus != null ? Mathf.Min(cruise, 11.5f) : cruise;
            if (InMountains) limit = Mathf.Min(limit, BendSpeed(map));
            if (visit != null && !InJunction)
            {
                Stretch(map, I, J, Dir, out float begin);
                float ahead = OnForecourt ? 0f : Mathf.Max(0f, visit.road.T - begin - S);
                limit = Mathf.Min(limit, Mathf.Sqrt(3.4f * 3.4f + 2f * 1.9f * ahead));
            }
            if (Turn != TurnKind.Straight && !OnForecourt)
            {
                float turnSpeed = Turn == TurnKind.Right ? 4.6f : 6.2f;
                float left = InJunction ? 0f : straight - S;
                limit = Mathf.Min(limit, Mathf.Sqrt(turnSpeed * turnSpeed + 2f * 1.9f * left));
            }
            float gap = Gap, lead = LeadSpeed;
            void StopWithin(float metres)
            {
                if (metres < gap) (gap, lead) = (Mathf.Max(metres, 0.05f) + MinGap - 0.4f, 0f);
            }
            if (OnForecourt)
            {
                float toPump = visit.pump - visited, toStreet = visit.Length - 6.5f - halfLength - visited;
                if (!served && toPump > -2f)
                {
                    StopWithin(toPump);
                    if (Speed < 0.15f && toPump < 1.8f && (fuelling += dt) > 7f + halfLength * 2f) served = true;
                }
                if (toStreet is > -1.5f and < 12f && manager.StreetBusy(this)) StopWithin(toStreet);
            }
            else if (bus != null && !InJunction)
            {
                float toStop = bus.ToStop(S);
                if (toStop < 60f) StopWithin(toStop);
                bus.Tick(this, toStop, dt);
            }
            if (!InJunction && !OnForecourt)
            {
                float toLine = straight - 0.6f - halfLength - S;
                if (toLine > -1.2f && manager.MustStop(this, toLine))
                {
                    if (toLine < gap) (gap, lead) = (Mathf.Max(toLine, 0.05f) + MinGap - 0.4f, 0f);
                    holdTime += dt;
                }
                else holdTime = 0f;
                // a left turn that never comes: go straight on instead
                (int ni, int nj) = CityMap.Step1(I, J, Dir);
                if (holdTime > 60f && Turn == TurnKind.Left && map.HasRoad(ni, nj, Dir)) (Turn, holdTime, Yielding) = (TurnKind.Straight, 0f, false);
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
            StuckTime = Speed < 0.1f && !Fuelling ? StuckTime + dt : 0f;
            Advance(map, manager, random, Speed * dt);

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
            bool blinkOn = Time.time % 0.8f < 0.4f, on = blinkOn && (InJunction || Yielding || ToEnd < 38f);
            if (visit != null) SetSignals(blinkOn && OnForecourt && visited > visit.Length - 14f, blinkOn && (!OnForecourt || visited < 14f));
            else if (bus != null && bus.Near) SetSignals(blinkOn && bus.Leaving, blinkOn && !bus.Leaving);
            else if (shift != 0f && S < shiftFrom + shiftLength) SetSignals(blinkOn && shift > 0f, blinkOn && shift < 0f);
            else SetSignals(on && Turn == TurnKind.Left, on && Turn == TurnKind.Right);
        }

        /// <summary>The bends of the mountain road are taken as fast as the tyres and the passengers like it.</summary>
        private float BendSpeed(CityMap map)
        {
            float limit = 14.5f;
            Evaluate(map, 0f, out _, out Vector3 a);
            for (float d = 9f; d < 40f; d += 9f)
            {
                Evaluate(map, d, out _, out Vector3 b);
                float radius = 9f / Mathf.Max(0.02f, Vector3.Angle(a, b) * Mathf.Deg2Rad);
                limit = Mathf.Min(limit, Mathf.Sqrt(2.6f * radius + 2f * 1.8f * (d - 9f)));
                a = b;
            }
            return Mathf.Max(limit, 3.5f);
        }

        private void Advance(CityMap map, TrafficManager manager, System.Random random, float metres)
        {
            if (visit != null && !InJunction)
            {
                Stretch(map, I, J, Dir, out float begin);
                if (OnForecourt)
                {
                    visited += metres;
                    if (visited < visit.Length) return;
                    S = visit.back - begin + visited - visit.Length;
                    visit = null;
                    OnForecourt = false;
                    return;
                }
                S += metres;
                if (S < visit.road.T - begin) return;
                visited = S - (visit.road.T - begin);
                S = visit.road.T - begin;
                OnForecourt = true;
                return;
            }
            S += metres;
            if (S < LegLength) return;
            NextLeg(map, manager, random);
            if (InJunction) return;
            if (bus != null) bus.NewLeg(map, this);
            else if (Lane == 1 && !Yielding && manager.StationFor(this) is { } station) PlanVisit(station);
        }

        private void NextLeg(CityMap map, TrafficManager manager, System.Random random)
        {
            S -= LegLength;
            if (!InJunction)
            {
                (I, J) = CityMap.Step1(I, J, Dir);
                InJunction = true;
                InMountains = AtCamp(I, J);
                return;
            }
            Dir = (Dir + (int)Turn) & 3;
            InJunction = false;
            shift = 0f;
            Enter(map);
            if (Turn != TurnKind.Straight || InMountains) Yielding = false;
            Turn = ChooseTurn(map, random);
            if (Yielding) TurnOff(map, manager);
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
            Material[] set = lenses.sharedMaterials;
            set[tailSlot] = on ? tailOn : tailOff;
            lenses.sharedMaterials = set;
            glare.sharedMaterials = on ? litGlare : darkGlare;
        }

        private void SetSignals(bool left, bool right)
        {
            if (leftSignal.activeSelf != left) leftSignal.SetActive(left);
            if (rightSignal.activeSelf != right) rightSignal.SetActive(right);
        }

        /// <summary>
        /// Two cars of real weight meet. Until now this one was on rails, so the physics engine stopped the player as if
        /// at a wall: give the player the speed from before the hit back and share the blow by mass and by where it landed.
        /// </summary>
        private void Crash(VehicleController player, ContactPoint contact)
        {
            const float bounce = 0.12f;
            Rigidbody other = player.Body;
            Vector3 n = Vector3.ProjectOnPlane(contact.normal, Vector3.up).normalized;   // from the player's car into this one
            if (n == Vector3.zero) return;
            if (Vector3.Dot(n, rigid.worldCenterOfMass - other.worldCenterOfMass) < 0f) n = -n;
            float closing = Vector3.Dot(player.VelocityBefore - rigid.linearVelocity, n);
            if (closing <= 0f) return;
            other.linearVelocity = player.VelocityBefore;
            other.angularVelocity = player.SpinBefore;
            float blow = (1f + bounce) * closing / (1f / rigid.mass + 1f / other.mass);
            Vector3 At(Rigidbody b) => new(contact.point.x, Mathf.Lerp(b.worldCenterOfMass.y, contact.point.y, 0.2f), contact.point.z);
            rigid.AddForceAtPosition(n * blow, At(rigid), ForceMode.Impulse);
            other.AddForceAtPosition(-n * blow, At(other), ForceMode.Impulse);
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
            float hit = collision.relativeVelocity.magnitude;
            // a car thrown about by a crash also breaks on walls and posts
            if (Crashed && wreck != null) wreck.Hit(collision, hit, rigid.linearVelocity);
            if (Crashed || collision.rigidbody == null || hit < 1.5f) return;
            Crashed = true;
            CrashTime = 0f;
            rigid.isKinematic = false;
            rigid.linearVelocity = transform.forward * Speed;
            var player = collision.rigidbody.GetComponent<VehicleController>();
            if (player != null) Crash(player, collision.GetContact(0));
            else rigid.AddForceAtPosition(-collision.relativeVelocity * 0.35f, collision.GetContact(0).point, ForceMode.VelocityChange);
            rigid.linearVelocity = Vector3.ClampMagnitude(rigid.linearVelocity, 22f);
            Speed = 0f;
            SetTail(true);
            if (wreck != null) wreck.Hit(collision, hit, rigid.linearVelocity);
        }
    }
}
