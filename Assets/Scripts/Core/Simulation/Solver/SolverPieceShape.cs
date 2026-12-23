using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>Cells of one piece as one bit row per fine row, from its lower-left corner.</summary>
    internal sealed class SolverPieceShape
    {
        public SolverPieceShape(IReadOnlyList<GridCoordinate> cells)
        {
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = int.MinValue;
            int maxY = int.MinValue;
            for (int index = 0; index < cells.Count; index++)
            {
                minX = Math.Min(minX, cells[index].X);
                minY = Math.Min(minY, cells[index].Y);
                maxX = Math.Max(maxX, cells[index].X);
                maxY = Math.Max(maxY, cells[index].Y);
            }

            Corner = new GridCoordinate(minX, minY);
            Width = maxX - minX + 1;
            Rows = new ulong[maxY - minY + 1];
            for (int index = 0; index < cells.Count; index++)
                Rows[cells[index].Y - minY] |= 1UL << (cells[index].X - minX);
        }

        /// <summary>Lower-left corner relative to the piece anchor.</summary>
        public GridCoordinate Corner { get; }
        public int Width { get; }
        public ulong[] Rows { get; }

        /// <summary>Adds the cells of the piece with its corner at the given board cell.</summary>
        public void AddTo(ulong[] board, int cornerX, int cornerY)
        {
            for (int row = 0; row < Rows.Length; row++)
                board[cornerY + row] |= Rows[row] << cornerX;
        }

        /// <summary>
        /// Clears, from one bit row of corner columns, every column where this
        /// piece would overlap the obstacles with its corner on that row.
        /// </summary>
        public ulong RemoveCollisions(ulong corners, ulong[] obstacles, int cornerX, int cornerY)
        {
            for (int row = 0; row < Rows.Length && corners != 0; row++)
            {
                ulong obstacle = obstacles[cornerY + row] >> cornerX;
                ulong cells = Rows[row];
                int column = 0;
                while (cells != 0 && obstacle != 0)
                {
                    // Skip to the next run of solid cells, then test the whole run at once.
                    while ((cells & 1) == 0)
                    {
                        cells >>= 1;
                        column++;
                    }

                    int length = 0;
                    while ((cells & 1) != 0)
                    {
                        cells >>= 1;
                        length++;
                    }

                    ulong hits = obstacle >> column;
                    for (int covered = 1; covered < length;)
                    {
                        int step = Math.Min(covered, length - covered);
                        hits |= hits >> step;
                        covered += step;
                    }

                    corners &= ~hits;
                    column += length;
                }
            }

            return corners;
        }
    }
}
