namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>
    /// Everything one won level gave the player. All of it is already saved when the
    /// receipt exists; screens only present it.
    /// </summary>
    public readonly struct LevelRewardReceipt
    {
        public readonly int LevelNumber;
        public readonly int CoinReward;
        public readonly int BlockCount;
        public readonly WinStreakResult Streak;
        public readonly int PiggyBankBefore;
        public readonly int PiggyBankAfter;
        /// <summary>On top of the coin reward; not earned on most levels.</summary>
        public readonly LevelChestReward Chest;

        public LevelRewardReceipt(
            int levelNumber,
            int coinReward,
            int blockCount,
            WinStreakResult streak,
            int piggyBankBefore,
            int piggyBankAfter,
            LevelChestReward chest = default)
        {
            LevelNumber = levelNumber;
            CoinReward = coinReward;
            BlockCount = blockCount;
            Streak = streak;
            PiggyBankBefore = piggyBankBefore;
            PiggyBankAfter = piggyBankAfter;
            Chest = chest;
        }
    }
}
