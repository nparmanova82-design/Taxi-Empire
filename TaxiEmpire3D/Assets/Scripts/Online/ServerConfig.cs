using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace TaxiEmpire.Online
{
    /// <summary>Where the game server lives. The browser page names it in config.js; elsewhere TAXI_SERVER can override it.</summary>
    public static class ServerConfig
    {
        public const string Default = "https://taxi-empire-server.onrender.com";

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern string TaxiServerUrl();
        [DllImport("__Internal")] private static extern void TaxiTyping(int on);
#endif

        /// <summary>Tests point this at a local server.</summary>
        public static string Override;

        public static string Url
        {
            get
            {
                string url = Override;
#if UNITY_WEBGL && !UNITY_EDITOR
                if (string.IsNullOrEmpty(url)) url = TaxiServerUrl();
#else
                if (string.IsNullOrEmpty(url)) url = Environment.GetEnvironmentVariable("TAXI_SERVER");
#endif
                return (string.IsNullOrEmpty(url) ? Default : url).TrimEnd('/');
            }
        }

        public static string SocketUrl
        {
            get
            {
                string url = Url;
                if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return "wss://" + url.Substring(8) + "/ws";
                if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return "ws://" + url.Substring(7) + "/ws";
                return url + "/ws";
            }
        }

        private static bool typing;

        /// <summary>Tells the web page that a text box has the keyboard, so keys like the space bar reach it.</summary>
        public static void Typing(bool on)
        {
            if (on == typing) return;
            typing = on;
#if UNITY_WEBGL && !UNITY_EDITOR
            TaxiTyping(on ? 1 : 0);
#endif
        }
    }
}
