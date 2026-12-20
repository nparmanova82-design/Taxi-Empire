using System.Collections.Generic;
using UnityEngine;

namespace TaxiEmpire.City
{
    public enum TurnKind { Straight = 0, Right = 1, UTurn = 2, Left = 3 }

    /// <summary>A drivable way along the right-hand lanes, with its turns.</summary>
    public sealed class Route
    {
        public readonly List<Vector3> Points = new();
        public readonly List<(float distance, TurnKind kind)> Turns = new();
        public float Length;
        public int Version;

        public void Clear()
        {
            Points.Clear();
            Turns.Clear();
            Length = 0f;
            Version++;
        }

        /// <summary>Drops the part already driven. False when the car has left the route and needs a new one.</summary>
        public bool Advance(Vector3 position, float tolerance)
        {
            position.y = 0f;
            int best = -1;
            float bestDistance = tolerance, driven = 0f, along = 0f;
            for (int k = 0; k + 1 < Points.Count && k < 20; k++)
            {
                Vector3 step = Points[k + 1] - Points[k];
                float length = step.magnitude;
                if (length > 0.01f)
                {
                    float t = Mathf.Clamp01(Vector3.Dot(position - Points[k], step) / (length * length));
                    float distance = Vector3.Distance(position, Points[k] + step * t);
                    if (distance < bestDistance) (best, bestDistance, driven) = (k, distance, along + length * t);
                }
                along += length;
            }
            if (best < 0) return false;

            Points.RemoveRange(0, best + 1);
            Points.Insert(0, position);
            for (int k = Turns.Count - 1; k >= 0; k--)
            {
                // a turn stays on the display until the car is out of the bend
                Turns[k] = (Turns[k].distance - driven, Turns[k].kind);
                if (Turns[k].distance < -11f) Turns.RemoveAt(k);
            }
            Length = 0f;
            for (int k = 1; k < Points.Count; k++) Length += Vector3.Distance(Points[k - 1], Points[k]);
            Version++;
            return true;
        }

        internal void Add(Vector3 p)
        {
            if (Points.Count > 0) Length += Vector3.Distance(Points[^1], p);
            Points.Add(p);
        }
    }

    /// <summary>Shortest way on the street grid (Dijkstra over "arrived at junction in direction"), counting the cost of turns.</summary>
    public static class RoutePlanner
    {
        private const float LaneOffset = 3f;
        private const float Corner = 9f;

        private static float[] cost = System.Array.Empty<float>();
        private static int[] previous = System.Array.Empty<int>();
        private static bool[] done = System.Array.Empty<bool>();
        private static readonly List<int> Path = new();

        public static float TurnCost(int dirIn, int dirOut) => ((dirOut - dirIn) & 3) switch
        {
            0 => 0f, 1 => 8f, 3 => 22f, _ => 170f,
        };

        /// <summary>Driving distance between two road points, metres.</summary>
        public static float Distance(CityMap map, in RoadPoint from, in RoadPoint to) =>
            Search(map, from, to, out float length) ? length : 0f;

        public static bool Find(CityMap map, Vector3 position, Vector3 heading, in RoadPoint to, Route route)
        {
            route.Clear();
            RoadPoint from = map.Project(position, heading);
            route.Add(new Vector3(position.x, 0f, position.z));
            Vector3 target = map.Position(to);

            if (SameStretch(from, to))
            {
                Vector3 lane = map.Position(from, LaneOffset);
                if (to.T - from.T > 12f) route.Add(lane + CityMap.Direction(from.Dir) * 8f);
                route.Add(target);
                return true;
            }
            if (!Search(map, from, to, out _)) return false;

            // Path holds the states from the first junction to the one before the destination street.
            for (int k = 0; k < Path.Count; k++)
            {
                Decode(map, Path[k], out int i, out int j, out int dirIn);
                int dirOut = k + 1 < Path.Count ? Path[k + 1] & 3 : to.Dir;
                var kind = (TurnKind)((dirOut - dirIn) & 3);
                Vector3 node = map.Node(i, j);
                Vector3 entry = node - CityMap.Direction(dirIn) * Corner + CityMap.RightOf(dirIn) * LaneOffset;
                Vector3 exit = node + CityMap.Direction(dirOut) * Corner + CityMap.RightOf(dirOut) * LaneOffset;
                // skip the entry point if the car is already past it
                if (k > 0 || Vector3.Dot(entry - position, CityMap.Direction(dirIn)) > 2f) route.Add(entry);
                if (kind != TurnKind.Straight)
                {
                    route.Turns.Add((route.Length, kind));
                    Vector3 control = kind == TurnKind.UTurn
                        ? node + CityMap.Direction(dirIn) * 4f
                        : node + CityMap.RightOf(dirIn) * LaneOffset + CityMap.RightOf(dirOut) * LaneOffset;
                    for (int s = 1; s < 6; s++)
                    {
                        float t = s / 6f;
                        route.Add(Vector3.Lerp(Vector3.Lerp(entry, control, t), Vector3.Lerp(control, exit, t), t));
                    }
                }
                route.Add(exit);
            }
            if (to.T > Corner + 8f) route.Add(target - CityMap.Direction(to.Dir) * 7f - CityMap.RightOf(to.Dir) * 1.6f);
            route.Add(target);
            return true;
        }

        private static bool SameStretch(in RoadPoint from, in RoadPoint to) =>
            from.I == to.I && from.J == to.J && from.Dir == to.Dir && from.T < to.T + 4f;

        private static void Decode(CityMap map, int state, out int i, out int j, out int dir)
        {
            dir = state & 3;
            i = (state >> 2) % map.nodes;
            j = (state >> 2) / map.nodes;
        }

        private static bool Search(CityMap map, in RoadPoint from, in RoadPoint to, out float length)
        {
            length = Mathf.Max(0f, to.T - from.T);
            Path.Clear();
            if (SameStretch(from, to)) return true;

            int count = map.nodes * map.nodes * 4;
            if (cost.Length != count) (cost, previous, done) = (new float[count], new int[count], new bool[count]);
            for (int k = 0; k < count; k++) (cost[k], previous[k], done[k]) = (float.MaxValue, -1, false);

            (int ni, int nj) = CityMap.Step1(from.I, from.J, from.Dir);
            cost[State(map, ni, nj, from.Dir)] = CityMap.Step - from.T;
            // turning round on the spot is possible, but rarely worth it
            int back = State(map, from.I, from.J, from.Dir + 2);
            cost[back] = from.T + 150f;

            while (true)
            {
                int best = -1;
                float bestCost = float.MaxValue;
                for (int k = 0; k < count; k++)
                    if (!done[k] && cost[k] < bestCost) (best, bestCost) = (k, cost[k]);
                if (best < 0) return false;
                done[best] = true;
                Decode(map, best, out int i, out int j, out int dir);
                for (int d = 0; d < 4; d++)
                {
                    if (!map.HasRoad(i, j, d)) continue;
                    (int a, int b) = CityMap.Step1(i, j, d);
                    int next = State(map, a, b, d);
                    float c = bestCost + CityMap.Step + TurnCost(dir, d);
                    if (c < cost[next]) (cost[next], previous[next]) = (c, best);
                }
                if (AllDoneAt(map, to)) break;
            }

            int goal = -1;
            float goalCost = float.MaxValue;
            for (int d = 0; d < 4; d++)
            {
                int s = State(map, to.I, to.J, d);
                if (cost[s] >= float.MaxValue) continue;
                float c = cost[s] + TurnCost(d, to.Dir);
                if (c < goalCost) (goal, goalCost) = (s, c);
            }
            if (goal < 0) return false;
            for (int s = goal; s >= 0; s = previous[s]) Path.Add(s);
            Path.Reverse();
            length = (Path.Count - 1) * CityMap.Step + to.T
                     + ((Path[0] & 3) == from.Dir && Path[0] != back ? CityMap.Step - from.T : from.T);
            return true;
        }

        private static bool AllDoneAt(CityMap map, in RoadPoint to)
        {
            for (int d = 0; d < 4; d++)
            {
                (int a, int b) = CityMap.Step1(to.I, to.J, d + 2);
                if (map.HasNode(a, b) && !done[State(map, to.I, to.J, d)]) return false;
            }
            return true;
        }

        private static int State(CityMap map, int i, int j, int dir) => ((j * map.nodes + i) << 2) | (dir & 3);
    }
}
