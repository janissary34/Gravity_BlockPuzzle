using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using GravityPuzzle.Config;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Input;
using GravityPuzzle.Gameplay.Reveal;
using GravityPuzzle.Gameplay.Tutorial;
using GravityPuzzle.Infrastructure.Pooling;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle.Presentation.VFX;
using GravityPuzzle.Presentation.Views;

namespace GravityPuzzle
{
    /// <summary>
    /// Rocket Booster component.
    /// Works seamlessly with BoosterButton component or standalone.
    /// Manages piece selection and launching a rocket to destroy the piece.
    /// </summary>
    public sealed class RocketBooster : MonoBehaviour
    {
        private const float PostExecutionCooldownSeconds = 0.25f;

        public static bool IsTargeting =>
            activeBooster != null || Time.frameCount <= suppressGameplayThroughFrame;
        public static bool IsExecuting => activeLaunchCount > 0;
        public static bool IsInCooldown => Time.unscaledTime < cooldownUntilUnscaledTime;
        public static bool IsBusy => IsTargeting || activeLaunchCount > 0;

        [Header("UI References (Assign in Inspector)")]
        [Tooltip("Optional BoosterButton component reference. Auto-found if null.")]
        [SerializeField] private BoosterButton boosterButtonRef;

        [Tooltip("The UI Button that activates this Rocket Booster.")]
        [SerializeField] private Button boosterButton;

        [Tooltip("Canvas group used to control the Rocket Booster button visibility and input.")]
        [SerializeField] private CanvasGroup buttonCanvasGroup;

        [Tooltip("Scene-authored selection glow shown while Rocket is introduced or targeting.")]
        [SerializeField] private GameObject selectionGlow;

        [Tooltip("Text component displaying remaining booster count (TextMeshPro).")]
        [SerializeField] private TextMeshProUGUI countTmpText;

        [Tooltip("Alternative Text component displaying remaining booster count (Legacy UI Text).")]
        [SerializeField] private Text countUiText;

        [Header("Booster Count Settings")]
        [SerializeField, Tooltip("Starting count for rocket booster.")]
        private int initialCount = 3;

        [Header("Rocket Visual & Launch Settings")]
        [Tooltip("Optional authored rocket visual prefab. Add BoosterVisualView to its root to enable pooled presentation.")]
        [SerializeField] private GameObject rocketVisualPrefab;
        [SerializeField] private TweenConfig tweenConfig;
        internal TweenConfig TweenConfig => tweenConfig;
        [SerializeField, Tooltip("Gameplay camera used for rocket presentation. Defaults to the camera supplied by Runtime Piece Factory Bootstrap.")]
        private Camera gameplayCamera;

        [SerializeField, Tooltip("Rocket scale multiplier.")]
        private Vector3 rocketScale = Vector3.one;

        [SerializeField, Tooltip("Sorting order for rocket renderers.")]
        private int rocketSortingOrder = 30000;

        private static RocketBooster activeBooster;
        private static int suppressGameplayThroughFrame = -1;
        private static int activeLaunchCount;
        private static float cooldownUntilUnscaledTime;
        private PrototypeBoard boundBoard;
        private bool launchInProgress;
        private RocketSmokeVfx smokeVfx;
        private BlockShardVfx shardVfx;
        private readonly RocketFlightPath tourPath = new RocketFlightPath();
        private readonly List<PuzzlePiece.TargetableCell> impactCells = new List<PuzzlePiece.TargetableCell>(32);
        private int remainingCount = 3;
        private int lastActivationFrame = -1;
        private BoosterVisualView rocketVisualPrefabView;
        private GameObjectPool<BoosterVisualView> rocketVisualPool;

        public int RemainingCount => boosterButtonRef != null
            ? boosterButtonRef.RemainingCount
            : BoosterInventoryRuntime.Current.GetCount(BoosterRewardType.Rocket);

        public void SetSelectionGlowVisible(bool visible)
        {
            if (selectionGlow != null && selectionGlow.activeSelf != visible)
                selectionGlow.SetActive(visible);

            if (boosterButtonRef != null)
                boosterButtonRef.SetSelectionGlowVisible(visible);
        }

        private void Awake()
        {
            remainingCount = initialCount;
            EnsureReferences();
            SetSelectionGlowVisible(false);
            InitializeRocketVisualPool();
            if (tweenConfig != null)
            {
                smokeVfx = new RocketSmokeVfx(tweenConfig.BoosterVfxConfig, null);
                shardVfx = BlockShardVfx.ForRocket(tweenConfig.BoosterVfxConfig, null);
            }
        }

        private void Start()
        {
            if (gameplayCamera == null)
                gameplayCamera = PrototypeBootstrap.SceneCamera;

            if (gameplayCamera == null)
                Debug.LogError("[RocketBooster] No gameplay camera is configured on Runtime Piece Factory Bootstrap.", this);
        }

        private void OnEnable()
        {
            EnsureReferences();
            if (boosterButtonRef != null)
            {
                boosterButtonRef.onBoosterClicked.RemoveListener(ActivateRocketBooster);
                boosterButtonRef.onBoosterClicked.AddListener(ActivateRocketBooster);
            }
            else if (boosterButton != null)
            {
                boosterButton.onClick.RemoveListener(ActivateRocketBooster);
                boosterButton.onClick.AddListener(ActivateRocketBooster);
            }

            BoosterInventoryRuntime.Current.CountChanged += HandleInventoryCountChanged;

            SynchronizeLevel();
            UpdateCountUI();
            RefreshButtonState();
        }

        private void Update()
        {
            if (PrototypeBoard.Active != null && PrototypeBoard.Active != boundBoard)
            {
                SynchronizeLevel();
            }

            if (activeBooster == this)
            {
                ProcessTargetInput();
            }

            IBoosterFirstUseTutorialGate tutorialGate = BoosterFirstUseTutorialRuntime.Gate;
            bool isFirstUse = tutorialGate != null &&
                (tutorialGate.IsBoosterHighlighted(BoosterRewardType.Rocket) ||
                 tutorialGate.IsFirstUseActive(BoosterRewardType.Rocket));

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
            if (boosterButtonRef != null)
            {
                boosterButtonRef.onBoosterClicked.RemoveListener(ActivateRocketBooster);
            }
            if (boosterButton != null)
            {
                boosterButton.onClick.RemoveListener(ActivateRocketBooster);
            }

            BoosterInventoryRuntime.Current.CountChanged -= HandleInventoryCountChanged;

            if (boundBoard != null)
                boundBoard.GameStateChanged -= HandleGameStateChanged;

            SetSelectionGlowVisible(false);
            CancelRocketSelection();
            SetLaunchInProgress(false);
        }

        private void OnDestroy()
        {
            SetLaunchInProgress(false);
        }

        private void SetLaunchInProgress(bool active)
        {
            if (launchInProgress == active)
                return;

            launchInProgress = active;
            activeLaunchCount = Mathf.Max(0, activeLaunchCount + (active ? 1 : -1));
            if (!active && activeLaunchCount == 0 && gameObject.activeInHierarchy)
                cooldownUntilUnscaledTime = Time.unscaledTime + PostExecutionCooldownSeconds;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            activeBooster = null;
            suppressGameplayThroughFrame = -1;
            activeLaunchCount = 0;
            cooldownUntilUnscaledTime = 0f;
        }

        private void HandleInventoryCountChanged(BoosterRewardType changedType, int count)
        {
            if (changedType != BoosterRewardType.Rocket)
                return;

            UpdateCountUI();
            RefreshButtonState();
        }

        public void ActivateRocketBooster()
        {
            // A BoosterButton and a legacy direct Button listener can both
            // dispatch one UI press. Collapse that compatibility duplicate so
            // only a later physical press toggles targeting off.
            if (lastActivationFrame == Time.frameCount)
                return;

            lastActivationFrame = Time.frameCount;

            if (activeBooster == this)
            {
                if (!IsFirstUseLessonAwaitingTarget())
                    CancelRocketSelection();
                return;
            }

            if (IsExecuting || HammerBooster.IsExecuting || IsInCooldown || HammerBooster.IsInCooldown)
                return;

            SynchronizeLevel();
            IBoosterFirstUseTutorialGate tutorialGate = BoosterFirstUseTutorialRuntime.Gate;
            if (tutorialGate != null && !tutorialGate.AllowsBoosterActivation(BoosterRewardType.Rocket))
                return;
            // Only one board-targeting tool may own the next board tap.
            HammerBooster.CancelActiveSelection();

            int currentUses = RemainingCount;
            if (currentUses <= 0 ||
                boundBoard == null ||
                !boundBoard.IsLevelRunning ||
                boundBoard.IsEntranceInputLocked ||
                LevelTimerUI.IsGameOver)
            {
                Debug.LogWarning($"[RocketBooster] Cannot activate: currentUses={currentUses}, IsGameOver={LevelTimerUI.IsGameOver}");
                RefreshButtonState();
                return;
            }

            activeBooster = this;
            SetSelectionGlowVisible(true);
            BoosterTargetingPresentation.Show(BoosterTargetingPresentation.Mode.Rocket);
            tutorialGate?.NotifyBoosterActivated(BoosterRewardType.Rocket);
            RefreshButtonState();
        }

        public void CancelRocketSelection()
        {
            bool ownedSelection = activeBooster == this;
            if (ownedSelection)
            {
                activeBooster = null;
            }

            if (ownedSelection)
                BoosterTargetingPresentation.Hide();

            IBoosterFirstUseTutorialGate gate = BoosterFirstUseTutorialRuntime.Gate;
            bool isFirstUseActive = gate != null && gate.IsFirstUseActive(BoosterRewardType.Rocket);
            if (!isFirstUseActive)
                SetSelectionGlowVisible(false);

            RefreshButtonState();
        }

        /// <summary>Cancels whichever rocket instance currently owns targeting.</summary>
        /// <summary>
        /// The forced first-use lesson owns the armed state until the exact
        /// target is hit: player taps elsewhere must not drop the target focus.
        /// </summary>
        private static bool IsFirstUseLessonAwaitingTarget()
        {
            IBoosterFirstUseTutorialGate gate = BoosterFirstUseTutorialRuntime.Gate;
            return gate != null &&
                   gate.IsFirstUseActive(BoosterRewardType.Rocket) &&
                   !gate.IsResolvingEffect(BoosterRewardType.Rocket);
        }

        public static void CancelActiveSelection()
        {
            if (activeBooster != null)
                activeBooster.CancelRocketSelection();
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
            int currentUses = RemainingCount;
            if (boundBoard == null ||
                !boundBoard.IsLevelRunning ||
                LevelTimerUI.IsGameOver ||
                currentUses <= 0)
            {
                CancelRocketSelection();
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

        /// <summary>
        /// Routes a pointer position from the UI targeting surface to the
        /// armed rocket. Returns false when no rocket is armed.
        /// </summary>
        public static bool TryHandleTargetingPointer(Vector2 screenPosition)
        {
            if (activeBooster == null)
                return false;

            activeBooster.ProcessTargetPosition(screenPosition);
            return true;
        }

        private void ProcessTargetPosition(Vector2 screenPosition)
        {
            if (activeBooster != this)
                return;

            if (!PuzzleDragController.TryScreenToBoardWorld(screenPosition, out Vector2 worldPosition))
            {
                // An invalid target click is an explicit cancellation; it does
                // not consume a rocket use.
                if (!IsFirstUseLessonAwaitingTarget())
                    CancelRocketSelection();
                return;
            }

            IBoosterFirstUseTutorialGate tutorialGate = BoosterFirstUseTutorialRuntime.Gate;
            if (BoardTargetResolver.TryResolve(boundBoard, worldPosition, out BoardTargetResolver.Target target))
            {
                if (!target.Piece.IsMovementLocked &&
                    (tutorialGate == null || tutorialGate.AllowsTarget(BoosterRewardType.Rocket, target)))
                {
                    if (TryStartRocketImpact(target.Piece))
                    {
                        CommitTargetSelection(tutorialGate);
                        return;
                    }

                    Debug.LogWarning(
                        $"[RocketBooster] Target was resolved but rejected before launch: '{target.Piece.name}'.",
                        target.Piece);
                }
            }
            else if ((tutorialGate == null || !tutorialGate.IsFirstUseActive(BoosterRewardType.Rocket)) &&
                     BoardTargetResolver.TryResolveBox(boundBoard, worldPosition, out BoardTargetResolver.BoxTarget boxTarget) &&
                     TryStartRocketBoxImpact(boxTarget))
            {
                CommitTargetSelection(tutorialGate);
                return;
            }

            // Empty-space taps and rejected targets cancel targeting without
            // consuming the booster, so the player can resume normal play.
            if (!IsFirstUseLessonAwaitingTarget())
                CancelRocketSelection();
        }

        private void CommitTargetSelection(IBoosterFirstUseTutorialGate tutorialGate)
        {
            boundBoard.StartTimer();
            activeBooster = null;
            tutorialGate?.NotifyTargetCommitted(BoosterRewardType.Rocket);
            BoosterTargetingPresentation.Hide();
            suppressGameplayThroughFrame = Time.frameCount;
            RefreshButtonState();
        }

        private bool TryStartRocketImpact(PuzzlePiece piece)
        {
            int currentUses = RemainingCount;
            // Ice, unopened Lock and uncut Rope pieces (IsMovementLocked) cannot be targeted by Rocket.
            if (piece == null || piece.IsShredderInteractionLocked || piece.IsMovementLocked ||
                launchInProgress || currentUses <= 0)
                return false;

            // Prevent an in-flight grid presentation tween from continuing to
            // move the piece after the rocket takes ownership of its transform.
            PuzzleDragController.CancelGridFallForTargetedAction(piece);

            // Validate the authoritative grid handoff before consuming the
            // target tap. This keeps one-cell pieces selectable even when a
            // previous presentation left their grid state unavailable.
            if (!piece.TryBeginRocketHandoff())
            {
                Debug.LogWarning(
                    $"[RocketBooster] Target '{piece.name}' could not reserve its grid cells for rocket handoff.",
                    piece);
                return false;
            }

            SetLaunchInProgress(true);
            bool shattersPiece = tweenConfig != null && tweenConfig.RocketPieceEffect == RocketPieceEffect.Impact;
            StartCoroutine(shattersPiece ? PlayRocketImpactSequence(piece) : PlayRocketLaunchSequence(piece));
            return true;
        }

        private bool TryStartRocketBoxImpact(BoardTargetResolver.BoxTarget target)
        {
            if (launchInProgress || RemainingCount <= 0 || string.IsNullOrEmpty(target.AreaId))
                return false;

            SetLaunchInProgress(true);
            StartCoroutine(PlayRocketBoxSequence(target.AreaId, target.WorldCenter));
            return true;
        }

        /// <summary>
        /// The rocket flies to the Box centre, grabs the Box like a piece and
        /// carries it off-screen. The Box unlocks at take-off (counter is left
        /// as is); its content stays where it was and resumes normal play.
        /// </summary>
        private IEnumerator PlayRocketBoxSequence(string areaId, Vector2 boxCenter)
        {
            if (tweenConfig == null)
            {
                Debug.LogError("[RocketBooster] TweenConfig is required for rocket presentation.", this);
                SetLaunchInProgress(false);
                yield break;
            }

            Camera camera = gameplayCamera;
            float camY = camera != null ? camera.transform.position.y : 0f;
            float camOrtho = camera != null ? camera.orthographicSize : 10f;
            float targetY = camY + camOrtho + 7f;
            Vector3 centerPos = new Vector3(boxCenter.x, boxCenter.y, -3f);

            if (!TryRentRocketVisual(out BoosterVisualView rocketView))
            {
                SoundFeedbackRuntime.RocketEntrance();
                yield return new WaitForSeconds(tweenConfig.RocketEntranceDuration);
                SoundFeedbackRuntime.RocketLatch();
                yield return new WaitForSeconds(tweenConfig.RocketTargetPauseDuration);
                SoundFeedbackRuntime.RocketLaunch();
                if (TryLiftBox(areaId, out IBoxRocketCarryPresentation unseenCarry))
                    unseenCarry?.EndRocketCarry();
                yield break;
            }

            GameObject rocket = rocketView.gameObject;
            rocket.transform.position = new Vector3(boxCenter.x, camY - camOrtho - 6f, -3f);
            rocket.transform.rotation = rocketView.AuthoredRotation;
            SetSortingOrder(rocket, rocketSortingOrder);

            SoundFeedbackRuntime.RocketEntrance();
            smokeVfx?.Begin(rocketView.TailWorldPosition);
            Tween entranceTween = rocket.transform.DOMove(centerPos, tweenConfig.RocketEntranceDuration)
                .SetEase(tweenConfig.RocketEntranceEase)
                .SetLink(rocket, LinkBehaviour.KillOnDisable)
                .OnUpdate(() => smokeVfx?.Follow(rocketView.TailWorldPosition))
                .SetAutoKill(true);
            yield return entranceTween.WaitForCompletion();

            SoundFeedbackRuntime.RocketLatch();
            float elapsed = 0f;
            while (rocket != null && elapsed < tweenConfig.RocketTargetPauseDuration)
            {
                elapsed += Time.deltaTime;
                rocket.transform.position = centerPos + new Vector3(Random.Range(-0.06f, 0.06f), Random.Range(-0.03f, 0.03f), 0f);
                yield return null;
            }

            if (rocket == null)
            {
                SetLaunchInProgress(false);
                yield break;
            }

            rocket.transform.position = centerPos;
            Transform carried = null;
            if (TryLiftBox(areaId, out IBoxRocketCarryPresentation carry) && carry != null)
            {
                carried = carry.BeginRocketCarry();
                if (carried != null)
                    carried.SetParent(rocket.transform, true);
            }

            SoundFeedbackRuntime.RocketLaunch();
            smokeVfx?.Launch(rocketView.TailWorldPosition);
            Tween launchTween = rocket.transform.DOMoveY(targetY, tweenConfig.RocketLaunchDuration)
                .SetEase(tweenConfig.RocketLaunchEase)
                .SetLink(rocket, LinkBehaviour.KillOnDisable)
                .OnUpdate(() => smokeVfx?.Follow(rocketView.TailWorldPosition))
                .SetAutoKill(true);
            yield return launchTween.WaitForCompletion();

            // Return the carried Box to its own pool before the rocket goes
            // back to its pool, so neither keeps the other as a child.
            carry?.EndRocketCarry();
            rocketVisualPool.Return(rocketView);
            SetLaunchInProgress(false);
        }

        /// <summary>
        /// Unlocks the Box through the board and settles the booster use.
        /// Returns false (use kept) when the Box was no longer closed.
        /// </summary>
        private bool TryLiftBox(string areaId, out IBoxRocketCarryPresentation carry)
        {
            carry = null;
            PrototypeBoard board = PrototypeBoard.Active;
            bool lifted = board != null && board.TryLiftBoxWithRocket(areaId, out carry);
            bool consumed = false;
            if (lifted)
            {
                BoosterButton targetButton = GetRocketBoosterButton();
                consumed = targetButton != null
                    ? targetButton.TryConsumeUse()
                    : BoosterInventoryRuntime.Current.TryConsume(BoosterRewardType.Rocket);
                HapticFeedbackRuntime.RocketImpact();
            }
            else
            {
                Debug.LogWarning($"[RocketBooster] Box '{areaId}' was no longer closed at take-off; rocket use kept.", this);
            }

            if (consumed)
            {
                SetSelectionGlowVisible(false);
                BoosterFirstUseTutorialRuntime.Gate?.NotifyEffectApplied(BoosterRewardType.Rocket);
            }

            activeBooster = null;
            SetLaunchInProgress(false);
            RefreshButtonState();
            return lifted;
        }

        /// <summary>
        /// The Rocket comes up from the screen bottom, loops around the board and
        /// dives into the piece, which shatters and leaves the board at the hit.
        /// </summary>
        private IEnumerator PlayRocketImpactSequence(PuzzlePiece piece)
        {
            piece.PrepareForPresentationRemoval();

            Vector3 hitPosition = piece.GetPreferredRocketAttachmentPoint();
            hitPosition.z = -3f;
            SoundFeedbackRuntime.RocketEntrance();

            if (TryRentRocketVisual(out BoosterVisualView rocketView))
            {
                GameObject rocket = rocketView.gameObject;
                rocket.transform.SetPositionAndRotation(hitPosition, rocketView.AuthoredRotation);
                // Upright here, so the nose-to-tail line is vertical.
                float halfHeight = hitPosition.y - rocketView.TailWorldPosition.y;
                BuildTourPath(hitPosition, halfHeight);
                PlaceOnTourPath(rocketView, 0f, hitPosition.z, halfHeight, out Vector2 startTail);

                smokeVfx?.Begin(startTail);
                Tween flight = DOVirtual.Float(0f, 1f, tweenConfig.RocketImpactFlightDuration, progress =>
                    {
                        PlaceOnTourPath(rocketView, progress, hitPosition.z, halfHeight, out Vector2 tail);
                        smokeVfx?.Follow(tail);
                    })
                    .SetEase(tweenConfig.RocketImpactFlightEase)
                    .SetLink(rocket, LinkBehaviour.KillOnDisable)
                    .SetAutoKill(true);
                yield return flight.WaitForCompletion();
                rocketVisualPool.Return(rocketView);
            }
            else
            {
                yield return new WaitForSeconds(tweenConfig.RocketImpactFlightDuration);
            }

            ShatterPiece(piece, hitPosition);
            BreakTargetJoints(piece);
            CompleteRocketImpact(piece, hitPosition, hitPosition.y);
        }

        private void BuildTourPath(Vector2 hitPosition, float rocketHalfHeight)
        {
            // Without a camera the tour is simply centred on the piece.
            Vector2 screenSize = new Vector2(10f, 20f);
            Vector2 screenMin = hitPosition - screenSize * .5f;
            Camera camera = gameplayCamera;
            if (camera != null)
            {
                float height = camera.orthographicSize * 2f;
                screenSize = new Vector2(height * camera.aspect, height);
                screenMin = (Vector2)camera.transform.position - screenSize * .5f;
            }

            Rect area = tweenConfig.RocketImpactTourArea;
            Rect worldArea = new Rect(screenMin + Vector2.Scale(area.position, screenSize), Vector2.Scale(area.size, screenSize));
            tourPath.Build(
                worldArea, hitPosition, screenMin.y - rocketHalfHeight,
                tweenConfig.RocketImpactTourLoops, tweenConfig.RocketImpactLastLoopRadius);
        }

        /// <summary>Moves the Rocket along its tour with the nose turned to the flight direction.</summary>
        private void PlaceOnTourPath(BoosterVisualView rocketView, float progress, float depth, float halfHeight, out Vector2 tail)
        {
            tourPath.Evaluate(progress, out Vector2 position, out Vector2 direction);
            rocketView.transform.SetPositionAndRotation(
                new Vector3(position.x, position.y, depth),
                Quaternion.AngleAxis(Vector2.SignedAngle(Vector2.up, direction), Vector3.forward) * rocketView.AuthoredRotation);
            tail = position - direction * halfHeight;
        }

        private void ShatterPiece(PuzzlePiece piece, Vector2 hitPosition)
        {
            SoundFeedbackRuntime.RocketImpact();
            CameraShake.Play(
                gameplayCamera,
                tweenConfig.RocketImpactShakeDuration,
                new Vector3(tweenConfig.RocketImpactShakeStrength, tweenConfig.RocketImpactShakeStrength, 0f),
                tweenConfig.RocketImpactShakeVibrato,
                tweenConfig.RocketImpactShakeRandomness);

            impactCells.Clear();
            piece.CollectVisibleCells(impactCells);
            shardVfx?.EmitPiece(impactCells, piece.VisualColor, hitPosition);
        }

        private IEnumerator PlayRocketLaunchSequence(PuzzlePiece piece)
        {
            if (piece == null || tweenConfig == null)
            {
                if (tweenConfig == null)
                    Debug.LogError("[RocketBooster] TweenConfig is required for rocket presentation.", this);
                SetLaunchInProgress(false);
                yield break;
            }

            piece.PrepareForPresentationRemoval();

            Camera camera = gameplayCamera;
            Vector3 piecePos = piece.GetPreferredRocketAttachmentPoint();

            float camY = camera != null ? camera.transform.position.y : 0f;
            float camOrtho = camera != null ? camera.orthographicSize : 10f;
            float offscreenBottomY = camY - camOrtho - 6f;

            Vector3 startPos = new Vector3(piecePos.x, offscreenBottomY, -3f);
            Vector3 centerPos = new Vector3(piecePos.x, piecePos.y, -3f);

            // Visuals are optional presentation only. Gameplay must not depend
            // on a prefab being configured.
            if (!TryRentRocketVisual(out BoosterVisualView rocketView))
            {
                // Preserve the same impact timing when the optional visual is
                // unavailable.
                SoundFeedbackRuntime.RocketEntrance();
                yield return new WaitForSeconds(tweenConfig.RocketEntranceDuration);
                SoundFeedbackRuntime.RocketLatch();
                yield return new WaitForSeconds(
                    tweenConfig.RocketTargetPauseDuration - tweenConfig.RocketSpringBreakLead);
                BreakTargetJoints(piece);
                yield return new WaitForSeconds(tweenConfig.RocketSpringBreakLead);
                SoundFeedbackRuntime.RocketLaunch();
                yield return new WaitForSeconds(tweenConfig.RocketLaunchDuration);
                CompleteRocketImpact(piece, piecePos, camY + camOrtho + 7f);
                yield break;
            }

            GameObject rocket = rocketView.gameObject;
            // 1. Rent Rocket Visual at off-screen bottom position
            rocket.transform.position = startPos;
            rocket.transform.rotation = rocketView.AuthoredRotation;
            SetSortingOrder(rocket, rocketSortingOrder);

            // 2. Animate rocket from screen bottom up to piece center.
            SoundFeedbackRuntime.RocketEntrance();
            smokeVfx?.Begin(rocketView.TailWorldPosition);
            Tween entranceTween = rocket.transform.DOMove(centerPos, tweenConfig.RocketEntranceDuration)
                .SetEase(tweenConfig.RocketEntranceEase)
                .SetLink(rocket, LinkBehaviour.KillOnDisable)
                .OnUpdate(() => smokeVfx?.Follow(rocketView.TailWorldPosition))
                .SetAutoKill(true);
            yield return entranceTween.WaitForCompletion();

            if (rocket == null || piece == null)
            {
                if (rocket != null) rocketVisualPool.Return(rocketView);
                SetLaunchInProgress(false);
                yield break;
            }

            // 3. The rocket reached the piece centre. Parenting at this point
            // makes the carrier feel physically attached to it.
            piece.transform.SetParent(rocket.transform, true);
            SoundFeedbackRuntime.RocketLatch();
            // The carrier must remain visibly in front of the carried piece
            // for the entire flight.  The piece keeps a high order so it stays
            // above the board; its Key/Lock icons and outline sit one step
            // higher, and the rocket one step above those.
            SetPieceSortingOrder(piece, rocketSortingOrder - 2);
            PrototypeBoard.Active?.JointSpringPresenter?.SetSpringSortingOrder(piece, rocketSortingOrder - 1);

            // 5. Pause at piece center for target-pause duration (with engine ignition micro-rumble).
            // The joints hold while the rocket locks on and snap just before
            // take-off, so the snap is heard before the launch cue covers it.
            Vector3 initialPos = rocket.transform.position;
            float jointBreakTime = tweenConfig.RocketTargetPauseDuration - tweenConfig.RocketSpringBreakLead;
            bool jointsBroken = false;
            float elapsed = 0f;
            while (piece != null && rocket != null && elapsed < tweenConfig.RocketTargetPauseDuration)
            {
                elapsed += Time.deltaTime;
                if (!jointsBroken && elapsed >= jointBreakTime)
                {
                    jointsBroken = true;
                    BreakTargetJoints(piece);
                }
                rocket.transform.position = initialPos + new Vector3(Random.Range(-0.06f, 0.06f), Random.Range(-0.03f, 0.03f), 0f);
                yield return null;
            }

            if (rocket != null) rocket.transform.position = initialPos;

            if (rocket == null)
            {
                SetLaunchInProgress(false);
                yield break;
            }

            if (!jointsBroken)
                BreakTargetJoints(piece);

            // 6. BLAST OFF! Launch rocket + piece into the sky
            float targetY = camY + camOrtho + 7f;
            SoundFeedbackRuntime.RocketLaunch();

            smokeVfx?.Launch(rocketView.TailWorldPosition);
            Tween launchTween = rocket.transform.DOMoveY(targetY, tweenConfig.RocketLaunchDuration)
                .SetEase(tweenConfig.RocketLaunchEase)
                .SetLink(rocket, LinkBehaviour.KillOnDisable)
                .OnUpdate(() => smokeVfx?.Follow(rocketView.TailWorldPosition))
                .SetAutoKill(true);
            yield return launchTween.WaitForCompletion();

            // 7. Rocket launch animation finished.
            CompleteRocketImpact(piece, piecePos, targetY);
            rocketVisualPool.Return(rocketView);
        }

        private static void BreakTargetJoints(PuzzlePiece piece)
        {
            if (piece == null)
                return;

            PrototypeBoard board = PrototypeBoard.Active;
            if (board == null)
                return;

            ShredderConfig shredderConfig = BlockShredder.Instance != null ? BlockShredder.Instance.Config : null;
            board.JointSpringPresenter?.ReleaseSprings(piece, shredderConfig);
            if (board.BreakJointsForPiece(piece) > 0)
            {
                SoundFeedbackRuntime.SpringBroken();
                PuzzleDragController.WakeUpGravity();
            }
        }

        private void CompleteRocketImpact(PuzzlePiece piece, Vector3 piecePos, float targetY)
        {
            Color pieceColor = piece != null ? piece.VisualColor : Color.white;
            BoosterButton targetButton = GetRocketBoosterButton();
            bool consumed = targetButton != null
                ? targetButton.TryConsumeUse()
                : BoosterInventoryRuntime.Current.TryConsume(BoosterRewardType.Rocket);

            // 7. Award progress & despawn
            if (LevelProgressManager.Instance != null && piece != null)
            {
                LevelProgressManager.Instance.SpawnFlyingVoxelBurst(
                    new Vector2(piecePos.x, targetY),
                    pieceColor,
                    piece.RemainingProgressUnits,
                    piece.ActiveVoxelPresentationCount);
            }

            if (piece != null)
            {
                // The carried piece is now off-screen. Report its destruction
                // only at this completion point so ice counters decrement when
                // the rocket removal is visually complete, not on target tap.
                piece.ReportDestroyed();
                piece.ReleaseInstance();
                HapticFeedbackRuntime.RocketImpact();
            }

            if (consumed)
            {
                SetSelectionGlowVisible(false);
                BoosterFirstUseTutorialRuntime.Gate?.NotifyEffectApplied(BoosterRewardType.Rocket);
            }

            activeBooster = null;
            SetLaunchInProgress(false);
            RefreshButtonState();
        }

        private void InitializeRocketVisualPool()
        {
            if (rocketVisualPrefab == null)
                return;

            rocketVisualPrefabView = rocketVisualPrefab.GetComponent<BoosterVisualView>();
            if (rocketVisualPrefabView == null)
            {
                Debug.LogWarning("[RocketBooster] Rocket visual prefab has no BoosterVisualView; rocket will run without a presentation visual.", this);
                return;
            }

            // This is a world-space sprite, so it must not inherit the UI
            // button/Canvas transform used by this booster component.
            rocketVisualPool = new GameObjectPool<BoosterVisualView>(rocketVisualPrefabView, null, 1);
            rocketVisualPool.Prewarm();
        }

        private bool TryRentRocketVisual(out BoosterVisualView rocketView)
        {
            rocketView = null;
            if (rocketVisualPool == null || !rocketVisualPool.TryRent(out rocketView))
                return false;

            Vector3 effectiveScale = rocketScale.sqrMagnitude > 0.0001f ? rocketScale : Vector3.one;
            rocketView.transform.localScale = Vector3.Scale(rocketView.AuthoredScale, effectiveScale);
            SetSortingOrder(rocketView.gameObject, rocketSortingOrder);
            return true;
        }

        private void SetSortingOrder(GameObject go, int order)
        {
            SpriteRenderer[] renderers = go.GetComponentsInChildren<SpriteRenderer>(true);
            foreach (var r in renderers)
            {
                if (r != null)
                {
                    r.sortingOrder = order;
                    r.maskInteraction = SpriteMaskInteraction.None;
                }
            }

            Canvas[] canvases = go.GetComponentsInChildren<Canvas>(true);
            foreach (var c in canvases)
            {
                if (c != null)
                {
                    c.overrideSorting = true;
                    c.sortingOrder = order;
                }
            }
        }

        private static void SetPieceSortingOrder(PuzzlePiece piece, int order)
        {
            if (piece == null)
                return;

            SpriteRenderer[] renderers = piece.GetComponentsInChildren<SpriteRenderer>(true);
            for (int index = 0; index < renderers.Length; index++)
            {
                if (renderers[index] != null)
                    renderers[index].sortingOrder = order;
            }

            if (piece.Outline != null)
                piece.Outline.sortingOrder = order + 1;
            piece.SetSpecialBadgeSortingOrder(order + 1);
        }

        private void EnsureReferences()
        {
            if (boosterButtonRef == null)
            {
                boosterButtonRef = GetComponent<BoosterButton>();
            }

            if (boosterButton == null)
            {
                boosterButton = GetComponent<Button>();
            }

            if (countTmpText == null && countUiText == null)
            {
                countTmpText = GetComponentInChildren<TextMeshProUGUI>(true);
                if (countTmpText == null)
                {
                    countUiText = GetComponentInChildren<Text>(true);
                }
            }

            if (buttonCanvasGroup == null)
            {
                if (boosterButton != null)
                    buttonCanvasGroup = boosterButton.GetComponent<CanvasGroup>();
                if (buttonCanvasGroup == null)
                    buttonCanvasGroup = GetComponent<CanvasGroup>();
            }

            if (selectionGlow == null)
            {
                if (boosterButtonRef != null && boosterButtonRef.SelectionGlow != null)
                    selectionGlow = boosterButtonRef.SelectionGlow;
                else
                {
                    Transform glowChild = transform.Find("RocketSelectionGlow")
                        ?? transform.Find("selectionGlow")
                        ?? transform.Find("SelectionGlow");
                    if (glowChild != null)
                        selectionGlow = glowChild.gameObject;
                }
            }
        }

        private BoosterButton GetRocketBoosterButton()
        {
            return boosterButtonRef;
        }

        public void UpdateCountUI()
        {
            if (boosterButtonRef != null)
            {
                boosterButtonRef.UpdateCountUI();
                return;
            }

            string countStr = RemainingCount.ToString();
            if (countTmpText != null)
            {
                countTmpText.text = countStr;
            }
            if (countUiText != null)
            {
                countUiText.text = countStr;
            }
        }

        private void SynchronizeLevel()
        {
            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (activeBoard == null || activeBoard == boundBoard)
                return;

            if (boundBoard != null)
                boundBoard.GameStateChanged -= HandleGameStateChanged;

            CancelRocketSelection();
            boundBoard = activeBoard;
            boundBoard.GameStateChanged += HandleGameStateChanged;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            int levelUseCount = level != null ? level.rocketBoosterCount : initialCount;
            if (boosterButtonRef != null)
            {
                boosterButtonRef.ConfigureLevelUseCount(levelUseCount);
            }
            else
            {
                remainingCount = levelUseCount;
                UpdateCountUI();
            }
            RefreshButtonState();
        }

        private void HandleGameStateChanged(GameState previousState, GameState nextState)
        {
            if (nextState == GameState.LevelComplete || nextState == GameState.Result)
                CancelRocketSelection();

            RefreshButtonState();
        }

        private void RefreshButtonState()
        {
            if (BoosterTargetingPresentation.IsBoosterButtonSuppressed(buttonCanvasGroup))
                return;

            if (boosterButton == null)
                return;

            int currentUses = RemainingCount;
            bool hasUses = currentUses > 0;
            bool isIntroduced = boosterButtonRef != null
                ? boosterButtonRef.IsIntroduced
                : (GravityLevelRuntime.CurrentLevelNumber >= BoosterButton.GetIntroductionLevel(BoosterRewardType.Rocket) &&
                   (BoosterInventoryRuntime.Current.IsUnlocked(BoosterRewardType.Rocket) || hasUses));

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
                buttonCanvasGroup.alpha = hasUses ? 1f : 0.55f;
                buttonCanvasGroup.interactable = hasUses;
                buttonCanvasGroup.blocksRaycasts = hasUses;
            }

            // A repeat click while targeting is already armed is a no-op, so
            // retaining interactivity prevents Unity from tinting its icon as disabled.
            boosterButton.interactable =
                hasUses &&
                boundBoard != null &&
                boundBoard.IsLevelRunning &&
                !LevelTimerUI.IsGameOver;
        }

    }
}
