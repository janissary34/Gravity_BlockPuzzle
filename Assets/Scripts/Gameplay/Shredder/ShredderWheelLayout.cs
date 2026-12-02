using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Shredder
{
    /// <summary>
    /// Pure layout of the full-width bottom shredder wheel row. Runtime
    /// construction and the level editor preview both use this, so the editor
    /// shows exactly which wheels sit under which board columns.
    /// </summary>
    public readonly struct ShredderWheelLayout
    {
        public int Count { get; }
        public float Radius { get; }
        public float Spacing { get; }
        public float StartX { get; }
        public float CenterY { get; }
        public float BoardColumns { get; }

        public float LeftEdge => StartX - Radius;
        public float RightEdge => StartX + (Count - 1) * Spacing + Radius;
        public float TopY => CenterY + Radius;
        public float BottomY => CenterY - Radius;

        private ShredderWheelLayout(int count, float radius, float startX, float centerY, float boardColumns)
        {
            Count = count;
            Radius = radius;
            Spacing = radius * 2f;
            StartX = startX;
            CenterY = centerY;
            BoardColumns = boardColumns;
        }

        public float GetWheelX(int index) => StartX + index * Spacing;

        /// <summary>
        /// Fits an integer number of touching wheels exactly across the board
        /// width; the first/last wheel edges land on the board edges.
        /// </summary>
        public static ShredderWheelLayout Compute(GravityLevelDefinition level, ShredderConfig shredderConfig)
        {
            float radiusMultiplier = shredderConfig != null ? shredderConfig.WheelRadiusMultiplier : 1f;
            float handoffDistance = shredderConfig != null ? shredderConfig.PhysicsHandoffDistanceBelowMap : 0f;
            float freefallDistance = shredderConfig != null ? shredderConfig.PhysicsFreefallDistanceBelowHandoff : 0f;
            float effectiveDrop = GravityGridMetrics.EffectiveShredderDropBelowBoard(
                level,
                handoffDistance,
                freefallDistance);
            return Compute(level, radiusMultiplier, effectiveDrop);
        }

        public static ShredderWheelLayout Compute(
            GravityLevelDefinition level,
            float radiusMultiplier,
            float effectiveDropBelowBoard)
        {
            int count = CalculateWheelCount(level, radiusMultiplier);
            float coverageWidth = level.boardColumns;
            float radius = coverageWidth / (count * 2f);
            float startX = -(count - 1) * radius;
            float centerY = -level.boardRows * .5f - effectiveDropBelowBoard - radius;
            return new ShredderWheelLayout(count, radius, startX, centerY, coverageWidth);
        }

        public static int CalculateWheelCount(GravityLevelDefinition level, float radiusMultiplier)
        {
            float requestedRadius = Mathf.Max(.2f, level.shredderRadius * radiusMultiplier);
            return Mathf.Max(1, Mathf.CeilToInt(level.boardColumns / (requestedRadius * 2f)));
        }

        /// <summary>World X of the left edge of a coarse board column.</summary>
        public float ColumnLeftX(int coarseColumn) => -BoardColumns * .5f + coarseColumn;

        /// <summary>
        /// A wheel belongs to a column run when at least half of its diameter
        /// lies under it, so every wheel belongs to at most one run edge.
        /// </summary>
        public bool IsWheelUnderColumns(int wheelIndex, int startColumn, int endColumnExclusive)
        {
            float wheelX = GetWheelX(wheelIndex);
            float overlap = Mathf.Min(wheelX + Radius, ColumnLeftX(endColumnExclusive)) -
                            Mathf.Max(wheelX - Radius, ColumnLeftX(startColumn));
            return overlap >= Radius - .0001f;
        }
    }
}
