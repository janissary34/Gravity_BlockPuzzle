using System;
using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;

namespace GravityPuzzle.Infrastructure.Services
{
    public interface IPlayerMetaService
    {
        /// <summary>Filled steps the next win builds on.</summary>
        int WinStreak { get; }
        int PiggyBankCoins { get; }
        /// <summary>Every block won so far. What is left of them is the build service's business.</summary>
        int CollectedBlocks { get; }

        /// <summary>Gives up the running attempt, so the level no longer counts as a first try.</summary>
        void RecordRetry(int levelNumber);

        /// <summary>
        /// Saves everything a won level adds and returns it for presentation. The coins and
        /// the unlimited lives of a chest on the receipt are still to be credited by their owners.
        /// </summary>
        LevelRewardReceipt CompleteLevel(int levelNumber, int coinReward, int blockCount);

        /// <summary>The won level paid out more coins after all; the waiting receipt has to say so.</summary>
        void UpdateUnshownCoinReward(int coinReward);

        /// <summary>Hands out the last won level's receipt once, for the screen that shows it.</summary>
        bool TryTakeUnshownReceipt(out LevelRewardReceipt receipt);
    }

    /// <summary>
    /// The sole owner of the win streak, the piggy bank, the collected block total, the opened
    /// level chests and the receipt that waits for the Home screen.
    /// Coins stay with GravityLevelRuntime and boosters with the booster inventory.
    /// </summary>
    public sealed class PlayerMetaService : IPlayerMetaService
    {
        private readonly MetaRewardConfig config;
        private readonly IPlayerBoosterInventory boosterInventory;
        private readonly IPlayerMetaPersistence persistence;
        private readonly bool opensLevelChests;
        private PlayerMetaState state;

        /// <param name="opensLevelChests">False leaves the chests closed.</param>
        public PlayerMetaService(
            MetaRewardConfig config,
            IPlayerBoosterInventory boosterInventory,
            IPlayerMetaPersistence persistence,
            bool opensLevelChests = false)
        {
            this.opensLevelChests = opensLevelChests;
            this.config = config != null ? config : throw new ArgumentNullException(nameof(config));
            this.boosterInventory = boosterInventory ?? throw new ArgumentNullException(nameof(boosterInventory));
            this.persistence = persistence ?? throw new ArgumentNullException(nameof(persistence));
            state = persistence.Load();
        }

        public int WinStreak => state.winStreak;
        public int PiggyBankCoins => state.piggyBankCoins;
        public int CollectedBlocks => state.collectedBlocks;

        public void RecordRetry(int levelNumber)
        {
            state.winStreak = 0;
            state.retriedLevelNumber = levelNumber;
            persistence.Save(state);
        }

        public LevelRewardReceipt CompleteLevel(int levelNumber, int coinReward, int blockCount)
        {
            bool canGrantReward = TryResolveStreakBooster(out BoosterRewardType booster);
            WinStreakResult streak = WinStreakRules.ResolveWin(
                state.winStreak,
                config.StreakLength,
                state.retriedLevelNumber != levelNumber,
                canGrantReward);
            int piggyBankBefore = state.piggyBankCoins;

            state.winStreak = streak.Stored;
            state.retriedLevelNumber = 0;
            state.piggyBankCoins = PiggyBankRules.Fill(
                piggyBankBefore, config.PiggyBankCoinsPerLevel, config.PiggyBankCapacity);
            state.collectedBlocks = (int)Math.Min(int.MaxValue, (long)state.collectedBlocks + Math.Max(0, blockCount));
            LevelChestReward chest = OpenChest(levelNumber);
            var receipt = new LevelRewardReceipt(
                levelNumber, coinReward, blockCount, streak, piggyBankBefore, state.piggyBankCoins, chest);
            state.unshownReceipt = SavedRewardReceipt.From(receipt);
            persistence.Save(state);

            if (streak.IsRewardEarned)
                boosterInventory.Grant(booster, config.StreakRewardAmount);
            if (chest.BoosterAmount > 0)
                boosterInventory.Grant(chest.BoosterType, chest.BoosterAmount);

            return receipt;
        }

        public void UpdateUnshownCoinReward(int coinReward)
        {
            if (!state.unshownReceipt.IsWaiting)
                return;

            state.unshownReceipt.coinReward = coinReward;
            persistence.Save(state);
        }

        public bool TryTakeUnshownReceipt(out LevelRewardReceipt receipt)
        {
            SavedRewardReceipt saved = state.unshownReceipt;
            if (!saved.IsWaiting)
            {
                receipt = default;
                return false;
            }

            state.unshownReceipt = default;
            persistence.Save(state);
            receipt = saved.ToReceipt();
            return true;
        }

        /// <summary>
        /// The campaign starts over after its last level; a chest opened before then gives only its coins.
        /// </summary>
        private LevelChestReward OpenChest(int levelNumber)
        {
            if (!opensLevelChests || !LevelChestRules.IsChestLevel(levelNumber, config.LevelChestInterval))
                return default;

            LevelChestReward chest = config.GetLevelChest(levelNumber);
            int[] opened = state.openedChestLevels ?? Array.Empty<int>();
            if (Array.IndexOf(opened, levelNumber) >= 0)
                return chest.OnlyCoins();

            Array.Resize(ref opened, opened.Length + 1);
            opened[opened.Length - 1] = levelNumber;
            state.openedChestLevels = opened;
            // As with the streak, a locked booster must not come out of a chest.
            return chest.BoosterAmount > 0 && !boosterInventory.IsUnlocked(chest.BoosterType)
                ? new LevelChestReward(chest.Coins, default, 0, chest.UnlimitedLivesMinutes)
                : chest;
        }

        // Granting a booster also unlocks it, so a locked one must never be the reward.
        private bool TryResolveStreakBooster(out BoosterRewardType booster)
        {
            IReadOnlyList<BoosterRewardType> candidates = config.StreakRewardBoosters;
            for (int index = 0; index < candidates.Count; index++)
            {
                if (!boosterInventory.IsUnlocked(candidates[index]))
                    continue;

                booster = candidates[index];
                return true;
            }

            booster = default;
            return false;
        }
    }
}
