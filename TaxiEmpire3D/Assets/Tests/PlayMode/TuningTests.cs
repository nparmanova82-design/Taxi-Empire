using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.City;
using TaxiEmpire.Core;
using TaxiEmpire.Economy;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace TaxiEmpire.Tests
{
    /// <summary>Checks the tuning centre of 0.11: every part of the menu does something to the car, fits it, and comes off again.</summary>
    public sealed class TuningTests
    {
        private static VehicleController Car => TestCity.Car;
        private static Garage Garage => Garage.Instance;

        [UnitySetUp]
        public IEnumerator LoadCity()
        {
            yield return TestCity.Load();
            TestCity.Player.enabled = false;
        }

        private static string Look()
        {
            // everything that can be seen or heard of the car, in one line
            CarBody body = Car.GetComponent<CarBody>();
            var seen = Car.GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials.Where(m => m != null)
                .Select(m => r.name + m.name.Replace(" (Tuned)", "") + (m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.clear)));
            string sounds = string.Join(",", Car.GetComponents<AudioSource>().Where(a => a.clip != null).Select(a => a.clip.name));
            return string.Join("|", seen) + sounds + Car.GetComponent<VehicleLights>().Headlamps[0].color
                + $"{Car.TunePower:F3} {Car.TuneTopSpeed:F3} {Car.TuneBrakes:F3} {Car.TuneGrip:F3} {Car.TuneStiffness:F3}" + body.Skin.name;
        }

        [UnityTest]
        public IEnumerator Every_option_changes_the_car_and_the_factory_state_comes_back()
        {
            CarBody body = Car.GetComponent<CarBody>();
            yield return new WaitForSeconds(0.5f);
            body.ApplyTune(null);
            string factory = Look();
            Assert.AreEqual(18, CarTuning.Parts.Length);
            foreach (TunePart part in CarTuning.Parts)
            {
                string before = factory;
                for (int option = 1; option < CarTuning.Options(part); option++)
                {
                    var tune = new CarTune();
                    tune.Set(part, option);
                    Assert.AreEqual(option, tune.Get(part));
                    body.ApplyTune(tune);
                    string now = Look();
                    Assert.AreNotEqual(before, now, $"{part} {option} changes nothing");
                    Assert.AreNotEqual(factory, now, $"{part} {option} looks like the factory car");
                    before = now;
                    string key = $"tune.{part.ToString().ToLowerInvariant()}";
                    Assert.AreNotEqual(key, Localization.Get(key));
                    if (!CarTuning.IsUpgrade(part)) Assert.AreNotEqual($"{key}.{option}", Localization.Get($"{key}.{option}"), "no name");
                }
                body.ApplyTune(null);
                Assert.AreEqual(factory, Look(), $"{part} does not come off");
            }
        }

        [UnityTest]
        public IEnumerator Covers_of_the_cabin_do_not_follow_into_the_next_car()
        {
            CarBody body = Car.GetComponent<CarBody>();
            yield return null;
            body.ApplyTune(new CarTune { seats = 3, wheel = 1 });
            body.Wear(Garage.Catalogue.First(m => m.id == "lacetti"));
            yield return null;
            Material[] all = Car.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).ToArray();
            Assert.IsTrue(all.All(m => m != null), "a material was thrown away while it is still worn");
            Assert.IsFalse(all.Any(m => m.name.EndsWith("(Tuned)")));
        }

        [UnityTest]
        public IEnumerator Parts_fit_every_car()
        {
            CarBody body = Car.GetComponent<CarBody>();
            foreach (VehicleDefinition model in Garage.Catalogue)
            {
                body.Wear(model);
                CarSkin skin = body.Skin;
                Bounds Of(string name)
                {
                    Transform t = skin.transform.Find(name);
                    Assert.IsNotNull(t, model.id + " has no " + name);
                    Mesh mesh = t.GetComponent<MeshFilter>().sharedMesh;
                    Assert.Greater(mesh.vertexCount, 20);
                    return mesh.bounds;
                }
                for (int k = 1; k <= 3; k++)
                {
                    Bounds s = Of("Tune_Spoiler_" + k);
                    Assert.Less(s.max.z, -skin.tail + 1.3f, model.id + ": the spoiler is not at the back");
                    Assert.Greater(s.min.z, -skin.tail - 0.25f, model.id + ": the spoiler hangs behind the car");
                    Assert.Greater(s.size.x, 0.75f, model.id + ": the spoiler is too narrow");
                    Assert.AreEqual(0f, s.center.x, 0.02f);
                    Bounds e = Of("Tune_Exhaust_" + k);
                    Assert.Greater(e.min.y, 0.08f, model.id + ": the exhaust drags on the road");
                    Assert.Less(e.max.y, 0.62f, model.id + ": the exhaust is too high");
                    Assert.AreEqual(-skin.tail, e.min.z, 0.20f, model.id + ": the exhaust is not at the end of the car");
                    if (k == 3) continue;
                    Bounds b = Of("Tune_BodyKit_" + k);
                    Assert.Greater(b.min.y, 0.05f, model.id + ": the kit drags on the road");
                    Assert.Less(b.size.x, skin.halfWidth * 2f + 0.25f, model.id + ": the kit is too wide");
                    Assert.AreEqual(skin.nose, b.max.z, 0.22f, model.id + ": the splitter is not at the nose");
                }
                yield return null;
            }
        }

        /// <summary>Pictures for the eye; only when TAXI_SHOTS names a folder.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator Pictures()
        {
            string folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("TAXI_SHOTS is not set");
            Directory.CreateDirectory(folder);
            TestCity.ClearStreets();
            TimeOfDay.Instance.Flowing = false;
            TimeOfDay.Instance.SetHour(12f);
            Camera cam = Camera.main;
            TestCity.Player.Camera.enabled = false;
            Canvas canvas = GameObject.Find("HUD").GetComponent<Canvas>();
            CanvasGroup veil = canvas.gameObject.AddComponent<CanvasGroup>();
            veil.alpha = 0f;
            var target = new RenderTexture(800, 450, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            IEnumerator Shot(string name, Vector3 eye, Vector3 at, float fov)
            {
                cam.transform.position = Car.transform.TransformPoint(eye);
                cam.transform.LookAt(Car.transform.TransformPoint(at));
                cam.fieldOfView = fov;
                yield return null;
                yield return null;
                cam.targetTexture = target;
                cam.Render();
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                RenderTexture.active = null;
                cam.targetTexture = null;
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
                UnityEngine.Object.Destroy(image);
            }
            CarBody body = Car.GetComponent<CarBody>();
            int n = 0;
            foreach (VehicleDefinition model in Garage.Catalogue)
            {
                body.Wear(model);
                TestCity.Teleport(CityMap.Instance.Node(4, 2) + new Vector3(4.6f, 0f, 30f), 0f);
                int k = n++ % 3;
                body.ApplyTune(new CarTune { spoiler = 1 + k, bodyKit = 1 + n % 2, exhaust = 1 + (k + 2) % 3, rims = 1 + n % 5, roof = n % 4, paint = n % 11 });
                yield return new WaitForSeconds(0.4f);
                yield return Shot($"t_{model.id}_b", new Vector3(-3.0f, 1.5f, -5.0f), new Vector3(0f, 0.6f, -0.9f), 38f);
                yield return Shot($"t_{model.id}_f", new Vector3(2.9f, 1.0f, 5.0f), new Vector3(0f, 0.5f, 0.9f), 38f);
            }
            // night: neon and lamps
            TimeOfDay.Instance.SetHour(23f);
            body.Wear(Garage.Catalogue.First(m => m.id == "gentra"));
            Car.GetComponent<VehicleLights>().ToggleHeadlights();
            for (int k = 1; k <= 4; k++)
            {
                body.ApplyTune(new CarTune { neon = k, lights = k, bodyKit = 2, spoiler = 3 });
                yield return new WaitForSeconds(0.5f);
                yield return Shot($"n_{k}", new Vector3(4.2f, 1.6f, 5.5f), new Vector3(0f, 0.4f, 0.5f), 48f);
            }
            TimeOfDay.Instance.SetHour(12f);
            for (int k = 2; k <= 3; k++)
            {
                body.ApplyTune(new CarTune { seats = k, wheel = k - 1 });
                yield return Shot($"s_{k}", body.CabinEye(new Vector3(0.0f, 1.12f, -0.35f)), body.CabinEye(new Vector3(-0.2f, 0.75f, 0.5f)), 75f);
                yield return Shot($"s_{k}b", body.CabinEye(new Vector3(0f, 1.12f, 0.55f)), body.CabinEye(new Vector3(0.1f, 0.7f, -0.5f)), 75f);
            }
            // the menu itself, on the screen
            EconomyManager.Instance.Earn(5000);
            body.Wear(Garage.Selected);
            TestCity.ToTuningCentre();
            TestCity.Player.Camera.enabled = true;
            yield return new WaitForSeconds(1.5f);
            var menu = UnityEngine.Object.FindAnyObjectByType<TuningHud>();
            Assert.IsTrue(menu.IsOpen);
            veil.alpha = 1f;
            var wide = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 0.5f;
            for (int page = 0; page < 3; page++)
            {
                menu.ShowPage(page);
                if (page < 2) menu.rows[2].next.onClick.Invoke();
                cam.targetTexture = wide;
                yield return null;
                yield return null;
                cam.Render();
                RenderTexture.active = wide;
                var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(folder, $"m_{page}.png"), image.EncodeToPNG());
            }
            cam.targetTexture = null;
        }
    }
}
