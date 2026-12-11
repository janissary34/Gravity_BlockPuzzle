using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Board rules the simulation core reads but does not own yet: piece
    /// modifiers (ice, key lock, rope), reveal areas and shredder
    /// reservations live on runtime objects. PrototypeBoard answers them.
    /// Answers must depend only on committed game state, never on
    /// animation progress.
    /// </summary>
    public interface IBoardRuleQueries
    {
        bool CanParticipateInGravity(PieceModel piece);

        bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor);

        /// <summary>
        /// True when the pieces at these anchors rest, directly or through
        /// other pieces, on a shredder reservation. Such a landing keeps its
        /// fine-cell Y instead of being trimmed to a canonical row.
        /// </summary>
        bool IsLandingSupportedByShredder(
            IReadOnlyList<PieceModel> pieces,
            IReadOnlyList<GridCoordinate> targetAnchors);

        bool CanAdmitToMapExit(PieceModel piece);

        bool IsInsideShredderLane(int fineColumn);

        bool IsShredderFineColumnFrozen(int fineColumn);

        /// <summary>
        /// Notifies the board just before the simulation core removes a
        /// leaving piece's joints so visual joint springs can transfer to it.
        /// </summary>
        void OnBeforePieceExitMap(PieceModel piece);

        /// <summary>
        /// Called right after the simulation core clears <paramref name="piece"/>
        /// from the grid and moves it to <see cref="PieceState.OpenFreefall"/>.
        /// Applies deterministic destruction counters (Ice, Box, Frozen
        /// shredder) and records consumed Keys/Scissors before the next pass.
        /// </summary>
        void OnPieceCommittedMapExit(PieceModel piece, PieceState previousState);
    }
}
