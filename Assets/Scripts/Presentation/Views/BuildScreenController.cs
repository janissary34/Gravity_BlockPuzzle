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
        Celebrating,
        /// <summary>The finished toy also filled its shelf.</summary>
        CelebratingShelf
    }

    /// <summary>
    /// Runs the build screen: a held button places blocks faster and faster, and the last
    /// block of a structure leads to a celebration, to a second one when it filled a shelf
    /// of the toy shop, and then to the next structure. Every block counts when it
    /// leaves the pile; its flight is only presentation.
    /// </summary>
    public sealed class BuildScreenController : IDisposable
    {
        private readonly BuildScreenView view;
        private readonly IPlayerBuildService build;
        private readonly BuildStructureCatalog catalog;
        private readonly ToyShelves shelves;
        private readonly ToyShelfCelebrationView shelfCelebration;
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
                new StateTransition<BuildScreenState>(BuildScreenState.Celebrating, BuildScreenState.Idle),
                new StateTransition<BuildScreenState>(BuildScreenState.Celebrating, BuildScreenState.CelebratingShelf),
                new StateTransition<BuildScreenState>(BuildScreenState.CelebratingShelf, BuildScreenState.Idle)
            });

        private int finishedReward;
        private float finishTimeLeft;

        /// <param name="shelfCelebration">Null goes on to the next structure without celebrating a full shelf.</param>
        public BuildScreenController(
            BuildScreenView view, IPlayerBuildService build, BuildScreenConfig config,
            BuildStructureCatalog catalog, ToyShelves shelves, ToyShelfCelebrationView shelfCelebration)
        {
            this.view = view != null ? view : throw new ArgumentNullException(nameof(view));
            this.build = build ?? throw new ArgumentNullException(nameof(build));
            if (config == null)
                throw new ArgumentNullException(nameof(config));
            this.catalog = catalog != null ? catalog : throw new ArgumentNullException(nameof(catalog));
            this.shelves = shelves ?? throw new ArgumentNullException(nameof(shelves));
            this.shelfCelebration = shelfCelebration;

            pace = new HoldBuildPace(config.StartRate, config.FullRate, config.SecondsToFullRate);
            finishDuration = config.FlightDuration + config.CelebrationDelay;
            state.Transitioned += HandleTransitioned;
            view.HoldStarted += HandleHoldStarted;
            view.HoldEnded += HandleHoldEnded;
            view.ContinuePressed += HandleContinuePressed;
            view.ClosePressed += HandleClosePressed;
            view.Ticked += HandleTicked;
            if (shelfCelebration != null)
                shelfCelebration.ContinuePressed += HandleShelfContinuePressed;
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
            if (shelfCelebration != null)
                shelfCelebration.ContinuePressed -= HandleShelfContinuePressed;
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
            if (state.Current != BuildScreenState.Celebrating)
                return;

            int built = build.FinishedStructures;
            ToyShelf full = shelfCelebration != null ? shelves.FindJustFilled(built) : null;
            if (full == null)
            {
                if (state.TryTransition(BuildScreenState.Idle))
                    ShowCurrent();
            }
            else if (state.TryTransition(BuildScreenState.CelebratingShelf))
            {
                shelfCelebration.Open(full, shelves.FindCurrent(built), catalog, built);
            }
        }

        private void HandleShelfContinuePressed()
        {
            if (state.Current != BuildScreenState.CelebratingShelf || !state.TryTransition(BuildScreenState.Idle))
                return;

            shelfCelebration.Close();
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
