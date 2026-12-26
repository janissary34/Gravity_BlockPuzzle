using System.Collections;
using System.Collections.Generic;
using GravityPuzzle.Presentation.VFX;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Draws the win panel, its own particles and the confetti once, almost invisibly, while the
    /// loading screen covers the level. The first draw of a material stalls its
    /// frame while the GPU builds the render pipeline; without this the stall
    /// lands on the moment the player wins.
    /// </summary>
    public sealed class WinPresentationWarmUp
    {
        // A fully transparent graphic is culled, so nothing would be built.
        private const float WarmUpAlpha = .02f;
        private const int WarmUpFrames = 2;

        private readonly GameObject panel;
        private readonly PanelEntrancePresentation panelEntrance;
        private readonly CanvasRenderer[] panelRenderers;
        private readonly GameObject vfx;
        private readonly List<ParticleSystem> particleSystems = new List<ParticleSystem>();
        private bool isRunning;

        public WinPresentationWarmUp(GameObject panel, GameObject vfx, ParticleSystem[] vfxParticleSystems)
        {
            this.panel = panel;
            this.vfx = vfx;
            if (vfxParticleSystems != null)
                particleSystems.AddRange(vfxParticleSystems);
            if (panel == null)
                return;

            particleSystems.AddRange(panel.GetComponentsInChildren<ParticleSystem>(true));

            panelEntrance = panel.GetComponent<PanelEntrancePresentation>();
            panelRenderers = panel.GetComponentsInChildren<CanvasRenderer>(true);
        }

        public IEnumerator Run()
        {
            Begin();
            for (int frame = 0; frame < WarmUpFrames; frame++)
                yield return null;
            Finish();
        }

        /// <summary>Hides everything again; safe to call when no warm-up is running.</summary>
        public void Finish()
        {
            if (!isRunning)
                return;

            isRunning = false;
            ClearParticles();
            if (panel != null)
            {
                panel.SetActive(false);
                SetPanelAlpha(1f);
                if (panelEntrance != null)
                    panelEntrance.enabled = true;
            }

            if (vfx != null)
                vfx.SetActive(false);
        }

        private void Begin()
        {
            isRunning = true;
            if (panel != null)
            {
                // The entrance would start its content at zero scale, which draws nothing.
                if (panelEntrance != null)
                    panelEntrance.enabled = false;
                panel.SetActive(true);
                SetPanelAlpha(WarmUpAlpha);
            }

            // Activation restarts the Play On Awake systems; only the speck may remain.
            if (vfx != null)
                vfx.SetActive(true);
            ClearParticles();
            for (int index = 0; index < particleSystems.Count; index++)
            {
                if (particleSystems[index] != null)
                    PrewarmedParticleEffect.WarmUpRendering(particleSystems[index]);
            }
        }

        private void SetPanelAlpha(float alpha)
        {
            for (int index = 0; index < panelRenderers.Length; index++)
            {
                if (panelRenderers[index] != null)
                    panelRenderers[index].SetAlpha(alpha);
            }
        }

        private void ClearParticles()
        {
            for (int index = 0; index < particleSystems.Count; index++)
            {
                if (particleSystems[index] != null)
                    particleSystems[index].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }
}
