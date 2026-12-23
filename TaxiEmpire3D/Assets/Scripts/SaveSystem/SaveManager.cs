using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using TaxiEmpire.Core;
using TaxiEmpire.Economy;
using TaxiEmpire.Taxi;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;

namespace TaxiEmpire.SaveSystem
{
    [Serializable]
    public sealed class SaveData
    {
        public int version = 1;
        public int cash, level = 1, xp, completed;
        public float rating = 5f;
        public float fuel01 = 0.65f, condition = 1f, odometer = 48210f;
        public float hour = 15.5f;
        public int weather;
        public bool timeFlows = true, weatherChanges = true;
        public List<string> paidOrders = new();
        public List<string> ownedCars = new();
        public string selectedCar = "matiz";
        /// <summary>The career has taken its free first car (version 0.7 and later).</summary>
        public bool firstCar;
        /// <summary>Presents of the seven-day round taken, and the day the last one was.</summary>
        public int giftDays;
        public string giftDate = "";
        /// <summary>Paint, rims, glass and parts fitted to each car.</summary>
        public List<CarTune> tunes = new();
    }

    /// <summary>Autosave to one checksummed file, with the previous good copy kept as a backup.</summary>
    public sealed class SaveManager : MonoBehaviour
    {
        [Serializable]
        private sealed class Envelope
        {
            public string data, check;
        }

        /// <summary>Tests point this at a temporary folder so they never touch a real career.</summary>
        public static string FolderOverride;

        public static SaveManager Instance { get; private set; }

        public VehicleState car;

        private float nextSave;
        private string owner = "";

        /// <summary>Called after every save with the career, for the copy kept on the game server.</summary>
        public static event Action<SaveData> Saved;

        /// <summary>Each account keeps its own file on this device; playing without an account uses career.json.</summary>
        private string FilePath => Path.Combine(FolderOverride ?? Application.persistentDataPath, FileName(owner));

        private static string FileName(string account)
        {
            if (string.IsNullOrEmpty(account)) return "career.json";
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(account.Trim().ToLowerInvariant()));
            return "career_" + BitConverter.ToString(hash, 0, 8).Replace("-", "").ToLowerInvariant() + ".json";
        }

        private void Awake() => Instance = this;

        /// <summary>Switches to an account's career: the server's copy wins, then this device's, and a brand-new account
        /// takes over the progress made here without one.</summary>
        public void Begin(string account, SaveData fromServer)
        {
            account ??= "";
            if (account == owner) return;   // still the same driver: what is on screen is the newest career
            Save();
            owner = account;
            SaveData data = fromServer ?? Load();
            if (data == null && owner != "")
            {
                owner = "";
                data = Load();
                owner = account;
            }
            Apply(data ?? new SaveData { cash = EconomyManager.Instance.config.startCash });
            Save();
        }

        private void Start()
        {
            SaveData data = Load();
            if (data != null) Apply(data);
            nextSave = Time.unscaledTime + 45f;
            if (GameManager.Instance != null) GameManager.Instance.PauseChanged += OnPause;
        }

        private void OnDestroy()
        {
            if (GameManager.Instance != null) GameManager.Instance.PauseChanged -= OnPause;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (Time.unscaledTime < nextSave) return;
            nextSave = Time.unscaledTime + 45f;
            Save();
        }

        private void OnPause(bool paused)
        {
            if (paused) Save();
        }

        private void OnApplicationQuit() => Save();

        private void OnApplicationPause(bool background)
        {
            if (background) Save();
        }

        public void Save()
        {
            if (EconomyManager.Instance == null || TimeOfDay.Instance == null) return;
            var data = new SaveData
            {
                fuel01 = car.Fuel01, condition = car.Condition, odometer = car.OdometerKm,
                hour = TimeOfDay.Instance.Hour, timeFlows = TimeOfDay.Instance.Flowing,
                weather = (int)WeatherSystem.Instance.Kind, weatherChanges = WeatherSystem.Instance.Automatic,
            };
            EconomyManager.Instance.Write(data);
            TaxiOrderManager.Instance.Write(data);
            if (Garage.Instance != null) Garage.Instance.Write(data);
            if (DailyGift.Instance != null) DailyGift.Instance.Write(data);
            string json = JsonUtility.ToJson(data);
            if (!string.IsNullOrEmpty(owner)) Saved?.Invoke(data);
            try
            {
                string path = FilePath, temp = path + ".tmp";
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temp, JsonUtility.ToJson(new Envelope { data = json, check = Check(json) }));
#if UNITY_WEBGL && !UNITY_EDITOR
                // the browser's file system cannot swap files in one step; the backup still covers a broken write
                if (File.Exists(path)) File.Copy(path, path + ".bak", true);
                File.Copy(temp, path, true);
                File.Delete(temp);
#else
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                else File.Move(temp, path);
#endif
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not save the career: " + e.Message);
            }
        }

        private SaveData Load() => Read(FilePath) ?? Read(FilePath + ".bak");

        private static SaveData Read(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                Envelope file = JsonUtility.FromJson<Envelope>(File.ReadAllText(path));
                if (file == null || string.IsNullOrEmpty(file.data) || file.check != Check(file.data))
                {
                    Debug.LogWarning("Save file is damaged: " + Path.GetFileName(path));
                    return null;
                }
                return JsonUtility.FromJson<SaveData>(file.data);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Debug.LogWarning("Could not read the save: " + e.Message);
                return null;
            }
        }

        private void Apply(SaveData data)
        {
            EconomyManager.Instance.Read(data);
            TaxiOrderManager.Instance.Read(data);
            if (Garage.Instance != null) Garage.Instance.Read(data);
            if (DailyGift.Instance != null) DailyGift.Instance.Read(data);
            car.Fuel = Mathf.Clamp01(data.fuel01) * car.GetComponent<VehicleController>().Definition.tankLitres;
            car.Condition = Mathf.Clamp(data.condition, 0.05f, 1f);
            car.OdometerKm = Mathf.Max(0f, data.odometer);
            TimeOfDay.Instance.Flowing = data.timeFlows;
            TimeOfDay.Instance.SetHour(data.hour);
            WeatherSystem.Instance.Automatic = data.weatherChanges;
            WeatherSystem.Instance.Set((WeatherKind)Mathf.Clamp(data.weather, 0, (int)WeatherKind.Snow), true);
        }

        /// <summary>Catches damaged or casually edited files; a real server check belongs to the online version.</summary>
        private static string Check(string json)
        {
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes("taxi-empire|" + json));
            return Convert.ToBase64String(hash);
        }
    }
}
