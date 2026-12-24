using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    /// <summary>
    /// Smoke behind the flying Rocket, spaced by distance so it looks the same
    /// at any frame rate. Prewarmed once by the Rocket booster.
    /// </summary>
    public sealed class RocketSmokeVfx
    {
        private readonly BoosterVfxConfig config;
        private readonly ParticleSystem effect;
        private Vector2 lastPuffPosition;

        public RocketSmokeVfx(BoosterVfxConfig config, Transform parent)
        {
            this.config = config;
            if (config == null || config.ParticleTemplate == null)
            {
                Debug.LogWarning("[RocketSmoke] BoosterVfxConfig or its particle template is missing; the Rocket flies without smoke.");
                return;
            }

            effect = PrewarmedParticleEffect.Create(
                config.ParticleTemplate, parent, "Rocket Smoke",
                config.SmokeMaterial, config.SmokeSortingOrder, config.SmokeCapacity);
            PrewarmedParticleEffect.SetScaleOverLifetime(effect, config.SmokeEndScale);
            PrewarmedParticleEffect.SetAlphaOverLifetime(
                effect, new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.6f, .4f), new GradientAlphaKey(0f, 1f));
        }

        /// <summary>Starts a flight at the Rocket's tail; nothing is drawn yet.</summary>
        public void Begin(Vector2 tail) => lastPuffPosition = tail;

        public void Follow(Vector2 tail)
        {
            if (effect == null)
                return;

            float distance = Vector2.Distance(lastPuffPosition, tail);
            int count = Mathf.FloorToInt(distance / config.SmokeSpacing);
            if (count <= 0)
                return;

            Vector2 step = (tail - lastPuffPosition) / distance * config.SmokeSpacing;
            for (int index = 0; index < count; index++)
            {
                lastPuffPosition += step;
                EmitPuff(lastPuffPosition, 1f);
            }
        }

        /// <summary>A cloud pushed out sideways as the Rocket takes off.</summary>
        public void Launch(Vector2 tail)
        {
            lastPuffPosition = tail;
            if (effect == null)
                return;

            for (int index = 0; index < config.SmokeLaunchBurst; index++)
                EmitPuff(tail, 4f);
        }

        private void EmitPuff(Vector2 position, float sidewaysScale)
        {
            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = new Vector3(
                    Random.Range(-1f, 1f) * config.SmokeDrift * sidewaysScale,
                    -Random.value * config.SmokeDrift,
                    0f),
                startSize = Random.Range(config.SmokeSize.x, config.SmokeSize.y),
                startLifetime = Random.Range(config.SmokeLifetime.x, config.SmokeLifetime.y),
                rotation = Random.Range(0f, 360f),
                startColor = config.SmokeColor
            };
            effect.Emit(emit, 1);
        }
    }
}
