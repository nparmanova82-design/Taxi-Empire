using TaxiEmpire.City;
using TaxiEmpire.Core;
using TaxiEmpire.Taxi;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>The real instrument panel inside the car: dials, warning lamps, trip computer and the navigator screen.</summary>
    public sealed class Dashboard : MonoBehaviour
    {
        private static readonly Color Dark = new(0.16f, 0.17f, 0.19f, 1f);
        private static readonly Color Green = new(0.20f, 1f, 0.42f, 1f);
        private static readonly Color Blue = new(0.35f, 0.65f, 1f, 1f);
        private static readonly Color Amber = new(1f, 0.64f, 0.10f, 1f);
        private static readonly Color Red = new(1f, 0.20f, 0.14f, 1f);

        public VehicleController vehicle;
        public VehicleLights lights;
        public VehicleState state;
        public WiperController wipers;

        [Header("Cluster")]
        public CanvasGroup cluster;
        public RectTransform speedNeedle, rpmNeedle;
        public Text gear, clock, odometer, temperature;
        public Image fuelBar, coolantBar;
        public Image leftLamp, rightLamp, headlampLamp, handbrakeLamp, wiperLamp, fuelLamp, engineLamp;

        [Header("Centre screen")]
        public CanvasGroup screen;
        public Text screenTitle, screenInfo;
        public Light cabinLight;

        private float speedShown, rpmShown, started;
        private int shownMinute = -1, shownGear = int.MinValue, shownKm = -1;

        private void OnEnable() => started = Time.time;

        private void Update()
        {
            // the needles sweep once when the car wakes up, as a self-test
            float age = Time.time - started;
            float sweep = age < 1.6f ? Mathf.Sin(age / 1.6f * Mathf.PI) : 0f;
            float k = 1f - Mathf.Exp(-14f * Time.deltaTime);
            speedShown = Mathf.Lerp(speedShown, Mathf.Max(vehicle.SpeedKmh / 200f, sweep), k);
            rpmShown = Mathf.Lerp(rpmShown, Mathf.Max(vehicle.Rpm / 7000f, sweep), k);
            speedNeedle.localRotation = Needle(speedShown);
            rpmNeedle.localRotation = Needle(rpmShown);

            if (vehicle.Gear != shownGear)
            {
                shownGear = vehicle.Gear;
                gear.text = shownGear switch { < 0 => "R", 0 => "P", _ => "D" + shownGear };
            }
            int minute = (int)(TimeOfDay.Instance.Hour * 60f);
            if (minute != shownMinute)
            {
                shownMinute = minute;
                clock.text = TimeOfDay.Instance.Clock;
                temperature.text = OutsideTemperature() + "°C";
            }
            int km = (int)state.OdometerKm;
            if (km != shownKm)
            {
                shownKm = km;
                odometer.text = km.ToString("000000") + " km";
            }
            fuelBar.fillAmount = state.Fuel01;
            fuelBar.color = state.LowFuel ? Red : Color.white;
            coolantBar.fillAmount = state.Temperature;

            bool test = age < 1.4f;
            leftLamp.color = test || (lights.Signal == TurnSignal.Left && lights.BlinkLit) ? Green : Dark;
            rightLamp.color = test || (lights.Signal == TurnSignal.Right && lights.BlinkLit) ? Green : Dark;
            headlampLamp.color = test || lights.HeadlightsOn ? Blue : Dark;
            handbrakeLamp.color = test || vehicle.HandbrakeOn ? Red : Dark;
            wiperLamp.color = test || wipers.Mode != WiperMode.Off ? Green : Dark;
            fuelLamp.color = test || state.LowFuel ? Amber : Dark;
            engineLamp.color = test || state.Condition < 0.5f ? Amber : Dark;

            float brightness = Mathf.Lerp(1f, 0.72f, TimeOfDay.Instance.Night);
            cluster.alpha = brightness;
            screen.alpha = brightness;
            cabinLight.intensity = Mathf.Lerp(0.42f, 0.07f, TimeOfDay.Instance.Night);
            cabinLight.enabled = cabinLight.intensity > 0.01f;
            if (Time.frameCount % 10 == 0) UpdateScreen();
        }

        private static Quaternion Needle(float share) => Quaternion.Euler(0f, 0f, 135f - 270f * Mathf.Clamp01(share));

        private static int OutsideTemperature()
        {
            float h = TimeOfDay.Instance.Hour;
            float warm = Mathf.Cos((h - 15f) / 24f * 2f * Mathf.PI);
            return Mathf.RoundToInt(20f + warm * 7f - WeatherSystem.Instance.Overcast * 5f - WeatherSystem.Instance.Rain * 2f);
        }

        private void UpdateScreen()
        {
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            Navigator navigator = Navigator.Instance;
            if (orders.State == TripState.Free)
            {
                screenTitle.text = Localization.Get("order.free");
                screenInfo.text = Localization.Get("order.offers") + ": " + orders.Offers.Count;
                return;
            }
            RoadPoint target = orders.State == TripState.ToDestination ? orders.Current.To : orders.Current.From;
            screenTitle.text = CityMap.Instance.Address(target);
            screenInfo.text = Localization.Distance(navigator.Remaining) + "   " + Localization.Duration(orders.TimeLeft);
        }
    }
}
