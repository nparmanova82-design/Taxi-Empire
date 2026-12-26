using System;
using TaxiEmpire.City;
using UnityEngine;

namespace TaxiEmpire.Traffic
{
    /// <summary>What makes a traffic car a city bus: its line, its stops and its doors. The driving itself is <see cref="NpcCar"/>.</summary>
    public sealed class Bus : MonoBehaviour
    {
        private const float OpenAt = 0.5f, CloseAt = 7f, LeaveAt = 8.4f;

        /// <summary>
        /// The lines: rectangles of streets (west, east column, south, north row) driven clockwise, so that buses only turn right.
        /// Every number is a line of the grid that carries traffic.
        /// </summary>
        public static readonly (int west, int east, int south, int north)[] Lines = { (2, 6, 2, 9), (4, 11, 4, 11), (7, 13, 0, 7), (0, 9, 6, 13) };

        public int line;
        [Tooltip("Front and rear door; they slide outwards and back")]
        public Transform[] doors = Array.Empty<Transform>();

        [Tooltip("The displays with the number and the way of the line")]
        public MeshFilter signs;

        private Mesh firstSign;
        private Vector3[] shut;
        private float stopAt = float.MaxValue, waited, open;

        /// <summary>The doors are open: people get on and off.</summary>
        public bool Boarding { get; private set; }
        /// <summary>Pulling in at a stop or standing there.</summary>
        public bool Near { get; private set; }
        public bool Leaving => waited > CloseAt;

        public Vector3 Door(int k) => transform.TransformPoint(shut[k]);

        private void Awake()
        {
            shut = Array.ConvertAll(doors, d => d.localPosition);
            if (signs != null) firstSign = signs.sharedMesh;
        }

        /// <summary>Lights up the number of the line this bus drives.</summary>
        public void ShowLine()
        {
            if (signs != null) TaxiEmpire.Vehicles.SignAtlas.ShowLine(signs, firstSign, line);
        }

        /// <summary>The way on at a junction of the line.</summary>
        public TurnKind TurnAt(int i, int j, int dir)
        {
            (int west, int east, int south, int north) = Lines[line];
            bool corner = (dir & 3) switch { 0 => j == north, 1 => i == east, 2 => j == south, _ => i == west };
            return corner ? TurnKind.Right : TurnKind.Straight;
        }

        /// <summary>Stretches of a line in driving order.</summary>
        public static System.Collections.Generic.IEnumerable<(int i, int j, int dir)> Stretches(int line)
        {
            (int west, int east, int south, int north) = Lines[line];
            for (int j = south; j < north; j++) yield return (west, j, 0);
            for (int i = west; i < east; i++) yield return (i, north, 1);
            for (int j = north; j > south; j--) yield return (east, j, 2);
            for (int i = east; i > west; i--) yield return (i, south, 3);
        }

        public void NewLeg(CityMap map, NpcCar car)
        {
            stopAt = float.MaxValue;
            waited = 0f;
            Near = Boarding = false;
            foreach (RoadPoint stop in map.busStops)
                if (stop.I == car.I && stop.J == car.J && stop.Dir == car.Dir && stop.T - CityMap.JunctionHalf > car.S + 4f) stopAt = stop.T - CityMap.JunctionHalf;
        }

        /// <summary>Metres from the middle of the bus to its place at the stop.</summary>
        public float ToStop(float s) => stopAt - s;

        public void Tick(NpcCar car, float toStop, float dt)
        {
            Near = toStop < 28f;
            if (Near && car.Speed < 0.15f && toStop < 1.8f) waited += dt;
            Boarding = waited is > OpenAt and < CloseAt;
            if (waited < LeaveAt) return;
            waited = 0f;
            stopAt = float.MaxValue;
            Near = false;
        }

        private void Update()
        {
            float wanted = Boarding ? 1f : 0f;
            if (Mathf.Approximately(open, wanted)) return;
            open = Mathf.MoveTowards(open, wanted, Time.deltaTime * 1.1f);
            // first out of the frame, then along the side
            float side = Mathf.Clamp01(open * 4f) * 0.07f, along = Mathf.Clamp01((open - 0.2f) / 0.8f) * 0.95f;
            for (int k = 0; k < doors.Length; k++) doors[k].localPosition = shut[k] + new Vector3(side, 0f, -along);
        }
    }
}
