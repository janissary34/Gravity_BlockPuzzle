using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Timing of the rewards the Home screen collects after a won level. Delays count from
    /// the moment the loading cover has opened. The coin flight has its own
    /// CoinRewardPresentationConfig.
    /// </summary>
    [CreateAssetMenu(fileName = "HomeRewardCollectConfig", menuName = "Gravity Puzzle/Config/Home Reward Collect")]
    public sealed class HomeRewardCollectConfig : ScriptableObject
    {
        [Header("Bars")]
        [Min(.01f)] [SerializeField] private float levelBarDuration = .5f;
        [Min(.01f)] [SerializeField] private float streakStepDuration = .35f;
        [Tooltip("Extra scale of the reward icon when the streak is complete.")]
        [Min(0f)] [SerializeField] private float streakRewardPunchScale = .35f;
        [Tooltip("Extra scale of the lives when the streak gives unlimited ones.")]
        [Min(0f)] [SerializeField] private float livesPillPunchScale = .25f;

        [Header("Play Button")]
        [Min(0f)] [SerializeField] private float buttonDelay = .3f;
        [Tooltip("The button grows and starts to glow, then turns white.")]
        [Min(.01f)] [SerializeField] private float buttonChargeDuration = .35f;
        [Min(1f)] [SerializeField] private float buttonChargeScale = 1.07f;
        [Range(0f, 1f)] [SerializeField] private float buttonGlowAlpha = .22f;
        [Min(.01f)] [SerializeField] private float buttonWhiteDuration = .14f;
        [Tooltip("Fully white; the level changes underneath.")]
        [Min(0f)] [SerializeField] private float buttonWhiteHold = .08f;
        [Min(.01f)] [SerializeField] private float buttonRevealDuration = .3f;
        [Min(.01f)] [SerializeField] private float buttonSparkDuration = 1f;

        [Header("Piggy Bank Coin")]
        [Min(0f)] [SerializeField] private float piggyDelay = .3f;
        [Min(0f)] [SerializeField] private float piggyHold = .55f;
        [Min(.01f)] [SerializeField] private float piggyFlightDuration = .35f;
        [Min(.01f)] [SerializeField] private float piggyCountDuration = .25f;

        [Header("Coins And Blocks")]
        [Min(0f)] [SerializeField] private float coinDelay = .8f;
        [Min(0f)] [SerializeField] private float blockDelay = 1f;
        [Min(0f)] [SerializeField] private float blockHold = .45f;
        [Min(.01f)] [SerializeField] private float blockFlightDuration = .5f;
        [Min(.01f)] [SerializeField] private float amountDuration = 1.15f;
        [Tooltip("How far an amount text rises while it is shown, in canvas units.")]
        [Min(0f)] [SerializeField] private float amountRise = 120f;
        [Min(.01f)] [SerializeField] private float amountFadeDuration = .25f;

        [Header("Next Level Picture")]
        [Min(0f)] [SerializeField] private float previewDelay = 2f;
        [Min(.01f)] [SerializeField] private float previewPopDuration = .4f;

        [Header("Level Chest")]
        [Min(.01f)] [SerializeField] private float chestFadeDuration = .25f;
        [Tooltip("The closed chest shakes this long before it opens.")]
        [Min(.01f)] [SerializeField] private float chestShakeDuration = .9f;
        [Tooltip("Degrees to each side.")]
        [Min(0f)] [SerializeField] private float chestShakeAngle = 11f;
        [Min(.01f)] [SerializeField] private float chestBurstDuration = .22f;
        [Min(1f)] [SerializeField] private float chestBurstScale = 1.35f;
        [Min(.01f)] [SerializeField] private float chestSparkDuration = 1.1f;
        [Min(.01f)] [SerializeField] private float chestItemPopDuration = .32f;
        [Tooltip("Delay between two rewards, and between the last one and the button.")]
        [Min(0f)] [SerializeField] private float chestItemStagger = .18f;

        [Header("Shared")]
        [Min(.01f)] [SerializeField] private float popDuration = .22f;
        [SerializeField] private Ease popEase = Ease.OutBack;
        [Tooltip("Scale of a flying reward when it reaches its place.")]
        [Min(0f)] [SerializeField] private float arrivalScale = .4f;
        [Min(0f)] [SerializeField] private float arrivalPunchScale = .18f;
        [Min(.01f)] [SerializeField] private float arrivalPunchDuration = .22f;
        [Min(.01f)] [SerializeField] private float arrivalSparkDuration = .55f;

        public float LevelBarDuration => levelBarDuration;
        public float StreakStepDuration => streakStepDuration;
        public float StreakRewardPunchScale => streakRewardPunchScale;
        public float LivesPillPunchScale => livesPillPunchScale;
        public float ButtonDelay => buttonDelay;
        public float ButtonChargeDuration => buttonChargeDuration;
        public float ButtonChargeScale => buttonChargeScale;
        public float ButtonGlowAlpha => buttonGlowAlpha;
        public float ButtonWhiteDuration => buttonWhiteDuration;
        public float ButtonWhiteHold => buttonWhiteHold;
        public float ButtonRevealDuration => buttonRevealDuration;
        public float ButtonSparkDuration => buttonSparkDuration;
        public float PiggyDelay => piggyDelay;
        public float PiggyHold => piggyHold;
        public float PiggyFlightDuration => piggyFlightDuration;
        public float PiggyCountDuration => piggyCountDuration;
        public float CoinDelay => coinDelay;
        public float BlockDelay => blockDelay;
        public float BlockHold => blockHold;
        public float BlockFlightDuration => blockFlightDuration;
        public float AmountDuration => amountDuration;
        public float AmountRise => amountRise;
        public float AmountFadeDuration => amountFadeDuration;
        public float PreviewDelay => previewDelay;
        public float PreviewPopDuration => previewPopDuration;
        public float ChestFadeDuration => chestFadeDuration;
        public float ChestShakeDuration => chestShakeDuration;
        public float ChestShakeAngle => chestShakeAngle;
        public float ChestBurstDuration => chestBurstDuration;
        public float ChestBurstScale => chestBurstScale;
        public float ChestSparkDuration => chestSparkDuration;
        public float ChestItemPopDuration => chestItemPopDuration;
        public float ChestItemStagger => chestItemStagger;
        public float PopDuration => popDuration;
        public Ease PopEase => popEase;
        public float ArrivalScale => arrivalScale;
        public float ArrivalPunchScale => arrivalPunchScale;
        public float ArrivalPunchDuration => arrivalPunchDuration;
        public float ArrivalSparkDuration => arrivalSparkDuration;
    }
}
