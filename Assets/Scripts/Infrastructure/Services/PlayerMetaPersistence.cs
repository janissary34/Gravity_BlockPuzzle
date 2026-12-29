using System;
using UnityEngine;

namespace GravityPuzzle.Infrastructure.Services
{
    /// <summary>The player's saved progress in rewards that build up across levels.</summary>
    [Serializable]
    public struct PlayerMetaState
    {
        public int winStreak;
        public int piggyBankCoins;
        public int collectedBlocks;
        [Tooltip("Level that was given up at least once since it was last beaten; zero when none.")]
        public int retriedLevelNumber;
        [Tooltip("The last won level's rewards until the Home screen has shown them.")]
        public SavedRewardReceipt unshownReceipt;
        [Tooltip("Levels whose chest was opened. Null until the first one.")]
        public int[] openedChestLevels;
    }

    /// <summary>
    /// Persistence boundary for <see cref="PlayerMetaState"/>, so tests never touch
    /// the live PlayerPrefs.
    /// </summary>
    public interface IPlayerMetaPersistence
    {
        PlayerMetaState Load();
        void Save(PlayerMetaState state);
    }

    public sealed class PlayerPrefsMetaPersistence : IPlayerMetaPersistence
    {
        public const string StateKey = "GravityPuzzle.Meta.State.v1";

        public PlayerMetaState Load() => PlayerPrefsRecord.Load<PlayerMetaState>(StateKey);
        public void Save(PlayerMetaState state) => PlayerPrefsRecord.Save(StateKey, state);
    }
}
