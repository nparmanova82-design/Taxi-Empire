using System.Linq;
using System;
using System.Collections;
using System.IO;
using TaxiEmpire.Core;
using TaxiEmpire.Player;
using TaxiEmpire.SaveSystem;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TaxiEmpire.Tests
{
    /// <summary>Loads the real City_Capital scene with a clean career that never touches the player's own save.</summary>
    internal static class TestCity
    {
        public static PlayerController Player { get; private set; }
        public static VehicleController Car { get; private set; }

        public static IEnumerator Load(bool keepCareer = false, bool openMenu = false, bool chooseFirstCar = true)
        {
            if (!keepCareer || SaveManager.FolderOverride == null)
                SaveManager.FolderOverride = Path.Combine(Application.temporaryCachePath, "test-" + Guid.NewGuid().ToString("N"));
            // the daily present pops up only in its own test
            DailyGiftHud.AutoOffer = NUnit.Framework.TestContext.CurrentContext.Test.Name.StartsWith("Seven_days");
            PlayerPrefs.DeleteKey("radio.on");
            PlayerPrefs.DeleteKey("settings.scheme");
            PlayerPrefs.DeleteKey("settings.steer");
            PlayerPrefs.SetInt("display.native", 1);
            GameSettings.TouchControls = true;
            yield return SceneManager.LoadSceneAsync("City_Capital", LoadSceneMode.Single);
            Player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            Car = Player.Vehicle;
            yield return null;
            // straight into the city, the way a guest starts
            if (!openMenu) StartMenu.Instance.PlayAsGuest();
            // a new career is offered its first car; most tests just take the Matiz
            if (chooseFirstCar && Garage.Instance.ChoosingFirst) Garage.Instance.TakeFirst(Garage.Instance.Catalogue.First(m => m.id == "matiz"));
            WeatherSystem.Instance.Automatic = false;
            if (!keepCareer) WeatherSystem.Instance.Set(WeatherKind.Clear, true);
        }

        /// <summary>Removes cars and people, for tests of the car alone.</summary>
        public static void ClearStreets() => GameObject.Find("StreetLife").SetActive(false);

        /// <summary>Drives the car into the middle bay of the tuning centre, where parts are fitted.</summary>
        public static void ToTuningCentre()
        {
            Vector3 bay = City.TuningCentre.Instance.Bay(1, out Vector3 into);
            Teleport(bay, Quaternion.LookRotation(into).eulerAngles.y);
        }

        /// <summary>Puts the car somewhere at rest.</summary>
        public static void Teleport(Vector3 position, float yaw)
        {
            Rigidbody body = Car.Body;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Car.transform.SetPositionAndRotation(position + Vector3.up * 0.05f, turn);
            body.position = position + Vector3.up * 0.05f;
            body.rotation = turn;
        }
    }
}
