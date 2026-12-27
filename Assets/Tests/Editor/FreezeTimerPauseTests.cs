using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>The Freeze Timer stops the clock; only a menu also stops what moves on the board.</summary>
    public sealed class FreezeTimerPauseTests
    {
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private readonly object freeze = new object();
        private readonly object menu = new object();
        private GameObject root;
        private PrototypeBoard board;
        private PrototypeBoard previousBoard;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Board");
            board = root.AddComponent<PrototypeBoard>();
            Set("TimeLimit", 60f);
            Set("TimeRemaining", 60f);
            Set("IsTimerStarted", true);
            previousBoard = PrototypeBoard.Active;
            Set("Active", board);
        }

        [TearDown]
        public void TearDown()
        {
            Set("Active", previousBoard);
            Object.DestroyImmediate(root);
        }

        [Test]
        public void Freeze_StopsTheClock_ButNotThePlay()
        {
            Assert.That(board.TryFreezeTimer(freeze), Is.True);
            Assert.That(board.IsTimerPaused, Is.True);
            Assert.That(board.IsPlayPaused, Is.False);

            board.ResumeTimer(freeze);
            Assert.That(board.IsTimerPaused, Is.False);
            Assert.That(board.IsPlayPaused, Is.False);
        }

        [Test]
        public void MenuDuringAFreeze_StopsThePlay_UntilItCloses()
        {
            board.TryFreezeTimer(freeze);
            board.TryPauseTimer(menu);
            Assert.That(board.IsPlayPaused, Is.True);

            board.ResumeTimer(menu);
            Assert.That(board.IsPlayPaused, Is.False);
            Assert.That(board.IsTimerPaused, Is.True, "The freeze goes on after the menu.");
        }

        [Test]
        public void HandedOverFreeze_StaysAFreeze()
        {
            var booster = new object();
            board.TryFreezeTimer(freeze);

            Assert.That(board.TryTransferTimerPause(freeze, booster), Is.True);
            Assert.That(board.IsTimerPaused, Is.True);
            Assert.That(board.IsPlayPaused, Is.False);
            board.ResumeTimer(booster);
            Assert.That(board.IsTimerPaused, Is.False);
        }

        [Test]
        public void ShreddedBlocks_KeepFlyingToTheProgressBar_DuringAFreeze()
        {
            var progress = root.AddComponent<LevelProgressManager>();

            board.TryFreezeTimer(freeze);
            Assert.That(IsProgressPaused(progress), Is.False);
            board.TryPauseTimer(menu);
            Assert.That(IsProgressPaused(progress), Is.True);
        }

        private static bool IsProgressPaused(LevelProgressManager progress)
        {
            typeof(LevelProgressManager).GetMethod("SyncPresentationPause", Any).Invoke(progress, null);
            return (bool)typeof(LevelProgressManager).GetField("isPresentationPaused", Any).GetValue(progress);
        }

        private void Set(string property, object value)
        {
            typeof(PrototypeBoard).GetProperty(property, Any).SetValue(board, value);
        }
    }
}
