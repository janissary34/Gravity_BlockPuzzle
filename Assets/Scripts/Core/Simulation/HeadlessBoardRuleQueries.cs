using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Board rules answered from a <see cref="SimulationBoardState"/> alone.
    /// It is the scene-free counterpart of the rules PrototypeBoard answers
    /// from runtime objects and must stay in step with them.
    /// </summary>
    public sealed class HeadlessBoardRuleQueries : IBoardRuleQueries
    {
        private readonly SimulationBoardState state;
        private int uncountedExits;

        public HeadlessBoardRuleQueries(SimulationBoardState state)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
        }

        /// <summary>
        /// Holds ice and Box counters back until the running cascade has ended:
        /// the latest moment the game could count an exit, where the default is
        /// the earliest. A move list that wins under both does not hang on it.
        /// </summary>
        public bool CountsExitsAfterCascade { get; set; }

        /// <summary>
        /// True when the player may pick this piece up. Combined blocks need
        /// this for every member; see <see cref="HeadlessBoardSimulator.CanBeginDrag"/>.
        /// </summary>
        public bool CanBeginInteraction(PieceModel piece)
        {
            return piece != null && piece.IsOnBoard && piece.State == PieceState.Placed &&
                   !state.IsMovementLocked(piece.Id) &&
                   state.RevealAreas.CanBeginInteraction(piece);
        }

        public bool CanParticipateInGravity(PieceModel piece)
        {
            return piece != null && !state.IsMovementLocked(piece.Id) &&
                   state.RevealAreas.CanParticipateInGravity(piece);
        }

        public bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor)
        {
            return piece != null && !state.IsMovementLocked(piece.Id) &&
                   state.RevealAreas.CanMovePiece(piece, targetAnchor);
        }

        /// <summary>
        /// Always false: a leaving piece has no body here, so its cells are free
        /// at once and nothing can rest on a shredder reservation (ADR-011).
        /// </summary>
        public bool IsLandingSupportedByShredder(
            IReadOnlyList<PieceModel> pieces,
            IReadOnlyList<GridCoordinate> targetAnchors)
        {
            return false;
        }

        public bool CanAdmitToMapExit(PieceModel piece)
        {
            return CanParticipateInGravity(piece);
        }

        /// <summary>The shredder spans every board column; walls close columns on the grid.</summary>
        public bool IsInsideShredderLane(int fineColumn)
        {
            return fineColumn >= 0 && fineColumn < state.Level.FineColumns;
        }

        public bool IsShredderFineColumnFrozen(int fineColumn)
        {
            return state.IsShredderFrozen(fineColumn);
        }

        public void OnBeforePieceExitMap(PieceModel piece)
        {
        }

        /// <summary>
        /// Counters advance at the exit itself, so thawed ice and exposed
        /// Box content join the same cascade. The game applies both later, when
        /// the piece reaches the cutter and the shutter moves; the difference is a solver decision (Docs/SolverHandoff.md).
        /// </summary>
        public void OnPieceCommittedMapExit(PieceModel piece, PieceState previousState)
        {
            state.ConsumeLink(state.GetPieceData(piece.Id).ReleasesLink);
            uncountedExits++;
            if (!CountsExitsAfterCascade)
                CountExits();
        }

        /// <summary>Lowers the ice and Box counters by the exits that still wait. Returns true when there were any.</summary>
        internal bool CountExits()
        {
            bool any = uncountedExits > 0;
            for (; uncountedExits > 0; uncountedExits--)
            {
                state.DestroyedPieceCount++;
                state.RevealAreas.NotifyPieceExited();
            }

            return any;
        }
    }
}
