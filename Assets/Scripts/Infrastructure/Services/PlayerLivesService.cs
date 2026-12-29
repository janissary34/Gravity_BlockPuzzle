using System;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;

namespace GravityPuzzle.Infrastructure.Services
{
    public interface IPlayerLivesPersistence
    {
        LivesState Load();
        void Save(LivesState state);
    }

    public sealed class PlayerPrefsLivesPersistence : IPlayerLivesPersistence
    {
        public const string StateKey = "GravityPuzzle.Lives.State.v1";

        public LivesState Load() => PlayerPrefsRecord.Load<LivesState>(StateKey);
        public void Save(LivesState state) => PlayerPrefsRecord.Save(StateKey, state);
    }

    public interface IPlayerLivesService
    {
        int Lives { get; }
        int MaxLives { get; }
        bool HasUnlimitedLives { get; }
        /// <summary>False when the player has to wait for a life or buy the refill.</summary>
        bool CanPlay { get; }
        /// <summary>Zero while no life is missing.</summary>
        int SecondsToNextLife { get; }
        int UnlimitedSecondsLeft { get; }
        int RefillCoinCost { get; }

        /// <summary>Costs nothing while lives are unlimited.</summary>
        void LoseLife();

        /// <summary>One life earned outside the refill.</summary>
        void GainLife();

        /// <summary>Starts the unlimited time if this win reached its step of the streak bar.</summary>
        bool TryGrantStreakReward(in WinStreakResult streak);

        /// <summary>Unlimited lives earned outside the streak bar. They add to a running unlimited time.</summary>
        void GrantUnlimitedMinutes(int minutes);

        /// <summary>Fills up all lives for coins. False when none is missing or the coins do not suffice.</summary>
        bool TryBuyRefill();
    }

    /// <summary>The sole owner of the lives. Coins stay with GravityLevelRuntime.</summary>
    public sealed class PlayerLivesService : IPlayerLivesService
    {
        private const int SecondsPerMinute = 60;

        private readonly LivesConfig config;
        private readonly IPlayerLivesPersistence persistence;
        private readonly Func<int, bool> trySpendCoins;
        private readonly Func<long> getUnixTime;
        private LivesState state;

        /// <param name="getUnixTime">Null uses the device clock.</param>
        public PlayerLivesService(
            LivesConfig config,
            IPlayerLivesPersistence persistence,
            Func<int, bool> trySpendCoins,
            Func<long> getUnixTime = null)
        {
            this.config = config != null ? config : throw new ArgumentNullException(nameof(config));
            this.persistence = persistence ?? throw new ArgumentNullException(nameof(persistence));
            this.trySpendCoins = trySpendCoins ?? throw new ArgumentNullException(nameof(trySpendCoins));
            this.getUnixTime = getUnixTime ?? (() => DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            state = persistence.Load();
        }

        public int MaxLives => config.MaxLives;
        public int RefillCoinCost => config.RefillCoinCost;
        public bool HasUnlimitedLives => UnlimitedSecondsLeft > 0;
        public bool CanPlay => HasUnlimitedLives || Lives > 0;

        public int Lives
        {
            get
            {
                Advance();
                return config.MaxLives - state.missingLives;
            }
        }

        public int SecondsToNextLife
        {
            get
            {
                long now = Advance();
                return state.missingLives > 0 ? (int)(state.refillStartedAt + config.RefillSeconds - now) : 0;
            }
        }

        public int UnlimitedSecondsLeft
        {
            get
            {
                long now = Advance();
                return (int)Math.Max(0, state.unlimitedUntil - now);
            }
        }

        public void LoseLife()
        {
            long now = Advance();
            state = LivesRules.Lose(state, now, config.MaxLives);
            persistence.Save(state);
        }

        public void GainLife()
        {
            Advance();
            state = LivesRules.Gain(state);
            persistence.Save(state);
        }

        public bool TryGrantStreakReward(in WinStreakResult streak)
        {
            if (!LivesRules.EarnsUnlimited(streak, config.StreakStep))
                return false;

            GrantUnlimited(config.StreakSeconds);
            return true;
        }

        public void GrantUnlimitedMinutes(int minutes)
        {
            if (minutes > 0)
                GrantUnlimited(minutes * SecondsPerMinute);
        }

        public bool TryBuyRefill()
        {
            Advance();
            if (state.missingLives == 0 || !trySpendCoins(config.RefillCoinCost))
                return false;

            state.missingLives = 0;
            state.refillStartedAt = 0;
            persistence.Save(state);
            return true;
        }

        private void GrantUnlimited(int seconds)
        {
            long now = Advance();
            state = LivesRules.GrantUnlimited(state, now, seconds, config.LongestUnlimitedSeconds);
            persistence.Save(state);
        }

        private long Advance()
        {
            long now = getUnixTime();
            state = LivesRules.Advance(
                state, now, config.MaxLives, config.RefillSeconds, config.LongestUnlimitedSeconds);
            return now;
        }
    }
}
