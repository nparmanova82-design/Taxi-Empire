using System.Collections;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.Economy;
using TaxiEmpire.People;
using TaxiEmpire.Player;
using TaxiEmpire.SaveSystem;
using TaxiEmpire.Traffic;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.TestTools;

namespace TaxiEmpire.Tests
{
    /// <summary>Version 0.6: the dealership, the people at the wheel and the start menu.</summary>
    public sealed class ShopTests
    {
        private static VehicleController Car => TestCity.Car;
        private static Garage Garage => Garage.Instance;

        [UnitySetUp]
        public IEnumerator LoadCity()
        {
            yield return TestCity.Load();
            Time.timeScale = 2f;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Time.timeScale = 1f;
            yield return null;
        }

        private static void ReachLevel(int level)
        {
            EconomyManager money = EconomyManager.Instance;
            while (money.Level < level) money.FinishOrder(0, money.XpToNext - money.Xp, 5f);
        }

        private static VehicleDefinition Model(string id) => Garage.Catalogue.First(m => m.id == id);

        [UnityTest]
        public IEnumerator Dealership_has_six_cars_from_economy_to_luxury()
        {
            Assert.AreEqual(6, Garage.Catalogue.Count);
            Assert.AreEqual(VehicleClass.Economy, Garage.Catalogue[0].vehicleClass);
            Assert.AreEqual(VehicleClass.Luxury, Garage.Catalogue.Last().vehicleClass);
            Assert.IsTrue(Garage.Owns(Garage.Catalogue[0]), "the starting taxi is not owned");
            foreach (VehicleDefinition model in Garage.Catalogue)
                Assert.IsNotNull(model.skin, model.id + " has no body");
            yield return null;
        }

        [UnityTest]
        public IEnumerator A_car_is_bought_only_with_the_level_and_the_money_and_then_drives()
        {
            TestCity.ClearStreets();
            yield return new WaitForSeconds(1f);
            VehicleDefinition luxury = Model("shohona_l9");
            Assert.AreEqual(BuyResult.NeedLevel, Garage.Buy(luxury));
            ReachLevel(luxury.unlockLevel);
            Assert.AreEqual(BuyResult.NeedMoney, Garage.Buy(luxury));
            EconomyManager.Instance.Earn(luxury.price + 10);
            int before = EconomyManager.Instance.Cash;
            Assert.AreEqual(BuyResult.Bought, Garage.Buy(luxury));
            Assert.AreEqual(before - luxury.price, EconomyManager.Instance.Cash);
            Assert.AreEqual(luxury, Car.Definition);
            Assert.AreEqual(luxury.massKg, Car.Body.mass, 1f);
            Assert.AreEqual(BuyResult.AlreadyOwned, Garage.Buy(luxury));

            yield return new WaitForSeconds(1.5f);
            Vector3 start = Car.transform.position;
            Debug.Log($"[Test] {luxury.id} rests at {start.y:F3}, grounded {Car.IsGrounded}");
            Assert.IsTrue(Car.IsGrounded, "the new car does not stand on its wheels");
            Assert.That(start.y, Is.InRange(-0.12f, 0.12f), "the new car floats or sinks");
            TestCity.Player.enabled = false;
            Car.SetInput(new VehicleInput { Throttle = 1f });
            yield return new WaitForSeconds(4f);
            Assert.Greater(Car.SpeedKmh, 40f, "the new car does not drive");
            Debug.Log($"[Test] {luxury.id} after 4 s: {Car.SpeedKmh:F0} km/h");
            Assert.Less(Mathf.Abs(Car.transform.position.x - start.x), 0.8f, "the new car pulls to one side");
            Car.SetInput(new VehicleInput { Brake = 1f });
            while (Car.ForwardSpeed > 0.3f) yield return null;
            Car.SetInput(new VehicleInput { Handbrake = true });   // held brake would start reversing
            yield return new WaitForSeconds(1f);

            // the choice is part of the career
            SaveManager.Instance.Save();
            Assert.IsTrue(Garage.Select(Model("karvon_s1")));
            Assert.AreEqual("karvon_s1", Car.Definition.id);
        }

        [UnityTest]
        public IEnumerator Drivers_hold_the_wheel_and_the_player_does_not_see_their_own_head()
        {
            CarDriver mine = Car.GetComponentInChildren<CarDriver>(true);
            Assert.IsNotNull(mine, "nobody drives the taxi");
            yield return new WaitForSeconds(0.5f);
            Transform car = Car.transform;
            Vector3 wheel = car.TransformPoint(mine.wheelCenter);
            PersonAnimator person = mine.Person;
            foreach (Vector3 hand in new[] { person.HandL, person.HandR })
                Assert.AreEqual(mine.rimRadius, Vector3.Distance(hand, wheel), 0.03f, "a grip is off the rim");

            var cameras = Object.FindAnyObjectByType<CameraController>();
            cameras.SetMode(CameraMode.Cabin);
            yield return null;
            yield return null;
            Assert.IsTrue(person.HeadHidden, "the driver's head blocks the cabin camera");
            cameras.SetMode(CameraMode.Chase);
            yield return null;
            yield return null;
            Assert.IsFalse(person.HeadHidden);

            NpcCar other = Object.FindObjectsByType<NpcCar>(FindObjectsSortMode.None).FirstOrDefault(n => n.isActiveAndEnabled);
            Assert.IsNotNull(other, "no traffic");
            Assert.IsNotNull(other.driver, "a traffic car has nobody at the wheel");
        }

        [UnityTest]
        public IEnumerator A_driver_gets_angry_when_the_taxi_hits_their_car()
        {
            CarDriver angry = null;
            void Seen(CarDriver d) => angry = d;
            CarDriver.Angered += Seen;
            try
            {
                yield return new WaitForSeconds(2f);
                NpcCar target = Object.FindObjectsByType<NpcCar>(FindObjectsSortMode.None)
                    .Where(n => n.isActiveAndEnabled && n.driver != null)
                    .OrderBy(n => Vector3.Distance(n.transform.position, Car.transform.position)).First();
                Transform t = target.transform;
                // head on, a few metres ahead of it
                Vector3 start = t.position + t.forward * 9f;
                TestCity.Teleport(new Vector3(start.x, t.position.y, start.z), Quaternion.LookRotation(-t.forward).eulerAngles.y);
                TestCity.Player.enabled = false;
                Car.SetInput(new VehicleInput { Throttle = 1f });
                float end = Time.time + 5f;
                while (angry == null && Time.time < end) yield return null;
                Car.SetInput(new VehicleInput { Brake = 1f });
                Assert.IsNotNull(angry, "nobody reacted to the crash");
                Assert.IsTrue(angry.IsAngry);
                Assert.IsTrue(angry.bubble.gameObject.activeInHierarchy, "the angry face is not shown");
                Assert.AreEqual(PersonPose.Angry, angry.Person.Pose);
                yield return new WaitForSeconds(5f);
                Assert.IsFalse(angry.IsAngry, "the driver never calms down");
            }
            finally
            {
                CarDriver.Angered -= Seen;
            }
        }

        [UnityTest]
        public IEnumerator Start_menu_opens_and_lets_a_guest_play()
        {
            yield return TestCity.Load(openMenu: true);
            Assert.IsTrue(StartMenu.Instance.IsOpen);
            Assert.IsTrue(Core.GameManager.InMenu);
            StartMenu.Instance.PlayAsGuest();
            yield return null;
            Assert.IsFalse(StartMenu.Instance.IsOpen);
            Assert.IsFalse(Core.GameManager.InMenu);
        }
    }
}
