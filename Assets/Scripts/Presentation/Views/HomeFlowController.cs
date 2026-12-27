using System;
using GravityPuzzle.Core.StateMachine;

namespace GravityPuzzle.Presentation.Views
{
    public enum HomeFlowState
    {
        Entering,
        Collecting,
        Idle,
        Building,
        OutOfLives,
        Leaving
    }

    /// <summary>
    /// Owns what the Home screen reacts to: nothing while the loading cover is still
    /// opening, then the rewards of the won level, then the build screen as often as the
    /// player likes and one press of the play button, which needs a life. The rewards are already saved, so
    /// either press cuts their collection short.
    /// </summary>
    public sealed class HomeFlowController : IDisposable
    {
        private readonly HomeScreenView view;
        private readonly HomeRewardCollectView collectView;
        private readonly Action startLevel;
        private readonly Action openBuildScreen;
        private readonly Func<bool> hasLife;
        private readonly Action showOutOfLives;
        private readonly StateMachine<HomeFlowState> state = new StateMachine<HomeFlowState>(
            HomeFlowState.Entering,
            new[]
            {
                new StateTransition<HomeFlowState>(HomeFlowState.Entering, HomeFlowState.Collecting),
                new StateTransition<HomeFlowState>(HomeFlowState.Entering, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Collecting, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Idle, HomeFlowState.Building),
                new StateTransition<HomeFlowState>(HomeFlowState.Building, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Idle, HomeFlowState.OutOfLives),
                new StateTransition<HomeFlowState>(HomeFlowState.OutOfLives, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Idle, HomeFlowState.Leaving)
            });

        public HomeFlowController(
            HomeScreenView view,
            HomeRewardCollectView collectView,
            Action startLevel,
            Action openBuildScreen,
            Func<bool> hasLife,
            Action showOutOfLives)
        {
            this.view = view != null ? view : throw new ArgumentNullException(nameof(view));
            this.collectView = collectView != null
                ? collectView
                : throw new ArgumentNullException(nameof(collectView));
            this.startLevel = startLevel ?? throw new ArgumentNullException(nameof(startLevel));
            this.openBuildScreen = openBuildScreen ?? throw new ArgumentNullException(nameof(openBuildScreen));
            this.hasLife = hasLife ?? throw new ArgumentNullException(nameof(hasLife));
            this.showOutOfLives = showOutOfLives ?? throw new ArgumentNullException(nameof(showOutOfLives));
            state.Transitioned += HandleTransitioned;
            view.PlayPressed += HandlePlayPressed;
            view.BuildPressed += HandleBuildPressed;
            collectView.Finished += HandleCollectFinished;
        }

        public HomeFlowState State => state.Current;
        /// <summary>True while a tutorial still leads the player somewhere else.</summary>
        public bool IsPlayLocked { get; set; }

        public event Action<HomeFlowState> StateChanged;

        /// <summary>The screen is fully visible.</summary>
        public void CompleteEntrance()
        {
            if (!collectView.HasReward)
                state.TryTransition(HomeFlowState.Idle);
            else if (state.TryTransition(HomeFlowState.Collecting))
                collectView.Play();
        }

        /// <summary>The player came back from the build screen or from the out of lives popup.</summary>
        public void ReturnToIdle()
        {
            state.TryTransition(HomeFlowState.Idle);
        }

        public void Dispose()
        {
            view.PlayPressed -= HandlePlayPressed;
            view.BuildPressed -= HandleBuildPressed;
            collectView.Finished -= HandleCollectFinished;
        }

        private void HandleTransitioned(HomeFlowState previous, HomeFlowState next)
        {
            StateChanged?.Invoke(next);
        }

        private void HandleCollectFinished()
        {
            state.TryTransition(HomeFlowState.Idle);
        }

        private void HandlePlayPressed()
        {
            // Becoming idle can start the tutorial, so the lock is asked last.
            if (!TryBecomeIdle() || IsPlayLocked)
                return;

            if (!hasLife())
            {
                state.TryTransition(HomeFlowState.OutOfLives);
                showOutOfLives();
            }
            else if (state.TryTransition(HomeFlowState.Leaving))
            {
                startLevel();
            }
        }

        private void HandleBuildPressed()
        {
            if (TryBecomeIdle() && state.TryTransition(HomeFlowState.Building))
                openBuildScreen();
        }

        private bool TryBecomeIdle()
        {
            if (state.Current == HomeFlowState.Collecting)
                collectView.Finish();
            return state.Current == HomeFlowState.Idle;
        }
    }
}
