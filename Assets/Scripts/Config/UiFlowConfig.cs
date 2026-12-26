using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Switch and timing of the win flow. Times count from the moment the screen they
    /// belong to opens.
    /// </summary>
    [CreateAssetMenu(fileName = "UiFlowConfig", menuName = "Gravity Puzzle/Config/UI Flow")]
    public sealed class UiFlowConfig : ScriptableObject
    {
        [Header("Switch")]
        [Tooltip("Off returns the previous win panel. Nothing else has to change.")]
        [SerializeField] private bool useNewWinFlow = true;

        [Header("Celebration Screen")]
        [Tooltip("Off opens the reward screen directly.")]
        [SerializeField] private bool showCelebration = true;
        [Tooltip("The reward screen opens after this time, or on a tap.")]
        [Min(0f)] [SerializeField] private float celebrationDuration = 3.1f;
        [Tooltip("Taps are ignored this long, so the last move of the level cannot skip the celebration.")]
        [Min(0f)] [SerializeField] private float celebrationSkipDelay = .5f;
        [Min(0f)] [SerializeField] private float medallionDelay = .1f;
        [Min(.01f)] [SerializeField] private float medallionPopDuration = .4f;
        [Tooltip("How far the medallion grows past its size before it settles.")]
        [Min(0f)] [SerializeField] private float medallionOvershoot = 3f;
        [Min(0f)] [SerializeField] private float logoLetterDelay = .22f;
        [Min(0f)] [SerializeField] private float logoLetterStagger = .07f;
        [Min(.01f)] [SerializeField] private float logoLetterPopDuration = .24f;
        [Min(0f)] [SerializeField] private float logoLetterOvershoot = 3f;
        [Min(0f)] [SerializeField] private float logoWordDelay = .75f;
        [Min(.01f)] [SerializeField] private float logoWordPopDuration = .4f;
        [Min(0f)] [SerializeField] private float logoWordOvershoot = 4.5f;
        [Min(0f)] [SerializeField] private float fireworksDelay = 1.35f;
        [Tooltip("Delay between two fireworks.")]
        [Min(0f)] [SerializeField] private float fireworkStagger = .13f;
        [Min(0f)] [SerializeField] private float logoExitDelay = 2.45f;
        [Min(.01f)] [SerializeField] private float logoExitDuration = .4f;

        [Header("Reward Screen")]
        [Tooltip("The streak panel is alone on screen until the piggy bank, rewards and level text pop in.")]
        [Min(0f)] [SerializeField] private float contentDelay = .3f;
        [Min(.01f)] [SerializeField] private float contentPopDuration = .2f;
        [SerializeField] private Ease popEase = Ease.OutBack;
        [Min(0f)] [SerializeField] private float titleDelay = .4f;
        [Tooltip("Delay between two letters of the title.")]
        [Min(0f)] [SerializeField] private float titleLetterStagger = .09f;
        [Min(.01f)] [SerializeField] private float titleLetterPopDuration = .22f;
        [Min(0f)] [SerializeField] private float buttonsDelay = 1.1f;

        [Header("Win Streak")]
        [Min(0f)] [SerializeField] private float streakFillDelay = .35f;
        [Min(.01f)] [SerializeField] private float streakFillDuration = .25f;
        [Tooltip("Extra scale of the reward icon when the streak is complete.")]
        [Min(0f)] [SerializeField] private float streakRewardPunchScale = .35f;
        [Min(.01f)] [SerializeField] private float streakRewardPunchDuration = .45f;

        [Header("Piggy Bank")]
        [Min(0f)] [SerializeField] private float piggyCoinDelay = .5f;
        [Min(0f)] [SerializeField] private float piggyCoinStagger = .1f;
        [Min(.01f)] [SerializeField] private float piggyCoinFallDuration = .28f;
        [SerializeField] private Ease piggyCoinFallEase = Ease.InQuad;
        [Tooltip("Extra scale of the piggy bank on each coin it receives.")]
        [Min(0f)] [SerializeField] private float piggyPunchScale = .06f;
        [Min(.01f)] [SerializeField] private float piggyPunchDuration = .12f;

        public bool UseNewWinFlow => useNewWinFlow;
        public bool ShowCelebration => showCelebration;
        public float CelebrationDuration => celebrationDuration;
        public float CelebrationSkipDelay => celebrationSkipDelay;
        public float MedallionDelay => medallionDelay;
        public float MedallionPopDuration => medallionPopDuration;
        public float MedallionOvershoot => medallionOvershoot;
        public float LogoLetterDelay => logoLetterDelay;
        public float LogoLetterStagger => logoLetterStagger;
        public float LogoLetterPopDuration => logoLetterPopDuration;
        public float LogoLetterOvershoot => logoLetterOvershoot;
        public float LogoWordDelay => logoWordDelay;
        public float LogoWordPopDuration => logoWordPopDuration;
        public float LogoWordOvershoot => logoWordOvershoot;
        public float FireworksDelay => fireworksDelay;
        public float FireworkStagger => fireworkStagger;
        public float LogoExitDelay => logoExitDelay;
        public float LogoExitDuration => logoExitDuration;
        public float ContentDelay => contentDelay;
        public float ContentPopDuration => contentPopDuration;
        public Ease PopEase => popEase;
        public float TitleDelay => titleDelay;
        public float TitleLetterStagger => titleLetterStagger;
        public float TitleLetterPopDuration => titleLetterPopDuration;
        public float ButtonsDelay => buttonsDelay;
        public float StreakFillDelay => streakFillDelay;
        public float StreakFillDuration => streakFillDuration;
        public float StreakRewardPunchScale => streakRewardPunchScale;
        public float StreakRewardPunchDuration => streakRewardPunchDuration;
        public float PiggyCoinDelay => piggyCoinDelay;
        public float PiggyCoinStagger => piggyCoinStagger;
        public float PiggyCoinFallDuration => piggyCoinFallDuration;
        public Ease PiggyCoinFallEase => piggyCoinFallEase;
        public float PiggyPunchScale => piggyPunchScale;
        public float PiggyPunchDuration => piggyPunchDuration;
    }
}
