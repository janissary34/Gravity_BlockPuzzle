using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    public enum ReleaseFallbackOutcome
    {
        Failed = 0,
        RestoredLastCanonical = 1,
        RestoredStartAnchor = 2,
        RestoredCurrentCanonical = 3,
        HeldOffCanonical = 4,
    }

    /// <summary>
    /// Pure C# canonical release snap, fallback restoration, and pending
    /// off-lattice resettle resolver. Keeps drop-alignment rules identical
    /// across initial release and delayed retries when transient blockers clear.
    /// </summary>
    public sealed class ReleaseSnapResolver
    {
        private readonly DragMoveResolver dragResolver;
        private readonly IBoardRuleQueries rules;
        private readonly List<GridCoordinate> candidateBuffer = new List<GridCoordinate>(32);
        private readonly List<int> groupMemberIds = new List<int>(8);
        private readonly List<PieceModel> groupModels = new List<PieceModel>(8);
        private readonly List<GridCoordinate> groupAnchors = new List<GridCoordinate>(8);

        public ReleaseSnapResolver(DragMoveResolver dragResolver, IBoardRuleQueries rules)
        {
            this.dragResolver = dragResolver ?? throw new ArgumentNullException(nameof(dragResolver));
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        }

        public bool TryCommitCanonicalSnapRelease(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            int alignmentStride,
            PieceModel source,
            GridCoordinate visualAnchor,
            DragSessionState session,
            out GridCoordinate committedAnchor)
        {
            committedAnchor = default;
            if (snapshot == null || snapshot.Grid == null || source == null || !source.IsOnBoard)
                return false;

            GridReleaseSnapPlanner.CollectCanonicalCandidates(
                visualAnchor,
                source.Anchor,
                session.HasLastCanonicalAnchor,
                session.LastCanonicalAnchor,
                session.HasStartAnchor,
                session.StartAnchor,
                alignmentStride,
                candidateBuffer);

            bool isCombined = TryCollectGroupModels(snapshot, joints, source) && groupModels.Count > 1;
            if (TryCommitFirstTraversableCandidate(
                    snapshot,
                    joints,
                    alignmentStride,
                    source,
                    requireAllMembersCanonical: isCombined,
                    out committedAnchor))
            {
                return true;
            }

            if (isCombined && TryCommitFirstTraversableCandidate(
                    snapshot,
                    joints,
                    alignmentStride,
                    source,
                    requireAllMembersCanonical: false,
                    out committedAnchor))
            {
                return true;
            }

            return false;
        }

        public ReleaseFallbackOutcome TryRestoreDragEndFallback(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            int alignmentStride,
            PieceModel source,
            DragSessionState session,
            out GridCoordinate restoredAnchor)
        {
            restoredAnchor = default;
            if (snapshot == null || snapshot.Grid == null || source == null || !source.IsOnBoard)
                return ReleaseFallbackOutcome.Failed;

            if (session.HasLastCanonicalAnchor &&
                GridReleaseSnapPlanner.IsCanonicalAnchor(session.LastCanonicalAnchor, alignmentStride) &&
                dragResolver.CanTraverseGroupTo(snapshot, joints, source, session.LastCanonicalAnchor) &&
                dragResolver.TryCommitGroupMove(
                    snapshot,
                    joints,
                    source,
                    session.LastCanonicalAnchor,
                    transitionToPlaced: true,
                    out _))
            {
                restoredAnchor = session.LastCanonicalAnchor;
                return ReleaseFallbackOutcome.RestoredLastCanonical;
            }

            if (session.HasStartAnchor &&
                GridReleaseSnapPlanner.IsCanonicalAnchor(session.StartAnchor, alignmentStride) &&
                dragResolver.CanTraverseGroupTo(snapshot, joints, source, session.StartAnchor) &&
                dragResolver.TryCommitGroupMove(
                    snapshot,
                    joints,
                    source,
                    session.StartAnchor,
                    transitionToPlaced: true,
                    out _))
            {
                restoredAnchor = session.StartAnchor;
                return ReleaseFallbackOutcome.RestoredStartAnchor;
            }

            GridCoordinate currentAnchor = source.Anchor;
            if (!dragResolver.TryCommitGroupMove(
                    snapshot,
                    joints,
                    source,
                    currentAnchor,
                    transitionToPlaced: true,
                    out _))
            {
                return ReleaseFallbackOutcome.Failed;
            }

            restoredAnchor = currentAnchor;
            if (alignmentStride > 1 && !GridReleaseSnapPlanner.IsCanonicalAnchor(currentAnchor, alignmentStride))
                return ReleaseFallbackOutcome.HeldOffCanonical;

            return ReleaseFallbackOutcome.RestoredCurrentCanonical;
        }

        public bool TryResettlePendingCanonical(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            int alignmentStride,
            PieceModel source,
            out GridCoordinate resettledAnchor)
        {
            resettledAnchor = default;
            if (snapshot == null || snapshot.Grid == null || source == null ||
                !source.IsOnBoard || source.State != PieceState.Placed ||
                alignmentStride <= 1 ||
                dragResolver.AreAllGroupMembersCanonical(snapshot, joints, source, alignmentStride))
            {
                return false;
            }

            if (IsGroupSupportedByShredderReservation(snapshot, joints, source))
                return false;

            GridReleaseSnapPlanner.CollectCanonicalCandidates(
                source.Anchor,
                source.Anchor,
                hasLastCanonicalAnchor: false,
                lastCanonicalAnchor: default,
                hasStartAnchor: false,
                startAnchor: default,
                alignmentStride,
                candidateBuffer);

            bool isCombined = groupModels.Count > 1;
            if (TryCommitFirstTraversableCandidate(
                    snapshot,
                    joints,
                    alignmentStride,
                    source,
                    requireAllMembersCanonical: isCombined,
                    out resettledAnchor))
            {
                return true;
            }

            return isCombined && TryCommitFirstTraversableCandidate(
                snapshot,
                joints,
                alignmentStride,
                source,
                requireAllMembersCanonical: false,
                out resettledAnchor);
        }

        private bool TryCommitFirstTraversableCandidate(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            int alignmentStride,
            PieceModel source,
            bool requireAllMembersCanonical,
            out GridCoordinate committedAnchor)
        {
            committedAnchor = default;
            for (int index = 0; index < candidateBuffer.Count; index++)
            {
                GridCoordinate candidate = candidateBuffer[index];
                if (requireAllMembersCanonical &&
                    !dragResolver.WouldGroupRemainCanonical(snapshot, joints, source, candidate, alignmentStride))
                {
                    continue;
                }

                if (!dragResolver.CanTraverseGroupTo(snapshot, joints, source, candidate))
                    continue;

                if (!dragResolver.TryCommitGroupMove(
                        snapshot,
                        joints,
                        source,
                        candidate,
                        transitionToPlaced: true,
                        out _))
                {
                    continue;
                }

                committedAnchor = candidate;
                return true;
            }

            return false;
        }

        private bool IsGroupSupportedByShredderReservation(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel source)
        {
            if (!TryCollectGroupModels(snapshot, joints, source))
                return false;

            groupAnchors.Clear();
            for (int index = 0; index < groupModels.Count; index++)
                groupAnchors.Add(groupModels[index].Anchor);

            return rules.IsLandingSupportedByShredder(groupModels, groupAnchors);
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
    }
}
