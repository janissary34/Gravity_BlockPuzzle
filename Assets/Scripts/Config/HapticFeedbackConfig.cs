using System;
using Solo.MOST_IN_ONE;
using UnityEngine;

namespace GravityPuzzle.Config
{
    [CreateAssetMenu(fileName = "HapticFeedbackConfig", menuName = "Gravity Puzzle/Config/Haptic Feedback")]
    public sealed class HapticFeedbackConfig : ScriptableObject
    {
        /// <summary>
        /// One haptic cue. Plays a fixed MOST preset, or, with <see cref="UseCurve"/>, a short
        /// intensity/sharpness-tunable pulse (iOS Core Haptics / Android amplitude waveform).
        /// The preset <see cref="Type"/> is also the fallback when curves are unsupported.
        /// </summary>
        [Serializable]
        public sealed class Cue
        {
            [SerializeField] private bool enabled;
            [SerializeField] private MOST_HapticFeedback.HapticTypes type;
            [Tooltip("Play a tunable pulse instead of the fixed preset. Falls back to the preset where curves are unsupported.")]
            [SerializeField] private bool useCurve;
            [Tooltip("Pulse length in milliseconds.")]
            [Min(10)] [SerializeField] private int curveDurationMilliseconds = 60;
            [Tooltip("Peak strength. 1 = strongest the device can do.")]
            [Range(0f, 1f)] [SerializeField] private float curveIntensity = 1f;
            [Tooltip("iOS only. 0 = soft and rounded, 1 = sharp and crisp.")]
            [Range(0f, 1f)] [SerializeField] private float curveSharpness = 0.6f;

            public bool Enabled => enabled;
            public MOST_HapticFeedback.HapticTypes Type => type;
            public bool UseCurve => useCurve;
            public int CurveDurationMilliseconds => curveDurationMilliseconds;
            public float CurveIntensity => curveIntensity;
            public float CurveSharpness => curveSharpness;
        }

        [Header("Global")]
        [Tooltip("Minimum time between any two haptics. A cue with higher priority than the last played one may bypass it.")]
        [Min(0)] [SerializeField] private int globalMinIntervalMilliseconds = 60;

        [Header("UI")]
        [SerializeField] private Cue pieceSelected = new Cue();
        [SerializeField] private Cue invalidDrop = new Cue();
        [SerializeField] private Cue validDrop = new Cue();
        [Min(0)] [SerializeField] private int invalidDropCooldownMilliseconds = 250;
        [Min(0)] [SerializeField] private int uiCooldownMilliseconds = 0;
        [SerializeField] private int uiPriority = 1;

        [Header("Booster Impacts")]
        [SerializeField] private Cue hammerImpact = new Cue();
        [SerializeField] private Cue bombDefused = new Cue();
        [SerializeField] private Cue rocketImpact = new Cue();
        [SerializeField] private Cue freezeActivated = new Cue();
        [Tooltip("Played when an expired bomb explodes.")]
        [SerializeField] private Cue bombExploded = new Cue();
        [Min(0)] [SerializeField] private int impactCooldownMilliseconds = 0;
        [SerializeField] private int impactPriority = 3;

        [Header("Shredder")]
        [Tooltip("Repeating tick played while at least one piece is being fed into the cutter.")]
        [SerializeField] private Cue shredderTick = new Cue();
        [Min(1)] [SerializeField] private int shredderTickIntervalMilliseconds = 90;
        [SerializeField] private int shredderTickPriority = 0;
        [SerializeField] private Cue shredderPieceCompleted = new Cue();
        [Min(0)] [SerializeField] private int shredderCompletionCooldownMilliseconds = 0;
        [SerializeField] private int shredderCompletionPriority = 2;
        [Header("Shredder Combo")]
        [Tooltip("Pieces completed within this gap of each other build a combo; a longer pause resets it.")]
        [Min(1)] [SerializeField] private int shredderComboResetMilliseconds = 2500;
        [Tooltip("Combo level at which the shredder cues reach their maximum intensity.")]
        [Min(1)] [SerializeField] private int shredderComboMaxLevel = 5;
        [Tooltip("Intensity the tick and completion pulses ramp up to at the max combo level. Each cue's own intensity is the starting point.")]
        [Range(0f, 1f)] [SerializeField] private float shredderComboMaxIntensity = 1f;

        [Header("Level Result")]
        [SerializeField] private Cue levelCompleted = new Cue();
        [SerializeField] private Cue levelFailed = new Cue();
        [Min(0)] [SerializeField] private int resultCooldownMilliseconds = 0;
        [SerializeField] private int resultPriority = 3;

        public int GlobalMinIntervalMilliseconds => globalMinIntervalMilliseconds;
        public Cue PieceSelected => pieceSelected;
        public Cue InvalidDrop => invalidDrop;
        public Cue ValidDrop => validDrop;
        public int InvalidDropCooldownMilliseconds => invalidDropCooldownMilliseconds;
        public int UiCooldownMilliseconds => uiCooldownMilliseconds;
        public int UiPriority => uiPriority;
        public Cue HammerImpact => hammerImpact;
        public Cue BombDefused => bombDefused;
        public Cue RocketImpact => rocketImpact;
        public Cue FreezeActivated => freezeActivated;
        public Cue BombExploded => bombExploded;
        public int ImpactCooldownMilliseconds => impactCooldownMilliseconds;
        public int ImpactPriority => impactPriority;
        public Cue ShredderTick => shredderTick;
        public int ShredderTickIntervalMilliseconds => shredderTickIntervalMilliseconds;
        public int ShredderTickPriority => shredderTickPriority;
        public Cue ShredderPieceCompleted => shredderPieceCompleted;
        public int ShredderCompletionCooldownMilliseconds => shredderCompletionCooldownMilliseconds;
        public int ShredderCompletionPriority => shredderCompletionPriority;
        public int ShredderComboResetMilliseconds => shredderComboResetMilliseconds;
        public int ShredderComboMaxLevel => shredderComboMaxLevel;
        public float ShredderComboMaxIntensity => shredderComboMaxIntensity;
        public Cue LevelCompleted => levelCompleted;
        public Cue LevelFailed => levelFailed;
        public int ResultCooldownMilliseconds => resultCooldownMilliseconds;
        public int ResultPriority => resultPriority;
    }
}
