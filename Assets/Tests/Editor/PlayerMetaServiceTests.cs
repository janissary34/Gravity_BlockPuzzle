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
        public void WonLevel_LeavesItsReceipt_ForOneShowing_EvenAfterARestart()
        {
            service.CompleteLevel(1, 40, 60);
            LevelRewardReceipt won = service.CompleteLevel(2, 45, 70);
            var restarted = new PlayerMetaService(config, boosters, persistence);

            Assert.That(restarted.TryTakeUnshownReceipt(out LevelRewardReceipt shown), Is.True);
            Assert.That(shown.LevelNumber, Is.EqualTo(2));
            Assert.That(shown.CoinReward, Is.EqualTo(45));
            Assert.That(shown.BlockCount, Is.EqualTo(70));
            Assert.That(shown.Streak.Before, Is.EqualTo(won.Streak.Before));
            Assert.That(shown.Streak.After, Is.EqualTo(won.Streak.After));
            Assert.That(shown.Streak.Stored, Is.EqualTo(won.Streak.Stored));
            Assert.That(shown.PiggyBankBefore, Is.EqualTo(won.PiggyBankBefore));
            Assert.That(shown.PiggyBankAfter, Is.EqualTo(won.PiggyBankAfter));

            Assert.That(restarted.TryTakeUnshownReceipt(out _), Is.False);
            Assert.That(new PlayerMetaService(config, boosters, persistence).TryTakeUnshownReceipt(out _), Is.False);
            Assert.That(persistence.State.winStreak, Is.EqualTo(2), "Showing the receipt changed the progress.");
        }

        [Test]
        public void DoubledCoins_ReachTheWaitingReceipt_AndNothingElse()
        {
            service.UpdateUnshownCoinReward(90);
            Assert.That(service.TryTakeUnshownReceipt(out _), Is.False);

            service.CompleteLevel(1, 45, 60);
            service.UpdateUnshownCoinReward(90);

            Assert.That(service.TryTakeUnshownReceipt(out LevelRewardReceipt shown), Is.True);
            Assert.That(shown.CoinReward, Is.EqualTo(90));
            Assert.That(shown.BlockCount, Is.EqualTo(60));
        }

        [Test]
        public void ProgressSavedBeforeReceiptsExisted_HasNoneWaiting()
        {
            persistence.State = JsonUtility.FromJson<PlayerMetaState>("{\"winStreak\":2,\"piggyBankCoins\":1300}");
            var reopened = new PlayerMetaService(config, boosters, persistence);

            Assert.That(reopened.WinStreak, Is.EqualTo(2));
            Assert.That(reopened.TryTakeUnshownReceipt(out _), Is.False);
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

        [Test]
        public void ChestLevel_GivesItsRewardsOnce_AndOnlyCoinsWhenTheCampaignStartsOver()
        {
            var chests = new PlayerMetaService(config, boosters, persistence, opensLevelChests: true);
            int before = boosters.GetCount(BoosterRewardType.FreezeTimer);

            Assert.That(chests.CompleteLevel(19, 40, 10).Chest.IsEarned, Is.False);

            LevelChestReward first = chests.CompleteLevel(20, 40, 10).Chest;
            Assert.That(first.Coins, Is.EqualTo(200));
            Assert.That(first.BoosterType, Is.EqualTo(BoosterRewardType.FreezeTimer));
            Assert.That(first.BoosterAmount, Is.EqualTo(1));
            Assert.That(boosters.GetCount(BoosterRewardType.FreezeTimer), Is.EqualTo(before + 1));

            var nextSession = new PlayerMetaService(config, boosters, persistence, opensLevelChests: true);
            Assert.That(nextSession.TryTakeUnshownReceipt(out LevelRewardReceipt saved), Is.True);
            Assert.That(saved.Chest.Coins, Is.EqualTo(200));
            Assert.That(saved.Chest.BoosterAmount, Is.EqualTo(1));

            LevelChestReward again = nextSession.CompleteLevel(20, 40, 10).Chest;
            Assert.That(again.Coins, Is.EqualTo(200));
            Assert.That(again.BoosterAmount, Is.Zero);
            Assert.That(boosters.GetCount(BoosterRewardType.FreezeTimer), Is.EqualTo(before + 1));
        }

        [Test]
        public void ChestLevel_GivesUnlimitedLivesAtSixty_AndNeverALockedBooster()
        {
            var chests = new PlayerMetaService(config, boosters, persistence, opensLevelChests: true);

            Assert.That(chests.CompleteLevel(60, 40, 10).Chest.UnlimitedLivesMinutes, Is.EqualTo(15));
            Assert.That(chests.CompleteLevel(100, 40, 10).Chest.BoosterAmount, Is.Zero);
            Assert.That(boosters.IsUnlocked(BoosterRewardType.Rocket), Is.False);
        }

        [Test]
        public void ChestsSwitchedOff_GiveNothing()
        {
            Assert.That(service.CompleteLevel(20, 40, 10).Chest.IsEarned, Is.False);
        }

        [Test]
        public void AuthoredChests_StandOnChestLevelsAndHoldUnlockedBoosters()
        {
            var authored = UnityEditor.AssetDatabase.LoadAssetAtPath<MetaRewardConfig>("Assets/Config/MetaRewardConfig.asset");
            var economy = UnityEditor.AssetDatabase.LoadAssetAtPath<BoosterEconomyConfig>(
                "Assets/Config/Boosters/BoosterEconomyConfig.asset");

            Assert.That(authored.LevelChestExtras.Count, Is.EqualTo(5));
            foreach (LevelChestExtra extra in authored.LevelChestExtras)
            {
                Assert.That(LevelChestRules.IsChestLevel(extra.level, authored.LevelChestInterval), Is.True);
                Assert.That(extra.boosterAmount == 0 ||
                    economy.IsBoosterUnlockedAtLevel(extra.boosterType, extra.level), Is.True);
            }
        }
    }
}
