using System;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>Six parts for each page of the tuning menu: the body, wheels with light and cabin, the mechanics.</summary>
    public enum TunePart
    {
        Paint, Roof, Spoiler, BodyKit, Exhaust, Neon,
        Rims, Tint, Lights, Seats, Wheel, Horn,
        Engine, Turbo, Gearbox, Brakes, Tyres, Suspension,
    }

    /// <summary>What is fitted to one car. 0 is always the factory state.</summary>
    [Serializable]
    public sealed class CarTune
    {
        public string id;
        public int paint, roof, spoiler, bodyKit, exhaust, neon, rims, tint, lights, seats, wheel, horn;
        public int engine, turbo, gearbox, brakes, tyres, suspension;

        private ref int Slot(TunePart part)
        {
            switch (part)
            {
                case TunePart.Paint: return ref paint;
                case TunePart.Roof: return ref roof;
                case TunePart.Spoiler: return ref spoiler;
                case TunePart.BodyKit: return ref bodyKit;
                case TunePart.Exhaust: return ref exhaust;
                case TunePart.Neon: return ref neon;
                case TunePart.Rims: return ref rims;
                case TunePart.Tint: return ref tint;
                case TunePart.Lights: return ref lights;
                case TunePart.Seats: return ref seats;
                case TunePart.Wheel: return ref wheel;
                case TunePart.Horn: return ref horn;
                case TunePart.Engine: return ref engine;
                case TunePart.Turbo: return ref turbo;
                case TunePart.Gearbox: return ref gearbox;
                case TunePart.Brakes: return ref brakes;
                case TunePart.Tyres: return ref tyres;
                default: return ref suspension;
            }
        }

        public int Get(TunePart part) => Slot(part);
        public void Set(TunePart part, int value) => Slot(part) = value;

        public CarTune Copy() => (CarTune)MemberwiseClone();
    }

    /// <summary>The menu of the tuning centre: looks that can be changed any time, and stages of the mechanics.</summary>
    public static class CarTuning
    {
        public const int PerPage = 6, Stages = 3;
        public static readonly TunePart[] Parts = (TunePart[])Enum.GetValues(typeof(TunePart));

        /// <summary>Body colours after the factory one; the names are localised as tune.paint.N.</summary>
        public static readonly Color[] Paints =
        {
            new(1f, 0.76f, 0.08f), new(0.94f, 0.94f, 0.92f), new(0.035f, 0.035f, 0.04f), new(0.62f, 0.64f, 0.66f),
            new(0.62f, 0.05f, 0.05f), new(0.06f, 0.18f, 0.55f), new(0.05f, 0.32f, 0.16f), new(0.95f, 0.40f, 0.05f),
            new(0.32f, 0.08f, 0.40f), new(0.25f, 0.55f, 0.85f),
        };

        /// <summary>The roof in its own colour: black, white, red.</summary>
        public static readonly Color[] Roofs = { new(0.03f, 0.03f, 0.035f), new(0.94f, 0.94f, 0.92f), new(0.60f, 0.05f, 0.05f) };

        /// <summary>Rim finishes after the factory silver: black, gold, bronze, chrome, red.</summary>
        public static readonly Color[] Rims =
        {
            new(0.05f, 0.05f, 0.055f), new(0.83f, 0.64f, 0.22f), new(0.45f, 0.29f, 0.16f), new(0.95f, 0.95f, 0.97f), new(0.70f, 0.06f, 0.06f),
        };

        /// <summary>Light under the car: blue, red, green, violet, white.</summary>
        public static readonly Color[] Neons = { new(0.10f, 0.35f, 1f), new(1f, 0.06f, 0.05f), new(0.10f, 1f, 0.25f), new(0.65f, 0.12f, 1f), new(0.9f, 0.95f, 1f) };

        /// <summary>Headlamp bulbs: warm yellow, white xenon, ice blue, violet.</summary>
        public static readonly Color[] Lamps = { new(1f, 0.72f, 0.28f), new(0.90f, 0.95f, 1f), new(0.45f, 0.68f, 1f), new(0.72f, 0.45f, 1f) };

        /// <summary>Seat covers: black, cream, red, brown, blue.</summary>
        public static readonly Color[] Seats = { new(0.045f, 0.045f, 0.05f), new(0.80f, 0.72f, 0.58f), new(0.50f, 0.04f, 0.04f), new(0.30f, 0.15f, 0.07f), new(0.06f, 0.14f, 0.40f) };

        /// <summary>Steering wheel covers: red, cream, brown, blue.</summary>
        public static readonly Color[] Wheels = { new(0.55f, 0.04f, 0.04f), new(0.80f, 0.72f, 0.58f), new(0.32f, 0.16f, 0.07f), new(0.06f, 0.16f, 0.45f) };

        /// <summary>How dark the side and rear windows get: factory, 35 % and 70 % film.</summary>
        public static readonly float[] Tints = { 0f, 0.45f, 0.8f };

        public static int Options(TunePart part) => part switch
        {
            TunePart.Paint => Paints.Length + 1, TunePart.Roof => Roofs.Length + 1, TunePart.Rims => Rims.Length + 1, TunePart.Tint => Tints.Length,
            TunePart.Spoiler => 4, TunePart.BodyKit => 3, TunePart.Exhaust => 4, TunePart.Neon => Neons.Length + 1,
            TunePart.Lights => Lamps.Length + 1, TunePart.Seats => Seats.Length + 1, TunePart.Wheel => Wheels.Length + 1, TunePart.Horn => 4,
            _ => Stages + 1,
        };

        /// <summary>Parts are bought stage by stage and stay; looks can be changed any time.</summary>
        public static bool IsUpgrade(TunePart part) => part >= TunePart.Engine;

        /// <summary>The colour an option puts on the car, if it is about colour at all.</summary>
        public static Color? Colour(TunePart part, int value)
        {
            Color[] set = part switch
            {
                TunePart.Paint => Paints, TunePart.Roof => Roofs, TunePart.Rims => Rims, TunePart.Neon => Neons, TunePart.Lights => Lamps,
                TunePart.Seats => Seats, TunePart.Wheel => Wheels, _ => null,
            };
            return set != null && value > 0 && value <= set.Length ? set[value - 1] : (Color?)null;
        }

        /// <summary>Price of fitting option <paramref name="value"/>; going back to the factory look is free.</summary>
        public static int Price(VehicleDefinition car, TunePart part, int value)
        {
            if (value <= 0) return 0;
            float basis = 150f + (car != null ? car.price : 1000) * 0.04f;
            float cost = part switch
            {
                TunePart.Paint => basis * 0.7f,
                TunePart.Roof => basis * 0.25f,
                TunePart.Spoiler => basis * (0.2f + 0.2f * value),
                TunePart.BodyKit => basis * (0.3f + 0.4f * value),
                TunePart.Exhaust => basis * (0.15f + 0.15f * value),
                TunePart.Neon => basis * 0.4f,
                TunePart.Rims => basis * 0.5f,
                TunePart.Tint => basis * 0.18f * value,
                TunePart.Lights => basis * 0.3f,
                TunePart.Seats => basis * 0.45f,
                TunePart.Wheel => basis * 0.15f,
                TunePart.Horn => basis * 0.1f * value,
                TunePart.Engine => basis * 0.9f * value,
                TunePart.Turbo => basis * 0.8f * value,
                TunePart.Gearbox => basis * 0.55f * value,
                TunePart.Brakes => basis * 0.5f * value,
                TunePart.Tyres => basis * 0.35f * value,
                _ => basis * 0.45f * value,
            };
            return Mathf.Max(50, Mathf.RoundToInt(cost / 10f) * 10);
        }

        public static float Power(CarTune t) => t == null ? 1f : 1f + 0.08f * t.engine + 0.06f * t.turbo + 0.03f * t.gearbox;
        public static float TopSpeed(CarTune t) => t == null ? 1f : 1f + 0.03f * t.engine + 0.02f * t.turbo + 0.02f * t.gearbox;
        public static float Brakes(CarTune t) => 1f + 0.08f * (t?.brakes ?? 0);
        public static float Grip(CarTune t) => t == null ? 1f : 1f + 0.04f * t.suspension + 0.05f * t.tyres;
        /// <summary>Springs and dampers against the factory ones.</summary>
        public static float Stiffness(CarTune t) => 1f + 0.16f * (t?.suspension ?? 0);
        /// <summary>How much lower the body sits, metres.</summary>
        public static float Lowering(CarTune t) => 0.016f * (t?.suspension ?? 0);
    }
}
