using TaxiEmpire.Player;
using TaxiEmpire.Taxi;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using static TaxiEmpire.EditorTools.UiKit;

namespace TaxiEmpire.EditorTools
{
    /// <summary>Creates the HUD, the order app, the weather panel and the pause menu (reference size 1920 x 1080).</summary>
    public static class HudBuilder
    {
        public sealed class Links
        {
            public PlayerController Player;
            public CameraController View;
            public VehicleController Car;
            public ServiceStation Station;
            public TrafficRules Rules;
        }

        public static MobileControls Build(Links links)
        {
            var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            RectTransform look = Stretch("LookArea", canvasGo.transform);
            look.gameObject.AddComponent<Image>().color = Color.clear;
            look.gameObject.AddComponent<LookArea>().view = links.View;

            RectTransform safe = Stretch("SafeArea", canvasGo.transform);
            safe.gameObject.AddComponent<SafeAreaFitter>();
            RectTransform driving = Stretch("Driving", safe);
            var view = new HudController.View { drivingGroup = driving.gameObject };

            MobileControls controls = Touch(canvasGo, driving);
            TopRow(driving, view);
            Speedometer(driving, view);
            Minimap(driving, links.Car.transform);
            Orders(canvasGo, driving, links);
            Environment(canvasGo, driving);
            BuildPause(safe, view);
            OrderHud messages = canvasGo.GetComponent<OrderHud>();
            Dealership(canvasGo, driving, links.Car);
            OnlinePanel(canvasGo, driving, messages);
            StartScreen(canvasGo, safe, driving);

            view.fps = Label("Fps", safe, BottomLeft, new Vector2(80f, 24f), new Vector2(140f, 34f), 24);
            view.fps.gameObject.SetActive(false);
            canvasGo.AddComponent<HudController>().Configure(links.Player, view);
            return controls;
        }

        private static MobileControls Touch(GameObject canvas, RectTransform driving)
        {
            Image wheelImage = Picture("SteeringWheel", driving, "wheel", BottomLeft, new Vector2(250f, 235f), new Vector2(370f, 370f), new Color(1f, 1f, 1f, 0.8f));
            wheelImage.raycastTarget = true;
            var wheel = wheelImage.gameObject.AddComponent<SteeringWheelControl>();
            RectTransform arrows = Stretch("Arrows", driving);
            HoldButton left = Pedal("Left", arrows, "arrow_left", BottomLeft, new Vector2(150f, 170f), 200f, 3.2f, 6f);
            HoldButton right = Pedal("Right", arrows, "arrow_left", BottomLeft, new Vector2(385f, 170f), 200f, 3.2f, 6f);
            right.transform.GetChild(0).localScale = new Vector3(-1f, 1f, 1f);
            HoldButton gas = Pedal("Gas", driving, "gas", BottomRight, new Vector2(-150f, 205f), 250f, 3.5f, 6f);
            HoldButton brake = Pedal("Brake", driving, "brake", BottomRight, new Vector2(-415f, 165f), 210f, 4.5f, 9f);
            HoldButton hand = Pedal("Handbrake", driving, "handbrake", BottomRight, new Vector2(-395f, 370f), 135f, 20f, 20f);
            HoldButton horn = Pedal("Horn", driving, "horn", BottomRight, new Vector2(-130f, 430f), 120f, 20f, 20f);
            var controls = canvas.AddComponent<MobileControls>();
            controls.Configure(wheel, arrows.gameObject, left, right, gas, brake, hand, horn);
            return controls;
        }

        private static HoldButton Pedal(string name, Transform parent, string icon, Vector2 anchor, Vector2 position, float size, float rise, float fall)
        {
            Image back = Picture(name, parent, "circle", anchor, position, Vector2.one * size, ButtonBack);
            back.raycastTarget = true;
            Picture("Icon", back.transform, icon, Center, Vector2.zero, Vector2.one * (size * 0.6f), Color.white);
            var button = back.gameObject.AddComponent<HoldButton>();
            button.Configure(rise, fall);
            return button;
        }

        private static void TopRow(RectTransform driving, HudController.View view)
        {
            (view.pauseButton, _) = IconButton("Pause", driving, "pause", TopLeft, new Vector2(75f, -72f), 96f);
            (view.cameraButton, _) = IconButton("Camera", driving, "camera", TopLeft, new Vector2(185f, -72f), 96f);
            (view.leftSignalButton, view.leftSignal) = IconButton("SignalLeft", driving, "arrow_left", Top, new Vector2(-165f, -72f), 96f);
            (view.headlightsButton, view.headlights) = IconButton("Headlights", driving, "headlight", Top, new Vector2(-55f, -72f), 96f);
            (view.wipersButton, view.wipers) = IconButton("Wipers", driving, "wiper", Top, new Vector2(55f, -72f), 96f);
            (view.rightSignalButton, view.rightSignal) = IconButton("SignalRight", driving, "arrow_left", Top, new Vector2(165f, -72f), 96f);
            view.rightSignal.transform.localScale = new Vector3(-1f, 1f, 1f);
        }

        private static void Speedometer(RectTransform driving, HudController.View view)
        {
            Image dial = Picture("Speedometer", driving, "circle", TopRight, new Vector2(-150f, -150f), new Vector2(240f, 240f), ButtonBack);
            view.dial = dial.gameObject;
            view.rpmBar = Picture("Rpm", dial.transform, "ring", Center, Vector2.zero, new Vector2(240f, 240f), Accent);
            view.rpmBar.type = Image.Type.Filled;
            view.rpmBar.fillMethod = Image.FillMethod.Radial360;
            view.rpmBar.fillOrigin = (int)Image.Origin360.Bottom;
            view.rpmBar.fillClockwise = true;
            view.speed = Label("Speed", dial.transform, Center, new Vector2(0f, 26f), new Vector2(220f, 96f), 86, value: "0");
            Localized(Label("Unit", dial.transform, Center, new Vector2(0f, -32f), new Vector2(190f, 38f), 27), "hud.kmh");
            view.gear = Label("Gear", dial.transform, Center, new Vector2(0f, -70f), new Vector2(100f, 42f), 35, value: "N");
            view.gear.color = Accent;
        }

        private static void Minimap(RectTransform driving, Transform car)
        {
            Image frame = Picture("Minimap", driving, "circle", TopLeft, new Vector2(165f, -275f), Vector2.one * 274f, new Color(0.08f, 0.10f, 0.13f, 1f));
            frame.gameObject.AddComponent<Canvas>();   // redrawing the moving map does not touch the rest of the HUD
            var inside = Picture("Mask", frame.transform, "circle", Center, Vector2.zero, Vector2.one * 262f, Color.white);
            inside.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            Map(inside.rectTransform, car, 0.95f, 112f, 34f);
            Picture("Rim", frame.transform, "ring", Center, Vector2.zero, Vector2.one * 276f, new Color(0.85f, 0.88f, 0.93f, 0.55f));
        }

        // ------------------------------------------------------------ work
        private static void Orders(GameObject canvas, RectTransform driving, Links links)
        {
            var hud = canvas.AddComponent<OrderHud>();
            (hud.vehicle, hud.state, hud.wipers) = (links.Car, links.Car.GetComponent<VehicleState>(), links.Car.GetComponent<WiperController>());
            (hud.station, hud.rules) = (links.Station, links.Rules);

            Image status = Box("Status", driving, TopLeft, new Vector2(437f, -72f), new Vector2(380f, 92f), ButtonBack);
            hud.cash = Label("Cash", status.transform, Center, new Vector2(-86f, 14f), new Vector2(190f, 48f), 38, TextAnchor.MiddleLeft);
            hud.cash.color = Accent;
            Picture("Star", status.transform, "star", Center, new Vector2(68f, 14f), Vector2.one * 34f, Accent);
            hud.rating = Label("Rating", status.transform, Center, new Vector2(124f, 14f), new Vector2(72f, 44f), 32, TextAnchor.MiddleLeft);
            hud.level = Label("Level", status.transform, Center, new Vector2(-104f, -24f), new Vector2(154f, 32f), 22, TextAnchor.MiddleLeft);
            hud.level.color = Muted;
            hud.xpBar = Bar("Xp", status.transform, Center, new Vector2(74f, -24f), new Vector2(190f, 10f), new Color(0.35f, 0.75f, 1f));

            Image card = Box("OrderCard", driving, TopRight, new Vector2(-235f, -418f), new Vector2(430f, 262f), ButtonBack);
            hud.cardTitle = Label("Title", card.transform, Center, new Vector2(0f, 96f), new Vector2(400f, 46f), 33);
            hud.cardTitle.color = Accent;
            hud.cardAddress = Label("Address", card.transform, Center, new Vector2(0f, 42f), new Vector2(400f, 58f), 28);
            hud.cardInfo = Label("Info", card.transform, Center, new Vector2(0f, -10f), new Vector2(400f, 42f), 28);
            (hud.cardButton, hud.cardButtonText) = TextButton("CardButton", card.transform, Center, new Vector2(0f, -80f), new Vector2(396f, 72f), Soft, Color.white, 29);

            Image hint = Box("TurnHint", driving, Top, new Vector2(0f, -180f), new Vector2(430f, 92f), new Color(0.06f, 0.24f, 0.52f, 0.86f));
            hint.raycastTarget = false;
            hud.hint = hint.gameObject;
            hud.hintIcon = Picture("Icon", hint.transform, "nav_straight", Center, new Vector2(-160f, 0f), Vector2.one * 64f, Color.white);
            hud.hintText = Label("Text", hint.transform, Center, new Vector2(40f, 0f), new Vector2(310f, 72f), 42);
            hud.turnSprites = new[] { ArtPipeline.Sprite("nav_straight"), ArtPipeline.Sprite("nav_right"), ArtPipeline.Sprite("nav_uturn"), ArtPipeline.Sprite("nav_left") };
            hud.arrivalSprite = ArtPipeline.Sprite("pin");
            hint.gameObject.SetActive(false);

            Image station = Box("Station", driving, Bottom, new Vector2(0f, 330f), new Vector2(820f, 116f), PanelBack);
            hud.stationPanel = station.gameObject;
            (hud.fillButton, hud.fillText) = TextButton("Fill", station.transform, Center, new Vector2(-200f, 0f), new Vector2(380f, 84f), Accent, DarkText, 30);
            (hud.repairButton, hud.repairText) = TextButton("Repair", station.transform, Center, new Vector2(200f, 0f), new Vector2(380f, 84f), Soft, Color.white, 30);

            Text message = Label("Toast", driving, Center, new Vector2(0f, 215f), new Vector2(1200f, 70f), 44);
            message.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2f, -2f);
            hud.toast = message.gameObject.AddComponent<CanvasGroup>();
            hud.toast.alpha = 0f;
            hud.toastText = message;

            Image help = Box("Help", driving, Bottom, new Vector2(0f, 120f), new Vector2(1240f, 200f), ButtonBack);
            help.raycastTarget = false;
            hud.help = help.gameObject;
            Localized(Label("Text", help.transform, Center, Vector2.zero, new Vector2(1190f, 176f), 26), "help.keys");

            // list of offers
            Image offers = Box("Offers", driving, Center, new Vector2(0f, 10f), new Vector2(1160f, 800f), PanelBack);
            hud.offersPanel = offers.gameObject;
            Localized(Label("Title", offers.transform, Center, new Vector2(0f, 345f), new Vector2(900f, 66f), 48), "order.offers");
            hud.rows = new OrderHud.OfferRow[4];
            for (int k = 0; k < hud.rows.Length; k++)
            {
                Image row = Box("Offer_" + k, offers.transform, Center, new Vector2(0f, 232f - 142f * k), new Vector2(1090f, 130f), RowBack);
                var r = new OrderHud.OfferRow { root = row.gameObject };
                r.title = Label("Class", row.transform, Center, new Vector2(-400f, 34f), new Vector2(250f, 44f), 32, TextAnchor.MiddleLeft);
                r.title.color = Accent;
                r.details = Label("Details", row.transform, Center, new Vector2(0f, 34f), new Vector2(520f, 40f), 25, TextAnchor.MiddleLeft);
                r.details.color = Muted;
                r.route = Label("Route", row.transform, Center, new Vector2(-135f, -22f), new Vector2(780f, 58f), 28, TextAnchor.MiddleLeft);
                r.price = Label("Price", row.transform, Center, new Vector2(340f, 32f), new Vector2(150f, 50f), 40);
                (r.accept, _) = TextButton("Accept", row.transform, Center, new Vector2(430f, -24f), new Vector2(210f, 66f), Accent, DarkText, 28, "order.accept");
                r.price.rectTransform.anchoredPosition = new Vector2(430f, 36f);
                hud.rows[k] = r;
            }
            Text none = Localized(Label("Empty", offers.transform, Center, Vector2.zero, new Vector2(900f, 60f), 34), "order.none");
            none.color = Muted;
            hud.emptyText = none.gameObject;
            (hud.closeOffers, _) = TextButton("Close", offers.transform, Center, new Vector2(0f, -346f), new Vector2(420f, 72f), Soft, Color.white, 32, "common.close");

            // trip result
            Image result = Box("Result", driving, Center, new Vector2(0f, 40f), new Vector2(620f, 480f), PanelBack);
            hud.resultPanel = result.gameObject;
            Localized(Label("Title", result.transform, Center, new Vector2(0f, 180f), new Vector2(560f, 60f), 42), "result.title");
            hud.stars = new Image[5];
            for (int k = 0; k < 5; k++)
                hud.stars[k] = Picture("Star_" + k, result.transform, "star", Center, new Vector2(-150f + 75f * k, 102f), Vector2.one * 66f, Accent);
            hud.resultText = Label("Lines", result.transform, Center, new Vector2(0f, -26f), new Vector2(520f, 170f), 36);
            (hud.resultButton, _) = TextButton("Ok", result.transform, Center, new Vector2(0f, -172f), new Vector2(340f, 76f), Accent, DarkText, 34, "common.ok");
        }

        // ------------------------------------------------------------ time and weather
        private static void Environment(GameObject canvas, RectTransform driving)
        {
            var hud = canvas.AddComponent<EnvironmentHud>();
            Image button = Box("ClockButton", driving, TopRight, new Vector2(-392f, -72f), new Vector2(206f, 92f), ButtonBack);
            hud.openButton = button.gameObject.AddComponent<Button>();
            hud.clock = Label("Clock", button.transform, Center, new Vector2(34f, 0f), new Vector2(118f, 60f), 40);
            hud.weatherIcon = Picture("Weather", button.transform, "weather_clear", Center, new Vector2(-58f, 0f), Vector2.one * 62f, Color.white);
            string[] icons = { "weather_clear", "weather_cloudy", "weather_rain", "weather_fog" };
            string[] keys = { "weather.clear", "weather.cloudy", "weather.rain", "weather.fog" };
            hud.weatherSprites = System.Array.ConvertAll(icons, ArtPipeline.Sprite);

            // sits low on the screen so the sky above stays visible while it changes
            Image panel = Box("EnvironmentPanel", driving, Bottom, new Vector2(0f, 268f), new Vector2(1120f, 500f), new Color(0.07f, 0.09f, 0.13f, 0.90f));
            hud.panel = panel.gameObject;
            Transform p = panel.transform;
            Localized(Label("Title", p, Center, new Vector2(0f, 205f), new Vector2(800f, 56f), 40), "env.title");
            Text caption = Localized(Label("TimeCaption", p, Center, new Vector2(-400f, 130f), new Vector2(260f, 50f), 30, TextAnchor.MiddleLeft), "env.time");
            caption.color = Muted;
            hud.hour = Slider(p, new Vector2(50f, 130f), 600f, 0f, 23.99f);
            hud.hourValue = Label("Hour", p, Center, new Vector2(450f, 130f), new Vector2(140f, 56f), 42);
            hud.hourValue.color = Accent;
            hud.weatherButtons = new Button[4];
            for (int k = 0; k < 4; k++)
            {
                Image back = Box("Weather_" + k, p, Center, new Vector2(-399f + 266f * k, 14f), new Vector2(250f, 136f), Soft);
                hud.weatherButtons[k] = back.gameObject.AddComponent<Button>();
                Picture("Icon", back.transform, icons[k], Center, new Vector2(0f, 20f), Vector2.one * 76f, Color.white);
                Localized(Label("Name", back.transform, Center, new Vector2(0f, -44f), new Vector2(230f, 38f), 27), keys[k]);
            }
            (hud.flowButton, hud.flowValue) = Toggle(p, "env.flow", -270f);
            (hud.automaticButton, hud.automaticValue) = Toggle(p, "env.auto", 270f);
            (hud.closeButton, _) = TextButton("Close", p, Center, new Vector2(0f, -205f), new Vector2(360f, 62f), Soft, Color.white, 28, "common.close");
        }

        private static (Button, Text) Toggle(Transform parent, string key, float x)
        {
            Image back = Box(key, parent, Center, new Vector2(x, -115f), new Vector2(516f, 74f), RowBack);
            Localized(Label("Caption", back.transform, Center, new Vector2(-66f, 0f), new Vector2(350f, 56f), 26, TextAnchor.MiddleLeft), key);
            Text value = Label("Value", back.transform, Center, new Vector2(184f, 0f), new Vector2(130f, 56f), 28);
            value.color = Accent;
            return (back.gameObject.AddComponent<Button>(), value);
        }

        // ------------------------------------------------------------ pause
        private static void BuildPause(Transform parent, HudController.View view)
        {
            RectTransform dim = Stretch("PausePanel", parent);
            dim.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
            view.pausePanel = dim.gameObject;
            Transform p = Box("Panel", dim, Center, Vector2.zero, new Vector2(1000f, 1010f), PanelBack, 1f).transform;
            Localized(Label("Title", p, Center, new Vector2(0f, 440f), new Vector2(900f, 80f), 58), "pause.title");

            view.sensitivity = Slider(Row(p, "settings.sensitivity", 345f), new Vector2(220f, 0f), 390f, 0.5f, 1.8f);
            view.volume = Slider(Row(p, "settings.volume", 255f), new Vector2(220f, 0f), 390f, 0f, 1f);
            (view.graphicsButton, view.graphicsValue) = ChoiceRow(p, "settings.graphics", 165f);
            (view.touchButton, view.touchValue) = ChoiceRow(p, "settings.touch", 75f);
            (view.schemeButton, view.schemeValue) = ChoiceRow(p, "settings.scheme", -15f);
            (view.languageButton, view.languageValue) = ChoiceRow(p, "settings.language", -105f);

            (view.recoverButton, _) = TextButton("Recover", p, Center, new Vector2(-228f, -210f), new Vector2(444f, 82f), Soft, Color.white, 30, "pause.recover");
            (view.menuButton, _) = TextButton("MainMenu", p, Center, new Vector2(228f, -210f), new Vector2(444f, 82f), Soft, Color.white, 34, "pause.menu");
            (view.quitButton, _) = TextButton("Quit", p, Center, new Vector2(0f, -306f), new Vector2(900f, 82f), Soft, Color.white, 36, "pause.quit");
            (view.resumeButton, _) = TextButton("Resume", p, Center, new Vector2(0f, -412f), new Vector2(900f, 96f), Accent, DarkText, 40, "pause.resume");
        }

        // ------------------------------------------------------------ dealership
        private static void Dealership(GameObject canvas, RectTransform driving, VehicleController car)
        {
            var hud = canvas.AddComponent<GarageHud>();
            hud.vehicle = car;
            (hud.openButton, _) = IconButton("Garage", driving, "car", TopRight, new Vector2(-555f, -72f), 96f);

            // the city dims behind the dealership, the driving buttons with it
            RectTransform shade = Stretch("Dealership", canvas.transform);
            shade.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.03f, 0.05f, 0.78f);
            Image panel = Box("Panel", shade, Center, new Vector2(0f, 0f), new Vector2(1540f, 940f), PanelBack);
            hud.panel = shade.gameObject;
            Transform p = panel.transform;
            hud.title = Label("Title", p, Center, new Vector2(-260f, 412f), new Vector2(900f, 70f), 48, TextAnchor.MiddleLeft);
            hud.balance = Label("Balance", p, Center, new Vector2(560f, 412f), new Vector2(340f, 60f), 42, TextAnchor.MiddleRight);
            hud.balance.color = Accent;
            hud.tabs = new Button[4];
            for (int k = 0; k < 4; k++)
            {
                (Button tab, Text tabText) = TextButton("Tab_" + k, p, Center, new Vector2(-540f + 360f * k, 336f), new Vector2(340f, 62f), Soft, Color.white, 30,
                    "garage.tab." + k);
                tabText.raycastTarget = false;
                hud.tabs[k] = tab;
            }
            hud.rows = new GarageHud.Row[7];
            for (int k = 0; k < hud.rows.Length; k++)
            {
                Image back = Box("Car_" + k, p, Center, new Vector2(0f, 258f - 97f * k), new Vector2(1460f, 88f), RowBack);
                Transform r = back.transform;
                var row = new GarageHud.Row { root = back.gameObject };
                row.swatch = Picture("Paint", r, "circle", Center, new Vector2(-672f, 0f), Vector2.one * 58f, Color.white);
                Picture("Icon", row.swatch.transform, "car", Center, Vector2.zero, Vector2.one * 38f, new Color(0f, 0f, 0f, 0.45f));
                row.name = Label("Name", r, Center, new Vector2(-450f, 15f), new Vector2(360f, 44f), 32, TextAnchor.MiddleLeft);
                row.kind = Label("Class", r, Center, new Vector2(-450f, -24f), new Vector2(360f, 32f), 24, TextAnchor.MiddleLeft);
                row.kind.color = Accent;
                row.stats = Label("Stats", r, Center, new Vector2(70f, 15f), new Vector2(660f, 38f), 25, TextAnchor.MiddleLeft);
                row.note = Label("Clients", r, Center, new Vector2(70f, -22f), new Vector2(660f, 34f), 23, TextAnchor.MiddleLeft);
                row.note.color = Muted;
                (row.action, row.actionText) = TextButton("Action", r, Center, new Vector2(568f, 0f), new Vector2(300f, 70f), Accent, DarkText, 28);
                hud.rows[k] = row;
            }
            (hud.closeButton, _) = TextButton("Close", p, Center, new Vector2(0f, -425f), new Vector2(420f, 64f), Soft, Color.white, 32, "common.close");
            hud.status = Label("Status", p, Center, new Vector2(-490f, -425f), new Vector2(520f, 60f), 28);
        }

        // ------------------------------------------------------------ shared city
        private static void OnlinePanel(GameObject canvas, RectTransform driving, OrderHud messages)
        {
            var hud = canvas.AddComponent<OnlineHud>();
            hud.messages = messages;
            Image panel = Box("Online", driving, TopLeft, new Vector2(215f, -548f), new Vector2(400f, 236f), ButtonBack);
            panel.raycastTarget = false;
            hud.panel = panel.gameObject;
            Picture("Trophy", panel.transform, "trophy", Center, new Vector2(-166f, 88f), Vector2.one * 36f, Accent);
            hud.title = Label("Title", panel.transform, Center, new Vector2(22f, 88f), new Vector2(330f, 40f), 24, TextAnchor.MiddleLeft);
            hud.title.color = Accent;
            hud.table = Label("Top", panel.transform, Center, new Vector2(0f, -18f), new Vector2(370f, 170f), 24, TextAnchor.UpperLeft);
            hud.table.resizeTextForBestFit = false;
            panel.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ start menu
        private static void StartScreen(GameObject canvas, RectTransform safe, RectTransform driving)
        {
            RectTransform root = Stretch("StartMenu", canvas.transform);
            root.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.03f, 0.05f, 0.55f);
            var view = new StartMenu.View { root = root.gameObject };
            Transform p = Box("Panel", root, Center, Vector2.zero, new Vector2(980f, 920f), PanelBack, 1f).transform;
            Label("Title", p, Center, new Vector2(0f, 382f), new Vector2(900f, 90f), 74, value: "TAXI EMPIRE 3D").color = Accent;
            Localized(Label("Subtitle", p, Center, new Vector2(0f, 318f), new Vector2(900f, 44f), 30), "menu.subtitle").color = Muted;
            (view.languageButton, view.languageText) = TextButton("Language", p, Center, new Vector2(352f, 438f), new Vector2(220f, 54f), ButtonBack, Accent, 26);

            RectTransform form = Stretch("Form", p);
            view.form = form.gameObject;
            view.formTitle = Label("FormTitle", form, Center, new Vector2(0f, 232f), new Vector2(800f, 56f), 40);
            view.nameField = Field("Name", form, new Vector2(0f, 142f), new Vector2(720f, 88f), "menu.name", false);
            view.passwordField = Field("Password", form, new Vector2(0f, 40f), new Vector2(720f, 88f), "menu.password", true);
            (view.enterButton, view.enterText) = TextButton("Enter", form, Center, new Vector2(0f, -68f), new Vector2(720f, 92f), Accent, DarkText, 38);
            (view.switchButton, view.switchText) = TextButton("Switch", form, Center, new Vector2(0f, -168f), new Vector2(720f, 68f), Soft, Color.white, 30);
            (view.guestButton, _) = TextButton("Guest", form, Center, new Vector2(0f, -256f), new Vector2(720f, 64f), ButtonBack, Muted, 26, "menu.guest");

            RectTransform ready = Stretch("Ready", p);
            view.ready = ready.gameObject;
            view.greeting = Label("Greeting", ready, Center, new Vector2(0f, 228f), new Vector2(860f, 56f), 40);
            Localized(Label("Cloud", ready, Center, new Vector2(0f, 172f), new Vector2(860f, 40f), 25), "menu.cloud").color = Muted;
            (view.singleButton, _) = TextButton("Single", ready, Center, new Vector2(0f, 72f), new Vector2(720f, 100f), Accent, DarkText, 40, "menu.single");
            (view.multiButton, _) = TextButton("Multi", ready, Center, new Vector2(0f, -46f), new Vector2(720f, 100f), new Color(0.22f, 0.56f, 0.98f, 1f), Color.white, 38, "menu.multi");
            (view.logoutButton, _) = TextButton("Logout", ready, Center, new Vector2(0f, -166f), new Vector2(720f, 66f), Soft, Color.white, 28, "menu.logout");

            view.status = Label("Status", p, Center, new Vector2(0f, -360f), new Vector2(900f, 90f), 28);
            root.gameObject.AddComponent<StartMenu>().Configure(view, driving.gameObject);
        }

        private static Transform Row(Transform parent, string key, float y)
        {
            Image row = Box(key, parent, Center, new Vector2(0f, y), new Vector2(900f, 80f), RowBack);
            Localized(Label("Caption", row.transform, Center, new Vector2(-215f, 0f), new Vector2(400f, 66f), 33, TextAnchor.MiddleLeft), key);
            return row.transform;
        }

        private static (Button, Text) ChoiceRow(Transform parent, string key, float y)
        {
            Transform row = Row(parent, key, y);
            (Button button, Text value) = TextButton("Choice", row, Center, new Vector2(220f, 0f), new Vector2(390f, 62f), ButtonBack, Accent, 33);
            return (button, value);
        }
    }
}
