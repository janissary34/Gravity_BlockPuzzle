using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>What a Rocket does to the piece it reaches.</summary>
    public enum RocketPieceEffect
    {
        CarryAway = 0,
        Impact = 1
    }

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
        [Tooltip("Extra scale of the punch the ice counter plays each time it counts down.")]
        [Min(0f)] [SerializeField] private float iceCounterPunchScale = .35f;
        [Min(.01f)] [SerializeField] private float iceCounterPunchDuration = .22f;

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
        [Tooltip("Shortest time the cleared board stays in view before the win panel opens.")]
        [Min(0f)] [SerializeField] private float levelCompleteHoldSeconds = .75f;

        [Header("Timer Booster Presentation")]
        [Min(.001f)] [SerializeField] private float timerEntranceDuration = .75f;
        [SerializeField] private Ease timerEntranceEase = Ease.OutCubic;
        [Min(.001f)] [SerializeField] private float timerFreezeFillDuration = .85f;
        [SerializeField] private Ease timerFreezeFillEase = Ease.OutQuart;
        [Min(.001f)] [SerializeField] private float timerFlyToTargetDuration = .5f;
        [SerializeField] private Ease timerFlyToTargetEase = Ease.InQuad;

        [Header("Booster Particles")]
        [Tooltip("Hammer shards, Rocket shards and Rocket smoke. Leave empty to play the boosters without them.")]
        [SerializeField] private BoosterVfxConfig boosterVfxConfig;

        [Header("Fail Panel")]
        [SerializeField] private FailPanelConfig failPanelConfig;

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

        [Header("Bomb Urgency Presentation")]
        [Tooltip("Remaining whole seconds at or below which an armed bomb pulses red/orange with an accelerating fuse glow.")]
        [Min(1)] [SerializeField] private int bombUrgencyThresholdSeconds = 10;
        [Tooltip("Half-beat duration (seconds) of the bomb pulse when urgency first begins at the threshold.")]
        [Min(.05f)] [SerializeField] private float bombUrgencyBaseHalfPulseDuration = .45f;
        [Tooltip("Playback speed multiplier reached when 1 second remains (higher = faster panic pulse).")]
        [Min(1f)] [SerializeField] private float bombUrgencyMaxSpeedMultiplier = 3f;
        [Tooltip("Scale multiplier applied to the Bomb overlay icon at the peak of each urgency beat.")]
        [Min(1f)] [SerializeField] private float bombUrgencyOverlayScaleMultiplier = 1.14f;
        [Tooltip("Red-orange colour the Bomb icon pulses toward during urgency.")]
        [SerializeField] private Color bombUrgencyPulseColor = new Color(1f, .34f, .12f, 1f);
        [Tooltip("How strongly the underlying Bomb block tint shifts toward the urgency colour on each beat.")]
        [Range(0f, 1f)] [SerializeField] private float bombUrgencyBlockTintStrength = 0f;
        [Tooltip("Warm glow colour used by the accelerating fuse glow slot.")]
        [SerializeField] private Color bombUrgencyFuseGlowColor = new Color(1f, .58f, .14f, .85f);
        [Tooltip("Scale multiplier reached by the fuse glow at the peak of each flicker.")]
        [Min(1f)] [SerializeField] private float bombUrgencyFuseGlowScaleMultiplier = 1.32f;
        [Tooltip("Speed multiplier of the fuse glow flicker relative to the main bomb pulse.")]
        [Min(1f)] [SerializeField] private float bombUrgencyFuseFlickerSpeedMultiplier = 2f;
        [Tooltip("Target colour of the Bomb countdown text as it approaches 1 second.")]
        [SerializeField] private Color bombUrgencyCounterColor = new Color(1f, .26f, .12f, 1f);
        [Tooltip("Extra scale punch played by the Bomb countdown text each time it ticks down during urgency.")]
        [Min(0f)] [SerializeField] private float bombUrgencyCounterPunchScale = .28f;
        [Min(.01f)] [SerializeField] private float bombUrgencyCounterPunchDuration = .2f;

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
        [Tooltip("Seconds before take-off at which a combined block's springs snap. The launch cue drowns the much quieter snap cue when they start together.")]
        [Min(0f)] [SerializeField] private float rocketSpringBreakLead = .25f;
        [Min(.001f)] [SerializeField] private float rocketLaunchDuration = .55f;
        [SerializeField] private Ease rocketLaunchEase = Ease.InQuad;
        [Tooltip("Carry Away: the Rocket grabs the piece and flies off with it. Impact: it hits the piece, which shatters on the spot. Read at every use, so it can be switched while playing. A Box is always carried away.")]
        [SerializeField] private RocketPieceEffect rocketPieceEffect = RocketPieceEffect.Impact;
        [Tooltip("Impact only: seconds from the screen bottom to the hit.")]
        [Min(.001f)] [SerializeField] private float rocketImpactFlightDuration = 1.7f;
        [Tooltip("Impact only: an accelerating ease keeps the Rocket fastest at the hit.")]
        [SerializeField] private Ease rocketImpactFlightEase = Ease.InSine;
        [Tooltip("Impact only: part of the screen the first loop fills, in viewport units (0-1, origin bottom left).")]
        [SerializeField] private Rect rocketImpactTourArea = new Rect(.14f, .24f, .72f, .5f);
        [Tooltip("Impact only: turns flown around the board before the Rocket dives into the piece.")]
        [Min(.25f)] [SerializeField] private float rocketImpactTourLoops = 2f;
        [Tooltip("Impact only: the loops shrink to this radius around the piece before the dive (world units).")]
        [Min(.1f)] [SerializeField] private float rocketImpactLastLoopRadius = 1.6f;
        [Min(.001f)] [SerializeField] private float rocketImpactShakeDuration = .15f;
        [Min(0f)] [SerializeField] private float rocketImpactShakeStrength = .1f;
        [Min(1)] [SerializeField] private int rocketImpactShakeVibrato = 18;
        [Min(0f)] [SerializeField] private float rocketImpactShakeRandomness = 90f;

        [Header("Button Presentation")]
        [Min(.001f)] [SerializeField] private float buttonPressDuration = .1f;
        [SerializeField] private Ease buttonPressEase = Ease.OutQuad;
        [Min(.001f)] [SerializeField] private float buttonReleaseDuration = .25f;
        [SerializeField] private Ease buttonReleaseEase = Ease.OutBack;

        [Header("Modal Panel Presentation")]
        [Min(.001f)] [SerializeField] private float modalPanelRevealDuration = .24f;
        [Min(.001f)] [SerializeField] private float modalPanelRevealStartScale = .68f;
        [SerializeField] private Ease modalPanelRevealEase = Ease.OutBack;
        [Min(0f)] [SerializeField] private float modalPanelSequenceDelay = .06f;
        [Min(.001f)] [SerializeField] private float keepOnPlayingSlideDuration = .42f;
        [Min(0f)] [SerializeField] private float keepOnPlayingTopOffset = 1200f;
        [SerializeField] private Ease keepOnPlayingSlideEase = Ease.OutCubic;
        [Tooltip("Seconds a panel takes to shrink away when it closes back to the board. 0 closes it at once.")]
        [Min(0f)] [SerializeField] private float modalPanelExitDuration = .18f;
        [SerializeField] private Ease modalPanelExitEase = Ease.InBack;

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

        [Header("Time Expired Moment")]
        [Tooltip("Seconds between the timer reaching zero and the continue panel, while the wheels stop and the board darkens.")]
        [Min(0f)] [SerializeField] private float timeExpiredHoldSeconds = .9f;
        [Tooltip("Seconds the shredder wheels take to run down.")]
        [Min(.01f)] [SerializeField] private float timeExpiredWheelStopSeconds = .7f;
        [Range(0f, 1f)] [SerializeField] private float timeExpiredBoardDimAlpha = .4f;
        [Min(.01f)] [SerializeField] private float timeExpiredBoardDimSeconds = .5f;

        [Header("Added Time Presentation")]
        [Tooltip("Delay before the counter rolls up, so the closing panel is out of the way.")]
        [Min(0f)] [SerializeField] private float addedTimeDelay = .15f;
        [Min(.01f)] [SerializeField] private float addedTimeRollDuration = .8f;
        [Tooltip("Where the '+60' label starts, relative to the timer text (canvas units).")]
        [SerializeField] private Vector2 addedTimeLabelStartOffset = new Vector2(0f, -120f);
        [SerializeField] private Color addedTimeLabelColor = new Color(.2f, .85f, .3f, 1f);
        [Min(1f)] [SerializeField] private float addedTimeTextPunchScale = 1.25f;

        [Header("Booster Count Presentation")]
        [Tooltip("Extra scale of the punch the booster count plays when it changes.")]
        [Min(0f)] [SerializeField] private float boosterCountPunchScale = .45f;
        [Min(.01f)] [SerializeField] private float boosterCountPunchDuration = .3f;

        [Header("Difficulty Tag Presentation")]
        [Tooltip("Delay after the level is built, so the loading circle has opened.")]
        [Min(0f)] [SerializeField] private float difficultyTagDelay = .55f;
        [Min(.01f)] [SerializeField] private float difficultyTagPopDuration = .4f;
        [SerializeField] private Ease difficultyTagPopEase = Ease.OutBack;
        [Tooltip("UI material that draws the light sweep across the tag. No sweep when empty.")]
        [SerializeField] private Material difficultyTagShineMaterial;
        [Min(.01f)] [SerializeField] private float difficultyTagShineDuration = .55f;
        [Range(0f, 1f)] [SerializeField] private float difficultyTagShineStrength = .75f;

        [Header("Level Entrance Presentation")]
        [Tooltip("Delay step (seconds) between consecutive bottom-to-top pieces when a level opens.")]
        [Min(0f)] [SerializeField] private float levelEntranceStaggerDelay = .018f;
        [Tooltip("Scale-in duration (seconds) for each piece during the level-opening stagger.")]
        [Min(.01f)] [SerializeField] private float levelEntrancePieceDuration = .18f;
        [Tooltip("Initial visual scale of each piece before its staggered entrance starts.")]
        [Range(0f, 1f)] [SerializeField] private float levelEntranceStartScale = 0f;
        [SerializeField] private Ease levelEntranceEase = Ease.OutBack;

        [Header("Idle Hint Presentation")]
        [Tooltip("Inclusive 1-based level threshold for early-level idle hint timing (e.g. Levels 1-5).")]
        [Min(1)] [SerializeField] private int earlyLevelThreshold = 5;
        [Tooltip("Inactivity seconds before highlighting on early levels (<= Early Level Threshold).")]
        [Min(1f)] [SerializeField] private float earlyLevelIdleDelay = 6f;
        [Tooltip("Inactivity seconds before highlighting on later levels (> Early Level Threshold).")]
        [Min(1f)] [SerializeField] private float standardLevelIdleDelay = 12f;
        [HideInInspector]
        [Min(1f)] [SerializeField] private float idleHintDelaySeconds = 8.5f;
        [Tooltip("Half-cycle duration (seconds) of the subtle breathing idle hint shimmer.")]
        [Min(.05f)] [SerializeField] private float idleHintPulseHalfDuration = .75f;
        [Tooltip("Subtle specular shimmer colour applied during an idle hint without recolouring the piece body.")]
        [SerializeField] private Color idleHintGlowColor = new Color(1f, .97f, .86f, 1f);
        [Tooltip("Strength of the subtle specular shimmer at the peak of the idle hint pulse.")]
        [Range(0f, 1f)] [SerializeField] private float idleHintTintStrength = .10f;
        [Tooltip("Subtle breathing scale multiplier applied to a hinted piece.")]
        [Min(1f)] [SerializeField] private float idleHintScaleMultiplier = 1.02f;
        [Tooltip("Subtle breathing scale multiplier applied to a hinted booster button when no board move exists.")]
        [Min(1f)] [SerializeField] private float idleHintButtonScaleMultiplier = 1.07f;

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

        [Header("Locked Tap Feedback")]
        [Tooltip("Seconds for each half (grow, shrink) of the outline-glow breath on linked Key/Scissor pieces when tapping a locked piece.")]
        [Min(.05f)] [SerializeField] private float lockedSourceHighlightHalfDuration = .3f;
        [Tooltip("Scale multiplier applied to the Ice counter text when tapping a frozen piece.")]
        [Min(1f)] [SerializeField] private float lockedIceCounterPulseScale = 1.08f;
        [Tooltip("Total duration (seconds) of the Ice counter pulse when tapping a frozen piece.")]
        [Min(.05f)] [SerializeField] private float lockedIceCounterPulseDuration = .5f;
        [Tooltip("Minimum seconds between repeated locked-piece tap feedback pulses.")]
        [Min(0f)] [SerializeField] private float lockedTapCooldownSeconds = .5f;

        [Header("Drag Exit Push")]
        [Tooltip("Fine cells of downward pointer push, while a held piece already rests on the board floor over an open shredder lane, after which the drag ends as a release so the piece enters the shredder.")]
        [Min(.5f)] [SerializeField] private float dragExitPushFineCells = 3f;

        [Header("Booster Targeting Polish")]
        [Tooltip("Seconds the booster targeting dimmer takes to fade out when targeting is cancelled or hidden.")]
        [Min(0f)] [SerializeField] private float boosterDimFadeOutDuration = .14f;
        [Tooltip("Scale multiplier applied to the hovered Rocket piece or Hammer cell outline under the pointer.")]
        [Min(1f)] [SerializeField] private float boosterHoverScaleMultiplier = 1.08f;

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
        public float IceCounterPunchScale => iceCounterPunchScale;
        public float IceCounterPunchDuration => iceCounterPunchDuration;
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
        public float LevelCompleteHoldSeconds => Mathf.Max(0f, levelCompleteHoldSeconds);
        public float TimerEntranceDuration => timerEntranceDuration;
        public Ease TimerEntranceEase => timerEntranceEase;
        public float TimerFreezeFillDuration => timerFreezeFillDuration;
        public Ease TimerFreezeFillEase => timerFreezeFillEase;
        public float TimerFlyToTargetDuration => timerFlyToTargetDuration;
        public Ease TimerFlyToTargetEase => timerFlyToTargetEase;
        public BoosterVfxConfig BoosterVfxConfig => boosterVfxConfig;
        public FailPanelConfig FailPanelConfig => failPanelConfig;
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
        public int BombUrgencyThresholdSeconds => Mathf.Max(1, bombUrgencyThresholdSeconds);
        public float BombUrgencyBaseHalfPulseDuration => Mathf.Max(.05f, bombUrgencyBaseHalfPulseDuration);
        public float BombUrgencyMaxSpeedMultiplier => Mathf.Max(1f, bombUrgencyMaxSpeedMultiplier);
        public float BombUrgencyOverlayScaleMultiplier => Mathf.Max(1f, bombUrgencyOverlayScaleMultiplier);
        public Color BombUrgencyPulseColor => bombUrgencyPulseColor;
        public float BombUrgencyBlockTintStrength => Mathf.Clamp01(bombUrgencyBlockTintStrength);
        public Color BombUrgencyFuseGlowColor => bombUrgencyFuseGlowColor;
        public float BombUrgencyFuseGlowScaleMultiplier => Mathf.Max(1f, bombUrgencyFuseGlowScaleMultiplier);
        public float BombUrgencyFuseFlickerSpeedMultiplier => Mathf.Max(1f, bombUrgencyFuseFlickerSpeedMultiplier);
        public Color BombUrgencyCounterColor => bombUrgencyCounterColor;
        public float BombUrgencyCounterPunchScale => Mathf.Max(0f, bombUrgencyCounterPunchScale);
        public float BombUrgencyCounterPunchDuration => Mathf.Max(.01f, bombUrgencyCounterPunchDuration);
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
        public float RocketSpringBreakLead => Mathf.Min(rocketSpringBreakLead, rocketTargetPauseDuration);
        public float RocketLaunchDuration => rocketLaunchDuration;
        public Ease RocketLaunchEase => rocketLaunchEase;
        public RocketPieceEffect RocketPieceEffect => rocketPieceEffect;
        public float RocketImpactFlightDuration => rocketImpactFlightDuration;
        public Ease RocketImpactFlightEase => rocketImpactFlightEase;
        public Rect RocketImpactTourArea => rocketImpactTourArea;
        public float RocketImpactTourLoops => rocketImpactTourLoops;
        public float RocketImpactLastLoopRadius => rocketImpactLastLoopRadius;
        public float RocketImpactShakeDuration => rocketImpactShakeDuration;
        public float RocketImpactShakeStrength => rocketImpactShakeStrength;
        public int RocketImpactShakeVibrato => rocketImpactShakeVibrato;
        public float RocketImpactShakeRandomness => rocketImpactShakeRandomness;
        public float ButtonPressDuration => buttonPressDuration;
        public Ease ButtonPressEase => buttonPressEase;
        public float ButtonReleaseDuration => buttonReleaseDuration;
        public Ease ButtonReleaseEase => buttonReleaseEase;
        public float ModalPanelRevealDuration => modalPanelRevealDuration;
        public float ModalPanelRevealStartScale => modalPanelRevealStartScale;
        public Ease ModalPanelRevealEase => modalPanelRevealEase;
        public float ModalPanelSequenceDelay => modalPanelSequenceDelay;
        public float ModalPanelExitDuration => Mathf.Max(0f, modalPanelExitDuration);
        public Ease ModalPanelExitEase => modalPanelExitEase;
        public float TimeExpiredHoldSeconds => Mathf.Max(0f, timeExpiredHoldSeconds);
        public float TimeExpiredWheelStopSeconds => Mathf.Max(.01f, timeExpiredWheelStopSeconds);
        public float TimeExpiredBoardDimAlpha => Mathf.Clamp01(timeExpiredBoardDimAlpha);
        public float TimeExpiredBoardDimSeconds => Mathf.Max(.01f, timeExpiredBoardDimSeconds);
        public float AddedTimeDelay => Mathf.Max(0f, addedTimeDelay);
        public float AddedTimeRollDuration => Mathf.Max(.01f, addedTimeRollDuration);
        public Vector2 AddedTimeLabelStartOffset => addedTimeLabelStartOffset;
        public Color AddedTimeLabelColor => addedTimeLabelColor;
        public float AddedTimeTextPunchScale => Mathf.Max(1f, addedTimeTextPunchScale);
        public float BoosterCountPunchScale => Mathf.Max(0f, boosterCountPunchScale);
        public float BoosterCountPunchDuration => Mathf.Max(.01f, boosterCountPunchDuration);
        public float DifficultyTagDelay => Mathf.Max(0f, difficultyTagDelay);
        public float DifficultyTagPopDuration => Mathf.Max(.01f, difficultyTagPopDuration);
        public Ease DifficultyTagPopEase => difficultyTagPopEase;
        public Material DifficultyTagShineMaterial => difficultyTagShineMaterial;
        public float DifficultyTagShineDuration => Mathf.Max(.01f, difficultyTagShineDuration);
        public float DifficultyTagShineStrength => Mathf.Clamp01(difficultyTagShineStrength);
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
        public float LevelEntranceStaggerDelay => Mathf.Max(0f, levelEntranceStaggerDelay);
        public float LevelEntrancePieceDuration => Mathf.Max(.01f, levelEntrancePieceDuration);
        public float LevelEntranceStartScale => Mathf.Clamp01(levelEntranceStartScale);
        public Ease LevelEntranceEase => levelEntranceEase;
        public int EarlyLevelThreshold => Mathf.Max(1, earlyLevelThreshold);
        public float EarlyLevelIdleDelay => Mathf.Max(1f, earlyLevelIdleDelay);
        public float StandardLevelIdleDelay => Mathf.Max(1f, standardLevelIdleDelay);
        public float IdleHintDelaySeconds => Mathf.Max(1f, idleHintDelaySeconds);

        public float GetIdleHintDelaySeconds(int levelNumber)
        {
            return levelNumber <= EarlyLevelThreshold
                ? EarlyLevelIdleDelay
                : StandardLevelIdleDelay;
        }
        public float IdleHintPulseHalfDuration => Mathf.Max(.05f, idleHintPulseHalfDuration);
        public float LockedSourceHighlightHalfDuration => Mathf.Max(.05f, lockedSourceHighlightHalfDuration);
        public Color IdleHintGlowColor => idleHintGlowColor;
        public float IdleHintTintStrength => Mathf.Clamp01(idleHintTintStrength);
        public float IdleHintScaleMultiplier => Mathf.Max(1f, idleHintScaleMultiplier);
        public float IdleHintButtonScaleMultiplier => Mathf.Max(1f, idleHintButtonScaleMultiplier);
        public float LockedIceCounterPulseScale => Mathf.Max(1f, lockedIceCounterPulseScale);
        public float LockedIceCounterPulseDuration => Mathf.Max(.05f, lockedIceCounterPulseDuration);
        public float DragExitPushFineCells => Mathf.Max(.5f, dragExitPushFineCells);
        public float LockedTapCooldownSeconds => Mathf.Max(0f, lockedTapCooldownSeconds);
        public float BoosterDimFadeOutDuration => Mathf.Max(0f, boosterDimFadeOutDuration);
        public float BoosterHoverScaleMultiplier => Mathf.Max(1f, boosterHoverScaleMultiplier);
    }
}
