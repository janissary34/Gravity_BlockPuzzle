using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Scene-free reveal areas. Counterpart of RevealAreaCoordinator without
    /// its views: an area is closed, opening for one cascade, or open.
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

        internal HeadlessRevealAreas(SimulationBoardState board)
        {
            this.board = board;
            elevatorStates = new AreaState[board.Level.Elevators.Count];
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

                return board.Level.Boxes.Count > 0;
            }
        }

        /// <summary>
        /// A closed elevator lets pieces in; only while its doors open may no
        /// piece enter from outside.
        /// </summary>
        public bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor)
        {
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
