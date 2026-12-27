using System;
using UnityEngine;

namespace GravityPuzzle.Infrastructure.Services
{
    /// <summary>How far the player has built. The collected block total stays with the meta service.</summary>
    [Serializable]
    public struct PlayerBuildState
    {
        [Tooltip("Place of the current structure in the catalog; equal to its length once everything is built.")]
        public int structureIndex;
        public int placedBlocks;
        [Tooltip("Blocks built into every structure so far.")]
        public int spentBlocks;
    }

    public interface IPlayerBuildPersistence
    {
        PlayerBuildState Load();
        void Save(PlayerBuildState state);
    }

    public sealed class PlayerPrefsBuildPersistence : IPlayerBuildPersistence
    {
        public const string StateKey = "GravityPuzzle.Build.State.v1";

        public PlayerBuildState Load()
        {
            string json = PlayerPrefs.GetString(StateKey, string.Empty);
            if (string.IsNullOrEmpty(json))
                return default;

            try
            {
                return JsonUtility.FromJson<PlayerBuildState>(json);
            }
            catch (ArgumentException exception)
            {
                Debug.LogWarning($"[PlayerBuild] Saved progress could not be read and starts over: {exception.Message}");
                return default;
            }
        }

        public void Save(PlayerBuildState state)
        {
            PlayerPrefs.SetString(StateKey, JsonUtility.ToJson(state));
            PlayerPrefs.Save();
        }
    }
}
