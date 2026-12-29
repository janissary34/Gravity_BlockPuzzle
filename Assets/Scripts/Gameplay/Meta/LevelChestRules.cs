using System;

namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>Way to the next level chest.</summary>
    public readonly struct LevelChestProgress
    {
        public readonly int TargetLevel;
        /// <summary>Zero to one since the previous chest.</summary>
        public readonly float Fraction;

        public LevelChestProgress(int targetLevel, float fraction)
        {
            TargetLevel = targetLevel;
            Fraction = fraction;
        }
    }

    /// <summary>A chest waits at every multiple of the interval.</summary>
    public static class LevelChestRules
    {
        /// <summary>True for the level whose win opens a chest.</summary>
        public static bool IsChestLevel(int levelNumber, int interval)
        {
            return levelNumber > 0 && Resolve(levelNumber, interval).TargetLevel == levelNumber;
        }

        /// <param name="levelNumber">1-based level the player is about to play.</param>
        public static LevelChestProgress Resolve(int levelNumber, int interval)
        {
            if (interval < 1)
                throw new ArgumentOutOfRangeException(nameof(interval));

            int level = Math.Max(1, levelNumber);
            int target = (level + interval - 1) / interval * interval;
            return new LevelChestProgress(target, (level - (target - interval)) / (float)interval);
        }
    }
}
