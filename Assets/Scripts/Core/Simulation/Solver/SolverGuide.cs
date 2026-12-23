using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>
    /// Estimates how far a board is from a win, for the guided search only. It
    /// may be wrong in either direction and never decides what is possible.
    ///
    /// Each piece, or combined block, has a shortest way out past the walls
    /// alone. What counts is how many other pieces stand in that way. Works on
    /// whole blocks.
    /// </summary>
    internal sealed class SolverGuide
    {
        private const int Empty = -1;
        private const int Unreachable = int.MaxValue;

        /// <summary>Weight of one move already made, on the scale of <see cref="Estimate"/>.</summary>
        public const int MoveCost = 50;

        // Tuned on the campaign. The piece closest to leaving counts most:
        // the search gets stuck on boards where no piece can leave at all.
        private const int RemainingPieceCost = 1000;
        private const int BlockerCost = 30;
        private const int LockedBlockerCost = 80;
        private const int NoWayOutCost = 300;
        private const int DistanceCost = 1;
        private const int NearestWeight = 25;

        private readonly SolverBoard board;
        private readonly HeadlessLevelData level;
        private readonly int columns;
        private readonly int rows;
        private readonly int stride;
        private readonly bool[] walls;
        private readonly GridCoordinate[][] blocksBySlot;
        private readonly List<int>[] slotsByLink;
        private readonly Dictionary<ulong, WayOut> waysOut = new Dictionary<ulong, WayOut>();

        // State of the board being estimated.
        private readonly int[] ownerByCell;
        private readonly int[] groupBySlot;
        private readonly bool[] lockedGroups;
        private readonly int[] seenGroups;
        private readonly List<int> members = new List<int>();
        private int seenStamp;

        public SolverGuide(SolverBoard board)
        {
            this.board = board;
            level = board.Level;
            columns = level.BoardColumns;
            rows = level.BoardRows;
            stride = Math.Max(1, level.Subdivisions);
            walls = new bool[columns * rows];
            ownerByCell = new int[columns * rows];
            groupBySlot = new int[level.Pieces.Count];
            lockedGroups = new bool[level.Pieces.Count];
            seenGroups = new int[level.Pieces.Count];
            for (int index = 0; index < level.BlockedCells.Count; index++)
                walls[CellIndex(level.BlockedCells[index].X / stride, level.BlockedCells[index].Y / stride)] = true;

            blocksBySlot = new GridCoordinate[level.Pieces.Count][];
            slotsByLink = new List<int>[level.LinkCount];
            for (int link = 0; link < slotsByLink.Length; link++)
                slotsByLink[link] = new List<int>();
            for (int slot = 0; slot < blocksBySlot.Length; slot++)
            {
                blocksBySlot[slot] = CollectBlocks(level.Pieces[slot]);
                if (level.Pieces[slot].ReleasesLink != HeadlessPieceData.NoLink)
                    slotsByLink[level.Pieces[slot].ReleasesLink].Add(slot);
            }
        }

        /// <summary>Lower is closer to a win.</summary>
        public int Estimate(SolverState state)
        {
            int remaining = board.CountRemainingPieces(state);
            int exited = level.Pieces.Count - remaining;
            ReadBoard(state, exited);

            int total = 0;
            int nearest = NoWayOutCost;
            for (int slot = 0; slot < groupBySlot.Length; slot++)
            {
                if (groupBySlot[slot] != slot)
                    continue;

                int cost = EstimateGroup(state, slot);
                total += cost;
                if (!lockedGroups[slot])
                    nearest = Math.Min(nearest, cost);
            }

            return remaining * RemainingPieceCost + total + (remaining > 0 ? nearest * NearestWeight : 0);
        }

        private void ReadBoard(SolverState state, int exited)
        {
            for (int cell = 0; cell < ownerByCell.Length; cell++)
                ownerByCell[cell] = Empty;

            for (int slot = 0; slot < groupBySlot.Length; slot++)
            {
                bool isOnBoard = SolverBoard.GetStatus(state.Words[slot]) == SolverBoard.OnBoard;
                groupBySlot[slot] = isOnBoard ? slot : Empty;
                lockedGroups[slot] = isOnBoard && IsLocked(state, slot, exited);
                if (!isOnBoard)
                    continue;

                GridCoordinate corner = GetBlock(state, slot);
                GridCoordinate[] blocks = blocksBySlot[slot];
                for (int index = 0; index < blocks.Length; index++)
                {
                    int x = corner.X + blocks[index].X;
                    int y = corner.Y + blocks[index].Y;
                    if (IsInside(x, y))
                        ownerByCell[CellIndex(x, y)] = slot;
                }
            }

            JoinGroups();
        }

        // The lowest slot of a combined block stands for all of it.
        private void JoinGroups()
        {
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int index = 0; index < level.Joints.Count; index++)
                {
                    int first = groupBySlot[level.Joints[index].SlotA];
                    int second = groupBySlot[level.Joints[index].SlotB];
                    if (first == Empty || second == Empty || first == second)
                        continue;

                    int leader = Math.Min(first, second);
                    groupBySlot[level.Joints[index].SlotA] = leader;
                    groupBySlot[level.Joints[index].SlotB] = leader;
                    lockedGroups[leader] = lockedGroups[first] || lockedGroups[second];
                    changed = true;
                }
            }
        }

        private bool IsLocked(SolverState state, int slot, int exited)
        {
            HeadlessPieceData piece = level.Pieces[slot];
            if (exited < piece.IceCount)
                return true;

            for (int index = 0; index < piece.WaitsForLinks.Count; index++)
            {
                List<int> sources = slotsByLink[piece.WaitsForLinks[index]];
                bool isReleased = false;
                for (int source = 0; source < sources.Count; source++)
                    isReleased |= SolverBoard.GetStatus(state.Words[sources[source]]) == SolverBoard.Exited;
                if (!isReleased)
                    return true;
            }

            return false;
        }

        private int EstimateGroup(SolverState state, int leader)
        {
            members.Clear();
            ulong key = 14695981039346656037UL;
            for (int slot = leader; slot < groupBySlot.Length; slot++)
            {
                if (groupBySlot[slot] != leader)
                    continue;

                members.Add(slot);
                unchecked
                {
                    key = (key ^ (ulong)(slot + 1)) * 1099511628211UL;
                }
            }

            GridCoordinate origin = GetBlock(state, leader);
            if (!waysOut.TryGetValue(key, out WayOut wayOut))
            {
                wayOut = FindWayOut(state, origin);
                waysOut.Add(key, wayOut);
            }

            int position = CellIndex(origin.X, origin.Y);
            if (!IsInside(origin.X, origin.Y) || wayOut.Distance[position] == Unreachable)
                return NoWayOutCost;

            int cost = wayOut.Distance[position] * DistanceCost;
            seenStamp++;
            seenGroups[leader] = seenStamp;
            while (wayOut.Distance[position] > 0)
            {
                position = wayOut.Next[position];
                int x = position % columns;
                int y = position / columns;
                for (int index = 0; index < wayOut.Blocks.Length; index++)
                {
                    int owner = ownerByCell[CellIndex(x + wayOut.Blocks[index].X, y + wayOut.Blocks[index].Y)];
                    if (owner == Empty || seenGroups[groupBySlot[owner]] == seenStamp)
                        continue;

                    seenGroups[groupBySlot[owner]] = seenStamp;
                    cost += lockedGroups[groupBySlot[owner]] ? LockedBlockerCost : BlockerCost;
                }
            }

            return cost;
        }

        /// <summary>
        /// Distance from every position of this group to the shredder row past
        /// the walls alone. Positions are those of the leading piece.
        /// </summary>
        private WayOut FindWayOut(SolverState state, GridCoordinate origin)
        {
            List<GridCoordinate> blocks = new List<GridCoordinate>();
            int lowest = int.MaxValue;
            for (int member = 0; member < members.Count; member++)
            {
                GridCoordinate corner = GetBlock(state, members[member]);
                GridCoordinate[] own = blocksBySlot[members[member]];
                for (int index = 0; index < own.Length; index++)
                {
                    GridCoordinate block = new GridCoordinate(
                        corner.X - origin.X + own[index].X,
                        corner.Y - origin.Y + own[index].Y);
                    blocks.Add(block);
                    lowest = Math.Min(lowest, block.Y);
                }
            }

            WayOut wayOut = new WayOut(blocks.ToArray(), columns * rows);
            Queue<int> pending = new Queue<int>();
            for (int x = 0; x < columns; x++)
            {
                if (IsInside(x, -lowest) && Fits(wayOut.Blocks, x, -lowest))
                {
                    wayOut.Distance[CellIndex(x, -lowest)] = 0;
                    pending.Enqueue(CellIndex(x, -lowest));
                }
            }

            while (pending.Count > 0)
            {
                int position = pending.Dequeue();
                int x = position % columns;
                int y = position / columns;
                Visit(wayOut, pending, position, x, y + 1);
                Visit(wayOut, pending, position, x - 1, y);
                Visit(wayOut, pending, position, x + 1, y);
                Visit(wayOut, pending, position, x, y - 1);
            }

            return wayOut;
        }

        private void Visit(WayOut wayOut, Queue<int> pending, int from, int x, int y)
        {
            if (!IsInside(x, y) || wayOut.Distance[CellIndex(x, y)] != Unreachable || !Fits(wayOut.Blocks, x, y))
                return;

            wayOut.Distance[CellIndex(x, y)] = wayOut.Distance[from] + 1;
            wayOut.Next[CellIndex(x, y)] = from;
            pending.Enqueue(CellIndex(x, y));
        }

        private bool Fits(GridCoordinate[] blocks, int x, int y)
        {
            for (int index = 0; index < blocks.Length; index++)
            {
                int blockX = x + blocks[index].X;
                int blockY = y + blocks[index].Y;
                if (!IsInside(blockX, blockY) || walls[CellIndex(blockX, blockY)])
                    return false;
            }

            return true;
        }

        private GridCoordinate GetBlock(SolverState state, int slot)
        {
            GridCoordinate anchor = SolverBoard.GetAnchor(state.Words[slot]);
            return new GridCoordinate(FloorToBlock(anchor.X), FloorToBlock(anchor.Y));
        }

        private int FloorToBlock(int fine)
        {
            return fine >= 0 ? fine / stride : -((stride - 1 - fine) / stride);
        }

        private GridCoordinate[] CollectBlocks(HeadlessPieceData piece)
        {
            List<GridCoordinate> blocks = new List<GridCoordinate>();
            for (int index = 0; index < piece.LocalCells.Count; index++)
            {
                GridCoordinate block = new GridCoordinate(
                    FloorToBlock(piece.LocalCells[index].X),
                    FloorToBlock(piece.LocalCells[index].Y));
                if (!blocks.Contains(block))
                    blocks.Add(block);
            }

            return blocks.ToArray();
        }

        private bool IsInside(int x, int y)
        {
            return x >= 0 && x < columns && y >= 0 && y < rows;
        }

        private int CellIndex(int x, int y)
        {
            return y * columns + x;
        }

        private sealed class WayOut
        {
            public WayOut(GridCoordinate[] blocks, int positions)
            {
                Blocks = blocks;
                Distance = new int[positions];
                Next = new int[positions];
                for (int index = 0; index < positions; index++)
                    Distance[index] = Unreachable;
            }

            public GridCoordinate[] Blocks { get; }
            public int[] Distance { get; }
            public int[] Next { get; }
        }
    }
}
