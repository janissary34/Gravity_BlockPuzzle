using System.Reflection;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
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
            HomeRewardCollectView collect = host.AddComponent<HomeRewardCollectView>();
            int starts = 0;
            using (var flow = new HomeFlowController(view, collect, () => starts++, () => { }, () => { }, () => true, () => { }))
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
        public void PlayButton_WithoutLives_OpensThePopup_AndWorksAgainAfterwards()
        {
            HomeScreenView view = host.AddComponent<HomeScreenView>();
            HomeRewardCollectView collect = host.AddComponent<HomeRewardCollectView>();
            int starts = 0;
            int popups = 0;
            bool hasLife = false;
            using (var flow = new HomeFlowController(
                view, collect, () => starts++, () => { }, () => { }, () => hasLife, () => popups++))
            {
                flow.CompleteEntrance();
                PressPlay(view);
                PressPlay(view);
                Assert.That(popups, Is.EqualTo(1));
                Assert.That(starts, Is.Zero);
                Assert.That(flow.State, Is.EqualTo(HomeFlowState.OutOfLives));

                flow.ReturnToIdle();
                hasLife = true;
                PressPlay(view);
                Assert.That(starts, Is.EqualTo(1));
            }
        }

        [Test]
        public void LevelChest_OpensOnce_BeforeTheButtonsWork()
        {
            HomeScreenView view = host.AddComponent<HomeScreenView>();
            HomeRewardCollectView collect = host.AddComponent<HomeRewardCollectView>();
            int starts = 0;
            int chests = 0;
            using (var flow = new HomeFlowController(view, collect, () => starts++, () => { }, () => { }, () => true, () => { }))
            {
                flow.AwaitChest(() => chests++);
                Assert.That(chests, Is.Zero, "The chest opened behind the loading cover.");

                flow.CompleteEntrance();
                PressPlay(view);
                Assert.That(chests, Is.EqualTo(1));
                Assert.That(starts, Is.Zero);
                Assert.That(flow.State, Is.EqualTo(HomeFlowState.OpeningChest));

                flow.ReturnToIdle();
                PressPlay(view);
                Assert.That(chests, Is.EqualTo(1));
                Assert.That(starts, Is.EqualTo(1));
            }
        }

        [Test]
        public void DisposedFlow_IgnoresTheButton()
        {
            HomeScreenView view = host.AddComponent<HomeScreenView>();
            HomeRewardCollectView collect = host.AddComponent<HomeRewardCollectView>();
            int starts = 0;
            var flow = new HomeFlowController(view, collect, () => starts++, () => { }, () => { }, () => true, () => { });
            flow.CompleteEntrance();
            flow.Dispose();
            PressPlay(view);

            Assert.That(starts, Is.Zero);
        }

        [Test]
        public void ScreenBeforeAWin_TakesTheRewardsOffAgain()
        {
            var after = new HomeScreenState(8, 500, 0, 350, 3000, new LevelChestProgress(50, 8f / 50f), 90);
            var receipt = new LevelRewardReceipt(7, 80, 64, new WinStreakResult(4, 5, 0, true), 300, 350);

            HomeScreenState before = after.Before(receipt, new LevelChestProgress(50, 7f / 50f));

            Assert.That(before.LevelNumber, Is.EqualTo(7));
            Assert.That(before.CoinBalance, Is.EqualTo(420));
            Assert.That(before.WinStreak, Is.EqualTo(4));
            Assert.That(before.PiggyBankCoins, Is.EqualTo(300));
            Assert.That(before.PiggyBankCapacity, Is.EqualTo(3000));
            Assert.That(before.Chest.Fraction, Is.EqualTo(7f / 50f));
            Assert.That(before.BlockBalance, Is.EqualTo(26));
        }

        [Test]
        public void ScreenWithAChest_HoldsBackOnlyItsCoins()
        {
            var after = new HomeScreenState(21, 740, 2, 350, 3000, new LevelChestProgress(40, .05f), 90);

            HomeScreenState waiting = after.WithoutCoins(200);

            Assert.That(waiting.CoinBalance, Is.EqualTo(540));
            Assert.That(waiting.LevelNumber, Is.EqualTo(21));
            Assert.That(waiting.BlockBalance, Is.EqualTo(90));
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
