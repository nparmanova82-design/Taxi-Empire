using System;
using TaxiEmpire.City;
using TaxiEmpire.Economy;

namespace TaxiEmpire.Taxi
{
    public enum TripState { Free, ToPickup, Boarding, ToDestination }

    /// <summary>One offer, and later the trip made from it.</summary>
    public sealed class TaxiOrder
    {
        public string Id = Guid.NewGuid().ToString("N");
        public OrderClass Class;
        public RoadPoint From, To;
        public float PickupMetres, TripMetres;
        public int Fare;
        public float ExpiresAt;
        /// <summary>Fare multiplier from city events, and the event behind the biggest part of it (null for none).</summary>
        public float Surge = 1f;
        public string SurgeKey;

        // filled in while driving
        public float PickupDeadline, ArrivalDeadline;
        public float Penalty;
        public int Violations, Crashes;
        public bool Paid;
    }

    public readonly struct TripResult
    {
        public readonly int Fare, Tip, Xp;
        public readonly float Stars;
        public readonly bool Late;

        public TripResult(int fare, int tip, int xp, float stars, bool late) => (Fare, Tip, Xp, Stars, Late) = (fare, tip, xp, stars, late);
    }
}
