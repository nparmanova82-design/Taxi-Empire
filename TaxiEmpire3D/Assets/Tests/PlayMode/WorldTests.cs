using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.City;
using TaxiEmpire.People;
using TaxiEmpire.Taxi;
using TaxiEmpire.Traffic;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace TaxiEmpire.Tests
{
    /// <summary>Checks version 0.10: signal keys, hazard lights, hands on the wheel, fewer junctions, the river and the mountains.</summary>
    public sealed class WorldTests
    {
        private static VehicleController Car => TestCity.Car;
        private static CityMap Map => CityMap.Instance;

        [UnitySetUp]
        public IEnumerator LoadCity()
        {
            yield return TestCity.Load();
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Time.timeScale = 1f;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Z_X_C_switch_the_turn_signals_and_the_hazard_lights()
        {
            TestCity.ClearStreets();
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            VehicleLights lights = TestCity.Player.Lights;
            CarSkin skin = Car.GetComponentInChildren<CarSkin>();
            InputSettings.BackgroundBehavior before = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Keyboard keys = InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            foreach ((Key key, TurnSignal signal, bool left, bool right) in new[]
                     { (Key.Z, TurnSignal.Left, true, false), (Key.X, TurnSignal.Hazard, true, true), (Key.C, TurnSignal.Right, false, true) })
            {
                InputSystem.QueueStateEvent(keys, new KeyboardState(key));
                yield return null;
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return null;
                yield return null;
                Assert.AreEqual(signal, lights.Signal, key + " did not work");
                while (!lights.BlinkLit) yield return null;
                yield return null;
                Assert.AreEqual(left, skin.signalLeft.activeSelf, signal + ": left lamps");
                Assert.AreEqual(right, skin.signalRight.activeSelf, signal + ": right lamps");
            }
            InputSystem.RemoveDevice(keys);
            InputSystem.settings.backgroundBehavior = before;
        }

        [UnityTest]
        public IEnumerator Turn_signals_are_inside_the_lamps_of_every_car()
        {
            foreach (VehicleDefinition model in Garage.Instance.Catalogue)
            {
                CarSkin skin = model.skin.GetComponent<CarSkin>();
                foreach ((GameObject signal, float side) in new[] { (skin.signalLeft, -1f), (skin.signalRight, 1f) })
                {
                    Vector3[] points = signal.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v => model.skin.transform.InverseTransformPoint(signal.transform.TransformPoint(v))).ToArray();
                    Assert.IsTrue(points.All(p => p.x * side > 0.1f), $"{model.id}: a lamp on the wrong side");
                    Assert.IsTrue(points.Any(p => p.z > skin.nose - 0.9f) && points.Any(p => p.z < -skin.tail + 0.9f), $"{model.id}: no lamp in front or behind");
                    Assert.IsTrue(points.All(p => p.y > 0.3f && p.y < 1.75f), $"{model.id}: a lamp at a strange height");
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator The_driver_holds_the_wheel_with_both_hands_at_any_lock_and_when_angry()
        {
            TestCity.ClearStreets();
            TestCity.Player.enabled = false;
            var driver = Car.GetComponentInChildren<CarDriver>(true);
            PersonAnimator person = driver.Person;
            Transform crew = driver.transform.parent;
            float worst = 0f, longest = 0f;
            for (int k = 0; k < 4; k++)
            {
                if (k == 3) driver.Anger(3f);
                Car.SetInput(new VehicleInput { Steer = k == 1 ? 1f : k == 2 ? -1f : 0f, Handbrake = true });
                float end = Time.time + 1.4f;
                while (Time.time < end)
                {
                    yield return null;
                    Vector3 centre = crew.TransformPoint(driver.wheelCenter);
                    foreach (Transform hand in new[] { person.handL, person.handR })
                    {
                        float side = hand == person.handL ? -1f : 1f, s = person.transform.lossyScale.x;
                        Vector3 grip = hand.position + hand.rotation * new Vector3(-side * 0.026f, -0.082f, 0f) * s;
                        worst = Mathf.Max(worst, Mathf.Abs(Vector3.Distance(grip, centre) - driver.rimRadius * crew.lossyScale.x));
                        Transform lower = hand == person.handL ? person.lowerArmL : person.lowerArmR;
                        longest = Mathf.Max(longest, (Vector3.Distance(hand.position, lower.position) / s));
                    }
                }
            }
            Debug.Log($"[Test] hands: {worst * 1000f:F1} mm off the rim, forearm up to {longest:F3} m");
            Assert.Less(worst, 0.006f, "a hand left the rim");
            Assert.Less(longest, 0.32f, "a hand came off its arm");
        }

        [UnityTest]
        public IEnumerator Fewer_junctions_and_every_street_can_be_reached()
        {
            int signals = 0, busy = 0;
            for (int i = 0; i < Map.nodes; i++)
            for (int j = 0; j < Map.nodes; j++)
            {
                if (Map.HasSignals(i, j)) signals++;
                if (Map.Arms(i, j) > 0) busy++;
            }
            Assert.AreEqual(signals, TrafficSignals.Instance.junctions.Count);
            Assert.Less(signals, 70);
            foreach (Place place in Map.places)
            {
                RoadPoint p = place.point;
                Assert.IsTrue(Map.OnSpur(p) || Map.HasRoad(p.I, p.J, p.Dir), $"{place.kind} at {p.I}, {p.J}, {p.Dir} has no street");
                Assert.Greater(RoutePlanner.Distance(Map, new RoadPoint(4, 2, 0, 40f), p), 0f, $"no way to {place.kind}");
            }
            yield return new WaitForSeconds(2f);
            Assert.GreaterOrEqual(TrafficManager.Instance.Cars.Count, 50, "hardly any traffic");
        }

        [UnityTest]
        public IEnumerator A_car_in_the_river_comes_back_to_the_road()
        {
            TestCity.ClearStreets();
            Car.Teleport((Map.Node(5, 5) + Map.Node(5, 6)) / 2f + Vector3.up * 0.5f, Quaternion.identity);
            string told = null;
            TaxiOrderManager.Instance.Notice += key => told = key;
            yield return new WaitForSeconds(1.2f);
            Assert.Less(Car.transform.position.y, -1f, "there is no river");
            yield return new WaitForSeconds(3.5f);
            Assert.AreEqual("notice.river", told);
            Assert.IsTrue(Map.OnCarriageway(Car.transform.position), $"left at {Car.transform.position}");
            Assert.AreEqual(0f, Car.transform.position.y, 0.2f);
        }

        /// <summary>The autopilot climbs the mountain with a client, over the viaduct to the tents, and drives back down.</summary>
        [UnityTest, Timeout(420000)]
        public IEnumerator The_mountain_road_leads_to_the_camp_and_back()
        {
            TestCity.ClearStreets();
            Time.timeScale = 4f;
            var start = new RoadPoint(CityMap.SpurI, CityMap.SpurJ - 2, 0, 30f);
            Car.Teleport(Map.Position(start, 3f) + Vector3.up * 0.1f, Quaternion.identity);
            RoadPoint camp = Map.places.First(p => p.kind == PlaceKind.Camp).point;
            StringAssert.Contains(",", Map.Address(camp));
            float top = 0f, off = 0f;
            foreach (RoadPoint goal in new[] { camp, new RoadPoint(13, 9, 2, 40f) })
            {
                Navigator.Instance.SetTarget(goal);
                Assert.Greater(Navigator.Instance.Remaining, 900f, "the route does not follow the mountain road");
                float limit = Time.time + 600f;
                while (Time.time < limit && Vector2.Distance(Flat(Car.transform.position), Flat(Map.Position(goal))) > 10f)
                {
                    TestCity.Player.enabled = false;
                    Car.SetInput(CityTests.Autopilot());
                    top = Mathf.Max(top, Car.transform.position.y);
                    if (Map.InMountains(Car.transform.position))
                    {
                        float t = Map.NearestSpur(Car.transform.position, out float away);
                        if (t < Map.SpurLength - 20f) off = Mathf.Max(off, away);
                        Assert.Less(Mathf.Abs(Car.transform.position.y - Map.SpurAt(t, out _).y), 1.2f, $"fell off the road at {t:F0} m");
                    }
                    yield return new WaitForFixedUpdate();
                }
                Assert.Less(Vector2.Distance(Flat(Car.transform.position), Flat(Map.Position(goal))), 10.1f, $"stuck at {Car.transform.position}");
                yield return new WaitForSeconds(1f);
            }
            Debug.Log($"[Test] mountain: highest {top:F1} m, up to {off:F1} m from the middle of the road");
            Assert.Greater(top, 45f);
        }

        private static Vector2 Flat(Vector3 v) => new(v.x, v.z);
    }
}
