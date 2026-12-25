#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>
    /// When a frozen bar thaws, its fading ice layer must cover exactly the
    /// bar it froze, not a stretched copy that spills over its neighbours.
    /// </summary>
    public sealed class IceThawPresentationPlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/Scene1.unity";
        private const string LevelIndexKey = "GravityPuzzle.Campaign.CurrentLevelIndex";
        // HUD Level 22: frozen 1x3 bars inside combined blocks.
        private const int FrozenBarsLevelIndex = 21;
        private const float BoundsTolerance = .02f;
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static readonly Type PieceType = Type.GetType("GravityPuzzle.PuzzlePiece, Assembly-CSharp");
        private static readonly Type LevelRuntimeType = Type.GetType("GravityLevelRuntime, Assembly-CSharp") ??
            Type.GetType("GravityPuzzle.GravityLevelRuntime, Assembly-CSharp");

        private int? savedLevelIndex;

        [SetUp]
        public void SetUp()
        {
            savedLevelIndex = PlayerPrefs.HasKey(LevelIndexKey) ? PlayerPrefs.GetInt(LevelIndexKey) : (int?)null;
            PlayerPrefs.SetInt(LevelIndexKey, FrozenBarsLevelIndex);
            LevelRuntimeType.GetMethod("ResetCampaignState", Any).Invoke(null, null);
        }

        [UnityTearDown]
        public IEnumerator UnloadScene1()
        {
            yield return PlayModeSceneIsolation.UnloadScenesAndResetStatics();
        }

        [TearDown]
        public void TearDown()
        {
            if (savedLevelIndex.HasValue)
                PlayerPrefs.SetInt(LevelIndexKey, savedLevelIndex.Value);
            else
                PlayerPrefs.DeleteKey(LevelIndexKey);
            PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator ThawingFrozenBar_IceReleaseLayerCoversOnlyTheBar()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            float settle = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < settle)
                yield return null;

            Component bar = null;
            Bounds frozenBounds = default;
            foreach (object candidate in (IList)PieceType.GetProperty("ActivePieces", Any).GetValue(null))
            {
                var piece = (Component)candidate;
                var whole = (SpriteRenderer)PieceType.GetField("wholePieceRenderer", Any).GetValue(piece);
                if ((bool)PieceType.GetProperty("IsFrozen", Any).GetValue(piece) &&
                    whole != null && whole.enabled && whole.drawMode == SpriteDrawMode.Sliced)
                {
                    bar = piece;
                    frozenBounds = whole.bounds;
                    break;
                }
            }

            Assert.That(bar, Is.Not.Null, "HUD Level 22 has no frozen bar drawn with sliced ice art.");

            PieceType.GetMethod("RefreshFreezeState", Any).Invoke(bar, new object[] { int.MaxValue / 2 });
            AssertReleaseLayerMatches(bar, frozenBounds, "on the thaw frame");
            yield return null;
            AssertReleaseLayerMatches(bar, frozenBounds, "one frame later");
        }

        [UnityTest]
        public IEnumerator CounterStepPlaysOnlyCrackParticles_AndTheBreakPlaysOnlyShards()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            float settle = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < settle)
                yield return null;

            Component frozen = null;
            int unfreezeCount = 0;
            foreach (object candidate in (IList)PieceType.GetProperty("ActivePieces", Any).GetValue(null))
            {
                unfreezeCount = (int)PieceType.GetField("frozenUntilDestroyedCount", Any).GetValue(candidate);
                if ((bool)PieceType.GetProperty("IsFrozen", Any).GetValue(candidate) && unfreezeCount > 1)
                {
                    frozen = (Component)candidate;
                    break;
                }
            }

            Assert.That(frozen, Is.Not.Null, "HUD Level 22 has no frozen piece with a counter above one.");
            GameObject shardObject = GameObject.Find("Ice Shatter Shards");
            Assert.That(shardObject, Is.Not.Null, "The ice shard effect was not prewarmed; check PieceVisualConfig.IceShatterConfig.");
            ParticleSystem shards = shardObject.GetComponent<ParticleSystem>();

            MethodInfo refresh = PieceType.GetMethod("RefreshFreezeState", Any);
            refresh.Invoke(frozen, new object[] { unfreezeCount - 1 });
            Assert.That(shards.particleCount, Is.Zero, "A counter step must not throw ice shards.");
            Assert.That(CountPlayingEffects("Ice Crack Effect"), Is.EqualTo(1),
                "The counted-down ice block must play its crack particles.");

            refresh.Invoke(frozen, new object[] { unfreezeCount });
            Assert.That(shards.particleCount, Is.GreaterThan(0), "Breaking ice must throw shards.");
            Assert.That(CountPlayingEffects("Ice Crack Effect"), Is.Zero,
                "Breaking ice must not show the counter step particles.");
            Assert.That(CountPlayingEffects("Ice Break Effect"), Is.Zero,
                "Breaking ice must not add a second puff beside the shards.");
        }

        private static int CountPlayingEffects(string effectName)
        {
            int count = 0;
            foreach (ParticleSystem effect in UnityEngine.Object.FindObjectsOfType<ParticleSystem>())
                if (effect.name == effectName && effect.isPlaying)
                    count++;
            return count;
        }

        private static void AssertReleaseLayerMatches(Component bar, Bounds frozenBounds, string when)
        {
            var iceRenderers = (List<SpriteRenderer>)PieceType.GetField("iceRenderers", Any).GetValue(bar);
            SpriteRenderer release = null;
            foreach (SpriteRenderer renderer in iceRenderers)
                if (renderer != null && renderer.enabled)
                    release = renderer;

            Assert.That(release, Is.Not.Null, $"No fading ice layer {when}.");
            Bounds releaseBounds = release.bounds;
            string detail = $"{when}: release size {releaseBounds.size} scale {release.transform.localScale} " +
                            $"drawMode {release.drawMode} rendererSize {release.size}, frozen ice size {frozenBounds.size}";
            Assert.That(releaseBounds.size.x, Is.EqualTo(frozenBounds.size.x).Within(BoundsTolerance), detail);
            Assert.That(releaseBounds.size.y, Is.EqualTo(frozenBounds.size.y).Within(BoundsTolerance), detail);
            Assert.That(Vector2.Distance(releaseBounds.center, frozenBounds.center), Is.LessThan(BoundsTolerance), detail);
        }
    }
}
#endif
