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
    /// <summary>The dealership of real cars, the free first car, the people at the wheel and the start menu.</summary>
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
        public IEnumerator Dealership_sells_real_cars_from_a_Matiz_to_an_Aurus()
        {
            Assert.AreEqual(21, Garage.Catalogue.Count);
            string[] names = Garage.Catalogue.Select(m => m.FullName).ToArray();
            foreach (string name in new[] { "Daewoo Matiz", "Daewoo Nexia 2", "Chevrolet Spark", "Chevrolet Nexia 3", "Chevrolet Lacetti", "Chevrolet Cobalt",
                         "Chevrolet Gentra", "Chevrolet Onix", "Chevrolet Monza", "Chevrolet Malibu", "Chevrolet Malibu 2", "BYD Champion", "BYD Chazor",
                         "BYD Song Plus", "Leapmotor C11", "Mercedes-Benz S-Class W221", "Mercedes-Benz S-Class W222", "Mercedes-Maybach S-Class",
                         "Rolls-Royce Phantom", "Aurus Senat", "Chevrolet Tahoe" })
                CollectionAssert.Contains(names, name);
            // the five tabs: start, comfort, comfort+, business, premium
            string[][] tabs =
            {
                new[] { "matiz", "nexia2", "spark" }, new[] { "nexia3", "lacetti", "cobalt" }, new[] { "gentra", "onix", "monza" },
                new[] { "malibu1", "malibu2", "champion", "chazor", "songplus", "leapmotor" },
                new[] { "mercedes_w221", "mercedes_s", "maybach", "phantom", "aurus" },
            };
            for (int t = 0; t < tabs.Length; t++)
                foreach (string id in tabs[t])
                    Assert.AreEqual(t, GarageHud.TabOf(Model(id).vehicleClass), id + " is in the wrong tab");
            foreach (VehicleDefinition model in Garage.Catalogue)
            {
                Assert.IsNotNull(model.skin, model.id + " has no body");
                CarSkin skin = model.skin.GetComponent<CarSkin>();
                Assert.Greater(skin.roof, skin.belt + 0.3f, model.id + ": no room for windows");
                Assert.That(skin.crewScale, Is.InRange(0.85f, 1.1f), model.id + ": the driver would look odd");
            }
            Assert.IsTrue(Model("tahoe").gift, "the Tahoe is the seven-day present");
            Assert.AreEqual(BuyResult.NotForSale, Garage.Buy(Model("tahoe")));
            // prices only go up from class to class
            int[] cheapest = Enumerable.Range(0, 5).Select(t => Garage.Catalogue.Where(m => !m.gift && GarageHud.TabOf(m.vehicleClass) == t).Min(m => m.price)).ToArray();
            for (int t = 1; t < 5; t++) Assert.Greater(cheapest[t], cheapest[t - 1]);
            yield return null;
        }

        [UnityTest]
        public IEnumerator A_new_career_takes_one_of_three_economy_cars_for_free()
        {
            yield return TestCity.Load(chooseFirstCar: false);
            Assert.IsTrue(Garage.ChoosingFirst);
            yield return null;
            var hud = Object.FindAnyObjectByType<GarageHud>();
            Assert.IsTrue(hud.IsOpen, "the first-car offer did not open");
            Assert.IsFalse(Garage.TakeFirst(Model("cobalt")), "only the economy cars are free");
            int cash = EconomyManager.Instance.Cash;
            Assert.IsTrue(Garage.TakeFirst(Model("nexia2")));
            Assert.AreEqual(cash, EconomyManager.Instance.Cash);
            Assert.AreEqual("nexia2", Car.Definition.id);
            Assert.IsTrue(Garage.Owns(Model("nexia2")));
            Assert.IsFalse(Garage.Owns(Model("matiz")));
            Assert.IsFalse(Garage.ChoosingFirst);
            Assert.IsFalse(Garage.TakeFirst(Model("spark")), "only one free car");
            SaveManager.Instance.Save();
            yield return TestCity.Load(keepCareer: true);
            Assert.AreEqual("nexia2", Car.Definition.id, "the first car is not kept in the career");
            Assert.IsFalse(Garage.ChoosingFirst);
        }

        [UnityTest]
        public IEnumerator A_car_is_bought_only_with_the_level_and_the_money_and_then_drives()
        {
            TestCity.ClearStreets();
            yield return new WaitForSeconds(1f);
            VehicleDefinition luxury = Model("phantom");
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
            Assert.IsTrue(Garage.Select(Model("matiz")));
            Assert.AreEqual("matiz", Car.Definition.id);
        }

        [UnityTest]
        public IEnumerator Drivers_hold_the_wheel_and_the_player_does_not_see_their_own_head()
        {
            CarDriver mine = Car.GetComponentInChildren<CarDriver>(true);
            Assert.IsNotNull(mine, "nobody drives the taxi");
            yield return new WaitForSeconds(0.5f);
            // the driver and the wheel share the crew space inside the car
            Vector3 wheel = mine.transform.parent.TransformPoint(mine.wheelCenter);
            PersonAnimator person = mine.Person;
            float size = mine.transform.parent.lossyScale.x, s = person.transform.lossyScale.x;
            foreach (Transform hand in new[] { person.handL, person.handR })
            {
                // the rim runs through the closed fingers, not through the wrist
                Vector3 grip = hand.position + hand.rotation * new Vector3(hand == person.handL ? 0.026f : -0.026f, -0.082f, 0f) * s;
                Assert.AreEqual(mine.rimRadius * size, Vector3.Distance(grip, wheel), 0.006f, "a grip is off the rim");
            }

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
                Assert.IsNull(angry.GetComponentInChildren<MeshRenderer>(true), "no faces float over the car any more");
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
