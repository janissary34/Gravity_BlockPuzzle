using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle.Presentation.Views;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

namespace GravityPuzzle
{
    /// <summary>
    /// Manages the level countdown timer and handles the game over (fail) flow.
    /// This script is designed to be fully modular so it can be dragged into any project.
    /// </summary>
    public class LevelTimerUI : MonoBehaviour
    {
        public static LevelTimerUI Active { get; private set; }

        [Header("Timer UI")]
        [Tooltip("The text component that displays the remaining time (e.g., 01:30)")]
        public TMP_Text timerText;

        [Tooltip("Slider that visually represents the remaining level time.")]
        [SerializeField] private Slider timerSlider;

        [Header("Timer Urgency Presentation")]
        [Tooltip("Full-screen red frame shown during the final seconds of an active countdown.")]
        [SerializeField] private GameObject timerUrgencyFrame;

        [Tooltip("Seconds remaining at which the urgency frame becomes visible.")]
        [Min(0.01f)] [SerializeField] private float timerUrgencyThresholdSeconds = 10f;

        [Tooltip("First campaign level allowed to show the red vignette.")]
        [Min(1)] [SerializeField] private int redVignetteFirstLevel = 1;

        [Tooltip("Shared presentation timing for the urgency-frame fade.")]
        [SerializeField] private TweenConfig timerUrgencyTweenConfig;

        [Tooltip("Canvas group on the urgency frame used for its fade.")]
        [SerializeField] private CanvasGroup timerUrgencyCanvasGroup;

        [Header("Fail Popup")]
        [Tooltip("The popup panel to show when the timer runs out")]
        public GameObject failPopupPanel;

        [Header("Continue Popup")]
        [Tooltip("Panel shown once when the level timer first expires.")]
        [SerializeField] private GameObject keepOnPlayingPanel;

        [Tooltip("Button that grants the one-time timer extension.")]
        [SerializeField] private Button liveAddsButton;

        [Tooltip("Non-ad continue button on the keep-on-playing panel.")]
        [SerializeField] private Button playOnButton;

        [Tooltip("Coin-based revive button on the keep-on-playing panel.")]
        [SerializeField] private Button reviveButton;

        [Tooltip("Button that declines the continue offer and opens the fail panel.")]
        [SerializeField] private Button closeKeepOnPlayingButton;

        [Tooltip("Body text on the continue panel displaying the seconds granted (e.g., 'Get 60 seconds to keep playing!').")]
        [SerializeField] private TMP_Text keepOnPlayingText;

        [Tooltip("Seconds granted for each progressive continue stage (e.g., 60, 120, 180, 180).")]
        [SerializeField] private float[] continueTimeStages = new float[] { 60f, 120f, 180f, 180f };

        [Tooltip("Gold cost for each progressive continue stage (e.g., 900, 1900, 2900, 3900).")]
        [SerializeField] private int[] continueCoinCosts = new int[] { 900, 1900, 2900, 3900 };

        [Tooltip("Seconds granted after the player accepts the continue offer (fallback if stages not configured).")]
        [Min(0.01f)] [SerializeField] private float continueTimeSeconds = 60f;

        [Header("Timer Expiry Confirmation (Are You Sure) Panel")]
        [Tooltip("Are-you-sure panel shown when closing the revive panel after timer expiry.")]
        [SerializeField] private GameObject timerExpiryConfirmationPanel;

        [Tooltip("HUD coin display brought above the revive panel while it is open.")]
        [SerializeField] private RectTransform uiCoinTransform;

        [Header("Buttons")]
        [Tooltip("Drag your Retry button here")]
        public Button retryButton;
        
        [Tooltip("Drag your Main Menu button here")]
        public Button mainMenuButton;

        [Header("Retry Confirmation Panel")]
        [Tooltip("Confirmation panel shown before the current level is restarted.")]
        [SerializeField] private GameObject retryConfirmationPanel;

        [Tooltip("HUD button that opens the retry confirmation panel.")]
        [SerializeField] private Button openRetryConfirmationButton;

        [Tooltip("Button in the confirmation panel that restarts the current level.")]
        [SerializeField] private Button confirmRetryButton;

        [Tooltip("Button in the confirmation panel that dismisses it.")]
        [SerializeField] private Button closeRetryConfirmationButton;

        [Tooltip("Legacy settings handler on the replay icon. It is closed before the retry panel opens.")]
        [SerializeField] private SettingsPanelButton retryButtonSettingsHandler;

        [Header("Lives")]
        [Tooltip("Lines of the confirmation panels that say what giving up costs.")]
        [SerializeField] private TMP_Text[] lifeWarningTexts = new TMP_Text[0];
        [Tooltip("Lives on the fail panel. Hidden while attempts cost nothing.")]
        [SerializeField] private LivesPillView failPanelLives;

        [Header("Scene Navigation")]
        [Tooltip("Name of your Main Menu scene. Leave blank to reload current level directly.")]
        public string mainMenuSceneName = "";

        // Global flag that other systems (like PuzzleDragController) can check to disable input
        public static bool IsGameOver { get; private set; }

        private const string LifeAtStakeText = "You will lose 1 life!";
        private const string NoLifeAtStakeText = "You won't lose a life!";

        private PrototypeBoard board;
        private OutOfLivesPopup outOfLivesPopup;
        private IPlayerLivesService playerLives;
        private string homeSceneName;
        private int lastDisplayedSecond = -1;
        private bool timerPresentationLocked;
        private bool timerUrgencyFrameVisible;
        private Tween timerUrgencyFadeTween;
        private Tween timerUrgencyScaleTween;
        private Tween timerTextUrgencyPulseTween;
        private RectTransform timerUrgencyFrameRect;
        private RectTransform timerTextRect;
        private Vector3 timerTextInitialScale;
        private bool timerTextUrgencyPulseVisible;
        private float configuredSliderTimeLimit = -1f;
        private bool continueOfferIsActive;
        private bool levelFailureHandled;
        private float currentContinueTimeSeconds = 60f;
        private int currentContinueCoinCost = 900;
        private TMP_Text reviveGoldText;
        private Button timerExpiryConfirmReviveButton;
        private TMP_Text timerExpiryConfirmReviveGoldText;
        private Button timerExpiryConfirmRetryButton;
        private Button timerExpiryConfirmCloseButton;
        private int uiCoinOriginalSiblingIndex = -1;
        private bool uiCoinRaised;
        private PanelEntrancePresentation keepOnPlayingMotion;
        private PanelEntrancePresentation timerExpiryConfirmationMotion;
        private PanelEntrancePresentation retryConfirmationMotion;
        private AddedTimePresentation addedTime;
        private FailPanelContent failPanelContent;
        private PrototypeBoard retryConfirmationPausedBoard;
        private PrototypeBoard retryConfirmationIdleHintPausedBoard;

        private void Awake()
        {
            // Always ensure the game state is reset when this script wakes up (e.g. on scene reload)
            IsGameOver = false;

            ResolveKeepOnPlayingTextReference();
            ResolveUiCoinReference();
            int initialStage = board != null ? board.TimerExpiryContinueCount : 0;
            currentContinueTimeSeconds = GetContinueSecondsForStage(initialStage);
            currentContinueCoinCost = GetContinueCoinCostForStage(initialStage);
            UpdateKeepOnPlayingText(currentContinueTimeSeconds);
            UpdateReviveCostTexts(currentContinueCoinCost);

            // Keep the fail overlay out of the EventSystem raycast results as
            // soon as the scene is initialized. Waiting until Start leaves a
            // frame in which its full-panel Image can reject a booster target
            // tap, depending on Unity's component update order.
            if (failPopupPanel != null)
            {
                failPopupPanel.SetActive(false);
                if (timerUrgencyTweenConfig != null && timerUrgencyTweenConfig.FailPanelConfig != null)
                    failPanelContent = new FailPanelContent(failPopupPanel, timerUrgencyTweenConfig.FailPanelConfig);
            }

            if (keepOnPlayingPanel != null)
            {
                keepOnPlayingPanel.SetActive(false);
                keepOnPlayingMotion = keepOnPlayingPanel.GetComponent<PanelEntrancePresentation>();
            }

            if (timerExpiryConfirmationPanel != null)
            {
                timerExpiryConfirmationPanel.SetActive(false);
                timerExpiryConfirmationMotion = timerExpiryConfirmationPanel.GetComponent<PanelEntrancePresentation>();
            }

            if (timerUrgencyFrame != null && timerUrgencyCanvasGroup == null)
                timerUrgencyCanvasGroup = timerUrgencyFrame.GetComponent<CanvasGroup>();

            if (timerUrgencyFrame != null)
                timerUrgencyFrameRect = timerUrgencyFrame.GetComponent<RectTransform>();

            if (timerText != null)
            {
                timerTextRect = timerText.rectTransform;
                timerTextInitialScale = timerTextRect.localScale;
                if (timerUrgencyTweenConfig != null)
                    addedTime = new AddedTimePresentation(timerText, timerUrgencyTweenConfig);
            }

            timerUrgencyFrameVisible = true;
            SetTimerUrgencyFrameVisible(false);

            if (retryConfirmationPanel != null)
            {
                retryConfirmationPanel.SetActive(false);
                retryConfirmationMotion = retryConfirmationPanel.GetComponent<PanelEntrancePresentation>();
            }
        }

        private void OnEnable()
        {
            Active = this;
            BindBoard(PrototypeBoard.Active);
        }

        private void OnDisable()
        {
            SoundFeedbackRuntime.SetClockTickingActive(false);
            ResumeTimerForRetryConfirmation();
            uiCoinRaised = false;
            timerUrgencyFadeTween?.Kill();
            timerUrgencyFadeTween = null;
            timerUrgencyScaleTween?.Kill();
            timerUrgencyScaleTween = null;
            timerTextUrgencyPulseTween?.Kill();
            timerTextUrgencyPulseTween = null;
            timerTextUrgencyPulseVisible = false;
            addedTime?.Stop();
            BindBoard(null);

            if (Active == this)
            {
                Active = null;
                IsGameOver = false;
            }
        }

        private void Start()
        {
            if (retryButton != null)
                retryButton.onClick.AddListener(OnRetryClicked);
                
            if (mainMenuButton != null)
                mainMenuButton.onClick.AddListener(OnMainMenuClicked);

            BindKeepOnPlayingButtons();
            BindTimerExpiryConfirmationButtons();

            if (openRetryConfirmationButton != null)
                openRetryConfirmationButton.onClick.AddListener(OpenRetryConfirmation);

            if (confirmRetryButton != null)
                confirmRetryButton.onClick.AddListener(OnRetryClicked);

            if (closeRetryConfirmationButton != null)
                closeRetryConfirmationButton.onClick.AddListener(CloseRetryConfirmation);

            SetTimerVisible(false);

            // The game can also start right in a level, without passing Home.
            RequireLife(ResumeLevel);
        }

        /// <summary>Supplied by the scene composition root; without it attempts cost nothing.</summary>
        public void ConfigureLives(IPlayerLivesService lives, OutOfLivesPopup popup, string homeScene)
        {
            playerLives = lives;
            outOfLivesPopup = popup;
            homeSceneName = homeScene;
            if (failPanelLives != null)
                failPanelLives.Configure(lives);
        }

        private void Update()
        {
            BindBoard(PrototypeBoard.Active);

            // LevelFailed is the primary notification path. This check covers
            // a failure that occurs before this UI has subscribed, such as a
            // timer expiring during scene initialization. Once the one-time
            // continue has been used, keep the fail overlay authoritative
            // while the board remains failed.
            if (board != null && board.HasFailed)
            {
                if (!levelFailureHandled)
                    HandleLevelFailed();
            }

            bool timerVisible = IsTimerVisibleForState();
            SetTimerVisible(timerVisible);

            bool activeCountdown = timerVisible && !timerPresentationLocked;
            SetTimerUrgencyFrameVisible(
                activeCountdown &&
                board.IsTimerStarted &&
                board.TimeRemaining > 0f &&
                board.TimeRemaining <= timerUrgencyThresholdSeconds &&
                GravityLevelRuntime.CurrentLevelNumber >= redVignetteFirstLevel);
            SetTimerTextUrgencyPulseVisible(
                activeCountdown &&
                board.IsTimerStarted &&
                board.TimeRemaining > 0f &&
                board.TimeRemaining <= timerUrgencyThresholdSeconds);
            SoundFeedbackRuntime.SetClockTickingActive(
                activeCountdown &&
                board.IsTimerStarted &&
                board.IsTimerActive &&
                !board.IsTimerPaused &&
                board.TimeRemaining > 0f &&
                board.TimeRemaining <= timerUrgencyThresholdSeconds);
            if (!timerVisible)
                return;

            // While added seconds roll in, the HUD trails the real time.
            float shownTime = Mathf.Max(0f, board.TimeRemaining - (addedTime != null ? addedTime.SecondsNotShown : 0f));
            UpdateTimerDisplay(shownTime);
            UpdateTimerSlider(shownTime);
        }

        private void BindBoard(PrototypeBoard nextBoard)
        {
            if (board == nextBoard)
                return;

            if (board != null)
            {
                board.LevelFailed -= HandleLevelFailed;
                board.GameStateChanged -= HandleGameStateChanged;
            }

            board = nextBoard;
            lastDisplayedSecond = -1;
            configuredSliderTimeLimit = -1f;
            levelFailureHandled = false;
            timerPresentationLocked = board != null &&
                (board.GameState == GravityPuzzle.Core.StateMachine.GameState.LevelComplete ||
                 board.GameState == GravityPuzzle.Core.StateMachine.GameState.Result);

            if (board != null)
            {
                board.LevelFailed += HandleLevelFailed;
                board.GameStateChanged += HandleGameStateChanged;
            }
        }

        private void HandleLevelFailed()
        {
            if (levelFailureHandled)
                return;

            // A failure presentation (bomb explosion) still owns the screen;
            // the Update fallback reveals the result once the board allows it.
            if (board != null && !board.IsFailResultReady)
                return;

            levelFailureHandled = true;

            if (board != null && board.WasTimerExpiryFailure)
            {
                ShowKeepOnPlayingPopup();
                return;
            }

            ShowFailPopup();
        }

        private void HandleGameStateChanged(
            GravityPuzzle.Core.StateMachine.GameState previousState,
            GravityPuzzle.Core.StateMachine.GameState nextState)
        {
            timerPresentationLocked =
                nextState == GravityPuzzle.Core.StateMachine.GameState.LevelComplete ||
                nextState == GravityPuzzle.Core.StateMachine.GameState.Result;

            if (timerPresentationLocked)
            {
                SoundFeedbackRuntime.SetClockTickingActive(false);
                bool keepVisible = IsTimerVisibleForState();
                SetTimerVisible(keepVisible);
                if (keepVisible && board != null)
                {
                    UpdateTimerDisplay(board.TimeRemaining);
                    UpdateTimerSlider(board.TimeRemaining);
                }
                SetTimerUrgencyFrameVisible(false);
                SetTimerTextUrgencyPulseVisible(false);
            }
        }

        private bool IsTimerVisibleForState()
        {
            if (board == null || board.TimeLimit <= 0f)
                return false;

            if (!timerPresentationLocked)
                return true;

            return !board.HasFailed &&
                   (board.GameState == GravityPuzzle.Core.StateMachine.GameState.LevelComplete ||
                    board.GameState == GravityPuzzle.Core.StateMachine.GameState.Result);
        }

        private void SetTimerVisible(bool visible)
        {
            if (timerText != null && timerText.gameObject.activeSelf != visible)
                timerText.gameObject.SetActive(visible);

            if (timerSlider != null && timerSlider.gameObject.activeSelf != visible)
                timerSlider.gameObject.SetActive(visible);
        }

        private void SetTimerUrgencyFrameVisible(bool visible)
        {
            if (timerUrgencyFrame == null || timerUrgencyFrameVisible == visible)
                return;

            timerUrgencyFrameVisible = visible;
            timerUrgencyFadeTween?.Kill();
            timerUrgencyScaleTween?.Kill();

            if (timerUrgencyCanvasGroup == null || timerUrgencyTweenConfig == null)
            {
                if (timerUrgencyCanvasGroup != null)
                    timerUrgencyCanvasGroup.alpha = visible ? 1f : 0f;

                if (timerUrgencyFrameRect != null)
                    timerUrgencyFrameRect.localScale = Vector3.one;

                timerUrgencyFrame.SetActive(visible);
                return;
            }

            if (visible)
            {
                if (!timerUrgencyFrame.activeSelf)
                    timerUrgencyFrame.SetActive(true);

                timerUrgencyCanvasGroup.alpha = 0f;
                if (timerUrgencyFrameRect != null)
                {
                    timerUrgencyFrameRect.localScale = Vector3.one * timerUrgencyTweenConfig.TimerUrgencyFrameStartScale;
                    timerUrgencyScaleTween = timerUrgencyFrameRect
                        .DOScale(Vector3.one, timerUrgencyTweenConfig.TimerUrgencyFrameRevealDuration)
                        .SetEase(timerUrgencyTweenConfig.TimerUrgencyFrameRevealEase)
                        .SetLink(timerUrgencyFrame, LinkBehaviour.KillOnDisable)
                        .SetAutoKill(true);
                }

                timerUrgencyFadeTween = timerUrgencyCanvasGroup
                    .DOFade(1f, timerUrgencyTweenConfig.TimerUrgencyFadeInDuration)
                    .SetEase(timerUrgencyTweenConfig.TimerUrgencyFadeInEase)
                    .SetLink(timerUrgencyFrame, LinkBehaviour.KillOnDisable)
                    .SetAutoKill(true);
                return;
            }

            if (!timerUrgencyFrame.activeSelf)
                return;

            if (timerUrgencyFrameRect != null)
                timerUrgencyFrameRect.localScale = Vector3.one;

            timerUrgencyFadeTween = timerUrgencyCanvasGroup
                .DOFade(0f, timerUrgencyTweenConfig.TimerUrgencyFadeOutDuration)
                .SetEase(timerUrgencyTweenConfig.TimerUrgencyFadeOutEase)
                .SetLink(timerUrgencyFrame, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true)
                .OnComplete(() =>
                {
                    if (timerUrgencyFrame != null && !timerUrgencyFrameVisible)
                        timerUrgencyFrame.SetActive(false);
                });
        }

        private void SetTimerTextUrgencyPulseVisible(bool visible)
        {
            if (timerTextRect == null ||
                timerUrgencyTweenConfig == null ||
                timerTextUrgencyPulseVisible == visible)
                return;

            timerTextUrgencyPulseVisible = visible;
            timerTextUrgencyPulseTween?.Kill();

            if (!visible)
            {
                timerTextRect.localScale = timerTextInitialScale;
                return;
            }

            timerTextUrgencyPulseTween = DOTween.Sequence()
                .Append(
                    timerTextRect
                        .DOScale(
                            timerTextInitialScale * timerUrgencyTweenConfig.TimerUrgencyTextPulseScale,
                            timerUrgencyTweenConfig.TimerUrgencyTextPulseHalfDuration)
                        .SetEase(timerUrgencyTweenConfig.TimerUrgencyTextPulseEase))
                .Append(
                    timerTextRect
                        .DOScale(
                            timerTextInitialScale,
                            timerUrgencyTweenConfig.TimerUrgencyTextPulseHalfDuration)
                        .SetEase(timerUrgencyTweenConfig.TimerUrgencyTextPulseEase))
                .AppendInterval(timerUrgencyTweenConfig.TimerUrgencyTextPulseWaitDuration)
                .SetLoops(-1)
                .SetLink(timerText.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        private void UpdateTimerSlider(float timeRemaining)
        {
            if (timerSlider == null || board == null)
                return;

            float timeLimit = Mathf.Max(0f, board.TimeLimit);
            if (!Mathf.Approximately(configuredSliderTimeLimit, timeLimit))
            {
                configuredSliderTimeLimit = timeLimit;
                timerSlider.minValue = 0f;
                timerSlider.maxValue = timeLimit;
            }

            timerSlider.SetValueWithoutNotify(Mathf.Clamp(timeRemaining, 0f, timeLimit));
        }

        private void UpdateTimerDisplay(float timeRemaining)
        {
            if (timerText == null) return;

            int totalSeconds = Mathf.CeilToInt(timeRemaining);
            if (totalSeconds == lastDisplayedSecond)
                return;

            lastDisplayedSecond = totalSeconds;
            int minutes = totalSeconds / 60;
            int seconds = totalSeconds % 60;
            timerText.SetText("{0:00}:{1:00}", minutes, seconds);
            
            if (totalSeconds <= Mathf.CeilToInt(timerUrgencyThresholdSeconds) && totalSeconds > 0)
            {
                timerText.color = Color.red;
            }
            else
            {
                // Keep the authored black timer colour until the urgency window.
                timerText.color = Color.black;
            }
        }

        public void ShowFailPopup()
        {
            IsGameOver = true;
            continueOfferIsActive = false;
            if (board != null)
                board.RecordLostAttempt();

            if (keepOnPlayingPanel != null)
                keepOnPlayingPanel.SetActive(false);

            if (timerExpiryConfirmationPanel != null)
                timerExpiryConfirmationPanel.SetActive(false);

            RestoreUiCoinSiblingOrder();

            SoundFeedbackRuntime.SetClockTickingActive(false);
            SetTimerUrgencyFrameVisible(false);
            SetTimerTextUrgencyPulseVisible(false);
            
            if (failPopupPanel != null)
            {
                if (!failPopupPanel.activeSelf)
                    SoundFeedbackRuntime.LevelFailed();
                failPanelContent?.Apply(board, LevelProgressManager.Instance);
                if (failPanelLives != null)
                    failPanelLives.gameObject.SetActive(playerLives != null);
                failPopupPanel.SetActive(true);
            }
            else
            {
                SoundFeedbackRuntime.LevelFailed();
            }
        }

        private void ShowKeepOnPlayingPopup()
        {
            IsGameOver = true;
            continueOfferIsActive = true;
            SoundFeedbackRuntime.SetClockTickingActive(false);
            SetTimerUrgencyFrameVisible(false);
            SetTimerTextUrgencyPulseVisible(false);

            if (failPopupPanel != null)
                failPopupPanel.SetActive(false);

            if (timerExpiryConfirmationPanel != null)
                timerExpiryConfirmationPanel.SetActive(false);

            int stageIndex = board != null ? board.TimerExpiryContinueCount : 0;
            currentContinueTimeSeconds = GetContinueSecondsForStage(stageIndex);
            currentContinueCoinCost = GetContinueCoinCostForStage(stageIndex);
            UpdateKeepOnPlayingText(currentContinueTimeSeconds);
            BindKeepOnPlayingButtons();
            BindTimerExpiryConfirmationButtons();
            BindTimerExpiryConfirmationButtons();
            UpdateReviveCostTexts(currentContinueCoinCost);

            if (keepOnPlayingPanel != null)
                keepOnPlayingPanel.SetActive(true);

            BringUiCoinAboveRevivePanel();
            SoundFeedbackRuntime.ContinueOfferOpened();
        }

        public float GetContinueSecondsForStage(int stageIndex)
        {
            float[] stages = (continueTimeStages != null && continueTimeStages.Length > 0)
                ? continueTimeStages
                : new float[] { 60f, 120f, 180f, 180f };

            int clampedIndex = Mathf.Clamp(stageIndex, 0, stages.Length - 1);
            return stages[clampedIndex];
        }

        public int GetContinueCoinCostForStage(int stageIndex)
        {
            int[] costs = (continueCoinCosts != null && continueCoinCosts.Length > 0)
                ? continueCoinCosts
                : new int[] { 900, 1900, 2900, 3900 };

            int clampedIndex = Mathf.Clamp(stageIndex, 0, costs.Length - 1);
            return costs[clampedIndex];
        }

        private void UpdateKeepOnPlayingText(float seconds)
        {
            ResolveKeepOnPlayingTextReference();

            if (keepOnPlayingText != null)
            {
                int totalSeconds = Mathf.RoundToInt(seconds);
                keepOnPlayingText.text = $"Get {totalSeconds} seconds to keep playing!";
            }
        }

        private void ResolveKeepOnPlayingTextReference()
        {
            if (keepOnPlayingText != null || keepOnPlayingPanel == null)
                return;

            TMP_Text[] texts = keepOnPlayingPanel.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] != null &&
                    (texts[i].gameObject.name.Contains("(2)") ||
                     texts[i].text.Contains("seconds") ||
                     texts[i].text.Contains("Get ")))
                {
                    keepOnPlayingText = texts[i];
                    break;
                }
            }
        }

        private void ResolveKeepOnPlayingButtons()
        {
            if (keepOnPlayingPanel == null)
                return;

            Button[] buttons = keepOnPlayingPanel.GetComponentsInChildren<Button>(true);

            if (liveAddsButton == null || !liveAddsButton.transform.IsChildOf(keepOnPlayingPanel.transform))
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (buttons[i] != null &&
                        (buttons[i].gameObject.name.Contains("Live_adds") ||
                         buttons[i].gameObject.name.Contains("adds") ||
                         buttons[i].gameObject.name.Contains("Free") ||
                         buttons[i].gameObject.name.Contains("free")))
                    {
                        liveAddsButton = buttons[i];
                        break;
                    }
                }
            }

            if (playOnButton == null || !playOnButton.transform.IsChildOf(keepOnPlayingPanel.transform))
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (buttons[i] != null &&
                        (buttons[i].gameObject.name.Contains("Play_on") ||
                         buttons[i].gameObject.name.Contains("play_on")))
                    {
                        playOnButton = buttons[i];
                        break;
                    }
                }
            }

            if (closeKeepOnPlayingButton == null || !closeKeepOnPlayingButton.transform.IsChildOf(keepOnPlayingPanel.transform))
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (buttons[i] != null &&
                        (buttons[i].gameObject.name.Contains("Close") ||
                         buttons[i].gameObject.name.Contains("close")))
                    {
                        closeKeepOnPlayingButton = buttons[i];
                        break;
                    }
                }
            }

            if (reviveButton == null || !reviveButton.transform.IsChildOf(keepOnPlayingPanel.transform))
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (buttons[i] != null &&
                        buttons[i].gameObject.name.Contains("Revive"))
                    {
                        reviveButton = buttons[i];
                        break;
                    }
                }
            }

            if (reviveButton != null && reviveGoldText == null)
                reviveGoldText = FindGoldTextOnReviveButton(reviveButton.transform);
        }

        private void BindKeepOnPlayingButtons()
        {
            ResolveKeepOnPlayingButtons();

            if (reviveButton != null)
            {
                reviveButton.onClick.RemoveListener(OnReviveClicked);
                reviveButton.onClick.AddListener(OnReviveClicked);
            }

            if (liveAddsButton != null)
            {
                liveAddsButton.onClick.RemoveListener(OnLiveAddsClicked);
                liveAddsButton.onClick.AddListener(OnLiveAddsClicked);
            }

            if (playOnButton != null)
            {
                playOnButton.onClick.RemoveListener(OnKeepOnPlayingClosed);
                playOnButton.onClick.AddListener(OnKeepOnPlayingClosed);
            }

            if (closeKeepOnPlayingButton != null)
            {
                closeKeepOnPlayingButton.onClick.RemoveListener(OnKeepOnPlayingClosed);
                closeKeepOnPlayingButton.onClick.AddListener(OnKeepOnPlayingClosed);
            }
        }

        private void BindTimerExpiryConfirmationButtons()
        {
            if (timerExpiryConfirmationPanel == null)
                return;

            Button[] buttons = timerExpiryConfirmationPanel.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                Button candidate = buttons[i];
                if (candidate == null)
                    continue;

                string btnName = candidate.gameObject.name;
                if (btnName.Contains("Revive"))
                {
                    timerExpiryConfirmReviveButton = candidate;
                    if (timerExpiryConfirmReviveGoldText == null)
                        timerExpiryConfirmReviveGoldText = FindGoldTextOnReviveButton(candidate.transform);
                }
                else if (btnName.Contains("Close") || btnName.Contains("close"))
                {
                    timerExpiryConfirmCloseButton = candidate;
                }
                else if (btnName.Contains("retry") || btnName.Contains("Retry"))
                {
                    timerExpiryConfirmRetryButton = candidate;
                }
            }

            if (timerExpiryConfirmReviveButton != null)
            {
                timerExpiryConfirmReviveButton.onClick.RemoveListener(OnReviveClicked);
                timerExpiryConfirmReviveButton.onClick.AddListener(OnReviveClicked);
            }

            if (timerExpiryConfirmCloseButton != null)
            {
                timerExpiryConfirmCloseButton.onClick.RemoveListener(OnTimerExpiryConfirmClosed);
                timerExpiryConfirmCloseButton.onClick.AddListener(OnTimerExpiryConfirmClosed);
            }

            if (timerExpiryConfirmRetryButton != null)
            {
                timerExpiryConfirmRetryButton.onClick.RemoveListener(OnRetryClicked);
                timerExpiryConfirmRetryButton.onClick.AddListener(OnRetryClicked);
            }
        }

        private static TMP_Text FindGoldTextOnReviveButton(Transform reviveButtonRoot)
        {
            if (reviveButtonRoot == null)
                return null;

            TMP_Text[] texts = reviveButtonRoot.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] != null && texts[i].gameObject.name.Contains("gold"))
                    return texts[i];
            }

            return null;
        }

        private void UpdateReviveCostTexts(int coinCost)
        {
            if (reviveGoldText != null)
                reviveGoldText.SetText("{0}", coinCost);

            if (timerExpiryConfirmReviveGoldText != null)
                timerExpiryConfirmReviveGoldText.SetText("{0}", coinCost);
        }

        private void UpdateTimerExpiryConfirmationLevelText()
        {
            if (timerExpiryConfirmationPanel == null)
                return;

            Transform titleTransform = timerExpiryConfirmationPanel.transform.Find("Header_Yellow/Text (TMP)");
            if (titleTransform == null)
                titleTransform = timerExpiryConfirmationPanel.transform.Find("Retry_title/Text (TMP)");

            if (titleTransform == null)
                return;

            TMP_Text titleText = titleTransform.GetComponent<TMP_Text>();
            if (titleText != null)
                titleText.SetText("Level {0}", GravityLevelRuntime.CurrentLevelNumber);
        }

        private void ResolveUiCoinReference()
        {
            if (uiCoinTransform != null)
            {
                if (uiCoinOriginalSiblingIndex < 0)
                    uiCoinOriginalSiblingIndex = uiCoinTransform.GetSiblingIndex();
                return;
            }

            Transform found = transform.Find("UI_Coin");
            if (found == null && transform.parent != null)
                found = transform.parent.Find("UI_Coin");

            if (found is RectTransform rect)
            {
                uiCoinTransform = rect;
                uiCoinOriginalSiblingIndex = rect.GetSiblingIndex();
            }
        }

        private void BringUiCoinAboveRevivePanel()
        {
            ResolveUiCoinReference();
            if (uiCoinTransform == null)
                return;

            if (uiCoinOriginalSiblingIndex < 0)
                uiCoinOriginalSiblingIndex = uiCoinTransform.GetSiblingIndex();

            uiCoinTransform.gameObject.SetActive(true);
            uiCoinTransform.SetAsLastSibling();
            uiCoinRaised = true;
        }

        private void RestoreUiCoinSiblingOrder()
        {
            if (!uiCoinRaised || uiCoinTransform == null)
                return;

            if (uiCoinOriginalSiblingIndex >= 0 &&
                uiCoinTransform.parent != null &&
                uiCoinTransform.parent.gameObject.activeInHierarchy)
            {
                int maxIndex = Mathf.Max(0, uiCoinTransform.parent.childCount - 1);
                uiCoinTransform.SetSiblingIndex(Mathf.Clamp(uiCoinOriginalSiblingIndex, 0, maxIndex));
            }

            uiCoinRaised = false;
        }

        /// <summary>
        /// Handles the coin-based Revive button on both the revive panel and the
        /// timer-expiry confirmation panel.
        /// </summary>
        public void OnReviveClicked()
        {
            if (board == null)
                board = PrototypeBoard.Active;

            if (board == null)
            {
                Debug.LogWarning("[LevelTimerUI] OnReviveClicked ignored because board is null.");
                return;
            }

            if (!continueOfferIsActive &&
                (keepOnPlayingPanel == null || !keepOnPlayingPanel.activeSelf) &&
                (timerExpiryConfirmationPanel == null || !timerExpiryConfirmationPanel.activeSelf))
            {
                Debug.LogWarning("[LevelTimerUI] OnReviveClicked ignored because continue offer is inactive.");
                return;
            }

            if (!GravityLevelRuntime.TrySpendPlayerCoins(currentContinueCoinCost))
            {
                Debug.LogWarning($"[LevelTimerUI] Not enough gold for revive ({GravityLevelRuntime.CurrentPlayerCoinAmount}/{currentContinueCoinCost}).");
                return;
            }

            if (!board.TryResumeAfterTimerExpiry(currentContinueTimeSeconds))
            {
                Debug.LogWarning($"[LevelTimerUI] TryResumeAfterTimerExpiry failed for {currentContinueTimeSeconds}s.");
                return;
            }

            continueOfferIsActive = false;
            levelFailureHandled = false;
            IsGameOver = false;
            lastDisplayedSecond = -1;
            SetTimerUrgencyFrameVisible(false);
            SetTimerTextUrgencyPulseVisible(false);
            RestoreUiCoinSiblingOrder();
            ClosePanel(keepOnPlayingPanel, keepOnPlayingMotion);
            ClosePanel(timerExpiryConfirmationPanel, timerExpiryConfirmationMotion);
            addedTime?.Play(currentContinueTimeSeconds);
        }

        private static void ClosePanel(GameObject panel, PanelEntrancePresentation motion)
        {
            if (motion != null)
                motion.Close();
            else if (panel != null)
                panel.SetActive(false);
        }

        /// <summary>
        /// Handles the keep-on-playing panel's live-adds button. Advertising
        /// completion can call this same method after its reward is granted.
        /// </summary>
        public void OnLiveAddsClicked()
        {
            if (board == null)
                board = PrototypeBoard.Active;

            if (board == null)
            {
                Debug.LogWarning("[LevelTimerUI] OnLiveAddsClicked ignored because board is null.");
                return;
            }

            if (!continueOfferIsActive && (keepOnPlayingPanel == null || !keepOnPlayingPanel.activeSelf))
            {
                Debug.LogWarning("[LevelTimerUI] OnLiveAddsClicked ignored because continue offer is inactive.");
                return;
            }

            if (!board.TryResumeAfterTimerExpiry(currentContinueTimeSeconds))
            {
                Debug.LogWarning($"[LevelTimerUI] TryResumeAfterTimerExpiry failed for {currentContinueTimeSeconds}s.");
                return;
            }

            continueOfferIsActive = false;
            levelFailureHandled = false;
            IsGameOver = false;
            lastDisplayedSecond = -1;
            SetTimerUrgencyFrameVisible(false);
            SetTimerTextUrgencyPulseVisible(false);
            ClosePanel(keepOnPlayingPanel, keepOnPlayingMotion);
            addedTime?.Play(currentContinueTimeSeconds);
        }

        private void OnKeepOnPlayingClosed()
        {
            if (keepOnPlayingPanel != null)
                keepOnPlayingPanel.SetActive(false);

            if (timerExpiryConfirmationPanel != null)
            {
                BindTimerExpiryConfirmationButtons();
                if (timerExpiryConfirmReviveButton != null)
                    timerExpiryConfirmReviveButton.gameObject.SetActive(true);
                if (timerExpiryConfirmRetryButton != null)
                    timerExpiryConfirmRetryButton.gameObject.SetActive(false);
                UpdateReviveCostTexts(currentContinueCoinCost);
                UpdateTimerExpiryConfirmationLevelText();
                UpdateLifeWarnings();
                timerExpiryConfirmationPanel.SetActive(true);
                BringUiCoinAboveRevivePanel();
                return;
            }

            RestoreUiCoinSiblingOrder();
            ShowFailPopup();
        }

        private void OnTimerExpiryConfirmClosed()
        {
            if (timerExpiryConfirmationPanel != null)
                timerExpiryConfirmationPanel.SetActive(false);

            ShowFailPopup();
        }

        public void OpenRetryConfirmation()
        {
            if (retryButtonSettingsHandler != null)
                retryButtonSettingsHandler.CloseSettingsPanel();

            if (retryConfirmationPanel != null)
            {
                Transform reviveChild = retryConfirmationPanel.transform.Find("Revive_btn");
                if (reviveChild != null)
                    reviveChild.gameObject.SetActive(false);

                Transform retryChild = retryConfirmationPanel.transform.Find("retry_btn");
                if (retryChild != null)
                    retryChild.gameObject.SetActive(true);

                UpdateLifeWarnings();
                if (retryConfirmationMotion != null)
                    retryConfirmationMotion.Open();
                else
                    retryConfirmationPanel.SetActive(true);
                PauseTimerForRetryConfirmation();
            }
        }

        public void CloseRetryConfirmation()
        {
            ResumeTimerForRetryConfirmation();
            ClosePanel(retryConfirmationPanel, retryConfirmationMotion);
        }

        // Hook this up to your "Retry" button's OnClick event in the inspector
        public void OnRetryClicked()
        {
            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (activeBoard != null)
                activeBoard.RecordRetry();
            RequireLife(RestartLevel);
        }

        private void RestartLevel()
        {
            ResumeTimerForRetryConfirmation();
            IsGameOver = false;
            // Tell the runtime to skip the main menu and immediately start this level again
            GravityLevelRuntime.RequestRestart();
            // Reload the current level from scratch
            Scene activeScene = SceneManager.GetActiveScene();
            SplashSceneLoader.LoadViaSplash(activeScene.name);
        }

        /// <summary>Goes on at once, or only after a player without lives got one. Otherwise Home opens.</summary>
        private void RequireLife(System.Action onLifeReady)
        {
            if (playerLives == null || playerLives.CanPlay)
            {
                onLifeReady();
                return;
            }

            // Until a level starts over, the board behind the popup takes no input.
            IsGameOver = true;
            outOfLivesPopup.Open(onLifeReady, OpenHome);
        }

        private void ResumeLevel()
        {
            IsGameOver = false;
        }

        private void OpenHome()
        {
            SplashSceneLoader.LoadViaSplash(homeSceneName);
        }

        private void UpdateLifeWarnings()
        {
            string warning = board != null && board.IsLifeAtStake ? LifeAtStakeText : NoLifeAtStakeText;
            for (int index = 0; index < lifeWarningTexts.Length; index++)
                lifeWarningTexts[index].text = warning;
        }

        private void PauseTimerForRetryConfirmation()
        {
            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (activeBoard == null)
                return;

            if (retryConfirmationPausedBoard == null && activeBoard.TryPauseTimer(this))
                retryConfirmationPausedBoard = activeBoard;

            if (retryConfirmationIdleHintPausedBoard == null && activeBoard.TryPauseIdleHint(this))
                retryConfirmationIdleHintPausedBoard = activeBoard;
        }

        private void ResumeTimerForRetryConfirmation()
        {
            if (retryConfirmationPausedBoard != null)
            {
                retryConfirmationPausedBoard.ResumeTimer(this);
                retryConfirmationPausedBoard = null;
            }

            if (retryConfirmationIdleHintPausedBoard != null)
            {
                retryConfirmationIdleHintPausedBoard.ResumeIdleHint(this);
                retryConfirmationIdleHintPausedBoard = null;
            }
        }

        // Hook this up to your "Main Menu" button's OnClick event in the inspector
        public void OnMainMenuClicked()
        {
            if (board != null)
                board.RecordLostAttempt();
            IsGameOver = false;
            GravityLevelRuntime.RequestRestart();
            if (!string.IsNullOrEmpty(mainMenuSceneName))
            {
                SceneManager.LoadScene(mainMenuSceneName);
            }
            else
            {
                Scene activeScene = SceneManager.GetActiveScene();
                SceneManager.LoadScene(activeScene.name);
            }
        }
    }
}
