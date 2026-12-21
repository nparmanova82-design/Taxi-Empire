using System.Text;
using TaxiEmpire.Core;
using TaxiEmpire.Online;
using UnityEngine;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>In the shared city: how many drivers are here and who earned the most.</summary>
    public sealed class OnlineHud : MonoBehaviour
    {
        private static readonly Color Warning = new(1f, 0.45f, 0.35f, 1f);

        public GameObject panel;
        public Text title, table;
        public OrderHud messages;

        private void Start()
        {
            MultiplayerClient net = MultiplayerClient.Instance;
            net.Changed += Refresh;
            net.Lost += OnLost;
            GameSettings.Changed += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= Refresh;
            if (MultiplayerClient.Instance == null) return;
            MultiplayerClient.Instance.Changed -= Refresh;
            MultiplayerClient.Instance.Lost -= OnLost;
        }

        private void OnLost(string who)
        {
            if (!string.IsNullOrEmpty(who) && Account.Instance != null && who != Account.Instance.Name)
                messages.Toast(string.Format(Localization.Get("online.taken_by"), who), Warning);
        }

        private void Refresh()
        {
            MultiplayerClient net = MultiplayerClient.Instance;
            panel.SetActive(net.InCity);
            if (!net.InCity) return;
            title.text = string.Format(Localization.Get("online.title"), net.Room, net.Drivers);
            var text = new StringBuilder();
            TopRow[] top = net.Top;
            if (top.Length == 0) text.Append(Localization.Get("online.empty"));
            for (int k = 0; k < top.Length && k < 5; k++)
                text.Append(k + 1).Append(". ").Append(top[k].name).Append("  —  $").Append(top[k].earned.ToString("N0")).Append('\n');
            table.text = text.ToString().TrimEnd('\n');
        }
    }
}
