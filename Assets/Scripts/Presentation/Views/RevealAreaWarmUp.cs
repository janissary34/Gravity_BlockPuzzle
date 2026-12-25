using System.Collections;
using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Reveal;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Draws the Box burst fragments, and the materials that first appear with
    /// the revealed pieces, once and too small to see, while the loading screen
    /// covers the level. The first draw of a material stalls its frame while the
    /// GPU builds the render pipeline; without this the stall lands on the first
    /// Box or Elevator that opens.
    /// </summary>
    public sealed class RevealAreaWarmUp
    {
        private const float WarmUpSize = .001f;
        private const int WarmUpFrames = 2;
        // The board centre is always inside the camera view; outside it nothing is drawn.
        private static readonly Vector2 VisiblePoint = Vector2.zero;

        private readonly RevealPresentationConfig config;
        private readonly IReadOnlyList<Material> revealedMaterials;

        public RevealAreaWarmUp(RevealPresentationConfig config, IReadOnlyList<Material> revealedMaterials)
        {
            this.config = config;
            this.revealedMaterials = revealedMaterials;
        }

        /// <summary>Borrows a spare pooled Box view; a level that uses them all skips the warm-up.</summary>
        public IEnumerator Run()
        {
            if (!RevealAreaPool.TryRentBox(out BoxRevealAreaView view))
                yield break;

            view.ShowForWarmUp(VisiblePoint, WarmUpSize, revealedMaterials, config);
            for (int frame = 0; frame < WarmUpFrames; frame++)
                yield return null;
            view.Despawn();
        }
    }
}
