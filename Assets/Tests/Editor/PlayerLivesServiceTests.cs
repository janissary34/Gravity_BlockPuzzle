using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Infrastructure.Services;
using NUnit.Framework;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class PlayerLivesServiceTests
    {
        private const int Minute = 60;
        private const long Start = 1_700_000_000;

        private sealed class MemoryLivesPersistence : IPlayerLivesPersistence
        {
            public LivesState State;
            public LivesState Load() => State;
            public void Save(LivesState state) => State = state;
        }

        private LivesConfig config;
        private MemoryLivesPersistence persistence;
        private long now;
        private int coins;
        private PlayerLivesService service;

        [SetUp]
        public void SetUp()
        {
            config = ScriptableObject.CreateInstance<LivesConfig>();
            persistence = new MemoryLivesPersistence();
            now = Start;
            coins = 1000;
            service = CreateService();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(config);
        }

        [Test]
        public void NewPlayer_HasAllLives()
        {
            Assert.That(service.Lives, Is.EqualTo(5));
            Assert.That(service.CanPlay, Is.True);
            Assert.That(service.SecondsToNextLife, Is.Zero);
            Assert.That(service.HasUnlimitedLives, Is.False);
        }

        [Test]
        public void LostLives_ComeBackOneByOne_WhileTheGameIsClosed()
        {
            service.LoseLife();
            now += 10 * Minute;
            service.LoseLife();
            Assert.That(service.Lives, Is.EqualTo(3));
            Assert.That(service.SecondsToNextLife, Is.EqualTo(20 * Minute), "The second loss must not restart the refill.");

            service = CreateService();
            now += 25 * Minute;
            Assert.That(service.Lives, Is.EqualTo(4));
            Assert.That(service.SecondsToNextLife, Is.EqualTo(25 * Minute));

            now += 25 * Minute;
            Assert.That(service.Lives, Is.EqualTo(5));
            Assert.That(service.SecondsToNextLife, Is.Zero);
            now += 100 * Minute;
            service.LoseLife();
            Assert.That(service.SecondsToNextLife, Is.EqualTo(30 * Minute), "Time at full lives must not count.");
        }

        [Test]
        public void WithoutLives_ThePlayerWaits()
        {
            for (int index = 0; index < 7; index++)
                service.LoseLife();
            Assert.That(service.Lives, Is.Zero);
            Assert.That(service.CanPlay, Is.False);

            now += 30 * Minute;
            Assert.That(service.Lives, Is.EqualTo(1));
            Assert.That(service.CanPlay, Is.True);
        }

        [Test]
        public void ThirdWinInARow_GivesFifteenMinutesWithoutLosses()
        {
            service.LoseLife();
            Assert.That(service.TryGrantStreakReward(Streak(1, 2)), Is.False);
            Assert.That(service.TryGrantStreakReward(Streak(2, 3)), Is.True);
            Assert.That(service.UnlimitedSecondsLeft, Is.EqualTo(15 * Minute));
            Assert.That(service.TryGrantStreakReward(Streak(3, 4)), Is.False);

            service.LoseLife();
            Assert.That(service.Lives, Is.EqualTo(4));

            now += 15 * Minute;
            Assert.That(service.HasUnlimitedLives, Is.False);
            service.LoseLife();
            Assert.That(service.Lives, Is.EqualTo(3));
        }

        [Test]
        public void UnlimitedTime_LetsAPlayerWithoutLivesPlay_AndAddsUp()
        {
            for (int index = 0; index < 5; index++)
                service.LoseLife();
            service.TryGrantStreakReward(Streak(2, 3));
            Assert.That(service.CanPlay, Is.True);

            now += 5 * Minute;
            service.TryGrantStreakReward(Streak(2, 3));
            Assert.That(service.UnlimitedSecondsLeft, Is.EqualTo(25 * Minute));
            for (int index = 0; index < 9; index++)
                service.TryGrantStreakReward(Streak(2, 3));
            Assert.That(service.UnlimitedSecondsLeft, Is.EqualTo(60 * Minute));
        }

        [Test]
        public void Refill_CostsCoins_AndOnlyWhenALifeIsMissing()
        {
            Assert.That(service.TryBuyRefill(), Is.False);
            Assert.That(coins, Is.EqualTo(1000));

            service.LoseLife();
            service.LoseLife();
            Assert.That(service.TryBuyRefill(), Is.True);
            Assert.That(service.Lives, Is.EqualTo(5));
            Assert.That(coins, Is.EqualTo(100));

            service.LoseLife();
            Assert.That(service.TryBuyRefill(), Is.False, "100 coins must not buy a refill.");
            Assert.That(service.Lives, Is.EqualTo(4));
        }

        [Test]
        public void EarnedLife_IsAddedAtOnce_AndNeverAboveTheMaximum()
        {
            service.LoseLife();
            service.LoseLife();
            now += 10 * Minute;
            service.GainLife();
            Assert.That(service.Lives, Is.EqualTo(4));
            Assert.That(service.SecondsToNextLife, Is.EqualTo(20 * Minute));

            service.GainLife();
            service.GainLife();
            Assert.That(service.Lives, Is.EqualTo(5));
            Assert.That(service.SecondsToNextLife, Is.Zero);
        }

        [Test]
        public void ClockSetBack_NeitherLocksThePlayerOut_NorStretchesUnlimitedTime()
        {
            service.LoseLife();
            service.TryGrantStreakReward(Streak(2, 3));
            now -= 365L * 24 * 60 * Minute;

            Assert.That(service.SecondsToNextLife, Is.EqualTo(30 * Minute));
            Assert.That(service.UnlimitedSecondsLeft, Is.EqualTo(60 * Minute));
        }

        [Test]
        public void UnlimitedMinutes_AddToARunningTime_UpToTheLongest()
        {
            service.GrantUnlimitedMinutes(0);
            Assert.That(service.HasUnlimitedLives, Is.False);

            service.GrantUnlimitedMinutes(15);
            Assert.That(service.UnlimitedSecondsLeft, Is.EqualTo(15 * Minute));
            service.GrantUnlimitedMinutes(15);
            Assert.That(service.UnlimitedSecondsLeft, Is.EqualTo(30 * Minute));
            service.GrantUnlimitedMinutes(600);
            Assert.That(service.UnlimitedSecondsLeft, Is.EqualTo(60 * Minute));
        }

        private PlayerLivesService CreateService()
        {
            return new PlayerLivesService(config, persistence, TrySpend, () => now);
        }

        private bool TrySpend(int amount)
        {
            if (coins < amount)
                return false;

            coins -= amount;
            return true;
        }

        private static WinStreakResult Streak(int before, int after)
        {
            return new WinStreakResult(before, after, after, false);
        }
    }
}
