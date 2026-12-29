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
        /// <summary>The screen grows out of the medallion on Home and takes no input yet.</summary>
        Opening,
        Idle,
        Building,
        /// <summary>The last block the player had is on its way; the screen closes after it.</summary>
        RunningOut,
        Finishing,
        Celebrating,
        /// <summary>The finished toy also filled its shelf.</summary>
        CelebratingShelf
    }

    /// <summary>
    /// Runs the build screen: a held button places blocks faster and faster, and the last
    /// block of a structure leads to a celebration, to a second one when it filled a shelf
    /// of the toy shop, and then to the next structure. Without blocks left the screen
    /// closes by itself. Every block counts when it leaves the pile; its flight is only
    /// presentation.
    /// </summary>
    public sealed class BuildScreenController : IDisposable
    {
        // A slow first frame must not skip the growing.
        private const float LongestOpenStep = 1f / 30f;

        private readonly BuildScreenView view;
        private readonly IPlayerBuildService build;
        private readonly BuildStructureCatalog catalog;
        private readonly ToyShelves shelves;
        private readonly ToyShelfCelebrationView shelfCelebration;
        private readonly HoldBuildPace pace;
        private readonly float openDuration;
        private readonly float finishDuration;
        private readonly float runOutDuration;
        private readonly float tapOutsideDelay;
        private readonly bool leavesWithoutBlocks;
        private readonly bool leavesOnTapOutside;
        private readonly StateMachine<BuildScreenState> state = new StateMachine<BuildScreenState>(
            BuildScreenState.Closed,
            new[]
            {
                new StateTransition<BuildScreenState>(BuildScreenState.Closed, BuildScreenState.Opening),
                new StateTransition<BuildScreenState>(BuildScreenState.Opening, BuildScreenState.Idle),
                new StateTransition<BuildScreenState>(BuildScreenState.Idle, BuildScreenState.Closed),
                new StateTransition<BuildScreenState>(BuildScreenState.Idle, BuildScreenState.Building),
                new StateTransition<BuildScreenState>(BuildScreenState.Building, BuildScreenState.Idle),
                new StateTransition<BuildScreenState>(BuildScreenState.Building, BuildScreenState.Finishing),
                new StateTransition<BuildScreenState>(BuildScreenState.Building, BuildScreenState.RunningOut),
                new StateTransition<BuildScreenState>(BuildScreenState.RunningOut, BuildScreenState.Closed),
                new StateTransition<BuildScreenState>(BuildScreenState.Finishing, BuildScreenState.Celebrating),
                new StateTransition<BuildScreenState>(BuildScreenState.Celebrating, BuildScreenState.Idle),
                new StateTransition<BuildScreenState>(BuildScreenState.Celebrating, BuildScreenState.Closed),
                new StateTransition<BuildScreenState>(BuildScreenState.Celebrating, BuildScreenState.CelebratingShelf),
                new StateTransition<BuildScreenState>(BuildScreenState.CelebratingShelf, BuildScreenState.Idle),
                new StateTransition<BuildScreenState>(BuildScreenState.CelebratingShelf, BuildScreenState.Closed)
            });

        private int finishedReward;
        private float lastBlockTimeLeft;
        private float shownSeconds;
        private float openedSeconds;
        private bool isHolding;

        /// <param name="shelfCelebration">Null goes on to the next structure without celebrating a full shelf.</param>
        /// <param name="leavesWithoutBlocks">Closes the screen when the last block was placed.</param>
        /// <param name="leavesOnTapOutside">Closes the screen on a tap beside its controls, like the close button.</param>
        public BuildScreenController(
            BuildScreenView view, IPlayerBuildService build, BuildScreenConfig config,
            BuildStructureCatalog catalog, ToyShelves shelves, ToyShelfCelebrationView shelfCelebration,
            bool leavesWithoutBlocks, bool leavesOnTapOutside)
        {
            this.view = view != null ? view : throw new ArgumentNullException(nameof(view));
            this.build = build ?? throw new ArgumentNullException(nameof(build));
            if (config == null)
                throw new ArgumentNullException(nameof(config));
            this.catalog = catalog != null ? catalog : throw new ArgumentNullException(nameof(catalog));
            this.shelves = shelves ?? throw new ArgumentNullException(nameof(shelves));
            this.shelfCelebration = shelfCelebration;
            this.leavesWithoutBlocks = leavesWithoutBlocks;
            this.leavesOnTapOutside = leavesOnTapOutside;

            pace = new HoldBuildPace(config.StartRate, config.FullRate, config.SecondsToFullRate);
            openDuration = config.OpenDuration;
            finishDuration = config.FlightDuration + config.CelebrationDelay;
            runOutDuration = config.FlightDuration + config.RunOutDelay;
            tapOutsideDelay = config.TapOutsideDelay;
            state.Transitioned += HandleTransitioned;
            view.HoldStarted += HandleHoldStarted;
            view.HoldEnded += HandleHoldEnded;
            view.ContinuePressed += HandleContinuePressed;
            view.ClosePressed += HandleClosePressed;
            view.OutsideTapped += HandleOutsideTapped;
            view.PlayPressed += HandlePlayPressed;
            view.Ticked += HandleTicked;
            if (shelfCelebration != null)
                shelfCelebration.ContinuePressed += HandleShelfContinuePressed;
        }

        public BuildScreenState State => state.Current;

        public event Action<BuildScreenState> StateChanged;
        /// <summary>The screen is fully open and takes input.</summary>
        public event Action Opened;
        /// <summary>The player left the screen.</summary>
        public event Action Closed;
        /// <summary>The player left the screen, after <see cref="Closed"/>, to play the next level.</summary>
        public event Action PlayRequested;

        public void Open()
        {
            if (!state.TryTransition(BuildScreenState.Opening))
                return;

            openedSeconds = 0f;
            view.Open();
            // The structure grows with the screen, so it only pops in without that.
            ShowCurrent(openDuration <= 0f);
            if (openDuration <= 0f)
                FinishOpening();
        }

        public void Dispose()
        {
            build.Save();
            view.HoldStarted -= HandleHoldStarted;
            view.HoldEnded -= HandleHoldEnded;
            view.ContinuePressed -= HandleContinuePressed;
            view.ClosePressed -= HandleClosePressed;
            view.OutsideTapped -= HandleOutsideTapped;
            view.PlayPressed -= HandlePlayPressed;
            view.Ticked -= HandleTicked;
            if (shelfCelebration != null)
                shelfCelebration.ContinuePressed -= HandleShelfContinuePressed;
        }

        private void HandleTransitioned(BuildScreenState previous, BuildScreenState next)
        {
            StateChanged?.Invoke(next);
        }

        private void Grow(float seconds)
        {
            openedSeconds += Math.Min(seconds, LongestOpenStep);
            if (openedSeconds < openDuration)
                view.ShowOpening(openedSeconds / openDuration);
            else
                FinishOpening();
        }

        private void FinishOpening()
        {
            view.ShowOpening(1f);
            state.TryTransition(BuildScreenState.Idle);
            Opened?.Invoke();
            // The player may have been faster than the screen.
            if (isHolding)
                StartBuilding();
        }

        private void HandleHoldStarted()
        {
            isHolding = true;
            StartBuilding();
        }

        private void HandleHoldEnded()
        {
            isHolding = false;
            StopBuilding();
        }

        private void StartBuilding()
        {
            if (build.CanBuild && state.Current == BuildScreenState.Idle && state.TryTransition(BuildScreenState.Building))
                pace.Begin();
        }

        private void StopBuilding()
        {
            if (state.Current == BuildScreenState.Building && state.TryTransition(BuildScreenState.Idle))
                build.Save();
        }

        private void HandleTicked(float seconds)
        {
            shownSeconds += seconds;
            if (state.Current == BuildScreenState.Opening)
                Grow(seconds);
            else if (state.Current == BuildScreenState.Building)
                PlaceBlocks(seconds);
            else if (state.Current == BuildScreenState.Finishing || state.Current == BuildScreenState.RunningOut)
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
                WaitWithoutInput(BuildScreenState.Finishing, finishDuration);
            }
            else if (build.CanBuild)
            {
                ShowBlocks();
            }
            else if (leavesWithoutBlocks)
            {
                build.Save();
                WaitWithoutInput(BuildScreenState.RunningOut, runOutDuration);
            }
            else
            {
                StopBuilding();
                ShowBlocks();
            }
        }

        private void WaitWithoutInput(BuildScreenState next, float duration)
        {
            lastBlockTimeLeft = duration;
            state.TryTransition(next);
            ShowBlocks();
            view.LockInput();
        }

        private void WaitForLastBlock(float seconds)
        {
            lastBlockTimeLeft -= seconds;
            if (lastBlockTimeLeft > 0f)
                return;

            if (state.Current == BuildScreenState.RunningOut)
                Leave();
            else if (state.TryTransition(BuildScreenState.Celebrating))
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
                GoOnAfterCelebration();
            }
            else if (state.TryTransition(BuildScreenState.CelebratingShelf))
            {
                shelfCelebration.Open(full, shelves.FindCurrent(built), catalog, built);
            }
        }

        private void HandleShelfContinuePressed()
        {
            if (state.Current != BuildScreenState.CelebratingShelf)
                return;

            shelfCelebration.Close();
            GoOnAfterCelebration();
        }

        private void GoOnAfterCelebration()
        {
            if (leavesWithoutBlocks && !build.CanBuild)
                Leave();
            else if (state.TryTransition(BuildScreenState.Idle))
                ShowCurrent(true);
        }

        private void HandleClosePressed()
        {
            StopBuilding();
            if (state.Current == BuildScreenState.Idle)
                Leave();
        }

        private void HandlePlayPressed()
        {
            if (state.Current != BuildScreenState.Idle)
                return;

            Leave();
            PlayRequested?.Invoke();
        }

        private void HandleOutsideTapped()
        {
            // A second finger must not end a hold, and the tap that opened the screen may be a double one.
            if (leavesOnTapOutside && state.Current == BuildScreenState.Idle && shownSeconds >= tapOutsideDelay)
                Leave();
        }

        private void Leave()
        {
            if (!state.TryTransition(BuildScreenState.Closed))
                return;

            view.Close();
            Closed?.Invoke();
        }

        private void ShowCurrent(bool popsIn)
        {
            shownSeconds = 0f;
            view.Show(build.Current, build.PlacedBlocks, popsIn);
            ShowBlocks();
        }

        private void ShowBlocks()
        {
            view.ShowBlocks(build.BlockBalance, build.CanBuild, build.IsEverythingBuilt);
        }
    }
}
