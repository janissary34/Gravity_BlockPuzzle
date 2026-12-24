using GravityPuzzle.Config;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Fills the authored fail panel with why the level was lost and how close
    /// the player was. Built once at scene load; the panel's owner decides when it shows.
    /// </summary>
    public sealed class FailPanelContent
    {
        private const string TitleName = "Time'sUp_txt";
        private const string LevelTextName = "LevelFailText";
        private const string IconPath = "Timer/Broken_clock";

        private readonly FailPanelConfig config;
        private readonly TMP_Text title;
        private readonly TMP_Text levelText;
        private readonly Image icon;
        private readonly string authoredTitle;
        private readonly Sprite authoredIcon;

        public FailPanelContent(GameObject panel, FailPanelConfig config)
        {
            this.config = config;
            title = FindChild<TMP_Text>(panel, TitleName);
            levelText = FindChild<TMP_Text>(panel, LevelTextName);
            icon = FindChild<Image>(panel, IconPath);
            authoredTitle = title != null ? title.text : null;
            authoredIcon = icon != null ? icon.sprite : null;
        }

        public void Apply(PrototypeBoard board, LevelProgressManager progress)
        {
            // Everything that ends a level apart from the timer is a bomb.
            bool isBomb = board != null && board.HasFailed && !board.WasTimerExpiryFailure;
            if (title != null)
                title.text = isBomb ? config.BombTitle : authoredTitle;
            if (icon != null)
                icon.sprite = isBomb && config.BombSprite != null ? config.BombSprite : authoredIcon;

            if (levelText == null)
                return;

            string levelLine = $"Level {GravityLevelRuntime.CurrentLevelNumber} failed";
            float shredded = progress != null && progress.TotalBlockUnits > 0
                ? progress.CurrentShreddedUnits / progress.TotalBlockUnits
                : 0f;
            string progressLine = board != null
                ? config.FormatProgress(board.PiecesOnBoardCount, board.HasPendingRevealContent, shredded)
                : null;
            levelText.text = progressLine == null
                ? levelLine
                : $"{levelLine}\n<color=#{ColorUtility.ToHtmlStringRGB(config.ProgressColor)}>{progressLine}</color>";
        }

        private static T FindChild<T>(GameObject panel, string path) where T : Component
        {
            Transform child = panel.transform.Find(path);
            T component = child != null ? child.GetComponent<T>() : null;
            if (component == null)
                Debug.LogWarning($"[Fail Panel] '{path}' is missing; that part keeps its authored look.", panel);
            return component;
        }
    }
}
