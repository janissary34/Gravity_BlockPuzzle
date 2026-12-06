using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Tuning for the win reward presentation: the panel amount counts up, coins
    /// burst from the panel icon and fly to the HUD coin counter, which ticks up
    /// and punches on every arrival.
    /// </summary>
    [CreateAssetMenu(fileName = "CoinRewardPresentationConfig", menuName = "Gravity Puzzle/Config/Coin Reward Presentation")]
    public sealed class CoinRewardPresentationConfig : ScriptableObject
    {
        [Header("Panel Count-Up")]
        [Tooltip("Wait after the win panel opens before the amount starts counting (lets the panel reveal finish).")]
        [Min(0f)] [SerializeField] private float countDelay = .35f;
        [Min(.001f)] [SerializeField] private float countDuration = .6f;
        [SerializeField] private Ease countEase = Ease.OutQuad;

        [Header("Flying Coins")]
        [Tooltip("Flying coin images prewarmed and launched per win.")]
        [Min(1)] [SerializeField] private int coinCount = 8;
        [Tooltip("Radius, in flight-layer units (canvas pixels), of the burst around the panel coin icon.")]
        [Min(0f)] [SerializeField] private float burstRadius = 90f;
        [Min(.001f)] [SerializeField] private float burstDuration = .2f;
        [SerializeField] private Ease burstEase = Ease.OutQuad;
        [Min(.001f)] [SerializeField] private float flightDuration = .55f;
        [SerializeField] private Ease flightEase = Ease.InQuad;
        [Tooltip("Delay between consecutive coins leaving the burst.")]
        [Min(0f)] [SerializeField] private float flightStagger = .06f;
        [Tooltip("Scale of a coin when it reaches the HUD icon.")]
        [Min(0f)] [SerializeField] private float arrivalScale = .7f;

        [Header("HUD Counter")]
        [Tooltip("Extra scale added by the punch on each coin arrival.")]
        [Min(0f)] [SerializeField] private float hudPunchScale = .18f;
        [Min(.001f)] [SerializeField] private float hudPunchDuration = .18f;

        public float CountDelay => countDelay;
        public float CountDuration => countDuration;
        public Ease CountEase => countEase;
        public int CoinCount => coinCount;
        public float BurstRadius => burstRadius;
        public float BurstDuration => burstDuration;
        public Ease BurstEase => burstEase;
        public float FlightDuration => flightDuration;
        public Ease FlightEase => flightEase;
        public float FlightStagger => flightStagger;
        public float ArrivalScale => arrivalScale;
        public float HudPunchScale => hudPunchScale;
        public float HudPunchDuration => hudPunchDuration;
    }
}
