using TaxiEmpire.Player;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TaxiEmpire.UI
{
    /// <summary>Empty part of the screen: dragging over it turns the camera.</summary>
    public sealed class LookArea : MonoBehaviour, IDragHandler
    {
        public CameraController view;
        public float degreesPerScreen = 190f;

        public void OnDrag(PointerEventData e) =>
            view.AddOrbit(e.delta.x / Screen.width * degreesPerScreen, e.delta.y / Screen.height * degreesPerScreen * 0.5f);
    }
}
