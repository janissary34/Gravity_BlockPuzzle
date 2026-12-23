using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Tuning for the win reward presentation played when the player claims:
    /// a few symbolic coins burst from the panel icon and fly to the HUD coin
    /// counter, which ticks up, punches and sparkles on every arrival.
    /// </summary>
    [CreateAssetMenu(fileName = "CoinRewardPresentationConfig", menuName = "Gravity Puzzle/Config/Coin Reward Presentation")]
    public sealed class CoinRewardPresentationConfig : ScriptableObject
    {
        [Header("HUD Above Win Overlay")]
        [Tooltip("Sorting order given to the HUD coin canvas while the win panel is open, so it draws above the panel's dark background.")]
        [SerializeField] private int hudCoinSortingOrder = 600;

        [Header("Flying Coins")]
        [Tooltip("Symbolic coin images launched per claim, whatever the reward amount.")]
        [Min(1)] [SerializeField] private int coinCount = 4;
        [Tooltip("Radius, in flight-layer units (canvas pixels), of the burst around the panel coin icon.")]
        [Min(0f)] [SerializeField] private float burstRadius = 70f;
        [Min(.001f)] [SerializeField] private float burstDuration = .2f;
        [SerializeField] private Ease burstEase = Ease.OutQuad;
        [Min(.001f)] [SerializeField] private float flightDuration = .5f;
        [SerializeField] private Ease flightEase = Ease.InQuad;
        [Tooltip("Delay between consecutive coins leaving the burst.")]
        [Min(0f)] [SerializeField] private float flightStagger = .1f;
        [Tooltip("Scale of a coin when it reaches the HUD icon.")]
        [Min(0f)] [SerializeField] private float arrivalScale = .7f;
        [Tooltip("Wait after the last coin lands before the claim continues to the next level.")]
        [Min(0f)] [SerializeField] private float holdAfterLastArrival = .25f;

        [Header("HUD Arrival")]
        [Tooltip("Extra scale added by the punch on each coin arrival.")]
        [Min(0f)] [SerializeField] private float hudPunchScale = .18f;
        [Min(.001f)] [SerializeField] private float hudPunchDuration = .18f;
        [Tooltip("Seconds the HUD balance takes to count to each new value. Keep at or below Hold After Last Arrival.")]
        [Min(0f)] [SerializeField] private float counterRollDuration = .22f;
        [Tooltip("Peak scale of the small gold sparkle on each arrival.")]
        [Min(0f)] [SerializeField] private float sparkleScale = 1.2f;
        [Min(.001f)] [SerializeField] private float sparkleDuration = .35f;
        [Tooltip("Degrees the sparkle turns while it fades.")]
        [SerializeField] private float sparkleRotation = 90f;

        public int HudCoinSortingOrder => hudCoinSortingOrder;
        public int CoinCount => coinCount;
        public float BurstRadius => burstRadius;
        public float BurstDuration => burstDuration;
        public Ease BurstEase => burstEase;
        public float FlightDuration => flightDuration;
        public Ease FlightEase => flightEase;
        public float FlightStagger => flightStagger;
        public float ArrivalScale => arrivalScale;
        public float HoldAfterLastArrival => holdAfterLastArrival;
        public float CounterRollDuration => counterRollDuration;
        public float HudPunchScale => hudPunchScale;
        public float HudPunchDuration => hudPunchDuration;
        public float SparkleScale => sparkleScale;
        public float SparkleDuration => sparkleDuration;
        public float SparkleRotation => sparkleRotation;

        /// <summary>Seconds from claim until the last coin has landed and the hold has passed.</summary>
        public float ClaimDuration =>
            burstDuration + (coinCount - 1) * flightStagger + flightDuration + holdAfterLastArrival;
    }
}
