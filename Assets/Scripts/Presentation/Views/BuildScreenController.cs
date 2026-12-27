using System;
using GravityPuzzle.Config;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Infrastructure.Services;

namespace GravityPuzzle.Presentation.Views
{
    public enum BuildScreenState
    {
        Closed,
        Idle,
        Building,
        Finishing,
        Celebrating
    }

    /// <summary>
    /// Runs the build screen: a held button places blocks faster and faster, and the last
    /// block of a structure leads to a celebration and then to the next structure. Every
    /// block counts when it leaves the pile; its flight is only presentation.
    /// </summary>
    public sealed class BuildScreenController : IDisposable
    {
        private readonly BuildScreenView view;
        private readonly IPlayerBuildService build;
        private readonly HoldBuildPace pace;
        private readonly float finishDuration;
        private readonly StateMachine<BuildScreenState> state = new StateMachine<BuildScreenState>(
            BuildScreenState.Closed,
            new[]
            {
                new StateTransition<BuildScreenState>(BuildScreenState.Closed, BuildScreenState.Idle),
                new StateTransition<BuildScreenState>(BuildScreenState.Idle, BuildScreenState.Closed),
                new StateTransition<BuildScreenState>(BuildScreenState.Idle, BuildScreenState.Building),
                new StateTransition<BuildScreenState>(BuildScreenState.Building, BuildScreenState.Idle),
                new StateTransition<BuildScreenState>(BuildScreenState.Building, BuildScreenState.Finishing),
                new StateTransition<BuildScreenState>(BuildScreenState.Finishing, BuildScreenState.Celebrating),
                new StateTransition<BuildScreenState>(BuildScreenState.Celebrating, BuildScreenState.Idle)
            });

        private int finishedReward;
        private float finishTimeLeft;

        public BuildScreenController(BuildScreenView view, IPlayerBuildService build, BuildScreenConfig config)
        {
            this.view = view != null ? view : throw new ArgumentNullException(nameof(view));
            this.build = build ?? throw new ArgumentNullException(nameof(build));
            if (config == null)
                throw new ArgumentNullException(nameof(config));

            pace = new HoldBuildPace(config.StartRate, config.FullRate, config.SecondsToFullRate);
            finishDuration = config.FlightDuration + config.CelebrationDelay;
            state.Transitioned += HandleTransitioned;
            view.HoldStarted += HandleHoldStarted;
            view.HoldEnded += HandleHoldEnded;
            view.ContinuePressed += HandleContinuePressed;
            view.ClosePressed += HandleClosePressed;
            view.Ticked += HandleTicked;
        }

        public BuildScreenState State => state.Current;

        public event Action<BuildScreenState> StateChanged;
        /// <summary>The screen is on and shows its structure.</summary>
        public event Action Opened;
        /// <summary>The player left the screen.</summary>
        public event Action Closed;

        public void Open()
        {
            if (!state.TryTransition(BuildScreenState.Idle))
                return;

            view.Open();
            ShowCurrent();
            Opened?.Invoke();
        }

        public void Dispose()
        {
            build.Save();
            view.HoldStarted -= HandleHoldStarted;
            view.HoldEnded -= HandleHoldEnded;
            view.ContinuePressed -= HandleContinuePressed;
            view.ClosePressed -= HandleClosePressed;
            view.Ticked -= HandleTicked;
        }

        private void HandleTransitioned(BuildScreenState previous, BuildScreenState next)
        {
            StateChanged?.Invoke(next);
        }

        private void HandleHoldStarted()
        {
            if (build.CanBuild && state.Current == BuildScreenState.Idle && state.TryTransition(BuildScreenState.Building))
                pace.Begin();
        }

        private void HandleHoldEnded()
        {
            if (state.Current == BuildScreenState.Building && state.TryTransition(BuildScreenState.Idle))
                build.Save();
        }

        private void HandleTicked(float seconds)
        {
            if (state.Current == BuildScreenState.Building)
                PlaceBlocks(seconds);
            else if (state.Current == BuildScreenState.Finishing)
                WaitForLastBlock(seconds);
        }

        private void PlaceBlocks(float seconds)
        {
            int firstBlock = build.PlacedBlocks;
            int coinReward = build.Current.CoinReward;
            int placed = build.Place(pace.Advance(seconds), out bool isStructureFinished);
            if (placed == 0)
                return;

            view.Launch(firstBlock, placed, seconds);
            if (isStructureFinished)
            {
                finishedReward = coinReward;
                finishTimeLeft = finishDuration;
                state.TryTransition(BuildScreenState.Finishing);
                ShowBlocks();
                view.LockInput();
                return;
            }

            if (!build.CanBuild)
                HandleHoldEnded();
            ShowBlocks();
        }

        private void WaitForLastBlock(float seconds)
        {
            finishTimeLeft -= seconds;
            if (finishTimeLeft <= 0f && state.TryTransition(BuildScreenState.Celebrating))
                view.Celebrate(finishedReward);
        }

        private void HandleContinuePressed()
        {
            if (state.Current == BuildScreenState.Celebrating && state.TryTransition(BuildScreenState.Idle))
                ShowCurrent();
        }

        private void HandleClosePressed()
        {
            HandleHoldEnded();
            if (state.Current != BuildScreenState.Idle || !state.TryTransition(BuildScreenState.Closed))
                return;

            view.Close();
            Closed?.Invoke();
        }

        private void ShowCurrent()
        {
            view.Show(build.Current, build.PlacedBlocks);
            ShowBlocks();
        }

        private void ShowBlocks()
        {
            view.ShowBlocks(build.BlockBalance, build.CanBuild, build.IsEverythingBuilt);
        }
    }
}
