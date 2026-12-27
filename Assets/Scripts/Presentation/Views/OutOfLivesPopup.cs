using System;
using GravityPuzzle.Infrastructure.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Stops a player without lives. It ends as soon as there is a life again, whether it
    /// was waited for, bought or earned with an ad, or when the player closes it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OutOfLivesPopup : MonoBehaviour
    {
        private const int SecondsPerMinute = 60;

        [SerializeField] private PanelEntrancePresentation panel;
        [SerializeField] private TMP_Text livesText;
        [SerializeField] private TMP_Text timeText;
        [SerializeField] private TMP_Text coinText;
        [SerializeField] private Button closeButton;

        [Header("Refill For Coins")]
        [SerializeField] private Button refillButton;
        [SerializeField] private TMP_Text refillPriceText;
        [SerializeField] private Color tooExpensiveColor = new Color(1f, .45f, .4f, 1f);

        [Header("One Life For An Ad")]
        [Tooltip("Hidden when no ad is available; the other button then moves to the middle.")]
        [SerializeField] private Button adButton;
        [SerializeField] private float middleX;

        private IPlayerLivesService lives;
        private IRewardedAdService rewardedAds;
        private Action lifeReady;
        private Action dismissed;
        private Color affordableColor;
        private int shownSeconds;
        private bool isWatchingAd;

        private void Awake()
        {
            affordableColor = refillPriceText.color;
            closeButton.onClick.AddListener(HandleClosePressed);
            refillButton.onClick.AddListener(HandleRefillPressed);
            adButton.onClick.AddListener(HandleAdPressed);
        }

        private void OnDestroy()
        {
            closeButton.onClick.RemoveListener(HandleClosePressed);
            refillButton.onClick.RemoveListener(HandleRefillPressed);
            adButton.onClick.RemoveListener(HandleAdPressed);
        }

        public void Configure(IPlayerLivesService livesService, IRewardedAdService adService)
        {
            lives = livesService ?? throw new ArgumentNullException(nameof(livesService));
            rewardedAds = adService ?? throw new ArgumentNullException(nameof(adService));
        }

        /// <summary>Exactly one of the callbacks runs, once.</summary>
        public void Open(Action onLifeReady, Action onDismissed)
        {
            lifeReady = onLifeReady;
            dismissed = onDismissed;
            isWatchingAd = false;
            shownSeconds = -1;
            gameObject.SetActive(true);
            panel.Open();
            SoundFeedbackRuntime.PanelOpened();
            ShowOffers();
            Refresh();
        }

        // The refill runs on the device clock, so no event tells about its next second.
        private void Update()
        {
            if (lifeReady != null)
                Refresh();
            else if (!panel.gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        private void Refresh()
        {
            if (lives.CanPlay)
            {
                Finish(lifeReady);
                return;
            }

            int seconds = lives.SecondsToNextLife;
            if (seconds == shownSeconds)
                return;

            shownSeconds = seconds;
            timeText.SetText("{0}m {1}s", seconds / SecondsPerMinute, seconds % SecondsPerMinute);
        }

        private void ShowOffers()
        {
            livesText.SetText("{0}", lives.Lives);
            int coins = GravityLevelRuntime.CurrentPlayerCoinAmount;
            coinText.SetText("{0}", coins);
            refillPriceText.SetText("{0}", lives.RefillCoinCost);
            refillButton.interactable = coins >= lives.RefillCoinCost;
            refillPriceText.color = refillButton.interactable ? affordableColor : tooExpensiveColor;

            bool offersAd = rewardedAds.IsAvailable;
            adButton.gameObject.SetActive(offersAd);
            if (offersAd)
                return;

            var refill = (RectTransform)refillButton.transform;
            refill.anchoredPosition = new Vector2(middleX, refill.anchoredPosition.y);
        }

        private void HandleRefillPressed()
        {
            if (lifeReady == null || isWatchingAd || !lives.TryBuyRefill())
                return;

            SoundFeedbackRuntime.LivesRefilled();
            Refresh();
        }

        private void HandleAdPressed()
        {
            if (lifeReady == null || isWatchingAd)
                return;

            isWatchingAd = true;
            rewardedAds.Show(HandleAdClosed);
        }

        private void HandleAdClosed(bool isRewardEarned)
        {
            isWatchingAd = false;
            if (isRewardEarned)
            {
                lives.GainLife();
                SoundFeedbackRuntime.LivesRefilled();
            }

            if (lifeReady != null)
                Refresh();
        }

        private void HandleClosePressed()
        {
            if (lifeReady != null && !isWatchingAd)
                Finish(dismissed);
        }

        private void Finish(Action outcome)
        {
            lifeReady = null;
            dismissed = null;
            panel.Close();
            SoundFeedbackRuntime.PanelClosed();
            outcome();
        }
    }
}
