using System;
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

        public HomeScreenState(
            int levelNumber,
            int coinBalance,
            int winStreak,
            int piggyBankCoins,
            int piggyBankCapacity,
            LevelChestProgress chest)
        {
            LevelNumber = levelNumber;
            CoinBalance = coinBalance;
            WinStreak = winStreak;
            PiggyBankCoins = piggyBankCoins;
            PiggyBankCapacity = piggyBankCapacity;
            Chest = chest;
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
                chest);
        }
    }

    /// <summary>Main menu screen. Shows the state it is given and reports the play button.</summary>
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

        public event Action PlayPressed;

        private void OnEnable()
        {
            playButton.onClick.AddListener(HandlePlayPressed);
        }

        private void OnDisable()
        {
            playButton.onClick.RemoveListener(HandlePlayPressed);
        }

        public void Show(in HomeScreenState state)
        {
            ShowLevel(state.LevelNumber, state.Chest);
            coinText.SetText("{0}", state.CoinBalance);
            ShowPiggyBank(state.PiggyBankCoins, state.PiggyBankCapacity);
            streakBar.SetFilledSteps(state.WinStreak);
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
    }
}
