using System.Collections.Generic;
using TaxiEmpire.Traffic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TaxiEmpire.City
{
    /// <summary>
    /// Joins the things that never move (roads, trees, lamps, bins, light patches) into a few large meshes per district when the city loads.
    /// The picture stays the same, but the processor gives several times fewer drawing commands, which matters most in a browser.
    /// </summary>
    public sealed class CityBatcher : MonoBehaviour
    {
        [Tooltip("Side of one joined district, metres")]
        public float cell = 80f;

        private void Awake()
        {
            var changing = new HashSet<Renderer>();   // signals swap their materials
            foreach (TrafficSignals.Junction junction in GetComponent<TrafficSignals>().junctions)
            {
                changing.UnionWith(junction.alongZ);
                changing.UnionWith(junction.alongX);
            }

            var parts = new Dictionary<(int x, int z, int layer, ShadowCastingMode shadows, Material material), List<CombineInstance>>();
            foreach (MeshRenderer renderer in GetComponentsInChildren<MeshRenderer>())
            {
                if (changing.Contains(renderer) || renderer.GetComponentInParent<LODGroup>() != null) continue;
                var filter = renderer.GetComponent<MeshFilter>();
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                Vector3 at = renderer.bounds.center;
                int x = Mathf.FloorToInt(at.x / cell), z = Mathf.FloorToInt(at.z / cell);
                Material[] materials = renderer.sharedMaterials;
                for (int k = 0; k < Mathf.Min(materials.Length, mesh.subMeshCount); k++)
                {
                    var key = (x, z, renderer.gameObject.layer, renderer.shadowCastingMode, materials[k]);
                    if (!parts.TryGetValue(key, out List<CombineInstance> list)) parts[key] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = k, transform = renderer.localToWorldMatrix });
                }
                Destroy(renderer);
                Destroy(filter);
            }

            foreach (var ((x, z, layer, shadows, material), list) in parts)
            {
                var mesh = new Mesh { name = material.name, indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(list.ToArray(), true, true);
                mesh.UploadMeshData(true);
                var go = new GameObject($"{material.name} {x},{z}") { layer = layer };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = shadows;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            }
        }
    }
}
