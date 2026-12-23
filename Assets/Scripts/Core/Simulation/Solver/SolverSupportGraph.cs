using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>
    /// Who holds up whom on one resting board. It answers "nothing can move
    /// here" without a settle. It is only ever sure of a no: whenever it finds
    /// something that might move, the real resolvers decide.
    ///
    /// A piece on the block lattice drops whole blocks only, so anything in the
    /// block-high space below it holds it as long as that thing stays. Pieces
    /// are bits of a 64-bit mask; larger boards are always left to the resolvers.
    /// </summary>
    internal sealed class SolverSupportGraph
    {
        private const int MaxPieces = 64;

        private readonly SolverBoard board;
        private readonly SolverPieceShape[] shapes;
        private readonly ulong[] blockedRows;
        private readonly int fineRows;
        private readonly int stride;
        private readonly List<Entry> entries = new List<Entry>();
        private readonly List<Entry> spareEntries = new List<Entry>();
        private readonly List<PieceJointGraph.Joint> joints = new List<PieceJointGraph.Joint>();
        private ulong heldByWalls;
        private bool isUsable;

        public SolverSupportGraph(SolverBoard board, SolverPieceShape[] shapes, ulong[] blockedRows)
        {
            this.board = board;
            this.shapes = shapes;
            this.blockedRows = blockedRows;
            fineRows = board.Level.FineRows;
            stride = Math.Max(1, board.Level.Subdivisions);
        }

        /// <summary>Reads the live board; pieces in the player's hand are left out.</summary>
        public void Build()
        {
            for (int index = 0; index < entries.Count; index++)
                spareEntries.Add(entries[index]);
            entries.Clear();
            heldByWalls = 0;

            SimulationBoardState live = board.Simulator.State;
            IReadOnlyList<PieceModel> pieces = live.Snapshot.Pieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                if (pieces[index].IsOnBoard)
                    AddPiece(pieces[index], live.GetSlot(pieces[index].Id));
            }

            isUsable = entries.Count <= MaxPieces;
            if (!isUsable)
                return;

            for (int index = 0; index < entries.Count; index++)
            {
                if (!entries[index].CanFall || HitsWall(entries[index]))
                    heldByWalls |= 1UL << index;
                for (int other = 0; other < entries.Count; other++)
                {
                    if (other != index && entries[index].IsAbove(entries[other]))
                        entries[index].Supports |= 1UL << other;
                }
            }

            AddJoints(live.Joints);
        }

        /// <summary>
        /// The part of the board that could move with these pieces taken away.
        /// Empty means that nothing moves wherever they are held.
        /// </summary>
        public Mobility FindMobility(int[] takenSlots)
        {
            if (!isUsable)
                return new Mobility(false, 0, 0, 0);

            ulong taken = 0;
            for (int index = 0; index < entries.Count; index++)
            {
                if (Array.IndexOf(takenSlots, entries[index].Slot) >= 0)
                    taken |= 1UL << index;
            }

            ulong present = LowBits(entries.Count) & ~taken;
            ulong loose = present & ~Spread(heldByWalls & present, present);
            ulong leaving = 0;
            for (int index = 0; index < entries.Count; index++)
            {
                if ((present >> index & 1) != 0 && entries[index].CanFall &&
                    entries[index].CornerY == 0 && IsDropClear(index, present))
                {
                    leaving |= 1UL << index;
                }
            }

            return new Mobility(true, present, loose, leaving);
        }

        /// <summary>True when the held cells keep everything that could move in place.</summary>
        public bool HoldsEverything(Mobility mobility, ulong[] heldCells, int firstRow, int rowCount)
        {
            if (!mobility.IsKnown)
                return false;

            ulong held = 0;
            for (int index = 0; index < entries.Count; index++)
            {
                if ((mobility.Leaving >> index & 1) != 0 && !entries[index].DropPassesThrough(heldCells, firstRow, rowCount))
                    return false;
                if ((mobility.Loose >> index & 1) != 0 && entries[index].FallPassesThrough(heldCells, firstRow, rowCount))
                    held |= 1UL << index;
            }

            return (mobility.Loose & ~Spread(held, mobility.Loose)) == 0;
        }

        private void AddPiece(PieceModel piece, int slot)
        {
            Entry entry;
            if (spareEntries.Count > 0)
            {
                entry = spareEntries[spareEntries.Count - 1];
                spareEntries.RemoveAt(spareEntries.Count - 1);
            }
            else
            {
                entry = new Entry(fineRows);
            }

            int fall = GridReleaseSnapPlanner.IsCanonicalCoordinate(piece.Anchor.Y, stride) ? stride : 1;
            entry.Begin(slot, piece.Id, shapes[slot], piece.Anchor.Offset(shapes[slot].Corner), fall);
            entry.CanFall = piece.State == PieceState.Placed && board.Simulator.Rules.CanParticipateInGravity(piece);
            entries.Add(entry);
        }

        private bool HitsWall(Entry entry)
        {
            return entry.CornerY < entry.Fall || entry.FallPassesThrough(blockedRows, 0, fineRows);
        }

        private bool IsDropClear(int index, ulong present)
        {
            Entry entry = entries[index];
            if (entry.DropPassesThrough(blockedRows, 0, fineRows))
                return false;

            for (int other = 0; other < entries.Count; other++)
            {
                if (other != index && (present >> other & 1) != 0 &&
                    entry.DropPassesThrough(entries[other].Cells, entries[other].CornerY, entries[other].Height))
                {
                    return false;
                }
            }

            return true;
        }

        private void AddJoints(PieceJointGraph graph)
        {
            graph.CollectJoints(joints);
            for (int index = 0; index < joints.Count; index++)
            {
                int first = FindEntry(joints[index].MemberA);
                int second = FindEntry(joints[index].MemberB);
                if (first < 0 || second < 0)
                    continue;

                entries[first].Supports |= 1UL << second;
                entries[second].Supports |= 1UL << first;
            }
        }

        private int FindEntry(int pieceId)
        {
            for (int index = 0; index < entries.Count; index++)
            {
                if (entries[index].PieceId == pieceId)
                    return index;
            }

            return -1;
        }

        /// <summary>Adds every candidate that rests on, or is joined to, something held.</summary>
        private ulong Spread(ulong held, ulong candidates)
        {
            bool changed = held != 0;
            while (changed)
            {
                changed = false;
                for (int index = 0; index < entries.Count; index++)
                {
                    ulong bit = 1UL << index;
                    if ((candidates & bit) != 0 && (held & bit) == 0 && (entries[index].Supports & held) != 0)
                    {
                        held |= bit;
                        changed = true;
                    }
                }
            }

            return held;
        }

        private static ulong LowBits(int count)
        {
            return count >= 64 ? ulong.MaxValue : (1UL << count) - 1;
        }

        /// <summary>Pieces, as bits, that could fall or leave once some pieces are taken away.</summary>
        public readonly struct Mobility
        {
            public Mobility(bool isKnown, ulong present, ulong loose, ulong leaving)
            {
                IsKnown = isKnown;
                Present = present;
                Loose = loose;
                Leaving = leaving;
            }

            public bool IsKnown { get; }
            public ulong Present { get; }
            public ulong Loose { get; }
            public ulong Leaving { get; }
            public bool IsNone => IsKnown && Loose == 0 && Leaving == 0;
        }

        private sealed class Entry
        {
            // Board rows. Fall: cells passed through on the shortest legal
            // drop. Drop: everything below the piece. Neither has own cells.
            private readonly ulong[] fallRows;
            private readonly ulong[] dropRows;
            private ulong columns;
            private int topRow;

            public Entry(int fineRows)
            {
                Cells = new ulong[fineRows];
                fallRows = new ulong[fineRows];
                dropRows = new ulong[fineRows];
            }

            public int Slot { get; private set; }
            public int PieceId { get; private set; }
            public int CornerY { get; private set; }
            public int Height { get; private set; }
            public int Fall { get; private set; }
            public ulong[] Cells { get; }
            public bool CanFall { get; set; }
            public ulong Supports { get; set; }

            public void Begin(int slot, int pieceId, SolverPieceShape shape, GridCoordinate corner, int fall)
            {
                Slot = slot;
                PieceId = pieceId;
                CornerY = corner.Y;
                Height = shape.Rows.Length;
                Fall = fall;
                Supports = 0;
                Array.Clear(Cells, 0, Cells.Length);
                shape.AddTo(Cells, corner.X, corner.Y);
                topRow = corner.Y + Height - 1;
                columns = 0;
                for (int y = topRow; y >= 0; y--)
                {
                    ulong passed = 0;
                    for (int above = y + 1; above <= Math.Min(topRow, y + fall); above++)
                        passed |= Cells[above];
                    fallRows[y] = passed & ~Cells[y];
                    dropRows[y] = columns & ~Cells[y];
                    columns |= Cells[y];
                }
            }

            public bool IsAbove(Entry other)
            {
                return (columns & other.columns) != 0 && FallPassesThrough(other.Cells, other.CornerY, other.Height);
            }

            public bool FallPassesThrough(ulong[] cells, int firstRow, int rowCount)
            {
                int last = Math.Min(topRow, firstRow + rowCount - 1);
                for (int y = Math.Max(Math.Max(0, CornerY - Fall), firstRow); y <= last; y++)
                {
                    if ((fallRows[y] & cells[y]) != 0)
                        return true;
                }

                return false;
            }

            public bool DropPassesThrough(ulong[] cells, int firstRow, int rowCount)
            {
                int last = Math.Min(topRow, firstRow + rowCount - 1);
                for (int y = firstRow; y <= last; y++)
                {
                    if ((dropRows[y] & cells[y]) != 0)
                        return true;
                }

                return false;
            }
        }
    }
}
