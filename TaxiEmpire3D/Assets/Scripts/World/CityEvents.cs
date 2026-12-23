using System;
using System.Collections.Generic;
using TaxiEmpire.City;
using UnityEngine;

namespace TaxiEmpire.World
{
    public enum EventKind { RushHour, Night, BadWeather, Concert, Football, Sale, NewYear, Navruz }

    /// <summary>What is going on in the city: rush hours, the night tariff, bad weather, holidays and events at the stadium,
    /// the park or the mall. Each raises fares; events at a place also bring many clients from and to it.</summary>
    [DefaultExecutionOrder(-60)]
    public sealed class CityEvents : MonoBehaviour
    {
        public readonly struct Happening
        {
            public readonly EventKind Kind;
            public readonly float Multiplier;
            public readonly bool HasPlace;
            public readonly RoadPoint Place;
            public readonly float Ends;

            public Happening(EventKind kind, float multiplier, bool hasPlace = false, RoadPoint place = default, float ends = -1f)
                => (Kind, Multiplier, HasPlace, Place, Ends) = (kind, multiplier, hasPlace, place, ends);

            public string Key => "event." + Kind.ToString().ToLowerInvariant();
        }

        public const float MaxMultiplier = 2f;

        public static CityEvents Instance { get; private set; }

        /// <summary>Today's date; tests move it.</summary>
        public static Func<DateTime> Today = () => DateTime.Now.Date;

        [Tooltip("Real seconds between events at places")]
        public Vector2 pause = new(240f, 480f);
        [Tooltip("Real seconds an event at a place lasts")]
        public Vector2 length = new(240f, 360f);

        private readonly List<Happening> active = new();
        private float nextCheck, nextPlaceEvent;
        private Happening? placeEvent;
        private readonly System.Random random = new();

        public IReadOnlyList<Happening> Active => active;

        /// <summary>Raised when an event begins, for the radio and the banner.</summary>
        public event Action<Happening> Started;
        public event Action Changed;

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start() => nextPlaceEvent = Time.time + 90f;

        /// <summary>Starts an event at a place now; tests and the radio demo use it.</summary>
        public bool Begin(EventKind kind, float seconds = -1f)
        {
            PlaceKind where = kind switch { EventKind.Football => PlaceKind.Stadium, EventKind.Sale => PlaceKind.Mall, _ => PlaceKind.Stadium };
            CityMap map = CityMap.Instance;
            var spots = new List<RoadPoint>();
            foreach (Place p in map.places)
                if (p.kind == where || (kind == EventKind.Concert && p.kind == PlaceKind.Park)) spots.Add(p.point);
            if (spots.Count == 0) return false;
            if (seconds <= 0f) seconds = Mathf.Lerp(length.x, length.y, (float)random.NextDouble());
            placeEvent = new Happening(kind, kind == EventKind.Sale ? 1.4f : 1.5f, true, spots[random.Next(spots.Count)], Time.time + seconds);
            nextCheck = 0f;
            Refresh();
            return true;
        }

        /// <summary>Fare multiplier for a trip between two points.</summary>
        public float Multiplier(in RoadPoint from, in RoadPoint to, out Happening? reason)
        {
            float m = 1f;
            reason = null;
            float best = 1f;
            foreach (Happening h in active)
            {
                if (h.HasPlace && !Near(h.Place, from) && !Near(h.Place, to)) continue;
                m *= h.Multiplier;
                if (h.Multiplier > best)
                {
                    best = h.Multiplier;
                    reason = h;
                }
            }
            return Mathf.Min(m, MaxMultiplier);
        }

        /// <summary>Where the current event at a place is, to send clients there.</summary>
        public bool EventPlace(out RoadPoint place)
        {
            place = default;
            if (placeEvent == null) return false;
            place = placeEvent.Value.Place;
            return true;
        }

        private static bool Near(in RoadPoint a, in RoadPoint b) => Mathf.Abs(a.I - b.I) + Mathf.Abs(a.J - b.J) <= 1;

        private void Update()
        {
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + 1f;
            if (placeEvent != null && Time.time > placeEvent.Value.Ends)
            {
                placeEvent = null;
                nextPlaceEvent = Time.time + Mathf.Lerp(pause.x, pause.y, (float)random.NextDouble());
            }
            if (placeEvent == null && Time.time > nextPlaceEvent)
            {
                EventKind kind = random.Next(3) switch { 0 => EventKind.Concert, 1 => EventKind.Football, _ => EventKind.Sale };
                if (!Begin(kind)) nextPlaceEvent = Time.time + 600f;
            }
            Refresh();
        }

        private void Refresh()
        {
            var now = new List<Happening>();
            float hour = TimeOfDay.Instance != null ? TimeOfDay.Instance.Hour : 12f;
            if ((hour >= 7.5f && hour < 9.5f) || (hour >= 17f && hour < 19.5f)) now.Add(new Happening(EventKind.RushHour, 1.3f));
            if (hour >= 23f || hour < 5f) now.Add(new Happening(EventKind.Night, 1.25f));
            WeatherSystem weather = WeatherSystem.Instance;
            if (weather != null && weather.Kind is WeatherKind.Rain or WeatherKind.Snow) now.Add(new Happening(EventKind.BadWeather, 1.2f));
            DateTime day = Today();
            if ((day.Month == 12 && day.Day >= 20) || (day.Month == 1 && day.Day <= 7)) now.Add(new Happening(EventKind.NewYear, 1.2f));
            if (day.Month == 3 && day.Day >= 19 && day.Day <= 23) now.Add(new Happening(EventKind.Navruz, 1.2f));
            if (placeEvent != null) now.Add(placeEvent.Value);

            bool changed = now.Count != active.Count;
            for (int k = 0; !changed && k < now.Count; k++) changed = now[k].Kind != active[k].Kind;
            if (!changed) return;
            foreach (Happening h in now)
                if (active.FindIndex(a => a.Kind == h.Kind) < 0) Started?.Invoke(h);
            active.Clear();
            active.AddRange(now);
            Changed?.Invoke();
        }
    }
}
