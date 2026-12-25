using System.Collections;
using GravityPuzzle.Presentation.VFX;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Draws the feed mask, the contact glow and the debris once, invisibly, while the loading
    /// screen covers the level. The first draw of a material stalls its frame while
    /// the GPU builds the render pipeline; without this the stall lands on the
    /// first piece that reaches the cutter.
    /// </summary>
    public sealed class ShredderFeedWarmUp
    {
        private const float WarmUpSize = .001f;
        private const int WarmUpFrames = 2;
        // The board centre is always inside the camera view; outside it nothing is drawn.
        private static readonly Vector2 VisiblePoint = Vector2.zero;

        private readonly ShredderDebrisParticleSystem debris;
        private ShredderFeedMask mask;
        private ShredderContactGlowView glow;

        /// <param name="debris">Optional; null when the scene shows no debris.</param>
        public ShredderFeedWarmUp(ShredderDebrisParticleSystem debris)
        {
            this.debris = debris;
        }

        public IEnumerator Run()
        {
            Begin();
            for (int frame = 0; frame < WarmUpFrames; frame++)
                yield return null;
            Finish();
        }

        /// <summary>Returns both views to their pools; safe to call when no warm-up is running.</summary>
        public void Finish()
        {
            if (mask != null)
                ShredderFeedMaskPool.Return(mask);
            if (glow != null)
                ShredderContactGlowPool.Return(glow);
            mask = null;
            glow = null;
        }

        private void Begin()
        {
            if (ShredderFeedMaskPool.TryRent(out mask))
                mask.Configure(VisiblePoint.y, 0f, Vector2.one * WarmUpSize);
            // The glow is additive, so zero intensity adds no light.
            if (ShredderContactGlowPool.TryRent(out glow))
                glow.UpdateGlow(VisiblePoint, WarmUpSize, Color.clear, 0f);
            if (debris != null)
                debris.WarmUpRendering(VisiblePoint);
        }
    }
}
