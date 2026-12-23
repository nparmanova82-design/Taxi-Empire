using TaxiEmpire.Core;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>A small list under the clock of what is on in the city and how much it adds to the fares.</summary>
    public sealed class EventHud : MonoBehaviour
    {
        public RectTransform box;
        public Text text;

        private void Start()
        {
            if (CityEvents.Instance != null)
            {
                CityEvents.Instance.Changed += Refresh;
                CityEvents.Instance.Started += Announce;
            }
            GameSettings.Changed += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= Refresh;
            if (CityEvents.Instance == null) return;
            CityEvents.Instance.Changed -= Refresh;
            CityEvents.Instance.Started -= Announce;
        }

        private static void Announce(CityEvents.Happening h)
        {
            if (OrderHud.Instance != null && h.HasPlace)
                OrderHud.Instance.Notify(Localization.Get(h.Key) + ": " + Localization.Get("event.place_hint") + " ×" + h.Multiplier.ToString("0.0#"));
        }

        private void Refresh()
        {
            CityEvents events = CityEvents.Instance;
            int n = events != null ? events.Active.Count : 0;
            box.gameObject.SetActive(n > 0);
            if (n == 0) return;
            var lines = new System.Text.StringBuilder();
            foreach (CityEvents.Happening h in events.Active)
            {
                if (lines.Length > 0) lines.Append('\n');
                lines.Append(Localization.Get(h.Key)).Append("  <color=#FFC21F>×").Append(h.Multiplier.ToString("0.0#")).Append("</color>");
            }
            text.text = lines.ToString();
            box.sizeDelta = new Vector2(box.sizeDelta.x, 18f + 34f * n);
        }
    }
}
