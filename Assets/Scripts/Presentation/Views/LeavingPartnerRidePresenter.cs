using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Pieces;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// A joint a map exit just broke: the member that stays was held to the leaving one
    /// at this fixed vertical distance.
    /// </summary>
    public readonly struct DetachedJointPartner
    {
        public DetachedJointPartner(int leaderId, int riderId, int fineRowsAboveLeader)
        {
            LeaderId = leaderId;
            RiderId = riderId;
            FineRowsAboveLeader = fineRowsAboveLeader;
        }

        public int LeaderId { get; }
        public int RiderId { get; }
        public int FineRowsAboveLeader { get; }
    }

    public enum LeavingPartnerRideStep
    {
        /// <summary>Another owner took the rider; forget the ride and leave its pose alone.</summary>
        Dropped,
        /// <summary>Show the rider at the returned height; the ride goes on.</summary>
        Riding,
        /// <summary>Show the rider at the returned height, then hand it back to its normal fall or exit.</summary>
        Finished,
    }

    /// <summary>
    /// Presentation-only. When one member of a combined block leaves the map, its joint
    /// breaks at once and the partner's cells only follow as the leaving body frees its
    /// own (ADR-009, ADR-011). This keeps the partner visibly attached during that time:
    /// it is shown at its fixed joint distance above the leaving body, never lower than
    /// the board will let it fall. It never changes grid, joint or lifecycle state.
    /// </summary>
    public sealed class LeavingPartnerRidePresenter
    {
        private struct Ride
        {
            public PuzzlePiece Rider;
            public PuzzlePiece Leader;
            public int RiderId;
            public int LeaderId;
            public float HeightAboveLeader;
        }

        // In start order, so a chained leader is always placed before its own rider.
        private readonly List<Ride> rides = new List<Ride>(4);
        private readonly LeavingPartnerDropPlanner planner = new LeavingPartnerDropPlanner();
        private readonly List<PuzzlePiece> groupPieces = new List<PuzzlePiece>(8);
        private readonly List<PieceModel> groupModels = new List<PieceModel>(8);

        public int Count => rides.Count;

        public PuzzlePiece GetRider(int index) => rides[index].Rider;

        public bool Contains(PuzzlePiece piece) => IndexOf(piece) >= 0;

        /// <summary>
        /// True once the leaving member left the grid pose, so the rider's own grid falls
        /// must not play. Until then both play the same fall.
        /// </summary>
        public bool IsDriven(PuzzlePiece piece)
        {
            int index = IndexOf(piece);
            // Rides are few and never cyclic: a leader is off the board, its rider is not.
            while (index >= 0)
            {
                PuzzlePiece leader = rides[index].Leader;
                if (leader != null && leader.PhysicsProfile != PiecePhysicsProfile.Grid)
                    return true;
                index = IndexOf(leader);
            }

            return false;
        }

        /// <summary>
        /// Starts the ride when the leaving member is all that holds the rider up. A ride
        /// already running moves over to the new leader, and goes on if this one fails.
        /// </summary>
        public bool TryStart(
            PrototypeBoard board,
            GravityLevelDefinition level,
            PuzzlePiece rider,
            PuzzlePiece leader,
            int fineRowsAboveLeader)
        {
            if (board == null || level == null || rider == null || leader == null)
                return false;

            if (!TryPlanDrop(board, rider, leader.SourcePieceId, out int extraRows, out bool leavesMap) ||
                (extraRows == 0 && !leavesMap))
            {
                return false;
            }

            Remove(rider);
            rides.Add(new Ride
            {
                Rider = rider,
                Leader = leader,
                RiderId = rider.SourcePieceId,
                LeaderId = leader.SourcePieceId,
                HeightAboveLeader = fineRowsAboveLeader / (float)Mathf.Max(1, level.subdivisions),
            });
            return true;
        }

        public void Remove(PuzzlePiece rider)
        {
            int index = IndexOf(rider);
            if (index >= 0)
                rides.RemoveAt(index);
        }

        public void RemoveAt(int index)
        {
            rides.RemoveAt(index);
        }

        public void Clear()
        {
            rides.Clear();
        }

        /// <param name="committedY">World Y of the rider's committed cells.</param>
        /// <param name="pendingExits">Committed map exits whose off-board descent has not started.</param>
        /// <param name="shownY">Where to show the rider this frame.</param>
        public LeavingPartnerRideStep Step(
            int index,
            PrototypeBoard board,
            GravityLevelDefinition level,
            float committedY,
            IReadOnlyDictionary<PuzzlePiece, MapExitEvent> pendingExits,
            out float shownY)
        {
            Ride ride = rides[index];
            PuzzlePiece rider = ride.Rider;
            shownY = committedY;
            if (rider == null || !rider.gameObject.activeInHierarchy || rider.IsSelected ||
                rider.SourcePieceId != ride.RiderId || rider.PhysicsProfile != PiecePhysicsProfile.Grid)
            {
                return LeavingPartnerRideStep.Dropped;
            }

            bool isRiderExitPending = pendingExits.ContainsKey(rider);
            float currentY = rider.transform.position.y;
            PuzzlePiece leader = ride.Leader;
            bool isLeaderGone = leader == null || !leader.gameObject.activeInHierarchy ||
                                leader.SourcePieceId != ride.LeaderId ||
                                (leader.PhysicsProfile == PiecePhysicsProfile.Grid && !pendingExits.ContainsKey(leader));
            if (isLeaderGone)
            {
                shownY = currentY;
                return LeavingPartnerRideStep.Finished;
            }

            float attachedY = leader.transform.position.y + ride.HeightAboveLeader;
            // A leader pushed back up by the shredder queue must not lift the rider into the board.
            shownY = Mathf.Min(attachedY, Mathf.Max(currentY, committedY));
            bool canDropFurther = true;
            if (!isRiderExitPending)
            {
                if (!TryPlanDrop(board, rider, ride.LeaderId, out int extraRows, out bool leavesMap))
                    return LeavingPartnerRideStep.Dropped;

                canDropFurther = leavesMap || extraRows > 0;
                if (!leavesMap)
                    shownY = Mathf.Max(shownY, committedY - extraRows / (float)Mathf.Max(1, level.subdivisions));
            }

            shownY = Mathf.Max(shownY, GetOtherOffBoardFloorY(board, level, rider, leader, currentY));
            if (leader.PhysicsProfile == PiecePhysicsProfile.Grid)
                return LeavingPartnerRideStep.Riding;

            // Once the cutter feeds the leader, a rider that may leave has its own way down.
            bool isRiderReleased = isRiderExitPending && leader.PhysicsProfile == PiecePhysicsProfile.Shredding;
            return isRiderReleased || !canDropFurther
                ? LeavingPartnerRideStep.Finished
                : LeavingPartnerRideStep.Riding;
        }

        // Another shredder body under the rider still holds it up.
        private static float GetOtherOffBoardFloorY(
            PrototypeBoard board,
            GravityLevelDefinition level,
            PuzzlePiece rider,
            PuzzlePiece leader,
            float currentY)
        {
            BlockShredder shredder = BlockShredder.Instance;
            if (shredder == null || !board.TryGetPieceModel(rider, out PieceModel model) ||
                !shredder.TryGetHighestOffBoardTopYInColumns(level, model, leader, out float topY) ||
                !rider.TryGetActiveCellVerticalExtents(out float riderMinY, out _))
            {
                return float.NegativeInfinity;
            }

            return Mathf.Min(currentY, topY + (currentY - riderMinY));
        }

        private bool TryPlanDrop(
            PrototypeBoard board,
            PuzzlePiece rider,
            int leaderId,
            out int extraRows,
            out bool leavesMap)
        {
            extraRows = 0;
            leavesMap = false;
            LevelBoardSnapshot snapshot = board.BoardSnapshot;
            if (snapshot == null || !board.TryGetPieceModel(rider, out PieceModel riderModel))
                return false;

            board.CollectJointGroupPieces(rider, groupPieces);
            groupModels.Clear();
            for (int index = 0; index < groupPieces.Count; index++)
            {
                if (board.TryGetPieceModel(groupPieces[index], out PieceModel member))
                    groupModels.Add(member);
            }

            groupPieces.Clear();
            planner.Plan(
                snapshot.Grid,
                board,
                riderModel,
                groupModels,
                leaderId,
                out extraRows,
                out leavesMap);
            groupModels.Clear();
            return true;
        }

        private int IndexOf(PuzzlePiece rider)
        {
            if (rider == null)
                return -1;

            for (int index = 0; index < rides.Count; index++)
            {
                if (rides[index].Rider == rider)
                    return index;
            }

            return -1;
        }
    }
}
