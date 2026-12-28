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
        /// <summary>Version 1 counted along another list of structures, so its progress is not taken over.</summary>
        public const string StateKey = "GravityPuzzle.Build.State.v2";

        public PlayerBuildState Load() => PlayerPrefsRecord.Load<PlayerBuildState>(StateKey);
        public void Save(PlayerBuildState state) => PlayerPrefsRecord.Save(StateKey, state);
    }
}
