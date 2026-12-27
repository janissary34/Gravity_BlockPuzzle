using System;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Infrastructure.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Reward screen of a won level: title, piggy bank, rewards, claim buttons and the
    /// win streak. Everything it shows is already saved; it only presents a receipt.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WinRewardView : MonoBehaviour
    {
        private const string StreakHint = "Beat Levels on your First Try!";
        private const string LivesHint = "Unlimited Lives for {0} min!";

        [Header("Title")]
        [SerializeField] private RectTransform[] titleLetters;
        [SerializeField] private TMP_Text levelText;

        [Header("Piggy Bank")]
        [SerializeField] private RectTransform piggyBank;
        [Tooltip("Picture that is punched by each arriving coin.")]
        [SerializeField] private RectTransform piggyBankIcon;
        [SerializeField] private TMP_Text piggyBankAmountText;
        [Tooltip("Coins authored at their start position above the bank.")]
        [SerializeField] private RectTransform[] piggyBankCoins;
        [Tooltip("Where the coins disappear into the bank.")]
        [SerializeField] private RectTransform piggyBankSlot;

        [Header("Rewards")]
        [SerializeField] private RectTransform rewardRow;
        [SerializeField] private RectTransform coinIcon;
        [SerializeField] private TMP_Text coinAmountText;
        [SerializeField] private TMP_Text blockAmountText;

        [Header("Buttons")]
        [Tooltip("Parent of the claim button. It is animated instead of the button, whose own scale belongs to its press animation.")]
        [SerializeField] private RectTransform claimSlot;
        [SerializeField] private Button claimButton;
        [SerializeField] private RectTransform doubleSlot;
        [SerializeField] private Button doubleButton;

        [Header("Win Streak")]
        [SerializeField] private WinStreakBarView streakBar;
        [SerializeField] private RectTransform streakRewardIcon;
        [Tooltip("Says how to fill the bar, or what this win gave.")]
        [SerializeField] private TMP_Text streakHintText;

        private Vector2 claimSlotPosition;
        private Vector3[] coinStartPositions;
        private bool isLayoutCached;
        private Sequence entrance;

        public event Action ClaimPressed;
        public event Action DoublePressed;

        /// <summary>Icon the claimed coins fly out of.</summary>
        public RectTransform CoinIcon => coinIcon;

        private void OnEnable()
        {
            claimButton.onClick.AddListener(HandleClaimPressed);
            doubleButton.onClick.AddListener(HandleDoublePressed);
        }

        private void OnDisable()
        {
            claimButton.onClick.RemoveListener(HandleClaimPressed);
            doubleButton.onClick.RemoveListener(HandleDoublePressed);
        }

        public void Show(in LevelRewardReceipt receipt, bool offersDouble, bool offersLives, UiFlowConfig config)
        {
            CacheLayout();
            levelText.SetText("Level {0} Completed", receipt.LevelNumber);
            coinAmountText.SetText("{0}", receipt.CoinReward);
            blockAmountText.SetText("{0}", receipt.BlockCount);
            piggyBankAmountText.SetText("{0}", receipt.PiggyBankBefore);
            streakBar.SetFilledSteps(receipt.Streak.Before);
            streakBar.OfferLives(offersLives);
            streakHintText.SetText(StreakHint);
            streakHintText.rectTransform.localScale = Vector3.one;

            OfferButtons(offersDouble);
            PlayEntrance(receipt, config);
        }

        public void ShowDoubledCoins(int coinReward)
        {
            coinAmountText.SetText("{0}", coinReward);
            SoundFeedbackRuntime.CoinsDoubled();
        }

        /// <summary>Lets the player choose; Claim stands alone in the centre without the x2 offer.</summary>
        public void OfferButtons(bool offersDouble)
        {
            doubleSlot.gameObject.SetActive(offersDouble);
            claimSlot.anchoredPosition = offersDouble
                ? claimSlotPosition
                : new Vector2(0f, claimSlotPosition.y);
            SetButtonsInteractable(true);
        }

        public void LockButtons()
        {
            SetButtonsInteractable(false);
        }

        private void SetButtonsInteractable(bool isInteractable)
        {
            claimButton.interactable = isInteractable;
            doubleButton.interactable = isInteractable;
        }

        // The buttons never wait for a tween: a hidden button has no size to tap, and an
        // interrupted entrance is replaced by the next Show.
        private void PlayEntrance(in LevelRewardReceipt receipt, UiFlowConfig config)
        {
            entrance?.Kill();
            entrance = DOTween.Sequence().SetUpdate(true).SetLink(gameObject, LinkBehaviour.KillOnDisable);

            Pop(levelText.rectTransform, config.ContentDelay, config.ContentPopDuration, config);
            Pop(piggyBank, config.ContentDelay, config.ContentPopDuration, config);
            Pop(rewardRow, config.ContentDelay, config.ContentPopDuration, config);
            for (int index = 0; index < titleLetters.Length; index++)
            {
                Pop(titleLetters[index], config.TitleDelay + index * config.TitleLetterStagger,
                    config.TitleLetterPopDuration, config);
            }

            Pop(claimSlot, config.ButtonsDelay, config.ContentPopDuration, config);
            Pop(doubleSlot, config.ButtonsDelay, config.ContentPopDuration, config);
            entrance.Insert(config.StreakFillDelay,
                streakBar.CreateFill(receipt.Streak.Before, receipt.Streak.After, config.StreakFillDuration));
            if (receipt.Streak.After > receipt.Streak.Before)
                entrance.InsertCallback(config.StreakFillDelay, SoundFeedbackRuntime.ProgressBarFilled);
            if (receipt.Streak.IsRewardEarned)
            {
                entrance.Insert(config.StreakFillDelay + config.StreakFillDuration,
                    streakRewardIcon.DOPunchScale(
                        Vector3.one * config.StreakRewardPunchScale, config.StreakRewardPunchDuration, 2));
            }

            if (streakBar.EarnsLives(receipt.Streak))
                AnnounceLives(receipt.Streak, config);

            DropPiggyBankCoins(receipt.PiggyBankBefore, receipt.PiggyBankAfter, config);
        }

        private void AnnounceLives(in WinStreakResult streak, UiFlowConfig config)
        {
            float reached = config.StreakFillDelay + config.StreakFillDuration * streakBar.StepsToLives(streak);
            entrance.Insert(reached, streakBar.LivesMarker.DOPunchScale(
                Vector3.one * config.StreakRewardPunchScale, config.StreakRewardPunchDuration, 2));
            entrance.InsertCallback(reached, SoundFeedbackRuntime.UnlimitedLivesEarned);
            entrance.InsertCallback(reached, () => streakHintText.SetText(LivesHint, streakBar.LivesMinutes));
            entrance.Insert(reached, streakHintText.rectTransform.DOPunchScale(
                Vector3.one * config.LivesHintPunchScale, config.StreakRewardPunchDuration, 2));
        }

        private void Pop(RectTransform target, float delay, float duration, UiFlowConfig config)
        {
            target.localScale = Vector3.zero;
            entrance.Insert(delay, target.DOScale(1f, duration).SetEase(config.PopEase));
        }

        private void DropPiggyBankCoins(int before, int after, UiFlowConfig config)
        {
            for (int index = 0; index < piggyBankCoins.Length; index++)
            {
                RectTransform coin = piggyBankCoins[index];
                coin.gameObject.SetActive(false);
                coin.localPosition = coinStartPositions[index];
                if (after <= before)
                    continue;

                float start = config.PiggyCoinDelay + index * config.PiggyCoinStagger;
                float arrival = start + config.PiggyCoinFallDuration;
                int amount = Mathf.RoundToInt(Mathf.Lerp(before, after, (index + 1f) / piggyBankCoins.Length));
                entrance.InsertCallback(start, () => coin.gameObject.SetActive(true));
                entrance.Insert(start, coin
                    .DOLocalMove(piggyBankSlot.localPosition, config.PiggyCoinFallDuration)
                    .SetEase(config.PiggyCoinFallEase));
                entrance.InsertCallback(arrival, () => ReceivePiggyBankCoin(coin, amount));
                entrance.Insert(arrival, piggyBankIcon
                    .DOPunchScale(Vector3.one * config.PiggyPunchScale, config.PiggyPunchDuration, 1, 0f));
            }
        }

        private void ReceivePiggyBankCoin(RectTransform coin, int amount)
        {
            coin.gameObject.SetActive(false);
            piggyBankAmountText.SetText("{0}", amount);
            SoundFeedbackRuntime.CoinCollected();
        }

        private void CacheLayout()
        {
            if (isLayoutCached)
                return;

            isLayoutCached = true;
            claimSlotPosition = claimSlot.anchoredPosition;
            coinStartPositions = new Vector3[piggyBankCoins.Length];
            for (int index = 0; index < piggyBankCoins.Length; index++)
                coinStartPositions[index] = piggyBankCoins[index].localPosition;
        }

        private void HandleClaimPressed()
        {
            ClaimPressed?.Invoke();
        }

        private void HandleDoublePressed()
        {
            DoublePressed?.Invoke();
        }
    }
}
