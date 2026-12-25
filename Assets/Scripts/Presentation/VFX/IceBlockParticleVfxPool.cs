using System.Collections;
using System.Collections.Generic;
using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    public interface IIceBlockParticleVfx
    {
        IIceBlockParticleVfxHandle Rent();
    }

    public interface IIceBlockParticleVfxHandle
    {
        /// <summary>Counter step feedback.</summary>
        void PlayCrack(Vector3 position, int sortingLayerId, int sortingOrder);
        /// <summary>Throws ice shards only; a counter step effect still on screen is cleared.</summary>
        /// <param name="cells">World bounds of the broken block's cells; each one throws ice shards.</param>
        void PlayBreak(Vector3 position, int sortingLayerId, IReadOnlyList<Bounds> cells);
    }

    /// <summary>Bootstrap-owned prewarmed effects for simultaneous ice blocks.</summary>
    public sealed class IceBlockParticleVfxPool : IIceBlockParticleVfx
    {
        private readonly MonoBehaviour coroutineHost;
        private readonly List<BlockEffect> blockEffects;
        private readonly IceShatterPresentation shatter;
        private int nextEffectIndex;

        /// <param name="shardTemplate">Any ParticleSystem; <see cref="IceShatterPresentation"/> reconfigures its copy.</param>
        public IceBlockParticleVfxPool(
            MonoBehaviour coroutineHost,
            ParticleSystem crackTemplate,
            ParticleSystem shardTemplate,
            IceShatterConfig shatterConfig,
            Transform parent,
            int capacity)
        {
            this.coroutineHost = coroutineHost;
            shatter = new IceShatterPresentation(shatterConfig, shardTemplate, parent);
            DisableSceneTemplate(crackTemplate);
            if (shardTemplate != crackTemplate)
                DisableSceneTemplate(shardTemplate);
            blockEffects = Prewarm(crackTemplate, parent, capacity);
        }

        public IIceBlockParticleVfxHandle Rent()
        {
            if (nextEffectIndex >= blockEffects.Count)
            {
                Debug.LogWarning("[IceBlockVFX] No prewarmed particle effect is available for this ice block.");
                return null;
            }

            return blockEffects[nextEffectIndex++];
        }

        private void Play(ParticleSystem effect, Vector3 position, int sortingLayerId, int sortingOrder)
        {
            if (effect == null)
                return;

            effect.transform.position = position;
            ParticleSystemRenderer renderer = effect.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.sortingLayerID = sortingLayerId;
                renderer.sortingOrder = sortingOrder;
            }
            effect.gameObject.SetActive(true);
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.Play(true);
            coroutineHost.StartCoroutine(ReturnWhenFinished(effect));
        }

        private IEnumerator ReturnWhenFinished(ParticleSystem effect)
        {
            yield return null;
            while (effect != null && effect.IsAlive(true))
                yield return null;

            if (effect != null)
                effect.gameObject.SetActive(false);
        }

        private List<BlockEffect> Prewarm(ParticleSystem crackTemplate, Transform parent, int capacity)
        {
            List<BlockEffect> effects = new List<BlockEffect>(capacity);
            for (int index = 0; index < capacity; index++)
                effects.Add(new BlockEffect(this, CreateEffect(crackTemplate, parent, "Ice Crack Effect")));

            return effects;
        }

        private static void DisableSceneTemplate(ParticleSystem template)
        {
            if (template != null && template.gameObject.scene.IsValid())
            {
                template.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                template.gameObject.SetActive(false);
            }
        }

        private static ParticleSystem CreateEffect(ParticleSystem template, Transform parent, string effectName)
        {
            if (template == null)
                return null;

            ParticleSystem effect = Object.Instantiate(template, parent);
            effect.name = effectName;
            ParticleSystem.MainModule main = effect.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.gameObject.SetActive(false);
            return effect;
        }

        private sealed class BlockEffect : IIceBlockParticleVfxHandle
        {
            private readonly IceBlockParticleVfxPool owner;
            private readonly ParticleSystem crackEffect;

            public BlockEffect(IceBlockParticleVfxPool owner, ParticleSystem crackEffect)
            {
                this.owner = owner;
                this.crackEffect = crackEffect;
            }

            public void PlayCrack(Vector3 position, int sortingLayerId, int sortingOrder) =>
                owner.Play(crackEffect, position, sortingLayerId, sortingOrder);

            public void PlayBreak(Vector3 position, int sortingLayerId, IReadOnlyList<Bounds> cells)
            {
                if (crackEffect != null)
                    crackEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                owner.shatter.Play(position, cells, sortingLayerId);
            }
        }
    }
}
