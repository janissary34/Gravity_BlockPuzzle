using System;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>Where the board sits in a level picture and how a rectangle gets there. Canvas rows count down, board rows up.</summary>
    internal sealed class LevelPreviewCanvas
    {
        private readonly float seamOverlap;
        private readonly Action<Rect, Color> fill;

        public LevelPreviewCanvas(Rect area, GravityLevelDefinition level, float seamOverlap, Action<Rect, Color> fill)
        {
            this.seamOverlap = seamOverlap;
            this.fill = fill;
            Cell = Mathf.Min(area.width / level.FineColumns, area.height / level.FineRows);
            Block = Cell * level.subdivisions;
            Vector2 size = new Vector2(level.FineColumns, level.FineRows) * Cell;
            Board = new Rect(area.center - size * .5f, size);
        }

        public Rect Board { get; }

        /// <summary>Side of one fine cell.</summary>
        public float Cell { get; }

        /// <summary>Side of one whole grid block.</summary>
        public float Block { get; }

        public void Fill(Rect rect, Color color)
        {
            fill(rect, color);
        }

        // Slight overlap hides seams between cells in a window.
        public void FillCells(Vector2Int origin, Vector2Int size, Color color)
        {
            Rect rect = GetRect(origin, size);
            fill(new Rect(rect.x, rect.y, rect.width + seamOverlap, rect.height + seamOverlap), color);
        }

        public Rect GetRect(Vector2Int origin, Vector2Int size)
        {
            return new Rect(
                Board.x + origin.x * Cell,
                Board.yMax - (origin.y + size.y) * Cell,
                size.x * Cell,
                size.y * Cell);
        }

        /// <summary>Canvas position of a point given in fine cells.</summary>
        public Vector2 GetPoint(Vector2 finePosition)
        {
            return new Vector2(Board.x + finePosition.x * Cell, Board.yMax - finePosition.y * Cell);
        }

        public void DrawFrame(Rect rect, float width, Color color)
        {
            fill(new Rect(rect.x, rect.y, rect.width, width), color);
            fill(new Rect(rect.x, rect.yMax - width, rect.width, width), color);
            fill(new Rect(rect.x, rect.y + width, width, rect.height - width * 2f), color);
            fill(new Rect(rect.xMax - width, rect.y + width, width, rect.height - width * 2f), color);
        }
    }
}
