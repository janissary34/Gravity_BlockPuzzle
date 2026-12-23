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
    }

    /// <summary>
    /// Bootstrap-owned Lock and Rope opening particles. One prewarmed
    /// world-space system per effect is shared by every piece, so bursts
    /// outlive the piece's own icon and nothing is spawned per opening.
    /// </summary>
    public sealed class UnlockBurstParticleVfx : IUnlockBurstVfx
    {
        private readonly UnlockBurstConfig config;
        private readonly ParticleSystem sparkEffect;
        private readonly ParticleSystem fiberEffect;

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
            fiberEffect.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Billboard;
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

        private static float RandomIn(Vector2 range)
        {
            return Random.Range(range.x, range.y);
        }

        private ParticleSystem CreateEffect(string effectName, Transform parent, float gravityModifier, float drag)
        {
            ParticleSystem effect = Object.Instantiate(config.ParticleTemplate, parent);
            effect.name = effectName;
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            ParticleSystem.MainModule main = effect.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = config.Capacity;
            main.gravityModifier = gravityModifier;
            main.startSpeed = 0f;

            ParticleSystem.EmissionModule emission = effect.emission;
            emission.enabled = false;
            // A disabled shape gives the empty system non-finite render bounds.
            ParticleSystem.ShapeModule shape = effect.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = .01f;
            ParticleSystem.CollisionModule collision = effect.collision;
            collision.enabled = false;

            ParticleSystem.LimitVelocityOverLifetimeModule limitVelocity = effect.limitVelocityOverLifetime;
            limitVelocity.enabled = true;
            limitVelocity.separateAxes = false;
            limitVelocity.dampen = 0f;
            limitVelocity.drag = drag;
            limitVelocity.multiplyDragByParticleSize = false;
            limitVelocity.multiplyDragByParticleVelocity = false;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = effect.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.separateAxes = false;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, .3f));

            Gradient fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, .55f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = effect.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = fade;

            ParticleSystemRenderer renderer = effect.GetComponent<ParticleSystemRenderer>();
            if (config.Material != null)
                renderer.sharedMaterial = config.Material;
            renderer.sortingOrder = config.SortingOrder;
            return effect;
        }
    }
}
