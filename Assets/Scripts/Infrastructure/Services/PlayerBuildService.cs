using System;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;

namespace GravityPuzzle.Infrastructure.Services
{
    public interface IPlayerBuildService
    {
        /// <summary>The structure being built; the last one once every structure stands.</summary>
        BuildPlan Current { get; }
        int PlacedBlocks { get; }
        bool IsEverythingBuilt { get; }
        /// <summary>Finished structures. They are built in the order of the catalog.</summary>
        int FinishedStructures { get; }
        /// <summary>Collected blocks that are not built in yet.</summary>
        int BlockBalance { get; }
        bool CanBuild { get; }

        /// <summary>
        /// Builds in up to this many blocks and returns how many it were. The last block of a
        /// structure pays its coins, saves, and makes the next structure the current one.
        /// Other blocks count at once but wait for <see cref="Save"/>.
        /// </summary>
        int Place(int count, out bool isStructureFinished);

        void Save();
    }

    /// <summary>The sole owner of the build progress. Coins stay with GravityLevelRuntime.</summary>
    public sealed class PlayerBuildService : IPlayerBuildService
    {
        private readonly BuildStructureCatalog catalog;
        private readonly IPlayerMetaService meta;
        private readonly IPlayerBuildPersistence persistence;
        private readonly Action<int> awardCoins;
        private PlayerBuildState state;
        private bool isDirty;

        public PlayerBuildService(
            BuildStructureCatalog catalog,
            IPlayerMetaService meta,
            IPlayerBuildPersistence persistence,
            Action<int> awardCoins)
        {
            this.catalog = catalog != null ? catalog : throw new ArgumentNullException(nameof(catalog));
            if (catalog.Count == 0)
                throw new ArgumentException("The catalog has no structure to build.", nameof(catalog));
            this.meta = meta ?? throw new ArgumentNullException(nameof(meta));
            this.persistence = persistence ?? throw new ArgumentNullException(nameof(persistence));
            this.awardCoins = awardCoins ?? throw new ArgumentNullException(nameof(awardCoins));
            state = persistence.Load();
            LoadCurrentPlan();
            // A structure that got smaller since then still needs its last block.
            if (!IsEverythingBuilt)
                state.placedBlocks = Math.Min(state.placedBlocks, Current.Blocks.Count - 1);
        }

        public BuildPlan Current { get; private set; }
        public int PlacedBlocks => IsEverythingBuilt ? Current.Blocks.Count : state.placedBlocks;
        public bool IsEverythingBuilt => state.structureIndex >= catalog.Count;
        public int FinishedStructures => Math.Min(state.structureIndex, catalog.Count);
        public int BlockBalance => Math.Max(0, meta.CollectedBlocks - state.spentBlocks);
        public bool CanBuild => !IsEverythingBuilt && BlockBalance > 0;

        public int Place(int count, out bool isStructureFinished)
        {
            isStructureFinished = false;
            if (IsEverythingBuilt)
                return 0;

            int missing = Current.Blocks.Count - state.placedBlocks;
            int placed = Math.Max(0, Math.Min(count, Math.Min(missing, BlockBalance)));
            if (placed == 0)
                return 0;

            state.placedBlocks += placed;
            state.spentBlocks += placed;
            isDirty = true;
            isStructureFinished = placed == missing;
            if (isStructureFinished)
                FinishStructure();
            return placed;
        }

        public void Save()
        {
            if (!isDirty)
                return;

            isDirty = false;
            persistence.Save(state);
        }

        private void FinishStructure()
        {
            int coinReward = Current.CoinReward;
            state.structureIndex++;
            state.placedBlocks = 0;
            Save();
            if (coinReward > 0)
                awardCoins(coinReward);
            LoadCurrentPlan();
        }

        private void LoadCurrentPlan()
        {
            Current = catalog.CreatePlan(Math.Min(state.structureIndex, catalog.Count - 1));
        }
    }
}
