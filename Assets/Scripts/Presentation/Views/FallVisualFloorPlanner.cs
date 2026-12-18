using System;
using System.Collections.Generic;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>Answers whether two planned bodies fall through a shared board column.</summary>
    public interface IFallColumnOverlap
    {
        bool SharesColumn(int bodyIndexA, int bodyIndexB);
    }

    /// <summary>
    /// One piece as the visual floor planner sees it. Extents are the current
    /// world-space vertical extents of the piece's active cells; centres are the
    /// piece transform's Y. Static bodies (held or snapping pieces) are floors
    /// only; falling bodies receive one.
    /// </summary>
    public struct FallVisualBody
    {
        /// <summary>Equal for every member of one combined block; unique for a lone piece.</summary>
        public int GroupId;
        public bool IsFalling;
        public float CenterY;
        public float TargetCenterY;
        public float MinY;
        public float MaxY;
        public float Speed;
        /// <summary>Top of the highest off-board body under this piece, or negative infinity.</summary>
        public float OffBoardTopY;
    }

    public struct FallVisualFloor
    {
        public bool HasFloor;
        public float CenterY;
    }

    /// <summary>
    /// Presentation-only. Decides the lowest visual centre each falling piece may
    /// show so falls never pass through a lower fall, a held piece, a snapping
    /// piece or an off-board body, and a combined block moves as one rigid body.
    /// Plain C# with preallocated buffers; it never reads or writes game rules.
    /// </summary>
    public sealed class FallVisualFloorPlanner
    {
        private const float OrderEpsilon = .01f;
        private const float TargetEpsilon = .001f;
        private const float SpeedEpsilon = .001f;
        private const int PassCount = 2;

        private readonly List<int> order = new List<int>(16);

        /// <summary>
        /// Fills <paramref name="floors"/> (same indexing as <paramref name="bodies"/>)
        /// with the lowest centre each falling body may show this tick.
        /// </summary>
        public void Plan(
            IReadOnlyList<FallVisualBody> bodies,
            IFallColumnOverlap columns,
            List<FallVisualFloor> floors)
        {
            int count = bodies.Count;
            floors.Clear();
            for (int index = 0; index < count; index++)
                floors.Add(default);

            if (count == 0)
                return;

            SortByMinY(bodies);

            // The second pass lets a lower body's group-rigid lift reach the bodies above it.
            for (int pass = 0; pass < PassCount; pass++)
            {
                for (int rank = 0; rank < count; rank++)
                {
                    int index = order[rank];
                    if (bodies[index].IsFalling)
                        floors[index] = PlanFloor(bodies, columns, floors, index, rank);
                }

                ApplyRigidGroupOffsets(bodies, floors);
            }
        }

        private FallVisualFloor PlanFloor(
            IReadOnlyList<FallVisualBody> bodies,
            IFallColumnOverlap columns,
            List<FallVisualFloor> floors,
            int index,
            int rank)
        {
            FallVisualBody body = bodies[index];
            float floorBottomY = body.OffBoardTopY;
            for (int lowerRank = 0; lowerRank < rank; lowerRank++)
            {
                int lowerIndex = order[lowerRank];
                FallVisualBody lower = bodies[lowerIndex];
                if (lower.GroupId == body.GroupId ||
                    lower.MinY >= body.MinY - OrderEpsilon ||
                    !columns.SharesColumn(index, lowerIndex))
                {
                    continue;
                }

                // Falls share one acceleration curve, so an unclamped lower fall at least as
                // fast as this one can never be caught. Its top is sampled at the fixed step
                // while tweens advance every frame; flooring on it would hold this piece one
                // step behind and open a mid-air gap.
                if (lower.IsFalling && !floors[lowerIndex].HasFloor &&
                    lower.Speed >= body.Speed - SpeedEpsilon)
                {
                    continue;
                }

                floorBottomY = Math.Max(floorBottomY, LiftedMaxY(lower, floors[lowerIndex]));
            }

            if (floorBottomY <= float.NegativeInfinity)
                return default;

            float minCenterY = floorBottomY + (body.CenterY - body.MinY);
            return minCenterY > body.TargetCenterY + TargetEpsilon
                ? new FallVisualFloor { HasFloor = true, CenterY = minCenterY }
                : default;
        }

        // The tween clamps a body up to its floor at once, so the body above stacks on that lifted top.
        private static float LiftedMaxY(FallVisualBody body, FallVisualFloor floor)
        {
            float lift = floor.HasFloor ? Math.Max(0f, floor.CenterY - body.CenterY) : 0f;
            return body.MaxY + lift;
        }

        // Members of one combined block move as a single rigid body: every falling member
        // is held up by the largest offset any member needs above its committed spot.
        private static void ApplyRigidGroupOffsets(
            IReadOnlyList<FallVisualBody> bodies,
            List<FallVisualFloor> floors)
        {
            for (int index = 0; index < bodies.Count; index++)
            {
                FallVisualBody body = bodies[index];
                if (!body.IsFalling)
                    continue;

                float groupOffset = 0f;
                bool hasPeer = false;
                for (int other = 0; other < bodies.Count; other++)
                {
                    FallVisualBody peer = bodies[other];
                    if (!peer.IsFalling || peer.GroupId != body.GroupId)
                        continue;

                    if (other != index)
                        hasPeer = true;
                    if (floors[other].HasFloor)
                        groupOffset = Math.Max(groupOffset, floors[other].CenterY - peer.TargetCenterY);
                }

                if (!hasPeer || groupOffset <= TargetEpsilon)
                    continue;

                floors[index] = new FallVisualFloor
                {
                    HasFloor = true,
                    CenterY = body.TargetCenterY + groupOffset,
                };
            }
        }

        private void SortByMinY(IReadOnlyList<FallVisualBody> bodies)
        {
            order.Clear();
            for (int index = 0; index < bodies.Count; index++)
            {
                float minY = bodies[index].MinY;
                int position = order.Count;
                order.Add(index);
                while (position > 0 && bodies[order[position - 1]].MinY > minY)
                {
                    order[position] = order[position - 1];
                    position--;
                }

                order[position] = index;
            }
        }
    }
}
