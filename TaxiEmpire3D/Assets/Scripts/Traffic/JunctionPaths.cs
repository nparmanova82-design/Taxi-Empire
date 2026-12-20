using TaxiEmpire.City;
using UnityEngine;

namespace TaxiEmpire.Traffic
{
    /// <summary>Curves through a junction for each lane and turn, sampled once. Local frame: x right, y ahead, junction centre at 0.</summary>
    public static class JunctionPaths
    {
        public const float InnerLane = 1.6f, OuterLane = 4.35f;
        private const int Samples = 24;

        private sealed class Curve
        {
            public readonly Vector2[] Points = new Vector2[Samples + 1];
            public readonly float[] Distance = new float[Samples + 1];
        }

        private static readonly Curve[,] Table = Build();

        public static float LaneOffset(int lane) => lane == 0 ? InnerLane : OuterLane;

        public static float Length(int lane, TurnKind turn) => Table[lane, (int)turn].Distance[Samples];

        public static void Evaluate(int lane, TurnKind turn, float s, out Vector2 position, out Vector2 tangent)
        {
            Curve c = Table[lane, (int)turn];
            int k = 1;
            while (k < Samples && c.Distance[k] < s) k++;
            float span = Mathf.Max(1e-4f, c.Distance[k] - c.Distance[k - 1]);
            position = Vector2.LerpUnclamped(c.Points[k - 1], c.Points[k], (s - c.Distance[k - 1]) / span);
            tangent = (c.Points[k] - c.Points[k - 1]) / span;
        }

        private static Curve[,] Build()
        {
            var table = new Curve[2, 4];
            for (int lane = 0; lane < 2; lane++)
            {
                float x = LaneOffset(lane);
                var start = new Vector2(x, -CityMap.JunctionHalf);
                table[lane, (int)TurnKind.Straight] = Sample(start, new Vector2(x, -3f), new Vector2(x, 3f), new Vector2(x, 10f));
                // swing slightly wide so the rear wheels clear the kerb
                float wide = lane == 1 ? 0.95f : 0f;
                table[lane, (int)TurnKind.Right] = Sample(start, new Vector2(x - wide, -4.5f), new Vector2(4.5f, -x + wide), new Vector2(10f, -x));
                float reach = lane == 0 ? 7f : 10f;
                table[lane, (int)TurnKind.Left] = Sample(start, new Vector2(x, -10f + reach), new Vector2(-10f + reach, x), new Vector2(-10f, x));
                table[lane, (int)TurnKind.UTurn] = table[lane, (int)TurnKind.Left];
            }
            return table;
        }

        private static Curve Sample(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            var curve = new Curve();
            for (int k = 0; k <= Samples; k++)
            {
                float t = k / (float)Samples, u = 1f - t;
                curve.Points[k] = u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
                if (k > 0) curve.Distance[k] = curve.Distance[k - 1] + Vector2.Distance(curve.Points[k - 1], curve.Points[k]);
            }
            return curve;
        }
    }
}
