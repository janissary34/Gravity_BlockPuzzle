using System;
using System.Collections;
using GravityPuzzle.Config;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Meta;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    public enum WinFlowState
    {
        Hidden,
        Celebration,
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
        [SerializeField] private WinCelebrationView celebrationView;
        [SerializeField] private WinRewardView rewardView;

        private readonly StateMachine<WinFlowState> state = new StateMachine<WinFlowState>(
            WinFlowState.Hidden,
            new[]
            {
                new StateTransition<WinFlowState>(WinFlowState.Hidden, WinFlowState.Celebration),
                new StateTransition<WinFlowState>(WinFlowState.Hidden, WinFlowState.Reward),
                new StateTransition<WinFlowState>(WinFlowState.Celebration, WinFlowState.Reward),
                new StateTransition<WinFlowState>(WinFlowState.Reward, WinFlowState.Leaving),
                // The next level could not be opened, so the player may try again.
                new StateTransition<WinFlowState>(WinFlowState.Leaving, WinFlowState.Reward)
            });

        private LevelRewardReceipt receipt;
        private bool offersDouble;
        private bool offersLives;
        private float celebrationStart;
        private Coroutine celebrationTimer;

        /// <summary>The celebration is over and the rewards are on screen.</summary>
        public event Action RewardOpened;
        /// <summary>The player wants the rewards and the next level.</summary>
        public event Action ClaimRequested;
        /// <summary>The player wants to watch an ad for twice the coins.</summary>
        public event Action DoubleRequested;

        /// <summary>False keeps the previous win panel in charge.</summary>
        public bool IsEnabled => config != null && config.UseNewWinFlow && rewardView != null && celebrationView != null;
        /// <summary>Scene behind the rewards; null when the next level follows directly.</summary>
        public string HomeSceneName => config.ShowHome ? config.HomeSceneName : null;
        /// <summary>False flies the coins on the reward screen.</summary>
        public bool CollectsRewardsOnHome => config.ShowHome && config.CollectRewardsOnHome;
        /// <summary>Lets the player read the doubled coins before the screen leaves.</summary>
        public float DoubledCoinsHold => config.DoubledCoinsHold;

        public WinFlowState State => state.Current;
        public RectTransform CoinSource => rewardView.CoinIcon;

        private void OnEnable()
        {
            celebrationView.Tapped += HandleCelebrationTapped;
            rewardView.ClaimPressed += HandleClaimPressed;
            rewardView.DoublePressed += HandleDoublePressed;
        }

        private void OnDisable()
        {
            celebrationView.Tapped -= HandleCelebrationTapped;
            rewardView.ClaimPressed -= HandleClaimPressed;
            rewardView.DoublePressed -= HandleDoublePressed;
        }

        public void Open(in LevelRewardReceipt levelReceipt, bool canDouble, bool offersLives)
        {
            WinFlowState first = config.ShowCelebration ? WinFlowState.Celebration : WinFlowState.Reward;
            if (!state.TryTransition(first))
            {
                Debug.LogWarning($"[WinFlow] Cannot open the win screens while {state.Current}.", this);
                return;
            }

            receipt = levelReceipt;
            offersDouble = canDouble;
            this.offersLives = offersLives;
            gameObject.SetActive(true);
            if (first == WinFlowState.Reward)
            {
                PresentReward();
                return;
            }

            rewardView.gameObject.SetActive(false);
            celebrationView.Show(config);
            celebrationStart = Time.unscaledTime;
            celebrationTimer = StartCoroutine(EndCelebrationOnTime());
        }

        private IEnumerator EndCelebrationOnTime()
        {
            yield return new WaitForSecondsRealtime(config.CelebrationDuration);
            EndCelebration();
        }

        private void HandleCelebrationTapped()
        {
            if (Time.unscaledTime - celebrationStart >= config.CelebrationSkipDelay)
                EndCelebration();
        }

        private void EndCelebration()
        {
            if (state.Current != WinFlowState.Celebration || !state.TryTransition(WinFlowState.Reward))
                return;

            StopCoroutine(celebrationTimer);
            PresentReward();
        }

        private void PresentReward()
        {
            celebrationView.Hide();
            rewardView.gameObject.SetActive(true);
            rewardView.Show(receipt, offersDouble, offersLives, config);
            RewardOpened?.Invoke();
        }

        public void ShowDoubledCoins(int coinReward)
        {
            rewardView.ShowDoubledCoins(coinReward);
        }

        /// <summary>
        /// Gives the buttons back after a request that led nowhere. Once the coins are
        /// claimed there is nothing left to double.
        /// </summary>
        public void ReturnToReward(bool canDouble)
        {
            if (state.TryTransition(WinFlowState.Reward))
                rewardView.OfferButtons(canDouble);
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
