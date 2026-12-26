using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Switch and timing of the win flow. Times count from the moment the reward
    /// screen opens.
    /// </summary>
    [CreateAssetMenu(fileName = "UiFlowConfig", menuName = "Gravity Puzzle/Config/UI Flow")]
    public sealed class UiFlowConfig : ScriptableObject
    {
        [Header("Switch")]
        [Tooltip("Off returns the previous win panel. Nothing else has to change.")]
        [SerializeField] private bool useNewWinFlow = true;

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
