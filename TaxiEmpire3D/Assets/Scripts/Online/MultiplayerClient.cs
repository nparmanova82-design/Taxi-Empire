using System;
using System.Collections.Generic;
using System.Linq;
using TaxiEmpire.City;
using TaxiEmpire.Economy;
using TaxiEmpire.Taxi;
using TaxiEmpire.Vehicles;
using UnityEngine;

namespace TaxiEmpire.Online
{
    /// <summary>The shared city: shows the other drivers and lets the server hand out the clients everybody races for.</summary>
    public sealed class MultiplayerClient : MonoBehaviour, IOrderServer
    {
        private const float SendEvery = 0.1f, GiveUpAfter = 95f;

        public static MultiplayerClient Instance { get; private set; }

        public VehicleController player;
        public VehicleDatabase database;
        public GameObject remotePrefab;

        private readonly Dictionary<int, RemoteCar> remotes = new();
        private readonly StateMessage state = new();
        private NetSocket socket;
        private bool authSent, welcomed, placed;
        private float startedAt, nextSend;
        private int me;

        public bool Connecting => socket != null && !welcomed;
        public bool InCity => welcomed;
        private Vector3 lastSent;
        public int Room { get; private set; }
        public int Drivers => welcomed ? remotes.Count + 1 : 0;
        public TopRow[] Top { get; private set; } = Array.Empty<TopRow>();

        public event Action Changed;
        /// <summary>The connection ended without the player asking: a localisation key says why.</summary>
        public event Action<string> Dropped;
        /// <summary>Somebody else got a client: their name.</summary>
        public event Action<string> Lost;

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            // the scene is going away: close the line, but leave the other objects alone, they are being destroyed too
            socket?.Dispose();
            socket = null;
            if (Instance == this) Instance = null;
        }

        public void Join()
        {
            if (socket != null || Account.Instance == null || !Account.Instance.LoggedIn) return;
            socket = new NetSocket(ServerConfig.SocketUrl);
            (authSent, welcomed, placed) = (false, false, false);
            startedAt = Time.unscaledTime;
            Changed?.Invoke();
        }

        public void Leave()
        {
            if (socket == null) return;
            socket.Dispose();
            socket = null;
            welcomed = false;
            foreach (RemoteCar car in remotes.Values)
                if (car != null) Destroy(car.gameObject);
            remotes.Clear();
            if (TaxiOrderManager.Instance != null && TaxiOrderManager.Instance.Shared) TaxiOrderManager.Instance.UseServer(null);
            Changed?.Invoke();
        }

        private void Drop(string why)
        {
            Leave();
            Dropped?.Invoke(why);
        }

        private void Update()
        {
            if (socket == null) return;
            NetSocket.Status status = socket.State;
            if (status == NetSocket.Status.Closed)
            {
                Drop(welcomed ? "net.lost" : "net.offline");
                return;
            }
            if (status == NetSocket.Status.Connecting)
            {
                if (Time.unscaledTime - startedAt > GiveUpAfter) Drop("net.offline");
                return;
            }
            if (!authSent)
            {
                authSent = true;
                Send(JsonUtility.ToJson(new AuthMessage
                {
                    token = Account.Instance.Token, car = player.Definition.id, level = EconomyManager.Instance.Level,
                }));
            }
            for (int k = 0; k < 200 && socket != null && socket.TryReceive(out string text); k++) Handle(text);
            if (welcomed && Time.unscaledTime >= nextSend) SendState();
        }

        private void Send(string json) => socket?.Send(json);

        /// <summary>Every driver starts at a different taxi stand or address, so two cars never appear inside each other.</summary>
        private void PlaceAtStand(int pid)
        {
            CityMap map = CityMap.Instance;
            if (map == null) return;
            Place[] stands = map.places.Where(p => p.kind is not (PlaceKind.Fuel or PlaceKind.Camp or PlaceKind.Tuning)).OrderBy(p => p.kind == PlaceKind.TaxiRank ? 0 : 1).ToArray();
            if (stands.Length == 0) return;
            RoadPoint at = stands[Mathf.Abs(pid) % stands.Length].point;
            player.Teleport(map.Position(at) + Vector3.up * 0.05f, Quaternion.Euler(0f, at.Dir * 90f, 0f));
        }

        private void SendState()
        {
            nextSend = Time.unscaledTime + SendEvery;
            Transform car = player.transform;
            Vector3 p = car.position;
            (state.p[0], state.p[1], state.p[2]) = (p.x, p.y, p.z);
            state.r = car.eulerAngles.y;
            state.v = player.SpeedKmh;
            state.car = player.Definition.id;
            var lights = player.GetComponent<VehicleLights>();
            state.l = (lights != null && lights.HeadlightsOn ? 1 : 0) | (player.IsBraking ? 2 : 0)
                | (lights != null && lights.ReverseOn ? 4 : 0) | (lights != null && lights.LeftLit ? 8 : 0) | (lights != null && lights.RightLit ? 16 : 0)
                | (lights != null && lights.FlashLit ? 32 : 0);
            // a tow back to the road or a new start is announced, so the server does not take it for a cheat
            state.reset = !placed || (p - lastSent).sqrMagnitude > 40f * 40f;
            placed = true;
            lastSent = p;
            Send(JsonUtility.ToJson(state));
        }

        // ------------------------------------------------------------ messages
        private void Handle(string text)
        {
            ServerMessage m;
            try
            {
                m = JsonUtility.FromJson<ServerMessage>(text);
            }
            catch (ArgumentException)
            {
                return;
            }
            if (m == null) return;
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            switch (m.t)
            {
                case "welcome":
                    welcomed = true;
                    (me, Room) = (m.pid, m.room);
                    PlaceAtStand(m.pid);
                    Top = m.top ?? Array.Empty<TopRow>();
                    if (m.drivers != null)
                        foreach (DriverInfo d in m.drivers) Meet(d.pid, d.name, d.car);
                    orders.UseServer(this);
                    orders.SetSharedOffers(Convert(m.offers));
                    Changed?.Invoke();
                    break;
                case "join":
                    Meet(m.pid, m.name, m.car);
                    Changed?.Invoke();
                    break;
                case "leave":
                    if (remotes.Remove(m.pid, out RemoteCar gone) && gone != null) Destroy(gone.gameObject);
                    Changed?.Invoke();
                    break;
                case "cars":
                    if (m.cars == null) break;
                    foreach (CarSnapshot s in m.cars)
                        if (s.pid != me && remotes.TryGetValue(s.pid, out RemoteCar car)) car.Push(s, database);
                    break;
                case "offers":
                    orders.SetSharedOffers(Convert(m.offers));
                    break;
                case "taken":
                    orders.SharedTaken(m.id);
                    Lost?.Invoke(m.by);
                    break;
                case "pickup_ok":
                    orders.SharedPickup(m.id, true, null);
                    break;
                case "pickup_no":
                    orders.SharedPickup(m.id, false, m.why);
                    break;
                case "paid":
                    orders.SharedPaid(m.id, m.fare, m.tip, m.xp);
                    break;
                case "deliver_no":
                    Debug.Log($"[Online] the server did not pay order {m.id}: {m.why}");
                    orders.SharedRefused(m.id);
                    break;
                case "top":
                    Top = m.top ?? Array.Empty<TopRow>();
                    Changed?.Invoke();
                    break;
                case "voice":
                    if (m.pid != me && Audio.TaxiRadio.Instance != null) Audio.TaxiRadio.Instance.Hear(m.pid, m.name, m.d, m.end);
                    break;
                case "error":
                    if (m.why == "login") Account.Instance.Forget();
                    Drop(m.why == "elsewhere" ? "net.elsewhere" : "net.login");
                    break;
            }
        }

        private void Meet(int pid, string name, string car)
        {
            if (pid == me) return;
            if (!remotes.TryGetValue(pid, out RemoteCar remote) || remote == null)
            {
                remote = Instantiate(remotePrefab, transform).GetComponent<RemoteCar>();
                remotes[pid] = remote;
            }
            remote.Setup(name, car, database);
        }

        private static List<TaxiOrder> Convert(OfferInfo[] list)
        {
            var result = new List<TaxiOrder>();
            if (list == null) return result;
            foreach (OfferInfo o in list)
            {
                if (o.from == null || o.to == null || o.from.Length < 4 || o.to.Length < 4) continue;
                if (!Enum.TryParse(o.cls, out OrderClass kind)) continue;
                result.Add(new TaxiOrder
                {
                    Id = o.id, Class = kind, From = Point(o.from), To = Point(o.to), TripMetres = o.trip, Fare = o.fare,
                    ExpiresAt = Time.time + o.left,
                });
            }
            return result;
        }

        private static RoadPoint Point(float[] v) => new((int)v[0], (int)v[1], (int)v[2], v[3]);

        // ------------------------------------------------------------ IOrderServer
        // the server checks where the car is, so it hears the latest position first
        public void Pickup(string id)
        {
            if (welcomed) SendState();
            Send(JsonUtility.ToJson(new OrderMessage { t = "pickup", id = id }));
        }

        public void Deliver(string id, float stars)
        {
            if (welcomed) SendState();
            Send(JsonUtility.ToJson(new OrderMessage { t = "deliver", id = id, stars = stars }));
        }

        /// <summary>A quarter second of the player's voice for the other drivers (mu-law, base64).</summary>
        public void SendVoice(string data, bool end, int sequence)
        {
            if (!welcomed) return;
            Send(JsonUtility.ToJson(new VoiceMessage { d = data, end = end, n = sequence }));
        }

        public void Cancel(string id) => Send(JsonUtility.ToJson(new OrderMessage { t = "cancel", id = id }));
    }
}
