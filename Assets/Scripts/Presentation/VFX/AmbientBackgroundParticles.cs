using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    /// <summary>
    /// Bootstrap-owned looping background motes. Prewarmed once, then left to
    /// the particle system; no script runs per frame.
    /// </summary>
    public sealed class AmbientBackgroundParticles
    {
        private readonly AmbientParticleConfig config;
        private readonly ParticleSystem effect;

        public AmbientBackgroundParticles(AmbientParticleConfig config, Transform parent)
        {
            this.config = config;
            if (config == null || config.ParticleTemplate == null)
            {
                Debug.LogWarning("[AmbientParticles] AmbientParticleConfig or its particle template is missing; the background stays still.");
                return;
            }

            effect = PrewarmedParticleEffect.Create(
                config.ParticleTemplate, parent, "Ambient Background Particles",
                config.Material, config.SortingOrder, config.Count);
            Configure();
        }

        /// <summary>Fills the camera's view. Call after the level has framed the camera.</summary>
        public void Play(Camera camera)
        {
            if (effect == null || camera == null)
                return;

            Vector3 center = camera.transform.position;
            effect.transform.position = new Vector3(center.x, center.y, 0f);
            float height = camera.orthographicSize * 2f;
            ParticleSystem.ShapeModule shape = effect.shape;
            shape.scale = new Vector3(height * camera.aspect, height, .01f);
            effect.Play();
        }

        private void Configure()
        {
            ParticleSystem.MainModule main = effect.main;
            main.loop = true;
            // Starts already spread out instead of filling up from empty.
            main.prewarm = true;
            main.startDelay = 0f;
            // Prewarm simulates one duration, so it must cover the longest life.
            main.duration = Mathf.Max(1f, config.Lifetime.y);
            main.startLifetime = Range(config.Lifetime);
            main.startSize = Range(config.Size);
            main.startColor = config.Color;

            ParticleSystem.ShapeModule shape = effect.shape;
            shape.shapeType = ParticleSystemShapeType.Box;

            ParticleSystem.EmissionModule emission = effect.emission;
            emission.enabled = true;
            emission.rateOverDistance = 0f;
            emission.burstCount = 0;
            float averageLifetime = Mathf.Max(.1f, (config.Lifetime.x + config.Lifetime.y) * .5f);
            emission.rateOverTime = config.Count / averageLifetime;

            // Unity requires every axis to use the same curve mode.
            ParticleSystem.VelocityOverLifetimeModule velocity = effect.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-config.SideSpeed, config.SideSpeed);
            velocity.y = Range(config.RiseSpeed);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            PrewarmedParticleEffect.SetAlphaOverLifetime(
                effect,
                new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .3f),
                new GradientAlphaKey(1f, .7f), new GradientAlphaKey(0f, 1f));
        }

        private static ParticleSystem.MinMaxCurve Range(Vector2 range)
        {
            return new ParticleSystem.MinMaxCurve(range.x, range.y);
        }
    }
}
