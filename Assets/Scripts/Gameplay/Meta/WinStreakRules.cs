using System;

namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>What one won level did to the win streak.</summary>
    public readonly struct WinStreakResult
    {
        /// <summary>Filled steps before the win.</summary>
        public readonly int Before;
        /// <summary>Filled steps to show after the win; a completed streak is shown full.</summary>
        public readonly int After;
        /// <summary>Steps to keep for the next level; zero once the reward was earned.</summary>
        public readonly int Stored;
        public readonly bool IsRewardEarned;

        public WinStreakResult(int before, int after, int stored, bool isRewardEarned)
        {
            Before = before;
            After = after;
            Stored = stored;
            IsRewardEarned = isRewardEarned;
        }
    }

    /// <summary>
    /// Win streak rule: a level beaten on the first try fills one step, a retried
    /// level breaks the streak, and a full bar earns the reward and starts over.
    /// </summary>
    public static class WinStreakRules
    {
        /// <param name="canGrantReward">
        /// False while the player owns no booster that could be granted. The full
        /// bar then waits instead of losing the reward.
        /// </param>
        public static WinStreakResult ResolveWin(int current, int length, bool isFirstTry, bool canGrantReward)
        {
            if (length < 1)
                throw new ArgumentOutOfRangeException(nameof(length));

            if (!isFirstTry)
                return new WinStreakResult(0, 0, 0, false);

            int before = Math.Min(Math.Max(0, current), length);
            int after = Math.Min(before + 1, length);
            bool isRewardEarned = after == length && canGrantReward;
            return new WinStreakResult(before, after, isRewardEarned ? 0 : after, isRewardEarned);
        }
    }
}
