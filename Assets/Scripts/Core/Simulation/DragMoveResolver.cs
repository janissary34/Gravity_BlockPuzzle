using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Pure C# drag-stepping, 1:1 corner-beveling, legal sub-cell clamping, and
    /// orthogonal group-traversal resolver. All sub-cell remainders are integer
    /// 1/65536 fine-cell ticks so move scripts stay independent of frame splits.
    /// </summary>
    public sealed class DragMoveResolver
    {
        private readonly IBoardRuleQueries rules;
        private readonly List<int> groupMemberIds = new List<int>(8);
        private readonly List<PieceModel> groupModels = new List<PieceModel>(8);
        private readonly List<GridCoordinate> groupTargetAnchors = new List<GridCoordinate>(8);

        public DragMoveResolver(IBoardRuleQueries rules)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        }

        public bool TryApplyDragDeltaFixed(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            int alignmentStride,
            PieceModel source,
            long deltaTicksX,
            long deltaTicksY,
            ref DragSessionState session,
            out bool committedGridStep)
        {
            committedGridStep = false;
            if (snapshot == null || snapshot.Grid == null || source == null ||
                !session.HasStartAnchor || !source.IsOnBoard ||
                !TryCollectGroupModels(snapshot, joints, source))
            {
                return false;
            }

            bool isCombined = groupModels.Count > 1;
            long offsetX = session.RemainderTicksX;
            long offsetY = session.RemainderTicksY;
            long deltaX = deltaTicksX;
            long deltaY = deltaTicksY;

            int subStep = 0;
            while ((deltaX != 0 || deltaY != 0) && subStep++ < DragSessionState.MaxSubSteps)
            {
                int sideX = ResolveStepDirection(offsetX, deltaX);
                int sideY = ResolveStepDirection(offsetY, deltaY);

                bool xLegal = sideX == 0 ||
                    CanMoveGroupBy(snapshot, joints, source, isCombined, new GridCoordinate(sideX, 0));
                bool yLegal = sideY == 0 ||
                    CanMoveGroupBy(snapshot, joints, source, isCombined, new GridCoordinate(0, sideY));

                if (!xLegal && TryResolveBlockedAxis(
                        snapshot,
                        joints,
                        alignmentStride,
                        source,
                        isCombined,
                        blockedIsHorizontal: true,
                        sideBlocked: sideX,
                        sideFree: sideY,
                        ref offsetX,
                        ref offsetY,
                        ref deltaX,
                        ref deltaY,
                        ref session,
                        ref committedGridStep))
                {
                    continue;
                }

                if (!yLegal && TryResolveBlockedAxis(
                        snapshot,
                        joints,
                        alignmentStride,
                        source,
                        isCombined,
                        blockedIsHorizontal: false,
                        sideBlocked: sideY,
                        sideFree: sideX,
                        ref offsetY,
                        ref offsetX,
                        ref deltaY,
                        ref deltaX,
                        ref session,
                        ref committedGridStep))
                {
                    continue;
                }

                if (deltaX == 0 && deltaY == 0)
                    break;

                sideX = ResolveStepDirection(offsetX, deltaX);
                sideY = ResolveStepDirection(offsetY, deltaY);

                bool diagBlocked = sideX != 0 && sideY != 0 &&
                    !CanMoveGroupBy(snapshot, joints, source, isCombined, new GridCoordinate(sideX, sideY));
                if (diagBlocked)
                {
                    bool xActive = offsetX != 0;
                    bool yActive = offsetY != 0;
                    if (xActive && !yActive)
                    {
                        ResolveOverhangingCornerStep(sideX, sideY, ref offsetX, ref deltaX, ref deltaY);
                        if (deltaX != 0 || deltaY != 0)
                            continue;
                        break;
                    }

                    if (yActive && !xActive)
                    {
                        ResolveOverhangingCornerStep(sideY, sideX, ref offsetY, ref deltaY, ref deltaX);
                        if (deltaX != 0 || deltaY != 0)
                            continue;
                        break;
                    }

                    if (xActive && yActive)
                    {
                        long budget = Math.Max(Math.Abs(deltaX), Math.Abs(deltaY));
                        if (Math.Abs(offsetX) <= Math.Abs(offsetY))
                        {
                            long shrink = Math.Min(Math.Abs(offsetX), budget);
                            offsetX = shrink >= Math.Abs(offsetX) ? 0 : offsetX - sideX * shrink;
                        }
                        else
                        {
                            long shrink = Math.Min(Math.Abs(offsetY), budget);
                            offsetY = shrink >= Math.Abs(offsetY) ? 0 : offsetY - sideY * shrink;
                        }

                        deltaX = 0;
                        deltaY = 0;
                        break;
                    }

                    offsetX = 0;
                    offsetY = 0;
                    if (Math.Abs(deltaX) >= Math.Abs(deltaY))
                        deltaY = 0;
                    else
                        deltaX = 0;
                }

                AdvanceToNextAxisBoundary(
                    ref offsetX,
                    ref offsetY,
                    ref deltaX,
                    ref deltaY);

                bool steppedX = TryCommitFineAxisStep(
                    snapshot,
                    joints,
                    alignmentStride,
                    source,
                    isCombined,
                    horizontalAxis: true,
                    ref offsetX,
                    ref offsetY,
                    ref session);
                bool steppedY = TryCommitFineAxisStep(
                    snapshot,
                    joints,
                    alignmentStride,
                    source,
                    isCombined,
                    horizontalAxis: false,
                    ref offsetX,
                    ref offsetY,
                    ref session);
                committedGridStep |= steppedX || steppedY;

                if (!steppedX && Math.Abs(offsetX) >= DragSessionState.FineCellThresholdTicks)
                {
                    offsetX = (offsetX > 0 ? 1 : -1) * DragSessionState.ClampedMaxRemainderTicks;
                    deltaX = 0;
                }

                if (!steppedY && Math.Abs(offsetY) >= DragSessionState.FineCellThresholdTicks)
                {
                    offsetY = (offsetY > 0 ? 1 : -1) * DragSessionState.ClampedMaxRemainderTicks;
                    deltaY = 0;
                }
            }

            session.RemainderTicksX = offsetX;
            session.RemainderTicksY = offsetY;
            return true;
        }

        public bool ClampRemainderToLegalCells(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel source,
            ref DragSessionState session)
        {
            if (snapshot == null || snapshot.Grid == null || source == null ||
                !session.HasStartAnchor ||
                (session.RemainderTicksX == 0 && session.RemainderTicksY == 0) ||
                !TryCollectGroupModels(snapshot, joints, source))
            {
                return false;
            }

            bool isCombined = groupModels.Count > 1;
            bool changed = false;

            int sideX = session.RemainderTicksX != 0 ? (session.RemainderTicksX > 0 ? 1 : -1) : 0;
            if (sideX != 0 && !CanMoveGroupBy(snapshot, joints, source, isCombined, new GridCoordinate(sideX, 0)))
            {
                session.RemainderTicksX = 0;
                sideX = 0;
                changed = true;
            }

            int sideY = session.RemainderTicksY != 0 ? (session.RemainderTicksY > 0 ? 1 : -1) : 0;
            if (sideY != 0 && !CanMoveGroupBy(snapshot, joints, source, isCombined, new GridCoordinate(0, sideY)))
            {
                session.RemainderTicksY = 0;
                sideY = 0;
                changed = true;
            }

            if (sideX != 0 && sideY != 0 &&
                !CanMoveGroupBy(snapshot, joints, source, isCombined, new GridCoordinate(sideX, sideY)))
            {
                if (Math.Abs(session.RemainderTicksX) <= Math.Abs(session.RemainderTicksY))
                    session.RemainderTicksX = 0;
                else
                    session.RemainderTicksY = 0;
                changed = true;
            }

            return changed;
        }

        public bool CanMoveSelectionBy(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel source,
            GridCoordinate delta)
        {
            if (snapshot == null || snapshot.Grid == null || source == null ||
                !TryCollectGroupModels(snapshot, joints, source))
            {
                return false;
            }

            return CanMoveGroupBy(snapshot, joints, source, groupModels.Count > 1, delta);
        }

        public bool CanTraverseGroupTo(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel source,
            GridCoordinate targetAnchor)
        {
            if (snapshot == null || snapshot.Grid == null || source == null ||
                !TryCollectGroupModels(snapshot, joints, source))
            {
                return false;
            }

            groupTargetAnchors.Clear();
            for (int index = 0; index < groupModels.Count; index++)
                groupTargetAnchors.Add(groupModels[index].Anchor);

            GridCoordinate currentAnchor = source.Anchor;
            int traversalBudget = Math.Max(1, snapshot.Grid.Columns + snapshot.Grid.Rows);
            for (int stepIndex = 0; stepIndex < traversalBudget; stepIndex++)
            {
                if (!FineGridDragStepper.TryGetTraversalSteps(
                        currentAnchor,
                        targetAnchor,
                        out GridCoordinate primaryDelta,
                        out GridCoordinate fallbackDelta))
                {
                    return true;
                }

                if (TryAdvanceTraversalStep(snapshot.Grid, primaryDelta))
                {
                    currentAnchor = currentAnchor.Offset(primaryDelta);
                    continue;
                }

                if ((fallbackDelta.X != 0 || fallbackDelta.Y != 0) &&
                    TryAdvanceTraversalStep(snapshot.Grid, fallbackDelta))
                {
                    currentAnchor = currentAnchor.Offset(fallbackDelta);
                    continue;
                }

                return false;
            }

            return currentAnchor.Equals(targetAnchor);
        }

        public bool TryCommitGroupMove(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel source,
            GridCoordinate targetAnchor,
            bool transitionToPlaced,
            out GridPlacementResult result)
        {
            result = GridPlacementResult.Failure(
                GridPlacementFailureReason.EmptyPiece,
                targetAnchor,
                GridCellState.Empty,
                default);
            if (snapshot == null || snapshot.Grid == null || source == null ||
                !TryCollectGroupModels(snapshot, joints, source))
            {
                return false;
            }

            if (groupModels.Count == 1)
            {
                if (!rules.CanMovePiece(source, targetAnchor))
                    return false;

                if (!snapshot.Grid.TryMoveIgnoringPiece(source, targetAnchor, source.Id, out result))
                    return false;

                if (transitionToPlaced)
                    source.TrySetState(PieceState.Placed);
                return true;
            }

            GridCoordinate delta = new GridCoordinate(
                targetAnchor.X - source.Anchor.X,
                targetAnchor.Y - source.Anchor.Y);

            groupTargetAnchors.Clear();
            for (int index = 0; index < groupModels.Count; index++)
            {
                PieceModel member = groupModels[index];
                GridCoordinate memberTarget = member.Anchor.Offset(delta);
                if (!rules.CanMovePiece(member, memberTarget))
                {
                    result = GridPlacementResult.Failure(
                        GridPlacementFailureReason.EmptyPiece,
                        memberTarget,
                        GridCellState.Empty,
                        default);
                    return false;
                }

                groupTargetAnchors.Add(memberTarget);
            }

            if (!snapshot.Grid.TryMoveGroupIgnoringMembers(groupModels, groupTargetAnchors, out result))
                return false;

            if (transitionToPlaced)
            {
                for (int index = 0; index < groupModels.Count; index++)
                    groupModels[index].TrySetState(PieceState.Placed);
            }

            return true;
        }

        public bool AreAllGroupMembersCanonical(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel source,
            int alignmentStride)
        {
            if (alignmentStride <= 1)
                return true;

            if (snapshot == null || source == null || !TryCollectGroupModels(snapshot, joints, source))
                return false;

            for (int index = 0; index < groupModels.Count; index++)
            {
                if (!GridReleaseSnapPlanner.IsCanonicalAnchor(groupModels[index].Anchor, alignmentStride))
                    return false;
            }

            return true;
        }

        public bool WouldGroupRemainCanonical(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel source,
            GridCoordinate targetAnchor,
            int alignmentStride)
        {
            if (alignmentStride <= 1)
                return true;

            if (snapshot == null || source == null || !TryCollectGroupModels(snapshot, joints, source))
                return false;

            GridCoordinate delta = new GridCoordinate(
                targetAnchor.X - source.Anchor.X,
                targetAnchor.Y - source.Anchor.Y);
            for (int index = 0; index < groupModels.Count; index++)
            {
                if (!GridReleaseSnapPlanner.IsCanonicalAnchor(groupModels[index].Anchor.Offset(delta), alignmentStride))
                    return false;
            }

            return true;
        }

        public void TryRecordCanonicalAnchor(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            int alignmentStride,
            PieceModel source,
            GridCoordinate candidateAnchor,
            ref DragSessionState session)
        {
            if (snapshot == null || source == null)
                return;

            if (GridReleaseSnapPlanner.IsCanonicalAnchor(candidateAnchor, alignmentStride) &&
                AreAllGroupMembersCanonical(snapshot, joints, source, alignmentStride))
            {
                session.LastCanonicalAnchor = candidateAnchor;
                session.HasLastCanonicalAnchor = true;
            }
        }

        private bool TryResolveBlockedAxis(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            int alignmentStride,
            PieceModel source,
            bool isCombined,
            bool blockedIsHorizontal,
            int sideBlocked,
            int sideFree,
            ref long blockedOffset,
            ref long freeOffset,
            ref long blockedDelta,
            ref long freeDelta,
            ref DragSessionState session,
            ref bool committedGridStep)
        {
            if (blockedOffset != 0)
            {
                if (blockedDelta * sideBlocked < 0)
                {
                    long retreat = Math.Min(Math.Abs(blockedOffset), Math.Abs(blockedDelta));
                    blockedOffset -= sideBlocked * retreat;
                    blockedDelta += sideBlocked * retreat;
                    return true;
                }

                blockedOffset = 0;
                blockedDelta = 0;
                return true;
            }

            long inwardBlocked = blockedDelta * sideBlocked;
            if (inwardBlocked <= 0)
            {
                blockedDelta = 0;
                return false;
            }

            // Funnel 1:1 into an adjacent 1-fine-cell opening when already leaned >0.02 fine cells toward it.
            if (Math.Abs(freeOffset) > DragSessionState.AxisDeadzoneTicks && sideFree != 0)
            {
                GridCoordinate freeStep = blockedIsHorizontal
                    ? new GridCoordinate(0, sideFree)
                    : new GridCoordinate(sideFree, 0);
                GridCoordinate funnelStep = blockedIsHorizontal
                    ? new GridCoordinate(sideBlocked, sideFree)
                    : new GridCoordinate(sideFree, sideBlocked);

                if (CanMoveGroupBy(snapshot, joints, source, isCombined, freeStep) &&
                    CanMoveGroupBy(snapshot, joints, source, isCombined, funnelStep))
                {
                    long freeInward = freeDelta * sideFree;
                    long distToBoundary = Math.Max(0, DragSessionState.FineCellThresholdTicks - Math.Abs(freeOffset));
                    if (freeInward >= 0)
                    {
                        long drive = Math.Max(freeInward, inwardBlocked);
                        long stepMag = Math.Min(distToBoundary, drive);
                        long freeUsed = Math.Min(freeInward, stepMag);
                        long blockedUsed = Math.Min(inwardBlocked, Math.Max(0, stepMag - freeUsed));
                        freeOffset += sideFree * stepMag;
                        freeDelta -= sideFree * freeUsed;
                        blockedDelta -= sideBlocked * blockedUsed;
                    }
                    else
                    {
                        long away = -freeInward;
                        long bevel = inwardBlocked - away;
                        if (bevel > 0)
                        {
                            long stepMag = Math.Min(distToBoundary, bevel);
                            long freeUsed = stepMag == bevel ? away : (away * stepMag) / bevel;
                            long blockedUsed = stepMag == bevel ? inwardBlocked : (inwardBlocked * stepMag) / bevel;
                            freeOffset += sideFree * stepMag;
                            freeDelta += sideFree * freeUsed;
                            blockedDelta -= sideBlocked * blockedUsed;
                        }
                        else
                        {
                            blockedDelta = 0;
                            return false;
                        }
                    }

                    long offsetXCopy = blockedIsHorizontal ? blockedOffset : freeOffset;
                    long offsetYCopy = blockedIsHorizontal ? freeOffset : blockedOffset;
                    if (TryCommitFineAxisStep(
                            snapshot,
                            joints,
                            alignmentStride,
                            source,
                            isCombined,
                            horizontalAxis: !blockedIsHorizontal,
                            ref offsetXCopy,
                            ref offsetYCopy,
                            ref session))
                    {
                        committedGridStep = true;
                        blockedOffset = blockedIsHorizontal ? offsetXCopy : offsetYCopy;
                        freeOffset = blockedIsHorizontal ? offsetYCopy : offsetXCopy;
                    }
                    else if (Math.Abs(freeOffset) >= DragSessionState.FineCellThresholdTicks)
                    {
                        freeOffset = sideFree * DragSessionState.ClampedMaxRemainderTicks;
                        freeDelta = 0;
                        blockedDelta = 0;
                    }

                    return true;
                }
            }

            blockedDelta = 0;
            return false;
        }

        private static void ResolveOverhangingCornerStep(
            int sideActive,
            int sideBlocked,
            ref long activeOffset,
            ref long activeDelta,
            ref long blockedDelta)
        {
            if (activeDelta * sideActive < 0)
            {
                long retreat = Math.Min(Math.Abs(activeOffset), Math.Abs(activeDelta));
                activeOffset -= sideActive * retreat;
                activeDelta += sideActive * retreat;
                return;
            }

            long outward = Math.Max(0, activeDelta * sideActive);
            long inwardBlocked = Math.Max(0, blockedDelta * sideBlocked);
            if (inwardBlocked <= outward)
            {
                blockedDelta = 0;
                return;
            }

            long bevel = inwardBlocked - outward;
            long distToZero = Math.Abs(activeOffset);
            if (distToZero <= bevel)
            {
                activeOffset = 0;
                activeDelta = 0;
                blockedDelta -= sideBlocked * (outward + distToZero);
            }
            else
            {
                activeOffset -= sideActive * bevel;
                activeDelta = 0;
                blockedDelta = 0;
            }
        }

        private static void AdvanceToNextAxisBoundary(
            ref long offsetX,
            ref long offsetY,
            ref long deltaX,
            ref long deltaY)
        {
            ComputeAxisBoundaryFraction(offsetX, deltaX, out long numX, out long denX, out bool hitsX, out long targetX);
            ComputeAxisBoundaryFraction(offsetY, deltaY, out long numY, out long denY, out bool hitsY, out long targetY);

            long leftCross = numX * denY;
            long rightCross = numY * denX;
            bool xFirstOrTie = leftCross <= rightCross;
            bool yFirstOrTie = rightCross <= leftCross;
            long tNum = xFirstOrTie ? numX : numY;
            long tDen = xFirstOrTie ? denX : denY;

            if (tNum <= 0)
            {
                deltaX = 0;
                deltaY = 0;
                return;
            }

            if (tNum >= tDen)
            {
                offsetX += deltaX;
                offsetY += deltaY;
                deltaX = 0;
                deltaY = 0;
                return;
            }

            long stepX = xFirstOrTie && hitsX ? targetX - offsetX : (deltaX * tNum) / tDen;
            long stepY = yFirstOrTie && hitsY ? targetY - offsetY : (deltaY * tNum) / tDen;
            offsetX += stepX;
            offsetY += stepY;
            deltaX -= stepX;
            deltaY -= stepY;
        }

        private static void ComputeAxisBoundaryFraction(
            long currentOffset,
            long axisDelta,
            out long num,
            out long den,
            out bool hitsBoundary,
            out long boundaryTarget)
        {
            if (axisDelta == 0)
            {
                num = 1;
                den = 1;
                hitsBoundary = false;
                boundaryTarget = currentOffset;
                return;
            }

            long targetOffset = currentOffset + axisDelta;
            if ((currentOffset > 0 && targetOffset < 0) ||
                (currentOffset < 0 && targetOffset > 0))
            {
                den = Math.Abs(axisDelta);
                num = Math.Min(den, Math.Abs(currentOffset));
                hitsBoundary = true;
                boundaryTarget = 0;
                return;
            }

            long threshold = axisDelta > 0
                ? DragSessionState.FineCellThresholdTicks
                : -DragSessionState.FineCellThresholdTicks;
            if (Math.Abs(targetOffset) >= DragSessionState.FineCellThresholdTicks)
            {
                den = Math.Abs(axisDelta);
                long dist = axisDelta > 0 ? threshold - currentOffset : currentOffset - threshold;
                num = Math.Max(0, Math.Min(den, dist));
                hitsBoundary = true;
                boundaryTarget = threshold;
                return;
            }

            num = 1;
            den = 1;
            hitsBoundary = false;
            boundaryTarget = targetOffset;
        }

        private bool TryCommitFineAxisStep(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            int alignmentStride,
            PieceModel source,
            bool isCombined,
            bool horizontalAxis,
            ref long offsetX,
            ref long offsetY,
            ref DragSessionState session)
        {
            long axisOffset = horizontalAxis ? offsetX : offsetY;
            if (Math.Abs(axisOffset) < DragSessionState.FineCellThresholdTicks)
                return false;

            int stepDir = axisOffset > 0 ? 1 : -1;
            GridCoordinate step = horizontalAxis
                ? new GridCoordinate(stepDir, 0)
                : new GridCoordinate(0, stepDir);

            long perpOffset = horizontalAxis ? offsetY : offsetX;
            if (perpOffset != 0)
            {
                int perpDir = perpOffset > 0 ? 1 : -1;
                GridCoordinate combinedDelta = horizontalAxis
                    ? new GridCoordinate(stepDir, perpDir)
                    : new GridCoordinate(perpDir, stepDir);
                if (!CanMoveGroupBy(snapshot, joints, source, isCombined, combinedDelta))
                    return false;
            }

            if (!TryCommitGroupMove(snapshot, joints, source, source.Anchor.Offset(step), transitionToPlaced: false, out _))
                return false;

            TryRecordCanonicalAnchor(snapshot, joints, alignmentStride, source, source.Anchor, ref session);
            if (horizontalAxis)
                offsetX = 0;
            else
                offsetY = 0;
            return true;
        }

        private bool CanMoveGroupBy(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel source,
            bool isCombined,
            GridCoordinate delta)
        {
            if (!isCombined)
            {
                GridCoordinate targetAnchor = source.Anchor.Offset(delta);
                return rules.CanMovePiece(source, targetAnchor) &&
                       snapshot.Grid.CheckPlacementIgnoringPiece(source, targetAnchor, source.Id).IsSuccess;
            }

            if (!TryCollectGroupModels(snapshot, joints, source))
                return false;

            groupTargetAnchors.Clear();
            for (int index = 0; index < groupModels.Count; index++)
            {
                PieceModel member = groupModels[index];
                GridCoordinate memberTarget = member.Anchor.Offset(delta);
                if (!rules.CanMovePiece(member, memberTarget))
                    return false;

                groupTargetAnchors.Add(memberTarget);
            }

            return snapshot.Grid.CheckGroupPlacementIgnoringMembers(groupModels, groupTargetAnchors).IsSuccess;
        }

        private bool TryAdvanceTraversalStep(GravityBoardGrid grid, GridCoordinate delta)
        {
            for (int index = 0; index < groupModels.Count; index++)
            {
                GridCoordinate nextAnchor = groupTargetAnchors[index].Offset(delta);
                if (!rules.CanMovePiece(groupModels[index], nextAnchor))
                    return false;
            }

            for (int index = 0; index < groupTargetAnchors.Count; index++)
                groupTargetAnchors[index] = groupTargetAnchors[index].Offset(delta);

            if (!grid.CheckGroupPlacementIgnoringMembers(groupModels, groupTargetAnchors).IsSuccess)
            {
                for (int index = 0; index < groupTargetAnchors.Count; index++)
                {
                    GridCoordinate back = groupTargetAnchors[index];
                    groupTargetAnchors[index] = new GridCoordinate(back.X - delta.X, back.Y - delta.Y);
                }

                return false;
            }

            return true;
        }

        private bool TryCollectGroupModels(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel source)
        {
            groupModels.Clear();
            if (joints == null)
            {
                groupModels.Add(source);
                return true;
            }

            joints.CollectGroupMembers(source.Id, groupMemberIds);
            if (groupMemberIds.Count == 0)
            {
                groupModels.Add(source);
                return true;
            }

            for (int index = 0; index < groupMemberIds.Count; index++)
            {
                if (!snapshot.TryGetPiece(groupMemberIds[index], out PieceModel member) || !member.IsOnBoard)
                {
                    groupModels.Clear();
                    return false;
                }

                groupModels.Add(member);
            }

            return groupModels.Count > 0;
        }

        private static int ResolveStepDirection(long offset, long delta)
        {
            if (offset != 0)
                return offset > 0 ? 1 : -1;
            if (delta != 0)
                return delta > 0 ? 1 : -1;
            return 0;
        }
    }
}
