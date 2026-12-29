using System;
using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Tutorial;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Presentation.VFX;
using GravityPuzzle.Presentation.Views;
using Unity.Profiling;
using UnityEngine;

namespace GravityPuzzle
{
    /// <summary>
    /// Handles input for every piece from one place. We raycast through whichever
    /// child collider was touched, then move the complete parent piece.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class PuzzleDragController : MonoBehaviour
    {
        [Tooltip("Dust puffed along a piece's bottom edge after a long grid fall. Optional.")]
        [SerializeField] private LandingDustParticleSystem landingDust;

        private Camera gameCamera;
        private PuzzlePiece selectedPiece;
        // Feedback-only selection for a movable member whose combined group
        // is locked by Ice. It never enters the Dragging lifecycle state.
        private PuzzlePiece frozenGroupFeedbackPiece;
        private PuzzlePiece gridReleasePresentationPiece;
        // A joined release commits one grid transaction, so its members must
        // share one presentation batch instead of some members snapping early.
        private readonly List<PuzzlePiece> gridReleasePresentationPieces = new List<PuzzlePiece>();
        private readonly List<Vector2> gridReleasePresentationTargets = new List<Vector2>();
        private int pendingGridReleasePresentationCount;
        // Pieces whose gravity landing is committed and whose fall is still
        // playing. Presentation bookkeeping only; a list keeps its order fixed.
        private readonly List<PuzzlePiece> gridFallingPieces = new List<PuzzlePiece>();
        private readonly List<PuzzlePiece> finishedGridFalls = new List<PuzzlePiece>();
        private readonly List<PuzzlePiece> selectedJointGroupPieces = new List<PuzzlePiece>();
        private struct HeldOffBoardVisualEntry
        {
            public PuzzlePiece Piece;
            public Vector2 TargetPosition;
            public float HoldStartTime;
        }

        // Moves committed by the last simulation resolve, played in commit order.
        private readonly List<GridGravityMove> resolvedGravityMoves = new List<GridGravityMove>();
        private readonly List<MapExitEvent> resolvedMapExits = new List<MapExitEvent>();
        private readonly List<GridGravityMove> coalescedGravityMoves = new List<GridGravityMove>();
        private readonly Dictionary<int, int> coalescedMoveIndexByPieceId = new Dictionary<int, int>(32);
        private readonly Dictionary<PuzzlePiece, MapExitEvent> pendingVisualMapExits = new Dictionary<PuzzlePiece, MapExitEvent>(16);
        private readonly List<PuzzlePiece> directMapExitPieces = new List<PuzzlePiece>(16);
        private readonly FallVisualFloorPlanner floorPlanner = new FallVisualFloorPlanner();
        private readonly List<FallVisualBody> floorPlanBodies = new List<FallVisualBody>(16);
        private readonly List<FallVisualFloor> floorPlanResults = new List<FallVisualFloor>(16);
        private readonly List<PuzzlePiece> floorPlanPieces = new List<PuzzlePiece>(16);
        private readonly List<PieceModel> floorPlanModels = new List<PieceModel>(16);
        private readonly List<PuzzlePiece> floorPlanGroupBuffer = new List<PuzzlePiece>(8);
        private readonly List<PuzzlePiece> fallGroupBuffer = new List<PuzzlePiece>(8);
        private readonly List<PuzzlePiece> siblingLookupBuffer = new List<PuzzlePiece>(8);
        private FloorPlanStackOrder floorPlanStackOrder;
        private readonly List<HeldOffBoardVisualEntry> pendingOffBoardSettlingHolds = new List<HeldOffBoardVisualEntry>(8);
        private readonly List<PuzzlePiece> settlingHoldGroupBuffer = new List<PuzzlePiece>(8);
        private readonly List<PuzzlePiece> finishFallGroupBuffer = new List<PuzzlePiece>(8);
        private readonly List<PuzzlePiece> finishFallBatch = new List<PuzzlePiece>(16);
        private const float MaxOffBoardVisualWaitSeconds = 2.5f;
        // Former combined partners shown attached to the member leaving the map.
        private readonly LeavingPartnerRidePresenter leavingPartnerRides = new LeavingPartnerRidePresenter();
        // Release-snap members whose gravity landing differs from their snap
        // target; they fall on from the snap target once the snap ends.
        private readonly List<PuzzlePiece> releaseFollowUpFalls = new List<PuzzlePiece>();
        private readonly List<PuzzlePiece> captureSelectedGroupBuffer = new List<PuzzlePiece>();
        private readonly List<PuzzlePiece> completionJointGroupBuffer = new List<PuzzlePiece>();
        private readonly List<GridCoordinate> landingContactCellsBuffer = new List<GridCoordinate>(32);
        private readonly List<Vector2> landingSegmentEdgesBuffer = new List<Vector2>(16);
        private readonly HashSet<int> fallCapColumns = new HashSet<int>();
        private readonly List<PuzzlePiece> gravityGroupPieces = new List<PuzzlePiece>();
        private readonly List<PuzzlePiece> pendingSettleAssertions = new List<PuzzlePiece>();
        private readonly HashSet<int> settleCheckBlockedColumns = new HashSet<int>();
        private DragSessionState dragSession;
        // Held piece resting on the floor over an open shredder lane: a sustained
        // downward push ends the drag as a normal release (presentation input policy).
        private DragExitPushState exitPushState;
        private bool exitPushReleaseRequested;
        private MapExitResolver heldExitQuery;
        private PrototypeBoard heldExitQueryBoard;
        // Released pieces left off the canonical lattice because every snap
        // candidate was blocked at release time. Each gravity tick retries the
        // snap until the transient blocker clears.
        private readonly List<PuzzlePiece> pendingCanonicalResettlePieces = new List<PuzzlePiece>();
        private readonly List<PuzzlePiece> resettleGroupBuffer = new List<PuzzlePiece>();
        private readonly List<PuzzlePiece> selectionResetGroupBuffer = new List<PuzzlePiece>();
        private readonly List<string> lockedRopeIdsBuffer = new List<string>(PieceDefinition.MaxRopeScissorCount);
        private readonly HashSet<PuzzlePiece> lockedUnlockTargetsBuffer = new HashSet<PuzzlePiece>();
        private float nextLockedTapFeedbackTime;
        // Pointer-driven drag target at pick-up. Compared with the final target
        // to tell a blocked drag attempt from a tap or a real move.
        private Vector2 grabOffset;
        // Pointer motion is consumed once per input frame. Keeping it as a
        // delta prevents a rejected move from turning into a later path seek.
        private Vector2 dragTarget;
        private Vector2 dragStartTarget;
        private Vector2 pendingDragIntent;
        // Input that has not yet crossed a fine-grid cell. This is presentation
        // state only; grid anchors remain the sole gameplay authority.
        private Vector2 fineDragRemainder;
        private Vector2 lastResolvedDragPosition;
        private bool hasLastResolvedDragPosition;
        private int activeFingerId = -1;
        private const float FallSweepWorldEpsilon = .001f;
        private const float FallSweepRowEpsilon = .01f;
        public static PuzzleDragController Instance { get; private set; }
        public bool IsInteractingOrSettling =>
            selectedPiece != null || gridFallingPieces.Count > 0 || gridReleasePresentationPiece != null ||
            pendingOffBoardSettlingHolds.Count > 0 || leavingPartnerRides.Count > 0;
        public bool IsDraggingMovablePieceOrFalling =>
            (selectedPiece != null && selectedPieceIsMovable) ||
            gridFallingPieces.Count > 0 ||
            pendingOffBoardSettlingHolds.Count > 0 ||
            leavingPartnerRides.Count > 0 ||
            (gridReleasePresentationPiece != null && releaseFromMovableInteraction);
        public bool IsHoldingImmovablePiece =>
            (selectedPiece != null && !selectedPieceIsMovable) ||
            (gridReleasePresentationPiece != null && !releaseFromMovableInteraction);
        private bool selectedPieceIsMovable;
        private bool releaseFromMovableInteraction;
        private PrototypeBoard subscribedBoard;
        private bool inputLockedByGameState;
        private bool isAdvancingGravity;
        private bool hasPendingGravityWakeup;

        public static void WakeUpGravity()
        {
            if (Instance == null)
                return;

            Instance.hasPendingGravityWakeup = true;
            Instance.BindBoardEvents(PrototypeBoard.Active);
            if (Instance.isAdvancingGravity)
                return;

            Instance.FlushPendingGravityWakeup();
        }

        /// <summary>
        /// Clears grid fall and release bookkeeping when a piece is captured
        /// by the shredder. This does not snap position or force state to Placed,
        /// leaving full transform and lifecycle ownership to the shredder.
        /// </summary>
        public static void CancelGridFallForShredderCapture(PuzzlePiece piece)
        {
            if (piece == null)
                return;

            piece.GridFallView?.Cancel();

            if (Instance == null)
                return;

            bool removedFall = Instance.gridFallingPieces.Remove(piece);
            Instance.pendingVisualMapExits.Remove(piece);
            Instance.RemovePendingOffBoardSettlingHold(piece);
            Instance.leavingPartnerRides.Remove(piece);
            Instance.pendingSettleAssertions.Remove(piece);
            Instance.CancelGridReleasePresentationIfContains(piece);
            if (removedFall && Instance.pendingSettleAssertions.Count > 0)
                Instance.hasPendingGravityWakeup = true;
        }

        /// <summary>
        /// Transfers a currently falling piece to a targeted gameplay action.
        /// Grid gravity commits its destination before the fall tween finishes,
        /// therefore the tween and its controller bookkeeping must be stopped
        /// together before Hammer or Rocket takes transform ownership.
        /// </summary>
        public static void CancelGridFallForTargetedAction(PuzzlePiece piece)
        {
            if (piece == null)
                return;

            piece.GridFallView?.Cancel();

            // Tween yarıda kesildi; görsel pozisyonu modelin gerçek anchor'ına
            // anında sabitle, aksi halde parça ara bir noktada asılı kalır.
            if (Instance != null &&
                PrototypeBoard.Active != null &&
                PrototypeBoard.Active.TryGetPieceModel(piece, out var model))
            {
                GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
                if (level != null && piece.Body != null)
                {
                    GridCoordinate pivot = new GridCoordinate(
                        model.Anchor.X - model.PivotOffset.X,
                        model.Anchor.Y - model.PivotOffset.Y);
                    Vector2 correctedPosition = GravityLevelGridCoordinates.FineCellToWorld(level, pivot);
                    piece.SetGridPresentationPosition(correctedPosition);
                }
            }

            if (Instance == null)
                return;

            bool removedFall = Instance.gridFallingPieces.Remove(piece);
            Instance.pendingVisualMapExits.Remove(piece);
            Instance.RemovePendingOffBoardSettlingHold(piece);
            Instance.leavingPartnerRides.Remove(piece);
            Instance.pendingSettleAssertions.Remove(piece);
            Instance.CancelGridReleasePresentationIfContains(piece);
            if (removedFall && Instance.pendingSettleAssertions.Count > 0)
                Instance.hasPendingGravityWakeup = true;
        }

        /// <summary>
        /// Converts pointer screen coordinates using the controller's cached
        /// gameplay camera. Targeting tools must use this instead of resolving
        /// Camera.main independently on every tap.
        /// </summary>
        public static bool TryScreenToBoardWorld(Vector2 screenPosition, out Vector2 worldPosition)
        {
            worldPosition = default;
            if (Instance == null || Instance.gameCamera == null)
                return false;

            Camera camera = Instance.gameCamera;
            Vector3 screenPoint = new Vector3(
                screenPosition.x,
                screenPosition.y,
                -camera.transform.position.z);
            worldPosition = camera.ScreenToWorldPoint(screenPoint);
            return true;
        }

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            gameCamera = PrototypeBootstrap.SceneCamera;
            if (gameCamera == null)
                Debug.LogError("[PuzzleDrag] No gameplay camera is configured on Runtime Piece Factory Bootstrap.", this);
        }

        private void OnEnable()
        {
            BindBoardEvents(PrototypeBoard.Active);
        }

        private void OnDisable()
        {
            ClearInputSelection();
            CancelGridReleasePresentation();
            leavingPartnerRides.Clear();
            BindBoardEvents(null);
            pendingSettleAssertions.Clear();
            settleCheckBlockedColumns.Clear();

            if (Instance == this)
                Instance = null;
        }

        private static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("Gravity.DragController.Update");
        private static readonly ProfilerMarker FixedUpdateMarker = new ProfilerMarker("Gravity.DragController.FixedUpdate");
        private static readonly ProfilerMarker InputMarker = new ProfilerMarker("Gravity.DragController.Input");
        private static readonly ProfilerMarker SelectMarker = new ProfilerMarker("Gravity.DragController.Select");
        private static readonly ProfilerMarker ReleaseMarker = new ProfilerMarker("Gravity.DragController.Release");
        private static readonly ProfilerMarker GridMoveMarker = new ProfilerMarker("Gravity.DragController.GridMove");
        private static readonly ProfilerMarker GravityAdvanceMarker = new ProfilerMarker("Gravity.DragController.GravityAdvance");
        private static readonly ProfilerMarker ResolveSimulationMarker = new ProfilerMarker("Gravity.DragController.ResolveSim");
        private static readonly ProfilerMarker PlayMovesMarker = new ProfilerMarker("Gravity.DragController.PlayMoves");

        private void Update()
        {
            using (UpdateMarker.Auto())
                TickUpdate();
        }

        private void FixedUpdate()
        {
            using (FixedUpdateMarker.Auto())
                TickFixedUpdate();
        }

        // After tweens and Rigidbody interpolation, so a rider matches the leaving
        // body exactly as it is drawn this frame.
        private void LateUpdate()
        {
            if (leavingPartnerRides.Count > 0)
                AdvanceLeavingPartnerRides();
        }

        private void TickUpdate()
        {
            BindBoardEvents(PrototypeBoard.Active);

            if (inputLockedByGameState)
            {
                if (selectedPiece != null)
                {
                    CommitDragEnd(allowDropFeedback: false, allowGravityAdvance: false);
                    activeFingerId = -1;
                }
                else
                {
                    ClearInputSelection();
                }
                return;
            }

            if (BoosterFirstUseTutorialRuntime.Gate != null &&
                BoosterFirstUseTutorialRuntime.Gate.BlocksBoardDrag)
            {
                if (selectedPiece != null)
                {
                    CommitDragEnd(allowDropFeedback: false, allowGravityAdvance: true);
                    activeFingerId = -1;
                }
                else
                {
                    ClearInputSelection();
                }
                return;
            }

            // The shredder can capture a piece while it is still held. Drop the
            // drag controller's reference immediately so it cannot move the
            // piece again or queue a release snap during the shred animation.
            if (selectedPiece != null && selectedPiece.IsShredderInteractionLocked)
            {
                ClearInputSelection();
            }

            if (HammerBooster.IsTargeting || RocketBooster.IsTargeting)
            {
                if (selectedPiece != null)
                {
                    CommitDragEnd(allowDropFeedback: false, allowGravityAdvance: true);
                    activeFingerId = -1;
                }
                return;
            }

            if (LevelTimerUI.IsGameOver)
            {
                if (selectedPiece != null)
                {
                    CommitDragEnd(allowDropFeedback: false, allowGravityAdvance: false);
                    activeFingerId = -1;
                }
                return;
            }

            if (subscribedBoard != null && subscribedBoard.IsDragPaused)
            {
                if (selectedPiece != null)
                {
                    CommitDragEnd(allowDropFeedback: false, allowGravityAdvance: true);
                    activeFingerId = -1;
                }
                return;
            }

            using (InputMarker.Auto())
            {
                if (Input.touchCount > 0)
                    ProcessTouchInput();
                else
                    ProcessMouseInput();
            }

            // A held piece consumes only this frame's pointer motion. The grid
            // validates each fine-grid step while presentation retains the
            // safe fractional remainder between those steps. When a drag step
            // clears support under another piece, start gravity on this frame
            // instead of waiting for drag release or the next physics step.
            if (selectedPiece != null && !selectedPiece.IsShredderInteractionLocked)
            {
                if (TryMoveSelectedPieceOnGrid(selectedPiece, ConsumeDragIntent(), out bool committedGridStep) &&
                    committedGridStep &&
                    hasPendingGravityWakeup)
                {
                    FlushPendingGravityWakeup();
                }

                if (exitPushReleaseRequested)
                {
                    exitPushReleaseRequested = false;
                    ReleasePiece();
                    activeFingerId = -1;
                }
            }
        }

        private void BindBoardEvents(PrototypeBoard nextBoard)
        {
            if (subscribedBoard == nextBoard)
                return;

            if (subscribedBoard != null)
            {
                subscribedBoard.GameStateChanged -= HandleGameStateChanged;
                subscribedBoard.BoardOccupancyChanged -= HandleBoardOccupancyChanged;
                subscribedBoard.EntranceInputLockChanged -= HandleEntranceInputLockChanged;
                subscribedBoard.RevealAreaOpening -= HandleRevealAreaOpening;
            }

            subscribedBoard = nextBoard;
            inputLockedByGameState = IsGameplayInteractionLocked(subscribedBoard);
            hasPendingGravityWakeup = nextBoard != null && !inputLockedByGameState;

            if (subscribedBoard != null)
            {
                subscribedBoard.GameStateChanged += HandleGameStateChanged;
                subscribedBoard.BoardOccupancyChanged += HandleBoardOccupancyChanged;
                subscribedBoard.EntranceInputLockChanged += HandleEntranceInputLockChanged;
                subscribedBoard.RevealAreaOpening += HandleRevealAreaOpening;
            }
        }

        private void HandleEntranceInputLockChanged(bool locked)
        {
            inputLockedByGameState = IsGameplayInteractionLocked(subscribedBoard);
            if (!inputLockedByGameState)
                hasPendingGravityWakeup = true;
        }

        private void HandleRevealAreaOpening(Rect worldRect)
        {
            if (landingDust != null)
                landingDust.EmitAreaOpening(worldRect);
        }

        private void HandleBoardOccupancyChanged()
        {
            if (!isAdvancingGravity)
                hasPendingGravityWakeup = true;
        }

        private void HandleGameStateChanged(GameState previousState, GameState nextState)
        {
            inputLockedByGameState = IsGameplayInteractionLocked(subscribedBoard);

            if (inputLockedByGameState)
                StopGameplayPresentation();
            else
                hasPendingGravityWakeup = true;
        }

        private static bool IsGameplayInteractionLocked(PrototypeBoard board)
        {
            return board == null || !board.IsLevelRunning || board.IsEntranceInputLocked;
        }

        // Result and bootstrap states have no gameplay owner. Clear every
        // input/gravity presentation owned by this controller together so an
        // old drag or fall tween cannot continue after the board has reached
        // a terminal state.
        private void StopGameplayPresentation()
        {
            if (selectedPiece != null)
            {
                CommitDragEnd(allowDropFeedback: false, allowGravityAdvance: false);
                activeFingerId = -1;
            }

            ClearInputSelection();
            HammerBooster.CancelActiveSelection();
            RocketBooster.CancelActiveSelection();
            resolvedGravityMoves.Clear();
            resolvedMapExits.Clear();
            coalescedGravityMoves.Clear();
            coalescedMoveIndexByPieceId.Clear();
            pendingVisualMapExits.Clear();
            directMapExitPieces.Clear();
            ClearFloorPlanBodies();
            pendingOffBoardSettlingHolds.Clear();
            leavingPartnerRides.Clear();
            releaseFollowUpFalls.Clear();

            for (int index = 0; index < gridFallingPieces.Count; index++)
                gridFallingPieces[index]?.GridFallView?.Cancel();
            gridFallingPieces.Clear();
            pendingSettleAssertions.Clear();
            pendingCanonicalResettlePieces.Clear();
            resettleGroupBuffer.Clear();
            settleCheckBlockedColumns.Clear();
            captureSelectedGroupBuffer.Clear();
            completionJointGroupBuffer.Clear();
            hasPendingGravityWakeup = false;

            CancelGridReleasePresentation();

        }

        private void ClearInputSelection()
        {
            PrototypeBoard board = PrototypeBoard.Active;
            if (selectedPiece != null)
            {
                board?.CollectJointGroupPieces(selectedPiece, selectionResetGroupBuffer);
                for (int index = 0; index < selectionResetGroupBuffer.Count; index++)
                    selectionResetGroupBuffer[index]?.SetSelected(false);
                selectionResetGroupBuffer.Clear();
            }

            ClearFrozenGroupFeedback();
            ResetDragSelectionState();
            activeFingerId = -1;
        }

        private void ResetDragSelectionState()
        {
            selectedPiece = null;
            selectedPieceIsMovable = false;
            hasLastResolvedDragPosition = false;
            dragSession.Reset();
            exitPushState.Reset();
            exitPushReleaseRequested = false;
            pendingDragIntent = Vector2.zero;
            fineDragRemainder = Vector2.zero;
        }

        private void SyncFineDragRemainderFromSession()
        {
            fineDragRemainder = new Vector2(
                dragSession.RemainderTicksX / (float)DragSessionState.FixedScale,
                dragSession.RemainderTicksY / (float)DragSessionState.FixedScale);
        }

        private void BeginCommittedOffBoardFreefall(
            PuzzlePiece piece,
            MapExitEvent exitEvent,
            float handoffSpeed)
        {
            if (piece == null)
                return;

            BlockShredder shredder = BlockShredder.Instance;
            IReadOnlyList<ShredderCatchZone> zones = ShredderCatchZone.ActiveZones;
            if (shredder == null || zones.Count == 0)
                return;

            PrototypeBoard board = PrototypeBoard.Active;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            ShredderCatchZone targetZone = null;
            if (board != null && board.BoardSnapshot != null && level != null &&
                board.BoardSnapshot.TryGetPiece(exitEvent.PieceId, out PieceModel model) &&
                model.LocalCells.Count > 0)
            {
                Vector2 sampleWorld = GravityLevelGridCoordinates.FineCellToWorld(
                    level,
                    exitEvent.ExitAnchor.Offset(model.LocalCells[0]));
                for (int zoneIndex = 0; zoneIndex < zones.Count; zoneIndex++)
                {
                    ShredderCatchZone candidate = zones[zoneIndex];
                    if (candidate != null && sampleWorld.x >= candidate.LeftX && sampleWorld.x <= candidate.RightX)
                    {
                        targetZone = candidate;
                        break;
                    }
                }
            }

            if (targetZone == null)
            {
                for (int zoneIndex = 0; zoneIndex < zones.Count; zoneIndex++)
                {
                    if (zones[zoneIndex] != null)
                    {
                        targetZone = zones[zoneIndex];
                        break;
                    }
                }
            }

            if (targetZone == null)
                return;

            if (shredder.BeginCommittedOpenFreefall(piece, targetZone, handoffSpeed) && selectedPiece == piece)
            {
                selectedPiece = null;
                activeFingerId = -1;
            }
        }

        // Presentation only. Plans the lowest visual centre of every falling piece so it
        // never passes through a lower fall, a held or snapping piece, or an off-board
        // body, and combined members move as one rigid body (FallVisualFloorPlanner).
        private void UpdateFallingVisualFloors()
        {
            if (gridFallingPieces.Count == 0)
                return;

            PrototypeBoard board = PrototypeBoard.Active;
            LevelBoardSnapshot snapshot = board != null ? board.BoardSnapshot : null;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (snapshot == null || level == null)
                return;

            ClearFloorPlanBodies();
            BlockShredder shredder = BlockShredder.Instance;
            for (int index = 0; index < gridFallingPieces.Count; index++)
            {
                PuzzlePiece falling = gridFallingPieces[index];
                if (falling != null && falling.GridFallView != null && falling.GridFallView.IsAnimating)
                    TryAddFloorPlanBody(board, snapshot, level, shredder, falling, isFalling: true);
            }

            if (floorPlanBodies.Count == 0)
                return;

            // Pieces that are not falling but still show above their committed cells are floors too.
            for (int index = 0; index < pendingOffBoardSettlingHolds.Count; index++)
                TryAddFloorPlanBody(board, snapshot, level, shredder, pendingOffBoardSettlingHolds[index].Piece, isFalling: false);
            for (int index = 0; index < leavingPartnerRides.Count; index++)
                TryAddFloorPlanBody(board, snapshot, level, shredder, leavingPartnerRides.GetRider(index), isFalling: false);
            // A release snap may still rise to its target; what falls onto it stops above that pose.
            for (int index = 0; index < gridReleasePresentationPieces.Count; index++)
            {
                TryAddFloorPlanBody(
                    board,
                    snapshot,
                    level,
                    shredder,
                    gridReleasePresentationPieces[index],
                    isFalling: false,
                    risingToCenterY: gridReleasePresentationTargets[index].y);
            }

            floorPlanStackOrder ??= new FloorPlanStackOrder(floorPlanModels);
            floorPlanStackOrder.FineCellSize = 1f / Mathf.Max(1, level.subdivisions);
            floorPlanner.Plan(floorPlanBodies, floorPlanStackOrder, floorPlanResults);
            for (int index = 0; index < floorPlanBodies.Count; index++)
            {
                if (!floorPlanBodies[index].IsFalling)
                    continue;

                PieceGridFallView view = floorPlanPieces[index].GridFallView;
                FallVisualFloor floor = floorPlanResults[index];
                if (floor.HasFloor)
                    view.SetVisualFloorCenterY(floor.CenterY, canEndOnFloor: floor.IsOffBoard);
                else
                    view.ClearVisualFloor();
            }

            ClearFloorPlanBodies();
        }

        private void ClearFloorPlanBodies()
        {
            floorPlanBodies.Clear();
            floorPlanPieces.Clear();
            floorPlanModels.Clear();
            floorPlanResults.Clear();
        }

        private void TryAddFloorPlanBody(
            PrototypeBoard board,
            LevelBoardSnapshot snapshot,
            GravityLevelDefinition level,
            BlockShredder shredder,
            PuzzlePiece piece,
            bool isFalling,
            float risingToCenterY = float.NegativeInfinity)
        {
            if (piece == null || floorPlanPieces.Contains(piece) ||
                !snapshot.TryGetPiece(piece.SourcePieceId, out PieceModel model))
            {
                return;
            }

            float offBoardLift = float.NegativeInfinity;
            if (isFalling && shredder != null &&
                shredder.TryGetLiftAboveOffBoard(level, model, piece, out float lift))
            {
                offBoardLift = lift;
            }

            board.CollectJointGroupPieces(piece, floorPlanGroupBuffer);
            int groupId = piece.SourcePieceId;
            for (int index = 0; index < floorPlanGroupBuffer.Count; index++)
            {
                PuzzlePiece member = floorPlanGroupBuffer[index];
                if (member != null && member.SourcePieceId < groupId)
                    groupId = member.SourcePieceId;
            }

            floorPlanGroupBuffer.Clear();
            floorPlanBodies.Add(new FallVisualBody
            {
                GroupId = groupId,
                IsFalling = isFalling,
                CenterY = Mathf.Max(piece.transform.position.y, risingToCenterY),
                TargetCenterY = AnchorToWorld(level, model, model.Anchor).y,
                Speed = isFalling ? piece.GridFallView.CurrentFallSpeed : 0f,
                OffBoardLift = offBoardLift,
            });
            floorPlanPieces.Add(piece);
            floorPlanModels.Add(model);
        }

        private sealed class FloorPlanStackOrder : IFallStackOrder
        {
            private readonly List<PieceModel> models;

            public FloorPlanStackOrder(List<PieceModel> models)
            {
                this.models = models;
            }

            public float FineCellSize { get; set; }

            public bool TryGetGapAbove(int upperIndex, int lowerIndex, out float gap)
            {
                bool isAbove = CommittedColumnOrder.TryGetFreeRows(
                    models[upperIndex],
                    models[lowerIndex],
                    out int freeRows);
                gap = isAbove ? freeRows * FineCellSize : 0f;
                return isAbove;
            }
        }

        private bool ShouldHoldSettledPieceAboveOffBoard(
            PrototypeBoard board,
            PuzzlePiece piece,
            out Vector2 targetPosition)
        {
            targetPosition = default;
            BlockShredder shredder = BlockShredder.Instance;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (board == null || board.BoardSnapshot == null || piece == null ||
                shredder == null || !shredder.HasActiveOffBoardPieces || level == null ||
                !board.TryGetPieceModel(piece, out PieceModel model))
            {
                return false;
            }

            targetPosition = AnchorToWorld(level, model, model.Anchor);
            return piece.transform.position.y > targetPosition.y + 0.001f &&
                   GetGroupLiftAboveOffBoard(board, level, shredder, piece) > 0.001f;
        }

        // Every member of a combined block is held by the largest lift any member needs,
        // so the block settles as one body.
        private float GetGroupLiftAboveOffBoard(
            PrototypeBoard board,
            GravityLevelDefinition level,
            BlockShredder shredder,
            PuzzlePiece piece)
        {
            float lift = 0f;
            board.CollectJointGroupPieces(piece, settlingHoldGroupBuffer);
            for (int index = 0; index < settlingHoldGroupBuffer.Count; index++)
            {
                PuzzlePiece member = settlingHoldGroupBuffer[index];
                if (board.TryGetPieceModel(member, out PieceModel model) &&
                    shredder.TryGetLiftAboveOffBoard(level, model, member, out float memberLift))
                {
                    lift = Mathf.Max(lift, memberLift);
                }
            }

            settlingHoldGroupBuffer.Clear();
            return lift;
        }

        private void AddOrRefreshOffBoardSettlingHold(PuzzlePiece piece, Vector2 targetPosition)
        {
            if (piece == null)
                return;

            for (int index = 0; index < pendingOffBoardSettlingHolds.Count; index++)
            {
                if (pendingOffBoardSettlingHolds[index].Piece != piece)
                    continue;

                HeldOffBoardVisualEntry updated = pendingOffBoardSettlingHolds[index];
                updated.TargetPosition = targetPosition;
                pendingOffBoardSettlingHolds[index] = updated;
                return;
            }

            pendingOffBoardSettlingHolds.Add(new HeldOffBoardVisualEntry
            {
                Piece = piece,
                TargetPosition = targetPosition,
                HoldStartTime = Time.time,
            });
        }

        private bool RemovePendingOffBoardSettlingHold(PuzzlePiece piece)
        {
            if (piece == null || pendingOffBoardSettlingHolds.Count == 0)
                return false;

            for (int index = pendingOffBoardSettlingHolds.Count - 1; index >= 0; index--)
            {
                if (pendingOffBoardSettlingHolds[index].Piece != piece)
                    continue;

                pendingOffBoardSettlingHolds.RemoveAt(index);
                return true;
            }

            return false;
        }

        private void AdvancePendingOffBoardSettlingHolds()
        {
            if (pendingOffBoardSettlingHolds.Count == 0)
                return;

            PrototypeBoard board = PrototypeBoard.Active;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            BlockShredder shredder = BlockShredder.Instance;
            float now = Time.time;

            for (int index = pendingOffBoardSettlingHolds.Count - 1; index >= 0; index--)
            {
                HeldOffBoardVisualEntry entry = pendingOffBoardSettlingHolds[index];
                PuzzlePiece piece = entry.Piece;
                if (piece == null || piece.IsShredderInteractionLocked || piece.IsSelected)
                {
                    pendingOffBoardSettlingHolds.RemoveAt(index);
                    continue;
                }

                bool timedOut = now - entry.HoldStartTime >= MaxOffBoardVisualWaitSeconds;
                float minCenterY = entry.TargetPosition.y;
                if (!timedOut &&
                    shredder != null &&
                    shredder.HasActiveOffBoardPieces &&
                    board != null &&
                    board.BoardSnapshot != null &&
                    level != null)
                {
                    minCenterY = entry.TargetPosition.y + GetGroupLiftAboveOffBoard(board, level, shredder, piece);
                }

                if (!timedOut && minCenterY > entry.TargetPosition.y + 0.001f)
                {
                    Vector2 nextPos = new Vector2(entry.TargetPosition.x, Mathf.Min(piece.transform.position.y, minCenterY));
                    piece.SetGridPresentationPosition(nextPos);
                    continue;
                }

                pendingOffBoardSettlingHolds.RemoveAt(index);
                piece.SetGridPresentationPosition(entry.TargetPosition);
            }
        }

        private static bool ContainsPieceReference(IReadOnlyList<PuzzlePiece> list, PuzzlePiece target)
        {
            for (int index = 0; index < list.Count; index++)
            {
                if (list[index] == target)
                    return true;
            }

            return false;
        }

        private void FlushPendingGravityWakeup()
        {
            if (inputLockedByGameState || isAdvancingGravity)
                return;

            hasPendingGravityWakeup = false;
            AdvanceGridGravityPresentation();
        }

        private void TickFixedUpdate()
        {
            if (inputLockedByGameState)
                return;

            UpdateFallingVisualFloors();
            AdvancePendingOffBoardSettlingHolds();

            if (hasPendingGravityWakeup)
                FlushPendingGravityWakeup();
            else if (HasStaleGravityPresentation())
                AdvanceGridGravityPresentation();
        }

        // A tween killed without its completion callback (for example by
        // KillOnDisable) leaves bookkeeping behind; clear it on the next step.
        private bool HasStaleGravityPresentation()
        {
            if (gridReleasePresentationPiece != null && !IsGridReleasePresentationAnimating())
                return true;

            for (int index = 0; index < gridFallingPieces.Count; index++)
            {
                PuzzlePiece piece = gridFallingPieces[index];
                if (piece == null || piece.GridFallView == null || !piece.GridFallView.IsAnimating)
                    return true;
            }

            return false;
        }

        private bool AdvanceGridGravityPresentation()
        {
            if (isAdvancingGravity)
                return gridFallingPieces.Count > 0;

            using (GravityAdvanceMarker.Auto())
            {
                isAdvancingGravity = true;
                try
                {
                    if (gridReleasePresentationPiece != null && !IsGridReleasePresentationAnimating())
                        FinishGridReleasePresentation();

                    RemoveFinishedGridFalls();

                    PrototypeBoard activeBoard = PrototypeBoard.Active;
                    LevelBoardSnapshot snapshot = activeBoard != null
                        ? activeBoard.BoardSnapshot
                        : null;
                    if (snapshot == null)
                        return gridFallingPieces.Count > 0;

                    TryResettlePendingCanonicalPieces(activeBoard);

                    resolvedGravityMoves.Clear();
                    resolvedMapExits.Clear();
                    using (ResolveSimulationMarker.Auto())
                        activeBoard.TryResolveSimulation(resolvedGravityMoves, resolvedMapExits);

                    bool startedAny;
                    using (PlayMovesMarker.Auto())
                        startedAny = PlayResolvedGravityMoves(snapshot);

                    if (startedAny && selectedPiece != null)
                        ClampSelectedDragPresentationToLegalCells();

                    FlushPendingCanonicalSettleAssertions(activeBoard, snapshot);
                    return startedAny || gridFallingPieces.Count > 0;
                }
                finally
                {
                    isAdvancingGravity = false;
                }
            }
        }

        private void SeedPieceGroupColumnsIntoSet(
            PrototypeBoard board,
            LevelBoardSnapshot snapshot,
            PuzzlePiece piece,
            HashSet<int> targetColumns)
        {
            if (piece == null || targetColumns == null)
                return;

            board.CollectJointGroupPieces(piece, gravityGroupPieces);
            if (gravityGroupPieces.Count == 0)
            {
                AddPieceColumnsToSet(snapshot, piece.SourcePieceId, targetColumns);
                return;
            }

            for (int index = 0; index < gravityGroupPieces.Count; index++)
            {
                PuzzlePiece member = gravityGroupPieces[index];
                if (member != null)
                    AddPieceColumnsToSet(snapshot, member.SourcePieceId, targetColumns);
            }
        }

        private static void AddPieceColumnsToSet(
            LevelBoardSnapshot snapshot,
            int sourcePieceId,
            HashSet<int> targetColumns)
        {
            if (snapshot == null || targetColumns == null || !snapshot.TryGetPiece(sourcePieceId, out PieceModel model))
                return;

            for (int cellIndex = 0; cellIndex < model.LocalCells.Count; cellIndex++)
                targetColumns.Add(model.GetWorldCell(cellIndex).X);
        }

        // Plays the moves and map exits of the last resolve in commit order.
        // The grid already holds every landing/exit, so a skipped move only
        // skips its animation.
        private bool PlayResolvedGravityMoves(LevelBoardSnapshot snapshot)
        {
            if (resolvedGravityMoves.Count == 0 && resolvedMapExits.Count == 0)
                return false;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            directMapExitPieces.Clear();
            for (int index = 0; index < resolvedMapExits.Count; index++)
            {
                MapExitEvent exitEvent = resolvedMapExits[index];
                PuzzlePiece exitingPiece = FindActivePiece(exitEvent.PieceId);
                if (exitingPiece == null)
                    continue;

                pendingVisualMapExits[exitingPiece] = exitEvent;
                directMapExitPieces.Add(exitingPiece);
            }

            StartLeavingPartnerRides(level);
            CoalesceResolvedGravityMoves();
            bool playedAny = false;
            bool needsTransformSync = false;
            for (int index = 0; index < coalescedGravityMoves.Count; index++)
            {
                GridGravityMove move = coalescedGravityMoves[index];
                PuzzlePiece piece = FindActivePiece(move.PieceId);
                if (level == null || piece == null ||
                    (piece.IsShredderInteractionLocked && !pendingVisualMapExits.ContainsKey(piece)) ||
                    !snapshot.TryGetPiece(move.PieceId, out PieceModel model))
                {
                    continue;
                }

                directMapExitPieces.Remove(piece);

                // A release snap still playing ends at its snap target first;
                // its completion plays the fall from there.
                if (gridReleasePresentationPieces.Contains(piece))
                    continue;

                // The leaving partner carries it down; the ride's end plays what is left.
                if (leavingPartnerRides.IsDriven(piece))
                    continue;

                Vector2 targetPosition = AnchorToWorld(level, model, move.ToAnchor);
                PieceGridFallView view = piece.GridFallView;
                if (view == null || !view.CanPlay)
                {
                    piece.PrepareGridPresentationProfile();
                    piece.SetGridPresentationPosition(targetPosition);
                    if (pendingVisualMapExits.TryGetValue(piece, out MapExitEvent noViewExit))
                    {
                        pendingVisualMapExits.Remove(piece);
                        BeginCommittedOffBoardFreefall(piece, noViewExit, handoffSpeed: 0f);
                        playedAny = true;
                    }
                    continue;
                }

                // Consecutive falls of one piece merge: the running fall
                // extends to the new landing at its current speed.
                if (view.IsAnimating && gridFallingPieces.Contains(piece))
                {
                    PuzzlePiece fallingPiece = piece;
                    view.RetargetReleaseTo(targetPosition, () => CompleteGridGravityPresentation(fallingPiece));
                    playedAny = true;
                    continue;
                }

                bool wasSettlingHold = RemovePendingOffBoardSettlingHold(piece);
                if (!wasSettlingHold)
                {
                    piece.PrepareGridPresentationProfile();
                    // One Physics2D sync for the whole batch instead of one per piece.
                    piece.SetGridPresentationPosition(
                        AnchorToWorld(level, model, move.FromAnchor),
                        synchronizeTransforms: false);
                    needsTransformSync = true;
                }
                else if (piece.transform.position.y <= targetPosition.y + 0.001f)
                {
                    piece.PrepareGridPresentationProfile();
                    piece.SetGridPresentationPosition(targetPosition);
                    if (pendingVisualMapExits.TryGetValue(piece, out MapExitEvent directExit))
                    {
                        pendingVisualMapExits.Remove(piece);
                        BeginCommittedOffBoardFreefall(piece, directExit, handoffSpeed: 0f);
                        playedAny = true;
                    }
                    continue;
                }

                playedAny |= StartGridFall(piece, snapshot, model, targetPosition);
            }

            for (int index = 0; index < directMapExitPieces.Count; index++)
            {
                PuzzlePiece directPiece = directMapExitPieces[index];
                if (directPiece == null || gridReleasePresentationPieces.Contains(directPiece) ||
                    leavingPartnerRides.Contains(directPiece))
                    continue;

                if (gridFallingPieces.Contains(directPiece) &&
                    directPiece.GridFallView != null &&
                    directPiece.GridFallView.IsAnimating)
                {
                    continue;
                }

                if (pendingVisualMapExits.TryGetValue(directPiece, out MapExitEvent exitEvent))
                {
                    pendingVisualMapExits.Remove(directPiece);
                    if (level != null && snapshot.TryGetPiece(exitEvent.PieceId, out PieceModel exitModel))
                    {
                        Vector2 exitWorld = AnchorToWorld(level, exitModel, exitEvent.ExitAnchor);
                        if (!RemovePendingOffBoardSettlingHold(directPiece) &&
                            (Vector2)directPiece.transform.position != exitWorld)
                        {
                            directPiece.SetGridPresentationPosition(exitWorld);
                        }
                    }

                    BeginCommittedOffBoardFreefall(directPiece, exitEvent, handoffSpeed: 0f);
                    playedAny = true;
                }
            }

            directMapExitPieces.Clear();
            resolvedGravityMoves.Clear();
            resolvedMapExits.Clear();
            coalescedGravityMoves.Clear();
            coalescedMoveIndexByPieceId.Clear();
            if (needsTransformSync)
                Physics2D.SyncTransforms();
            UpdateFallingVisualFloors();
            return playedAny;
        }

        private void StartLeavingPartnerRides(GravityLevelDefinition level)
        {
            PrototypeBoard board = PrototypeBoard.Active;
            if (board == null || level == null)
                return;

            IReadOnlyList<DetachedJointPartner> detached = board.DetachedJointPartners;
            leavingPartnerRides.RecordDetached(detached);
            for (int index = 0; index < detached.Count; index++)
            {
                DetachedJointPartner partner = detached[index];
                PuzzlePiece rider = FindActivePiece(partner.RiderId);
                PuzzlePiece leader = FindActivePiece(partner.LeaderId);
                if (rider == null || leader == null)
                    continue;

                if (partner.WasJoined)
                {
                    BlockShredder.Instance?.KeepPartnersTogether(
                        leader,
                        rider,
                        new Vector2(partner.OffsetFromLeader.X, partner.OffsetFromLeader.Y) /
                        Mathf.Max(1, level.subdivisions));
                }

                leavingPartnerRides.TryStart(
                    board,
                    level,
                    rider,
                    leader,
                    partner.OffsetFromLeader.Y,
                    pendingVisualMapExits.ContainsKey(rider));
            }
        }

        // Presentation only: places every rider at its joint distance above the leaving
        // body, and hands it back to its normal fall or exit when the ride ends.
        private void AdvanceLeavingPartnerRides()
        {
            PrototypeBoard board = PrototypeBoard.Active;
            LevelBoardSnapshot snapshot = board != null ? board.BoardSnapshot : null;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (snapshot == null || level == null)
            {
                leavingPartnerRides.Clear();
                return;
            }

            for (int index = 0; index < leavingPartnerRides.Count; index++)
            {
                PuzzlePiece rider = leavingPartnerRides.GetRider(index);
                // A release snap moves both members to their snap pose first.
                if (rider != null && gridReleasePresentationPieces.Contains(rider))
                    continue;

                if (rider == null || !board.TryGetPieceModel(rider, out PieceModel model))
                {
                    leavingPartnerRides.RemoveAt(index--);
                    continue;
                }

                Vector2 committed = AnchorToWorld(level, model, model.Anchor);
                LeavingPartnerRideStep step = leavingPartnerRides.Step(
                    index,
                    board,
                    level,
                    committed.y,
                    pendingVisualMapExits,
                    out float shownY);
                if (step == LeavingPartnerRideStep.Dropped)
                {
                    leavingPartnerRides.RemoveAt(index--);
                    continue;
                }

                if (leavingPartnerRides.IsDriven(rider))
                {
                    RemovePendingOffBoardSettlingHold(rider);
                    if (gridFallingPieces.Remove(rider))
                        rider.GridFallView?.Cancel();
                }

                rider.SetGridPresentationPosition(new Vector2(committed.x, shownY), synchronizeTransforms: false);
                if (step != LeavingPartnerRideStep.Finished)
                    continue;

                leavingPartnerRides.RemoveAt(index--);
                FinishLeavingPartnerRide(rider, snapshot, model, committed);
            }
        }

        private void FinishLeavingPartnerRide(
            PuzzlePiece rider,
            LevelBoardSnapshot snapshot,
            PieceModel model,
            Vector2 committed)
        {
            // Its own fall is still running and reaches the committed cells by itself.
            if (gridFallingPieces.Contains(rider))
                return;

            if (pendingVisualMapExits.TryGetValue(rider, out MapExitEvent exitEvent))
            {
                pendingVisualMapExits.Remove(rider);
                BeginCommittedOffBoardFreefall(rider, exitEvent, handoffSpeed: 0f);
                return;
            }

            if (rider.transform.position.y > committed.y + FallSweepWorldEpsilon &&
                rider.GridFallView != null && rider.GridFallView.CanPlay)
            {
                StartGridFall(rider, snapshot, model, committed);
                return;
            }

            rider.SetGridPresentationPosition(committed);
        }

        private void CoalesceResolvedGravityMoves()
        {
            coalescedGravityMoves.Clear();
            coalescedMoveIndexByPieceId.Clear();
            for (int index = 0; index < resolvedGravityMoves.Count; index++)
            {
                GridGravityMove move = resolvedGravityMoves[index];
                if (coalescedMoveIndexByPieceId.TryGetValue(move.PieceId, out int existingIndex))
                {
                    GridGravityMove previous = coalescedGravityMoves[existingIndex];
                    coalescedGravityMoves[existingIndex] = new GridGravityMove(
                        move.PieceId,
                        previous.FromAnchor,
                        move.ToAnchor);
                }
                else
                {
                    coalescedMoveIndexByPieceId[move.PieceId] = coalescedGravityMoves.Count;
                    coalescedGravityMoves.Add(move);
                }
            }
        }

        private bool StartGridFall(
            PuzzlePiece piece,
            LevelBoardSnapshot snapshot,
            PieceModel model,
            Vector2 targetPosition)
        {
            PieceGridFallView view = piece.GridFallView;
            ResolveFallStartSpeedBounds(snapshot, piece, model, out float startSpeedCap, out float startSpeedFloor);
            bool settlingAboveReservation = IsSettlingAboveShredderReservation(snapshot, model);
            ApplyJointGroupStartParameters(snapshot, piece, ref startSpeedCap, ref startSpeedFloor, ref settlingAboveReservation);
            if (!gridFallingPieces.Contains(piece))
                gridFallingPieces.Add(piece);

            bool played = settlingAboveReservation
                ? view.PlayReleaseTo(
                    targetPosition,
                    () => CompleteGridGravityPresentation(piece),
                    startSpeedCap,
                    startSpeedFloor)
                : view.PlayFallTo(
                    targetPosition,
                    () => CompleteGridGravityPresentation(piece),
                    startSpeedCap,
                    startSpeedFloor);
            if (played)
                return true;

            gridFallingPieces.Remove(piece);
            piece.SetGridPresentationPosition(targetPosition);
            return false;
        }

        private bool IsJointGroupSibling(int pieceId, int otherPieceId)
        {
            PrototypeBoard board = PrototypeBoard.Active;
            if (board == null)
                return false;

            board.CollectJointGroupPieces(pieceId, siblingLookupBuffer);
            bool isSibling = false;
            for (int index = 0; index < siblingLookupBuffer.Count && !isSibling; index++)
            {
                PuzzlePiece member = siblingLookupBuffer[index];
                isSibling = member != null && member.SourcePieceId == otherPieceId;
            }

            siblingLookupBuffer.Clear();
            return isSibling;
        }

        // A combined block falls as one rigid body: every member starts with the
        // speed of a sibling that is already falling, and the group uses the release
        // start when any member settles above a shredder reservation. Otherwise
        // members with different neighbours would start at different speeds and
        // separate in mid-air.
        private void ApplyJointGroupStartParameters(
            LevelBoardSnapshot snapshot,
            PuzzlePiece piece,
            ref float startSpeedCap,
            ref float startSpeedFloor,
            ref bool settlingAboveReservation)
        {
            PrototypeBoard board = PrototypeBoard.Active;
            if (board == null)
                return;

            board.CollectJointGroupPieces(piece, fallGroupBuffer);
            if (fallGroupBuffer.Count <= 1)
                return;

            for (int index = 0; index < fallGroupBuffer.Count; index++)
            {
                PuzzlePiece member = fallGroupBuffer[index];
                if (member == null || member == piece)
                    continue;

                if (!settlingAboveReservation &&
                    snapshot.TryGetPiece(member.SourcePieceId, out PieceModel memberModel) &&
                    IsSettlingAboveShredderReservation(snapshot, memberModel))
                {
                    settlingAboveReservation = true;
                }

                if (member.GridFallView != null && member.GridFallView.IsAnimating &&
                    gridFallingPieces.Contains(member))
                {
                    float siblingSpeed = member.GridFallView.CurrentFallSpeed;
                    startSpeedCap = siblingSpeed;
                    startSpeedFloor = siblingSpeed;
                }
            }

            fallGroupBuffer.Clear();
        }

        /// <summary>
        /// Presentation only. Grid falls share one acceleration curve, so a
        /// fall that starts no faster than a fall below it in a shared column
        /// trails it, and one that starts no slower than a fall above it stays
        /// ahead of it. The cap wins when both apply.
        /// </summary>
        private void ResolveFallStartSpeedBounds(
            LevelBoardSnapshot snapshot,
            PuzzlePiece piece,
            PieceModel model,
            out float startSpeedCap,
            out float startSpeedFloor)
        {
            startSpeedCap = float.PositiveInfinity;
            startSpeedFloor = 0f;
            TweenConfig config = piece.GridFallView.Config;
            fallCapColumns.Clear();
            AddPieceColumnsToSet(snapshot, model.Id, fallCapColumns);
            for (int index = 0; index < gridFallingPieces.Count; index++)
            {
                PuzzlePiece other = gridFallingPieces[index];
                if (other == null || other == piece || other.GridFallView == null ||
                    !other.GridFallView.IsAnimating || other.GridFallView.Config != config ||
                    IsJointGroupSibling(model.Id, other.SourcePieceId) ||
                    !snapshot.TryGetPiece(other.SourcePieceId, out PieceModel otherModel) ||
                    !DoesPieceOverlapColumns(snapshot, otherModel.Id, fallCapColumns))
                {
                    continue;
                }

                float otherSpeed = other.GridFallView.CurrentFallSpeed;
                if (IsAboveInSharedColumn(other, otherModel, piece, model))
                    startSpeedFloor = Mathf.Max(startSpeedFloor, otherSpeed);
                else
                    startSpeedCap = Mathf.Min(startSpeedCap, otherSpeed);
            }
        }

        // Committed landings keep the vertical order of pieces in a column. Only pieces
        // hooked into each other are above and below at once; their visuals decide.
        private static bool IsAboveInSharedColumn(
            PuzzlePiece other,
            PieceModel otherModel,
            PuzzlePiece piece,
            PieceModel model)
        {
            bool isAbove = CommittedColumnOrder.TryGetFreeRows(otherModel, model, out _);
            if (!isAbove || !CommittedColumnOrder.TryGetFreeRows(model, otherModel, out _))
                return isAbove;

            return piece.TryGetActiveCellVerticalExtents(out float minY, out _) &&
                   other.TryGetActiveCellVerticalExtents(out float otherMinY, out _) &&
                   otherMinY > minY + 0.001f;
        }

        private static Vector2 AnchorToWorld(GravityLevelDefinition level, PieceModel model, GridCoordinate anchor)
        {
            GridCoordinate pivot = new GridCoordinate(
                anchor.X - model.PivotOffset.X,
                anchor.Y - model.PivotOffset.Y);
            return GravityLevelGridCoordinates.FineCellToWorld(level, pivot);
        }

        /// <summary>
        /// Visual priority: a dragged selection never waits for a fall. A fall
        /// whose remaining visual sweep crosses the selection's cells finishes
        /// at once at its committed landing.
        /// </summary>
        private void FinishFallsCrossingSelection(
            LevelBoardSnapshot snapshot,
            GravityLevelDefinition level)
        {
            if ((gridFallingPieces.Count == 0 && pendingOffBoardSettlingHolds.Count == 0 &&
                 leavingPartnerRides.Count == 0) ||
                snapshot == null || level == null)
                return;

            int subdivisions = Mathf.Max(1, level.subdivisions);
            for (int index = gridFallingPieces.Count - 1; index >= 0 && index < gridFallingPieces.Count; index--)
            {
                PuzzlePiece fallingPiece = gridFallingPieces[index];
                if (fallingPiece == null || fallingPiece.GridFallView == null ||
                    !fallingPiece.GridFallView.IsAnimating ||
                    !snapshot.TryGetPiece(fallingPiece.SourcePieceId, out PieceModel fallingModel))
                {
                    continue;
                }

                Vector2 targetPosition = AnchorToWorld(level, fallingModel, fallingModel.Anchor);
                float worldAboveTarget = Mathf.Max(0f, fallingPiece.transform.position.y - targetPosition.y);
                int extraRows = worldAboveTarget > FallSweepWorldEpsilon
                    ? Mathf.Max(0, Mathf.CeilToInt(worldAboveTarget * subdivisions - FallSweepRowEpsilon))
                    : 0;
                if (extraRows > 0 && DoesSelectionOverlapVerticalSweep(snapshot, fallingModel, extraRows))
                    FinishGroupFallNow(snapshot, fallingPiece);
            }

            for (int index = leavingPartnerRides.Count - 1; index >= 0; index--)
            {
                PuzzlePiece rider = leavingPartnerRides.GetRider(index);
                if (rider == null || !leavingPartnerRides.IsDriven(rider) ||
                    !snapshot.TryGetPiece(rider.SourcePieceId, out PieceModel riderModel))
                {
                    continue;
                }

                Vector2 committed = AnchorToWorld(level, riderModel, riderModel.Anchor);
                float worldAboveTarget = Mathf.Max(0f, rider.transform.position.y - committed.y);
                int extraRows = worldAboveTarget > FallSweepWorldEpsilon
                    ? Mathf.Max(0, Mathf.CeilToInt(worldAboveTarget * subdivisions - FallSweepRowEpsilon))
                    : 0;
                if (extraRows == 0 || !DoesSelectionOverlapVerticalSweep(snapshot, riderModel, extraRows))
                    continue;

                leavingPartnerRides.RemoveAt(index);
                rider.SetGridPresentationPosition(committed);
                FinishLeavingPartnerRide(rider, snapshot, riderModel, committed);
            }

            for (int index = pendingOffBoardSettlingHolds.Count - 1; index >= 0; index--)
            {
                HeldOffBoardVisualEntry held = pendingOffBoardSettlingHolds[index];
                if (held.Piece == null ||
                    !snapshot.TryGetPiece(held.Piece.SourcePieceId, out PieceModel heldModel))
                {
                    pendingOffBoardSettlingHolds.RemoveAt(index);
                    continue;
                }

                float worldAboveTarget = Mathf.Max(0f, held.Piece.transform.position.y - held.TargetPosition.y);
                int extraRows = worldAboveTarget > FallSweepWorldEpsilon
                    ? Mathf.Max(0, Mathf.CeilToInt(worldAboveTarget * subdivisions - FallSweepRowEpsilon))
                    : 0;
                if (extraRows > 0 && DoesSelectionOverlapVerticalSweep(snapshot, heldModel, extraRows))
                {
                    FinishGroupHoldNow(held.Piece);
                    // The group may have removed entries on both sides; rescan the rest.
                    index = pendingOffBoardSettlingHolds.Count;
                }
            }
        }

        // Held members of a combined block drop to their committed cells together.
        private void FinishGroupHoldNow(PuzzlePiece piece)
        {
            PrototypeBoard.Active?.CollectJointGroupPieces(piece, finishFallGroupBuffer);
            for (int index = pendingOffBoardSettlingHolds.Count - 1; index >= 0; index--)
            {
                HeldOffBoardVisualEntry held = pendingOffBoardSettlingHolds[index];
                if (held.Piece != piece && !finishFallGroupBuffer.Contains(held.Piece))
                    continue;

                pendingOffBoardSettlingHolds.RemoveAt(index);
                held.Piece?.SetGridPresentationPosition(held.TargetPosition);
            }

            finishFallGroupBuffer.Clear();
        }

        // A combined block lands as one body, so its falling members finish together. So does
        // every fall it lands on: a piece put on its landing at once would otherwise overtake
        // the ones still coming down below it.
        private void FinishGroupFallNow(LevelBoardSnapshot snapshot, PuzzlePiece piece)
        {
            PrototypeBoard board = PrototypeBoard.Active;
            finishFallBatch.Clear();
            finishFallBatch.Add(piece);
            for (int index = 0; index < finishFallBatch.Count; index++)
            {
                PuzzlePiece upper = finishFallBatch[index];
                board?.CollectJointGroupPieces(upper, finishFallGroupBuffer);
                snapshot.TryGetPiece(upper.SourcePieceId, out PieceModel upperModel);
                for (int fallIndex = 0; fallIndex < gridFallingPieces.Count; fallIndex++)
                {
                    PuzzlePiece other = gridFallingPieces[fallIndex];
                    if (other == null || finishFallBatch.Contains(other))
                        continue;

                    if (finishFallGroupBuffer.Contains(other) ||
                        (snapshot.TryGetPiece(other.SourcePieceId, out PieceModel otherModel) &&
                         CommittedColumnOrder.TryGetFreeRows(upperModel, otherModel, out _)))
                    {
                        finishFallBatch.Add(other);
                    }
                }
            }

            finishFallGroupBuffer.Clear();
            for (int index = finishFallBatch.Count - 1; index >= 0; index--)
            {
                if (gridFallingPieces.Contains(finishFallBatch[index]))
                    finishFallBatch[index].GridFallView?.FinishNow();
            }

            finishFallBatch.Clear();
        }

        private bool DoesSelectionOverlapVerticalSweep(
            LevelBoardSnapshot snapshot,
            PieceModel fallingModel,
            int extraRows)
        {
            for (int index = 0; index < selectedJointGroupPieces.Count; index++)
            {
                PuzzlePiece member = selectedJointGroupPieces[index];
                if (member != null &&
                    snapshot.TryGetPiece(member.SourcePieceId, out PieceModel memberModel) &&
                    DoesMovedModelOverlapVerticalSweep(memberModel, default, fallingModel, extraRows))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsSettlingAboveShredderReservation(
            LevelBoardSnapshot snapshot,
            PieceModel model)
        {
            if (snapshot == null || model == null)
                return false;

            GridCoordinate down = new GridCoordinate(0, -1);
            for (int index = 0; index < model.LocalCells.Count; index++)
            {
                GridCoordinate below = model.GetWorldCell(index).Offset(down);
                if (snapshot.Grid.GetCellState(below) != GridCellState.Reserved ||
                    !snapshot.Grid.TryGetOccupantId(below, out int occupantId) ||
                    !snapshot.TryGetPiece(occupantId, out PieceModel occupant))
                    continue;

                if (occupant.State == PieceState.HandoffToPhysics ||
                    occupant.State == PieceState.OpenFreefall ||
                    occupant.State == PieceState.Shredding)
                    return true;
            }

            return PrototypeBoard.Active != null &&
                   PrototypeBoard.Active.IsLandingSupportedByShredderReservation(model, model.Anchor);
        }

        private static PuzzlePiece FindActivePiece(int sourcePieceId)
        {
            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                PuzzlePiece piece = pieces[index];
                if (piece != null && piece.SourcePieceId == sourcePieceId)
                    return piece;
            }

            return null;
        }

        private void CompleteGridGravityPresentation(PuzzlePiece piece)
        {
            if (piece == null || !gridFallingPieces.Remove(piece))
                return;

            float handoffSpeed = piece.GridFallView != null
                ? piece.GridFallView.ConsumeHandoffSpeedThisFrame()
                : 0f;
            PrototypeBoard board = PrototypeBoard.Active;

            if (pendingVisualMapExits.TryGetValue(piece, out MapExitEvent exitEvent))
            {
                pendingVisualMapExits.Remove(piece);
                pendingSettleAssertions.Remove(piece);

                GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
                if (board != null && level != null &&
                    board.BoardSnapshot != null &&
                    board.BoardSnapshot.TryGetPiece(piece.SourcePieceId, out PieceModel exitModel))
                {
                    Vector2 targetPos = AnchorToWorld(level, exitModel, exitEvent.ExitAnchor);
                    if (piece.transform.position.y <= targetPos.y + 0.01f)
                        piece.SetGridPresentationPosition(targetPos);
                }

                BeginCommittedOffBoardFreefall(piece, exitEvent, handoffSpeed);
                AdvanceGridGravityPresentation();
                return;
            }

            // It only paused on the leaving partner's exit row; the ride takes it further down.
            if (leavingPartnerRides.Contains(piece))
            {
                AdvanceGridGravityPresentation();
                return;
            }

            if (ShouldHoldSettledPieceAboveOffBoard(board, piece, out Vector2 committedTarget))
            {
                AddOrRefreshOffBoardSettlingHold(piece, committedTarget);
                QueueCanonicalSettleAssertion(piece);
                PlayLandingFeedback(piece);
                return;
            }

            SnapPieceToCommittedGridPosition(piece);
            QueueCanonicalSettleAssertion(piece);

            // When a combined block lands together, wait until every sibling in the
            // same fall batch finishes its tween before waking follow-up presentation.
            if (HasFallingJointPartner(board, piece))
            {
                hasPendingGravityWakeup = true;
                PlayLandingFeedback(piece);
                return;
            }

            PlayLandingFeedback(piece);
            AdvanceGridGravityPresentation();
        }

        // Presentation only: dust and landing cue for a piece that came to rest
        // after a gravity fall. Landing on a frozen Ice block plays IceBlockHit
        // instead of the normal landing thud. A piece the shredder just captured
        // keeps falling, so none.
        private void PlayLandingFeedback(PuzzlePiece piece)
        {
            if (piece == null || piece.IsShredderInteractionLocked || piece.IsSelected ||
                piece.GridFallView == null || piece.GridFallView.IsAnimating)
            {
                return;
            }

            float fallDrop = piece.GridFallView.LastFallDrop;
            int groupCellCount = Mathf.Max(1, piece.CollisionCellCount);
            bool isCombined = false;
            bool hasFallingPartner = false;
            bool landedOnFrozenIce = false;

            PrototypeBoard board = PrototypeBoard.Active;
            if (board != null)
            {
                board.CollectJointGroupPieces(piece, completionJointGroupBuffer);
                isCombined = completionJointGroupBuffer.Count > 1;
                if (isCombined)
                {
                    groupCellCount = 0;
                    for (int index = 0; index < completionJointGroupBuffer.Count; index++)
                    {
                        PuzzlePiece member = completionJointGroupBuffer[index];
                        if (member == null)
                            continue;

                        groupCellCount += Mathf.Max(1, member.CollisionCellCount);
                        if (member.GridFallView != null)
                            fallDrop = Mathf.Max(fallDrop, member.GridFallView.LastFallDrop);
                        if (member != piece && gridFallingPieces.Contains(member))
                            hasFallingPartner = true;
                    }
                }

                if (!hasFallingPartner)
                {
                    landedOnFrozenIce = isCombined
                        ? DoesLandingRestOnFrozenIceBlock(board, piece, completionJointGroupBuffer)
                        : DoesLandingRestOnFrozenIceBlock(board, piece);
                }

                completionJointGroupBuffer.Clear();
            }

            if (hasFallingPartner)
                return;

            ShakeForHeavyLanding(groupCellCount, fallDrop);
            bool playedIceHit = landedOnFrozenIce &&
                                SoundFeedbackRuntime.TryPlayIceBlockHit(groupCellCount, fallDrop);

            // A combined block's members would puff from their inner edges too.
            if (isCombined)
                return;

            if (!piece.CanEmitLandingDust(fallDrop))
                return;

            if (!playedIceHit)
                SoundFeedbackRuntime.PieceLanded(piece.CollisionCellCount);

            if (landingDust == null)
                return;

            if (TryCollectGridLandingEdges(board, piece, landingSegmentEdgesBuffer))
            {
                for (int index = 0; index + 1 < landingSegmentEdgesBuffer.Count; index += 2)
                    landingDust.EmitLanding(landingSegmentEdgesBuffer[index], landingSegmentEdgesBuffer[index + 1]);
                landingSegmentEdgesBuffer.Clear();
                return;
            }

            if (piece.TryGetLandingEdge(fallDrop, out Vector2 bottomLeft, out Vector2 bottomRight))
                landingDust.EmitLanding(bottomLeft, bottomRight);
        }

        // Never during a drag: the finger's world position comes from the camera.
        // Never over another shake: a stronger impact keeps the screen.
        private void ShakeForHeavyLanding(int cellCount, float fallDrop)
        {
            LandingDustConfig config = landingDust != null ? landingDust.Config : null;
            if (config == null || selectedPiece != null ||
                cellCount < config.HeavyLandingMinCells ||
                fallDrop < config.HeavyLandingMinFallDistance ||
                CameraShake.IsPlaying(gameCamera))
                return;

            CameraShake.Play(
                gameCamera,
                config.HeavyLandingShakeDuration,
                new Vector3(0f, config.HeavyLandingShakeStrength, 0f),
                config.HeavyLandingShakeVibrato,
                0f);
        }

        /// <summary>
        /// True when at least one supporting grid cell directly beneath the settled
        /// piece (or settled combined group) belongs to a visible frozen Ice block.
        /// </summary>
        public static bool DoesLandingRestOnFrozenIceBlock(
            PrototypeBoard board,
            PuzzlePiece singlePiece,
            IReadOnlyList<PuzzlePiece> groupPieces = null)
        {
            if (board == null || board.BoardSnapshot == null || board.BoardSnapshot.Grid == null)
                return false;

            bool useGroup = groupPieces != null && groupPieces.Count > 0;
            int memberCount = useGroup ? groupPieces.Count : (singlePiece != null ? 1 : 0);
            if (memberCount == 0)
                return false;

            GravityBoardGrid grid = board.BoardSnapshot.Grid;
            GridCoordinate down = new GridCoordinate(0, -1);
            int lastCheckedOccupantId = int.MinValue;

            for (int memberIndex = 0; memberIndex < memberCount; memberIndex++)
            {
                PuzzlePiece member = useGroup ? groupPieces[memberIndex] : singlePiece;
                if (member == null || !board.TryGetPieceModel(member, out PieceModel model) ||
                    !model.IsOnBoard || model.LocalCells == null)
                {
                    continue;
                }

                for (int cellIndex = 0; cellIndex < model.LocalCells.Count; cellIndex++)
                {
                    GridCoordinate below = model.GetWorldCell(cellIndex).Offset(down);
                    if (!grid.TryGetOccupantId(below, out int belowOccupantId) ||
                        belowOccupantId == model.Id ||
                        belowOccupantId == lastCheckedOccupantId)
                    {
                        continue;
                    }

                    if (useGroup && ContainsGroupMemberId(groupPieces, belowOccupantId))
                        continue;

                    lastCheckedOccupantId = belowOccupantId;
                    PuzzlePiece belowPiece = FindActivePiece(belowOccupantId);
                    if (belowPiece != null &&
                        belowPiece.IsFrozen &&
                        !board.IsPieceInBoxOrElevatorForHint(belowPiece))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool ContainsGroupMemberId(IReadOnlyList<PuzzlePiece> groupPieces, int sourcePieceId)
        {
            for (int index = 0; index < groupPieces.Count; index++)
            {
                PuzzlePiece member = groupPieces[index];
                if (member != null && member.SourcePieceId == sourcePieceId)
                    return true;
            }

            return false;
        }

        private bool TryCollectGridLandingEdges(
            PrototypeBoard board,
            PuzzlePiece piece,
            List<Vector2> segmentPairs)
        {
            segmentPairs.Clear();
            landingContactCellsBuffer.Clear();
            if (board == null || board.BoardSnapshot == null || board.BoardSnapshot.Grid == null)
                return false;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null || !board.TryGetPieceModel(piece, out PieceModel model) ||
                model.LocalCells == null || model.LocalCells.Count == 0)
            {
                return false;
            }

            GravityBoardGrid grid = board.BoardSnapshot.Grid;
            GridCoordinate down = new GridCoordinate(0, -1);
            for (int index = 0; index < model.LocalCells.Count; index++)
            {
                GridCoordinate cell = model.GetWorldCell(index);
                GridCoordinate below = cell.Offset(down);
                if (grid.TryGetOccupantId(below, out int belowOccupantId) && belowOccupantId == model.Id)
                    continue;

                if (grid.GetCellState(below) != GridCellState.Empty)
                    landingContactCellsBuffer.Add(cell);
            }

            if (landingContactCellsBuffer.Count == 0)
                return false;

            // Insertion sort by (Y, X) without allocating a delegate/array.
            for (int i = 1; i < landingContactCellsBuffer.Count; i++)
            {
                GridCoordinate key = landingContactCellsBuffer[i];
                int j = i - 1;
                while (j >= 0 &&
                       (landingContactCellsBuffer[j].Y > key.Y ||
                        (landingContactCellsBuffer[j].Y == key.Y && landingContactCellsBuffer[j].X > key.X)))
                {
                    landingContactCellsBuffer[j + 1] = landingContactCellsBuffer[j];
                    j--;
                }
                landingContactCellsBuffer[j + 1] = key;
            }

            float halfCell = .5f / Mathf.Max(1, level.subdivisions);
            int runStartIndex = 0;
            while (runStartIndex < landingContactCellsBuffer.Count)
            {
                GridCoordinate runStart = landingContactCellsBuffer[runStartIndex];
                GridCoordinate runEnd = runStart;
                int cursor = runStartIndex + 1;
                while (cursor < landingContactCellsBuffer.Count)
                {
                    GridCoordinate next = landingContactCellsBuffer[cursor];
                    if (next.Y != runEnd.Y || next.X != runEnd.X + 1)
                        break;

                    runEnd = next;
                    cursor++;
                }

                Vector2 leftCenter = GravityLevelGridCoordinates.FineCellToWorld(level, runStart);
                Vector2 rightCenter = GravityLevelGridCoordinates.FineCellToWorld(level, runEnd);
                float edgeY = leftCenter.y - halfCell;
                segmentPairs.Add(new Vector2(leftCenter.x - halfCell, edgeY));
                segmentPairs.Add(new Vector2(rightCenter.x + halfCell, edgeY));
                runStartIndex = cursor;
            }

            landingContactCellsBuffer.Clear();
            return segmentPairs.Count >= 2;
        }

        private bool HasFallingJointPartner(PrototypeBoard board, PuzzlePiece piece)
        {
            if (board == null || piece == null || gridFallingPieces.Count == 0)
                return false;

            completionJointGroupBuffer.Clear();
            board.CollectJointGroupPieces(piece, completionJointGroupBuffer);
            for (int index = 0; index < completionJointGroupBuffer.Count; index++)
            {
                PuzzlePiece partner = completionJointGroupBuffer[index];
                if (partner != null && partner != piece && gridFallingPieces.Contains(partner))
                {
                    completionJointGroupBuffer.Clear();
                    return true;
                }
            }

            completionJointGroupBuffer.Clear();
            return false;
        }

        private static void SnapPieceToCommittedGridPosition(PuzzlePiece piece)
        {
            PrototypeBoard board = PrototypeBoard.Active;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (piece == null || piece.Body == null || board == null || level == null ||
                !board.TryGetPieceModel(piece, out PieceModel model))
                return;

            GridCoordinate pivot = new GridCoordinate(
                model.Anchor.X - model.PivotOffset.X,
                model.Anchor.Y - model.PivotOffset.Y);
            piece.SetGridPresentationPosition(
                GravityLevelGridCoordinates.FineCellToWorld(level, pivot));
        }

        private void RemoveFinishedGridFalls()
        {
            if (gridFallingPieces.Count == 0)
                return;

            finishedGridFalls.Clear();
            for (int index = gridFallingPieces.Count - 1; index >= 0; index--)
            {
                PuzzlePiece piece = gridFallingPieces[index];
                if (piece == null)
                    gridFallingPieces.RemoveAt(index);
                else if (piece.GridFallView == null || !piece.GridFallView.IsAnimating)
                    finishedGridFalls.Add(piece);
            }

            for (int index = 0; index < finishedGridFalls.Count; index++)
                CompleteGridGravityPresentation(finishedGridFalls[index]);
        }

        private bool TryMoveSelectedPieceOnGrid(PuzzlePiece piece, Vector2 dragIntent)
        {
            return TryMoveSelectedPieceOnGrid(piece, dragIntent, out _);
        }

        // A selected piece keeps its dynamic occupancy in the grid while held so falling
        // pieces cannot enter its footprint. Each accepted fine-grid step commits a new
        // legal anchor; the remaining safe fractional motion is presentation only.
        private bool TryMoveSelectedPieceOnGrid(
            PuzzlePiece piece,
            Vector2 dragIntent,
            out bool committedGridStep)
        {
            using (GridMoveMarker.Auto())
            {
                committedGridStep = false;
                if (piece == null || piece.Body == null || !dragSession.HasStartAnchor ||
                    !TryGetSnapshotPiece(piece, out LevelBoardSnapshot snapshot, out PieceModel model))
                {
                    return false;
                }

                GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
                PrototypeBoard board = PrototypeBoard.Active;
                if (level == null || board == null)
                    return false;

                int alignmentStride = AlignmentStride(level);
                board.CollectJointGroupPieces(piece, selectedJointGroupPieces);
                bool isCombined = selectedJointGroupPieces.Count > 1;
                long deltaTicksX = DragSessionState.FineUnitsToFixedTicks((double)dragIntent.x * level.subdivisions);
                long deltaTicksY = DragSessionState.FineUnitsToFixedTicks((double)dragIntent.y * level.subdivisions);

                // Readiness is read before this frame's move so a flick that only
                // arrives at the floor this frame does not count as a push.
                bool exitReadyBeforeMove = deltaTicksY < 0 &&
                                           IsAnyGroupMemberReadyToExit(board, snapshot, piece, model);

                if (!board.TryApplyDragDeltaFixed(
                        piece,
                        alignmentStride,
                        deltaTicksX,
                        deltaTicksY,
                        ref dragSession,
                        out committedGridStep))
                {
                    return false;
                }

                TrackExitPush(piece, exitReadyBeforeMove, deltaTicksY);

                if (committedGridStep)
                {
                    selectedPieceIsMovable = true;
                    board.StartTimer();
                    board.NotifyPlayerActivity();
                    FinishFallsCrossingSelection(snapshot, level);
                }

                SyncFineDragRemainderFromSession();
                ApplySelectedPiecePresentationOffset(level, snapshot, piece, model, isCombined, fineDragRemainder);
                return true;
            }
        }

        // A held combined block can leave through any member that rests on the floor
        // over an open shredder lane, unless a partner is held up (ADR-012).
        private bool IsAnyGroupMemberReadyToExit(
            PrototypeBoard board,
            LevelBoardSnapshot snapshot,
            PuzzlePiece heldPiece,
            PieceModel heldModel)
        {
            MapExitResolver query = ResolveHeldExitQuery(board);
            if (IsMemberReadyToExit(query, board, snapshot, heldModel))
                return true;

            for (int index = 0; index < selectedJointGroupPieces.Count; index++)
            {
                PuzzlePiece member = selectedJointGroupPieces[index];
                if (member != null && member != heldPiece &&
                    snapshot.TryGetPiece(member.SourcePieceId, out PieceModel memberModel) &&
                    IsMemberReadyToExit(query, board, snapshot, memberModel))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsMemberReadyToExit(
            MapExitResolver query,
            PrototypeBoard board,
            LevelBoardSnapshot snapshot,
            PieceModel model)
        {
            return model.GetLowestWorldCellY() == 0 &&
                   query.IsExitEligibleWhileHeld(snapshot, board.PieceJointGraph, model);
        }

        private MapExitResolver ResolveHeldExitQuery(PrototypeBoard board)
        {
            if (heldExitQuery == null || heldExitQueryBoard != board)
            {
                heldExitQuery = new MapExitResolver(new GravityPuzzle.Gameplay.Input.HeldPieceExitRules(board));
                heldExitQueryBoard = board;
            }

            return heldExitQuery;
        }

        private void TrackExitPush(PuzzlePiece piece, bool exitReadyBeforeMove, long deltaTicksY)
        {
            if (deltaTicksY == 0)
                return;

            TweenConfig config = piece.GridFallView != null ? piece.GridFallView.Config : null;
            if (config == null)
                return;

            long thresholdTicks = DragSessionState.FineUnitsToFixedTicks(config.DragExitPushFineCells);
            if (exitPushState.Accumulate(exitReadyBeforeMove, deltaTicksY, thresholdTicks))
                exitPushReleaseRequested = true;
        }

        private void ApplySelectedPiecePresentationOffset(
            GravityLevelDefinition level,
            LevelBoardSnapshot snapshot,
            PuzzlePiece piece,
            PieceModel model,
            bool isCombined,
            Vector2 offset)
        {
            GridCoordinate selectedPivot = new GridCoordinate(
                model.Anchor.X - model.PivotOffset.X,
                model.Anchor.Y - model.PivotOffset.Y);
            Vector2 selectedGridPosition = GravityLevelGridCoordinates.FineCellToWorld(level, selectedPivot);
            Vector2 selectedPresentationOffset = offset / level.subdivisions;
            Vector2 selectedPresentationPosition = selectedGridPosition + selectedPresentationOffset;
            piece.SetGridPresentationPosition(selectedPresentationPosition, synchronizeTransforms: false);

            for (int groupIndex = 0; groupIndex < selectedJointGroupPieces.Count; groupIndex++)
            {
                PuzzlePiece groupPiece = selectedJointGroupPieces[groupIndex];
                if (groupPiece == null || groupPiece == piece || groupPiece.Body == null ||
                    !snapshot.TryGetPiece(groupPiece.SourcePieceId, out PieceModel groupModel))
                {
                    continue;
                }

                GridCoordinate groupPivot = new GridCoordinate(
                    groupModel.Anchor.X - groupModel.PivotOffset.X,
                    groupModel.Anchor.Y - groupModel.PivotOffset.Y);
                Vector2 groupPosition = GravityLevelGridCoordinates.FineCellToWorld(level, groupPivot);
                groupPiece.SetGridPresentationPosition(
                    groupPosition + selectedPresentationOffset,
                    synchronizeTransforms: false);
            }

            lastResolvedDragPosition = selectedPresentationPosition;
            hasLastResolvedDragPosition = true;
            if (isCombined)
                Physics2D.SyncTransforms();
        }

        private void ClampSelectedDragPresentationToLegalCells()
        {
            if (selectedPiece == null || selectedPiece.Body == null || !dragSession.HasStartAnchor)
                return;

            if (dragSession.RemainderTicksX == 0 && dragSession.RemainderTicksY == 0)
                return;

            if (!TryGetSnapshotPiece(selectedPiece, out LevelBoardSnapshot snapshot, out PieceModel model))
                return;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            PrototypeBoard board = PrototypeBoard.Active;
            if (level == null || board == null)
                return;

            if (!board.ClampDragRemainderToLegalCells(selectedPiece, ref dragSession))
                return;

            board.CollectJointGroupPieces(selectedPiece, selectedJointGroupPieces);
            SyncFineDragRemainderFromSession();
            ApplySelectedPiecePresentationOffset(
                level,
                snapshot,
                selectedPiece,
                model,
                selectedJointGroupPieces.Count > 1,
                fineDragRemainder);
        }

        // Retained for deterministic controller tests and release handling;
        // production Update supplies the fresh pointer delta explicitly.
        private bool TryMoveSelectedPieceOnGrid(PuzzlePiece piece)
        {
            return TryMoveSelectedPieceOnGrid(piece, ConsumeDragIntent());
        }

        private static bool DoesMovedModelOverlapVerticalSweep(
            PieceModel movingModel,
            GridCoordinate delta,
            PieceModel fallingModel,
            int extraRows)
        {
            if (movingModel == null || fallingModel == null)
                return false;

            GridCoordinate movingAnchor = movingModel.Anchor.Offset(delta);
            for (int mIndex = 0; mIndex < movingModel.LocalCells.Count; mIndex++)
            {
                GridCoordinate movingCell = movingAnchor.Offset(movingModel.LocalCells[mIndex]);
                for (int fIndex = 0; fIndex < fallingModel.LocalCells.Count; fIndex++)
                {
                    GridCoordinate fallingCell = fallingModel.GetWorldCell(fIndex);
                    if (movingCell.X == fallingCell.X &&
                        movingCell.Y >= fallingCell.Y &&
                        movingCell.Y <= fallingCell.Y + extraRows)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryGetSnapshotPiece(
            PuzzlePiece piece,
            out LevelBoardSnapshot snapshot,
            out PieceModel model)
        {
            snapshot = null;
            model = null;

            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (activeBoard == null)
                return false;

            snapshot = activeBoard.BoardSnapshot;
            return activeBoard.TryGetPieceModel(piece, out model);
        }

        private void UpdateDragTarget(Vector2 nextTarget)
        {
            pendingDragIntent += nextTarget - dragTarget;
            dragTarget = nextTarget;
        }

        private Vector2 ConsumeDragIntent()
        {
            Vector2 intent = pendingDragIntent;
            pendingDragIntent = Vector2.zero;
            return intent;
        }

        private void ProcessTouchInput()
        {
            if (selectedPiece == null)
            {
                Touch touch = Input.GetTouch(0);
                if (touch.phase == TouchPhase.Began)
                {
                    ClearFrozenGroupFeedback();
                    activeFingerId = touch.fingerId;
                    TrySelectPiece(PointerWorldPosition(touch.position));
                }
                else if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                {
                    ClearFrozenGroupFeedback();
                    activeFingerId = -1;
                }
                return;
            }

            if (!TryFindActiveTouch(out Touch activeTouch))
            {
                ReleasePiece();
                activeFingerId = -1;
                return;
            }

            if (activeTouch.phase == TouchPhase.Ended || activeTouch.phase == TouchPhase.Canceled)
            {
                UpdateDragTarget(PointerWorldPosition(activeTouch.position) + grabOffset);
                ReleasePiece();
                activeFingerId = -1;
                return;
            }

            UpdateDragTarget(PointerWorldPosition(activeTouch.position) + grabOffset);
        }

        private void ProcessMouseInput()
        {
            bool mouseDown = Input.GetMouseButtonDown(0);
            bool mouseUp = Input.GetMouseButtonUp(0);
            bool mouseHeld = Input.GetMouseButton(0);

            if (selectedPiece == null && !mouseDown)
            {
                if (mouseUp)
                    ClearFrozenGroupFeedback();
                return;
            }

            Vector2 pointer = PointerWorldPosition(Input.mousePosition);

            if (mouseDown)
            {
                ClearFrozenGroupFeedback();
                TrySelectPiece(pointer);
            }

            if (selectedPiece != null && (mouseHeld || mouseUp))
                UpdateDragTarget(pointer + grabOffset);

            if (selectedPiece != null && mouseUp)
                ReleasePiece();
        }

        private bool TryFindActiveTouch(out Touch activeTouch)
        {
            if (activeFingerId < 0)
            {
                activeTouch = default;
                return false;
            }

            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.fingerId == activeFingerId)
                {
                    activeTouch = touch;
                    return true;
                }
            }

            activeTouch = default;
            return false;
        }

        private void TrySelectPiece(Vector2 pointerPosition)
        {
            using (SelectMarker.Auto())
            {
                TrySelectPieceInternal(pointerPosition);
            }
        }

        private void TrySelectPieceInternal(Vector2 pointerPosition)
        {
            // Grid selection is not a physics query. The occupied cell is the
            // authoritative answer, so overlapping visuals, pins, and
            // off-board freefall colliders cannot steal a drag.
            PuzzlePiece piece = TryResolveGridPieceAt(pointerPosition);

            if (piece == null)
                return;

            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (activeBoard == null)
                return;

            if (!activeBoard.CanBeginPieceInteraction(piece))
            {
                HandleBlockedPieceSelection(activeBoard, piece);
                return;
            }

            // The grid removes the held piece while it is being dragged. Retain
            // its last committed anchor so an invalid release can return to a
            // known legal board position without asking physics to decide.
            bool hasStartAnchor =
                TryGetSnapshotPiece(piece, out _, out PieceModel selectedModel) &&
                selectedModel.IsOnBoard;
            GridCoordinate startAnchor = hasStartAnchor ? selectedModel.Anchor : default;

            // Evaluate movability while the piece is still Placed; TryBeginPieceDrag
            // transitions it to Dragging, which HasValidIdleHintMove treats as ineligible.
            bool pieceHasValidMove = activeBoard.HasValidIdleHintMove(piece);

            // A grid-owned selection is only valid after its transition to
            // Dragging succeeds. Keep the piece logically on the board and occupied.
            if (PrototypeBoard.Active == null || !PrototypeBoard.Active.TryBeginPieceDrag(piece))
                return;

            dragSession.Begin(selectedModel != null ? selectedModel.Id : 0, startAnchor, hasStartAnchor);
            exitPushState.Reset();
            exitPushReleaseRequested = false;

            Rigidbody2D body = piece.Body;
            selectedPiece = piece;
            selectedPieceIsMovable = pieceHasValidMove;
            if (selectedPieceIsMovable)
            {
                activeBoard.StartTimer();
                activeBoard.NotifyPlayerActivity();
            }
            // One pulse per pick-up. Pulsing from the per-frame drag path ran a
            // native vibrator call every frame on Android and stalled the drag.
            HapticFeedbackRuntime.PieceSelected();
            PrototypeBoard.Active.CollectJointGroupPieces(piece, selectedJointGroupPieces);
            // A piece grabbed mid-fall or mid-snap shows its committed cells at
            // once; the visual gap is never replayed as grid movement.
            for (int groupIndex = 0; groupIndex < selectedJointGroupPieces.Count; groupIndex++)
            {
                PuzzlePiece groupPiece = selectedJointGroupPieces[groupIndex];
                if (groupPiece == null || groupPiece.Body == null)
                    continue;

                groupPiece.PrepareGridPresentationProfile();
                TakeGridPresentationOwnershipForDrag(groupPiece);
                if (TryGetCommittedGridPresentationPosition(groupPiece, out Vector2 committedPosition))
                    groupPiece.SetGridPresentationPosition(committedPosition, synchronizeTransforms: false);
            }
            if (selectedJointGroupPieces.Count > 0)
                Physics2D.SyncTransforms();
            if (selectedJointGroupPieces.Count > 1)
                AssignGroupLiftPivot(selectedJointGroupPieces);
            for (int groupIndex = 0; groupIndex < selectedJointGroupPieces.Count; groupIndex++)
            {
                PuzzlePiece groupPiece = selectedJointGroupPieces[groupIndex];
                if (groupPiece != null && groupPiece.Body != null)
                    groupPiece.SetSelected(true);
            }

            dragTarget = body.position;
            pendingDragIntent = Vector2.zero;
            SyncFineDragRemainderFromSession();
            if (hasStartAnchor)
            {
                PrototypeBoard.Active.TryRecordCanonicalDragAnchor(
                    piece,
                    dragSession.StartAnchor,
                    AlignmentStride(GravityLevelRuntime.FindLevelToPlay()),
                    ref dragSession);
            }
            lastResolvedDragPosition = body.position;
            hasLastResolvedDragPosition = true;

            grabOffset = body.position - pointerPosition;
            dragTarget = body.position;
            dragStartTarget = dragTarget;
            pendingDragIntent = Vector2.zero;
            lastResolvedDragPosition = body.position;
        }

        /// <summary>
        /// A combined group lifts about its shared centre so its members grow
        /// as one shape. Members move rigidly while dragged, so a pivot taken
        /// in each member's local space stays valid for the whole drag.
        /// </summary>
        private static void AssignGroupLiftPivot(List<PuzzlePiece> groupPieces)
        {
            bool hasBounds = false;
            Bounds groupBounds = default;
            for (int index = 0; index < groupPieces.Count; index++)
            {
                PuzzlePiece groupPiece = groupPieces[index];
                if (groupPiece == null || !groupPiece.TryGetPresentationWorldBounds(out Bounds pieceBounds))
                    continue;

                if (hasBounds)
                {
                    groupBounds.Encapsulate(pieceBounds);
                }
                else
                {
                    groupBounds = pieceBounds;
                    hasBounds = true;
                }
            }

            if (!hasBounds)
                return;

            for (int index = 0; index < groupPieces.Count; index++)
                groupPieces[index]?.SetLiftPivotWorld(groupBounds.center);
        }

        private static PuzzlePiece TryResolveGridPieceAt(Vector2 worldPosition)
        {
            PrototypeBoard board = PrototypeBoard.Active;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (board == null || level == null || board.BoardSnapshot == null)
                return null;

            GridCoordinate coordinate = GravityLevelGridCoordinates.WorldToFineCell(level, worldPosition);
            if (!board.BoardSnapshot.Grid.TryGetOccupantId(coordinate, out int pieceId))
                return null;

            return FindActivePiece(pieceId);
        }

        private void HandleBlockedPieceSelection(PrototypeBoard board, PuzzlePiece piece)
        {
            if (board == null || piece == null)
                return;

            ShowFrozenGroupFeedbackIfNeeded(board, piece);

            if (!board.TryGetPieceModel(piece, out PieceModel tappedModel) ||
                (tappedModel.State != PieceState.Placed && tappedModel.State != PieceState.Dragging) ||
                board.IsPieceInBoxOrElevatorForHint(piece))
            {
                return;
            }

            board.CollectJointGroupPieces(piece, selectedJointGroupPieces);
            bool hasLockedMember = piece.IsMovementLocked;
            bool hasFrozenMember = piece.IsFrozen;
            bool hasRopeLockedMember = !piece.IsFrozen && piece.IsRopeLocked;
            for (int index = 0; index < selectedJointGroupPieces.Count; index++)
            {
                PuzzlePiece member = selectedJointGroupPieces[index];
                if (member == null || !member.IsMovementLocked)
                    continue;

                hasLockedMember = true;
                if (member.IsFrozen)
                    hasFrozenMember = true;
                else if (member.IsRopeLocked)
                    hasRopeLockedMember = true;
            }

            if (!hasLockedMember)
                return;

            // Tapping a frozen/roped block is a real player action: the first one
            // starts the level timer even though no drag begins.
            board.StartTimer();
            board.NotifyPlayerActivity();

            TweenConfig tweenConfig = piece.GridFallView != null ? piece.GridFallView.Config : null;
            float cooldown = tweenConfig != null ? tweenConfig.LockedTapCooldownSeconds : .5f;
            float now = Time.unscaledTime;
            if (now < nextLockedTapFeedbackTime)
                return;
            nextLockedTapFeedbackTime = now + cooldown;

            HapticFeedbackRuntime.InvalidDrop();
            bool playIceTap = piece.IsMovementLocked ? piece.IsFrozen : hasFrozenMember;
            bool playRopeTap = !playIceTap && (piece.IsMovementLocked ? piece.IsRopeLocked : hasRopeLockedMember);
            if (playIceTap)
                SoundFeedbackRuntime.IcePieceTapped();
            else if (playRopeTap)
                SoundFeedbackRuntime.RopePieceTapped();
            else
                SoundFeedbackRuntime.LockedPieceTapped();

            if (selectedJointGroupPieces.Count == 0)
                selectedJointGroupPieces.Add(piece);

            lockedUnlockTargetsBuffer.Clear();
            for (int index = 0; index < selectedJointGroupPieces.Count; index++)
            {
                PuzzlePiece member = selectedJointGroupPieces[index];
                if (member == null || !member.IsMovementLocked)
                    continue;

                member.PlayRejectShake();
                if (member.IsFrozen)
                    member.PlayLockedCounterFeedback();

                if (member.IsKeyLocked && !string.IsNullOrEmpty(member.KeyLinkId))
                    CollectMatchingKeyPieces(board, member, lockedUnlockTargetsBuffer);

                if (member.IsRopeLocked)
                    CollectMatchingScissorPieces(board, member, lockedUnlockTargetsBuffer);
            }

            foreach (PuzzlePiece unlockTarget in lockedUnlockTargetsBuffer)
                unlockTarget?.PlayUnlockSourcePulse(tweenConfig);
            lockedUnlockTargetsBuffer.Clear();
        }

        /// <summary>
        /// Only visible board unlock sources (not frozen under Ice, inside a Box or
        /// Elevator, or already leaving to the shredder) may pulse when tapping a
        /// locked Lock or Rope piece.
        /// </summary>
        public static bool IsVisibleUnlockSourceCandidate(
            PrototypeBoard board,
            PuzzlePiece lockedPiece,
            PuzzlePiece candidate)
        {
            if (candidate == null || candidate == lockedPiece ||
                !candidate.gameObject.activeInHierarchy ||
                candidate.IsFrozen ||
                candidate.IsShredderInteractionLocked)
            {
                return false;
            }

            return board == null || !board.IsPieceInBoxOrElevatorForHint(candidate);
        }

        public static void CollectMatchingKeyPieces(
            PrototypeBoard board,
            PuzzlePiece lockPiece,
            HashSet<PuzzlePiece> results)
        {
            if (lockPiece == null || results == null || string.IsNullOrEmpty(lockPiece.KeyLinkId))
                return;

            IReadOnlyList<PuzzlePiece> activePieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < activePieces.Count; index++)
            {
                PuzzlePiece candidate = activePieces[index];
                if (!IsVisibleUnlockSourceCandidate(board, lockPiece, candidate) || !candidate.IsKey)
                    continue;

                if (string.Equals(candidate.KeyLinkId, lockPiece.KeyLinkId, StringComparison.Ordinal))
                    results.Add(candidate);
            }
        }

        private void CollectMatchingScissorPieces(
            PrototypeBoard board,
            PuzzlePiece ropePiece,
            HashSet<PuzzlePiece> results)
        {
            CollectMatchingScissorPieces(board, ropePiece, lockedRopeIdsBuffer, results);
        }

        public static void CollectMatchingScissorPieces(
            PrototypeBoard board,
            PuzzlePiece ropePiece,
            List<string> ropeIdBuffer,
            HashSet<PuzzlePiece> results)
        {
            if (ropePiece == null || ropeIdBuffer == null || results == null)
                return;

            ropeIdBuffer.Clear();
            ropePiece.CopyActiveRopeIds(ropeIdBuffer);
            if (ropeIdBuffer.Count == 0)
                return;

            IReadOnlyList<PuzzlePiece> activePieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < activePieces.Count; index++)
            {
                PuzzlePiece candidate = activePieces[index];
                if (!IsVisibleUnlockSourceCandidate(board, ropePiece, candidate) || !candidate.IsScissor)
                    continue;

                for (int idIndex = 0; idIndex < ropeIdBuffer.Count; idIndex++)
                {
                    if (string.Equals(candidate.ScissorLinkId, ropeIdBuffer[idIndex], StringComparison.Ordinal))
                    {
                        results.Add(candidate);
                        break;
                    }
                }
            }

            ropeIdBuffer.Clear();
        }

        private void ShowFrozenGroupFeedbackIfNeeded(PrototypeBoard board, PuzzlePiece piece)
        {
            if (piece == null || piece.IsMovementLocked)
                return;

            board.CollectJointGroupPieces(piece, selectedJointGroupPieces);
            for (int index = 0; index < selectedJointGroupPieces.Count; index++)
            {
                if (selectedJointGroupPieces[index] == null || !selectedJointGroupPieces[index].IsMovementLocked)
                    continue;

                frozenGroupFeedbackPiece = piece;
                piece.SetSelected(true);
                return;
            }
        }

        private void ClearFrozenGroupFeedback()
        {
            if (frozenGroupFeedbackPiece != null && frozenGroupFeedbackPiece != selectedPiece)
                frozenGroupFeedbackPiece.SetSelected(false);

            frozenGroupFeedbackPiece = null;
        }

        private void TakeGridPresentationOwnershipForDrag(PuzzlePiece piece)
        {
            if (piece == null)
                return;

            piece.GridFallView?.Cancel();
            bool removedFall = gridFallingPieces.Remove(piece);
            RemovePendingOffBoardSettlingHold(piece);
            leavingPartnerRides.Remove(piece);
            pendingSettleAssertions.Remove(piece);
            CancelGridReleasePresentationIfContains(piece);
            if (removedFall && pendingSettleAssertions.Count > 0)
                hasPendingGravityWakeup = true;
        }

        private void ReleasePiece()
        {
            CommitDragEnd(allowDropFeedback: true, allowGravityAdvance: true);
        }

        private void CommitDragEnd(bool allowDropFeedback, bool allowGravityAdvance)
        {
            using (ReleaseMarker.Auto())
            {
                CommitDragEndInternal(allowDropFeedback, allowGravityAdvance);
            }
        }

        private void CommitDragEndInternal(bool allowDropFeedback, bool allowGravityAdvance)
        {
            if (selectedPiece == null)
                return;

            if (selectedPiece.IsShredderInteractionLocked)
            {
                ClearInputSelection();
                return;
            }

            TryMoveSelectedPieceOnGrid(selectedPiece);

            PrototypeBoard activeBoard = PrototypeBoard.Active;
            activeBoard?.CollectJointGroupPieces(selectedPiece, selectedJointGroupPieces);
            bool isCombined = selectedJointGroupPieces.Count > 1;
            for (int groupIndex = 0; groupIndex < selectedJointGroupPieces.Count; groupIndex++)
            {
                PuzzlePiece groupPiece = selectedJointGroupPieces[groupIndex];
                if (groupPiece == null || groupPiece.Body == null)
                    continue;

                groupPiece.SetSelected(false);
                groupPiece.PrepareGridPresentationProfile();
            }
            Physics2D.SyncTransforms();
            selectedPiece.PrepareGridPresentationProfile();

            if (!TryGetSnapshotPiece(selectedPiece, out _, out PieceModel currentModel) ||
                !currentModel.IsOnBoard ||
                currentModel.State != PieceState.Dragging)
            {
                ClearInputSelection();
                return;
            }

            if (TryCommitCanonicalSnapRelease(selectedPiece, isCombined, out Vector2 releasePosition))
            {
                if (allowDropFeedback && !TryPlayBlockedDragFeedback(currentModel))
                {
                    HapticFeedbackRuntime.ValidDrop();
                    SoundFeedbackRuntime.PieceDropped();
                }

                PuzzlePiece releasePiece = selectedPiece;
                releaseFromMovableInteraction = selectedPieceIsMovable;
                if (isCombined)
                    StartGridReleasePresentation(releasePiece, selectedJointGroupPieces);
                else
                    StartGridReleasePresentation(releasePiece, releasePosition);

                AssertCanonicalRestingGroupInvariant(releasePiece, selectedJointGroupPieces, "drag release");
                ResetDragSelectionState();
                if (allowGravityAdvance)
                    AdvanceGridGravityPresentation();
                return;
            }

            bool restored = TryRestoreDragEndFallback(selectedPiece, selectedJointGroupPieces, isCombined, currentModel.Anchor);
            if (allowDropFeedback)
            {
                HapticFeedbackRuntime.InvalidDrop();
                for (int groupIndex = 0; groupIndex < selectedJointGroupPieces.Count; groupIndex++)
                    selectedJointGroupPieces[groupIndex]?.PlayRejectShake();
            }

            if (!restored)
            {
                Debug.LogWarning(
                    $"[GridRelease] Failed to restore '{selectedPiece.name}' cleanly to a Placed state.",
                    selectedPiece);
            }
            else
            {
                QueueCanonicalResettleIfOffLattice(activeBoard, selectedPiece);
            }

            ResetDragSelectionState();
            if (allowGravityAdvance)
                AdvanceGridGravityPresentation();
        }

        /// <summary>
        /// A piece that could not move at all (it drops back in its start cell
        /// although the pointer travelled far enough) gets the rejected-drop
        /// haptic and shake instead of the drop sound. A piece that moved, even
        /// if it lagged behind the pointer, never shakes.
        /// </summary>
        private bool TryPlayBlockedDragFeedback(PieceModel releasedModel)
        {
            if (!dragSession.HasStartAnchor || !releasedModel.Anchor.Equals(dragSession.StartAnchor))
                return false;

            float attemptedDistance = (dragTarget - dragStartTarget).magnitude;
            if (!selectedPiece.IsBlockedDragAttempt(attemptedDistance))
                return false;

            HapticFeedbackRuntime.InvalidDrop();
            for (int groupIndex = 0; groupIndex < selectedJointGroupPieces.Count; groupIndex++)
                selectedJointGroupPieces[groupIndex]?.PlayRejectShake();
            return true;
        }

        private void StartGridReleasePresentation(PuzzlePiece releasePiece, Vector2 releasePosition)
        {
            gridReleasePresentationPieces.Clear();
            gridReleasePresentationTargets.Clear();
            gridReleasePresentationPieces.Add(releasePiece);
            gridReleasePresentationTargets.Add(releasePosition);
            BeginGridReleasePresentation(releasePiece);
        }

        private void StartGridReleasePresentation(
            PuzzlePiece releasePiece,
            IReadOnlyList<PuzzlePiece> releasePieces)
        {
            gridReleasePresentationPieces.Clear();
            gridReleasePresentationTargets.Clear();
            for (int index = 0; index < releasePieces.Count; index++)
            {
                PuzzlePiece member = releasePieces[index];
                if (member == null || !TryGetCommittedGridPresentationPosition(member, out Vector2 target))
                    continue;

                gridReleasePresentationPieces.Add(member);
                gridReleasePresentationTargets.Add(target);
            }

            BeginGridReleasePresentation(releasePiece);
        }

        // Grid commit is authoritative before this visual pass begins. Every
        // member gets the same transform-owned presentation lifecycle so joined
        // pieces no longer skip their release animation.
        private void BeginGridReleasePresentation(PuzzlePiece releasePiece)
        {
            if (releasePiece == null || gridReleasePresentationPieces.Count == 0)
                return;

            gridReleasePresentationPiece = releasePiece;
            pendingGridReleasePresentationCount = gridReleasePresentationPieces.Count;
            for (int index = 0; index < gridReleasePresentationPieces.Count; index++)
            {
                PuzzlePiece member = gridReleasePresentationPieces[index];
                Vector2 target = gridReleasePresentationTargets[index];
                bool played = member != null && member.GridFallView != null &&
                    member.GridFallView.PlayReleaseTo(
                        target,
                        () => CompleteGridReleasePresentationMember(member));
                if (!played)
                {
                    member?.SetGridPresentationPosition(target);
                    CompleteGridReleasePresentationMember(member);
                }
            }
        }

        private void CompleteGridReleasePresentationMember(PuzzlePiece piece)
        {
            if (gridReleasePresentationPiece == null ||
                !gridReleasePresentationPieces.Contains(piece) ||
                pendingGridReleasePresentationCount <= 0)
                return;

            pendingGridReleasePresentationCount--;
            if (pendingGridReleasePresentationCount > 0)
                return;

            FinishGridReleasePresentation();
            if (!inputLockedByGameState)
            {
                hasPendingGravityWakeup = true;
                AdvanceGridGravityPresentation();
            }
        }

        // Every member rests at its snap target, with the non-simulated
        // Rigidbody pose synced once. A member that gravity has moved on since
        // the snap committed then falls from there to its committed landing.
        private void FinishGridReleasePresentation()
        {
            releaseFollowUpFalls.Clear();
            directMapExitPieces.Clear();
            for (int index = 0; index < gridReleasePresentationPieces.Count; index++)
            {
                PuzzlePiece member = gridReleasePresentationPieces[index];
                if (member == null)
                    continue;

                Vector2 snapTarget = gridReleasePresentationTargets[index];
                member.SetGridPresentationPosition(snapTarget, synchronizeTransforms: false);
                if (TryGetCommittedGridPresentationPosition(member, out Vector2 landing) &&
                    (landing - snapTarget).sqrMagnitude > 1e-6f)
                {
                    releaseFollowUpFalls.Add(member);
                }
                else if (pendingVisualMapExits.ContainsKey(member))
                {
                    directMapExitPieces.Add(member);
                }
            }

            Physics2D.SyncTransforms();
            ClearGridReleasePresentationState();
            PlayReleaseFollowUpFalls();

            for (int index = 0; index < directMapExitPieces.Count; index++)
            {
                PuzzlePiece directMember = directMapExitPieces[index];
                if (directMember != null && pendingVisualMapExits.TryGetValue(directMember, out MapExitEvent exitEvent))
                {
                    pendingVisualMapExits.Remove(directMember);
                    BeginCommittedOffBoardFreefall(directMember, exitEvent, handoffSpeed: 0f);
                }
            }

            directMapExitPieces.Clear();
        }

        private void PlayReleaseFollowUpFalls()
        {
            LevelBoardSnapshot snapshot = PrototypeBoard.Active != null
                ? PrototypeBoard.Active.BoardSnapshot
                : null;
            for (int index = 0; index < releaseFollowUpFalls.Count; index++)
            {
                PuzzlePiece member = releaseFollowUpFalls[index];
                if (snapshot == null ||
                    (member.IsShredderInteractionLocked && !pendingVisualMapExits.ContainsKey(member)) ||
                    !snapshot.TryGetPiece(member.SourcePieceId, out PieceModel model) ||
                    !TryGetCommittedGridPresentationPosition(member, out Vector2 landing))
                {
                    continue;
                }

                if (member.GridFallView == null || !member.GridFallView.CanPlay)
                    member.SetGridPresentationPosition(landing);
                else
                    StartGridFall(member, snapshot, model, landing);
            }

            releaseFollowUpFalls.Clear();
            UpdateFallingVisualFloors();
        }

        private bool IsGridReleasePresentationAnimating()
        {
            for (int index = 0; index < gridReleasePresentationPieces.Count; index++)
            {
                PieceGridFallView view = gridReleasePresentationPieces[index]?.GridFallView;
                if (view != null && view.IsAnimating)
                    return true;
            }

            return false;
        }

        private void CancelGridReleasePresentationIfContains(PuzzlePiece piece)
        {
            if (piece != null && gridReleasePresentationPieces.Contains(piece))
                CancelGridReleasePresentation();
        }

        private void CancelGridReleasePresentation()
        {
            for (int index = 0; index < gridReleasePresentationPieces.Count; index++)
                gridReleasePresentationPieces[index]?.GridFallView?.Cancel();
            ClearGridReleasePresentationState();
        }

        private void ClearGridReleasePresentationState()
        {
            gridReleasePresentationPiece = null;
            releaseFromMovableInteraction = false;
            pendingGridReleasePresentationCount = 0;
            gridReleasePresentationPieces.Clear();
            gridReleasePresentationTargets.Clear();
        }

        private static bool TryGetCommittedGridPresentationPosition(
            PuzzlePiece piece,
            out Vector2 position)
        {
            position = default;
            if (piece == null || !TryGetSnapshotPiece(piece, out _, out PieceModel model))
                return false;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null)
                return false;

            GridCoordinate pivot = new GridCoordinate(
                model.Anchor.X - model.PivotOffset.X,
                model.Anchor.Y - model.PivotOffset.Y);
            position = GravityLevelGridCoordinates.FineCellToWorld(level, pivot);
            return true;
        }

        private bool TryCommitCanonicalSnapRelease(
            PuzzlePiece piece,
            bool isCombined,
            out Vector2 releasePosition)
        {
            releasePosition = default;
            if (piece == null || piece.Body == null ||
                !TryGetSnapshotPiece(piece, out _, out PieceModel model))
                return false;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            PrototypeBoard board = PrototypeBoard.Active;
            if (level == null || board == null)
                return false;

            int alignmentStride = AlignmentStride(level);
            Vector2 currentPosition = hasLastResolvedDragPosition
                ? lastResolvedDragPosition
                : piece.Body.position;
            GridCoordinate visualAnchor = WorldToNearestFineCell(level, currentPosition).Offset(model.PivotOffset);

            if (!board.TryCommitCanonicalSnapRelease(
                    piece,
                    alignmentStride,
                    visualAnchor,
                    dragSession,
                    out GridCoordinate committedAnchor))
            {
                return false;
            }

            GridCoordinate snappedPivot = new GridCoordinate(
                committedAnchor.X - model.PivotOffset.X,
                committedAnchor.Y - model.PivotOffset.Y);
            releasePosition = GravityLevelGridCoordinates.FineCellToWorld(level, snappedPivot);
            lastResolvedDragPosition = releasePosition;
            return true;
        }

        private void QueueCanonicalResettleIfOffLattice(PrototypeBoard board, PuzzlePiece piece)
        {
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (board == null || piece == null || level == null)
                return;

            int alignmentStride = AlignmentStride(level);
            if (alignmentStride <= 1 ||
                board.AreAllJointGroupMembersCanonical(piece, alignmentStride) ||
                ContainsPieceReference(pendingCanonicalResettlePieces, piece))
            {
                return;
            }

            pendingCanonicalResettlePieces.Add(piece);
        }

        /// <summary>
        /// Retries the release snap for pieces that a transient blocker (a
        /// shredder follower, an off-board freefall footprint) left off the
        /// canonical lattice. Uses the same candidates and traversal rule as a
        /// drag release, so a retry never moves a piece through a blocker.
        /// Runs only while no release presentation owns the shared view state.
        /// </summary>
        private void TryResettlePendingCanonicalPieces(PrototypeBoard board)
        {
            if (pendingCanonicalResettlePieces.Count == 0)
                return;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null)
                return;

            int alignmentStride = AlignmentStride(level);
            for (int index = pendingCanonicalResettlePieces.Count - 1; index >= 0; index--)
            {
                PuzzlePiece piece = pendingCanonicalResettlePieces[index];
                if (piece == null || !piece.gameObject.activeInHierarchy ||
                    piece.IsShredderInteractionLocked ||
                    !board.TryGetPieceModel(piece, out PieceModel model) ||
                    !model.IsOnBoard ||
                    board.AreAllJointGroupMembersCanonical(piece, alignmentStride))
                {
                    pendingCanonicalResettlePieces.RemoveAt(index);
                    continue;
                }

                if (gridReleasePresentationPiece != null ||
                    !CanResettlePieceGroupNow(board, piece) ||
                    !board.TryResettlePendingCanonical(piece, alignmentStride, out GridCoordinate resettledAnchor))
                {
                    continue;
                }

                pendingCanonicalResettlePieces.RemoveAt(index);
                releaseFromMovableInteraction = false;
                if (resettleGroupBuffer.Count > 1)
                {
                    StartGridReleasePresentation(piece, resettleGroupBuffer);
                }
                else
                {
                    GridCoordinate snappedPivot = new GridCoordinate(
                        resettledAnchor.X - model.PivotOffset.X,
                        resettledAnchor.Y - model.PivotOffset.Y);
                    Vector2 releasePosition = GravityLevelGridCoordinates.FineCellToWorld(level, snappedPivot);
                    StartGridReleasePresentation(piece, releasePosition);
                }

                AssertCanonicalRestingGroupInvariant(piece, resettleGroupBuffer, "canonical resettle");
            }

            resettleGroupBuffer.Clear();
        }

        // A resettle may only move a resting group: no member is selected,
        // falling, or animating.
        private bool CanResettlePieceGroupNow(PrototypeBoard board, PuzzlePiece piece)
        {
            board.CollectJointGroupPieces(piece, resettleGroupBuffer);
            for (int index = 0; index < resettleGroupBuffer.Count; index++)
            {
                PuzzlePiece member = resettleGroupBuffer[index];
                if (member == null || member == selectedPiece || member.IsSelected ||
                    gridFallingPieces.Contains(member) ||
                    !board.TryGetPieceModel(member, out PieceModel memberModel) ||
                    memberModel.State != PieceState.Placed ||
                    (member.GridFallView != null && member.GridFallView.IsAnimating))
                {
                    return false;
                }
            }

            return resettleGroupBuffer.Count > 0;
        }

        private bool TryRestoreDragEndFallback(
            PuzzlePiece piece,
            IReadOnlyList<PuzzlePiece> groupPieces,
            bool isCombined,
            GridCoordinate currentAnchor)
        {
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            PrototypeBoard board = PrototypeBoard.Active;
            if (level == null || board == null)
                return false;

            int alignmentStride = AlignmentStride(level);
            ReleaseFallbackOutcome outcome = board.TryRestoreDragEndFallback(
                piece,
                alignmentStride,
                dragSession,
                out _);
            if (outcome == ReleaseFallbackOutcome.Failed)
                return false;

            if (outcome == ReleaseFallbackOutcome.HeldOffCanonical)
            {
                Debug.LogWarning(
                    $"[GridAlignment] All canonical snap candidates failed for '{piece.name}'; " +
                    $"holding ({currentAnchor.X},{currentAnchor.Y}) until a snap retry succeeds (subdivisions={alignmentStride}).",
                    piece);
            }

            if (isCombined)
            {
                for (int index = 0; index < groupPieces.Count; index++)
                {
                    PuzzlePiece member = groupPieces[index];
                    if (member != null && TryGetCommittedGridPresentationPosition(member, out Vector2 target))
                        member.SetGridPresentationPosition(target, synchronizeTransforms: false);
                }
                Physics2D.SyncTransforms();
            }
            else if (TryGetCommittedGridPresentationPosition(piece, out Vector2 singleTarget))
            {
                piece.SetGridPresentationPosition(singleTarget);
            }

            return true;
        }

        private static int AlignmentStride(GravityLevelDefinition level)
        {
            return level != null ? Mathf.Max(1, level.subdivisions) : 1;
        }

        private void QueueCanonicalSettleAssertion(PuzzlePiece piece)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (piece == null || ContainsPieceReference(pendingSettleAssertions, piece))
                return;

            pendingSettleAssertions.Add(piece);
#endif
        }

        private void FlushPendingCanonicalSettleAssertions(
            PrototypeBoard board,
            LevelBoardSnapshot snapshot)
        {
            if (pendingSettleAssertions.Count == 0 || board == null || snapshot == null)
                return;

            settleCheckBlockedColumns.Clear();
            for (int index = 0; index < gridFallingPieces.Count; index++)
                SeedPieceGroupColumnsIntoSet(board, snapshot, gridFallingPieces[index], settleCheckBlockedColumns);
            for (int index = 0; index < gridReleasePresentationPieces.Count; index++)
                SeedPieceGroupColumnsIntoSet(board, snapshot, gridReleasePresentationPieces[index], settleCheckBlockedColumns);

            for (int index = pendingSettleAssertions.Count - 1; index >= 0; index--)
            {
                PuzzlePiece candidate = pendingSettleAssertions[index];
                if (candidate == null || !candidate.gameObject.activeInHierarchy ||
                    candidate.IsShredderInteractionLocked ||
                    !board.TryGetPieceModel(candidate, out PieceModel model) ||
                    !model.IsOnBoard ||
                    model.State != PieceState.Placed)
                {
                    pendingSettleAssertions.RemoveAt(index);
                    continue;
                }

                if (HasFallingJointPartner(board, candidate) ||
                    DoesPieceGroupOverlapColumns(board, snapshot, candidate, settleCheckBlockedColumns))
                {
                    continue;
                }

                pendingSettleAssertions.RemoveAt(index);
                AssertCanonicalRestingAnchorIfApplicable(candidate, "gravity settle");
            }
        }

        private bool DoesPieceGroupOverlapColumns(
            PrototypeBoard board,
            LevelBoardSnapshot snapshot,
            PuzzlePiece piece,
            HashSet<int> columns)
        {
            if (piece == null || columns == null || columns.Count == 0)
                return false;

            completionJointGroupBuffer.Clear();
            board.CollectJointGroupPieces(piece, completionJointGroupBuffer);
            if (completionJointGroupBuffer.Count == 0)
                return DoesPieceOverlapColumns(snapshot, piece.SourcePieceId, columns);

            for (int index = 0; index < completionJointGroupBuffer.Count; index++)
            {
                PuzzlePiece member = completionJointGroupBuffer[index];
                if (member != null && DoesPieceOverlapColumns(snapshot, member.SourcePieceId, columns))
                {
                    completionJointGroupBuffer.Clear();
                    return true;
                }
            }

            completionJointGroupBuffer.Clear();
            return false;
        }

        private static bool DoesPieceOverlapColumns(
            LevelBoardSnapshot snapshot,
            int sourcePieceId,
            HashSet<int> columns)
        {
            if (snapshot == null || columns == null || !snapshot.TryGetPiece(sourcePieceId, out PieceModel model))
                return false;

            for (int cellIndex = 0; cellIndex < model.LocalCells.Count; cellIndex++)
            {
                if (columns.Contains(model.GetWorldCell(cellIndex).X))
                    return true;
            }

            return false;
        }

        private static void AssertCanonicalRestingGroupInvariant(
            PuzzlePiece primaryPiece,
            IReadOnlyList<PuzzlePiece> groupPieces,
            string phase)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            AssertCanonicalRestingAnchorIfApplicable(primaryPiece, phase);
            if (groupPieces == null)
                return;

            for (int index = 0; index < groupPieces.Count; index++)
                AssertCanonicalRestingAnchorIfApplicable(groupPieces[index], phase);
#endif
        }

        private static void AssertCanonicalRestingAnchorIfApplicable(PuzzlePiece piece, string phase)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (piece == null || piece.IsShredderInteractionLocked)
                return;

            PrototypeBoard board = PrototypeBoard.Active;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (board == null || level == null || !board.TryGetPieceModel(piece, out PieceModel model))
                return;

            int stride = AlignmentStride(level);
            if (stride <= 1 || !model.IsOnBoard || model.State != PieceState.Placed)
                return;

            if (GridReleaseSnapPlanner.IsCanonicalAnchor(model.Anchor, stride))
                return;

            if (board.IsLandingSupportedByShredderReservation(model, model.Anchor))
                return;

            Debug.LogError(
                $"[GridAlignment] Piece '{piece.name}' (id={model.Id}) rested off canonical grid " +
                $"at ({model.Anchor.X},{model.Anchor.Y}) after {phase} (subdivisions={stride}).",
                piece);
#endif
        }

        private static GridCoordinate WorldToNearestFineCell(
            GravityLevelDefinition level,
            Vector2 worldPosition)
        {
            // WorldToFineCell deliberately returns the cell containing a point.
            // A released piece instead needs the nearest cell centre; otherwise
            // it is biased down and left by up to one fine cell on every drop.
            float x = (worldPosition.x + level.boardColumns * .5f) * level.subdivisions - .5f;
            float y = (worldPosition.y + level.boardRows * .5f) * level.subdivisions - .5f;
            return new GridCoordinate(Mathf.RoundToInt(x), Mathf.RoundToInt(y));
        }

        private Vector2 PointerWorldPosition(Vector2 screenPoint)
        {
            if (gameCamera == null)
                return Vector2.zero;

            Vector3 screenPosition = screenPoint;
            screenPosition.z = -gameCamera.transform.position.z;
            return gameCamera.ScreenToWorldPoint(screenPosition);
        }

    }
}
