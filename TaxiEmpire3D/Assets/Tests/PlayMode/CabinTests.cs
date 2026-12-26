using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.City;
using TaxiEmpire.Economy;
using TaxiEmpire.People;
using TaxiEmpire.Player;
using TaxiEmpire.Taxi;
using TaxiEmpire.Traffic;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace TaxiEmpire.Tests
{
    /// <summary>Checks the cabin of version 0.11: feet, pedals, selector, handbrake, reversing lamps, the flash, new keys and an empty tank.</summary>
    public sealed class CabinTests
    {
        private static VehicleController Car => TestCity.Car;
        private static CityMap Map => CityMap.Instance;
        private static CabinControls Cabin => Car.GetComponent<CabinControls>();
        private static CarDriver Driver => Cabin.driver;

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

        private static float Lowest(PersonAnimator person, Transform space)
        {
            var mesh = new Mesh();
            ((SkinnedMeshRenderer)person.skin).BakeMesh(mesh, true);
            float low = mesh.vertices.Min(v => space.InverseTransformPoint(person.skin.transform.TransformPoint(v)).y);
            UnityEngine.Object.Destroy(mesh);
            return low;
        }

        [UnityTest]
        public IEnumerator Feet_stay_above_the_floor_of_every_car()
        {
            TestCity.ClearStreets();
            TestCity.Player.enabled = false;
            TestCity.Player.Camera.SetMode(CameraMode.Cabin);
            TestCity.Teleport(Map.Node(4, 2) + new Vector3(4.6f, 0f, 30f), 0f);
            var body = Car.GetComponent<CarBody>();
            foreach (VehicleDefinition model in Garage.Instance.Catalogue)
            {
                body.Wear(model);
                foreach (VehicleInput input in new[] { default, new VehicleInput { Throttle = 1f, Handbrake = true }, new VehicleInput { Throttle = 0.1f, Brake = 1f } })
                {
                    Car.SetInput(input);
                    yield return new WaitForSeconds(0.3f);
                    // on a slow computer that is a single frame: the foot has to arrive before it is measured
                    for (int frame = 0; frame < 3; frame++) yield return null;
                    float low = Lowest(Driver.Person, Car.transform);
                    Assert.Greater(low, body.Skin.FloorHeight - 0.012f, model.id + ": the driver's feet go through the floor");
                    float miss = Vector3.Distance(Driver.Person.footR.position, Driver.Person.FootR);
                    Assert.Less(miss, 0.03f, model.id + ": the leg does not reach the pedal");
                }
                Debug.Log($"[Test] {model.id}: floor {body.Skin.FloorHeight:F2}, lowest point {Lowest(Driver.Person, Car.transform):F2}");
            }
        }

        /// <summary>In the browser build the driver woke before the animator and was left standing through the floor.</summary>
        [UnityTest]
        public IEnumerator A_driver_sits_whichever_part_wakes_first()
        {
            var shelf = new GameObject("Shelf");
            shelf.SetActive(false);
            CarDriver copy = UnityEngine.Object.Instantiate(Driver, shelf.transform);
            PersonAnimator person = copy.GetComponent<PersonAnimator>();
            person.startPose = PersonPose.Idle;
            person.Pose = PersonPose.Drive;   // nothing has woken up yet
            person.Snap();
            Assert.AreEqual(PersonPose.Drive, person.Pose);
            Assert.Greater(Vector3.Angle(person.thighR.up, person.transform.up), 40f, "the thigh hangs down as if standing");
            UnityEngine.Object.Destroy(shelf);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Drivers_in_traffic_and_passengers_keep_their_feet_inside()
        {
            foreach (GameObject prefab in TrafficManager.Instance.prefabs.Distinct())
            {
                NpcCar car = UnityEngine.Object.Instantiate(prefab, new Vector3(0f, 50f, 0f), Quaternion.identity).GetComponent<NpcCar>();
                car.driver.gameObject.SetActive(true);
                yield return null;
                yield return null;
                car.driver.Person.Snap();
                float bottom = car.body.localBounds.min.y;
                float low = Lowest(car.driver.Person, car.transform);
                Debug.Log($"[Test] {prefab.name}: underside {bottom:F2}, feet {low:F2}");
                Assert.Greater(low, bottom + 0.03f, prefab.name);
                UnityEngine.Object.Destroy(car.gameObject);
            }
            Passenger client = UnityEngine.Object.Instantiate(TaxiOrderManager.Instance.passengerPrefabs[0]).GetComponent<Passenger>();
            yield return null;
            client.SitIn(Car.transform);
            yield return null;
            Assert.Greater(Lowest(client.GetComponent<PersonAnimator>(), Car.transform), Car.GetComponent<CarBody>().Skin.FloorHeight - 0.012f, "passenger");
        }

        [UnityTest]
        public IEnumerator The_foot_goes_to_the_pedal_that_is_pressed_and_the_selector_follows()
        {
            TestCity.ClearStreets();
            TestCity.Player.enabled = false;
            TestCity.Player.Camera.SetMode(CameraMode.Cabin);   // nobody animates a driver who is out of sight
            TestCity.Teleport(Map.Node(4, 2) + new Vector3(4.6f, 0f, 14f), 0f);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual('P', Cabin.Selector);
            Vector3 Foot() => Car.transform.InverseTransformPoint(Driver.Person.footR.position);
            float gas0 = Cabin.pedalGas.localEulerAngles.x;

            Car.SetInput(new VehicleInput { Throttle = 1f });
            yield return new WaitForSeconds(3.5f);
            Assert.AreEqual('D', Cabin.Selector);
            Assert.Greater(Driver.GasPress, 0.9f);
            Assert.Less(Driver.BrakePress, 0.01f);
            float onGas = Foot().x;
            Assert.Greater(Quaternion.Angle(Cabin.pedalGas.localRotation, Quaternion.identity), 8f, "the gas pedal did not move");

            Car.SetInput(new VehicleInput { Brake = 1f });
            yield return new WaitForSeconds(0.5f);
            Assert.Greater(Driver.BrakePress, 0.9f);
            Assert.Less(Driver.GasPress, 0.01f);
            Assert.Greater(Quaternion.Angle(Cabin.pedalBrake.localRotation, Quaternion.identity), 8f, "the brake pedal did not move");
            Assert.Less(Foot().x, onGas - 0.09f, "the foot did not move over to the brake");

            CarSkin skin = Car.GetComponent<CarBody>().Skin;
            Assert.AreEqual(skin.reverseOff, skin.reverse.sharedMaterial);
            yield return new WaitForSeconds(3f);
            Assert.AreEqual('R', Cabin.Selector);
            Assert.AreEqual(skin.reverseOn, skin.reverse.sharedMaterial, "white lamps must burn in reverse");
            Assert.IsTrue(skin.reverseGlare.enabled);
            Assert.Greater(Driver.GasPress, 0.9f, "backing up is done with the gas");

            Car.SetInput(new VehicleInput { Handbrake = true });
            yield return new WaitForSeconds(2f);
            Assert.Greater(Cabin.Handbrake01, 0.95f);
            Assert.Greater(Quaternion.Angle(Cabin.handbrake.localRotation, Quaternion.identity), 20f, "the lever did not go up");
            Assert.AreEqual('P', Cabin.Selector);
            Assert.AreEqual(skin.reverseOff, skin.reverse.sharedMaterial);
        }

        [UnityTest]
        public IEnumerator V_changes_the_camera_Q_the_wipers_and_K_flashes()
        {
            TestCity.ClearStreets();
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            InputSettings.BackgroundBehavior before = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Keyboard keys = InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            IEnumerator Tap(Key key)
            {
                InputSystem.QueueStateEvent(keys, new KeyboardState(key));
                yield return null;
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return null;
                yield return null;
            }
            CameraMode view = TestCity.Player.Camera.Mode;
            WiperMode wipers = TestCity.Player.Wipers.Mode;
            yield return Tap(Key.V);
            Assert.AreNotEqual(view, TestCity.Player.Camera.Mode, "V");
            Assert.AreEqual(wipers, TestCity.Player.Wipers.Mode);
            view = TestCity.Player.Camera.Mode;
            yield return Tap(Key.Q);
            Assert.AreEqual(view, TestCity.Player.Camera.Mode);
            Assert.AreNotEqual(wipers, TestCity.Player.Wipers.Mode, "Q");

            VehicleLights lights = TestCity.Player.Lights;
            Assert.IsFalse(lights.HeadlightsOn);
            yield return Tap(Key.K);
            int flashes = 0;
            bool lit = false;
            for (float t = 0f; t < 1.2f; t += Time.deltaTime)
            {
                if (lights.FlashLit && !lit) flashes++;
                lit = lights.FlashLit;
                if (lit) Assert.IsTrue(lights.Headlamps[0].enabled || flashes > 0);
                yield return null;
            }
            Assert.That(flashes, Is.InRange(1, 2));
            Assert.IsFalse(lights.HeadlightsOn, "flashing must not leave the lights on");
            Assert.IsFalse(lights.Headlamps[0].enabled);
            InputSystem.RemoveDevice(keys);
            InputSystem.settings.backgroundBehavior = before;
        }

        [UnityTest]
        public IEnumerator The_tank_runs_dry_and_a_canister_helps()
        {
            TestCity.ClearStreets();
            TestCity.Player.enabled = false;
            TestCity.Teleport(Map.Node(4, 2) + new Vector3(4.6f, 0f, 14f), 0f);
            var state = Car.GetComponent<VehicleState>();
            float full = state.Fuel;
            Car.SetInput(new VehicleInput { Throttle = 1f });
            yield return new WaitForSeconds(5f);
            float used = full - state.Fuel, km = Car.ForwardSpeed / 1000f;
            Debug.Log($"[Test] five seconds of full gas took {used:F2} l");
            Assert.Greater(used, 0.05f);
            state.Fuel = 0.001f;
            for (float t = 0f; t < 25f && !(state.OutOfFuel && Car.SpeedKmh < 4f); t += Time.deltaTime)
            {
                if (Car.SpeedKmh < 40f) Car.SetInput(new VehicleInput { Throttle = 1f, Handbrake = t > 6f });
                yield return null;
            }
            Car.SetInput(new VehicleInput { Handbrake = true });
            yield return new WaitForSeconds(2f);
            Car.SetInput(new VehicleInput { Throttle = 1f });
            yield return new WaitForSeconds(1.5f);
            Assert.IsTrue(state.OutOfFuel);
            Assert.IsFalse(Car.EngineOn);
            Assert.Less(Car.SpeedKmh, 3f, "a car without petrol must not drive");
            ServiceStation help = ServiceStation.Instance;
            Assert.IsTrue(help.NeedsHelp);
            int cash = EconomyManager.Instance.Cash;
            help.CallHelp();
            yield return new WaitForSeconds(8f);
            Assert.Greater(state.Fuel, 4f);
            Assert.Less(EconomyManager.Instance.Cash, cash);
            yield return new WaitForSeconds(2f);
            Assert.Greater(Car.SpeedKmh, 10f, "with petrol it drives again");
        }

        /// <summary>Pictures of the cabin for the eye; only when TAXI_SHOTS names a folder.</summary>
        [UnityTest, Timeout(200000)]
        public IEnumerator Pictures()
        {
            string folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("TAXI_SHOTS is not set");
            Directory.CreateDirectory(folder);
            TestCity.ClearStreets();
            TestCity.Player.enabled = false;
            GameObject.Find("HUD").GetComponent<Canvas>().gameObject.SetActive(false);
            TimeOfDay.Instance.Flowing = false;
            TimeOfDay.Instance.SetHour(12f);
            Camera cam = Camera.main;
            var target = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = target;
            IEnumerator Shot(string name, Vector3 eye, Vector3 at, float fov)
            {
                TestCity.Player.Camera.enabled = false;
                cam.nearClipPlane = 0.03f;
                cam.transform.position = Car.transform.TransformPoint(eye);
                cam.transform.LookAt(Car.transform.TransformPoint(at));
                cam.fieldOfView = fov;
                yield return null;
                yield return null;
                cam.Render();
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
                UnityEngine.Object.Destroy(image);
            }
            foreach (string id in new[] { "matiz", "lacetti", "phantom", "tahoe" })
            {
                Car.GetComponent<CarBody>().Wear(Garage.Instance.Catalogue.First(m => m.id == id));
                TestCity.Teleport(Map.Node(4, 2) + new Vector3(4.6f, 0f, 30f), 0f);
                CarBody b = Car.GetComponent<CarBody>();
                Vector3 In(float x, float y, float z) => b.CabinEye(new Vector3(x, y, z));
                foreach ((string name, VehicleInput input) in new[] { ("gas", new VehicleInput { Throttle = 1f, Handbrake = true }), ("brake", new VehicleInput { Throttle = 0.1f, Brake = 1f }) })
                {
                    Car.SetInput(input);
                    yield return new WaitForSeconds(0.6f);
                    Driver.Person.HeadHidden = true;
                    yield return Shot($"c_{id}_{name}", In(-0.1f, 0.98f, 0.05f), In(-0.34f, 0.35f, 0.55f), 62f);
                }
                yield return Shot($"c_{id}_console", In(-0.22f, 1.05f, -0.10f), In(0f, 0.62f, 0.22f), 50f);
                yield return Shot($"c_{id}_under", new Vector3(-2.2f, 0.12f, 2.6f), new Vector3(-0.3f, 0.35f, 0.4f), 45f);
                yield return Shot($"c_{id}_seat", In(-0.36f, 1.22f, -0.27f), In(-0.33f, 0.75f, 0.6f), 75f);
                Car.SetInput(new VehicleInput { Brake = 1f });
                yield return new WaitForSeconds(1f);
                yield return Shot($"c_{id}_reverse", new Vector3(-1.2f, 1.2f, -5.2f), new Vector3(0f, 0.75f, -1.5f), 34f);
                Car.SetInput(default);
            }
            cam.targetTexture = null;
        }
    }
}
