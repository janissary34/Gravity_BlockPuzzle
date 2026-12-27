using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Infrastructure.Pooling;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle.Presentation.Views;
using GravityPuzzle.Presentation.VFX;

namespace GravityPuzzle
{
    /// <summary>
    /// Standalone Level Progress Manager utilizing DOTween.
        /// Counts the rendered voxel population at level start,
    /// animates flying voxels to the UI Slider with arched DOJump,
    /// applies punch scale & DOValue lerping, and fires OnLevelCompleted.
    /// </summary>
    [DisallowMultipleComponent]
    public class LevelProgressManager : MonoBehaviour
    {
        // One visible 3x3 board voxel becomes 1 micro sand grain.
        // The same value is used for the slider denominator and arrivals.
        public const int SandGrainsPerRenderedVoxel = 1;

        public static LevelProgressManager Instance { get; private set; }

        public static LevelProgressManager EnsureInstance()
        {
            if (Instance == null)
                Debug.LogError("[LevelProgress] No authored LevelProgressManager is active. Add it to the scene and assign its Slider.");

            return Instance;
        }

        [Header("UI Slider Setup")]
        [SerializeField, Tooltip("Drag and drop your UI Slider component here.")]
        private Slider progressSlider;

        [SerializeField, Tooltip("The active HUD canvas that owns the progress slider. Used only when a legacy scene reference points at a disabled HUD.")]
        private Canvas activeHudCanvas;

        [SerializeField, Tooltip("Owns the timing and easing of progress presentation tweens.")]
        private TweenConfig tweenConfig;

        [Header("Progress Particle System")]
        [SerializeField, Tooltip("Progress Particle System component for flying voxels.")]
        private ParticleSystem progressParticleSystem;
        private ProgressVoxelParticleSystem progressVoxelVfx;

        [Header("Progress Voxel Pool (Fallback)")]
        [SerializeField, Tooltip("Authored UI prefab used for fallback progress-bar flight.")]
        private FlyingProgressVoxelView flyingProgressVoxelPrefab;
        [SerializeField, Tooltip("Owns the prewarmed progress-flight capacity.")]
        private PoolConfig poolConfig;
        [SerializeField, Tooltip("Optional inactive-parent for returned progress voxels.")]
        private Transform flyingProgressVoxelPoolParent;

        [Header("Progress State (Read-Only)")]
        [SerializeField] private int totalBlockUnitsInLevel;
        [SerializeField] private float currentShreddedUnits;
        private int authoredBlockUnits;

        public int TotalBlockUnits => totalBlockUnitsInLevel;
        public int TotalAuthoredBlockUnits => authoredBlockUnits;
        public float CurrentShreddedUnits => currentShreddedUnits;
        public bool IsLevelComplete => totalBlockUnitsInLevel > 0 && currentShreddedUnits >= totalBlockUnitsInLevel - .0001f;

        /// <summary>
        /// Event fired when the level is completed (100% capacity reached).
        /// </summary>
        public event Action OnLevelCompleted;

        /// <summary>
        /// Event fired whenever progress updates: (currentShredded, totalUnits).
        /// </summary>
        public event Action<float, int> OnProgressChanged;

        private Camera mainCamera;
        private Canvas progressCanvas;
        private RectTransform progressCanvasRect;
        private RectTransform progressTargetRect;
        private RectTransform progressFillRect;
        private Image progressFillImage;
        private ProgressSegmentedFillView progressSegmentedFillView;
        private static readonly WaitForEndOfFrame EndOfFrameWait = new WaitForEndOfFrame();

        private struct ActiveUiVoxelFlight
        {
            public FlyingProgressVoxelView View;
            public RectTransform Rect;
            public Camera UiCamera;
            public Vector2 Start;
            public Vector2 SpillEnd;
            public Vector2 RiseControl;
            public Vector2 TargetJitter;
            public float StartDelay;
            public float SpillDuration;
            public float RiseDuration;
            public float TargetRotationZ;
            public float Elapsed;
            public float ProgressAmount;
            public Color VoxelColor;
            public Action OnArrival;
        }

        private readonly Vector3[] progressFillCorners = new Vector3[4];
        private readonly List<ActiveUiVoxelFlight> activeUiFlights = new List<ActiveUiVoxelFlight>(256);
        private int cachedFillTipFrame = -1;
        private Vector2 cachedFillTipCanvasPoint;
        private Tweener sliderFillTween;
        private Tween sliderPunchTween;
        private TweenCallback cachedUpdateTargetCallback;
        private TweenCallback cachedTriggerCompletedCallback;
        private bool levelCompletedTriggered;
        private int activeFlyingVoxelCount;
        private bool isPresentationPaused;
        private bool hasAuthoredLevelTotal;
        private float nextSliderPulseTime;
        private int nextMilestoneIndex;
        private bool hasTweenConfig;
        private GameObjectPool<FlyingProgressVoxelView> flyingProgressVoxelPool;
        private int pendingVfxProgressArrivalCount;
        private bool boardClearCompletionRequested;
        private bool completionPresentationFinished;

        // The particle flight stays behind an overlay HUD at its final pixels,
        // but is visible throughout its route and the slider fill is committed
        // on arrival.  This lets one preallocated renderer carry every shred
        // voxel instead of dropping most of them due to a UI-view pool limit.
        // The authored UI flight presenter (FlyingProgressVoxelView) delivers
        // the screen-space downward drop below the teeth, tumble rotation, and
        // the quadratic Bezier arc to the slider handle.
        private bool CanUseWorldParticleVfx => false;

        private float SliderFillDuration => tweenConfig.ProgressSliderFillDuration;
        private Ease SliderFillEase => tweenConfig.ProgressSliderFillEase;
        private float VoxelFlightDuration => tweenConfig.ProgressVoxelFlightDuration;
        private Ease VoxelFlightEase => tweenConfig.ProgressVoxelFlightEase;
        private float SliderPunchDuration => tweenConfig.ProgressSliderPunchDuration;
        private float VoxelRotationRange => tweenConfig.ProgressVoxelRotationRange;
        private int SliderPunchVibrato => tweenConfig.ProgressSliderPunchVibrato;
        private float SliderPunchElasticity => tweenConfig.ProgressSliderPunchElasticity;
        private float SliderPulseCooldown => tweenConfig.ProgressSliderPulseCooldown;
        private Vector3 SliderPunchScale => tweenConfig.ProgressSliderPunchScale;
        private float ProgressVoxelCurveDropMultiplier => tweenConfig.ProgressVoxelCurveDropMultiplier;
        private float ProgressVoxelUiSize => tweenConfig.ProgressVoxelUiSize;
        private int ProgressVoxelUiBurstCount => tweenConfig.ProgressVoxelUiBurstCount;

        public bool HasActiveFlyingVoxels => activeFlyingVoxelCount > 0;
        public bool HasPendingProgressPresentation => HasActiveFlyingVoxels ||
                                                      pendingVfxProgressArrivalCount > 0 ||
                                                      (sliderFillTween != null && sliderFillTween.IsActive());
        public bool IsCompletionPresentationFinished => completionPresentationFinished;
        public float CompletionHoldSeconds => hasTweenConfig ? tweenConfig.LevelCompleteHoldSeconds : 0f;
        public float CompletionRevealMaxDelay => hasTweenConfig ? tweenConfig.LevelCompleteRevealMaxDelay : 0f;
        private bool HasInFlightProgressPresentation => HasActiveFlyingVoxels || pendingVfxProgressArrivalCount > 0;

        /// <summary>
        /// Commits the final authoritative progress when the board has no
        /// remaining runtime pieces. Flight views are presentation only: a
        /// killed tween, exhausted pool, or hidden HUD must never leave a
        /// cleared board unable to enter its result state.
        /// </summary>
        public void CompleteForBoardClear()
        {
            if (totalBlockUnitsInLevel <= 0 || IsLevelComplete)
                return;

            boardClearCompletionRequested = true;
            TryCommitBoardClearProgress();
        }

        private void TryCommitBoardClearProgress()
        {
            if (!boardClearCompletionRequested || HasInFlightProgressPresentation || IsLevelComplete)
                return;

            float missingUnits = totalBlockUnitsInLevel - currentShreddedUnits;
            if (missingUnits <= .0001f)
                return;

            boardClearCompletionRequested = false;
            Debug.LogWarning(
                $"[LevelProgress] Board cleared with {missingUnits:0.###} unscheduled progress units; committing the authoritative remainder.",
                this);
            AddProgress(missingUnits);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[LevelProgress] Duplicate manager disabled. Keep one authored LevelProgressManager in the scene.", this);
                enabled = false;
                return;
            }

            Instance = this;
            cachedUpdateTargetCallback = UpdateProgressVoxelTarget;
            cachedTriggerCompletedCallback = TriggerLevelCompleted;
            hasTweenConfig = tweenConfig != null;
            if (!hasTweenConfig)
                Debug.LogWarning("[LevelProgress] TweenConfig is missing; progress will update without tween presentation.", this);
            RefreshHudPresentationReferences();
            InitializeParticleVfxReference();
            // The migrated HUD's prefab can retain an authored preview value.
            // Clear that presentation value before the first rendered frame;
            // the level runtime supplies the real denominator immediately
            // afterwards in InitializeLevelProgress.
            ResetProgress();
            ConfigureFlyingProgressVoxelPool();
        }

        private void InitializeParticleVfxReference()
        {
            if (progressParticleSystem != null && progressVoxelVfx == null)
            {
                progressVoxelVfx = progressParticleSystem.GetComponent<ProgressVoxelParticleSystem>();
                if (progressVoxelVfx == null)
                    Debug.LogWarning("[LevelProgress] The assigned particle system has no ProgressVoxelParticleSystem. Searching in HUD canvas...", this);
            }

            if (progressVoxelVfx == null && progressCanvas != null)
            {
                progressVoxelVfx = progressCanvas.GetComponentInChildren<ProgressVoxelParticleSystem>(true);
            }

            if (progressVoxelVfx == null && activeHudCanvas != null)
            {
                progressVoxelVfx = activeHudCanvas.GetComponentInChildren<ProgressVoxelParticleSystem>(true);
            }

            if (progressVoxelVfx != null)
            {
                progressVoxelVfx.OnProgressArrived -= HandleVfxProgressArrived;
                progressVoxelVfx.OnProgressArrived += HandleVfxProgressArrived;
            }
        }

        private void HandleVfxProgressArrived(float amount)
        {
            AddProgress(amount);
            TryCommitBoardClearProgress();
        }

        private void ResolveActiveHudSlider()
        {
            if (IsActiveHudProgressSlider(progressSlider))
                return;

            if (activeHudCanvas == null)
                return;

            // Scene1 formerly pointed to the disabled Timer_Canvas slider. The
            // active HUD is an explicit composition-root reference; this small
            // Awake-only lookup merely resolves its authored progress control.
            Slider[] sliders = activeHudCanvas.GetComponentsInChildren<Slider>(true);
            for (int index = 0; index < sliders.Length; index++)
            {
                Slider candidate = sliders[index];
                if (candidate != null && candidate.gameObject.name == "UI_Progress_Slider")
                {
                    progressSlider = candidate;
                    return;
                }
            }

            // Do not retain a valid-but-wrong legacy slider reference. Its
            // handle belongs to a different canvas, so progress flights would
            // visibly land away from the active HUD even when the bar itself
            // was updating correctly.
            progressSlider = null;
            Debug.LogError("[LevelProgress] Active HUD Canvas has no authored UI_Progress_Slider.", activeHudCanvas);
        }

        private bool IsActiveHudProgressSlider(Slider slider)
        {
            return slider != null &&
                   activeHudCanvas != null &&
                   slider.gameObject.name == "UI_Progress_Slider" &&
                   slider.transform.IsChildOf(activeHudCanvas.transform);
        }

        private void RefreshHudPresentationReferences()
        {
            ResolveActiveHudSlider();
            EnsureSliderReference();
            CachePresentationReferences();
        }

        private void Start()
        {
            // Scene reloads can run this manager's Awake before the HUD prefab
            // has enabled its children. The serialized HUD root is authoritative,
            // so refresh once more at Start without depending on active state.
            RefreshHudPresentationReferences();
            mainCamera = PrototypeBootstrap.SceneCamera;
            if (mainCamera == null)
                Debug.LogError("[LevelProgress] No gameplay camera is configured on Runtime Piece Factory Bootstrap.", this);

            if (progressVoxelVfx != null)
            {
                // The particles must render in front of the world-space
                // progress canvas; otherwise their final position is hidden
                // behind the slider handle/pin.
                if (progressCanvas != null)
                {
                    progressVoxelVfx.SetRendererSortingOrder(progressCanvas.sortingOrder + 1);
                    progressVoxelVfx.SetTargetPosition(GetTargetWorldPosition());
                }
            }
        }

        private void ConfigureFlyingProgressVoxelPool()
        {
            if (flyingProgressVoxelPrefab == null || poolConfig == null || poolConfig.ProgressVoxelCapacity <= 0)
            {
                Debug.LogWarning("[LevelProgress] Progress voxel prefab or PoolConfig is missing; progress flights will be presented instantly.", this);
                return;
            }

            Transform poolParent = flyingProgressVoxelPoolParent != null
                ? flyingProgressVoxelPoolParent
                : transform;
            flyingProgressVoxelPool = new GameObjectPool<FlyingProgressVoxelView>(
                flyingProgressVoxelPrefab,
                poolParent,
                poolConfig.ProgressVoxelCapacity);
        }

        /// <summary>
        /// Creates one flying block. The scene composition root calls it until it returns false,
        /// before the level starts.
        /// </summary>
        public bool PrewarmNextFlight()
        {
            return flyingProgressVoxelPool != null && flyingProgressVoxelPool.PrewarmNext();
        }

        private void EnsureSliderReference()
        {
            if (progressSlider == null)
            {
                Debug.LogError("[LevelProgress] Progress Slider is not assigned. Assign the authored UI Slider in the Inspector.", this);
                return;
            }

            // Progress is game state, not player input: only shredding may move it.
            // Drop the colour transition first so disabling input does not apply the
            // Selectable's disabled tint to the authored visuals.
            progressSlider.transition = Selectable.Transition.None;
            progressSlider.interactable = false;
            Navigation navigation = progressSlider.navigation;
            navigation.mode = Navigation.Mode.None;
            progressSlider.navigation = navigation;
        }

        private void CachePresentationReferences()
        {
            if (progressSlider == null)
                return;

            // Prefer the composition-root HUD reference. The slider reference
            // may still be the legacy disabled Timer_Canvas during migration.
            progressCanvas = activeHudCanvas != null && activeHudCanvas.isActiveAndEnabled
                ? activeHudCanvas
                : progressSlider.GetComponentInParent<Canvas>(true);
            progressCanvasRect = progressCanvas != null ? progressCanvas.transform as RectTransform : null;
            progressTargetRect = progressSlider.handleRect != null
                ? progressSlider.handleRect
                : progressSlider.fillRect != null
                    ? progressSlider.fillRect
                    : progressSlider.GetComponent<RectTransform>();
            progressFillRect = progressSlider.fillRect;
            progressFillImage = progressFillRect != null ? progressFillRect.GetComponent<Image>() : null;
            progressSegmentedFillView = progressFillRect != null ? progressFillRect.GetComponent<ProgressSegmentedFillView>() : null;
            cachedFillTipFrame = -1;

            if (progressCanvas == null || progressCanvasRect == null || progressTargetRect == null)
                Debug.LogError("[LevelProgress] Slider presentation references are incomplete. The Slider must be inside an authored Canvas.", this);

            if (progressVoxelVfx != null)
                progressVoxelVfx.SetTargetPosition(GetTargetWorldPosition());
        }

        /// <summary>
        /// Auto-scans the scene for all breakable block units and configures the UI Slider bounds.
        /// </summary>
        public void InitializeLevelProgress()
        {
            RefreshHudPresentationReferences();

            hasAuthoredLevelTotal = false;
            authoredBlockUnits = 0;
            totalBlockUnitsInLevel = CountActiveBlockUnitsInScene();
            ResetProgress();
        }

        public void InitializeLevelProgress(GravityLevelDefinition level)
        {
            RefreshHudPresentationReferences();
            hasAuthoredLevelTotal = true;
            authoredBlockUnits = CountAuthoredPuzzlePieces(level);
            if (authoredBlockUnits <= 0)
                authoredBlockUnits = CountActiveBlockUnitsInScene();
            totalBlockUnitsInLevel = authoredBlockUnits;
            ResetProgress();
        }

        private void ResetProgress()
        {
            StopAllCoroutines();
            pendingVfxProgressArrivalCount = 0;
            ReturnActiveUiFlightsToPool();
            currentShreddedUnits = 0f;
            levelCompletedTriggered = false;
            completionPresentationFinished = false;
            boardClearCompletionRequested = false;
            activeFlyingVoxelCount = 0;
            nextMilestoneIndex = 0;
            progressSegmentedFillView?.ResetSegments();
            progressSegmentedFillView?.StopShine();

            sliderFillTween?.Kill(false);
            sliderFillTween = null;
            sliderPunchTween?.Kill(false);
            sliderPunchTween = null;

            if (progressSlider != null)
            {
                progressSlider.DOKill();
                progressSlider.minValue = 0f;
                progressSlider.maxValue = Mathf.Max(1, totalBlockUnitsInLevel);
                progressSlider.value = 0f;
                progressSlider.wholeNumbers = false;
            }

            OnProgressChanged?.Invoke(currentShreddedUnits, totalBlockUnitsInLevel);
        }

        /// <summary>
        /// Instantiates a solid-colored flying voxel at startWorldPos that flies in an arched trajectory
        /// to the Slider Handle, then increments level progress on arrival.
        /// </summary>
        /// <param name="startWorldPos">World position where the voxel was shredded.</param>
        /// <param name="voxelColor">Color of the block being shredded.</param>
        public void SpawnFlyingVoxel(Vector3 startWorldPos, Color voxelColor, float progressAmount, Action onArrival = null, int particleCount = 1)
        {
            if (levelCompletedTriggered)
            {
                onArrival?.Invoke();
                return;
            }

            if (!hasTweenConfig)
            {
                AddProgress(progressAmount, voxelColor);
                onArrival?.Invoke();
                return;
            }

            if (flyingProgressVoxelPool == null && !CanUseWorldParticleVfx)
            {
                // There is no authored presenter available. Preserve the
                // authoritative level state instead of allowing a cosmetic
                // failure to make the level impossible to complete.
                AddProgress(progressAmount, voxelColor);
                onArrival?.Invoke();
                return;
            }

            if (CanUseWorldParticleVfx)
            {
                progressVoxelVfx.SetTargetPosition(GetTargetWorldPosition());
                int flightGroupId = progressVoxelVfx.EmitVoxel(
                    startWorldPos,
                    Opaque(voxelColor),
                    VoxelFlightDuration,
                    Mathf.Max(1, particleCount));
                if (progressVoxelVfx.IsFlightGroupActive(flightGroupId))
                {
                    StartCoroutine(ApplyProgressWhenVfxArrives(progressAmount, Opaque(voxelColor), onArrival, flightGroupId));
                    return;
                }
            }

            // The handle is the visible leading edge of the fill. Landing there
            // makes each voxel read as material entering the progress bar rather
            // than merely flying toward its static background.
            // Scene bootstrap owns the gameplay-camera reference. Retrieve that
            // cached dependency again at the handoff boundary in case a manager
            // was enabled before the bootstrap's Start pass.
            if (mainCamera == null)
                mainCamera = PrototypeBootstrap.SceneCamera;

            if (progressCanvas == null || progressCanvasRect == null || progressTargetRect == null || mainCamera == null)
            {
                Debug.LogWarning("[LevelProgress] UI flight references are unavailable; applying progress without a flight.", this);
                AddProgress(progressAmount, voxelColor);
                onArrival?.Invoke();
                return;
            }

            Camera uiCamera = progressCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : progressCanvas.worldCamera;
            Vector2 start = ScreenToCanvasPoint(progressCanvasRect, mainCamera.WorldToScreenPoint(startWorldPos), uiCamera);
            // Keep a very small spread so separate grains remain visible while
            // still clearly converging on the fill tip.
            Vector2 targetJitter = new Vector2(UnityEngine.Random.Range(-6f, 6f), UnityEngine.Random.Range(-3f, 3f));
            Vector2 target = GetFillTipCanvasPoint(uiCamera) + targetJitter;

            if (flyingProgressVoxelPool == null || !flyingProgressVoxelPool.TryRent(out FlyingProgressVoxelView flyingVoxel))
            {
                Debug.LogWarning("[LevelProgress] Progress voxel pool is unavailable or exhausted; applying progress without a flight.", this);
                AddProgress(progressAmount, voxelColor);
                onArrival?.Invoke();
                return;
            }

            flyingVoxel.transform.SetParent(progressCanvas.transform, false);
            // The flight is a HUD presentation, not board art. Keep pooled
            // views above authored HUD siblings so they stay visible during the
            // entire route to the slider handle.
            flyingVoxel.transform.SetAsLastSibling();
            RectTransform voxelRect = flyingVoxel.RectTransform;
            flyingVoxel.Configure(
                start,
                Mathf.Max(18f, ProgressVoxelUiSize * 58f),
                PrototypeBootstrap.GetSquareSprite(),
                Opaque(voxelColor));

            activeFlyingVoxelCount++;

            // Spill down from the cutter with organic depth variation and lateral scatter,
            // then pull up toward the slider in a lively curved arc rather than a rigid flat beam.
            float baseDrop = Mathf.Max(135f, ProgressVoxelCurveDropMultiplier * 180f);
            float dropDistance = baseDrop * UnityEngine.Random.Range(0.82f, 1.25f);
            float dropScatterX = UnityEngine.Random.Range(-18f, 18f);
            Vector2 spillEnd = new Vector2(start.x + dropScatterX, start.y - dropDistance);

            float riseArchOffsetX = UnityEngine.Random.Range(-32f, 32f);
            float riseArchT = UnityEngine.Random.Range(0.25f, 0.42f);
            Vector2 riseControl = new Vector2(
                spillEnd.x + riseArchOffsetX,
                Mathf.Lerp(spillEnd.y, target.y, riseArchT));

            float flightDuration = Mathf.Max(0.0002f, VoxelFlightDuration * UnityEngine.Random.Range(0.92f, 1.12f));
            float spillFraction = UnityEngine.Random.Range(0.28f, 0.36f);
            float spillDuration = Mathf.Max(0.0001f, flightDuration * spillFraction);
            float riseDuration = Mathf.Max(0.0001f, flightDuration - spillDuration);
            float startDelay = UnityEngine.Random.Range(0f, 0.05f);

            activeUiFlights.Add(new ActiveUiVoxelFlight
            {
                View = flyingVoxel,
                Rect = voxelRect,
                UiCamera = uiCamera,
                Start = start,
                SpillEnd = spillEnd,
                RiseControl = riseControl,
                TargetJitter = targetJitter,
                StartDelay = startDelay,
                SpillDuration = spillDuration,
                RiseDuration = riseDuration,
                TargetRotationZ = UnityEngine.Random.Range(-VoxelRotationRange, VoxelRotationRange),
                Elapsed = 0f,
                ProgressAmount = progressAmount,
                VoxelColor = voxelColor,
                OnArrival = onArrival
            });
        }

        private void Update()
        {
            SyncPresentationPause();
            if (isPresentationPaused || activeUiFlights.Count == 0)
                return;

            float deltaTime = Time.deltaTime;
            for (int index = activeUiFlights.Count - 1; index >= 0; index--)
            {
                if (index >= activeUiFlights.Count)
                    continue;

                ActiveUiVoxelFlight flight = activeUiFlights[index];
                if (flight.View == null || !flight.View.gameObject.activeInHierarchy)
                {
                    SwapRemoveActiveUiFlightAt(index);
                    ResolveCompletedUiFlight(in flight);
                    continue;
                }

                flight.Elapsed += deltaTime;
                if (flight.Elapsed <= flight.StartDelay)
                {
                    activeUiFlights[index] = flight;
                    continue;
                }

                float motionElapsed = flight.Elapsed - flight.StartDelay;
                float totalDuration = flight.SpillDuration + flight.RiseDuration;
                if (motionElapsed >= totalDuration)
                {
                    flight.Rect.anchoredPosition = GetFillTipCanvasPoint(flight.UiCamera) + flight.TargetJitter;
                    flight.Rect.localRotation = Quaternion.Euler(0f, 0f, flight.TargetRotationZ);
                    SwapRemoveActiveUiFlightAt(index);
                    ResolveCompletedUiFlight(in flight);
                    continue;
                }

                if (motionElapsed < flight.SpillDuration)
                {
                    float spillProgress = motionElapsed / flight.SpillDuration;
                    flight.Rect.anchoredPosition = Vector2.LerpUnclamped(
                        flight.Start,
                        flight.SpillEnd,
                        spillProgress * spillProgress);
                }
                else
                {
                    float riseProgress = Mathf.Clamp01((motionElapsed - flight.SpillDuration) / flight.RiseDuration);
                    float easedProgress = DOVirtual.EasedValue(0f, 1f, riseProgress, VoxelFlightEase);
                    Vector2 targetPosition = GetFillTipCanvasPoint(flight.UiCamera) + flight.TargetJitter;
                    flight.Rect.anchoredPosition = QuadraticBezier(
                        flight.SpillEnd,
                        flight.RiseControl,
                        targetPosition,
                        easedProgress);
                }

                float rotationProgress = Mathf.Clamp01(motionElapsed / totalDuration);
                float easedRotation = DOVirtual.EasedValue(0f, 1f, rotationProgress, Ease.OutQuad);
                flight.Rect.localRotation = Quaternion.Euler(0f, 0f, flight.TargetRotationZ * easedRotation);
                activeUiFlights[index] = flight;
            }
        }

        // Progress flights run on their own delta time, so a menu opened mid-shred
        // must freeze them explicitly. The Freeze Timer is no menu: it stops the
        // clock and nothing else.
        private void SyncPresentationPause()
        {
            PrototypeBoard board = PrototypeBoard.Active;
            bool paused = board != null && board.IsPlayPaused;
            if (paused == isPresentationPaused)
                return;

            isPresentationPaused = paused;
            if (progressVoxelVfx != null)
                progressVoxelVfx.SetPaused(paused);

            if (sliderFillTween != null && sliderFillTween.IsActive())
            {
                if (paused)
                    sliderFillTween.Pause();
                else
                    sliderFillTween.Play();
            }
        }

        private void SwapRemoveActiveUiFlightAt(int index)
        {
            int lastIndex = activeUiFlights.Count - 1;
            if (index < lastIndex)
                activeUiFlights[index] = activeUiFlights[lastIndex];
            activeUiFlights.RemoveAt(lastIndex);
        }

        private void ResolveCompletedUiFlight(in ActiveUiVoxelFlight flight)
        {
            activeFlyingVoxelCount = Mathf.Max(0, activeFlyingVoxelCount - 1);

            // Return the pooled UI view before progress/board-clear callbacks
            // so a synchronous reset cannot observe a stale rented view.
            if (flight.View != null && flyingProgressVoxelPool != null)
            {
                flyingProgressVoxelPool.Return(flight.View);
            }

            // Trigger UI Slider Punch Scale feedback on each voxel arrival.
            if (!levelCompletedTriggered && progressSlider != null && Time.unscaledTime >= nextSliderPulseTime)
            {
                if (sliderPunchTween != null && sliderPunchTween.IsActive())
                    sliderPunchTween.Kill(true);

                sliderPunchTween = progressSlider.transform.DOPunchScale(SliderPunchScale, SliderPunchDuration, SliderPunchVibrato, SliderPunchElasticity)
                    .SetLink(progressSlider.gameObject, LinkBehaviour.KillOnDisable)
                    .SetAutoKill(true);
                nextSliderPulseTime = Time.unscaledTime + SliderPulseCooldown;
            }

            AddProgress(flight.ProgressAmount, flight.VoxelColor);
            flight.OnArrival?.Invoke();
            TryCommitBoardClearProgress();
        }

        private void ReturnActiveUiFlightsToPool()
        {
            for (int index = activeUiFlights.Count - 1; index >= 0; index--)
            {
                FlyingProgressVoxelView view = activeUiFlights[index].View;
                if (view != null && flyingProgressVoxelPool != null)
                    flyingProgressVoxelPool.Return(view);
            }

            activeUiFlights.Clear();
            activeFlyingVoxelCount = 0;
        }

        /// <summary>
        /// Presents one logical reward as several pooled UI voxels while keeping
        /// the total gameplay progress exactly equal to totalProgressAmount.
        /// </summary>
        public void SpawnFlyingVoxelBurst(
            Vector3 startWorldPos,
            Color voxelColor,
            float totalProgressAmount,
            int flightCount,
            float sourceWidth = 0f)
        {
            if (levelCompletedTriggered) return;

            if (CanUseWorldParticleVfx)
            {
                progressVoxelVfx.SetTargetPosition(GetTargetWorldPosition());
                progressVoxelVfx.EmitVoxelBurst(
                    startWorldPos,
                    Opaque(voxelColor),
                    flightCount,
                    VoxelFlightDuration,
                    sourceWidth,
                    totalProgressAmount);
                return;
            }

            // Scene_Tuna uses the pooled HUD presenter. Keep its fixed capacity
            // bounded for mobile, while mapping the visible grains across the
            // actual cutter surface rather than spawning a single centre stack.
            int count = Mathf.Clamp(flightCount, 1, ProgressVoxelUiBurstCount);
            float progressPerFlight = totalProgressAmount / count;
            for (int i = 0; i < count; i++)
            {
                float offsetX = (count > 1)
                    ? ((i / (float)(count - 1)) - .5f) * Mathf.Max(0f, sourceWidth) + UnityEngine.Random.Range(-0.06f, 0.06f) * (sourceWidth / count)
                    : (sourceWidth > 0.01f ? UnityEngine.Random.Range(-0.48f, 0.48f) * sourceWidth : 0f);
                float stepJitterY = UnityEngine.Random.Range(-0.04f, 0.04f);
                Vector3 grainStart = startWorldPos + new Vector3(offsetX, stepJitterY, 0f);
                SpawnFlyingVoxel(grainStart, voxelColor, progressPerFlight, null);
            }
        }

        private IEnumerator ApplyProgressWhenVfxArrives(float progressAmount, Color voxelColor, Action onArrival, int flightGroupId)
        {
            pendingVfxProgressArrivalCount++;
            float elapsed = 0f;
            float maximumWait = progressVoxelVfx != null
                ? progressVoxelVfx.MaximumFlightDuration(VoxelFlightDuration) + .25f
                : 0f;

            while (progressVoxelVfx != null && progressVoxelVfx.IsFlightGroupActive(flightGroupId))
            {
                elapsed += Time.deltaTime;
                if (elapsed >= maximumWait)
                {
                    Debug.LogWarning("[LevelProgress] A progress VFX flight exceeded its visual timeout; advancing level progress.", this);
                    break;
                }

                yield return null;
            }

            // The group has rendered its last target frame. Advance the pin
            // only after the frame is complete, never from a duration estimate.
            yield return EndOfFrameWait;
            pendingVfxProgressArrivalCount = Mathf.Max(0, pendingVfxProgressArrivalCount - 1);
            AddProgress(progressAmount, voxelColor);
            onArrival?.Invoke();
            TryCommitBoardClearProgress();
        }

        public Vector3 GetTargetWorldPosition()
        {
            if (progressTargetRect == null)
                return Vector3.up * 4f;

            if (mainCamera == null)
                mainCamera = PrototypeBootstrap.SceneCamera;

            if (progressCanvas == null && progressSlider != null)
                progressCanvas = progressSlider.GetComponentInParent<Canvas>();

            Camera uiCamera = (progressCanvas != null && progressCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? progressCanvas.worldCamera
                : null;

            Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(uiCamera, GetFillTipUiWorldPosition());
            if (mainCamera != null)
            {
                Ray targetRay = mainCamera.ScreenPointToRay(screenPoint);
                float rayZ = targetRay.direction.z;
                if (Mathf.Abs(rayZ) > .0001f)
                {
                    float distanceToGameplayPlane = -targetRay.origin.z / rayZ;
                    if (distanceToGameplayPlane >= 0f)
                        return targetRay.GetPoint(distanceToGameplayPlane);
                }

                Debug.LogWarning("[LevelProgress] Could not project the progress pin onto the gameplay plane.", this);
            }

            Vector3 fallback = progressTargetRect.position;
            fallback.z = 0f;
            return fallback;
        }

        /// <summary>
        /// Canvas-local position of the fill's leading edge, computed at most
        /// once per frame and shared by every airborne voxel.
        /// </summary>
        private Vector2 GetFillTipCanvasPoint(Camera uiCamera)
        {
            if (cachedFillTipFrame == Time.frameCount)
                return cachedFillTipCanvasPoint;

            cachedFillTipFrame = Time.frameCount;
            cachedFillTipCanvasPoint = ScreenToCanvasPoint(
                progressCanvasRect,
                RectTransformUtility.WorldToScreenPoint(uiCamera, GetFillTipUiWorldPosition()),
                uiCamera);
            return cachedFillTipCanvasPoint;
        }

        /// <summary>
        /// UI-space world position of the visible end of the slider fill.
        /// Supports both rect-driven fills and Image.Type.Filled fills.
        /// </summary>
        private Vector3 GetFillTipUiWorldPosition()
        {
            if (progressFillRect == null || progressSlider == null)
                return progressTargetRect != null ? progressTargetRect.position : Vector3.zero;

            // Corners: 0 bottom-left, 1 top-left, 2 top-right, 3 bottom-right.
            progressFillRect.GetWorldCorners(progressFillCorners);
            Vector3 leftEdge = (progressFillCorners[0] + progressFillCorners[1]) * .5f;
            Vector3 rightEdge = (progressFillCorners[2] + progressFillCorners[3]) * .5f;
            Vector3 bottomEdge = (progressFillCorners[0] + progressFillCorners[3]) * .5f;
            Vector3 topEdge = (progressFillCorners[1] + progressFillCorners[2]) * .5f;

            Vector3 startEdge;
            Vector3 endEdge;
            switch (progressSlider.direction)
            {
                case Slider.Direction.RightToLeft:
                    startEdge = rightEdge;
                    endEdge = leftEdge;
                    break;
                case Slider.Direction.BottomToTop:
                    startEdge = bottomEdge;
                    endEdge = topEdge;
                    break;
                case Slider.Direction.TopToBottom:
                    startEdge = topEdge;
                    endEdge = bottomEdge;
                    break;
                default:
                    startEdge = leftEdge;
                    endEdge = rightEdge;
                    break;
            }

            // A Filled image keeps a full-size rect and clips by fillAmount.
            if (progressFillImage != null && progressFillImage.type == Image.Type.Filled)
                return Vector3.LerpUnclamped(startEdge, endEdge, progressFillImage.fillAmount);

            return endEdge;
        }

        private static Vector2 ScreenToCanvasPoint(RectTransform canvasRect, Vector2 screenPoint, Camera uiCamera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvasRect,
                screenPoint,
                uiCamera,
                out Vector2 localPoint);
            return localPoint;
        }

        private static Vector2 QuadraticBezier(Vector2 start, Vector2 control, Vector2 end, float progress)
        {
            float inverse = 1f - progress;
            return inverse * inverse * start + 2f * inverse * progress * control + progress * progress * end;
        }

        /// <summary>
        /// Increments the shredded count and smoothly animates the UI Slider fill using DOTween DOValue.
        /// Fires OnLevelCompleted when 100% is reached.
        /// </summary>
        /// <param name="amount">Number of block units shredded (default 1).</param>
        public void AddProgress(float amount)
        {
            AddProgressInternal(amount, null);
        }

        /// <summary>
        /// Increments the shredded count and paints the newly gained fill span
        /// with the arriving voxel's colour on the segmented progress bar view.
        /// </summary>
        public void AddProgress(float amount, Color segmentColor)
        {
            AddProgressInternal(amount, segmentColor);
        }

        private void AddProgressInternal(float amount, Color? segmentColor)
        {
            if (levelCompletedTriggered) return;

            EnsureSliderReference();

            // Safety check: if totalBlockUnits evaluated to 0 on Start (e.g., runtime level load), recalculate now
            if (totalBlockUnitsInLevel <= 0 && !hasAuthoredLevelTotal)
            {
                totalBlockUnitsInLevel = CountActiveBlockUnitsInScene();
            }

            float previousUnits = currentShreddedUnits;
            currentShreddedUnits += amount;
            if (amount > 0f)
                SoundFeedbackRuntime.ProgressBarFilled();
            if (totalBlockUnitsInLevel > 0)
            {
                currentShreddedUnits = Mathf.Min(currentShreddedUnits, totalBlockUnitsInLevel);
                if (totalBlockUnitsInLevel - currentShreddedUnits <= .0001f)
                    currentShreddedUnits = totalBlockUnitsInLevel;
            }

            float maxUnits = Mathf.Max(1, hasAuthoredLevelTotal
                ? authoredBlockUnits
                : totalBlockUnitsInLevel);

            if (progressSegmentedFillView != null && segmentColor.HasValue && currentShreddedUnits > previousUnits)
            {
                float startNormalized = Mathf.Clamp01(previousUnits / maxUnits);
                float endNormalized = Mathf.Clamp01(currentShreddedUnits / maxUnits);
                progressSegmentedFillView.RecordSegment(startNormalized, endNormalized, Opaque(segmentColor.Value));
            }

            TryPlayMilestoneFeedback(Mathf.Clamp01(currentShreddedUnits / maxUnits));

            if (progressSlider != null && hasTweenConfig)
            {
                progressSlider.minValue = 0f;
                // Keep the authored denominator locked. No scene object can change this at runtime.
                progressSlider.maxValue = maxUnits;

                if (sliderFillTween != null && sliderFillTween.IsActive())
                {
                    sliderFillTween.ChangeEndValue(currentShreddedUnits, true);
                }
                else
                {
                    cachedUpdateTargetCallback ??= UpdateProgressVoxelTarget;
                    sliderFillTween = progressSlider.DOValue(currentShreddedUnits, SliderFillDuration)
                        .SetEase(SliderFillEase)
                        .SetLink(progressSlider.gameObject, LinkBehaviour.KillOnDisable)
                        .SetAutoKill(true)
                        .OnUpdate(cachedUpdateTargetCallback);
                }

            }
            else if (progressSlider != null)
            {
                progressSlider.value = currentShreddedUnits;
                UpdateProgressVoxelTarget();
            }

            OnProgressChanged?.Invoke(currentShreddedUnits, totalBlockUnitsInLevel);

            if (totalBlockUnitsInLevel > 0 && currentShreddedUnits >= totalBlockUnitsInLevel - .0001f && !levelCompletedTriggered)
            {
                levelCompletedTriggered = true;
                
                // Complete remaining DOValue animation then trigger OnLevelCompleted
                if (sliderFillTween != null && sliderFillTween.IsActive())
                {
                    cachedTriggerCompletedCallback ??= TriggerLevelCompleted;
                    sliderFillTween.OnComplete(cachedTriggerCompletedCallback);
                }
                else
                {
                    TriggerLevelCompleted();
                }
            }
        }

        /// <summary>
        /// When the fill crosses a configured milestone the bar punches harder
        /// and a shine sweeps along the filled part. Presentation only.
        /// </summary>
        private void TryPlayMilestoneFeedback(float normalizedProgress)
        {
            if (!hasTweenConfig)
                return;

            float[] milestones = tweenConfig.ProgressMilestones;
            if (milestones == null)
                return;

            bool crossed = false;
            while (nextMilestoneIndex < milestones.Length && normalizedProgress >= milestones[nextMilestoneIndex])
            {
                nextMilestoneIndex++;
                crossed = true;
            }

            if (!crossed || normalizedProgress >= 1f)
                return;

            if (progressSlider != null)
            {
                if (sliderPunchTween != null && sliderPunchTween.IsActive())
                    sliderPunchTween.Kill(true);

                float duration = tweenConfig.ProgressMilestonePunchDuration;
                sliderPunchTween = progressSlider.transform
                    .DOPunchScale(tweenConfig.ProgressMilestonePunchScale, duration, 1, 0f)
                    .SetLink(progressSlider.gameObject, LinkBehaviour.KillOnDisable)
                    .SetAutoKill(true);
                // Arrival pulses wait so they do not cut the milestone punch short.
                nextSliderPulseTime = Time.unscaledTime + duration;
            }

            progressSegmentedFillView?.PlayShine(
                normalizedProgress,
                tweenConfig.ProgressMilestoneShineDuration,
                tweenConfig.ProgressMilestoneShineWidth,
                tweenConfig.ProgressMilestoneShineStrength);
        }

        private void UpdateProgressVoxelTarget()
        {
            if (progressVoxelVfx != null)
                progressVoxelVfx.SetTargetPosition(GetTargetWorldPosition());
        }

        private void TriggerLevelCompleted()
        {
            if (completionPresentationFinished)
                return;

            completionPresentationFinished = true;
            OnLevelCompleted?.Invoke();
        }

        /// <summary>
        /// Counts actual authored board-block units only; backgrounds, voxel meshes,
        /// UI objects, and pools can never affect gameplay progress.
        /// </summary>
        private static int CountActiveBlockUnitsInScene()
        {
            int total = 0;
            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                PuzzlePiece piece = pieces[index];
                // Empty authored entries are invalid level data and cannot emit any
                // shredding progress. They must not make the level target unreachable.
                if (piece != null && !piece.IsBeingShredded && piece.HasRuntimeBlockCells)
                    total += piece.ProgressUnits;
            }
            return total;
        }

        private static int CountAuthoredPuzzlePieces(GravityLevelDefinition level)
        {
            if (level == null)
                return 0;

            int totalUnits = 0;
            int subdivisions = Mathf.Max(1, level.subdivisions);
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                if (piece == null || piece.cells == null)
                    continue;

                HashSet<Vector2Int> occupiedBoardBlocks = new HashSet<Vector2Int>();
                foreach (PieceCellDefinition cell in piece.cells)
                {
                    if (cell.type != PieceCellType.Block)
                        continue;

                    Vector2Int absolute = piece.origin + QuarterTurnUtility.Rotate(cell.localCell, piece.quarterTurns);
                    occupiedBoardBlocks.Add(new Vector2Int(
                        Mathf.FloorToInt((float)absolute.x / subdivisions),
                        Mathf.FloorToInt((float)absolute.y / subdivisions)));
                }

                totalUnits += occupiedBoardBlocks.Count;
            }

            return totalUnits;
        }

        private static Color Opaque(Color color) => new Color(color.r, color.g, color.b, 1f);

        private void OnDisable()
        {
            sliderFillTween?.Kill(false);
            sliderFillTween = null;
            sliderPunchTween?.Kill(false);
            sliderPunchTween = null;
            ReturnActiveUiFlightsToPool();
        }

        private void OnDestroy()
        {
            if (progressVoxelVfx != null)
            {
                progressVoxelVfx.OnProgressArrived -= HandleVfxProgressArrived;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
