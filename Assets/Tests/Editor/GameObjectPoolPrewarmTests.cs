using GravityPuzzle.Infrastructure.Pooling;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>The loading cover only keeps moving while the pools fill in small steps.</summary>
    public sealed class GameObjectPoolPrewarmTests
    {
        private const int Capacity = 3;

        private GameObject root;
        private GameObject prefab;
        private GameObjectPool<FlyingProgressVoxelView> pool;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Pool");
            prefab = new GameObject("View");
            pool = new GameObjectPool<FlyingProgressVoxelView>(
                prefab.AddComponent<FlyingProgressVoxelView>(), root.transform, Capacity);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(prefab);
        }

        [Test]
        public void PrewarmNext_CreatesOneInstanceAtATime_UntilThePoolIsFull()
        {
            for (int created = 1; created <= Capacity; created++)
            {
                Assert.That(pool.PrewarmNext(), Is.True);
                Assert.That(pool.AvailableCount, Is.EqualTo(created));
            }

            Assert.That(pool.PrewarmNext(), Is.False);
            Assert.That(root.transform.childCount, Is.EqualTo(Capacity));
        }

        [Test]
        public void Prewarm_FinishesWhatPrewarmNextStarted()
        {
            pool.PrewarmNext();
            pool.Prewarm();
            Assert.That(pool.AvailableCount, Is.EqualTo(Capacity));
            Assert.That(root.transform.childCount, Is.EqualTo(Capacity));
        }
    }
}
