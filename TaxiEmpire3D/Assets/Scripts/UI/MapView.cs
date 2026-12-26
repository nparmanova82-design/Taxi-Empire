using TaxiEmpire.City;
using TaxiEmpire.Taxi;
using UnityEngine;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>Moving map centred on the car. Used by the HUD minimap and by the navigator in the dashboard.</summary>
    public sealed class MapView : MonoBehaviour
    {
        public Transform car;
        public RectTransform pivot;
        public RawImage map;
        public RouteGraphic route;
        public RectTransform targetMarker;
        public Image targetIcon;
        public Sprite personIcon, pinIcon;
        public float pixelsPerMetre = 0.9f;
        [Tooltip("Keeps the marker on the edge of the map when the target is further away")]
        public float edgePixels = 120f;

        private int shownRoute = -1;

        private void Start()
        {
            CityMap city = CityMap.Instance;
            map.texture = city.mapTexture;
            map.uvRect = city.mapUv;
            map.rectTransform.sizeDelta = Vector2.one * (city.mapSize * pixelsPerMetre);
        }

        private void LateUpdate()
        {
            Vector3 p = car.position;
            float heading = car.eulerAngles.y;
            pivot.localRotation = Quaternion.Euler(0f, 0f, heading);
            map.rectTransform.anchoredPosition = new Vector2(-p.x, -p.z) * pixelsPerMetre;

            Navigator navigator = Navigator.Instance;
            if (navigator.Route.Version != shownRoute)
            {
                shownRoute = navigator.Route.Version;
                route.Show(navigator.Route.Points, pixelsPerMetre);
            }
            bool on = navigator.HasTarget;
            if (targetMarker.gameObject.activeSelf != on) targetMarker.gameObject.SetActive(on);
            if (!on) return;
            targetIcon.sprite = TaxiOrderManager.Instance.State is TripState.ToPickup or TripState.Boarding ? personIcon : pinIcon;
            Vector3 offset = CityMap.Instance.Position(navigator.Target) - p;
            Vector2 flat = Vector2.ClampMagnitude(new Vector2(offset.x, offset.z) * pixelsPerMetre, edgePixels);
            targetMarker.anchoredPosition = flat;
            targetMarker.localRotation = Quaternion.Euler(0f, 0f, -heading);
        }
    }
}
