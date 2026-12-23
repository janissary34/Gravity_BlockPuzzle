using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>
    /// Looks for a piece that can never leave because of the walls alone, as
    /// if no other piece, lock, Box or Elevator existed. Finding one proves
    /// that the level cannot be won without boosters, whatever the timing.
    /// Finding none proves nothing.
    /// </summary>
    internal sealed class SolverEscapeCheck
    {
        private readonly HeadlessLevelData level;
        private readonly ulong[] walls;
        private readonly ulong[] free;
        private readonly ulong[] reach;

        public SolverEscapeCheck(HeadlessLevelData level)
        {
            this.level = level;
            walls = new ulong[level.FineRows];
            free = new ulong[level.FineRows];
            reach = new ulong[level.FineRows];
            for (int index = 0; index < level.BlockedCells.Count; index++)
                walls[level.BlockedCells[index].Y] |= 1UL << level.BlockedCells[index].X;
        }

        /// <summary>
        /// Slots of the first combined block none of whose members can leave,
        /// or null. A member that can leave would free the others, so such a
        /// block is not judged further.
        /// </summary>
        public List<int> FindTrappedPieces()
        {
            bool[] seen = new bool[level.Pieces.Count];
            for (int slot = 0; slot < seen.Length; slot++)
            {
                if (seen[slot])
                    continue;

                List<int> group = CollectGroup(slot, seen);
                if (!CanAnyLeave(group))
                    return group;
            }

            return null;
        }

        private List<int> CollectGroup(int slot, bool[] seen)
        {
            List<int> group = new List<int> { slot };
            seen[slot] = true;
            for (int member = 0; member < group.Count; member++)
            {
                for (int index = 0; index < level.Joints.Count; index++)
                {
                    HeadlessJointData joint = level.Joints[index];
                    int other = joint.SlotA == group[member] ? joint.SlotB : joint.SlotB == group[member] ? joint.SlotA : slot;
                    if (seen[other])
                        continue;

                    seen[other] = true;
                    group.Add(other);
                }
            }

            return group;
        }

        private bool CanAnyLeave(List<int> group)
        {
            SolverPieceShape[] shapes = new SolverPieceShape[group.Count];
            GridCoordinate[] corners = new GridCoordinate[group.Count];
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = int.MinValue;
            int maxY = int.MinValue;
            for (int index = 0; index < shapes.Length; index++)
            {
                HeadlessPieceData piece = level.Pieces[group[index]];
                shapes[index] = new SolverPieceShape(piece.LocalCells);
                corners[index] = piece.Anchor.Offset(shapes[index].Corner);
                minX = Math.Min(minX, corners[index].X);
                minY = Math.Min(minY, corners[index].Y);
                maxX = Math.Max(maxX, corners[index].X + shapes[index].Width);
                maxY = Math.Max(maxY, corners[index].Y + shapes[index].Rows.Length);
            }

            for (int index = 0; index < corners.Length; index++)
                corners[index] = corners[index].Offset(new GridCoordinate(-minX, -minY));

            FindFreePositions(shapes, corners, maxX - minX, maxY - minY);
            Flood(new GridCoordinate(minX, minY));
            for (int x = 0; x < level.FineColumns; x++)
            {
                if ((reach[0] >> x & 1) == 0)
                    continue;

                for (int index = 0; index < shapes.Length; index++)
                {
                    if (corners[index].Y == 0 && IsDropClear(shapes[index], x + corners[index].X))
                        return true;
                }
            }

            return false;
        }

        private void FindFreePositions(SolverPieceShape[] shapes, GridCoordinate[] corners, int width, int height)
        {
            int positions = level.FineColumns - width + 1;
            for (int y = 0; y < free.Length; y++)
            {
                bool fits = positions > 0 && y + height <= level.FineRows;
                free[y] = !fits ? 0UL : positions >= 64 ? ulong.MaxValue : (1UL << positions) - 1;
                for (int index = 0; fits && index < shapes.Length; index++)
                    free[y] = shapes[index].RemoveCollisions(free[y], walls, corners[index].X, y + corners[index].Y);
            }
        }

        private void Flood(GridCoordinate start)
        {
            Array.Clear(reach, 0, reach.Length);
            reach[start.Y] = 1UL << start.X;
            bool grew = true;
            while (grew)
            {
                grew = false;
                for (int y = 0; y < reach.Length; y++)
                    grew |= Spread(y);
                for (int y = reach.Length - 1; y >= 0; y--)
                    grew |= Spread(y);
            }
        }

        private bool Spread(int y)
        {
            ulong row = reach[y];
            if (y > 0)
                row |= reach[y - 1] & free[y];
            if (y + 1 < reach.Length)
                row |= reach[y + 1] & free[y];
            ulong before;
            do
            {
                before = row;
                row |= (row << 1 | row >> 1) & free[y];
            }
            while (row != before);

            bool changed = row != reach[y];
            reach[y] = row;
            return changed;
        }

        /// <summary>The walls' part of the map-exit rule, for a piece on the lowest row.</summary>
        private bool IsDropClear(SolverPieceShape shape, int cornerX)
        {
            ulong columnsAbove = 0;
            for (int y = shape.Rows.Length - 1; y >= 0; y--)
            {
                if ((columnsAbove & ~(shape.Rows[y] << cornerX) & walls[y]) != 0)
                    return false;
                columnsAbove |= shape.Rows[y] << cornerX;
            }

            return true;
        }
    }
}
