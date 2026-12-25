using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    public interface IBombFuseParticleVfx
    {
        IBombFuseParticleVfxHandle Rent();
    }

    public interface IBombFuseParticleVfxHandle
    {
        void AttachAndPlay(Transform parent, Vector3 localPosition, float localScale, int sortingLayerId, int sortingOrder);
        void SetLocalPosition(Vector3 localPosition);
        void SetPaused(bool paused);
        void SetPlaybackSpeed(float speedMultiplier);
        void StopAndDetach();
        void Release();
    }

    /// <summary>Bootstrap-owned prewarmed fuse particle pool for urgent Bomb blocks.</summary>
    public sealed class BombFuseParticleVfxPool : IBombFuseParticleVfx
    {
        private const int WarmUpFrames = 2;

        private readonly Queue<FuseInstance> availableInstances;
        private readonly Transform poolParent;

        public BombFuseParticleVfxPool(
            ParticleSystem fuseTemplate,
            Transform poolParent,
            int capacity)
        {
            this.poolParent = poolParent;
            int prewarmCount = fuseTemplate != null ? Mathf.Max(0, capacity) : 0;
            availableInstances = new Queue<FuseInstance>(prewarmCount);
            Prewarm(fuseTemplate, prewarmCount);
        }

        public IBombFuseParticleVfxHandle Rent()
        {
            if (availableInstances.Count == 0)
            {
                Debug.LogWarning("[BombFuseVFX] No prewarmed bomb fuse particle effect is available.");
                return null;
            }

            return availableInstances.Dequeue();
        }

        /// <summary>
        /// Draws one invisible particle of each fuse system while the loading
        /// screen covers the level, so the first burning bomb does not stall its
        /// frame. A pool with every instance in use is already being drawn.
        /// </summary>
        public IEnumerator WarmUpRendering()
        {
            // Bombs that are on the board from the start rent their fuse first.
            yield return null;
            if (availableInstances.Count == 0)
                yield break;

            FuseInstance instance = availableInstances.Dequeue();
            instance.ShowWarmUpParticles();
            for (int frame = 0; frame < WarmUpFrames; frame++)
                yield return null;
            instance.Release();
        }

        private void ReturnToPool(FuseInstance instance)
        {
            if (instance != null && !availableInstances.Contains(instance))
                availableInstances.Enqueue(instance);
        }

        private void Prewarm(ParticleSystem template, int capacity)
        {
            if (template == null || capacity <= 0)
                return;

            if (template.gameObject.scene.IsValid())
            {
                template.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                template.gameObject.SetActive(false);
            }

            for (int index = 0; index < capacity; index++)
            {
                ParticleSystem root = Object.Instantiate(template, poolParent);
                root.name = "Bomb Fuse Effect";
                FuseInstance instance = new FuseInstance(this, root, poolParent);
                instance.StopAndDetach();
                availableInstances.Enqueue(instance);
            }
        }

        private sealed class FuseInstance : IBombFuseParticleVfxHandle
        {
            private readonly BombFuseParticleVfxPool owner;
            private readonly ParticleSystem rootSystem;
            private readonly Transform poolParent;
            private readonly Quaternion initialLocalRotation;
            private readonly ParticleSystem[] systems;
            private readonly ParticleSystemRenderer[] renderers;
            private readonly int[] baseSortingOrders;
            private bool isPlaying;
            private bool isPaused;

            public FuseInstance(BombFuseParticleVfxPool owner, ParticleSystem rootSystem, Transform poolParent)
            {
                this.owner = owner;
                this.rootSystem = rootSystem;
                this.poolParent = poolParent;
                initialLocalRotation = rootSystem.transform.localRotation;
                systems = rootSystem.GetComponentsInChildren<ParticleSystem>(true);
                renderers = rootSystem.GetComponentsInChildren<ParticleSystemRenderer>(true);
                baseSortingOrders = new int[renderers.Length];

                for (int i = 0; i < renderers.Length; i++)
                    baseSortingOrders[i] = renderers[i] != null ? renderers[i].sortingOrder : 0;

                for (int i = 0; i < systems.Length; i++)
                {
                    if (systems[i] == null)
                        continue;

                    ParticleSystem.MainModule main = systems[i].main;
                    main.loop = true;
                    main.playOnAwake = false;
                }
            }

            public void AttachAndPlay(
                Transform parent,
                Vector3 localPosition,
                float localScale,
                int sortingLayerId,
                int sortingOrder)
            {
                if (rootSystem == null || parent == null)
                    return;

                Transform fuseTransform = rootSystem.transform;
                fuseTransform.SetParent(parent, false);
                fuseTransform.localPosition = localPosition;
                fuseTransform.localRotation = initialLocalRotation;
                fuseTransform.localScale = Vector3.one * Mathf.Max(.001f, localScale);

                for (int i = 0; i < renderers.Length; i++)
                {
                    ParticleSystemRenderer renderer = renderers[i];
                    if (renderer == null)
                        continue;

                    renderer.sortingLayerID = sortingLayerId;
                    renderer.sortingOrder = sortingOrder + baseSortingOrders[i];
                }

                SetPlaybackSpeed(1f);
                rootSystem.gameObject.SetActive(true);
                rootSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                rootSystem.Play(true);
                isPlaying = true;
                isPaused = false;
            }

            public void ShowWarmUpParticles()
            {
                rootSystem.gameObject.SetActive(true);
                // The board centre is always inside the camera view.
                for (int i = 0; i < systems.Length; i++)
                    PrewarmedParticleEffect.WarmUpRendering(systems[i], Vector3.zero);
            }

            public void SetLocalPosition(Vector3 localPosition)
            {
                if (rootSystem == null || !isPlaying)
                    return;

                rootSystem.transform.localPosition = localPosition;
            }

            public void SetPaused(bool paused)
            {
                if (rootSystem == null || !isPlaying || isPaused == paused)
                    return;

                isPaused = paused;
                if (paused)
                    rootSystem.Pause(true);
                else
                    rootSystem.Play(true);
            }

            public void SetPlaybackSpeed(float speedMultiplier)
            {
                if (rootSystem == null)
                    return;

                float clamped = Mathf.Max(.1f, speedMultiplier);
                for (int i = 0; i < systems.Length; i++)
                {
                    if (systems[i] == null)
                        continue;

                    ParticleSystem.MainModule main = systems[i].main;
                    main.simulationSpeed = clamped;
                }
            }

            public void StopAndDetach()
            {
                if (rootSystem == null)
                    return;

                isPlaying = false;
                isPaused = false;
                SetPlaybackSpeed(1f);
                rootSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                Transform fuseTransform = rootSystem.transform;
                fuseTransform.SetParent(poolParent, false);
                fuseTransform.localPosition = Vector3.zero;
                fuseTransform.localRotation = initialLocalRotation;
                fuseTransform.localScale = Vector3.one;
                rootSystem.gameObject.SetActive(false);
            }

            public void Release()
            {
                StopAndDetach();
                owner.ReturnToPool(this);
            }
        }
    }
}
