using GravityPuzzle.Infrastructure.Pooling;
using GravityPuzzle.Presentation.Views;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Shredder
{
    /// <summary>
    /// Prewarmed pool of frozen shredder overlays, configured by
    /// <see cref="BlockShredder"/> beside the wheel and catch-zone pools.
    /// Rented views return themselves when their thaw completes.
    /// </summary>
    public static class FrozenShredderOverlayPool
    {
        private static GameObjectPool<FrozenShredderOverlayView> pool;

        public static bool IsConfigured => pool != null;

        public static void Configure(FrozenShredderOverlayView prefab, Transform parent, int capacity)
        {
            pool = null;
            if (prefab == null)
                return;

            pool = new GameObjectPool<FrozenShredderOverlayView>(prefab, parent, Mathf.Max(1, capacity));
            pool.Prewarm();
        }

        public static bool TryRent(out FrozenShredderOverlayView view)
        {
            if (pool != null)
                return pool.TryRent(out view);

            view = null;
            return false;
        }

        public static void ReturnAll()
        {
            pool?.ReturnAllRented();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPool() => pool = null;
    }
}
