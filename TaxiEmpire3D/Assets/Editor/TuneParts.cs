using System;
using System.Collections.Generic;
using System.Linq;
using TaxiEmpire.Vehicles;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TaxiEmpire.EditorTools
{
    /// <summary>Spoilers, body kits, exhaust tips and neon tubes made to measure: every part follows the bodywork of its own car.</summary>
    internal static class TuneParts
    {
        /// <summary>Feels the bodywork along straight lines.</summary>
        private sealed class Probe
        {
            private readonly Vector3[] p;
            private readonly int[] t;

            public Probe(Transform root, params MeshFilter[] shells)
            {
                var points = new List<Vector3>();
                var triangles = new List<int>();
                foreach (MeshFilter shell in shells)
                {
                    if (shell == null) continue;
                    int from = points.Count;
                    Matrix4x4 m = root.worldToLocalMatrix * shell.transform.localToWorldMatrix;
                    points.AddRange(shell.sharedMesh.vertices.Select(v => m.MultiplyPoint3x4(v)));
                    triangles.AddRange(shell.sharedMesh.triangles.Select(i => i + from));
                }
                (p, t) = (points.ToArray(), triangles.ToArray());
            }

            /// <summary>The outermost point along <paramref name="axis"/> (0 x, 1 y, 2 z) at the two other coordinates, taken in the order x, y, z.</summary>
            private float? Outermost(int axis, float sign, float u, float v)
            {
                int a = axis == 0 ? 1 : 0, b = axis == 2 ? 1 : 2;
                float best = float.MinValue;
                for (int k = 0; k < t.Length; k += 3)
                {
                    Vector3 o = p[t[k]], q = p[t[k + 1]], r = p[t[k + 2]];
                    float ou = o[a], qu = q[a], ru = r[a];
                    if ((u < ou && u < qu && u < ru) || (u > ou && u > qu && u > ru)) continue;
                    float e1 = qu - ou, e2 = q[b] - o[b], f1 = ru - ou, f2 = r[b] - o[b], det = e1 * f2 - e2 * f1;
                    if (Mathf.Abs(det) < 1e-9f) continue;
                    float pu = u - ou, pv = v - o[b], s = (pu * f2 - pv * f1) / det, w = (e1 * pv - e2 * pu) / det;
                    if (s < -1e-4f || w < -1e-4f || s + w > 1.0002f) continue;
                    best = Mathf.Max(best, (o[axis] + (q[axis] - o[axis]) * s + (r[axis] - o[axis]) * w) * sign);
                }
                return best > float.MinValue ? best * sign : (float?)null;
            }

            public float? Top(float x, float z) => Outermost(1, 1f, x, z);
            public float? End(float x, float y, float sign) => Outermost(2, sign, x, y);
            public float? Side(float y, float z) => Outermost(0, 1f, y, z);
        }

        /// <summary>A mesh put together from sweeps: smooth along the sweep, sharp across it.</summary>
        private sealed class Shape
        {
            private readonly List<Vector3> points = new();
            private readonly List<int>[] sets;

            public Shape(int materials) => sets = Enumerable.Range(0, materials).Select(_ => new List<int>()).ToArray();

            public void Sweep(IReadOnlyList<Vector3[]> rings, int set, bool caps = true)
            {
                int n = rings[0].Length;
                Vector3 inside = Vector3.zero;
                foreach (Vector3 v in rings[0].Concat(rings[1])) inside += v / (2 * n);
                Vector3 a = rings[0][0], b = rings[0][1], c = rings[1][0];
                // the first face tells which way round the whole sweep has to be wound
                bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - inside) < 0f;
                void Face(int i, int j, int k) => sets[set].AddRange(flip ? new[] { i, k, j } : new[] { i, j, k });
                for (int e = 0; e < n; e++)
                {
                    int s = points.Count;
                    foreach (Vector3[] ring in rings)
                    {
                        points.Add(ring[e]);
                        points.Add(ring[(e + 1) % n]);
                    }
                    for (int k = 0; k < rings.Count - 1; k++)
                    {
                        int q = s + k * 2;
                        Face(q, q + 1, q + 2);
                        Face(q + 1, q + 3, q + 2);
                    }
                }
                if (!caps) return;
                foreach (int end in new[] { 0, rings.Count - 1 })
                {
                    int s = points.Count;
                    points.AddRange(rings[end]);
                    for (int k = 1; k < n - 1; k++)
                        if (end == 0) Face(s, s + k + 1, s + k);
                        else Face(s, s + k, s + k + 1);
                }
            }

            public void Box(Vector3 at, Vector3 size, int set, Quaternion? turn = null)
            {
                Quaternion q = turn ?? Quaternion.identity;
                Vector3[] Ring(float x) => new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }.Select(c => at + q * new Vector3(x * size.x, c.Item1 * size.y, c.Item2 * size.z) * 0.5f).ToArray();
                Sweep(new[] { Ring(-1f), Ring(1f) }, set);
            }

            /// <summary>An open pipe along Z with a dark inside.</summary>
            public void Pipe(Vector3 mouth, float radius, float length, int metal, int dark)
            {
                Vector3[] Ring(float r, float z) => Enumerable.Range(0, 18).Select(k => mouth + new Vector3(Mathf.Cos(k * Mathf.PI / 9f) * r, Mathf.Sin(k * Mathf.PI / 9f) * r, z)).ToArray();
                Sweep(new[] { Ring(radius, length), Ring(radius, 0.004f), Ring(radius * 0.97f, 0f), Ring(radius * 0.86f, 0.003f) }, metal, false);
                Sweep(new[] { Ring(radius * 0.86f, length * 0.5f), Ring(radius * 0.86f, 0.012f) }, dark);
            }

            public GameObject Build(string name, string file, Transform parent, params Material[] materials)
            {
                string path = $"Assets/Art/Generated/{file}.asset";
                Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool isNew = mesh == null;
                if (isNew) mesh = new Mesh();
                mesh.Clear();
                mesh.name = file;
                mesh.SetVertices(points);
                mesh.SetUVs(0, points.Select(v => new Vector2(v.x + v.y, v.z + v.y)).ToList());
                mesh.subMeshCount = sets.Length;
                for (int k = 0; k < sets.Length; k++) mesh.SetTriangles(sets[k], k);
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                if (isNew) AssetDatabase.CreateAsset(mesh, path);
                else EditorUtility.SetDirty(mesh);
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = materials;
                go.SetActive(false);
                return go;
            }
        }

        public static void Build(CarSkin skin, Transform root, string id)
        {
            MeshFilter Shell(string name) => root.Find(name)?.GetComponent<MeshFilter>();
            var probe = new Probe(root, Shell("Body"), Shell("Cabin"));
            Material paint = ArtPipeline.Paint(id), trim = ArtPipeline.Material("CarTrim"), chrome = ArtPipeline.Material("CarChrome");
            string file = "Tune_" + id + "_";
            Spoilers(skin, root, probe, file, paint, trim, id);
            Kits(skin, root, probe, file, paint, trim);
            Exhausts(skin, root, probe, file, chrome, trim);
            Neon(skin, root, probe, file);
        }

        // ------------------------------------------------------------ spoilers
        private static void Spoilers(CarSkin skin, Transform root, Probe probe, string file, Material paint, Material trim, string id)
        {
            // the first level place from the back: a boot lid, or the end of the roof on hatchbacks and SUVs
            float z0 = float.NaN, y0 = 0f;
            for (float z = -skin.tail + 0.02f; z < -skin.tail + 1.0f; z += 0.02f)
            {
                float? here = probe.Top(0f, z), next = probe.Top(0f, z + 0.10f);
                if (here == null || next == null || here < skin.belt - 0.12f || Mathf.Abs(next.Value - here.Value) > 0.035f) continue;
                (z0, y0) = (z, here.Value);
                break;
            }
            if (float.IsNaN(z0)) throw new InvalidOperationException(id + ": nowhere to put a spoiler");
            bool onRoof = y0 > skin.roof - 0.30f;
            float half = 0f;
            for (float x = 0f; x < skin.halfWidth * 0.86f; x += 0.03f)
            {
                float? y = probe.Top(x, z0 + 0.05f);
                if (y == null || y < y0 - (onRoof ? 0.07f : 0.05f)) break;
                half = x;
            }
            float At(float x, float z) => probe.Top(Mathf.Clamp(Mathf.Abs(x), 0f, half), z) ?? y0;
            Debug.Log($"[TaxiEmpire] {id}: spoiler on the {(onRoof ? "roof" : "boot")} at y {y0:F2}, z {z0:F2}, {half * 2f:F2} m wide");
            const int cuts = 16;
            IEnumerable<float> Across(float width) => Enumerable.Range(0, cuts + 1).Select(k => (k * 2f / cuts - 1f) * width);

            var lip = new Shape(1);
            lip.Sweep(Across(half * 0.96f).Select(x =>
            {
                float end = 1f - Mathf.Pow(Mathf.Abs(x) / half, 4f), y = At(x, z0 + 0.02f), far = At(x, z0 + 0.13f);
                return onRoof
                    ? new[] { new Vector3(x, far + 0.004f, z0 + 0.13f), new Vector3(x, y + 0.012f, z0), new Vector3(x, y - 0.004f, z0 - 0.05f - 0.07f * end), new Vector3(x, y - 0.024f, z0 - 0.05f - 0.07f * end), new Vector3(x, y - 0.03f, z0 + 0.02f) }
                    : new[] { new Vector3(x, far + 0.003f, z0 + 0.13f), new Vector3(x, y + 0.012f + 0.038f * end, z0 + 0.01f), new Vector3(x, y + 0.010f + 0.030f * end, z0 - 0.012f), new Vector3(x, y - 0.02f, z0 + 0.012f) };
            }).ToArray(), 0);
            lip.Build("Tune_Spoiler_1", file + "Spoiler_1", root, paint);

            // a wing's section, from its nose over the top to the tail and back
            Vector3[] Foil(float x, float y, float z, float chord, float tilt)
            {
                Quaternion q = Quaternion.Euler(tilt, 0f, 0f);
                return new[] { (0.50f, 0f), (0.42f, 0.055f), (0.18f, 0.085f), (-0.15f, 0.07f), (-0.5f, 0.012f), (-0.5f, -0.004f), (-0.1f, -0.03f), (0.3f, -0.05f), (0.45f, -0.035f) }
                    .Select(c => new Vector3(x, y, z) + q * new Vector3(0f, c.Item2 * chord, c.Item1 * chord)).ToArray();
            }

            var sport = new Shape(1);
            float wing = half * 0.98f;
            sport.Sweep(Across(wing).Select(x =>
            {
                float t = Mathf.Abs(x) / wing, up = 1f - Mathf.Pow(t, 7f);
                return onRoof ? Foil(x, At(x, z0 + 0.03f) + 0.030f + 0.012f * up, z0 - 0.06f, 0.27f, 3f) : Foil(x, At(x, z0 + 0.09f) + 0.012f + 0.115f * up, z0 + 0.08f, 0.20f, 9f);
            }).ToArray(), 0);
            sport.Build("Tune_Spoiler_2", file + "Spoiler_2", root, paint);

            var gt = new Shape(2);
            float span = Mathf.Min(half * 1.04f, skin.halfWidth * 0.9f), rise = onRoof ? 0.15f : 0.27f, back = onRoof ? 0.02f : 0.10f;
            gt.Sweep(new[] { -span, 0f, span }.Select(x => Foil(x, y0 + rise, z0 + back, 0.27f, 11f)).ToArray(), 0);
            foreach (float s in new[] { -1f, 1f })
            {
                gt.Box(new Vector3(s * (span + 0.006f), y0 + rise - 0.01f, z0 + back), new Vector3(0.012f, 0.15f, 0.31f), 1);
                float x = s * half * 0.5f, foot = At(x, z0 + back + 0.02f) - 0.012f;
                gt.Box(new Vector3(x, (foot + y0 + rise) / 2f, z0 + back + 0.01f), new Vector3(0.016f, y0 + rise - foot, 0.11f), 0, Quaternion.Euler(-6f, 0f, 0f));
                gt.Box(new Vector3(x, foot + 0.012f, z0 + back + 0.02f), new Vector3(0.06f, 0.014f, 0.15f), 0);
            }
            gt.Build("Tune_Spoiler_3", file + "Spoiler_3", root, trim, paint);
        }

        // ------------------------------------------------------------ body kits
        /// <summary>The lowest height at which the bumper still is where the car ends.</summary>
        private static float Bottom(CarSkin skin, Probe probe, float sign)
        {
            float end = sign > 0f ? skin.nose : skin.tail;
            for (float y = Mathf.Max(0.08f, skin.clear - 0.08f); y < skin.clear + 0.4f; y += 0.01f)
                if (probe.End(skin.halfWidth * 0.3f, y, sign) is { } z && z * sign > end - 0.30f) return y;
            return skin.clear + 0.05f;
        }

        private static float Bumper(CarSkin skin, Probe probe, float x, float low, float sign)
        {
            float best = 0f;
            foreach (float up in new[] { 0.015f, 0.05f, 0.09f })
                if (probe.End(Mathf.Abs(x), low + up, sign) is { } z) best = Mathf.Max(best, z * sign);
            return best;
        }

        private static void Kits(CarSkin skin, Transform root, Probe probe, string file, Material paint, Material trim)
        {
            float front = Bottom(skin, probe, 1f), rear = Bottom(skin, probe, -1f);
            float zf = Mathf.Max(skin.wheels[0].localPosition.z, skin.wheels[1].localPosition.z), zr = skin.wheels[2].localPosition.z;
            float gap = skin.wheelRadius + 0.075f;
            // outlines of the two bumpers, without the corners that already turn into the wheel arches
            List<(float x, float z)> Outline(float low, float sign, float axle)
            {
                var line = new List<(float x, float z)>();
                for (int k = -14; k <= 14; k++)
                {
                    float x = k / 14f * skin.halfWidth * 0.93f, z = Bumper(skin, probe, x, low, sign);
                    if (z > axle * sign + gap + 0.03f) line.Add((x, z * sign));
                }
                return line;
            }
            List<(float x, float z)> nose = Outline(front, 1f, zf), tail = Outline(rear, -1f, zr);
            // the sill's side line between the wheels
            float sill = skin.clear;
            for (float y = Mathf.Max(0.08f, skin.clear - 0.05f); y < skin.clear + 0.3f; y += 0.01f)
                if (probe.Side(y, 0f) is { } x && x > skin.halfWidth * 0.80f)
                {
                    sill = y;
                    break;
                }
            (float z, float x)[] side = Enumerable.Range(0, 13).Select(k => Mathf.Lerp(zr + gap, zf - gap, k / 12f))
                .Select(z => (z, new[] { 0.02f, 0.06f }.Max(up => probe.Side(sill + up, z) ?? skin.halfWidth * 0.85f))).ToArray();

            foreach (int kit in new[] { 1, 2 })
            {
                var s = new Shape(2);
                float reach = kit == 1 ? 0.035f : 0.085f, deep = kit == 1 ? 0.045f : 0.03f, thick = kit == 1 ? 0.06f : 0.022f;
                foreach ((List<(float x, float z)> line, float low, float sign) in new[] { (nose, front, 1f), (tail, rear, -1f) })
                {
                    if (line.Count < 3) continue;
                    float throwOut = sign > 0f ? reach : reach * 0.6f;
                    s.Sweep(line.Select(o =>
                    {
                        float fade = 1f - 0.5f * Mathf.Pow(Mathf.Abs(o.x) / (skin.halfWidth * 0.93f), 6f);
                        float lip = o.z + sign * throwOut * fade, back = o.z - sign * 0.14f, y = low - deep;
                        return new[] { new Vector3(o.x, y, lip), new Vector3(o.x, y + thick, lip), new Vector3(o.x, y + thick + 0.03f, o.z - sign * 0.012f), new Vector3(o.x, y + thick + 0.02f, back), new Vector3(o.x, y, back) };
                    }).ToArray(), 0);
                }
                foreach (float hand in new[] { -1f, 1f })
                    s.Sweep(side.Select((o, k) =>
                    {
                        // the ends taper into the arches
                        float end = Mathf.SmoothStep(0.35f, 1f, Mathf.Min(k, 12 - k) / 2f), x = hand * o.x, wide = hand * (kit == 1 ? 0.035f : 0.07f) * end, y = sill - deep;
                        return new[] { new Vector3(x + wide, y, o.z), new Vector3(x + wide, y + thick, o.z), new Vector3(x - hand * 0.006f, y + thick + 0.05f, o.z), new Vector3(x - hand * 0.12f, y + thick, o.z), new Vector3(x - hand * 0.12f, y, o.z) };
                    }).ToArray(), 0);
                if (kit == 2)
                {
                    // diffuser fins, winglets on the front corners and a red pinstripe on the splitter
                    foreach (float x in new[] { -0.42f, -0.2f, 0f, 0.2f, 0.42f })
                    {
                        float z = -Bumper(skin, probe, x * skin.halfWidth, rear, -1f);
                        s.Box(new Vector3(x * skin.halfWidth, rear - 0.045f, z + 0.03f), new Vector3(0.012f, 0.085f, 0.24f), 0);
                    }
                    if (nose.Count > 3)
                        foreach (int k in new[] { 1, nose.Count - 2 })
                        {
                            (float x, float z) = nose[k];
                            s.Box(new Vector3(x * 1.0f, front + 0.10f, Bumper(skin, probe, x, front + 0.08f, 1f) - 0.03f), new Vector3(0.11f, 0.012f, 0.15f), 0,
                                Quaternion.Euler(-14f, Mathf.Sign(x) * 24f, 0f));
                        }
                    s.Sweep(nose.Select(o =>
                    {
                        float fade = 1f - 0.5f * Mathf.Pow(Mathf.Abs(o.x) / (skin.halfWidth * 0.93f), 6f), z = o.z + reach * fade, y = front - deep;
                        return new[] { new Vector3(o.x, y + 0.006f, z + 0.003f), new Vector3(o.x, y + 0.016f, z + 0.003f), new Vector3(o.x, y + 0.016f, z - 0.01f), new Vector3(o.x, y + 0.006f, z - 0.01f) };
                    }).ToArray(), 1);
                }
                s.Build("Tune_BodyKit_" + kit, file + "BodyKit_" + kit, root, kit == 1 ? paint : trim, ArtPipeline.Material("ShopRed"));
            }
        }

        // ------------------------------------------------------------ exhaust tips
        private static void Exhausts(CarSkin skin, Transform root, Probe probe, string file, Material chrome, Material trim)
        {
            float low = Bottom(skin, probe, -1f), y = low - 0.012f;
            for (int kind = 1; kind <= 3; kind++)
            {
                var s = new Shape(2);
                (float x, float r)[] tips = kind switch
                {
                    1 => new[] { (-0.56f, 0.048f) },
                    2 => new[] { (-0.58f, 0.044f), (0.58f, 0.044f) },
                    _ => new[] { (-0.64f, 0.038f), (-0.53f, 0.038f), (0.53f, 0.038f), (0.64f, 0.038f) },
                };
                foreach ((float x, float r) in tips)
                {
                    float z = -Bumper(skin, probe, x * skin.halfWidth, low, -1f);
                    s.Pipe(new Vector3(x * skin.halfWidth, y, z - 0.055f), r, 0.30f, 0, 1);
                }
                s.Build("Tune_Exhaust_" + kind, file + "Exhaust_" + kind, root, chrome, trim);
            }
        }

        // ------------------------------------------------------------ neon
        private static void Neon(CarSkin skin, Transform root, Probe probe, string file)
        {
            float y = skin.clear - 0.015f, x = skin.halfWidth * 0.80f, gap = skin.wheelRadius + 0.12f;
            float front = skin.wheels[0].localPosition.z - gap, rear = skin.wheels[2].localPosition.z + gap;
            var s = new Shape(1);
            Vector3[] Ring(Vector3 at, Vector3 u) => Enumerable.Range(0, 6).Select(k => at + (u * Mathf.Cos(k * Mathf.PI / 3f) + Vector3.up * Mathf.Sin(k * Mathf.PI / 3f)) * 0.011f).ToArray();
            foreach (float side in new[] { -x, x })
                s.Sweep(new[] { Ring(new Vector3(side, y, rear), Vector3.right), Ring(new Vector3(side, y, front), Vector3.right) }, 0);
            foreach (float z in new[] { skin.nose - 0.32f, -skin.tail + 0.32f })
                s.Sweep(new[] { Ring(new Vector3(-x * 0.75f, y, z), Vector3.forward), Ring(new Vector3(x * 0.75f, y, z), Vector3.forward) }, 0);
            GameObject neon = s.Build("Tune_Neon", file + "Neon", root, ArtPipeline.Material("NeonTube"));
            neon.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            GameObject pool = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(pool.GetComponent<Collider>());
            pool.name = "Pool";
            pool.transform.SetParent(neon.transform, false);
            pool.transform.SetLocalPositionAndRotation(new Vector3(0f, 0.05f, (skin.nose - skin.tail) / 2f), Quaternion.Euler(90f, 0f, 0f));
            pool.transform.localScale = new Vector3(skin.halfWidth * 2f + 2.6f, skin.nose + skin.tail + 2.4f, 1f);
            var r = pool.GetComponent<MeshRenderer>();
            r.sharedMaterial = ArtPipeline.Material("NeonPool");
            (r.shadowCastingMode, r.receiveShadows) = (ShadowCastingMode.Off, false);
        }
    }
}
