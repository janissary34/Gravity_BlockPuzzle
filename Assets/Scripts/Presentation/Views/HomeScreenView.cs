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
            playButtonText.SetText("Level {0}", state.LevelNumber);
            levelTagText.SetText("Lv. {0}", state.LevelNumber);
            chestLevelText.SetText("Lv. {0}", state.Chest.TargetLevel);
            coinText.SetText("{0}", state.CoinBalance);
            piggyBankText.SetText("{0}/{1}", state.PiggyBankCoins, state.PiggyBankCapacity);
            streakBar.SetFilledSteps(state.WinStreak);

            SetFill(chestFill, state.Chest.Fraction);
            levelTag.anchorMin = new Vector2(state.Chest.Fraction, levelTag.anchorMin.y);
            levelTag.anchorMax = new Vector2(state.Chest.Fraction, levelTag.anchorMax.y);
            SetFill(piggyBankFill, state.PiggyBankCapacity > 0
                ? Mathf.Clamp01(state.PiggyBankCoins / (float)state.PiggyBankCapacity)
                : 0f);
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
