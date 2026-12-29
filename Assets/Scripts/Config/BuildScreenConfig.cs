using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>Pace and motion of the screen that builds the structures. Its sounds are in SoundFeedbackConfig.</summary>
    [CreateAssetMenu(fileName = "BuildScreenConfig", menuName = "Gravity Puzzle/Config/Build Screen")]
    public sealed class BuildScreenConfig : ScriptableObject
    {
        [Header("Opening")]
        [Tooltip("The screen grows out of the medallion on Home this long. Zero opens it at once.")]
        [Min(0f)] [SerializeField] private float openDuration = .35f;
        [Tooltip("Size of the screen when it starts to grow.")]
        [Range(.01f, 1f)] [SerializeField] private float openStartScale = .35f;
        [SerializeField] private Ease openEase = Ease.OutCubic;
        [Tooltip("Part of the opening in which the screen fades in.")]
        [Range(.01f, 1f)] [SerializeField] private float openFadePart = .35f;

        [Header("Pace While Held")]
        [Tooltip("Blocks per second when the hold begins.")]
        [Min(.1f)] [SerializeField] private float startRate = 12f;
        [Tooltip("Blocks per second once the hold is at full speed.")]
        [Min(.1f)] [SerializeField] private float fullRate = 75f;
        [Min(0f)] [SerializeField] private float secondsToFullRate = 4f;

        [Header("Block Pile While Held")]
        [Tooltip("How far the pile dips while blocks leave it, in canvas units. It moves up and down only. Zero keeps it still.")]
        [Min(0f)] [SerializeField] private float pileDip = 5f;
        [Tooltip("One dip down and back up.")]
        [Min(.01f)] [SerializeField] private float pileDipDuration = .16f;

        [Header("Block Flight")]
        [Min(.01f)] [SerializeField] private float flightDuration = .3f;
        [Tooltip("How far the way bends up, in canvas units.")]
        [SerializeField] private float flightRise = 260f;
        [Tooltip("How far the way bends to either side, in canvas units.")]
        [Min(0f)] [SerializeField] private float flightSpread = 190f;
        [Tooltip("Degrees a block is turned when it leaves; it straightens on its way.")]
        [Min(0f)] [SerializeField] private float flightSpin = 260f;
        [Tooltip("Size of a block when it leaves the pile, in canvas units.")]
        [Min(1f)] [SerializeField] private float launchBlockSize = 74f;

        [Header("Landing")]
        [Min(.01f)] [SerializeField] private float landingPopDuration = .2f;
        [Tooltip("Extra size of a block at the moment it lands.")]
        [Min(0f)] [SerializeField] private float landingPopScale = .7f;
        [Range(0f, 1f)] [SerializeField] private float landingFlash = .75f;

        [Header("Finished Structure")]
        [Tooltip("From the last block's landing to the celebration.")]
        [Min(0f)] [SerializeField] private float celebrationDelay = .22f;
        [Min(0f)] [SerializeField] private float structurePunchScale = .1f;
        [Min(.01f)] [SerializeField] private float structurePunchDuration = .5f;
        [Min(.01f)] [SerializeField] private float shineDuration = .8f;
        [Min(.01f)] [SerializeField] private float sparkDuration = 1.1f;
        [Tooltip("Delay between the title, the reward and the button.")]
        [Min(0f)] [SerializeField] private float celebrationStagger = .28f;

        [Header("Leaving")]
        [Tooltip("From the landing of the player's last block until the screen closes by itself.")]
        [Min(0f)] [SerializeField] private float runOutDelay = .45f;
        [Tooltip("Taps beside the controls are ignored this long, so a double tap on Home does not close the screen again.")]
        [Min(0f)] [SerializeField] private float tapOutsideDelay = .4f;

        [Header("Shared")]
        [Min(.01f)] [SerializeField] private float popDuration = .3f;
        [SerializeField] private Ease popEase = Ease.OutBack;

        public float OpenDuration => openDuration;
        public float OpenStartScale => openStartScale;
        public Ease OpenEase => openEase;
        public float OpenFadePart => openFadePart;
        public float StartRate => startRate;
        public float FullRate => Mathf.Max(startRate, fullRate);
        public float SecondsToFullRate => secondsToFullRate;
        public float PileDip => pileDip;
        public float PileDipDuration => pileDipDuration;
        public float FlightDuration => flightDuration;
        public float FlightRise => flightRise;
        public float FlightSpread => flightSpread;
        public float FlightSpin => flightSpin;
        public float LaunchBlockSize => launchBlockSize;
        public float LandingPopDuration => landingPopDuration;
        public float LandingPopScale => landingPopScale;
        public float LandingFlash => landingFlash;
        public float CelebrationDelay => celebrationDelay;
        public float StructurePunchScale => structurePunchScale;
        public float StructurePunchDuration => structurePunchDuration;
        public float ShineDuration => shineDuration;
        public float SparkDuration => sparkDuration;
        public float CelebrationStagger => celebrationStagger;
        public float RunOutDelay => runOutDelay;
        public float TapOutsideDelay => tapOutsideDelay;
        public float PopDuration => popDuration;
        public Ease PopEase => popEase;
    }
}
