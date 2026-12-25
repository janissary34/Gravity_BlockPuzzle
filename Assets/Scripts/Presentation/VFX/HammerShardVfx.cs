using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    /// <summary>Block-coloured shards thrown from the cell a Hammer breaks. Prewarmed once by the Hammer booster.</summary>
    public sealed class HammerShardVfx
    {
        private readonly BoosterVfxConfig config;
        private readonly ParticleSystem effect;

        public HammerShardVfx(BoosterVfxConfig config, Transform parent)
        {
            this.config = config;
            if (config == null || config.ParticleTemplate == null)
            {
                Debug.LogWarning("[HammerShards] BoosterVfxConfig or its particle template is missing; the Hammer breaks cells without shards.");
                return;
            }

            // Room for a second hit while the first shards are still falling.
            effect = PrewarmedParticleEffect.Create(
                config.ParticleTemplate, parent, "Hammer Shards",
                config.ShardMaterial, config.ShardSortingOrder, Mathf.Max(1, config.ShardCount * 2));
            ParticleSystem.MainModule main = effect.main;
            main.gravityModifier = config.ShardGravity;
            PrewarmedParticleEffect.SetScaleOverLifetime(effect, .4f);
            PrewarmedParticleEffect.SetAlphaOverLifetime(
                effect, new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, .7f), new GradientAlphaKey(0f, 1f));
            PrewarmedParticleEffect.WarmUpRendering(effect);
        }

        public void Emit(Vector2 cellCenter, Vector2 cellSize, Color blockColor)
        {
            float extent = Mathf.Min(cellSize.x, cellSize.y) * .5f;
            if (effect == null || extent <= 0f)
                return;

            int count = config.ShardCount;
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
                                Vector2.up * config.ShardUpwardKick;
                emit.startSize = extent * 2f * Random.Range(config.ShardSizeInCells.x, config.ShardSizeInCells.y);
                emit.startLifetime = Random.Range(config.ShardLifetime.x, config.ShardLifetime.y);
                emit.rotation = Random.Range(0f, 360f);
                emit.startColor = color;
                effect.Emit(emit, 1);
            }
        }
    }
}
