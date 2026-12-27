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

        public PlayerMetaState Load()
        {
            string json = PlayerPrefs.GetString(StateKey, string.Empty);
            if (string.IsNullOrEmpty(json))
                return default;

            try
            {
                return JsonUtility.FromJson<PlayerMetaState>(json);
            }
            catch (ArgumentException exception)
            {
                Debug.LogWarning($"[PlayerMeta] Saved progress could not be read and starts over: {exception.Message}");
                return default;
            }
        }

        public void Save(PlayerMetaState state)
        {
            PlayerPrefs.SetString(StateKey, JsonUtility.ToJson(state));
            PlayerPrefs.Save();
        }
    }
}
