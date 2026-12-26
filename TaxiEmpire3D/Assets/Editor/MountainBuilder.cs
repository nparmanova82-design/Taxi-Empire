using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TaxiEmpire.City;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TaxiEmpire.EditorTools
{
    /// <summary>
    /// The country east of the city: first a plain with fields, then the mountains; a height field, the winding road with its
    /// viaduct over a gorge, and the ground's picture.
    /// The road is laid first; the slopes are shaped to it.
    /// </summary>
    internal sealed class MountainBuilder
    {
        private const float X0 = 592f, X1 = 1936f, Z0 = -40f, Z1 = 1040f, Cell = 6f;
        private const int Nx = 224, Nz = 180, Chunk = 32;
        private const float Top = 88f, Foot = 5f, PadRadius = 40f, RestRadius = 13f;
        private const string Folder = "Assets/Art/Generated";

        public static readonly Rect Region = Rect.MinMaxRect(X0, Z0, X1, Z1);

        private readonly Transform group;
        private readonly CityMap map;
        private readonly float[,] height = new float[Nx + 1, Nz + 1];
        private float viaductFrom, viaductTo;

        /// <summary>The flat ground at the end of the road, and a smaller one half-way up.</summary>
        public Vector3 Camp { get; private set; }
        public Vector3 Rest { get; private set; }
        public Vector3 CampForward { get; private set; }

        public MountainBuilder(Transform parent, CityMap city) => (group, map) = (parent, city);

        public void Build()
        {
            LayRoad();
            Shape();
            Terrain();
            Road();
            Viaduct();
        }

        // ------------------------------------------------------------ the road's line
        private static readonly Vector2[] Bends =
        {
            new(520, 200), new(600, 200), new(690, 204), new(775, 228), new(850, 290), new(915, 372), new(1000, 424), new(1095, 428),
            new(1175, 388), new(1228, 312), new(1288, 244), new(1370, 212), new(1452, 240), new(1508, 310), new(1520, 400), new(1482, 484),
            new(1420, 546), new(1398, 626), new(1442, 706), new(1530, 734), new(1612, 702), new(1664, 622), new(1698, 534), new(1712, 470),
        };

        /// <summary>The middle of the viaduct, roughly.</summary>
        public static readonly Vector3 Gorge = new(1372f, 0f, 212f);

        private void LayRoad()
        {
            var line = new List<Vector3>();
            for (int k = 0; k + 1 < Bends.Length; k++)
            {
                Vector2 a = Bends[Mathf.Max(0, k - 1)], b = Bends[k], c = Bends[k + 1], d = Bends[Mathf.Min(Bends.Length - 1, k + 2)];
                int steps = Mathf.Max(2, Mathf.RoundToInt(Vector2.Distance(b, c) / 4f));
                for (int s = 0; s < steps; s++)
                {
                    float t = s / (float)steps;
                    Vector2 p = 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
                    line.Add(new Vector3(p.x, 0f, p.y));
                }
            }
            line.Add(new Vector3(Bends[^1].x, 0f, Bends[^1].y));
            // straight out of the city first: the junction's arm lies exactly along X
            for (int k = 0; k < line.Count && line[k].x < 604f; k++) line[k] = new Vector3(line[k].x, 0f, 200f);

            var along = new float[line.Count];
            for (int k = 1; k < line.Count; k++) along[k] = along[k - 1] + Vector3.Distance(line[k - 1], line[k]);
            // almost level through the fields, then the climb
            float total = along[^1], from = along[line.FindIndex(p => p.x > 1050f)], to = total - 48f;
            var raw = new float[line.Count];
            for (int k = 0; k < line.Count; k++)
            {
                float s = Mathf.Clamp01((along[k] - from) / (to - from));
                raw[k] = Foot * Smooth(88f, from, along[k]) + (Top - Foot) * Mathf.Lerp(s, s * s * (3f - 2f * s), 0.45f);
            }
            for (int k = 0; k < line.Count; k++)
            {
                float sum = 0f, n = 0f;
                for (int q = -5; q <= 5; q++)
                    if (k + q >= 0 && k + q < line.Count) (sum, n) = (sum + raw[k + q], n + 1f);
                bool end = along[k] < 60f || along[k] > total - 22f;
                line[k] += Vector3.up * (end ? raw[k] : sum / n);
            }
            map.spur = line.ToArray();
            float gorge = map.NearestSpur(Gorge, out _);
            (viaductFrom, viaductTo) = (gorge - 48f, gorge + 48f);
            Camp = map.SpurAt(map.SpurLength, out Vector3 forward);
            CampForward = forward;
            Vector3 half = map.SpurAt(map.NearestSpur(new Vector3(1402f, 0f, 634f), out _), out Vector3 ahead);
            Rest = half - Vector3.Cross(Vector3.up, ahead).normalized * 27f;   // on the outer side of the bend
            Rest = new Vector3(Rest.x, half.y, Rest.z);
            Debug.Log($"[TaxiEmpire] mountain road {map.SpurLength:F0} m, camp at {Camp}, rest at {Rest}");
        }

        // ------------------------------------------------------------ the slopes
        private static readonly (float x, float z, float h, float r)[] Peaks =
        {
            (1810, 290, 215, 125), (1838, 590, 235, 135), (1770, 860, 200, 135), (1570, 905, 175, 115), (1340, 890, 140, 115),
            (1345, 405, 92, 72), (1565, 60, 180, 110), (1350, 45, 125, 90), (1140, 110, 80, 95), (1165, 640, 96, 95), (1120, 880, 80, 110),
            (1560, 590, 46, 45), (1700, 90, 170, 100), (1245, 520, 40, 55),
        };

        /// <summary>1 on the farm land beside the city, 0 where the mountains begin.</summary>
        public static float Plain(float x, float z) => 1f - Smooth(985f, 1150f, x + Noise(x, z, 150f) * 45f);

        /// <summary>A long slope of its own for the land between the peaks: it rises to the east.</summary>
        private static float Rise(float x) => Smooth(1080f, 1800f, x) * 58f;

        // ------------------------------------------------------------ the fields
        public enum Crop { Wheat, Maize, Sunflower, Ploughed, Young, Meadow }

        private const float ParcelX = 104f, ParcelZ = 72f;
        private static readonly Quaternion FieldTurn = Quaternion.Euler(0f, 11f, 0f);
        public static float FieldYaw => 11f;

        /// <summary>World position of a point given in the fields' own axes.</summary>
        public static Vector3 FromField(float u, float v) => new Vector3(X0, 0f, Z0) + FieldTurn * new Vector3(u, 0f, v);

        /// <summary>Which field a place belongs to and how far it is from that field's edge, metres.</summary>
        public static Crop Field(float x, float z, out float edge, out float across)
        {
            Vector3 p = Quaternion.Inverse(FieldTurn) * new Vector3(x - X0, 0f, z - Z0);
            int row = Mathf.FloorToInt(p.z / ParcelZ);
            float u = p.x + (row & 1) * 43f + 1040f, v = p.z - row * ParcelZ;
            int column = Mathf.FloorToInt(u / ParcelX);
            u -= column * ParcelX;
            edge = Mathf.Min(Mathf.Min(u, ParcelX - u), Mathf.Min(v, ParcelZ - v));
            across = v;
            return (Crop)(((column * 7 + row * 11 + column * row * 3) % 6 + 6) % 6);
        }

        private static float Smooth(float a, float b, float v)
        {
            float t = Mathf.Clamp01((v - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        private static float Noise(float x, float z, float size) => Mathf.PerlinNoise(x / size + 113.7f, z / size + 71.3f) * 2f - 1f;

        private static float Ridge(float x, float z)
        {
            float a = 1f - Mathf.Abs(Noise(x, z, 78f)), b = 1f - Mathf.Abs(Noise(x + 300f, z, 34f)), c = 1f - Mathf.Abs(Noise(x, z + 500f, 15f));
            return a * a * 0.62f + b * b * 0.27f + c * 0.11f;
        }

        private void Shape()
        {
            float length = map.SpurLength;
            var samples = new List<Vector3>();
            for (float t = 40f; t <= length; t += 8f) samples.Add(map.SpurAt(t, out _));
            Vector3 gorge = map.SpurAt((viaductFrom + viaductTo) / 2f, out Vector3 across);
            across = Vector3.ProjectOnPlane(across, Vector3.up).normalized;
            Vector3 downstream = Vector3.Cross(Vector3.up, across);

            System.Threading.Tasks.Parallel.For(0, Nx + 1, i =>
            {
            for (int j = 0; j <= Nz; j++)
            {
                float x = X0 + i * Cell, z = Z0 + j * Cell;
                var p = new Vector3(x, 0f, z);
                float sum = 0f, weight = 0f;
                foreach (Vector3 s in samples)
                {
                    float q = (s.x - x) * (s.x - x) + (s.z - z) * (s.z - z) + 60f, w = 1f / (q * Mathf.Sqrt(q));
                    (sum, weight) = (sum + s.y * w, weight + w);
                }
                float t = map.NearestSpur(p, out float away), road = map.SpurAt(t, out _).y;
                float peaks = 0f;
                foreach ((float px, float pz, float ph, float pr) in Peaks)
                    peaks += ph * Mathf.Exp(-((x - px) * (x - px) + (z - pz) * (z - pz)) / (pr * pr));
                float plain = Plain(x, z);
                float level = Mathf.Lerp(Mathf.Max(sum / weight, Rise(x)), Foot + Noise(x, z, 170f) * 3.5f, plain * Smooth(14f, 90f, away));
                peaks *= 1f - plain;
                float natural = level + peaks * (0.55f + 0.75f * Ridge(x, z)) * Smooth(20f, 100f, away)
                              + (Noise(x, z, 46f) * 3.5f + Noise(x, z, 17f) * 1.2f) * Smooth(12f, 55f, away) * Mathf.Lerp(1f, 0.12f, plain);

                Vector3 g = p - gorge;
                float side = Mathf.Abs(Vector3.Dot(g, across)), down = Mathf.Abs(Vector3.Dot(g, downstream));
                natural -= 27f * (1f - Smooth(9f, 45f, side + Noise(x, z, 30f) * 5f)) * (1f - Smooth(80f, 135f, down));

                float edge = Smooth(X0 + 3f, X0 + 70f, x) * Smooth(X1 - 4f, X1 - 60f, x) * Smooth(Z0 + 3f, Z0 + 75f, z) * Smooth(Z1 - 3f, Z1 - 70f, z);
                natural = natural * edge - 0.25f * (1f - edge);

                // embankments and cuttings along the road; under the viaduct the gorge stays open
                float open = Smooth(viaductFrom - 4f, viaductFrom + 8f, t) * Smooth(viaductTo + 4f, viaductTo - 8f, t);
                float h = Mathf.Lerp(road - 0.55f, natural, Mathf.Max(Smooth(10.5f, 42f, away), open));
                if (away < 15f) h = Mathf.Min(h, road - 0.55f);

                h = Pad(h, p, Camp, PadRadius, 68f);
                h = Pad(h, p, Rest, RestRadius, 30f);
                if (away < 10.4f && Flat(p, Camp) > PadRadius) h = Mathf.Min(h, road - 0.55f);
                height[i, j] = h;
            }
            });
        }

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static float Pad(float h, Vector3 p, Vector3 centre, float radius, float blend) =>
            Mathf.Lerp(centre.y - 0.08f, h, Smooth(radius, blend, Flat(p, centre)));

        /// <summary>Height of the ground; false outside the mountains.</summary>
        public bool Ground(float x, float z, out float y)
        {
            float u = (x - X0) / Cell, v = (z - Z0) / Cell;
            int i = Mathf.FloorToInt(u), j = Mathf.FloorToInt(v);
            y = 0f;
            if (i < 0 || j < 0 || i >= Nx || j >= Nz) return false;
            (u, v) = (u - i, v - j);
            // the same two triangles as the mesh
            y = u + v <= 1f
                ? height[i, j] + (height[i + 1, j] - height[i, j]) * u + (height[i, j + 1] - height[i, j]) * v
                : height[i + 1, j + 1] + (height[i, j + 1] - height[i + 1, j + 1]) * (1f - u) + (height[i + 1, j] - height[i + 1, j + 1]) * (1f - v);
            return true;
        }

        private Vector3 Normal(int i, int j)
        {
            float H(int a, int b) => height[Mathf.Clamp(a, 0, Nx), Mathf.Clamp(b, 0, Nz)];
            return new Vector3(H(i - 1, j) - H(i + 1, j), 2f * Cell, H(i, j - 1) - H(i, j + 1)).normalized;
        }

        public float Slope(float x, float z)
        {
            Vector3 n = Normal(Mathf.RoundToInt((x - X0) / Cell), Mathf.RoundToInt((z - Z0) / Cell));
            return Mathf.Sqrt(1f - n.y * n.y) / n.y;
        }

        private void Terrain()
        {
            Material ground = Paint();
            for (int a = 0; a < Nx; a += Chunk)
            for (int b = 0; b < Nz; b += Chunk)
            {
                int w = Mathf.Min(Chunk, Nx - a), d = Mathf.Min(Chunk, Nz - b);
                var points = new List<Vector3>();
                var normals = new List<Vector3>();
                var uvs = new List<Vector2>();
                var triangles = new List<int>();
                for (int j = 0; j <= d; j++)
                for (int i = 0; i <= w; i++)
                {
                    points.Add(new Vector3(X0 + (a + i) * Cell, height[a + i, b + j], Z0 + (b + j) * Cell));
                    normals.Add(Normal(a + i, b + j));
                    uvs.Add(new Vector2((a + i) / (float)Nx, (b + j) / (float)Nz));
                    if (i == w || j == d) continue;
                    int k = j * (w + 1) + i;
                    triangles.AddRange(new[] { k, k + w + 1, k + 1, k + 1, k + w + 1, k + w + 2 });
                }
                Piece($"Mountain_{a / Chunk}_{b / Chunk}", points, normals, uvs, triangles, ground, true, true);
            }
        }

        private GameObject Piece(string name, List<Vector3> points, List<Vector3> normals, List<Vector2> uvs, List<int> triangles, Material material, bool solid, bool shadows)
        {
            string path = $"{Folder}/{name}.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh();
            mesh.Clear();
            mesh.name = name;
            mesh.indexFormat = points.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(points);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            if (normals != null) mesh.SetNormals(normals);
            else mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);

            var go = new GameObject(name);
            go.transform.SetParent(group, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            if (solid) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        // ------------------------------------------------------------ the ground's picture
        private Color Ink(float x, float z)
        {
            Ground(Mathf.Clamp(x, X0, X1 - 0.01f), Mathf.Clamp(z, Z0, Z1 - 0.01f), out float y);
            float slope = Slope(x, z), n = Noise(x, z, 21f) * 0.5f + Noise(x, z, 7f) * 0.3f + Noise(x, z, 2.6f) * 0.2f;
            Color grass = Color.Lerp(new Color(0.27f, 0.33f, 0.16f), new Color(0.43f, 0.42f, 0.24f), Mathf.Clamp01(0.45f + n * 0.9f + y / 150f));
            Color forest = new(0.19f, 0.25f, 0.13f), rock = Color.Lerp(new Color(0.36f, 0.34f, 0.31f), new Color(0.52f, 0.49f, 0.45f), Mathf.Clamp01(0.5f + n));
            var snow = new Color(0.90f, 0.92f, 0.96f);
            Color c = Color.Lerp(grass, forest, Woods(x, z) * 0.6f);
            float plain = Plain(x, z);
            if (plain > 0.4f)
            {
                Crop crop = Field(x, z, out float edge, out float across);
                Color soil = new(0.33f, 0.25f, 0.17f);
                float furrow = 0.5f + 0.5f * Mathf.Sin(across * Mathf.PI * 2f / 3.2f);
                Color field = crop switch
                {
                    Crop.Wheat => Color.Lerp(new Color(0.60f, 0.48f, 0.22f), new Color(0.70f, 0.57f, 0.28f), furrow * 0.6f + n * 0.4f),
                    Crop.Maize => Color.Lerp(soil, new Color(0.19f, 0.29f, 0.10f), 0.45f + furrow * 0.45f),
                    Crop.Sunflower => Color.Lerp(soil, new Color(0.38f, 0.40f, 0.12f), 0.40f + furrow * 0.45f),
                    Crop.Ploughed => Color.Lerp(soil * 0.80f, soil * 1.20f, furrow),
                    Crop.Young => Color.Lerp(soil, new Color(0.30f, 0.45f, 0.16f), 0.35f + furrow * 0.55f),
                    _ => Color.Lerp(grass, new Color(0.36f, 0.45f, 0.18f), 0.6f),
                };
                field *= 1f + n * 0.14f;
                Vector3 off = map.SpurAt(map.NearestSpur(new Vector3(x, 0f, z), out float away), out _);
                float inside = Smooth(2.2f, 4.5f, edge + n * 1.5f) * Smooth(14f, 18f, away) * Smooth(0.55f, 0.75f, plain) * Smooth(X0 + 25f, X0 + 45f, x)
                               * Smooth(Z0 + 25f, Z0 + 45f, z) * Smooth(Z1 - 25f, Z1 - 45f, z);
                c = Color.Lerp(c, field, inside);
            }
            c = Color.Lerp(c, rock, Smooth(0.55f, 0.95f, slope + n * 0.25f + Smooth(115f, 185f, y) * 0.5f));
            c = Color.Lerp(c, snow, Smooth(158f, 178f, y + n * 20f) * (1f - Smooth(1.0f, 1.7f, slope)));
            foreach ((Vector3 at, float r) in new[] { (Camp, 31f), (Rest, 11f) })   // trodden ground
                c = Color.Lerp(c, new Color(0.47f, 0.40f, 0.29f), (1f - Smooth(r * 0.55f, r, Flat(new Vector3(x, 0f, z), at) + n * 6f)) * 0.75f);
            return c;
        }

        /// <summary>How thick the forest is, 0..1.</summary>
        public static float Woods(float x, float z) => Smooth(-0.15f, 0.35f, Noise(x + 40f, z - 90f, 88f));

        private Material Paint()
        {
            const int size = 2048;
            string path = $"{Folder}/MountainGround.png";
            var pixels = new Color[size * size];
            System.Threading.Tasks.Parallel.For(0, size, b =>
            {
            for (int a = 0; a < size; a++)
                pixels[b * size + a] = Ink(X0 + (a + 0.5f) / size * (X1 - X0), Z0 + (b + 0.5f) / size * (Z1 - Z0));
            });
            Write(path, size, pixels, TextureWrapMode.Clamp, true);

            // a fine grain, multiplied over the picture so that the ground is not a blur beside the car
            string grain = $"{Folder}/GroundGrain.png";
            const int small = 256;
            var random = new System.Random(4);
            var field = new float[small * small];
            for (int octave = 0; octave < 4; octave++)
            {
                int cells = 16 << octave;
                var dots = Enumerable.Range(0, cells * cells).Select(_ => (float)random.NextDouble() - 0.5f).ToArray();
                for (int k = 0; k < field.Length; k++)
                {
                    float u = k % small * cells / (float)small, v = k / small * cells / (float)small;
                    int i = (int)u, j = (int)v;
                    float D(int p, int q) => dots[q % cells * cells + p % cells];
                    field[k] += Mathf.Lerp(Mathf.Lerp(D(i, j), D(i + 1, j), u - i), Mathf.Lerp(D(i, j + 1), D(i + 1, j + 1), u - i), v - j) * 0.24f;
                }
            }
            Write(grain, small, field.Select(f => new Color(0.5f + f, 0.5f + f, 0.5f + f)).ToArray(), TextureWrapMode.Repeat, false);

            Material m = ArtPipeline.Fresh("MountainGround", "Universal Render Pipeline/Lit");
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", 0f);
            m.SetTexture("_DetailAlbedoMap", AssetDatabase.LoadAssetAtPath<Texture2D>(grain));
            m.SetTextureScale("_DetailAlbedoMap", new Vector2((X1 - X0) / 7f, (Z1 - Z0) / 7f));
            m.EnableKeyword("_DETAIL_MULX2");
            return m;
        }

        private static void Write(string path, int size, Color[] pixels, TextureWrapMode wrap, bool colour)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
            texture.SetPixels(pixels);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.maxTextureSize = size;
            importer.wrapMode = wrap;
            importer.sRGBTexture = colour;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 6;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.SaveAndReimport();
        }

        // ------------------------------------------------------------ the roadway
        /// <summary>A strip along the road between two distances; the profile is (metres to the right, height above the road).</summary>
        private void Strip(string name, float from, float to, float every, (float x, float y)[] profile, Material material, bool solid, bool shadows = false)
        {
            var points = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            int rows = Mathf.Max(1, Mathf.RoundToInt((to - from) / every)), n = profile.Length;
            float u = 0f;
            for (int k = 0; k <= rows; k++)
            {
                float t = Mathf.Lerp(from, to, k / (float)rows);
                Vector3 right = Right(t, out Vector3 at);
                u = 0f;
                for (int q = 0; q < n; q++)
                {
                    if (q > 0) u += Vector2.Distance(new Vector2(profile[q - 1].x, profile[q - 1].y), new Vector2(profile[q].x, profile[q].y));
                    points.Add(at + right * profile[q].x + Vector3.up * profile[q].y);
                    uvs.Add(new Vector2(profile[0].x + u, t));
                    if (k == rows || q + 1 == n) continue;
                    int s = k * n + q;
                    triangles.AddRange(new[] { s, s + n, s + 1, s + 1, s + n, s + n + 1 });
                }
            }
            Piece(name, points, null, uvs, triangles, material, solid, shadows);
        }

        /// <summary>To the right of the uphill direction, averaged over a few metres so that strips do not kink.</summary>
        public Vector3 Right(float t, out Vector3 at)
        {
            at = map.SpurAt(t, out _);
            Vector3 d = map.SpurAt(Mathf.Min(map.SpurLength, t + 3f), out _) - map.SpurAt(Mathf.Max(0f, t - 3f), out _);
            d.y = 0f;
            return Vector3.Cross(Vector3.up, d).normalized;
        }

        private void Road()
        {
            float end = map.SpurLength;
            Strip("MountainRoad", 10f, end, 4f, new[] { (-6.2f, 0f), (0f, 0f), (6.2f, 0f) }, ArtPipeline.Material("Asphalt"), true);
            Material gravel = ArtPipeline.Material("Rock"), paint = ArtPipeline.Material("RoadMark");
            foreach ((string name, float from, float to) in new[] { ("A", 10f, viaductFrom), ("B", viaductTo, end) })
            {
                Strip("VergeL_" + name, from, to, 4f, new[] { (-11f, -0.95f), (-7.6f, -0.05f), (-6.2f, 0f) }, gravel, true);
                Strip("VergeR_" + name, from, to, 4f, new[] { (6.2f, 0f), (7.6f, -0.05f), (11f, -0.95f) }, gravel, true);
            }
            foreach (float x in new[] { -5.75f, -0.17f, 0.07f, 5.65f })
                Strip($"RoadLine_{x:F2}", 12f, end - 17f, 4f, new[] { (x, 0.012f), (x + 0.10f, 0.012f) }, paint, false);

            // a round place to turn at the camp
            var points = new List<Vector3> { Camp + Vector3.up * 0.005f };
            var uvs = new List<Vector2> { Vector2.zero };
            var triangles = new List<int>();
            const int n = 40;
            foreach ((float r, float y) in new[] { (16.5f, 0.005f), (18.5f, -0.35f) })
                for (int k = 0; k < n; k++)
                {
                    float a = k * Mathf.PI * 2f / n;
                    points.Add(Camp + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                    uvs.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
            for (int k = 0; k < n; k++)
            {
                int a = 1 + k, b = 1 + (k + 1) % n;
                triangles.AddRange(new[] { 0, b, a, a, b, a + n, b, b + n, a + n });
            }
            Piece("CampTurn", points, null, uvs, triangles, gravel, true, false);
        }

        // ------------------------------------------------------------ the viaduct
        private void Viaduct()
        {
            Strip("ViaductDeck", viaductFrom - 6f, viaductTo + 6f, 4f, new[]
            {
                (6.2f, 0f), (7.9f, 0.02f), (7.9f, -1.0f), (5.4f, -1.9f), (-5.4f, -1.9f), (-7.9f, -1.0f), (-7.9f, 0.02f), (-6.2f, 0f),
            }, ArtPipeline.Material("Concrete"), true, true);

            var points = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            void Column(Vector3 at, Quaternion turn, float top, float bottom, Vector2 head, Vector2 foot)
            {
                Vector3 C(Vector2 half, int k, float y) => at + turn * new Vector3(k is 0 or 3 ? -half.x : half.x, 0f, k < 2 ? -half.y : half.y) + Vector3.up * (y - at.y);
                for (int k = 0; k < 4; k++)
                {
                    int q = (k + 1) % 4, s = points.Count;
                    points.AddRange(new[] { C(foot, k, bottom), C(foot, q, bottom), C(head, k, top), C(head, q, top) });
                    float w = Vector3.Distance(C(head, k, top), C(head, q, top));
                    uvs.AddRange(new[] { new Vector2(0f, bottom), new Vector2(w, bottom), new Vector2(0f, top), new Vector2(w, top) });
                    triangles.AddRange(new[] { s, s + 2, s + 1, s + 1, s + 2, s + 3 });
                }
            }
            for (int k = 0; k <= 4; k++)
            {
                float t = Mathf.Lerp(viaductFrom + 6f, viaductTo - 6f, k / 4f);
                Vector3 right = Right(t, out Vector3 at);
                Ground(at.x, at.z, out float floor);
                float top = at.y - 1.7f;
                if (top - floor < 0.5f) continue;
                Quaternion turn = Quaternion.LookRotation(Vector3.Cross(right, Vector3.up), Vector3.up);
                float spread = (top - floor) * 0.02f;
                foreach (float side in new[] { -3.6f, 3.6f })
                    Column(at + right * side, turn, top, floor - 3f, new Vector2(0.9f, 0.8f), new Vector2(1.1f + spread, 1.0f + spread));
                Column(at, turn, top, top - 1.2f, new Vector2(5.2f, 1.0f), new Vector2(4.9f, 0.9f));
            }
            Piece("ViaductPiers", points, null, uvs, triangles, ArtPipeline.Material("Concrete"), true, true);
        }

        /// <summary>Places along both edges where the ground falls away: position, uphill direction, side.</summary>
        public IEnumerable<(Vector3 at, Vector3 along, float side, float length)> Barriers()
        {
            const float every = 4f;
            for (float t = 92f; t < map.SpurLength - 24f; t += every)
            {
                Vector3 right = Right(t, out Vector3 at), next = map.SpurAt(t + every / 2f, out _), last = map.SpurAt(t - every / 2f, out _);
                Vector3 nr = Right(t + every / 2f, out _), lr = Right(t - every / 2f, out _);
                bool bridge = t > viaductFrom - 6f && t < viaductTo + 6f;
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 far = at + right * (side * 22f);
                    if (!bridge && (!Ground(far.x, far.z, out float y) || y > at.y - 1.6f)) continue;
                    if (Flat(at + right * (side * 16f), Rest) < RestRadius + 6f) continue;
                    Vector3 a = last + lr * (side * 7.15f), b = next + nr * (side * 7.15f);
                    yield return ((a + b) / 2f, (b - a).normalized, side, Vector3.Distance(a, b));
                }
            }
        }

        /// <summary>The mountains as the navigator shows them: darker below, lighter above, the slopes shaded.</summary>
        public Color32 MapColour(float x, float z)
        {
            if (!Ground(x, z, out float y)) return new Color32(24, 29, 38, 255);
            Vector3 n = Normal(Mathf.RoundToInt((x - X0) / Cell), Mathf.RoundToInt((z - Z0) / Cell));
            float shade = Mathf.Clamp(0.62f + Vector3.Dot(n, new Vector3(-0.5f, 0.55f, 0.5f)) * 0.7f, 0.3f, 1.4f);
            Color low = new(0.13f, 0.22f, 0.17f), high = new(0.30f, 0.33f, 0.32f), snow = new(0.62f, 0.66f, 0.72f);
            Color c = y < 150f ? Color.Lerp(low, high, y / 150f) : Color.Lerp(high, snow, (y - 150f) / 40f);
            if (Plain(x, z) > 0.6f)
            {
                Crop crop = Field(x, z, out float rim, out _);
                Color tint = crop switch
                {
                    Crop.Wheat => new Color(0.36f, 0.31f, 0.15f), Crop.Sunflower => new Color(0.38f, 0.34f, 0.08f), Crop.Maize => new Color(0.13f, 0.25f, 0.10f),
                    Crop.Ploughed => new Color(0.23f, 0.17f, 0.12f), Crop.Young => new Color(0.19f, 0.32f, 0.13f), _ => low * 1.2f,
                };
                if (rim > 3f) c = tint;
            }
            float edge = Smooth(X0, X0 + 40f, x) * Smooth(X1, X1 - 40f, x) * Smooth(Z0, Z0 + 40f, z) * Smooth(Z1, Z1 - 40f, z);
            return Color.Lerp(new Color32(24, 29, 38, 255), c * shade, edge);
        }
    }
}
