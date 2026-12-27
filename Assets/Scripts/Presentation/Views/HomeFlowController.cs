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
        Leaving
    }

    /// <summary>
    /// Owns what the Home screen reacts to: nothing while the loading cover is still
    /// opening, then the rewards of the won level, then the build screen as often as the
    /// player likes and one press of the play button. The rewards are already saved, so
    /// either press cuts their collection short.
    /// </summary>
    public sealed class HomeFlowController : IDisposable
    {
        private readonly HomeScreenView view;
        private readonly HomeRewardCollectView collectView;
        private readonly Action startLevel;
        private readonly Action openBuildScreen;
        private readonly StateMachine<HomeFlowState> state = new StateMachine<HomeFlowState>(
            HomeFlowState.Entering,
            new[]
            {
                new StateTransition<HomeFlowState>(HomeFlowState.Entering, HomeFlowState.Collecting),
                new StateTransition<HomeFlowState>(HomeFlowState.Entering, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Collecting, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Idle, HomeFlowState.Building),
                new StateTransition<HomeFlowState>(HomeFlowState.Building, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Idle, HomeFlowState.Leaving)
            });

        public HomeFlowController(
            HomeScreenView view, HomeRewardCollectView collectView, Action startLevel, Action openBuildScreen)
        {
            this.view = view != null ? view : throw new ArgumentNullException(nameof(view));
            this.collectView = collectView != null
                ? collectView
                : throw new ArgumentNullException(nameof(collectView));
            this.startLevel = startLevel ?? throw new ArgumentNullException(nameof(startLevel));
            this.openBuildScreen = openBuildScreen ?? throw new ArgumentNullException(nameof(openBuildScreen));
            view.PlayPressed += HandlePlayPressed;
            view.BuildPressed += HandleBuildPressed;
            collectView.Finished += HandleCollectFinished;
        }

        public HomeFlowState State => state.Current;

        /// <summary>The screen is fully visible.</summary>
        public void CompleteEntrance()
        {
            if (!collectView.HasReward)
                state.TryTransition(HomeFlowState.Idle);
            else if (state.TryTransition(HomeFlowState.Collecting))
                collectView.Play();
        }

        /// <summary>The player came back from the build screen.</summary>
        public void CompleteBuilding()
        {
            state.TryTransition(HomeFlowState.Idle);
        }

        public void Dispose()
        {
            view.PlayPressed -= HandlePlayPressed;
            view.BuildPressed -= HandleBuildPressed;
            collectView.Finished -= HandleCollectFinished;
        }

        private void HandleCollectFinished()
        {
            state.TryTransition(HomeFlowState.Idle);
        }

        private void HandlePlayPressed()
        {
            if (TryBecomeIdle() && state.TryTransition(HomeFlowState.Leaving))
                startLevel();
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
