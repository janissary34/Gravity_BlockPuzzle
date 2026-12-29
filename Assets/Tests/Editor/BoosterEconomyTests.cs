using System;
using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Infrastructure.Services;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class BoosterEconomyTests
    {
        private BoosterEconomyConfig LoadAuthoredConfig()
        {
            BoosterEconomyConfig config = AssetDatabase.LoadAssetAtPath<BoosterEconomyConfig>(
                "Assets/Config/Boosters/BoosterEconomyConfig.asset");
            Assert.That(config, Is.Not.Null);
            return config;
        }

        [Test]
        public void AuthoredConfig_HasExpectedUnlockLevelsAndInitialGrants()
        {
            BoosterEconomyConfig config = LoadAuthoredConfig();

            Assert.That(config.GetUnlockLevel(BoosterRewardType.FreezeTimer), Is.EqualTo(4));
            Assert.That(config.GetUnlockLevel(BoosterRewardType.Hammer), Is.EqualTo(6));
            Assert.That(config.GetUnlockLevel(BoosterRewardType.Rocket), Is.EqualTo(10));

            Assert.That(config.GetInitialGrantAmount(BoosterRewardType.FreezeTimer), Is.EqualTo(2));
            Assert.That(config.GetInitialGrantAmount(BoosterRewardType.Hammer), Is.EqualTo(2));
            Assert.That(config.GetInitialGrantAmount(BoosterRewardType.Rocket), Is.EqualTo(2));

            Assert.That(config.IsBoosterUnlockedAtLevel(BoosterRewardType.FreezeTimer, 3), Is.False);
            Assert.That(config.IsBoosterUnlockedAtLevel(BoosterRewardType.FreezeTimer, 4), Is.True);
            Assert.That(config.IsBoosterUnlockedAtLevel(BoosterRewardType.Hammer, 5), Is.False);
            Assert.That(config.IsBoosterUnlockedAtLevel(BoosterRewardType.Hammer, 6), Is.True);
            Assert.That(config.IsBoosterUnlockedAtLevel(BoosterRewardType.Rocket, 9), Is.False);
            Assert.That(config.IsBoosterUnlockedAtLevel(BoosterRewardType.Rocket, 10), Is.True);
        }

        [Test]
        public void FirstClearPeriodicRewards_ComeAtTheConfiguredLevels()
        {
            BoosterEconomyConfig config = LoadAuthoredConfig();
            var service = new BoosterEconomyService(config, new MemoryInventory(), new MemoryPersistence());
            var levels = new Dictionary<BoosterRewardType, List<int>>
            {
                { BoosterRewardType.FreezeTimer, new List<int>() },
                { BoosterRewardType.Hammer, new List<int>() },
                { BoosterRewardType.Rocket, new List<int>() }
            };

            for (int level = 1; level <= 109; level++)
            {
                foreach (BoosterEconomyGrant grant in service.ProcessFirstTimeLevelCompletion(level))
                {
                    Assert.That(grant.Amount, Is.EqualTo(1));
                    levels[grant.BoosterType].Add(level);
                }
            }

            Assert.That(levels[BoosterRewardType.FreezeTimer], Is.EqualTo(new[] { 30, 50, 70, 90 }));
            Assert.That(levels[BoosterRewardType.Hammer], Is.EqualTo(new[] { 25, 45, 65, 85, 105 }));
            Assert.That(levels[BoosterRewardType.Rocket], Is.EqualTo(new[] { 53, 93 }));
        }

        [Test]
        public void FullCampaignSimulation_CombinesInitialUnlockGiftsAndPeriodicRewards()
        {
            BoosterEconomyConfig config = LoadAuthoredConfig();
            var inventory = new MemoryInventory();
            var service = new BoosterEconomyService(config, inventory, new MemoryPersistence());

            for (int level = 1; level <= 109; level++)
            {
                service.EnsureInitialUnlockGrantsForLevel(level);
                service.ProcessFirstTimeLevelCompletion(level);
            }

            // Two of each when they unlock, the rest on the way.
            Assert.That(inventory.GetCount(BoosterRewardType.FreezeTimer), Is.EqualTo(6));
            Assert.That(inventory.GetCount(BoosterRewardType.Hammer), Is.EqualTo(7));
            Assert.That(inventory.GetCount(BoosterRewardType.Rocket), Is.EqualTo(4));
        }

        [TestCase(BoosterRewardType.FreezeTimer, 500)]
        [TestCase(BoosterRewardType.Hammer, 700)]
        [TestCase(BoosterRewardType.Rocket, 1900)]
        public void Purchase_TakesThePriceAndAddsOneBooster(BoosterRewardType booster, int price)
        {
            int coins = price + 10;
            var inventory = new MemoryInventory();
            inventory.Grant(booster, 1);
            BoosterEconomyService shop = CreateShop(inventory, amount =>
            {
                if (coins < amount)
                    return false;
                coins -= amount;
                return true;
            });

            Assert.That(shop.TryPurchase(booster), Is.True);
            Assert.That(coins, Is.EqualTo(10));
            Assert.That(inventory.GetCount(booster), Is.EqualTo(2));

            Assert.That(shop.TryPurchase(booster), Is.False, "Too few coins buy nothing.");
            Assert.That(coins, Is.EqualTo(10));
            Assert.That(inventory.GetCount(booster), Is.EqualTo(2));
        }

        [Test]
        public void Purchase_NeverSellsALockedBooster()
        {
            int spent = 0;
            var inventory = new MemoryInventory();
            BoosterEconomyService shop = CreateShop(inventory, amount =>
            {
                spent += amount;
                return true;
            });

            Assert.That(shop.TryGetPurchaseOffer(BoosterRewardType.Rocket, out _), Is.False);
            Assert.That(shop.TryPurchase(BoosterRewardType.Rocket), Is.False);
            Assert.That(spent, Is.Zero);
            Assert.That(inventory.IsUnlocked(BoosterRewardType.Rocket), Is.False);
        }

        [Test]
        public void Purchase_IsOffWithoutAWayToPay()
        {
            var inventory = new MemoryInventory();
            inventory.Grant(BoosterRewardType.Hammer, 1);

            Assert.That(CreateShop(inventory, null).TryPurchase(BoosterRewardType.Hammer), Is.False);
            Assert.That(inventory.GetCount(BoosterRewardType.Hammer), Is.EqualTo(1));
        }

        private BoosterEconomyService CreateShop(IPlayerBoosterInventory inventory, Func<int, bool> trySpendCoins)
        {
            return new BoosterEconomyService(LoadAuthoredConfig(), inventory, new MemoryPersistence(), trySpendCoins);
        }

        [Test]
        public void ReplayingCompletedLevel_DoesNotGrantDuplicateRewards()
        {
            BoosterEconomyConfig config = LoadAuthoredConfig();
            var inventory = new MemoryInventory();
            var persistence = new MemoryPersistence();
            var service = new BoosterEconomyService(config, inventory, persistence);

            // Level 30 gives a Freeze Timer on its first clear.
            IReadOnlyList<BoosterEconomyGrant> first = service.ProcessFirstTimeLevelCompletion(30);
            Assert.That(first.Count, Is.EqualTo(1));
            Assert.That(inventory.GetCount(BoosterRewardType.FreezeTimer), Is.EqualTo(1));

            // Replay must grant nothing.
            IReadOnlyList<BoosterEconomyGrant> replay = service.ProcessFirstTimeLevelCompletion(30);
            Assert.That(replay.Count, Is.EqualTo(0));
            Assert.That(inventory.GetCount(BoosterRewardType.FreezeTimer), Is.EqualTo(1));
        }

        [Test]
        public void InitialUnlockGrant_AddsTwoOnceAndNotifiesInventory()
        {
            BoosterEconomyConfig config = LoadAuthoredConfig();
            var inventory = new MemoryInventory();
            var persistence = new MemoryPersistence();
            var service = new BoosterEconomyService(config, inventory, persistence);

            int countChangedCalls = 0;
            inventory.CountChanged += (_, _) => countChangedCalls++;

            IReadOnlyList<BoosterEconomyGrant> first = service.EnsureInitialUnlockGrantsForLevel(4);
            Assert.That(first.Count, Is.EqualTo(1));
            Assert.That(inventory.GetCount(BoosterRewardType.FreezeTimer), Is.EqualTo(2));
            Assert.That(inventory.IsUnlocked(BoosterRewardType.FreezeTimer), Is.True);
            Assert.That(countChangedCalls, Is.EqualTo(1));

            IReadOnlyList<BoosterEconomyGrant> second = service.EnsureInitialUnlockGrantsForLevel(4);
            Assert.That(second.Count, Is.EqualTo(0));
            Assert.That(inventory.GetCount(BoosterRewardType.FreezeTimer), Is.EqualTo(2));
            Assert.That(countChangedCalls, Is.EqualTo(1));
        }

        [Test]
        public void CustomConfigValues_DriveUnlockAndPeriodicRulesWithoutCodeChanges()
        {
            BoosterEconomyConfig custom = ScriptableObject.CreateInstance<BoosterEconomyConfig>();
            try
            {
                custom.ConfigureForTesting(
                    new[]
                    {
                        new BoosterEconomyConfig.BoosterUnlockRule
                        {
                            boosterType = BoosterRewardType.FreezeTimer,
                            unlockLevel = 5,
                            initialGrantAmount = 3
                        }
                    },
                    new[]
                    {
                        new BoosterEconomyConfig.PeriodicRewardBand
                        {
                            bandName = "Custom",
                            minLevel = 10,
                            maxLevel = 12,
                            grants = new[]
                            {
                                new BoosterEconomyConfig.PeriodicBoosterGrant
                                {
                                    boosterType = BoosterRewardType.Rocket,
                                    everyNLevels = 2,
                                    grantAmount = 2
                                }
                            }
                        }
                    });

                var inventory = new MemoryInventory();
                var persistence = new MemoryPersistence();
                var service = new BoosterEconomyService(custom, inventory, persistence);

                Assert.That(service.GetUnlockLevel(BoosterRewardType.FreezeTimer), Is.EqualTo(5));
                Assert.That(service.IsBoosterUnlockedAtLevel(BoosterRewardType.FreezeTimer, 4), Is.False);
                Assert.That(service.IsBoosterUnlockedAtLevel(BoosterRewardType.FreezeTimer, 5), Is.True);

                service.EnsureInitialUnlockGrantsForLevel(5);
                Assert.That(inventory.GetCount(BoosterRewardType.FreezeTimer), Is.EqualTo(3));

                service.ProcessFirstTimeLevelCompletion(10);
                Assert.That(inventory.GetCount(BoosterRewardType.Rocket), Is.EqualTo(0));

                service.ProcessFirstTimeLevelCompletion(11);
                Assert.That(inventory.GetCount(BoosterRewardType.Rocket), Is.EqualTo(2));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(custom);
            }
        }

        [Test]
        public void BoosterInventoryRuntime_ProxyKeepsEarlySubscribersAndSyncsCountsOnConfigure()
        {
            var initial = new MemoryInventory();
            BoosterInventoryRuntime.Configure(initial);

            var received = new List<(BoosterRewardType type, int count)>();
            void Handler(BoosterRewardType type, int count) => received.Add((type, count));
            BoosterInventoryRuntime.Current.CountChanged += Handler;

            try
            {
                var replacement = new MemoryInventory();
                replacement.Grant(BoosterRewardType.Hammer, 4);
                BoosterInventoryRuntime.Configure(replacement);

                Assert.That(received, Has.Some.EqualTo((BoosterRewardType.Hammer, 4)));

                received.Clear();
                replacement.TryConsume(BoosterRewardType.Hammer);
                Assert.That(received, Has.Some.EqualTo((BoosterRewardType.Hammer, 3)));
                Assert.That(BoosterInventoryRuntime.Current.GetCount(BoosterRewardType.Hammer), Is.EqualTo(3));
            }
            finally
            {
                BoosterInventoryRuntime.Current.CountChanged -= Handler;
                BoosterInventoryRuntime.Configure(new PlayerPrefsBoosterInventory());
            }
        }

        [Test]
        public void PlayerPrefsInventory_RemembersSavedValues_AndKeepsThemInStepWithTheSave()
        {
            const string countKey = "GravityPuzzle.BoosterInventory.Hammer.Count";
            const string unlockedKey = "GravityPuzzle.BoosterInventory.Hammer.Unlocked";
            int? savedCount = PlayerPrefs.HasKey(countKey) ? PlayerPrefs.GetInt(countKey) : (int?)null;
            int? savedUnlocked = PlayerPrefs.HasKey(unlockedKey) ? PlayerPrefs.GetInt(unlockedKey) : (int?)null;
            try
            {
                PlayerPrefs.DeleteKey(countKey);
                PlayerPrefs.DeleteKey(unlockedKey);
                var inventory = new PlayerPrefsBoosterInventory();
                Assert.That(inventory.GetCount(BoosterRewardType.Hammer), Is.EqualTo(0));
                Assert.That(inventory.IsUnlocked(BoosterRewardType.Hammer), Is.False);

                inventory.Grant(BoosterRewardType.Hammer, 2);
                Assert.That(inventory.TryConsume(BoosterRewardType.Hammer), Is.True);
                Assert.That(inventory.GetCount(BoosterRewardType.Hammer), Is.EqualTo(1));
                Assert.That(inventory.IsUnlocked(BoosterRewardType.Hammer), Is.True);

                var nextSession = new PlayerPrefsBoosterInventory();
                Assert.That(nextSession.GetCount(BoosterRewardType.Hammer), Is.EqualTo(1));
                Assert.That(nextSession.IsUnlocked(BoosterRewardType.Hammer), Is.True);

                PlayerPrefs.DeleteKey(countKey);
                PlayerPrefs.DeleteKey(unlockedKey);
                inventory.ForgetSavedValues();
                Assert.That(inventory.GetCount(BoosterRewardType.Hammer), Is.EqualTo(0));
                Assert.That(inventory.IsUnlocked(BoosterRewardType.Hammer), Is.False);
            }
            finally
            {
                Restore(countKey, savedCount);
                Restore(unlockedKey, savedUnlocked);
            }
        }

        private static void Restore(string key, int? value)
        {
            if (value.HasValue)
                PlayerPrefs.SetInt(key, value.Value);
            else
                PlayerPrefs.DeleteKey(key);
        }

        private sealed class MemoryInventory : IPlayerBoosterInventory
        {
            private readonly Dictionary<BoosterRewardType, int> counts = new Dictionary<BoosterRewardType, int>();
            private readonly HashSet<BoosterRewardType> unlocked = new HashSet<BoosterRewardType>();

            public event Action<BoosterRewardType, int> CountChanged;

            public int GetCount(BoosterRewardType boosterType) =>
                counts.TryGetValue(boosterType, out int count) ? count : 0;

            public bool IsUnlocked(BoosterRewardType boosterType) => unlocked.Contains(boosterType);

            public void Grant(BoosterRewardType boosterType, int amount)
            {
                if (amount <= 0)
                    return;

                int next = GetCount(boosterType) + amount;
                counts[boosterType] = next;
                unlocked.Add(boosterType);
                CountChanged?.Invoke(boosterType, next);
            }

            public bool TryConsume(BoosterRewardType boosterType)
            {
                int current = GetCount(boosterType);
                if (current <= 0)
                    return false;

                counts[boosterType] = current - 1;
                CountChanged?.Invoke(boosterType, current - 1);
                return true;
            }
        }

        private sealed class MemoryPersistence : IBoosterEconomyPersistence
        {
            private readonly HashSet<BoosterRewardType> unlocks = new HashSet<BoosterRewardType>();
            private readonly HashSet<int> levels = new HashSet<int>();

            public bool HasClaimedInitialUnlock(BoosterRewardType boosterType) => unlocks.Contains(boosterType);
            public void MarkInitialUnlockClaimed(BoosterRewardType boosterType) => unlocks.Add(boosterType);
            public bool HasClaimedLevelCompletion(int levelNumber) => levels.Contains(levelNumber);
            public void MarkLevelCompletionClaimed(int levelNumber) => levels.Add(levelNumber);
        }
    }
}
