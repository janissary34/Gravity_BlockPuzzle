using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Settles grid gravity in one step. Every unsupported resting piece or
    /// combined group drops to its landing cell, lowest landing first, until
    /// nothing can fall. The result depends only on the committed board, so
    /// the same moves always produce the same board, whatever the animation
    /// timing. Presentation plays the returned moves afterwards.
    /// </summary>
    public sealed class GravityResolver
    {
        private static readonly GridCoordinate Down = new GridCoordinate(0, -1);

        private readonly IBoardRuleQueries rules;
        private readonly Func<PieceModel, GridCoordinate, bool> canMovePiece;
        private readonly List<int> groupMemberIds = new List<int>();
        private readonly List<PieceModel> groupModels = new List<PieceModel>();
        private readonly List<GridCoordinate> groupTargets = new List<GridCoordinate>();
        private readonly List<GridCoordinate> trimmedTargets = new List<GridCoordinate>();
        private readonly List<PieceModel> selectedModels = new List<PieceModel>();
        private readonly List<GridCoordinate> selectedSources = new List<GridCoordinate>();
        private readonly List<GridCoordinate> selectedTargets = new List<GridCoordinate>();
        // A list, not a set: lookups stay deterministic and the count is small.
        private readonly List<int> rejectedPieceIds = new List<int>();
        private readonly HashSet<int> coupledMemberIds = new HashSet<int>();
        private readonly HashSet<int> evaluatedPieceIds = new HashSet<int>();
        private readonly HashSet<int> heldPieceIds = new HashSet<int>();
        private readonly List<PieceJointGraph.Joint> jointBuffer = new List<PieceJointGraph.Joint>();
        private readonly List<SupportEdge> supportEdges = new List<SupportEdge>();

        public GravityResolver(IBoardRuleQueries rules)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            canMovePiece = rules.CanMovePiece;
        }

        /// <summary>
        /// Commits every legal gravity move until the board is at rest and
        /// appends them to <paramref name="committedMoves"/> in commit order.
        /// Each move drops one piece by at least one fine row, so the commit
        /// count is bounded by pieces x rows; reaching that bound means a
        /// rule loop and stops the resolve with
        /// <paramref name="hitIterationLimit"/> set.
        /// </summary>
        public bool ResolveToRest(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            int alignmentStride,
            List<GridGravityMove> committedMoves,
            out bool hitIterationLimit)
        {
            hitIterationLimit = false;
            if (snapshot == null || snapshot.Grid == null || committedMoves == null)
                return false;

            int firstMoveIndex = committedMoves.Count;
            int maxCommits = Math.Max(1, snapshot.Pieces.Count) * Math.Max(1, snapshot.Grid.Rows);
            int commitCount = 0;
            rejectedPieceIds.Clear();
            while (TrySelectLowestLandingGroup(snapshot, joints, alignmentStride))
            {
                if (commitCount >= maxCommits)
                {
                    hitIterationLimit = true;
                    break;
                }

                if (!snapshot.Grid.TryMoveGroupIgnoringMembers(selectedModels, selectedTargets, out _))
                {
                    for (int index = 0; index < selectedModels.Count; index++)
                        rejectedPieceIds.Add(selectedModels[index].Id);
                    continue;
                }

                commitCount++;
                for (int index = 0; index < selectedModels.Count; index++)
                {
                    committedMoves.Add(new GridGravityMove(
                        selectedModels[index].Id,
                        selectedSources[index],
                        selectedTargets[index]));
                }
            }

            ClearSelection();
            rejectedPieceIds.Clear();
            return committedMoves.Count > firstMoveIndex;
        }

        // Picks the group with the lowest landing row; the smallest piece id
        // breaks ties. Lower landings commit first so they open space above.
        // When no single joint group can fall on its own, a second pass couples
        // mutually supporting eligible pieces (for example a 1x1 piece resting
        // inside a C-shaped joint group) so the whole stack drops together.
        private bool TrySelectLowestLandingGroup(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            int alignmentStride)
        {
            CollectHeldPieces(snapshot, joints);
            if (heldPieceIds.Count == snapshot.Pieces.Count)
            {
                ClearSelection();
                return false;
            }

            return TrySelectLowestGroup(snapshot, joints, alignmentStride, coupleSupportedBlockers: false) ||
                   TrySelectLowestGroup(snapshot, joints, alignmentStride, coupleSupportedBlockers: true);
        }

        /// <summary>
        /// Finds the pieces that cannot drop even one row: the ones that may
        /// not fall, rest on a wall or the floor, rest on such a piece, or are
        /// joined to one. Most boards are asked while everything is at rest,
        /// and this answers that without planning a single fall.
        /// </summary>
        private void CollectHeldPieces(LevelBoardSnapshot snapshot, PieceJointGraph joints)
        {
            heldPieceIds.Clear();
            supportEdges.Clear();
            IReadOnlyList<PieceModel> pieces = snapshot.Pieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                PieceModel piece = pieces[index];
                if (piece != null && (!IsEligible(piece) || RestsOnWall(snapshot.Grid, piece)))
                    heldPieceIds.Add(piece.Id);
            }

            if (joints != null)
            {
                joints.CollectJoints(jointBuffer);
                for (int index = 0; index < jointBuffer.Count; index++)
                {
                    supportEdges.Add(new SupportEdge(jointBuffer[index].MemberA, jointBuffer[index].MemberB));
                    supportEdges.Add(new SupportEdge(jointBuffer[index].MemberB, jointBuffer[index].MemberA));
                }
            }

            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int index = 0; index < supportEdges.Count; index++)
                {
                    if (heldPieceIds.Contains(supportEdges[index].SupportId))
                        changed |= heldPieceIds.Add(supportEdges[index].PieceId);
                }
            }
        }

        /// <summary>True on a wall or the floor; otherwise notes which pieces lie directly below.</summary>
        private bool RestsOnWall(GravityBoardGrid grid, PieceModel piece)
        {
            int firstEdge = supportEdges.Count;
            IReadOnlyList<GridCoordinate> localCells = piece.LocalCells;
            for (int index = 0; index < localCells.Count; index++)
            {
                GridCoordinate below = piece.GetWorldCell(index).Offset(Down);
                GridCellState state = grid.GetCellState(below);
                if (state == GridCellState.Blocked)
                    return true;

                // Shredder reservations are left to the full check.
                if (state != GridCellState.Occupied)
                    continue;

                int supportId = grid.GetOccupantId(below);
                if (supportId != piece.Id &&
                    (supportEdges.Count == firstEdge || supportEdges[supportEdges.Count - 1].SupportId != supportId))
                {
                    supportEdges.Add(new SupportEdge(piece.Id, supportId));
                }
            }

            return false;
        }

        private bool TrySelectLowestGroup(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            int alignmentStride,
            bool coupleSupportedBlockers)
        {
            ClearSelection();
            evaluatedPieceIds.Clear();
            int selectedLandingY = int.MaxValue;
            int selectedPieceId = int.MaxValue;
            IReadOnlyList<PieceModel> pieces = snapshot.Pieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                PieceModel piece = pieces[index];
                if (piece == null || heldPieceIds.Contains(piece.Id))
                    continue;

                if (!coupleSupportedBlockers && !evaluatedPieceIds.Add(piece.Id))
                    continue;

                if (coupleSupportedBlockers && !HasImmediateOccupiedSupportBelow(snapshot.Grid, piece))
                    continue;

                bool collected = coupleSupportedBlockers
                    ? TryCollectCoupledFallGroup(snapshot, joints, piece)
                    : IsEligible(piece) && TryCollectEligibleGroup(snapshot, joints, piece);
                if (!collected)
                    continue;

                if (!coupleSupportedBlockers && groupModels.Count > 1)
                {
                    for (int member = 0; member < groupModels.Count; member++)
                        evaluatedPieceIds.Add(groupModels[member].Id);
                }

                if (!TryPlanGroupFall(snapshot.Grid, alignmentStride))
                    continue;

                int landingY = int.MaxValue;
                int pieceId = int.MaxValue;
                for (int member = 0; member < groupModels.Count; member++)
                {
                    landingY = Math.Min(landingY, groupTargets[member].Y);
                    pieceId = Math.Min(pieceId, groupModels[member].Id);
                }

                if (landingY > selectedLandingY ||
                    (landingY == selectedLandingY && pieceId >= selectedPieceId))
                {
                    continue;
                }

                ClearSelection();
                for (int member = 0; member < groupModels.Count; member++)
                {
                    selectedModels.Add(groupModels[member]);
                    selectedSources.Add(groupModels[member].Anchor);
                    selectedTargets.Add(groupTargets[member]);
                }

                selectedLandingY = landingY;
                selectedPieceId = pieceId;
            }

            return selectedModels.Count > 0;
        }

        private static bool HasImmediateOccupiedSupportBelow(GravityBoardGrid grid, PieceModel piece)
        {
            if (grid == null || piece == null || !piece.IsOnBoard)
                return false;

            IReadOnlyList<GridCoordinate> localCells = piece.LocalCells;
            for (int index = 0; index < localCells.Count; index++)
            {
                GridCoordinate below = piece.GetWorldCell(index).Offset(Down);
                if (!grid.IsInside(below))
                    continue;

                if (grid.GetCellState(below) == GridCellState.Occupied &&
                    grid.TryGetOccupantId(below, out int occupantId) &&
                    occupantId != piece.Id)
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsEligible(PieceModel piece)
        {
            return piece != null &&
                   piece.IsOnBoard &&
                   piece.State == PieceState.Placed &&
                   !rejectedPieceIds.Contains(piece.Id) &&
                   rules.CanParticipateInGravity(piece);
        }

        private bool TryCollectEligibleGroup(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel piece)
        {
            groupModels.Clear();
            if (joints != null)
                joints.CollectGroupMembers(piece.Id, groupMemberIds);
            else
                groupMemberIds.Clear();

            if (groupMemberIds.Count == 0)
            {
                groupModels.Add(piece);
                return true;
            }

            for (int index = 0; index < groupMemberIds.Count; index++)
            {
                if (!snapshot.TryGetPiece(groupMemberIds[index], out PieceModel member) ||
                    !IsEligible(member))
                {
                    groupModels.Clear();
                    return false;
                }

                groupModels.Add(member);
            }

            return true;
        }

        private bool TryCollectCoupledFallGroup(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel seedPiece)
        {
            if (!IsEligible(seedPiece) || !TryCollectEligibleGroup(snapshot, joints, seedPiece))
                return false;

            coupledMemberIds.Clear();
            for (int index = 0; index < groupModels.Count; index++)
                coupledMemberIds.Add(groupModels[index].Id);

            GravityBoardGrid grid = snapshot.Grid;
            for (int modelIndex = 0; modelIndex < groupModels.Count; modelIndex++)
            {
                PieceModel member = groupModels[modelIndex];
                GridCoordinate downAnchor = member.Anchor.Offset(Down);
                if (!canMovePiece(member, downAnchor))
                {
                    groupModels.Clear();
                    return false;
                }

                IReadOnlyList<GridCoordinate> localCells = member.LocalCells;
                for (int cellIndex = 0; cellIndex < localCells.Count; cellIndex++)
                {
                    GridCoordinate targetCell = new GridCoordinate(
                        downAnchor.X + localCells[cellIndex].X,
                        downAnchor.Y + localCells[cellIndex].Y);
                    if (!grid.IsInside(targetCell))
                    {
                        groupModels.Clear();
                        return false;
                    }

                    GridCellState state = grid.GetCellState(targetCell);
                    if (state == GridCellState.Empty)
                        continue;

                    if (state != GridCellState.Occupied ||
                        !grid.TryGetOccupantId(targetCell, out int occupantId))
                    {
                        groupModels.Clear();
                        return false;
                    }

                    if (coupledMemberIds.Contains(occupantId))
                        continue;

                    if (!snapshot.TryGetPiece(occupantId, out PieceModel blocker) ||
                        !IsEligible(blocker) ||
                        !TryAppendEligibleJointGroup(snapshot, joints, blocker))
                    {
                        groupModels.Clear();
                        return false;
                    }
                }
            }

            return true;
        }

        private bool TryAppendEligibleJointGroup(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel piece)
        {
            if (joints != null)
                joints.CollectGroupMembers(piece.Id, groupMemberIds);
            else
                groupMemberIds.Clear();

            if (groupMemberIds.Count == 0)
            {
                if (coupledMemberIds.Add(piece.Id))
                    groupModels.Add(piece);
                return true;
            }

            for (int index = 0; index < groupMemberIds.Count; index++)
            {
                int memberId = groupMemberIds[index];
                if (coupledMemberIds.Contains(memberId))
                    continue;

                if (!snapshot.TryGetPiece(memberId, out PieceModel member) || !IsEligible(member))
                    return false;

                coupledMemberIds.Add(memberId);
                groupModels.Add(member);
            }

            return true;
        }

        // A group falls as one: a support under any member stops all of them.
        // On a coarse lattice the landing is lifted to the nearest canonical
        // row unless the group rests on a shredder reservation.
        private bool TryPlanGroupFall(GravityBoardGrid grid, int alignmentStride)
        {
            if (!grid.TryGetGroupFallTarget(groupModels, groupTargets, canMovePiece))
                return false;

            if (alignmentStride <= 1 ||
                AreAllCanonicalY(groupTargets, alignmentStride) ||
                rules.IsLandingSupportedByShredder(groupModels, groupTargets))
            {
                return true;
            }

            return TryTrimToCanonicalY(grid, alignmentStride);
        }

        private bool TryTrimToCanonicalY(GravityBoardGrid grid, int alignmentStride)
        {
            int rawFallDistance = groupModels[0].Anchor.Y - groupTargets[0].Y;
            int stride = Math.Max(1, alignmentStride);
            int baseY = groupTargets[0].Y;
            int rem = ((baseY % stride) + stride) % stride;
            int firstLift = rem == 0 ? stride : stride - rem;

            for (int lift = firstLift; lift < rawFallDistance; lift += stride)
            {
                trimmedTargets.Clear();
                bool allCanonicalY = true;
                for (int index = 0; index < groupModels.Count; index++)
                {
                    GridCoordinate trimmed = groupTargets[index].Offset(new GridCoordinate(0, lift));
                    if (!GridReleaseSnapPlanner.IsCanonicalCoordinate(trimmed.Y, alignmentStride))
                    {
                        allCanonicalY = false;
                        break;
                    }

                    trimmedTargets.Add(trimmed);
                }

                if (!allCanonicalY ||
                    !grid.CheckGroupPlacementIgnoringMembers(groupModels, trimmedTargets).IsSuccess ||
                    !CanMoveAll(groupModels, trimmedTargets))
                {
                    continue;
                }

                for (int index = 0; index < groupModels.Count; index++)
                    groupTargets[index] = trimmedTargets[index];
                return true;
            }

            return false;
        }

        private bool CanMoveAll(List<PieceModel> models, List<GridCoordinate> targets)
        {
            for (int index = 0; index < models.Count; index++)
            {
                if (!rules.CanMovePiece(models[index], targets[index]))
                    return false;
            }

            return true;
        }

        private static bool AreAllCanonicalY(List<GridCoordinate> targets, int alignmentStride)
        {
            for (int index = 0; index < targets.Count; index++)
            {
                if (!GridReleaseSnapPlanner.IsCanonicalCoordinate(targets[index].Y, alignmentStride))
                    return false;
            }

            return true;
        }

        private void ClearSelection()
        {
            selectedModels.Clear();
            selectedSources.Clear();
            selectedTargets.Clear();
        }

        /// <summary>The piece cannot drop while its support cannot.</summary>
        private readonly struct SupportEdge
        {
            public SupportEdge(int pieceId, int supportId)
            {
                PieceId = pieceId;
                SupportId = supportId;
            }

            public int PieceId { get; }
            public int SupportId { get; }
        }
    }
}
