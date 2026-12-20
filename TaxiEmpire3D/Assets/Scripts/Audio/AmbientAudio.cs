using TaxiEmpire.Player;
using TaxiEmpire.Taxi;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEngine;

namespace TaxiEmpire.Audio
{
    /// <summary>Rain, city hum, wipers and the sounds of the order app. Lives on the camera.</summary>
    public sealed class AmbientAudio : MonoBehaviour
    {
        public CameraController view;
        public WiperController wipers;

        private AudioSource rain, city, effects;
        private AudioClip swish, paid, notice;

        private void Start()
        {
            rain = Loop(Synth.NoiseLoop("Rain", 5f, 0.62f, 0.012f, 0.55f));
            city = Loop(Synth.NoiseLoop("City", 7f, 0.018f, 0f, 2.2f));
            effects = gameObject.AddComponent<AudioSource>();
            effects.spatialBlend = 0f;
            swish = Synth.Swish();
            paid = Synth.Chime(659f, 784f, 1047f);
            notice = Synth.Chime(740f, 587f);
            wipers.Swept += OnSwept;
            TaxiOrderManager.Instance.Completed += OnCompleted;
            TaxiOrderManager.Instance.Notice += OnNotice;
        }

        private void OnDestroy()
        {
            if (wipers != null) wipers.Swept -= OnSwept;
            if (TaxiOrderManager.Instance == null) return;
            TaxiOrderManager.Instance.Completed -= OnCompleted;
            TaxiOrderManager.Instance.Notice -= OnNotice;
        }

        private void Update()
        {
            bool inside = view.Mode == CameraMode.Cabin;
            rain.volume = WeatherSystem.Instance.Rain * (inside ? 0.30f : 0.5f);
            rain.pitch = inside ? 0.72f : 1f;   // on the roof the rain sounds lower
            city.volume = (inside ? 0.10f : 0.2f) * Mathf.Lerp(1f, 0.5f, TimeOfDay.Instance.Night);
        }

        private void OnSwept() => effects.PlayOneShot(swish, view.Mode == CameraMode.Cabin ? 0.28f : 0.06f);

        private void OnCompleted(TripResult result) => effects.PlayOneShot(paid, 0.6f);

        private void OnNotice(string key) => effects.PlayOneShot(notice, 0.5f);

        private AudioSource Loop(AudioClip clip)
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.Play();
            return source;
        }
    }
}
