using System.Collections.Generic;
using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    /// <summary>
    /// Throws tumbling ice shards out of every cell of a block whose ice just
    /// broke. One prewarmed world-space particle system serves all ice blocks,
    /// so blocks breaking in the same frame share its shard budget.
    /// Presentation-only.
    /// </summary>
    public sealed class IceShatterPresentation
    {
        private const float MinimumSpawnRadius = .25f;
        private const float MaximumSpawnRadius = .8f;

        private readonly IceShatterConfig config;
        private readonly ParticleSystem shardEffect;
        private readonly ParticleSystemRenderer shardRenderer;

        /// <param name="particleTemplate">
        /// Any ParticleSystem. One instance is prewarmed and fully reconfigured
        /// from <paramref name="config"/>.
        /// </param>
        public IceShatterPresentation(IceShatterConfig config, ParticleSystem particleTemplate, Transform parent)
        {
            this.config = config;
            if (config == null || config.ShardMaterial == null || particleTemplate == null)
            {
                Debug.LogWarning("[IceShatter] IceShatterConfig, its shard material or the ice break particle template is missing; ice breaks without shards.");
                return;
            }

            shardEffect = Object.Instantiate(particleTemplate, parent);
            shardEffect.name = "Ice Shatter Shards";
            shardEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            shardRenderer = shardEffect.GetComponent<ParticleSystemRenderer>();
            ConfigureEffect();
            shardEffect.gameObject.SetActive(true);
        }

        public void Play(Vector3 blockCenter, IReadOnlyList<Bounds> cells, int sortingLayerId)
        {
            if (shardEffect == null || cells == null)
                return;

            if (shardRenderer != null)
                shardRenderer.sortingLayerID = sortingLayerId;
            if (!shardEffect.isPlaying)
                shardEffect.Play(false);

            for (int index = 0; index < cells.Count; index++)
                EmitCell(blockCenter, cells[index]);
        }

        private void EmitCell(Vector3 blockCenter, Bounds cell)
        {
            int count = config.ShardsPerCell;
            float cellSize = Mathf.Min(cell.size.x, cell.size.y);
            ParticleSystem.EmitParams emitParams = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int index = 0; index < count; index++)
            {
                // One shard per angular slice keeps the whole cell covered at
                // the break frame, so the ice reads as splitting in place.
                float angle = (index + Random.value) / count * Mathf.PI * 2f;
                float radius = Random.Range(MinimumSpawnRadius, MaximumSpawnRadius);
                Vector3 position = cell.center + new Vector3(
                    Mathf.Cos(angle) * radius * cell.extents.x,
                    Mathf.Sin(angle) * radius * cell.extents.y,
                    0f);
                position.z = blockCenter.z;

                Vector2 velocity = ((Vector2)(position - blockCenter)).normalized * RandomInRange(config.OutwardSpeed);
                velocity.y += RandomInRange(config.UpwardSpeed);

                emitParams.position = position;
                emitParams.velocity = velocity;
                emitParams.startSize = cellSize * RandomInRange(config.ShardSizeInCells);
                emitParams.startLifetime = RandomInRange(config.Lifetime);
                emitParams.rotation3D = new Vector3(0f, 0f, Random.Range(0f, 360f));
                emitParams.startColor = Color.white;
                shardEffect.Emit(emitParams, 1);
            }
        }

        private void ConfigureEffect()
        {
            ParticleSystem.MainModule main = shardEffect.main;
            main.loop = false;
            main.playOnAwake = false;
            main.stopAction = ParticleSystemStopAction.None;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = config.MaxShards;
            main.startSpeed = 0f;
            main.startSize3D = false;
            main.startRotation3D = true;
            main.gravityModifier = config.GravityModifier;

            DisableTemplateModules();

            float tumble = config.MaxTumbleSpeed * Mathf.Deg2Rad;
            ParticleSystem.RotationOverLifetimeModule rotation = shardEffect.rotationOverLifetime;
            rotation.enabled = true;
            rotation.separateAxes = true;
            rotation.x = new ParticleSystem.MinMaxCurve(-tumble, tumble);
            rotation.y = new ParticleSystem.MinMaxCurve(-tumble, tumble);
            rotation.z = new ParticleSystem.MinMaxCurve(-tumble, tumble);

            ParticleSystem.SizeOverLifetimeModule size = shardEffect.sizeOverLifetime;
            size.enabled = true;
            size.separateAxes = false;
            size.size = new ParticleSystem.MinMaxCurve(
                1f,
                AnimationCurve.EaseInOut(0f, 1f, 1f, config.EndSizeMultiplier));

            ParticleSystem.ColorOverLifetimeModule color = shardEffect.colorOverLifetime;
            color.enabled = true;
            color.color = CreateFade(config.OpaqueLifeFraction);

            // A random constant frame: each shard keeps one tile for its life.
            Vector2Int tiles = config.ShardSheetTiles;
            ParticleSystem.TextureSheetAnimationModule sheet = shardEffect.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = tiles.x;
            sheet.numTilesY = tiles.y;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            sheet.cycleCount = 1;
            sheet.startFrame = 0f;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, .9999f);

            if (shardRenderer == null)
                return;

            shardRenderer.enabled = true;
            shardRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            shardRenderer.alignment = ParticleSystemRenderSpace.View;
            shardRenderer.sharedMaterial = config.ShardMaterial;
            shardRenderer.sortingOrder = config.SortingOrder;
        }

        private void DisableTemplateModules()
        {
            ParticleSystem.EmissionModule emission = shardEffect.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = shardEffect.shape;
            shape.enabled = false;
            ParticleSystem.VelocityOverLifetimeModule velocity = shardEffect.velocityOverLifetime;
            velocity.enabled = false;
            ParticleSystem.LimitVelocityOverLifetimeModule limitVelocity = shardEffect.limitVelocityOverLifetime;
            limitVelocity.enabled = false;
            ParticleSystem.ForceOverLifetimeModule force = shardEffect.forceOverLifetime;
            force.enabled = false;
            ParticleSystem.NoiseModule noise = shardEffect.noise;
            noise.enabled = false;
            ParticleSystem.CollisionModule collision = shardEffect.collision;
            collision.enabled = false;
            ParticleSystem.SubEmittersModule subEmitters = shardEffect.subEmitters;
            subEmitters.enabled = false;
            ParticleSystem.TrailModule trails = shardEffect.trails;
            trails.enabled = false;
        }

        private static ParticleSystem.MinMaxGradient CreateFade(float opaqueLifeFraction)
        {
            Gradient fade = new Gradient();
            fade.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(1f, opaqueLifeFraction),
                    new GradientAlphaKey(0f, 1f)
                });
            return new ParticleSystem.MinMaxGradient(fade);
        }

        private static float RandomInRange(Vector2 range) => Random.Range(range.x, range.y);
    }
}
