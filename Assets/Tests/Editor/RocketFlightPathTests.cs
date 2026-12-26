using GravityPuzzle.Presentation.VFX;
using NUnit.Framework;
using UnityEngine;

namespace GravityPuzzle.Tests
{
    public sealed class RocketFlightPathTests
    {
        private const float StartY = -9f;
        private static readonly Rect Area = new Rect(-3f, -4f, 6f, 8f);

        [TestCase(0f, 0f)]
        [TestCase(2.9f, 3.9f)]
        [TestCase(-2.9f, -3.9f)]
        [TestCase(4f, 0f)]
        [TestCase(-1f, 2f)]
        public void Path_StartsBelowTheScreen_ToursTheArea_AndEndsOnTheTarget(float x, float y)
        {
            var target = new Vector2(x, y);
            var path = new RocketFlightPath();
            path.Build(Area, target, StartY, 2f, 1.6f);

            path.Evaluate(0f, out Vector2 start, out Vector2 startDirection);
            path.Evaluate(1f, out Vector2 end, out _);
            Assert.That(start.y, Is.EqualTo(StartY).Within(.001f));
            Assert.That(Vector2.Angle(startDirection, Vector2.up), Is.LessThan(1f));
            Assert.That(Vector2.Distance(end, target), Is.LessThan(.001f));

            const int steps = 400;
            Vector2 min = start, max = start, lastPosition = start, lastDirection = startDirection;
            float longest = 0f, shortest = float.MaxValue, sharpest = 0f, turned = 0f;
            for (int step = 1; step <= steps; step++)
            {
                path.Evaluate(step / (float)steps, out Vector2 position, out Vector2 direction);
                float length = Vector2.Distance(lastPosition, position);
                longest = Mathf.Max(longest, length);
                shortest = Mathf.Min(shortest, length);
                float angle = Vector2.Angle(lastDirection, direction);
                sharpest = Mathf.Max(sharpest, angle);
                turned += angle;
                min = Vector2.Min(min, position);
                max = Vector2.Max(max, position);
                lastPosition = position;
                lastDirection = direction;
            }

            Assert.That(max.x - min.x, Is.GreaterThan(Area.width * .8f), "The loops do not cross the board.");
            Assert.That(max.y, Is.GreaterThan(Area.yMax - Area.height * .2f), "The loops do not reach the upper board.");
            Assert.That(turned, Is.GreaterThan(700f), "Two loops turn the Rocket at least twice.");
            Assert.That(sharpest, Is.LessThan(15f), "The Rocket snaps to a new direction.");
            Assert.That(shortest, Is.GreaterThan(longest * .8f), "The speed is not even along the path.");
        }
    }
}
