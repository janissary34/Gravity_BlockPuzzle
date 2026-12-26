using System;
using GravityPuzzle.Gameplay.Meta;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class LevelChestRulesTests
    {
        [TestCase(1, 50, .02f)]
        [TestCase(29, 50, .58f)]
        [TestCase(50, 50, 1f)]
        [TestCase(51, 100, .02f)]
        [TestCase(100, 100, 1f)]
        [TestCase(102, 150, .04f)]
        public void ChestWaitsAtEveryMultipleOfTheInterval(int level, int target, float fraction)
        {
            LevelChestProgress progress = LevelChestRules.Resolve(level, 50);

            Assert.That(progress.TargetLevel, Is.EqualTo(target));
            Assert.That(progress.Fraction, Is.EqualTo(fraction).Within(.0001f));
        }

        [Test]
        public void UnknownLevel_CountsAsTheFirst()
        {
            Assert.That(LevelChestRules.Resolve(0, 50).TargetLevel, Is.EqualTo(50));
        }

        [Test]
        public void IntervalBelowOne_IsRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => LevelChestRules.Resolve(1, 0));
        }
    }
}
