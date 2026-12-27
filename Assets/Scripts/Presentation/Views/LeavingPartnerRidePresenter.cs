using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Pieces;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// A piece that comes down behind one a map exit just took off the board, at this
    /// fixed distance in fine cells: a former joint partner, or a loose piece caught
    /// between the partners (ADR-013).
    /// </summary>
    public readonly struct DetachedJointPartner
    {
        public DetachedJointPartner(int leaderId, int riderId, GridCoordinate offsetFromLeader, bool wasJoined)
        {
            LeaderId = leaderId;
            RiderId = riderId;
            OffsetFromLeader = offsetFromLeader;
            WasJoined = wasJoined;
        }

        public int LeaderId { get; }
        public int RiderId { get; }
        public GridCoordinate OffsetFromLeader { get; }

        /// <summary>False for a loose piece that only rides along.</summary>
        public bool WasJoined { get; }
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
            public float LastShownY;
            public int LastShownFrame;
        }

        // In start order, so a chained leader is always placed before its own rider.
        private readonly List<Ride> rides = new List<Ride>(4);
        private readonly LeavingPartnerDropPlanner planner = new LeavingPartnerDropPlanner();
        private readonly List<PuzzlePiece> groupPieces = new List<PuzzlePiece>(8);
        private readonly List<PieceModel> groupModels = new List<PieceModel>(8);
        // The joints broken since the first running ride started.
        private readonly List<DetachedJointPartner> formerPartners = new List<DetachedJointPartner>(8);
        private readonly List<int> leaverIds = new List<int>(4);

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
        /// Takes the joints one resolve broke, before any ride of that resolve starts: a rider
        /// may rest on members that left with its leader.
        /// </summary>
        public void RecordDetached(IReadOnlyList<DetachedJointPartner> detached)
        {
            if (rides.Count == 0)
                formerPartners.Clear();
            for (int index = 0; index < detached.Count; index++)
                formerPartners.Add(detached[index]);
        }

        /// <summary>
        /// Starts the ride when the rider leaves the map too, or when the leaving member is all
        /// that holds it up. A ride already running moves over to the new leader, and goes on if
        /// this one fails.
        /// </summary>
        public bool TryStart(
            PrototypeBoard board,
            GravityLevelDefinition level,
            PuzzlePiece rider,
            PuzzlePiece leader,
            int fineRowsAboveLeader,
            bool isRiderExitPending)
        {
            if (board == null || level == null || rider == null || leader == null)
                return false;

            if (!isRiderExitPending &&
                (!TryPlanDrop(board, rider, out int extraRows, out bool leavesMap) ||
                 (extraRows == 0 && !leavesMap)))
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
                LastShownY = rider.transform.position.y,
                LastShownFrame = Time.frameCount,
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
            formerPartners.Clear();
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
            LeavingPartnerRideStep step = ResolveStep(rides[index], board, level, committedY, pendingExits, out shownY);
            Ride ride = rides[index];
            ride.LastShownY = shownY;
            ride.LastShownFrame = Time.frameCount;
            rides[index] = ride;
            return step;
        }

        private LeavingPartnerRideStep ResolveStep(
            in Ride ride,
            PrototypeBoard board,
            GravityLevelDefinition level,
            float committedY,
            IReadOnlyDictionary<PuzzlePiece, MapExitEvent> pendingExits,
            out float shownY)
        {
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

            // In the frame the leader stops on the exit row, the rider's own fall has already
            // carried it past the joint distance. Only a height that was drawn may hold it down.
            if (Time.frameCount - ride.LastShownFrame <= 1)
                currentY = ride.LastShownY;
            float attachedY = leader.transform.position.y + ride.HeightAboveLeader;
            // A leader pushed back up by the shredder queue must not lift the rider into the board.
            shownY = Mathf.Min(attachedY, Mathf.Max(currentY, committedY));
            bool canDropFurther = true;
            if (!isRiderExitPending)
            {
                if (!TryPlanDrop(board, rider, out int extraRows, out bool leavesMap))
                    return LeavingPartnerRideStep.Dropped;

                canDropFurther = leavesMap || extraRows > 0;
                if (!leavesMap)
                    shownY = Mathf.Max(shownY, committedY - extraRows / (float)Mathf.Max(1, level.subdivisions));
            }

            shownY = Mathf.Max(shownY, GetOtherOffBoardFloorY(board, level, rider, leader, currentY, committedY));
            if (leader.PhysicsProfile == PiecePhysicsProfile.Grid)
                return LeavingPartnerRideStep.Riding;

            // Once the cutter feeds the leader, a rider that may leave comes down through the
            // shredder's own fall, which keeps it at its joint distance (OffBoardPartnerBonds).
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
            float currentY,
            float committedY)
        {
            BlockShredder shredder = BlockShredder.Instance;
            if (shredder == null || !board.TryGetPieceModel(rider, out PieceModel model) ||
                !shredder.TryGetLiftAboveOffBoard(level, model, leader, out float lift))
            {
                return float.NegativeInfinity;
            }

            return Mathf.Min(currentY, committedY + lift);
        }

        private bool TryPlanDrop(
            PrototypeBoard board,
            PuzzlePiece rider,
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
            CollectFellowRiders(snapshot, rider.SourcePieceId);
            planner.Plan(
                snapshot.Grid,
                board,
                riderModel,
                groupModels,
                leaverIds,
                out extraRows,
                out leavesMap);
            groupModels.Clear();
            return true;
        }

        // The rider's own leaders and everything else that rides on them: what already left frees
        // its cells, what is still on the board comes down together with the rider. A member joined
        // to the rider only through its leader has no broken joint of its own with it.
        private void CollectFellowRiders(LevelBoardSnapshot snapshot, int riderId)
        {
            leaverIds.Clear();
            for (int index = 0; index < formerPartners.Count; index++)
            {
                if (formerPartners[index].RiderId == riderId)
                    leaverIds.Add(formerPartners[index].LeaderId);
            }

            int leaderCount = leaverIds.Count;
            for (int index = 0; index < formerPartners.Count; index++)
            {
                DetachedJointPartner partner = formerPartners[index];
                if (partner.RiderId == riderId ||
                    leaverIds.IndexOf(partner.LeaderId, 0, leaderCount) < 0 ||
                    !snapshot.TryGetPiece(partner.RiderId, out PieceModel fellow))
                {
                    continue;
                }

                if (!fellow.IsOnBoard)
                    leaverIds.Add(partner.RiderId);
                else if (fellow.State == PieceState.Placed && !groupModels.Contains(fellow))
                    groupModels.Add(fellow);
            }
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
