using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Scene-free reveal areas. Counterpart of RevealAreaCoordinator without
    /// its views: an area is closed, opening for one cascade, or open. A Box
    /// counts and exposes its rows at the exit that lowers its counter, so its
    /// content joins the running cascade. The game exposes the rows later, as
    /// the shutter moves; the difference is a solver decision
    /// (Docs/SolverHandoff.md).
    /// </summary>
    public sealed class HeadlessRevealAreas
    {
        private enum AreaState
        {
            Closed,
            Opening,
            Open
        }

        private readonly SimulationBoardState board;
        private readonly AreaState[] elevatorStates;
        private readonly BoxState[] boxes;

        // Box index of each piece slot, or -1 for pieces no Box ever held.
        private readonly int[] boxBySlot;
        private readonly bool[] hasLeftBox;
        // Per Box, the content slot standing on each of its cells, or -1.
        private readonly int[][] hiddenSlotByCell;
        private readonly List<int> batchSlots = new List<int>();

        private struct BoxState
        {
            public bool IsOpen;
            public int Removed;
        }

        internal HeadlessRevealAreas(SimulationBoardState board)
        {
            this.board = board;
            elevatorStates = new AreaState[board.Level.Elevators.Count];
            boxes = new BoxState[board.Level.Boxes.Count];
            hasLeftBox = new bool[board.Level.Pieces.Count];
            boxBySlot = new int[board.Level.Pieces.Count];
            hiddenSlotByCell = new int[boxes.Length][];
            for (int slot = 0; slot < boxBySlot.Length; slot++)
                boxBySlot[slot] = -1;
            for (int boxIndex = 0; boxIndex < boxes.Length; boxIndex++)
            {
                IReadOnlyList<int> slots = board.Level.Boxes[boxIndex].ContentSlots;
                hiddenSlotByCell[boxIndex] = MapContentCells(board.Level.Boxes[boxIndex]);
                for (int index = 0; index < slots.Count; index++)
                    boxBySlot[slots[index]] = boxIndex;
            }
        }

        /// <summary>True while any area still hides content, so the level is not won.</summary>
        public bool HasPendingContent
        {
            get
            {
                for (int index = 0; index < elevatorStates.Length; index++)
                {
                    if (elevatorStates[index] != AreaState.Open)
                        return true;
                }

                for (int index = 0; index < boxes.Length; index++)
                {
                    if (!boxes[index].IsOpen)
                        return true;
                }

                return false;
            }
        }

        internal bool IsBoxOpen(int boxIndex)
        {
            return boxes[boxIndex].IsOpen;
        }

        internal bool IsElevatorOpen(int elevatorIndex)
        {
            return elevatorStates[elevatorIndex] == AreaState.Open;
        }

        /// <summary>
        /// True for content that has moved clear of its Box. It stops mattering
        /// once the Box is open and then reads false.
        /// </summary>
        internal bool HasLeftClosedBox(int slot)
        {
            return hasLeftBox[slot] && !boxes[boxBySlot[slot]].IsOpen;
        }

        /// <summary>True for a piece that its own closed Box still holds.</summary>
        internal bool IsHeldByClosedBox(int slot)
        {
            return boxBySlot[slot] >= 0 && !boxes[boxBySlot[slot]].IsOpen && !hasLeftBox[slot];
        }

        /// <summary>
        /// True while an area that should be open still waits for room: a
        /// finished Box, or an elevator that no piece covers.
        /// </summary>
        internal bool HasAreaWaitingForRoom()
        {
            for (int index = 0; index < boxes.Length; index++)
            {
                if (IsFinishedButClosed(index))
                    return true;
            }

            for (int index = 0; index < elevatorStates.Length; index++)
            {
                if (elevatorStates[index] == AreaState.Closed && !IsCovered(board.Level.Elevators[index]))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Puts the areas of a resting board back; none is mid-opening then.
        /// Every exit counts on every closed Box, so the exit count gives the
        /// Box counters.
        /// </summary>
        internal void RestoreAtRest(bool[] openBoxes, bool[] openElevators, bool[] leftBoxSlots)
        {
            for (int index = 0; index < boxes.Length; index++)
            {
                boxes[index].IsOpen = openBoxes[index];
                boxes[index].Removed = Math.Min(
                    Math.Max(0, board.Level.Boxes[index].TargetCount),
                    board.DestroyedPieceCount);
            }

            for (int index = 0; index < elevatorStates.Length; index++)
                elevatorStates[index] = openElevators[index] ? AreaState.Open : AreaState.Closed;
            Array.Copy(leftBoxSlots, hasLeftBox, hasLeftBox.Length);
        }

        /// <summary>
        /// Adds the fine cells, one bit per column, that closed Boxes keep a
        /// piece out of: the shut rows and the hidden content. The same rule as
        /// <see cref="CanMovePiece"/>, for callers that test many targets at once.
        /// </summary>
        internal void AddClosedCells(ulong[] rows)
        {
            for (int index = 0; index < boxes.Length; index++)
            {
                if (boxes[index].IsOpen)
                    continue;

                HeadlessRevealAreaData box = board.Level.Boxes[index];
                AddRows(rows, box, box.YMin + GetPassableRows(index));
                AddHiddenContent(rows, box);
            }
        }

        /// <summary>
        /// Adds every fine cell of every closed area and of the content it
        /// still hides: the only cells where a piece can affect an opening.
        /// </summary>
        internal void AddClosedAreas(ulong[] rows)
        {
            for (int index = 0; index < boxes.Length; index++)
            {
                if (!boxes[index].IsOpen)
                    AddAreaAndContent(rows, board.Level.Boxes[index]);
            }

            for (int index = 0; index < elevatorStates.Length; index++)
            {
                if (elevatorStates[index] == AreaState.Closed)
                    AddAreaAndContent(rows, board.Level.Elevators[index]);
            }
        }

        private void AddAreaAndContent(ulong[] rows, HeadlessRevealAreaData area)
        {
            AddRows(rows, area, area.YMin);
            AddHiddenContent(rows, area);
        }

        private void AddHiddenContent(ulong[] rows, HeadlessRevealAreaData area)
        {
            for (int index = 0; index < area.ContentSlots.Count; index++)
            {
                HeadlessPieceData piece = board.Level.Pieces[area.ContentSlots[index]];
                for (int cell = 0; !board.IsActivated(area.ContentSlots[index]) && cell < piece.LocalCells.Count; cell++)
                {
                    GridCoordinate target = piece.Anchor.Offset(piece.LocalCells[cell]);
                    if (board.Snapshot.Grid.IsInside(target))
                        rows[target.Y] |= 1UL << target.X;
                }
            }
        }

        private static void AddRows(ulong[] rows, HeadlessRevealAreaData area, int firstRow)
        {
            int xMin = Math.Max(0, area.XMin);
            int xMax = Math.Min(64, area.XMin + area.Width);
            for (int y = Math.Max(0, firstRow); y < Math.Min(rows.Length, area.YMin + area.Height); y++)
            for (int x = xMin; x < xMax; x++)
                rows[y] |= 1UL << x;
        }

        /// <summary>
        /// Content may fall once its Box has exposed all of it. Pieces that no
        /// Box ever held are not restricted here.
        /// </summary>
        public bool CanParticipateInGravity(PieceModel piece)
        {
            return !IsInsideOwnClosedBox(piece, out int boxIndex) ||
                   FitsOpenBoxCells(piece, piece.Anchor, boxIndex);
        }

        /// <summary>
        /// Content still inside its Box can be picked up only while a wall
        /// holds it up; otherwise it is about to fall on its own. Other pieces
        /// cannot be picked up while a shutter covers them.
        /// </summary>
        public bool CanBeginInteraction(PieceModel piece)
        {
            if (IsInsideOwnClosedBox(piece, out int ownBox))
                return FitsOpenBoxCells(piece, piece.Anchor, ownBox) && IsRestingOnWall(piece);

            for (int index = 0; index < boxes.Length; index++)
            {
                if (!boxes[index].IsOpen && IsUnderShutter(piece, piece.Anchor, index))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// A closed Box is board space only where its shutter has opened and no
        /// hidden piece stands. A closed elevator lets pieces in; only while its
        /// doors open may no piece enter from outside.
        /// </summary>
        public bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor)
        {
            for (int index = 0; index < boxes.Length; index++)
            {
                if (!boxes[index].IsOpen &&
                    (!FitsOpenBoxCells(piece, targetAnchor, index) || IsUnderShutter(piece, piece.Anchor, index)))
                    return false;
            }

            for (int index = 0; index < elevatorStates.Length; index++)
            {
                HeadlessRevealAreaData elevator = board.Level.Elevators[index];
                if (elevatorStates[index] == AreaState.Opening &&
                    Intersects(piece, targetAnchor, elevator) &&
                    !Intersects(piece, piece.Anchor, elevator))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Opens the Boxes that ask for no exits at all.</summary>
        internal void OpenZeroTargetBoxes()
        {
            for (int index = 0; index < boxes.Length; index++)
            {
                if (board.Level.Boxes[index].TargetCount <= 0)
                    AdvanceBox(index);
            }
        }

        /// <summary>Counts one exit on every closed Box and reveals what that exposes.</summary>
        internal void NotifyPieceExited()
        {
            for (int index = 0; index < boxes.Length; index++)
            {
                if (boxes[index].IsOpen || boxes[index].Removed >= board.Level.Boxes[index].TargetCount)
                    continue;

                boxes[index].Removed++;
                AdvanceBox(index);
            }
        }

        /// <summary>Records which revealed content has moved clear of its Box.</summary>
        internal void RefreshLeftContent()
        {
            IReadOnlyList<PieceModel> pieces = board.Snapshot.Pieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                int slot = board.GetSlot(pieces[index].Id);
                int boxIndex = boxBySlot[slot];
                if (boxIndex >= 0 && !boxes[boxIndex].IsOpen && !hasLeftBox[slot])
                    hasLeftBox[slot] = !Intersects(pieces[index], pieces[index].Anchor, board.Level.Boxes[boxIndex]);
            }
        }

        /// <summary>
        /// Opens every finished Box whose hidden content fits by now. Returns
        /// true when any Box opened and the board must settle again.
        /// </summary>
        internal bool OpenFinishedBoxes()
        {
            bool anyOpened = false;
            for (int index = 0; index < boxes.Length; index++)
            {
                if (IsFinishedButClosed(index))
                    anyOpened |= TryOpenBox(index);
            }

            return anyOpened;
        }

        private bool IsFinishedButClosed(int boxIndex)
        {
            return !boxes[boxIndex].IsOpen &&
                   boxes[boxIndex].Removed >= board.Level.Boxes[boxIndex].TargetCount;
        }

        /// <summary>
        /// Starts opening every closed elevator that no piece covers and puts
        /// its content on the board. Content that does not fit leaves the
        /// elevator closed. Returns true when any elevator started opening.
        /// </summary>
        internal bool OpenClearedElevators()
        {
            bool anyStarted = false;
            for (int index = 0; index < elevatorStates.Length; index++)
            {
                HeadlessRevealAreaData elevator = board.Level.Elevators[index];
                if (elevatorStates[index] == AreaState.Closed &&
                    !IsCovered(elevator) &&
                    board.TryActivateContent(elevator.ContentSlots))
                {
                    elevatorStates[index] = AreaState.Opening;
                    anyStarted = true;
                }
            }

            return anyStarted;
        }

        /// <summary>Finishes every opening elevator. Returns true when the board must settle again.</summary>
        internal bool CompleteOpeningElevators()
        {
            bool anyCompleted = false;
            for (int index = 0; index < elevatorStates.Length; index++)
            {
                if (elevatorStates[index] != AreaState.Opening)
                    continue;

                elevatorStates[index] = AreaState.Open;
                anyCompleted = true;
            }

            return anyCompleted;
        }

        private bool IsCovered(HeadlessRevealAreaData elevator)
        {
            IReadOnlyList<PieceModel> pieces = board.Snapshot.Pieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                if (pieces[index].IsOnBoard && Intersects(pieces[index], pieces[index].Anchor, elevator))
                    return true;
            }

            // Content a closed Box still hides has no model yet, but its
            // authored cells already cover the elevator behind the Box.
            for (int boxIndex = 0; boxIndex < boxes.Length; boxIndex++)
            {
                IReadOnlyList<int> slots = board.Level.Boxes[boxIndex].ContentSlots;
                for (int index = 0; !boxes[boxIndex].IsOpen && index < slots.Count; index++)
                {
                    if (!board.IsActivated(slots[index]) &&
                        Intersects(board.Level.Pieces[slots[index]].AuthoredBlockCells, elevator))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Reveals exposed content bottom row first, as the rising shutter
        /// does, because entry order decides piece ids. A finished Box then
        /// releases whatever is left.
        /// </summary>
        private void AdvanceBox(int boxIndex)
        {
            HeadlessRevealAreaData box = board.Level.Boxes[boxIndex];
            bool isFinished = boxes[boxIndex].Removed >= box.TargetCount;
            for (int row = 1; row <= box.Height; row++)
            {
                if (!isFinished && row * box.TargetCount > boxes[boxIndex].Removed * box.Height)
                    break;

                for (int seed = 0; seed < box.ContentSlots.Count; seed++)
                {
                    if (TryCollectHiddenGroup(box, seed) && GetTopRow(box) == row)
                        board.TryActivateContent(batchSlots);
                }
            }

            if (isFinished)
                TryOpenBox(boxIndex);
        }

        /// <summary>
        /// Releases everything a finished Box still hides in one batch. When a
        /// piece released earlier stands in the way, the Box stays closed and
        /// <see cref="OpenFinishedBoxes"/> tries again, as in the game.
        /// </summary>
        private bool TryOpenBox(int boxIndex)
        {
            HeadlessRevealAreaData box = board.Level.Boxes[boxIndex];
            batchSlots.Clear();
            for (int index = 0; index < box.ContentSlots.Count; index++)
            {
                if (!board.IsActivated(box.ContentSlots[index]))
                    batchSlots.Add(box.ContentSlots[index]);
            }

            boxes[boxIndex].IsOpen = board.TryActivateContent(batchSlots);
            return boxes[boxIndex].IsOpen;
        }

        /// <summary>Collects the hidden combined block that the content entry leads.</summary>
        private bool TryCollectHiddenGroup(HeadlessRevealAreaData box, int seed)
        {
            batchSlots.Clear();
            if (box.ContentJointGroups[seed] != seed || board.IsActivated(box.ContentSlots[seed]))
                return false;

            for (int index = seed; index < box.ContentSlots.Count; index++)
            {
                if (box.ContentJointGroups[index] == seed)
                    batchSlots.Add(box.ContentSlots[index]);
            }

            return true;
        }

        /// <summary>Fine rows, counted from the Box floor, that must be exposed for the collected group.</summary>
        private int GetTopRow(HeadlessRevealAreaData box)
        {
            int topRow = 1;
            for (int index = 0; index < batchSlots.Count; index++)
            {
                IReadOnlyList<GridCoordinate> cells = board.Level.Pieces[batchSlots[index]].AuthoredBlockCells;
                for (int cell = 0; cell < cells.Count; cell++)
                    topRow = Math.Max(topRow, cells[cell].Y + 1 - box.YMin);
            }

            return topRow;
        }

        private bool IsInsideOwnClosedBox(PieceModel piece, out int boxIndex)
        {
            int slot = board.GetSlot(piece.Id);
            boxIndex = boxBySlot[slot];
            return boxIndex >= 0 && !boxes[boxIndex].IsOpen && !hasLeftBox[slot];
        }

        private bool FitsOpenBoxCells(PieceModel piece, GridCoordinate anchor, int boxIndex)
        {
            if (IsUnderShutter(piece, anchor, boxIndex))
                return false;

            HeadlessRevealAreaData box = board.Level.Boxes[boxIndex];
            for (int index = 0; index < piece.LocalCells.Count; index++)
            {
                GridCoordinate cell = anchor.Offset(piece.LocalCells[index]);
                if (!box.Contains(cell))
                    continue;

                int hiddenSlot = hiddenSlotByCell[boxIndex][(cell.Y - box.YMin) * box.Width + cell.X - box.XMin];
                if (hiddenSlot >= 0 && !board.IsActivated(hiddenSlot) && !piece.Occupies(cell))
                    return false;
            }

            return true;
        }

        private bool IsUnderShutter(PieceModel piece, GridCoordinate anchor, int boxIndex)
        {
            HeadlessRevealAreaData box = board.Level.Boxes[boxIndex];
            int exposedYExclusive = box.YMin + GetPassableRows(boxIndex);
            for (int index = 0; index < piece.LocalCells.Count; index++)
            {
                GridCoordinate cell = anchor.Offset(piece.LocalCells[index]);
                if (box.Contains(cell) && cell.Y >= exposedYExclusive)
                    return true;
            }

            return false;
        }

        private int[] MapContentCells(HeadlessRevealAreaData box)
        {
            int[] slotByCell = new int[box.Width * box.Height];
            for (int index = 0; index < slotByCell.Length; index++)
                slotByCell[index] = -1;

            for (int index = 0; index < box.ContentSlots.Count; index++)
            {
                HeadlessPieceData piece = board.Level.Pieces[box.ContentSlots[index]];
                for (int cellIndex = 0; cellIndex < piece.LocalCells.Count; cellIndex++)
                {
                    GridCoordinate cell = piece.Anchor.Offset(piece.LocalCells[cellIndex]);
                    if (box.Contains(cell))
                        slotByCell[(cell.Y - box.YMin) * box.Width + cell.X - box.XMin] = box.ContentSlots[index];
                }
            }

            return slotByCell;
        }

        /// <summary>Exposed fine rows, rounded down to whole blocks while the Box is partly shut.</summary>
        private int GetPassableRows(int boxIndex)
        {
            HeadlessRevealAreaData box = board.Level.Boxes[boxIndex];
            int removed = boxes[boxIndex].Removed;
            if (removed >= box.TargetCount)
                return box.Height;

            int subdivisions = board.Level.Subdivisions;
            int rows = removed * box.Height / box.TargetCount;
            bool isAligned = GridReleaseSnapPlanner.IsCanonicalCoordinate(box.YMin, subdivisions);
            return isAligned && box.Height >= subdivisions ? rows / subdivisions * subdivisions : rows;
        }

        private bool IsRestingOnWall(PieceModel piece)
        {
            GravityBoardGrid grid = board.Snapshot.Grid;
            for (int index = 0; index < piece.LocalCells.Count; index++)
            {
                GridCoordinate cell = piece.GetWorldCell(index);
                GridCoordinate below = new GridCoordinate(cell.X, cell.Y - 1);
                if (grid.IsInside(below) && grid.GetCellState(below) == GridCellState.Blocked)
                    return true;
            }

            return false;
        }

        private static bool Intersects(IReadOnlyList<GridCoordinate> cells, HeadlessRevealAreaData area)
        {
            for (int index = 0; index < cells.Count; index++)
            {
                if (area.Contains(cells[index]))
                    return true;
            }

            return false;
        }

        private static bool Intersects(PieceModel piece, GridCoordinate anchor, HeadlessRevealAreaData area)
        {
            for (int index = 0; index < piece.LocalCells.Count; index++)
            {
                if (area.Contains(anchor.Offset(piece.LocalCells[index])))
                    return true;
            }

            return false;
        }
    }
}
