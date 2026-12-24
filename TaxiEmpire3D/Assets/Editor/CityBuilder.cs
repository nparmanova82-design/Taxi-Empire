using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TaxiEmpire.City;
using TaxiEmpire.Traffic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TaxiEmpire.EditorTools
{
    /// <summary>
    /// Lays out the capital from the Blender kit: 10 x 10 junctions 80 m apart, with a business centre, residential
    /// districts, parks, a railway station, a mall and filling stations.
    /// Kit pieces arrive turned by 180°: Blender +Y is Unity -Z and Blender +X is Unity -X.
    /// </summary>
    public sealed class CityBuilder
    {
        public const int Nodes = 14;
        private const int Blocks = Nodes - 1;
        private const float Step = CityMap.Step;
        private const float WalkHeight = CityMap.WalkHeight;
        private const float BlockHalf = 30f;
        private const string MapPath = "Assets/Art/Generated/CityMap.png";
        private const string GeneratedFolder = "Assets/Art/Generated";

        [Serializable]
        private sealed class KitInfo
        {
            public Item[] buildings;
        }

        [Serializable]
        private sealed class Item
        {
            public string name;
            public float width, depth, height;
        }

        public sealed class Result
        {
            public CityMap Map;
            public TrafficSignals Signals;
            public Vector3[] Pumps;
        }

        private readonly Dictionary<string, GameObject> kit;
        private readonly Dictionary<string, Item> sizes;
        private readonly Dictionary<string, Mesh> farMeshes = new();
        private readonly Dictionary<string, Material[]> farMaterials = new();
        private readonly System.Random random = new(2026);
        private readonly Transform root;
        private readonly int propLayer, treeLayer, nightLayer;

        private readonly List<Vector3> lamps = new();
        private readonly List<Vector3> pumps = new();
        private readonly List<Place> places = new();
        private readonly HashSet<(int, int, int)> openSides = new();   // block side (bi, bj, yaw / 90) with driveways
        private readonly List<(Rect rect, Color32 color)> drawing = new();
        private CityMap map;
        private TrafficSignals signals;

        private CityBuilder(Transform parent, int props, int trees, int night)
        {
            root = parent;
            (propLayer, treeLayer, nightLayer) = (props, trees, night);
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.CityModel);
            kit = model.GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name, f => f.gameObject);
            foreach (MeshFilter f in AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.StadiumModel).GetComponentsInChildren<MeshFilter>())
                kit[f.name] = f.gameObject;
            sizes = JsonUtility.FromJson<KitInfo>(File.ReadAllText("Assets/Art/kit.json")).buildings.ToDictionary(b => b.name);
        }

        public static Vector3 Node(int i, int j)
        {
            const float offset = Step * (Nodes - 1) / 2f;
            return new Vector3(i * Step - offset, 0f, j * Step - offset);
        }

        public static Result Build(int propLayer, int treeLayer, int nightLayer)
        {
            CrowdBuilder.EnsureFolders();
            var go = new GameObject("City");
            var builder = new CityBuilder(go.transform, propLayer, treeLayer, nightLayer);
            builder.map = go.AddComponent<CityMap>();
            builder.map.nodes = Nodes;
            // the grid, the outer row of houses and a margin
            builder.map.mapSize = Step * (Nodes + 1.5f);
            builder.signals = go.AddComponent<TrafficSignals>();
            go.AddComponent<CityBatcher>();
            builder.signals.offMaterial = ArtPipeline.Material("LightOff");
            builder.AllBlocks();
            builder.Roads();
            builder.Streets();
            builder.Surroundings();
            builder.map.lamps = builder.lamps.ToArray();
            builder.map.places = builder.places.ToArray();
            builder.map.mapTexture = builder.DrawMap();
            foreach (Transform t in go.GetComponentsInChildren<Transform>())
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ReflectionProbeStatic);
            return new Result { Map = builder.map, Signals = builder.signals, Pumps = builder.pumps.ToArray() };
        }

        // ------------------------------------------------------------ pieces
        private GameObject Put(string piece, Transform parent, Vector3 position, float yaw)
        {
            if (!kit.TryGetValue(piece, out GameObject source))
                throw new InvalidOperationException($"City kit has no piece '{piece}'");
            var go = new GameObject(piece);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            return go;
        }

        private GameObject Ground(string piece, Transform parent, Vector3 position, float yaw)
        {
            GameObject go = Put(piece, parent, position, yaw);
            go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        private GameObject Prop(string piece, Transform parent, Vector3 position, float yaw, float radius = 0f, float height = 0f, int layer = -1)
        {
            GameObject go = Put(piece, parent, position, yaw);
            go.layer = layer >= 0 ? layer : propLayer;
            if (radius <= 0f) return go;
            var c = go.AddComponent<CapsuleCollider>();
            c.radius = radius;
            c.height = height;
            c.center = Vector3.up * (height / 2f);
            return go;
        }

        /// <summary>The halo round a street lamp's lens, a little above the point its light comes from.</summary>
        private void Glow(Transform group, Vector3 head)
        {
            Mesh mesh = lampGlare != null ? lampGlare : lampGlare = LampKit.Glare("Glare_Lamp", new[] { new LampKit.Lamp(Vector3.zero, Vector3.down) });
            GameObject go = LampKit.Show("LampGlare", group, mesh, ArtPipeline.Material("GlareLamp")).gameObject;
            go.layer = nightLayer;
            go.transform.position = new Vector3(head.x, 8.46f, head.z);
        }

        private Mesh lampGlare;

        private void Tree(Transform parent, Vector3 position, string kind = null)
        {
            kind ??= random.Next(5) switch { 0 => "Tree_Poplar", 1 or 2 => "Tree_B", _ => "Tree_A" };
            GameObject go = Prop(kind, parent, position, random.Next(360), kind == "Bush" ? 0f : 0.2f, 3f, treeLayer);
            go.transform.localScale = Vector3.one * Mathf.Lerp(0.85f, 1.2f, (float)random.NextDouble());
        }

        private Transform Group(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            return go.transform;
        }

        private static Vector3 BlockCenter(int bi, int bj) => Node(0, 0) + new Vector3((bi + 0.5f) * Step, 0f, (bj + 0.5f) * Step);

        // ------------------------------------------------------------ roads
        private void Roads()
        {
            Transform group = Group("Roads");
            for (int i = 0; i < Nodes; i++)
            for (int j = 0; j < Nodes; j++)
            {
                Junction(group, i, j);
                if (i + 1 < Nodes) Ground("Road_Straight", group, Node(i, j) + Vector3.right * (Step / 2f), 90f);
                if (j + 1 < Nodes) Ground("Road_Straight", group, Node(i, j) + Vector3.forward * (Step / 2f), 0f);
            }
        }

        private void Junction(Transform group, int i, int j)
        {
            bool north = j + 1 < Nodes, south = j > 0, east = i + 1 < Nodes, west = i > 0;
            int arms = (north ? 1 : 0) + (south ? 1 : 0) + (east ? 1 : 0) + (west ? 1 : 0);
            Vector3 at = Node(i, j);
            if (arms == 4) Ground("Road_Cross", group, at, 0f);
            else if (arms == 3) Ground("Road_T", group, at, !south ? 0f : !west ? 90f : !north ? 180f : 270f);
            else Ground("Road_Corner", group, at, north && west ? 0f : north ? 90f : east ? 180f : 270f);
            if (arms < 3) return;

            // One signal per approach, on the far right corner as the driver sees it.
            var alongZ = new List<Renderer>();
            var alongX = new List<Renderer>();
            (bool open, float yaw)[] approaches = { (north, 0f), (east, 90f), (south, 180f), (west, 270f) };
            foreach ((bool open, float yaw) in approaches)
            {
                if (!open) continue;
                Vector3 corner = Quaternion.Euler(0f, yaw, 0f) * new Vector3(-7.2f, WalkHeight, -9.6f);
                GameObject light = Prop("TrafficLight", group, at + corner, yaw, 0.12f, 5f);
                (yaw is 0f or 180f ? alongZ : alongX).Add(light.GetComponent<Renderer>());
            }
            signals.junctions.Add(new TrafficSignals.Junction { i = i, j = j, alongZ = alongZ.ToArray(), alongX = alongX.ToArray() });
        }

        // ------------------------------------------------------------ blocks
        private static readonly string[] Downtown = { "Bld_Office", "Bld_Tower", "Bld_Hotel", "Bld_Modern", "Bld_Office", "Bld_Shop" };
        private static readonly string[] Midtown = { "Bld_Brick5", "Bld_Modern", "Bld_Hotel", "Bld_Shop", "Bld_Office", "Bld_Brick5" };
        private static readonly string[] Residential = { "Bld_Panel9", "Bld_Panel5", "Bld_House3", "Bld_Brick5", "Bld_Shop", "Bld_Panel5" };
        private static readonly string[] Quiet = { "Bld_House3", "Bld_Panel5", "Bld_House3", "Bld_Brick5", "Bld_Shop" };

        // blocks 0..12 each way; the middle one is (6, 6)
        private static readonly (int, int)[] Parks = { (6, 6), (2, 9), (10, 3), (9, 10), (3, 3), (5, 11) };
        private static readonly (int i, int j, int side)[] Fuel = { (1, 4, 0), (10, 7, 3), (6, 1, 2), (4, 10, 1), (11, 11, 3), (12, 2, 0) };
        private static readonly (int, int) Station = (6, 12), Mall = (3, 7), SecondMall = (9, 4), Stadium = (8, 8);

        private void AllBlocks()
        {
            Transform group = Group("Blocks");
            // filling stations first: streets must know where the driveways are
            foreach ((int i, int j, int side) in Fuel) openSides.Add((i, j, side));
            for (int i = -1; i <= Blocks; i++)
            for (int j = -1; j <= Blocks; j++)
            {
                Vector3 center = BlockCenter(i, j);
                bool inner = i >= 0 && j >= 0 && i < Blocks && j < Blocks;
                if (!inner)
                {
                    Ground("Ground_Block", group, center, 0f);
                    // Outside the ring road only the side facing the city is built up.
                    int side = j < 0 ? 2 : j >= Blocks ? 0 : i < 0 ? 3 : 1;
                    Row(group, center, side, Residential, 0f);
                    continue;
                }
                if (Parks.Contains((i, j))) Park(group, center, i, j);
                else if ((i, j) == Station) RailwayStation(group, center, i, j);
                else if ((i, j) == Stadium) Arena(group, center, i, j);
                else if ((i, j) == Mall || (i, j) == SecondMall) ShoppingMall(group, center, i, j);
                else if (Array.FindIndex(Fuel, f => (f.i, f.j) == (i, j)) is var k and >= 0) FuelStation(group, center, i, j, Fuel[k].side);
                else Quarter(group, center, i, j);
            }
        }

        /// <summary>An ordinary block: four built-up sides and a green yard.</summary>
        private void Quarter(Transform group, Vector3 center, int i, int j)
        {
            Ground("Ground_Block", group, center, 0f);
            int ring = Mathf.Max(Mathf.Abs(i - Blocks / 2), Mathf.Abs(j - Blocks / 2));
            string[] style = ring <= 1 ? Downtown : ring <= 3 ? Midtown : random.Next(3) == 0 ? Quiet : Residential;
            float front = Row(group, center, 0, style, 0f), back = Row(group, center, 2, style, 0f);
            // the side streets get what still fits between the two rows
            float free = BlockHalf * 2f - front - back - 8f;
            Row(group, center, 1, style, (front - back) / 2f, free);
            Row(group, center, 3, style, (back - front) / 2f, free);
            for (int k = 0; k < 5; k++)
            {
                float a = k * 72f * Mathf.Deg2Rad + i + j;
                Tree(group, center + new Vector3(Mathf.Cos(a) * 7.5f, WalkHeight, Mathf.Sin(a) * 7.5f));
            }
            if (style.Contains("Bld_Hotel") && random.Next(2) == 0) AddPlace(PlaceKind.Hotel, i, j, 0);
            else if (ring <= 1 && random.Next(2) == 0) AddPlace(PlaceKind.Office, i, j, 2);
        }

        /// <summary>Fills one side of a block with buildings and returns how deep the row is. Side 0 is -Z, then clockwise.</summary>
        private float Row(Transform group, Vector3 center, int side, string[] style, float shift, float length = BlockHalf * 2f)
        {
            var picked = new List<Item>();
            float used = 0f;
            for (int attempt = 0; attempt < 14; attempt++)
            {
                Item b = sizes[style[random.Next(style.Length)]];
                if (used + b.width + 1.5f > length || (picked.Count > 0 && picked[^1].name == b.name && attempt < 7)) continue;
                if (length < 40f && b.depth > 15f) continue;
                picked.Add(b);
                used += b.width + 1.5f;
            }
            if (picked.Count == 0) return 4f;
            float gap = Mathf.Min(7f, (length - used) / (picked.Count + 1) + 1.5f);
            float total = picked.Sum(b => b.width) + gap * (picked.Count - 1), x = shift - total / 2f;
            foreach (Item b in picked)
            {
                Building(group, center, side * 90f, b, x + b.width / 2f, 2f);
                x += b.width + gap;
            }
            return picked.Max(b => b.depth) + 2f;
        }

        private void Building(Transform group, Vector3 center, float yaw, Item b, float x, float back)
        {
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 at = center + turn * new Vector3(x, WalkHeight, -(BlockHalf - b.depth / 2f - back));
            GameObject go = Put(b.name, group, at, yaw);
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, b.height / 2f, 0f);
            box.size = new Vector3(b.width, b.height, b.depth);
            AddFarModel(go, b.name);
            bool turned = Mathf.RoundToInt(yaw / 90f) % 2 != 0;
            Draw(at, turned ? b.depth : b.width, turned ? b.width : b.depth, new Color32(60, 68, 82, 255));
        }

        /// <summary>Far away only walls and roof are drawn.</summary>
        private void AddFarModel(GameObject go, string name)
        {
            if (!farMeshes.TryGetValue(name, out Mesh mesh))
            {
                Mesh full = go.GetComponent<MeshFilter>().sharedMesh;
                Material[] materials = go.GetComponent<MeshRenderer>().sharedMaterials;
                int[] keep = Enumerable.Range(0, materials.Length).Where(k => materials[k].name.StartsWith("Facade")
                    || materials[k].name is "ConcreteDark" or "RoofTile").ToArray();
                string path = $"{GeneratedFolder}/{name}_Far.asset";
                AssetDatabase.DeleteAsset(path);
                var parts = keep.Select(k => new CombineInstance { mesh = full, subMeshIndex = k, transform = Matrix4x4.identity }).ToArray();
                mesh = new Mesh { name = name + "_Far" };
                mesh.CombineMeshes(parts, false, false);
                mesh.Optimize();
                AssetDatabase.CreateAsset(mesh, path);
                farMeshes[name] = mesh;
                farMaterials[name] = keep.Select(k => materials[k]).ToArray();
            }
            var far = new GameObject("Far");
            far.transform.SetParent(go.transform, false);
            far.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = far.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = farMaterials[name];
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[]
            {
                new LOD(0.20f, new Renderer[] { go.GetComponent<MeshRenderer>() }),
                new LOD(0.012f, new Renderer[] { renderer }),
            });
            lod.RecalculateBounds();
        }

        private void AddPlace(PlaceKind kind, int bi, int bj, int side, float t = 40f) => places.Add(new Place { kind = kind, point = Kerb(bi, bj, side, t) });

        /// <summary>Where a car heading the right way can stop in front of a block side.</summary>
        private static RoadPoint Kerb(int bi, int bj, int side, float t) => side switch
        {
            0 => new RoadPoint(bi + 1, bj, 3, t), 1 => new RoadPoint(bi, bj, 0, t),
            2 => new RoadPoint(bi, bj + 1, 1, t), _ => new RoadPoint(bi + 1, bj + 1, 2, t),
        };

        private void Park(Transform group, Vector3 center, int i, int j)
        {
            Ground("Ground_Park", group, center, 0f);
            Vector3 up = Vector3.up * WalkHeight;
            for (int k = 0; k < 46; k++)
            {
                float a = k * 137.5f * Mathf.Deg2Rad, r = 10.5f + 15f * Mathf.Sqrt(k / 46f);
                var p = new Vector3(Mathf.Cos(a) * r * 1.15f, 0f, Mathf.Sin(a) * r * 1.15f);
                if (Mathf.Abs(p.x) < 3.4f || Mathf.Abs(p.z) < 3.4f || Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) > 25.5f) continue;
                Tree(group, center + p + up, k % 5 == 0 ? "Bush" : null);
            }
            Prop("Fountain", group, center + up, 0f, 3.1f, 1f);
            for (int k = 0; k < 4; k++)
            {
                Quaternion turn = Quaternion.Euler(0f, 90f * k + 45f, 0f);
                Prop("Bench", group, center + turn * Vector3.forward * 6.2f + up, 90f * k + 45f + 180f);
                Prop("Lamp", group, center + turn * Vector3.forward * 8.6f + up, 90f * k + 45f, 0.12f, 7f);
                lamps.Add(center + turn * Vector3.forward * 6.7f + Vector3.up * 8.2f);
                Glow(group, lamps[^1]);
            }
            Draw(center, 60f, 60f, new Color32(44, 92, 58, 255));
            AddPlace(PlaceKind.Park, i, j, 0);
            AddPlace(PlaceKind.Park, i, j, 2);
        }

        private void RailwayStation(Transform group, Vector3 center, int i, int j)
        {
            Ground("Ground_Plaza", group, center, 0f);
            Building(group, center, 0f, sizes["Bld_Station"], 0f, 30f);
            GameObject tower = Put("ClockTower", group, center + new Vector3(-27f, WalkHeight, -4f), 0f);
            var box = tower.AddComponent<BoxCollider>();
            (box.center, box.size) = (new Vector3(0f, 10f, 0f), new Vector3(5.2f, 20f, 5.2f));
            Prop("Fountain", group, center + new Vector3(0f, WalkHeight, -17f), 0f, 3.1f, 1f);
            for (int k = -2; k <= 2; k++)
            {
                if (k == 0) continue;
                Tree(group, center + new Vector3(k * 10f, WalkHeight, -23f), "Tree_A");
                Prop("Bench", group, center + new Vector3(k * 7f, WalkHeight, -13f), 0f);
            }
            AddPlace(PlaceKind.Station, i, j, 0);
        }

        /// <summary>The stadium: football matches and concerts send crowds of clients here.</summary>
        private void Arena(Transform group, Vector3 center, int i, int j)
        {
            Ground("Ground_Plaza", group, center, 0f);
            GameObject arena = Put("Stadium", group, center, 0f);
            void Wall(Vector3 at, Vector3 size)
            {
                var box = arena.AddComponent<BoxCollider>();
                (box.center, box.size) = (at, size);
            }
            // the bowl's outside, as four walls (the street side is -Z)
            Wall(new Vector3(0f, 6f, -21.5f), new Vector3(52f, 12f, 3f));
            Wall(new Vector3(0f, 6f, 21.5f), new Vector3(52f, 12f, 3f));
            Wall(new Vector3(-26.5f, 6f, 0f), new Vector3(3f, 12f, 40f));
            Wall(new Vector3(26.5f, 6f, 0f), new Vector3(3f, 12f, 40f));
            foreach (float x in new[] { -26.5f, 26.5f })
            foreach (float z in new[] { -21.5f, 21.5f })
                lamps.Add(center + new Vector3(x, 22.6f, z));
            for (int k = -3; k <= 3; k++) Tree(group, center + new Vector3(k * 8f, WalkHeight, -27.5f), "Tree_A");
            Draw(center, 60f, 60f, new Color32(58, 66, 80, 255));
            Draw(center, 38f, 26f, new Color32(52, 120, 64, 255));
            AddPlace(PlaceKind.Stadium, i, j, 0);
            AddPlace(PlaceKind.Stadium, i, j, 2);
        }

        private void ShoppingMall(Transform group, Vector3 center, int i, int j)
        {
            Ground("Ground_Plaza", group, center, 0f);
            Building(group, center, 0f, sizes["Bld_Mall"], 0f, 14f);
            for (int k = -3; k <= 3; k++)
            {
                Tree(group, center + new Vector3(k * 8f, WalkHeight, -23f), "Tree_A");
                Tree(group, center + new Vector3(k * 8f, WalkHeight, 22f), "Tree_B");
            }
            AddPlace(PlaceKind.Mall, i, j, 0);
            AddPlace(PlaceKind.Mall, i, j, 2);
        }

        private void FuelStation(Transform group, Vector3 center, int i, int j, int side)
        {
            float yaw = side * 90f + 180f;   // the kit piece opens towards its own +Z
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Ground("Ground_Fuel", group, center, yaw);
            Vector3 up = Vector3.up * WalkHeight;
            GameObject station = Put("FuelStation", group, center + up, yaw);
            void Block(Vector3 at, Vector3 size)
            {
                var box = station.AddComponent<BoxCollider>();
                (box.center, box.size) = (at, size);
            }
            Block(new Vector3(0f, 2f, -7f), new Vector3(18f, 4f, 7f));
            foreach (float x in new[] { -4.2f, 4.2f })
            foreach (float z in new[] { 5f, 11f })
                Block(new Vector3(x, 0.9f, z), new Vector3(1.2f, 1.8f, 3.4f));
            foreach (float x in new[] { -7.5f, 7.5f })
            foreach (float z in new[] { 3f, 13f })
                Block(new Vector3(x, 2.5f, z), new Vector3(0.45f, 5f, 0.45f));
            pumps.Add(center + turn * new Vector3(0f, 0f, 8f));
            lamps.Add(center + turn * new Vector3(0f, 5f, 8f));
            foreach (float x in new[] { -15f, 15f })
                Ground("Driveway", group, center + turn * new Vector3(x, 0f, BlockHalf + CityMap.JunctionHalf - 5.3f), yaw);
            for (int k = -2; k <= 2; k++) Tree(group, center + turn * new Vector3(k * 11f, WalkHeight, -22f));
            Draw(center, 60f, 60f, new Color32(120, 86, 34, 255));
            Draw(center, 20f, 20f, new Color32(255, 176, 40, 255));
            AddPlace(PlaceKind.Fuel, i, j, side);
        }

        // ------------------------------------------------------------ street furniture
        private void Streets()
        {
            Transform group = Group("Street");
            for (int i = 0; i < Nodes; i++)
            for (int j = 0; j < Nodes; j++)
            {
                if (i + 1 < Nodes) Segment(group, i, j, 90f);
                if (j + 1 < Nodes) Segment(group, i, j, 0f);
            }
            // Taxi ranks on the right-hand pavement, shelters open to the road.
            (int i, int j, int dir)[] ranks = { (4, 3, 0), (5, 8, 3), (2, 5, 1), (6, 6, 2), (3, 4, 1), (7, 7, 3), (2, 2, 0), (8, 3, 2) };
            foreach ((int i, int j, int dir) in ranks)
            {
                var point = new RoadPoint(i, j, dir, 40f);
                TaxiStop(group, point);
                places.Add(new Place { kind = PlaceKind.TaxiRank, point = point });
            }
        }

        private void Segment(Transform group, int i, int j, float yaw)
        {
            Vector3 from = Node(i, j);
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            foreach (int side in new[] { 1, -1 })
            {
                // which block side does this pavement belong to?
                (int, int, int) block = yaw == 0f ? (side > 0 ? (i, j, 1) : (i - 1, j, 3)) : (side > 0 ? (i, j - 1, 2) : (i, j, 0));
                bool open = openSides.Contains(block);
                foreach (float d in open ? new[] { 40f } : new[] { 20f, 40f, 60f })
                {
                    Vector3 at = from + turn * new Vector3(7f * side, WalkHeight, d);
                    Prop("Lamp", group, at, yaw + (side > 0 ? 90f : 270f), 0.12f, 7f);
                    Vector3 head = from + turn * new Vector3(5f * side, 8.2f, d);
                    lamps.Add(head);
                    Glow(group, head);
                    GameObject pool = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    Object.DestroyImmediate(pool.GetComponent<Collider>());
                    pool.name = "LampPool";
                    pool.layer = nightLayer;
                    pool.transform.SetParent(group, false);
                    pool.transform.SetPositionAndRotation(new Vector3(head.x, 0.14f, head.z), Quaternion.Euler(90f, 0f, 0f));
                    pool.transform.localScale = new Vector3(23f, 23f, 1f);
                    var renderer = pool.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = ArtPipeline.Material("LampPool");
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
                if (open) continue;
                for (float d = 15f; d <= 65f; d += 10f)
                {
                    if (Mathf.Abs(d - 40f) < 8f) continue;  // keeps the middle free for taxi ranks
                    Tree(group, from + turn * new Vector3(8.6f * side, WalkHeight, d));
                }
                if (random.Next(3) == 0) Prop("Bench", group, from + turn * new Vector3(8.8f * side, WalkHeight, 30f), yaw + (side > 0 ? 270f : 90f));
                if (random.Next(2) == 0) Prop("Bin", group, from + turn * new Vector3(7.2f * side, WalkHeight, 32.5f), 0f, 0.28f, 1f);
            }
        }

        private void TaxiStop(Transform group, RoadPoint point)
        {
            // The shelter opens towards its own +Z, so turn that towards the carriageway.
            float yaw = point.Dir * 90f;
            Vector3 at = Node(point.I, point.J) + CityMap.Direction(point.Dir) * (point.T + 7f) + CityMap.RightOf(point.Dir) * 8.7f;
            GameObject go = Put("TaxiStop", group, at + Vector3.up * WalkHeight, yaw + 270f);
            go.layer = propLayer;
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.25f, 0f);
            box.size = new Vector3(4.2f, 2.5f, 1.6f);
        }

        // ------------------------------------------------------------ horizon and borders
        private void Surroundings()
        {
            Transform group = Group("Surroundings");
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Horizon";
            ground.transform.SetParent(group, false);
            ground.transform.position = Vector3.down * 0.06f;
            ground.transform.localScale = Vector3.one * 300f;
            ground.GetComponent<MeshRenderer>().sharedMaterial = ArtPipeline.Material("Horizon");
            ground.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            float edge = Node(Nodes - 1, 0).x + 10f + BlockHalf * 2f;
            for (int k = 0; k < 4; k++)
            {
                var wall = new GameObject("Border") { layer = 2 };
                wall.transform.SetParent(group, false);
                Quaternion turn = Quaternion.Euler(0f, 90f * k, 0f);
                wall.transform.SetPositionAndRotation(turn * new Vector3(0f, 10f, edge - 22f), turn);
                wall.AddComponent<BoxCollider>().size = new Vector3(edge * 2f, 24f, 1f);
            }
            // a skyline beyond the last street, walls only
            string[] distant = { "Bld_Panel9", "Bld_Office", "Bld_Tower", "Bld_Panel9", "Bld_Modern" };
            for (int k = 0; k < 110; k++)
            {
                float a = k * 2.39996f, r = edge * 1.12f + (float)random.NextDouble() * 260f;
                var p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (r * 1.12f);
                if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) < edge + 22f) continue;
                string name = distant[random.Next(distant.Length)];
                var go = new GameObject("Distant_" + name);
                go.transform.SetParent(group, false);
                go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, random.Next(4) * 90f, 0f));
                if (!farMeshes.ContainsKey(name)) continue;
                go.AddComponent<MeshFilter>().sharedMesh = farMeshes[name];
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = farMaterials[name];
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ------------------------------------------------------------ navigator map
        private void Draw(Vector3 center, float width, float depth, Color32 color) =>
            drawing.Add((new Rect(center.x - width / 2f, center.z - depth / 2f, width, depth), color));

        private Texture2D DrawMap()
        {
            const int size = 2048;
            float world = map.mapSize;
            var pixels = new Color32[size * size];
            Array.Fill(pixels, new Color32(24, 29, 38, 255));
            void Fill(Rect r, Color32 c)
            {
                int x0 = Mathf.Clamp(Mathf.RoundToInt((r.xMin / world + 0.5f) * size), 0, size), x1 = Mathf.Clamp(Mathf.RoundToInt((r.xMax / world + 0.5f) * size), 0, size);
                int y0 = Mathf.Clamp(Mathf.RoundToInt((r.yMin / world + 0.5f) * size), 0, size), y1 = Mathf.Clamp(Mathf.RoundToInt((r.yMax / world + 0.5f) * size), 0, size);
                for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++) pixels[y * size + x] = c;
            }
            float span = Step * (Nodes - 1) / 2f;
            Fill(new Rect(-span - 40f, -span - 40f, span * 2f + 80f, span * 2f + 80f), new Color32(38, 44, 56, 255));
            foreach ((Rect rect, Color32 color) in drawing) Fill(rect, color);
            for (int k = 0; k < Nodes; k++)
            {
                float c = -span + k * Step;
                Fill(new Rect(c - 6f, -span - 6f, 12f, span * 2f + 12f), new Color32(128, 138, 154, 255));
                Fill(new Rect(-span - 6f, c - 6f, span * 2f + 12f, 12f), new Color32(128, 138, 154, 255));
            }
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
            texture.SetPixels32(pixels);
            File.WriteAllBytes(MapPath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(MapPath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(MapPath);
            importer.maxTextureSize = size;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(MapPath);
        }
    }
}
