using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using TaxiEmpire.Audio;
using TaxiEmpire.City;
using TaxiEmpire.Core;
using TaxiEmpire.Economy;
using TaxiEmpire.Online;
using TaxiEmpire.People;
using TaxiEmpire.Player;
using TaxiEmpire.SaveSystem;
using TaxiEmpire.Taxi;
using TaxiEmpire.Traffic;
using TaxiEmpire.UI;
using TaxiEmpire.Vehicles;
using TaxiEmpire.World;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TaxiEmpire.EditorTools
{
    /// <summary>Rebuilds materials, prefabs and the City_Capital scene from the Blender exports, and makes Android builds.</summary>
    public static class ProjectBuilder
    {
        public const string ScenePath = "Assets/Scenes/City_Capital.unity";
        private static readonly string[] LayerNames = { "Vehicle", "Traffic", "People", "Props", "Trees", "NightGlow", "Debris" };
        private const string ApkPath = "Builds/Android/TaxiEmpire3D.apk";
        private const string ExePath = "Builds/Windows/TaxiEmpire3D.exe";
        private const string WebPath = "../web/play";   // the game at /play/; ../web/index.html is the home page (render.yaml)

        [MenuItem("Taxi Empire/Rebuild City_Capital scene")]
        public static void BuildAll()
        {
            foreach (string name in LayerNames) EnsureLayer(name);
            // torn-off doors lie in the street, but nobody drives into them
            foreach (string name in new[] { "Vehicle", "Traffic", "People" }) Physics.IgnoreLayerCollision(Layer("Debris"), Layer(name), true);
            TunePipelines();
            ArtPipeline.ImportAll();
            ArtPipeline.ImportEngines();
            BuildScene(CarPrefabBuilder.Build(Layer("Vehicle")));
            ExportCity();
            ConfigurePlayer();
            AssetDatabase.SaveAssets();
            Debug.Log("[TaxiEmpire] Project rebuilt: " + ScenePath);
        }

        [MenuItem("Taxi Empire/Build Windows version")]
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, ExePath);

        [MenuItem("Taxi Empire/Build Android APK")]
        public static void BuildAndroid()
        {
            EditorUserBuildSettings.buildAppBundle = false;
            Build(BuildTarget.Android, ApkPath);
        }

        [MenuItem("Taxi Empire/Build browser version")]
        public static void BuildWeb()
        {
            ExportCity();
            PlayerSettings.WebGL.template = "PROJECT:TaxiEmpire";
            // WebGL 2 only: every current browser has it, while WebGPU needs an experimental feature and a heavier build
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { GraphicsDeviceType.OpenGLES3 });
            // compressed files unpack in the page itself, so any plain file server can host the game
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.nameFilesAsHashes = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.initialMemorySize = 256;
            PlayerSettings.WebGL.maximumMemorySize = 2048;
            PlayerSettings.WebGL.powerPreference = WebGLPowerPreference.HighPerformance;
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;   // External breaks the build together with nameFilesAsHashes
            PlayerSettings.runInBackground = false;
            Build(BuildTarget.WebGL, WebPath);
        }

        /// <summary>The game server needs the street grid, the named places and the cars to hand out clients: server/city.json.</summary>
        [MenuItem("Taxi Empire/Export city for the game server")]
        public static void ExportCity()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            CityMap map = UnityEngine.Object.FindAnyObjectByType<CityMap>();
            var json = new System.Text.StringBuilder();
            json.Append("{\n \"nodes\": ").Append(map.nodes).Append(",\n \"step\": ").Append(CityMap.Step.ToString(CultureInfo.InvariantCulture));
            json.Append(",\n \"columns\": [").Append(string.Join(", ", map.columns)).Append("],\n \"rows\": [").Append(string.Join(", ", map.rows)).Append(']');
            json.Append(",\n \"places\": [");
            // the server knows only the grid: the camp in the mountains stays a trip of the single-player city
            Place[] places = map.places.Where(p => !map.OnSpur(p.point)).ToArray();
            for (int k = 0; k < places.Length; k++)
            {
                RoadPoint p = places[k].point;
                json.Append(k == 0 ? "\n  " : ",\n  ").Append("{\"kind\": \"").Append(places[k].kind).Append("\", \"point\": [")
                    .Append(p.I).Append(", ").Append(p.J).Append(", ").Append(p.Dir).Append(", ").Append(p.T.ToString("0.##", CultureInfo.InvariantCulture)).Append("]}");
            }
            json.Append("\n ],\n \"cars\": [");
            IReadOnlyList<VehicleDefinition> cars = CarPrefabBuilder.Database.Vehicles;
            for (int k = 0; k < cars.Count; k++)
                json.Append(k == 0 ? "\n  " : ",\n  ").Append("{\"id\": \"").Append(cars[k].id).Append("\", \"class\": ").Append((int)cars[k].vehicleClass)
                    .Append(", \"rank\": ").Append(cars[k].Rank).Append(", \"maxSpeedKmh\": ").Append(cars[k].maxSpeedKmh.ToString(CultureInfo.InvariantCulture)).Append('}');
            json.Append("\n ]\n}\n");
            File.WriteAllText("../server/city.json", json.ToString());
            Debug.Log("[TaxiEmpire] server/city.json: " + map.places.Length + " places, " + cars.Count + " cars");
        }

        private static void Build(BuildTarget target, string path)
        {
            ConfigurePlayer();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = path,
                target = target,
                options = BuildOptions.None,
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"{target} build: {report.summary.result}, {report.summary.totalErrors} errors");
            Debug.Log($"[TaxiEmpire] {target} ready: {path}, {report.summary.totalSize / 1048576} MB");
        }

        private static int Layer(string name) => LayerMask.NameToLayer(name);

        private static void BuildScene(GameObject carPrefab)
        {
            GameObject[] trafficCars = CrowdBuilder.BuildCars(Layer("Traffic"), Layer("NightGlow"));
            (GameObject[] pedestrians, GameObject[] passengers) = CrowdBuilder.BuildPeople(Layer("People"));

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Light sun = Lighting();
            PostProcessing();
            CityBuilder.Result city = CityBuilder.Build(Layer("Props"), Layer("Trees"), Layer("NightGlow"));

            // Right-hand lane in the centre, facing the central park.
            var car = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
            car.name = "PlayerCar";
            car.transform.position = CityBuilder.Node(4, 2) + new Vector3(4.4f, 0.05f, 24f);
            var vehicle = car.GetComponent<VehicleController>();
            var state = car.GetComponent<VehicleState>();
            var wipers = car.GetComponent<WiperController>();

            var cameraGo = new GameObject("MainCamera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
            var cam = cameraGo.GetComponent<Camera>();
            cam.nearClipPlane = 0.12f;
            cam.farClipPlane = 900f;
            cam.fieldOfView = 58f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            cameraGo.transform.position = car.transform.position + new Vector3(0f, 2.4f, -6.2f);
            var follow = cameraGo.AddComponent<CameraController>();
            var distances = new float[32];
            (distances[Layer("Props")], distances[Layer("Trees")], distances[Layer("NightGlow")]) = (190f, 300f, 210f);
            (distances[Layer("People")], distances[Layer("Traffic")]) = (130f, 260f);
            int solid = ~((1 << Layer("Vehicle")) | (1 << Layer("Traffic")) | (1 << Layer("People")) | (1 << Layer("Trees")) | (1 << Layer("Debris")) | (1 << 2));
            follow.Configure(vehicle, solid, car.GetComponent<RearMirror>(), distances);
            var audio = cameraGo.AddComponent<AmbientAudio>();
            (audio.view, audio.wipers) = (follow, wipers);

            new GameObject("GameManager").AddComponent<GameManager>();
            World(sun, car.transform);
            ServiceStation station = Work(city, vehicle, state, passengers, out TrafficRules rules);

            var streets = new GameObject("StreetLife");
            var traffic = streets.AddComponent<TrafficManager>();
            (traffic.prefabs, traffic.paints, traffic.player) = (trafficCars.SkipLast(1).ToArray(), ArtPipeline.TrafficPaints(), vehicle);
            traffic.busPrefab = trafficCars[^1];
            var people = streets.AddComponent<PedestrianManager>();
            (people.prefabs, people.outfits, people.player) = (pedestrians, ArtPipeline.Outfits(), vehicle);

            var stops = streets.AddComponent<BusStopCrowd>();
            GameObject[] waiting = CrowdBuilder.BuildWaiting(Layer("People"));
            (stops.prefabs, stops.player) = (waiting, vehicle);
            streets.AddComponent<TrafficSound>();
            var shards = new GameObject("GlassShards").AddComponent<GlassShards>();
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            (shards.crumb, shards.glass) = (cube.GetComponent<MeshFilter>().sharedMesh, ArtPipeline.Material("CarReverse"));
            UnityEngine.Object.DestroyImmediate(cube);
            var staff = new GameObject("Cashiers");
            for (int k = 0; k < city.Tills.Length; k++)
            {
                var person = (GameObject)PrefabUtility.InstantiatePrefab(waiting[(k + 1) % 2], staff.transform);
                person.name = "Cashier_" + k;
                person.transform.SetPositionAndRotation(city.Tills[k].at, city.Tills[k].turn);
                var cashier = person.AddComponent<Cashier>();
                (cashier.player, cashier.uniform, cashier.look) = (vehicle, ArtPipeline.Outfits()[k % 8], k % CrowdBuilder.Looks);
            }
            RiverBuilder.Build(Layer("Traffic"), Layer("People"));

            var player = new GameObject("Player").AddComponent<PlayerController>();
            MobileControls controls = HudBuilder.Build(new HudBuilder.Links
            {
                Player = player, View = follow, Car = vehicle, Station = station, Rules = rules,
            });
            player.Configure(vehicle, follow, controls);

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath))
                throw new IOException("Could not save " + ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        /// <summary>Orders, navigation, money, rules and saving.</summary>
        private static ServiceStation Work(CityBuilder.Result city, VehicleController vehicle, VehicleState state, GameObject[] passengers, out TrafficRules rules)
        {
            var go = new GameObject("TaxiCompany");
            var economy = CarPrefabBuilder.LoadOrCreate<EconomyConfig>("Assets/ScriptableObjects/EconomyConfig.asset");
            // the numbers live in EconomyConfig.cs; the asset only carries them into the scene
            EditorUtility.CopySerialized(ScriptableObject.CreateInstance<EconomyConfig>(), economy);
            economy.name = "EconomyConfig";
            EditorUtility.SetDirty(economy);
            go.AddComponent<EconomyManager>().config = economy;
            go.AddComponent<DailyGift>();
            var orders = go.AddComponent<TaxiOrderManager>();
            (orders.vehicle, orders.passengerPrefabs) = (vehicle, passengers);
            rules = go.AddComponent<TrafficRules>();
            rules.vehicle = vehicle;
            var station = go.AddComponent<ServiceStation>();
            (station.vehicle, station.state, station.pumps) = (vehicle, state, city.Pumps);
            go.AddComponent<SaveManager>().car = state;
            var garage = go.AddComponent<Garage>();
            (garage.database, garage.car) = (CarPrefabBuilder.Database, vehicle.GetComponent<CarBody>());

            var online = new GameObject("Online");
            online.AddComponent<Account>();
            var net = online.AddComponent<MultiplayerClient>();
            (net.player, net.database, net.remotePrefab) = (vehicle, CarPrefabBuilder.Database, CrowdBuilder.BuildRemoteCar(Layer("Traffic")));

            var route = new GameObject("RouteLine", typeof(LineRenderer));
            route.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var line = route.GetComponent<LineRenderer>();
            line.alignment = LineAlignment.TransformZ;
            line.sharedMaterial = ArtPipeline.Material("RouteLine");
            line.widthMultiplier = 0.55f;
            line.numCornerVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            var navigator = go.AddComponent<Navigator>();
            (navigator.vehicle, navigator.line) = (vehicle, line);
            return station;
        }

        private static Light Lighting()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -38f, 0f);
            RenderSettings.skybox = ArtPipeline.Material("Sky");
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.reflectionIntensity = 1f;
            return sun;
        }

        /// <summary>Clock, weather, rain, street lamps and reflections.</summary>
        private static void World(Light sun, Transform car)
        {
            var go = new GameObject("World");
            var time = go.AddComponent<TimeOfDay>();
            (time.sun, time.sky, time.glow) = (sun, ArtPipeline.Material("Sky"), ArtPipeline.GlowMaterials());
            var weather = go.AddComponent<WeatherSystem>();
            weather.noise = ArtPipeline.Texture("noise");
            weather.rainDrops = Rain(go.transform, car);
            weather.snowFlakes = Snow(go.transform, car);
            go.AddComponent<CityEvents>();

            var atmosphere = go.AddComponent<CityAtmosphere>();
            atmosphere.focus = car;
            atmosphere.nightLayer = Layer("NightGlow");
            atmosphere.lampLights = new Light[10];
            for (int k = 0; k < atmosphere.lampLights.Length; k++)
            {
                Light lamp = new GameObject("LampLight_" + k).AddComponent<Light>();
                lamp.transform.SetParent(go.transform, false);
                lamp.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                lamp.type = LightType.Spot;
                lamp.color = new Color(1f, 0.78f, 0.50f);
                lamp.range = 17f;
                lamp.spotAngle = 138f;
                lamp.innerSpotAngle = 60f;
                lamp.shadows = LightShadows.None;
                lamp.enabled = false;
                atmosphere.lampLights[k] = lamp;
            }

            var probe = new GameObject("Reflections").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(go.transform, false);
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.resolution = 128;
            probe.hdr = true;
            probe.size = Vector3.one * 4000f;
            probe.nearClipPlane = 0.5f;
            probe.farClipPlane = 260f;
            probe.shadowDistance = 0f;
            probe.cullingMask = ~((1 << Layer("Vehicle")) | (1 << Layer("Traffic")) | (1 << Layer("People")) | (1 << Layer("NightGlow")) | (1 << 5));
            atmosphere.probe = probe;
        }

        private static ParticleSystem Rain(Transform parent, Transform car)
        {
            var go = new GameObject("Rain", typeof(ParticleSystem));
            go.transform.SetParent(parent, false);
            var rain = go.GetComponent<ParticleSystem>();
            ParticleSystem.MainModule main = rain.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.85f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.010f, 0.018f);
            main.maxParticles = 3200;
            main.playOnAwake = true;
            ParticleSystem.EmissionModule emission = rain.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(30f, 2f, 30f);
            ParticleSystem.VelocityOverLifetimeModule velocity = rain.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = 1.1f;
            velocity.y = -15f;
            velocity.z = 0.4f;
            ParticleSystem.TriggerModule trigger = rain.trigger;
            trigger.enabled = true;
            trigger.SetCollider(0, car.Find("RainShelter").GetComponent<Collider>());
            trigger.inside = ParticleSystemOverlapAction.Kill;
            trigger.enter = ParticleSystemOverlapAction.Kill;
            trigger.radiusScale = 0.2f;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.035f;
            renderer.lengthScale = 1f;
            renderer.sharedMaterial = ArtPipeline.Material("RainDrop");
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return rain;
        }

        /// <summary>Slow flakes that drift in the wind; they stop at the roof like the rain.</summary>
        private static ParticleSystem Snow(Transform parent, Transform car)
        {
            var go = new GameObject("Snow", typeof(ParticleSystem));
            go.transform.SetParent(parent, false);
            var snow = go.GetComponent<ParticleSystem>();
            ParticleSystem.MainModule main = snow.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 6.5f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
            main.maxParticles = 9000;
            main.playOnAwake = true;
            ParticleSystem.EmissionModule emission = snow.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = snow.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(34f, 2f, 34f);
            ParticleSystem.VelocityOverLifetimeModule velocity = snow.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(0.2f, 0.9f);
            velocity.y = new ParticleSystem.MinMaxCurve(-1.6f, -1.1f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            ParticleSystem.NoiseModule noise = snow.noise;
            noise.enabled = true;
            noise.strength = 0.45f;
            noise.frequency = 0.35f;
            noise.scrollSpeed = 0.2f;
            ParticleSystem.TriggerModule trigger = snow.trigger;
            trigger.enabled = true;
            trigger.SetCollider(0, car.Find("RainShelter").GetComponent<Collider>());
            trigger.inside = ParticleSystemOverlapAction.Kill;
            trigger.enter = ParticleSystemOverlapAction.Kill;
            trigger.radiusScale = 0.2f;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = ArtPipeline.Material("SnowFlake");
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return snow;
        }

        private static void PostProcessing()
        {
            const string path = "Assets/Settings/CityVolume.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.value = TonemappingMode.ACES;
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.value = 0.42f;
            bloom.threshold.value = 1.0f;
            bloom.scatter.value = 0.62f;
            var color = profile.Add<ColorAdjustments>(true);
            color.contrast.value = 4f;
            color.saturation.value = 6f;
            color.postExposure.value = 0.35f;
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.value = 0.18f;
            vignette.smoothness.value = 0.5f;
            foreach (VolumeComponent component in profile.components)
                AssetDatabase.AddObjectToAsset(component, profile);

            var volume = new GameObject("PostProcessing").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        /// <summary>Live reflections, soft shadows and enough lights per object on both platforms.</summary>
        private static void TunePipelines()
        {
            var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            SerializedProperty levels = quality.FindProperty("m_QualitySettings");
            for (int k = 0; k < levels.arraySize; k++)
                levels.GetArrayElementAtIndex(k).FindPropertyRelative("realtimeReflectionProbes").boolValue = true;
            quality.ApplyModifiedPropertiesWithoutUndo();

            foreach ((string path, bool mobile) in new[] { ("Assets/Settings/PC_RPAsset.asset", false), ("Assets/Settings/Mobile_RPAsset.asset", true) })
            {
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                if (asset == null) throw new FileNotFoundException(path);
                var o = new SerializedObject(asset);
                o.FindProperty("m_SoftShadowsSupported").boolValue = true;
                o.FindProperty("m_SoftShadowQuality").intValue = mobile ? 1 : 3;
                o.FindProperty("m_MainLightShadowmapResolution").intValue = mobile ? 2048 : 4096;
                o.FindProperty("m_ShadowCascadeCount").intValue = mobile ? 2 : 4;
                o.FindProperty("m_ShadowDistance").floatValue = mobile ? 75f : 130f;
                o.FindProperty("m_AdditionalLightsPerObjectLimit").intValue = 8;
                o.FindProperty("m_AdditionalLightShadowsSupported").boolValue = false;
                o.FindProperty("m_MSAA").intValue = 4;
                o.FindProperty("m_RequireOpaqueTexture").boolValue = !mobile;
                o.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "Taxi Empire";
            PlayerSettings.productName = "Taxi Empire 3D";
            PlayerSettings.bundleVersion = "0.13.0";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.taxiempire.game3d");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.bundleVersionCode = 11;
        }

        private static int EnsureLayer(string name)
        {
            int existing = LayerMask.NameToLayer(name);
            if (existing >= 0) return existing;
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tags.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                SerializedProperty slot = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(slot.stringValue)) continue;
                slot.stringValue = name;
                tags.ApplyModifiedPropertiesWithoutUndo();
                return i;
            }
            throw new InvalidOperationException("No free layer for " + name);
        }
    }
}
