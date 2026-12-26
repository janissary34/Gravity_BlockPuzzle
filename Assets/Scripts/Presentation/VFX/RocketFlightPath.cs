using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    /// <summary>
    /// Route of a Rocket that tours the board before it hits: straight up one
    /// side, loops that shrink from the whole tour area down to a small circle
    /// around the target, then a curl inwards that ends on it. Progress is by distance,
    /// so the tween's ease alone decides the speed. Buffers are reused.
    /// </summary>
    public sealed class RocketFlightPath
    {
        private const int LoopSamples = 96;
        private const int DiveSamples = 16;
        private const int PointCount = 1 + (LoopSamples + 1) + DiveSamples;

        private readonly Vector2[] points = new Vector2[PointCount];
        private readonly float[] distances = new float[PointCount];

        /// <param name="tourArea">World area the first loop fills.</param>
        /// <param name="target">World point the Rocket hits.</param>
        /// <param name="startY">World height the Rocket starts from, below the screen.</param>
        /// <param name="loops">Turns flown before the dive.</param>
        /// <param name="lastLoopRadius">Size of the final circle, in world units.</param>
        public void Build(Rect tourArea, Vector2 target, float startY, float loops, float lastLoopRadius)
        {
            Vector2 tourRadius = tourArea.size * .5f;
            float endRadius = Mathf.Min(lastLoopRadius, tourRadius.x, tourRadius.y);
            // The last circle stays inside the area even for a target at its edge.
            Vector2 endCenter = new Vector2(
                Mathf.Clamp(target.x, tourArea.xMin + endRadius, tourArea.xMax - endRadius),
                Mathf.Clamp(target.y, tourArea.yMin + endRadius, tourArea.yMax - endRadius));
            // Coming up on the far side makes the first loop pass over the whole board.
            float side = target.x > tourArea.center.x ? -1f : 1f;

            points[0] = new Vector2(tourArea.center.x + side * tourRadius.x, startY);
            for (int index = 0; index <= LoopSamples; index++)
            {
                float progress = index / (float)LoopSamples;
                float shrink = Mathf.SmoothStep(0f, 1f, progress);
                float angle = progress * loops * 2f * Mathf.PI;
                Vector2 center = Vector2.Lerp(tourArea.center, endCenter, shrink);
                Vector2 radius = Vector2.Lerp(tourRadius, new Vector2(endRadius, endRadius), shrink);
                points[1 + index] = center + new Vector2(side * radius.x * Mathf.Cos(angle), radius.y * Mathf.Sin(angle));
            }

            Vector2 diveStart = points[1 + LoopSamples];
            float lastAngle = loops * 2f * Mathf.PI;
            Vector2 heading = new Vector2(-side * Mathf.Sin(lastAngle), Mathf.Cos(lastAngle));
            // One circular arc that leaves in the current heading and meets the
            // target, so the last turn is even instead of a sharp corner.
            Vector2 toTarget = target - diveStart;
            float turn = Vector2.SignedAngle(heading, toTarget);
            float turnSine = Mathf.Sin(turn * Mathf.Deg2Rad);
            for (int index = 1; index <= DiveSamples; index++)
            {
                float progress = index / (float)DiveSamples;
                float reach = Mathf.Abs(turnSine) > .01f
                    ? Mathf.Sin(turn * progress * Mathf.Deg2Rad) / turnSine
                    : progress;
                Vector2 chord = Quaternion.AngleAxis(turn * progress, Vector3.forward) * heading;
                points[1 + LoopSamples + index] = diveStart + chord * (toTarget.magnitude * reach);
            }

            distances[0] = 0f;
            for (int index = 1; index < PointCount; index++)
                distances[index] = distances[index - 1] + Vector2.Distance(points[index - 1], points[index]);
        }

        /// <summary>Position and flight direction at a 0..1 share of the travelled distance.</summary>
        public void Evaluate(float progress, out Vector2 position, out Vector2 direction)
        {
            float distance = Mathf.Clamp01(progress) * distances[PointCount - 1];
            int next = System.Array.BinarySearch(distances, distance);
            if (next < 0)
                next = ~next;
            next = Mathf.Clamp(next, 1, PointCount - 1);

            float share = Mathf.InverseLerp(distances[next - 1], distances[next], distance);
            position = Vector2.Lerp(points[next - 1], points[next], share);
            direction = Vector2.Lerp(DirectionAt(next - 1), DirectionAt(next), share).normalized;
        }

        private Vector2 DirectionAt(int index) =>
            (points[Mathf.Min(index + 1, PointCount - 1)] - points[Mathf.Max(index - 1, 0)]).normalized;
    }
}
