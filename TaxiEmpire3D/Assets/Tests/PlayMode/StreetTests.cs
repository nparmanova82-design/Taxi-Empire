using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.Audio;
using TaxiEmpire.City;
using TaxiEmpire.People;
using TaxiEmpire.Taxi;
using TaxiEmpire.Traffic;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace TaxiEmpire.Tests
{
    /// <summary>Checks 0.12: real cars in the traffic, flashing lights that clear the way, the station with its cashier, buses with numbers, engine voices.</summary>
    public sealed class StreetTests
    {
        private static VehicleController Car => TestCity.Car;
        private static CityMap Map => CityMap.Instance;
        private static TrafficManager Traffic => TrafficManager.Instance;

        [UnitySetUp]
        public IEnumerator LoadCity()
        {
            yield return TestCity.Load();
            TestCity.Player.enabled = false;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Time.timeScale = 1f;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Traffic_is_made_of_real_cars_with_numbers()
        {
            string[] kinds = Traffic.prefabs.Select(p => p.name).Distinct().ToArray();
            Assert.GreaterOrEqual(kinds.Length, 10);
            var ids = new HashSet<string>(global::TaxiEmpire.Vehicles.Garage.Instance.Catalogue.Select(c => "Npc_" + c.id)) { "Npc_tahoe" };
            foreach (string kind in kinds) Assert.IsTrue(ids.Contains(kind), kind + " is not a real model");
            int seen = Traffic.Cars.Where(c => c.bus == null).Select(c => c.engine).Distinct().Count();
            int plates = Traffic.Cars.Select(c => c.plates.sharedMesh.uv[0]).Distinct().Count();
            Debug.Log($"[Test] {Traffic.Cars.Count} cars of {seen} models, {plates} different numbers");
            Assert.GreaterOrEqual(seen, 7);
            Assert.GreaterOrEqual(plates, 8);
            Assert.AreEqual(4, Traffic.Buses.Select(b => b.bus.signs.sharedMesh.uv[0].y).Distinct().Count(), "every line shows its own number");
            yield return null;
        }

        /// <summary>Behind a car in the street the lights are flashed: it signals and leaves the street at the next corner.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator A_flashed_car_turns_left_or_right_out_of_the_way()
        {
            int left = 0, right = 0;
            var asked = new HashSet<NpcCar>();
            Time.timeScale = 3f;
            for (int round = 0; round < 80 && (left < 3 || right < 2); round++)
            {
                NpcCar ahead = Traffic.Cars.Where(c => c.bus == null && !asked.Contains(c) && !c.InJunction && !c.OnForecourt && !c.InMountains && c.Speed > 4f && c.ToEnd > 24f
                    && (left < 3 || OnlyRight(c))).OrderBy(c => c.Lane == round % 2 ? 0 : 1).FirstOrDefault();
                if (ahead == null)
                {
                    yield return new WaitForSeconds(1f);
                    continue;
                }
                asked.Add(ahead);
                TestCity.Teleport(ahead.Position - ahead.Forward * 11f, ahead.transform.eulerAngles.y);
                yield return new WaitForFixedUpdate();
                if (Traffic.Ahead(55f) != ahead) continue;
                (int ni, int nj) = CityMap.Step1(ahead.I, ahead.J, ahead.Dir);
                bool leftRoad = Map.HasRoad(ni, nj, (ahead.Dir + 3) & 3), rightRoad = Map.HasRoad(ni, nj, (ahead.Dir + 1) & 3);
                int dir = ahead.Dir;
                var lights = Car.GetComponent<VehicleLights>();
                lights.Flash(true);
                yield return null;
                lights.Flash(false);
                Assert.IsTrue(ahead.Yielding, "the driver ahead did not notice");
                if (leftRoad || rightRoad) Assert.AreEqual(leftRoad ? TurnKind.Left : TurnKind.Right, ahead.Turn);
                bool blinked = false;
                float sideways = 0f;
                Vector3 last = ahead.Position;
                for (float t = 0f; t < 90f && ahead.Yielding && !ahead.Crashed && ahead.gameObject.activeSelf; t += Time.deltaTime)
                {
                    blinked |= ahead.leftSignal.activeSelf || ahead.rightSignal.activeSelf;
                    sideways = Mathf.Max(sideways, Vector3.Distance(ahead.Position, last) - ahead.Speed * Time.deltaTime);
                    last = ahead.Position;
                    yield return null;
                }
                Assert.Less(sideways, 1.2f, "the car jumped");
                if (ahead.Crashed || !ahead.gameObject.activeSelf || ahead.Yielding) continue;
                Assert.IsTrue(blinked, "no signal before the turn");
                if (((ahead.Dir - dir) & 3) == 3) left++;
                else if (((ahead.Dir - dir) & 3) == 1) right++;
            }
            Debug.Log($"[Test] flashed cars: {left} went left, {right} went right");
            Assert.GreaterOrEqual(left, 3);
            Assert.GreaterOrEqual(right, 1, "nobody went right where there is no street to the left");
        }

        private static bool OnlyRight(NpcCar c)
        {
            (int i, int j) = CityMap.Step1(c.I, c.J, c.Dir);
            return !Map.HasRoad(i, j, (c.Dir + 3) & 3) && Map.HasRoad(i, j, (c.Dir + 1) & 3);
        }

        [UnityTest]
        public IEnumerator A_cashier_waves_from_the_shop_of_the_station()
        {
            Cashier[] all = UnityEngine.Object.FindObjectsByType<Cashier>(FindObjectsSortMode.None);
            Assert.AreEqual(Map.forecourts.Length, all.Length);
            Cashier one = all[0];
            Vector3 pump = ServiceStation.Instance.pumps.OrderBy(p => Vector3.Distance(p, one.transform.position)).First();
            Assert.Less(Vector3.Distance(pump, one.transform.position), 20f);
            TestCity.Teleport(pump, one.transform.eulerAngles.y + 90f);
            float waved = 0f;
            for (float t = 0f; t < 3f && waved == 0f; t += Time.deltaTime)
            {
                if (one.Waving) waved = t + 0.01f;
                yield return null;
            }
            Assert.Greater(waved, 0f);
        }

        /// <summary>Every car sounds different: loops of its own, without a click at the seam, an even loudness and a low rumble.</summary>
        [UnityTest]
        public IEnumerator Every_car_has_an_engine_voice_of_its_own()
        {
            var body = Car.GetComponent<CarBody>();
            var sounds = Car.GetComponent<VehicleAudio>();
            var clips = new HashSet<AudioClip>();
            foreach (VehicleDefinition model in global::TaxiEmpire.Vehicles.Garage.Instance.Catalogue)
            {
                Assert.Contains(model.id, EngineSound.Known.ToList());
                body.Wear(model);
                yield return null;
                yield return null;
                Assert.IsTrue(clips.Add(sounds.Engine.Idle), model.id + " borrows the engine of another car");
                foreach (AudioClip clip in new[] { sounds.Engine.Idle, sounds.Engine.Load })
                {
                    var data = new float[clip.samples];
                    clip.GetData(data, 0);
                    float rms = Mathf.Sqrt(data.Average(v => v * v)), step = 0f;
                    for (int k = 1; k < data.Length; k++) step = Mathf.Max(step, Mathf.Abs(data[k] - data[k - 1]));
                    Assert.That(rms, Is.InRange(0.1f, 0.4f), clip.name);
                    // small speakers play nothing below 250 Hz: part of the voice has to be above it
                    float low = 0f, high = 0f, k250 = 1f - Mathf.Exp(-2f * Mathf.PI * 250f / clip.frequency);
                    foreach (float v in data)
                    {
                        low += (v - low) * k250;
                        high += (v - low) * (v - low);
                    }
                    Assert.Greater(Mathf.Sqrt(high / data.Length) / rms, 0.4f, clip.name + " cannot be heard on a phone");
                    Assert.LessOrEqual(Mathf.Abs(data[0] - data[^1]), step * 1.05f + 0.02f, clip.name + " clicks");
                    string folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
                    if (!string.IsNullOrEmpty(folder)) SaveWav(Path.Combine(folder, clip.name + ".wav"), data, clip.frequency);
                }
            }
            yield return new WaitForSeconds(2f);
            Assert.Greater(UnityEngine.Object.FindAnyObjectByType<TrafficSound>().Sounding, 0, "the traffic is silent");
        }

        private static void SaveWav(string path, float[] data, int rate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var w = new BinaryWriter(File.Create(path));
            w.Write("RIFF".ToCharArray()); w.Write(36 + data.Length * 2); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(data.Length * 2);
            foreach (float v in data) w.Write((short)(Mathf.Clamp(v, -1f, 1f) * 32000f));
        }

        /// <summary>Drives into the side of every kind of traffic car: windows burst, a door comes off, and the next time the car is whole.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator Crashes_break_windows_and_tear_doors_off()
        {
            string folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            bool look = !string.IsNullOrEmpty(folder);
            if (look) Directory.CreateDirectory(folder);
            foreach (NpcCar c in Traffic.Cars.ToArray()) c.gameObject.SetActive(false);
            Traffic.enabled = false;
            TestCity.Player.Camera.enabled = false;
            TimeOfDay.Instance.Flowing = false;
            TimeOfDay.Instance.SetHour(11f);
            Vector3 place = Map.Node(4, 2) + new Vector3(0f, 0f, 45f);
            foreach (GameObject prefab in Traffic.prefabs.Distinct())
            {
                NpcCar npc = UnityEngine.Object.Instantiate(prefab, place, Quaternion.Euler(0f, 90f, 0f)).GetComponent<NpcCar>();
                yield return new WaitForFixedUpdate();
                TestCity.Teleport(place + new Vector3(0.3f, 0f, -8f), 0f);
                yield return new WaitForFixedUpdate();
                Car.Body.linearVelocity = Vector3.forward * 14f;
                yield return new WaitForSeconds(0.9f);
                var wreck = npc.GetComponent<NpcWreck>();
                var own = Car.GetComponent<CarDents>();
                Debug.Log($"[Test] {prefab.name}: dent {wreck.Depth * 100f:F0} cm, {wreck.PanesBroken} panes, {wreck.DoorsLost} doors; own car {own.PanesBroken} panes, {own.DoorsLost} doors");
                if (look)
                {
                    TestCity.Teleport(place + new Vector3(12f, 0f, -14f), 0f);
                    yield return null;
                    Transform n = npc.transform;
                    Vector3 middle = n.position + Vector3.up * 0.7f;
                    float hitSide = Mathf.Sign(n.InverseTransformPoint(place + Vector3.back * 9f).x);
                    yield return Look(folder, "w_" + prefab.name, n.TransformPoint(new Vector3(hitSide * 4.4f, 1.9f, 2.2f)), middle, 50f);
                }
                Assert.Greater(wreck.Depth, 0.05f, prefab.name);
                Assert.GreaterOrEqual(wreck.PanesBroken, 1, prefab.name);
                Assert.GreaterOrEqual(wreck.DoorsLost, 1, prefab.name);
                wreck.Restore();
                Assert.AreEqual(0, wreck.DoorsLost);
                Assert.IsFalse(wreck.shell.sharedMesh.name.Contains("Dented"));
                UnityEngine.Object.Destroy(npc.gameObject);
                Car.GetComponent<VehicleState>().Condition = 0.5f;
                Car.GetComponent<VehicleState>().Condition = 1f;
                Assert.AreEqual(0, own.PanesBroken, "the repair left windows broken");
                yield return null;
            }
        }

        /// <summary>The player's own doors: a very hard crash tears one off, and the repair brings it back.</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator A_hard_crash_tears_a_door_off_the_players_car()
        {
            string folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            foreach (NpcCar c in Traffic.Cars.ToArray()) c.gameObject.SetActive(false);
            Traffic.enabled = false;
            Vector3 place = Map.Node(4, 2) + new Vector3(0f, 0f, 45f);
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = place + Vector3.up;
            wall.transform.localScale = new Vector3(1.2f, 2f, 1.2f);
            TestCity.Teleport(place + new Vector3(0f, 0f, -7f), 90f);   // slides sideways into a post
            yield return new WaitForFixedUpdate();
            Car.Body.linearVelocity = Vector3.forward * 17f;
            yield return new WaitForSeconds(0.8f);
            var own = Car.GetComponent<CarDents>();
            Debug.Log($"[Test] own car: dent {own.Depth * 100f:F0} cm, {own.PanesBroken} panes, {own.DoorsLost} doors");
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
                TestCity.Player.Camera.enabled = false;
                UnityEngine.Object.Destroy(wall);
                Transform t = Car.transform;
                yield return Look(folder, "own_door", t.TransformPoint(new Vector3(-4.4f, 1.9f, 2.2f)), t.position + Vector3.up * 0.7f, 50f);
            }
            Assert.GreaterOrEqual(own.DoorsLost, 1);
            Assert.GreaterOrEqual(own.PanesBroken, 1);
            var state = Car.GetComponent<VehicleState>();
            state.Condition = 0.5f;
            state.Condition = 1f;
            Assert.AreEqual(0, own.DoorsLost, "the repair did not bring the door back");
        }

        [UnityTest, Timeout(200000)]
        public IEnumerator The_drivers_window_goes_down_in_every_car()
        {
            string folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            bool look = !string.IsNullOrEmpty(folder);
            if (look) Directory.CreateDirectory(folder);
            TimeOfDay.Instance.Flowing = false;
            TimeOfDay.Instance.SetHour(11f);
            var body = Car.GetComponent<CarBody>();
            var window = Car.GetComponent<PowerWindow>();
            foreach (VehicleDefinition model in global::TaxiEmpire.Vehicles.Garage.Instance.Catalogue)
            {
                body.Wear(model);
                yield return null;
                Assert.IsTrue(window.Fitted, model.id + " has no window to open");
                float high = window.Pane.localBounds.size.y;
                Assert.Greater(high, 0.2f, model.id);
                window.Toggle();
                yield return new WaitForSeconds(1.3f);
                Assert.Less(window.Pane.localBounds.size.y, high * 0.8f, model.id + ": it does not move");
                if (look && model.id is "matiz" or "nexia2" or "gentra" or "mercedes_s" or "tahoe")
                {
                    TestCity.Player.Camera.enabled = false;
                    Transform t = Car.transform;
                    yield return Look(folder, "p_" + model.id + "_half", t.TransformPoint(new Vector3(-3.2f, 1.5f, 1.4f)), t.TransformPoint(new Vector3(-0.6f, 1.05f, 0f)), 42f);
                    TestCity.Player.Camera.enabled = true;
                }
                yield return new WaitForSeconds(1.6f);
                Assert.AreEqual(1f, window.Open, 0.001f, model.id);
                Assert.Less(window.Pane.GetComponent<MeshFilter>().sharedMesh.vertexCount == 0 ? 0f : window.Pane.localBounds.size.y, 0.12f, model.id + ": glass left in the frame");
                if (look && model.id is "matiz" or "nexia2" or "mercedes_s")
                {
                    TestCity.Player.Camera.SetMode(TaxiEmpire.Player.CameraMode.Cabin);
                    yield return new WaitForSeconds(0.6f);
                    yield return Look(folder, "p_" + model.id + "_open", null, Vector3.zero, 0f);
                    TestCity.Player.Camera.SetMode(TaxiEmpire.Player.CameraMode.Chase);
                }
            }
        }

        /// <summary>One picture; without a place it is what the player sees.</summary>
        private static IEnumerator Look(string folder, string name, Vector3? eye, Vector3 at, float fov)
        {
            Camera cam = Camera.main;
            if (eye != null)
            {
                cam.transform.position = eye.Value;
                cam.transform.LookAt(at);
                cam.fieldOfView = fov;
                yield return null;
            }
            var target = new RenderTexture(1200, 675, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = target;
            cam.Render();
            RenderTexture.active = target;
            var image = new Texture2D(1200, 675, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1200, 675), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(folder, name + ".jpg"), image.EncodeToJPG(88));
            UnityEngine.Object.Destroy(image);
            UnityEngine.Object.Destroy(target);
        }

        /// <summary>Pictures for the eye; only when TAXI_SHOTS names a folder.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator Pictures()
        {
            string folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("TAXI_SHOTS is not set");
            Directory.CreateDirectory(folder);
            GameObject.Find("HUD").SetActive(false);
            TimeOfDay.Instance.Flowing = false;
            TimeOfDay.Instance.SetHour(11f);
            Camera cam = Camera.main;
            TestCity.Player.Camera.enabled = false;
            var target = new RenderTexture(1200, 675, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = target;
            IEnumerator Shot(string name, Vector3 eye, Vector3 at, float fov = 50f)
            {
                cam.transform.position = eye;
                cam.transform.LookAt(at);
                cam.fieldOfView = fov;
                yield return null;
                yield return null;
                cam.Render();
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(folder, name + ".jpg"), image.EncodeToJPG(88));
                UnityEngine.Object.Destroy(image);
            }
            Cashier one = UnityEngine.Object.FindObjectsByType<Cashier>(FindObjectsSortMode.None)[0];
            Transform c = one.transform;
            Vector3 origin = c.position - c.rotation * new Vector3(-6f, 0f, -6.85f);
            Quaternion home = c.rotation;
            Vector3 P(float x, float y, float z) => origin + home * new Vector3(x, y, z);
            TestCity.Teleport(P(6.2f, 0f, 9f), c.eulerAngles.y + 180f);
            yield return new WaitForSeconds(4f);
            foreach (float hour in new[] { 11f, 21.5f })
            {
                TimeOfDay.Instance.SetHour(hour);
                yield return new WaitForSeconds(1f);
                string n = hour < 12f ? "day" : "night";
                yield return Shot("s_station_" + n, P(17f, 3.4f, 27f), P(-1f, 1.8f, 0f), 52f);
                yield return Shot("s_pump_" + n, P(1.2f, 1.6f, 8.6f), P(4.2f, 1.2f, 5f), 48f);
                yield return Shot("s_shop_" + n, P(-1.5f, 1.65f, 0.6f), P(-3.4f, 1.35f, -7f), 62f);
                yield return Shot("s_cashier_" + n, P(-4.6f, 1.6f, -3.0f), P(-6f, 1.35f, -6.85f), 46f);
            }
            TimeOfDay.Instance.SetHour(11f);
            NpcCar bus = Traffic.Buses.OrderBy(b => Vector3.Distance(b.Position, Car.transform.position)).First();
            TestCity.Teleport(bus.Position - bus.Forward * 30f, bus.transform.eulerAngles.y);
            yield return new WaitForSeconds(0.6f);
            Time.timeScale = 0.01f;
            Transform t = bus.transform;
            yield return Shot("s_bus_front", t.TransformPoint(new Vector3(3.6f, 1.9f, 9.5f)), t.TransformPoint(new Vector3(0f, 1.5f, 1f)), 48f);
            yield return Shot("s_bus_rear", t.TransformPoint(new Vector3(-3.6f, 2f, -10f)), t.TransformPoint(new Vector3(0f, 1.5f, -1f)), 48f);
            Time.timeScale = 1f;
            foreach (string kind in Traffic.prefabs.Select(p => p.name).Distinct().ToArray())
            {
                NpcCar npc = Traffic.Cars.Where(q => q.name.StartsWith(kind + "(")).OrderBy(q => Vector3.Distance(q.Position, Car.transform.position)).FirstOrDefault();
                if (npc == null) continue;
                TestCity.Teleport(npc.Position - npc.Forward * 24f, npc.transform.eulerAngles.y);
                yield return new WaitForSeconds(0.5f);
                Time.timeScale = 0.01f;
                yield return Shot("t_" + kind + "_f", npc.transform.TransformPoint(new Vector3(2.4f, 1.4f, 5.6f)), npc.transform.TransformPoint(new Vector3(0f, 0.7f, 0f)), 46f);
                yield return Shot("t_" + kind + "_r", npc.transform.TransformPoint(new Vector3(-2.4f, 1.5f, -5.6f)), npc.transform.TransformPoint(new Vector3(0f, 0.7f, 0f)), 46f);
                Time.timeScale = 1f;
            }
            cam.targetTexture = null;
        }
    }
}
