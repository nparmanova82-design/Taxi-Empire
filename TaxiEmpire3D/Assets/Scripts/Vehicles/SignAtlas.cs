using System.Collections.Generic;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>Signs cut from one picture: the same mesh with its texture moved to another cell. Every variant is made once and shared.</summary>
    public static class SignAtlas
    {
        /// <summary>Cells of plates_c.png.</summary>
        public const int PlateColumns = 2, PlateRows = 8, Plates = PlateColumns * PlateRows;
        public const int LineRows = 4;

        private static readonly Dictionary<(Mesh, Vector2), Mesh> Made = new();

        public static void ShowPlate(MeshFilter sign, Mesh first, int cell) =>
            Show(sign, first, new Vector2(cell % PlateColumns / (float)PlateColumns, -(cell / PlateColumns % PlateRows) / (float)PlateRows));

        public static void ShowLine(MeshFilter sign, Mesh first, int line) => Show(sign, first, new Vector2(0f, -(line % LineRows) / (float)LineRows));

        private static void Show(MeshFilter sign, Mesh first, Vector2 move)
        {
            if (!Made.TryGetValue((first, move), out Mesh mesh) || mesh == null)
            {
                mesh = Object.Instantiate(first);
                Vector2[] uv = mesh.uv;
                for (int k = 0; k < uv.Length; k++) uv[k] += move;
                mesh.uv = uv;
                Made[(first, move)] = mesh;
            }
            sign.sharedMesh = mesh;
        }
    }
}
