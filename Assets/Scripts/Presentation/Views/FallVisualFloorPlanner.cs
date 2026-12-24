using System;
using System.Collections.Generic;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>Answers how two planned bodies are stacked at their committed landings.</summary>
    public interface IFallStackOrder
    {
        /// <summary>
        /// True when the upper body has a cell above the lower body in a shared column.
        /// <paramref name="gap"/> is the smallest committed free height between such cells.
        /// </summary>
        bool TryGetGapAbove(int upperIndex, int lowerIndex, out float gap);
    }

    /// <summary>
    /// One piece as the visual floor planner sees it. Centres are the piece
    /// transform's Y. Static bodies (held or snapping pieces) are floors only;
    /// falling bodies receive one.
    /// </summary>
    public struct FallVisualBody
    {
        /// <summary>Equal for every member of one combined block; unique for a lone piece.</summary>
        public int GroupId;
        public bool IsFalling;
        public float CenterY;
        public float TargetCenterY;
        public float Speed;
        /// <summary>Height above the committed landing at which off-board bodies hold this piece, or negative infinity.</summary>
        public float OffBoardLift;
    }

    public struct FallVisualFloor
    {
        public bool HasFloor;
        public float CenterY;
        /// <summary>
        /// True when an off-board body holds the piece: its fall may end on that floor and
        /// the settling hold takes over. A floor made of other board visuals only delays it.
        /// </summary>
        public bool IsOffBoard;
    }

    /// <summary>
    /// Presentation-only. Decides the lowest visual centre each falling piece may
    /// show so falls never pass through a lower fall, a held piece, a snapping
    /// piece or an off-board body, and a combined block moves as one rigid body.
    /// Which piece is the lower one comes from the committed landings, never from
    /// the momentary visuals: interlocking pieces overlap in height, so a one-frame
    /// difference between their falls would otherwise turn the stack over.
    /// Plain C# with preallocated buffers; it never reads or writes game rules.
    /// </summary>
    public sealed class FallVisualFloorPlanner
    {
        private const float TargetEpsilon = .001f;
        private const float SpeedEpsilon = .001f;
        private const float NoGap = float.PositiveInfinity;

        private readonly List<bool> planned = new List<bool>(16);
        private float[] gaps = new float[16 * 16];

        /// <summary>
        /// Fills <paramref name="floors"/> (same indexing as <paramref name="bodies"/>)
        /// with the lowest centre each falling body may show this tick.
        /// </summary>
        public void Plan(
            IReadOnlyList<FallVisualBody> bodies,
            IFallStackOrder stackOrder,
            List<FallVisualFloor> floors)
        {
            int count = bodies.Count;
            floors.Clear();
            planned.Clear();
            for (int index = 0; index < count; index++)
            {
                floors.Add(default);
                planned.Add(!bodies[index].IsFalling);
            }

            if (count == 0)
                return;

            CacheGaps(bodies, stackOrder);

            // Bottom-up, one combined block at a time: every fall a block rests on is planned
            // before it. Blocks hooked into each other would wait for one another forever, so
            // the lowest of them ignores the ones that are not planned yet.
            while (TryFindNext(bodies, out int next))
                PlanGroup(bodies, floors, bodies[next].GroupId);
        }

        private bool TryFindNext(IReadOnlyList<FallVisualBody> bodies, out int next)
        {
            next = -1;
            bool isNextFree = false;
            for (int index = 0; index < bodies.Count; index++)
            {
                if (planned[index])
                    continue;

                bool isFree = !RestsOnUnplannedFall(bodies, bodies[index].GroupId);
                bool isBetter = next < 0 || (isFree && !isNextFree) ||
                                (isFree == isNextFree && bodies[index].TargetCenterY < bodies[next].TargetCenterY);
                if (!isBetter)
                    continue;

                next = index;
                isNextFree = isFree;
            }

            return next >= 0;
        }

        private bool RestsOnUnplannedFall(IReadOnlyList<FallVisualBody> bodies, int groupId)
        {
            int count = bodies.Count;
            for (int member = 0; member < count; member++)
            {
                if (bodies[member].GroupId != groupId)
                    continue;

                for (int lower = 0; lower < count; lower++)
                {
                    if (!planned[lower] && !float.IsPositiveInfinity(gaps[member * count + lower]))
                        return true;
                }
            }

            return false;
        }

        // Members of one combined block move as a single rigid body: every falling member
        // is held up by the largest offset any member needs above its committed spot.
        private void PlanGroup(
            IReadOnlyList<FallVisualBody> bodies,
            List<FallVisualFloor> floors,
            int groupId)
        {
            float offBoardOffset = float.NegativeInfinity;
            float boardOffset = float.NegativeInfinity;
            for (int index = 0; index < bodies.Count; index++)
            {
                if (bodies[index].GroupId != groupId || !bodies[index].IsFalling)
                    continue;

                offBoardOffset = Math.Max(offBoardOffset, bodies[index].OffBoardLift);
                boardOffset = Math.Max(boardOffset, GetBoardOffset(bodies, floors, index));
            }

            float offset = Math.Max(offBoardOffset, boardOffset);
            for (int index = 0; index < bodies.Count; index++)
            {
                if (bodies[index].GroupId != groupId || !bodies[index].IsFalling)
                    continue;

                planned[index] = true;
                if (offset > TargetEpsilon)
                {
                    floors[index] = new FallVisualFloor
                    {
                        HasFloor = true,
                        CenterY = bodies[index].TargetCenterY + offset,
                        IsOffBoard = offBoardOffset >= boardOffset,
                    };
                }
            }
        }

        /// <summary>How far above its committed landing the board visuals below hold this one.</summary>
        private float GetBoardOffset(
            IReadOnlyList<FallVisualBody> bodies,
            List<FallVisualFloor> floors,
            int index)
        {
            int count = bodies.Count;
            FallVisualBody body = bodies[index];
            float offset = float.NegativeInfinity;
            for (int lowerIndex = 0; lowerIndex < count; lowerIndex++)
            {
                float gap = gaps[index * count + lowerIndex];
                if (float.IsPositiveInfinity(gap) || !planned[lowerIndex])
                    continue;

                // Falls share one acceleration curve, so an unclamped lower fall at least as
                // fast as this one can never be caught. Its pose is sampled at the fixed step
                // while tweens advance every frame; flooring on it would hold this piece one
                // step behind and open a mid-air gap.
                FallVisualBody lower = bodies[lowerIndex];
                if (lower.IsFalling && !floors[lowerIndex].HasFloor &&
                    lower.Speed >= body.Speed - SpeedEpsilon)
                {
                    continue;
                }

                offset = Math.Max(offset, GetShownOffset(lower, floors[lowerIndex]) - gap);
            }

            return offset;
        }

        // The tween clamps a body up to its floor at once, so the body above stacks on that lifted pose.
        private static float GetShownOffset(FallVisualBody body, FallVisualFloor floor)
        {
            float centerY = floor.HasFloor ? Math.Max(floor.CenterY, body.CenterY) : body.CenterY;
            return centerY - body.TargetCenterY;
        }

        private void CacheGaps(IReadOnlyList<FallVisualBody> bodies, IFallStackOrder stackOrder)
        {
            int count = bodies.Count;
            if (gaps.Length < count * count)
                gaps = new float[Math.Max(count * count, gaps.Length * 2)];

            for (int upper = 0; upper < count; upper++)
            for (int lower = 0; lower < count; lower++)
            {
                bool canHold = upper != lower && bodies[upper].IsFalling &&
                               bodies[upper].GroupId != bodies[lower].GroupId;
                gaps[upper * count + lower] =
                    canHold && stackOrder.TryGetGapAbove(upper, lower, out float gap) ? gap : NoGap;
            }
        }
    }
}
