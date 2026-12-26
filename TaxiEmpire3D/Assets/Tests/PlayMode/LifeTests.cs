using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.City;
using TaxiEmpire.People;
using TaxiEmpire.Traffic;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace TaxiEmpire.Tests
{
    /// <summary>Checks the life added in 0.11: buses and their stops, queues at the pumps, cars in the mountains, boats, and the wider country.</summary>
    public sealed class LifeTests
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

        private static void ToSpur(float metres)
        {
            var at = new RoadPoint(CityMap.SpurI, CityMap.SpurJ, 1, metres);
            Vector3 p = Map.Lane(at, 8.6f, out Vector3 along);   // on the verge, out of everybody's way
            TestCity.Teleport(p + Vector3.up * 0.1f, Quaternion.LookRotation(along).eulerAngles.y);
        }

        [UnityTest, Timeout(200000)]
        public IEnumerator Buses_go_from_stop_to_stop()
        {
            Assert.GreaterOrEqual(Map.busStops.Length, 30);
            foreach (RoadPoint stop in Map.busStops) Assert.IsTrue(Map.HasRoad(stop.I, stop.J, stop.Dir), "a stop without a street");
            Assert.AreEqual(Bus.Lines.Length * Traffic.busesPerLine, Traffic.Buses.Count);
            var served = new Dictionary<NpcCar, HashSet<(int, int, int)>>();
            float farOff = 0f;
            Time.timeScale = 6f;
            for (float t = 0f; t < 150f; t += Time.deltaTime)
            {
                foreach (NpcCar car in Traffic.Buses)
                {
                    if (!served.TryGetValue(car, out var set)) served[car] = set = new HashSet<(int, int, int)>();
                    if (!car.bus.Boarding) continue;
                    if (set.Add((car.I, car.J, car.Dir)))
                    {
                        RoadPoint stop = Map.busStops.First(s => (s.I, s.J, s.Dir) == (car.I, car.J, car.Dir));
                        farOff = Mathf.Max(farOff, Vector3.Distance(car.Position, Map.Position(stop, JunctionPaths.OuterLane)));
                    }
                }
                yield return null;
            }
            int[] counts = served.Values.Select(s => s.Count).ToArray();
            Debug.Log($"[Test] stops served in 150 s: {string.Join(", ", counts)}; {farOff:F1} m off at worst");
            Assert.Less(farOff, 2.2f, "a bus stopped away from its stop");
            Assert.GreaterOrEqual(counts.Count(c => c >= 2), Traffic.Buses.Count - 1, "buses do not get on: " + string.Join(", ", counts));
        }

        [UnityTest, Timeout(200000)]
        public IEnumerator People_get_on_the_bus()
        {
            var crowd = UnityEngine.Object.FindAnyObjectByType<BusStopCrowd>();
            NpcCar bus = Traffic.Buses[0];
            RoadPoint stop = Bus.Stretches(0).SelectMany(w => Map.busStops.Where(s => (s.I, s.J, s.Dir) == w)).First();
            int index = Array.IndexOf(Map.busStops, stop);
            TestCity.Teleport(Map.Position(stop, 4.4f) - CityMap.Direction(stop.Dir) * 26f - CityMap.RightOf(stop.Dir) * 9.2f, stop.Dir * 90f + 180f);
            yield return new WaitForSeconds(1f);
            int waiting = crowd.Waiting(index);
            Assert.Greater(waiting, 0, "nobody waits at the stop");
            bus.Place(Map, new RoadPoint(stop.I, stop.J, stop.Dir, 12f), 1, 5f, new System.Random(1));
            float until = Time.time + 25f;
            while (!bus.bus.Boarding && Time.time < until) yield return null;
            Assert.IsTrue(bus.bus.Boarding, "the bus did not stop");
            yield return new WaitForSeconds(1.5f);
            Assert.Greater(Vector3.Distance(bus.bus.doors[0].localPosition, bus.transform.InverseTransformPoint(bus.bus.Door(0))), 0.5f, "the door did not open");
            yield return new WaitForSeconds(6f);
            Assert.AreEqual(0, crowd.Waiting(index), "they did not get on");
        }

        [UnityTest, Timeout(200000)]
        public IEnumerator Cars_queue_at_the_pumps_fill_up_and_leave()
        {
            Assert.AreEqual(6, Map.forecourts.Length);
            Forecourt station = Map.forecourts[0];
            Vector3 way = CityMap.Direction(station.road.Dir);
            Vector3 middle = (station.path[0] + station.path[^1]) / 2f;
            TestCity.Teleport(middle - CityMap.RightOf(station.road.Dir) * 9f, Quaternion.LookRotation(-way).eulerAngles.y);
            int longest = 0, left = 0, filled = 0;
            float closest = float.MaxValue;
            var there = new HashSet<NpcCar>();
            var fuelled = new HashSet<NpcCar>();
            Time.timeScale = 4f;
            for (float t = 0f; t < 140f; t += Time.deltaTime)
            {
                NpcCar[] now = Traffic.Cars.Where(c => c.OnForecourt && c.Visit == station).ToArray();
                longest = Mathf.Max(longest, now.Length);
                foreach (NpcCar car in there)
                    if (!car.OnForecourt && car.isActiveAndEnabled && !car.Crashed) left++;
                there = new HashSet<NpcCar>(now);
                foreach (NpcCar car in now)
                {
                    if (car.Fuelling && fuelled.Add(car)) filled++;
                    foreach (NpcCar other in now)
                        if (other != car) closest = Mathf.Min(closest, Vector3.Distance(car.Position, other.Position));
                    Assert.Less(Vector3.Distance(car.Position, station.At(car.Visited, out _)), 0.6f, "off the way through the station");
                }
                yield return null;
            }
            Debug.Log($"[Test] queue up to {longest}, {filled} filled up, {left} drove off, never nearer than {closest:F1} m");
            Assert.GreaterOrEqual(longest, 2, "there is no queue");
            Assert.LessOrEqual(longest, 5, "the queue is not small");
            Assert.GreaterOrEqual(filled, 2);
            Assert.GreaterOrEqual(left, 2, "nobody gets back onto the street");
            Assert.Greater(closest, 3.6f, "cars drive into each other");
        }

        [UnityTest, Timeout(200000)]
        public IEnumerator Cars_drive_in_the_mountains_both_ways()
        {
            Assert.Greater(Map.SpurLength, 1900f, "the mountain road should be about twice as long as before");
            ToSpur(Map.SpurLength * 0.55f);
            Time.timeScale = 5f;
            var ways = new HashSet<int>();
            float worst = 0f, fastest = 0f;
            int most = 0;
            bool round = false, down = false;
            NpcCar scout = null, home = null;
            for (float t = 0f; t < 150f; t += Time.deltaTime)
            {
                NpcCar[] up = Traffic.Cars.Where(c => c.InMountains && !c.Crashed).ToArray();
                most = Mathf.Max(most, up.Length);
                foreach (NpcCar car in up)
                {
                    if (!car.InJunction) ways.Add(car.Dir);
                    float at = Map.NearestSpur(car.Position, out float off);
                    if (at < Map.SpurLength - 20f && at > 12f)
                    {
                        worst = Mathf.Max(worst, Mathf.Abs(car.Position.y - Map.SpurAt(at, out _).y));
                        Assert.Less(off, 5.2f, $"a car left the mountain road at {at:F0} m");
                    }
                    fastest = Mathf.Max(fastest, car.Speed);
                }
                if (t > 20f && scout == null)
                {
                    // near the top: must go round the camp's circle and come down again
                    ToSpur(Map.SpurLength - 150f);
                    scout = up.FirstOrDefault(c => c.Dir == 1 && !c.InJunction);
                    if (scout != null) scout.Place(Map, new RoadPoint(CityMap.SpurI, CityMap.SpurJ, 1, Map.SpurLength - 80f), 1, 7f, new System.Random(3));
                }
                if (scout != null && scout.Dir == 3 && scout.InMountains && !scout.InJunction) round = true;
                if (round && home == null)
                {
                    ToSpur(90f);
                    home = scout;
                    home.Place(Map, new RoadPoint(CityMap.SpurI + 1, CityMap.SpurJ, 3, Map.SpurLength - 70f), 1, 7f, new System.Random(4));
                }
                if (home != null && !home.InMountains && !home.InJunction) down = true;
                if (down && t > 60f) break;
                yield return null;
            }
            Debug.Log($"[Test] {most} cars on the mountain road, {worst:F2} m off its surface at worst, up to {fastest * 3.6f:F0} km/h");
            Assert.GreaterOrEqual(most, 5);
            Assert.AreEqual(2, ways.Count, "traffic goes one way only");
            Assert.Less(worst, 0.6f);
            Assert.IsTrue(round, "nobody turns round at the camp");
            Assert.IsTrue(down, "nobody comes back into the city");
        }

        [UnityTest]
        public IEnumerator Boats_pass_under_the_bridges_and_stay_on_the_water()
        {
            var river = UnityEngine.Object.FindAnyObjectByType<RiverLife>();
            Assert.GreaterOrEqual(river.crafts.Count(c => c.body.name.StartsWith("Boat")), 6);
            Assert.GreaterOrEqual(river.crafts.Count(c => c.rider != null), 4);
            float south = Map.Node(0, CityMap.RiverRow).z + CityMap.JunctionHalf, north = Map.Node(0, CityMap.RiverRow + 1).z - CityMap.JunctionHalf, middle = (south + north) / 2f;
            foreach (RiverLife.Lane lane in river.lanes)
                foreach (Vector3 p in lane.points)
                {
                    Assert.IsTrue(p.z > south + 2f && p.z < north - 2f, $"a lane runs into the quay at {p}");
                    for (int i = 0; i < Map.nodes; i++)
                        if (Map.HasRoad(i, CityMap.RiverRow, 0) && Mathf.Abs(p.x - Map.Node(i, 0).x) < 13f)
                            foreach (float pier in new[] { -10.37f, 10.37f }) Assert.Greater(Mathf.Abs(p.z - middle - pier), 2.2f, $"a lane runs into a pier at {p}");
                }
            TestCity.Teleport(Map.Node(6, CityMap.RiverRow) + new Vector3(4.6f, 0f, 38f), 0f);
            yield return null;
            Vector3[] before = river.crafts.Select(c => c.body.position).ToArray();
            yield return new WaitForSeconds(2f);
            int moving = river.crafts.Where((c, k) => c.body.gameObject.activeSelf && Vector3.Distance(c.body.position, before[k]) > 5f).Count();
            Assert.GreaterOrEqual(moving, 6);
        }

        [UnityTest]
        public IEnumerator The_country_has_fields_and_higher_mountains()
        {
            Assert.IsTrue(Physics.Raycast(new Vector3(1838f, 900f, 590f), Vector3.down, out RaycastHit peak, 1200f));
            Debug.Log($"[Test] the highest peak: {peak.point.y:F0} m");
            Assert.Greater(peak.point.y, 180f);
            int on = 0;
            foreach (float z in new[] { 100f, 350f, 500f })
                if (Physics.Raycast(new Vector3(800f, 300f, z), Vector3.down, out RaycastHit ground, 400f) && ground.point.y < 14f) on++;
            Assert.AreEqual(3, on, "the fields are not flat");
            // a car can climb the steepest stretch
            float steepest = 0f;
            for (float t = 20f; t < Map.SpurLength - 20f; t += 10f)
                steepest = Mathf.Max(steepest, Mathf.Abs(Map.SpurAt(t + 10f, out _).y - Map.SpurAt(t, out _).y) / 10f);
            Debug.Log($"[Test] steepest stretch {steepest * 100f:F1} %");
            Assert.Less(steepest, 0.13f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator People_look_different_and_have_real_faces_close_up()
        {
            PersonAnimator[] all = UnityEngine.Object.FindObjectsByType<PersonAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(p => p.near.Length > 0).ToArray();
            Assert.Greater(all.Length, 10);
            var seen = new HashSet<(string, string)>();
            foreach (PersonAnimator p in all)
            {
                Assert.AreEqual(6, p.near.Length);
                Assert.AreEqual(6, p.far.Length);
                for (int k = 0; k < 6; k++)
                {
                    Assert.Greater(p.near[k].triangles.Length / 3, 9000, "a face without details");
                    Assert.Less(p.far[k].triangles.Length / 3, 8000, "too heavy for a crowd");
                    Assert.AreEqual(p.near[k].bindposes.Length, p.far[k].bindposes.Length);
                }
                seen.Add((((SkinnedMeshRenderer)p.skin).sharedMesh.name, p.skin.sharedMaterial.name));
            }
            Assert.Greater(seen.Count, all.Length / 3, "everybody looks the same");
            // walking up to somebody brings the real face, walking away takes it off again
            PersonAnimator one = UnityEngine.Object.FindObjectsByType<Pedestrian>(FindObjectsSortMode.None).First().GetComponent<PersonAnimator>();
            TestCity.Player.Camera.enabled = false;
            Camera cam = Camera.main;
            cam.targetTexture = new RenderTexture(64, 64, 16);
            foreach ((float d, bool full) in new[] { (3f, true), (30f, false) })
            {
                for (int k = 0; k < 4; k++)
                {
                    cam.transform.position = one.head.position + one.transform.forward * d;
                    cam.transform.LookAt(one.head);
                    cam.Render();
                    yield return null;
                }
                Assert.AreEqual(full, one.Detailed, $"at {d} m");
            }
        }

        /// <summary>Faces for the eye; only when TAXI_SHOTS names a folder.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator Faces()
        {
            string folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("TAXI_SHOTS is not set");
            Directory.CreateDirectory(folder);
            GameObject.Find("HUD").GetComponent<Canvas>().gameObject.SetActive(false);
            TimeOfDay.Instance.Flowing = false;
            TimeOfDay.Instance.SetHour(10f);
            Camera cam = Camera.main;
            TestCity.Player.Camera.enabled = false;
            var target = new RenderTexture(1600, 800, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = target;
            IEnumerator Shot(string name, Vector3 eye, Vector3 at, float fov)
            {
                cam.transform.position = eye;
                cam.transform.LookAt(at);
                cam.fieldOfView = fov;
                cam.nearClipPlane = 0.05f;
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
            GameObject[] prefabs = UnityEngine.Object.FindAnyObjectByType<BusStopCrowd>().prefabs;
            Material[] outfits = PedestrianManager.Instance.outfits;
            Vector3 place = Map.Position(new RoadPoint(4, 2, 0, 40f), 10.5f);
            place.y = CityMap.WalkHeight;
            Vector3 along = CityMap.Direction(0), face = -CityMap.RightOf(0);
            GameObject.Find("StreetLife").GetComponent<PedestrianManager>().enabled = false;
            var row = new List<PersonAnimator>();
            for (int k = 0; k < 12; k++)
            {
                PersonAnimator p = UnityEngine.Object.Instantiate(prefabs[k % 2], place + along * (0.75f * (k - 5.5f)), Quaternion.LookRotation(face)).GetComponent<PersonAnimator>();
                p.SetOutfit(outfits[(k * 3 + k / 8) % 8]);
                p.SetLook(k / 2);
                row.Add(p);
            }
            Vector3 up = Vector3.up;
            yield return Shot("p_all", place + face * 7f + up * 1.4f, place + up * 0.95f, 36f);
            yield return Shot("p_far", place + face * 15f + up * 1.4f, place + up * 0.95f, 60f);
            for (int g = 0; g < 4; g++)
            {
                Vector3 c = place + along * (0.75f * (g * 3 - 4.5f)) + up * 1.62f;
                yield return Shot("p_near" + g, c + face * 1.55f + up * 0.05f, c, 36f);
            }
            // drivers and passengers where they sit
            TestCity.Teleport(Map.Node(4, 2) + new Vector3(4.6f, 0f, 30f), 0f);
            yield return new WaitForSeconds(0.5f);
            yield return Shot("p_driver", Car.transform.TransformPoint(new Vector3(-0.9f, 1.35f, 2.4f)), Car.transform.TransformPoint(new Vector3(-0.35f, 1.1f, 0f)), 34f);
            foreach (string kind in new[] { "Npc_spark", "Npc_cobalt", "Npc_gentra" })
            {
                NpcCar npc = Traffic.Cars.Where(c => c.name.StartsWith(kind) && c.isActiveAndEnabled).OrderBy(c => Vector3.Distance(c.Position, Car.transform.position)).FirstOrDefault();
                if (npc != null) yield return Shot("p_" + kind, npc.transform.TransformPoint(new Vector3(-2.6f, 1.45f, 1.3f)), npc.transform.TransformPoint(new Vector3(-0.35f, 1.1f, 0f)), 34f);
            }
            cam.targetTexture = null;
        }

        /// <summary>Pictures for the eye; only when TAXI_SHOTS names a folder.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator Pictures()
        {
            string folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("TAXI_SHOTS is not set");
            Directory.CreateDirectory(folder);
            GameObject.Find("HUD").GetComponent<Canvas>().gameObject.SetActive(false);
            TimeOfDay.Instance.Flowing = false;
            TimeOfDay.Instance.SetHour(11f);
            Camera cam = Camera.main;
            TestCity.Player.Camera.enabled = false;
            var target = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = target;
            IEnumerator Shot(string name, Vector3 eye, Vector3 at, float fov = 55f)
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
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
                UnityEngine.Object.Destroy(image);
            }
            // a bus at a stop
            RoadPoint stop = Map.busStops[0];
            Vector3 way = CityMap.Direction(stop.Dir), side = CityMap.RightOf(stop.Dir), kerb = Map.Position(stop, 4.4f);
            TestCity.Teleport(kerb - way * 28f - side * 9f, stop.Dir * 90f + 180f);
            NpcCar bus = Traffic.Buses[0];
            bus.Place(Map, new RoadPoint(stop.I, stop.J, stop.Dir, 12f), 1, 5f, new System.Random(1));
            cam.transform.position = kerb + way * 12f + Vector3.up * 2f;
            float until = Time.time + 20f;
            while (!bus.bus.Boarding && Time.time < until) yield return null;
            yield return new WaitForSeconds(1.2f);
            yield return Shot("bus_front", kerb + way * 12f - side * 4f + Vector3.up * 2.1f, kerb + Vector3.up * 1.4f);
            yield return Shot("bus_stop", kerb + way * 7.5f + side * 5.6f + Vector3.up * 2f, kerb + side * 2.2f - way * 1.5f + Vector3.up * 1.3f, 62f);
            // the queue
            Forecourt station = Map.forecourts[0];
            Vector3 pump = station.At(station.pump, out Vector3 ahead);
            TestCity.Teleport(pump + ahead * 20f + Vector3.Cross(Vector3.up, ahead) * 30f, 0f);
            yield return new WaitForSeconds(8f);
            Vector3 street = (station.path[0] + station.path[^1]) / 2f;
            yield return Shot("queue", street + Vector3.up * 5f, pump + Vector3.up, 60f);
            yield return Shot("queue2", pump - Vector3.Cross(Vector3.up, ahead) * -13f - ahead * 16f + Vector3.up * 2.4f, pump - ahead * 4f + Vector3.up, 60f);
            // the tuning centre
            TuningCentre centre = TuningCentre.Instance;
            Vector3 bay = centre.Bay(1, out Vector3 into);
            TestCity.Teleport(bay, Quaternion.LookRotation(into).eulerAngles.y);
            yield return new WaitForSeconds(0.5f);
            yield return Shot("tuning_out", bay - into * 34f + Vector3.up * 4f, bay + Vector3.up * 2.4f, 58f);
            yield return Shot("tuning_in", bay - into * 9f + Vector3.up * 1.9f + Vector3.Cross(Vector3.up, into) * 1.6f, bay + Vector3.up * 1f, 62f);
            // the river
            var river = UnityEngine.Object.FindAnyObjectByType<RiverLife>();
            foreach ((int k, string name, Vector3 from) in new[] { (0, "ship", new Vector3(7f, 3f, 7f)), (4, "boat", new Vector3(4.5f, 2.4f, 5f)), (8, "jetski", new Vector3(2.6f, 1.6f, 3f)), (8, "jetski_back", new Vector3(-3f, 2.2f, -6f)) })
            {
                Transform b = river.crafts[k].body;
                cam.transform.position = river.lanes[river.crafts[k].lane].At(river.crafts[k].start + river.crafts[k].speed * Time.time, out _);
                TestCity.Player.Camera.enabled = false;
                yield return null;
                yield return new WaitForSeconds(0.4f);
                yield return null;
                yield return Shot(name, b.TransformPoint(from), b.position + Vector3.up * 0.9f, 50f);
            }
            yield return Shot("river", new Vector3(Map.Node(6, 0).x - 40f, 6f, Map.Node(0, CityMap.RiverRow).z + 12f), new Vector3(Map.Node(4, 0).x - 60f, -3f, Map.Node(0, CityMap.RiverRow).z + 45f), 65f);
            // fields and mountains
            float length = Map.SpurLength;
            (string name, float at)[] stages = { ("field1", 150f), ("field2", 300f), ("field3", 440f), ("foot", 640f), ("climb", 1000f), ("upper", 1500f) };
            foreach ((string name, float at) in stages)
            {
                ToSpur(at);
                yield return new WaitForSeconds(0.6f);
                Vector3 p = Map.SpurAt(at, out Vector3 on);
                yield return Shot(name, p + Vector3.up * 2.6f, p + on * 40f + Vector3.up * 3f, 62f);
            }
            Vector3 mid = Map.SpurAt(300f, out Vector3 dir);
            yield return Shot("fields_air", mid + Vector3.up * 60f - dir * 80f, mid + dir * 120f, 62f);
            Vector3 view = Map.SpurAt(Map.NearestSpur(new Vector3(1402f, 0f, 634f), out _), out _);
            yield return Shot("overlook", view + Vector3.up * 5f, new Vector3(700f, 0f, 420f), 62f);
            Vector3 deck = Map.SpurAt(Map.NearestSpur(new Vector3(1372f, 0f, 212f), out _), out Vector3 along);
            yield return Shot("viaduct", deck + Vector3.Cross(Vector3.up, along) * 90f + Vector3.up * 14f, deck - Vector3.up * 8f, 60f);
            Vector3 top = Map.SpurAt(length, out Vector3 last);
            yield return Shot("camp", top - last * 45f + Vector3.up * 9f, top + last * 12f, 62f);
            yield return Shot("air", new Vector3(1000f, 330f, -120f), new Vector3(1480f, 60f, 480f), 62f);
            cam.targetTexture = null;
        }
    }
}
