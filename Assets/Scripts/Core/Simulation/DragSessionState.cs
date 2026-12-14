using System;
using GravityPuzzle.Core.Grid;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Deterministic drag state for one held piece or combined group.
    /// Sub-cell progress uses exact 1/65536 fine-cell integer ticks so multi-frame
    /// pointer deltas produce identical grid outcomes across frame rates and CPUs.
    /// </summary>
    public struct DragSessionState
    {
        public const int FixedScale = 65536;
        public const int FineCellThresholdTicks = FixedScale;
        public const int ClampedMaxRemainderTicks = FixedScale - 1;
        public const int AxisDeadzoneTicks = 1310;
        public const int MaxSubSteps = 256;

        public bool HasSession;
        public int PieceId;
        public bool HasStartAnchor;
        public GridCoordinate StartAnchor;
        public bool HasLastCanonicalAnchor;
        public GridCoordinate LastCanonicalAnchor;
        public long RemainderTicksX;
        public long RemainderTicksY;

        public static long FineUnitsToFixedTicks(double fineUnits)
        {
            return (long)Math.Round(fineUnits * FixedScale, MidpointRounding.AwayFromZero);
        }

        public void Begin(int pieceId, GridCoordinate startAnchor, bool hasStartAnchor)
        {
            HasSession = true;
            PieceId = pieceId;
            HasStartAnchor = hasStartAnchor;
            StartAnchor = startAnchor;
            HasLastCanonicalAnchor = false;
            LastCanonicalAnchor = default;
            RemainderTicksX = 0;
            RemainderTicksY = 0;
        }

        public void Reset()
        {
            HasSession = false;
            PieceId = 0;
            HasStartAnchor = false;
            StartAnchor = default;
            HasLastCanonicalAnchor = false;
            LastCanonicalAnchor = default;
            RemainderTicksX = 0;
            RemainderTicksY = 0;
        }
    }
}
