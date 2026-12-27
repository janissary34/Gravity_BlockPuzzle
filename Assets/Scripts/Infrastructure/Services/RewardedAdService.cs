using System;

namespace GravityPuzzle.Infrastructure.Services
{
    /// <summary>Boundary to a rewarded-ad provider. The project has no ad SDK yet.</summary>
    public interface IRewardedAdService
    {
        /// <summary>False hides every rewarded-ad offer.</summary>
        bool IsAvailable { get; }

        /// <summary>Shows an ad; <paramref name="onClosed"/> receives whether the reward was earned.</summary>
        void Show(Action<bool> onClosed);
    }

    /// <summary>Picks the provider for this build.</summary>
    public static class RewardedAds
    {
        public static IRewardedAdService Create()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return new SimulatedRewardedAdService();
#else
            return new UnavailableRewardedAdService();
#endif
        }
    }

    /// <summary>Used in release builds until an ad SDK is connected.</summary>
    public sealed class UnavailableRewardedAdService : IRewardedAdService
    {
        public bool IsAvailable => false;

        public void Show(Action<bool> onClosed)
        {
            onClosed?.Invoke(false);
        }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    /// <summary>Grants the reward at once, so ad offers can be tried without an SDK.</summary>
    public sealed class SimulatedRewardedAdService : IRewardedAdService
    {
        public bool IsAvailable => true;

        public void Show(Action<bool> onClosed)
        {
            onClosed?.Invoke(true);
        }
    }
#endif
}
