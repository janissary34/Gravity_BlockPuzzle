using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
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
        private const string FireworkPrefabPath = "Assets/MainPrefabs/UI/WinFirework.prefab";
        private const string LoadingCoverPrefabPath = "Assets/MainPrefabs/LoadingScreen.prefab";
        private const string HomeRewardConfigPath = "Assets/Config/Presentation/HomeRewardCollectConfig.asset";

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

        [Test]
        public void FireworkBurstClips_StartWithTheBurst_AndEndWithItsSparks()
        {
            SoundFeedbackConfig sound = AssetDatabase.LoadAssetAtPath<SoundFeedbackConfig>(SoundConfigPath);
            var firework = AssetDatabase.LoadAssetAtPath<GameObject>(FireworkPrefabPath);
            Assert.That(firework, Is.Not.Null, FireworkPrefabPath);
            float sparkLifetime = firework.GetComponent<ParticleSystem>().main.startLifetime.constantMax;

            Assert.That(sound.FireworkBurstClips.Length, Is.GreaterThan(1), "One clip alone sounds like a machine gun.");
            foreach (AudioClip clip in sound.FireworkBurstClips)
            {
                Assert.That(clip, Is.Not.Null);
                Assert.That(clip.length, Is.LessThanOrEqualTo(sparkLifetime + .01f), $"'{clip.name}' outlasts the sparks.");
                Assert.That(AttackSecond(clip), Is.LessThan(.02f), $"'{clip.name}' is late for its burst.");
            }
        }

        [Test]
        public void EveryPresentationCue_HasItsClips(
            [Values("HammerEntranceClips", "HammerSwingClips", "UnlockFlightClips", "DifficultyTagClips",
                "TimeAddedClips", "FreezeTimerEndClips", "LogoPartClips", "LogoLetterClips", "ConfettiClips",
                "CoinsDoubledClips", "UnlimitedLivesClips", "LivesRefilledClips", "PlayButtonChargeClips",
                "PlayButtonSparksClips", "PanelOpenClips", "PanelCloseClips", "CoverCloseClips", "CoverOpenClips")]
            string cue)
        {
            SoundFeedbackConfig sound = AssetDatabase.LoadAssetAtPath<SoundFeedbackConfig>(SoundConfigPath);
            var clips = (AudioClip[])typeof(SoundFeedbackConfig).GetProperty(cue).GetValue(sound);
            Assert.That(clips, Is.Not.Empty);
            foreach (AudioClip clip in clips)
            {
                Assert.That(clip, Is.Not.Null, "A clip reference is broken.");
                Assert.That(AttackSecond(clip), Is.LessThan(clip.length));
            }
        }

        [Test]
        public void HammerSwingClips_AreLoudBeforeTheHit()
        {
            TweenConfig tween = AssetDatabase.LoadAssetAtPath<TweenConfig>(TweenConfigPath);
            SoundFeedbackConfig sound = AssetDatabase.LoadAssetAtPath<SoundFeedbackConfig>(SoundConfigPath);
            foreach (AudioClip clip in sound.HammerSwingClips)
                Assert.That(AttackSecond(clip), Is.LessThan(tween.HammerStrikeDuration), $"'{clip.name}' is late.");
        }

        [Test]
        public void ClipsOfAMotion_EndWithIt()
        {
            TweenConfig tween = AssetDatabase.LoadAssetAtPath<TweenConfig>(TweenConfigPath);
            SoundFeedbackConfig sound = AssetDatabase.LoadAssetAtPath<SoundFeedbackConfig>(SoundConfigPath);
            var home = AssetDatabase.LoadAssetAtPath<HomeRewardCollectConfig>(HomeRewardConfigPath);
            Assert.That(home, Is.Not.Null, HomeRewardConfigPath);
            var cover = AssetDatabase.LoadAssetAtPath<GameObject>(LoadingCoverPrefabPath);
            Assert.That(cover, Is.Not.Null, LoadingCoverPrefabPath);
            float coverCloseSeconds = new SerializedObject(cover.GetComponent<SplashScreenController>())
                .FindProperty("irisCloseSeconds").floatValue;

            AssertEndWithin(sound.HammerEntranceClips, tween.HammerEntranceDuration + tween.HammerApproachDuration);
            AssertEndWithin(sound.UnlockFlightClips, tween.KeyFlightDuration);
            AssertEndWithin(sound.PlayButtonChargeClips, home.ButtonChargeDuration + home.ButtonWhiteDuration);
            // The scene that plays the clip is unloaded once the cover is closed.
            AssertEndWithin(sound.CoverCloseClips, coverCloseSeconds);
        }

        private static void AssertEndWithin(AudioClip[] clips, float seconds)
        {
            foreach (AudioClip clip in clips)
                Assert.That(clip.length, Is.LessThanOrEqualTo(seconds + .01f), $"'{clip.name}' outlasts its motion.");
        }

        /// <summary>When the clip first reaches half of its peak.</summary>
        private static float AttackSecond(AudioClip clip)
        {
            Assert.That(clip.LoadAudioData(), Is.True, $"'{clip.name}' could not be loaded.");
            var samples = new float[clip.samples * clip.channels];
            Assert.That(clip.GetData(samples, 0), Is.True, $"'{clip.name}' could not be read.");
            float peak = 0f;
            foreach (float sample in samples)
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            Assert.That(peak, Is.GreaterThan(0f), $"'{clip.name}' is silent.");

            int attack = 0;
            while (Mathf.Abs(samples[attack]) < peak * .5f)
                attack++;
            return attack / clip.channels / (float)clip.frequency;
        }
    }
}
