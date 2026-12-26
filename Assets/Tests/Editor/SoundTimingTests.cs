using GravityPuzzle.Config;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>
    /// Authored presentation timings must leave room for the cue that marks
    /// each stage, so a stage's sound ends before the next stage's cue starts.
    /// </summary>
    public sealed class SoundTimingTests
    {
        private const string TweenConfigPath = "Assets/TweenConfig.asset";
        private const string SoundConfigPath = "Assets/Config/Presentation/SoundFeedbackConfig.asset";

        [Test]
        public void RocketLatchPause_IsLongEnoughForEveryLatchClip()
        {
            TweenConfig tween = AssetDatabase.LoadAssetAtPath<TweenConfig>(TweenConfigPath);
            SoundFeedbackConfig sound = AssetDatabase.LoadAssetAtPath<SoundFeedbackConfig>(SoundConfigPath);
            Assert.That(tween, Is.Not.Null, TweenConfigPath);
            Assert.That(sound, Is.Not.Null, SoundConfigPath);

            AudioClip[] clips = sound.RocketLatchClips;
            Assert.That(clips, Is.Not.Empty, "No rocket latch clip is assigned.");
            for (int index = 0; index < clips.Length; index++)
            {
                if (clips[index] == null)
                    continue;

                Assert.That(
                    tween.RocketTargetPauseDuration,
                    Is.GreaterThanOrEqualTo(clips[index].length),
                    $"Rocket launches before the latch cue '{clips[index].name}' finishes.");
            }
        }

        [Test]
        public void RocketFlightClip_LastsUntilTheHitButNotPastIt()
        {
            TweenConfig tween = AssetDatabase.LoadAssetAtPath<TweenConfig>(TweenConfigPath);
            SoundFeedbackConfig sound = AssetDatabase.LoadAssetAtPath<SoundFeedbackConfig>(SoundConfigPath);
            Assert.That(sound.RocketFlightClips, Is.Not.Empty, "No rocket flight clip is assigned.");
            foreach (AudioClip clip in sound.RocketFlightClips)
            {
                Assert.That(clip, Is.Not.Null);
                Assert.That(clip.length, Is.InRange(tween.RocketImpactFlightDuration - .2f, tween.RocketImpactFlightDuration),
                    $"'{clip.name}' does not match the flight time.");
            }
        }
    }
}
