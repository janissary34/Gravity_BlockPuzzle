using System.Collections.Generic;
using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    /// <summary>
    /// Block-coloured shards thrown from the cell a Hammer breaks or from every
    /// cell of the piece a Rocket shatters. Prewarmed once by its booster.
    /// </summary>
    public sealed class BlockShardVfx
    {
        private readonly BoosterVfxConfig config;
        private readonly ParticleSystem effect;

        public static BlockShardVfx ForHammer(BoosterVfxConfig config, Transform parent)
        {
            // Room for a second hit while the first shards are still falling.
            return config == null
                ? new BlockShardVfx(null, parent, "Hammer Shards", 0, 0)
                : new BlockShardVfx(config, parent, "Hammer Shards", config.ShardSortingOrder, config.ShardCount * 2);
        }

        public static BlockShardVfx ForRocket(BoosterVfxConfig config, Transform parent)
        {
            return config == null
                ? new BlockShardVfx(null, parent, "Rocket Shards", 0, 0)
                : new BlockShardVfx(config, parent, "Rocket Shards", config.RocketShardSortingOrder, config.RocketShardCapacity);
        }

        private BlockShardVfx(BoosterVfxConfig config, Transform parent, string effectName, int sortingOrder, int capacity)
        {
            this.config = config;
            if (config == null || config.ParticleTemplate == null)
            {
                Debug.LogWarning($"[BlockShards] BoosterVfxConfig or its particle template is missing; '{effectName}' will not play.");
                return;
            }

            effect = PrewarmedParticleEffect.Create(
                config.ParticleTemplate, parent, effectName,
                config.ShardMaterial, sortingOrder, Mathf.Max(1, capacity));
            ParticleSystem.MainModule main = effect.main;
            main.gravityModifier = config.ShardGravity;
            PrewarmedParticleEffect.SetScaleOverLifetime(effect, .4f);
            PrewarmedParticleEffect.SetAlphaOverLifetime(
                effect, new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, .7f), new GradientAlphaKey(0f, 1f));
            PrewarmedParticleEffect.WarmUpRendering(effect);
        }

        /// <summary>Breaks one cell.</summary>
        public void Emit(Vector2 cellCenter, Vector2 cellSize, Color blockColor)
        {
            if (effect != null)
                EmitCell(cellCenter, cellSize, blockColor, config.ShardCount, Vector2.zero);
        }

        /// <summary>Breaks every cell of a piece, pushing the shards away from the point that was hit.</summary>
        public void EmitPiece(IReadOnlyList<PuzzlePiece.TargetableCell> cells, Color blockColor, Vector2 hitPosition)
        {
            if (effect == null || cells.Count == 0)
                return;

            int shardsPerCell = Mathf.Min(
                config.RocketShardsPerCell,
                Mathf.Max(1, config.RocketShardCapacity / cells.Count));
            for (int index = 0; index < cells.Count; index++)
            {
                Vector2 push = (cells[index].Center - hitPosition).normalized * config.RocketShardPush;
                EmitCell(cells[index].Center, cells[index].Size, blockColor, shardsPerCell, push);
            }
        }

        private void EmitCell(Vector2 cellCenter, Vector2 cellSize, Color blockColor, int count, Vector2 push)
        {
            float extent = Mathf.Min(cellSize.x, cellSize.y) * .5f;
            if (extent <= 0f)
                return;

            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams();
            for (int index = 0; index < count; index++)
            {
                // One shard per angular slice spreads the break evenly.
                float angle = (index + Random.value) / count * Mathf.PI * 2f;
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Color color = Color.Lerp(blockColor, Color.white, Random.value * config.ShardLightenMax);
                color.a = 1f;
                emit.position = cellCenter + direction * (extent * Random.Range(.2f, .8f));
                emit.velocity = direction * Random.Range(config.ShardSpeed.x, config.ShardSpeed.y) +
                                Vector2.up * config.ShardUpwardKick + push;
                emit.startSize = extent * 2f * Random.Range(config.ShardSizeInCells.x, config.ShardSizeInCells.y);
                emit.startLifetime = Random.Range(config.ShardLifetime.x, config.ShardLifetime.y);
                emit.rotation = Random.Range(0f, 360f);
                emit.startColor = color;
                effect.Emit(emit, 1);
            }
        }
    }
}
