using System;
using System.Collections.Generic;
using System.Linq;
using TaxiEmpire.Audio;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using static TaxiEmpire.EditorTools.UiKit;

namespace TaxiEmpire.EditorTools
{
    /// <summary>Assembles the drivable Karvon S1: physics, lights, wipers, mirror and the working instrument panel.</summary>
    public static class CarPrefabBuilder
    {
        public const string PrefabPath = "Assets/Prefabs/KarvonS1.prefab";
        private const string DefinitionPath = "Assets/ScriptableObjects/KarvonS1.asset";
        private const string DatabasePath = "Assets/ScriptableObjects/VehicleDatabase.asset";
        private const string MirrorTexturePath = "Assets/Settings/MirrorView.renderTexture";
        private const float SuspensionTravel = 0.2f;

        public static GameObject Build(int vehicleLayer)
        {
            VehicleDefinition data = LoadOrCreate<VehicleDefinition>(DefinitionPath);
            var root = new GameObject("KarvonS1");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.CarModel));
                model.name = "Model";
                model.transform.SetParent(root.transform, false);
                Dictionary<string, Transform> parts = model.GetComponentsInChildren<Transform>()
                    .GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());

                var body = root.AddComponent<Rigidbody>();
                body.mass = data.massKg;
                body.linearDamping = 0.02f;
                body.angularDamping = 0.15f;
                AddBox(root, new Vector3(0f, 0.60f, 0f), new Vector3(1.78f, 0.66f, 4.5f));
                AddBox(root, new Vector3(0f, 1.15f, -0.35f), new Vector3(1.25f, 0.55f, 1.9f));

                string[] names = { "FL", "FR", "RL", "RR" };
                var holder = new GameObject("WheelColliders");
                holder.transform.SetParent(root.transform, false);
                VehicleController.Wheel[] wheels = names.Select(n => CreateWheel(holder.transform, parts["Wheel_" + n], n)).ToArray();

                // the roof is so close to its lining that shadow maps would draw a moire pattern there
                parts["Lining"].GetComponent<Renderer>().receiveShadows = false;
                parts["SteeringWheel"].localRotation = Quaternion.Euler(22f, 0f, 0f);
                var controller = root.AddComponent<VehicleController>();
                controller.Configure(data, wheels, parts["SteeringWheel"]);

                var renderer = parts["Body"].GetComponent<Renderer>();
                Light[] lamps = { CreateHeadlamp(root.transform, -0.6f), CreateHeadlamp(root.transform, 0.6f) };
                GameObject left = parts["Signal_L"].gameObject, right = parts["Signal_R"].gameObject;
                left.SetActive(false);
                right.SetActive(false);
                var lights = root.AddComponent<VehicleLights>();
                lights.Configure(renderer, SlotOf(renderer, "CarHeadlight"), SlotOf(renderer, "CarTaillight"), lamps, new[] { left }, new[] { right });
                var state = root.AddComponent<VehicleState>();
                root.AddComponent<VehicleAudio>();

                WiperController wipers = BuildWipers(root, parts["Windshield"]);
                BuildMirror(root, parts["MirrorGlass"]);
                BuildDashboard(root, controller, lights, state, wipers);

                foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = vehicleLayer;
                BuildRainShelter(root);

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                data.prefab = prefab;
                EditorUtility.SetDirty(data);
                VehicleDatabase database = LoadOrCreate<VehicleDatabase>(DatabasePath);
                database.SetVehicles(new[] { data });
                EditorUtility.SetDirty(database);
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------ cabin equipment
        /// <summary>The two arms sit in the plane of the windscreen; sizes match the RainGlass shader.</summary>
        private static WiperController BuildWipers(GameObject root, Transform glass)
        {
            var glassRenderer = glass.GetComponent<MeshRenderer>();
            Material[] set = glassRenderer.sharedMaterials;
            for (int k = 0; k < set.Length; k++)
                if (set[k].name == "Windshield") set[k] = ArtPipeline.Material("RainGlass");
            glassRenderer.sharedMaterials = set;
            glassRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var slope = new Vector3(0f, 0.50f, -0.76f).normalized;
            Vector3 normal = Vector3.Cross(Vector3.right, slope);
            Material trim = ArtPipeline.Material("CarTrim");
            var wipers = root.AddComponent<WiperController>();
            wipers.arms = new Transform[2];
            (float x, float length)[] arms = { (-0.50f, 0.52f), (0.08f, 0.50f) };
            for (int k = 0; k < 2; k++)
            {
                var pivot = new GameObject("Wiper_" + k);
                pivot.transform.SetParent(root.transform, false);
                pivot.transform.SetLocalPositionAndRotation(new Vector3(arms[k].x, 0.905f, 1.045f) + slope * 0.03f + normal * 0.030f,
                    Quaternion.LookRotation(normal, slope));
                var arm = new GameObject("Arm").transform;
                arm.SetParent(pivot.transform, false);
                wipers.arms[k] = arm;
                float length = arms[k].length;
                Piece(arm, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.030f, 0.012f, 0.030f), trim, Quaternion.Euler(90f, 0f, 0f));
                Piece(arm, PrimitiveType.Cube, new Vector3(length * 0.32f, 0f, 0.016f), new Vector3(length * 0.64f, 0.014f, 0.008f), trim, Quaternion.identity);
                Piece(arm, PrimitiveType.Cube, new Vector3(length * 0.58f, 0.004f, 0.004f), new Vector3(length * 0.84f, 0.010f, 0.018f), trim, Quaternion.identity);
            }
            return wipers;
        }

        private static void Piece(Transform parent, PrimitiveType type, Vector3 position, Vector3 size, Material material, Quaternion rotation)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(position, rotation);
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static void BuildMirror(GameObject root, Transform glass)
        {
            var texture = AssetDatabase.LoadAssetAtPath<RenderTexture>(MirrorTexturePath);
            if (texture == null)
            {
                texture = new RenderTexture(640, 176, 24, RenderTextureFormat.ARGB32) { name = "MirrorView", antiAliasing = 2 };
                AssetDatabase.CreateAsset(texture, MirrorTexturePath);
            }
            Material view = ArtPipeline.Material("MirrorView");
            view.SetTexture("_BaseMap", texture);
            glass.GetComponent<MeshRenderer>().sharedMaterial = view;

            var go = new GameObject("MirrorCamera");
            go.transform.SetParent(root.transform, false);
            go.transform.SetLocalPositionAndRotation(new Vector3(0f, 1.31f, 0.16f), Quaternion.Euler(3f, 180f, 0f));
            Camera cam = go.AddComponent<Camera>();
            cam.targetTexture = texture;
            cam.fieldOfView = 15f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 260f;
            cam.depth = -5f;
            cam.enabled = false;
            UniversalAdditionalCameraData extra = cam.GetUniversalAdditionalCameraData();
            extra.renderShadows = false;
            extra.renderPostProcessing = false;
            extra.requiresColorOption = CameraOverrideOption.Off;
            extra.requiresDepthOption = CameraOverrideOption.Off;
            root.AddComponent<RearMirror>().mirror = cam;
        }

        private static RectTransform WorldCanvas(string name, Transform parent, Vector3 position, float tilt, Vector2 pixels, float scale)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasGroup));
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = pixels;
            rect.localScale = Vector3.one * scale;
            rect.SetLocalPositionAndRotation(position, Quaternion.Euler(tilt, 0f, 0f));
            return rect;
        }

        private static void BuildDashboard(GameObject root, VehicleController car, VehicleLights lights, VehicleState state, WiperController wipers)
        {
            var dash = root.AddComponent<Dashboard>();
            (dash.vehicle, dash.lights, dash.state, dash.wipers) = (car, lights, state, wipers);

            // instrument cluster behind the steering wheel
            RectTransform cluster = WorldCanvas("Cluster", root.transform, new Vector3(-0.36f, 0.962f, 0.6805f), 12f, new Vector2(1000f, 360f), 0.00036f);
            dash.cluster = cluster.GetComponent<CanvasGroup>();
            Picture("Back", cluster, "square", Center, Vector2.zero, new Vector2(1000f, 360f), new Color(0.012f, 0.013f, 0.016f, 1f));
            dash.rpmNeedle = Dial(cluster, "dial_rpm", -318f);
            dash.speedNeedle = Dial(cluster, "dial_speed", 318f);

            dash.gear = Label("Gear", cluster, Center, new Vector2(0f, 62f), new Vector2(140f, 92f), 84, value: "P");
            dash.gear.color = Accent;
            dash.clock = Label("Clock", cluster, Center, new Vector2(-48f, 2f), new Vector2(130f, 44f), 38, value: "15:30");
            dash.temperature = Label("Temperature", cluster, Center, new Vector2(66f, 2f), new Vector2(100f, 40f), 32, value: "20°C");
            dash.temperature.color = Muted;
            dash.odometer = Label("Odometer", cluster, Center, new Vector2(0f, -40f), new Vector2(230f, 36f), 30, value: "048210 km");
            dash.odometer.color = Muted;
            Picture("FuelIcon", cluster, "fuel", Center, new Vector2(-98f, -84f), Vector2.one * 34f, Color.white);
            dash.fuelBar = Bar("Fuel", cluster, Center, new Vector2(20f, -84f), new Vector2(176f, 14f), Color.white);
            Label("CoolantIcon", cluster, Center, new Vector2(-98f, -118f), new Vector2(46f, 34f), 28, value: "°C");
            dash.coolantBar = Bar("Coolant", cluster, Center, new Vector2(20f, -118f), new Vector2(176f, 14f), new Color(0.45f, 0.75f, 1f));

            dash.leftLamp = Picture("Left", cluster, "arrow_left", Center, new Vector2(-108f, 70f), Vector2.one * 56f, Color.gray);
            dash.rightLamp = Picture("Right", cluster, "arrow_left", Center, new Vector2(108f, 70f), Vector2.one * 56f, Color.gray);
            dash.rightLamp.transform.localScale = new Vector3(-1f, 1f, 1f);
            string[] icons = { "headlight", "handbrake", "wiper", "fuel", "wrench" };
            var lampsRow = new Image[icons.Length];
            for (int k = 0; k < icons.Length; k++)
                lampsRow[k] = Picture("Lamp_" + icons[k], cluster, icons[k], Center, new Vector2(-104f + 52f * k, 146f), Vector2.one * 40f, Color.gray);
            (dash.headlampLamp, dash.handbrakeLamp, dash.wiperLamp, dash.fuelLamp, dash.engineLamp) =
                (lampsRow[0], lampsRow[1], lampsRow[2], lampsRow[3], lampsRow[4]);

            // navigator in the middle of the dashboard
            RectTransform screen = WorldCanvas("Navigator", root.transform, new Vector3(0f, 0.9875f, 0.6415f), 10f, new Vector2(1060f, 660f), 0.00025f);
            dash.screen = screen.GetComponent<CanvasGroup>();
            screen.gameObject.AddComponent<RectMask2D>();
            Picture("Back", screen, "square", Center, Vector2.zero, new Vector2(1060f, 660f), new Color(0.06f, 0.075f, 0.10f, 1f));
            RectTransform frame = Rect("Map", screen, Center, new Vector2(0f, -70f), new Vector2(1060f, 520f));
            frame.gameObject.AddComponent<RectMask2D>();
            Map(frame, root.transform, 2.6f, 225f, 78f);
            dash.screenTitle = Label("Title", screen, Center, new Vector2(0f, 284f), new Vector2(1000f, 70f), 56);
            dash.screenInfo = Label("Info", screen, Center, new Vector2(0f, 222f), new Vector2(1000f, 56f), 44);
            dash.screenInfo.color = Accent;

            // daylight bouncing around the cabin; after dark it becomes the faint glow of the instruments
            var glow = new GameObject("DashGlow").AddComponent<Light>();
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(-0.1f, 1.24f, 0.12f);
            glow.type = LightType.Point;
            glow.color = new Color(0.86f, 0.92f, 1f);
            glow.range = 1.9f;
            glow.intensity = 0f;
            dash.cabinLight = glow;
        }

        private static RectTransform Dial(Transform parent, string face, float x)
        {
            Image dial = Picture(face, parent, face, Center, new Vector2(x, 0f), Vector2.one * 344f, Color.white);
            return Picture("Needle", dial.transform, "needle", Center, Vector2.zero, Vector2.one * 330f, new Color(1f, 0.28f, 0.10f)).rectTransform;
        }

        /// <summary>Volume that keeps raindrops out of the cabin.</summary>
        private static void BuildRainShelter(GameObject root)
        {
            var shelter = new GameObject("RainShelter") { layer = 2 };
            shelter.transform.SetParent(root.transform, false);
            var box = shelter.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = new Vector3(0f, 0.95f, -0.35f);
            box.size = new Vector3(1.6f, 0.95f, 2.5f);
        }

        // ------------------------------------------------------------ chassis
        private static VehicleController.Wheel CreateWheel(Transform holder, Transform visual, string id)
        {
            var go = new GameObject("WC_" + id);
            go.transform.SetParent(holder, false);
            // The collider sits at the top of the suspension; at rest the wheel hangs half the travel below it.
            go.transform.position = visual.position + Vector3.up * (SuspensionTravel * 0.5f);
            var c = go.AddComponent<WheelCollider>();
            c.radius = 0.33f;
            c.mass = 20f;
            c.wheelDampingRate = 0.4f;
            c.suspensionDistance = SuspensionTravel;
            c.forceAppPointDistance = 0.12f;
            c.suspensionSpring = new JointSpring { spring = 34000f, damper = 3600f, targetPosition = 0.5f };
            c.forwardFriction = Friction(0.4f, 1f, 0.8f, 0.75f);
            c.sidewaysFriction = Friction(0.22f, 1f, 0.5f, 0.78f);
            return new VehicleController.Wheel { collider = c, visual = visual, front = id[0] == 'F' };
        }

        private static WheelFrictionCurve Friction(float slip, float peak, float slideSlip, float slide) => new()
        {
            extremumSlip = slip, extremumValue = peak, asymptoteSlip = slideSlip, asymptoteValue = slide, stiffness = 1f,
        };

        private static Light CreateHeadlamp(Transform root, float x)
        {
            var go = new GameObject(x < 0f ? "Headlamp_L" : "Headlamp_R");
            go.transform.SetParent(root, false);
            go.transform.SetLocalPositionAndRotation(new Vector3(x, 0.66f, 2.38f), Quaternion.Euler(6f, x * 5f, 0f));
            Light lamp = go.AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.color = new Color(1f, 0.95f, 0.85f);
            lamp.range = 48f;
            lamp.spotAngle = 74f;
            lamp.innerSpotAngle = 22f;
            lamp.intensity = 95f;
            lamp.shadows = LightShadows.None;
            lamp.enabled = false;
            return lamp;
        }

        private static void AddBox(GameObject root, Vector3 center, Vector3 size)
        {
            var box = root.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }

        internal static int SlotOf(Renderer renderer, string material)
        {
            int slot = Array.FindIndex(renderer.sharedMaterials, m => m != null && m.name == material);
            if (slot < 0) throw new InvalidOperationException($"{renderer.name} has no material slot '{material}'");
            return slot;
        }

        internal static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
