using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Input;
using GravityPuzzle.Gameplay.Tutorial;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle.Infrastructure.Pooling;
using GravityPuzzle.Presentation.VFX;
using GravityPuzzle.Presentation.Views;

namespace GravityPuzzle
{
    /// <summary>
    /// One-use-per-level hammer. Press the UI button to enter targeting mode,
    /// then tap one visible cell belonging to a movable puzzle piece. A frozen
    /// piece is targeted as a whole: the hit lowers its ice counter by one.
    /// A locked piece is also targeted as a whole: the hit breaks its lock.
    /// </summary>
    public sealed class HammerBooster : MonoBehaviour
    {
        // A valid hammer hit removes its targeted runtime cell, then commits
        // the remaining topology to the authoritative board grid.
        private const bool TopologyEditingEnabled = true;
        private const float PostExecutionCooldownSeconds = 0.25f;

        public static bool IsTargeting =>
            activeBooster != null || Time.frameCount <= suppressGameplayThroughFrame;
        public static bool IsExecuting => activeImpactCount > 0;
        public static bool IsInCooldown => Time.unscaledTime < cooldownUntilUnscaledTime;
        public static bool IsBusy => IsTargeting || activeImpactCount > 0;

        [Header("Hammer Booster")]
        [Tooltip("Optional. Assign a Button to wire its click automatically.")]
        public Button boosterButton;

        [Tooltip("Canvas group used to control the Hammer Booster button visibility and input.")]
        [SerializeField] private CanvasGroup buttonCanvasGroup;

        [Tooltip("Scene-authored selection glow shown while Hammer is introduced or targeting.")]
        [SerializeField] private GameObject selectionGlow;

        [Tooltip("Optional authored hammer visual prefab. Add BoosterVisualView to its root to enable pooled presentation.")]
        [SerializeField] private GameObject hammerVisualPrefab;
        [SerializeField] private TweenConfig tweenConfig;
        internal TweenConfig TweenConfig => tweenConfig;
        [SerializeField, Tooltip("Gameplay camera used for hammer presentation. Defaults to the camera supplied by Runtime Piece Factory Bootstrap.")]
        private Camera gameplayCamera;

        [SerializeField] private float popScaleMultiplier = 1.7f;
        // Renamed from hammerSortingOrder (scene value 100) so the new default
        // applies: the hammer must render above Boxes (200) and their counters.
        [Tooltip("Sorting order for hammer renderers. Keep above board pieces, Boxes, and Box counters.")]
        [SerializeField] private int hammerVisualSortingOrder = 30000;
        [Tooltip("World-space height of the hammer pivot above the selected block during the swing.")]
        [SerializeField] private float hammerHoverHeightOffset = .85f;
        [SerializeField, Tooltip("Fallback count when no BoosterButton is present.")]
        private int initialCount = 3;

        // Testing override: the hammer can be used repeatedly without waiting
        // for a new level.
        public bool HasBeenUsedThisLevel => false;

        private static HammerBooster activeBooster;
        private BlockShardVfx shardVfx;
        private static int suppressGameplayThroughFrame = -1;
        private static int activeImpactCount;
        private static float cooldownUntilUnscaledTime;
        private PrototypeBoard boundBoard;
        private BoosterButton boosterButtonRef;
        private bool impactInProgress;
        private bool impactSucceeded;
        // Fixed at target selection so an ice hit stays an ice hit even if
        // the piece thaws from another source during the swing.
        private bool impactTargetsWholePiece;
        // Non-null while the pending swing targets a closed Box instead of a piece.
        private string impactBoxAreaId;
        // >= 0 while the pending swing targets a frozen shredder section.
        private int impactFrozenShredderSection = -1;
        private int remainingCount;
        private int lastActivationFrame = -1;
        private BoosterVisualView hammerVisualPrefabView;
        private GameObjectPool<BoosterVisualView> hammerVisualPool;
        private readonly List<int> hammerJointIds = new List<int>();

        public void SetSelectionGlowVisible(bool visible)
        {
            if (selectionGlow != null && selectionGlow.activeSelf != visible)
                selectionGlow.SetActive(visible);

            if (boosterButtonRef != null)
                boosterButtonRef.SetSelectionGlowVisible(visible);
        }

        private void Awake()
        {
            if (boosterButton == null)
                boosterButton = GetComponent<Button>();

            if (buttonCanvasGroup == null)
            {
                if (boosterButton != null)
                    buttonCanvasGroup = boosterButton.GetComponent<CanvasGroup>();
                if (buttonCanvasGroup == null)
                    buttonCanvasGroup = GetComponent<CanvasGroup>();
            }

            boosterButtonRef = GetComponent<BoosterButton>();
            if (selectionGlow == null)
            {
                if (boosterButtonRef != null && boosterButtonRef.SelectionGlow != null)
                    selectionGlow = boosterButtonRef.SelectionGlow;
                else
                {
                    Transform glowChild = transform.Find("HammerSelectionGlow")
                        ?? transform.Find("selectionGlow")
                        ?? transform.Find("SelectionGlow");
                    if (glowChild != null)
                        selectionGlow = glowChild.gameObject;
                }
            }
            SetSelectionGlowVisible(false);

            remainingCount = initialCount;
            InitializeHammerVisualPool();
            if (tweenConfig != null)
                shardVfx = BlockShardVfx.ForHammer(tweenConfig.BoosterVfxConfig, null);
        }

        private void Start()
        {
            if (gameplayCamera == null)
                gameplayCamera = PrototypeBootstrap.SceneCamera;

            if (gameplayCamera == null)
                Debug.LogError("[HammerBooster] No gameplay camera is configured on Runtime Piece Factory Bootstrap.", this);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetActiveBooster()
        {
            activeBooster = null;
            suppressGameplayThroughFrame = -1;
            activeImpactCount = 0;
            cooldownUntilUnscaledTime = 0f;
        }

        private void OnEnable()
        {
            if (boosterButton != null)
                boosterButton.onClick.AddListener(ActivateHammerBooster);

            BoosterInventoryRuntime.Current.CountChanged += HandleInventoryCountChanged;

            SynchronizeLevel();
            RefreshButtonState();
        }

        private void Update()
        {
            if (PrototypeBoard.Active != null && PrototypeBoard.Active != boundBoard)
                SynchronizeLevel();

            if (activeBooster == this)
                ProcessTargetInput();

            IBoosterFirstUseTutorialGate tutorialGate = BoosterFirstUseTutorialRuntime.Gate;
            bool isFirstUse = tutorialGate != null &&
                (tutorialGate.IsBoosterHighlighted(BoosterRewardType.Hammer) ||
                 tutorialGate.IsFirstUseActive(BoosterRewardType.Hammer));

            if (isFirstUse)
            {
                SetSelectionGlowVisible(true);
            }
            else if (activeBooster != this)
            {
                SetSelectionGlowVisible(false);
            }

            RefreshButtonState();
        }

        private void OnDisable()
        {
            if (boosterButton != null)
                boosterButton.onClick.RemoveListener(ActivateHammerBooster);

            BoosterInventoryRuntime.Current.CountChanged -= HandleInventoryCountChanged;

            if (boundBoard != null)
                boundBoard.GameStateChanged -= HandleGameStateChanged;

            SetSelectionGlowVisible(false);
            CancelHammerSelection();
            SetImpactInProgress(false);
        }

        private void OnDestroy()
        {
            SetImpactInProgress(false);
        }

        private void SetImpactInProgress(bool active)
        {
            if (impactInProgress == active)
                return;

            impactInProgress = active;
            activeImpactCount = Mathf.Max(0, activeImpactCount + (active ? 1 : -1));
            if (!active && activeImpactCount == 0 && gameObject.activeInHierarchy)
                cooldownUntilUnscaledTime = Time.unscaledTime + PostExecutionCooldownSeconds;
        }

        private void HandleInventoryCountChanged(BoosterRewardType changedType, int count)
        {
            if (changedType != BoosterRewardType.Hammer)
                return;

            RefreshButtonState();
        }

        /// <summary>
        /// Public Button OnClick entry point. The next valid puzzle-cell tap is
        /// removed. Tapping anywhere else cancels targeting without consuming
        /// a booster use.
        /// </summary>
        public void ActivateHammerBooster()
        {
            // Legacy direct Button and BoosterButton dispatches can occur in
            // the same frame. Treat them as one press; a later press cancels.
            if (lastActivationFrame == Time.frameCount)
                return;

            lastActivationFrame = Time.frameCount;

            if (activeBooster == this)
            {
                if (!IsFirstUseLessonAwaitingTarget())
                    CancelHammerSelection();
                return;
            }

            if (IsExecuting || RocketBooster.IsExecuting || IsInCooldown || RocketBooster.IsInCooldown)
                return;

            // BoosterButton opens the purchase instead.
            if (boosterButtonRef != null && boosterButtonRef.IsForSale)
                return;

            SynchronizeLevel();
            IBoosterFirstUseTutorialGate tutorialGate = BoosterFirstUseTutorialRuntime.Gate;
            if (tutorialGate != null && !tutorialGate.AllowsBoosterActivation(BoosterRewardType.Hammer))
                return;
            // A player may change their mind after arming the rocket. Selection
            // belongs to one tool at a time, so cancel the other tool first.
            RocketBooster.CancelActiveSelection();

            if (GetRemainingUseCount() <= 0 ||
                boundBoard == null || !boundBoard.IsLevelRunning ||
                boundBoard.IsEntranceInputLocked || LevelTimerUI.IsGameOver)
            {
                Debug.LogWarning(
                    $"[HammerBooster] Activation rejected. board={(boundBoard != null)}, running={(boundBoard != null && boundBoard.IsLevelRunning)}, gameOver={LevelTimerUI.IsGameOver}, targeting={IsTargeting}.",
                    this);
                RefreshButtonState();
                return;
            }

            activeBooster = this;
            SetSelectionGlowVisible(true);
            BoosterTargetingPresentation.Show(BoosterTargetingPresentation.Mode.Hammer);
            tutorialGate?.NotifyBoosterActivated(BoosterRewardType.Hammer);
            RefreshButtonState();
        }

        /// <summary>Cancels targeting without consuming the booster.</summary>
        public void CancelHammerSelection()
        {
            bool ownedSelection = activeBooster == this;
            if (ownedSelection)
                activeBooster = null;

            if (ownedSelection)
                BoosterTargetingPresentation.Hide();

            IBoosterFirstUseTutorialGate gate = BoosterFirstUseTutorialRuntime.Gate;
            bool isFirstUseActive = gate != null && gate.IsFirstUseActive(BoosterRewardType.Hammer);
            if (!isFirstUseActive)
                SetSelectionGlowVisible(false);

            RefreshButtonState();
        }

        /// <summary>Cancels whichever hammer instance currently owns targeting.</summary>
        /// <summary>
        /// The forced first-use lesson owns the armed state until the exact
        /// target is hit: player taps elsewhere must not drop the target focus.
        /// </summary>
        private static bool IsFirstUseLessonAwaitingTarget()
        {
            IBoosterFirstUseTutorialGate gate = BoosterFirstUseTutorialRuntime.Gate;
            return gate != null &&
                   gate.IsFirstUseActive(BoosterRewardType.Hammer) &&
                   !gate.IsResolvingEffect(BoosterRewardType.Hammer);
        }

        public static void CancelActiveSelection()
        {
            if (activeBooster != null)
                activeBooster.CancelHammerSelection();
        }

        /// <summary>
        /// Routes a pointer position from the UI targeting surface to the
        /// armed hammer. Returns false when no hammer is armed.
        /// </summary>
        public static bool TryHandleTargetingPointer(Vector2 screenPosition)
        {
            if (activeBooster == null)
                return false;

            activeBooster.ProcessTargetPosition(screenPosition);
            return true;
        }

        private bool IsPointerOverBoosterButton(Vector2 screenPosition)
        {
            if (boosterButton != null && IsPointerOverRect(boosterButton.transform as RectTransform, screenPosition))
                return true;

            if (boosterButtonRef != null && IsPointerOverRect(boosterButtonRef.transform as RectTransform, screenPosition))
                return true;

            IReadOnlyList<BoosterButton> registered = BoosterFirstUseTutorialRuntime.RegisteredButtons;
            if (registered != null)
            {
                for (int i = 0; i < registered.Count; i++)
                {
                    BoosterButton btn = registered[i];
                    if (btn != null && IsPointerOverRect(btn.transform as RectTransform, screenPosition))
                        return true;
                }
            }

            return false;
        }

        private static bool IsPointerOverRect(RectTransform rectTransform, Vector2 screenPosition)
        {
            if (rectTransform == null)
                return false;

            Canvas canvas = rectTransform.GetComponentInParent<Canvas>();
            Camera uiCamera = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? canvas.worldCamera
                : null;

            if (uiCamera == null && canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                uiCamera = PrototypeBootstrap.SceneCamera;

            return RectTransformUtility.RectangleContainsScreenPoint(rectTransform, screenPosition, uiCamera);
        }

        private void ProcessTargetInput()
        {
            if (GetRemainingUseCount() <= 0 ||
                boundBoard == null || !boundBoard.IsLevelRunning ||
                boundBoard.IsEntranceInputLocked || LevelTimerUI.IsGameOver)
            {
                CancelHammerSelection();
                return;
            }

            Vector2 screenPosition = default;
            bool receivedPointerDown = false;
            if (Input.touchCount > 0)
            {
                for (int i = 0; i < Input.touchCount; i++)
                {
                    Touch touch = Input.GetTouch(i);
                    if (touch.phase == TouchPhase.Began)
                    {
                        screenPosition = touch.position;
                        receivedPointerDown = true;
                        break;
                    }
                }
            }

            // The Device Simulator can retain a non-Began legacy touch while
            // still reporting a new mouse press. Do not let that stale touch
            // swallow cancellation or targeting input.
            if (!receivedPointerDown && Input.GetMouseButtonDown(0))
            {
                screenPosition = Input.mousePosition;
                receivedPointerDown = true;
            }

            if (!receivedPointerDown)
                return;

            // When tapping the booster button itself, let the UI Button Click event
            // toggle targeting off instead of canceling in Update.
            if (IsPointerOverBoosterButton(screenPosition))
                return;

            ProcessTargetPosition(screenPosition);
        }

        private void ProcessTargetPosition(Vector2 screenPosition)
        {
            if (activeBooster != this)
                return;

            if (!PuzzleDragController.TryScreenToBoardWorld(screenPosition, out Vector2 worldPosition))
            {
                if (!IsFirstUseLessonAwaitingTarget())
                    CancelHammerSelection();
                return;
            }

            IBoosterFirstUseTutorialGate tutorialGate = BoosterFirstUseTutorialRuntime.Gate;
            if (BoardTargetResolver.TryResolve(boundBoard, worldPosition, out BoardTargetResolver.Target target) &&
                (tutorialGate == null || tutorialGate.AllowsTarget(BoosterRewardType.Hammer, target)))
            {
                Vector2 impactPosition = target.WorldPosition;
                if (target.Piece != null && target.Piece.TryGetTargetableCellAt(target.WorldPosition, out PuzzlePiece.TargetableCell targetableCell))
                    impactPosition = targetableCell.Center;

                Vector2 visualImpactPosition = impactPosition;
                if (target.Piece != null &&
                    (target.Piece.TryGetBombVisualImpactPoint(out Vector2 iconImpactPoint) ||
                     target.Piece.TryGetLockVisualImpactPoint(out iconImpactPoint) ||
                     target.Piece.TryGetRopeVisualImpactPoint(out iconImpactPoint)))
                    visualImpactPosition = iconImpactPoint;
                if (TryStartHammerImpact(target.Piece, impactPosition, visualImpactPosition))
                {
                    CommitTargetSelection(tutorialGate);
                    return;
                }
            }
            else if ((tutorialGate == null || !tutorialGate.IsFirstUseActive(BoosterRewardType.Hammer)) &&
                     BoardTargetResolver.TryResolveBox(boundBoard, worldPosition, out BoardTargetResolver.BoxTarget boxTarget) &&
                     TryStartHammerBoxImpact(boxTarget))
            {
                CommitTargetSelection(tutorialGate);
                return;
            }
            else if ((tutorialGate == null || !tutorialGate.IsFirstUseActive(BoosterRewardType.Hammer)) &&
                     BoardTargetResolver.TryResolveFrozenShredder(
                         boundBoard,
                         worldPosition,
                         out BoardTargetResolver.FrozenShredderTarget frozenShredderTarget) &&
                     TryStartHammerFrozenShredderImpact(frozenShredderTarget))
            {
                CommitTargetSelection(tutorialGate);
                return;
            }

            // A target attempt always resolves the armed state. This lets the
            // player back out by tapping off the board or an empty board cell,
            // while retaining the booster use for a later attempt.
            if (!IsFirstUseLessonAwaitingTarget())
                CancelHammerSelection();
        }

        private void CommitTargetSelection(IBoosterFirstUseTutorialGate tutorialGate)
        {
            boundBoard.StartTimer();
            activeBooster = null;
            tutorialGate?.NotifyTargetCommitted(BoosterRewardType.Hammer);
            BoosterTargetingPresentation.Hide();
            // Update order between UI/booster/drag components is not fixed.
            // Suppress the rest of this frame so the target tap cannot also
            // begin dragging the newly modified piece.
            suppressGameplayThroughFrame = Time.frameCount;
            RefreshButtonState();
        }

        private bool TryStartHammerBoxImpact(BoardTargetResolver.BoxTarget target)
        {
            if (impactInProgress || string.IsNullOrEmpty(target.AreaId))
                return false;

            impactTargetsWholePiece = false;
            impactBoxAreaId = target.AreaId;
            impactFrozenShredderSection = -1;
            SetImpactInProgress(true);
            impactSucceeded = false;
            PlayHammerSwing(null, target.WorldCenter, target.WorldCenter);
            return true;
        }

        private bool TryStartHammerFrozenShredderImpact(BoardTargetResolver.FrozenShredderTarget target)
        {
            if (impactInProgress || target.SectionIndex < 0)
                return false;

            impactTargetsWholePiece = false;
            impactBoxAreaId = null;
            impactFrozenShredderSection = target.SectionIndex;
            SetImpactInProgress(true);
            impactSucceeded = false;
            PlayHammerSwing(null, target.WorldCenter, target.WorldCenter);
            return true;
        }

        private bool TryStartHammerImpact(
            PuzzlePiece piece,
            Vector2 gameplayImpactPosition,
            Vector2 visualImpactPosition)
        {
            // Validate before consuming the booster. The actual removal happens
            // at the animation impact frame, not at target selection.
            // Keep this validation here as the authoritative gameplay guard;
            // targeting presentation is only a visual affordance and must not
            // decide the outcome.
            if (piece == null || impactInProgress)
                return false;

            // A falling piece has already committed its destination in the
            // board model while its visible cells are still travelling. The
            // hammer is intentionally aimed at the visible cell, so stop the
            // presentation owner before scheduling the strike. Frozen and
            // locked pieces never fall and keep their cells; the hit only
            // chips their ice or breaks their lock.
            impactTargetsWholePiece = piece.IsMovementLocked;
            impactBoxAreaId = null;
            impactFrozenShredderSection = -1;
            if (!impactTargetsWholePiece)
                PuzzleDragController.CancelGridFallForTargetedAction(piece);
            SetImpactInProgress(true);
            impactSucceeded = false;
            PlayHammerSwing(piece, gameplayImpactPosition, visualImpactPosition);
            return true;
        }

        private void PlayHammerSwing(
            PuzzlePiece piece,
            Vector2 gameplayImpactPosition,
            Vector2 visualImpactPosition)
        {
            if (tweenConfig == null)
            {
                Debug.LogError("[HammerBooster] TweenConfig is required for hammer presentation.", this);
                SetImpactInProgress(false);
                return;
            }

            if (!TryRentHammerVisual(out BoosterVisualView hammerView))
            {
                ApplyHammerImpact(piece, gameplayImpactPosition);
                SetImpactInProgress(false);
                if (TopologyEditingEnabled)
                    ConsumeHammerUse();
                return;
            }

            GameObject hammer = hammerView.gameObject;
            Transform hammerTransform = hammer.transform;
            Vector3 defaultScale = hammerTransform.localScale;
            Vector3 impactScale = defaultScale * popScaleMultiplier;
            Camera camera = gameplayCamera;
            Vector3 impact = visualImpactPosition;
            bool targetIsLeft = impact.x < 0f;
            float facingYAngle = targetIsLeft ? 0f : -180f;
            float windUpAngle = targetIsLeft ? 18f : -18f;
            const float impactAngle = 0f;
            Quaternion impactRotation = Quaternion.Euler(0f, facingYAngle, impactAngle);
            Vector3 buttonAnchor = GetHammerButtonWorldPosition(camera, impact.z);
            Vector3 screenCentre = GetViewportWorldPoint(camera, .5f, .48f, impact.z);
            Vector3 hoverPoint = GetImpactAlignedRootPosition(
                hammerView,
                impact,
                impactScale,
                impactRotation);
            Vector3 exitPoint = buttonAnchor;
            Vector3 exitControl = hoverPoint + Vector3.up * .92f + (exitPoint - hoverPoint).normalized * .42f;

            hammerTransform.position = buttonAnchor;
            hammerTransform.localScale = Vector3.zero;
            hammerTransform.rotation = Quaternion.Euler(0f, facingYAngle, 0f);
            SetHammerSortingOrder(hammer);

            SoundFeedbackRuntime.HammerEntrance();
            Sequence swing = DOTween.Sequence()
                .SetLink(hammer, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
            // Phase 1: royal-style pop from the bottom of the play area.
            swing.Append(hammerTransform.DOMove(screenCentre, tweenConfig.HammerEntranceDuration)
                .SetEase(tweenConfig.HammerEntranceMoveEase));
            swing.Join(hammerTransform.DOScale(impactScale, tweenConfig.HammerEntranceDuration)
                .SetEase(tweenConfig.HammerEntranceScaleEase));
            // Phase 2: arrive above the block, settle, then swing only around
            // the local pivot so the head traces a clean rotational arc.
            swing.Append(hammerTransform.DOMove(hoverPoint, tweenConfig.HammerApproachDuration)
                .SetEase(tweenConfig.HammerApproachEase));
            swing.Join(hammerTransform.DORotate(new Vector3(0f, facingYAngle, windUpAngle), tweenConfig.HammerApproachDuration)
                .SetEase(tweenConfig.HammerApproachEase));
            swing.AppendInterval(tweenConfig.HammerWindUpDelay);
            swing.AppendCallback(SoundFeedbackRuntime.HammerSwing);
            swing.Append(hammerTransform.DORotate(new Vector3(0f, facingYAngle, impactAngle), tweenConfig.HammerStrikeDuration)
                .SetEase(tweenConfig.HammerStrikeEase));
            swing.AppendCallback(() => ApplyHammerImpact(piece, gameplayImpactPosition));
            // Phase 4: shrink along an exit arc once the hit has registered.
            swing.Append(DOVirtual.Float(0f, 1f, tweenConfig.HammerExitDuration, progress =>
                hammerTransform.position = QuadraticBezier(hoverPoint, exitControl, exitPoint, progress))
                .SetEase(tweenConfig.HammerExitEase));
            swing.Join(hammerTransform.DOScale(Vector3.zero, tweenConfig.HammerExitDuration)
                .SetEase(tweenConfig.HammerExitScaleEase));
            swing.Join(hammerTransform.DORotate(new Vector3(0f, facingYAngle, 0f), tweenConfig.HammerExitDuration)
                .SetEase(tweenConfig.HammerExitEase));
            swing.OnComplete(() =>
            {
                hammerVisualPool.Return(hammerView);
                SetImpactInProgress(false);
                if (TopologyEditingEnabled)
                    ConsumeHammerUse();
            });
            swing.OnKill(() => SetImpactInProgress(false));
        }

        private Vector3 GetImpactAlignedRootPosition(
            BoosterVisualView hammerView,
            Vector3 impact,
            Vector3 impactScale,
            Quaternion impactRotation)
        {
            if (hammerView == null || !hammerView.HasImpactPoint)
            {
                Debug.LogWarning(
                    "[HammerBooster] Hammer visual has no HammerHeadImpactPoint; using the legacy root alignment.",
                    this);
                return impact + Vector3.up * hammerHoverHeightOffset;
            }

            Vector3 impactPointOffset = impactRotation * Vector3.Scale(
                hammerView.ImpactPointLocalPosition,
                impactScale);
            return impact - impactPointOffset;
        }

        private int GetRemainingUseCount()
        {
            return boosterButtonRef != null
                ? boosterButtonRef.RemainingCount
                : BoosterInventoryRuntime.Current.GetCount(BoosterRewardType.Hammer);
        }

        private void ConsumeHammerUse()
        {
            if (!impactSucceeded)
            {
                Debug.LogWarning("[HammerBooster] Hammer impact had no effect; restoring targeting state.", this);
                IBoosterFirstUseTutorialGate gate = BoosterFirstUseTutorialRuntime.Gate;
                if (gate != null && gate.BlocksBoardDrag)
                {
                    activeBooster = this;
                    BoosterTargetingPresentation.Show(BoosterTargetingPresentation.Mode.Hammer);
                    gate.NotifyBoosterActivated(BoosterRewardType.Hammer);
                }
                else
                {
                    CancelHammerSelection();
                }
                RefreshButtonState();
                return;
            }

            bool consumed;
            if (boosterButtonRef != null)
            {
                consumed = boosterButtonRef.TryConsumeUse();
            }
            else
            {
                consumed = BoosterInventoryRuntime.Current.TryConsume(BoosterRewardType.Hammer);
            }

            if (consumed)
            {
                SetSelectionGlowVisible(false);
                BoosterFirstUseTutorialRuntime.Gate?.NotifyEffectApplied(BoosterRewardType.Hammer);
            }
        }

        private void ApplyHammerImpact(PuzzlePiece piece, Vector2 impactPosition)
        {
            int sourcePieceId = piece != null ? piece.SourcePieceId : -1;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            GridCoordinate targetCell = level != null
                ? GravityLevelGridCoordinates.WorldToFineCell(level, impactPosition)
                : default;
            PrototypeBoard board = PrototypeBoard.Active;
            hammerJointIds.Clear();
            if (impactFrozenShredderSection >= 0)
            {
                ApplyHammerFrozenShredderHit(impactFrozenShredderSection, board);
                impactFrozenShredderSection = -1;
            }
            else if (impactBoxAreaId != null)
            {
                ApplyHammerBoxHit(impactBoxAreaId, board);
                impactBoxAreaId = null;
            }
            else if (impactTargetsWholePiece)
            {
                if (piece != null)
                    ApplyHammerWholePieceHit(piece, board);
            }
            else
            {
                if (piece != null && level != null)
                    board?.CollectJointIdsAtPieceCell(sourcePieceId, targetCell, hammerJointIds);
                ApplyHammerCellRemoval(piece, impactPosition, board);
            }

            CameraShake.Play(
                gameplayCamera,
                tweenConfig.HammerCameraShakeDuration,
                new Vector3(tweenConfig.HammerCameraShakeStrength, tweenConfig.HammerCameraShakeStrength, 0f),
                tweenConfig.HammerCameraShakeVibrato,
                tweenConfig.HammerCameraShakeRandomness);
        }

        private void ApplyHammerCellRemoval(PuzzlePiece piece, Vector2 impactPosition, PrototypeBoard board)
        {
            bool wasArmedBomb = piece != null && piece.IsBomb && !piece.IsBombDefused;
            if (!TopologyEditingEnabled ||
                piece == null || !piece.TryRemoveCellWithHammer(impactPosition, out PuzzlePiece.RemovedCell cell))
                return;

            bool defusedBomb = wasArmedBomb && piece.IsBombDefused;
            impactSucceeded = true;
            if (defusedBomb)
                SoundFeedbackRuntime.HammerBombDefuse();
            else
                SoundFeedbackRuntime.HammerBreak();
            HapticFeedbackRuntime.HammerImpact(defusedBomb);
            shardVfx?.Emit(cell.worldPosition, cell.size, cell.color);
            if (cell.progressUnits <= 0f)
                return;

            if (board?.BreakJointsById(hammerJointIds) > 0)
            {
                SoundFeedbackRuntime.SpringBroken();
                PuzzleDragController.WakeUpGravity();
            }
            Color color = new Color(cell.color.r, cell.color.g, cell.color.b, 1f);
            LevelProgressManager manager = LevelProgressManager.Instance;
            if (manager != null)
                manager.SpawnFlyingVoxelBurst(
                    cell.worldPosition,
                    color,
                    cell.progressUnits,
                    cell.renderedVoxelCount);
        }

        /// <summary>
        /// A hit on ice lowers the piece's counter by one instead of removing a
        /// cell; ice always breaks first. A hit on a locked piece breaks its
        /// lock and consumes its Key. A hit on a Rope cuts every remaining rope
        /// and consumes their Scissors. Each release returns the piece to gravity.
        /// </summary>
        private void ApplyHammerWholePieceHit(PuzzlePiece piece, PrototypeBoard board)
        {
            bool hitIce = piece.IsFrozen;
            bool hitLock = !hitIce && piece.IsKeyLocked;
            bool hitRope = !hitIce && !hitLock && piece.IsRopeLocked;
            bool hit;
            if (hitIce)
                hit = piece.TryChipIceWithHammer(board != null ? board.DestroyedPieceCount : 0);
            else if (hitLock)
                hit = board != null && board.TryBreakLockWithHammer(piece);
            else
                hit = hitRope && board != null && board.TryBreakRopeWithHammer(piece);
            if (!hit)
                return;

            impactSucceeded = true;
            if (hitLock)
                SoundFeedbackRuntime.HammerLockBreak();
            else if (hitRope)
                SoundFeedbackRuntime.HammerRopeBreak();
            else if (!hitIce)
                SoundFeedbackRuntime.HammerBreak();
            HapticFeedbackRuntime.HammerImpact(false);
            if (!piece.IsMovementLocked)
                PuzzleDragController.WakeUpGravity();
        }

        /// <summary>A hit on a closed Box lowers its remaining counter by one.</summary>
        private void ApplyHammerBoxHit(string areaId, PrototypeBoard board)
        {
            if (board == null || !board.TryApplyHammerHitToBox(areaId))
                return;

            impactSucceeded = true;
            SoundFeedbackRuntime.HammerBreak();
            HapticFeedbackRuntime.HammerImpact(false);
        }

        /// <summary>A hit on a frozen shredder section lowers its counter by one.</summary>
        private void ApplyHammerFrozenShredderHit(int sectionIndex, PrototypeBoard board)
        {
            if (board == null || !board.TryApplyHammerHitToFrozenShredder(sectionIndex))
                return;

            impactSucceeded = true;
            SoundFeedbackRuntime.HammerBreak();
            HapticFeedbackRuntime.HammerImpact(false);
        }

        private static Vector3 GetViewportWorldPoint(Camera camera, float x, float y, float z)
        {
            if (camera == null)
                return new Vector3(0f, 0f, z);

            float depth = Mathf.Abs(camera.transform.position.z - z);
            Vector3 point = camera.ViewportToWorldPoint(new Vector3(x, y, depth));
            point.z = z;
            return point;
        }

        private Vector3 GetHammerButtonWorldPosition(Camera gameCamera, float z)
        {
            if (boosterButton == null || gameCamera == null)
                return GetViewportWorldPoint(gameCamera, .5f, .05f, z);

            RectTransform buttonRect = boosterButton.GetComponent<RectTransform>();
            Canvas canvas = boosterButton.GetComponentInParent<Canvas>();
            Camera canvasCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;
            Vector2 screenPosition = RectTransformUtility.WorldToScreenPoint(canvasCamera, buttonRect.position);
            float depth = Mathf.Abs(gameCamera.transform.position.z - z);
            Vector3 worldPosition = gameCamera.ScreenToWorldPoint(
                new Vector3(screenPosition.x, screenPosition.y, depth));
            worldPosition.z = z;
            return worldPosition;
        }

        private static Vector3 QuadraticBezier(Vector3 start, Vector3 control, Vector3 end, float progress)
        {
            float inverse = 1f - progress;
            return inverse * inverse * start + 2f * inverse * progress * control + progress * progress * end;
        }

        private void InitializeHammerVisualPool()
        {
            if (hammerVisualPrefab == null)
                return;

            hammerVisualPrefabView = hammerVisualPrefab.GetComponent<BoosterVisualView>();
            if (hammerVisualPrefabView == null)
            {
                Debug.LogWarning("[HammerBooster] Hammer visual prefab has no BoosterVisualView; hammer will run without a presentation visual.", this);
                return;
            }

            // The hammer is a world-space sprite. Keeping it under the UI
            // button/Canvas transform can place or scale it outside the board.
            hammerVisualPool = new GameObjectPool<BoosterVisualView>(hammerVisualPrefabView, null, 1);
            hammerVisualPool.Prewarm();
        }

        private void SetHammerSortingOrder(GameObject hammer)
        {
            SpriteRenderer[] renderers = hammer.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
                renderers[i].sortingOrder = hammerVisualSortingOrder + i;
        }

        private bool TryRentHammerVisual(out BoosterVisualView hammerView)
        {
            hammerView = null;
            return hammerVisualPool != null && hammerVisualPool.TryRent(out hammerView);
        }

        private void SynchronizeLevel()
        {
            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (activeBoard == null || activeBoard == boundBoard)
                return;

            if (boundBoard != null)
                boundBoard.GameStateChanged -= HandleGameStateChanged;

            CancelHammerSelection();
            boundBoard = activeBoard;
            boundBoard.GameStateChanged += HandleGameStateChanged;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            int levelUseCount = level != null ? level.hammerBoosterCount : initialCount;
            if (boosterButtonRef != null)
            {
                boosterButtonRef.ConfigureLevelUseCount(levelUseCount);
            }
            else
            {
                remainingCount = levelUseCount;
            }
            RefreshButtonState();
        }

        private void HandleGameStateChanged(GameState previousState, GameState nextState)
        {
            if (nextState == GameState.LevelComplete || nextState == GameState.Result)
                CancelHammerSelection();

            RefreshButtonState();
        }

        private void RefreshButtonState()
        {
            if (boosterButton == null)
                return;

            if (BoosterTargetingPresentation.IsBoosterButtonSuppressed(buttonCanvasGroup))
                return;

            bool hasUses = GetRemainingUseCount() > 0;
            // A used up booster stays bright while it can be bought.
            bool isUsable = hasUses || (boosterButtonRef != null && boosterButtonRef.IsForSale);
            bool isIntroduced = boosterButtonRef != null
                ? boosterButtonRef.IsIntroduced
                : (GravityLevelRuntime.CurrentLevelNumber >= BoosterButton.GetIntroductionLevel(BoosterRewardType.Hammer) &&
                   (BoosterInventoryRuntime.Current.IsUnlocked(BoosterRewardType.Hammer) || hasUses));

            if (!isIntroduced)
            {
                if (buttonCanvasGroup != null)
                {
                    buttonCanvasGroup.alpha = 1f;
                    buttonCanvasGroup.interactable = false;
                    buttonCanvasGroup.blocksRaycasts = false;
                }

                boosterButton.interactable = false;
                return;
            }

            if (buttonCanvasGroup != null)
            {
                buttonCanvasGroup.alpha = isUsable ? 1f : 0.55f;
                buttonCanvasGroup.interactable = isUsable;
                buttonCanvasGroup.blocksRaycasts = isUsable;
            }

            // Keep the selected button usable so a second press can cancel
            // targeting without consuming a use.
            boosterButton.interactable =
                isUsable &&
                boundBoard != null &&
                boundBoard.IsLevelRunning &&
                !LevelTimerUI.IsGameOver;
        }
    }
}
