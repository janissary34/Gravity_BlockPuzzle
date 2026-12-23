using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class BoardOutcomeResolverTests
    {
        [Test]
        public void NullSnapshot_StaysInProgress_EvenWhenTimeExpired()
        {
            BoardOutcome outcome = BoardOutcomeResolver.Evaluate(
                snapshot: null,
                hasPendingRevealContent: false,
                undefusedBombRemoved: false,
                bombExpired: false,
                hasTimeLimit: true,
                timeRemaining: 0f,
                areVisualBodiesSettled: true);

            Assert.That(outcome.Kind, Is.EqualTo(BoardOutcomeKind.InProgress));
            Assert.That(outcome.ShouldCompleteLevel, Is.False);
            Assert.That(outcome.ShouldFailLevel, Is.False);
        }

        [Test]
        public void FinalPieceInOpenFreefall_LocksLogicalWinAndBlocksTimerExpiryFailure()
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 8);
            PieceModel cleared = CreatePiece(1, PieceState.Despawned);
            PieceModel exiting = CreatePiece(2, PieceState.OpenFreefall);
            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { cleared, exiting },
                new List<LevelBoardSnapshotIssue>());

            BoardOutcome outcome = BoardOutcomeResolver.Evaluate(
                snapshot,
                hasPendingRevealContent: false,
                undefusedBombRemoved: false,
                bombExpired: false,
                hasTimeLimit: true,
                timeRemaining: 0f,
                areVisualBodiesSettled: true);

            Assert.That(outcome.Kind, Is.EqualTo(BoardOutcomeKind.LogicallyWonPendingPresentation));
            Assert.That(outcome.IsLogicallyWon, Is.True);
            Assert.That(outcome.ShouldCompleteLevel, Is.False);
            Assert.That(outcome.ShouldFailLevel, Is.False);
            Assert.That(outcome.ActivePresentationPieceCount, Is.EqualTo(1));
        }

        [Test]
        public void AllPiecesDespawned_RequiresNoPendingRevealContentToComplete()
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 8);
            PieceModel despawned = CreatePiece(1, PieceState.Despawned);
            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { despawned },
                new List<LevelBoardSnapshotIssue>());

            BoardOutcome pendingReveal = BoardOutcomeResolver.Evaluate(
                snapshot,
                hasPendingRevealContent: true,
                undefusedBombRemoved: false,
                bombExpired: false,
                hasTimeLimit: true,
                timeRemaining: 10f,
                areVisualBodiesSettled: true);

            Assert.That(pendingReveal.Kind, Is.EqualTo(BoardOutcomeKind.InProgress));
            Assert.That(pendingReveal.IsLogicallyWon, Is.False);

            BoardOutcome ready = BoardOutcomeResolver.Evaluate(
                snapshot,
                hasPendingRevealContent: false,
                undefusedBombRemoved: false,
                bombExpired: false,
                hasTimeLimit: true,
                timeRemaining: 10f,
                areVisualBodiesSettled: true);

            Assert.That(ready.Kind, Is.EqualTo(BoardOutcomeKind.Completed));
            Assert.That(ready.ShouldCompleteLevel, Is.True);
        }

        [Test]
        public void BombHazardsAndTimerExpiry_ProduceExplicitFailureReasons()
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 8);
            PieceModel placed = CreatePiece(1, PieceState.Placed);
            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { placed },
                new List<LevelBoardSnapshotIssue>());

            BoardOutcome bombRemoved = BoardOutcomeResolver.Evaluate(
                snapshot, false, undefusedBombRemoved: true, bombExpired: false,
                hasTimeLimit: false, timeRemaining: 0f, areVisualBodiesSettled: true);
            Assert.That(bombRemoved.ShouldFailLevel, Is.True);
            Assert.That(bombRemoved.FailureReason, Is.EqualTo(BoardFailureReason.UndefusedBombRemoved));

            BoardOutcome bombTimer = BoardOutcomeResolver.Evaluate(
                snapshot, false, undefusedBombRemoved: false, bombExpired: true,
                hasTimeLimit: false, timeRemaining: 0f, areVisualBodiesSettled: true);
            Assert.That(bombTimer.ShouldFailLevel, Is.True);
            Assert.That(bombTimer.FailureReason, Is.EqualTo(BoardFailureReason.BombExpired));

            BoardOutcome timerUnsettled = BoardOutcomeResolver.Evaluate(
                snapshot, false, undefusedBombRemoved: false, bombExpired: false,
                hasTimeLimit: true, timeRemaining: 0f, areVisualBodiesSettled: false);
            Assert.That(timerUnsettled.Kind, Is.EqualTo(BoardOutcomeKind.InProgress));

            BoardOutcome timerExpired = BoardOutcomeResolver.Evaluate(
                snapshot, false, undefusedBombRemoved: false, bombExpired: false,
                hasTimeLimit: true, timeRemaining: 0f, areVisualBodiesSettled: true);
            Assert.That(timerExpired.ShouldFailLevel, Is.True);
            Assert.That(timerExpired.FailureReason, Is.EqualTo(BoardFailureReason.TimeExpired));
        }

        [Test]
        public void CountPiecesOnBoard_IgnoresPiecesAlreadyLeavingForTheShredder()
        {
            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                new GravityBoardGrid(8, 8),
                new List<PieceModel>
                {
                    CreatePiece(1, PieceState.Despawned),
                    CreatePiece(2, PieceState.OpenFreefall),
                    CreatePiece(3, PieceState.Placed)
                },
                new List<LevelBoardSnapshotIssue>());

            Assert.That(BoardOutcomeResolver.CountPiecesOnBoard(snapshot), Is.EqualTo(1));
            Assert.That(BoardOutcomeResolver.CountPiecesOnBoard(null), Is.Zero);
        }

        [Test]
        public void IsFinalRemainingPiece_AndTimerResumeValidation_MatchRules()
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 8);
            PieceModel despawned = CreatePiece(1, PieceState.Despawned);
            PieceModel final = CreatePiece(2, PieceState.OpenFreefall);
            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { despawned, final },
                new List<LevelBoardSnapshotIssue>());

            Assert.That(BoardOutcomeResolver.IsFinalRemainingPiece(snapshot, 2, hasPendingRevealContent: false), Is.True);
            Assert.That(BoardOutcomeResolver.IsFinalRemainingPiece(snapshot, 2, hasPendingRevealContent: true), Is.False);
            Assert.That(BoardOutcomeResolver.IsFinalRemainingPiece(snapshot, 1, hasPendingRevealContent: false), Is.False);

            Assert.That(
                BoardOutcomeResolver.CanResumeAfterTimerExpiry(
                    timeLimit: 30f,
                    boardFailed: true,
                    boardCleared: false,
                    gameState: GameState.Result,
                    wasTimerExpiryFailure: true,
                    timeRemaining: 0f,
                    grantSeconds: 60f),
                Is.True);

            Assert.That(
                BoardOutcomeResolver.CanResumeAfterTimerExpiry(
                    timeLimit: 30f,
                    boardFailed: true,
                    boardCleared: false,
                    gameState: GameState.Result,
                    wasTimerExpiryFailure: false,
                    timeRemaining: 0f,
                    grantSeconds: 60f),
                Is.False);
        }

        private static PieceModel CreatePiece(int id, PieceState targetState)
        {
            PieceModel model = new PieceModel(
                id,
                new GridCoordinate(0, 0),
                new GridCoordinate(0, 0),
                new List<GridCoordinate> { new GridCoordinate(0, 0) });

            if (targetState == PieceState.Placed)
                return model;

            if (targetState == PieceState.OpenFreefall)
            {
                model.TrySetState(PieceState.HandoffToPhysics);
                model.TrySetState(PieceState.OpenFreefall);
                return model;
            }

            if (targetState == PieceState.Shredding)
            {
                model.TrySetState(PieceState.Shredding);
                return model;
            }

            model.TrySetState(PieceState.Despawned);
            return model;
        }
    }
}
