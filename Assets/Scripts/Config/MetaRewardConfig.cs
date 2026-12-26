using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle.Config
{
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
        [Min(1)] [SerializeField] private int levelChestInterval = 50;

        public int LevelChestInterval => Mathf.Max(1, levelChestInterval);
        public int StreakLength => Mathf.Max(1, streakLength);
        public IReadOnlyList<BoosterRewardType> StreakRewardBoosters => streakRewardBoosters;
        public int StreakRewardAmount => streakRewardAmount;
        public int PiggyBankCoinsPerLevel => piggyBankCoinsPerLevel;
        public int PiggyBankCapacity => piggyBankCapacity;
    }
}
