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
    /// Full-screen picture of the structure being built. Shows what it is told and reports
    /// the player's input and the passing time; the progress belongs to the build service.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BuildScreenView : MonoBehaviour
    {
        // A stall must not throw a whole second of blocks at the structure at once.
        private const float LongestTick = .1f;

        [SerializeField] private BuildScreenConfig config;
        [SerializeField] private Button closeButton;

        [Header("Structure")]
        [SerializeField] private BuildStructureGraphic structure;
        [SerializeField] private BuildFlightGraphic flight;
        [SerializeField] private TMP_Text titleText;
        [Tooltip("Its right anchor follows the progress and its authored offset keeps the round end. Hidden at zero.")]
        [SerializeField] private RectTransform progressFill;
        [SerializeField] private TMP_Text progressText;
        [SerializeField] private TMP_Text progressRewardText;

        [Header("Blocks")]
        [Tooltip("The blocks fly out of this picture.")]
        [SerializeField] private RectTransform blockPile;
        [SerializeField] private TMP_Text blockCountText;
        [SerializeField] private HoldButton holdButton;
        [Tooltip("Shown while there is something to build.")]
        [SerializeField] private GameObject buildArea;
        [Tooltip("Shown while there are no blocks or no structures left.")]
        [SerializeField] private GameObject emptyArea;
        [SerializeField] private TMP_Text emptyText;
        [SerializeField] private string noBlocksMessage = "Win levels to earn more blocks!";
        [SerializeField] private string allBuiltMessage = "You built everything!\nMore is on its way.";

        [Header("Finished Structure")]
        [SerializeField] private GameObject finishedArea;
        [SerializeField] private RectTransform finishedTitle;
        [SerializeField] private RectTransform rewardGroup;
        [SerializeField] private TMP_Text rewardText;
        [Tooltip("Parent of the button, because JuicyButton owns the button's own scale.")]
        [SerializeField] private RectTransform continueSlot;
        [SerializeField] private Button continueButton;
        [SerializeField] private SparkBurstGraphic sparks;

        private float clock;
        private int landedInHold;
        private Sequence celebration;

        public event Action HoldStarted;
        public event Action HoldEnded;
        public event Action ContinuePressed;
        public event Action ClosePressed;
        /// <summary>Raised every frame while the screen is open, with the seconds since the last one.</summary>
        public event Action<float> Ticked;

        private void OnEnable()
        {
            holdButton.Pressed += HandleHoldStarted;
            holdButton.Released += HandleHoldEnded;
            closeButton.onClick.AddListener(HandleClosePressed);
            continueButton.onClick.AddListener(HandleContinuePressed);
            flight.Landed += HandleLanded;
        }

        private void OnDisable()
        {
            holdButton.Pressed -= HandleHoldStarted;
            holdButton.Released -= HandleHoldEnded;
            closeButton.onClick.RemoveListener(HandleClosePressed);
            continueButton.onClick.RemoveListener(HandleContinuePressed);
            flight.Landed -= HandleLanded;
        }

        private void Update()
        {
            float passed = Mathf.Min(Time.unscaledDeltaTime, LongestTick);
            clock += passed;
            Ticked?.Invoke(passed);
            flight.Tick(clock);
        }

        public void Open()
        {
            gameObject.SetActive(true);
        }

        public void Close()
        {
            EndCelebration();
            flight.Clear();
            gameObject.SetActive(false);
        }

        public void Show(BuildPlan plan, int placedBlocks)
        {
            EndCelebration();
            flight.Clear();
            structure.Show(plan, placedBlocks);
            titleText.SetText(plan.Name);
            progressRewardText.SetText("{0}", plan.CoinReward);
            ShowProgress();
            closeButton.gameObject.SetActive(true);
            blockPile.gameObject.SetActive(true);

            structure.rectTransform.localScale = Vector3.zero;
            structure.rectTransform.DOScale(1f, config.PopDuration).SetEase(config.PopEase)
                .SetUpdate(true).SetLink(structure.gameObject, LinkBehaviour.KillOnDisable);
        }

        public void ShowBlocks(int balance, bool canBuild, bool isEverythingBuilt)
        {
            blockCountText.SetText("{0}", balance);
            buildArea.SetActive(canBuild);
            emptyArea.SetActive(!canBuild);
            if (!canBuild)
                emptyText.SetText(isEverythingBuilt ? allBuiltMessage : noBlocksMessage);
        }

        /// <param name="seconds">The time these blocks became due in; it spreads their starts.</param>
        public void Launch(int firstBlock, int count, float seconds)
        {
            Vector2 from = structure.rectTransform.InverseTransformPoint(blockPile.position);
            for (int index = 0; index < count; index++)
                flight.Launch(firstBlock + index, clock + seconds * index / count, from);

            blockPile.DOKill(true);
            blockPile.DOPunchScale(Vector3.one * config.StructurePunchScale, config.LandingPopDuration, 1, 0f)
                .SetUpdate(true).SetLink(blockPile.gameObject, LinkBehaviour.KillOnDisable);
        }

        /// <summary>No more input until the celebration offers its button.</summary>
        public void LockInput()
        {
            closeButton.gameObject.SetActive(false);
            buildArea.SetActive(false);
            emptyArea.SetActive(false);
        }

        public void Celebrate(int coinReward)
        {
            SoundFeedbackRuntime.StructureFinished();
            HapticFeedbackRuntime.LevelCompleted();
            // The reward takes its place.
            blockPile.gameObject.SetActive(false);
            finishedArea.SetActive(true);
            rewardGroup.gameObject.SetActive(coinReward > 0);
            rewardText.SetText("+{0}", coinReward);

            structure.rectTransform.DOKill();
            structure.rectTransform.localScale = Vector3.one;
            celebration = DOTween.Sequence().SetUpdate(true).SetLink(gameObject, LinkBehaviour.KillOnDisable);
            celebration.Insert(0f, structure.rectTransform.DOPunchScale(
                Vector3.one * config.StructurePunchScale, config.StructurePunchDuration, 2, .4f));
            celebration.Insert(0f, DOTween.To(structure.ShowShine, 0f, 1f, config.ShineDuration).SetEase(Ease.Linear));
            celebration.Insert(0f, sparks.CreateBurst(config.SparkDuration));
            Pop(finishedTitle, 0f);
            Pop(rewardGroup, config.CelebrationStagger);
            Pop(continueSlot, config.CelebrationStagger * 2f);
        }

        private void Pop(RectTransform target, float delay)
        {
            target.localScale = Vector3.zero;
            celebration.Insert(delay, target.DOScale(1f, config.PopDuration).SetEase(config.PopEase));
        }

        private void EndCelebration()
        {
            celebration?.Kill();
            celebration = null;
            sparks.Clear();
            finishedArea.SetActive(false);
        }

        private void HandleLanded(int count)
        {
            landedInHold += count;
            SoundFeedbackRuntime.BuildBlockLanded(landedInHold);
            ShowProgress();
        }

        private void ShowProgress()
        {
            int built = structure.BuiltBlocks;
            int total = structure.Plan.Blocks.Count;
            progressText.SetText("{0}/{1}", built, total);
            progressFill.gameObject.SetActive(built > 0);
            progressFill.anchorMax = new Vector2(built / (float)total, progressFill.anchorMax.y);
        }

        private void HandleHoldStarted()
        {
            landedInHold = 0;
            HoldStarted?.Invoke();
        }

        private void HandleHoldEnded()
        {
            HoldEnded?.Invoke();
        }

        private void HandleContinuePressed()
        {
            ContinuePressed?.Invoke();
        }

        private void HandleClosePressed()
        {
            ClosePressed?.Invoke();
        }
    }
}
