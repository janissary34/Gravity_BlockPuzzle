using GravityPuzzle.Config;

namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>What one opened level chest gave. The default value means that no chest was opened.</summary>
    public readonly struct LevelChestReward
    {
        public readonly int Coins;
        /// <summary>Only meaningful with a booster amount above zero.</summary>
        public readonly BoosterRewardType BoosterType;
        public readonly int BoosterAmount;
        public readonly int UnlimitedLivesMinutes;

        public LevelChestReward(int coins, BoosterRewardType boosterType, int boosterAmount, int unlimitedLivesMinutes)
        {
            Coins = coins;
            BoosterType = boosterType;
            BoosterAmount = boosterAmount;
            UnlimitedLivesMinutes = unlimitedLivesMinutes;
        }

        public bool IsEarned => Coins > 0 || BoosterAmount > 0 || UnlimitedLivesMinutes > 0;

        public LevelChestReward OnlyCoins()
        {
            return new LevelChestReward(Coins, default, 0, 0);
        }
    }
}
