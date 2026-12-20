using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.City;
using TaxiEmpire.Core;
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
            cam.targetTexture = null;
            GameSettings.Graphics = before;
        }

        private IEnumerator Scene(CameraMode mode, WeatherKind weather, float hour, int i, int j, int dir)
        {
            WeatherSystem.Instance.Set(weather, true);
            TimeOfDay.Instance.SetHour(hour);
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
