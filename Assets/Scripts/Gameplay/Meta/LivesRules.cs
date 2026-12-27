using System;

namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>The player's lives. Times are seconds of Unix time, so they keep running while the game is closed.</summary>
    [Serializable]
    public struct LivesState
    {
        /// <summary>Counted down from full, so an empty save means all lives.</summary>
        public int missingLives;
        /// <summary>When the life that comes back next started to refill; zero while nothing is missing.</summary>
        public long refillStartedAt;
        public long unlimitedUntil;
    }

    /// <summary>How lives get lost and come back. The caller supplies the current time.</summary>
    public static class LivesRules
    {
        /// <summary>Applies the time that has passed. Every other rule expects its result.</summary>
        /// <param name="longestUnlimited">Seconds; also limits what a clock that was set back can leave over.</param>
        public static LivesState Advance(
            LivesState state, long now, int maxLives, int refillSeconds, int longestUnlimited)
        {
            if (state.unlimitedUntil - now > longestUnlimited)
                state.unlimitedUntil = now + longestUnlimited;

            state.missingLives = Math.Min(Math.Max(0, state.missingLives), maxLives);
            if (state.missingLives > 0)
            {
                if (state.refillStartedAt <= 0 || state.refillStartedAt > now)
                    state.refillStartedAt = now;
                long refilled = (now - state.refillStartedAt) / refillSeconds;
                if (refilled < state.missingLives)
                {
                    state.missingLives -= (int)refilled;
                    state.refillStartedAt += refilled * refillSeconds;
                    return state;
                }
            }

            state.missingLives = 0;
            state.refillStartedAt = 0;
            return state;
        }

        /// <summary>A running refill keeps its progress.</summary>
        public static LivesState Lose(LivesState state, long now, int maxLives)
        {
            if (HasUnlimited(state, now) || state.missingLives >= maxLives)
                return state;

            if (state.missingLives == 0)
                state.refillStartedAt = now;
            state.missingLives++;
            return state;
        }

        /// <summary>A refill that still has lives to bring back keeps its progress.</summary>
        public static LivesState Gain(LivesState state)
        {
            if (state.missingLives > 0 && --state.missingLives == 0)
                state.refillStartedAt = 0;
            return state;
        }

        /// <summary>Adds to unlimited time that is still running.</summary>
        public static LivesState GrantUnlimited(LivesState state, long now, int seconds, int longestUnlimited)
        {
            state.unlimitedUntil = Math.Min(Math.Max(state.unlimitedUntil, now) + seconds, now + longestUnlimited);
            return state;
        }

        public static bool HasUnlimited(in LivesState state, long now)
        {
            return state.unlimitedUntil > now;
        }

        /// <summary>True for the win that fills this step of the streak bar.</summary>
        public static bool EarnsUnlimited(in WinStreakResult streak, int step)
        {
            return streak.Before < step && streak.After >= step;
        }
    }
}
