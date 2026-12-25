using System.Collections;
using GravityPuzzle.Presentation.VFX;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Draws the win panel and its confetti once, almost invisibly, while the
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
        private readonly ParticleSystem[] vfxParticleSystems;
        private bool isRunning;

        public WinPresentationWarmUp(GameObject panel, GameObject vfx, ParticleSystem[] vfxParticleSystems)
        {
            this.panel = panel;
            this.vfx = vfx;
            this.vfxParticleSystems = vfxParticleSystems;
            if (panel == null)
                return;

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
            if (panel != null)
            {
                panel.SetActive(false);
                SetPanelAlpha(1f);
                if (panelEntrance != null)
                    panelEntrance.enabled = true;
            }

            if (vfx != null)
            {
                ClearParticles();
                vfx.SetActive(false);
            }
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

            if (vfx == null || vfxParticleSystems == null)
                return;

            // Activation restarts the Play On Awake systems; only the speck may remain.
            vfx.SetActive(true);
            ClearParticles();
            for (int index = 0; index < vfxParticleSystems.Length; index++)
            {
                if (vfxParticleSystems[index] != null)
                    PrewarmedParticleEffect.WarmUpRendering(vfxParticleSystems[index]);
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
            if (vfxParticleSystems == null)
                return;

            for (int index = 0; index < vfxParticleSystems.Length; index++)
            {
                if (vfxParticleSystems[index] != null)
                    vfxParticleSystems[index].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }
}
