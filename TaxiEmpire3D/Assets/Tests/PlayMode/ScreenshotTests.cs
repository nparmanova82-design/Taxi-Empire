using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.City;
using TaxiEmpire.Core;
using TaxiEmpire.Economy;
using TaxiEmpire.People;
using TaxiEmpire.Player;
using TaxiEmpire.Taxi;
using TaxiEmpire.Traffic;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace TaxiEmpire.Tests
{
    /// <summary>Saves pictures of the running game. Runs only when TAXI_SHOTS names an output folder; TAXI_ONLY picks shots by prefix.</summary>
    public sealed class ScreenshotTests
    {
        private string folder;
        private string[] only;
        private Camera cam;
        private RenderTexture target;
        private Canvas hud;

        private VehicleController Car => TestCity.Car;
        private PlayerController Player => TestCity.Player;
        private CityMap Map => CityMap.Instance;

        /// <summary>Lamps, headlights and the driver's own view, the quick way.</summary>
        [UnityTest, Timeout(200000)]
        public IEnumerator Night()
        {
            folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("TAXI_SHOTS is not set");
            only = Array.Empty<string>();
            Directory.CreateDirectory(folder);
            GraphicsLevel before = GameSettings.Graphics;
            GameSettings.Graphics = GraphicsLevel.Medium;
            yield return TestCity.Load();
            cam = Camera.main;
            target = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = target;
            hud = GameObject.Find("HUD").GetComponent<Canvas>();
            hud.gameObject.SetActive(false);
            TimeOfDay.Instance.Flowing = false;
            Player.enabled = false;

            yield return Scene(CameraMode.Cabin, WeatherKind.Clear, 11f, 4, 3, 0);
            yield return Save("n01_cabin");
            Player.Camera.AddOrbit(0f, -38f);
            yield return Save("n02_cabin_down");
            Player.Camera.SetMode(CameraMode.Cabin);

            yield return Scene(CameraMode.Chase, WeatherKind.Clear, 22.5f, 3, 4, 0);
            yield return Save("n03_lights_off");
            Player.Lights.ToggleHeadlights();
            Car.SetInput(default);
            yield return Save("n04_chase");
            Player.Camera.SetMode(CameraMode.Cabin);
            yield return new WaitForSeconds(0.5f);
            yield return Save("n05_cabin_night");
            Player.Camera.SetMode(CameraMode.Chase);
            Player.Camera.enabled = false;
            Look(Car.transform.TransformPoint(new Vector3(2.4f, 1.3f, 7.5f)), Car.transform.position + Vector3.up * 0.7f, 45f);
            yield return Save("n06_own_front");
            Car.SetInput(new VehicleInput { Brake = 1f, Handbrake = true });
            Look(Car.transform.TransformPoint(new Vector3(-2.2f, 1.4f, -5.5f)), Car.transform.position + Vector3.up * 0.7f, 45f);
            yield return new WaitForSeconds(0.2f);
            yield return Save("n07_own_brake");
            Vector3 lamp = Map.lamps.OrderBy(l => (l - Car.transform.position).sqrMagnitude).First();
            Look(new Vector3(lamp.x - 3.5f, 5.5f, lamp.z - 2f), lamp + Vector3.up * 0.2f, 40f);
            yield return Save("n08_lamp");
            Look(new Vector3(lamp.x, 24f, lamp.z - 40f), new Vector3(lamp.x, 0f, lamp.z + 15f), 55f);
            yield return Save("n09_street_above");
            foreach (string kind in new[] { "Npc_cobalt", "Npc_nexia2", "Npc_matiz", "Npc_gentra", "Npc_spark" })
            {
                NpcCar npc = UnityEngine.Object.FindObjectsByType<NpcCar>(FindObjectsSortMode.None)
                    .Where(n => n.isActiveAndEnabled && n.name.StartsWith(kind))
                    .OrderBy(n => (n.transform.position - Car.transform.position).sqrMagnitude).FirstOrDefault();
                if (npc == null) continue;
                Transform t = npc.transform;
                Time.timeScale = 0.02f;
                Look(t.TransformPoint(new Vector3(-2f, 1.3f, 7f)), t.TransformPoint(new Vector3(0f, 0.7f, 0f)), 42f);
                yield return Save("n10_" + kind);
                Look(t.TransformPoint(new Vector3(-2.2f, 1.4f, -6f)), t.TransformPoint(new Vector3(0f, 0.7f, 0f)), 42f);
                yield return Save("n11_" + kind + "_rear");
                Time.timeScale = 1f;
            }
            Player.Camera.enabled = true;
            yield return Scene(CameraMode.Chase, WeatherKind.Rain, 21f, 5, 4, 1);
            yield return Save("n12_rain");
            yield return Scene(CameraMode.Cabin, WeatherKind.Fog, 22f, 4, 5, 2);
            yield return Save("n13_fog_cabin");
            cam.targetTexture = null;
            GameSettings.Graphics = before;
        }

        /// <summary>Lit lamps of every car of the dealership and the view from its seat.</summary>
        [UnityTest, Timeout(200000)]
        public IEnumerator Lamps() => Dealership("l", 20f, true);

        /// <summary>Every car of the dealership by day: front, back, side and the view from its seat; then a skid and a dent.</summary>
        [UnityTest, Timeout(200000)]
        public IEnumerator Cars() => Dealership("d", 11f, false);

        private IEnumerator Dealership(string prefix, float hour, bool lit)
        {
            folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("TAXI_SHOTS is not set");
            only = Array.Empty<string>();
            Directory.CreateDirectory(folder);
            yield return TestCity.Load();
            cam = Camera.main;
            target = new RenderTexture(800, 450, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = target;
            GameObject.Find("HUD").GetComponent<Canvas>().gameObject.SetActive(false);
            TimeOfDay.Instance.Flowing = false;
            Player.enabled = false;
            yield return Scene(CameraMode.Chase, WeatherKind.Clear, hour, 3, 4, 0);
            if (lit != Player.Lights.HeadlightsOn) Player.Lights.ToggleHeadlights();
            EconomyManager money = EconomyManager.Instance;
            while (money.Level < 14) money.FinishOrder(0, money.XpToNext - money.Xp, 5f);
            money.Earn(500000);
            foreach (VehicleDefinition model in Garage.Instance.Catalogue)
            {
                if (model.gift) Garage.Instance.Give(model);
                else Garage.Instance.Buy(model);
                Garage.Instance.Select(model);
                Player.Camera.enabled = false;
                yield return new WaitForSeconds(0.5f);
                if (Player.Lights.Signal != TurnSignal.Hazard) Player.Lights.ToggleSignal(TurnSignal.Hazard);
                while (!Player.Lights.BlinkLit) yield return null;
                Time.timeScale = 0.05f;   // the lamps stay lit for the pictures
                Look(Car.transform.TransformPoint(new Vector3(1.8f, 1.4f, 6.4f)), Car.transform.position + Vector3.up * 0.7f, 42f);
                yield return Save($"{prefix}_{model.id}_a");
                Look(Car.transform.TransformPoint(new Vector3(-1.8f, 1.5f, -6.4f)), Car.transform.position + Vector3.up * 0.7f, 42f);
                yield return Save($"{prefix}_{model.id}_b");
                if (!lit)
                {
                    Look(Car.transform.TransformPoint(new Vector3(-7.0f, 1.3f, 0f)), Car.transform.position + Vector3.up * 0.75f, 42f);
                    yield return Save($"{prefix}_{model.id}_s");
                }
                Time.timeScale = 1f;
                Player.Camera.enabled = true;
                Player.Camera.SetMode(CameraMode.Cabin);
                yield return new WaitForSeconds(0.2f);
                yield return Save($"{prefix}_{model.id}_c");
                Player.Camera.SetMode(CameraMode.Chase);
            }
            if (!lit)
            {
                Garage.Instance.Select(Garage.Instance.Catalogue.First(m => m.id == "lacetti"));
                Car.SetInput(new VehicleInput { Throttle = 1f });
                yield return new WaitForSeconds(4f);
                Car.SetInput(new VehicleInput { Steer = 1f, Handbrake = true });
                yield return new WaitForSeconds(0.8f);
                yield return Save("d_zskid_a");
                Player.Camera.enabled = false;
                yield return new WaitForSeconds(1.2f);
                Look(Car.transform.position + new Vector3(5f, 7f, -9f), Car.transform.position, 55f);
                yield return Save("d_zskid_b");
                // straight into the back of a car standing in the lane
                yield return Scene(CameraMode.Chase, WeatherKind.Clear, hour, 3, 4, 0);
                NpcCar other = UnityEngine.Object.FindObjectsByType<NpcCar>(FindObjectsSortMode.None).Where(n => n.isActiveAndEnabled && !n.Crashed)
                    .OrderBy(n => Vector3.Distance(n.Position, Car.transform.position)).First();
                Vector3 from = other.Position - other.Forward * 9f;
                TestCity.Teleport(new Vector3(from.x, 0f, from.z), other.transform.eulerAngles.y);
                yield return new WaitForFixedUpdate();
                Car.Body.linearVelocity = Car.transform.forward * (other.Speed + 14f);
                Car.SetInput(new VehicleInput { Throttle = 0.5f });
                for (float t = 0f; t < 4f && !other.Crashed; t += Time.deltaTime) yield return null;
                Debug.Log($"[Test] picture of a crash: hit {other.Crashed}, dent {Car.GetComponent<CarDents>().Depth * 100f:F1} cm");
                Car.SetInput(new VehicleInput { Brake = 1f, Handbrake = true });
                yield return new WaitForSeconds(1.5f);
                Player.Camera.enabled = false;
                Look(Car.transform.TransformPoint(new Vector3(-2.2f, 1.7f, 5.2f)), Car.transform.TransformPoint(new Vector3(0f, 0.6f, 1.2f)), 45f);
                yield return Save("d_zdent");
                Car.GetComponent<VehicleState>().Condition = 1f;
                yield return Save("d_zdent_fixed");
                Player.Camera.enabled = true;
            }
            cam.targetTexture = null;
        }

        /// <summary>The river, bridges, walking streets, the mountains, the camp and the driver's hands.</summary>
        [UnityTest, Timeout(200000)]
        public IEnumerator World()
        {
            folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("TAXI_SHOTS is not set");
            only = Array.Empty<string>();
            Directory.CreateDirectory(folder);
            yield return TestCity.Load();
            cam = Camera.main;
            target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = target;
            hud = GameObject.Find("HUD").GetComponent<Canvas>();
            hud.gameObject.SetActive(false);
            TimeOfDay.Instance.Flowing = false;
            TimeOfDay.Instance.SetHour(10.5f);
            Player.enabled = false;
            Player.Camera.enabled = false;
            yield return new WaitForSeconds(1f);

            Vector3 arch = (Map.Node(7, 5) + Map.Node(7, 6)) / 2f, stone = (Map.Node(6, 5) + Map.Node(6, 6)) / 2f;
            Teleport(arch + new Vector3(4.6f, 0f, -20f), 0f);
            Look(arch + new Vector3(46f, 7f, -24f), arch, 60f);
            yield return Save("w01_arch");
            Look(stone + new Vector3(-42f, 3f, 20f), stone + Vector3.down, 60f);
            yield return Save("w02_stone");
            Player.Camera.enabled = true;
            yield return new WaitForSeconds(0.5f);
            yield return Save("w03_on_bridge");
            Player.Camera.enabled = false;
            Look(new Vector3(-480f, 60f, -230f), new Vector3(-200f, 0f, -70f), 60f);
            yield return Save("w04_river");
            Vector3 walk = Map.Node(5, 7) + Vector3.forward * 8f;
            Look(walk + new Vector3(0.5f, 2.2f, 0f), walk + new Vector3(0f, 2f, 40f), 60f);
            yield return Save("w05_boulevard");
            Look(new Vector3(-420f, 380f, -620f), new Vector3(0f, 0f, -40f), 50f);
            yield return Save("w06_city");
            Look(new Vector3(430f, 260f, -60f), new Vector3(1300f, 90f, 330f), 60f);
            yield return Save("w07_mountains");

            float length = Map.SpurLength;
            string[] names = { "w10_foot", "w11_bend", "w12_viaduct", "w13_upper" };
            float gorge = Map.NearestSpur(new Vector3(1372f, 0f, 212f), out _);
            float[] along = { 60f, length * 0.36f, gorge - 34f, gorge + 90f };
            Player.Camera.enabled = true;
            for (int k = 0; k < names.Length; k++)
            {
                var at = new RoadPoint(CityMap.SpurI, CityMap.SpurJ, 1, along[k]);
                Car.Teleport(Map.Position(at, 3f) + Vector3.up * 0.3f, Quaternion.LookRotation(Map.Heading(at)));
                yield return new WaitForSeconds(1.2f);
                yield return Save(names[k]);
            }
            Player.Camera.enabled = false;
            Vector3 deck = Map.SpurAt(gorge, out Vector3 way), side = Vector3.Cross(Vector3.up, way).normalized;
            Look(deck + side * 70f - way * 30f + Vector3.up * 4f, deck + Vector3.down * 8f, 60f);
            yield return Save("w14_viaduct_side");
            Vector3 camp = Map.SpurAt(length, out Vector3 up);
            Quaternion turn = Quaternion.LookRotation(Vector3.ProjectOnPlane(up, Vector3.up));
            var last = new RoadPoint(CityMap.SpurI, CityMap.SpurJ, 1, length - 6f);
            Car.Teleport(Map.Position(last, 3f) + Vector3.up * 0.3f, Quaternion.LookRotation(Map.Heading(last)));
            yield return new WaitForSeconds(1.5f);
            Look(camp + turn * new Vector3(-22f, 9f, -14f), camp + turn * new Vector3(6f, 0f, 20f), 60f);
            yield return Save("w15_camp");
            Look(camp + turn * new Vector3(-3f, 2.2f, 13f), camp + turn * new Vector3(1f, 1f, 28f), 60f);
            yield return Save("w16_tents");
            TimeOfDay.Instance.SetHour(22f);
            yield return new WaitForSeconds(1f);
            yield return Save("w17_tents_night");
            Look(camp + turn * new Vector3(-22f, 9f, -14f), camp + turn * new Vector3(6f, 0f, 20f), 60f);
            yield return Save("w18_camp_night");
            TimeOfDay.Instance.SetHour(10.5f);

            // hands on the wheel: straight, and turned to the lock
            Teleport(Map.Node(4, 2) + new Vector3(4.6f, 0f, 30f), 0f);
            for (int k = 0; k < 3; k++)
            {
                Player.Camera.enabled = true;
                Player.Camera.SetMode(CameraMode.Cabin);
                Car.SetInput(new VehicleInput { Steer = k == 0 ? 0f : k == 1 ? 0.35f : -1f, Handbrake = true });
                yield return new WaitForSeconds(1.2f);
                yield return Save($"w2{k}_hands");
                Player.Camera.enabled = false;
                PersonAnimator person = Car.GetComponentInChildren<CarDriver>().Person;
                person.HeadHidden = false;
                Vector3 hand = person.HandR, mid = (person.HandL + person.HandR) / 2f;
                Look(mid - Car.transform.forward * 0.42f + Vector3.up * 0.30f, mid, 50f);
                yield return Save($"w2{k}_hands_near");
                Look(hand + Car.transform.TransformVector(new Vector3(0.28f, 0.12f, 0.16f)), hand, 45f);
                yield return Save($"w2{k}_hand_side");
            }
            Player.Camera.enabled = true;
            Player.Camera.SetMode(CameraMode.Chase);
            yield return Scene(CameraMode.Chase, WeatherKind.Clear, 11f, 4, 3, 0);
            hud.gameObject.SetActive(true);
            hud.renderMode = RenderMode.ScreenSpaceCamera;
            hud.worldCamera = cam;
            hud.planeDistance = 0.2f;
            yield return new WaitForSeconds(0.5f);
            yield return Save("w30_hud");
            hud.GetComponent<BigMap>().Open();
            yield return new WaitForSeconds(0.3f);
            yield return Save("w31_map");
            cam.targetTexture = null;
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator Capture()
        {
            folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("TAXI_SHOTS is not set");
            only = (Environment.GetEnvironmentVariable("TAXI_ONLY") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
            Directory.CreateDirectory(folder);
            GraphicsLevel before = GameSettings.Graphics;
            GameSettings.Graphics = GraphicsLevel.High;
            yield return TestCity.Load();

            cam = Camera.main;
            target = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = target;
            // An overlay canvas is not drawn into a texture, so hang the HUD on the camera for the pictures.
            hud = GameObject.Find("HUD").GetComponent<Canvas>();
            hud.renderMode = RenderMode.ScreenSpaceCamera;
            hud.worldCamera = cam;
            hud.planeDistance = 0.2f;
            TimeOfDay.Instance.Flowing = false;
            yield return new WaitForSeconds(2f);

            var look = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
            Debug.Log($"[Test] camera smoothing {look.antialiasing}, post {look.renderPostProcessing}");
            yield return Save("01_start");
            Player.enabled = false;
            Car.SetInput(new VehicleInput { Throttle = 0.7f });
            yield return new WaitForSeconds(3f);
            yield return Save("02_driving");
            Player.Camera.SetMode(CameraMode.Cabin);
            yield return Save("03_cabin");
            Car.SetInput(new VehicleInput { Brake = 0.6f, Steer = 0.3f });
            yield return new WaitForSeconds(0.6f);
            yield return Save("04_cabin_brake");
            Player.Camera.SetMode(CameraMode.Hood);
            yield return Save("05_hood");

            yield return Scene(CameraMode.Cabin, WeatherKind.Rain, 16f, 4, 5, 0);
            yield return new WaitForSeconds(5f);
            yield return Save("06_cabin_rain_nowipers");
            Player.Wipers.SetMode(WiperMode.Fast);
            yield return new WaitForSeconds(2.3f);
            yield return Save("07_cabin_rain_wipers");
            yield return new WaitForSeconds(0.3f);
            yield return Save("08_cabin_rain_wipers2");
            Player.Camera.SetMode(CameraMode.Chase);
            yield return new WaitForSeconds(0.5f);
            yield return Save("09_rain_chase");

            yield return Scene(CameraMode.Chase, WeatherKind.Clear, 22.5f, 3, 4, 0);
            Player.Wipers.SetMode(WiperMode.Off);
            if (!Player.Lights.HeadlightsOn) Player.Lights.ToggleHeadlights();
            yield return Save("10_night_chase");
            Player.Camera.SetMode(CameraMode.Cabin);
            yield return Save("11_night_cabin");
            yield return Scene(CameraMode.Chase, WeatherKind.Rain, 21f, 5, 4, 1);
            yield return new WaitForSeconds(1f);
            yield return Save("12_night_rain");
            yield return Scene(CameraMode.Chase, WeatherKind.Clear, 19.2f, 4, 6, 3);
            yield return Save("13_sunset");
            yield return Scene(CameraMode.Chase, WeatherKind.Fog, 8f, 4, 5, 2);
            yield return Save("14_fog");
            yield return Scene(CameraMode.Chase, WeatherKind.Cloudy, 12f, 6, 5, 2);
            yield return Save("15_cloudy");

            yield return Scene(CameraMode.Chase, WeatherKind.Clear, 11f, 4, 3, 0);
            var orders = hud.GetComponent<OrderHud>();
            orders.ToggleOffers();
            yield return Save("16_orders");
            orders.ToggleOffers();
            if (TaxiOrderManager.Instance.Offers.Count > 0) TaxiOrderManager.Instance.Accept(TaxiOrderManager.Instance.Offers[0]);
            yield return new WaitForSeconds(0.6f);
            yield return Save("17_order_taken");
            var environment = hud.GetComponent<EnvironmentHud>();
            environment.Toggle();
            yield return Save("18_environment");
            environment.Toggle();
            GameManager.Instance.SetPaused(true);
            yield return Save("19_pause");
            GameManager.Instance.SetPaused(false);

            // dealership and start menu
            TaxiOrderManager.Instance.Cancel();
            EconomyManager money = EconomyManager.Instance;
            while (money.Level < 5) money.FinishOrder(0, money.XpToNext - money.Xp, 5f);
            money.Earn(7000);
            Garage.Instance.Buy(Garage.Instance.Catalogue[1]);
            Garage.Instance.Select(Garage.Instance.Catalogue[0]);
            var garage = hud.GetComponent<GarageHud>();
            garage.Toggle();
            yield return Save("29_garage");
            garage.Toggle();
            StartMenu.Instance.Open();
            yield return Save("30_menu");
            StartMenu.Instance.PlayAsGuest();

            // free camera
            hud.gameObject.SetActive(false);
            Player.Camera.enabled = false;
            Player.Camera.SetMode(CameraMode.Chase);
            Look(new Vector3(-170f, 110f, -230f), new Vector3(20f, 0f, 40f), 55f);
            yield return Save("20_aerial");
            Vector3 c = Car.transform.position;
            Look(Car.transform.TransformPoint(new Vector3(3.4f, 1.5f, 4.4f)), c + Vector3.up * 0.65f, 45f);
            yield return Save("21_car");
            Look(Car.transform.TransformPoint(new Vector3(-3.2f, 1.6f, -4.6f)), c + Vector3.up * 0.7f, 45f);
            yield return Save("22_car_rear");
            Pedestrian walker = PedestrianManager.Instance.Walkers.OrderBy(w => (w.transform.position - c).sqrMagnitude).FirstOrDefault();
            if (walker != null)
            {
                Vector3 p = walker.transform.position;
                Look(p + walker.transform.forward * 4.5f + walker.transform.right * 1.4f + Vector3.up * 1.6f, p + Vector3.up, 42f);
                yield return Save("23_people");
            }
            Vector3 node = Map.Node(4, 4);
            Look(node + new Vector3(-13f, 7f, -24f), node + new Vector3(2f, 1f, 6f), 60f);
            yield return Save("24_junction");
            foreach ((string name, PlaceKind kind) in new[] { ("25_fuel", PlaceKind.Fuel), ("26_station", PlaceKind.Station), ("27_mall", PlaceKind.Mall), ("28_park", PlaceKind.Park) })
            {
                Place place = Map.places.First(x => x.kind == kind);
                Vector3 at = Map.Position(place.point), right = CityMap.RightOf(place.point.Dir), ahead = CityMap.Direction(place.point.Dir);
                Teleport(at, place.point.Dir * 90f);
                Look(at - right * 12f - ahead * 24f + Vector3.up * 9f, at + right * 26f + Vector3.up * 3f, 60f);
                yield return new WaitForSeconds(0.5f);
                yield return Save(name);
            }

            // people at the wheel
            yield return Scene(CameraMode.Chase, WeatherKind.Clear, 11f, 4, 3, 0);
            hud.gameObject.SetActive(false);
            Player.Camera.enabled = false;
            Look(Car.transform.TransformPoint(new Vector3(-2.6f, 1.45f, 0.9f)), Car.transform.TransformPoint(new Vector3(-0.36f, 1.05f, -0.1f)), 38f);
            yield return Save("31_driver_side");
            Look(Car.transform.TransformPoint(new Vector3(-0.9f, 1.7f, 4.2f)), Car.transform.TransformPoint(new Vector3(-0.36f, 1.05f, -0.1f)), 36f);
            yield return Save("32_driver_front");
            Player.Camera.enabled = true;
            Player.Camera.SetMode(CameraMode.Cabin);
            yield return new WaitForSeconds(0.4f);
            yield return Save("33_driver_cabin");
            Player.Camera.enabled = false;

            NpcCar[] traffic = UnityEngine.Object.FindObjectsByType<NpcCar>(FindObjectsSortMode.None);
            NpcCar near = traffic.Where(n => n.isActiveAndEnabled && n.driver != null)
                .OrderBy(n => (n.transform.position - Car.transform.position).sqrMagnitude).FirstOrDefault();
            if (near != null)
            {
                near.ShowDriver(true);
                Transform t = near.transform;
                Time.timeScale = 0.05f;
                Look(t.TransformPoint(new Vector3(-4.2f, 1.9f, 3.2f)), t.TransformPoint(new Vector3(-0.36f, 1.0f, 0f)), 40f);
                yield return Save("34_traffic_driver");
                near.driver.Anger(30f);
                yield return new WaitForSecondsRealtime(10f);   // half a second of game time
                Look(t.TransformPoint(new Vector3(-6.5f, 3.4f, 6.5f)), t.TransformPoint(new Vector3(-0.2f, 1.4f, 0f)), 45f);
                yield return Save("35_traffic_angry");
                Look(t.TransformPoint(new Vector3(-2.8f, 1.6f, 1.6f)), t.TransformPoint(new Vector3(-0.36f, 1.05f, -0.2f)), 40f);
                yield return Save("36_traffic_angry_close");
                Time.timeScale = 1f;
            }

            // every car of the dealership from outside, and a few from the driver's seat
            Player.Camera.SetMode(CameraMode.Chase);
            while (money.Level < 14) money.FinishOrder(0, money.XpToNext - money.Xp, 5f);
            money.Earn(500000);
            string[] cabins = { "matiz", "nexia2", "gentra", "malibu2", "mercedes_s", "phantom", "tahoe" };
            for (int k = 0; k < Garage.Instance.Catalogue.Count; k++)
            {
                VehicleDefinition model = Garage.Instance.Catalogue[k];
                if (model.gift) Garage.Instance.Give(model);
                else Garage.Instance.Buy(model);
                Garage.Instance.Select(model);
                Player.Camera.enabled = false;
                yield return new WaitForSeconds(0.8f);
                Look(Car.transform.TransformPoint(new Vector3(3.6f, 1.5f, 5.4f)), Car.transform.position + Vector3.up * 0.7f, 42f);
                yield return Save($"{40 + k}_shop_{model.id}");
                Look(Car.transform.TransformPoint(new Vector3(-3.8f, 1.6f, -5.2f)), Car.transform.position + Vector3.up * 0.7f, 42f);
                yield return Save($"{40 + k}_shop_{model.id}_rear");
                if (Array.IndexOf(cabins, model.id) < 0) continue;
                Player.Camera.enabled = true;
                Player.Camera.SetMode(CameraMode.Cabin);
                yield return new WaitForSeconds(0.4f);
                yield return Save($"{70 + Array.IndexOf(cabins, model.id)}_cabin_{model.id}");
                Player.Camera.SetMode(CameraMode.Chase);
            }
            yield return Version07();
            cam.targetTexture = null;
            GameSettings.Graphics = before;
        }

        /// <summary>The stadium, snow, the tuning shop, the daily present, the city map, events and the radio.</summary>
        private IEnumerator Version07()
        {
            if (only.Length > 0 && !only.Any(o => o.StartsWith("8") || o.StartsWith("9"))) yield break;
            Garage.Instance.Select(Garage.Instance.Catalogue.First(m => m.id == "matiz"));
            Player.Camera.enabled = true;
            Player.Camera.SetMode(CameraMode.Chase);
            Place stadium = Map.places.First(p => p.kind == PlaceKind.Stadium);
            Vector3 arena = Map.Position(stadium.point) + CityMap.RightOf(stadium.point.Dir) * 40f;
            WeatherSystem.Instance.Set(WeatherKind.Clear, true);
            TimeOfDay.Instance.SetHour(17.5f);
            Player.Camera.enabled = false;
            Look(arena + new Vector3(-70f, 45f, -70f), arena, 45f);
            yield return new WaitForSeconds(1f);
            yield return Save("80_stadium");
            Look(new Vector3(-420f, 380f, -620f), new Vector3(0f, 0f, -40f), 50f);
            yield return Save("88_city_overview");

            Player.Camera.enabled = true;
            yield return Scene(CameraMode.Chase, WeatherKind.Snow, 13f, 6, 5, 0);
            yield return new WaitForSeconds(1.5f);
            yield return Save("81_snow_street");
            yield return Scene(CameraMode.Cabin, WeatherKind.Snow, 13f, 6, 5, 0);
            yield return Save("82_snow_cabin");
            yield return Scene(CameraMode.Chase, WeatherKind.Snow, 19.5f, 7, 6, 1);
            yield return Save("83_snow_night");
            WeatherSystem.Instance.Set(WeatherKind.Clear, true);
            TimeOfDay.Instance.SetHour(8.2f);
            yield return Scene(CameraMode.Chase, WeatherKind.Clear, 8.2f, 6, 5, 0);

            // the panels need the HUD that the street photos hid
            hud.gameObject.SetActive(true);
            yield return null;
            var tuning = hud.GetComponent<TuningHud>();
            EconomyManager.Instance.Earn(20000);
            TestCity.ToTuningCentre();
            yield return new WaitForSeconds(1f);
            Garage.Instance.Tune(TunePart.Paint, 6);
            Garage.Instance.Tune(TunePart.Rims, 2);
            Garage.Instance.Tune(TunePart.Engine, 1);
            tuning.Open();
            yield return new WaitForSeconds(0.5f);
            yield return Save("84_tuning");
            tuning.Close();

            var gift = hud.GetComponent<DailyGiftHud>();
            gift.Toggle();
            yield return new WaitForSeconds(0.3f);
            yield return Save("85_gift");
            gift.Toggle();

            CityEvents.Instance.Begin(EventKind.Concert, 300f);
            yield return new WaitForSeconds(1.5f);
            Audio.TaxiRadio.Instance.Say("concert");
            yield return new WaitForSeconds(1.5f);
            yield return Save("86_events_radio");

            var map = hud.GetComponent<BigMap>();
            map.Open();
            yield return new WaitForSeconds(0.5f);
            yield return Save("87_city_map");
            map.Close();
        }

        private IEnumerator Scene(CameraMode mode, WeatherKind weather, float hour, int i, int j, int dir)
        {
            WeatherSystem.Instance.Set(weather, true);
            TimeOfDay.Instance.SetHour(hour);
            // some lines of the grid are walking streets: take the next one with traffic
            while (!Map.HasRoad(i, j, dir)) (i, j) = (dir & 1) == 0 ? (i + 1, j) : (i, j + 1);
            Teleport(Map.Position(new RoadPoint(i, j, dir, 30f), 4.4f), dir * 90f);
            Car.SetInput(new VehicleInput { Handbrake = true });
            Player.Camera.SetMode(mode);
            yield return new WaitForSeconds(1.6f);
        }

        private static void Teleport(Vector3 at, float yaw) => TestCity.Teleport(at, yaw);

        private void Look(Vector3 from, Vector3 to, float fov)
        {
            cam.transform.position = from;
            cam.transform.LookAt(to);
            cam.fieldOfView = fov;
        }

        private IEnumerator Save(string name)
        {
            if (only.Length > 0 && !only.Any(name.StartsWith)) yield break;
            for (int k = 0; k < 4; k++) yield return null;
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
        }
    }
}
