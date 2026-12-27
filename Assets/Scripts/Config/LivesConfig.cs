using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>Balance of the lives. The player's own lives belong to PlayerLivesService.</summary>
    [CreateAssetMenu(fileName = "LivesConfig", menuName = "Gravity Puzzle/Config/Lives")]
    public sealed class LivesConfig : ScriptableObject
    {
        private const int SecondsPerMinute = 60;

        [Header("Lives")]
        [Min(1)] [SerializeField] private int maxLives = 5;
        [Tooltip("Minutes until one lost life comes back.")]
        [Min(1)] [SerializeField] private int refillMinutes = 30;
        [Tooltip("Coins that fill up all lives at once.")]
        [Min(0)] [SerializeField] private int refillCoinCost = 900;

        [Header("Unlimited Lives")]
        [Tooltip("Step of the win streak bar that gives unlimited lives. Must not be longer than the bar.")]
        [Min(1)] [SerializeField] private int streakStep = 3;
        [Min(1)] [SerializeField] private int streakMinutes = 15;
        [Tooltip("Unlimited time adds up to at most this long.")]
        [Min(1)] [SerializeField] private int longestUnlimitedMinutes = 60;

        public int MaxLives => Mathf.Max(1, maxLives);
        public int RefillSeconds => Mathf.Max(1, refillMinutes) * SecondsPerMinute;
        public int RefillCoinCost => refillCoinCost;
        public int StreakStep => Mathf.Max(1, streakStep);
        public int StreakMinutes => Mathf.Max(1, streakMinutes);
        public int StreakSeconds => StreakMinutes * SecondsPerMinute;
        public int LongestUnlimitedSeconds => Mathf.Max(StreakMinutes, longestUnlimitedMinutes) * SecondsPerMinute;
    }
}
