#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>
    /// Builds a level in Scene1 behind the real loading cover: pieces and their
    /// placement cue must wait for the cover to open, and the cue must end with the
    /// placement. Batch mode never reaches WaitForEndOfFrame, where the cover's own
    /// transition waits, so the test loads Scene1 and starts the opening itself.
    /// </summary>
    public sealed class LevelEntranceCoverPlayModeTests
    {
        private const string SplashPath = "Assets/Scenes/Splash.unity";
        private const string Scene1Path = "Assets/Scenes/Scene1.unity";
        private const int CoveredFramesBeforeOpening = 30;
        private const string LevelIndexKey = "GravityPuzzle.Campaign.CurrentLevelIndex";
        private const int LevelIndexWithoutFeaturePanel = 1;
        private const BindingFlags InstanceFlags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly Type BoardType = Type.GetType("GravityPuzzle.PrototypeBoard, Assembly-CSharp");
        private static readonly Type CoverType =
            Type.GetType("GravityPuzzle.Presentation.Views.SplashScreenController, Assembly-CSharp");
        private static readonly Type LevelRuntimeType = Type.GetType("GravityLevelRuntime, Assembly-CSharp") ??
            Type.GetType("GravityPuzzle.GravityLevelRuntime, Assembly-CSharp");

        private int? savedLevelIndex;

        [SetUp]
        public void SetUp()
        {
            savedLevelIndex = PlayerPrefs.HasKey(LevelIndexKey) ? PlayerPrefs.GetInt(LevelIndexKey) : (int?)null;
            PlayerPrefs.SetInt(LevelIndexKey, LevelIndexWithoutFeaturePanel);
            LevelRuntimeType.GetMethod("ResetCampaignState", BindingFlags.Public | BindingFlags.Static)
                .Invoke(null, null);
        }

        [UnityTearDown]
        public IEnumerator UnloadScenes()
        {
            var cover = CurrentCover();
            if (cover != null)
                UnityEngine.Object.Destroy(cover.gameObject);
            yield return PlayModeSceneIsolation.UnloadScenesAndResetStatics();

            if (savedLevelIndex.HasValue)
                PlayerPrefs.SetInt(LevelIndexKey, savedLevelIndex.Value);
            else
                PlayerPrefs.DeleteKey(LevelIndexKey);
            PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator PlacementAndItsCue_StartAfterTheCoverOpens_AndEndTogether()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                SplashPath, new LoadSceneParameters(LoadSceneMode.Single));

            float deadline = Time.realtimeSinceStartup + 30f;
            PropertyInfo covering = CoverType.GetProperty("IsCovering");
            while (CurrentCover() == null || !(bool)covering.GetValue(CurrentCover()))
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "The cover never closed.");
                yield return null;
            }

            MonoBehaviour cover = CurrentCover();
            cover.StopAllCoroutines();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                Scene1Path, new LoadSceneParameters(LoadSceneMode.Single));

            PropertyInfo activeBoard = BoardType.GetProperty("Active", BindingFlags.Public | BindingFlags.Static);
            PropertyInfo locked = BoardType.GetProperty("IsEntranceInputLocked");
            PropertyInfo running = BoardType.GetProperty("IsLevelRunning");
            FieldInfo cue = BoardType.GetField("levelEntranceSoundSequence", InstanceFlags);

            int buildFrames = 0;
            int coveredFrames = 0;
            object board = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                board = activeBoard.GetValue(null);
                if (board == null || !(bool)running.GetValue(board))
                {
                    buildFrames++;
                    Assert.That((bool)covering.GetValue(cover), Is.True, "The cover opened on an unfinished level.");
                    continue;
                }

                if (!(bool)covering.GetValue(cover))
                    break;

                coveredFrames++;
                Assert.That(cue.GetValue(board), Is.Null, "The placement cue played behind the loading cover.");
                Assert.That((bool)locked.GetValue(board), Is.True, "Input opened behind the loading cover.");
                if (coveredFrames <= CoveredFramesBeforeOpening)
                    Assert.That(MusicQuietFactor(), Is.LessThan(.5f), "The music is loud behind the loading cover.");
                if (coveredFrames == CoveredFramesBeforeOpening)
                    cover.StartCoroutine((IEnumerator)CoverType.GetMethod("OpenCover", InstanceFlags)
                        .Invoke(cover, null));
            }

            Assert.That(buildFrames, Is.GreaterThan(1),
                "The level was built in one frame, which stops everything that moves on the cover.");
            Assert.That(coveredFrames, Is.GreaterThan(CoveredFramesBeforeOpening),
                "The level did not stay held until the cover had opened.");
            Assert.That(cue.GetValue(board), Is.Not.Null, "The cue did not start when the cover opened.");
            Assert.That((bool)locked.GetValue(board), Is.True, "The placement did not start when the cover opened.");

            while ((bool)locked.GetValue(board) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That((bool)locked.GetValue(board), Is.False, "The placement never ended.");
            Assert.That(MusicQuietFactor(), Is.EqualTo(1f).Within(.001f), "The music did not come back with the level.");

            // Only the short authored fade-out may outlast the last piece.
            float placementEnd = Time.time;
            while (cue.GetValue(board) != null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(Time.time - placementEnd, Is.LessThan(.3f), "The cue outlasted the placement.");
        }

        private static float MusicQuietFactor()
        {
            return (float)Type.GetType("GravityPuzzle.Infrastructure.Services.SoundFeedbackRuntime, Assembly-CSharp", true)
                .GetField("musicQuietFactor", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        }

        private static MonoBehaviour CurrentCover()
        {
            return CoverType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)
                .GetValue(null) as MonoBehaviour;
        }
    }
}
#endif
