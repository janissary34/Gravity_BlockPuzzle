using System;
using System.Collections;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Infrastructure.Services;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Collects the rewards of the level just won: the bars fill, a coin drops into the piggy
    /// bank, the play button turns into the next level, coins fly to the counter and blocks to
    /// the structure they build. Everything is saved before it starts, so it can end at any moment; it ends on
    /// time or on a tap, never on a tween.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeRewardCollectView : MonoBehaviour, IPointerDownHandler
    {
        [SerializeField] private HomeRewardCollectConfig config;
        [SerializeField] private HomeScreenView screen;
        [Tooltip("Full-screen graphic below every button; a tap on it ends the collection.")]
        [SerializeField] private Graphic tapArea;

        [Header("Play Button")]
        [Tooltip("Parent of the button, because JuicyButton owns the button's own scale.")]
        [SerializeField] private RectTransform playSlot;
        [Tooltip("White cover with a soft edge over the button.")]
        [SerializeField] private Image buttonFlash;
        [SerializeField] private SparkBurstGraphic buttonSparks;

        [Header("Win Streak")]
        [SerializeField] private WinStreakBarView streakBar;
        [SerializeField] private RectTransform streakRewardIcon;
        [Tooltip("Receives the unlimited lives of the streak bar.")]
        [SerializeField] private RectTransform livesPill;

        [Header("Piggy Bank")]
        [SerializeField] private RectTransform piggyBankIcon;
        [Tooltip("Coin that waits next to the piggy bank and drops into it.")]
        [SerializeField] private RectTransform piggyCoin;
        [SerializeField] private TMP_Text piggyCoinText;
        [SerializeField] private SparkBurstGraphic piggySparks;

        [Header("Coins")]
        [SerializeField] private WinCoinRewardPresentation coinFlight;
        [SerializeField] private CoinRewardPresentationConfig coinFlightConfig;
        [SerializeField] private RectTransform coinSource;
        [SerializeField] private TMP_Text coinAmountText;

        [Header("Blocks")]
        [SerializeField] private RectTransform block;
        [Tooltip("Where the blocks go while Home offers building.")]
        [SerializeField] private RectTransform buildBlockTarget;
        [Tooltip("Where they go while it does not.")]
        [SerializeField] private RectTransform tabBlockTarget;
        [SerializeField] private TMP_Text blockAmountText;
        [SerializeField] private SparkBurstGraphic blockSparks;

        [Header("Picture In The Middle")]
        [Tooltip("Holds the structure or the next level.")]
        [SerializeField] private RectTransform middlePicture;

        private LevelRewardReceipt receipt;
        private HomeScreenState before;
        private HomeScreenState after;
        private RectTransform blockTarget;
        private Vector3 piggyCoinPosition;
        private Vector3 blockPosition;
        private Vector2 coinAmountPosition;
        private Vector2 blockAmountPosition;
        private Sequence sequence;
        private Coroutine timer;

        /// <summary>Raised once, when the screen shows its final state.</summary>
        public event Action Finished;

        /// <summary>Prepared rewards that were not collected yet.</summary>
        public bool HasReward { get; private set; }

        /// <summary>Shows the screen as it was before the win, while the loading cover hides it.</summary>
        public void Prepare(
            in LevelRewardReceipt levelReceipt, in HomeScreenState previous, in HomeScreenState current, bool offersBuild)
        {
            receipt = levelReceipt;
            before = previous;
            after = current;
            blockTarget = offersBuild ? buildBlockTarget : tabBlockTarget;
            HasReward = true;
            screen.Show(before);
            // The amounts and the coins need the middle of the screen first.
            middlePicture.localScale = Vector3.zero;
        }

        public void Play()
        {
            tapArea.raycastTarget = true;
            piggyCoinPosition = piggyCoin.localPosition;
            blockPosition = block.localPosition;
            coinAmountPosition = coinAmountText.rectTransform.anchoredPosition;
            blockAmountPosition = blockAmountText.rectTransform.anchoredPosition;

            sequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject, LinkBehaviour.KillOnDisable);
            AddBars();
            AddPlayButton();
            AddPiggyBank();
            AddBlocks();
            float duration = AddCoins();
            sequence.Insert(config.PreviewDelay,
                middlePicture.DOScale(1f, config.PreviewPopDuration).SetEase(config.PopEase));
            timer = StartCoroutine(FinishOnTime(Mathf.Max(duration, sequence.Duration())));
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            Finish();
        }

        /// <summary>Flies the coins of an opened level chest to the counter.</summary>
        public void CollectChestCoins(int previousBalance, int newBalance)
        {
            coinFlight.PlayClaim(previousBalance, newBalance, coinSource);
        }

        /// <summary>Ends the collection now and shows its result.</summary>
        public void Finish()
        {
            if (!HasReward)
                return;

            HasReward = false;
            tapArea.raycastTarget = false;
            if (timer != null)
                StopCoroutine(timer);
            sequence?.Kill();
            coinFlight.Complete();
            ResetEffects();
            screen.Show(after);
            Finished?.Invoke();
        }

        private IEnumerator FinishOnTime(float duration)
        {
            yield return new WaitForSecondsRealtime(duration);
            timer = null;
            Finish();
        }

        private void AddBars()
        {
            // A reached chest starts a new bar; that one changes together with the button.
            if (before.Chest.TargetLevel == after.Chest.TargetLevel)
            {
                sequence.Insert(0f, DOTween.To(screen.ShowChestFraction,
                    before.Chest.Fraction, after.Chest.Fraction, config.LevelBarDuration).SetEase(Ease.OutQuad));
            }

            WinStreakResult streak = receipt.Streak;
            if (streak.After <= streak.Before)
                return;

            sequence.InsertCallback(0f, SoundFeedbackRuntime.ProgressBarFilled);
            sequence.Insert(0f, streakBar.CreateFill(streak.Before, streak.After, config.StreakStepDuration));
            if (streak.IsRewardEarned)
                Punch(streakRewardIcon, config.StreakStepDuration, config.StreakRewardPunchScale);
            if (streakBar.EarnsLives(streak))
            {
                float reached = config.StreakStepDuration * streakBar.StepsToLives(streak);
                sequence.InsertCallback(reached, SoundFeedbackRuntime.UnlimitedLivesEarned);
                Punch(streakBar.LivesMarker, reached, config.StreakRewardPunchScale);
                Punch(livesPill, reached, config.LivesPillPunchScale);
            }
        }

        private void AddPlayButton()
        {
            float charged = config.ButtonDelay + config.ButtonChargeDuration;
            float white = charged + config.ButtonWhiteDuration;
            float reveal = white + config.ButtonWhiteHold;
            buttonFlash.gameObject.SetActive(true);
            SetAlpha(buttonFlash, 0f);
            sequence.InsertCallback(config.ButtonDelay, SoundFeedbackRuntime.PlayButtonCharged);
            sequence.Insert(config.ButtonDelay,
                playSlot.DOScale(config.ButtonChargeScale, config.ButtonChargeDuration).SetEase(Ease.OutQuad));
            sequence.Insert(config.ButtonDelay,
                buttonFlash.DOFade(config.ButtonGlowAlpha, config.ButtonChargeDuration).SetEase(Ease.OutQuad));
            sequence.Insert(charged, buttonFlash.DOFade(1f, config.ButtonWhiteDuration).SetEase(Ease.InQuad));
            sequence.InsertCallback(white, SoundFeedbackRuntime.PlayButtonSparked);
            sequence.Insert(white, buttonSparks.CreateBurst(config.ButtonSparkDuration));
            sequence.InsertCallback(reveal, ShowNextLevel);
            sequence.Insert(reveal, buttonFlash.DOFade(0f, config.ButtonRevealDuration).SetEase(Ease.OutQuad));
            sequence.Insert(reveal, playSlot.DOScale(1f, config.ButtonRevealDuration).SetEase(config.PopEase));
        }

        private void ShowNextLevel()
        {
            SoundFeedbackRuntime.PieceDropped();
            screen.ShowLevel(after.LevelNumber, after.Chest);
        }

        private void AddPiggyBank()
        {
            int added = receipt.PiggyBankAfter - receipt.PiggyBankBefore;
            if (added <= 0)
                return;

            piggyCoinText.SetText("+{0}", added);
            Pop(piggyCoin, config.PiggyDelay);
            float leave = config.PiggyDelay + config.PopDuration + config.PiggyHold;
            float arrival = leave + config.PiggyFlightDuration;
            sequence.Insert(leave, piggyCoin.DOMove(piggyBankIcon.position, config.PiggyFlightDuration).SetEase(Ease.InBack));
            sequence.Insert(leave, piggyCoin.DOScale(config.ArrivalScale, config.PiggyFlightDuration).SetEase(Ease.InQuad));
            sequence.InsertCallback(arrival, ReceivePiggyCoin);
            Punch(piggyBankIcon, arrival, config.ArrivalPunchScale);
            sequence.Insert(arrival, piggySparks.CreateBurst(config.ArrivalSparkDuration));
            sequence.Insert(arrival, DOVirtual.Int(receipt.PiggyBankBefore, receipt.PiggyBankAfter,
                config.PiggyCountDuration, coins => screen.ShowPiggyBank(coins, after.PiggyBankCapacity)));
        }

        private void ReceivePiggyCoin()
        {
            piggyCoin.gameObject.SetActive(false);
            SoundFeedbackRuntime.CoinCollected();
        }

        private float AddCoins()
        {
            if (receipt.CoinReward <= 0)
                return 0f;

            ShowAmount(coinAmountText, receipt.CoinReward, config.CoinDelay);
            sequence.InsertCallback(config.CoinDelay, FlyCoins);
            return config.CoinDelay + coinFlightConfig.ClaimDuration;
        }

        private void FlyCoins()
        {
            coinFlight.PlayClaim(before.CoinBalance, after.CoinBalance, coinSource);
        }

        private void AddBlocks()
        {
            if (receipt.BlockCount <= 0)
                return;

            ShowAmount(blockAmountText, receipt.BlockCount, config.BlockDelay);
            Pop(block, config.BlockDelay);
            float leave = config.BlockDelay + config.PopDuration + config.BlockHold;
            float arrival = leave + config.BlockFlightDuration;
            Vector3 target = blockTarget.position;
            // Different easing per axis bends the way.
            sequence.Insert(leave, block.DOMoveX(target.x, config.BlockFlightDuration).SetEase(Ease.OutQuad));
            sequence.Insert(leave, block.DOMoveY(target.y, config.BlockFlightDuration).SetEase(Ease.InQuad));
            sequence.Insert(leave, block.DOScale(config.ArrivalScale, config.BlockFlightDuration).SetEase(Ease.InQuad));
            sequence.InsertCallback(arrival, ReceiveBlock);
            Punch(blockTarget, arrival, config.ArrivalPunchScale);
            blockSparks.rectTransform.position = target;
            sequence.Insert(arrival, blockSparks.CreateBurst(config.ArrivalSparkDuration));
        }

        private void ReceiveBlock()
        {
            block.gameObject.SetActive(false);
            screen.ShowBlocks(after.BlockBalance);
            SoundFeedbackRuntime.PieceDropped();
        }

        private void ShowAmount(TMP_Text label, int amount, float delay)
        {
            label.SetText("+{0}", amount);
            label.alpha = 1f;
            RectTransform rect = label.rectTransform;
            Pop(rect, delay);
            sequence.Insert(delay, rect.DOAnchorPosY(config.AmountRise, config.AmountDuration)
                .SetRelative().SetEase(Ease.OutQuad));
            sequence.Insert(delay + config.AmountDuration - config.AmountFadeDuration,
                DOTween.ToAlpha(() => label.color, value => label.color = value, 0f, config.AmountFadeDuration));
        }

        private void Pop(RectTransform target, float delay)
        {
            target.gameObject.SetActive(true);
            target.localScale = Vector3.zero;
            sequence.Insert(delay, target.DOScale(1f, config.PopDuration).SetEase(config.PopEase));
        }

        private void Punch(RectTransform target, float delay, float strength)
        {
            sequence.Insert(delay,
                target.DOPunchScale(target.localScale * strength, config.ArrivalPunchDuration, 1, 0f));
        }

        private void ResetEffects()
        {
            middlePicture.localScale = Vector3.one;
            // Not played yet, so nothing else has moved.
            if (sequence == null)
                return;

            sequence = null;
            playSlot.localScale = Vector3.one;
            streakRewardIcon.localScale = Vector3.one;
            streakBar.LivesMarker.localScale = Vector3.one;
            livesPill.localScale = Vector3.one;
            piggyBankIcon.localScale = Vector3.one;
            blockTarget.localScale = Vector3.one;
            buttonFlash.gameObject.SetActive(false);
            buttonSparks.Clear();
            piggySparks.Clear();
            blockSparks.Clear();
            Hide(piggyCoin, piggyCoinPosition);
            Hide(block, blockPosition);
            HideAmount(coinAmountText, coinAmountPosition);
            HideAmount(blockAmountText, blockAmountPosition);
        }

        private static void Hide(RectTransform target, Vector3 restingPosition)
        {
            target.gameObject.SetActive(false);
            target.localPosition = restingPosition;
        }

        private static void HideAmount(TMP_Text label, Vector2 restingPosition)
        {
            label.gameObject.SetActive(false);
            label.rectTransform.anchoredPosition = restingPosition;
        }

        private static void SetAlpha(Graphic graphic, float alpha)
        {
            Color color = graphic.color;
            color.a = alpha;
            graphic.color = color;
        }
    }
}
