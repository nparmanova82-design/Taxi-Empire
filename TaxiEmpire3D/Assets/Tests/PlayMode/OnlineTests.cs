using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.City;
using TaxiEmpire.Core;
using TaxiEmpire.Economy;
using TaxiEmpire.Online;
using TaxiEmpire.Taxi;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.TestTools;

namespace TaxiEmpire.Tests
{
    /// <summary>
    /// Plays in the shared city against a real game server (TAXI_SERVER) with a second driver, the bot in TAXI_BOT_NAME,
    /// that parks next to us and then takes one of the clients. Ignored when TAXI_SERVER is not set.
    /// </summary>
    public sealed class OnlineTests
    {
        private static VehicleController Car => TestCity.Car;

        private static IEnumerator Until(Func<bool> done, float seconds, string what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(done(), what);
        }

        /// <summary>Saves what a camera at one point sees of another, when TAXI_SHOTS names a folder.</summary>
        private static void Picture(string name, Vector3 from, Vector3 to)
        {
            string folder = Environment.GetEnvironmentVariable("TAXI_SHOTS");
            if (string.IsNullOrEmpty(folder)) return;
            Camera cam = Camera.main;
            (Vector3 p, Quaternion r) = (cam.transform.position, cam.transform.rotation);
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
            var target = new RenderTexture(1280, 720, 24) { antiAliasing = 4 };
            cam.targetTexture = target;
            cam.Render();
            RenderTexture.active = target;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            RenderTexture.active = null;
            cam.targetTexture = null;
            cam.transform.SetPositionAndRotation(p, r);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
            target.Release();
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Two_drivers_share_the_city_and_its_clients()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TAXI_SERVER"))) Assert.Ignore("TAXI_SERVER is not set");
            PlayerPrefs.DeleteKey("account.token");
            yield return TestCity.Load(openMenu: true);
            Time.timeScale = 1f;
            Assert.IsTrue(StartMenu.Instance.IsOpen);

            // register, then into the shared city
            string name = "Tester" + UnityEngine.Random.Range(100, 999);
            string problem = "-";
            Account.Instance.Enter(name, "secret123", true, p => problem = p);
            yield return Until(() => problem != "-", 30f, "no answer from the server");
            Assert.IsNull(problem, "registration failed: " + problem);
            Assert.AreEqual(name, Account.Instance.Name);
            StartMenu.Instance.PlayTogether();
            yield return Until(() => MultiplayerClient.Instance.InCity, 30f, "did not get into the shared city");
            yield return null;
            Assert.IsFalse(StartMenu.Instance.IsOpen);
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            Assert.IsTrue(orders.Shared, "orders do not come from the server");
            yield return Until(() => orders.Offers.Count >= 3, 15f, "no shared clients");
            Debug.Log($"[Test] room {MultiplayerClient.Instance.Room}, {orders.Offers.Count} clients");

            // the second driver shows up next to us, with a name over the roof
            RemoteCar other = null;
            yield return Until(() => (other = UnityEngine.Object.FindAnyObjectByType<RemoteCar>()) != null, 60f, "the other driver never appeared");
            yield return Until(() => Vector3.Distance(other.transform.position, Car.transform.position) < 20f, 10f, "the other driver is not where the server says");
            Assert.AreEqual("Botir", other.label.text);
            Assert.AreEqual(2, MultiplayerClient.Instance.Drivers);
            Assert.Less(Car.transform.position.y, 0.6f, "our car was pushed off the road");
            Debug.Log($"[Test] other car {Vector3.Distance(other.transform.position, Car.transform.position):F1} m away");
            yield return new WaitForSeconds(1f);
            Picture("50_online_other_car", other.transform.TransformPoint(new Vector3(-4.5f, 2.2f, 7f)), other.transform.position + Vector3.up * 1.2f);
            Picture("51_online_behind", Car.transform.TransformPoint(new Vector3(0f, 2.6f, -7f)), Car.transform.TransformPoint(new Vector3(0f, 1.2f, 6f)));

            // the other driver takes a client: it leaves our list
            string lost = null;
            void Seen(string who) => lost = who;
            MultiplayerClient.Instance.Lost += Seen;
            yield return Until(() => lost != null, 40f, "nobody took a client");
            MultiplayerClient.Instance.Lost -= Seen;
            Assert.AreEqual("Botir", lost);

            // we take one too: drive up to the client, carry them, get paid once
            TaxiOrder order = orders.Offers.First(o => orders.CanTake(o));
            int cashBefore = EconomyManager.Instance.Cash;
            Assert.IsTrue(orders.Accept(order));
            TestCity.Player.enabled = false;
            CityMap map = CityMap.Instance;
            TestCity.Teleport(map.Position(order.From), order.From.Dir * 90f);
            Car.SetInput(new VehicleInput { Handbrake = true });
            yield return Until(() => orders.State == TripState.ToDestination, 40f, $"the client did not get in: {orders.State}");
            RoadPoint to = order.To;
            yield return new WaitForSeconds(Mathf.Max(5f, order.TripMetres / 75f) + 1f);
            bool paid = false;
            orders.Completed += r => paid = true;
            TestCity.Teleport(map.Position(to), to.Dir * 90f);
            yield return Until(() => paid, 40f, $"no payment: {orders.State}");
            Debug.Log($"[Test] paid, cash {cashBefore} -> {EconomyManager.Instance.Cash}");
            Assert.Greater(EconomyManager.Instance.Cash, cashBefore);
            yield return new WaitForSeconds(1f);
            Assert.Greater(MultiplayerClient.Instance.Top.Length, 0, "no leaderboard");
            Assert.IsTrue(MultiplayerClient.Instance.Top.Any(r => r.name == name), "we are not on the leaderboard");

            // back to the menu: the city is left, the career is ours
            StartMenu.Instance.BackToMenu();
            yield return null;
            Assert.IsFalse(MultiplayerClient.Instance.InCity);
            Assert.IsTrue(StartMenu.Instance.IsOpen);
            Assert.IsNull(UnityEngine.Object.FindAnyObjectByType<RemoteCar>(), "the other car stayed behind");
            Account.Instance.Logout();
        }
    }
}
