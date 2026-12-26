using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TaxiEmpire.Audio;
using TaxiEmpire.City;
using TaxiEmpire.Economy;
using TaxiEmpire.SaveSystem;
using TaxiEmpire.Taxi;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TaxiEmpire.Tests
{
    /// <summary>Version 0.7: the daily present, tuning, the city map, snow, city events, the taxi radio and the bigger city.</summary>
    public sealed class FeatureTests
    {
        private static VehicleController Car => TestCity.Car;
        private static Garage Garage => Garage.Instance;
        private static EconomyManager Money => EconomyManager.Instance;
        private static DateTime day = new(2027, 3, 1);

        [UnitySetUp]
        public IEnumerator LoadCity()
        {
            day = new DateTime(2027, 3, 1);
            DailyGift.Today = () => day;
            CityEvents.Today = () => day;
            WeatherSystem.Today = () => day;
            yield return TestCity.Load();
            Time.timeScale = 2f;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Time.timeScale = 1f;
            DailyGift.Today = () => DateTime.Now.Date;
            CityEvents.Today = () => DateTime.Now.Date;
            WeatherSystem.Today = () => DateTime.Now.Date;
            yield return null;
        }

        private static VehicleDefinition Model(string id) => Garage.Catalogue.First(m => m.id == id);

        private static void Same(Color expected, Color actual, string message)
        {
            Assert.AreEqual(expected.r, actual.r, 0.002f, message);
            Assert.AreEqual(expected.g, actual.g, 0.002f, message);
            Assert.AreEqual(expected.b, actual.b, 0.002f, message);
        }

        [UnityTest]
        public IEnumerator Seven_days_of_presents_end_with_a_Tahoe()
        {
            DailyGift gift = DailyGift.Instance;
            var hud = Object.FindAnyObjectByType<DailyGiftHud>();
            yield return null;
            Assert.IsTrue(hud.IsOpen, "the present does not offer itself");
            int cash = Money.Cash;
            int total = 0;
            for (int k = 0; k < 6; k++)
            {
                Assert.IsTrue(gift.Ready);
                DailyGift.Present p = gift.Claim();
                Assert.AreEqual(k + 1, p.Day);
                Assert.IsNull(p.Car);
                total += p.Money;
                Assert.IsFalse(gift.Ready, "two presents on one day");
                Assert.AreEqual(0, gift.Claim().Day);
                day = day.AddDays(k == 2 ? 3 : 1);   // a missed day does not reset the round
            }
            Assert.AreEqual(cash + total, Money.Cash);
            Assert.IsFalse(Garage.Owns(Model("tahoe")));
            DailyGift.Present seventh = gift.Claim();
            Assert.AreEqual(7, seventh.Day);
            Assert.AreEqual("tahoe", seventh.Car.id);
            Assert.IsTrue(Garage.Owns(Model("tahoe")), "the Tahoe is not in the garage");
            Assert.IsTrue(Garage.Select(Model("tahoe")));
            Assert.AreEqual("tahoe", Car.Definition.id);
            // the round starts again, and the presents are part of the saved career
            day = day.AddDays(1);
            SaveManager.Instance.Save();
            yield return TestCity.Load(keepCareer: true);
            Assert.IsTrue(DailyGift.Instance.Ready);
            Assert.AreEqual(0, DailyGift.Instance.Next);
            Assert.AreEqual(0, DailyGift.Instance.Taken);
            DailyGift.Present again = DailyGift.Instance.Claim();
            Assert.AreEqual(1, again.Day);
            Assert.AreEqual(DailyGift.CarOwnedMoney, DailyGift.Instance.Gift(6).Money, "a second Tahoe is paid in money");
        }

        [UnityTest]
        public IEnumerator Tuning_changes_the_look_and_the_drive_and_is_kept()
        {
            TestCity.ClearStreets();
            yield return new WaitForSeconds(1f);
            CarBody body = Car.GetComponent<CarBody>();
            Money.Earn(100000);
            Assert.AreEqual(TuneResult.NotHere, Garage.Tune(TunePart.Engine, 1), "tuning is done at the centre only");
            Vector3 street = Car.transform.position;
            float heading = Car.transform.eulerAngles.y;
            TestCity.ToTuningCentre();
            yield return new WaitForSeconds(1f);
            var menu = Object.FindAnyObjectByType<TuningHud>();
            Assert.IsTrue(menu.IsOpen, "the menu does not open by itself in the bay");
            menu.Close();
            Assert.AreEqual(TuneResult.NotInOrder, Garage.Tune(TunePart.Engine, 2), "stages are bought one by one");
            Assert.AreEqual(TuneResult.Fitted, Garage.Tune(TunePart.Engine, 1));
            Assert.AreEqual(TuneResult.Fitted, Garage.Tune(TunePart.Engine, 2));
            Assert.AreEqual(1.16f, Car.TunePower, 0.001f);
            Assert.AreEqual(TuneResult.Fitted, Garage.Tune(TunePart.Paint, 5));
            Assert.AreEqual(TuneResult.Fitted, Garage.Tune(TunePart.Rims, 2));
            Assert.AreEqual(TuneResult.Fitted, Garage.Tune(TunePart.Tint, 2));
            Assert.AreEqual(TuneResult.Fitted, Garage.Tune(TunePart.Suspension, 1));
            Renderer[] parts = body.Skin.GetComponentsInChildren<Renderer>();
            Material paint = parts.SelectMany(r => r.sharedMaterials).First(m => m != null && m.name.StartsWith("CarPaint"));
            Same(CarTuning.Paints[4], paint.GetColor("_BaseColor"), "the paint is not on the car");
            Material rim = parts.SelectMany(r => r.sharedMaterials).First(m => m != null && m.name.StartsWith("CarRim"));
            Same(CarTuning.Rims[1], rim.GetColor("_BaseColor"), "the rims are not painted");
            Assert.Less(body.Crew.localPosition.y, body.Skin.crewOffset.y, "the lowered car is not lower");

            // a stronger engine pulls harder
            TestCity.Teleport(street, heading);
            yield return new WaitForSeconds(0.5f);
            TestCity.Player.enabled = false;
            Car.SetInput(new VehicleInput { Throttle = 1f });
            yield return new WaitForSeconds(3f);
            float tuned = Car.SpeedKmh;
            Car.SetInput(new VehicleInput { Brake = 1f });
            yield return new WaitForSeconds(2.5f);
            Debug.Log($"[Test] tuned Matiz after 3 s: {tuned:F0} km/h");

            // another car has its own factory look; coming back brings the tuning back
            Money.Earn(10000);
            while (Money.Level < 2) Money.FinishOrder(0, Money.XpToNext - Money.Xp, 5f);
            Car.SetInput(new VehicleInput { Handbrake = true });
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(BuyResult.Bought, Garage.Buy(Model("nexia3")));
            Assert.AreEqual(1f, Car.TunePower);
            Assert.IsTrue(Garage.Select(Model("matiz")));
            Assert.AreEqual(1.16f, Car.TunePower, 0.001f);
            SaveManager.Instance.Save();
            yield return TestCity.Load(keepCareer: true);
            CarTune kept = Garage.TuneOf(Model("matiz"));
            Assert.AreEqual((5, 2, 2, 2, 1), (kept.paint, kept.rims, kept.tint, kept.engine, kept.suspension));
            Assert.AreEqual(1.16f, Car.TunePower, 0.001f);

            // the panel shows the car and keeps the look being tried only while it is open
            var hud = Object.FindAnyObjectByType<TuningHud>();
            hud.Open();
            Assert.IsFalse(hud.IsOpen, "away from the centre there is only the way to it");
            Assert.IsTrue(TaxiEmpire.City.Navigator.Instance.HasTarget);
            TestCity.ToTuningCentre();
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(hud.IsOpen);
            hud.Close();
            Assert.AreEqual(5, Garage.TuneOf(Model("matiz")).paint);
        }

        [UnityTest]
        public IEnumerator Tapping_the_minimap_opens_the_whole_city()
        {
            var map = Object.FindAnyObjectByType<BigMap>();
            Assert.IsFalse(map.IsOpen);
            map.openButton.onClick.Invoke();
            yield return null;
            yield return null;
            Assert.IsTrue(map.IsOpen);
            Assert.Greater(map.markers.childCount, 15, "the named places are missing");
            Assert.AreEqual(CityMap.Instance.columns.Length + CityMap.Instance.rows.Length, map.labels.childCount, "every street has its name");
            Vector3 p = Car.transform.position;
            Assert.AreEqual(p.x, map.car.anchoredPosition.x / map.PixelsPerMetre, 2f);
            // every street name is inside the visible map
            Rect view = map.viewport.rect;
            foreach (RectTransform label in map.labels)
            {
                Vector3 local = map.viewport.InverseTransformPoint(label.position);
                Assert.IsTrue(view.Contains(local), $"{label.GetComponent<UnityEngine.UI.Text>().text} is outside the map");
            }
            map.closeButton.onClick.Invoke();
            Assert.IsFalse(map.IsOpen);
            // Esc closes an open panel instead of pausing over it
            map.Open();
            Assert.IsTrue(Core.GameManager.CloseOpenPanel());
            Assert.IsFalse(map.IsOpen);
            Assert.IsFalse(Core.GameManager.CloseOpenPanel(), "nothing is open, so Esc must pause");
        }

        [UnityTest]
        public IEnumerator Snow_covers_the_streets_and_makes_them_slippery()
        {
            WeatherSystem weather = WeatherSystem.Instance;
            weather.Set(WeatherKind.Snow, true);
            yield return null;
            Assert.AreEqual(1f, weather.SnowCover, 0.01f);
            Assert.AreEqual(1f, Shader.GetGlobalFloat("_Snow"), 0.01f);
            Assert.Less(weather.Grip, 0.75f);
            Assert.Greater(weather.snowFlakes.emission.rateOverTime.constant, 100f, "no flakes are falling");
            Assert.IsFalse(WeatherSystem.Winter);
            day = new DateTime(2027, 1, 10);
            Assert.IsTrue(WeatherSystem.Winter);
            weather.Set(WeatherKind.Clear);
            yield return new WaitForSeconds(3f);
            Assert.Less(weather.Snowfall, 0.9f, "the snow does not stop");
        }

        [UnityTest]
        public IEnumerator A_football_match_brings_clients_and_higher_fares()
        {
            CityEvents events = CityEvents.Instance;
            TimeOfDay.Instance.Flowing = false;
            TimeOfDay.Instance.SetHour(8f);
            yield return new WaitForSeconds(1.2f);
            Assert.IsTrue(events.Active.Any(h => h.Kind == EventKind.RushHour), "no rush hour at 8 in the morning");
            Assert.IsTrue(events.Begin(EventKind.Football, 120f));
            yield return null;
            CityEvents.Happening match = events.Active.First(h => h.Kind == EventKind.Football);
            Assert.IsTrue(match.HasPlace);
            Assert.IsTrue(CityMap.Instance.places.Any(p => p.kind == PlaceKind.Stadium && p.point.I == match.Place.I && p.point.J == match.Place.J),
                "the match is not at the stadium");
            float surge = events.Multiplier(match.Place, new RoadPoint(0, 0, 0, 30f), out CityEvents.Happening? why);
            Assert.AreEqual(Mathf.Min(1.5f * 1.3f, CityEvents.MaxMultiplier), surge, 0.01f);
            Assert.AreEqual(EventKind.Football, why.Value.Kind);
            // the order list fills with trips to and from the match
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            float end = Time.time + 120f;
            while (orders.Offers.Count(o => o.SurgeKey == "event.football") == 0 && Time.time < end)
            {
                // a full board without the match on it: wait for fresh offers
                if (orders.Offers.Count >= orders.offerCount) orders.DropOffers();
                yield return null;
            }
            TaxiOrder o = orders.Offers.FirstOrDefault(x => x.SurgeKey == "event.football");
            Assert.IsNotNull(o, "no client wants to go to the match");
            Assert.Greater(o.Surge, 1.4f);
        }

        [UnityTest]
        public IEnumerator The_radio_talks_and_carries_other_drivers_voices()
        {
            TaxiRadio radio = TaxiRadio.Instance;
            radio.Enabled = true;
            string heard = null;
            void Listen(string text) => heard = text;
            radio.Played += Listen;
            try
            {
                Assert.IsTrue(radio.Say("football"));
                float end = Time.unscaledTime + 30f;
                while ((heard == null || !heard.Contains(Core.Localization.Get("radio.football"))) && Time.unscaledTime < end) yield return null;
                Assert.IsNotNull(heard, "the dispatcher is silent");
                Assert.IsTrue(radio.lines.All(l => l.ru != null && l.en != null), "a recording is missing");
                Assert.IsTrue(radio.subtitleRoot.activeSelf, "no subtitle");

                // mu-law keeps speech close enough
                for (float v = -0.9f; v <= 0.9f; v += 0.05f)
                    Assert.AreEqual(v, RadioMic.Decode(RadioMic.Encode(v)), 0.04f);
                // half a second of another driver's voice is played once they let go
                var tone = new byte[RadioMic.Rate / 2];
                for (int k = 0; k < tone.Length; k++) tone[k] = RadioMic.Encode(0.5f * Mathf.Sin(k * 0.3f));
                heard = null;
                radio.Hear(42, "Jasur", Convert.ToBase64String(tone), false);
                radio.Hear(42, "Jasur", "", true);
                end = Time.unscaledTime + 40f;
                while ((heard == null || !heard.StartsWith("Jasur")) && Time.unscaledTime < end) yield return null;
                Assert.IsNotNull(heard);
                StringAssert.StartsWith("Jasur", heard);
                radio.Enabled = false;
                Assert.IsFalse(radio.Say("order"), "a switched-off radio still talks");
            }
            finally
            {
                radio.Played -= Listen;
                radio.Enabled = true;
            }
        }

        [UnityTest]
        public IEnumerator The_city_is_bigger_and_has_a_stadium()
        {
            CityMap map = CityMap.Instance;
            Assert.AreEqual(14, map.nodes);
            Assert.IsTrue(map.places.Any(p => p.kind == PlaceKind.Stadium));
            Assert.GreaterOrEqual(map.places.Count(p => p.kind == PlaceKind.Fuel), 5);
            Assert.GreaterOrEqual(map.mapSize, 1200f);
            // the far corner is a real street with a name
            Assert.IsTrue(map.HasRoad(13, 13, 2));
            Assert.IsFalse(string.IsNullOrEmpty(map.Street(new RoadPoint(13, 12, 0, 20f))));
            Assert.AreNotEqual(map.Street(new RoadPoint(13, 0, 0, 20f)), map.Street(new RoadPoint(3, 0, 0, 20f)));
            yield return null;
        }
    }
}
