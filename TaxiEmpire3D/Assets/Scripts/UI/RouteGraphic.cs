using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>Draws the GPS route as a thick line. Points are in map pixels around the centre of the rect.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RouteGraphic : MaskableGraphic
    {
        public float width = 7f;

        private readonly List<Vector2> points = new();

        public void Show(List<Vector3> world, float pixelsPerMetre)
        {
            points.Clear();
            foreach (Vector3 p in world) points.Add(new Vector2(p.x, p.z) * pixelsPerMetre);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float half = width / 2f;
            for (int k = 0; k + 1 < points.Count; k++)
            {
                Vector2 a = points[k], b = points[k + 1], d = b - a;
                if (d.sqrMagnitude < 0.01f) continue;
                d.Normalize();
                var n = new Vector2(-d.y, d.x) * half;
                a -= d * half * 0.8f;
                b += d * half * 0.8f;
                int at = mesh.currentVertCount;
                mesh.AddVert(a - n, color, Vector2.zero);
                mesh.AddVert(a + n, color, Vector2.zero);
                mesh.AddVert(b + n, color, Vector2.zero);
                mesh.AddVert(b - n, color, Vector2.zero);
                mesh.AddTriangle(at, at + 1, at + 2);
                mesh.AddTriangle(at, at + 2, at + 3);
            }
        }
    }
}
