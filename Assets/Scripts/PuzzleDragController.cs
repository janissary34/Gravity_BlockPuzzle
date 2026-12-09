using System;
using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Tutorial;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Presentation.VFX;
using GravityPuzzle.Presentation.Views;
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
        // Moves committed by the last gravity resolve, played in commit order.
        private readonly List<GridGravityMove> resolvedGravityMoves = new List<GridGravityMove>();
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
        private GridCoordinate selectedPieceStartAnchor;
        private bool hasSelectedPieceStartAnchor;
        private GridCoordinate lastCanonicalDragAnchor;
        private bool hasLastCanonicalDragAnchor;
        private readonly List<GridCoordinate> snapCandidateBuffer = new List<GridCoordinate>(36);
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
        private const float FineCellDragThreshold = 1f;
        private const float SubCellAxisDeadzone = .02f;
        private const float DragStepEpsilon = 1e-5f;
        private const float FallSweepWorldEpsilon = .001f;
        private const float FallSweepRowEpsilon = .01f;
        private const int MaxDragSubSteps = 256;
        public static PuzzleDragController Instance { get; private set; }
        public bool IsInteractingOrSettling =>
            selectedPiece != null || gridFallingPieces.Count > 0 || gridReleasePresentationPiece != null;
        public bool IsDraggingMovablePieceOrFalling =>
            (selectedPiece != null && selectedPieceIsMovable) ||
            gridFallingPieces.Count > 0 ||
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
            BindBoardEvents(null);
            pendingSettleAssertions.Clear();
            settleCheckBlockedColumns.Clear();

            if (Instance == this)
                Instance = null;
        }

        private void Update()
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

            CapturePiecesAtShredderBoundary();

            if (Input.touchCount > 0)
                ProcessTouchInput();
            else
                ProcessMouseInput();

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
            }

            subscribedBoard = nextBoard;
            inputLockedByGameState = IsGameplayInteractionLocked(subscribedBoard);
            hasPendingGravityWakeup = nextBoard != null && !inputLockedByGameState;

            if (subscribedBoard != null)
            {
                subscribedBoard.GameStateChanged += HandleGameStateChanged;
                subscribedBoard.BoardOccupancyChanged += HandleBoardOccupancyChanged;
                subscribedBoard.EntranceInputLockChanged += HandleEntranceInputLockChanged;
            }
        }

        private void HandleEntranceInputLockChanged(bool locked)
        {
            inputLockedByGameState = IsGameplayInteractionLocked(subscribedBoard);
            if (!inputLockedByGameState)
                hasPendingGravityWakeup = true;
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
            hasSelectedPieceStartAnchor = false;
            hasLastCanonicalDragAnchor = false;
            pendingDragIntent = Vector2.zero;
            fineDragRemainder = Vector2.zero;
        }

        private void CapturePiecesAtShredderBoundary()
        {
            BlockShredder shredder = BlockShredder.Instance;
            IReadOnlyList<ShredderCatchZone> zones = ShredderCatchZone.ActiveZones;
            if (shredder == null || zones.Count == 0)
                return;

            captureSelectedGroupBuffer.Clear();
            if (selectedPiece != null)
                PrototypeBoard.Active?.CollectJointGroupPieces(selectedPiece, captureSelectedGroupBuffer);

            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            for (int pieceIndex = 0; pieceIndex < pieces.Count; pieceIndex++)
            {
                PuzzlePiece piece = pieces[pieceIndex];
                if (piece == null || piece == selectedPiece || piece.IsSelected ||
                    piece.IsShredderInteractionLocked || piece.IsMovementLocked ||
                    ContainsPieceReference(captureSelectedGroupBuffer, piece))
                    continue;

                for (int zoneIndex = 0; zoneIndex < zones.Count; zoneIndex++)
                {
                    ShredderCatchZone zone = zones[zoneIndex];
                    if (zone == null)
                        continue;
                    if (!zone.ContainsMapExitFootprint(piece))
                        continue;

                    if (shredder.TryCapturePiece(piece, zone) && selectedPiece == piece)
                    {
                        selectedPiece = null;
                        activeFingerId = -1;
                    }

                    break;
                }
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

        private void FixedUpdate()
        {
            if (inputLockedByGameState)
                return;

            CapturePiecesAtShredderBoundary();

            // Gravity resolves on events, not every step. One exception until
            // map exit moves into the simulation core: a board landing that
            // would overlap an off-board freefall body is refused, and that
            // body clears the space without an event.
            BlockShredder shredder = BlockShredder.Instance;
            if (shredder != null && shredder.HasActiveOffBoardPieces)
                hasPendingGravityWakeup = true;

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
                activeBoard.TryResolveGravity(resolvedGravityMoves);
                bool startedAny = PlayResolvedGravityMoves(snapshot);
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

        // Plays the moves of the last resolve in commit order. The grid already
        // holds every landing, so a skipped move only skips its animation.
        private bool PlayResolvedGravityMoves(LevelBoardSnapshot snapshot)
        {
            if (resolvedGravityMoves.Count == 0)
                return false;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            bool playedAny = false;
            for (int index = 0; index < resolvedGravityMoves.Count; index++)
            {
                GridGravityMove move = resolvedGravityMoves[index];
                PuzzlePiece piece = FindActivePiece(move.PieceId);
                if (level == null || piece == null || piece.IsShredderInteractionLocked ||
                    !snapshot.TryGetPiece(move.PieceId, out PieceModel model))
                {
                    continue;
                }

                // A release snap still playing ends at its snap target first;
                // its completion plays the fall from there.
                if (gridReleasePresentationPieces.Contains(piece))
                    continue;

                Vector2 targetPosition = AnchorToWorld(level, model, move.ToAnchor);
                PieceGridFallView view = piece.GridFallView;
                if (view == null || !view.CanPlay)
                {
                    piece.PrepareGridPresentationProfile();
                    piece.SetGridPresentationPosition(targetPosition);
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

                piece.PrepareGridPresentationProfile();
                piece.SetGridPresentationPosition(AnchorToWorld(level, model, move.FromAnchor));
                playedAny |= StartGridFall(piece, snapshot, model, targetPosition);
            }

            resolvedGravityMoves.Clear();
            return playedAny;
        }

        private bool StartGridFall(
            PuzzlePiece piece,
            LevelBoardSnapshot snapshot,
            PieceModel model,
            Vector2 targetPosition)
        {
            PieceGridFallView view = piece.GridFallView;
            ResolveFallStartSpeedBounds(snapshot, piece, model, out float startSpeedCap, out float startSpeedFloor);
            if (!gridFallingPieces.Contains(piece))
                gridFallingPieces.Add(piece);

            bool played = IsSettlingAboveShredderReservation(snapshot, model)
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
                    !snapshot.TryGetPiece(other.SourcePieceId, out PieceModel otherModel) ||
                    !DoesPieceOverlapColumns(snapshot, otherModel.Id, fallCapColumns))
                {
                    continue;
                }

                float otherSpeed = other.GridFallView.CurrentFallSpeed;
                if (HasCellAboveInSharedColumn(otherModel, model))
                    startSpeedFloor = Mathf.Max(startSpeedFloor, otherSpeed);
                else
                    startSpeedCap = Mathf.Min(startSpeedCap, otherSpeed);
            }
        }

        // Committed landings keep the vertical order of pieces in a column.
        private static bool HasCellAboveInSharedColumn(PieceModel other, PieceModel model)
        {
            for (int otherIndex = 0; otherIndex < other.LocalCells.Count; otherIndex++)
            {
                GridCoordinate otherCell = other.GetWorldCell(otherIndex);
                for (int cellIndex = 0; cellIndex < model.LocalCells.Count; cellIndex++)
                {
                    GridCoordinate cell = model.GetWorldCell(cellIndex);
                    if (cell.X == otherCell.X && otherCell.Y > cell.Y)
                        return true;
                }
            }

            return false;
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
            if (gridFallingPieces.Count == 0 || snapshot == null || level == null)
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
                    fallingPiece.GridFallView.FinishNow();
            }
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

            SnapPieceToCommittedGridPosition(piece);
            PrototypeBoard board = PrototypeBoard.Active;
            QueueCanonicalSettleAssertion(piece);

            // When a combined block lands together, wait until every sibling in the
            // same fall batch finishes its tween before capturing into the shredder or
            // breaking its joints, preventing mid-callback partner state splits.
            if (HasFallingJointPartner(board, piece))
            {
                hasPendingGravityWakeup = true;
                PlayLandingFeedback(piece);
                return;
            }

            // Immediately check if this piece reached the shredder mouth so it
            // transitions into freefall without a multi-frame dead stop.
            CapturePiecesAtShredderBoundary();
            PlayLandingFeedback(piece);

            // A capture changes occupancy; resolve now so pieces above it
            // start falling in the same frame.
            AdvanceGridGravityPresentation();
        }

        // Presentation only: dust and landing cue for a piece that came to rest
        // after a long fall. A piece the shredder just captured keeps falling, so none.
        private void PlayLandingFeedback(PuzzlePiece piece)
        {
            if (piece == null || piece.IsShredderInteractionLocked ||
                piece.GridFallView == null || piece.GridFallView.IsAnimating)
            {
                return;
            }

            // A combined block's members would puff from their inner edges too.
            PrototypeBoard board = PrototypeBoard.Active;
            if (board != null)
            {
                board.CollectJointGroupPieces(piece, completionJointGroupBuffer);
                bool isCombined = completionJointGroupBuffer.Count > 1;
                completionJointGroupBuffer.Clear();
                if (isCombined)
                    return;
            }

            if (!piece.CanEmitLandingDust(piece.GridFallView.LastFallDrop))
                return;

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

            if (piece.TryGetLandingEdge(piece.GridFallView.LastFallDrop, out Vector2 bottomLeft, out Vector2 bottomRight))
                landingDust.EmitLanding(bottomLeft, bottomRight);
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
            committedGridStep = false;
            if (piece == null || piece.Body == null || !hasSelectedPieceStartAnchor ||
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
            Vector2 offset = fineDragRemainder;
            Vector2 delta = dragIntent * level.subdivisions;

            int subStep = 0;
            while ((Mathf.Abs(delta.x) > DragStepEpsilon || Mathf.Abs(delta.y) > DragStepEpsilon) &&
                   subStep++ < MaxDragSubSteps)
            {
                if (Mathf.Abs(delta.x) <= DragStepEpsilon)
                    delta.x = 0f;
                if (Mathf.Abs(delta.y) <= DragStepEpsilon)
                    delta.y = 0f;

                int sideX = Mathf.Abs(offset.x) > DragStepEpsilon
                    ? (offset.x > 0f ? 1 : -1)
                    : (delta.x != 0f ? (delta.x > 0f ? 1 : -1) : 0);
                int sideY = Mathf.Abs(offset.y) > DragStepEpsilon
                    ? (offset.y > 0f ? 1 : -1)
                    : (delta.y != 0f ? (delta.y > 0f ? 1 : -1) : 0);

                bool xLegal = sideX == 0 ||
                    CanMoveSelectionBy(board, snapshot, level, piece, model, isCombined, new GridCoordinate(sideX, 0));
                bool yLegal = sideY == 0 ||
                    CanMoveSelectionBy(board, snapshot, level, piece, model, isCombined, new GridCoordinate(0, sideY));

                if (!xLegal)
                {
                    if (TryResolveBlockedAxis(
                            board,
                            snapshot,
                            level,
                            piece,
                            model,
                            isCombined,
                            alignmentStride,
                            blockedIsHorizontal: true,
                            sideBlocked: sideX,
                            sideFree: sideY,
                            ref offset.x,
                            ref offset.y,
                            ref delta.x,
                            ref delta.y,
                            ref committedGridStep))
                    {
                        continue;
                    }
                }

                if (!yLegal)
                {
                    if (TryResolveBlockedAxis(
                            board,
                            snapshot,
                            level,
                            piece,
                            model,
                            isCombined,
                            alignmentStride,
                            blockedIsHorizontal: false,
                            sideBlocked: sideY,
                            sideFree: sideX,
                            ref offset.y,
                            ref offset.x,
                            ref delta.y,
                            ref delta.x,
                            ref committedGridStep))
                    {
                        continue;
                    }
                }

                if (delta.x == 0f && delta.y == 0f)
                    break;

                sideX = Mathf.Abs(offset.x) > DragStepEpsilon
                    ? (offset.x > 0f ? 1 : -1)
                    : (delta.x != 0f ? (delta.x > 0f ? 1 : -1) : 0);
                sideY = Mathf.Abs(offset.y) > DragStepEpsilon
                    ? (offset.y > 0f ? 1 : -1)
                    : (delta.y != 0f ? (delta.y > 0f ? 1 : -1) : 0);

                bool diagBlocked = sideX != 0 && sideY != 0 &&
                    !CanMoveSelectionBy(board, snapshot, level, piece, model, isCombined, new GridCoordinate(sideX, sideY));
                if (diagBlocked)
                {
                    bool xActive = Mathf.Abs(offset.x) > DragStepEpsilon;
                    bool yActive = Mathf.Abs(offset.y) > DragStepEpsilon;
                    if (xActive && !yActive)
                    {
                        ResolveOverhangingCornerStep(sideX, sideY, ref offset.x, ref delta.x, ref delta.y);
                        if (Mathf.Abs(delta.x) > DragStepEpsilon || Mathf.Abs(delta.y) > DragStepEpsilon)
                            continue;
                        break;
                    }

                    if (yActive && !xActive)
                    {
                        ResolveOverhangingCornerStep(sideY, sideX, ref offset.y, ref delta.y, ref delta.x);
                        if (Mathf.Abs(delta.x) > DragStepEpsilon || Mathf.Abs(delta.y) > DragStepEpsilon)
                            continue;
                        break;
                    }

                    if (xActive && yActive)
                    {
                        float budget = Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y));
                        if (Mathf.Abs(offset.x) <= Mathf.Abs(offset.y))
                        {
                            float shrink = Mathf.Min(Mathf.Abs(offset.x), budget);
                            offset.x = shrink >= Mathf.Abs(offset.x) - DragStepEpsilon ? 0f : offset.x - sideX * shrink;
                        }
                        else
                        {
                            float shrink = Mathf.Min(Mathf.Abs(offset.y), budget);
                            offset.y = shrink >= Mathf.Abs(offset.y) - DragStepEpsilon ? 0f : offset.y - sideY * shrink;
                        }
                        delta = Vector2.zero;
                        break;
                    }

                    offset = Vector2.zero;
                    if (Mathf.Abs(delta.x) >= Mathf.Abs(delta.y))
                        delta.y = 0f;
                    else
                        delta.x = 0f;
                }

                float tx = ComputeAxisBoundaryFraction(offset.x, delta.x);
                float ty = ComputeAxisBoundaryFraction(offset.y, delta.y);
                float t = Mathf.Min(tx, ty);
                if (t > DragStepEpsilon)
                {
                    offset.x += delta.x * t;
                    offset.y += delta.y * t;
                    if (t >= 1f - DragStepEpsilon)
                    {
                        delta = Vector2.zero;
                    }
                    else
                    {
                        delta.x *= 1f - t;
                        delta.y *= 1f - t;
                    }
                }
                else
                {
                    delta = Vector2.zero;
                }

                if (Mathf.Abs(offset.x) <= DragStepEpsilon)
                    offset.x = 0f;
                if (Mathf.Abs(offset.y) <= DragStepEpsilon)
                    offset.y = 0f;

                bool steppedX = TryCommitFineAxisStep(
                    board,
                    snapshot,
                    level,
                    piece,
                    model,
                    isCombined,
                    alignmentStride,
                    horizontalAxis: true,
                    ref offset);
                bool steppedY = TryCommitFineAxisStep(
                    board,
                    snapshot,
                    level,
                    piece,
                    model,
                    isCombined,
                    alignmentStride,
                    horizontalAxis: false,
                    ref offset);
                committedGridStep |= steppedX || steppedY;

                if (!steppedX && Mathf.Abs(offset.x) >= FineCellDragThreshold - DragStepEpsilon)
                {
                    offset.x = (offset.x > 0f ? 1f : -1f) * (FineCellDragThreshold - DragStepEpsilon * 4f);
                    delta.x = 0f;
                }
                if (!steppedY && Mathf.Abs(offset.y) >= FineCellDragThreshold - DragStepEpsilon)
                {
                    offset.y = (offset.y > 0f ? 1f : -1f) * (FineCellDragThreshold - DragStepEpsilon * 4f);
                    delta.y = 0f;
                }
            }

            fineDragRemainder = offset;
            ApplySelectedPiecePresentationOffset(level, snapshot, piece, model, isCombined, offset);
            if (committedGridStep)
                FinishFallsCrossingSelection(snapshot, level);
            return true;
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
            if (selectedPiece == null || selectedPiece.Body == null || !hasSelectedPieceStartAnchor)
                return;

            if (Mathf.Abs(fineDragRemainder.x) <= DragStepEpsilon &&
                Mathf.Abs(fineDragRemainder.y) <= DragStepEpsilon)
                return;

            if (!TryGetSnapshotPiece(selectedPiece, out LevelBoardSnapshot snapshot, out PieceModel model))
                return;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            PrototypeBoard board = PrototypeBoard.Active;
            if (level == null || board == null)
                return;

            board.CollectJointGroupPieces(selectedPiece, selectedJointGroupPieces);
            bool isCombined = selectedJointGroupPieces.Count > 1;
            bool changed = false;

            int sideX = Mathf.Abs(fineDragRemainder.x) > DragStepEpsilon
                ? (fineDragRemainder.x > 0f ? 1 : -1)
                : 0;
            if (sideX != 0 &&
                !CanMoveSelectionBy(board, snapshot, level, selectedPiece, model, isCombined, new GridCoordinate(sideX, 0)))
            {
                fineDragRemainder.x = 0f;
                sideX = 0;
                changed = true;
            }

            int sideY = Mathf.Abs(fineDragRemainder.y) > DragStepEpsilon
                ? (fineDragRemainder.y > 0f ? 1 : -1)
                : 0;
            if (sideY != 0 &&
                !CanMoveSelectionBy(board, snapshot, level, selectedPiece, model, isCombined, new GridCoordinate(0, sideY)))
            {
                fineDragRemainder.y = 0f;
                sideY = 0;
                changed = true;
            }

            if (sideX != 0 && sideY != 0 &&
                !CanMoveSelectionBy(board, snapshot, level, selectedPiece, model, isCombined, new GridCoordinate(sideX, sideY)))
            {
                if (Mathf.Abs(fineDragRemainder.x) <= Mathf.Abs(fineDragRemainder.y))
                    fineDragRemainder.x = 0f;
                else
                    fineDragRemainder.y = 0f;
                changed = true;
            }

            if (changed)
                ApplySelectedPiecePresentationOffset(level, snapshot, selectedPiece, model, isCombined, fineDragRemainder);
        }

        // Retained for deterministic controller tests and release handling;
        // production Update supplies the fresh pointer delta explicitly.
        private bool TryMoveSelectedPieceOnGrid(PuzzlePiece piece)
        {
            return TryMoveSelectedPieceOnGrid(piece, ConsumeDragIntent());
        }

        private bool TryResolveBlockedAxis(
            PrototypeBoard board,
            LevelBoardSnapshot snapshot,
            GravityLevelDefinition level,
            PuzzlePiece piece,
            PieceModel model,
            bool isCombined,
            int alignmentStride,
            bool blockedIsHorizontal,
            int sideBlocked,
            int sideFree,
            ref float blockedOffset,
            ref float freeOffset,
            ref float blockedDelta,
            ref float freeDelta,
            ref bool committedGridStep)
        {
            // Returning toward Anchor along a blocked axis clears any remaining sub-cell overlap safely.
            if (Mathf.Abs(blockedOffset) > DragStepEpsilon)
            {
                if (blockedDelta * sideBlocked < -DragStepEpsilon)
                {
                    float retreat = Mathf.Min(Mathf.Abs(blockedOffset), Mathf.Abs(blockedDelta));
                    blockedOffset -= sideBlocked * retreat;
                    if (Mathf.Abs(blockedOffset) <= DragStepEpsilon)
                        blockedOffset = 0f;
                    blockedDelta += sideBlocked * retreat;
                    return true;
                }

                blockedOffset = 0f;
                blockedDelta = 0f;
                return true;
            }

            float inwardBlocked = blockedDelta * sideBlocked;
            if (inwardBlocked <= DragStepEpsilon)
            {
                blockedDelta = 0f;
                return false;
            }

            // Funnel 1:1 into an adjacent 1-fine-cell opening when already leaned >0.02 fine cells toward it.
            if (Mathf.Abs(freeOffset) > SubCellAxisDeadzone && sideFree != 0)
            {
                GridCoordinate freeStep = blockedIsHorizontal
                    ? new GridCoordinate(0, sideFree)
                    : new GridCoordinate(sideFree, 0);
                GridCoordinate funnelStep = blockedIsHorizontal
                    ? new GridCoordinate(sideBlocked, sideFree)
                    : new GridCoordinate(sideFree, sideBlocked);

                if (CanMoveSelectionBy(board, snapshot, level, piece, model, isCombined, freeStep) &&
                    CanMoveSelectionBy(board, snapshot, level, piece, model, isCombined, funnelStep))
                {
                    float freeInward = freeDelta * sideFree;
                    float distToBoundary = Mathf.Max(0f, FineCellDragThreshold - Mathf.Abs(freeOffset));
                    if (freeInward >= 0f)
                    {
                        float drive = Mathf.Max(freeInward, inwardBlocked);
                        float stepMag = Mathf.Min(distToBoundary, drive);
                        float freeUsed = Mathf.Min(freeInward, stepMag);
                        float blockedUsed = Mathf.Min(inwardBlocked, Mathf.Max(0f, stepMag - freeUsed));
                        freeOffset += sideFree * stepMag;
                        freeDelta -= sideFree * freeUsed;
                        blockedDelta -= sideBlocked * blockedUsed;
                    }
                    else
                    {
                        float away = -freeInward;
                        float bevel = inwardBlocked - away;
                        if (bevel > DragStepEpsilon)
                        {
                            float stepMag = Mathf.Min(distToBoundary, bevel);
                            float ratio = Mathf.Clamp01(stepMag / bevel);
                            freeOffset += sideFree * stepMag;
                            freeDelta *= 1f - ratio;
                            blockedDelta -= sideBlocked * (ratio * inwardBlocked);
                        }
                        else
                        {
                            blockedDelta = 0f;
                            return false;
                        }
                    }

                    Vector2 offsetCopy = blockedIsHorizontal
                        ? new Vector2(blockedOffset, freeOffset)
                        : new Vector2(freeOffset, blockedOffset);
                    if (TryCommitFineAxisStep(
                            board,
                            snapshot,
                            level,
                            piece,
                            model,
                            isCombined,
                            alignmentStride,
                            !blockedIsHorizontal,
                            ref offsetCopy))
                    {
                        committedGridStep = true;
                        blockedOffset = blockedIsHorizontal ? offsetCopy.x : offsetCopy.y;
                        freeOffset = blockedIsHorizontal ? offsetCopy.y : offsetCopy.x;
                    }
                    else if (Mathf.Abs(freeOffset) >= FineCellDragThreshold - DragStepEpsilon)
                    {
                        freeOffset = sideFree * (FineCellDragThreshold - DragStepEpsilon * 4f);
                        freeDelta = 0f;
                        blockedDelta = 0f;
                    }

                    return true;
                }
            }

            blockedDelta = 0f;
            return false;
        }

        private static void ResolveOverhangingCornerStep(
            int sideActive,
            int sideBlocked,
            ref float activeOffset,
            ref float activeDelta,
            ref float blockedDelta)
        {
            if (activeDelta * sideActive < -DragStepEpsilon)
            {
                float retreat = Mathf.Min(Mathf.Abs(activeOffset), Mathf.Abs(activeDelta));
                activeOffset -= sideActive * retreat;
                if (Mathf.Abs(activeOffset) <= DragStepEpsilon)
                    activeOffset = 0f;
                activeDelta += sideActive * retreat;
                return;
            }

            float outward = Mathf.Max(0f, activeDelta * sideActive);
            float inwardBlocked = Mathf.Max(0f, blockedDelta * sideBlocked);
            if (inwardBlocked <= outward + DragStepEpsilon)
            {
                blockedDelta = 0f;
                return;
            }

            float bevel = inwardBlocked - outward;
            float distToZero = Mathf.Abs(activeOffset);
            if (distToZero <= bevel + DragStepEpsilon)
            {
                activeOffset = 0f;
                activeDelta = 0f;
                blockedDelta -= sideBlocked * (outward + distToZero);
            }
            else
            {
                activeOffset -= sideActive * bevel;
                activeDelta = 0f;
                blockedDelta = 0f;
            }
        }

        private static float ComputeAxisBoundaryFraction(float currentOffset, float axisDelta)
        {
            if (Mathf.Abs(axisDelta) <= DragStepEpsilon)
                return 1f;

            float targetOffset = currentOffset + axisDelta;
            if ((currentOffset > DragStepEpsilon && targetOffset < -DragStepEpsilon) ||
                (currentOffset < -DragStepEpsilon && targetOffset > DragStepEpsilon))
            {
                return Mathf.Clamp01(-currentOffset / axisDelta);
            }

            float threshold = axisDelta > 0f ? FineCellDragThreshold : -FineCellDragThreshold;
            if (Mathf.Abs(targetOffset) >= FineCellDragThreshold - DragStepEpsilon)
                return Mathf.Clamp01((threshold - currentOffset) / axisDelta);

            return 1f;
        }

        private bool TryCommitFineAxisStep(
            PrototypeBoard board,
            LevelBoardSnapshot snapshot,
            GravityLevelDefinition level,
            PuzzlePiece piece,
            PieceModel model,
            bool isCombined,
            int alignmentStride,
            bool horizontalAxis,
            ref Vector2 offset)
        {
            float axisOffset = horizontalAxis ? offset.x : offset.y;
            if (Mathf.Abs(axisOffset) < FineCellDragThreshold - DragStepEpsilon)
                return false;

            int stepDir = axisOffset > 0f ? 1 : -1;
            GridCoordinate step = horizontalAxis
                ? new GridCoordinate(stepDir, 0)
                : new GridCoordinate(0, stepDir);

            float perpOffset = horizontalAxis ? offset.y : offset.x;
            if (Mathf.Abs(perpOffset) > DragStepEpsilon)
            {
                int perpDir = perpOffset > 0f ? 1 : -1;
                GridCoordinate combinedDelta = horizontalAxis
                    ? new GridCoordinate(stepDir, perpDir)
                    : new GridCoordinate(perpDir, stepDir);
                if (!CanMoveSelectionBy(board, snapshot, level, piece, model, isCombined, combinedDelta))
                    return false;
            }

            if (!board.TryMoveDraggingPieceOnGrid(piece, model.Anchor.Offset(step), out _))
                return false;

            selectedPieceIsMovable = true;
            board.NotifyPlayerActivity();
            TryRecordCanonicalDragAnchor(board, piece, model.Anchor, alignmentStride);
            if (horizontalAxis)
                offset.x = 0f;
            else
                offset.y = 0f;
            return true;
        }

        private bool CanMoveSelectionBy(
            PrototypeBoard board,
            LevelBoardSnapshot snapshot,
            GravityLevelDefinition level,
            PuzzlePiece piece,
            PieceModel model,
            bool isCombined,
            GridCoordinate delta)
        {
            bool gridLegal = isCombined
                ? board.CanMovePieceGroupBy(piece, delta)
                : CanMoveSingleModelTo(board, snapshot.Grid, model, model.Anchor.Offset(delta));
            return gridLegal;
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

        private static bool CanMoveSingleModelTo(
            PrototypeBoard board,
            GravityBoardGrid grid,
            PieceModel model,
            GridCoordinate targetAnchor)
        {
            return board.CanMovePiece(model, targetAnchor) &&
                   grid.CheckPlacementIgnoringPiece(model, targetAnchor, model.Id).IsSuccess;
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

            activeBoard.StartTimer();

            // The grid removes the held piece while it is being dragged. Retain
            // its last committed anchor so an invalid release can return to a
            // known legal board position without asking physics to decide.
            PieceModel selectedModel;
            hasSelectedPieceStartAnchor =
                TryGetSnapshotPiece(piece, out _, out selectedModel) &&
                selectedModel.IsOnBoard;
            if (hasSelectedPieceStartAnchor)
                selectedPieceStartAnchor = selectedModel.Anchor;

            // A grid-owned selection is only valid after its transition to
            // Dragging succeeds. Keep the piece logically on the board and occupied.
            if (PrototypeBoard.Active == null || !PrototypeBoard.Active.TryBeginPieceDrag(piece))
            {
                hasSelectedPieceStartAnchor = false;
                return;
            }

            Rigidbody2D body = piece.Body;
            selectedPiece = piece;
            selectedPieceIsMovable = activeBoard.HasValidIdleHintMove(piece);
            if (selectedPieceIsMovable)
                activeBoard.NotifyPlayerActivity();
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
            if (selectedJointGroupPieces.Count > 1)
            {
                Physics2D.SyncTransforms();
                AssignGroupLiftPivot(selectedJointGroupPieces);
            }
            for (int groupIndex = 0; groupIndex < selectedJointGroupPieces.Count; groupIndex++)
            {
                PuzzlePiece groupPiece = selectedJointGroupPieces[groupIndex];
                if (groupPiece != null && groupPiece.Body != null)
                    groupPiece.SetSelected(true);
            }

            dragTarget = body.position;
            pendingDragIntent = Vector2.zero;
            fineDragRemainder = Vector2.zero;
            hasLastCanonicalDragAnchor = false;
            TryRecordCanonicalDragAnchor(
                PrototypeBoard.Active,
                piece,
                selectedPieceStartAnchor,
                AlignmentStride(GravityLevelRuntime.FindLevelToPlay()));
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
            for (int index = 0; index < selectedJointGroupPieces.Count; index++)
            {
                PuzzlePiece member = selectedJointGroupPieces[index];
                if (member != null && member.IsMovementLocked)
                {
                    hasLockedMember = true;
                    break;
                }
            }

            if (!hasLockedMember)
                return;

            TweenConfig tweenConfig = piece.GridFallView != null ? piece.GridFallView.Config : null;
            float cooldown = tweenConfig != null ? tweenConfig.LockedTapCooldownSeconds : .5f;
            float now = Time.unscaledTime;
            if (now < nextLockedTapFeedbackTime)
                return;
            nextLockedTapFeedbackTime = now + cooldown;

            HapticFeedbackRuntime.InvalidDrop();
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

        private static void CollectMatchingKeyPieces(
            PrototypeBoard board,
            PuzzlePiece lockPiece,
            HashSet<PuzzlePiece> results)
        {
            IReadOnlyList<PuzzlePiece> activePieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < activePieces.Count; index++)
            {
                PuzzlePiece candidate = activePieces[index];
                if (candidate == null || candidate == lockPiece || !candidate.IsKey ||
                    !candidate.gameObject.activeInHierarchy ||
                    board.IsPieceInBoxOrElevatorForHint(candidate))
                {
                    continue;
                }

                if (string.Equals(candidate.KeyLinkId, lockPiece.KeyLinkId, StringComparison.Ordinal))
                    results.Add(candidate);
            }
        }

        private void CollectMatchingScissorPieces(
            PrototypeBoard board,
            PuzzlePiece ropePiece,
            HashSet<PuzzlePiece> results)
        {
            lockedRopeIdsBuffer.Clear();
            ropePiece.CopyActiveRopeIds(lockedRopeIdsBuffer);
            if (lockedRopeIdsBuffer.Count == 0)
                return;

            IReadOnlyList<PuzzlePiece> activePieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < activePieces.Count; index++)
            {
                PuzzlePiece candidate = activePieces[index];
                if (candidate == null || candidate == ropePiece || !candidate.IsScissor ||
                    !candidate.gameObject.activeInHierarchy ||
                    board.IsPieceInBoxOrElevatorForHint(candidate))
                {
                    continue;
                }

                for (int idIndex = 0; idIndex < lockedRopeIdsBuffer.Count; idIndex++)
                {
                    if (string.Equals(candidate.ScissorLinkId, lockedRopeIdsBuffer[idIndex], StringComparison.Ordinal))
                    {
                        results.Add(candidate);
                        break;
                    }
                }
            }

            lockedRopeIdsBuffer.Clear();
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
            if (!hasSelectedPieceStartAnchor || !releasedModel.Anchor.Equals(selectedPieceStartAnchor))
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
                CapturePiecesAtShredderBoundary();
                AdvanceGridGravityPresentation();
            }
        }

        // Every member rests at its snap target, with the non-simulated
        // Rigidbody pose synced once. A member that gravity has moved on since
        // the snap committed then falls from there to its committed landing.
        private void FinishGridReleasePresentation()
        {
            releaseFollowUpFalls.Clear();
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
            }

            Physics2D.SyncTransforms();
            ClearGridReleasePresentationState();
            PlayReleaseFollowUpFalls();
        }

        private void PlayReleaseFollowUpFalls()
        {
            LevelBoardSnapshot snapshot = PrototypeBoard.Active != null
                ? PrototypeBoard.Active.BoardSnapshot
                : null;
            for (int index = 0; index < releaseFollowUpFalls.Count; index++)
            {
                PuzzlePiece member = releaseFollowUpFalls[index];
                if (snapshot == null || member.IsShredderInteractionLocked ||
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

            GridReleaseSnapPlanner.CollectCanonicalCandidates(
                visualAnchor,
                model.Anchor,
                hasLastCanonicalDragAnchor,
                lastCanonicalDragAnchor,
                hasSelectedPieceStartAnchor,
                selectedPieceStartAnchor,
                alignmentStride,
                snapCandidateBuffer);

            if (TryCommitFirstTraversableCandidate(
                    piece,
                    board,
                    model,
                    level,
                    alignmentStride,
                    requireAllMembersCanonical: isCombined,
                    out releasePosition))
            {
                lastResolvedDragPosition = releasePosition;
                return true;
            }

            // If an unrelated group member started off-grid, still align the primary
            // member to a canonical coordinate rather than stranding at a half-block.
            if (isCombined &&
                TryCommitFirstTraversableCandidate(
                    piece,
                    board,
                    model,
                    level,
                    alignmentStride,
                    requireAllMembersCanonical: false,
                    out releasePosition))
            {
                lastResolvedDragPosition = releasePosition;
                return true;
            }

            return false;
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
                    board.IsLandingSupportedByShredderReservation(model, model.Anchor))
                {
                    continue;
                }

                GridReleaseSnapPlanner.CollectCanonicalCandidates(
                    model.Anchor,
                    model.Anchor,
                    false,
                    default,
                    false,
                    default,
                    alignmentStride,
                    snapCandidateBuffer);

                bool isCombined = resettleGroupBuffer.Count > 1;
                bool committed = TryCommitFirstTraversableCandidate(
                                     piece, board, model, level, alignmentStride,
                                     requireAllMembersCanonical: isCombined, out Vector2 releasePosition) ||
                                 (isCombined && TryCommitFirstTraversableCandidate(
                                     piece, board, model, level, alignmentStride,
                                     requireAllMembersCanonical: false, out releasePosition));
                if (!committed)
                    continue;

                pendingCanonicalResettlePieces.RemoveAt(index);
                releaseFromMovableInteraction = false;
                if (isCombined)
                    StartGridReleasePresentation(piece, resettleGroupBuffer);
                else
                    StartGridReleasePresentation(piece, releasePosition);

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

        private bool TryCommitFirstTraversableCandidate(
            PuzzlePiece piece,
            PrototypeBoard board,
            PieceModel model,
            GravityLevelDefinition level,
            int alignmentStride,
            bool requireAllMembersCanonical,
            out Vector2 releasePosition)
        {
            releasePosition = default;
            for (int index = 0; index < snapCandidateBuffer.Count; index++)
            {
                GridCoordinate candidateAnchor = snapCandidateBuffer[index];
                if (requireAllMembersCanonical &&
                    !board.WouldJointGroupRemainCanonical(piece, candidateAnchor, alignmentStride))
                {
                    continue;
                }

                // Snapping is only presentation alignment after the player has
                // traversed a valid path. It may not complete a blocked path or
                // move through a corner that the active drag could not cross.
                if (!board.CanTraversePieceGroupTo(piece, candidateAnchor))
                    continue;

                if (!board.TryMovePieceOnGrid(piece, candidateAnchor, out _))
                    continue;

                GridCoordinate snappedPivot = new GridCoordinate(
                    candidateAnchor.X - model.PivotOffset.X,
                    candidateAnchor.Y - model.PivotOffset.Y);
                releasePosition = GravityLevelGridCoordinates.FineCellToWorld(level, snappedPivot);
                return true;
            }

            return false;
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
            bool committed = false;
            if (hasLastCanonicalDragAnchor &&
                GridReleaseSnapPlanner.IsCanonicalAnchor(lastCanonicalDragAnchor, alignmentStride) &&
                board.CanTraversePieceGroupTo(piece, lastCanonicalDragAnchor) &&
                TryRestoreGridRelease(piece, lastCanonicalDragAnchor, out _))
            {
                committed = true;
            }
            else if (hasSelectedPieceStartAnchor &&
                     GridReleaseSnapPlanner.IsCanonicalAnchor(selectedPieceStartAnchor, alignmentStride) &&
                     board.CanTraversePieceGroupTo(piece, selectedPieceStartAnchor) &&
                     TryRestoreGridRelease(piece, selectedPieceStartAnchor, out _))
            {
                committed = true;
            }
            else if (TryRestoreGridRelease(piece, currentAnchor, out _))
            {
                committed = true;
                if (alignmentStride > 1 &&
                    !GridReleaseSnapPlanner.IsCanonicalAnchor(currentAnchor, alignmentStride))
                {
                    Debug.LogWarning(
                        $"[GridAlignment] All canonical snap candidates failed for '{piece.name}'; " +
                        $"holding ({currentAnchor.X},{currentAnchor.Y}) until a snap retry succeeds (subdivisions={alignmentStride}).",
                        piece);
                }
            }

            if (!committed)
                return false;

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

        private void TryRecordCanonicalDragAnchor(
            PrototypeBoard board,
            PuzzlePiece piece,
            GridCoordinate candidateAnchor,
            int alignmentStride)
        {
            if (board == null || piece == null)
                return;

            if (GridReleaseSnapPlanner.IsCanonicalAnchor(candidateAnchor, alignmentStride) &&
                board.AreAllJointGroupMembersCanonical(piece, alignmentStride))
            {
                lastCanonicalDragAnchor = candidateAnchor;
                hasLastCanonicalDragAnchor = true;
            }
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

        private static bool TryRestoreGridRelease(
            PuzzlePiece piece,
            GridCoordinate restoreAnchor,
            out Vector2 restorePosition)
        {
            restorePosition = default;
            LevelBoardSnapshot snapshot;
            PieceModel model;
            if (!TryGetSnapshotPiece(piece, out snapshot, out model) ||
                PrototypeBoard.Active == null)
                return false;

            GravityLevelDefinition activeLevel = GravityLevelRuntime.FindLevelToPlay();
            GridPlacementResult placementResult;
            if (activeLevel == null ||
                !PrototypeBoard.Active.TryMovePieceOnGrid(piece, restoreAnchor, out placementResult))
                return false;

            GridCoordinate restorePivot = new GridCoordinate(
                restoreAnchor.X - model.PivotOffset.X,
                restoreAnchor.Y - model.PivotOffset.Y);
            restorePosition = GravityLevelGridCoordinates.FineCellToWorld(activeLevel, restorePivot);
            return true;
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
