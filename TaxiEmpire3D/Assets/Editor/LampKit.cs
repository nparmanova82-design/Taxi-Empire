using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TaxiEmpire.EditorTools
{
    /// <summary>Round lenses, the glow around lit lamps and the light they throw on the road.</summary>
    internal static class LampKit
    {
        private const string MeshFolder = "Assets/Art/Generated";

        public readonly struct Lamp
        {
            public readonly Vector3 At, Out;
            public Lamp(Vector3 at, Vector3 outwards) => (At, Out) = (at, outwards);
            public Lamp Mirrored => new(new Vector3(-At.x, At.y, At.z), new Vector3(-Out.x, Out.y, Out.z));
        }

        /// <summary>One mesh with a glow per lamp, a submesh per group. The LightGlare shader spreads the four points of each.</summary>
        public static Mesh Glare(string name, params Lamp[][] groups)
        {
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var sets = new List<int[]>();
            foreach (Lamp[] group in groups)
            {
                var triangles = new List<int>();
                foreach (Lamp lamp in group)
                {
                    int s = points.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        points.Add(lamp.At);
                        normals.Add(lamp.Out);
                        uvs.Add(new Vector2(k & 1, k >> 1));
                    }
                    triangles.AddRange(new[] { s, s + 2, s + 1, s + 1, s + 2, s + 3 });
                }
                sets.Add(triangles.ToArray());
            }
            Mesh mesh = Store(name, points, normals, uvs, sets);
            Bounds b = mesh.bounds;
            b.Expand(3f);
            mesh.bounds = b;
            return mesh;
        }

        /// <summary>Domed round lenses sitting on the bodywork, a submesh per group.</summary>
        public static Mesh Lenses(string name, params (float radius, Lamp[] lamps)[] groups)
        {
            const int segments = 16, rings = 4;
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var sets = new List<int[]>();
            foreach ((float radius, Lamp[] lamps) in groups)
            {
                var triangles = new List<int>();
                foreach (Lamp lamp in lamps)
                {
                    int s = points.Count;
                    Quaternion turn = Quaternion.LookRotation(lamp.Out);
                    for (int r = 0; r <= rings; r++)
                        for (int k = 0; k < segments; k++)
                        {
                            float a = k * Mathf.PI * 2f / segments, tilt = r * Mathf.PI * 0.5f / rings;
                            var n = new Vector3(Mathf.Cos(a) * Mathf.Sin(tilt), Mathf.Sin(a) * Mathf.Sin(tilt), Mathf.Cos(tilt));
                            points.Add(lamp.At + turn * new Vector3(n.x * radius, n.y * radius, n.z * radius * 0.35f));
                            normals.Add(turn * n);
                            uvs.Add(new Vector2(n.x, n.y) * 0.5f + Vector2.one * 0.5f);
                        }
                    for (int r = 0; r < rings; r++)
                        for (int k = 0; k < segments; k++)
                        {
                            int a = s + r * segments + k, b = s + r * segments + (k + 1) % segments;
                            triangles.AddRange(new[] { a, a + segments, b, b, a + segments, b + segments });
                        }
                }
                sets.Add(triangles.ToArray());
            }
            return Store(name, points, normals, uvs, sets);
        }

        public static MeshRenderer Show(string name, Transform parent, Mesh mesh, params Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        /// <summary>The flat patch of light ahead of a car, <paramref name="size"/> metres wide and long.</summary>
        public static MeshRenderer Beam(Transform parent, Vector2 size, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = "Beam";
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        /// <summary>Extent of the right-hand (+X) lamp painted with one material, in the space of <paramref name="root"/>.</summary>
        public static Bounds LampArea(Transform root, MeshFilter body, int slot, float front, float lowest)
        {
            Matrix4x4 m = root.worldToLocalMatrix * body.transform.localToWorldMatrix;
            Vector3[] all = body.sharedMesh.vertices;
            Vector3[] points = body.sharedMesh.GetIndices(slot).Distinct().Select(i => m.MultiplyPoint3x4(all[i]))
                .Where(p => p.z * front > 0.5f && p.x > 0.2f).ToArray();
            Vector3[] upper = points.Where(p => p.y >= lowest).ToArray();
            if (upper.Length > 0) points = upper;
            if (points.Length == 0) throw new System.InvalidOperationException($"{root.name}: no lamp in slot {slot}");
            var area = new Bounds(points[0], Vector3.zero);
            foreach (Vector3 p in points) area.Encapsulate(p);
            return area;
        }

        /// <summary>
        /// The outer end of the lamps on one side, copied a few millimetres above the glass: that is the part that blinks.
        /// Each lamp is a material slot, the end of the car (front = 1, back = -1) and how far out (|x|) the patch begins.
        /// </summary>
        public static Mesh Patch(string name, Transform root, MeshFilter body, float side, params (int slot, float front, float from)[] lamps)
        {
            Matrix4x4 m = root.worldToLocalMatrix * body.transform.localToWorldMatrix;
            Vector3[] all = body.sharedMesh.vertices.Select(v => m.MultiplyPoint3x4(v)).ToArray();
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            foreach ((int slot, float front, float from) in lamps)
            {
                int[] t = body.sharedMesh.GetIndices(slot);
                for (int k = 0; k < t.Length; k += 3)
                {
                    var shape = new List<Vector3>();
                    Vector3[] corner = { all[t[k]], all[t[k + 1]], all[t[k + 2]] };
                    if ((corner[0].z + corner[1].z + corner[2].z) * front < 1.5f) continue;
                    for (int q = 0; q < 3; q++)   // keep what lies further out than the line
                    {
                        Vector3 a = corner[q], b = corner[(q + 1) % 3];
                        float da = a.x * side - from, db = b.x * side - from;
                        if (da >= 0f) shape.Add(a);
                        if (da * db < 0f) shape.Add(Vector3.Lerp(a, b, da / (da - db)));
                    }
                    if (shape.Count < 3) continue;
                    Vector3 n = Vector3.Cross(corner[1] - corner[0], corner[2] - corner[0]).normalized;
                    int s = points.Count;
                    foreach (Vector3 p in shape)
                    {
                        points.Add(p + n * 0.006f);
                        normals.Add(n);
                        uvs.Add(Vector2.zero);
                    }
                    for (int q = 1; q + 1 < shape.Count; q++) triangles.AddRange(new[] { s, s + q, s + q + 1 });
                }
            }
            if (triangles.Count == 0) throw new System.InvalidOperationException($"{name}: the lamps have no outer end");
            return Store(name, points, normals, uvs, new List<int[]> { triangles.ToArray() });
        }

        /// <summary>The part of a lamp between two distances from the middle and two heights, on both sides of the car, just above its glass.</summary>
        public static Mesh Window(string name, Transform root, MeshFilter body, int slot, float front, Rect area)
        {
            Matrix4x4 m = root.worldToLocalMatrix * body.transform.localToWorldMatrix;
            Vector3[] all = body.sharedMesh.vertices.Select(v => m.MultiplyPoint3x4(v)).ToArray();
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            int[] t = body.sharedMesh.GetIndices(slot);
            foreach (float side in new[] { -1f, 1f })
                for (int k = 0; k < t.Length; k += 3)
                {
                    var shape = new List<Vector3> { all[t[k]], all[t[k + 1]], all[t[k + 2]] };
                    Vector3 n = Vector3.Cross(shape[1] - shape[0], shape[2] - shape[0]).normalized;
                    if ((shape[0].z + shape[1].z + shape[2].z) * front < 1.5f || n.z * front < 0.15f) continue;
                    shape = Cut(shape, p => p.x * side - area.xMin);
                    shape = Cut(shape, p => area.xMax - p.x * side);
                    shape = Cut(shape, p => p.y - area.yMin);
                    shape = Cut(shape, p => area.yMax - p.y);
                    if (shape.Count < 3) continue;
                    int s = points.Count;
                    foreach (Vector3 p in shape)
                    {
                        points.Add(p + n * 0.007f);
                        normals.Add(n);
                        uvs.Add(Vector2.zero);
                    }
                    for (int q = 1; q + 1 < shape.Count; q++) triangles.AddRange(new[] { s, s + q, s + q + 1 });
                }
            return triangles.Count == 0 ? null : Store(name, points, normals, uvs, new List<int[]> { triangles.ToArray() });
        }

        private static List<Vector3> Cut(List<Vector3> shape, System.Func<Vector3, float> inside)
        {
            var kept = new List<Vector3>();
            for (int k = 0; k < shape.Count; k++)
            {
                Vector3 a = shape[k], b = shape[(k + 1) % shape.Count];
                float da = inside(a), db = inside(b);
                if (da >= 0f) kept.Add(a);
                if (da * db < 0f) kept.Add(Vector3.Lerp(a, b, da / (da - db)));
            }
            return kept;
        }

        /// <summary>The spot on the bodywork seen at (x, y) from straight ahead (front = 1) or behind (-1).</summary>
        public static Lamp OnBody(Transform root, MeshFilter body, float x, float y, float front)
        {
            Matrix4x4 m = root.worldToLocalMatrix * body.transform.localToWorldMatrix;
            Vector3[] p = body.sharedMesh.vertices.Select(v => m.MultiplyPoint3x4(v)).ToArray();
            int[] t = body.sharedMesh.triangles;
            float best = float.MinValue;
            Vector3 normal = Vector3.forward * front;
            for (int k = 0; k < t.Length; k += 3)
            {
                Vector3 a = p[t[k]], u = p[t[k + 1]] - a, v = p[t[k + 2]] - a;
                float det = u.x * v.y - u.y * v.x;
                if (Mathf.Abs(det) < 1e-9f) continue;
                float px = x - a.x, py = y - a.y, s = (px * v.y - py * v.x) / det, w = (u.x * py - u.y * px) / det;
                if (s < 0f || w < 0f || s + w > 1f) continue;
                float z = a.z + u.z * s + v.z * w;
                if (z * front <= best) continue;
                best = z * front;
                normal = Vector3.Cross(u, v).normalized;
                if (normal.z * front < 0f) normal = -normal;
            }
            if (best < 0f) throw new System.InvalidOperationException($"{root.name}: nothing at {x:F2}, {y:F2}");
            // lamps look mostly along the road, whatever the slope of the wing around them
            return new Lamp(new Vector3(x, y, best * front), (normal + Vector3.forward * (front * 1.5f)).normalized);
        }

        /// <summary>Two number plates; a place is x, y, z and the way it looks in Blender axes, as in real_cars.json. Shows the given cell of the atlas.</summary>
        public static Mesh Plates(string name, float[] front, float[] rear, int cell)
        {
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            Vector2 corner = new(cell % 2 * 0.5f, 1f - cell / 2 * 0.125f);
            foreach (float[] p in new[] { front, rear })
            {
                Vector3 at = new(-p[0], p[2], -p[1]), look = new Vector3(-p[3], p[5], -p[4]).normalized;
                Vector3 right = Vector3.Cross(look, Vector3.up).normalized, up = Vector3.Cross(right, look);   // as the reader sees it
                int s = points.Count;
                foreach ((float x, float y) in new[] { (0f, 0f), (1f, 0f), (1f, 1f), (0f, 1f) })
                {
                    points.Add(at + look * 0.004f + right * ((x - 0.5f) * 0.515f) + up * ((y - 0.5f) * 0.111f));
                    normals.Add(look);
                    uvs.Add(corner + new Vector2(x * 0.5f, (y - 1f) * 110f / 1024f));
                }
                triangles.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
            }
            return Store(name, points, normals, uvs, new List<int[]> { triangles.ToArray() });
        }

        /// <summary>A copy of an imported mesh the game may change later.</summary>
        public static Mesh Own(string name, Mesh source) => Store(name, source.vertices.ToList(), source.normals.ToList(), source.uv.ToList(),
            Enumerable.Range(0, source.subMeshCount).Select(k => source.GetTriangles(k)).ToList());

        private static Mesh Store(string name, List<Vector3> points, List<Vector3> normals, List<Vector2> uvs, List<int[]> sets)
        {
            string path = $"{MeshFolder}/{name}.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh();
            mesh.Clear();
            mesh.name = name;
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = sets.Count;
            for (int k = 0; k < sets.Count; k++) mesh.SetTriangles(sets[k], k);
            mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
