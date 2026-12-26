using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TaxiEmpire.Audio;
using TaxiEmpire.People;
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

        private const string SkinFolder = "Assets/Prefabs/Skins";
        private const string CabinPath = "Assets/Prefabs/CarCabin.prefab";
        private const string ShopDefinitionFolder = "Assets/ScriptableObjects/Cars";

        /// <summary>Parts that differ between models; everything else in the Karvon file is the cabin every model shares.</summary>
        private static readonly HashSet<string> SkinParts = new()
        {
            "Body", "Cabin", "Lining", "Windshield", "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR", "Signal_L", "Signal_R", "TaxiSign", "TaxiSignText",
            "RoofRails",
        };

        /// <summary>The car a new career starts in (one of the three economy cars can be taken instead).</summary>
        public const string Starter = "matiz";

        // dealership numbers: class, price, level, power, top speed, 0-100, braking, grip, mass, drive, tank, use per 100 km
        private static readonly Dictionary<string, (VehicleClass kind, int price, int level, float hp, float top, float sprint, float brake,
            float grip, float mass, Drivetrain drive, float tank, float use)> Shop = new()
        {
            // start: one of these three is the free first car
            ["matiz"] = (VehicleClass.Economy, 1000, 1, 51f, 145f, 15.0f, 8.2f, 0.97f, 820f, Drivetrain.Front, 35f, 6.0f),
            ["nexia2"] = (VehicleClass.Economy, 1300, 1, 85f, 175f, 12.0f, 8.4f, 0.98f, 1025f, Drivetrain.Front, 48f, 8.0f),
            ["spark"] = (VehicleClass.Economy, 1500, 1, 81f, 164f, 12.1f, 8.4f, 1.00f, 940f, Drivetrain.Front, 35f, 5.6f),
            // comfort
            ["nexia3"] = (VehicleClass.Comfort, 2000, 2, 106f, 175f, 11.5f, 8.8f, 1.02f, 1150f, Drivetrain.Front, 45f, 7.0f),
            ["lacetti"] = (VehicleClass.Comfort, 2600, 2, 109f, 185f, 11.0f, 9.0f, 1.04f, 1230f, Drivetrain.Front, 60f, 7.9f),
            ["cobalt"] = (VehicleClass.Comfort, 3000, 3, 106f, 170f, 11.7f, 8.8f, 1.02f, 1180f, Drivetrain.Front, 46f, 7.2f),
            // comfort+
            ["gentra"] = (VehicleClass.ComfortPlus, 3800, 3, 107f, 185f, 11.0f, 9.0f, 1.05f, 1250f, Drivetrain.Front, 60f, 7.6f),
            ["onix"] = (VehicleClass.ComfortPlus, 4500, 4, 110f, 185f, 10.7f, 9.2f, 1.07f, 1100f, Drivetrain.Front, 44f, 6.0f),
            ["monza"] = (VehicleClass.ComfortPlus, 5200, 5, 163f, 200f, 9.0f, 9.3f, 1.08f, 1250f, Drivetrain.Front, 48f, 6.2f),
            // business
            ["malibu1"] = (VehicleClass.Business, 7500, 6, 167f, 210f, 9.4f, 9.3f, 1.08f, 1550f, Drivetrain.Front, 70f, 9.4f),
            ["champion"] = (VehicleClass.Business, 9500, 6, 180f, 185f, 7.3f, 9.4f, 1.10f, 1500f, Drivetrain.Front, 48f, 4.2f),
            ["chazor"] = (VehicleClass.Business, 10500, 7, 197f, 185f, 7.9f, 9.4f, 1.10f, 1600f, Drivetrain.Front, 48f, 4.5f),
            ["songplus"] = (VehicleClass.Suv, 12000, 7, 197f, 170f, 8.5f, 9.2f, 1.07f, 1800f, Drivetrain.Front, 52f, 5.5f),
            ["malibu2"] = (VehicleClass.Business, 13500, 8, 250f, 230f, 7.0f, 9.8f, 1.12f, 1500f, Drivetrain.Front, 61f, 8.4f),
            ["leapmotor"] = (VehicleClass.Suv, 14500, 8, 272f, 170f, 6.9f, 9.6f, 1.10f, 2000f, Drivetrain.Rear, 60f, 3.5f),
            // premium
            ["mercedes_w221"] = (VehicleClass.Premium, 24000, 9, 388f, 250f, 5.4f, 10.4f, 1.16f, 1955f, Drivetrain.Rear, 90f, 11.5f),
            ["mercedes_s"] = (VehicleClass.Premium, 36000, 10, 435f, 250f, 4.9f, 10.8f, 1.20f, 2100f, Drivetrain.All, 76f, 9.0f),
            ["maybach"] = (VehicleClass.Luxury, 55000, 12, 503f, 250f, 4.8f, 10.8f, 1.20f, 2300f, Drivetrain.All, 76f, 11.0f),
            ["aurus"] = (VehicleClass.Luxury, 65000, 13, 598f, 250f, 6.0f, 10.6f, 1.15f, 2700f, Drivetrain.All, 80f, 15.0f),
            ["phantom"] = (VehicleClass.Luxury, 75000, 14, 571f, 250f, 5.3f, 10.6f, 1.16f, 2600f, Drivetrain.Rear, 100f, 16.0f),
            // not for sale: the present for playing seven days in a row
            ["tahoe"] = (VehicleClass.Suv, 30000, 1, 355f, 180f, 7.5f, 9.6f, 1.08f, 2500f, Drivetrain.All, 91f, 14.0f),
        };

        public static readonly HashSet<string> Gifts = new() { "tahoe" };

        public static GameObject Build(int vehicleLayer)
        {
            foreach (string folder in new[] { SkinFolder, ShopDefinitionFolder })
                if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));

            var models = new List<VehicleDefinition>();
            foreach (ArtPipeline.ShopCar car in ArtPipeline.ShopCars())
            {
                var n = Shop[car.id];
                VehicleDefinition d = LoadOrCreate<VehicleDefinition>($"{ShopDefinitionFolder}/{car.id}.asset");
                (d.id, d.brand, d.displayName, d.vehicleClass, d.price, d.unlockLevel) = (car.id, car.brand, car.name, n.kind, n.price, n.level);
                (d.powerHp, d.maxSpeedKmh, d.zeroToHundred, d.brakeDeceleration, d.handling, d.massKg, d.drivetrain) =
                    (n.hp, n.top, n.sprint, n.brake, n.grip, n.mass, n.drive);
                (d.tankLitres, d.litresPer100Km, d.serviceCost, d.passengerSeats) = (n.tank, n.use, 60 + n.price / 120, 4);
                d.gift = Gifts.Contains(car.id);
                d.skin = BuildSkin(car, vehicleLayer);
                d.paint = new Color(car.paint[0], car.paint[1], car.paint[2]);
                EditorUtility.SetDirty(d);
                models.Add(d);
            }
            // the cars of 0.6 and the ones 0.8 dropped are gone; their files would only confuse the database
            foreach (string old in new[] { "bahor_c4", "lochin_b6", "qoya_x5", "tulpor_p7", "shohona_l9", "tico", "nexia1", "equinox", "bmw5", "bmw7", "mercedes_e" })
            {
                AssetDatabase.DeleteAsset($"{ShopDefinitionFolder}/{old}.asset");
                AssetDatabase.DeleteAsset($"{SkinFolder}/{old}.prefab");
                AssetDatabase.DeleteAsset($"Assets/Materials/CarPaint_{old}.mat");
                AssetDatabase.DeleteAsset($"Assets/Art/Cars/Real_{old}.fbx");
            }
            AssetDatabase.DeleteAsset($"{SkinFolder}/karvon_s1.prefab");
            VehicleDefinition data = models.First(m => m.id == Starter);
            BuildCabinPrefab();

            var root = new GameObject("KarvonS1");
            try
            {
                var tub = new GameObject("Tub").transform;
                tub.SetParent(root.transform, false);
                var crew = new GameObject("Crew").transform;
                crew.SetParent(root.transform, false);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.CarModel));
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                model.name = "Model";
                model.transform.SetParent(tub, false);
                foreach (Transform part in model.transform.Cast<Transform>().ToArray())
                    if (SkinParts.Contains(part.name)) UnityEngine.Object.DestroyImmediate(part.gameObject);
                var skinObject = (GameObject)PrefabUtility.InstantiatePrefab(data.skin, root.transform);
                skinObject.name = "Skin";
                var skin = skinObject.GetComponent<CarSkin>();
                Dictionary<string, Transform> parts = model.GetComponentsInChildren<Transform>().Concat(skinObject.GetComponentsInChildren<Transform>())
                    .GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
                // the wheel is held by the driver, so it lives with the driver and is never stretched
                parts["SteeringWheel"].SetParent(crew, true);
                parts["SteeringColumn"].SetParent(crew, true);
                Pedals(crew, parts["PedalGas"], parts["PedalBrake"]);

                var body = root.AddComponent<Rigidbody>();
                body.mass = data.massKg;
                body.linearDamping = 0.02f;
                body.angularDamping = 0.15f;
                BoxCollider lower = AddBox(root, new Vector3(0f, 0.60f, -0.01f), new Vector3(1.78f, 0.66f, 4.5f));
                BoxCollider upper = AddBox(root, new Vector3(0f, 1.15f, -0.35f), new Vector3(1.25f, 0.55f, 1.9f));

                string[] names = { "FL", "FR", "RL", "RR" };
                var holder = new GameObject("WheelColliders");
                holder.transform.SetParent(root.transform, false);
                VehicleController.Wheel[] wheels = names.Select(n => CreateWheel(holder.transform, parts["Wheel_" + n], n, skin.wheelRadius)).ToArray();

                parts["SteeringWheel"].localRotation = Quaternion.Euler(22f, 0f, 0f);
                var controller = root.AddComponent<VehicleController>();
                controller.Configure(data, wheels, parts["SteeringWheel"]);

                Light[] lamps = { CreateHeadlamp(root.transform, -0.6f), CreateHeadlamp(root.transform, 0.6f) };
                var lights = root.AddComponent<VehicleLights>();
                lights.Configure(skin.body, skin.headSlot, skin.tailSlot, lamps, new[] { skin.signalLeft }, new[] { skin.signalRight },
                    LampKit.Beam(root.transform, new Vector2(12f, 28f), ArtPipeline.Material("HeadBeam")));
                var state = root.AddComponent<VehicleState>();
                root.AddComponent<VehicleAudio>();
                root.AddComponent<TyreEffects>().Configure(ArtPipeline.Material("SkidMark"), ArtPipeline.Material("TyreSmoke"));

                WiperController wipers = BuildWipers(root);
                BuildMirror(root, crew, parts["MirrorGlass"]);
                BuildDashboard(root, tub, crew, controller, lights, state, wipers);
                var controls = root.AddComponent<CabinControls>();
                root.GetComponent<Dashboard>().controls = controls;

                foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = vehicleLayer;
                BoxCollider shelter = BuildRainShelter(root);
                GameObject driver = CrowdBuilder.Driver(vehicleLayer, ArtPipeline.Material("People_0"), 0.90f, 1.00f, 1.40f);
                driver.transform.SetParent(crew, false);
                controls.driver = driver.GetComponent<CarDriver>();
                (controls.pedalGas, controls.pedalBrake, controls.gearLever, controls.gearMark, controls.handbrake) =
                    (parts["PedalGas"], parts["PedalBrake"], parts["GearLever"], parts["GearMark"], parts["Handbrake"]);
                root.AddComponent<CarBody>().Configure(skin, lower, upper, shelter, tub, crew, wipers);
                root.AddComponent<PowerWindow>().motor = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Cars/window.wav");
                root.AddComponent<CarDents>();   // after the body it works on

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                foreach (VehicleDefinition m in models)
                {
                    m.prefab = prefab;
                    EditorUtility.SetDirty(m);
                }
                VehicleDatabase database = LoadOrCreate<VehicleDatabase>(DatabasePath);
                database.SetVehicles(models);
                EditorUtility.SetDirty(database);
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>The pedals belong to the driver's feet: one group that <see cref="CarSkin.Fit"/> stands on the floor.</summary>
        internal static void Pedals(Transform crew, Transform gas, Transform brake)
        {
            var group = new GameObject("Pedals").transform;
            group.SetParent(crew, false);
            gas.SetParent(group, true);
            brake.SetParent(group, true);
        }

        public static VehicleDatabase Database => AssetDatabase.LoadAssetAtPath<VehicleDatabase>(DatabasePath);

        /// <summary>The outside of one model: body, roof, glass, wheels, lamps and sign, painted in its own colour.</summary>
        private static GameObject BuildSkin(ArtPipeline.ShopCar car, int layer)
        {
            Material paint = ArtPipeline.Paint(car.id);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(car.model));
            try
            {
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                model.name = car.id;
                foreach (Transform part in model.transform.Cast<Transform>().ToArray())
                {
                    if (part.name.StartsWith(car.prefix, StringComparison.Ordinal)) part.name = part.name.Substring(car.prefix.Length);
                    if (!SkinParts.Contains(part.name))
                    {
                        UnityEngine.Object.DestroyImmediate(part.gameObject);
                        continue;
                    }
                    var r = part.GetComponent<MeshRenderer>();
                    if (r == null) continue;
                    Material[] set = r.sharedMaterials;
                    for (int k = 0; k < set.Length; k++)
                    {
                        if (set[k] == null) continue;
                        if (set[k].name == "CarPaint") set[k] = paint;
                        else if (set[k].name == "CarPaint2") set[k] = ArtPipeline.Paint2(car.id);
                        else if (set[k].name == "Windshield") set[k] = ArtPipeline.Material("RainGlass");
                    }
                    r.sharedMaterials = set;
                }
                Transform Part(string name) => model.transform.Find(name) ?? throw new InvalidOperationException($"{car.model} has no {name}");
                // the roof is so close to its lining that shadow maps would draw a moire pattern there
                Part("Lining").GetComponent<Renderer>().receiveShadows = false;
                Part("Windshield").GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var skin = model.AddComponent<CarSkin>();
                skin.wheels = new[] { Part("Wheel_FL"), Part("Wheel_FR"), Part("Wheel_RL"), Part("Wheel_RR") };
                skin.wheelRadius = car.wheel;
                skin.body = Part("Body").GetComponent<Renderer>();
                skin.headSlot = SlotOf(skin.body, "CarHeadlight");
                skin.tailSlot = SlotOf(skin.body, "CarTaillight");
                skin.signalLeft = Part("Signal_L").gameObject;
                skin.signalRight = Part("Signal_R").gameObject;
                skin.signalLeft.SetActive(false);
                skin.signalRight.SetActive(false);
                (skin.nose, skin.tail) = (-car.front, car.rear);
                LampKit.Show("Plates", model.transform, LampKit.Plates($"Plates_{car.id}", car.plateFront, car.plateRear, Array.FindIndex(ArtPipeline.ShopCars(), c => c.id == car.id) % 16),
                    ArtPipeline.Material("Plates"));
                (skin.halfWidth, skin.belt, skin.roof, skin.clear, skin.lampHeight) = (car.halfWidth, car.belt, car.roof, car.clear, car.lamp + 0.05f);
                var shell = skin.body.GetComponent<MeshFilter>();
                LampKit.Lamp Lit(int slot, float front, float lowest)
                {
                    Bounds area = LampKit.LampArea(model.transform, shell, slot, front, lowest);
                    // reflectors low in the bumper wear the same red: the glow belongs to the lamp above them, at its outer end
                    if (front < 0f) area = LampKit.LampArea(model.transform, shell, slot, front, area.max.y - 0.3f);
                    float x = front < 0f ? (Mathf.Max(area.min.x, area.max.x - 0.4f) + area.max.x) * 0.5f : area.center.x;
                    return LampKit.OnBody(model.transform, shell, x, area.center.y, front);
                }
                LampKit.Lamp head = Lit(skin.headSlot, 1f, car.lamp - 0.03f), rear = Lit(skin.tailSlot, -1f, 0f);
                skin.headGlare = LampKit.Show("HeadGlare", model.transform, LampKit.Glare($"Glare_{car.id}_head", new[] { head, head.Mirrored }),
                    ArtPipeline.Material("GlareHeadOwn"));
                skin.tailGlare = LampKit.Show("TailGlare", model.transform, LampKit.Glare($"Glare_{car.id}_tail", new[] { rear, rear.Mirrored }),
                    ArtPipeline.Material("GlareTail"));
                (skin.tailGlow, skin.brakeGlow) = (ArtPipeline.Material("GlareTail"), ArtPipeline.Material("GlareBrake"));
                skin.headGlare.enabled = skin.tailGlare.enabled = false;
                BuildReverse(skin, model.transform, shell, car.id);
                TuneParts.Build(skin, model.transform, car.id);
                skin.glassBase = new Vector3(car.glassBase[0], car.glassBase[1], car.glassBase[2]);
                skin.glassTop = new Vector3(car.glassTop[0], car.glassTop[1], car.glassTop[2]);
                (skin.glassHalfWidth, skin.glassRear) = (car.glassHalfWidth, car.glassRear);
                // Blender y runs backwards and z up: Unity x = -x, y = z, z = -y
                ArtPipeline.Part tub = car.interior.tub, crew = car.interior.crew;
                skin.tubScale = new Vector3(tub.sx, tub.sz, tub.sy);
                skin.tubOffset = new Vector3(0f, tub.dz, -tub.dy);
                skin.crewScale = crew.s;
                skin.crewOffset = new Vector3(0f, crew.dz, -crew.dy);
                foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
                return PrefabUtility.SaveAsPrefabAsset(model, $"{SkinFolder}/{car.id}.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(model);
            }
        }

        /// <summary>The clear part of the tail lamps: the inner lower corner, white when the car backs up.</summary>
        private static void BuildReverse(CarSkin skin, Transform model, MeshFilter shell, string id)
        {
            Bounds all = LampKit.LampArea(model, shell, skin.tailSlot, -1f, 0f);
            Bounds lamp = LampKit.LampArea(model, shell, skin.tailSlot, -1f, all.max.y - 0.3f);
            float wide = Mathf.Min(lamp.size.x, 0.45f), outer = lamp.max.x - wide * 0.50f, inner = Mathf.Max(lamp.min.x, outer - Mathf.Max(0.07f, wide * 0.36f));
            Mesh mesh = null;
            // lamps differ in shape: try the lower inner part first, then ever larger ones until the clear glass is big enough to see
            foreach (float high in new[] { 0.42f, 0.6f, 1f })
            {
                mesh = LampKit.Window($"Reverse_{id}", model, shell, skin.tailSlot, -1f,
                    UnityEngine.Rect.MinMaxRect(inner, lamp.min.y + lamp.size.y * 0.06f, outer, lamp.min.y + lamp.size.y * high));
                if (mesh != null && Area(mesh) > 0.004f) break;
                inner = Mathf.Max(lamp.min.x, inner - 0.05f);
                outer += wide * 0.12f;
            }
            if (mesh == null) throw new InvalidOperationException($"{id}: no place for the reversing lamps");
            (skin.reverseOff, skin.reverseOn) = (ArtPipeline.Material("CarReverse"), ArtPipeline.Material("CarReverseOn"));
            skin.reverse = LampKit.Show("Reverse", model, mesh, skin.reverseOff);
            Bounds b = mesh.bounds;
            LampKit.Lamp middle = LampKit.OnBody(model, shell, (inner + outer) * 0.5f, b.center.y, -1f);
            skin.reverseGlare = LampKit.Show("ReverseGlare", model, LampKit.Glare($"Glare_{id}_reverse", new[] { middle, middle.Mirrored }), ArtPipeline.Material("GlareReverse"));
            skin.reverseGlare.enabled = false;
            Debug.Log($"[TaxiEmpire] {id}: reversing lamps {Area(mesh) * 10000f:F0} cm2 at x {inner:F2}..{outer:F2}, y {b.min.y:F2}..{b.max.y:F2}");
        }

        private static float Area(Mesh mesh)
        {
            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;
            float sum = 0f;
            for (int k = 0; k < t.Length; k += 3) sum += Vector3.Cross(v[t[k + 1]] - v[t[k]], v[t[k + 2]] - v[t[k]]).magnitude * 0.5f;
            return sum;
        }

        /// <summary>The shared interior on its own, for other players' cars.</summary>
        private static void BuildCabinPrefab()
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.CarModel));
            try
            {
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                model.name = "Cabin";
                foreach (Transform part in model.transform.Cast<Transform>().ToArray())
                    if (SkinParts.Contains(part.name) || part.name == "MirrorGlass") UnityEngine.Object.DestroyImmediate(part.gameObject);
                model.transform.Find("SteeringWheel").localRotation = Quaternion.Euler(22f, 0f, 0f);
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                PrefabUtility.SaveAsPrefabAsset(model, CabinPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(model);
            }
        }

        public static GameObject CabinPrefab => AssetDatabase.LoadAssetAtPath<GameObject>(CabinPath);

        // ------------------------------------------------------------ cabin equipment
        /// <summary>The two arms sit in the plane of the windscreen; sizes match the RainGlass shader.</summary>
        private static WiperController BuildWipers(GameObject root)
        {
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

        private static void BuildMirror(GameObject root, Transform crew, Transform glass)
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
            go.transform.SetParent(crew, false);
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

        private static void BuildDashboard(GameObject root, Transform tub, Transform crew, VehicleController car, VehicleLights lights, VehicleState state,
            WiperController wipers)
        {
            var dash = root.AddComponent<Dashboard>();
            (dash.vehicle, dash.lights, dash.state, dash.wipers) = (car, lights, state, wipers);

            // instrument cluster behind the steering wheel
            RectTransform cluster = WorldCanvas("Cluster", tub, new Vector3(-0.36f, 0.962f, 0.6805f), 12f, new Vector2(1000f, 360f), 0.00036f);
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
            RectTransform screen = WorldCanvas("Navigator", tub, new Vector3(0f, 0.9875f, 0.6415f), 10f, new Vector2(1060f, 660f), 0.00025f);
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
            glow.transform.SetParent(crew, false);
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
        private static BoxCollider BuildRainShelter(GameObject root)
        {
            var shelter = new GameObject("RainShelter") { layer = 2 };
            shelter.transform.SetParent(root.transform, false);
            var box = shelter.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = new Vector3(0f, 0.95f, -0.35f);
            box.size = new Vector3(1.6f, 0.95f, 2.5f);
            return box;
        }

        // ------------------------------------------------------------ chassis
        private static VehicleController.Wheel CreateWheel(Transform holder, Transform visual, string id, float radius)
        {
            var go = new GameObject("WC_" + id);
            go.transform.SetParent(holder, false);
            // The collider sits at the top of the suspension; at rest the wheel hangs half the travel below it.
            go.transform.position = visual.position + Vector3.up * (SuspensionTravel * 0.5f);
            var c = go.AddComponent<WheelCollider>();
            c.radius = radius;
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
            go.transform.SetLocalPositionAndRotation(new Vector3(x, 0.66f, 2.38f), Quaternion.Euler(1f, x * 5f, 0f));
            Light lamp = go.AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.color = new Color(1f, 0.95f, 0.85f);
            lamp.range = 48f;
            lamp.spotAngle = 82f;
            lamp.innerSpotAngle = 4f;
            lamp.intensity = 60f;
            lamp.shadows = LightShadows.None;
            lamp.enabled = false;
            return lamp;
        }

        private static BoxCollider AddBox(GameObject root, Vector3 center, Vector3 size)
        {
            var box = root.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
            return box;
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
