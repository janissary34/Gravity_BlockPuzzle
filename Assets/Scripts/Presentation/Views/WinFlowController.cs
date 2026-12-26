using System;
using GravityPuzzle.Config;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Meta;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    public enum WinFlowState
    {
        Hidden,
        Reward,
        Leaving
    }

    /// <summary>
    /// Owns which screen of the win flow is open. PrototypeBoard opens it after a win
    /// and answers its requests; the flow itself never changes coins or levels.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WinFlowController : MonoBehaviour
    {
        [SerializeField] private UiFlowConfig config;
        [SerializeField] private WinRewardView rewardView;

        private readonly StateMachine<WinFlowState> state = new StateMachine<WinFlowState>(
            WinFlowState.Hidden,
            new[]
            {
                new StateTransition<WinFlowState>(WinFlowState.Hidden, WinFlowState.Reward),
                new StateTransition<WinFlowState>(WinFlowState.Reward, WinFlowState.Leaving),
                // The next level could not be opened, so the player may try again.
                new StateTransition<WinFlowState>(WinFlowState.Leaving, WinFlowState.Reward)
            });

        /// <summary>The player wants the rewards and the next level.</summary>
        public event Action ClaimRequested;
        /// <summary>The player wants to watch an ad for twice the coins.</summary>
        public event Action DoubleRequested;

        /// <summary>False keeps the previous win panel in charge.</summary>
        public bool IsEnabled => config != null && config.UseNewWinFlow && rewardView != null;
        public WinFlowState State => state.Current;
        public RectTransform CoinSource => rewardView.CoinIcon;

        private void OnEnable()
        {
            rewardView.ClaimPressed += HandleClaimPressed;
            rewardView.DoublePressed += HandleDoublePressed;
        }

        private void OnDisable()
        {
            rewardView.ClaimPressed -= HandleClaimPressed;
            rewardView.DoublePressed -= HandleDoublePressed;
        }

        public void Open(in LevelRewardReceipt receipt, bool offersDouble)
        {
            if (!state.TryTransition(WinFlowState.Reward))
            {
                Debug.LogWarning($"[WinFlow] Cannot open the reward screen while {state.Current}.", this);
                return;
            }

            gameObject.SetActive(true);
            rewardView.Show(receipt, offersDouble, config);
        }

        public void ShowDoubledCoins(int coinReward)
        {
            rewardView.ShowDoubledCoins(coinReward);
        }

        /// <summary>
        /// Gives the buttons back after a request that led nowhere. Once the coins are
        /// claimed there is nothing left to double.
        /// </summary>
        public void ReturnToReward(bool offersDouble)
        {
            if (state.TryTransition(WinFlowState.Reward))
                rewardView.OfferButtons(offersDouble);
        }

        private void HandleClaimPressed()
        {
            if (TryLeave())
                ClaimRequested?.Invoke();
        }

        private void HandleDoublePressed()
        {
            if (TryLeave())
                DoubleRequested?.Invoke();
        }

        private bool TryLeave()
        {
            if (state.Current != WinFlowState.Reward || !state.TryTransition(WinFlowState.Leaving))
                return false;

            rewardView.LockButtons();
            return true;
        }
    }
}
