using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>Adds sprite quads to the single mesh of a graphic that draws many small pictures.</summary>
    internal static class UiQuadMesh
    {
        public static void Add(VertexHelper mesh, Vector2 center, float halfSize, Color32 color, Vector4 uv)
        {
            Add(mesh, center, new Vector2(halfSize, 0f), color, uv);
        }

        /// <param name="right">From the centre to the middle of the right edge; its angle turns the square.</param>
        public static void Add(VertexHelper mesh, Vector2 center, Vector2 right, Color32 color, Vector4 uv)
        {
            var up = new Vector2(-right.y, right.x);
            int first = mesh.currentVertCount;
            mesh.AddVert(center - right - up, color, new Vector4(uv.x, uv.y));
            mesh.AddVert(center - right + up, color, new Vector4(uv.x, uv.w));
            mesh.AddVert(center + right + up, color, new Vector4(uv.z, uv.w));
            mesh.AddVert(center + right - up, color, new Vector4(uv.z, uv.y));
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first + 2, first + 3, first);
        }
    }
}
