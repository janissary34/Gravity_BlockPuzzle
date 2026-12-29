using System;
using DG.Tweening;
using GravityPuzzle.Gameplay.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>Everything the Home screen shows. Its owners stay the campaign and the meta service.</summary>
    public readonly struct HomeScreenState
    {
        public readonly int LevelNumber;
        public readonly int CoinBalance;
        public readonly int WinStreak;
        public readonly int PiggyBankCoins;
        public readonly int PiggyBankCapacity;
        public readonly LevelChestProgress Chest;
        /// <summary>Blocks that wait to be built in.</summary>
        public readonly int BlockBalance;

        public HomeScreenState(
            int levelNumber,
            int coinBalance,
            int winStreak,
            int piggyBankCoins,
            int piggyBankCapacity,
            LevelChestProgress chest,
            int blockBalance)
        {
            LevelNumber = levelNumber;
            CoinBalance = coinBalance;
            WinStreak = winStreak;
            PiggyBankCoins = piggyBankCoins;
            PiggyBankCapacity = piggyBankCapacity;
            Chest = chest;
            BlockBalance = blockBalance;
        }

        /// <summary>The same screen while these coins are still in the level chest.</summary>
        public HomeScreenState WithoutCoins(int coins)
        {
            return new HomeScreenState(
                LevelNumber, Mathf.Max(0, CoinBalance - coins), WinStreak, PiggyBankCoins, PiggyBankCapacity, Chest,
                BlockBalance);
        }

        /// <summary>What the screen showed before a level was won.</summary>
        public HomeScreenState Before(in LevelRewardReceipt receipt, LevelChestProgress chest)
        {
            return new HomeScreenState(
                receipt.LevelNumber,
                Mathf.Max(0, CoinBalance - receipt.CoinReward),
                receipt.Streak.Before,
                receipt.PiggyBankBefore,
                PiggyBankCapacity,
                chest,
                Mathf.Max(0, BlockBalance - receipt.BlockCount));
        }
    }

    /// <summary>Main menu screen. Shows the state it is given and reports the play, build and shop buttons.</summary>
    [DisallowMultipleComponent]
    public sealed class HomeScreenView : MonoBehaviour
    {
        [SerializeField] private Button playButton;
        [SerializeField] private TMP_Text playButtonText;
        [SerializeField] private TMP_Text coinText;

        [Header("Level Chest")]
        [Tooltip("Its right anchor follows the progress and its authored offset keeps the round end. Hidden at zero.")]
        [SerializeField] private RectTransform chestFill;
        [Tooltip("Hangs from the end of the fill.")]
        [SerializeField] private RectTransform levelTag;
        [SerializeField] private TMP_Text levelTagText;
        [SerializeField] private TMP_Text chestLevelText;

        [Header("Win Streak")]
        [SerializeField] private WinStreakBarView streakBar;

        [Header("Piggy Bank")]
        [Tooltip("Works like the level chest's fill.")]
        [SerializeField] private RectTransform piggyBankFill;
        [SerializeField] private TMP_Text piggyBankText;

        [Header("Build")]
        [SerializeField] private Button buildButton;
        [Tooltip("Hidden together with the button's input when there is nothing to build on this screen.")]
        [SerializeField] private GameObject blockBadge;
        [SerializeField] private TMP_Text blockCountText;
        [Tooltip("Pulses while blocks wait to be built in.")]
        [SerializeField] private RectTransform blockIcon;
        [Min(0f)] [SerializeField] private float blockIconPulse = .16f;
        [Min(.01f)] [SerializeField] private float blockIconPulseDuration = .5f;

        [Header("Toy Shop")]
        [SerializeField] private Button shopButton;
        [Tooltip("Shown in place of the button while the shop is switched off.")]
        [SerializeField] private GameObject lockedShop;

        private Tween blockIconTween;

        public event Action PlayPressed;
        public event Action BuildPressed;
        public event Action ShopPressed;

        private void OnEnable()
        {
            playButton.onClick.AddListener(HandlePlayPressed);
            buildButton.onClick.AddListener(HandleBuildPressed);
            shopButton.onClick.AddListener(HandleShopPressed);
        }

        private void OnDisable()
        {
            playButton.onClick.RemoveListener(HandlePlayPressed);
            buildButton.onClick.RemoveListener(HandleBuildPressed);
            shopButton.onClick.RemoveListener(HandleShopPressed);
        }

        public void Show(in HomeScreenState state)
        {
            ShowLevel(state.LevelNumber, state.Chest);
            ShowCoins(state.CoinBalance);
            ShowPiggyBank(state.PiggyBankCoins, state.PiggyBankCapacity);
            streakBar.SetFilledSteps(state.WinStreak);
            ShowBlocks(state.BlockBalance);
        }

        /// <summary>Whether the streak bar shows the unlimited lives it can give.</summary>
        public void OfferLives(bool isOffered)
        {
            streakBar.OfferLives(isOffered);
        }

        public void OfferBuild(bool isOffered)
        {
            buildButton.interactable = isOffered;
            blockBadge.SetActive(isOffered);
        }

        public void OfferShop(bool isOffered)
        {
            shopButton.gameObject.SetActive(isOffered);
            lockedShop.SetActive(!isOffered);
        }

        public void ShowCoins(int balance)
        {
            coinText.SetText("{0}", balance);
        }

        public void ShowBlocks(int balance)
        {
            blockCountText.SetText("{0}", balance);
            bool isPulsing = balance > 0 && blockIcon.gameObject.activeInHierarchy;
            if (isPulsing == blockIconTween.IsActive())
                return;

            if (!isPulsing)
            {
                blockIconTween.Kill();
                blockIcon.localScale = Vector3.one;
                return;
            }

            blockIconTween = blockIcon.DOScale(1f + blockIconPulse, blockIconPulseDuration)
                .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo)
                .SetUpdate(true).SetLink(blockIcon.gameObject, LinkBehaviour.KillOnDisable);
        }

        public void ShowLevel(int levelNumber, LevelChestProgress chest)
        {
            playButtonText.SetText("Level {0}", levelNumber);
            levelTagText.SetText("Lv. {0}", levelNumber);
            chestLevelText.SetText("Lv. {0}", chest.TargetLevel);
            ShowChestFraction(chest.Fraction);
        }

        public void ShowChestFraction(float fraction)
        {
            SetFill(chestFill, fraction);
            levelTag.anchorMin = new Vector2(fraction, levelTag.anchorMin.y);
            levelTag.anchorMax = new Vector2(fraction, levelTag.anchorMax.y);
        }

        public void ShowPiggyBank(int coins, int capacity)
        {
            piggyBankText.SetText("{0}/{1}", coins, capacity);
            SetFill(piggyBankFill, capacity > 0 ? Mathf.Clamp01(coins / (float)capacity) : 0f);
        }

        private static void SetFill(RectTransform fill, float fraction)
        {
            fill.gameObject.SetActive(fraction > 0f);
            fill.anchorMax = new Vector2(fraction, fill.anchorMax.y);
        }

        private void HandlePlayPressed()
        {
            PlayPressed?.Invoke();
        }

        private void HandleBuildPressed()
        {
            BuildPressed?.Invoke();
        }

        private void HandleShopPressed()
        {
            ShopPressed?.Invoke();
        }
    }
}
