using System.Collections.Generic;
using GravityPuzzle.Gameplay.Shredder;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Binds one frozen shredder section's counter to its stopped wheels and
    /// optional pooled overlay. Created once per level build (cold path) by
    /// <c>GravityLevelRuntime</c>; it never changes gameplay state.
    /// </summary>
    public sealed class FrozenShredderSectionPresentation : IFrozenShredderSectionPresentation
    {
        private readonly List<ShredderWheel> wheels;
        private readonly Color wheelTint;
        private FrozenShredderOverlayView overlay;

        public FrozenShredderSectionPresentation(
            List<ShredderWheel> sectionWheels,
            FrozenShredderOverlayView sectionOverlay,
            Color frozenWheelTint)
        {
            wheels = sectionWheels ?? new List<ShredderWheel>(0);
            overlay = sectionOverlay;
            wheelTint = frozenWheelTint;
        }

        public void ShowRemaining(int remaining, bool animate)
        {
            SetWheelsFrozen(remaining > 0);
            if (overlay != null)
                overlay.SetCount(remaining, animate);
        }

        public void PlayThaw()
        {
            SetWheelsFrozen(false);
            // The overlay returns itself to its pool when the fade completes.
            if (overlay != null)
                overlay.PlayThaw();
            overlay = null;
        }

        public void Release()
        {
            SetWheelsFrozen(false);
            if (overlay != null)
                overlay.ReturnToPool();
            overlay = null;
        }

        private void SetWheelsFrozen(bool frozen)
        {
            for (int index = 0; index < wheels.Count; index++)
            {
                ShredderWheel wheel = wheels[index];
                if (wheel != null)
                    wheel.SetFrozen(frozen, wheelTint);
            }
        }
    }
}
