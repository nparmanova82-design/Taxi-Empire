using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.City;
using TaxiEmpire.Economy;
using TaxiEmpire.People;
using TaxiEmpire.Player;
using TaxiEmpire.SaveSystem;
using TaxiEmpire.Taxi;
using TaxiEmpire.Traffic;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace TaxiEmpire.Tests
{
    /// <summary>Checks version 0.5 in the real scene: traffic, lights, people, orders, money, weather, dashboard and saving.</summary>
    public sealed class CityTests
    {
        private static VehicleController Car => TestCity.Car;
        private static CityMap Map => CityMap.Instance;
        private static TrafficSignals Signals => TrafficSignals.Instance;
        private static EconomyManager Money => EconomyManager.Instance;

        [UnitySetUp]
        public IEnumerator LoadCity()
        {
            yield return TestCity.Load();
            Time.timeScale = 4f;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Time.timeScale = 1f;
            yield return null;
        }

        private static void Hold(VehicleInput input)
        {
            TestCity.Player.enabled = false;
            Car.SetInput(input);
        }

        // ------------------------------------------------------------ streets
        [UnityTest]
        public IEnumerator Traffic_lights_never_give_green_to_crossing_streets()
        {
            var seen = new HashSet<SignalLight>();
            float end = Time.time + 43f;
            while (Time.time < end)
            {
                foreach (TrafficSignals.Junction at in Signals.junctions)
                {
                    SignalLight z = Signals.Get(at.i, at.j, 0), x = Signals.Get(at.i, at.j, 1);
                    seen.Add(z);
                    bool goZ = z is SignalLight.Green or SignalLight.Amber, goX = x is SignalLight.Green or SignalLight.Amber;
                    Assert.IsFalse(goZ && goX, $"junction {at.i},{at.j} lets both streets go");
                    Assert.AreEqual(z, Signals.Get(at.i, at.j, 2), "opposite approaches differ");
                }
                yield return null;
            }
            Assert.AreEqual(4, seen.Count, "not every light was shown");
            TrafficSignals.Junction sample = Signals.junctions[20];
            Material[] lamps = sample.alongZ[0].sharedMaterials;
            string expected = Signals.Get(sample.i, sample.j, 0) switch { SignalLight.Green => "LightGreen", SignalLight.Amber => "LightAmber", _ => "LightRed" };
            Assert.IsTrue(lamps.Any(m => m.name == expected), $"the model does not show {expected}");
        }

        [UnityTest]
        public IEnumerator Traffic_flows_and_stops_at_red()
        {
            TestCity.Teleport((Map.Node(6, 6) + Map.Node(7, 7)) / 2f + new Vector3(9f, 0.12f, 0f), 0f);   // in the central park, out of everybody's way
            Hold(new VehicleInput { Handbrake = true });
            yield return new WaitForSeconds(2f);
            var inJunction = new Dictionary<NpcCar, bool>();
            var travelled = new Dictionary<NpcCar, float>();
            int ranRed = 0, crashes = 0, entered = 0;
            float closest = float.MaxValue;
            float end = Time.time + 60f;
            while (Time.time < end)
            {
                IReadOnlyList<NpcCar> cars = TrafficManager.Instance.Cars;
                foreach (NpcCar npc in cars)
                {
                    if (inJunction.TryGetValue(npc, out bool before) && !before && npc.InJunction)
                    {
                        entered++;
                        (int i, int j) = Map.NearestNode(npc.Position);
                        if (Map.HasSignals(i, j) && Signals.RedFor(i, j, npc.Dir) > 0.5f) ranRed++;
                    }
                    inJunction[npc] = npc.InJunction;
                    travelled[npc] = travelled.GetValueOrDefault(npc) + npc.Speed * Time.fixedDeltaTime;
                    if (npc.Crashed) crashes++;
                }
                for (int a = 0; a < cars.Count; a++)
                for (int b = a + 1; b < cars.Count; b++)
                    if (Vector3.Dot(cars[a].Forward, cars[b].Forward) > 0.9f) closest = Mathf.Min(closest, Vector3.Distance(cars[a].Position, cars[b].Position));
                yield return new WaitForFixedUpdate();
            }
            float moving = travelled.Values.Count(d => d > 60f) / (float)travelled.Count;
            Debug.Log($"[Test] {TrafficManager.Instance.Cars.Count} cars, {entered} junctions passed, {ranRed} on red, {crashes} crash frames, " +
                      $"{moving:P0} drove over 60 m, closest pair {closest:F1} m");
            Assert.GreaterOrEqual(TrafficManager.Instance.Cars.Count, 30);
            Assert.Greater(entered, 40, "traffic hardly moves");
            Assert.AreEqual(0, ranRed, "cars ran a red light");
            Assert.AreEqual(0, crashes, "cars crashed by themselves");
            Assert.Greater(moving, 0.6f, "too many cars are stuck");
        }

        [UnityTest]
        public IEnumerator Traffic_stops_behind_a_taxi_standing_in_the_lane()
        {
            TestCity.Teleport(Map.Position(new RoadPoint(4, 3, 0, 45f), JunctionPaths.OuterLane), 0f);
            Hold(new VehicleInput { Handbrake = true });
            int hits = 0;
            Car.Collided += _ => hits++;
            yield return new WaitForSeconds(3f);
            hits = 0;
            Vector3 at = Car.transform.position;
            yield return new WaitForSeconds(50f);
            Assert.AreEqual(0, hits, "somebody drove into the parked taxi");
            Assert.Less(Vector3.Distance(at, Car.transform.position), 0.3f, "the parked taxi was pushed");
        }

        [UnityTest]
        public IEnumerator People_walk_and_cross_only_when_allowed()
        {
            PedestrianManager people = PedestrianManager.Instance;
            yield return new WaitForSeconds(2f);
            Dictionary<Pedestrian, Vector3> start = people.Walkers.ToDictionary(w => w, w => w.transform.position);
            int crossings = 0;
            // a full round of the lights is about 40 s, so somebody waiting may need that long
            float begin = Time.time;
            while (Time.time < begin + 25f || (crossings == 0 && Time.time < begin + 50f))
            {
                crossings = Mathf.Max(crossings, people.Walkers.Count(w => w.OnRoad));
                yield return null;
            }
            int moved = people.Walkers.Count(w => start.TryGetValue(w, out Vector3 p) && Vector3.Distance(p, w.transform.position) > 5f);
            Debug.Log($"[Test] {people.Walkers.Count} people, {moved} walked over 5 m, up to {crossings} crossing at once");
            Assert.GreaterOrEqual(people.Walkers.Count, 40);
            Assert.Greater(moved, 12);
            Assert.Greater(crossings, 0, "nobody ever crosses the road");
        }

        [UnityTest]
        public IEnumerator Running_a_red_light_costs_money_once()
        {
            TestCity.ClearStreets();
            var rules = Object.FindAnyObjectByType<TrafficRules>();
            int i = 4, j = 4, before = Money.Cash;
            TestCity.Teleport(Map.Node(i, j) + new Vector3(4.4f, 0f, -45f), 0f);
            while (Signals.RedFor(i, j, 0) is < 1f or > 6f) yield return null;
            Hold(new VehicleInput { Throttle = 1f });
            yield return new WaitForSeconds(9f);
            Assert.Greater(Car.transform.position.z, Map.Node(i, j).z, "the car did not cross");
            Assert.AreEqual(1, rules.RedLights);
            Assert.AreEqual(before - Money.config.redLightFine, Money.Cash);
        }

        // ------------------------------------------------------------ work
        [UnityTest]
        public IEnumerator Order_is_paid_exactly_once()
        {
            TestCity.ClearStreets();
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            Assert.AreEqual(4, orders.Offers.Count, "the list of offers is not full");
            Assert.AreEqual(4, orders.Offers.Select(o => o.Id).Distinct().Count());
            TaxiOrder order = orders.Offers[0];
            var results = new List<TripResult>();
            orders.Completed += results.Add;
            int cash = Money.Cash, completed = Money.CompletedOrders, xp = Money.Xp;

            Assert.IsTrue(orders.Accept(order));
            Assert.IsFalse(orders.Accept(order), "the same order was accepted twice");
            Assert.IsTrue(Navigator.Instance.HasTarget);
            Hold(new VehicleInput { Handbrake = true });
            TestCity.Teleport(Map.Position(order.From, 4.4f), order.From.Dir * 90f);
            yield return Until(() => orders.State == TripState.ToDestination, 25f);
            Assert.AreEqual(TripState.ToDestination, orders.State, "the passenger did not get in");

            TestCity.Teleport(Map.Position(order.To, 4.4f), order.To.Dir * 90f);
            yield return Until(() => orders.State == TripState.Free, 10f);
            yield return new WaitForSeconds(4f);
            Assert.AreEqual(1, results.Count, "the trip must finish once");
            Debug.Log($"[Test] fare {results[0].Fare}, tip {results[0].Tip}, xp {results[0].Xp}, stars {results[0].Stars:F1}");
            Assert.AreEqual(cash + results[0].Fare + results[0].Tip, Money.Cash);
            Assert.AreEqual(completed + 1, Money.CompletedOrders);
            Assert.AreEqual(xp + results[0].Xp, Money.Xp);
            Assert.IsFalse(Navigator.Instance.HasTarget);
        }

        /// <summary>A simple autopilot follows the navigator from the start to the client and to the destination.</summary>
        [UnityTest]
        public IEnumerator A_whole_trip_can_be_driven_along_the_navigator_route()
        {
            TestCity.ClearStreets();
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            TaxiOrder order = orders.Offers.OrderBy(o => o.PickupMetres + o.TripMetres).First();
            TripResult? result = null;
            (stuckSince, backUntil) = (Time.time, 0f);
            orders.Completed += r => result = r;
            orders.Accept(order);
            float started = Time.time, limit = Time.time + 420f, length = order.PickupMetres + order.TripMetres, still = 0f, slow = 0f, backing = 0f;
            while (result == null && Time.time < limit)
            {
                Hold(Autopilot());
                float kmh = Car.SpeedKmh;
                if (kmh < 2f) still += Time.fixedDeltaTime;
                else if (kmh < 20f) slow += Time.fixedDeltaTime;
                if (Time.time < backUntil) backing += Time.fixedDeltaTime;
                yield return new WaitForFixedUpdate();
            }
            Debug.Log($"[Test] trip: standing {still:F0} s, under 20 km/h {slow:F0} s, backing off {backing:F0} s");
            Assert.IsNotNull(result, $"stuck in state {orders.State} at {Car.transform.position}, target {Navigator.Instance.Remaining:F0} m away");
            Debug.Log($"[Test] {Object.FindAnyObjectByType<TrafficRules>().RedLights} red lights run, drove {length:F0} m in {Time.time - started:F0} s, late: {result.Value.Late}, stars {result.Value.Stars:F1}");
            Assert.IsFalse(result.Value.Late, "there is not enough time for a calm drive");
            Assert.Greater(result.Value.Stars, 4f);
        }

        private static float stuckSince, backUntil;

        internal static VehicleInput Autopilot()
        {
            Navigator navigator = Navigator.Instance;
            if (TaxiOrderManager.Instance.State == TripState.Boarding || !navigator.HasTarget) return new VehicleInput { Brake = 0.3f * Mathf.Clamp01(Car.ForwardSpeed), Handbrake = true };
            List<Vector3> path = navigator.Route.Points;
            Vector3 position = Car.transform.position;
            float ahead = Mathf.Lerp(6f, 13f, Car.SpeedKmh / 50f), run = 0f;
            Vector3 goal = path[^1];
            for (int k = 1; k < path.Count; k++)
            {
                Vector3 from = k == 1 ? position : path[k - 1];
                float step = Vector3.Distance(from, path[k]);
                if (run + step >= ahead)
                {
                    goal = Vector3.Lerp(from, path[k], (ahead - run) / step);
                    break;
                }
                run += step;
            }
            Vector3 local = Car.transform.InverseTransformPoint(goal);
            float steer = Mathf.Clamp(Mathf.Atan2(local.x, Mathf.Max(local.z, 0.5f)) * Mathf.Rad2Deg / 26f, -1f, 1f);
            float left = navigator.Remaining, turn = navigator.TurnAhead ? navigator.NextTurnDistance : 999f;
            float wanted = Mathf.Min(48f, 14f + Mathf.Max(0f, turn - 6f) * 0.9f, 4f + Mathf.Max(0f, left - 2f) * 1.1f);
            if (left < 3f) wanted = 0f;
            // wait at the stop line unless the light is green
            RoadPoint here = Map.Project(position, Car.transform.forward);
            (int i, int j) = CityMap.Step1(here.I, here.J, here.Dir);
            float toLine = Map.StretchLength(here) - here.T - 14.5f;
            if (toLine > -1.5f && left > toLine && Map.HasSignals(i, j) && Signals.Get(i, j, here.Dir) != SignalLight.Green)
                wanted = Mathf.Min(wanted, Mathf.Max(0f, toLine * 1.1f));
            if (Mathf.Abs(steer) > 0.3f) wanted = Mathf.Min(wanted, 17f);
            float error = wanted - Car.ForwardSpeed * 3.6f;
            // a U-turn in a narrow street may end at a lamp post: back off a little, like any driver
            if (error < 5f || Car.SpeedKmh > 2f) stuckSince = Time.time;
            if (Time.time - stuckSince > 1.5f) backUntil = Time.time + 2.2f;
            if (Time.time < backUntil)
            {
                stuckSince = Time.time;
                return new VehicleInput { Steer = -steer, Brake = 0.6f };
            }
            return new VehicleInput { Steer = steer, Throttle = Mathf.Clamp01(error * 0.12f), Brake = Mathf.Clamp01(-error * 0.06f - 0.05f) * (Car.ForwardSpeed > 0.3f ? 1f : 0f), Handbrake = wanted <= 0f && Car.SpeedKmh < 3f };
        }

        [UnityTest]
        public IEnumerator Filling_station_sells_fuel()
        {
            TestCity.ClearStreets();
            ServiceStation station = ServiceStation.Instance;
            var state = Car.GetComponent<VehicleState>();
            state.Fuel = 10f;
            int cash = Money.Cash;
            Hold(new VehicleInput { Handbrake = true });
            TestCity.Teleport(station.pumps[0] + Vector3.up * 0.1f, 90f);
            yield return Until(() => station.AtPumps, 5f);
            Assert.IsTrue(station.AtPumps, "the pumps do not notice the car");
            station.ToggleFilling();
            yield return Until(() => !station.Filling, 25f);
            Assert.That(state.Fuel01, Is.GreaterThan(0.99f));
            float litres = Car.Definition.tankLitres - 10f;
            Assert.That(cash - Money.Cash, Is.EqualTo(litres * Money.config.fuelPrice).Within(1.5f));
        }

        // ------------------------------------------------------------ cabin
        [UnityTest]
        public IEnumerator Wipers_sweep_the_glass_and_park()
        {
            WiperController wipers = TestCity.Player.Wipers;
            WeatherSystem.Instance.Set(WeatherKind.Rain, true);
            Assert.Greater(WeatherSystem.Instance.WindscreenWater, 0.9f);
            wipers.SetMode(WiperMode.Fast);
            float low = 999f, high = -999f, end = Time.time + 4f;
            while (Time.time < end)
            {
                float angle = wipers.arms[0].localEulerAngles.z;
                (low, high) = (Mathf.Min(low, angle), Mathf.Max(high, angle));
                yield return null;
            }
            Assert.Less(low, wipers.restAngle + 12f);
            Assert.Greater(high, wipers.endAngle - 12f);
            Assert.Greater(Shader.GetGlobalVector("_WiperState").w, 0.5f, "the glass does not know the wipers are running");
            wipers.SetMode(WiperMode.Off);
            yield return new WaitForSeconds(3f);
            Assert.That(wipers.arms[0].localEulerAngles.z, Is.EqualTo(wipers.restAngle).Within(0.5f), "the wipers did not park");
        }

        [UnityTest]
        public IEnumerator Dashboard_shows_speed_gear_and_lamps()
        {
            TestCity.ClearStreets();
            TestCity.Player.Camera.SetMode(CameraMode.Cabin);
            var dash = Car.GetComponent<Dashboard>();
            yield return new WaitForSeconds(3f);
            Assert.AreEqual("P", dash.gear.text);
            float rest = dash.speedNeedle.localEulerAngles.z;
            Assert.That(rest, Is.EqualTo(135f).Within(2f), "the needle does not rest at zero");
            TestCity.Player.Lights.ToggleHeadlights();
            TestCity.Player.Lights.ToggleSignal(TurnSignal.Right);
            Hold(new VehicleInput { Throttle = 1f });
            float lit = 0f, end = Time.time + 4f;
            while (Time.time < end)
            {
                lit = Mathf.Max(lit, dash.rightLamp.color.g);
                yield return null;
            }
            float shown = (135f - Mathf.DeltaAngle(0f, dash.speedNeedle.localEulerAngles.z)) / 270f * 200f;
            Debug.Log($"[Test] {Car.SpeedKmh:F0} km/h on the road, {shown:F0} on the dial, gear {dash.gear.text}");
            Assert.That(shown, Is.EqualTo(Car.SpeedKmh).Within(6f));
            StringAssert.StartsWith("D", dash.gear.text);
            Assert.Greater(lit, 0.6f, "the turn signal lamp does not blink");
            Assert.Greater(dash.headlampLamp.color.b, 0.6f);
            Assert.IsTrue(Car.GetComponent<RearMirror>().Active, "the mirror is off in the cabin");
        }

        // ------------------------------------------------------------ world
        [UnityTest]
        public IEnumerator Player_changes_time_and_weather_in_the_panel()
        {
            var panel = Object.FindAnyObjectByType<EnvironmentHud>();
            panel.openButton.onClick.Invoke();
            Assert.IsTrue(panel.IsOpen);
            panel.hour.value = 23f;
            yield return null;
            Assert.That(TimeOfDay.Instance.Hour, Is.EqualTo(23f).Within(0.2f));
            Assert.Greater(TimeOfDay.Instance.Night, 0.95f);
            panel.hour.value = 12f;
            yield return null;
            Assert.Less(TimeOfDay.Instance.Night, 0.05f);

            float dry = WeatherSystem.Instance.Grip;
            panel.weatherButtons[(int)WeatherKind.Rain].onClick.Invoke();
            yield return new WaitForSeconds(30f);
            Assert.AreEqual(WeatherKind.Rain, WeatherSystem.Instance.Kind);
            Assert.Greater(WeatherSystem.Instance.Rain, 0.95f);
            Assert.Less(WeatherSystem.Instance.Grip, dry - 0.1f, "a wet road is as grippy as a dry one");
            Assert.Greater(WeatherSystem.Instance.rainDrops.particleCount, 300, "no rain drops are falling");

            panel.flowButton.onClick.Invoke();
            bool flowing = TimeOfDay.Instance.Flowing;
            float hour = TimeOfDay.Instance.Hour;
            yield return new WaitForSeconds(5f);
            Assert.AreEqual(flowing, !Mathf.Approximately(hour, TimeOfDay.Instance.Hour));
        }

        [UnityTest]
        public IEnumerator Career_survives_a_restart_and_a_damaged_file()
        {
            Money.Earn(1234);
            int cash = Money.Cash;
            TimeOfDay.Instance.Flowing = false;
            TimeOfDay.Instance.SetHour(5.25f);
            WeatherSystem.Instance.Set(WeatherKind.Fog, true);
            SaveManager.Instance.Save();
            SaveManager.Instance.Save();   // the second one creates the backup
            yield return TestCity.Load(true);
            yield return null;
            Assert.AreEqual(cash, Money.Cash);
            Assert.That(TimeOfDay.Instance.Hour, Is.EqualTo(5.25f).Within(0.01f));
            Assert.AreEqual(WeatherKind.Fog, WeatherSystem.Instance.Kind);

            string file = Path.Combine(SaveManager.FolderOverride, "career.json");
            File.WriteAllText(file, File.ReadAllText(file).Replace(cash.ToString(), "999999"));
            LogAssert.Expect(LogType.Warning, "Save file is damaged: career.json");
            yield return TestCity.Load(true);
            yield return null;
            Assert.AreEqual(cash, Money.Cash, "an edited save must fall back to the backup");
        }

        private static IEnumerator Until(System.Func<bool> done, float seconds)
        {
            float limit = Time.time + seconds;
            while (!done() && Time.time < limit) yield return null;
        }
    }
}
