using System;
using GravityPuzzle.Core.StateMachine;

namespace GravityPuzzle.Presentation.Views
{
    public enum HomeFlowState
    {
        Entering,
        Collecting,
        OpeningChest,
        Idle,
        Building,
        Shopping,
        OutOfLives,
        Leaving
    }

    /// <summary>What a tutorial leaves the player to press while it leads them.</summary>
    public enum HomeInputLock
    {
        None,
        OnlyBuild,
        Everything
    }

    /// <summary>
    /// Owns what the Home screen reacts to: nothing while the loading cover is still
    /// opening, then the rewards of the won level, then a level chest it reached, then the build screen and the toy shop
    /// as often as the player likes and one press of the play button, which needs a life. The rewards are already saved, so
    /// either press cuts their collection short.
    /// </summary>
    public sealed class HomeFlowController : IDisposable
    {
        private readonly HomeScreenView view;
        private readonly HomeRewardCollectView collectView;
        private readonly Action startLevel;
        private readonly Action openBuildScreen;
        private readonly Action openToyShop;
        private readonly Func<bool> hasLife;
        private readonly Action showOutOfLives;
        private Action openChest;
        private readonly StateMachine<HomeFlowState> state = new StateMachine<HomeFlowState>(
            HomeFlowState.Entering,
            new[]
            {
                new StateTransition<HomeFlowState>(HomeFlowState.Entering, HomeFlowState.Collecting),
                new StateTransition<HomeFlowState>(HomeFlowState.Entering, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Collecting, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Entering, HomeFlowState.OpeningChest),
                new StateTransition<HomeFlowState>(HomeFlowState.Collecting, HomeFlowState.OpeningChest),
                new StateTransition<HomeFlowState>(HomeFlowState.OpeningChest, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Idle, HomeFlowState.Building),
                new StateTransition<HomeFlowState>(HomeFlowState.Building, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Idle, HomeFlowState.Shopping),
                new StateTransition<HomeFlowState>(HomeFlowState.Shopping, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Idle, HomeFlowState.OutOfLives),
                new StateTransition<HomeFlowState>(HomeFlowState.OutOfLives, HomeFlowState.Idle),
                new StateTransition<HomeFlowState>(HomeFlowState.Idle, HomeFlowState.Leaving)
            });

        public HomeFlowController(
            HomeScreenView view,
            HomeRewardCollectView collectView,
            Action startLevel,
            Action openBuildScreen,
            Action openToyShop,
            Func<bool> hasLife,
            Action showOutOfLives)
        {
            this.view = view != null ? view : throw new ArgumentNullException(nameof(view));
            this.collectView = collectView != null
                ? collectView
                : throw new ArgumentNullException(nameof(collectView));
            this.startLevel = startLevel ?? throw new ArgumentNullException(nameof(startLevel));
            this.openBuildScreen = openBuildScreen ?? throw new ArgumentNullException(nameof(openBuildScreen));
            this.openToyShop = openToyShop ?? throw new ArgumentNullException(nameof(openToyShop));
            this.hasLife = hasLife ?? throw new ArgumentNullException(nameof(hasLife));
            this.showOutOfLives = showOutOfLives ?? throw new ArgumentNullException(nameof(showOutOfLives));
            state.Transitioned += HandleTransitioned;
            view.PlayPressed += Play;
            view.BuildPressed += HandleBuildPressed;
            view.ShopPressed += HandleShopPressed;
            collectView.Finished += HandleCollectFinished;
        }

        public HomeFlowState State => state.Current;
        /// <summary>Set by the tutorial while it leads the player.</summary>
        public HomeInputLock InputLock { get; set; }

        public event Action<HomeFlowState> StateChanged;

        /// <summary>Opens the chest once, before Home waits for the player. ReturnToIdle ends it.</summary>
        public void AwaitChest(Action openLevelChest)
        {
            openChest = openLevelChest ?? throw new ArgumentNullException(nameof(openLevelChest));
        }

        /// <summary>The screen is fully visible.</summary>
        public void CompleteEntrance()
        {
            if (!collectView.HasReward)
                LeaveRewards();
            else if (state.TryTransition(HomeFlowState.Collecting))
                collectView.Play();
        }

        /// <summary>The player came back from the level chest, the build screen, the toy shop or the out of lives popup.</summary>
        public void ReturnToIdle()
        {
            state.TryTransition(HomeFlowState.Idle);
        }

        public void Dispose()
        {
            view.PlayPressed -= Play;
            view.BuildPressed -= HandleBuildPressed;
            view.ShopPressed -= HandleShopPressed;
            collectView.Finished -= HandleCollectFinished;
        }

        private void HandleTransitioned(HomeFlowState previous, HomeFlowState next)
        {
            StateChanged?.Invoke(next);
        }

        private void HandleCollectFinished()
        {
            LeaveRewards();
        }

        private void LeaveRewards()
        {
            if (openChest == null)
                state.TryTransition(HomeFlowState.Idle);
            else if (state.TryTransition(HomeFlowState.OpeningChest))
                openChest();
        }

        /// <summary>Starts the next level, or tells a player without lives why it cannot.</summary>
        public void Play()
        {
            // Becoming idle can start the tutorial, so the lock is asked last.
            if (!TryBecomeIdle() || InputLock != HomeInputLock.None)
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
            if (TryBecomeIdle() && InputLock != HomeInputLock.Everything &&
                state.TryTransition(HomeFlowState.Building))
                openBuildScreen();
        }

        private void HandleShopPressed()
        {
            if (TryBecomeIdle() && InputLock == HomeInputLock.None && state.TryTransition(HomeFlowState.Shopping))
                openToyShop();
        }

        private bool TryBecomeIdle()
        {
            if (state.Current == HomeFlowState.Collecting)
                collectView.Finish();
            return state.Current == HomeFlowState.Idle;
        }
    }
}
