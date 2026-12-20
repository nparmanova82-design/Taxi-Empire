using TaxiEmpire.Core;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>The cabin mirror shows what is behind. Its camera works only while somebody looks from the cabin.</summary>
    public sealed class RearMirror : MonoBehaviour
    {
        public Camera mirror;

        private int frame;

        public bool Active { get; set; }

        private void LateUpdate()
        {
            int every = GameSettings.Graphics switch { GraphicsLevel.Low => 4, GraphicsLevel.Medium => 2, _ => 1 };
            bool on = Active && ++frame % every == 0;
            if (mirror.enabled != on) mirror.enabled = on;
        }
    }
}
