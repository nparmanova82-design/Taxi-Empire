using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TaxiEmpire.Vehicles
{
    /// <summary>
    /// The metal and the glass of one car, and what a crash does to them: dents, broken panes, doors torn off.
    /// Works on copies of the meshes, in the car's own space (metres, +Z forward); <see cref="Restore"/> makes the car whole again.
    /// Where the doors are is read from the side windows, so any model will do.
    /// </summary>
    public sealed class Bodywork
    {
        public sealed class Pane
        {
            /// <summary>-1 left, 1 right, 0 windscreen or rear window.</summary>
            public int Side;
            public Bounds Bounds;
            public Vector3 Normal;
            public float Area;
            public bool Broken;
            internal Sheet Sheet;
            internal List<int> Triangles;
        }

        private sealed class Door
        {
            public int Side;
            public float Front, Rear, Bottom, Top;
            public bool Gone;
        }

        /// <summary>One mesh with panes of glass in it.</summary>
        internal sealed class Sheet
        {
            public MeshFilter Filter;
            public Mesh Factory, Own;
            public int Slot;
            public bool Alone;   // nothing but this pane: it is simply not drawn when it is gone
        }

        private struct Corner
        {
            public Vector3 At, Straight, Normal;
            public Vector4 Tangent;
            public Vector2 Uv;

            public static Corner Between(in Corner a, in Corner b, float t) => new()
            {
                At = Vector3.Lerp(a.At, b.At, t), Straight = Vector3.Lerp(a.Straight, b.Straight, t), Normal = Vector3.Lerp(a.Normal, b.Normal, t).normalized,
                Tangent = Vector4.Lerp(a.Tangent, b.Tangent, t), Uv = Vector2.Lerp(a.Uv, b.Uv, t),
            };
        }

        private readonly Transform car;
        private readonly MeshFilter shell;
        private readonly Mesh factory;
        private readonly Matrix4x4 toCar, toShell;
        private readonly int trimSlot;
        private readonly bool hollow;
        private readonly List<Corner> corners = new();
        private readonly List<int>[] faces;
        private readonly List<Pane> panes = new();
        private readonly List<Door> doors = new();
        private Mesh own;

        /// <summary>How deep a dent may get and how wide it is, metres.</summary>
        public float Deepest = 0.15f, Reach = 0.55f;
        /// <summary>The deepest dent so far.</summary>
        public float Depth { get; private set; }
        public int DoorsLost { get; private set; }
        public int PanesBroken { get; private set; }
        public IReadOnlyList<Pane> Panes => panes;
        public int Doors => doors.Count;

        /// <param name="glass">Every mesh with glass in it and the slot of the glass.</param>
        /// <param name="trim">Slot of the dark plastic: the inner side of torn metal.</param>
        /// <param name="lined">False if nothing hides the inner side of the body.</param>
        public Bodywork(Transform car, MeshFilter shell, IEnumerable<(MeshFilter filter, int slot)> glass, int trim, bool lined, float clear, float belt, float frontArch, float rearArch)
        {
            (this.car, this.shell, factory, trimSlot, hollow) = (car, shell, shell.sharedMesh, trim, !lined);
            toCar = car.worldToLocalMatrix * shell.transform.localToWorldMatrix;
            toShell = toCar.inverse;
            Vector3[] v = factory.vertices, n = factory.normals;
            Vector4[] g = factory.tangents;
            Vector2[] uv = factory.uv;
            for (int k = 0; k < v.Length; k++)
            {
                Vector3 at = toCar.MultiplyPoint3x4(v[k]);
                corners.Add(new Corner { At = at, Straight = at, Normal = toCar.MultiplyVector(n[k]).normalized, Tangent = g.Length > 0 ? g[k] : new Vector4(1f, 0f, 0f, 1f), Uv = uv.Length > 0 ? uv[k] : Vector2.zero });
            }
            faces = new List<int>[factory.subMeshCount];
            for (int s = 0; s < faces.Length; s++) faces[s] = new List<int>(factory.GetTriangles(s));
            foreach ((MeshFilter filter, int slot) in glass) FindPanes(filter, slot, belt);
            FindDoors(clear + 0.07f, belt, frontArch, rearArch);
        }

        // ------------------------------------------------------------ glass
        private void FindPanes(MeshFilter filter, int slot, float belt)
        {
            Mesh mesh = filter.sharedMesh;
            var sheet = new Sheet { Filter = filter, Factory = mesh, Slot = slot, Alone = mesh.subMeshCount == 1 };
            Matrix4x4 m = car.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            int before = panes.Count;
            foreach (List<int> island in Islands(mesh, slot))
            {
                Pane pane = Measure(mesh, m, island);
                pane.Sheet = sheet;
                // splinters, sunroofs and glass inside the doors
                if (pane.Area < 0.03f || pane.Normal.y > 0.93f || pane.Bounds.max.y < belt + 0.05f) continue;
                panes.Add(pane);
            }
            if (panes.Count - before != 1) sheet.Alone = false;
        }

        internal static Pane Measure(Mesh mesh, Matrix4x4 m, List<int> triangles)
        {
            Vector3[] v = mesh.vertices;
            var pane = new Pane { Triangles = triangles };
            Vector3 sum = Vector3.zero;
            bool first = true;
            for (int k = 0; k < triangles.Count; k += 3)
            {
                Vector3 a = m.MultiplyPoint3x4(v[triangles[k]]), b = m.MultiplyPoint3x4(v[triangles[k + 1]]), c = m.MultiplyPoint3x4(v[triangles[k + 2]]);
                Vector3 n = Vector3.Cross(b - a, c - a) * 0.5f;
                if (n.y < 0f) n = -n;   // panes have two sides; every one of them leans outwards and up
                sum += n;
                pane.Area += n.magnitude;
                foreach (Vector3 p in new[] { a, b, c })
                {
                    if (first) pane.Bounds = new Bounds(p, Vector3.zero);
                    else pane.Bounds.Encapsulate(p);
                    first = false;
                }
            }
            Vector3 centre = pane.Bounds.center;
            pane.Side = Mathf.Abs(centre.x) < 0.25f ? 0 : centre.x < 0f ? -1 : 1;
            pane.Normal = sum.normalized;
            return pane;
        }

        /// <summary>Triangles that hang together, corners in one place counting as one.</summary>
        internal static List<List<int>> Islands(Mesh mesh, int slot)
        {
            Vector3[] v = mesh.vertices;
            int[] t = mesh.GetTriangles(slot);
            var place = new Dictionary<Vector3Int, int>();
            var parent = new int[v.Length];
            for (int k = 0; k < parent.Length; k++) parent[k] = k;
            int Root(int a)
            {
                while (parent[a] != a) a = parent[a] = parent[parent[a]];
                return a;
            }
            float grid = 4500f / Mathf.Max(0.001f, mesh.bounds.size.magnitude);   // about a millimetre, whatever units the mesh is in
            foreach (int k in t)
            {
                Vector3Int key = Vector3Int.RoundToInt(v[k] * grid);
                if (place.TryGetValue(key, out int same)) parent[Root(k)] = Root(same);
                else place[key] = k;
            }
            for (int k = 0; k < t.Length; k += 3)
            {
                parent[Root(t[k + 1])] = Root(t[k]);
                parent[Root(t[k + 2])] = Root(t[k]);
            }
            var found = new Dictionary<int, List<int>>();
            for (int k = 0; k < t.Length; k += 3)
            {
                int root = Root(t[k]);
                if (!found.TryGetValue(root, out List<int> list)) found[root] = list = new List<int>();
                list.Add(t[k]);
                list.Add(t[k + 1]);
                list.Add(t[k + 2]);
            }
            return new List<List<int>>(found.Values);
        }

        private void Break(Pane pane, Vector3 push)
        {
            if (pane.Broken) return;
            pane.Broken = true;
            PanesBroken++;
            Sheet sheet = pane.Sheet;
            if (sheet.Alone) sheet.Filter.GetComponent<Renderer>().enabled = false;
            else
            {
                if (sheet.Own == null)
                {
                    sheet.Own = Object.Instantiate(sheet.Factory);
                    sheet.Filter.sharedMesh = sheet.Own;
                }
                var gone = new HashSet<(int, int, int)>();
                for (int k = 0; k < pane.Triangles.Count; k += 3) gone.Add((pane.Triangles[k], pane.Triangles[k + 1], pane.Triangles[k + 2]));
                int[] now = sheet.Own.GetTriangles(sheet.Slot);
                var left = new List<int>(now.Length);
                for (int k = 0; k < now.Length; k += 3)
                    if (!gone.Contains((now[k], now[k + 1], now[k + 2])))
                    {
                        left.Add(now[k]);
                        left.Add(now[k + 1]);
                        left.Add(now[k + 2]);
                    }
                sheet.Own.SetTriangles(left, sheet.Slot, false);
            }
            if (GlassShards.Instance != null) GlassShards.Instance.Burst(car, pane.Bounds, pane.Normal, push, pane.Area);
        }

        // ------------------------------------------------------------ metal
        private void FindDoors(float bottom, float belt, float frontArch, float rearArch)
        {
            foreach (int side in new[] { -1, 1 })
            {
                var windows = panes.FindAll(p => p.Side == side && p.Bounds.size.z > 0.4f);
                windows.Sort((a, b) => b.Bounds.max.z.CompareTo(a.Bounds.max.z));
                if (windows.Count == 0) continue;
                float front = Mathf.Min(windows[0].Bounds.max.z + 0.14f, frontArch), last = Mathf.Max(windows[^1].Bounds.min.z, rearArch), middle;
                // some models have one pane over both doors
                if (windows.Count == 1) middle = windows[0].Bounds.size.z > 1.5f ? Mathf.Lerp(front, last, 0.52f) : last;
                else middle = (windows[0].Bounds.min.z + windows[1].Bounds.max.z) * 0.5f;
                void Add(float from, float to)
                {
                    if (from - to > 0.5f) doors.Add(new Door { Side = side, Front = from - 0.012f, Rear = to + 0.012f, Bottom = bottom, Top = belt - 0.015f });
                }
                Add(front, middle);
                Add(middle, last);
            }
        }

        /// <summary>A blow at `at` that goes `inwards`, both in the car's space, with so many m/s. Doors fly with the speed of the car.</summary>
        public void Hit(Vector3[] places, int count, Vector3 inwards, float speed, Vector3 velocity, bool tear)
        {
            Vector3 at = Vector3.zero;
            for (int c = 0; c < count; c++) at += places[c] / count;
            Dent(places, count, at, inwards, speed);
            Vector3 push = -inwards * Mathf.Min(speed * 0.25f, 3f);
            bool sideways = Mathf.Abs(inwards.x) > Mathf.Abs(inwards.z);
            int side = at.x < 0f ? -1 : 1;
            if (speed > 4.5f)
                foreach (Pane pane in panes)
                {
                    bool near = pane.Side == 0
                        ? !sideways && Mathf.Sign(pane.Bounds.center.z) == Mathf.Sign(at.z) && speed > 6.5f
                        : sideways && pane.Side == side && Mathf.Abs(pane.Bounds.ClosestPoint(at).z - at.z) < 0.5f;
                    if (near || speed > (pane.Side == 0 ? 15f : 11f)) Break(pane, push);
                }
            if (tear)
            {
                var ripped = new List<Door>();
                foreach (Door door in doors)
                {
                    if (door.Gone) continue;
                    float off = Mathf.Max(0f, at.z - door.Front, door.Rear - at.z);
                    if (sideways ? door.Side == side && off < 0.35f && speed > 7f : door.Side == side && speed > 9.5f && off < 2.2f && IsNearest(door, at) || speed > 15f) ripped.Add(door);
                }
                foreach (Door door in ripped) Tear(door, velocity, speed);
            }
            Write();
        }

        private bool IsNearest(Door door, Vector3 at)
        {
            foreach (Door other in doors)
                if (other != door && other.Side == door.Side && Mathf.Abs((other.Front + other.Rear) * 0.5f - at.z) < Mathf.Abs((door.Front + door.Rear) * 0.5f - at.z)) return false;
            return true;
        }

        private void Dent(Vector3[] places, int count, Vector3 at, Vector3 inwards, float speed)
        {
            float depth = Mathf.Clamp(speed * 0.012f * (Deepest / 0.15f) + 0.03f, 0f, Deepest);
            for (int k = 0; k < corners.Count; k++)
            {
                Corner corner = corners[k];
                float near = 0f;
                for (int c = 0; c <= count; c++)
                {
                    Vector3 off = corner.Straight - (c < count ? places[c] : at);
                    off -= inwards * (Vector3.Dot(off, inwards) * 0.5f);   // reaches deeper than it is wide: the collider stands off the metal
                    near = Mathf.Max(near, 1f - off.magnitude / Reach);
                }
                if (near <= 0f) continue;
                Vector3 p = corner.Straight * 9f;
                float crumple = 0.15f + 1.5f * Mathf.PerlinNoise(p.x + p.z * 0.7f + 40f, p.y + p.z * 0.4f + 40f);
                Vector3 moved = corner.At - corner.Straight + inwards * (depth * crumple * near * near * (3f - 2f * near));
                corner.At = corner.Straight + Vector3.ClampMagnitude(moved, Deepest);
                corners[k] = corner;
                Depth = Mathf.Max(Depth, Mathf.Min(moved.magnitude, Deepest));
            }
        }

        /// <summary>Cuts the door out of the body along clean lines and lets it fly.</summary>
        private void Tear(Door door, Vector3 velocity, float speed)
        {
            door.Gone = true;
            DoorsLost++;
            foreach (Pane pane in panes)
                if (pane.Side == door.Side && pane.Bounds.center.z < door.Front && pane.Bounds.center.z > door.Rear) Break(pane, new Vector3(door.Side * 1.5f, 0f, 0f));
            if (hollow && DoorsLost == 1) Line();

            float inner = float.MaxValue;
            foreach (Corner c in corners) inner = Mathf.Min(inner, -door.Side * c.Straight.x);
            inner = -inner * 0.74f;   // seats and whatever else stands inside stays there
            // what is kept: points with Dot(normal, p) <= limit
            (Vector3 n, float limit)[] walls =
            {
                (Vector3.forward, door.Front), (Vector3.back, -door.Rear), (Vector3.up, door.Top), (Vector3.down, -door.Bottom), (new Vector3(-door.Side, 0f, 0f), -inner),
            };
            var piece = new List<Corner>();
            var pieceFaces = new List<int>[faces.Length];
            Vector3 inwards = new(-door.Side * 0.055f, 0f, 0f);
            List<Corner> poly = new(), kept = new(), cut = new();
            for (int s = 0; s < faces.Length; s++)
            {
                List<int> old = faces[s], rest = new(old.Count);
                pieceFaces[s] ??= new List<int>();
                for (int k = 0; k < old.Count; k += 3)
                {
                    poly.Clear();
                    for (int c = 0; c < 3; c++) poly.Add(corners[old[k + c]]);
                    if (Outside(poly, walls))
                    {
                        rest.Add(old[k]);
                        rest.Add(old[k + 1]);
                        rest.Add(old[k + 2]);
                        continue;
                    }
                    foreach ((Vector3 n, float limit) in walls)
                    {
                        Clip(poly, n, limit, kept, cut);
                        Fan(cut, corners, rest);
                        (poly, kept) = (kept, poly);
                        if (poly.Count < 3) break;
                    }
                    if (poly.Count < 3) continue;
                    Fan(poly, piece, pieceFaces[s]);
                    // the inner side, and the edge between the two sheets
                    List<int> dark = pieceFaces[trimSlot] ??= new List<int>();
                    int first = piece.Count;
                    foreach (Corner c in poly) piece.Add(Moved(c, inwards, -c.Normal));
                    for (int c = 2; c < poly.Count; c++) dark.AddRange(new[] { first, first + c, first + c - 1 });
                    for (int c = 0; c < poly.Count; c++)
                    {
                        Corner a = poly[c], b = poly[(c + 1) % poly.Count];
                        for (int w = 0; w < 4; w++)
                        {
                            if (Mathf.Abs(Vector3.Dot(walls[w].n, a.Straight) - walls[w].limit) > 0.0005f || Mathf.Abs(Vector3.Dot(walls[w].n, b.Straight) - walls[w].limit) > 0.0005f) continue;
                            int e = piece.Count;
                            piece.Add(Moved(a, Vector3.zero, walls[w].n));
                            piece.Add(Moved(b, Vector3.zero, walls[w].n));
                            piece.Add(Moved(b, inwards, walls[w].n));
                            piece.Add(Moved(a, inwards, walls[w].n));
                            dark.AddRange(new[] { e, e + 2, e + 1, e, e + 3, e + 2, e, e + 1, e + 2, e, e + 2, e + 3 });
                        }
                    }
                }
                faces[s] = rest;
            }
            if (piece.Count > 0) Throw(piece, pieceFaces, door, velocity, speed);
        }

        private static Corner Moved(Corner c, Vector3 by, Vector3 normal)
        {
            c.At += by;
            c.Normal = normal;
            return c;
        }

        private static bool Outside(List<Corner> poly, (Vector3 n, float limit)[] walls)
        {
            foreach ((Vector3 n, float limit) in walls)
                if (Vector3.Dot(n, poly[0].Straight) >= limit && Vector3.Dot(n, poly[1].Straight) >= limit && Vector3.Dot(n, poly[2].Straight) >= limit) return true;
            return false;
        }

        private static void Clip(List<Corner> poly, Vector3 n, float limit, List<Corner> inside, List<Corner> outside)
        {
            inside.Clear();
            outside.Clear();
            for (int k = 0; k < poly.Count; k++)
            {
                Corner a = poly[k], b = poly[(k + 1) % poly.Count];
                float da = Vector3.Dot(n, a.Straight) - limit, db = Vector3.Dot(n, b.Straight) - limit;
                if (da <= 0f) inside.Add(a);
                if (da >= 0f) outside.Add(a);
                if (da < 0f == db < 0f || da == 0f || db == 0f) continue;
                Corner c = Corner.Between(a, b, da / (da - db));
                inside.Add(c);
                outside.Add(c);
            }
        }

        private static void Fan(List<Corner> poly, List<Corner> into, List<int> triangles)
        {
            if (poly.Count < 3) return;
            int first = into.Count;
            into.AddRange(poly);
            for (int c = 2; c < poly.Count; c++)
            {
                triangles.Add(first);
                triangles.Add(first + c - 1);
                triangles.Add(first + c);
            }
        }

        /// <summary>Through the hole one sees the inner side of the metal: dark, not nothing.</summary>
        private void Line()
        {
            int count = corners.Count;
            var back = new int[count];
            for (int s = 0, slots = faces.Length; s < slots; s++)
            {
                if (s == trimSlot) continue;
                List<int> t = faces[s], dark = faces[trimSlot];
                for (int k = 0; k < t.Count; k += 3)
                    foreach (int c in new[] { t[k], t[k + 2], t[k + 1] })
                    {
                        if (back[c] == 0)
                        {
                            back[c] = corners.Count;
                            corners.Add(Moved(corners[c], -corners[c].Normal * 0.012f, -corners[c].Normal));
                        }
                        dark.Add(back[c]);
                    }
            }
        }

        private void Throw(List<Corner> piece, List<int>[] pieceFaces, Door door, Vector3 velocity, float speed)
        {
            Bounds box = new(piece[0].At, Vector3.zero);
            foreach (Corner c in piece) box.Encapsulate(c.At);
            Material[] all = shell.GetComponent<Renderer>().sharedMaterials;
            var used = new List<Material>();
            var sets = new List<List<int>>();
            for (int s = 0; s < pieceFaces.Length; s++)
                if (pieceFaces[s] is { Count: > 0 })
                {
                    used.Add(all[Mathf.Min(s, all.Length - 1)]);
                    sets.Add(pieceFaces[s]);
                }
            var go = new GameObject("LooseDoor") { layer = LayerMask.NameToLayer("Debris") };
            go.transform.SetPositionAndRotation(car.TransformPoint(box.center), car.rotation);
            Mesh mesh = Fill(new Mesh { name = "LooseDoor" }, piece, sets, Matrix4x4.Translate(-box.center));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = used.ToArray();
            var collider = go.AddComponent<BoxCollider>();
            collider.size = Vector3.Max(box.size * 0.96f, new Vector3(0.09f, 0.2f, 0.2f));
            var body = go.AddComponent<Rigidbody>();
            body.mass = 24f;
            body.linearVelocity = velocity * 0.65f + car.TransformDirection(new Vector3(door.Side * (1.6f + speed * 0.14f), 1.6f + speed * 0.05f, 0f));
            body.angularVelocity = car.TransformDirection(new Vector3(UnityEngine.Random.Range(-2f, 2f), door.Side * -3.5f, door.Side * UnityEngine.Random.Range(-3f, 1f)));
            body.interpolation = RigidbodyInterpolation.Interpolate;
            go.AddComponent<LoosePart>().Mesh = mesh;
        }

        private static Mesh Fill(Mesh mesh, List<Corner> from, List<List<int>> sets, Matrix4x4 m)
        {
            int count = from.Count;
            var v = new Vector3[count];
            var n = new Vector3[count];
            var g = new Vector4[count];
            var uv = new Vector2[count];
            for (int k = 0; k < count; k++)
            {
                Corner c = from[k];
                (v[k], n[k], g[k], uv[k]) = (m.MultiplyPoint3x4(c.At), m.MultiplyVector(c.Normal).normalized, c.Tangent, c.Uv);
            }
            mesh.Clear();
            if (count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            (mesh.vertices, mesh.normals, mesh.tangents, mesh.uv) = (v, n, g, uv);
            mesh.subMeshCount = sets.Count;
            for (int s = 0; s < sets.Count; s++) mesh.SetTriangles(sets[s], s, false);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void Write()
        {
            if (own == null) own = new Mesh { name = factory.name + " (Dented)", indexFormat = factory.indexFormat };
            Fill(own, corners, new List<List<int>>(faces), toShell);
            // new shading only where the metal moved: elsewhere the smooth normals of the model stay
            Vector3[] smooth = own.normals;
            own.RecalculateNormals();
            Vector3[] bent = own.normals;
            for (int k = 0; k < bent.Length; k++)
                if ((corners[k].At - corners[k].Straight).sqrMagnitude < 0.00025f) bent[k] = smooth[k];
            own.normals = bent;
            shell.sharedMesh = own;
        }

        /// <summary>The car as it left the factory. The object is of no use afterwards.</summary>
        public void Restore()
        {
            if (shell != null) shell.sharedMesh = factory;
            if (own != null) Object.Destroy(own);
            foreach (Pane pane in panes)
            {
                Sheet sheet = pane.Sheet;
                if (sheet.Filter != null)
                {
                    if (sheet.Alone) sheet.Filter.GetComponent<Renderer>().enabled = true;
                    else if (sheet.Own != null) sheet.Filter.sharedMesh = sheet.Factory;
                }
                if (sheet.Own != null) Object.Destroy(sheet.Own);
                sheet.Own = null;
            }
        }
    }

    /// <summary>A part torn off a car: lies in the street for a while and then disappears.</summary>
    public sealed class LoosePart : MonoBehaviour
    {
        public Mesh Mesh;
        private static readonly Queue<LoosePart> Lying = new();
        private float age;

        private void Start()
        {
            Lying.Enqueue(this);
            while (Lying.Count > 14)
            {
                LoosePart oldest = Lying.Dequeue();
                if (oldest != null) Destroy(oldest.gameObject);
            }
        }

        private void Update()
        {
            if ((age += Time.deltaTime) > 60f) Destroy(gameObject);
        }

        private void OnDestroy() => Destroy(Mesh);
    }
}
