using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    public interface IUnlockBurstVfx
    {
        /// <summary>Metal sparks bursting from an opened Lock's icon centre.</summary>
        void EmitLockSparks(Vector2 center);

        /// <summary>Loose strands along a cut rope, tinted from its colour.</summary>
        void EmitRopeFibers(Vector2 left, Vector2 right, Color ropeColor);

        /// <summary>
        /// Glowing trail behind a flying Key or Scissor. Emits evenly spaced
        /// points between two flight positions and returns the last one, from
        /// which the next step continues.
        /// </summary>
        Vector2 EmitFlightTrail(Vector2 from, Vector2 to, Color color, int sortingOrder);
    }

    /// <summary>
    /// Bootstrap-owned Lock and Rope opening particles, flight trails included. One prewarmed
    /// world-space system per effect is shared by every piece, so bursts
    /// outlive the piece's own icon and nothing is spawned per opening.
    /// </summary>
    public sealed class UnlockBurstParticleVfx : IUnlockBurstVfx
    {
        private readonly UnlockBurstConfig config;
        private readonly ParticleSystem sparkEffect;
        private readonly ParticleSystem fiberEffect;
        private readonly ParticleSystem trailEffect;
        private readonly ParticleSystemRenderer trailRenderer;

        public UnlockBurstParticleVfx(UnlockBurstConfig config, Transform parent)
        {
            this.config = config;
            if (config == null || config.ParticleTemplate == null)
            {
                Debug.LogWarning("[UnlockBurst] UnlockBurstConfig or its particle template is missing; Locks and Ropes open without particles.");
                return;
            }

            sparkEffect = CreateEffect("Lock Spark Burst", parent, config.SparkGravityModifier, config.SparkDrag);
            ParticleSystemRenderer sparkRenderer = sparkEffect.GetComponent<ParticleSystemRenderer>();
            sparkRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            sparkRenderer.lengthScale = config.SparkStretch;
            sparkRenderer.velocityScale = 0f;
            sparkRenderer.cameraVelocityScale = 0f;

            fiberEffect = CreateEffect("Rope Fiber Burst", parent, config.FiberGravityModifier, config.FiberDrag);
            ParticleSystem.MainModule fiberMain = fiberEffect.main;
            fiberMain.startSize3D = true;

            trailEffect = PrewarmedParticleEffect.Create(
                config.ParticleTemplate, parent, "Unlock Flight Trail", config.TrailMaterial, config.SortingOrder, config.Capacity);
            PrewarmedParticleEffect.SetShrinkOverLifetime(trailEffect, 0f);
            PrewarmedParticleEffect.SetAlphaOverLifetime(
                trailEffect, new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f));
            trailRenderer = trailEffect.GetComponent<ParticleSystemRenderer>();
        }

        public void EmitLockSparks(Vector2 center)
        {
            if (sparkEffect == null)
                return;

            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams { position = center };
            for (int index = 0; index < config.SparkCount; index++)
            {
                // Even spread with jitter, so a small burst never clumps on one side.
                float angle = (index + Random.value) / config.SparkCount * Mathf.PI * 2f;
                emit.velocity = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * RandomIn(config.SparkSpeed);
                emit.startSize = RandomIn(config.SparkSize);
                emit.startLifetime = RandomIn(config.SparkLifetime);
                emit.startColor = Color.Lerp(config.SparkColorA, config.SparkColorB, Random.value);
                sparkEffect.Emit(emit, 1);
            }
        }

        public void EmitRopeFibers(Vector2 left, Vector2 right, Color ropeColor)
        {
            if (fiberEffect == null)
                return;

            ropeColor.a = 1f;
            int count = Mathf.CeilToInt(Vector2.Distance(left, right) * config.FibersPerUnit);
            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams();
            for (int index = 0; index < count; index++)
            {
                emit.position = Vector2.Lerp(left, right, (index + Random.value) / count);
                emit.velocity = Random.insideUnitCircle.normalized * RandomIn(config.FiberSpeed);
                emit.startSize3D = new Vector3(config.FiberThickness, RandomIn(config.FiberLength), 1f);
                emit.startLifetime = RandomIn(config.FiberLifetime);
                emit.rotation = Random.Range(0f, 360f);
                emit.angularVelocity = Random.Range(-config.FiberSpin, config.FiberSpin);
                emit.startColor = Color.Lerp(ropeColor, Color.white, Random.value * config.FiberLightenMax);
                fiberEffect.Emit(emit, 1);
            }
        }

        public Vector2 EmitFlightTrail(Vector2 from, Vector2 to, Color color, int sortingOrder)
        {
            if (trailEffect == null)
                return to;

            float distance = Vector2.Distance(from, to);
            int count = Mathf.FloorToInt(distance / config.TrailSpacing);
            if (count <= 0)
                return from;

            trailRenderer.sortingOrder = sortingOrder;
            color = Color.Lerp(color, Color.white, config.TrailLighten);
            color.a = config.TrailAlpha;
            Vector2 step = (to - from) / distance * config.TrailSpacing;
            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams
            {
                startColor = color,
                startSize = config.TrailSize,
                startLifetime = config.TrailLifetime,
                velocity = Vector3.zero
            };
            for (int index = 0; index < count; index++)
            {
                from += step;
                emit.position = from;
                trailEffect.Emit(emit, 1);
            }

            return from;
        }

        private static float RandomIn(Vector2 range)
        {
            return Random.Range(range.x, range.y);
        }

        private ParticleSystem CreateEffect(string effectName, Transform parent, float gravityModifier, float drag)
        {
            ParticleSystem effect = PrewarmedParticleEffect.Create(
                config.ParticleTemplate, parent, effectName, config.Material, config.SortingOrder, config.Capacity);
            ParticleSystem.MainModule main = effect.main;
            main.gravityModifier = gravityModifier;

            ParticleSystem.LimitVelocityOverLifetimeModule limitVelocity = effect.limitVelocityOverLifetime;
            limitVelocity.enabled = true;
            limitVelocity.separateAxes = false;
            limitVelocity.dampen = 0f;
            limitVelocity.drag = drag;
            limitVelocity.multiplyDragByParticleSize = false;
            limitVelocity.multiplyDragByParticleVelocity = false;

            PrewarmedParticleEffect.SetShrinkOverLifetime(effect, .3f);
            PrewarmedParticleEffect.SetAlphaOverLifetime(
                effect,
                new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, .55f), new GradientAlphaKey(0f, 1f));
            return effect;
        }
    }
}
