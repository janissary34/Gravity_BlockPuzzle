using System;
using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Infrastructure.Services;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class PlayerMetaServiceTests
    {
        private sealed class MemoryMetaPersistence : IPlayerMetaPersistence
        {
            public PlayerMetaState State;
            public PlayerMetaState Load() => State;
            public void Save(PlayerMetaState state) => State = state;
        }

        private sealed class MemoryBoosterInventory : IPlayerBoosterInventory
        {
            public readonly HashSet<BoosterRewardType> Unlocked = new HashSet<BoosterRewardType>();
            private readonly Dictionary<BoosterRewardType, int> counts = new Dictionary<BoosterRewardType, int>();

            public event Action<BoosterRewardType, int> CountChanged;

            public int GetCount(BoosterRewardType boosterType) =>
                counts.TryGetValue(boosterType, out int count) ? count : 0;
            public bool IsUnlocked(BoosterRewardType boosterType) => Unlocked.Contains(boosterType);
            public bool TryConsume(BoosterRewardType boosterType) => false;

            public void Grant(BoosterRewardType boosterType, int amount)
            {
                counts[boosterType] = GetCount(boosterType) + amount;
                Unlocked.Add(boosterType);
                CountChanged?.Invoke(boosterType, counts[boosterType]);
            }
        }

        private MetaRewardConfig config;
        private MemoryMetaPersistence persistence;
        private MemoryBoosterInventory boosters;
        private PlayerMetaService service;

        [SetUp]
        public void SetUp()
        {
            config = ScriptableObject.CreateInstance<MetaRewardConfig>();
            persistence = new MemoryMetaPersistence();
            boosters = new MemoryBoosterInventory();
            boosters.Unlocked.Add(BoosterRewardType.FreezeTimer);
            service = new PlayerMetaService(config, boosters, persistence);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(config);
        }

        [Test]
        public void FirstTryWin_FillsOneStreakStep()
        {
            WinStreakResult streak = service.CompleteLevel(1, 40, 60).Streak;

            Assert.That(streak.Before, Is.EqualTo(0));
            Assert.That(streak.After, Is.EqualTo(1));
            Assert.That(persistence.State.winStreak, Is.EqualTo(1));
        }

        [Test]
        public void SavedState_IsReadable_WithoutChangingIt()
        {
            service.CompleteLevel(1, 40, 60);
            var reopened = new PlayerMetaService(config, boosters, persistence);

            Assert.That(reopened.WinStreak, Is.EqualTo(1));
            Assert.That(reopened.PiggyBankCoins, Is.EqualTo(config.PiggyBankCoinsPerLevel));
            Assert.That(persistence.State.winStreak, Is.EqualTo(1));
        }

        [Test]
        public void Retry_BreaksTheStreak_AndThatLevelNoLongerCounts()
        {
            service.CompleteLevel(1, 40, 60);
            service.RecordRetry(2);
            WinStreakResult retried = service.CompleteLevel(2, 40, 60).Streak;
            WinStreakResult next = service.CompleteLevel(3, 40, 60).Streak;

            Assert.That(retried.After, Is.EqualTo(0));
            Assert.That(next.Before, Is.EqualTo(0));
            Assert.That(next.After, Is.EqualTo(1));
        }

        [Test]
        public void Retry_IsRememberedAfterTheAppRestarts()
        {
            service.CompleteLevel(1, 40, 60);
            service.RecordRetry(2);
            var restarted = new PlayerMetaService(config, boosters, persistence);

            Assert.That(restarted.CompleteLevel(2, 40, 60).Streak.After, Is.EqualTo(0));
        }

        [Test]
        public void FullStreak_GrantsOneBooster_ShowsAFullBar_AndStartsOver()
        {
            LevelRewardReceipt last = default;
            for (int level = 1; level <= config.StreakLength; level++)
                last = service.CompleteLevel(level, 40, 60);

            Assert.That(last.Streak.IsRewardEarned, Is.True);
            Assert.That(last.Streak.After, Is.EqualTo(config.StreakLength));
            Assert.That(boosters.GetCount(BoosterRewardType.FreezeTimer), Is.EqualTo(config.StreakRewardAmount));
            Assert.That(service.CompleteLevel(config.StreakLength + 1, 40, 60).Streak.Before, Is.EqualTo(0));
        }

        [Test]
        public void FullStreak_WaitsWhileTheRewardBoosterIsLocked()
        {
            boosters.Unlocked.Clear();
            for (int level = 1; level <= config.StreakLength; level++)
                service.CompleteLevel(level, 40, 60);

            Assert.That(boosters.GetCount(BoosterRewardType.FreezeTimer), Is.EqualTo(0));
            Assert.That(boosters.IsUnlocked(BoosterRewardType.FreezeTimer), Is.False, "The streak must not unlock a booster early.");

            boosters.Unlocked.Add(BoosterRewardType.FreezeTimer);
            Assert.That(service.CompleteLevel(config.StreakLength + 1, 40, 60).Streak.IsRewardEarned, Is.True);
        }

        [Test]
        public void PiggyBank_GrowsPerLevel_AndStopsAtItsCapacity()
        {
            persistence.State.piggyBankCoins = config.PiggyBankCapacity - config.PiggyBankCoinsPerLevel / 2;
            service = new PlayerMetaService(config, boosters, persistence);

            LevelRewardReceipt filling = service.CompleteLevel(1, 40, 60);
            LevelRewardReceipt full = service.CompleteLevel(2, 40, 60);

            Assert.That(filling.PiggyBankAfter, Is.EqualTo(config.PiggyBankCapacity));
            Assert.That(full.PiggyBankBefore, Is.EqualTo(full.PiggyBankAfter));
        }

        [Test]
        public void PiggyBank_KeepsSavedCoins_WhenTheCapacityIsLowered()
        {
            Assert.That(PiggyBankRules.Fill(500, 50, 300), Is.EqualTo(500));
        }

        [Test]
        public void CollectedBlocks_AddUpAcrossLevels()
        {
            service.CompleteLevel(1, 40, 60);
            service.CompleteLevel(2, 40, 18);

            Assert.That(persistence.State.collectedBlocks, Is.EqualTo(78));
        }
    }
}
