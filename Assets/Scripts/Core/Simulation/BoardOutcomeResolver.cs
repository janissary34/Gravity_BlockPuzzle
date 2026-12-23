using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    public enum BoardOutcomeKind
    {
        InProgress,
        LogicallyWonPendingPresentation,
        Completed,
        Failed
    }

    public enum BoardFailureReason
    {
        None,
        UndefusedBombRemoved,
        BombExpired,
        TimeExpired
    }

    public readonly struct BoardOutcome
    {
        public BoardOutcomeKind Kind { get; }
        public BoardFailureReason FailureReason { get; }
        public int RemainingPlayablePieceCount { get; }
        public int ActivePresentationPieceCount { get; }

        public bool IsLogicallyWon =>
            Kind == BoardOutcomeKind.LogicallyWonPendingPresentation ||
            Kind == BoardOutcomeKind.Completed;

        public bool ShouldCompleteLevel => Kind == BoardOutcomeKind.Completed;
        public bool ShouldFailLevel => Kind == BoardOutcomeKind.Failed;

        public BoardOutcome(
            BoardOutcomeKind kind,
            BoardFailureReason failureReason,
            int remainingPlayablePieceCount,
            int activePresentationPieceCount)
        {
            Kind = kind;
            FailureReason = failureReason;
            RemainingPlayablePieceCount = remainingPlayablePieceCount;
            ActivePresentationPieceCount = activePresentationPieceCount;
        }
    }

    /// <summary>
    /// Evaluates authoritative win and failure conditions from the committed
    /// snapshot, reveal state, and explicit external hazard signals. Presentation
    /// feeds never block logical win, and timer expiry cannot override a board
    /// whose playable pieces have already exited cleanly.
    /// </summary>
    public static class BoardOutcomeResolver
    {
        public static BoardOutcome Evaluate(
            LevelBoardSnapshot snapshot,
            bool hasPendingRevealContent,
            bool undefusedBombRemoved,
            bool bombExpired,
            bool hasTimeLimit,
            float timeRemaining,
            bool areVisualBodiesSettled,
            bool outcomeLockedForShredder = false)
        {
            if (undefusedBombRemoved)
                return new BoardOutcome(BoardOutcomeKind.Failed, BoardFailureReason.UndefusedBombRemoved, 0, 0);

            if (bombExpired)
                return new BoardOutcome(BoardOutcomeKind.Failed, BoardFailureReason.BombExpired, 0, 0);

            if (snapshot == null)
                return new BoardOutcome(BoardOutcomeKind.InProgress, BoardFailureReason.None, 0, 0);

            int playableCount = 0;
            int presentationCount = 0;
            IReadOnlyList<PieceModel> models = snapshot.Pieces;
            for (int index = 0; index < models.Count; index++)
            {
                PieceModel model = models[index];
                if (model == null)
                    continue;

                if (model.State == PieceState.Despawned)
                    continue;

                if (model.State == PieceState.OpenFreefall || model.State == PieceState.Shredding)
                    presentationCount++;
                else
                    playableCount++;
            }

            if (playableCount == 0 && !hasPendingRevealContent)
            {
                BoardOutcomeKind winKind = presentationCount == 0
                    ? BoardOutcomeKind.Completed
                    : BoardOutcomeKind.LogicallyWonPendingPresentation;
                return new BoardOutcome(winKind, BoardFailureReason.None, 0, presentationCount);
            }

            if (hasTimeLimit && timeRemaining <= 0f && !outcomeLockedForShredder && areVisualBodiesSettled)
            {
                return new BoardOutcome(
                    BoardOutcomeKind.Failed,
                    BoardFailureReason.TimeExpired,
                    playableCount,
                    presentationCount);
            }

            return new BoardOutcome(
                BoardOutcomeKind.InProgress,
                BoardFailureReason.None,
                playableCount,
                presentationCount);
        }

        public static bool HasRemainingDespawnablePieces(LevelBoardSnapshot snapshot)
        {
            if (snapshot == null)
                return true;

            IReadOnlyList<PieceModel> models = snapshot.Pieces;
            for (int index = 0; index < models.Count; index++)
            {
                PieceModel model = models[index];
                if (model != null && model.State != PieceState.Despawned)
                    return true;
            }

            return false;
        }

        /// <summary>Counts pieces that have not left the board for the shredder yet.</summary>
        public static int CountPiecesOnBoard(LevelBoardSnapshot snapshot)
        {
            if (snapshot == null)
                return 0;

            int count = 0;
            IReadOnlyList<PieceModel> models = snapshot.Pieces;
            for (int index = 0; index < models.Count; index++)
            {
                PieceModel model = models[index];
                if (model != null &&
                    model.State != PieceState.HandoffToPhysics &&
                    model.State != PieceState.OpenFreefall &&
                    model.State != PieceState.Shredding &&
                    model.State != PieceState.Despawned)
                    count++;
            }

            return count;
        }

        public static bool IsFinalRemainingPiece(
            LevelBoardSnapshot snapshot,
            int candidatePieceId,
            bool hasPendingRevealContent)
        {
            if (snapshot == null || hasPendingRevealContent)
                return false;

            IReadOnlyList<PieceModel> models = snapshot.Pieces;
            bool foundCandidate = false;
            for (int index = 0; index < models.Count; index++)
            {
                PieceModel model = models[index];
                if (model == null)
                    continue;

                if (model.Id == candidatePieceId)
                {
                    foundCandidate = true;
                    continue;
                }

                if (model.State != PieceState.Despawned)
                    return false;
            }

            return foundCandidate;
        }

        public static bool CanResumeAfterTimerExpiry(
            float timeLimit,
            bool boardFailed,
            bool boardCleared,
            GameState gameState,
            bool wasTimerExpiryFailure,
            float timeRemaining,
            float grantSeconds)
        {
            return grantSeconds > 0f &&
                   timeLimit > 0f &&
                   boardFailed &&
                   !boardCleared &&
                   gameState == GameState.Result &&
                   wasTimerExpiryFailure &&
                   timeRemaining <= 0f;
        }
    }
}
