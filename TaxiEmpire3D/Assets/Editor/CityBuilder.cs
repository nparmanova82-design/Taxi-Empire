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
    /// Lays out the capital from the Blender kit on a grid of 14 x 14 lines 80 m apart. Eight lines each way carry traffic, the
    /// others are walking streets; one row of blocks is a river with bridges, and a road leads east into the mountains.
    /// Kit pieces arrive turned by 180°: Blender +Y is Unity -Z and Blender +X is Unity -X.
    /// </summary>
    public sealed class CityBuilder
    {
        public const int Nodes = 14;
        private static readonly int[] Lines = { 0, 2, 4, 6, 7, 9, 11, 13 };
        private const float WaterLevel = -3.2f;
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
            /// <summary>Where the cashiers of the filling stations stand.</summary>
            public (Vector3 at, Quaternion turn)[] Tills;
            public TuningCentre Tuning;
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
        private readonly List<Forecourt> forecourts = new();
        private TuningCentre tuning;
        private CityMap map;
        private TrafficSignals signals;
        private MountainBuilder mountains;
        private Rect drawn;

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
            const float view = Step * (Nodes + 1.5f);
            float east = MountainBuilder.Region.xMax + 14f;
            (builder.map.mapSize, builder.map.mapView) = (east * 2f, view);
            // the picture itself reaches from the western edge of the city to the last mountain
            float drawn = view / 2f + east;
            builder.drawn = new Rect(-view / 2f, -drawn / 2f, drawn, drawn);
            builder.map.mapUv = new Rect((-east - builder.drawn.x) / drawn, (-east - builder.drawn.y) / drawn, east * 2f / drawn, east * 2f / drawn);
            (builder.map.columns, builder.map.rows) = (Lines, Lines);
            builder.signals = go.AddComponent<TrafficSignals>();
            go.AddComponent<CityBatcher>();
            builder.signals.offMaterial = ArtPipeline.Material("LightOff");
            builder.mountains = new MountainBuilder(builder.Group("Mountains"), builder.map);
            builder.mountains.Build();
            builder.AllBlocks();
            builder.Roads();
            builder.Streets();
            builder.BusStops();
            builder.WalkingStreets();
            builder.River();
            builder.MountainLife();
            builder.Surroundings();
            builder.map.lamps = builder.lamps.ToArray();
            builder.map.places = builder.places.ToArray();
            builder.map.forecourts = builder.forecourts.ToArray();
            builder.map.mapTexture = builder.DrawMap();
            foreach (Transform t in go.GetComponentsInChildren<Transform>())
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ReflectionProbeStatic);
            return new Result { Map = builder.map, Signals = builder.signals, Pumps = builder.pumps.ToArray(), Tills = builder.tills.ToArray(), Tuning = builder.tuning };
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
        private void Glow(Transform group, Vector3 head) => GlowAt(group, new Vector3(head.x, 8.46f, head.z));

        private void GlowAt(Transform group, Vector3 head)
        {
            Mesh mesh = lampGlare != null ? lampGlare : lampGlare = LampKit.Glare("Glare_Lamp", new[] { new LampKit.Lamp(Vector3.zero, Vector3.down) });
            GameObject go = LampKit.Show("LampGlare", group, mesh, ArtPipeline.Material("GlareLamp")).gameObject;
            go.layer = nightLayer;
            go.transform.position = head;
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
                if (map.HasRoad(i, j, 1)) Ground("Road_Straight", group, Node(i, j) + Vector3.right * (Step / 2f), 90f);
                if (map.HasRoad(i, j, 0)) Ground("Road_Straight", group, Node(i, j) + Vector3.forward * (Step / 2f), 0f);
            }
        }

        private void Junction(Transform group, int i, int j)
        {
            bool north = map.HasArm(i, j, 0), south = map.HasArm(i, j, 2), east = map.HasArm(i, j, 1), west = map.HasArm(i, j, 3);
            int arms = (north ? 1 : 0) + (south ? 1 : 0) + (east ? 1 : 0) + (west ? 1 : 0);
            Vector3 at = Node(i, j);
            if (arms == 0)
            {
                Ground("Alley_Square", group, at, 0f);
                return;
            }
            if (arms == 2 && north == south)
            {
                Ground("Road_Through", group, at, north ? 0f : 90f);
                return;
            }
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
        private static readonly (int i, int j, int side)[] Fuel = { (1, 4, 0), (10, 7, 3), (6, 1, 2), (4, 10, 1), (11, 11, 1), (12, 2, 0) };
        private static readonly (int, int) Station = (6, 12), Mall = (3, 7), SecondMall = (9, 4), Stadium = (8, 8);
        /// <summary>The tuning centre is the first block on the right from where a career begins.</summary>
        private static readonly (int i, int j, int side) Tuning = (4, 2, 0);

        private void AllBlocks()
        {
            Transform group = Group("Blocks");
            // filling stations first: streets must know where the driveways are
            foreach ((int i, int j, int side) in Fuel) openSides.Add((i, j, side));
            openSides.Add(Tuning);
            for (int i = -1; i <= Blocks; i++)
            for (int j = -1; j <= Blocks; j++)
            {
                Vector3 center = BlockCenter(i, j);
                if (j == CityMap.RiverRow) continue;   // water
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
                else if ((i, j) == (Tuning.i, Tuning.j)) TuningBlock(group, center, i, j, Tuning.side);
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

        private void AddPlace(PlaceKind kind, int bi, int bj, int side, float t = 40f)
        {
            RoadPoint at = Kerb(bi, bj, OpenSide(bi, bj, side), t);
            if (!places.Any(p => p.kind == kind && p.point.Equals(at))) places.Add(new Place { kind = kind, point = at });
        }

        /// <summary>The same side of a block, or the opposite one when a walking street runs there.</summary>
        private int OpenSide(int bi, int bj, int side)
        {
            RoadPoint at = Kerb(bi, bj, side, 0f);
            return map.HasRoad(at.I, at.J, at.Dir) ? side : (side + 2) & 3;
        }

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
            float yaw = OpenSide(i, j, 0) * 90f;
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Building(group, center, yaw, sizes["Bld_Station"], 0f, 30f);
            GameObject tower = Put("ClockTower", group, center + turn * new Vector3(-27f, WalkHeight, -4f), yaw);
            var box = tower.AddComponent<BoxCollider>();
            (box.center, box.size) = (new Vector3(0f, 10f, 0f), new Vector3(5.2f, 20f, 5.2f));
            Prop("Fountain", group, center + turn * new Vector3(0f, WalkHeight, -17f), 0f, 3.1f, 1f);
            for (int k = -2; k <= 2; k++)
            {
                if (k == 0) continue;
                Tree(group, center + turn * new Vector3(k * 10f, WalkHeight, -23f), "Tree_A");
                Prop("Bench", group, center + turn * new Vector3(k * 7f, WalkHeight, -13f), yaw);
            }
            AddPlace(PlaceKind.Station, i, j, 0);
        }

        /// <summary>The stadium: football matches and concerts send crowds of clients here.</summary>
        private void Arena(Transform group, Vector3 center, int i, int j)
        {
            Ground("Ground_Plaza", group, center, 0f);
            float yaw = OpenSide(i, j, 0) * 90f;
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            GameObject arena = Put("Stadium", group, center, yaw);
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
            for (int k = -3; k <= 3; k++) Tree(group, center + turn * new Vector3(k * 8f, WalkHeight, -27.5f), "Tree_A");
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

        private readonly List<(Vector3 at, Quaternion turn)> tills = new();

        private void FuelStation(Transform group, Vector3 center, int i, int j, int side)
        {
            float yaw = side * 90f + 180f;   // the kit piece opens towards its own +Z
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Ground("Ground_Fuel", group, center, yaw);
            Vector3 up = Vector3.up * WalkHeight;
            GameObject station = Put("FuelStation", group, center + up, yaw);
            Put("FuelShop", group, center + up, yaw);
            tills.Add((center + up + turn * new Vector3(-6.0f, 0.06f, -6.85f), turn));   // see the counter in station_kit.py
            lamps.Add(center + turn * new Vector3(-5.2f, 3.2f, -5.2f));   // over the till
            lamps.Add(center + turn * new Vector3(3.6f, 3.2f, -5.2f));    // over the shelves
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
            // the way of a customer: off the outer lane by the first driveway, past the pumps and out by the second one
            var way = new List<Vector2>
            {
                new(-24f, 35.65f), new(-20f, 35.1f), new(-16.3f, 32.2f), new(-15f, 27.5f), new(-13.6f, 23.8f), new(-10.2f, 21.2f), new(-7.2f, 18.6f), new(-6.1f, 15f),
                new(-6.05f, 11f), new(-6.05f, 7.5f), new(-6.05f, 4f), new(-4.6f, 0.6f), new(-1f, -0.5f), new(5f, -0.5f), new(10.6f, 1.2f), new(14f, 6f),
                new(15f, 13f), new(15f, 22f), new(15f, 28f), new(16.3f, 32.2f), new(20f, 35.1f), new(24f, 35.65f),
            };
            var path = new List<Vector3>();
            float toPump = 0f;
            for (int k = 0; k + 1 < way.Count; k++)
            {
                Vector2 a = way[Mathf.Max(0, k - 1)], b = way[k], c = way[k + 1], d = way[Mathf.Min(way.Count - 1, k + 2)];
                for (int s = 0; s < 5; s++)
                {
                    float t = s / 5f;
                    Vector2 q = 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
                    path.Add(center + turn * new Vector3(q.x, WalkHeight * Mathf.InverseLerp(34.2f, 30.5f, q.y), q.y));
                    if (path.Count > 1 && k < 9) toPump += Vector3.Distance(path[^1], path[^2]);
                }
            }
            path.Add(center + turn * new Vector3(24f, 0f, 35.65f));
            RoadPoint kerb = Kerb(i, j, side, 16f);
            forecourts.Add(new Forecourt { road = kerb, back = 64f, path = path.ToArray(), pump = toPump });
            foreach (float x in new[] { -15f, 15f })
                Ground("Driveway", group, center + turn * new Vector3(x, 0f, BlockHalf + CityMap.JunctionHalf - 5.3f), yaw);
            for (int k = -2; k <= 2; k++) Tree(group, center + turn * new Vector3(k * 11f, WalkHeight, -22f));
            Draw(center, 60f, 60f, new Color32(120, 86, 34, 255));
            Draw(center, 20f, 20f, new Color32(255, 176, 40, 255));
            AddPlace(PlaceKind.Fuel, i, j, side);
        }

        /// <summary>The tuning centre: three bays to drive into, a show room and a yard with two driveways.</summary>
        private void TuningBlock(Transform group, Vector3 center, int i, int j, int side)
        {
            float yaw = side * 90f + 180f;
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Ground("Ground_Fuel", group, center, yaw);
            Vector3 up = Vector3.up * WalkHeight;
            GameObject house = Ground("TuningCentre", group, center + up, yaw);
            house.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            Object.DestroyImmediate(house.GetComponent<MeshCollider>());
            void Block(float x0, float x1, float z0, float z1, float top)
            {
                var box = house.AddComponent<BoxCollider>();
                (box.center, box.size) = (new Vector3((x0 + x1) / 2f, top / 2f, (z0 + z1) / 2f), new Vector3(x1 - x0, top, z1 - z0));
            }
            Block(-12.7f, 12.7f, -15.2f, -13.7f, 5f);                 // the back wall with its chests
            Block(12.3f, 12.7f, -15f, -3f, 5f);
            Block(-12.7f, -5.4f, -15f, -2.8f, 5f);                    // the show room
            foreach (float x in new[] { 6.4f, 0.4f }) Block(x - 0.22f, x + 0.22f, -3.7f, -3f, 4f);
            foreach (float x in new[] { 7.75f, 11.05f }) Block(x - 0.2f, x + 0.2f, -9.2f, -8.8f, 3.4f);
            Block(17.3f, 17.7f, 18.8f, 19.2f, 7f);
            foreach (float x in new[] { 9.4f, 3.4f, -2.6f }) lamps.Add(center + turn * new Vector3(x, 4.8f, -8.5f));
            lamps.Add(center + turn * new Vector3(3f, 7f, 4f));
            foreach (float x in new[] { -15f, 15f })
                Ground("Driveway", group, center + turn * new Vector3(x, 0f, BlockHalf + CityMap.JunctionHalf - 5.3f), yaw);
            for (int k = -2; k <= 2; k++) Tree(group, center + turn * new Vector3(k * 11f, WalkHeight, -23f));
            var zone = new GameObject("TuningCentre");
            zone.transform.SetParent(root, false);
            zone.transform.SetPositionAndRotation(center + up, Quaternion.Euler(0f, yaw, 0f));
            tuning = zone.AddComponent<TuningCentre>();
            tuning.entrance = Kerb(i, j, side, 40f);
            Draw(center, 60f, 60f, new Color32(70, 44, 92, 255));
            Draw(center + turn * new Vector3(0f, 0f, -9f), 26f, 13f, new Color32(214, 60, 90, 255));
            AddPlace(PlaceKind.Tuning, i, j, side);
        }

        // ------------------------------------------------------------ buses
        /// <summary>Stops along every bus line, about every second block, where nothing else needs the kerb.</summary>
        private void BusStops()
        {
            Transform group = Group("BusStops");
            var taken = new HashSet<(int, int, int)>(places.Select(p => (p.point.I, p.point.J, p.point.Dir)));
            foreach ((int bi, int bj, int side) in openSides)
            {
                RoadPoint k = Kerb(bi, bj, side, 0f);
                taken.Add((k.I, k.J, k.Dir));
            }
            var stops = new HashSet<(int, int, int)>();
            for (int line = 0; line < Bus.Lines.Length; line++)
            {
                int since = 1;
                foreach ((int i, int j, int dir) in Bus.Stretches(line))
                {
                    if (!map.HasRoad(i, j, dir)) throw new InvalidOperationException($"Bus line {line} leaves the streets at {i}, {j}, {dir}");
                    since++;
                    if (stops.Contains((i, j, dir))) since = 0;
                    bool river = (dir & 1) == 0 && Mathf.Min(j, j + (dir == 0 ? 1 : -1)) == CityMap.RiverRow;
                    if (since < 2 || river || taken.Contains((i, j, dir))) continue;
                    stops.Add((i, j, dir));
                    since = 0;
                    Vector3 way = CityMap.Direction(dir), at = Node(i, j) + way * 38.5f + CityMap.RightOf(dir) * 8.75f;
                    // the kit piece has the road at its own +Z
                    GameObject go = Put("BusStop", group, at + Vector3.up * WalkHeight, Quaternion.LookRotation(-CityMap.RightOf(dir)).eulerAngles.y);
                    go.layer = propLayer;
                    var box = go.AddComponent<BoxCollider>();
                    (box.center, box.size) = (new Vector3(0f, 1.25f, -0.62f), new Vector3(5.2f, 2.5f, 0.3f));
                    lamps.Add(at + Vector3.up * 3f);
                }
            }
            map.busStops = stops.Select(s => new RoadPoint(s.Item1, s.Item2, s.Item3, 40f)).ToArray();
            Debug.Log($"[TaxiEmpire] {map.busStops.Length} bus stops on {Bus.Lines.Length} lines");
        }

        // ------------------------------------------------------------ street furniture
        private void Streets()
        {
            Transform group = Group("Street");
            for (int i = 0; i < Nodes; i++)
            for (int j = 0; j < Nodes; j++)
            {
                if (map.HasRoad(i, j, 1)) Segment(group, i, j, 90f);
                if (map.HasRoad(i, j, 0)) Segment(group, i, j, 0f);
            }
            // Taxi ranks on the right-hand pavement, shelters open to the road.
            (int i, int j, int dir)[] ranks = { (4, 3, 0), (5, 9, 3), (2, 6, 1), (6, 8, 2), (3, 4, 1), (7, 7, 3), (2, 2, 0), (9, 3, 2) };
            foreach ((int i, int j, int dir) in ranks)
            {
                var point = new RoadPoint(i, j, dir, 40f);
                TaxiStop(group, point);
                if (!map.HasRoad(i, j, dir)) throw new InvalidOperationException($"No street at the taxi rank {i}, {j}, {dir}");
                places.Add(new Place { kind = PlaceKind.TaxiRank, point = point });
            }
        }

        private void Segment(Transform group, int i, int j, float yaw)
        {
            Vector3 from = Node(i, j);
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            bool bridge = yaw == 0f && j == CityMap.RiverRow;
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
                if (open || bridge) continue;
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

        // ------------------------------------------------------------ walking streets
        private void WalkingStreets()
        {
            Transform group = Group("WalkingStreets");
            for (int i = 0; i < Nodes; i++)
            for (int j = 0; j < Nodes; j++)
            {
                if (i + 1 < Nodes && !map.HasRoad(i, j, 1)) Alley(group, Node(i, j) + Vector3.right * (Step / 2f), 90f);
                if (j + 1 < Nodes && !map.HasRoad(i, j, 0) && j != CityMap.RiverRow) Alley(group, Node(i, j) + Vector3.forward * (Step / 2f), 0f);
            }
        }

        /// <summary>Two lawns with trees, benches and lamps between two rows of houses.</summary>
        private void Alley(Transform group, Vector3 center, float yaw)
        {
            Ground("Alley", group, center, yaw);
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 At(float x, float d) => center + turn * new Vector3(x, WalkHeight, d);
            foreach (int side in new[] { 1, -1 })
            {
                foreach (float d in new[] { -21f, -8f, 8f, 21f }) Tree(group, At(5.1f * side, d));
                foreach (float d in new[] { -14.5f, 14.5f })
                {
                    Tree(group, At(5.1f * side, d), "Bush");
                    if (random.Next(2) == 0) Prop("Bench", group, At(2.5f * side, d), yaw + (side > 0 ? 270f : 90f));
                }
            }
            foreach (float d in new[] { -26.8f, 0f, 26.8f })
            {
                int side = d == 0f ? 1 : -1;
                Prop("Lamp", group, At(2.6f * side, d), yaw + (side > 0 ? 90f : 270f), 0.12f, 7f);
                Vector3 head = At(0.6f * side, d);
                lamps.Add(new Vector3(head.x, 8.2f, head.z));
                Glow(group, lamps[^1]);
            }
        }

        // ------------------------------------------------------------ the river
        private static float RiverSouth => Node(0, CityMap.RiverRow).z + CityMap.JunctionHalf;
        private static float RiverNorth => Node(0, CityMap.RiverRow + 1).z - CityMap.JunctionHalf;

        private void River()
        {
            Transform group = Group("River");
            float middle = (RiverSouth + RiverNorth) / 2f, half = (RiverNorth - RiverSouth) / 2f;
            GameObject water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.DestroyImmediate(water.GetComponent<Collider>());
            water.name = "Water";
            water.layer = 4;
            water.transform.SetParent(group, false);
            water.transform.position = new Vector3(0f, WaterLevel, middle);
            water.transform.localScale = new Vector3(430f, 1f, half * 0.2f);
            water.GetComponent<MeshRenderer>().sharedMaterial = ArtPipeline.Material("Water");
            water.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var bed = new GameObject("RiverBed");
            bed.transform.SetParent(group, false);
            bed.transform.position = new Vector3(0f, WaterLevel - 1.6f, middle);
            bed.AddComponent<BoxCollider>().size = new Vector3(1600f, 1f, half * 2f + 4f);

            // embankments: the kit piece has the water at its own +Z
            foreach ((float z, float yaw) in new[] { (RiverSouth, 0f), (RiverNorth, 180f) })
            {
                for (int i = -1; i <= Blocks; i++) Quay(group, "Quay_60", new Vector3(BlockCenter(i, 0).x, 0f, z), yaw, 60f);
                for (int i = 0; i < Nodes; i++)
                    if (!map.HasRoad(i, CityMap.RiverRow, 0)) Quay(group, "Quay_20", new Vector3(Node(i, 0).x, 0f, z), yaw, 20f);
                foreach (int end in new[] { -1, 1 })   // beyond the city a plain wall is enough
                {
                    GameObject bank = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.DestroyImmediate(bank.GetComponent<Collider>());
                    bank.name = "Bank";
                    bank.transform.SetParent(group, false);
                    bank.transform.position = new Vector3(end * (590f + 780f), -2.05f, z + (yaw == 0f ? -0.4f : 0.4f));
                    bank.transform.localScale = new Vector3(1560f, 4.1f, 0.8f);
                    bank.GetComponent<MeshRenderer>().sharedMaterial = ArtPipeline.Material("Stone");
                    bank.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                }
            }

            for (int i = 0; i < Nodes; i++)
            {
                if (!map.HasRoad(i, CityMap.RiverRow, 0)) continue;
                bool arch = i is 4 or 7 or 11;
                GameObject bridge = Put(arch ? "Bridge_Arch" : "Bridge_Stone", group, new Vector3(Node(i, 0).x, 0f, middle), 0f);
                foreach (float side in new[] { -1f, 1f })
                {
                    var rail = bridge.AddComponent<BoxCollider>();
                    (rail.center, rail.size) = (new Vector3(side * 10.4f, 0.65f, 0f), new Vector3(0.6f, 1.3f, 60f));
                }
            }
        }

        private void Quay(Transform group, string piece, Vector3 at, float yaw, float length)
        {
            GameObject go = Put(piece, group, at, yaw);
            var rail = go.AddComponent<BoxCollider>();
            (rail.center, rail.size) = (new Vector3(0f, -1.4f, -0.35f), new Vector3(length, 5.2f, 0.7f));
        }

        // ------------------------------------------------------------ the mountains
        private void MountainLife()
        {
            Transform group = Group("MountainLife");
            Vector3 camp = mountains.Camp;
            Quaternion turn = Quaternion.LookRotation(mountains.CampForward);
            Vector3 On(Vector3 at)
            {
                mountains.Ground(at.x, at.z, out float y);
                return new Vector3(at.x, y, at.z);
            }
            // clear of the road that comes in from behind; everything opens towards the fire
            void Facing(string piece, Vector3 centre, float angle, float radius, Vector3 size)
            {
                Vector3 at = centre + Quaternion.Euler(0f, angle, 0f) * turn * Vector3.forward * radius;
                Vector3 look = centre - at;
                GameObject go = Prop(piece, group, On(at), Quaternion.LookRotation(new Vector3(look.x, 0f, look.z)).eulerAngles.y);
                if (size == Vector3.zero) return;
                var box = go.AddComponent<BoxCollider>();
                (box.center, box.size) = (Vector3.up * (size.y / 2f), size);
            }
            void Fire(Vector3 centre)
            {
                Prop("Campfire", group, On(centre), 0f, 0.7f, 0.5f);
                lamps.Add(On(centre) + Vector3.up * 5.5f);
                GlowAt(group, On(centre) + Vector3.up * 0.7f);
                for (int k = 0; k < 4; k++) Facing("LogSeat", centre, 45f + 90f * k, 2.5f, Vector3.zero);
            }
            Vector3 tent = new(2.5f, 1.8f, 3.4f), dome = new(2.9f, 1.4f, 2.6f), yurt = new(5.0f, 2.6f, 5.0f);
            Vector3 hearth = camp + turn * new Vector3(0f, 0f, 26f), second = camp + turn * new Vector3(27f, 0f, 2f);
            Fire(hearth);
            Fire(second);
            (string piece, float angle, float radius, Vector3 size)[] ring =
            {
                ("Tent_Orange", -75f, 8.5f, tent), ("Tent_Dome", -42f, 8.2f, dome), ("Tent_Green", -8f, 9.0f, tent),
                ("Tent_Orange", 26f, 8.6f, tent), ("Tent_Dome", 60f, 8.2f, dome), ("Tent_Green", 92f, 9.0f, tent),
            };
            foreach ((string piece, float angle, float radius, Vector3 size) in ring) Facing(piece, hearth, angle, radius, size);
            Facing("Yurt", second, 60f, 9.5f, yurt);
            Facing("Yurt", second, 118f, 10.0f, yurt);
            Facing("Tent_Dome", second, 165f, 8f, dome);
            Facing("Yurt", camp, 262f, 27f, yurt);
            Facing("Tent_Green", camp, 295f, 26f, tent);
            Facing("Tent_Orange", camp, 235f, 26f, tent);

            // the board where the road comes in, readable from the car
            float gate = map.SpurLength - 30f;
            Vector3 side = mountains.Right(gate, out Vector3 at0);
            map.SpurAt(gate, out Vector3 uphill);
            Prop("CampSign", group, On(at0 + side * 9.5f), Quaternion.LookRotation(-new Vector3(uphill.x, 0f, uphill.z)).eulerAngles.y, 0.25f, 2.5f);
            foreach (float d in new[] { 9f, -14f })
            {
                Vector3 pole = camp + turn * new Vector3(-19.5f, 0f, d);
                Prop("Lamp", group, On(pole), turn.eulerAngles.y + 270f, 0.12f, 7f);
                Vector3 head = On(pole) + turn * new Vector3(2f, 0f, 0f);
                lamps.Add(head + Vector3.up * 8.2f);
                GlowAt(group, head + Vector3.up * 8.34f);
            }

            // a halt half-way up
            Vector3 rest = mountains.Rest;
            Fire(rest);
            Facing("Tent_Orange", rest, 20f, 7.5f, tent);
            Facing("Tent_Dome", rest, 100f, 7.5f, dome);
            Facing("Tent_Green", rest, 330f, 7.8f, tent);

            foreach ((Vector3 at, Vector3 along, float s, float length) in mountains.Barriers())
            {
                // the kit piece has the road at its own +X once it is turned
                GameObject rail = Prop("Guardrail", group, at, Quaternion.LookRotation(s > 0f ? -along : along).eulerAngles.y);
                rail.transform.rotation = Quaternion.LookRotation(s > 0f ? -along : along);
                rail.transform.localScale = new Vector3(1f, 1f, length / 4f);
                var box = rail.AddComponent<BoxCollider>();
                (box.center, box.size) = (new Vector3(-0.05f, 0.45f, 0f), new Vector3(0.25f, 0.95f, 4.1f));
            }

            Rect land = MountainBuilder.Region;
            int pines = 0, rocks = 0;
            const int allPines = 900, allRocks = 170;
            Farm(group, On);
            for (int k = 0; k < 24000 && (pines < allPines || rocks < allRocks); k++)
            {
                float x = Mathf.Lerp(land.xMin + 12f, land.xMax - 20f, (float)random.NextDouble()), z = Mathf.Lerp(land.yMin + 15f, land.yMax - 15f, (float)random.NextDouble());
                if (!mountains.Ground(x, z, out float y)) continue;
                var p = new Vector3(x, y - 0.12f, z);
                map.NearestSpur(p, out float road);
                float near = Mathf.Min(Vector2.Distance(new Vector2(x, z), new Vector2(camp.x, camp.z)) - 26f, Vector2.Distance(new Vector2(x, z), new Vector2(rest.x, rest.z)) + 11f);
                float slope = mountains.Slope(x, z);
                if (road < 13f || near < 22f || MountainBuilder.Plain(x, z) > 0.45f) continue;
                if (rocks < allRocks && k % 9 == 0)
                {
                    if (slope > 0.5f) continue;
                    rocks++;
                    GameObject rock = Prop(random.Next(2) == 0 ? "Rock_A" : "Rock_B", group, p, random.Next(360), 0f, 0f, treeLayer);
                    float size = Mathf.Lerp(0.6f, 2.8f, Mathf.Pow((float)random.NextDouble(), 2f));
                    rock.transform.localScale = Vector3.one * size;
                    if (road < 45f) rock.AddComponent<SphereCollider>().radius = 0.8f;
                    continue;
                }
                if (pines >= allPines || slope > 0.75f || y > 150f || random.NextDouble() > 0.08f + MountainBuilder.Woods(x, z)) continue;
                pines++;
                GameObject tree = Prop(random.Next(3) == 0 ? "Tree_PineSmall" : "Tree_Pine", group, p, random.Next(360), road < 45f ? 0.25f : 0f, 5f, treeLayer);
                tree.transform.localScale = Vector3.one * Mathf.Lerp(0.75f, 1.35f, (float)random.NextDouble());
            }
            places.Add(new Place { kind = PlaceKind.Camp, point = new RoadPoint(CityMap.SpurI, CityMap.SpurJ, 1, map.SpurLength - 6f) });
            Debug.Log($"[TaxiEmpire] mountains: {pines} pines, {rocks} rocks");
        }

        /// <summary>The plain before the mountains: standing crops beside the road, hedgerows, hay and a farm.</summary>
        private void Farm(Transform group, Func<Vector3, Vector3> on)
        {
            // the farmyard, on the right of the road up
            Vector3 right = mountains.Right(map.NearestSpur(new Vector3(812f, 0f, 256f), out _), out Vector3 road);
            Vector3 yard = road + right * 52f;
            float yaw = Quaternion.LookRotation(-right).eulerAngles.y;
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            GameObject barn = Put("Barn", group, on(yard) - Vector3.up * 0.25f, yaw);
            var box = barn.AddComponent<BoxCollider>();
            (box.center, box.size) = (new Vector3(0f, 3.4f, 0f), new Vector3(10f, 6.8f, 14f));
            foreach (float x in new[] { -9.5f, -14f })
            {
                GameObject silo = Put("Silo", group, on(yard + turn * new Vector3(x, 0f, -3f)) - Vector3.up * 0.3f, 0f);
                var tower = silo.AddComponent<CapsuleCollider>();
                (tower.center, tower.radius, tower.height) = (Vector3.up * 4.5f, 1.95f, 9.4f);
            }
            for (int k = 0; k < 5; k++) Prop("HayBale", group, on(yard + turn * new Vector3(8.5f + k % 3 * 2.2f, 0f, 2f + k / 3 * 2f)), yaw + random.Next(-12, 12));
            foreach (float x in new[] { -18f, 15f }) Tree(group, on(yard + turn * new Vector3(x, 0f, 8f)), "Tree_Poplar");

            string[] pieces = { "Crop_Wheat", "Crop_Maize", "Crop_Sunflower" };
            int patches = 0, hedges = 0, bales = 0;
            const float step = 8f;
            for (float u = 0f; u < 760f; u += step)
            for (float v = -160f; v < 1120f; v += step)
            {
                Vector3 p = MountainBuilder.FromField(u, v);
                if (!mountains.Ground(p.x, p.z, out float y) || MountainBuilder.Plain(p.x, p.z) < 0.8f || p.x < 640f || p.z < 10f || p.z > 990f) continue;
                map.NearestSpur(p, out float away);
                if (away < 15f || Vector2.Distance(new Vector2(p.x, p.z), new Vector2(yard.x, yard.z)) < 27f) continue;
                MountainBuilder.Crop crop = MountainBuilder.Field(p.x, p.z, out float edge, out _);
                Vector3 at = new(p.x, y, p.z);
                if (edge < 4f)
                {
                    if (away < 260f && random.Next(5) == 0)
                    {
                        Tree(group, at, random.Next(3) switch { 0 => "Tree_Poplar", 1 => "Bush", _ => "Tree_A" });
                        hedges++;
                    }
                }
                else if (crop == MountainBuilder.Crop.Meadow)
                {
                    if (away > 240f || random.Next(22) != 0) continue;
                    Prop("HayBale", group, at, random.Next(360));
                    bales++;
                }
                else if ((int)crop < 3 && edge > 5.5f && away is > 19f and < 125f)
                {
                    mountains.Ground(p.x + 3f, p.z, out float east);
                    mountains.Ground(p.x, p.z + 3f, out float north);
                    Vector3 normal = new Vector3(y - east, 3f, y - north).normalized;
                    GameObject patch = Prop(pieces[(int)crop], group, at, 0f, 0f, 0f, treeLayer);
                    patch.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, MountainBuilder.FieldYaw + random.Next(2) * 180f, 0f);
                    patch.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                    patches++;
                }
            }
            Debug.Log($"[TaxiEmpire] fields: {patches} patches of crops, {hedges} trees between them, {bales} bales");
        }

        // ------------------------------------------------------------ horizon and borders
        private void Surroundings()
        {
            Transform group = Group("Surroundings");
            // the plain, split in two by the river
            const float plain = 2150f;
            foreach ((float from, float to) in new[] { (-plain, RiverSouth), (RiverNorth, plain) })
            {
                // under the country in the east it lies deeper, clear of the hollows beside the road
                const float seam = 604f;
                foreach ((float x0, float x1, float y) in new[] { (-plain, seam, -0.06f), (seam, plain, -2.5f) })
                {
                    GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                    ground.name = "Horizon";
                    ground.transform.SetParent(group, false);
                    ground.transform.position = new Vector3((x0 + x1) / 2f, y, (from + to) / 2f);
                    ground.transform.localScale = new Vector3((x1 - x0) * 0.1f, 1f, (to - from) * 0.1f);
                    ground.GetComponent<MeshRenderer>().sharedMaterial = ArtPipeline.Material("Horizon");
                    ground.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                }
            }

            float edge = Node(Nodes - 1, 0).x + 10f + BlockHalf * 2f;
            void Wall(float x0, float z0, float x1, float z1, float top)
            {
                var wall = new GameObject("Border") { layer = 2 };
                wall.transform.SetParent(group, false);
                wall.transform.position = new Vector3((x0 + x1) / 2f, top / 2f - 5f, (z0 + z1) / 2f);
                wall.AddComponent<BoxCollider>().size = new Vector3(Mathf.Max(1f, x1 - x0), top + 10f, Mathf.Max(1f, z1 - z0));
            }
            float border = edge - 22f;
            Rect hills = MountainBuilder.Region;
            Wall(-border, border, border, border, 24f);
            Wall(-border, -border, border, -border, 24f);
            Wall(-border, -border, -border, border, 24f);
            // the eastern side is open where the mountain road leaves
            float gate = Node(CityMap.SpurI, CityMap.SpurJ).z;
            Wall(border, -border, border, gate - 13f, 24f);
            Wall(border, gate + 13f, border, border, 24f);
            Wall(border, hills.yMin + 4f, hills.xMax - 5f, hills.yMin + 4f, 220f);
            Wall(border, hills.yMax - 4f, hills.xMax - 5f, hills.yMax - 4f, 220f);
            Wall(hills.xMax - 5f, hills.yMin + 4f, hills.xMax - 5f, hills.yMax - 4f, 260f);
            // a skyline beyond the last street, walls only
            string[] distant = { "Bld_Panel9", "Bld_Office", "Bld_Tower", "Bld_Panel9", "Bld_Modern" };
            for (int k = 0; k < 110; k++)
            {
                float a = k * 2.39996f, r = edge * 1.12f + (float)random.NextDouble() * 260f;
                var p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (r * 1.12f);
                if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) < edge + 22f) continue;
                if (p.z > RiverSouth - 25f && p.z < RiverNorth + 25f) continue;
                if (p.x > edge && p.z > hills.yMin - 40f && p.z < hills.yMax + 40f) continue;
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
            float world = drawn.width;
            var pixels = new Color32[size * size];
            Array.Fill(pixels, new Color32(24, 29, 38, 255));
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var at = new Vector2(drawn.x + (x + 0.5f) / size * world, drawn.y + (y + 0.5f) / size * world);
                if (MountainBuilder.Region.Contains(at)) pixels[y * size + x] = mountains.MapColour(at.x, at.y);
            }
            void Fill(Rect r, Color32 c)
            {
                int X(float v) => Mathf.Clamp(Mathf.RoundToInt((v - drawn.x) / world * size), 0, size);
                int Y(float v) => Mathf.Clamp(Mathf.RoundToInt((v - drawn.y) / world * size), 0, size);
                int x0 = X(r.xMin), x1 = X(r.xMax), y0 = Y(r.yMin), y1 = Y(r.yMax);
                for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++) pixels[y * size + x] = c;
            }
            float span = Step * (Nodes - 1) / 2f;
            Fill(new Rect(-span - 40f, -span - 40f, span * 2f + 80f, span * 2f + 80f), new Color32(38, 44, 56, 255));
            foreach ((Rect rect, Color32 color) in drawing) Fill(rect, color);
            Color32 street = new(128, 138, 154, 255), walk = new(62, 84, 76, 255);
            Fill(Rect.MinMaxRect(drawn.xMin, RiverSouth, drawn.xMax, RiverNorth), new Color32(34, 84, 124, 255));
            foreach (bool traffic in new[] { false, true })   // walking streets first, so that the roads run over them
                for (int k = 0; k < Nodes; k++)
                {
                    if (Lines.Contains(k) != traffic) continue;
                    float c = -span + k * Step, half = traffic ? 6f : 4f;
                    Color32 ink = traffic ? street : walk;
                    if (traffic) Fill(new Rect(c - half, -span - 6f, half * 2f, span * 2f + 12f), ink);
                    else
                    {
                        Fill(Rect.MinMaxRect(c - half, -span, c + half, RiverSouth), ink);
                        Fill(Rect.MinMaxRect(c - half, RiverNorth, c + half, span), ink);
                    }
                    Fill(new Rect(-span - 6f, c - half, span * 2f + 12f, half * 2f), ink);
                }
            for (float t = 0f; t < map.SpurLength; t += 1.5f)
            {
                Vector3 p = map.SpurAt(t, out _);
                Fill(new Rect(p.x - 5f, p.z - 5f, 10f, 10f), street);
            }
            Fill(new Rect(mountains.Camp.x - 13f, mountains.Camp.z - 13f, 26f, 26f), new Color32(214, 140, 60, 255));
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
