using System;
using System.Collections.Generic;
using TaxiEmpire.City;
using TaxiEmpire.Core;
using TaxiEmpire.Online;
using TaxiEmpire.Taxi;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>The whole city, north up: where the taxi is, the route, the client, named places, events and other drivers.
    /// Opens from the minimap or with M; the wheel or the buttons zoom, dragging moves the map.</summary>
    public sealed class BigMap : MonoBehaviour, IDragHandler, IScrollHandler
    {
        [Serializable]
        public struct PlaceIcon
        {
            public PlaceKind kind;
            public Sprite sprite;
            public Color color;
        }

        public GameObject panel;
        public Button openButton, closeButton, zoomIn, zoomOut, centre;
        public RectTransform viewport, content;
        public RawImage map;
        public RouteGraphic route;
        public RectTransform car, target, labels, markers;
        public Image targetIcon;
        public Sprite personIcon, pinIcon, dotSprite;
        public PlaceIcon[] icons = Array.Empty<PlaceIcon>();
        public Sprite busIcon;
        public Color busColor = new(0.35f, 0.9f, 0.6f, 1f);
        public Text streetPrefab;
        public Transform player;

        private float scale = 1f, fit = 1f;
        private int shownRoute = -1;
        private readonly List<(Image image, RectTransform rect)> others = new();
        private readonly List<(Image ring, EventKind kind, RoadPoint point)> eventRings = new();
        private readonly List<(Image image, Vector2 world)> placeMarks = new();
        private float nextOthers;
        private bool built;

        public bool IsOpen => panel.activeSelf;

        private const float Margin = 60f;

        /// <summary>Map pixels per metre of city at the current zoom.</summary>
        public float PixelsPerMetre => fit * scale;

        private void Start()
        {
            GameManager.AddCloser(closer = EscClose);
            openButton.onClick.AddListener(Toggle);
            closeButton.onClick.AddListener(Close);
            zoomIn.onClick.AddListener(() => Zoom(1.4f));
            zoomOut.onClick.AddListener(() => Zoom(1f / 1.4f));
            centre.onClick.AddListener(CentreOnCar);
            GameSettings.Changed += Relabel;
            panel.SetActive(false);
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= Relabel;
            GameManager.RemoveCloser(closer);
        }

        private Func<bool> closer;

        private bool EscClose()
        {
            if (!IsOpen) return false;
            Close();
            return true;
        }

        public void Toggle()
        {
            if (panel.activeSelf) Close();
            else Open();
        }

        public void Open()
        {
            panel.SetActive(true);
            if (!built) Build();
            // the mountains lie beside the city: show both when the way leads there
            CityMap city = CityMap.Instance;
            Navigator guide = Navigator.Instance;
            bool hills = city.InMountains(player.position) || (guide.HasTarget && city.OnSpur(guide.Target));
            scale = hills ? 0.7f : 1f;
            Layout();
            content.anchoredPosition = hills ? new Vector2(-330f, -60f) * PixelsPerMetre : Vector2.zero;
            Clamp();
            shownRoute = -1;
        }

        public void Close() => panel.SetActive(false);

        private void Build()
        {
            built = true;
            CityMap city = CityMap.Instance;
            map.texture = city.mapTexture;
            map.uvRect = city.mapUv;
            float side = Mathf.Min(viewport.rect.width, viewport.rect.height);
            // a margin round the city leaves room for the street names
            fit = (side - 2f * Margin) / city.mapView;
            foreach (Place place in city.places)
            {
                int k = Array.FindIndex(icons, i => i.kind == place.kind);
                if (k < 0) continue;
                // one mark per block is enough (parks and malls have two entrances)
                Vector3 at = city.Position(place.point, 9f);
                var world = new Vector2(at.x, at.z);
                bool twin = false;
                foreach ((Image other, Vector2 seen) in placeMarks)
                    if (other.sprite == icons[k].sprite && Vector2.Distance(seen, world) < 70f)
                        twin = true;
                if (twin) continue;
                placeMarks.Add((Mark(markers, icons[k].sprite, icons[k].color, 30f, "Place_" + place.kind), world));
            }
            foreach (RoadPoint stop in city.busStops)
            {
                Vector3 at = city.Position(stop, 9f);
                placeMarks.Add((Mark(markers, busIcon, busColor, 17f, "BusStop"), new Vector2(at.x, at.z)));
            }
            for (int n = 0; n < city.nodes; n++)
            {
                if (city.HasRoad(n, 0, 0)) Label(true, n);
                if (city.HasRoad(0, n, 1)) Label(false, n);
            }
        }

        private readonly List<(Text text, bool alongZ, int index)> streetLabels = new();

        private void Label(bool alongZ, int index)
        {
            Text text = Instantiate(streetPrefab, labels);
            text.gameObject.SetActive(true);
            text.name = "Street_" + (alongZ ? "Z" : "X") + index;
            streetLabels.Add((text, alongZ, index));
            text.text = CityMap.StreetName(alongZ, index);
        }

        private void Relabel()
        {
            foreach ((Text text, bool alongZ, int index) in streetLabels) text.text = CityMap.StreetName(alongZ, index);
        }

        private static Image Mark(RectTransform parent, Sprite sprite, Color color, float size, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = Vector2.one * size;
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Places everything for the current zoom.</summary>
        private void Layout()
        {
            CityMap city = CityMap.Instance;
            float ppm = PixelsPerMetre;
            map.rectTransform.sizeDelta = Vector2.one * (city.mapSize * ppm);
            foreach ((Image mark, Vector2 world) in placeMarks)
            {
                ((RectTransform)mark.transform).anchoredPosition = world * ppm;
                mark.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(30f, 44f, (scale - 1f) / 3f);
            }
            foreach ((Text text, bool alongZ, int index) in streetLabels)
            {
                Vector3 node = city.Node(alongZ ? index : 0, alongZ ? 0 : index);
                float edge = city.Node(city.nodes - 1, city.nodes - 1).x + 26f;
                var rect = text.rectTransform;
                // labels sit just outside the grid: column names along the bottom, row names along the left
                rect.anchoredPosition = alongZ ? new Vector2(node.x, -edge) * ppm : new Vector2(-edge, node.z) * ppm;
                rect.localRotation = alongZ ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.identity;
                rect.pivot = new Vector2(1f, 0.5f);
                text.fontSize = Mathf.RoundToInt(Mathf.Clamp(14f * scale, 14f, 30f));
            }
            StickLabels();
            shownRoute = -1;
        }

        /// <summary>Zoomed in, the street names slide along the left and bottom edges so they stay in view.</summary>
        private void StickLabels()
        {
            CityMap city = CityMap.Instance;
            if (city == null) return;
            float ppm = PixelsPerMetre;
            float edge = (city.Node(city.nodes - 1, city.nodes - 1).x + 26f) * ppm;
            Vector2 view = viewport.rect.size / 2f - Vector2.one * 6f, at = content.anchoredPosition;
            foreach ((Text text, bool alongZ, int _) in streetLabels)
            {
                RectTransform rect = text.rectTransform;
                float length = Mathf.Min(text.preferredWidth, rect.sizeDelta.x);
                Vector2 p = rect.anchoredPosition;
                if (alongZ) p.y = Mathf.Max(-edge, -at.y - view.y + length);
                else p.x = Mathf.Max(-edge, -at.x - view.x + length);
                rect.anchoredPosition = p;
            }
        }

        private void Zoom(float factor)
        {
            float before = scale;
            scale = Mathf.Clamp(scale * factor, 0.3f, 4f);
            content.anchoredPosition *= scale / before;
            Layout();
            Clamp();
        }

        private void CentreOnCar()
        {
            Vector3 p = player.position;
            content.anchoredPosition = -new Vector2(p.x, p.z) * PixelsPerMetre;
            Clamp();
        }

        private void Clamp()
        {
            float half = CityMap.Instance.mapSize * PixelsPerMetre / 2f + Margin;
            Vector2 room = new Vector2(Mathf.Max(0f, half - viewport.rect.width / 2f), Mathf.Max(0f, half - viewport.rect.height / 2f));
            Vector2 p = content.anchoredPosition;
            content.anchoredPosition = new Vector2(Mathf.Clamp(p.x, -room.x, room.x), Mathf.Clamp(p.y, -room.y, room.y));
            StickLabels();
        }

        public void OnDrag(PointerEventData data)
        {
            if (!panel.activeSelf) return;
            float canvasScale = GetComponentInParent<Canvas>().rootCanvas.scaleFactor;
            content.anchoredPosition += data.delta / canvasScale;
            Clamp();
        }

        public void OnScroll(PointerEventData data)
        {
            if (!panel.activeSelf || Mathf.Abs(data.scrollDelta.y) < 0.01f) return;
            Zoom(data.scrollDelta.y > 0f ? 1.2f : 1f / 1.2f);
        }

        private void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys != null && !GameManager.InMenu && GameManager.Instance != null && !GameManager.Instance.IsPaused)
            {
                if (keys.mKey.wasPressedThisFrame) Toggle();
            }
            if (!panel.activeSelf) return;
            float ppm = PixelsPerMetre;
            Vector3 p = player.position;
            car.anchoredPosition = new Vector2(p.x, p.z) * ppm;
            car.localRotation = Quaternion.Euler(0f, 0f, -player.eulerAngles.y);

            Navigator navigator = Navigator.Instance;
            if (navigator.Route.Version != shownRoute)
            {
                shownRoute = navigator.Route.Version;
                route.Show(navigator.Route.Points, ppm);
            }
            bool on = navigator.HasTarget;
            if (target.gameObject.activeSelf != on) target.gameObject.SetActive(on);
            if (on)
            {
                targetIcon.sprite = TaxiOrderManager.Instance.State is TripState.ToPickup or TripState.Boarding ? personIcon : pinIcon;
                Vector3 t = CityMap.Instance.Position(navigator.Target);
                target.anchoredPosition = new Vector2(t.x, t.z) * ppm + Vector2.up * 18f;
            }
            Events(ppm);
            if (Time.unscaledTime > nextOthers)
            {
                nextOthers = Time.unscaledTime + 0.5f;
                OtherDrivers(ppm);
            }
        }

        /// <summary>A pulsing ring around each place where something is on.</summary>
        private void Events(float ppm)
        {
            CityEvents events = CityEvents.Instance;
            int shown = 0;
            if (events != null)
                foreach (CityEvents.Happening h in events.Active)
                {
                    if (!h.HasPlace) continue;
                    if (shown >= eventRings.Count) eventRings.Add((Mark(markers, dotSprite, new Color(1f, 0.3f, 0.6f, 0.5f), 60f, "Event"), h.Kind, h.Place));
                    Image ring = eventRings[shown].ring;
                    ring.gameObject.SetActive(true);
                    Vector3 at = CityMap.Instance.Position(h.Place, 9f);
                    ((RectTransform)ring.transform).anchoredPosition = new Vector2(at.x, at.z) * ppm;
                    ring.transform.localScale = Vector3.one * (1f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f));
                    shown++;
                }
            for (int k = shown; k < eventRings.Count; k++) eventRings[k].ring.gameObject.SetActive(false);
        }

        private void OtherDrivers(float ppm)
        {
            RemoteCar[] cars = FindObjectsByType<RemoteCar>(FindObjectsSortMode.None);
            int n = 0;
            foreach (RemoteCar c in cars)
            {
                if (!c.isActiveAndEnabled) continue;
                if (n >= others.Count)
                {
                    Image dot = Mark(markers, dotSprite, new Color(0.3f, 0.75f, 1f, 1f), 18f, "Driver");
                    others.Add((dot, (RectTransform)dot.transform));
                }
                others[n].image.gameObject.SetActive(true);
                Vector3 p = c.transform.position;
                others[n].rect.anchoredPosition = new Vector2(p.x, p.z) * ppm;
                n++;
            }
            for (int k = n; k < others.Count; k++) others[k].image.gameObject.SetActive(false);
        }
    }
}
