using TaxiEmpire.Core;
using UnityEngine;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>Keeps a label in the current interface language.</summary>
    [RequireComponent(typeof(Text))]
    public sealed class LocalizedText : MonoBehaviour
    {
        [SerializeField] private string key;

        private void OnEnable()
        {
            GameSettings.Changed += Refresh;
            Refresh();
        }

        private void OnDisable() => GameSettings.Changed -= Refresh;

        private void Refresh() => GetComponent<Text>().text = Localization.Get(key);

#if UNITY_EDITOR
        public void Configure(string textKey) => key = textKey;
#endif
    }
}
