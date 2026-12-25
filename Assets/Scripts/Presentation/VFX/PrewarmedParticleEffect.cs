using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    /// <summary>
    /// Prewarm helper for config-driven effects: copies a childless
    /// ParticleSystem template and switches off everything it authored, so the
    /// owning effect only configures what it needs.
    /// </summary>
    internal static class PrewarmedParticleEffect
    {
        private const float WarmUpParticleSize = .001f;
        // Outlives the long first frame after a scene load, so it is really drawn.
        private const float WarmUpParticleLifetime = 1f;

        public static ParticleSystem Create(
            ParticleSystem template,
            Transform parent,
            string effectName,
            Material material,
            int sortingOrder,
            int capacity)
        {
            ParticleSystem effect = Object.Instantiate(template, parent);
            effect.name = effectName;
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            ParticleSystem.MainModule main = effect.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = capacity;
            main.gravityModifier = 0f;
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
            limitVelocity.enabled = false;
            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = effect.sizeOverLifetime;
            sizeOverLifetime.enabled = false;
            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = effect.colorOverLifetime;
            colorOverLifetime.enabled = false;

            ParticleSystemRenderer renderer = effect.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            if (material != null)
                renderer.sharedMaterial = material;
            renderer.sortingOrder = sortingOrder;
            return effect;
        }

        /// <summary>
        /// Draws one invisible particle. The GPU builds a material's render pipeline
        /// the first time it is drawn, which stalls that frame; calling this while the
        /// loading screen covers the level moves the stall there. The effect must be
        /// inside the camera view, or nothing is drawn.
        /// </summary>
        public static void WarmUpRendering(ParticleSystem effect) =>
            WarmUpRendering(effect, effect.transform.position);

        /// <summary>For an effect whose own transform is outside the camera view.</summary>
        public static void WarmUpRendering(ParticleSystem effect, Vector3 visiblePoint)
        {
            bool isWorldSpace = effect.main.simulationSpace == ParticleSystemSimulationSpace.World;
            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams
            {
                position = isWorldSpace ? visiblePoint : effect.transform.InverseTransformPoint(visiblePoint),
                velocity = Vector3.zero,
                startSize = WarmUpParticleSize,
                startLifetime = WarmUpParticleLifetime,
                startColor = Color.clear,
            };
            effect.Emit(emit, 1);
        }

        /// <summary>White fade over the particle's life through the given alpha keys.</summary>
        public static void SetAlphaOverLifetime(ParticleSystem effect, params GradientAlphaKey[] alphaKeys)
        {
            Gradient fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                alphaKeys);
            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = effect.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = fade;
        }

        /// <summary>Scales a particle from its start size to <paramref name="endScale"/> times that.</summary>
        public static void SetScaleOverLifetime(ParticleSystem effect, float endScale)
        {
            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = effect.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.separateAxes = false;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, endScale));
        }
    }
}
