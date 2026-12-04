using System;
using DG.Tweening;
using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    public interface IBombExplosionPresentation
    {
        /// <summary>
        /// Plays the expired-bomb explosion. <paramref name="hideBomb"/> runs at
        /// the burst moment. Returns the seconds the fail result should wait.
        /// </summary>
        float Play(Transform bombRoot, Vector3 burstCenter, Color bombColor, Action hideBomb);
    }

    /// <summary>
    /// Bootstrap-owned expired-bomb explosion: a short swell, then a debris
    /// burst, a flash and a camera shake. Presentation-only; the board has
    /// already failed when it plays. A level fails at most once, so one
    /// prewarmed debris/flash pair is enough.
    /// </summary>
    public sealed class BombExplosionPresentation : IBombExplosionPresentation
    {
        private readonly BombExplosionConfig config;
        private readonly Camera gameplayCamera;
        private readonly ParticleSystem debrisEffect;
        private readonly ParticleSystem flashEffect;

        private Vector3 pendingBurstCenter;
        private Color pendingBombColor;
        private Action pendingHideBomb;
        private bool isPlaying;

        /// <param name="particleTemplate">
        /// Any ParticleSystem, scene object or prefab. Two instances are prewarmed
        /// (debris + flash) and fully reconfigured from <paramref name="config"/>;
        /// a scene template is disabled so it never plays on its own.
        /// </param>
        public BombExplosionPresentation(
            BombExplosionConfig config,
            ParticleSystem particleTemplate,
            Camera gameplayCamera,
            Transform parent)
        {
            this.config = config;
            this.gameplayCamera = gameplayCamera;
            if (config == null || particleTemplate == null)
            {
                Debug.LogWarning("[BombExplosion] BombExplosionConfig or the bomb explosion particle template is missing; only the camera shake and fail delay will play.");
                return;
            }

            debrisEffect = CreateEffect(particleTemplate, parent, "Bomb Explosion Debris", config.DebrisMaterial);
            flashEffect = CreateEffect(particleTemplate, parent, "Bomb Explosion Flash", config.FlashMaterial);
            if (particleTemplate.gameObject.scene.IsValid())
            {
                particleTemplate.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                particleTemplate.gameObject.SetActive(false);
            }
            ConfigureDebris(debrisEffect);
            ConfigureFlash(flashEffect);
        }

        public float Play(Transform bombRoot, Vector3 burstCenter, Color bombColor, Action hideBomb)
        {
            if (config == null)
            {
                hideBomb?.Invoke();
                return 0f;
            }

            if (isPlaying)
            {
                Debug.LogWarning("[BombExplosion] An explosion is already playing; the second request is ignored.");
                return config.TotalResultDelay;
            }

            isPlaying = true;
            pendingBurstCenter = burstCenter;
            pendingBombColor = bombColor;
            pendingHideBomb = hideBomb;

            if (bombRoot == null || config.AnticipationDuration <= 0f)
            {
                Burst();
                return config.TotalResultDelay;
            }

            bombRoot.DOScale(bombRoot.localScale * config.AnticipationScale, config.AnticipationDuration)
                .SetEase(config.AnticipationEase)
                .SetLink(bombRoot.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true)
                .OnComplete(Burst);
            return config.TotalResultDelay;
        }

        private void Burst()
        {
            Action hideBomb = pendingHideBomb;
            pendingHideBomb = null;
            hideBomb?.Invoke();

            EmitFlash(pendingBurstCenter);
            EmitDebris(pendingBurstCenter, pendingBombColor);
            ShakeCamera();
            isPlaying = false;
        }

        private void EmitDebris(Vector3 center, Color bombColor)
        {
            if (debrisEffect == null)
                return;

            debrisEffect.gameObject.SetActive(true);
            debrisEffect.Play(true);

            Vector2 speed = config.DebrisSpeed;
            Vector2 size = config.DebrisSize;
            Vector2 lifetime = config.DebrisLifetime;
            Color blockColor = new Color(bombColor.r, bombColor.g, bombColor.b, 1f);
            Color sparkColor = config.SparkColor;
            ParticleSystem.EmitParams emitParams = new ParticleSystem.EmitParams
            {
                position = center,
                applyShapeToPosition = false
            };

            for (int index = 0; index < config.DebrisCount; index++)
            {
                Vector2 direction = UnityEngine.Random.insideUnitCircle.normalized;
                if (direction == Vector2.zero)
                    direction = Vector2.up;

                emitParams.velocity = direction * UnityEngine.Random.Range(speed.x, speed.y);
                emitParams.startSize = UnityEngine.Random.Range(size.x, size.y);
                emitParams.startLifetime = UnityEngine.Random.Range(lifetime.x, lifetime.y);
                emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
                emitParams.startColor = UnityEngine.Random.value < config.SparkFraction ? sparkColor : blockColor;
                debrisEffect.Emit(emitParams, 1);
            }
        }

        private void EmitFlash(Vector3 center)
        {
            if (flashEffect == null || config.FlashSize <= 0f)
                return;

            flashEffect.gameObject.SetActive(true);
            flashEffect.Play(true);
            ParticleSystem.EmitParams emitParams = new ParticleSystem.EmitParams
            {
                position = center,
                applyShapeToPosition = false,
                velocity = Vector3.zero,
                startSize = config.FlashSize,
                startLifetime = config.FlashLifetime,
                startColor = config.FlashColor
            };
            flashEffect.Emit(emitParams, 1);
        }

        private void ShakeCamera()
        {
            if (gameplayCamera == null || config.CameraShakeDuration <= 0f || config.CameraShakeStrength <= 0f)
                return;

            gameplayCamera.transform.DOShakePosition(
                    config.CameraShakeDuration,
                    config.CameraShakeStrength,
                    config.CameraShakeVibrato,
                    config.CameraShakeRandomness,
                    false,
                    true)
                .SetLink(gameplayCamera.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        private static ParticleSystem CreateEffect(ParticleSystem template, Transform parent, string effectName, Material material)
        {
            ParticleSystem effect = UnityEngine.Object.Instantiate(template, parent);
            effect.name = effectName;
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystemRenderer renderer = effect.GetComponent<ParticleSystemRenderer>();
            if (renderer != null && material != null)
                renderer.sharedMaterial = material;

            effect.gameObject.SetActive(false);
            return effect;
        }

        private void ConfigureCommon(ParticleSystem effect, int capacity)
        {
            ParticleSystem.MainModule main = effect.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = Mathf.Max(1, capacity);
            main.startSpeed = 0f;

            ParticleSystem.EmissionModule emission = effect.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = effect.shape;
            shape.enabled = false;
            ParticleSystem.VelocityOverLifetimeModule velocityOverLifetime = effect.velocityOverLifetime;
            velocityOverLifetime.enabled = false;
            ParticleSystem.NoiseModule noise = effect.noise;
            noise.enabled = false;
            ParticleSystem.TrailModule trails = effect.trails;
            trails.enabled = false;
            ParticleSystem.TextureSheetAnimationModule textureSheet = effect.textureSheetAnimation;
            textureSheet.enabled = false;

            ParticleSystemRenderer renderer = effect.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.enabled = true;
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.sortingOrder = config.SortingOrder;
            }
        }

        private void ConfigureDebris(ParticleSystem effect)
        {
            ConfigureCommon(effect, config.DebrisCount);
            ParticleSystem.MainModule main = effect.main;
            main.gravityModifier = config.DebrisGravityModifier;

            ParticleSystem.LimitVelocityOverLifetimeModule limitVelocity = effect.limitVelocityOverLifetime;
            limitVelocity.enabled = true;
            limitVelocity.limit = config.DebrisSpeed.y;
            limitVelocity.drag = config.DebrisDrag;
            limitVelocity.multiplyDragByParticleSize = false;
            limitVelocity.multiplyDragByParticleVelocity = false;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = effect.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = effect.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = CreateAlphaFade(1f, .75f);
        }

        private void ConfigureFlash(ParticleSystem effect)
        {
            ConfigureCommon(effect, 1);
            ParticleSystem.MainModule main = effect.main;
            main.gravityModifier = 0f;

            ParticleSystem.LimitVelocityOverLifetimeModule limitVelocity = effect.limitVelocityOverLifetime;
            limitVelocity.enabled = false;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = effect.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, .35f, 1f, 1f));

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = effect.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = CreateAlphaFade(1f, .2f);
        }

        private static ParticleSystem.MinMaxGradient CreateAlphaFade(float startAlpha, float holdUntil)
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
                    new GradientAlphaKey(startAlpha, 0f),
                    new GradientAlphaKey(startAlpha, holdUntil),
                    new GradientAlphaKey(0f, 1f)
                });
            return new ParticleSystem.MinMaxGradient(fade);
        }
    }
}
