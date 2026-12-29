using System;
using System.Collections.Generic;
using GravityPuzzle.Gameplay.Meta;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>What the chest of one level holds besides its coins.</summary>
    [Serializable]
    public struct LevelChestExtra
    {
        public int level;
        [Tooltip("Must be unlocked by that level.")]
        public BoosterRewardType boosterType;
        [Min(0)] public int boosterAmount;
        [Min(0)] public int unlimitedLivesMinutes;
    }

    /// <summary>
    /// Balance of the rewards that build up across levels: the win streak, the piggy
    /// bank and the level chest. The player's progress in them belongs to PlayerMetaService.
    /// </summary>
    [CreateAssetMenu(fileName = "MetaRewardConfig", menuName = "Gravity Puzzle/Config/Meta Rewards")]
    public sealed class MetaRewardConfig : ScriptableObject
    {
        [Header("Win Streak")]
        [Tooltip("Levels in a row to beat on the first try. The streak bar needs one authored step for each.")]
        [Min(1)] [SerializeField] private int streakLength = 5;
        [Tooltip("Booster given for a full streak: the first one in this list the player has already unlocked.")]
        [SerializeField] private BoosterRewardType[] streakRewardBoosters = { BoosterRewardType.FreezeTimer };
        [Min(1)] [SerializeField] private int streakRewardAmount = 1;

        [Header("Piggy Bank")]
        [Min(0)] [SerializeField] private int piggyBankCoinsPerLevel = 50;
        [Min(0)] [SerializeField] private int piggyBankCapacity = 3000;

        [Header("Level Chest")]
        [Tooltip("A chest waits at every multiple of this level number.")]
        [Min(1)] [SerializeField] private int levelChestInterval = 20;
        [Min(0)] [SerializeField] private int levelChestCoins = 200;
        [Tooltip("A chest without an entry holds only the coins.")]
        [SerializeField] private LevelChestExtra[] levelChestExtras =
        {
            new LevelChestExtra { level = 20, boosterType = BoosterRewardType.FreezeTimer, boosterAmount = 1 },
            new LevelChestExtra { level = 40, boosterType = BoosterRewardType.Hammer, boosterAmount = 1 },
            new LevelChestExtra { level = 60, unlimitedLivesMinutes = 15 },
            new LevelChestExtra { level = 80, boosterType = BoosterRewardType.Hammer, boosterAmount = 1 },
            new LevelChestExtra { level = 100, boosterType = BoosterRewardType.Rocket, boosterAmount = 1 }
        };

        public int LevelChestInterval => Mathf.Max(1, levelChestInterval);
        public int StreakLength => Mathf.Max(1, streakLength);
        public IReadOnlyList<BoosterRewardType> StreakRewardBoosters => streakRewardBoosters;
        public int StreakRewardAmount => streakRewardAmount;
        public int PiggyBankCoinsPerLevel => piggyBankCoinsPerLevel;
        public int PiggyBankCapacity => piggyBankCapacity;
        public IReadOnlyList<LevelChestExtra> LevelChestExtras => levelChestExtras;

        public LevelChestReward GetLevelChest(int level)
        {
            foreach (LevelChestExtra extra in levelChestExtras)
            {
                if (extra.level == level)
                    return new LevelChestReward(
                        levelChestCoins, extra.boosterType, extra.boosterAmount, extra.unlimitedLivesMinutes);
            }

            return new LevelChestReward(levelChestCoins, default, 0, 0);
        }
    }
}
