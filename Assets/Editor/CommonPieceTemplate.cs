using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>The standard block shapes offered by the authoring tools.</summary>
    internal sealed class CommonPieceTemplate
    {
        public static readonly CommonPieceTemplate[] All =
        {
            new CommonPieceTemplate("Single", new[] { new Vector2Int(0, 0) }),
            new CommonPieceTemplate("Double", new[] { new Vector2Int(0, 0), new Vector2Int(1, 0) }),
            new CommonPieceTemplate("Double Vertical", new[] { new Vector2Int(0, 0), new Vector2Int(0, 1) }),
            new CommonPieceTemplate("Triple", new[] { new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(2, 0) }),
            new CommonPieceTemplate("Triple Vertical", new[] { new Vector2Int(0, 0), new Vector2Int(0, 1), new Vector2Int(0, 2) }),
            new CommonPieceTemplate("L", CreateLCells(2, false, false)),
            new CommonPieceTemplate("L Mirrored", CreateLCells(2, true, false)),
            new CommonPieceTemplate("L Top", CreateLCells(2, false, true)),
            new CommonPieceTemplate("L Top Mirrored", CreateLCells(2, true, true)),
            new CommonPieceTemplate("Square", new[]
            {
                new Vector2Int(0, 0), new Vector2Int(1, 0),
                new Vector2Int(0, 1), new Vector2Int(1, 1)
            })
        };

        public readonly string Name;

        /// <summary>Whole blocks, y up.</summary>
        public readonly Vector2Int[] Cells;

        private CommonPieceTemplate(string name, Vector2Int[] cells)
        {
            Name = name;
            Cells = cells;
        }

        public List<PieceCellDefinition> CreateCells(int subdivisions)
        {
            List<PieceCellDefinition> cells = new List<PieceCellDefinition>(Cells.Length * subdivisions * subdivisions);
            foreach (Vector2Int block in Cells)
            {
                for (int y = 0; y < subdivisions; y++)
                for (int x = 0; x < subdivisions; x++)
                    cells.Add(new PieceCellDefinition(block * subdivisions + new Vector2Int(x, y), PieceCellType.Block));
            }

            return cells;
        }

        public void GetBounds(out Vector2Int minimum, out Vector2Int maximum)
        {
            minimum = Cells[0];
            maximum = Cells[0];
            for (int index = 1; index < Cells.Length; index++)
            {
                minimum = Vector2Int.Min(minimum, Cells[index]);
                maximum = Vector2Int.Max(maximum, Cells[index]);
            }
        }

        // Corner flags pick which bounding-box corner joins the two arms (y up).
        private static Vector2Int[] CreateLCells(int armLength, bool cornerRight, bool cornerTop)
        {
            int last = armLength - 1;
            int cornerX = cornerRight ? last : 0;
            int cornerY = cornerTop ? last : 0;
            List<Vector2Int> cells = new List<Vector2Int>(armLength * 2 - 1);
            for (int y = 0; y < armLength; y++)
                cells.Add(new Vector2Int(cornerX, y));
            for (int x = 0; x < armLength; x++)
            {
                if (x != cornerX)
                    cells.Add(new Vector2Int(x, cornerY));
            }
            return cells.ToArray();
        }
    }
}
