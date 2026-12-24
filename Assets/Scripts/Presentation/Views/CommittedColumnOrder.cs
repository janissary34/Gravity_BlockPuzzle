using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Vertical order of two pieces, read cell by cell from their committed
    /// landings. Whole-piece extents cannot answer this: interlocking shapes
    /// (L, S) overlap in height while one still rests on the other.
    /// </summary>
    public static class CommittedColumnOrder
    {
        /// <summary>
        /// True when <paramref name="upper"/> has a cell above a cell of
        /// <paramref name="lower"/> in a shared column. <paramref name="freeRows"/>
        /// is the smallest number of fine rows between two such cells.
        /// </summary>
        public static bool TryGetFreeRows(PieceModel upper, PieceModel lower, out int freeRows)
        {
            freeRows = int.MaxValue;
            if (upper == null || lower == null || !DoColumnRangesOverlap(upper, lower))
                return false;

            for (int upperIndex = 0; upperIndex < upper.LocalCells.Count; upperIndex++)
            {
                GridCoordinate upperCell = upper.GetWorldCell(upperIndex);
                for (int lowerIndex = 0; lowerIndex < lower.LocalCells.Count; lowerIndex++)
                {
                    GridCoordinate lowerCell = lower.GetWorldCell(lowerIndex);
                    if (lowerCell.X != upperCell.X || lowerCell.Y >= upperCell.Y)
                        continue;

                    int rows = upperCell.Y - lowerCell.Y - 1;
                    if (rows >= freeRows)
                        continue;

                    freeRows = rows;
                    if (rows == 0)
                        return true;
                }
            }

            return freeRows != int.MaxValue;
        }

        private static bool DoColumnRangesOverlap(PieceModel a, PieceModel b)
        {
            GetColumnRange(a, out int minA, out int maxA);
            GetColumnRange(b, out int minB, out int maxB);
            return minA <= maxB && minB <= maxA;
        }

        private static void GetColumnRange(PieceModel model, out int min, out int max)
        {
            min = int.MaxValue;
            max = int.MinValue;
            for (int index = 0; index < model.LocalCells.Count; index++)
            {
                int column = model.GetWorldCell(index).X;
                if (column < min)
                    min = column;
                if (column > max)
                    max = column;
            }
        }
    }
}
