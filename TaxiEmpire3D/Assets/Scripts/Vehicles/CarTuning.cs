using System;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    public enum TunePart { Paint, Rims, Tint, Engine, Brakes, Suspension }

    /// <summary>What is fitted to one car. 0 is always the factory state.</summary>
    [Serializable]
    public sealed class CarTune
    {
        public string id;
        public int paint, rims, tint, engine, brakes, suspension;

        public int Get(TunePart part) => part switch
        {
            TunePart.Paint => paint, TunePart.Rims => rims, TunePart.Tint => tint,
            TunePart.Engine => engine, TunePart.Brakes => brakes, _ => suspension,
        };

        public void Set(TunePart part, int value)
        {
            switch (part)
            {
                case TunePart.Paint: paint = value; break;
                case TunePart.Rims: rims = value; break;
                case TunePart.Tint: tint = value; break;
                case TunePart.Engine: engine = value; break;
                case TunePart.Brakes: brakes = value; break;
                default: suspension = value; break;
            }
        }
    }

    /// <summary>The tuning shop's menu: colours, rims, window film and three stages of engine, brakes and suspension.</summary>
    public static class CarTuning
    {
        public static readonly TunePart[] Parts = (TunePart[])Enum.GetValues(typeof(TunePart));

        /// <summary>Body colours after the factory one; the names are localised as tune.paint.N.</summary>
        public static readonly Color[] Paints =
        {
            new(1f, 0.76f, 0.08f), new(0.94f, 0.94f, 0.92f), new(0.035f, 0.035f, 0.04f), new(0.62f, 0.64f, 0.66f),
            new(0.62f, 0.05f, 0.05f), new(0.06f, 0.18f, 0.55f), new(0.05f, 0.32f, 0.16f), new(0.95f, 0.40f, 0.05f),
            new(0.32f, 0.08f, 0.40f), new(0.25f, 0.55f, 0.85f),
        };

        /// <summary>Rim finishes after the factory silver: black, gold, bronze, chrome, red.</summary>
        public static readonly Color[] Rims =
        {
            new(0.05f, 0.05f, 0.055f), new(0.83f, 0.64f, 0.22f), new(0.45f, 0.29f, 0.16f), new(0.95f, 0.95f, 0.97f), new(0.70f, 0.06f, 0.06f),
        };

        /// <summary>How dark the side and rear windows get: factory, 35 % and 70 % film.</summary>
        public static readonly float[] Tints = { 0f, 0.45f, 0.8f };

        public const int Stages = 3;

        public static int Options(TunePart part) => part switch
        {
            TunePart.Paint => Paints.Length + 1, TunePart.Rims => Rims.Length + 1, TunePart.Tint => Tints.Length, _ => Stages + 1,
        };

        /// <summary>Parts are bought stage by stage and stay; looks can be changed any time.</summary>
        public static bool IsUpgrade(TunePart part) => part is TunePart.Engine or TunePart.Brakes or TunePart.Suspension;

        /// <summary>Price of fitting option <paramref name="value"/>; going back to the factory look is free.</summary>
        public static int Price(VehicleDefinition car, TunePart part, int value)
        {
            if (value <= 0) return 0;
            float basis = 150f + (car != null ? car.price : 1000) * 0.04f;
            float cost = part switch
            {
                TunePart.Paint => basis * 0.7f,
                TunePart.Rims => basis * 0.5f,
                TunePart.Tint => basis * 0.18f * value,
                TunePart.Engine => basis * 0.9f * value,
                TunePart.Brakes => basis * 0.5f * value,
                _ => basis * 0.45f * value,
            };
            return Mathf.Max(50, Mathf.RoundToInt(cost / 10f) * 10);
        }

        public static float Power(CarTune t) => 1f + 0.08f * (t?.engine ?? 0);
        public static float TopSpeed(CarTune t) => 1f + 0.03f * (t?.engine ?? 0);
        public static float Brakes(CarTune t) => 1f + 0.08f * (t?.brakes ?? 0);
        public static float Grip(CarTune t) => 1f + 0.04f * (t?.suspension ?? 0);
        /// <summary>How much lower the body sits, metres.</summary>
        public static float Lowering(CarTune t) => 0.016f * (t?.suspension ?? 0);
    }
}
