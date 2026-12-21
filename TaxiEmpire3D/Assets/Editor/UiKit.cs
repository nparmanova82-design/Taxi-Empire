using TaxiEmpire.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace TaxiEmpire.EditorTools
{
    /// <summary>Building blocks shared by the HUD and the screens inside the car.</summary>
    internal static class UiKit
    {
        public static readonly Color ButtonBack = new(0.05f, 0.07f, 0.10f, 0.62f);
        public static readonly Color Accent = new(1f, 0.76f, 0.12f, 1f);
        public static readonly Color PanelBack = new(0.07f, 0.09f, 0.13f, 0.97f);
        public static readonly Color RowBack = new(1f, 1f, 1f, 0.09f);
        public static readonly Color Soft = new(1f, 1f, 1f, 0.14f);
        public static readonly Color Muted = new(0.74f, 0.79f, 0.86f, 1f);
        public static readonly Color DarkText = new(0.08f, 0.08f, 0.09f, 1f);

        public static readonly Vector2 Center = new(0.5f, 0.5f), Top = new(0.5f, 1f), Bottom = new(0.5f, 0f);
        public static readonly Vector2 BottomLeft = new(0f, 0f), BottomRight = new(1f, 0f);
        public static readonly Vector2 TopLeft = new(0f, 1f), TopRight = new(1f, 1f);

        public static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = Center;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        public static RectTransform Stretch(string name, Transform parent)
        {
            RectTransform rect = Rect(name, parent, Vector2.zero, Vector2.zero, Vector2.zero);
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        public static Image Picture(string name, Transform parent, string sprite, Vector2 anchor, Vector2 position, Vector2 size, Color color)
        {
            var image = Rect(name, parent, anchor, position, size).gameObject.AddComponent<Image>();
            image.sprite = ArtPipeline.Sprite(sprite);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Rounded box that also blocks clicks.</summary>
        public static Image Box(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color color, float corner = 1.6f)
        {
            Image image = Picture(name, parent, "panel", anchor, position, size, color);
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = corner;
            image.raycastTarget = true;
            return image;
        }

        public static Image Bar(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color color)
        {
            Picture(name + "Back", parent, "square", anchor, position, size, new Color(1f, 1f, 1f, 0.16f));
            Image fill = Picture(name, parent, "square", anchor, position, size, color);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            return fill;
        }

        /// <summary>Shipped with the game: a browser has no system fonts to borrow Cyrillic and Uzbek letters from.</summary>
        private static Font GameFont => AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/LiberationSans.ttf")
            ?? throw new System.IO.FileNotFoundException("Assets/Art/Fonts/LiberationSans.ttf");

        public static Text Label(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 box, int size,
            TextAnchor align = TextAnchor.MiddleCenter, string value = "")
        {
            var text = Rect(name, parent, anchor, position, box).gameObject.AddComponent<Text>();
            text.font = GameFont;
            text.text = value;
            text.fontSize = size;
            text.alignment = align;
            text.color = Color.white;
            text.raycastTarget = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 12;
            text.resizeTextMaxSize = size;
            return text;
        }

        public static Text Localized(Text text, string key)
        {
            text.gameObject.AddComponent<LocalizedText>().Configure(key);
            return text;
        }

        public static (Button, Image) IconButton(string name, Transform parent, string icon, Vector2 anchor, Vector2 position, float size)
        {
            Image back = Picture(name, parent, "circle", anchor, position, Vector2.one * size, ButtonBack);
            back.raycastTarget = true;
            Image image = Picture("Icon", back.transform, icon, Center, Vector2.zero, Vector2.one * (size * 0.56f), Color.white);
            return (back.gameObject.AddComponent<Button>(), image);
        }

        public static (Button button, Text text) TextButton(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size,
            Color back, Color front, int font, string key = null)
        {
            Image image = Box(name, parent, anchor, position, size, back);
            Text text = Label("Text", image.transform, Center, Vector2.zero, size - new Vector2(24f, 12f), font);
            text.color = front;
            if (key != null) Localized(text, key);
            return (image.gameObject.AddComponent<Button>(), text);
        }

        /// <summary>Text box for the login form; passwords show as dots.</summary>
        public static InputField Field(string name, Transform parent, Vector2 position, Vector2 size, string placeholderKey, bool password)
        {
            Image back = Box(name, parent, Center, position, size, new Color(1f, 1f, 1f, 0.13f));
            var field = back.gameObject.AddComponent<InputField>();
            Text text = Label("Text", back.transform, Center, Vector2.zero, size - new Vector2(44f, 14f), 36, TextAnchor.MiddleLeft);
            text.resizeTextForBestFit = false;
            text.supportRichText = false;
            Text hint = Localized(Label("Placeholder", back.transform, Center, Vector2.zero, size - new Vector2(44f, 14f), 32, TextAnchor.MiddleLeft), placeholderKey);
            hint.color = new Color(Muted.r, Muted.g, Muted.b, 0.6f);
            hint.fontStyle = FontStyle.Italic;
            field.textComponent = text;
            field.placeholder = hint;
            field.targetGraphic = back;
            field.lineType = InputField.LineType.SingleLine;
            field.contentType = password ? InputField.ContentType.Password : InputField.ContentType.Standard;
            field.characterLimit = password ? 72 : 16;
            return field;
        }

        public static Slider Slider(Transform parent, Vector2 position, float width, float min, float max)
        {
            RectTransform rect = Rect("Slider", parent, Center, position, new Vector2(width, 50f));
            var slider = rect.gameObject.AddComponent<Slider>();
            Image track = Box("Track", rect, Center, Vector2.zero, new Vector2(width, 14f), new Color(1f, 1f, 1f, 0.25f), 5f);
            track.raycastTarget = true;
            RectTransform fillArea = Stretch("FillArea", rect);
            fillArea.offsetMin = new Vector2(0f, 18f);
            fillArea.offsetMax = new Vector2(0f, -18f);
            Image fill = Box("Fill", fillArea, Center, Vector2.zero, Vector2.zero, Accent, 5f);
            fill.raycastTarget = false;
            RectTransform handleArea = Stretch("HandleArea", rect);
            Image handle = Picture("Handle", handleArea, "circle", Center, Vector2.zero, new Vector2(50f, 0f), Color.white);
            handle.raycastTarget = true;
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = min;
            slider.maxValue = max;
            return slider;
        }

        /// <summary>Fills a masked frame with a map that follows the car.</summary>
        public static MapView Map(RectTransform frame, Transform car, float pixelsPerMetre, float edge, float markerSize)
        {
            var view = frame.gameObject.AddComponent<MapView>();
            view.car = car;
            view.pixelsPerMetre = pixelsPerMetre;
            view.edgePixels = edge;
            view.pivot = Rect("Pivot", frame, Center, Vector2.zero, Vector2.zero);
            RectTransform map = Rect("Map", view.pivot, Center, Vector2.zero, Vector2.one * 100f);
            view.map = map.gameObject.AddComponent<RawImage>();
            view.map.raycastTarget = false;
            view.route = Rect("Route", map, Center, Vector2.zero, Vector2.one * 10f).gameObject.AddComponent<RouteGraphic>();
            view.route.color = new Color(0.22f, 0.62f, 1f, 1f);
            view.route.width = markerSize * 0.24f;
            view.route.raycastTarget = false;
            Image target = Picture("Target", view.pivot, "pin", Center, Vector2.zero, Vector2.one * (markerSize * 1.25f), Accent);
            view.targetIcon = target;
            view.targetMarker = target.rectTransform;
            view.personIcon = ArtPipeline.Sprite("person");
            view.pinIcon = ArtPipeline.Sprite("pin");
            Picture("Car", frame, "nav_marker", Center, Vector2.zero, Vector2.one * markerSize, new Color(1f, 0.95f, 0.85f));
            return view;
        }
    }
}
