using System;
using GravityPuzzle.Core.StateMachine;

namespace GravityPuzzle.Presentation.Views
{
    public enum HomeFlowState
    {
        Entering,
        Collecting,
        Idle,
        Leaving
    }

    /// <summary>
    /// Owns what the Home screen reacts to: nothing while the loading cover is still
    /// opening, then the rewards of the won level, then one press of the play button.
    /// The rewards are already saved; pressing play cuts their collection short.
    /// </summary>
    public sealed class HomeFlowController : IDisposable
    {
        private readonly HomeScreenView view;
        private readonly HomeRewardCollectView collectView;
        private readonly Action startLevel;
        private readonly StateMachine<HomeFlowState> state = new StateMachine<HomeFlowState>(
            HomeFlowState.Entering,
            new[]
            {
                new StateTransition<HomeFlowState>(HomeFlowState.Entering, HomeFlowState.Collecting),
                new StateTransition<HomeFlowState>(HomeFlowState.Entering, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Collecting, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Idle, HomeFlowState.Leaving)
            });

        public HomeFlowController(HomeScreenView view, HomeRewardCollectView collectView, Action startLevel)
        {
            this.view = view != null ? view : throw new ArgumentNullException(nameof(view));
            this.collectView = collectView != null
                ? collectView
                : throw new ArgumentNullException(nameof(collectView));
            this.startLevel = startLevel ?? throw new ArgumentNullException(nameof(startLevel));
            view.PlayPressed += HandlePlayPressed;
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

        public void Dispose()
        {
            view.PlayPressed -= HandlePlayPressed;
            collectView.Finished -= HandleCollectFinished;
        }

        private void HandleCollectFinished()
        {
            state.TryTransition(HomeFlowState.Idle);
        }

        private void HandlePlayPressed()
        {
            if (state.Current == HomeFlowState.Entering || state.Current == HomeFlowState.Leaving)
                return;

            if (state.Current == HomeFlowState.Collecting)
                collectView.Finish();
            if (state.TryTransition(HomeFlowState.Leaving))
                startLevel();
        }
    }
}
