using System;
using TaxiEmpire.City;
using TaxiEmpire.Traffic;
using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.People
{
    /// <summary>Walks from corner to corner, waits for the green man, steps back from a car and gets up after a knock.</summary>
    [RequireComponent(typeof(PersonAnimator))]
    public sealed class Pedestrian : MonoBehaviour
    {
        private const float CornerAt = 9.9f, KerbAt = 7.1f, CrossAt = 7.75f;

        private enum Mode { Walk, Wait, Cross, Down }

        private PersonAnimator person;
        private System.Random random;
        private int i, j, sx, sz;          // current junction and the corner of it
        private readonly Vector3[] path = new Vector3[4];
        private int pathLength, pathStep, crossFrom = -1, crossDir;
        private float offset, pace, timer, downTime;
        private Mode mode;
        private Vector3 position;

        /// <summary>Raised when the player's car touches someone.</summary>
        public static event Action<Pedestrian> Hit;

        public bool OnRoad => mode == Mode.Cross || (mode == Mode.Down && position.y < 0.06f);
        public Vector3 Velocity => mode is Mode.Walk or Mode.Cross ? transform.forward * person.Speed : Vector3.zero;

        private void Awake() => person = GetComponent<PersonAnimator>();

        /// <summary>Starts somewhere along a pavement: street from junction (a, b) in direction dir, t metres along.</summary>
        public void Place(CityMap map, int a, int b, int dir, int side, float t, Material outfit, System.Random source)
        {
            random = source;
            person.SetOutfit(outfit);
            offset = (float)random.NextDouble() * 0.9f;
            pace = Mathf.Lerp(1.15f, 1.65f, (float)random.NextDouble());
            transform.localScale = Vector3.one * Mathf.Lerp(0.94f, 1.05f, (float)random.NextDouble());
            Vector3 along = CityMap.Direction(dir), across = CityMap.RightOf(dir) * side;
            position = map.Node(a, b) + along * t + across * (CornerAt + offset);
            // head for the far corner of this stretch
            (i, j) = CityMap.Step1(a, b, dir);
            Vector3 corner = -along + across;
            (sx, sz) = (Sign(corner.x), Sign(corner.z));
            pathLength = 1;
            pathStep = 0;
            path[0] = Corner(map, i, j, sx, sz);
            crossFrom = -1;
            mode = Mode.Walk;
            transform.SetPositionAndRotation(Grounded(position), Quaternion.LookRotation(along));
            person.Pose = PersonPose.Walk;
            person.Speed = pace;
        }

        private static int Sign(float v) => v > 0f ? 1 : -1;

        private Vector3 Corner(CityMap map, int a, int b, int x, int z) =>
            map.Node(a, b) + new Vector3(x * (CornerAt + offset), 0f, z * (CornerAt + offset));

        public void Tick(CityMap map, VehicleController player, float dt)
        {
            if (mode == Mode.Down)
            {
                downTime -= dt;
                float lying = Mathf.Clamp01(Mathf.Min(4.2f - downTime, downTime * 0.9f) * 3f);
                Quaternion flat = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                transform.rotation = flat * Quaternion.Euler(-86f * lying, 0f, 0f);
                if (downTime > 0f) return;
                transform.rotation = flat;
                mode = position.y < 0.06f ? Mode.Cross : Mode.Walk;
                person.Pose = PersonPose.Walk;
                return;
            }

            Vector3 threat = player.transform.position - position;
            threat.y = 0f;
            Vector3 velocity = player.Body.linearVelocity;
            bool danger = mode != Mode.Wait && velocity.sqrMagnitude > 9f && threat.sqrMagnitude < 170f
                          && Vector3.Dot(velocity, -threat) > 0f
                          && Vector3.Cross(velocity.normalized, -threat).magnitude < 1.9f;

            if (mode == Mode.Wait)
            {
                timer += dt;
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(CityMap.Direction(crossDir)), 200f * dt);
                if (!TrafficSignals.Instance.CanWalk(i, j, crossDir)) return;
                mode = Mode.Cross;
                person.Pose = PersonPose.Walk;
                person.Speed = Mathf.Max(pace, 1.6f);
            }

            Vector3 goal = path[pathStep], step = goal - position;
            step.y = 0f;
            float speed = mode == Mode.Cross ? Mathf.Max(pace, 1.6f) : pace;
            if (danger)
            {
                // step out of the car's way instead of freezing
                Vector3 away = Vector3.Cross(Vector3.up, velocity.normalized);
                if (Vector3.Dot(away, -threat) < 0f) away = -away;
                position += away * (3.4f * dt);
                speed *= 0.3f;
            }
            person.Speed = danger ? 3f : speed;
            float left = step.magnitude;
            if (left > 0.05f)
            {
                Vector3 dir = step / left;
                position += dir * Mathf.Min(left, speed * dt);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 1f - Mathf.Exp(-7f * dt));
            }
            transform.position = Grounded(position);
            if (left > 0.3f) return;

            if (pathStep == crossFrom)
            {
                crossFrom = -1;
                pathStep++;
                if (map.HasSignals(i, j))
                {
                    mode = Mode.Wait;
                    timer = 0f;
                    person.Pose = PersonPose.Idle;
                }
                else mode = Mode.Cross;
                return;
            }
            if (mode == Mode.Cross) mode = Mode.Walk;
            if (++pathStep >= pathLength) Decide(map);
        }

        private Vector3 Grounded(Vector3 p)
        {
            // pavement everywhere except on the carriageway
            bool road = CityMap.Instance.OnCarriageway(p);
            position.y = Mathf.MoveTowards(position.y, road ? 0.005f : CityMap.WalkHeight, 1.5f * Time.deltaTime + (mode == Mode.Walk ? 0.2f : 0f));
            return new Vector3(p.x, position.y, p.z);
        }

        private void Decide(CityMap map)
        {
            pathStep = 0;
            pathLength = 0;
            crossFrom = -1;
            int dirX = sx > 0 ? 1 : 3, dirZ = sz > 0 ? 0 : 2;
            // where there is a zebra with lights most people use it: other corners have none
            int along = map.HasSignals(i, j) ? 2 : 3;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                int choice = random.Next(10);
                if (choice < along && map.HasWay(i, j, dirX))
                {
                    (i, sx) = (i + sx, -sx);                         // along the street to the next junction
                    path[pathLength++] = Corner(map, i, j, sx, sz);
                    return;
                }
                if (choice >= along && choice < along * 2 && map.HasWay(i, j, dirZ))
                {
                    (j, sz) = (j + sz, -sz);
                    path[pathLength++] = Corner(map, i, j, sx, sz);
                    return;
                }
                bool alongX = choice % 2 == 0;                             // cross here
                Vector3 node = map.Node(i, j);
                Vector3 before = alongX ? new Vector3(sx * KerbAt, 0f, sz * CrossAt) : new Vector3(sx * CrossAt, 0f, sz * KerbAt);
                Vector3 after = alongX ? new Vector3(-before.x, 0f, before.z) : new Vector3(before.x, 0f, -before.z);
                crossDir = alongX ? (sx > 0 ? 3 : 1) : (sz > 0 ? 2 : 0);
                bool road = map.HasArm(i, j, alongX ? dirZ : dirX);
                if (road && !map.HasSignals(i, j)) continue;          // no lights and no zebra here
                if (road)
                {
                    path[pathLength++] = node + before;
                    crossFrom = 0;
                }
                path[pathLength++] = node + after;
                if (alongX) sx = -sx;
                else sz = -sz;
                path[pathLength++] = Corner(map, i, j, sx, sz);
                return;
            }
            sx = -sx;
            path[pathLength++] = Corner(map, i, j, sx, sz);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (mode == Mode.Down || other.attachedRigidbody == null) return;
            var car = other.attachedRigidbody.GetComponent<VehicleController>();
            if (car == null || car.SpeedKmh < 6f) return;
            mode = Mode.Down;
            downTime = 4.2f;
            person.Pose = PersonPose.Fallen;
            Vector3 push = car.Body.linearVelocity.normalized;
            transform.rotation = Quaternion.LookRotation(-push);
            position += push * Mathf.Min(1.2f, car.SpeedKmh * 0.03f) + Vector3.Cross(Vector3.up, push) * 0.5f;
            Hit?.Invoke(this);
        }
    }
}
