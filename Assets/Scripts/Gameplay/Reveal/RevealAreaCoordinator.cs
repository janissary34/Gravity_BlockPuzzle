using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Reveal
{
    public enum RevealAreaKind
    {
        Box,
        Elevator
    }

    public readonly struct RevealAreaEvent
    {
        public RevealAreaEvent(string areaId, RevealAreaKind kind)
        {
            AreaId = areaId;
            Kind = kind;
        }

        public string AreaId { get; }
        public RevealAreaKind Kind { get; }
    }

    /// <summary>Explicit presentation boundary. Gameplay safely completes immediately when no view is authored.</summary>
    public interface IRevealAreaPresentation
    {
        void SetBoxRemaining(int remaining, int target);
        void PlayOpening(RevealAreaKind kind, Action onCompleted);
    }

    /// <summary>
    /// Optional Box extension that lets a Rocket carry the closed Box away.
    /// The view stays intact (counter included) while it flies; the
    /// coordinator has already unlocked the Box and activated its content.
    /// </summary>
    public interface IBoxRocketCarryPresentation
    {
        /// <summary>Stops Box tweens, hides content previews, returns the transform to carry.</summary>
        Transform BeginRocketCarry();

        /// <summary>Called once the carried Box is off-screen; returns the view to its pool.</summary>
        void EndRocketCarry();
    }

    /// <summary>Optional Box extension that lets a dragged piece draw over the Box cover.</summary>
    public interface IBoxDragLayeringPresentation
    {
        void SetPieceDragActive(bool isActive);
    }

    /// <summary>
    /// Optional presentation extension for Boxes that can display the content
    /// which will be activated when their existing opening contract completes.
    /// It carries authored data only and never changes reveal authority.
    /// </summary>
    public interface IBoxRevealPreviewPresentation
    {
        void ConfigureBoxPreview(GravityLevelDefinition level, BoxRevealDefinition definition);
    }

    /// <summary>
    /// Explicit one-way shutter boundary. The view reports visual aperture
    /// progress only; the coordinator remains the gameplay authority.
    /// </summary>
    public interface IBoxRevealExposurePresentation : IBoxRevealPreviewPresentation
    {
        void SetBoxExposureChangedHandler(Action<float> handler);
        bool CanPresentContent(int contentIndex);
        void SetContentPreviewVisible(int contentIndex, bool visible);

        /// <summary>Order for visuals drawn on top of the content previews; false when the view shows none.</summary>
        bool TryGetContentOverlaySortingOrder(out int sortingOrder);
    }

    /// <summary>
    /// Owns reveal-area state for one level. It consumes board commits rather
    /// than transforms, colliders, or Update polling.
    /// </summary>
    public sealed class RevealAreaCoordinator
    {
        private static readonly IReadOnlyList<PieceDefinition> EmptyPieces = new PieceDefinition[0];
        private sealed class BoxRuntime
        {
            public BoxRevealDefinition Definition;
            public RevealAreaState State = RevealAreaState.Locked;
            // A Box requirement is met once per fully removed runtime piece,
            // whether its removal was committed by the shredder or by a
            // hammer. The set keeps split/removal paths from double counting
            // the same authoritative piece id.
            public readonly HashSet<int> CountedRemovedPieceIds = new HashSet<int>();
            // Each direct Hammer hit on the Box counts as one requirement step.
            public int HammerHitCount;
            public readonly List<BoxContentRuntime> Contents = new List<BoxContentRuntime>();
            // Cells the authored content stands on, so nothing moves into a
            // hidden piece that has no grid occupancy yet.
            public readonly Dictionary<GridCoordinate, BoxContentRuntime> ContentByCell =
                new Dictionary<GridCoordinate, BoxContentRuntime>();
            public float Exposure;
            // Fully opened, but a piece this Box released earlier stands where
            // hidden content belongs. Retried whenever the board changes.
            public bool IsWaitingForRoom;
        }

        private sealed class BoxContentRuntime
        {
            public int AuthoredIndex;
            // Contents joined by authored joints share one group and are
            // activated together, so a combined block is never split.
            public int JointGroup;
            public PieceDefinition Definition;
            public bool IsActivated;
            public bool HasLeftBox;
            public bool IsPresentationReleased;
            public int RuntimePieceId = -1;
        }

        private sealed class ElevatorRuntime
        {
            public ElevatorRevealDefinition Definition;
            public RevealAreaState State = RevealAreaState.Locked;
            public readonly HashSet<int> CurrentOccupantIds = new HashSet<int>();
            public readonly HashSet<int> NextOccupantIds = new HashSet<int>();
            public readonly List<int> EnteredIds = new List<int>();
            public readonly List<int> ExitedIds = new List<int>();
            public readonly List<int> ContentPieceIds = new List<int>();
        }

        private readonly List<BoxRuntime> boxes = new List<BoxRuntime>();
        private readonly List<ElevatorRuntime> elevators = new List<ElevatorRuntime>();
        private readonly Dictionary<string, IRevealAreaPresentation> presentations =
            new Dictionary<string, IRevealAreaPresentation>();
        private readonly Dictionary<int, BoxContentRuntime> activatedBoxContentByPieceId =
            new Dictionary<int, BoxContentRuntime>();
        private readonly Dictionary<int, BoxRuntime> activatedBoxByPieceId =
            new Dictionary<int, BoxRuntime>();
        private readonly HashSet<int> draggingPieceIds = new HashSet<int>();
        private readonly List<PieceDefinition> remainingBoxContent = new List<PieceDefinition>();
        private readonly List<PuzzlePiece> activatedPieceBuffer = new List<PuzzlePiece>();
        private readonly List<BoxContentRuntime> exposureGroupContents = new List<BoxContentRuntime>();
        private readonly List<PieceDefinition> exposureGroupDefinitions = new List<PieceDefinition>();
        private readonly List<PuzzlePiece> exposureGroupPieces = new List<PuzzlePiece>();
        private PrototypeBoard board;
        private GravityLevelDefinition level;
        private int alignmentSubdivisions = 1;

        public event Action<RevealAreaEvent> AreaUnlockStarted;
        public event Action<RevealAreaEvent> AreaUnlocked;
        public event Action<string, int> PieceEnteredArea;
        public event Action<string, int> PieceExitedArea;

        /// <summary>
        /// Raised when the result of <see cref="TryGetPreviewedPieceOverlayOrder"/>
        /// may have changed for any piece.
        /// </summary>
        public event Action ContentLayeringChanged;

        public bool HasPendingRevealContent
        {
            get
            {
                for (int index = 0; index < boxes.Count; index++)
                    if (boxes[index].State != RevealAreaState.Unlocked)
                        return true;

                for (int index = 0; index < elevators.Count; index++)
                    if (elevators[index].State != RevealAreaState.Unlocked)
                        return true;

                return false;
            }
        }

        /// <summary>World rectangle of a configured Box or Elevator, for presentation.</summary>
        public bool TryGetAreaWorldRect(string areaId, out Rect worldRect)
        {
            for (int index = 0; index < boxes.Count; index++)
            {
                if (boxes[index].Definition.areaId == areaId)
                {
                    worldRect = boxes[index].Definition.GetWorldRect(level);
                    return true;
                }
            }

            for (int index = 0; index < elevators.Count; index++)
            {
                if (elevators[index].Definition.areaId == areaId)
                {
                    worldRect = elevators[index].Definition.GetWorldRect(level);
                    return true;
                }
            }

            worldRect = default;
            return false;
        }

        public void Initialize(PrototypeBoard owner, GravityLevelDefinition level)
        {
            this.level = level;
            alignmentSubdivisions = level != null ? Mathf.Max(1, level.subdivisions) : 1;
            board = owner ?? throw new ArgumentNullException(nameof(owner));
            boxes.Clear();
            elevators.Clear();
            activatedBoxContentByPieceId.Clear();
            activatedBoxByPieceId.Clear();
            draggingPieceIds.Clear();

            if (level == null)
                return;

            level.LockUnlockedBoxes();

            int boxCount = level.boxes != null ? level.boxes.Count : 0;
            for (int index = 0; index < boxCount; index++)
            {
                BoxRevealDefinition definition = level.boxes[index];
                if (ValidateDefinition(definition, RevealAreaKind.Box, index))
                {
                    BoxRuntime box = new BoxRuntime { Definition = definition };
                    CreateBoxContentRecords(box);
                    boxes.Add(box);
                }
            }

            int elevatorCount = level.elevators != null ? level.elevators.Count : 0;
            for (int index = 0; index < elevatorCount; index++)
            {
                ElevatorRevealDefinition definition = level.elevators[index];
                if (ValidateDefinition(definition, RevealAreaKind.Elevator, index))
                    elevators.Add(new ElevatorRuntime { Definition = definition });
            }

            for (int index = 0; index < boxes.Count; index++)
            {
                BoxRuntime box = boxes[index];
                if (presentations.TryGetValue(box.Definition.areaId, out IRevealAreaPresentation presentation))
                {
                    ConfigureBoxPresentation(box, presentation);
                }
            }

            // A zero-target box is deliberately opened from the initialized
            // board state, after all regular pieces have been registered.
            for (int index = 0; index < boxes.Count; index++)
            {
                if (boxes[index].Definition.targetShredCount == 0)
                    StartBoxUnlock(boxes[index]);
            }

            EvaluateElevators();
        }

        public void RegisterPresentation(string areaId, IRevealAreaPresentation presentation)
        {
            if (string.IsNullOrWhiteSpace(areaId) || presentation == null)
                return;

            presentations[areaId] = presentation;
            for (int index = 0; index < boxes.Count; index++)
            {
                BoxRuntime box = boxes[index];
                if (box.Definition.areaId == areaId)
                {
                    ConfigureBoxPresentation(box, presentation);
                }
            }
        }

        /// <summary>Called only for a shredder-committed piece destruction.</summary>
        public void NotifyPieceShredded(int pieceId)
        {
            NotifyPieceRemoved(pieceId);
        }

        /// <summary>
        /// Called after a hammer has fully removed an authoritative runtime
        /// piece. Partial hammer edits keep the piece active and do not count.
        /// </summary>
        public void NotifyPieceHammerDestroyed(int pieceId)
        {
            NotifyPieceRemoved(pieceId);
        }

        private void NotifyPieceRemoved(int pieceId)
        {
            for (int index = 0; index < boxes.Count; index++)
            {
                BoxRuntime box = boxes[index];
                if (!IsBoxClosed(box) || !box.CountedRemovedPieceIds.Add(pieceId))
                    continue;

                PublishBoxProgress(box);
            }
        }

        /// <summary>
        /// Resolves a still-closed Box whose footprint contains the given
        /// fine-grid cell. Used by targeted boosters after no piece matched.
        /// </summary>
        public bool TryGetTargetableBox(GridCoordinate cell, out string areaId, out RevealAreaBounds bounds)
        {
            for (int index = 0; index < boxes.Count; index++)
            {
                BoxRuntime box = boxes[index];
                RevealAreaBounds candidate = box.Definition.bounds;
                if (!IsBoxClosed(box) ||
                    cell.X < candidate.XMin || cell.X >= candidate.XMaxExclusive ||
                    cell.Y < candidate.YMin || cell.Y >= candidate.YMaxExclusive)
                    continue;

                areaId = box.Definition.areaId;
                bounds = candidate;
                return true;
            }

            areaId = null;
            bounds = default;
            return false;
        }

        /// <summary>A Hammer hit lowers a closed Box's remaining counter by one.</summary>
        public bool TryApplyHammerHitToBox(string areaId)
        {
            if (!TryFindClosedBox(areaId, out BoxRuntime box))
                return false;

            box.HammerHitCount++;
            PublishBoxProgress(box);
            return true;
        }

        /// <summary>
        /// A Rocket lifts a closed Box away regardless of its counter. The Box
        /// unlocks and its content activates immediately; the returned view
        /// (null when none is authored) is only carried off as presentation.
        /// </summary>
        public bool TryLiftBoxWithRocket(string areaId, out IBoxRocketCarryPresentation carry)
        {
            carry = null;
            if (!TryFindClosedBox(areaId, out BoxRuntime box))
                return false;

            if (presentations.TryGetValue(box.Definition.areaId, out IRevealAreaPresentation presentation))
                carry = presentation as IBoxRocketCarryPresentation;

            box.State = RevealAreaState.Unlocking;
            AreaUnlockStarted?.Invoke(new RevealAreaEvent(box.Definition.areaId, RevealAreaKind.Box));
            CompleteBoxUnlock(box);
            return true;
        }

        /// <summary>Appends the bounds of every Box a targeted booster can hit.</summary>
        public void CollectTargetableBoxBounds(List<RevealAreaBounds> results)
        {
            for (int index = 0; index < boxes.Count; index++)
            {
                if (IsBoxClosed(boxes[index]))
                    results.Add(boxes[index].Definition.bounds);
            }
        }

        private bool TryFindClosedBox(string areaId, out BoxRuntime result)
        {
            for (int index = 0; index < boxes.Count; index++)
            {
                BoxRuntime box = boxes[index];
                if (IsBoxClosed(box) && box.Definition.areaId == areaId)
                {
                    result = box;
                    return true;
                }
            }

            result = null;
            return false;
        }

        private static bool IsBoxClosed(BoxRuntime box)
        {
            return box.State == RevealAreaState.Locked || box.State == RevealAreaState.PartiallyRevealed;
        }

        private static int GetBoxRemaining(BoxRuntime box)
        {
            return Math.Max(
                0,
                box.Definition.targetShredCount - box.CountedRemovedPieceIds.Count - box.HammerHitCount);
        }

        private void PublishBoxProgress(BoxRuntime box)
        {
            int remaining = GetBoxRemaining(box);
            if (presentations.TryGetValue(box.Definition.areaId, out IRevealAreaPresentation presentation))
                presentation.SetBoxRemaining(remaining, box.Definition.targetShredCount);

            if (remaining <= 0)
                StartBoxUnlock(box);
        }

        /// <summary>
        /// Applies closed-box and currently-opening-elevator re-entry rules
        /// before the board commits a candidate grid movement. A closed box is
        /// normal board space where its shutter has opened and no hidden piece
        /// stands. Once an elevator finishes opening (Unlocked) and despawns,
        /// its footprint becomes normal traversable board space.
        /// </summary>
        public bool CanMovePiece(PieceModel model, GridCoordinate targetAnchor)
        {
            if (model == null)
                return false;

            if (boxes.Count == 0 && elevators.Count == 0)
                return true;

            for (int index = 0; index < boxes.Count; index++)
            {
                BoxRuntime box = boxes[index];
                // A piece already under the shutter is held there as well.
                if (box.State != RevealAreaState.Unlocked &&
                    (!FitsOpenBoxCells(model, targetAnchor, box) || IsUnderShutter(model, model.Anchor, box)))
                    return false;
            }

            for (int index = 0; index < elevators.Count; index++)
            {
                ElevatorRuntime elevator = elevators[index];
                if (elevator.State != RevealAreaState.Unlocking)
                    continue;

                RevealAreaBounds elevatorBounds = elevator.Definition.bounds;
                if (IntersectsArea(model, targetAnchor, elevatorBounds) &&
                    !IntersectsArea(model, model.Anchor, elevatorBounds))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Tunnel content cannot be selected until it has left its partially
        /// opened Tunnel, unless it is fully exposed and blocked from falling
        /// by a board obstacle directly beneath it.
        /// </summary>
        public bool CanBeginInteraction(PieceModel model)
        {
            if (model == null)
                return false;

            if (TryGetActivatedBoxContent(model.Id, out BoxRuntime ownerBox, out BoxContentRuntime ownerContent) &&
                ownerBox.State != RevealAreaState.Unlocked && !ownerContent.HasLeftBox)
            {
                return ownerContent.IsActivated &&
                       FitsOpenBoxCells(model, model.Anchor, ownerBox) &&
                       IsRestingOnObstacle(model);
            }

            return !IsCoveredByShutter(model);
        }

        /// <summary>
        /// A box content piece moved by gravity shows its own visual from then
        /// on, even if it lands inside the still-closed box rows.
        /// </summary>
        public void NotifyPieceMovedByGravity(int pieceId)
        {
            if (board == null ||
                !activatedBoxByPieceId.TryGetValue(pieceId, out BoxRuntime box) ||
                !activatedBoxContentByPieceId.TryGetValue(pieceId, out BoxContentRuntime content) ||
                box.State == RevealAreaState.Unlocked)
            {
                return;
            }

            ReleaseContentPresentation(box, content, board.FindActivePiece(pieceId));
        }

        /// <summary>
        /// Boxes render above every resting piece, so they step behind the
        /// grown held piece for as long as any piece is being dragged.
        /// </summary>
        public void NotifyPieceStateChanged(int pieceId, PieceState previousState, PieceState nextState)
        {
            bool wasDragActive = draggingPieceIds.Count > 0;
            if (nextState == PieceState.Dragging)
                draggingPieceIds.Add(pieceId);
            else
                draggingPieceIds.Remove(pieceId);

            bool isDragActive = draggingPieceIds.Count > 0;
            if (isDragActive == wasDragActive)
                return;

            for (int index = 0; index < boxes.Count; index++)
            {
                // An unlocked Box view is already back in its pool.
                if (boxes[index].State != RevealAreaState.Unlocked &&
                    presentations.TryGetValue(boxes[index].Definition.areaId, out IRevealAreaPresentation presentation) &&
                    presentation is IBoxDragLayeringPresentation layeringPresentation)
                {
                    layeringPresentation.SetPieceDragActive(isDragActive);
                }
            }

            ContentLayeringChanged?.Invoke();
        }

        /// <summary>
        /// While a Box preview stands in for an activated piece, anything
        /// attached to that piece has to draw above the preview, not at its
        /// normal board order.
        /// </summary>
        public bool TryGetPreviewedPieceOverlayOrder(int pieceId, out int sortingOrder)
        {
            sortingOrder = 0;
            return TryGetActivatedBoxContent(pieceId, out BoxRuntime box, out BoxContentRuntime content) &&
                   box.State != RevealAreaState.Unlocked &&
                   !content.IsPresentationReleased &&
                   presentations.TryGetValue(box.Definition.areaId, out IRevealAreaPresentation presentation) &&
                   presentation is IBoxRevealExposurePresentation exposurePresentation &&
                   exposurePresentation.TryGetContentOverlaySortingOrder(out sortingOrder);
        }

        /// <summary>Called after every authoritative occupancy or lifecycle commit.</summary>
        public void NotifyBoardChanged()
        {
            RefreshBoxContentPresentation();
            RetryWaitingBoxes();
            EvaluateElevators();
        }

        /// <summary>
        /// A fully exposed Tunnel root is released to the normal grid-gravity
        /// planner. The planner still owns whether a legal downward path exists.
        /// </summary>
        public bool CanParticipateInGravity(PieceModel model)
        {
            if (model == null || !TryGetActivatedBoxContent(model.Id, out BoxRuntime box, out BoxContentRuntime content))
                return true;

            return box.State == RevealAreaState.Unlocked || content.HasLeftBox ||
                   (content.IsActivated &&
                    FitsOpenBoxCells(model, model.Anchor, box));
        }

        /// <summary>Inside Tunnel roots cannot receive targeted boosters.</summary>
        public bool CanUseTargetedBooster(PieceModel model)
        {
            if (model == null ||
                !TryGetActivatedBoxContent(model.Id, out BoxRuntime box, out BoxContentRuntime content))
            {
                return true;
            }

            return box.State == RevealAreaState.Unlocked || content.HasLeftBox;
        }

        /// <summary>
        /// Returns true if a closed Box still holds the model: its own content that
        /// has not left, or any piece the shutter covers. A piece moved into the
        /// opened part of a Box is a normal board piece.
        /// </summary>
        public bool IsPieceInBox(PieceModel model)
        {
            if (model == null || boxes.Count == 0)
                return false;

            if (TryGetActivatedBoxContent(model.Id, out BoxRuntime ownerBox, out BoxContentRuntime ownerContent) &&
                ownerBox.State != RevealAreaState.Unlocked && !ownerContent.HasLeftBox)
            {
                return true;
            }

            return IsCoveredByShutter(model);
        }

        private bool IsCoveredByShutter(PieceModel model)
        {
            for (int index = 0; index < boxes.Count; index++)
            {
                BoxRuntime box = boxes[index];
                if (box.State != RevealAreaState.Unlocked && IsUnderShutter(model, model.Anchor, box))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Returns true if the model is currently inside an opening (Unlocking) Elevator.
        /// Top-layer pieces resting on top of a Locked elevator are outside the elevator
        /// doors and are not paused; once the Elevator finishes unlocking or the piece
        /// exits its bounds, it is no longer inside.
        /// </summary>
        public bool IsPieceInElevator(PieceModel model)
        {
            if (model == null || elevators.Count == 0)
                return false;

            for (int index = 0; index < elevators.Count; index++)
            {
                ElevatorRuntime elevator = elevators[index];
                if (elevator.State == RevealAreaState.Unlocking &&
                    IntersectsArea(model, model.Anchor, elevator.Definition.bounds))
                {
                    return true;
                }
            }

            return false;
        }

        private void StartBoxUnlock(BoxRuntime box)
        {
            if (!IsBoxClosed(box))
                return;

            box.State = RevealAreaState.Unlocking;
            BeginOpening(box.Definition, RevealAreaKind.Box, () => CompleteBoxUnlock(box));
        }

        private void CompleteBoxUnlock(BoxRuntime box)
        {
            if (box.State != RevealAreaState.Unlocking)
                return;

            remainingBoxContent.Clear();
            for (int index = 0; index < box.Contents.Count; index++)
            {
                BoxContentRuntime content = box.Contents[index];
                if (!content.IsActivated && content.Definition != null)
                    remainingBoxContent.Add(content.Definition);
            }

            // Cleared first: activation re-enters RetryWaitingBoxes through the
            // board-changed notification.
            box.IsWaitingForRoom = false;
            if (remainingBoxContent.Count > 0 && !ActivateContent(remainingBoxContent))
            {
                box.IsWaitingForRoom = true;
                return;
            }

            for (int index = 0; index < box.Contents.Count; index++)
                box.Contents[index].IsActivated = true;

            box.State = RevealAreaState.Unlocked;
            ReleaseBoxContentPresentation(box);
            ContentLayeringChanged?.Invoke();
            AreaUnlocked?.Invoke(new RevealAreaEvent(box.Definition.areaId, RevealAreaKind.Box));
            EvaluateElevators();
            board?.WakeUpGravity();
        }

        private void RetryWaitingBoxes()
        {
            for (int index = 0; index < boxes.Count; index++)
            {
                if (boxes[index].IsWaitingForRoom && HasRoomForHiddenContent(boxes[index]))
                    CompleteBoxUnlock(boxes[index]);
            }
        }

        private bool HasRoomForHiddenContent(BoxRuntime box)
        {
            GravityBoardGrid grid = board != null && board.BoardSnapshot != null ? board.BoardSnapshot.Grid : null;
            if (grid == null)
                return false;

            for (int index = 0; index < box.Contents.Count; index++)
            {
                BoxContentRuntime content = box.Contents[index];
                if (content.IsActivated || content.Definition == null || content.Definition.cells == null)
                    continue;

                for (int cellIndex = 0; cellIndex < content.Definition.cells.Count; cellIndex++)
                {
                    Vector2Int cell = content.Definition.origin + QuarterTurnUtility.Rotate(
                        content.Definition.cells[cellIndex].localCell,
                        content.Definition.quarterTurns);
                    if (grid.GetCellState(new GridCoordinate(cell.x, cell.y)) != GridCellState.Empty)
                        return false;
                }
            }

            return true;
        }

        private void EvaluateElevators()
        {
            if (board == null || board.BoardSnapshot == null)
                return;

            for (int index = 0; index < elevators.Count; index++)
            {
                ElevatorRuntime elevator = elevators[index];
                if (elevator.State != RevealAreaState.Locked ||
                    RefreshElevatorOccupancy(elevator))
                    continue;

                // Fixed interior content becomes live as soon as every top-layer
                // piece has left, so the doors open over real board pieces.
                // Unlocking is set first because activation re-enters this
                // evaluation through the board-changed notification.
                elevator.State = RevealAreaState.Unlocking;
                if (!ActivateContent(elevator.Definition.hiddenPieces ?? EmptyPieces, activatedPieceBuffer))
                {
                    elevator.State = RevealAreaState.Locked;
                    Debug.LogWarning(
                        $"[Reveal] Elevator '{elevator.Definition.areaId}' could not activate its interior content; it stays closed.");
                    continue;
                }

                elevator.ContentPieceIds.Clear();
                for (int pieceIndex = 0; pieceIndex < activatedPieceBuffer.Count; pieceIndex++)
                    elevator.ContentPieceIds.Add(activatedPieceBuffer[pieceIndex].SourcePieceId);
                activatedPieceBuffer.Clear();

                BeginOpening(
                    elevator.Definition,
                    RevealAreaKind.Elevator,
                    () => CompleteElevatorUnlock(elevator));
            }
        }

        private void CompleteElevatorUnlock(ElevatorRuntime elevator)
        {
            if (elevator.State != RevealAreaState.Unlocking)
                return;

            elevator.State = RevealAreaState.Unlocked;
            // Presentation only: mark the content the open doors expose.
            for (int index = 0; index < elevator.ContentPieceIds.Count; index++)
                board?.FindActivePiece(elevator.ContentPieceIds[index])?.PlayRevealFlash();
            elevator.ContentPieceIds.Clear();
            AreaUnlocked?.Invoke(new RevealAreaEvent(elevator.Definition.areaId, RevealAreaKind.Elevator));
            board?.WakeUpGravity();
        }

        private void BeginOpening(
            RevealAreaDefinition definition,
            RevealAreaKind kind,
            Action completed)
        {
            AreaUnlockStarted?.Invoke(new RevealAreaEvent(definition.areaId, kind));
            if (presentations.TryGetValue(definition.areaId, out IRevealAreaPresentation presentation))
            {
                presentation.PlayOpening(kind, completed);
                return;
            }

            completed?.Invoke();
        }

        private bool ActivateContent(IReadOnlyList<PieceDefinition> pieces, List<PuzzlePiece> activatedPieces = null)
        {
            return board != null && board.TryActivateRevealPieces(pieces, activatedPieces);
        }

        private void ConfigureBoxPresentation(BoxRuntime box, IRevealAreaPresentation presentation)
        {
            if (presentation is IBoxRevealPreviewPresentation previewPresentation && level != null)
                previewPresentation.ConfigureBoxPreview(level, box.Definition);

            if (presentation is IBoxRevealExposurePresentation exposurePresentation)
                exposurePresentation.SetBoxExposureChangedHandler(opening => HandleBoxExposure(box, opening));

            presentation.SetBoxRemaining(GetBoxRemaining(box), box.Definition.targetShredCount);
        }

        private void CreateBoxContentRecords(BoxRuntime box)
        {
            if (box.Definition.hiddenPieces == null)
                return;

            for (int index = 0; index < box.Definition.hiddenPieces.Count; index++)
            {
                box.Contents.Add(new BoxContentRuntime
                {
                    AuthoredIndex = index,
                    JointGroup = index,
                    Definition = box.Definition.hiddenPieces[index]
                });
                ReserveContentCells(box, box.Contents[box.Contents.Count - 1]);
            }

            AssignContentJointGroups(box);
        }

        /// <summary>
        /// Labels each content record with its authored joint component inside
        /// this Box. Cold path: runs once per Box at level initialization.
        /// </summary>
        private void AssignContentJointGroups(BoxRuntime box)
        {
            if (level == null || level.joints == null || level.joints.Count == 0 || box.Contents.Count < 2)
                return;

            // Relabelling every member on each merge keeps labels complete,
            // so one pass over the authored joints is sufficient.
            for (int index = 0; index < level.joints.Count; index++)
            {
                JointDefinition joint = level.joints[index];
                if (joint == null || joint.endpointA == null || joint.endpointB == null)
                    continue;

                BoxContentRuntime contentA = FindContentByPieceId(box, joint.endpointA.pieceId);
                BoxContentRuntime contentB = FindContentByPieceId(box, joint.endpointB.pieceId);
                if (contentA == null || contentB == null || contentA.JointGroup == contentB.JointGroup)
                    continue;

                int keep = Math.Min(contentA.JointGroup, contentB.JointGroup);
                int replace = Math.Max(contentA.JointGroup, contentB.JointGroup);
                for (int contentIndex = 0; contentIndex < box.Contents.Count; contentIndex++)
                {
                    if (box.Contents[contentIndex].JointGroup == replace)
                        box.Contents[contentIndex].JointGroup = keep;
                }
            }
        }

        private static void ReserveContentCells(BoxRuntime box, BoxContentRuntime content)
        {
            PieceDefinition definition = content.Definition;
            if (definition == null || definition.cells == null)
                return;

            for (int index = 0; index < definition.cells.Count; index++)
            {
                PieceCellDefinition cell = definition.cells[index];
                if (cell.type != PieceCellType.Block)
                    continue;

                Vector2Int absolute = definition.origin +
                    QuarterTurnUtility.Rotate(cell.localCell, definition.quarterTurns);
                box.ContentByCell[new GridCoordinate(absolute.x, absolute.y)] = content;
            }
        }

        private static BoxContentRuntime FindContentByPieceId(BoxRuntime box, string pieceId)
        {
            if (string.IsNullOrEmpty(pieceId))
                return null;

            for (int index = 0; index < box.Contents.Count; index++)
            {
                PieceDefinition definition = box.Contents[index].Definition;
                if (definition != null && definition.pieceId == pieceId)
                    return box.Contents[index];
            }

            return null;
        }

        /// <summary>
        /// Collects every content record of <paramref name="seed"/>'s joint
        /// group. Returns false unless the whole group is inactive, presentable
        /// and fully exposed; a combined block activates only as one unit.
        /// </summary>
        private bool TryCollectExposedContentGroup(
            BoxRuntime box,
            BoxContentRuntime seed,
            IBoxRevealExposurePresentation exposurePresentation)
        {
            exposureGroupContents.Clear();
            exposureGroupDefinitions.Clear();
            for (int index = 0; index < box.Contents.Count; index++)
            {
                BoxContentRuntime content = box.Contents[index];
                if (content.JointGroup != seed.JointGroup)
                    continue;

                if (content.IsActivated || content.Definition == null ||
                    !exposurePresentation.CanPresentContent(content.AuthoredIndex) ||
                    !IsDefinitionFullyExposed(content.Definition, box, box.Exposure))
                {
                    exposureGroupContents.Clear();
                    exposureGroupDefinitions.Clear();
                    return false;
                }

                exposureGroupContents.Add(content);
                exposureGroupDefinitions.Add(content.Definition);
            }

            return exposureGroupContents.Count > 0;
        }

        private void HandleBoxExposure(BoxRuntime box, float opening)
        {
            if (box == null || box.State == RevealAreaState.Unlocked)
                return;

            int previouslyExposedY = ResolveExposedYExclusive(box, alignmentSubdivisions);
            box.Exposure = Mathf.Clamp01(opening);
            bool isAnotherRowExposed = ResolveExposedYExclusive(box, alignmentSubdivisions) > previouslyExposedY;
            if (box.State == RevealAreaState.Locked && box.Exposure > 0f)
                box.State = RevealAreaState.PartiallyRevealed;

            if (!presentations.TryGetValue(box.Definition.areaId, out IRevealAreaPresentation presentation) ||
                !(presentation is IBoxRevealExposurePresentation exposurePresentation))
            {
                return;
            }

            bool activatedAnyContent = false;
            for (int index = 0; index < box.Contents.Count; index++)
            {
                BoxContentRuntime seed = box.Contents[index];
                if (seed.IsActivated ||
                    !TryCollectExposedContentGroup(box, seed, exposurePresentation) ||
                    !board.TryActivateRevealPieces(exposureGroupDefinitions, exposureGroupPieces) ||
                    exposureGroupPieces.Count != exposureGroupContents.Count)
                {
                    continue;
                }

                for (int memberIndex = 0; memberIndex < exposureGroupContents.Count; memberIndex++)
                    RegisterActivatedContent(box, exposureGroupContents[memberIndex], exposureGroupPieces[memberIndex]);

                activatedAnyContent = true;
            }

            if (activatedAnyContent)
                ContentLayeringChanged?.Invoke();

            // Activation commits an authoritative root, but its initial grid
            // position may already have a clear exit. Wake the owned gravity
            // path once after the batch so it can plan that fall immediately.
            // Activation rounds the moving shutter slightly earlier than the
            // movement rule does, so a row that becomes passable a frame later
            // wakes gravity as well; its content would hang there otherwise.
            if (activatedAnyContent || isAnotherRowExposed)
                board?.WakeUpGravity();
        }

        private void RegisterActivatedContent(BoxRuntime box, BoxContentRuntime content, PuzzlePiece piece)
        {
            content.IsActivated = true;
            content.RuntimePieceId = piece.SourcePieceId;
            activatedBoxContentByPieceId[content.RuntimePieceId] = content;
            activatedBoxByPieceId[content.RuntimePieceId] = box;
            if (board.BoardSnapshot != null &&
                board.BoardSnapshot.TryGetPiece(content.RuntimePieceId, out PieceModel activatedModel) &&
                IsRestingOnObstacle(activatedModel))
            {
                ReleaseContentPresentation(box, content, piece);
            }
            else
            {
                RestoreInsideBoxPresentation(box, content, piece);
            }
        }

        private void RefreshBoxContentPresentation()
        {
            for (int boxIndex = 0; boxIndex < boxes.Count; boxIndex++)
            {
                BoxRuntime box = boxes[boxIndex];
                if (box.State == RevealAreaState.Unlocked)
                    continue;

                for (int contentIndex = 0; contentIndex < box.Contents.Count; contentIndex++)
                {
                    BoxContentRuntime content = box.Contents[contentIndex];
                    if (!content.IsActivated || content.RuntimePieceId < 0 || board == null ||
                        !board.BoardSnapshot.TryGetPiece(content.RuntimePieceId, out PieceModel model))
                    {
                        continue;
                    }

                    PuzzlePiece piece = board.FindActivePiece(content.RuntimePieceId);
                    if (piece == null || model.State == PieceState.Despawned)
                        continue;

                    if (!IntersectsArea(model, model.Anchor, box.Definition.bounds))
                    {
                        content.HasLeftBox = true;
                        ReleaseContentPresentation(box, content, piece);
                        continue;
                    }

                    if (box.State == RevealAreaState.Unlocking && model.State != PieceState.Dragging)
                    {
                        ReleaseContentPresentation(box, content, piece);
                    }
                    else if (content.IsPresentationReleased ||
                             model.State == PieceState.Dragging ||
                             (FitsOpenBoxCells(model, model.Anchor, box) && IsRestingOnObstacle(model)))
                    {
                        ReleaseContentPresentation(box, content, piece);
                    }
                    else if (!content.HasLeftBox && model.State != PieceState.Dragging)
                        RestoreInsideBoxPresentation(box, content, piece);
                }
            }
        }

        private void RestoreInsideBoxPresentation(
            BoxRuntime box,
            BoxContentRuntime content,
            PuzzlePiece piece)
        {
            if (piece == null)
                return;

            if (presentations.TryGetValue(box.Definition.areaId, out IRevealAreaPresentation presentation) &&
                presentation is IBoxRevealExposurePresentation exposurePresentation)
            {
                exposurePresentation.SetContentPreviewVisible(content.AuthoredIndex, true);
                piece.HideBoxRevealContentVisual();
            }
        }

        private void ReleaseContentPresentation(
            BoxRuntime box,
            BoxContentRuntime content,
            PuzzlePiece piece)
        {
            bool firstRelease = !content.IsPresentationReleased;
            content.IsPresentationReleased = true;
            if (presentations.TryGetValue(box.Definition.areaId, out IRevealAreaPresentation presentation) &&
                presentation is IBoxRevealExposurePresentation exposurePresentation)
            {
                exposurePresentation.SetContentPreviewVisible(content.AuthoredIndex, false);
            }

            if (piece == null)
                return;

            piece.RestoreBoxRevealContentVisual();
            if (firstRelease)
            {
                piece.PlayRevealFlash();
                ContentLayeringChanged?.Invoke();
            }
        }

        private void ReleaseBoxContentPresentation(BoxRuntime box)
        {
            for (int index = 0; index < box.Contents.Count; index++)
            {
                BoxContentRuntime content = box.Contents[index];
                if (content.RuntimePieceId >= 0 && board != null)
                {
                    // The Box view returns to its pool before the opening
                    // completion callback runs. ClearPreviewVisuals already
                    // owns its slots, so only release the live root here.
                    // Touching the pooled view could otherwise alter a new
                    // Box that rented the same visual in the same frame.
                    PuzzlePiece piece = board.FindActivePiece(content.RuntimePieceId);
                    if (piece == null)
                        continue;

                    piece.RestoreBoxRevealContentVisual();
                    if (!content.IsPresentationReleased)
                        piece.PlayRevealFlash();
                }
            }
        }

        private bool TryGetActivatedBoxContent(
            int pieceId,
            out BoxRuntime box,
            out BoxContentRuntime content)
        {
            // Short-circuiting the two lookups can leave the second out
            // parameter untouched when the Box mapping is absent. Initialize
            // both so callers always receive a valid failure result.
            box = null;
            content = null;
            return activatedBoxByPieceId.TryGetValue(pieceId, out box) &&
                   activatedBoxContentByPieceId.TryGetValue(pieceId, out content);
        }

        private static bool IsDefinitionFullyExposed(
            PieceDefinition definition,
            BoxRuntime box,
            float exposure)
        {
            if (definition == null || definition.cells == null)
                return false;

            int height = Mathf.Max(1, box.Definition.bounds.size.y);
            bool hasBlock = false;
            for (int index = 0; index < definition.cells.Count; index++)
            {
                PieceCellDefinition cell = definition.cells[index];
                if (cell.type != PieceCellType.Block)
                    continue;

                hasBlock = true;
                Vector2Int absolute = definition.origin + QuarterTurnUtility.Rotate(
                    cell.localCell,
                    definition.quarterTurns);
                float requiredExposure = (absolute.y + 1 - box.Definition.bounds.YMin) / (float)height;
                if (exposure + .0001f < requiredExposure)
                    return false;
            }

            return hasBlock;
        }

        /// <summary>
        /// True when every cell the piece would have inside the Box is exposed and
        /// it enters no hidden content. A piece authored on top of hidden content
        /// may still move off it, so the Box can open.
        /// </summary>
        private bool FitsOpenBoxCells(PieceModel model, GridCoordinate anchor, BoxRuntime box)
        {
            if (IsUnderShutter(model, anchor, box))
                return false;

            for (int index = 0; index < model.LocalCells.Count; index++)
            {
                GridCoordinate cell = anchor.Offset(model.LocalCells[index]);
                if (box.ContentByCell.TryGetValue(cell, out BoxContentRuntime hidden) &&
                    !hidden.IsActivated && !model.Occupies(cell))
                    return false;
            }

            return true;
        }

        private bool IsUnderShutter(PieceModel model, GridCoordinate anchor, BoxRuntime box)
        {
            RevealAreaBounds bounds = box.Definition.bounds;
            int exposedYExclusive = ResolveExposedYExclusive(box, alignmentSubdivisions);
            for (int index = 0; index < model.LocalCells.Count; index++)
            {
                GridCoordinate cell = anchor.Offset(model.LocalCells[index]);
                if (cell.X >= bounds.XMin && cell.X < bounds.XMaxExclusive &&
                    cell.Y >= exposedYExclusive && cell.Y < bounds.YMaxExclusive)
                    return true;
            }

            return false;
        }

        private static int ResolveExposedYExclusive(BoxRuntime box, int subdivisions)
        {
            RevealAreaBounds bounds = box.Definition.bounds;
            int boxHeight = Mathf.Max(1, bounds.size.y);
            float clampedExposure = Mathf.Clamp01(box.Exposure);
            int exposedRows = Mathf.FloorToInt(clampedExposure * boxHeight + .001f);
            if (subdivisions > 1 &&
                GridReleaseSnapPlanner.IsCanonicalCoordinate(bounds.YMin, subdivisions) &&
                boxHeight >= subdivisions &&
                clampedExposure < 1f - .001f)
            {
                exposedRows = (exposedRows / subdivisions) * subdivisions;
            }

            return bounds.YMin + exposedRows;
        }

        private bool IsRestingOnObstacle(PieceModel model)
        {
            if (model == null || board == null || board.BoardSnapshot == null || board.BoardSnapshot.Grid == null)
                return false;

            GravityBoardGrid grid = board.BoardSnapshot.Grid;
            for (int index = 0; index < model.LocalCells.Count; index++)
            {
                GridCoordinate cell = model.Anchor.Offset(model.LocalCells[index]);
                GridCoordinate below = new GridCoordinate(cell.X, cell.Y - 1);
                if (grid.IsInside(below) && grid.GetCellState(below) == GridCellState.Blocked)
                    return true;
            }

            return false;
        }

        private bool RefreshElevatorOccupancy(ElevatorRuntime elevator)
        {
            RevealAreaBounds bounds = elevator.Definition.bounds;
            elevator.NextOccupantIds.Clear();
            // Only live board pieces are top-layer occupants. Fixed interior
            // pieces are deliberately not instantiated before the unlock. A
            // piece that has committed to leaving (map exit, shredder feed or
            // rocket handoff) never holds the elevator closed, whether or not
            // the grid still reserves its footprint during the presentation.
            IReadOnlyList<PieceModel> models = board.BoardSnapshot.Pieces;
            for (int index = 0; index < models.Count; index++)
            {
                PieceModel model = models[index];
                if (model != null && model.IsOnBoard && !IsLeavingBoard(model.State) &&
                    IntersectsArea(model, model.Anchor, bounds))
                    elevator.NextOccupantIds.Add(model.Id);
            }

            PublishElevatorOccupancyChanges(elevator);
            if (elevator.NextOccupantIds.Count > 0)
                return true;

            // A closed box's pieces have no runtime roots yet. Their authored
            // footprint is nevertheless an elevator occupant, so an elevator
            // behind that box cannot reveal prematurely.
            for (int boxIndex = 0; boxIndex < boxes.Count; boxIndex++)
            {
                BoxRuntime box = boxes[boxIndex];
                if (box.State == RevealAreaState.Unlocked)
                    continue;

                for (int pieceIndex = 0; pieceIndex < box.Contents.Count; pieceIndex++)
                {
                    BoxContentRuntime content = box.Contents[pieceIndex];
                    if (!content.IsActivated && content.Definition != null &&
                        IntersectsArea(content.Definition, bounds))
                        return true;
                }
            }

            return false;
        }

        private static bool IsLeavingBoard(PieceState state)
        {
            return state == PieceState.HandoffToPhysics ||
                   state == PieceState.OpenFreefall ||
                   state == PieceState.Shredding ||
                   state == PieceState.Despawned;
        }

        private void PublishElevatorOccupancyChanges(ElevatorRuntime elevator)
        {
            elevator.EnteredIds.Clear();
            elevator.ExitedIds.Clear();
            foreach (int pieceId in elevator.NextOccupantIds)
            {
                if (!elevator.CurrentOccupantIds.Contains(pieceId))
                    elevator.EnteredIds.Add(pieceId);
            }

            foreach (int pieceId in elevator.CurrentOccupantIds)
            {
                if (!elevator.NextOccupantIds.Contains(pieceId))
                    elevator.ExitedIds.Add(pieceId);
            }

            for (int index = 0; index < elevator.EnteredIds.Count; index++)
                PieceEnteredArea?.Invoke(elevator.Definition.areaId, elevator.EnteredIds[index]);
            for (int index = 0; index < elevator.ExitedIds.Count; index++)
                PieceExitedArea?.Invoke(elevator.Definition.areaId, elevator.ExitedIds[index]);

            elevator.CurrentOccupantIds.Clear();
            foreach (int pieceId in elevator.NextOccupantIds)
                elevator.CurrentOccupantIds.Add(pieceId);
        }

        private static bool ValidateDefinition(
            RevealAreaDefinition definition,
            RevealAreaKind kind,
            int index)
        {
            if (definition == null || definition.bounds.size.x <= 0 || definition.bounds.size.y <= 0)
            {
                Debug.LogWarning($"[Reveal] Ignoring invalid {kind} definition at index {index}.");
                return false;
            }

            if (string.IsNullOrWhiteSpace(definition.areaId) || definition.areaId == Guid.Empty.ToString())
            {
                definition.areaId = Guid.NewGuid().ToString();
                Debug.LogWarning($"[Reveal] Generated missing Area Id for {kind} '{definition.name}'. Save the level asset.");
            }

            return true;
        }

        // Concave pieces (such as L, T, and Z shapes) can wrap around a Box or
        // Elevator corner without occupying any cell inside that area. Test the
        // piece's actual occupied cells rather than its rectangular AABB.
        private static bool IntersectsArea(
            PieceModel model,
            GridCoordinate anchor,
            RevealAreaBounds bounds)
        {
            int minX = bounds.XMin;
            int minY = bounds.YMin;
            int maxXExclusive = bounds.XMaxExclusive;
            int maxYExclusive = bounds.YMaxExclusive;
            for (int index = 0; index < model.LocalCells.Count; index++)
            {
                GridCoordinate cell = anchor.Offset(model.LocalCells[index]);
                if (cell.X >= minX && cell.X < maxXExclusive &&
                    cell.Y >= minY && cell.Y < maxYExclusive)
                    return true;
            }

            return false;
        }

        private static bool IntersectsArea(
            PieceDefinition definition,
            RevealAreaBounds bounds)
        {
            if (definition == null || definition.cells == null)
                return false;

            int minX = bounds.XMin;
            int minY = bounds.YMin;
            int maxXExclusive = bounds.XMaxExclusive;
            int maxYExclusive = bounds.YMaxExclusive;
            for (int index = 0; index < definition.cells.Count; index++)
            {
                PieceCellDefinition cell = definition.cells[index];
                if (cell.type != PieceCellType.Block)
                    continue;

                Vector2Int rotated = QuarterTurnUtility.Rotate(cell.localCell, definition.quarterTurns);
                Vector2Int absolute = definition.origin + rotated;
                if (absolute.x >= minX && absolute.x < maxXExclusive &&
                    absolute.y >= minY && absolute.y < maxYExclusive)
                    return true;
            }

            return false;
        }
    }
}
