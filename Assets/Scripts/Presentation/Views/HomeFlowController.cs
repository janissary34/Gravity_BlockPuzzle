using System;
using GravityPuzzle.Core.StateMachine;

namespace GravityPuzzle.Presentation.Views
{
    public enum HomeFlowState
    {
        Entering,
        Idle,
        Leaving
    }

    /// <summary>
    /// Owns what the Home screen reacts to: nothing while the loading cover is still
    /// opening, then one press of the play button.
    /// </summary>
    public sealed class HomeFlowController : IDisposable
    {
        private readonly HomeScreenView view;
        private readonly Action startLevel;
        private readonly StateMachine<HomeFlowState> state = new StateMachine<HomeFlowState>(
            HomeFlowState.Entering,
            new[]
            {
                new StateTransition<HomeFlowState>(HomeFlowState.Entering, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Idle, HomeFlowState.Leaving)
            });

        public HomeFlowController(HomeScreenView view, Action startLevel)
        {
            this.view = view != null ? view : throw new ArgumentNullException(nameof(view));
            this.startLevel = startLevel ?? throw new ArgumentNullException(nameof(startLevel));
            view.PlayPressed += HandlePlayPressed;
        }

        public HomeFlowState State => state.Current;

        /// <summary>The screen is fully visible.</summary>
        public void CompleteEntrance()
        {
            state.TryTransition(HomeFlowState.Idle);
        }

        public void Dispose()
        {
            view.PlayPressed -= HandlePlayPressed;
        }

        private void HandlePlayPressed()
        {
            if (state.TryTransition(HomeFlowState.Leaving))
                startLevel();
        }
    }
}
