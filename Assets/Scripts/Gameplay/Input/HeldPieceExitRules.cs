using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Gameplay.Input
{
    /// <summary>
    /// Board rules for asking whether a piece the player is still holding could
    /// leave through the shredder. Everything is the board's own answer except
    /// admission, which must not reject the piece for being selected.
    /// </summary>
    public sealed class HeldPieceExitRules : IBoardRuleQueries
    {
        private readonly PrototypeBoard board;
        private readonly IBoardRuleQueries rules;

        public HeldPieceExitRules(PrototypeBoard board)
        {
            this.board = board;
            rules = board;
        }

        public bool CanParticipateInGravity(PieceModel piece) => rules.CanParticipateInGravity(piece);

        public bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor) =>
            rules.CanMovePiece(piece, targetAnchor);

        public bool IsLandingSupportedByShredder(
            IReadOnlyList<PieceModel> pieces,
            IReadOnlyList<GridCoordinate> targetAnchors) =>
            rules.IsLandingSupportedByShredder(pieces, targetAnchors);

        public bool CanAdmitToMapExit(PieceModel piece) => board.CanAdmitHeldPieceToMapExit(piece);

        public bool IsInsideShredderLane(int fineColumn) => rules.IsInsideShredderLane(fineColumn);

        public bool IsShredderFineColumnFrozen(int fineColumn) => rules.IsShredderFineColumnFrozen(fineColumn);

        public void OnBeforePieceExitMap(PieceModel piece) { }

        public void OnPieceCommittedMapExit(PieceModel piece, PieceState previousState) { }
    }
}
