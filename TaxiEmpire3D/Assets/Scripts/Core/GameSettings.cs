using System;
using UnityEngine;

namespace TaxiEmpire.Core
{
    public enum SteeringScheme { Wheel, Arrows }

    public enum GraphicsLevel { Low, Medium, High }

    /// <summary>Player preferences, stored on the device.</summary>
    public static class GameSettings
    {
        private const string Prefix = "settings.";

        public static event Action Changed;

        public static float SteeringSensitivity
        {
            get => PlayerPrefs.GetFloat(Prefix + "steer", 1f);
            set => Save(() => PlayerPrefs.SetFloat(Prefix + "steer", Mathf.Clamp(value, 0.5f, 1.8f)));
        }

        public static float Volume
        {
            get => PlayerPrefs.GetFloat(Prefix + "volume", 0.8f);
            set => Save(() => PlayerPrefs.SetFloat(Prefix + "volume", Mathf.Clamp01(value)));
        }

        public static SteeringScheme Steering
        {
            get => (SteeringScheme)PlayerPrefs.GetInt(Prefix + "scheme", 0);
            set => Save(() => PlayerPrefs.SetInt(Prefix + "scheme", (int)value));
        }

        /// <summary>A browser gives the game one processor core, so it starts a step lower than the installed version.</summary>
        private static GraphicsLevel DefaultGraphics => Application.platform == RuntimePlatform.WebGLPlayer
            ? Application.isMobilePlatform ? GraphicsLevel.Low : GraphicsLevel.Medium
            : Application.isMobilePlatform ? GraphicsLevel.Medium : GraphicsLevel.High;

        public static GraphicsLevel Graphics
        {
            get => (GraphicsLevel)PlayerPrefs.GetInt(Prefix + "graphics", (int)DefaultGraphics);
            set => Save(() => PlayerPrefs.SetInt(Prefix + "graphics", (int)value));
        }

        /// <summary>Steering wheel and pedals on the screen: always useful on a phone, off by default at a keyboard.</summary>
        public static bool TouchControls
        {
            get => PlayerPrefs.GetInt(Prefix + "touch", Application.isMobilePlatform ? 1 : 0) == 1;
            set => Save(() => PlayerPrefs.SetInt(Prefix + "touch", value ? 1 : 0));
        }

        public static Language Language
        {
            get => (Language)PlayerPrefs.GetInt(Prefix + "language", (int)Localization.SystemLanguage);
            set => Save(() => PlayerPrefs.SetInt(Prefix + "language", (int)value));
        }

        private static void Save(Action write)
        {
            write();
            Changed?.Invoke();
        }
    }
}
