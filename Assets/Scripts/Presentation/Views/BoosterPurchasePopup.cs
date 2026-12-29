using System;
using GravityPuzzle.Config;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Infrastructure.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Sells one booster for coins in the middle of a level. The level waits behind it:
    /// timer, hints and dragging stay paused until it closes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BoosterPurchasePopup : MonoBehaviour
    {
        [Serializable]
        private struct BoosterContent
        {
            public BoosterRewardType boosterType;
            public string title;
            public string description;
            public Sprite icon;
        }

        [SerializeField] private PanelEntrancePresentation panel;
        [SerializeField] private BoosterContent[] boosters;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text descriptionText;
        [SerializeField] private Image iconImage;
        [SerializeField] private TMP_Text amountText;
        [SerializeField] private TMP_Text coinText;
        [SerializeField] private Button closeButton;

        [Header("Price")]
        [SerializeField] private Button buyButton;
        [SerializeField] private TMP_Text priceText;
        [SerializeField] private Color tooExpensiveColor = new Color(1f, .45f, .4f, 1f);

        private IBoosterEconomyService economy;
        private PrototypeBoard board;
        private Color affordableColor;
        private BoosterRewardType shownBooster;
        private bool isOpen;

        private void Awake()
        {
            affordableColor = priceText.color;
            closeButton.onClick.AddListener(Close);
            buyButton.onClick.AddListener(HandleBuyPressed);
        }

        private void OnDestroy()
        {
            closeButton.onClick.RemoveListener(Close);
            buyButton.onClick.RemoveListener(HandleBuyPressed);
        }

        private void OnDisable()
        {
            ReleaseBoard();
        }

        public void Configure(IBoosterEconomyService economyService, PrototypeBoard activeBoard)
        {
            economy = economyService ?? throw new ArgumentNullException(nameof(economyService));
            board = activeBoard != null ? activeBoard : throw new ArgumentNullException(nameof(activeBoard));
        }

        public void Open(BoosterRewardType boosterType)
        {
            if (isOpen || !board.IsLevelRunning ||
                !economy.TryGetPurchaseOffer(boosterType, out BoosterPurchaseOffer offer) ||
                !TryFindContent(boosterType, out BoosterContent content))
                return;

            isOpen = true;
            shownBooster = boosterType;
            board.TryPauseTimer(this);
            board.TryPauseIdleHint(this);
            board.TryPauseDrag(this);
            // A block that was already falling can still end the level.
            board.GameStateChanged += HandleGameStateChanged;

            gameObject.SetActive(true);
            Show(content, offer);
            panel.Open();
            SoundFeedbackRuntime.PanelOpened();
        }

        private void Update()
        {
            if (!isOpen && !panel.gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        private bool TryFindContent(BoosterRewardType boosterType, out BoosterContent content)
        {
            foreach (BoosterContent candidate in boosters)
            {
                if (candidate.boosterType != boosterType)
                    continue;

                content = candidate;
                return true;
            }

            Debug.LogError($"[BoosterPurchase] The popup has no picture and text for {boosterType}.", this);
            content = default;
            return false;
        }

        private void Show(BoosterContent content, BoosterPurchaseOffer offer)
        {
            titleText.text = content.title;
            descriptionText.text = content.description;
            iconImage.sprite = content.icon;
            amountText.SetText("x{0}", offer.amount);
            priceText.SetText("{0}", offer.coinPrice);
            int coins = GravityLevelRuntime.CurrentPlayerCoinAmount;
            coinText.SetText("{0}", coins);
            buyButton.interactable = coins >= offer.coinPrice;
            priceText.color = buyButton.interactable ? affordableColor : tooExpensiveColor;
        }

        private void HandleBuyPressed()
        {
            if (!isOpen || !economy.TryPurchase(shownBooster))
                return;

            coinText.SetText("{0}", GravityLevelRuntime.CurrentPlayerCoinAmount);
            SoundFeedbackRuntime.CoinCollected();
            Close();
        }

        private void HandleGameStateChanged(GameState previous, GameState current)
        {
            if (!board.IsLevelRunning)
                Close();
        }

        private void Close()
        {
            if (!isOpen)
                return;

            ReleaseBoard();
            panel.Close();
            SoundFeedbackRuntime.PanelClosed();
        }

        private void ReleaseBoard()
        {
            if (!isOpen)
                return;

            isOpen = false;
            board.GameStateChanged -= HandleGameStateChanged;
            board.ResumeTimer(this);
            board.ResumeIdleHint(this);
            board.ResumeDrag(this);
        }
    }
}
