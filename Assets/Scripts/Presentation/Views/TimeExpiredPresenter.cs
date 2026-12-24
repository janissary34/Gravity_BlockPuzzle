using System;
using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Core.StateMachine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Shows that time ran out: the shredder wheels run down and the board
    /// darkens before the continue panel, and both return if the player
    /// continues. A pure observer of the board; the board owns the panel delay.
    /// </summary>
    public sealed class TimeExpiredPresenter : IDisposable
    {
        private readonly PrototypeBoard board;
        private readonly BoosterTargetingPresentation boardDimmer;
        private readonly TweenConfig config;
        private bool isShown;

        public TimeExpiredPresenter(PrototypeBoard board, BoosterTargetingPresentation boardDimmer, TweenConfig config)
        {
            this.board = board ?? throw new ArgumentNullException(nameof(board));
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            this.boardDimmer = boardDimmer;
            board.LevelFailed += HandleLevelFailed;
            board.GameStateChanged += HandleGameStateChanged;
        }

        public void Dispose()
        {
            board.LevelFailed -= HandleLevelFailed;
            board.GameStateChanged -= HandleGameStateChanged;
        }

        private void HandleLevelFailed()
        {
            if (board.WasTimerExpiryFailure)
                SetShown(true);
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            if (next == GameState.Playing)
                SetShown(false);
        }

        private void SetShown(bool shown)
        {
            if (isShown == shown)
                return;

            isShown = shown;
            IReadOnlyList<ShredderWheel> wheels = ShredderWheel.ActiveWheels;
            for (int index = 0; index < wheels.Count; index++)
                wheels[index].SetStopped(shown, config.TimeExpiredWheelStopSeconds);

            if (boardDimmer != null)
                boardDimmer.SetBoardDim(shown, config.TimeExpiredBoardDimAlpha, config.TimeExpiredBoardDimSeconds);
        }
    }
}
