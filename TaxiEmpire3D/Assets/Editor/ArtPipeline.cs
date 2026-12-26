using System;
using System.Collections.Generic;
using System.IO;
using TaxiEmpire.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TaxiEmpire.EditorTools
{
    /// <summary>Turns the Blender palette and the generated textures into URP materials and binds them to the imported models.</summary>
    public static class ArtPipeline
    {
        public const string CarModel = "Assets/Art/Cars/KarvonS1.fbx";
        public const string TrafficModel = "Assets/Art/Cars/Traffic.fbx";
        public const string PeopleModel = "Assets/Art/People/People.fbx";
        public const string CityModel = "Assets/Art/Environment/CityKit.fbx";
        public const string StadiumModel = "Assets/Art/Environment/Stadium.fbx";
        private const string PaletteFile = "Assets/Art/palette.json";
        private const string ShopFile = "Assets/Art/Cars/real_cars.json";
        private const string MaterialFolder = "Assets/Materials";
        private const string TextureFolder = "Assets/Art/Textures";
        private const string UiFolder = "Assets/Art/UI";

        /// <summary>Surfaces that get wet and gather puddles.</summary>
        private static readonly HashSet<string> Ground = new() { "Asphalt", "RoadMark", "Sidewalk", "Paving", "Curb", "ConcreteDark" };

        private static readonly (string name, Color color, float smoothness, float metallic)[] Paints =
        {
            ("White", new Color(0.86f, 0.86f, 0.85f), 0.74f, 0f), ("Silver", new Color(0.62f, 0.64f, 0.66f), 0.72f, 0.45f),
            ("Graphite", new Color(0.20f, 0.21f, 0.23f), 0.75f, 0.35f), ("Black", new Color(0.05f, 0.05f, 0.06f), 0.80f, 0f),
            ("Blue", new Color(0.10f, 0.22f, 0.46f), 0.76f, 0.25f), ("Red", new Color(0.52f, 0.06f, 0.06f), 0.76f, 0.1f),
            ("Green", new Color(0.12f, 0.27f, 0.20f), 0.74f, 0.2f), ("Beige", new Color(0.66f, 0.60f, 0.50f), 0.70f, 0.2f),
            ("SkyBlue", new Color(0.38f, 0.54f, 0.66f), 0.72f, 0.3f), ("Pearl", new Color(0.80f, 0.78f, 0.72f), 0.78f, 0.1f),
        };

        [Serializable]
        private sealed class Entry
        {
            public string name, source, tex;
            public float r, g, b, alpha, metallic, smoothness, emission, tile, bump, glow;
            public bool cutout;
        }

        /// <summary>One dealership car as Blender/build_real_cars.py describes it (Blender axes, metres).</summary>
        [Serializable]
        public sealed class ShopCar
        {
            public string id, brand, name, kind, prefix, model;
            public float front, rear, wheel, track, lamp, metallic, smoothness;
            public float halfWidth, height, belt, roof, clear, glassHalfWidth, glassRear, signZ;
            public float[] axles, paint, paint2, glassBase, glassTop, plateFront, plateRear;
            public bool checker, traffic;
            public Fit interior;
        }

        /// <summary>Where the shared Karvon cabin sits in this body: the stretched tub and the evenly scaled crew.</summary>
        [Serializable]
        public sealed class Fit
        {
            public Part tub, crew;
        }

        [Serializable]
        public sealed class Part
        {
            public float sx, sy, sz, s, dy, dz;
        }

        [Serializable]
        private sealed class ShopList
        {
            public ShopCar[] cars;
        }

        /// <summary>The light copy of a dealership car that other people drive.</summary>
        public static string TrafficCar(string id) => $"Assets/Art/Cars/Traffic_{id}.fbx";

        public static ShopCar[] ShopCars() => JsonUtility.FromJson<ShopList>(File.ReadAllText(ShopFile)).cars;

        public static Material Paint(string carId) => Material("CarPaint_" + carId);

        /// <summary>The upper colour of a two-tone car (or the roof of one with a black roof).</summary>
        public static Material Paint2(string carId) => Material("CarPaint2_" + carId);

        [Serializable]
        private sealed class Palette
        {
            public Entry[] materials;
        }

        private static Entry[] entries;

        public static void ImportAll()
        {
            entries = JsonUtility.FromJson<Palette>(File.ReadAllText(PaletteFile)).materials;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TextureFolder }))
                ImportTexture(AssetDatabase.GUIDToAssetPath(guid));
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { UiFolder }))
                ImportSprite(AssetDatabase.GUIDToAssetPath(guid));

            var bySource = new Dictionary<string, Material>();
            foreach (Entry e in entries) bySource[e.source] = BuildMaterial(e);
            foreach ((string name, Color color, float smoothness, float metallic) in Paints) BuildPaint(name, color, smoothness, metallic);
            for (int k = 0; k < 8; k++) BuildOutfit(k);
            BuildSpecial();
            foreach (ShopCar car in ShopCars())
            {
                Material paint = LoadOrCreate("CarPaint_" + car.id, "Universal Render Pipeline/Lit");
                paint.SetColor("_BaseColor", new Color(car.paint[0], car.paint[1], car.paint[2]));
                paint.SetFloat("_Metallic", car.metallic);
                paint.SetFloat("_Smoothness", car.smoothness);
                if (car.paint2 == null || car.paint2.Length < 3) continue;
                Material upper = LoadOrCreate("CarPaint2_" + car.id, "Universal Render Pipeline/Lit");
                upper.SetColor("_BaseColor", new Color(car.paint2[0], car.paint2[1], car.paint2[2]));
                upper.SetFloat("_Metallic", car.metallic);
                upper.SetFloat("_Smoothness", car.smoothness);
            }
            AssetDatabase.SaveAssets();

            ImportModel(CarModel, bySource);
            foreach (ShopCar car in ShopCars()) ImportModel(car.model, bySource);
            ImportModel(TrafficModel, bySource);
            foreach (ShopCar car in ShopCars())
                if (car.traffic) ImportModel(TrafficCar(car.id), bySource);
            ImportModel(PeopleModel, bySource);
            ImportModel(CityModel, bySource);
            ImportModel(StadiumModel, bySource);
        }

        public static Material Material(string name)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/{name}.mat");
            if (m == null) throw new FileNotFoundException($"Material '{name}' is missing");
            return m;
        }

        public static Texture2D Texture(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureFolder}/{name}.png");

        public static Sprite Sprite(string name)
        {
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{UiFolder}/{name}.png");
            if (sprite == null) throw new FileNotFoundException($"UI sprite '{name}' is missing");
            return sprite;
        }

        [Serializable]
        private sealed class RadioList
        {
            public RadioLine[] lines;
        }

        [Serializable]
        private sealed class RadioLine
        {
            public string key, speaker;
        }

        /// <summary>Loops of real engines: decoded once, so that they can be played at any speed without a gap.</summary>
        public static void ImportEngines()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Resources/Engines", "Assets/Audio/Cars" }))
            {
                var importer = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                if (settings.compressionFormat == AudioCompressionFormat.Vorbis && settings.loadType == AudioClipLoadType.DecompressOnLoad && Mathf.Approximately(settings.quality, 0.6f)) continue;
                (settings.compressionFormat, settings.loadType, settings.quality) = (AudioCompressionFormat.Vorbis, AudioClipLoadType.DecompressOnLoad, 0.6f);
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }
        }

        private const string RadioFolder = "Assets/Audio/Radio";

        /// <summary>The dispatcher's and the drivers' lines made by tools/make_radio.py, Russian and English.</summary>
        public static TaxiEmpire.Audio.TaxiRadio.Line[] RadioLines()
        {
            RadioLine[] lines = JsonUtility.FromJson<RadioList>(File.ReadAllText(RadioFolder + "/radio_lines.json")).lines;
            AudioClip Clip(string lang, string key)
            {
                string path = $"{RadioFolder}/{lang}_{key}.wav";
                var importer = (AudioImporter)AssetImporter.GetAtPath(path) ?? throw new FileNotFoundException(path);
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                if (!importer.forceToMono || settings.compressionFormat != AudioCompressionFormat.Vorbis || settings.loadType != AudioClipLoadType.CompressedInMemory)
                {
                    importer.forceToMono = true;
                    settings.loadType = AudioClipLoadType.CompressedInMemory;
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    settings.quality = 0.45f;
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                }
                return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            }
            return Array.ConvertAll(lines, l => new TaxiEmpire.Audio.TaxiRadio.Line
            {
                key = l.key, driver = l.speaker == "m", ru = Clip("ru", l.key), en = Clip("en", l.key),
            });
        }

        /// <summary>Colours of the traffic. As in Tashkent, almost every second car is white.</summary>
        public static Material[] TrafficPaints()
        {
            var often = new Dictionary<string, int> { ["White"] = 9, ["Silver"] = 3, ["Graphite"] = 2, ["Black"] = 3 };
            var list = new List<Material>();
            foreach (var p in Paints)
                for (int k = 0; k < (often.TryGetValue(p.name, out int n) ? n : 1); k++) list.Add(Material("Paint_" + p.name));
            return list.ToArray();
        }

        public static Material[] Outfits()
        {
            var set = new Material[8];
            for (int k = 0; k < 8; k++) set[k] = Material("People_" + k);
            return set;
        }

        /// <summary>Everything TimeOfDay lights up after dark.</summary>
        public static TimeOfDay.GlowMaterial[] GlowMaterials()
        {
            var list = new List<TimeOfDay.GlowMaterial>();
            foreach (Entry e in entries)
            {
                if (e.glow <= 0f) continue;
                float day = e.name.StartsWith("Sign") || e.name == "TaxiSign" ? 0.22f : e.name == "FacadeShop" ? 0.05f : e.name == "Fire" ? 0.8f : 0f;
                Color color = new Color(e.r, e.g, e.b).linear * e.glow;
                list.Add(new TimeOfDay.GlowMaterial { material = Material(e.name), color = color, dayShare = day });
            }
            return list.ToArray();
        }

        /// <summary>An emptied material for generated ground.</summary>
        public static Material Fresh(string name, string shader) => LoadOrCreate(name, shader);

        private static Material LoadOrCreate(string name, string shader)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            Shader found = Shader.Find(shader);
            if (found == null) throw new FileNotFoundException($"Shader '{shader}' is missing or has errors");
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(found);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = found;
            // start clean: a texture removed from the palette must not linger in the old material
            foreach (string keyword in m.shaderKeywords) m.DisableKeyword(keyword);
            foreach (string property in m.GetTexturePropertyNames()) m.SetTexture(property, null);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material BuildMaterial(Entry e)
        {
            Material m = LoadOrCreate(e.name, Ground.Contains(e.name) ? "TaxiEmpire/WetGround" : "Universal Render Pipeline/Lit");
            var color = new Color(e.r, e.g, e.b, e.alpha);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", e.metallic);
            m.SetFloat("_Smoothness", e.smoothness);

            if (!string.IsNullOrEmpty(e.tex))
            {
                Vector2 scale = Vector2.one * (e.tile > 0f ? 1f / e.tile : 1f);
                m.SetTexture("_BaseMap", Texture(e.tex + "_c"));
                m.SetTextureScale("_BaseMap", scale);
                if (Texture(e.tex + "_n") is { } normal)
                {
                    m.SetTexture("_BumpMap", normal);
                    m.SetFloat("_BumpScale", e.bump);
                    m.EnableKeyword("_NORMALMAP");
                }
                if (Texture(e.tex + "_m") is { } mask)
                {
                    m.SetTexture("_MetallicGlossMap", mask);
                    m.SetTexture("_OcclusionMap", mask);
                    m.SetFloat("_Smoothness", 1f);
                    m.SetFloat("_OcclusionStrength", 1f);
                    m.EnableKeyword("_METALLICSPECGLOSSMAP");
                    m.EnableKeyword("_OCCLUSIONMAP");
                }
                if (Texture(e.tex + "_e") is { } glow) m.SetTexture("_EmissionMap", glow);
            }

            // Lamps of the player's car start dark: VehicleLights drives them. Night lights belong to TimeOfDay.
            bool runtimeGlow = e.name is "CarHeadlight" or "CarTaillight" || e.glow > 0f;
            if (e.emission > 0f || runtimeGlow)
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
                // never pure black: Unity would switch the keyword off and the lamp could not be lit later
                m.SetColor("_EmissionColor", runtimeGlow ? Color.white * 0.002f : color.linear * e.emission);
            }
            if (e.alpha < 0.99f) MakeTransparent(m);
            m.SetFloat("_Cull", (float)(e.cutout ? CullMode.Off : CullMode.Back));
            if (e.cutout)
            {
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.42f);
                m.SetFloat("_AlphaToMask", 1f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.renderQueue = (int)RenderQueue.AlphaTest;
            }
            return m;
        }

        /// <summary>Glass: see-through, but reflections stay at full strength.</summary>
        private static void MakeTransparent(Material m)
        {
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_BlendModePreserveSpecular", 1f);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        private static void BuildPaint(string name, Color color, float smoothness, float metallic)
        {
            Material m = LoadOrCreate("Paint_" + name, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
        }

        private static void BuildOutfit(int row)
        {
            Material m = LoadOrCreate("People_" + row, "Universal Render Pipeline/Lit");
            m.SetTexture("_BaseMap", Texture("people_c"));
            m.SetTextureOffset("_BaseMap", new Vector2(0f, row / 8f));
            m.SetFloat("_Smoothness", 0.26f);
            m.SetFloat("_Cull", (float)CullMode.Off);   // locks of hair are seen from both sides
        }

        private static void BuildSpecial()
        {
            Material sky = LoadOrCreate("Sky", "TaxiEmpire/Sky");
            sky.SetTexture("_NoiseTex", Texture("noise"));

            Material glass = LoadOrCreate("RainGlass", "TaxiEmpire/RainGlass");
            glass.renderQueue = (int)RenderQueue.Transparent + 5;

            Material beam = LoadOrCreate("HeadBeam", "TaxiEmpire/LightDecal");
            beam.SetFloat("_Beam", 1f);
            beam.SetColor("_Color", new Color(0.46f, 0.44f, 0.38f));
            Material pool = LoadOrCreate("LampPool", "TaxiEmpire/LightDecal");
            pool.SetFloat("_Beam", 0f);
            pool.SetColor("_Color", new Color(0.33f, 0.245f, 0.155f));

            // name, colour, radius, growth with distance, seen from, full from, strength by day
            Glare("GlareLamp", new Color(1.0f, 0.74f, 0.42f) * 1.5f, 0.95f, 0.006f, -0.05f, 0.45f, 0f);
            Glare("GlareHead", new Color(1.0f, 0.94f, 0.82f) * 2.6f, 0.60f, 0.008f, 0.10f, 0.98f, 0f);
            Glare("GlareHeadOwn", new Color(1.0f, 0.94f, 0.82f) * 2.6f, 0.60f, 0.008f, 0.10f, 0.98f, 0.35f);
            Glare("GlareTail", new Color(1.0f, 0.05f, 0.03f) * 0.7f, 0.34f, 0.004f, 0.05f, 0.90f, 0.2f);
            Glare("GlareBrake", new Color(1.0f, 0.06f, 0.03f) * 1.8f, 0.48f, 0.005f, 0.05f, 0.90f, 0.4f);

            Glare("GlareReverse", new Color(1.0f, 0.97f, 0.90f) * 1.3f, 0.36f, 0.005f, 0.05f, 0.90f, 0.35f);

            Material horizon = LoadOrCreate("Horizon", "Universal Render Pipeline/Lit");
            horizon.SetColor("_BaseColor", new Color(0.30f, 0.34f, 0.24f));
            horizon.SetFloat("_Smoothness", 0f);

            Material water = LoadOrCreate("Water", "TaxiEmpire/Water");
            water.SetTexture("_NoiseTex", Texture("noise"));

            Material mirror = LoadOrCreate("MirrorView", "Universal Render Pipeline/Unlit");
            mirror.SetColor("_BaseColor", new Color(0.92f, 0.94f, 0.96f));

            Material rain = LoadOrCreate("RainDrop", "Universal Render Pipeline/Particles/Unlit");
            rain.SetTexture("_BaseMap", Texture("streak"));
            rain.SetColor("_BaseColor", new Color(0.78f, 0.83f, 0.92f, 0.34f));
            rain.SetOverrideTag("RenderType", "Transparent");
            rain.SetFloat("_Surface", 1f);
            rain.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            rain.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            rain.SetFloat("_ZWrite", 0f);
            rain.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            rain.renderQueue = (int)RenderQueue.Transparent + 1;

            Material flake = LoadOrCreate("SnowFlake", "Universal Render Pipeline/Particles/Unlit");
            flake.SetTexture("_BaseMap", Texture("glow"));
            flake.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.9f));
            flake.SetOverrideTag("RenderType", "Transparent");
            flake.SetFloat("_Surface", 1f);
            flake.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            flake.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            flake.SetFloat("_ZWrite", 0f);
            flake.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            flake.renderQueue = (int)RenderQueue.Transparent + 1;

            Material smoke = LoadOrCreate("TyreSmoke", "Universal Render Pipeline/Particles/Unlit");
            smoke.SetTexture("_BaseMap", Texture("glow"));
            Material skid = LoadOrCreate("SkidMark", "Universal Render Pipeline/Particles/Unlit");
            foreach (Material m in new[] { smoke, skid })
            {
                m.SetColor("_BaseColor", Color.white);   // the colour comes with every particle and every piece of a mark
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            smoke.renderQueue = (int)RenderQueue.Transparent + 1;
            skid.renderQueue = (int)RenderQueue.Transparent - 40;
            skid.SetFloat("_Cull", (float)CullMode.Off);

            Material tube = LoadOrCreate("NeonTube", "Universal Render Pipeline/Unlit");
            tube.SetColor("_BaseColor", new Color(0.4f, 0.8f, 2.4f));
            Material under = LoadOrCreate("NeonPool", "TaxiEmpire/LightDecal");
            under.SetFloat("_Beam", 0f);
            under.SetColor("_Color", new Color(0.2f, 0.5f, 1.5f));

            Material wake = LoadOrCreate("Wake", "Universal Render Pipeline/Particles/Unlit");
            wake.SetTexture("_BaseMap", Texture("wake"));
            wake.SetColor("_BaseColor", new Color(0.88f, 0.94f, 0.97f, 0.85f));
            wake.SetOverrideTag("RenderType", "Transparent");
            wake.SetFloat("_Surface", 1f);
            wake.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            wake.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            wake.SetFloat("_ZWrite", 0f);
            wake.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            wake.renderQueue = (int)RenderQueue.Transparent - 20;

            Material route = LoadOrCreate("RouteLine", "Universal Render Pipeline/Unlit");
            route.SetColor("_BaseColor", new Color(0.16f, 0.52f, 1f, 0.42f));
            MakeTransparent(route);
            route.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            route.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            route.renderQueue = (int)RenderQueue.Transparent - 30;
        }

        private static void Glare(string name, Color color, float size, float grow, float from, float full, float day)
        {
            Material m = LoadOrCreate(name, "TaxiEmpire/LightGlare");
            m.SetColor("_Color", color);
            m.SetFloat("_Size", size);
            m.SetFloat("_Grow", grow);
            m.SetFloat("_From", from);
            m.SetFloat("_Full", full);
            m.SetFloat("_Day", day);
        }

        // ------------------------------------------------------------ importers
        private static void ImportTexture(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            string name = Path.GetFileNameWithoutExtension(path);
            bool data = name.EndsWith("_m") || name.EndsWith("_n") || name == "noise";
            importer.textureType = name.EndsWith("_n") ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !data;
            // people_c: an atlas of flat colour cells and faces, laid out so that its mip levels stay clean
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.wrapMode = name is "glow" or "beam" or "streak" or "wake" ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            importer.anisoLevel = name is "noise" or "people_c" ? 1 : 8;
            importer.maxTextureSize = name == "people_c" ? 2048 : 1024;
            importer.alphaIsTransparency = name is "leaves_c" or "crops_c";
            importer.mipMapsPreserveCoverage = name is "leaves_c" or "crops_c";
            importer.alphaTestReferenceValue = 0.42f;
            // phones: half the size is plenty for facades and keeps memory low
            TextureImporterPlatformSettings android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = name == "people_c" ? 1024 : 512;
            android.format = name == "people_c" ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);
            // browser: a small download matters; colour keeps full detail, the other maps get half
            TextureImporterPlatformSettings web = importer.GetPlatformTextureSettings("WebGL");
            web.overridden = true;
            web.maxTextureSize = name == "people_c" ? 2048 : name.EndsWith("_c") || name is "noise" or "glow" ? 1024 : 512;
            // soft sprites (snowflakes, lamp halos, beams) need their alpha in the browser too
            bool alpha = name is "leaves_c" or "crops_c" or "wake" or "streak" or "glow" or "beam" || name.EndsWith("_n") || name.EndsWith("_m");
            web.format = name.EndsWith("_n") ? TextureImporterFormat.DXT5
                : alpha ? TextureImporterFormat.DXT5Crunched : TextureImporterFormat.DXT1Crunched;
            web.compressionQuality = name == "people_c" ? 95 : 70;
            importer.SetPlatformTextureSettings(web);
            SaveIfChanged(importer);
        }

        private static void ImportModel(string path, Dictionary<string, Material> bySource)
        {
            if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
                throw new FileNotFoundException($"Model {path} is missing: run Blender/export_unity.py");
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            // outfits and CityBatcher read them; the bodies of the player's cars get dented
            importer.isReadable = path == PeopleModel || path == CityModel || path.StartsWith("Assets/Art/Cars/Real_") || path.StartsWith("Assets/Art/Cars/Traffic_");
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (KeyValuePair<string, Material> pair in bySource)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
            importer.SaveAndReimport();
        }

        private static void ImportSprite(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.spriteBorder = path.EndsWith("/panel.png") ? new Vector4(32, 32, 32, 32) : Vector4.zero;
            SaveIfChanged(importer);
        }

        private static void SaveIfChanged(AssetImporter importer)
        {
            if (EditorUtility.IsDirty(importer)) importer.SaveAndReimport();
        }
    }
}
