using System.Reflection;
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class HomeScreenTests
    {
        private GameObject host;

        [SetUp]
        public void SetUp()
        {
            host = new GameObject("Home", typeof(RectTransform));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(host);
        }

        [Test]
        public void PlayButton_WaitsForTheCover_ThenStartsTheLevelOnce()
        {
            HomeScreenView view = host.AddComponent<HomeScreenView>();
            int starts = 0;
            using (var flow = new HomeFlowController(view, () => starts++))
            {
                PressPlay(view);
                Assert.That(starts, Is.Zero, "The button worked behind the loading cover.");

                flow.CompleteEntrance();
                PressPlay(view);
                PressPlay(view);
                Assert.That(starts, Is.EqualTo(1));
                Assert.That(flow.State, Is.EqualTo(HomeFlowState.Leaving));
            }
        }

        [Test]
        public void DisposedFlow_IgnoresTheButton()
        {
            HomeScreenView view = host.AddComponent<HomeScreenView>();
            int starts = 0;
            var flow = new HomeFlowController(view, () => starts++);
            flow.CompleteEntrance();
            flow.Dispose();
            PressPlay(view);

            Assert.That(starts, Is.Zero);
        }

        [Test]
        public void EveryCampaignLevel_HasAPreview()
        {
            var sequence = AssetDatabase.LoadAssetAtPath<GravityLevelSequence>("Assets/Resources/LevelSequence.asset");
            var visuals = AssetDatabase.LoadAssetAtPath<PieceVisualConfig>("Assets/PieceVisualConfig.asset");
            LevelPreviewGraphic preview = host.AddComponent<LevelPreviewGraphic>();

            Assert.That(sequence.levels, Is.Not.Empty);
            foreach (GravityLevelDefinition level in sequence.levels)
            {
                preview.Show(level, visuals);
                Assert.That(preview.CellCount, Is.GreaterThan(0), level.name);
            }
        }

        private static void PressPlay(HomeScreenView view)
        {
            typeof(HomeScreenView).GetMethod("HandlePlayPressed", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(view, null);
        }
    }
}
