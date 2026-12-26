using System.Collections;
using GravityPuzzle.Presentation.VFX;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Draws the feed mask, the contact glow, the debris and the other materials that
    /// first appear at the shredder once, invisibly, while the loading screen covers the
    /// level. The first draw of a material stalls its frame while the GPU builds the
    /// render pipeline; without this the stall lands on the first piece that reaches
    /// the cutter, the first cut bomb or the first last piece.
    /// </summary>
    public sealed class ShredderFeedWarmUp
    {
        private const float WarmUpSize = .001f;
        private const int WarmUpFrames = 2;
        // The board centre is always inside the camera view; outside it nothing is drawn.
        private static readonly Vector2 VisiblePoint = Vector2.zero;

        private readonly ShredderDebrisParticleSystem debris;
        private readonly Material bombFragmentMaterial;
        private readonly Material wheelHighlightMaterial;
        private ShredderFeedMask mask;
        private ShredderContactGlowView glow;
        private ShredderContactGlowView bombFragment;
        private ShredderContactGlowView wheelHighlight;

        /// <param name="debris">Optional; null when the scene shows no debris.</param>
        /// <param name="bombFragmentMaterial">Optional; null in a level without bombs.</param>
        /// <param name="wheelHighlightMaterial">Optional; lights the wheels while one piece is left.</param>
        public ShredderFeedWarmUp(
            ShredderDebrisParticleSystem debris,
            Material bombFragmentMaterial,
            Material wheelHighlightMaterial)
        {
            this.debris = debris;
            this.bombFragmentMaterial = bombFragmentMaterial;
            this.wheelHighlightMaterial = wheelHighlightMaterial;
        }

        public IEnumerator Run()
        {
            Begin();
            for (int frame = 0; frame < WarmUpFrames; frame++)
                yield return null;
            Finish();
        }

        /// <summary>Returns every view to its pool; safe to call when no warm-up is running.</summary>
        public void Finish()
        {
            if (mask != null)
                ShredderFeedMaskPool.Return(mask);
            if (glow != null)
                ShredderContactGlowPool.Return(glow);
            if (bombFragment != null)
                ShredderContactGlowPool.Return(bombFragment);
            if (wheelHighlight != null)
                ShredderContactGlowPool.Return(wheelHighlight);
            mask = null;
            glow = null;
            bombFragment = null;
            wheelHighlight = null;
        }

        private void Begin()
        {
            if (ShredderFeedMaskPool.TryRent(out mask))
                mask.Configure(VisiblePoint.y, 0f, Vector2.one * WarmUpSize);
            // The glow is additive, so zero intensity adds no light.
            if (ShredderContactGlowPool.TryRent(out glow))
                glow.UpdateGlow(VisiblePoint, WarmUpSize, Color.clear, 0f);
            bombFragment = DrawMaterial(bombFragmentMaterial);
            wheelHighlight = DrawMaterial(wheelHighlightMaterial);
            if (debris != null)
                debris.WarmUpRendering(VisiblePoint);
        }

        private static ShredderContactGlowView DrawMaterial(Material material)
        {
            if (material == null || !ShredderContactGlowPool.TryRent(out ShredderContactGlowView view))
                return null;

            view.ShowMaterialForWarmUp(VisiblePoint, WarmUpSize, material);
            return view;
        }
    }
}
