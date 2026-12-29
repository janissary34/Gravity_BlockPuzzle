using System;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;

namespace GravityPuzzle.Infrastructure.Services
{
    /// <summary>A <see cref="LevelRewardReceipt"/> as it is stored until the Home screen has shown it.</summary>
    [Serializable]
    public struct SavedRewardReceipt
    {
        /// <summary>Zero when nothing waits.</summary>
        public int levelNumber;
        public int coinReward;
        public int blockCount;
        public int streakBefore;
        public int streakAfter;
        public int streakStored;
        public bool isStreakRewardEarned;
        public int piggyBankBefore;
        public int piggyBankAfter;
        public int chestCoins;
        public BoosterRewardType chestBooster;
        public int chestBoosterAmount;
        public int chestUnlimitedLivesMinutes;

        public bool IsWaiting => levelNumber > 0;

        public static SavedRewardReceipt From(in LevelRewardReceipt receipt)
        {
            return new SavedRewardReceipt
            {
                levelNumber = receipt.LevelNumber,
                coinReward = receipt.CoinReward,
                blockCount = receipt.BlockCount,
                streakBefore = receipt.Streak.Before,
                streakAfter = receipt.Streak.After,
                streakStored = receipt.Streak.Stored,
                isStreakRewardEarned = receipt.Streak.IsRewardEarned,
                piggyBankBefore = receipt.PiggyBankBefore,
                piggyBankAfter = receipt.PiggyBankAfter,
                chestCoins = receipt.Chest.Coins,
                chestBooster = receipt.Chest.BoosterType,
                chestBoosterAmount = receipt.Chest.BoosterAmount,
                chestUnlimitedLivesMinutes = receipt.Chest.UnlimitedLivesMinutes
            };
        }

        public LevelRewardReceipt ToReceipt()
        {
            return new LevelRewardReceipt(
                levelNumber,
                coinReward,
                blockCount,
                new WinStreakResult(streakBefore, streakAfter, streakStored, isStreakRewardEarned),
                piggyBankBefore,
                piggyBankAfter,
                new LevelChestReward(chestCoins, chestBooster, chestBoosterAmount, chestUnlimitedLivesMinutes));
        }
    }
}
