using System.Collections.Generic;
using GravityPuzzle.Gameplay.Meta;
using UnityEngine;
using UnityEngine.Rendering;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Turns a toy into one mesh around its middle, one unit per block. Only faces that can be
    /// seen are made; each carries the UV and tangent the Toy Block shader draws its bevel with.
    /// </summary>
    public static class ToyMeshBuilder
    {
        private static readonly Vector3Int[] Normals =
        {
            Vector3Int.right, Vector3Int.left, Vector3Int.up,
            Vector3Int.down, new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1)
        };

        /// <summary>Fills a mesh owned by the caller. The front of the toy faces negative Z.</summary>
        public static void Fill(Mesh mesh, ToyVoxels toy)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var uvs = new List<Vector2>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            Vector3 middle = new Vector3(toy.Width - 1, toy.Height - 1, toy.Depth - 1) * .5f;

            for (int z = 0; z < toy.Depth; z++)
            for (int y = 0; y < toy.Height; y++)
            for (int x = 0; x < toy.Width; x++)
            {
                if (!toy.TryGet(x, y, z, out Color32 color))
                    continue;

                foreach (Vector3Int normal in Normals)
                {
                    if (!toy.TryGet(x + normal.x, y + normal.y, z + normal.z, out _))
                        AddFace(new Vector3(x, y, z) - middle, normal, color);
                }
            }

            mesh.Clear();
            mesh.indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();

            void AddFace(Vector3 center, Vector3 normal, Color32 color)
            {
                Vector3 up = normal.y == 0f ? Vector3.up : Vector3.forward;
                Vector3 right = Vector3.Cross(up, normal);
                Vector3 face = center + normal * .5f;
                int first = vertices.Count;
                for (int corner = 0; corner < 4; corner++)
                {
                    var uv = new Vector2(corner == 1 || corner == 2 ? 1f : 0f, corner >= 2 ? 1f : 0f);
                    vertices.Add(face + right * (uv.x - .5f) + up * (uv.y - .5f));
                    normals.Add(normal);
                    tangents.Add(new Vector4(right.x, right.y, right.z, 1f));
                    uvs.Add(uv);
                    colors.Add(color);
                }

                // right x up points along the normal, which is clockwise in Unity's left-handed space.
                triangles.Add(first);
                triangles.Add(first + 1);
                triangles.Add(first + 2);
                triangles.Add(first);
                triangles.Add(first + 2);
                triangles.Add(first + 3);
            }
        }
    }
}
