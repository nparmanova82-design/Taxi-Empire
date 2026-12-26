using System.Collections.Generic;
using TaxiEmpire.Audio;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>
    /// The driver's window slides down into the door and up again. The pane is taken out of the glass of whatever body the car
    /// wears; what has sunk below the sill is cut off, as if it were inside the door.
    /// </summary>
    [RequireComponent(typeof(CarBody)), DefaultExecutionOrder(-20)]
    public sealed class PowerWindow : MonoBehaviour
    {
        private const float Travel = 2.6f;   // seconds from closed to open

        [Tooltip("A recording of the motor; without one it is synthesised")]
        public AudioClip motor;

        private CarBody car;
        private AudioSource sound;
        private MeshFilter pane;
        private Mesh rest, glass;
        private Vector3[] points;
        private int[] triangles;
        private Vector3 slide, sill, sillUp;
        private float open, wish, shown = -1f;

        /// <summary>0 closed .. 1 all the way down.</summary>
        public float Open => open;
        /// <summary>Is there a pane that can move in this body?</summary>
        public bool Fitted => pane != null;
        public Renderer Pane => pane != null ? pane.GetComponent<Renderer>() : null;

        public void Toggle() => wish = wish > 0.5f ? 0f : 1f;

        private void Awake()
        {
            car = GetComponent<CarBody>();
            sound = gameObject.AddComponent<AudioSource>();
            (sound.loop, sound.playOnAwake, sound.spatialBlend, sound.volume) = (true, false, 0.5f, 0.35f);
            sound.clip = motor != null ? motor : Synth.WindowMotor();
            car.Changed += TakePane;
            TakePane();
        }

        private void OnDestroy()
        {
            if (car != null) car.Changed -= TakePane;
            Forget();
        }

        private void Forget()
        {
            if (rest != null) Destroy(rest);
            if (glass != null) Destroy(glass);
            rest = glass = null;
            pane = null;
        }

        private void TakePane()
        {
            Forget();
            (open, wish, shown) = (0f, 0f, -1f);
            if (car.Skin == null) return;
            Transform cabin = car.Skin.transform.Find("Cabin");
            if (cabin == null) return;
            var filter = cabin.GetComponent<MeshFilter>();
            Mesh mesh = filter.sharedMesh;
            Material[] set = cabin.GetComponent<Renderer>().sharedMaterials;
            int slot = System.Array.FindIndex(set, m => m != null && m.name.StartsWith("CarGlass", System.StringComparison.Ordinal));
            if (slot < 0 || !mesh.isReadable) return;
            Transform root = car.Skin.transform;
            Matrix4x4 m = root.worldToLocalMatrix * cabin.localToWorldMatrix;
            // the driver sits on the left; the front pane is the one that reaches furthest forward
            List<int> best = null;
            Bodywork.Pane found = null;
            foreach (List<int> island in Bodywork.Islands(mesh, slot))
            {
                Bodywork.Pane p = Bodywork.Measure(mesh, m, island);
                if (p.Side != -1 || p.Bounds.size.z < 0.4f || p.Bounds.max.y < car.Skin.belt + 0.1f || p.Area < 0.08f) continue;
                if (found == null || p.Bounds.max.z > found.Bounds.max.z) (best, found) = (island, p);
            }
            if (best == null) return;

            var gone = new HashSet<(int, int, int)>();
            Vector3[] all = mesh.vertices;
            var corners = new List<Vector3>();
            // one pane over both doors is cut behind the driver
            float back = found.Bounds.size.z > 1.5f ? Mathf.Lerp(found.Bounds.max.z, found.Bounds.min.z, 0.52f) : float.MinValue;
            var stays = new List<Vector3>();
            for (int k = 0; k < best.Count; k += 3)
            {
                gone.Add((best[k], best[k + 1], best[k + 2]));
                var poly = new List<Vector3> { m.MultiplyPoint3x4(all[best[k]]), m.MultiplyPoint3x4(all[best[k + 1]]), m.MultiplyPoint3x4(all[best[k + 2]]) };
                AddFan(corners, Cut(poly, Vector3.back, -back));
                if (back > float.MinValue) AddFan(stays, Cut(poly, Vector3.forward, back));
            }
            rest = Instantiate(mesh);
            int[] old = mesh.GetTriangles(slot);
            var left = new List<int>(old.Length);
            for (int k = 0; k < old.Length; k += 3)
                if (!gone.Contains((old[k], old[k + 1], old[k + 2]))) left.AddRange(new[] { old[k], old[k + 1], old[k + 2] });
            if (stays.Count > 0)
            {
                Matrix4x4 inverse = m.inverse;
                var v = new List<Vector3>(mesh.vertices);
                var n = new List<Vector3>(mesh.normals);
                var g = new List<Vector4>(mesh.tangents);
                var uv = new List<Vector2>(mesh.uv);
                foreach (Vector3 p in stays)
                {
                    left.Add(v.Count);
                    v.Add(inverse.MultiplyPoint3x4(p));
                    n.Add(inverse.MultiplyVector(found.Normal).normalized);
                    if (g.Count > 0) g.Add(new Vector4(1f, 0f, 0f, 1f));
                    if (uv.Count > 0) uv.Add(Vector2.zero);
                }
                rest.SetVertices(v);
                rest.SetNormals(n);
                if (g.Count > 0) rest.SetTangents(g);
                if (uv.Count > 0) rest.SetUVs(0, uv);
            }
            rest.SetTriangles(left, slot, false);
            filter.sharedMesh = rest;

            var go = new GameObject("DriverWindow") { layer = cabin.gameObject.layer };
            go.transform.SetParent(root, false);
            pane = go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = set[slot];
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            points = corners.ToArray();
            glass = new Mesh { name = "DriverWindow" };
            glass.MarkDynamic();
            pane.sharedMesh = glass;

            // the sill runs along the lowest corners at both ends of the pane
            Bounds b = new(points[0], Vector3.zero);
            foreach (Vector3 p in points) b.Encapsulate(p);
            Vector3 Lowest(float from, float to)
            {
                Vector3 low = Vector3.up * 100f;
                foreach (Vector3 p in points)
                    if (p.z >= from && p.z <= to && p.y < low.y) low = p;
                return low;
            }
            Vector3 rear = Lowest(b.min.z, b.min.z + b.size.z * 0.3f), front = Lowest(b.max.z - b.size.z * 0.4f, b.max.z);
            Vector3 along = (front - rear).normalized;
            sill = rear;
            sillUp = Vector3.Cross(Vector3.right, along).normalized;
            if (sillUp.y < 0f) sillUp = -sillUp;
            slide = Vector3.ProjectOnPlane(Vector3.down, found.Normal).normalized;
            slide *= (b.size.y + 0.01f) / Mathf.Max(0.3f, -slide.y);
            normal = found.Normal;
            Show();
        }

        private Vector3 normal;

        private void Update()
        {
            if (pane == null) return;
            bool broken = !Pane.enabled;
            open = broken ? open : Mathf.MoveTowards(open, wish, Time.deltaTime / Travel);
            bool moving = !broken && !Mathf.Approximately(open, wish);
            if (moving != sound.isPlaying)
            {
                if (moving) sound.Play();
                else sound.Stop();
            }
            if (moving) sound.pitch = wish > open ? 1.05f : 0.95f;   // up it has to lift the glass
            if (!Mathf.Approximately(open, shown)) Show();
        }

        private void Show()
        {
            shown = open;
            var now = new List<Vector3>(points.Length);
            Vector3 by = slide * open;
            float limit = -Vector3.Dot(sillUp, sill) + 0.012f;
            var poly = new List<Vector3>(3);
            for (int k = 0; k < points.Length; k += 3)
            {
                poly.Clear();
                for (int c = 0; c < 3; c++) poly.Add(points[k + c] + by);
                AddFan(now, open > 0f ? Cut(poly, -sillUp, limit) : poly);
            }
            glass.Clear();
            if (now.Count == 0) return;
            glass.SetVertices(now);
            var normals = new Vector3[now.Count];
            triangles = new int[now.Count];
            for (int k = 0; k < triangles.Length; k++) (triangles[k], normals[k]) = (k, normal);
            glass.normals = normals;
            glass.triangles = triangles;
            glass.RecalculateBounds();
        }

        /// <summary>The part of a polygon with Dot(n, p) at most `limit`.</summary>
        private static List<Vector3> Cut(List<Vector3> poly, Vector3 n, float limit)
        {
            var kept = new List<Vector3>(poly.Count + 1);
            for (int k = 0; k < poly.Count; k++)
            {
                Vector3 a = poly[k], b = poly[(k + 1) % poly.Count];
                float da = Vector3.Dot(n, a) - limit, db = Vector3.Dot(n, b) - limit;
                if (da <= 0f) kept.Add(a);
                if (da < 0f && db > 0f || da > 0f && db < 0f) kept.Add(Vector3.Lerp(a, b, da / (da - db)));
            }
            return kept;
        }

        private static void AddFan(List<Vector3> into, List<Vector3> poly)
        {
            for (int c = 2; c < poly.Count; c++)
            {
                into.Add(poly[0]);
                into.Add(poly[c - 1]);
                into.Add(poly[c]);
            }
        }
    }
}
