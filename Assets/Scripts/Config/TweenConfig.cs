using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    [CreateAssetMenu(fileName = "TweenConfig", menuName = "Gravity Puzzle/Config/Tween")]
    public sealed class TweenConfig : ScriptableObject
    {
        [Min(1)] [SerializeField] private int tweenCapacity = 200;
        [Min(1)] [SerializeField] private int sequenceCapacity = 125;
        [SerializeField] private float pieceMoveDuration = .12f;
        [SerializeField] private Ease pieceMoveEase = Ease.OutQuad;
        [Header("Grid Fall")]
        [Tooltip("Speed (world units/second) at which a resting piece starts falling inside the board under gravity.")]
        [Min(0f)] [SerializeField] private float gridFallStartUnitsPerSecond = 6f;
        [Tooltip("Speed (world units/second) at which a piece starts falling after it is released or space opens below it.")]
        [Min(0f)] [SerializeField] private float gridReleaseStartUnitsPerSecond = 6f;
        [Tooltip("Downward acceleration (world units/second^2) applied while a piece falls inside the board.")]
        [Min(.001f)] [SerializeField] private float gridFallAccelerationUnitsPerSecondSquared = 60f;
        [Tooltip("Terminal speed (world units/second) of a piece falling inside the board.")]
        [Min(.001f)] [SerializeField] private float gridFallMaxUnitsPerSecond = 25f;
        [SerializeField] private float shredDuration = .3f;
        [SerializeField] private Ease shredEase = Ease.InQuad;

        [Header("Ice Presentation")]
        [Min(.001f)] [SerializeField] private float iceReleaseDuration = .2f;

        [Header("Progress Presentation")]
        [Min(.001f)] [SerializeField] private float progressSliderFillDuration = .12f;
        [SerializeField] private Ease progressSliderFillEase = Ease.OutQuad;
        [Min(.001f)] [SerializeField] private float progressVoxelFlightDuration = .55f;
        [SerializeField] private Ease progressVoxelFlightEase = Ease.InOutSine;
        [Min(0f)] [SerializeField] private float progressVoxelRotationRange = 160f;
        [Min(0f)] [SerializeField] private float progressVoxelCurveDropMultiplier = .8f;
        [Min(.001f)] [SerializeField] private float progressVoxelUiSize = .32f;
        [Tooltip("Maximum pooled UI grains shown for one logical progress burst. World-space particle bursts keep their authored particle count.")]
        [Min(1)] [SerializeField] private int progressVoxelUiBurstCount = 96;
        [Min(.001f)] [SerializeField] private float progressSliderPunchDuration = .12f;
        [SerializeField] private Vector3 progressSliderPunchScale = new Vector3(.045f, .045f, 0f);
        [Min(1)] [SerializeField] private int progressSliderPunchVibrato = 6;
        [Range(0f, 1f)] [SerializeField] private float progressSliderPunchElasticity = .5f;
        [Min(0f)] [SerializeField] private float progressSliderPulseCooldown = .09f;
        [Tooltip("Normalized progress points (0-1, ascending) where the bar plays its milestone punch and shine.")]
        [SerializeField] private float[] progressMilestones = { .25f, .5f, .75f };
        [SerializeField] private Vector3 progressMilestonePunchScale = new Vector3(.14f, .14f, 0f);
        [Min(.001f)] [SerializeField] private float progressMilestonePunchDuration = .28f;
        [Tooltip("Seconds the milestone shine takes to sweep across the filled part of the bar.")]
        [Min(.001f)] [SerializeField] private float progressMilestoneShineDuration = .45f;
        [Tooltip("Width of the shine band, as a fraction of the whole bar.")]
        [Min(.001f)] [SerializeField] private float progressMilestoneShineWidth = .12f;
        [Range(0f, 1f)] [SerializeField] private float progressMilestoneShineStrength = .85f;
        [Tooltip("Longest time the win panel waits for the final progress flights and slider fill after the board is cleared. It opens earlier when that presentation finishes first.")]
        [Min(0f)] [SerializeField] private float levelCompleteRevealMaxDelay = .3f;
        [Tooltip("Peak opacity of the white full-screen flash played when the board is cleared.")]
        [Range(0f, 1f)] [SerializeField] private float levelClearFlashPeakAlpha = .45f;
        [Min(.001f)] [SerializeField] private float levelClearFlashInDuration = .05f;
        [Min(.001f)] [SerializeField] private float levelClearFlashOutDuration = .3f;
        [SerializeField] private Ease levelClearFlashOutEase = Ease.OutQuad;

        [Header("Timer Booster Presentation")]
        [Min(.001f)] [SerializeField] private float timerEntranceDuration = .75f;
        [SerializeField] private Ease timerEntranceEase = Ease.OutCubic;
        [Min(.001f)] [SerializeField] private float timerFreezeFillDuration = .85f;
        [SerializeField] private Ease timerFreezeFillEase = Ease.OutQuart;
        [Min(.001f)] [SerializeField] private float timerFlyToTargetDuration = .5f;
        [SerializeField] private Ease timerFlyToTargetEase = Ease.InQuad;

        [Header("Hammer Booster Presentation")]
        [Min(.001f)] [SerializeField] private float hammerEntranceDuration = .35f;
        [SerializeField] private Ease hammerEntranceMoveEase = Ease.OutQuart;
        [SerializeField] private Ease hammerEntranceScaleEase = Ease.OutSine;
        [Min(.001f)] [SerializeField] private float hammerApproachDuration = .45f;
        [SerializeField] private Ease hammerApproachEase = Ease.OutSine;
        [Min(0f)] [SerializeField] private float hammerWindUpDelay = .1f;
        [Min(.001f)] [SerializeField] private float hammerStrikeDuration = .12f;
        [SerializeField] private Ease hammerStrikeEase = Ease.InQuad;
        [Min(.001f)] [SerializeField] private float hammerExitDuration = .2f;
        [SerializeField] private Ease hammerExitEase = Ease.OutSine;
        [SerializeField] private Ease hammerExitScaleEase = Ease.InBack;
        [Min(.001f)] [SerializeField] private float hammerCameraShakeDuration = .15f;
        [Min(0f)] [SerializeField] private float hammerCameraShakeStrength = .12f;
        [Min(1)] [SerializeField] private int hammerCameraShakeVibrato = 18;
        [Min(0f)] [SerializeField] private float hammerCameraShakeRandomness = 90f;

        [Header("Bomb Defuse Presentation")]
        [Tooltip("Duration of the Hammer-only Bomb icon split and fade presentation.")]
        [Min(.001f)] [SerializeField] private float bombDefuseSplitDuration = .16f;
        [Tooltip("World-space horizontal distance each Bomb icon half travels while fading.")]
        [Min(0f)] [SerializeField] private float bombDefuseHalfSeparation = .12f;
        [SerializeField] private Ease bombDefuseSplitEase = Ease.OutQuad;
        [Tooltip("Duration the already-split Bomb icon halves remain visible while fading.")]
        [Min(.001f)] [SerializeField] private float bombDefuseFadeDuration = .2f;
        [SerializeField] private Ease bombDefuseFadeEase = Ease.InQuad;

        [Header("Key / Lock Presentation")]
        [Tooltip("Seconds the Key icon takes to jump from its destroyed block to the centre of its Lock.")]
        [Min(.001f)] [SerializeField] private float keyFlightDuration = .6f;
        [Tooltip("World-space height of the Key icon's jump arc.")]
        [Min(0f)] [SerializeField] private float keyFlightArcHeight = 1.2f;
        [SerializeField] private Ease keyFlightEase = Ease.InOutSine;
        [Tooltip("Seconds the arrived Key takes to slide its bit in behind the Lock icon.")]
        [Min(.001f)] [SerializeField] private float keyInsertDuration = .12f;
        [SerializeField] private Ease keyInsertEase = Ease.OutQuad;
        [Tooltip("Where the inserted Key's tip stops, as a fraction of the Lock icon's half width from its centre (0 = centre, 1 = far edge). Keep below 1 so the tip stays hidden.")]
        [Range(-1f, 1f)] [SerializeField] private float keyInsertedTipOffset = .2f;
        [Tooltip("Keyhole height relative to the Lock icon centre, as a fraction of the icon height (negative = below).")]
        [Range(-.5f, .5f)] [SerializeField] private float keyholeHeightOffset = -.1f;
        [Tooltip("Seconds the arrived Key turns inside the Lock before the Lock fades out.")]
        [Min(.001f)] [SerializeField] private float keyTurnDuration = .35f;
        [Tooltip("Degrees the arrived, horizontal Key turns about its own long axis, like a key in a keyhole.")]
        [SerializeField] private float keyTurnAngle = 180f;
        [SerializeField] private Ease keyTurnEase = Ease.InOutSine;
        [Tooltip("Seconds the Lock and its turned Key fade out after the Key opens the Lock.")]
        [Min(.001f)] [SerializeField] private float lockUnlockFadeDuration = .25f;
        [SerializeField] private Ease lockUnlockFadeEase = Ease.InQuad;
        [Tooltip("Seconds Hammer-broken Key/Lock icons and cut Scissor/Rope icons grow and fade.")]
        [Min(.001f)] [SerializeField] private float lockBreakDuration = .28f;
        [Tooltip("Scale multiplier the broken Lock and Key icons reach while fading.")]
        [Min(1f)] [SerializeField] private float lockBreakScale = 1.45f;
        [SerializeField] private Ease lockBreakEase = Ease.OutQuad;

        [Header("Scissor / Rope Presentation")]
        [Tooltip("Degrees each blade of an arrived Scissor first opens wider before it snips.")]
        [Min(0f)] [SerializeField] private float scissorSnipOpenAngle = 8f;
        [Tooltip("Seconds the arrived Scissor takes to open wider.")]
        [Min(.001f)] [SerializeField] private float scissorSnipOpenDuration = .08f;
        [Tooltip("Degrees each blade turns from its resting pose to closed. The rope is cut when the blades close.")]
        [Min(0f)] [SerializeField] private float scissorSnipCloseAngle = 24f;
        [Tooltip("Seconds the arrived Scissor takes to close its blades.")]
        [Min(.001f)] [SerializeField] private float scissorSnipCloseDuration = .1f;
        [SerializeField] private Ease scissorSnipEase = Ease.InQuad;

        [Header("Rocket Booster Presentation")]
        [Min(.001f)] [SerializeField] private float rocketEntranceDuration = .75f;
        [SerializeField] private Ease rocketEntranceEase = Ease.OutCubic;
        [Min(0f)] [SerializeField] private float rocketTargetPauseDuration = 1f;
        [Min(.001f)] [SerializeField] private float rocketLaunchDuration = .55f;
        [SerializeField] private Ease rocketLaunchEase = Ease.InQuad;

        [Header("Button Presentation")]
        [Min(.001f)] [SerializeField] private float buttonPressDuration = .1f;
        [SerializeField] private Ease buttonPressEase = Ease.OutQuad;
        [Min(.001f)] [SerializeField] private float buttonReleaseDuration = .25f;
        [SerializeField] private Ease buttonReleaseEase = Ease.OutBack;

        [Header("Modal Panel Presentation")]
        [Min(.001f)] [SerializeField] private float modalPanelRevealDuration = .32f;
        [Min(.001f)] [SerializeField] private float modalPanelRevealStartScale = .68f;
        [SerializeField] private Ease modalPanelRevealEase = Ease.OutBack;
        [Min(0f)] [SerializeField] private float modalPanelSequenceDelay = .1f;
        [Min(.001f)] [SerializeField] private float keepOnPlayingSlideDuration = .42f;
        [Min(0f)] [SerializeField] private float keepOnPlayingTopOffset = 1200f;
        [SerializeField] private Ease keepOnPlayingSlideEase = Ease.OutCubic;

        [Header("Timer Freeze Presentation")]
        [Min(0f)] [SerializeField] private float timerCenterPauseDuration = 1f;
        [Min(.001f)] [SerializeField] private float timerUrgencyFadeInDuration = .45f;
        [SerializeField] private Ease timerUrgencyFadeInEase = Ease.OutSine;
        [Min(.001f)] [SerializeField] private float timerUrgencyFadeOutDuration = .45f;
        [SerializeField] private Ease timerUrgencyFadeOutEase = Ease.InSine;

        [Min(.001f)] [SerializeField] private float timerImpactDuration = .42f;
        [SerializeField] private Ease timerImpactScaleEase = Ease.OutQuad;
        [Min(0f)] [SerializeField] private float timerImpactStartScale = .22f;
        [Range(0f, 1f)] [SerializeField] private float timerImpactFadeInFraction = .22f;
        [Range(0f, 1f)] [SerializeField] private float timerImpactScaleFraction = .55f;
        [Range(0f, 1f)] [SerializeField] private float timerImpactFadeOutFraction = .45f;
        [Min(.001f)] [SerializeField] private float timerFreezeGlowFadeInDuration = .25f;
        [SerializeField] private Ease timerFreezeGlowFadeInEase = Ease.OutSine;
        [Min(.001f)] [SerializeField] private float timerFreezeGlowFadeOutDuration = .35f;
        [SerializeField] private Ease timerFreezeGlowFadeOutEase = Ease.InSine;

        [Header("Red Vignette Presentation")]
        [Min(.001f)] [SerializeField] private float timerUrgencyFrameRevealDuration = 1.1f;
        [Min(1f)] [SerializeField] private float timerUrgencyFrameStartScale = 1.35f;
        [SerializeField] private Ease timerUrgencyFrameRevealEase = Ease.OutSine;

        [Header("Timer Countdown Urgency Presentation")]
        [Min(.001f)] [SerializeField] private float timerUrgencyTextPulseHalfDuration = .3f;
        [Min(0f)] [SerializeField] private float timerUrgencyTextPulseWaitDuration = .5f;
        [Min(1f)] [SerializeField] private float timerUrgencyTextPulseScale = 1.1f;
        [SerializeField] private Ease timerUrgencyTextPulseEase = Ease.InOutSine;

        [Header("Freeze FX Presentation")]
        [Tooltip("Target localScale multiplier applied to timer_obj while it flies toward the timer display.")]
        [Min(0f)] [SerializeField] private float timerFlightScaleTarget = .60f;
        [Tooltip("FreezeImpactImage starting scale (before burst).")]
        [Min(0f)] [SerializeField] private float freezeImpactStartScale = .40f;
        [Tooltip("FreezeImpactImage peak scale at burst apex.")]
        [Min(0f)] [SerializeField] private float freezeImpactPeakScale = 1.40f;
        [Tooltip("Full period of one TimerGlow alpha+scale pulse loop.")]
        [Min(.001f)] [SerializeField] private float freezeGlowPulseDuration = 1.50f;
        [Tooltip("TimerGlow alpha at the trough of the pulse.")]
        [Range(0f, 1f)] [SerializeField] private float freezeGlowPulseMinAlpha = .65f;
        [Tooltip("TimerGlow alpha at the peak of the pulse.")]
        [Range(0f, 1f)] [SerializeField] private float freezeGlowPulseMaxAlpha = .85f;
        [Tooltip("FreezeTimerIndicator fade-in duration.")]
        [Min(.001f)] [SerializeField] private float freezeIndicatorFadeDuration = .25f;
        [Tooltip("Atmosphere elements (Glow/FrostBorder/EdgeGlow/Vignette) fade-in duration.")]
        [Min(.001f)] [SerializeField] private float freezeAtmoFadeInDuration = .28f;
        [Tooltip("Atmosphere elements fade-out duration during expiration.")]
        [Min(.001f)] [SerializeField] private float freezeAtmoFadeOutDuration = .70f;

        public int TweenCapacity => tweenCapacity;
        public int SequenceCapacity => sequenceCapacity;
        public float PieceMoveDuration => pieceMoveDuration;
        public Ease PieceMoveEase => pieceMoveEase;
        public float GridFallStartSpeed => Mathf.Min(gridFallStartUnitsPerSecond, gridFallMaxUnitsPerSecond);
        public float GridReleaseStartSpeed => Mathf.Min(gridReleaseStartUnitsPerSecond, gridFallMaxUnitsPerSecond);

        /// <summary>Time to travel <paramref name="distance"/> from <paramref name="startSpeed"/> under the grid-fall acceleration and terminal speed.</summary>
        public float GetGridFallDuration(float distance, float startSpeed)
        {
            if (distance <= 0f)
                return 0f;

            float v0 = Mathf.Clamp(startSpeed, 0f, gridFallMaxUnitsPerSecond);
            float accelerationTime = (gridFallMaxUnitsPerSecond - v0) / gridFallAccelerationUnitsPerSecondSquared;
            float accelerationDistance = v0 * accelerationTime +
                .5f * gridFallAccelerationUnitsPerSecondSquared * accelerationTime * accelerationTime;
            if (distance >= accelerationDistance)
                return accelerationTime + (distance - accelerationDistance) / gridFallMaxUnitsPerSecond;

            return (Mathf.Sqrt(v0 * v0 + 2f * gridFallAccelerationUnitsPerSecondSquared * distance) - v0) /
                gridFallAccelerationUnitsPerSecondSquared;
        }

        /// <summary>Distance travelled after <paramref name="elapsed"/> seconds of a grid fall that began at <paramref name="startSpeed"/>.</summary>
        public float GetGridFallDistance(float elapsed, float startSpeed)
        {
            float v0 = Mathf.Clamp(startSpeed, 0f, gridFallMaxUnitsPerSecond);
            float accelerationTime = (gridFallMaxUnitsPerSecond - v0) / gridFallAccelerationUnitsPerSecondSquared;
            float acceleratingTime = Mathf.Min(elapsed, accelerationTime);
            float distance = v0 * acceleratingTime +
                .5f * gridFallAccelerationUnitsPerSecondSquared * acceleratingTime * acceleratingTime;
            return distance + Mathf.Max(0f, elapsed - accelerationTime) * gridFallMaxUnitsPerSecond;
        }

        /// <summary>Speed after <paramref name="elapsed"/> seconds of a grid fall that began at <paramref name="startSpeed"/>.</summary>
        public float GetGridFallSpeed(float elapsed, float startSpeed)
        {
            float v0 = Mathf.Clamp(startSpeed, 0f, gridFallMaxUnitsPerSecond);
            return Mathf.Min(gridFallMaxUnitsPerSecond, v0 + gridFallAccelerationUnitsPerSecondSquared * elapsed);
        }

        public float ShredDuration => shredDuration;
        public Ease ShredEase => shredEase;
        public float IceReleaseDuration => iceReleaseDuration;
        public float ProgressSliderFillDuration => progressSliderFillDuration;
        public Ease ProgressSliderFillEase => progressSliderFillEase;
        public float ProgressVoxelFlightDuration => progressVoxelFlightDuration;
        public Ease ProgressVoxelFlightEase => progressVoxelFlightEase;
        public float ProgressVoxelRotationRange => progressVoxelRotationRange;
        public float ProgressVoxelCurveDropMultiplier => progressVoxelCurveDropMultiplier;
        public float ProgressVoxelUiSize => progressVoxelUiSize;
        public int ProgressVoxelUiBurstCount => Mathf.Max(1, progressVoxelUiBurstCount);
        public float ProgressSliderPunchDuration => progressSliderPunchDuration;
        public Vector3 ProgressSliderPunchScale => progressSliderPunchScale;
        public int ProgressSliderPunchVibrato => progressSliderPunchVibrato;
        public float ProgressSliderPunchElasticity => progressSliderPunchElasticity;
        public float ProgressSliderPulseCooldown => progressSliderPulseCooldown;
        public float[] ProgressMilestones => progressMilestones;
        public Vector3 ProgressMilestonePunchScale => progressMilestonePunchScale;
        public float ProgressMilestonePunchDuration => progressMilestonePunchDuration;
        public float ProgressMilestoneShineDuration => progressMilestoneShineDuration;
        public float ProgressMilestoneShineWidth => progressMilestoneShineWidth;
        public float ProgressMilestoneShineStrength => progressMilestoneShineStrength;
        public float LevelCompleteRevealMaxDelay => levelCompleteRevealMaxDelay;
        public float LevelClearFlashPeakAlpha => levelClearFlashPeakAlpha;
        public float LevelClearFlashInDuration => levelClearFlashInDuration;
        public float LevelClearFlashOutDuration => levelClearFlashOutDuration;
        public Ease LevelClearFlashOutEase => levelClearFlashOutEase;
        public float TimerEntranceDuration => timerEntranceDuration;
        public Ease TimerEntranceEase => timerEntranceEase;
        public float TimerFreezeFillDuration => timerFreezeFillDuration;
        public Ease TimerFreezeFillEase => timerFreezeFillEase;
        public float TimerFlyToTargetDuration => timerFlyToTargetDuration;
        public Ease TimerFlyToTargetEase => timerFlyToTargetEase;
        public float HammerEntranceDuration => hammerEntranceDuration;
        public Ease HammerEntranceMoveEase => hammerEntranceMoveEase;
        public Ease HammerEntranceScaleEase => hammerEntranceScaleEase;
        public float HammerApproachDuration => hammerApproachDuration;
        public Ease HammerApproachEase => hammerApproachEase;
        public float HammerWindUpDelay => hammerWindUpDelay;
        public float HammerStrikeDuration => hammerStrikeDuration;
        public Ease HammerStrikeEase => hammerStrikeEase;
        public float HammerExitDuration => hammerExitDuration;
        public Ease HammerExitEase => hammerExitEase;
        public Ease HammerExitScaleEase => hammerExitScaleEase;
        public float HammerCameraShakeDuration => hammerCameraShakeDuration;
        public float HammerCameraShakeStrength => hammerCameraShakeStrength;
        public int HammerCameraShakeVibrato => hammerCameraShakeVibrato;
        public float HammerCameraShakeRandomness => hammerCameraShakeRandomness;
        public float BombDefuseSplitDuration => bombDefuseSplitDuration;
        public float BombDefuseHalfSeparation => bombDefuseHalfSeparation;
        public Ease BombDefuseSplitEase => bombDefuseSplitEase;
        public float BombDefuseFadeDuration => bombDefuseFadeDuration;
        public Ease BombDefuseFadeEase => bombDefuseFadeEase;
        public float KeyFlightDuration => keyFlightDuration;
        public float KeyFlightArcHeight => keyFlightArcHeight;
        public Ease KeyFlightEase => keyFlightEase;
        public float KeyTurnDuration => keyTurnDuration;
        public float KeyInsertDuration => keyInsertDuration;
        public Ease KeyInsertEase => keyInsertEase;
        public float KeyInsertedTipOffset => keyInsertedTipOffset;
        public float KeyholeHeightOffset => keyholeHeightOffset;
        public float KeyTurnAngle => keyTurnAngle;
        public Ease KeyTurnEase => keyTurnEase;
        public float LockUnlockFadeDuration => lockUnlockFadeDuration;
        public Ease LockUnlockFadeEase => lockUnlockFadeEase;
        public float LockBreakDuration => lockBreakDuration;
        public float LockBreakScale => lockBreakScale;
        public Ease LockBreakEase => lockBreakEase;
        public float ScissorSnipOpenAngle => scissorSnipOpenAngle;
        public float ScissorSnipOpenDuration => scissorSnipOpenDuration;
        public float ScissorSnipCloseAngle => scissorSnipCloseAngle;
        public float ScissorSnipCloseDuration => scissorSnipCloseDuration;
        public Ease ScissorSnipEase => scissorSnipEase;
        public float RocketEntranceDuration => rocketEntranceDuration;
        public Ease RocketEntranceEase => rocketEntranceEase;
        public float RocketTargetPauseDuration => rocketTargetPauseDuration;
        public float RocketLaunchDuration => rocketLaunchDuration;
        public Ease RocketLaunchEase => rocketLaunchEase;
        public float ButtonPressDuration => buttonPressDuration;
        public Ease ButtonPressEase => buttonPressEase;
        public float ButtonReleaseDuration => buttonReleaseDuration;
        public Ease ButtonReleaseEase => buttonReleaseEase;
        public float ModalPanelRevealDuration => modalPanelRevealDuration;
        public float ModalPanelRevealStartScale => modalPanelRevealStartScale;
        public Ease ModalPanelRevealEase => modalPanelRevealEase;
        public float ModalPanelSequenceDelay => modalPanelSequenceDelay;
        public float KeepOnPlayingSlideDuration => keepOnPlayingSlideDuration;
        public float KeepOnPlayingTopOffset => keepOnPlayingTopOffset;
        public Ease KeepOnPlayingSlideEase => keepOnPlayingSlideEase;
        public float TimerCenterPauseDuration => timerCenterPauseDuration;
        public float TimerUrgencyFadeInDuration => timerUrgencyFadeInDuration;
        public Ease TimerUrgencyFadeInEase => timerUrgencyFadeInEase;
        public float TimerUrgencyFadeOutDuration => timerUrgencyFadeOutDuration;
        public Ease TimerUrgencyFadeOutEase => timerUrgencyFadeOutEase;
        public float TimerUrgencyFrameRevealDuration => timerUrgencyFrameRevealDuration;
        public float TimerUrgencyFrameStartScale => timerUrgencyFrameStartScale;
        public Ease TimerUrgencyFrameRevealEase => timerUrgencyFrameRevealEase;
        public float TimerUrgencyTextPulseHalfDuration => timerUrgencyTextPulseHalfDuration;
        public float TimerUrgencyTextPulseWaitDuration => timerUrgencyTextPulseWaitDuration;
        public float TimerUrgencyTextPulseScale => timerUrgencyTextPulseScale;
        public Ease TimerUrgencyTextPulseEase => timerUrgencyTextPulseEase;
        public float TimerImpactDuration => timerImpactDuration;
        public Ease TimerImpactScaleEase => timerImpactScaleEase;
        public float TimerImpactStartScale => timerImpactStartScale;
        public float TimerImpactFadeInFraction => timerImpactFadeInFraction;
        public float TimerImpactScaleFraction => timerImpactScaleFraction;
        public float TimerImpactFadeOutFraction => timerImpactFadeOutFraction;
        public float TimerFreezeGlowFadeInDuration => timerFreezeGlowFadeInDuration;
        public Ease TimerFreezeGlowFadeInEase => timerFreezeGlowFadeInEase;
        public float TimerFreezeGlowFadeOutDuration => timerFreezeGlowFadeOutDuration;
        public Ease TimerFreezeGlowFadeOutEase => timerFreezeGlowFadeOutEase;
        public float TimerFlightScaleTarget => timerFlightScaleTarget;
        public float FreezeImpactStartScale => freezeImpactStartScale;
        public float FreezeImpactPeakScale => freezeImpactPeakScale;
        public float FreezeGlowPulseDuration => freezeGlowPulseDuration;
        public float FreezeGlowPulseMinAlpha => freezeGlowPulseMinAlpha;
        public float FreezeGlowPulseMaxAlpha => freezeGlowPulseMaxAlpha;
        public float FreezeIndicatorFadeDuration => freezeIndicatorFadeDuration;
        public float FreezeAtmoFadeInDuration => freezeAtmoFadeInDuration;
        public float FreezeAtmoFadeOutDuration => freezeAtmoFadeOutDuration;
    }
}
