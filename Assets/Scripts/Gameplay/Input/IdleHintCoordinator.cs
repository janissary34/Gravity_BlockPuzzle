using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Gameplay.Reveal;
using GravityPuzzle.Gameplay.Tutorial;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Input
{
    /// <summary>
    /// Tracks player inactivity only at the start of a level (Ready, before the first move),
    /// selects a valid movable piece (prioritizing pieces with a clear shredder path or that
    /// unblock others), simultaneously highlights currently usable booster buttons, and disarms
    /// once active gameplay starts.
    /// </summary>
    public sealed class IdleHintCoordinator
    {
        public enum IdleHintPhase
        {
            Disarmed,
            Counting,
            Showing,
            Exhausted
        }

        private const int DefaultEarlyLevelThreshold = 5;
        private const float DefaultEarlyLevelIdleDelay = 6f;
        private const float DefaultStandardLevelIdleDelay = 12f;
        private const int MaxShredderBfsStates = 512;

        // Grid checks one frame may spend on the hint search. The search looks at
        // every piece on the board, which in one frame is a visible stutter on a
        // phone. A group that has been started is always finished.
        private const int MaxSearchGridChecksPerTick = 256;

        private static readonly GridCoordinate[] CardinalDirections =
        {
            new GridCoordinate(0, -1),
            new GridCoordinate(-1, 0),
            new GridCoordinate(1, 0),
            new GridCoordinate(0, 1)
        };

        private struct CandidateGroup
        {
            public PuzzlePiece PrimaryPiece;
            public int PrimaryPieceId;
            public int GroupIndex;
            public int GroupCount;
            public bool CanMoveStride;
            public bool HasClearShredderPath;
            public int ShredderPathSteps;
            public int UnblockScore;
            public int LowestWorldY;
        }

        private struct BfsNode
        {
            public GridCoordinate Offset;
            public int Depth;

            public BfsNode(GridCoordinate offset, int depth)
            {
                Offset = offset;
                Depth = depth;
            }
        }

        private readonly List<PuzzlePiece> highlightedPieces = new List<PuzzlePiece>(8);
        private readonly List<BoosterButton> highlightedButtons = new List<BoosterButton>(4);

        private readonly List<PuzzlePiece> groupPiecesBuffer = new List<PuzzlePiece>(8);
        private readonly List<PieceModel> moveModelsBuffer = new List<PieceModel>(8);
        private readonly List<PieceModel> otherModelsBuffer = new List<PieceModel>(8);
        private readonly List<PieceModel> allEligibleModelsPool = new List<PieceModel>(64);
        private readonly List<int> candidateGroupStartIndices = new List<int>(32);
        private readonly List<int> candidateGroupCounts = new List<int>(32);
        private readonly List<bool> candidateCurrentlyTrapped = new List<bool>(32);
        private readonly List<bool> candidateCurrentlyCanFall = new List<bool>(32);
        private readonly List<CandidateGroup> candidatesBuffer = new List<CandidateGroup>(32);
        private readonly List<GridCoordinate> targetAnchorsBuffer = new List<GridCoordinate>(8);
        private readonly List<GridCoordinate> stepOffsetBuffer = new List<GridCoordinate>(4);
        private readonly List<RevealAreaBounds> boxBoundsBuffer = new List<RevealAreaBounds>(8);
        private readonly List<Bounds> frozenShredderBoundsBuffer = new List<Bounds>(8);
        private readonly HashSet<int> visitedCandidatePieceIds = new HashSet<int>();
        private readonly Queue<BfsNode> bfsQueue = new Queue<BfsNode>(64);
        private readonly HashSet<GridCoordinate> bfsVisitedOffsets = new HashSet<GridCoordinate>();
        private readonly Dictionary<GridCoordinate, bool> pathOffsetFits = new Dictionary<GridCoordinate, bool>();
        private readonly List<GridCoordinate> groupUndersideCells = new List<GridCoordinate>(64);

        private IdleHintPhase phase = IdleHintPhase.Disarmed;
        private float inactivityElapsed;
        private bool isSearching;
        private bool searchHasUnfrozenShredder;
        private int searchPieceIndex;
        private int searchCandidateIndex;
        private int searchGridChecks;
        private bool wasPausedByModalOrBooster;
        private bool wasPausedByTutorial;

        public IdleHintPhase Phase => phase;
        public float InactivityElapsed => inactivityElapsed;
        public bool IsHintActive => phase == IdleHintPhase.Showing &&
                                    (highlightedPieces.Count > 0 || highlightedButtons.Count > 0);
        public IReadOnlyList<PuzzlePiece> HighlightedPieces => highlightedPieces;
        public IReadOnlyList<BoosterButton> HighlightedButtons => highlightedButtons;
        public BoosterButton HighlightedButton => highlightedButtons.Count > 0 ? highlightedButtons[0] : null;

        /// <summary>
        /// Arms the idle hint timer from zero. Called when level input becomes ready,
        /// after entrance lock ends, or on timer-expiry recovery.
        /// </summary>
        public void ArmAndReset()
        {
            ClearVisualHighlight();
            inactivityElapsed = 0f;
            wasPausedByModalOrBooster = false;
            wasPausedByTutorial = false;
            phase = IdleHintPhase.Counting;
        }

        /// <summary>
        /// Arms the coordinator if currently disarmed (for example on OnEnable after
        /// level initialization) without resetting an already-running countdown.
        /// </summary>
        public void ArmIfNeeded()
        {
            if (phase == IdleHintPhase.Disarmed)
                ArmAndReset();
        }

        /// <summary>
        /// Clears any active highlight and resets inactivity elapsed to zero.
        /// Called only on genuine valid player interactions (touching/dragging a movable
        /// piece, moving a piece, or activating an available booster).
        /// </summary>
        public void NotifyValidActivity()
        {
            ClearVisualHighlight();
            inactivityElapsed = 0f;
            wasPausedByModalOrBooster = false;
            wasPausedByTutorial = false;
            if (phase != IdleHintPhase.Disarmed)
                phase = IdleHintPhase.Counting;
        }

        /// <summary>
        /// Synchronizes active hints when board occupancy changes (e.g. reveal/thaw/shred/hammer).
        /// Clears invalidated highlights and allows re-evaluation if previously exhausted.
        /// </summary>
        public void NotifyBoardStateChanged(PrototypeBoard board)
        {
            if (phase == IdleHintPhase.Disarmed)
                return;

            // A running search has already looked at the old board.
            isSearching = false;

            if (phase == IdleHintPhase.Showing && !IsHighlightedTargetStillValidFull(board))
            {
                ClearVisualHighlight();
                inactivityElapsed = 0f;
                phase = IdleHintPhase.Counting;
            }
            else if (phase == IdleHintPhase.Exhausted)
            {
                inactivityElapsed = 0f;
                phase = IdleHintPhase.Counting;
            }
        }

        /// <summary>
        /// Immediately clears all active piece/button highlights and disarms the timer.
        /// </summary>
        public void ClearAndDisarm()
        {
            ClearVisualHighlight();
            ClearScratchBuffers();
            inactivityElapsed = 0f;
            wasPausedByModalOrBooster = false;
            wasPausedByTutorial = false;
            phase = IdleHintPhase.Disarmed;
        }

        private void ClearScratchBuffers()
        {
            groupPiecesBuffer.Clear();
            moveModelsBuffer.Clear();
            otherModelsBuffer.Clear();
            allEligibleModelsPool.Clear();
            candidateGroupStartIndices.Clear();
            candidateGroupCounts.Clear();
            candidateCurrentlyTrapped.Clear();
            candidateCurrentlyCanFall.Clear();
            candidatesBuffer.Clear();
            targetAnchorsBuffer.Clear();
            stepOffsetBuffer.Clear();
            boxBoundsBuffer.Clear();
            frozenShredderBoundsBuffer.Clear();
            visitedCandidatePieceIds.Clear();
            bfsQueue.Clear();
            bfsVisitedOffsets.Clear();
            pathOffsetFits.Clear();
            groupUndersideCells.Clear();
        }

        /// <summary>
        /// Authoritative single check determining whether <paramref name="piece"/> (and its
        /// entire connected joint group) is eligible and has at least one valid move on the grid.
        /// Shared by both drag input reset rules and hint target selection.
        /// </summary>
        public bool HasValidMoveForPiece(PrototypeBoard board, PuzzlePiece piece)
        {
            if (board == null || board.BoardSnapshot == null || board.BoardSnapshot.Grid == null ||
                !IsPieceCandidateEligible(board, piece, out PieceModel model))
            {
                return false;
            }

            if (!board.TryCollectJointGroupModelsForHint(model.Id, moveModelsBuffer) ||
                !AreAllGroupMembersEligible(board, moveModelsBuffer))
            {
                return false;
            }

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            int stride = level != null ? Mathf.Max(1, level.subdivisions) : 4;
            if (CanGroupMoveAnyDirection(board, board.BoardSnapshot.Grid, moveModelsBuffer, stride))
                return true;

            return stride > 1 &&
                   CanGroupMoveAnyDirection(board, board.BoardSnapshot.Grid, moveModelsBuffer, 1);
        }

        public void Tick(PrototypeBoard board, TweenConfig config, float deltaTime)
        {
            if (board == null || !board.IsLevelRunning || board.HasCleared || board.HasFailed ||
                board.IsTimerStarted || board.GameState != GameState.Ready ||
                LevelTimerUI.IsGameOver)
            {
                if (phase != IdleHintPhase.Disarmed)
                    ClearAndDisarm();
                return;
            }

            if (phase == IdleHintPhase.Disarmed)
                return;

            // Entrance lock gates initial input: keep timer reset at 0 until input opens.
            if (board.IsEntranceInputLocked)
            {
                ClearVisualHighlight();
                inactivityElapsed = 0f;
                wasPausedByModalOrBooster = false;
                wasPausedByTutorial = false;
                phase = IdleHintPhase.Counting;
                return;
            }

            bool tutorialActive = board.IsTutorialTargetingActiveForIdleHint();
            // Pause during popups, boosters, freeze/pause owners, and first-use tutorials.
            if (board.IsTimerPaused ||
                board.IsIdleHintPaused ||
                board.IsAwaitingBoosterRewardDismissal ||
                HammerBooster.IsBusy ||
                RocketBooster.IsBusy ||
                tutorialActive)
            {
                if (tutorialActive)
                    wasPausedByTutorial = true;

                if (!wasPausedByModalOrBooster)
                {
                    wasPausedByModalOrBooster = true;
                    if (phase == IdleHintPhase.Showing)
                    {
                        // Hide highlight while overlay/dimmer is visible, but keep
                        // accumulated elapsed time so it can re-appear on resume.
                        ClearVisualHighlight();
                        phase = IdleHintPhase.Counting;
                    }
                }
                return;
            }

            if (wasPausedByTutorial)
            {
                wasPausedByTutorial = false;
                inactivityElapsed = 0f;
            }

            wasPausedByModalOrBooster = false;

            PuzzleDragController dragController = PuzzleDragController.Instance;
            if (dragController != null)
            {
                if (dragController.IsDraggingMovablePieceOrFalling)
                {
                    ClearVisualHighlight();
                    inactivityElapsed = 0f;
                    phase = IdleHintPhase.Counting;
                    return;
                }

                if (dragController.IsHoldingImmovablePiece)
                {
                    // Smart UX edge case: tapping/holding an immovable or trapped piece
                    // pauses progression while held without resetting inactivityElapsed or
                    // clearing an existing helpful hint.
                    return;
                }
            }

            if (phase == IdleHintPhase.Showing)
            {
                if (IsHighlightedTargetStillValidLightweight(board))
                    return;

                ClearVisualHighlight();
                inactivityElapsed = 0f;
                phase = IdleHintPhase.Counting;
            }

            if (phase == IdleHintPhase.Exhausted)
                return;

            inactivityElapsed += Mathf.Max(0f, deltaTime);
            float thresholdSeconds = ResolveDelaySeconds(config, GravityLevelRuntime.CurrentLevelNumber);
            if (inactivityElapsed < thresholdSeconds)
                return;

            if (!isSearching)
                BeginHintSearch(board);

            if (AdvanceHintSearch(board, MaxSearchGridChecksPerTick))
                ShowIdleHint(board, config, FinishHintSearch());
        }

        public static float ResolveDelaySeconds(TweenConfig config, int levelNumber)
        {
            if (config != null)
                return config.GetIdleHintDelaySeconds(levelNumber);

            return levelNumber <= DefaultEarlyLevelThreshold
                ? DefaultEarlyLevelIdleDelay
                : DefaultStandardLevelIdleDelay;
        }

        private void ClearVisualHighlight()
        {
            isSearching = false;
            for (int index = 0; index < highlightedPieces.Count; index++)
            {
                PuzzlePiece piece = highlightedPieces[index];
                if (piece != null)
                    piece.SetIdleHintHighlighted(false);
            }
            highlightedPieces.Clear();

            for (int index = 0; index < highlightedButtons.Count; index++)
            {
                BoosterButton button = highlightedButtons[index];
                if (button != null)
                    button.SetIdleHintHighlighted(false);
            }
            highlightedButtons.Clear();
        }

        private bool IsHighlightedTargetStillValidLightweight(PrototypeBoard board)
        {
            for (int index = highlightedButtons.Count - 1; index >= 0; index--)
            {
                BoosterButton button = highlightedButtons[index];
                if (button == null || !IsButtonStillHintEligible(board, button))
                {
                    if (button != null)
                        button.SetIdleHintHighlighted(false);
                    highlightedButtons.RemoveAt(index);
                }
            }

            if (highlightedPieces.Count > 0)
            {
                for (int index = 0; index < highlightedPieces.Count; index++)
                {
                    PuzzlePiece piece = highlightedPieces[index];
                    if (piece == null || !IsPieceCandidateEligible(board, piece, out _))
                        return false;
                }

                return true;
            }

            return highlightedButtons.Count > 0;
        }

        private bool IsHighlightedTargetStillValidFull(PrototypeBoard board)
        {
            if (highlightedPieces.Count > 0)
            {
                return IsHighlightedTargetStillValidLightweight(board) &&
                       HasValidMoveForPiece(board, highlightedPieces[0]);
            }

            // Force re-evaluation when only booster hints were shown and board occupancy changed
            // (a revealed/thawed piece may now provide a movable/shreddable piece too).
            return false;
        }

        private void ShowIdleHint(PrototypeBoard board, TweenConfig config, PuzzlePiece bestPiece)
        {
            ClearVisualHighlight();

            if (bestPiece != null)
            {
                board.CollectJointGroupPieces(bestPiece, groupPiecesBuffer);
                if (groupPiecesBuffer.Count > 0)
                {
                    for (int index = 0; index < groupPiecesBuffer.Count; index++)
                    {
                        PuzzlePiece member = groupPiecesBuffer[index];
                        if (member == null || member.IsTutorialTargeted)
                            continue;

                        member.SetIdleHintHighlighted(true, config);
                        highlightedPieces.Add(member);
                    }
                    groupPiecesBuffer.Clear();
                }
                else
                {
                    bestPiece.SetIdleHintHighlighted(true, config);
                    highlightedPieces.Add(bestPiece);
                }
            }

            HighlightAvailableBoosterHints(board, config);

            if (highlightedPieces.Count > 0 || highlightedButtons.Count > 0)
            {
                phase = IdleHintPhase.Showing;
                return;
            }

            // Transition to Exhausted so Update never spins BFS every frame when nothing
            // on the board can move and no booster is usable.
            phase = IdleHintPhase.Exhausted;
        }

        private bool TryFindBestMovableHintPiece(PrototypeBoard board, out PuzzlePiece bestPiece)
        {
            BeginHintSearch(board);
            AdvanceHintSearch(board, int.MaxValue);
            bestPiece = FinishHintSearch();
            return bestPiece != null;
        }

        private void BeginHintSearch(PrototypeBoard board)
        {
            ClearScratchBuffers();
            isSearching = true;
            searchPieceIndex = 0;
            searchCandidateIndex = 0;
            searchHasUnfrozenShredder =
                HasAnyActiveUnfrozenShredderLane(board, GravityLevelRuntime.FindLevelToPlay());
        }

        /// <summary>
        /// Looks at one group after another until the budget is spent. Returns
        /// true once every group is rated.
        /// </summary>
        private bool AdvanceHintSearch(PrototypeBoard board, int maxGridChecks)
        {
            if (board == null || board.BoardSnapshot == null || board.BoardSnapshot.Grid == null)
                return true;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            GravityBoardGrid grid = board.BoardSnapshot.Grid;
            int stride = level != null ? Mathf.Max(1, level.subdivisions) : 4;
            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            searchGridChecks = 0;

            while (searchPieceIndex < pieces.Count)
            {
                if (searchGridChecks >= maxGridChecks)
                    return false;

                AddHintCandidate(board, level, grid, stride, pieces[searchPieceIndex++]);
            }

            // Unblock scores compare a candidate with every group, so they need the full list.
            while (searchCandidateIndex < candidatesBuffer.Count)
            {
                if (searchGridChecks >= maxGridChecks)
                    return false;

                RateUnblockScore(board, grid, stride, searchCandidateIndex++);
            }

            return true;
        }

        private PuzzlePiece FinishHintSearch()
        {
            isSearching = false;
            PuzzlePiece bestPiece = null;
            if (candidatesBuffer.Count > 0)
            {
                CandidateGroup best = candidatesBuffer[0];
                for (int index = 1; index < candidatesBuffer.Count; index++)
                {
                    if (IsBetterCandidate(candidatesBuffer[index], best))
                        best = candidatesBuffer[index];
                }

                bestPiece = best.PrimaryPiece;
            }

            ClearScratchBuffers();
            return bestPiece;
        }

        private void AddHintCandidate(
            PrototypeBoard board,
            GravityLevelDefinition level,
            GravityBoardGrid grid,
            int stride,
            PuzzlePiece piece)
        {
            if (!IsPieceCandidateEligible(board, piece, out PieceModel model) ||
                !visitedCandidatePieceIds.Add(model.Id) ||
                !board.TryCollectJointGroupModelsForHint(model.Id, moveModelsBuffer) ||
                moveModelsBuffer.Count == 0)
            {
                return;
            }

            // Mark every member of this joint component visited so we evaluate each
            // connected group exactly once.
            for (int m = 0; m < moveModelsBuffer.Count; m++)
                visitedCandidatePieceIds.Add(moveModelsBuffer[m].Id);

            if (!AreAllGroupMembersEligible(board, moveModelsBuffer))
                return;

            int groupStart = allEligibleModelsPool.Count;
            int groupCount = moveModelsBuffer.Count;
            int lowestY = int.MaxValue;
            int lowestId = int.MaxValue;
            for (int m = 0; m < groupCount; m++)
            {
                PieceModel member = moveModelsBuffer[m];
                allEligibleModelsPool.Add(member);
                lowestY = Mathf.Min(lowestY, member.GetLowestWorldCellY());
                lowestId = Mathf.Min(lowestId, member.Id);
            }

            bool canMoveStride = CanGroupMoveAnyDirection(board, grid, moveModelsBuffer, stride);
            bool canMoveFine = canMoveStride ||
                               (stride > 1 && CanGroupMoveAnyDirection(board, grid, moveModelsBuffer, 1));

            int evalStep = canMoveStride ? stride : 1;
            bool currentlyTrapped = !canMoveFine;
            bool currentlyCanFall = !currentlyTrapped &&
                                    CanGroupStepFromOffset(board, grid, moveModelsBuffer, default, CardinalDirections[0], evalStep);

            int candidateIndex = candidateGroupStartIndices.Count;
            candidateGroupStartIndices.Add(groupStart);
            candidateGroupCounts.Add(groupCount);
            candidateCurrentlyTrapped.Add(currentlyTrapped);
            candidateCurrentlyCanFall.Add(currentlyCanFall);

            if (currentlyTrapped)
                return;

            CandidateGroup candidate = new CandidateGroup
            {
                PrimaryPiece = piece,
                PrimaryPieceId = lowestId,
                GroupIndex = candidateIndex,
                GroupCount = groupCount,
                CanMoveStride = canMoveStride,
                HasClearShredderPath = false,
                ShredderPathSteps = int.MaxValue,
                UnblockScore = 0,
                LowestWorldY = lowestY
            };

            pathOffsetFits.Clear();
            if (searchHasUnfrozenShredder &&
                (TryFindClearShredderPath(
                     board,
                     level,
                     grid,
                     moveModelsBuffer,
                     evalStep,
                     out int shredderSteps) ||
                 (evalStep > 1 && TryFindClearShredderPath(
                     board,
                     level,
                     grid,
                     moveModelsBuffer,
                     1,
                     out shredderSteps))))
            {
                candidate.HasClearShredderPath = true;
                candidate.ShredderPathSteps = shredderSteps;
            }

            candidatesBuffer.Add(candidate);
        }

        private void RateUnblockScore(PrototypeBoard board, GravityBoardGrid grid, int stride, int candidateIndex)
        {
            CandidateGroup candidate = candidatesBuffer[candidateIndex];
            if (candidate.HasClearShredderPath)
                return;

            int step = candidate.CanMoveStride ? stride : 1;
            candidate.UnblockScore = ComputeUnblockScore(board, grid, candidate.GroupIndex, step);
            candidatesBuffer[candidateIndex] = candidate;
        }

        private static bool IsBetterCandidate(in CandidateGroup candidate, in CandidateGroup currentBest)
        {
            if (candidate.HasClearShredderPath != currentBest.HasClearShredderPath)
                return candidate.HasClearShredderPath;

            if (candidate.HasClearShredderPath &&
                candidate.ShredderPathSteps != currentBest.ShredderPathSteps)
            {
                return candidate.ShredderPathSteps < currentBest.ShredderPathSteps;
            }

            bool candidateUnblocks = candidate.UnblockScore > 0;
            bool bestUnblocks = currentBest.UnblockScore > 0;
            if (candidateUnblocks != bestUnblocks)
                return candidateUnblocks;

            if (candidate.UnblockScore != currentBest.UnblockScore)
                return candidate.UnblockScore > currentBest.UnblockScore;

            if (candidate.CanMoveStride != currentBest.CanMoveStride)
                return candidate.CanMoveStride;

            if (candidate.LowestWorldY != currentBest.LowestWorldY)
                return candidate.LowestWorldY < currentBest.LowestWorldY;

            return candidate.PrimaryPieceId < currentBest.PrimaryPieceId;
        }

        private bool IsPieceCandidateEligible(PrototypeBoard board, PuzzlePiece piece, out PieceModel model)
        {
            model = null;
            if (piece == null || !piece.gameObject.activeInHierarchy ||
                piece.IsMovementLocked || piece.IsShredderInteractionLocked ||
                piece.IsTutorialTargeted || board.IsPieceInBoxOrElevatorForHint(piece))
            {
                return false;
            }

            return board.TryGetPieceModel(piece, out model) &&
                   model.IsOnBoard &&
                   model.State == PieceState.Placed;
        }

        private bool AreAllGroupMembersEligible(PrototypeBoard board, IReadOnlyList<PieceModel> groupModels)
        {
            if (groupModels == null || groupModels.Count == 0)
                return false;

            for (int index = 0; index < groupModels.Count; index++)
            {
                PieceModel member = groupModels[index];
                if (member == null || !member.IsOnBoard || member.State != PieceState.Placed)
                    return false;

                PuzzlePiece memberPiece = board.FindActivePiece(member.Id);
                if (memberPiece == null || !memberPiece.gameObject.activeInHierarchy ||
                    memberPiece.IsMovementLocked || memberPiece.IsShredderInteractionLocked ||
                    memberPiece.IsTutorialTargeted || board.IsPieceInBoxOrElevatorForHint(memberPiece))
                {
                    return false;
                }
            }

            return true;
        }

        private bool CanGroupMoveAnyDirection(
            PrototypeBoard board,
            GravityBoardGrid grid,
            IReadOnlyList<PieceModel> groupModels,
            int steps)
        {
            for (int dirIndex = 0; dirIndex < CardinalDirections.Length; dirIndex++)
            {
                if (CanGroupStepFromOffset(board, grid, groupModels, default, CardinalDirections[dirIndex], steps))
                    return true;
            }

            return false;
        }

        private bool CanGroupStepFromOffset(
            PrototypeBoard board,
            GravityBoardGrid grid,
            IReadOnlyList<PieceModel> groupModels,
            GridCoordinate baseOffset,
            GridCoordinate dir,
            int steps)
        {
            if (steps <= 0 || groupModels == null || groupModels.Count == 0)
                return false;

            for (int step = 1; step <= steps; step++)
            {
                GridCoordinate totalOffset = new GridCoordinate(
                    baseOffset.X + dir.X * step,
                    baseOffset.Y + dir.Y * step);
                if (!CanGroupOccupyOffset(board, grid, groupModels, totalOffset))
                    return false;
            }

            return true;
        }

        private bool CanGroupOccupyOffset(
            PrototypeBoard board,
            GravityBoardGrid grid,
            IReadOnlyList<PieceModel> groupModels,
            GridCoordinate offset)
        {
            searchGridChecks++;
            if (groupModels.Count == 1)
            {
                PieceModel model = groupModels[0];
                GridCoordinate targetAnchor = model.Anchor.Offset(offset);
                return board.CanMovePiece(model, targetAnchor) &&
                       grid.CheckPlacementIgnoringPiece(model, targetAnchor, model.Id).IsSuccess;
            }

            targetAnchorsBuffer.Clear();
            for (int index = 0; index < groupModels.Count; index++)
            {
                PieceModel member = groupModels[index];
                GridCoordinate targetAnchor = member.Anchor.Offset(offset);
                if (!board.CanMovePiece(member, targetAnchor))
                    return false;

                targetAnchorsBuffer.Add(targetAnchor);
            }

            return grid.CheckGroupPlacementIgnoringMembers(groupModels, targetAnchorsBuffer).IsSuccess;
        }

        // The path search reaches the same offset from up to four neighbours and
        // again in its fine pass; each offset is checked on the grid only once
        // per group.
        private bool CanPathStepFromOffset(
            PrototypeBoard board,
            GravityBoardGrid grid,
            IReadOnlyList<PieceModel> groupModels,
            GridCoordinate baseOffset,
            GridCoordinate dir,
            int steps)
        {
            for (int step = 1; step <= steps; step++)
            {
                GridCoordinate offset = new GridCoordinate(
                    baseOffset.X + dir.X * step,
                    baseOffset.Y + dir.Y * step);
                if (!pathOffsetFits.TryGetValue(offset, out bool fits))
                {
                    fits = CanGroupOccupyOffset(board, grid, groupModels, offset);
                    pathOffsetFits.Add(offset, fits);
                }

                if (!fits)
                    return false;
            }

            return true;
        }

        private bool TryFindClearShredderPath(
            PrototypeBoard board,
            GravityLevelDefinition level,
            GravityBoardGrid grid,
            IReadOnlyList<PieceModel> groupModels,
            int stepSize,
            out int pathSteps)
        {
            pathSteps = int.MaxValue;
            IReadOnlyList<ShredderCatchZone> zones = ShredderCatchZone.ActiveZones;
            if (level == null || zones.Count == 0 || stepSize <= 0)
                return false;

            bfsQueue.Clear();
            bfsVisitedOffsets.Clear();
            CollectGroupUndersideCells(groupModels);

            GridCoordinate startOffset = default;
            bfsVisitedOffsets.Add(startOffset);
            bfsQueue.Enqueue(new BfsNode(startOffset, 0));

            int maxStates = Mathf.Clamp(
                (grid.Columns / stepSize + 1) * (grid.Rows / stepSize + 1),
                32,
                MaxShredderBfsStates);
            int expanded = 0;

            while (bfsQueue.Count > 0 && expanded < maxStates)
            {
                BfsNode node = bfsQueue.Dequeue();
                expanded++;

                if (node.Depth > 0 && IsGroupAtValidShredderExit(board, level, grid, zones, groupModels, groupUndersideCells, node.Offset))
                {
                    pathSteps = node.Depth * stepSize;
                    return true;
                }

                for (int dirIndex = 0; dirIndex < CardinalDirections.Length; dirIndex++)
                {
                    GridCoordinate dir = CardinalDirections[dirIndex];
                    GridCoordinate nextOffset = new GridCoordinate(
                        node.Offset.X + dir.X * stepSize,
                        node.Offset.Y + dir.Y * stepSize);
                    if (bfsVisitedOffsets.Contains(nextOffset))
                        continue;

                    if (!CanPathStepFromOffset(board, grid, groupModels, node.Offset, dir, stepSize))
                        continue;

                    bfsVisitedOffsets.Add(nextOffset);
                    bfsQueue.Enqueue(new BfsNode(nextOffset, node.Depth + 1));
                }
            }

            return false;
        }

        // Cells with no group cell right below them. The group moves as one body,
        // so this stays the same at every offset of the path search.
        private void CollectGroupUndersideCells(IReadOnlyList<PieceModel> groupModels)
        {
            groupUndersideCells.Clear();
            GridCoordinate down = new GridCoordinate(0, -1);
            for (int memberIndex = 0; memberIndex < groupModels.Count; memberIndex++)
            {
                PieceModel member = groupModels[memberIndex];
                for (int cellIndex = 0; cellIndex < member.LocalCells.Count; cellIndex++)
                {
                    GridCoordinate cell = member.Anchor.Offset(member.LocalCells[cellIndex]);
                    if (!ContainsMovedGroupCell(groupModels, default, cell.Offset(down)))
                        groupUndersideCells.Add(cell);
                }
            }
        }

        private static bool IsGroupAtValidShredderExit(
            PrototypeBoard board,
            GravityLevelDefinition level,
            GravityBoardGrid grid,
            IReadOnlyList<ShredderCatchZone> zones,
            IReadOnlyList<PieceModel> groupModels,
            IReadOnlyList<GridCoordinate> undersideCells,
            GridCoordinate offset)
        {
            bool hasShredderEntryCell = false;
            GridCoordinate down = new GridCoordinate(0, -1);

            for (int cellIndex = 0; cellIndex < undersideCells.Count; cellIndex++)
            {
                GridCoordinate cell = undersideCells[cellIndex].Offset(offset);
                if (cell.Y == 0 && IsInsideAnyActiveUnfrozenShredderLane(board, level, zones, cell))
                {
                    hasShredderEntryCell = true;
                    continue;
                }

                GridCoordinate below = cell.Offset(down);
                GridCellState belowState = grid.GetCellState(below);
                if (belowState == GridCellState.Empty)
                    continue;

                if ((belowState == GridCellState.Occupied || belowState == GridCellState.Reserved) &&
                    grid.TryGetOccupantId(below, out int occupantId) &&
                    ContainsModelId(groupModels, occupantId))
                {
                    // Original cells of our own moved group will be empty once moved.
                    continue;
                }

                return false;
            }

            return hasShredderEntryCell;
        }

        private static bool HasAnyActiveUnfrozenShredderLane(
            PrototypeBoard board,
            GravityLevelDefinition level)
        {
            IReadOnlyList<ShredderCatchZone> zones = ShredderCatchZone.ActiveZones;
            if (level == null || zones.Count == 0)
                return false;

            int fineColumns = level.FineColumns;
            for (int x = 0; x < fineColumns; x++)
            {
                if (IsInsideAnyActiveUnfrozenShredderLane(board, level, zones, new GridCoordinate(x, 0)))
                    return true;
            }

            return false;
        }

        private static bool IsInsideAnyActiveUnfrozenShredderLane(
            PrototypeBoard board,
            GravityLevelDefinition level,
            IReadOnlyList<ShredderCatchZone> zones,
            GridCoordinate cell)
        {
            if (board.IsShredderFineColumnFrozen(cell.X))
                return false;

            Vector2 worldCenter = GravityLevelGridCoordinates.FineCellToWorld(level, cell);
            for (int index = 0; index < zones.Count; index++)
            {
                ShredderCatchZone zone = zones[index];
                if (zone != null && worldCenter.x >= zone.LeftX && worldCenter.x <= zone.RightX)
                    return true;
            }

            return false;
        }

        private static bool ContainsMovedGroupCell(
            IReadOnlyList<PieceModel> groupModels,
            GridCoordinate offset,
            GridCoordinate worldCell)
        {
            for (int m = 0; m < groupModels.Count; m++)
            {
                PieceModel member = groupModels[m];
                GridCoordinate shiftedAnchor = member.Anchor.Offset(offset);
                for (int c = 0; c < member.LocalCells.Count; c++)
                {
                    if (shiftedAnchor.Offset(member.LocalCells[c]).Equals(worldCell))
                        return true;
                }
            }

            return false;
        }

        private static bool ContainsModelId(IReadOnlyList<PieceModel> models, int pieceId)
        {
            for (int index = 0; index < models.Count; index++)
            {
                if (models[index].Id == pieceId)
                    return true;
            }

            return false;
        }

        private int ComputeUnblockScore(
            PrototypeBoard board,
            GravityBoardGrid grid,
            int candidateGroupListIndex,
            int candidateStep)
        {
            CopyEligibleGroupModels(candidateGroupListIndex, moveModelsBuffer);
            stepOffsetBuffer.Clear();
            for (int dirIndex = 0; dirIndex < CardinalDirections.Length; dirIndex++)
            {
                GridCoordinate dir = CardinalDirections[dirIndex];
                if (CanGroupStepFromOffset(board, grid, moveModelsBuffer, default, dir, candidateStep))
                    stepOffsetBuffer.Add(new GridCoordinate(dir.X * candidateStep, dir.Y * candidateStep));
            }

            if (stepOffsetBuffer.Count == 0)
                return 0;

            int bestScore = 0;
            int totalGroups = candidateGroupStartIndices.Count;
            for (int otherIndex = 0; otherIndex < totalGroups; otherIndex++)
            {
                if (otherIndex == candidateGroupListIndex)
                    continue;

                CopyEligibleGroupModels(otherIndex, otherModelsBuffer);
                bool otherTrapped = candidateCurrentlyTrapped[otherIndex];
                bool otherCanFall = candidateCurrentlyCanFall[otherIndex];

                // Check each cardinal direction for the other piece/group that is currently
                // blocked (specifically by candidate's cells) and whether moving candidate
                // to one of its valid immediate step offsets unblocks that move.
                for (int qDirIndex = 0; qDirIndex < CardinalDirections.Length; qDirIndex++)
                {
                    GridCoordinate qDir = CardinalDirections[qDirIndex];
                    if (CanGroupStepFromOffset(board, grid, otherModelsBuffer, default, qDir, candidateStep))
                        continue;

                    if (!CanOtherMoveIfCandidateMoves(
                            board,
                            grid,
                            otherModelsBuffer,
                            qDir,
                            candidateStep,
                            moveModelsBuffer,
                            stepOffsetBuffer))
                    {
                        continue;
                    }

                    int contribution = 1;
                    if (otherTrapped)
                        contribution += 4;
                    if (qDir.Y < 0 && !otherCanFall)
                        contribution += 2;

                    bestScore += contribution;
                    break;
                }
            }

            return bestScore;
        }

        private void CopyEligibleGroupModels(int groupListIndex, List<PieceModel> destination)
        {
            destination.Clear();
            int start = candidateGroupStartIndices[groupListIndex];
            int count = candidateGroupCounts[groupListIndex];
            for (int index = 0; index < count; index++)
                destination.Add(allEligibleModelsPool[start + index]);
        }

        private static bool CanOtherMoveIfCandidateMoves(
            PrototypeBoard board,
            GravityBoardGrid grid,
            IReadOnlyList<PieceModel> otherModels,
            GridCoordinate otherDir,
            int steps,
            IReadOnlyList<PieceModel> candidateModels,
            IReadOnlyList<GridCoordinate> candidateValidOffsets)
        {
            // Verify there is at least one valid immediate offset for candidate such that
            // every fine step of `otherModels` along `otherDir` succeeds on the grid when
            // ignoring candidate's old cells and testing against candidate's new footprint.
            for (int cOffsetIndex = 0; cOffsetIndex < candidateValidOffsets.Count; cOffsetIndex++)
            {
                GridCoordinate cOffset = candidateValidOffsets[cOffsetIndex];
                bool blocked = false;

                for (int step = 1; step <= steps && !blocked; step++)
                {
                    GridCoordinate qOffset = new GridCoordinate(otherDir.X * step, otherDir.Y * step);
                    for (int m = 0; m < otherModels.Count && !blocked; m++)
                    {
                        PieceModel qMember = otherModels[m];
                        GridCoordinate qTargetAnchor = qMember.Anchor.Offset(qOffset);
                        if (!board.CanMovePiece(qMember, qTargetAnchor))
                        {
                            blocked = true;
                            break;
                        }

                        for (int c = 0; c < qMember.LocalCells.Count; c++)
                        {
                            GridCoordinate targetCell = qTargetAnchor.Offset(qMember.LocalCells[c]);
                            if (!grid.IsInside(targetCell))
                            {
                                blocked = true;
                                break;
                            }

                            if (ContainsMovedGroupCell(candidateModels, cOffset, targetCell))
                            {
                                blocked = true;
                                break;
                            }

                            GridCellState state = grid.GetCellState(targetCell);
                            if (state == GridCellState.Empty)
                                continue;

                            if ((state == GridCellState.Occupied || state == GridCellState.Reserved) &&
                                grid.TryGetOccupantId(targetCell, out int occupantId) &&
                                (ContainsModelId(otherModels, occupantId) ||
                                 ContainsModelId(candidateModels, occupantId)))
                            {
                                continue;
                            }

                            blocked = true;
                            break;
                        }
                    }
                }

                if (!blocked)
                    return true;
            }

            return false;
        }

        private void HighlightAvailableBoosterHints(PrototypeBoard board, TweenConfig config)
        {
            if (TryGetAvailableHintButton(BoosterRewardType.Hammer, out BoosterButton hammerButton) &&
                CanHammerTargetAnything(board))
            {
                AddHighlightedButton(hammerButton, config);
            }

            if (TryGetAvailableHintButton(BoosterRewardType.Rocket, out BoosterButton rocketButton) &&
                CanRocketTargetAnything(board))
            {
                AddHighlightedButton(rocketButton, config);
            }

            if (TryGetAvailableHintButton(BoosterRewardType.FreezeTimer, out BoosterButton freezeButton) &&
                IsFreezeTimerHintEligible(board))
            {
                AddHighlightedButton(freezeButton, config);
            }
        }

        private void AddHighlightedButton(BoosterButton button, TweenConfig config)
        {
            if (button == null || highlightedButtons.Contains(button))
                return;

            highlightedButtons.Add(button);
            button.SetIdleHintHighlighted(true, config);
        }

        private static bool TryGetAvailableHintButton(BoosterRewardType type, out BoosterButton button)
        {
            button = BoosterFirstUseTutorialRuntime.GetButton(type);
            return IsButtonBaseEligible(button);
        }

        private static bool IsButtonBaseEligible(BoosterButton button)
        {
            return button != null &&
                   button.gameObject.activeInHierarchy &&
                   button.IsIntroduced &&
                   button.HasUses &&
                   (button.ButtonComponent == null || button.ButtonComponent.interactable);
        }

        private bool IsButtonStillHintEligible(PrototypeBoard board, BoosterButton button)
        {
            if (!IsButtonBaseEligible(button))
                return false;

            if (button.HasBoosterType && button.BoosterType == BoosterRewardType.FreezeTimer)
                return IsFreezeTimerHintEligible(board);

            return true;
        }

        private static bool IsFreezeTimerHintEligible(PrototypeBoard board)
        {
            return board != null &&
                   board.IsTimerActive &&
                   board.IsTimerStarted &&
                   !board.IsTimerPaused &&
                   board.TimeRemaining > 0f &&
                   !LevelTimerUI.IsGameOver;
        }

        private bool CanHammerTargetAnything(PrototypeBoard board)
        {
            boxBoundsBuffer.Clear();
            board.CollectTargetableBoxBounds(boxBoundsBuffer);
            if (boxBoundsBuffer.Count > 0)
                return true;

            frozenShredderBoundsBuffer.Clear();
            board.CollectTargetableFrozenShredderBounds(frozenShredderBoundsBuffer);
            if (frozenShredderBoundsBuffer.Count > 0)
                return true;

            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                PuzzlePiece piece = pieces[index];
                if (piece != null && piece.gameObject.activeInHierarchy &&
                    !piece.IsShredderInteractionLocked && !board.IsPieceInBoxOrElevatorForHint(piece) &&
                    board.CanUseTargetedBooster(piece))
                {
                    return true;
                }
            }

            return false;
        }

        private bool CanRocketTargetAnything(PrototypeBoard board)
        {
            boxBoundsBuffer.Clear();
            board.CollectTargetableBoxBounds(boxBoundsBuffer);
            if (boxBoundsBuffer.Count > 0)
                return true;

            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                PuzzlePiece piece = pieces[index];
                if (piece != null && piece.gameObject.activeInHierarchy &&
                    !piece.IsShredderInteractionLocked && !board.IsPieceInBoxOrElevatorForHint(piece) &&
                    board.CanUseTargetedBooster(piece))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
