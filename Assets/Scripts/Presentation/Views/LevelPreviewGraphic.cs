using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Small picture of a level's starting blocks, drawn as one mesh. Content hidden in
    /// boxes and elevators stays hidden here too.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LevelPreviewGraphic : MaskableGraphic
    {
        private readonly struct Cell
        {
            public readonly Vector2Int Position;
            public readonly Color Color;

            public Cell(Vector2Int position, Color color)
            {
                Position = position;
                Color = color;
            }
        }

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [Tooltip("One grey brick; every block tints it with its own colour.")]
        [SerializeField] private Sprite brickSprite;
        [Tooltip("Keeps levels with only a few blocks from filling the whole picture.")]
        [Min(1f)] [SerializeField] private float maxCellSize = 62f;

        private readonly List<Cell> cells = new List<Cell>();
        private RectInt bounds;

        public int CellCount => cells.Count;

        public override Texture mainTexture => brickSprite != null ? brickSprite.texture : s_WhiteTexture;

        public void Show(GravityLevelDefinition level, PieceVisualConfig visuals)
        {
            cells.Clear();
            var occupied = new HashSet<Vector2Int>();
            for (int index = 0; index < level.pieces.Count; index++)
            {
                PieceDefinition piece = level.pieces[index];
                if (!LevelBoardSnapshotBuilder.HasBlockCells(piece))
                    continue;

                Color pieceColor = ResolveColor(piece, visuals);
                PieceModel model = LevelBoardSnapshotBuilder.CreatePieceModel(index, piece);
                foreach (GridCoordinate local in model.LocalCells)
                {
                    var position = new Vector2Int(
                        Mathf.FloorToInt((model.Anchor.X + local.X) / (float)level.subdivisions),
                        Mathf.FloorToInt((model.Anchor.Y + local.Y) / (float)level.subdivisions));
                    if (occupied.Add(position))
                        cells.Add(new Cell(position, pieceColor));
                }
            }

            bounds = ResolveBounds();
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            if (cells.Count == 0 || brickSprite == null)
                return;

            // The picture sits in a round frame, so its diagonal has to fit.
            Rect area = GetPixelAdjustedRect();
            float size = Mathf.Min(
                maxCellSize,
                Mathf.Min(area.width, area.height) / new Vector2(bounds.width, bounds.height).magnitude);
            Vector2 origin = area.center - new Vector2(bounds.width, bounds.height) * (size * .5f);
            Vector4 uv = UnityEngine.Sprites.DataUtility.GetOuterUV(brickSprite);
            for (int index = 0; index < cells.Count; index++)
            {
                Vector2 min = origin + (Vector2)(cells[index].Position - bounds.min) * size;
                Color32 vertexColor = cells[index].Color * color;
                int first = index * 4;
                vertexHelper.AddVert(min, vertexColor, new Vector4(uv.x, uv.y));
                vertexHelper.AddVert(min + new Vector2(0f, size), vertexColor, new Vector4(uv.x, uv.w));
                vertexHelper.AddVert(min + new Vector2(size, size), vertexColor, new Vector4(uv.z, uv.w));
                vertexHelper.AddVert(min + new Vector2(size, 0f), vertexColor, new Vector4(uv.z, uv.y));
                vertexHelper.AddTriangle(first, first + 1, first + 2);
                vertexHelper.AddTriangle(first + 2, first + 3, first);
            }
        }

        private static Color ResolveColor(PieceDefinition piece, PieceVisualConfig visuals)
        {
            return visuals != null &&
                   visuals.TryGetPaletteMaterial(piece.paletteId, out Material material) &&
                   material.HasProperty(ColorId)
                ? material.GetColor(ColorId)
                : piece.color;
        }

        private RectInt ResolveBounds()
        {
            if (cells.Count == 0)
                return default;

            Vector2Int min = cells[0].Position;
            Vector2Int max = min;
            for (int index = 1; index < cells.Count; index++)
            {
                min = Vector2Int.Min(min, cells[index].Position);
                max = Vector2Int.Max(max, cells[index].Position);
            }

            return new RectInt(min, max - min + Vector2Int.one);
        }
    }
}
