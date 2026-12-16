using GravityPuzzle.Infrastructure.Services;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class LevelEntranceSoundTests
    {
        [TestCase(1.26f, .433f)]
        [TestCase(.52f, .433f)]
        [TestCase(.433f, .433f)]
        public void EntranceCues_CoverTheWholePlacement(float placementDuration, float clipLength)
        {
            int count = SoundFeedbackRuntime.GetLevelEntranceCueCount(placementDuration, clipLength);
            Assert.That(count * clipLength, Is.GreaterThanOrEqualTo(placementDuration - .0001f));
            Assert.That((count - 1) * clipLength, Is.LessThan(placementDuration),
                "A cue would start after the last piece has already landed.");
        }

        [TestCase(.1f, .433f)]
        [TestCase(0f, .433f)]
        [TestCase(1f, 0f)]
        public void ShortPlacementOrMissingClip_PlaysOneCue(float placementDuration, float clipLength)
        {
            Assert.That(SoundFeedbackRuntime.GetLevelEntranceCueCount(placementDuration, clipLength), Is.EqualTo(1));
        }
    }
}
