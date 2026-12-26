using System;
using System.Collections.Generic;
using TaxiEmpire.City;
using TaxiEmpire.Economy;
using TaxiEmpire.People;
using TaxiEmpire.SaveSystem;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;

namespace TaxiEmpire.Taxi
{
    /// <summary>The game server in the shared city: it owns the offers, decides who got the client and pays.</summary>
    public interface IOrderServer
    {
        void Pickup(string id);
        void Deliver(string id, float stars);
        void Cancel(string id);
    }

    /// <summary>Offers, the running trip and its payment. A trip is paid exactly once, whatever happens.</summary>
    public sealed class TaxiOrderManager : MonoBehaviour
    {
        private const float StopRadius = 11f, StoppedKmh = 2.5f;

        public static TaxiOrderManager Instance { get; private set; }

        public VehicleController vehicle;
        public GameObject[] passengerPrefabs = Array.Empty<GameObject>();
        public int offerCount = 4;

        private readonly List<TaxiOrder> offers = new();
        private readonly List<string> paid = new();
        private readonly System.Random random = new();
        private Passenger[] passengers;
        private Passenger passenger;
        private float nextOffer, stillTime, harshUntil, lastSpeed;
        private IOrderServer server;
        private bool claimed;
        private float claimAt;
        private readonly Dictionary<string, (float stars, bool late)> awaiting = new();

        public IReadOnlyList<TaxiOrder> Offers => offers;
        public TaxiOrder Current { get; private set; }
        public TripState State { get; private set; } = TripState.Free;
        /// <summary>True in the shared city, where other drivers race for the same clients.</summary>
        public bool Shared => server != null;
        public int CarRank => vehicle.Definition.Rank;

        public bool CanTake(TaxiOrder order) => order != null && EconomyManager.Instance.config.Find(order.Class).minRank <= CarRank;

        public event Action OffersChanged;
        public event Action StateChanged;
        public event Action<TripResult> Completed;
        /// <summary>Localization key of a message for the driver.</summary>
        public event Action<string> Notice;

        public void Tell(string key) => Notice?.Invoke(key);

        /// <summary>Seconds left for the current leg; negative when late.</summary>
        public float TimeLeft => State switch
        {
            TripState.ToPickup or TripState.Boarding => Current.PickupDeadline - Time.time,
            TripState.ToDestination => Current.ArrivalDeadline - Time.time,
            _ => 0f,
        };

        // ------------------------------------------------------------ player actions
        public bool Accept(TaxiOrder order)
        {
            if (State != TripState.Free || !CanTake(order) || !offers.Remove(order)) return false;
            Current = order;
            claimed = false;
            float pickup = RoutePlanner.Distance(CityMap.Instance, CityMap.Instance.Project(vehicle.transform.position, vehicle.transform.forward), order.From);
            Navigator.Instance.SetTarget(order.From);
            // the time counts the way the navigator shows, which may go round a block
            pickup = Mathf.Max(pickup, Navigator.Instance.Remaining);
            order.PickupMetres = pickup;
            order.PickupDeadline = Time.time + 45f + pickup / 4.5f;
            SpawnPassenger(order);
            State = TripState.ToPickup;
            OffersChanged?.Invoke();
            StateChanged?.Invoke();
            return true;
        }

        public void Cancel()
        {
            if (State == TripState.Free) return;
            // leaving someone halfway hurts more than refusing at the start
            EconomyManager.Instance.Rate(State == TripState.ToDestination ? 1f : 3f);
            server?.Cancel(Current.Id);
            if (passenger.Riding) passenger.GetOut(Door(), Pavement(vehicle.transform.position));
            else passenger.Vanish();
            Finish();
            Notice?.Invoke("notice.cancelled");
        }

        public void Decline(TaxiOrder order)
        {
            if (!offers.Remove(order)) return;
            nextOffer = Time.time + 6f;
            OffersChanged?.Invoke();
        }

        /// <summary>Red light, hit pedestrian and so on: the passenger notices.</summary>
        public void Violation(float stars)
        {
            if (State != TripState.ToDestination) return;
            Current.Violations++;
            Current.Penalty += stars;
        }

        // ------------------------------------------------------------ life cycle
        private void Awake() => Instance = this;

        private void Start()
        {
            passengers = new Passenger[passengerPrefabs.Length];
            for (int k = 0; k < passengers.Length; k++)
            {
                passengers[k] = Instantiate(passengerPrefabs[k], transform).GetComponent<Passenger>();
                passengers[k].gameObject.SetActive(false);
            }
            vehicle.Collided += OnCollided;
            if (CityEvents.Instance != null) CityEvents.Instance.Started += OnEvent;
            for (int k = 0; k < offerCount; k++) AddOffer();
            OffersChanged?.Invoke();
        }

        /// <summary>An event at a place: the board is cleared so its clients show up straight away.</summary>
        private void OnEvent(CityEvents.Happening h)
        {
            if (h.HasPlace) DropOffers();
        }

        /// <summary>Clears the waiting offers (not a trip that is under way); new ones come in a few seconds.</summary>
        public void DropOffers()
        {
            if (Shared || offers.Count == 0) return;
            offers.Clear();
            nextOffer = Time.time + 1f;
            OffersChanged?.Invoke();
        }

        private void OnDestroy()
        {
            vehicle.Collided -= OnCollided;
            if (CityEvents.Instance != null) CityEvents.Instance.Started -= OnEvent;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            RefreshOffers();
            float speed = vehicle.SpeedKmh;
            stillTime = speed < StoppedKmh ? stillTime + Time.deltaTime : 0f;
            switch (State)
            {
                case TripState.ToPickup:
                    if (TimeLeft < -90f)
                    {
                        passenger.Vanish();
                        EconomyManager.Instance.Rate(2f);
                        Finish();
                        Notice?.Invoke("notice.client_left");
                    }
                    else if (stillTime > 0.3f && NearStop(Current.From)) Change(TripState.Boarding);
                    break;
                case TripState.Boarding:
                    if (speed > 5f)
                    {
                        passenger.WaitAndWave();
                        Change(TripState.ToPickup);
                    }
                    else if (Shared && !claimed)
                    {
                        // in the shared city the client gets in only once the server says this driver was first
                        if (Time.time >= claimAt)
                        {
                            claimAt = Time.time + 2f;
                            server.Pickup(Current.Id);
                        }
                    }
                    else if (passenger.WalkTo(Door())) Depart();
                    break;
                case TripState.ToDestination:
                    WatchDriving(speed);
                    if (stillTime > 0.4f && NearStop(Current.To)) Arrive();
                    break;
            }
        }

        private void Depart()
        {
            passenger.SitIn(vehicle.transform);
            if (TimeLeft < 0f) Current.Penalty += Mathf.Min(1f, -TimeLeft / 60f);
            RoadPoint here = CityMap.Instance.Project(vehicle.transform.position, vehicle.transform.forward);
            Navigator.Instance.SetTarget(Current.To);
            Current.TripMetres = RoutePlanner.Distance(CityMap.Instance, here, Current.To);
            float route = Mathf.Max(Current.TripMetres, Navigator.Instance.Remaining);
            float pace = EconomyManager.Instance.config.Find(Current.Class).paceKmh / 3.6f;
            // a start-up allowance for pulling away and the first lights, then the class's average pace
            Current.ArrivalDeadline = Time.time + 45f + route / pace;
            Change(TripState.ToDestination);
        }

        private void Arrive()
        {
            TaxiOrder order = Current;
            passenger.GetOut(Door(), Pavement(CityMap.Instance.Position(order.To)));
            if (order.Paid || paid.Contains(order.Id))
            {
                Finish();
                return;
            }
            order.Paid = true;
            paid.Add(order.Id);
            if (paid.Count > 50) paid.RemoveAt(0);

            EconomyConfig config = EconomyManager.Instance.config;
            bool late = TimeLeft < 0f;
            float lateness = late ? Mathf.Min(2f, -TimeLeft / 45f + 0.3f) : 0f;
            float stars = Mathf.Clamp(5f - order.Penalty - lateness, 1f, 5f);
            if (Shared)
            {
                // the server checks the trip and pays; the answer comes as SharedPaid
                awaiting[order.Id] = (stars, late);
                server.Deliver(order.Id, stars);
                Finish();
                return;
            }
            int tip = Mathf.RoundToInt(order.Fare * config.bestTip * Mathf.InverseLerp(3.5f, 5f, stars));
            int xp = Mathf.RoundToInt((config.xpPerOrder + config.xpPerKm * order.TripMetres / 1000f) * stars / 5f);
            EconomyManager.Instance.FinishOrder(order.Fare + tip, xp, stars);
            Finish();
            Completed?.Invoke(new TripResult(order.Fare, tip, xp, stars, late));
            if (SaveManager.Instance != null) SaveManager.Instance.Save();
        }

        private void Finish()
        {
            Current = null;
            State = TripState.Free;
            Navigator.Instance.ClearTarget();
            stillTime = 0f;
            StateChanged?.Invoke();
        }

        private void Change(TripState next)
        {
            State = next;
            StateChanged?.Invoke();
        }

        // ------------------------------------------------------------ comfort of the ride
        private void WatchDriving(float speed)
        {
            float change = (speed - lastSpeed) / 3.6f / Mathf.Max(Time.deltaTime, 1e-4f);
            lastSpeed = speed;
            if (Time.time < harshUntil || change > -7.2f) return;
            harshUntil = Time.time + 4f;
            Current.Penalty += 0.08f;
        }

        private void OnCollided(Collision collision)
        {
            if (State != TripState.ToDestination) return;
            float hit = collision.relativeVelocity.magnitude;
            if (hit < 2.5f) return;
            Current.Crashes++;
            Current.Penalty += Mathf.Clamp(hit * 0.06f, 0.15f, 1.2f);
        }

        // ------------------------------------------------------------ places
        private bool NearStop(in RoadPoint point)
        {
            Vector3 d = CityMap.Instance.Position(point) - vehicle.transform.position;
            return new Vector2(d.x, d.z).magnitude < StopRadius;
        }

        private Vector3 Door()
        {
            Vector3 p = vehicle.transform.TransformPoint(1.35f, 0f, -0.55f);
            p.y = Ground(p);
            return p;
        }

        private static Vector3 Pavement(Vector3 near)
        {
            CityMap map = CityMap.Instance;
            RoadPoint at = map.Project(near, Vector3.forward);
            Vector3 centre = map.Position(at, 0f), along = map.Heading(at), right = Vector3.Cross(Vector3.up, along).normalized;
            float side = Vector3.Dot(near - centre, right) >= 0f ? 1f : -1f;
            Vector3 spot = centre + along * 6f + right * (side * 9.4f);
            spot.y = map.GroundHeight(spot);
            return spot;
        }

        private static float Ground(Vector3 p)
        {
            return CityMap.Instance.GroundHeight(p);
        }

        private void SpawnPassenger(TaxiOrder order)
        {
            passenger = passengers[random.Next(passengers.Length)];
            Vector3 road = CityMap.Instance.Position(order.From);
            Vector3 spot = CityMap.Instance.Position(order.From, 7.35f);
            spot.y = CityMap.Instance.GroundHeight(spot);
            passenger.Appear(spot, road, PedestrianManager.Instance.RandomOutfit());
        }

        // ------------------------------------------------------------ offers
        private void RefreshOffers()
        {
            if (State != TripState.Free || Shared) return;
            bool changed = offers.RemoveAll(o => Time.time > o.ExpiresAt) > 0;
            if (offers.Count < offerCount && Time.time > nextOffer)
            {
                nextOffer = Time.time + 5f;
                AddOffer();
                changed = true;
            }
            if (changed) OffersChanged?.Invoke();
        }

        private void AddOffer()
        {
            CityMap map = CityMap.Instance;
            EconomyManager economy = EconomyManager.Instance;
            RoadPoint here = map.Project(vehicle.transform.position, vehicle.transform.forward);
            int camp = Array.FindIndex(map.places, p => p.kind == PlaceKind.Camp);
            for (int attempt = 0; attempt < 30; attempt++)
            {
                OrderClass kind = PickClass(economy);
                RoadPoint from = RandomPoint(map, true), to = RandomPoint(map, false);
                // an event in town: most clients go to it or come from it
                if (CityEvents.Instance != null && CityEvents.Instance.EventPlace(out RoadPoint party) && random.Next(3) > 0)
                {
                    if (random.Next(2) == 0) from = party;
                    else to = party;
                }
                else if (kind == OrderClass.Station && map.places.Length > 0)
                {
                    int station = Array.FindIndex(map.places, p => p.kind == PlaceKind.Station);
                    if (station < 0) continue;
                    if (random.Next(2) == 0) from = map.places[station].point;
                    else to = map.places[station].point;
                }
                else if (camp >= 0 && (map.OnSpur(here) ? random.Next(3) > 0 : random.Next(7) == 0))
                {
                    // hikers: up to the tents, and back to the city for a driver who is already there
                    if (map.OnSpur(here)) from = map.places[camp].point;
                    else to = map.places[camp].point;
                }
                bool hike = map.OnSpur(here) || map.OnSpur(from) || map.OnSpur(to);
                float pickup = RoutePlanner.Distance(map, here, from), trip = RoutePlanner.Distance(map, from, to);
                if (trip < 260f || trip > (hike ? 3800f : 1500f) || pickup < (hike ? 0f : 40f) || pickup > (map.OnSpur(here) ? 2600f : 700f)) continue;
                EconomyConfig.Tariff tariff = economy.config.Find(kind);
                // the map is compact, so one map kilometre is billed as three
                float surge = 1f;
                CityEvents.Happening? reason = null;
                if (CityEvents.Instance != null) surge = CityEvents.Instance.Multiplier(from, to, out reason);
                int fare = Mathf.RoundToInt((tariff.baseFare + tariff.perKm * trip / 1000f * 3f * Mathf.Lerp(0.92f, 1.12f, (float)random.NextDouble())) * surge);
                offers.Add(new TaxiOrder
                {
                    Class = kind, From = from, To = to, PickupMetres = pickup, TripMetres = trip, Fare = fare,
                    ExpiresAt = Time.time + random.Next(50, 110), Surge = surge, SurgeKey = reason?.Key,
                });
                return;
            }
        }

        private OrderClass PickClass(EconomyManager economy)
        {
            float total = 0f;
            int rank = CarRank;
            foreach (EconomyConfig.Tariff t in economy.config.tariffs)
                if (economy.Level >= t.unlockLevel && t.minRank <= rank) total += t.weight;
            float roll = (float)random.NextDouble() * total;
            foreach (EconomyConfig.Tariff t in economy.config.tariffs)
            {
                if (economy.Level < t.unlockLevel || t.minRank > rank) continue;
                roll -= t.weight;
                if (roll <= 0f) return t.orderClass;
            }
            return OrderClass.Economy;
        }

        private RoadPoint RandomPoint(CityMap map, bool nearby)
        {
            if (map.places.Length > 0 && random.NextDouble() < 0.4)
                return map.places[random.Next(map.places.Length)].point;
            (int ci, int cj) = map.NearestNode(vehicle.transform.position);
            for (int attempt = 0; attempt < 40; attempt++)
            {
                int i = nearby ? ci + random.Next(-3, 4) : random.Next(map.nodes), j = nearby ? cj + random.Next(-3, 4) : random.Next(map.nodes);
                int dir = random.Next(4);
                if (map.HasRoad(i, j, dir)) return new RoadPoint(i, j, dir, random.Next(26, 56));
            }
            return new RoadPoint(0, 0, 0, 40f);
        }

        // ------------------------------------------------------------ shared city
        /// <summary>Switches between local offers (null) and the server's.</summary>
        public void UseServer(IOrderServer source)
        {
            if (State != TripState.Free) Drop();
            server = source;
            claimed = false;
            awaiting.Clear();
            offers.Clear();
            if (server == null)
                for (int k = 0; k < offerCount; k++) AddOffer();
            OffersChanged?.Invoke();
        }

        public void SetSharedOffers(IEnumerable<TaxiOrder> list)
        {
            if (!Shared) return;
            CityMap map = CityMap.Instance;
            RoadPoint here = map.Project(vehicle.transform.position, vehicle.transform.forward);
            offers.Clear();
            bool mineStillThere = false;
            foreach (TaxiOrder o in list)
            {
                if (Current != null && o.Id == Current.Id)
                {
                    mineStillThere = true;
                    continue;
                }
                o.PickupMetres = RoutePlanner.Distance(map, here, o.From);
                offers.Add(o);
            }
            offers.Sort((a, b) => a.PickupMetres.CompareTo(b.PickupMetres));
            if (Current != null && !claimed && State is TripState.ToPickup or TripState.Boarding && !mineStillThere) Lose("notice.client_left");
            OffersChanged?.Invoke();
        }

        /// <summary>Another driver was first at the client.</summary>
        public void SharedTaken(string id)
        {
            if (offers.RemoveAll(o => o.Id == id) > 0) OffersChanged?.Invoke();
            if (Current != null && Current.Id == id && !claimed && State is TripState.ToPickup or TripState.Boarding) Lose("notice.taken");
        }

        public void SharedPickup(string id, bool ok, string why)
        {
            if (Current == null || Current.Id != id || State == TripState.ToDestination) return;
            if (ok) claimed = true;
            else if (why == "far") claimAt = Time.time + 1f;   // the server has not seen the car stop yet
            else Lose(why == "class" ? "notice.need_class" : "notice.taken");
        }

        public void SharedPaid(string id, int fare, int tip, int xp)
        {
            if (!awaiting.Remove(id, out (float stars, bool late) trip)) trip = (5f, false);
            EconomyManager.Instance.FinishOrder(fare + tip, xp, trip.stars);
            Completed?.Invoke(new TripResult(fare, tip, xp, trip.stars, trip.late));
            if (SaveManager.Instance != null) SaveManager.Instance.Save();
        }

        public void SharedRefused(string id)
        {
            if (awaiting.Remove(id)) Notice?.Invoke("notice.not_paid");
        }

        private void Lose(string notice)
        {
            Drop();
            Notice?.Invoke(notice);
        }

        private void Drop()
        {
            if (passenger != null && passenger.Riding) passenger.GetOut(Door(), Pavement(vehicle.transform.position));
            else if (passenger != null) passenger.Vanish();
            Finish();
        }

        internal void Write(SaveData data) => data.paidOrders = new List<string>(paid);

        internal void Read(SaveData data)
        {
            paid.Clear();
            if (data.paidOrders != null) paid.AddRange(data.paidOrders);
        }
    }
}
