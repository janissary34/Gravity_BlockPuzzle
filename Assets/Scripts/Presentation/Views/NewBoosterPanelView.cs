using System;
using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Tutorial;
using GravityPuzzle.Infrastructure.Services;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Presentation owner for the authored New Booster and New Feature popup. Gameplay can
    /// subscribe to <see cref="Continued"/> without the popup owning booster state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NewBoosterPanelView : MonoBehaviour
    {
        private const string NewBoosterHeaderText = "New Booster!";
        private const string NewFeatureHeaderText = "New Feature!";

        [SerializeField] private Button closeButton;
        [SerializeField] private Button continueButton;
        [SerializeField] private GameObject overlayRoot;
        [SerializeField] private Transform boosterContentRoot;
        [SerializeField] private TMP_Text headerTitleText;
        [SerializeField] private GameObject[] hudObjectsToHide;
        [SerializeField] private UnityEvent continueClicked;
        [SerializeField] private BoosterRewardConfig previewRewardConfig;
        [SerializeField] private BoosterRewardContentView[] rewardContents;

        private PrototypeBoard pausedBoard;
        private PrototypeBoard idleHintPausedBoard;
        private BoosterRewardConfig selectedRewardConfig;
        private bool[] hudObjectsWereActive;
        private bool hudIsHidden;
        private bool isOpening;

        public event Action Continued;
        public event Action Dismissed;
        public event Action<BoosterRewardConfig> Claimed;

        public static string GetFeatureTargetNameForLevel(int levelNumber)
        {
            return GetFeatureTargetNameForLevel(levelNumber, GravityLevelRuntime.ActiveSequenceLevels);
        }

        /// <summary>
        /// Resolves the New Booster / New Feature popup slot for <paramref name="levelNumber"/>.
        /// Booster milestones come from <see cref="BoosterEconomyRuntime"/>; blocker milestones
        /// come from the first level in <paramref name="sequenceLevels"/> introducing each mechanic.
        /// </summary>
        public static string GetFeatureTargetNameForLevel(
            int levelNumber,
            IReadOnlyList<GravityLevelDefinition> sequenceLevels)
        {
            if (levelNumber < 1)
                return null;

            if (BoosterEconomyRuntime.Current.TryGetUnlockedBoosterForLevel(levelNumber, out BoosterRewardType unlockedBooster))
            {
                return unlockedBooster switch
                {
                    BoosterRewardType.FreezeTimer => "Freeze_Timer",
                    BoosterRewardType.Hammer => "Hammer",
                    BoosterRewardType.Rocket => "Rocket",
                    _ => null
                };
            }

            if (sequenceLevels != null && sequenceLevels.Count > 0)
                return ResolveIntroducedFeatureFromSequence(levelNumber, sequenceLevels);

            return levelNumber switch
            {
                8 => "CombinedBlock",
                16 => "Ice_block",
                23 => "BombBlock",
                33 => "Box",
                48 => "Elevator",
                66 => "KeyLock",
                81 => "RopeBlock",
                _ => null
            };
        }

        private static string ResolveIntroducedFeatureFromSequence(
            int levelNumber,
            IReadOnlyList<GravityLevelDefinition> sequenceLevels)
        {
            bool seenCombined = false;
            bool seenIce = false;
            bool seenBomb = false;
            bool seenBox = false;
            bool seenElevator = false;
            bool seenKeyLock = false;
            bool seenRope = false;

            int validLevelNumber = 0;
            for (int index = 0; index < sequenceLevels.Count; index++)
            {
                GravityLevelDefinition level = sequenceLevels[index];
                if (level == null)
                    continue;

                validLevelNumber++;
                ScanLevelFeatures(
                    level,
                    out bool hasCombined,
                    out bool hasIce,
                    out bool hasBomb,
                    out bool hasBox,
                    out bool hasElevator,
                    out bool hasKeyLock,
                    out bool hasRope);

                if (validLevelNumber == levelNumber)
                {
                    if (!seenCombined && hasCombined) return "CombinedBlock";
                    if (!seenIce && hasIce) return "Ice_block";
                    if (!seenBomb && hasBomb) return "BombBlock";
                    if (!seenBox && hasBox) return "Box";
                    if (!seenElevator && hasElevator) return "Elevator";
                    if (!seenKeyLock && hasKeyLock) return "KeyLock";
                    if (!seenRope && hasRope) return "RopeBlock";
                    return null;
                }

                seenCombined |= hasCombined;
                seenIce |= hasIce;
                seenBomb |= hasBomb;
                seenBox |= hasBox;
                seenElevator |= hasElevator;
                seenKeyLock |= hasKeyLock;
                seenRope |= hasRope;
            }

            return null;
        }

        private static void ScanLevelFeatures(
            GravityLevelDefinition level,
            out bool hasCombined,
            out bool hasIce,
            out bool hasBomb,
            out bool hasBox,
            out bool hasElevator,
            out bool hasKeyLock,
            out bool hasRope)
        {
            hasCombined = level.joints != null && level.joints.Count > 0;
            hasBox = level.boxes != null && level.boxes.Count > 0;
            hasElevator = level.elevators != null && level.elevators.Count > 0;
            hasIce = false;
            hasBomb = false;
            hasKeyLock = false;
            hasRope = false;

            ScanPieceListFeatures(level.pieces, ref hasIce, ref hasBomb, ref hasKeyLock, ref hasRope);

            if (level.boxes != null)
            {
                for (int i = 0; i < level.boxes.Count; i++)
                {
                    BoxRevealDefinition box = level.boxes[i];
                    if (box != null)
                        ScanPieceListFeatures(box.hiddenPieces, ref hasIce, ref hasBomb, ref hasKeyLock, ref hasRope);
                }
            }

            if (level.elevators != null)
            {
                for (int i = 0; i < level.elevators.Count; i++)
                {
                    ElevatorRevealDefinition elevator = level.elevators[i];
                    if (elevator != null)
                        ScanPieceListFeatures(elevator.hiddenPieces, ref hasIce, ref hasBomb, ref hasKeyLock, ref hasRope);
                }
            }
        }

        private static void ScanPieceListFeatures(
            List<PieceDefinition> pieces,
            ref bool hasIce,
            ref bool hasBomb,
            ref bool hasKeyLock,
            ref bool hasRope)
        {
            if (pieces == null)
                return;

            for (int i = 0; i < pieces.Count; i++)
            {
                PieceDefinition piece = pieces[i];
                if (piece == null)
                    continue;

                if (piece.frozenMoveCount > 0)
                    hasIce = true;

                switch (piece.specialBlockType)
                {
                    case PieceSpecialBlockType.Bomb:
                        hasBomb = true;
                        break;
                    case PieceSpecialBlockType.Key:
                    case PieceSpecialBlockType.Lock:
                        hasKeyLock = true;
                        break;
                    case PieceSpecialBlockType.Scissor:
                    case PieceSpecialBlockType.Rope:
                        hasRope = true;
                        break;
                }
            }
        }

        public static bool IsBoosterMilestoneLevel(int levelNumber)
        {
            return BoosterEconomyRuntime.Current.TryGetUnlockedBoosterForLevel(levelNumber, out _);
        }

        private void Awake()
        {
            if (closeButton == null)
            {
                Transform btn = transform.Find("CloseButton");
                if (btn != null)
                    closeButton = btn.GetComponent<Button>();
            }

            if (closeButton != null)
            {
                closeButton.gameObject.SetActive(true);
                closeButton.onClick.AddListener(Continue);
            }

            if (continueButton == null)
            {
                Transform btn = transform.Find("ContinueButton");
                if (btn != null)
                    continueButton = btn.GetComponent<Button>();
            }

            if (continueButton != null)
                continueButton.onClick.AddListener(Continue);

            ResolveHeaderTitleText();
            ResolveBoosterContentRoot();

            // The overlay is authored inactive, so Awake can first run inside
            // SetOverlayVisible(true). Hiding here would close the panel and
            // its selected content in the same frame it is being opened.
            if (isOpening)
                return;

            HideAllFeatureContents();

            if (overlayRoot != null)
                overlayRoot.SetActive(false);
        }

        private void OnEnable()
        {
            ApplySelectedReward();

            if (pausedBoard != null)
                return;

            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (activeBoard != null)
            {
                if (activeBoard.TryPauseTimer(this))
                    pausedBoard = activeBoard;
                if (idleHintPausedBoard == null && activeBoard.TryPauseIdleHint(this))
                    idleHintPausedBoard = activeBoard;
            }
        }

        private void OnDisable()
        {
            ResumeTimer();
            RestoreHud();
        }

        private void OnDestroy()
        {
            if (closeButton != null)
                closeButton.onClick.RemoveListener(Continue);
            if (continueButton != null)
                continueButton.onClick.RemoveListener(Continue);

            ResumeTimer();
            RestoreHud();
        }

        public void Show()
        {
            SetOverlayVisible(true);
        }

        /// <summary>
        /// Shows this popup for authored level milestone features (Freeze Timer, Hammer,
        /// Rocket, Ice block, Bomb block, Combined block). Activates only the matching
        /// child inside BoosterContent and deactivates all others.
        /// </summary>
        public bool ShowMilestoneFeatureForLevel(int levelNumber, PrototypeBoard board = null)
        {
            string targetFeature = ResolvePresentedFeatureForLevel(levelNumber);
            Transform contentRoot = ResolveBoosterContentRoot();

            if (string.IsNullOrEmpty(targetFeature) || contentRoot == null)
            {
                HideAllFeatureContents();
                SetOverlayVisible(false);
                return false;
            }

            bool foundMatch = false;
            int childCount = contentRoot.childCount;
            for (int i = 0; i < childCount; i++)
            {
                Transform child = contentRoot.GetChild(i);
                bool isMatch = MatchesFeatureName(child.name, targetFeature);
                child.gameObject.SetActive(isMatch);
                if (isMatch)
                    foundMatch = true;
            }

            if (!foundMatch)
            {
                Debug.LogWarning(
                    $"[New Booster Panel] Feature '{targetFeature}' for Level {levelNumber} not found under BoosterContent.",
                    this);
                HideAllFeatureContents();
                SetOverlayVisible(false);
                return false;
            }

            if (board != null)
            {
                pausedBoard = board;
                board.TryPauseTimer(this);
                if (idleHintPausedBoard == null && board.TryPauseIdleHint(this))
                    idleHintPausedBoard = board;
            }
            else
            {
                PrototypeBoard activeBoard = PrototypeBoard.Active;
                if (activeBoard != null)
                {
                    if (activeBoard.TryPauseTimer(this))
                        pausedBoard = activeBoard;
                    if (idleHintPausedBoard == null && activeBoard.TryPauseIdleHint(this))
                        idleHintPausedBoard = activeBoard;
                }
            }

            GrantInitialBoosterIfApplicable(levelNumber);
            UpdateHeaderTitle(IsBoosterMilestoneLevel(levelNumber));
            SetOverlayVisible(true);
            return true;
        }

        /// <summary>
        /// Shows this popup with the scene-authored visual bound to the supplied
        /// config. The visual objects are activated in place; no prefab is
        /// instantiated at runtime.
        /// </summary>
        public void Show(BoosterRewardConfig rewardConfig)
        {
            if (rewardConfig == null)
            {
                Debug.LogWarning("[New Booster Panel] A reward config is required to show the panel.", this);
                return;
            }

            selectedRewardConfig = rewardConfig;
            bool isBooster = rewardConfig.BoosterType == BoosterRewardType.FreezeTimer ||
                             rewardConfig.BoosterType == BoosterRewardType.Hammer ||
                             rewardConfig.BoosterType == BoosterRewardType.Rocket;
            UpdateHeaderTitle(isBooster);
            SetOverlayVisible(true);
            ApplySelectedReward();
        }

        public void Close()
        {
            if (!IsOverlayVisible)
                return;

            HideRewardContents();
            HideAllFeatureContents();
            SetOverlayVisible(false);
            ResumeTimer();
            Dismissed?.Invoke();
        }

        public void Continue()
        {
            BoosterRewardConfig claimedReward = selectedRewardConfig;
            selectedRewardConfig = null;

            Close();

            // The popup must restore its own HUD state before the tutorial
            // focus applies its dimmer and input restrictions.
            if (claimedReward != null)
                Claimed?.Invoke(claimedReward);

            Continued?.Invoke();
            continueClicked?.Invoke();
        }

        public void HideAllFeatureContents()
        {
            Transform contentRoot = ResolveBoosterContentRoot();
            if (contentRoot == null)
                return;

            int childCount = contentRoot.childCount;
            for (int i = 0; i < childCount; i++)
            {
                contentRoot.GetChild(i).gameObject.SetActive(false);
            }
        }

        private void ResolveHeaderTitleText()
        {
            if (headerTitleText != null)
                return;

            Transform titleTransform = transform.Find("Header/Title");
            if (titleTransform == null && overlayRoot != null)
                titleTransform = overlayRoot.transform.Find("NewBooster_featurePanel/Header/Title");
            if (titleTransform != null)
                headerTitleText = titleTransform.GetComponent<TMP_Text>();
        }

        private void UpdateHeaderTitle(bool isBooster)
        {
            ResolveHeaderTitleText();
            if (headerTitleText != null)
                headerTitleText.text = isBooster ? NewBoosterHeaderText : NewFeatureHeaderText;
        }

        private Transform ResolveBoosterContentRoot()
        {
            if (boosterContentRoot != null)
                return boosterContentRoot;

            boosterContentRoot = transform.Find("BoosterContent");
            if (boosterContentRoot == null && overlayRoot != null)
                boosterContentRoot = overlayRoot.transform.Find("NewBooster_featurePanel/BoosterContent");

            if (boosterContentRoot == null)
            {
                Transform[] transforms = GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < transforms.Length; i++)
                {
                    if (transforms[i].name == "BoosterContent")
                    {
                        boosterContentRoot = transforms[i];
                        break;
                    }
                }
            }

            return boosterContentRoot;
        }

        private static bool MatchesFeatureName(string childName, string targetFeature)
        {
            if (string.Equals(childName, targetFeature, StringComparison.OrdinalIgnoreCase))
                return true;

            string normChild = childName.Replace("_", "").Replace(" ", "");
            string normTarget = targetFeature.Replace("_", "").Replace(" ", "");
            return string.Equals(normChild, normTarget, StringComparison.OrdinalIgnoreCase);
        }

        private void GrantInitialBoosterIfApplicable(int levelNumber)
        {
            if (!BoosterEconomyRuntime.Current.TryGetUnlockedBoosterForLevel(levelNumber, out BoosterRewardType unlockedBooster))
                return;

            BoosterEconomyRuntime.Current.EnsureInitialUnlockGrantsForLevel(levelNumber);
            BoosterFirstUseTutorialRuntime.RefreshButtons(unlockedBooster);
        }

        private void ApplySelectedReward()
        {
            if (selectedRewardConfig == null)
                return;

            BoosterRewardConfig targetConfig = selectedRewardConfig;
            if (rewardContents == null)
                return;

            bool foundMatch = false;
            for (int index = 0; index < rewardContents.Length; index++)
            {
                BoosterRewardContentView content = rewardContents[index];
                if (content == null)
                    continue;

                bool shouldShow = content.RewardConfig == targetConfig;
                content.SetVisible(shouldShow);
                foundMatch |= shouldShow;
            }

            if (!foundMatch)
            {
                Debug.LogWarning(
                    $"[New Booster Panel] No authored content is bound to '{targetConfig.name}'.",
                    this);
            }
        }

        private void HideRewardContents()
        {
            if (rewardContents == null)
                return;

            for (int index = 0; index < rewardContents.Length; index++)
            {
                BoosterRewardContentView content = rewardContents[index];
                if (content != null)
                    content.SetVisible(false);
            }
        }

        /// <summary>
        /// The feature this panel really shows at <paramref name="levelNumber"/>. Rope follows its
        /// reward config instead of its first appearance: a Super Hard mixes it in before its intro level.
        /// </summary>
        public string ResolvePresentedFeatureForLevel(int levelNumber)
        {
            string targetFeature = GetFeatureTargetNameForLevel(levelNumber);
            if (TryGetConfiguredPresentationLevel(BoosterRewardType.RopeBlock, out int ropePresentationLevel))
            {
                if (targetFeature == "RopeBlock" && levelNumber != ropePresentationLevel)
                    targetFeature = null;
                else if (string.IsNullOrEmpty(targetFeature) && levelNumber == ropePresentationLevel)
                    targetFeature = "RopeBlock";
            }

            return targetFeature;
        }

        private bool TryGetConfiguredPresentationLevel(BoosterRewardType boosterType, out int presentationLevel)
        {
            presentationLevel = 0;
            if (rewardContents == null)
                return false;

            for (int index = 0; index < rewardContents.Length; index++)
            {
                BoosterRewardContentView content = rewardContents[index];
                if (content != null && content.RewardConfig != null &&
                    content.RewardConfig.BoosterType == boosterType)
                {
                    presentationLevel = content.RewardConfig.PresentationLevel;
                    return true;
                }
            }

            return false;
        }

        private void ResumeTimer()
        {
            if (pausedBoard != null)
            {
                pausedBoard.ResumeTimer(this);
                pausedBoard = null;
            }

            if (idleHintPausedBoard != null)
            {
                idleHintPausedBoard.ResumeIdleHint(this);
                idleHintPausedBoard = null;
            }
        }

        private bool IsOverlayVisible => overlayRoot != null ? overlayRoot.activeSelf : gameObject.activeSelf;

        private void SetOverlayVisible(bool visible)
        {
            bool wasVisible = IsOverlayVisible;
            if (visible)
                HideHud();

            GameObject target = overlayRoot != null ? overlayRoot : gameObject;
            isOpening = visible;
            target.SetActive(visible);
            isOpening = false;

            // The timer HUD and targeting UI share this canvas. Keep the modal
            // above all of them so their graphics cannot consume its button
            // raycasts.
            if (visible)
            {
                target.transform.SetAsLastSibling();
                if (!wasVisible)
                    SoundFeedbackRuntime.FeatureUnlocked();
            }

            if (!visible)
                RestoreHud();
        }

        private void HideHud()
        {
            if (hudIsHidden || hudObjectsToHide == null)
                return;

            hudObjectsWereActive = new bool[hudObjectsToHide.Length];
            for (int index = 0; index < hudObjectsToHide.Length; index++)
            {
                GameObject hudObject = hudObjectsToHide[index];
                if (hudObject == null)
                    continue;

                hudObjectsWereActive[index] = hudObject.activeSelf;
                if (hudObjectsWereActive[index])
                    hudObject.SetActive(false);
            }

            hudIsHidden = true;
        }

        private void RestoreHud()
        {
            if (!hudIsHidden || hudObjectsToHide == null)
                return;

            for (int index = 0; index < hudObjectsToHide.Length; index++)
            {
                GameObject hudObject = hudObjectsToHide[index];
                if (hudObject != null && hudObjectsWereActive != null && hudObjectsWereActive[index])
                    hudObject.SetActive(true);
            }

            hudObjectsWereActive = null;
            hudIsHidden = false;
        }
    }
}
