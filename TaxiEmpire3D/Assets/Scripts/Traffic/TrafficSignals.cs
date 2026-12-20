using System;
using System.Collections.Generic;
using TaxiEmpire.City;
using UnityEngine;

namespace TaxiEmpire.Traffic
{
    public enum SignalLight { Red, RedAmber, Green, Amber }

    /// <summary>Every traffic light in the city: two phases per junction, shifted between neighbours, with walkers' lights.</summary>
    [DefaultExecutionOrder(-80)]
    public sealed class TrafficSignals : MonoBehaviour
    {
        private const float Green = 16f, Amber = 3f, Clear = 2f;
        private const float Half = Green + Amber + Clear;
        private const float Cycle = Half * 2f;

        [Serializable]
        public sealed class Junction
        {
            public int i, j;
            public Renderer[] alongZ = Array.Empty<Renderer>();
            public Renderer[] alongX = Array.Empty<Renderer>();
            [NonSerialized] public int shownZ, shownX;
        }

        public static TrafficSignals Instance { get; private set; }

        public List<Junction> junctions = new();
        public Material offMaterial;

        // [vehicle light, walkers may go]
        private readonly Material[,][] looks = new Material[4, 2][];

        /// <summary>The light seen by a driver heading in <paramref name="dir"/> towards junction (i, j).</summary>
        public SignalLight Get(int i, int j, int dir)
        {
            float t = Phase(i, j, dir);
            if (t < Green) return SignalLight.Green;
            if (t < Green + Amber) return SignalLight.Amber;
            return t > Cycle - 1.5f ? SignalLight.RedAmber : SignalLight.Red;
        }

        /// <summary>Seconds this direction has been red; 0 while it is not.</summary>
        public float RedFor(int i, int j, int dir) => Mathf.Max(0f, Phase(i, j, dir) - Green - Amber);

        /// <summary>May someone start walking in <paramref name="dir"/> (parallel to traffic heading that way)?</summary>
        public bool CanWalk(int i, int j, int dir) => Phase(i, j, dir) is > 0.5f and < Green - 5f;

        private bool WalkShown(int i, int j, int dir) => Phase(i, j, dir) < Green - 4f;

        private static float Phase(int i, int j, int dir)
        {
            float t = Time.time + ((i + 2 * j) & 3) * Cycle * 0.25f + ((dir & 1) == 0 ? 0f : Half);
            return Mathf.Repeat(t, Cycle);
        }

        private void Awake()
        {
            Instance = this;
            Renderer sample = null;
            foreach (Junction junction in junctions)
            {
                junction.shownZ = junction.shownX = -1;
                if (sample == null && junction.alongZ.Length > 0) sample = junction.alongZ[0];
            }
            if (sample == null) return;
            Material[] source = sample.sharedMaterials;
            for (int light = 0; light < 4; light++)
            for (int walk = 0; walk < 2; walk++)
            {
                var set = (Material[])source.Clone();
                for (int k = 0; k < set.Length; k++)
                {
                    var now = (SignalLight)light;
                    bool lit = set[k].name switch
                    {
                        "LightRed" => now is SignalLight.Red or SignalLight.RedAmber,
                        "LightAmber" => now is SignalLight.Amber or SignalLight.RedAmber,
                        "LightGreen" => now == SignalLight.Green,
                        "WalkRed" => walk == 0,
                        "WalkGreen" => walk == 1,
                        _ => true,
                    };
                    if (!lit) set[k] = offMaterial;
                }
                looks[light, walk] = set;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            foreach (Junction junction in junctions)
            {
                Show(junction, junction.alongZ, 0, ref junction.shownZ);
                Show(junction, junction.alongX, 1, ref junction.shownX);
            }
        }

        private void Show(Junction at, Renderer[] lamps, int dir, ref int shown)
        {
            // Walkers on the crossing in front of these cars go when the other direction has green.
            int walk = WalkShown(at.i, at.j, dir + 1) ? 1 : 0;
            int look = (int)Get(at.i, at.j, dir) * 2 + walk;
            if (look == shown) return;
            shown = look;
            foreach (Renderer lamp in lamps) lamp.sharedMaterials = looks[look / 2, walk];
        }
    }
}
