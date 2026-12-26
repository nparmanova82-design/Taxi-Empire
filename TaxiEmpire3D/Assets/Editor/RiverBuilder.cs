using System.Collections.Generic;
using System.Linq;
using TaxiEmpire.City;
using TaxiEmpire.People;
using TaxiEmpire.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TaxiEmpire.EditorTools
{
    /// <summary>Boats of the river: lanes under the vaults of the stone bridges, the crafts, their crews and their wakes.</summary>
    internal static class RiverBuilder
    {
        private const float Water = -3.2f, Turn = 700f, Step = 3f;
        private static readonly int[] Bridges = { 0, 2, 4, 6, 7, 9, 11, 13 };

        public static void Build(int layer, int people)
        {
            Dictionary<string, MeshFilter> kit = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.CityModel)
                .GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name);
            var root = new GameObject("RiverLife");
            var river = root.AddComponent<RiverLife>();
            float middle = (CityBuilder.Node(0, CityMap.RiverRow).z + CityBuilder.Node(0, CityMap.RiverRow + 1).z) / 2f;
            // ships and motorboats share the middle vault, 9 m either way; jet skis have the outer ones and weave between the bridges
            river.lanes = new[] { Lane(middle, 2.5f, 0f), Lane(middle, 6.0f, 0f), Lane(middle, 19.6f, 4.6f) };
            var crafts = new List<RiverLife.Craft>();
            float[] lengths = river.lanes.Select(l => l.points.Length * l.step).ToArray();
            var random = new System.Random(8);

            RiverLife.Craft Add(string piece, int lane, float share, float speed, float bob, float lean, Vector2 wake, float stern)
            {
                var go = new GameObject(piece) { layer = layer };
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = kit[piece].sharedMesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = kit[piece].GetComponent<MeshRenderer>().sharedMaterials;
                GameObject foam = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(foam.GetComponent<Collider>());
                foam.name = "Wake";
                foam.layer = layer;
                foam.transform.SetParent(go.transform, false);
                // the picture's top edge is at the stern... the bow wave starts a little ahead of it
                foam.transform.SetLocalPositionAndRotation(new Vector3(0f, 0.07f, stern - wake.y / 2f), Quaternion.Euler(90f, 0f, 0f));
                foam.transform.localScale = new Vector3(wake.x, wake.y, 1f);
                var r = foam.GetComponent<MeshRenderer>();
                r.sharedMaterial = ArtPipeline.Material("Wake");
                (r.shadowCastingMode, r.receiveShadows) = (ShadowCastingMode.Off, false);
                var craft = new RiverLife.Craft { body = go.transform, lane = lane, start = lengths[lane] * share, speed = speed, bob = bob, lean = lean };
                crafts.Add(craft);
                return craft;
            }
            Material Outfit() => ArtPipeline.Material("People_" + random.Next(8));
            void Helmsman(Transform boat, Vector3 wheel, float floor)
            {
                GameObject man = CrowdBuilder.Driver(people, Outfit(), wheel.y - 0.03f, wheel.z + 0.615f, 2f);
                man.transform.SetParent(boat, false);
                man.GetComponent<CarDriver>().floor = floor;
            }
            void Tourist(Transform boat, Vector3 seat, int k)
            {
                GameObject person = CrowdBuilder.Sitter(people, k);
                person.transform.SetParent(boat, false);
                person.transform.localScale = Vector3.one * 0.9f;
                person.transform.localPosition = seat + Vector3.down * (0.93f * 0.9f - 0.09f);
                person.GetComponent<PersonAnimator>().skin.sharedMaterial = Outfit();
            }

            foreach (float share in new[] { 0.06f, 0.30f, 0.56f, 0.80f })
            {
                Transform ship = Add("Boat_Ship", 0, share, 4.6f, 0.03f, 0.2f, new Vector2(7f, 17f), 1.5f).body;
                Helmsman(ship, new Vector3(-0.36f, 1.20f, 1.80f), 0.57f);
                for (int k = 0; k < 4; k++) Tourist(ship, new Vector3(k % 2 == 0 ? -0.62f : 0.60f, 0.83f, 0.55f - 1f * k), k + (int)(share * 10f));
            }
            foreach (float share in new[] { 0.12f, 0.38f, 0.63f, 0.88f })
            {
                Transform boat = Add("Boat_Motor", 1, share, 8.8f, 0.05f, 0.6f, new Vector2(5.5f, 15f), 0.4f).body;
                Helmsman(boat, new Vector3(-0.36f, 1.0f, 0.40f), 0.50f);
                Tourist(boat, new Vector3(0.38f, 0.71f, -0.30f), (int)(share * 20f));
            }
            int n = 0;
            foreach (float share in new[] { 0.05f, 0.20f, 0.33f, 0.52f, 0.70f, 0.85f })
            {
                RiverLife.Craft ski = Add(n++ % 2 == 0 ? "JetSki_Blue" : "JetSki_Red", 2, share, 12.5f, 0.07f, 0.9f, new Vector2(3.4f, 12f), -0.6f);
                GameObject rider = CrowdBuilder.Sitter(people, n, true);
                rider.name = "Rider";
                rider.transform.SetParent(ski.body, false);
                rider.transform.localScale = Vector3.one * 0.95f;
                rider.transform.localPosition = new Vector3(0f, 0.82f - 0.93f * 0.95f, -0.10f);
                ski.rider = rider.GetComponent<PersonAnimator>();
                ski.rider.skin.sharedMaterial = Outfit();
            }
            river.crafts = crafts.ToArray();
        }

        /// <summary>Downstream on the right, a wide turn, and back on the other side.</summary>
        private static RiverLife.Lane Lane(float middle, float side, float weave)
        {
            var line = new List<Vector3>();
            float Swing(float x)
            {
                if (weave <= 0f) return 0f;
                float near = Bridges.Min(b => Mathf.Abs(x - CityBuilder.Node(b, 0).x));
                return weave * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(13f, 34f, near)) * Mathf.Sin(x * 0.085f + side);
            }
            float turn = Mathf.Max(side, 8f);
            for (float x = -Turn; x <= Turn; x += 2f) line.Add(new Vector3(x, Water, middle - side + Swing(x)));
            for (int k = 1; k < 24; k++) Bend(k, 1f);
            for (float x = Turn; x >= -Turn; x -= 2f) line.Add(new Vector3(x, Water, middle + side + Swing(x + 40f)));
            for (int k = 1; k < 24; k++) Bend(k, -1f);
            void Bend(int k, float end)
            {
                float a = Mathf.PI * k / 24f, wide = side + (turn - side) * Mathf.Sin(a);
                line.Add(new Vector3(end * (Turn + Mathf.Sin(a) * turn * 1.6f), Water, middle - end * Mathf.Cos(a) * wide));
            }
            // the same distance between all points
            var even = new List<Vector3>();
            float left = 0f;
            for (int k = 0; k < line.Count; k++)
            {
                Vector3 a = line[k], b = line[(k + 1) % line.Count];
                float d = Vector3.Distance(a, b);
                while (left < d)
                {
                    even.Add(Vector3.Lerp(a, b, left / d));
                    left += Step;
                }
                left -= d;
            }
            return new RiverLife.Lane { points = even.ToArray(), step = Step };
        }
    }
}
