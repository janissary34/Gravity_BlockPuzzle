using System;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Watches the board and lights the shredder wheels while exactly one piece
    /// is left on it. A pure observer: it reads board state on board events and
    /// never changes it. A level that starts with a single piece gets no invite.
    /// </summary>
    public sealed class FinalPieceInvitePresenter : IDisposable
    {
        private readonly PrototypeBoard board;
        private readonly BlockShredder shredder;
        private bool hadSeveralPieces;

        public FinalPieceInvitePresenter(PrototypeBoard board, BlockShredder shredder)
        {
            this.board = board ?? throw new ArgumentNullException(nameof(board));
            this.shredder = shredder ?? throw new ArgumentNullException(nameof(shredder));
            board.BoardOccupancyChanged += Refresh;
            board.PieceStateChanged += HandlePieceStateChanged;
            board.GameStateChanged += HandleGameStateChanged;
        }

        public void Dispose()
        {
            board.BoardOccupancyChanged -= Refresh;
            board.PieceStateChanged -= HandlePieceStateChanged;
            board.GameStateChanged -= HandleGameStateChanged;
        }

        private void HandlePieceStateChanged(int pieceId, PieceState previous, PieceState next) => Refresh();

        private void HandleGameStateChanged(GameState previous, GameState next) => Refresh();

        private void Refresh()
        {
            int count = board.PiecesOnBoardCount;
            bool revealPending = board.HasPendingRevealContent;
            hadSeveralPieces |= count > 1 || revealPending;
            if (shredder != null)
                shredder.SetFinalPieceInvite(
                    hadSeveralPieces && count == 1 && !revealPending && board.IsLevelRunning);
        }
    }
}
