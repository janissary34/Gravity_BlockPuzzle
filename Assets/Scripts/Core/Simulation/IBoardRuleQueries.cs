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
    }
}
