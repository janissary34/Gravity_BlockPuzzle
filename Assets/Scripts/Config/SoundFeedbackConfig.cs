using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>Presentation-only one-shot sound cues. Each cue cycles its clips in shuffled order.</summary>
    [CreateAssetMenu(fileName = "SoundFeedbackConfig", menuName = "Gravity Puzzle/Config/Sound Feedback")]
    public sealed class SoundFeedbackConfig : ScriptableObject
    {
        [Header("UI")]
        [Tooltip("Played when any UI button is clicked. Clips are shuffled so the same one does not repeat in a row.")]
        [SerializeField] private AudioClip[] buttonClickClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float buttonClickVolume = 1f;

        [Header("Pieces")]
        [Tooltip("Played when a dragged piece is released onto a valid board position.")]
        [SerializeField] private AudioClip[] pieceDropClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float pieceDropVolume = 1f;
        [Tooltip("Played when a piece lands after a long gravity fall (same threshold as landing dust).")]
        [SerializeField] private AudioClip[] pieceLandingClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float pieceLandingVolume = .75f;
        [Tooltip("Minimum real-time interval between landing thuds so cascading pieces stay clean.")]
        [Min(0f)] [SerializeField] private float pieceLandingMinInterval = .12f;
        [Tooltip("Highest pitch used for small (1-cell) falling pieces when a dedicated landing AudioSource is assigned.")]
        [Range(.5f, 1.5f)] [SerializeField] private float pieceLandingSmallPitch = 1.08f;
        [Tooltip("Lowest pitch used for large falling pieces when a dedicated landing AudioSource is assigned.")]
        [Range(.5f, 1.5f)] [SerializeField] private float pieceLandingLargePitch = .88f;
        [Tooltip("Cell count at which landing pitch reaches PieceLandingLargePitch.")]
        [Min(1)] [SerializeField] private int pieceLandingLargeCellCount = 4;
        [Tooltip("Optional 2D AudioSource prefab prewarmed for size-pitched landing cues.")]
        [SerializeField] private AudioSource pieceLandingSourcePrefab;
        [Tooltip("Played when the player taps a piece locked by Ice, Key/Lock, or Rope.")]
        [SerializeField] private AudioClip[] lockedPieceTapClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float lockedPieceTapVolume = .65f;
        [Tooltip("Minimum real-time interval between locked-piece tap cues.")]
        [Min(0f)] [SerializeField] private float lockedPieceTapMinInterval = .2f;
        [Tooltip("Played when the player taps or tries to move a frozen Ice block (or a combined group locked by Ice). Falls back to LockedPieceTapClips when empty.")]
        [SerializeField] private AudioClip[] icePieceTapClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float icePieceTapVolume = .85f;
        [Tooltip("Played when the player taps or tries to move a locked Rope block (or a combined group locked by Rope). Falls back to LockedPieceTapClips when empty.")]
        [SerializeField] private AudioClip[] ropePieceTapClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float ropePieceTapVolume = .85f;

        [Header("Progress")]
        [Tooltip("Played while shredded voxels fill the level progress bar. It plays on the shredder combo source, so it rises in pitch with the shredder combo.")]
        [SerializeField] private AudioClip[] barFillClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float barFillVolume = 1f;
        [Tooltip("Minimum real-time interval between bar-fill one-shots so a large burst cannot flood the mix.")]
        [Min(0f)] [SerializeField] private float barFillMinInterval = 0.12f;

        [Header("Timer")]
        [Tooltip("Looping clock-ticking track played during the final urgency seconds of an active countdown.")]
        [SerializeField] private AudioClip clockTickingClip;
        [Range(0f, 1f)] [SerializeField] private float clockTickingVolume = 1f;
        [Tooltip("Volume multiplier applied to clock ticking while an urgent Bomb fuse loop is also burning, preventing dual-loop clutter.")]
        [Range(0f, 1f)] [SerializeField] private float clockTickingBombDuckMultiplier = .55f;

        [Header("Boosters")]
        [Tooltip("Played when the hammer breaks a piece cell.")]
        [SerializeField] private AudioClip[] hammerBreakClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float hammerBreakVolume = 1f;
        [Tooltip("Played when the hammer defuses an armed Bomb block instead of the normal rock break. Falls back to HammerBreak when empty.")]
        [SerializeField] private AudioClip[] hammerBombDefuseClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float hammerBombDefuseVolume = 1f;
        [Tooltip("Played when the hammer breaks a Lock block's padlock instead of the normal rock break. Falls back to HammerBreak when empty.")]
        [SerializeField] private AudioClip[] hammerLockBreakClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float hammerLockBreakVolume = 1f;
        [Tooltip("Played when the hammer cuts a Rope block's ropes instead of the normal rock break. Falls back to HammerBreak when empty.")]
        [SerializeField] private AudioClip[] hammerRopeBreakClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float hammerRopeBreakVolume = 1f;
        [Tooltip("Played while the Freeze Timer clock travels from off-screen to the center of the screen.")]
        [SerializeField] private AudioClip[] freezeTimerEntranceSwishClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float freezeTimerEntranceSwishVolume = 1f;
        [Tooltip("Looping clock-ticking track played while the Freeze Timer clock is at the center of the screen.")]
        [SerializeField] private AudioClip freezeTimerCenterTickingClip;
        [Range(0f, 1f)] [SerializeField] private float freezeTimerCenterTickingVolume = 1f;
        [Tooltip("Played after the Freeze Timer clock freezes over at center until it hits the countdown timer.")]
        [SerializeField] private AudioClip[] freezeTimerFlightSwishClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float freezeTimerFlightSwishVolume = 1f;
        [Tooltip("Optional 2D AudioSource prefab prewarmed by the bootstrap for Freeze Timer sequence cues so each stage stops cleanly on transition.")]
        [SerializeField] private AudioSource freezeTimerSequenceSourcePrefab;
        [Tooltip("Played at the exact impact moment when the shrinking Freeze Timer clock arrives at the countdown and bursts.")]
        [SerializeField] private AudioClip[] freezeTimerImpactClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float freezeTimerImpactVolume = 1f;
        [Tooltip("Played while the Rocket booster flies onto the board toward its target.")]
        [SerializeField] private AudioClip[] rocketEntranceClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float rocketEntranceVolume = 1f;
        [Tooltip("Played when the Rocket booster arrives and latches onto the target Box.")]
        [SerializeField] private AudioClip[] rocketLatchClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float rocketLatchVolume = 1f;
        [Tooltip("Played when the Rocket booster launches a Box off the board.")]
        [SerializeField] private AudioClip[] rocketLaunchClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float rocketLaunchVolume = 1f;
        [Tooltip("Thrust heard while the Rocket tours the board, started with the entrance cue. Keep it no longer than TweenConfig rocketImpactFlightDuration, or it plays on after the hit.")]
        [SerializeField] private AudioClip[] rocketFlightClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float rocketFlightVolume = .7f;
        [Tooltip("Played when the Rocket booster hits a piece and shatters it.")]
        [SerializeField] private AudioClip[] rocketImpactClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float rocketImpactVolume = .8f;

        [Header("Reveal Areas")]
        [Tooltip("Played when an Elevator block opens to reveal its hidden pieces.")]
        [SerializeField] private AudioClip[] elevatorOpenClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float elevatorOpenVolume = 1f;
        [Tooltip("Played when the continue panel opens after time runs out. Uses the elevator sound while empty.")]
        [SerializeField] private AudioClip[] continueOfferClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float continueOfferVolume = 1f;
        [Tooltip("Played once each time a Box block's remaining counter decrements by one.")]
        [SerializeField] private AudioClip[] boxCounterStepClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float boxCounterStepVolume = 1f;
        [Tooltip("Played when a Box block shatters open after reaching zero.")]
        [SerializeField] private AudioClip[] boxBreakClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float boxBreakVolume = 1f;

        [Header("Ice")]
        [Tooltip("Played when a falling block or combined group lands on a frozen Ice block instead of the normal landing thud.")]
        [SerializeField] private AudioClip[] iceBlockHitClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float iceBlockHitVolume = .85f;
        [Tooltip("Minimum real-time interval between ice-block landing hits so cascading falls stay clean.")]
        [Min(0f)] [SerializeField] private float iceBlockHitMinInterval = .12f;
        [Tooltip("Minimum downward grid-fall distance (1 = one board cell) required to trigger the ice-block hit cue.")]
        [Min(0f)] [SerializeField] private float iceBlockHitMinFallDistance = .45f;
        [Tooltip("Played once per frame when ice counters go down by one. Keep it quiet: it fires on every piece destruction while ice is on the board.")]
        [SerializeField] private AudioClip[] iceCounterStepClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float iceCounterStepVolume = .45f;
        [Tooltip("Volume applied when the hammer directly chips an Ice block's counter (foregrounded instead of HammerBreak).")]
        [Range(0f, 1f)] [SerializeField] private float hammerIceCounterStepVolume = 1f;
        [Tooltip("Played once per frame when an ice block fully melts. With two or more clips the same clip never plays twice in a row.")]
        [SerializeField] private AudioClip[] iceBreakClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float iceBreakVolume = 1f;

        [Header("Key Lock")]
        [Tooltip("Played when a Key flies into its Lock and the Lock opens.")]
        [SerializeField] private AudioClip[] keyUnlockClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float keyUnlockVolume = 1f;

        [Header("Rope Scissor")]
        [Tooltip("Played when a flown-in Scissor snips its rope, as the blades close. Several in one frame play once.")]
        [SerializeField] private AudioClip[] scissorCutClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float scissorCutVolume = 1f;

        [Header("Joint Springs")]
        [Tooltip("Played when a combined block's springs break apart (map exit or shredder). Several springs in one frame play once.")]
        [SerializeField] private AudioClip[] springBreakClips = new AudioClip[0];
        [Tooltip("Values above 1 boost the clip beyond its recorded level.")]
        [Range(0f, 2f)] [SerializeField] private float springBreakVolume = 1f;

        [Header("Bomb")]
        [Tooltip("Looping fuse-burning clip played while an urgent Bomb is counting down in its final seconds.")]
        [SerializeField] private AudioClip bombFuseBurningClip;
        [Range(0f, 1f)] [SerializeField] private float bombFuseBurningVolume = 1f;
        [Tooltip("Relative volume multiplier when the fuse starts burning (10s left), ramping up to 1.0 near explosion.")]
        [Range(0f, 1f)] [SerializeField] private float bombFuseBurningStartVolumeScale = .25f;
        [Tooltip("Optional 2D AudioSource prefab prewarmed by the bootstrap when no scene AudioSource is assigned.")]
        [SerializeField] private AudioSource bombFuseBurningSourcePrefab;
        [Tooltip("Played at the burst moment when an expired Bomb block explodes.")]
        [SerializeField] private AudioClip[] bombExplosionClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float bombExplosionVolume = 1f;
        [Tooltip("Played once when an armed Bomb block contacts the shredder cutter, replacing the normal continuous shredding loop for that feed.")]
        [SerializeField] private AudioClip[] bombShredClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float bombShredVolume = .85f;

        [Header("Coin Reward")]
        [Tooltip("Played as each reward coin reaches the HUD coin counter. With two or more clips the same clip never plays twice in a row.")]
        [SerializeField] private AudioClip[] coinCollectedClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float coinCollectedVolume = .8f;

        [Header("Build Screen")]
        [Tooltip("Played as a block lands in the structure being built. It is pitched, so a short tonal clip works best.")]
        [SerializeField] private AudioClip[] buildBlockClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float buildBlockVolume = .7f;
        [Tooltip("The melody of one hold, in semitones above the clip. After the last note it keeps walking over the top ones.")]
        [SerializeField] private int[] buildBlockNotes = { 0, 2, 4, 7, 9, 12, 14, 16, 19, 21 };
        [Tooltip("Blocks that share one note.")]
        [Min(1)] [SerializeField] private int buildBlocksPerNote = 5;
        [Tooltip("Notes at the end of the melody that keep repeating.")]
        [Min(1)] [SerializeField] private int buildLoopNotes = 4;
        [Tooltip("Minimum real-time interval between two block sounds.")]
        [Min(0f)] [SerializeField] private float buildBlockMinInterval = .055f;
        [Tooltip("Played when a structure is finished.")]
        [SerializeField] private AudioClip[] structureFinishedClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float structureFinishedVolume = .9f;

        [Header("Shredder")]
        [Tooltip("Played once when the shredder finishes a whole piece. Keep it short (under ~0.3 s) so back-to-back completions stay distinct.")]
        [SerializeField] private AudioClip[] shredderPieceCompletedClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float shredderPieceCompletedVolume = 1f;
        [Tooltip("Pitch rise, in semitones, for each completion that follows the previous one within the combo window.")]
        [Min(0f)] [SerializeField] private float shredderComboSemitoneStep = 1f;
        [Tooltip("Highest combo step; later completions keep this pitch.")]
        [Min(0)] [SerializeField] private int shredderComboMaxSteps = 7;
        [Tooltip("Seconds without a completion after which the combo pitch returns to the base pitch.")]
        [Min(0f)] [SerializeField] private float shredderComboResetSeconds = 1.2f;
        [Tooltip("Fraction of ShredderComboSemitoneStep applied to the continuous grinding loop pitch while chaining pieces.")]
        [Range(0f, 1f)] [SerializeField] private float shredderLoopComboPitchScale = .45f;

        [Header("Music")]
        [Tooltip("Background music tracks played in order; the list repeats from the first track after the last one ends. A single track loops. Kept alive across level transitions.")]
        [SerializeField] private AudioClip[] backgroundMusicPlaylist;
        [Range(0f, 1f)] [SerializeField] private float backgroundMusicVolume = .35f;
        [Tooltip("Optional 2D AudioSource prefab prewarmed once by the bootstrap when no music source is already active.")]
        [SerializeField] private AudioSource backgroundMusicSourcePrefab;
        [Tooltip("Volume multiplier applied to background music while a win or fail jingle plays.")]
        [Range(0f, 1f)] [SerializeField] private float musicJingleDuckMultiplier = .2f;
        [Tooltip("Seconds background music stays lowered after a win or fail jingle starts.")]
        [Min(0f)] [SerializeField] private float musicJingleDuckDuration = .85f;
        [Tooltip("Seconds background music takes to fade back to normal volume after ducking.")]
        [Min(.01f)] [SerializeField] private float musicJingleDuckRecoverDuration = .35f;
        [Tooltip("Volume multiplier of the music on the win screens and behind the loading cover.")]
        [Range(0f, 1f)] [SerializeField] private float musicQuietMultiplier = .25f;
        [Tooltip("Seconds the music takes to become quiet there and to come back afterwards.")]
        [Min(.01f)] [SerializeField] private float musicQuietFadeDuration = .5f;
        [Tooltip("Seconds the music fades out before it starts over on the way between Home and a level.")]
        [Min(.01f)] [SerializeField] private float musicRestartFadeDuration = .25f;

        [Header("Level Result & Unlocks")]
        [Tooltip("Played when the level win panel is revealed.")]
        [SerializeField] private AudioClip[] levelWinClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float levelWinVolume = 1f;
        [Tooltip("Played once per firework of the win celebration. Each clip is one burst that starts at once.")]
        [SerializeField] private AudioClip[] fireworkBurstClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float fireworkBurstVolume = .6f;
        [Tooltip("Played when the level fail popup is revealed.")]
        [SerializeField] private AudioClip[] levelFailClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float levelFailVolume = .85f;
        [Tooltip("Played when the New Feature or New Booster unlock popup opens.")]
        [SerializeField] private AudioClip[] featureUnlockClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float featureUnlockVolume = .9f;
        [Tooltip("Played once when the level opens and the board pieces animate onto screen.")]
        [SerializeField] private AudioClip[] levelEntranceClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float levelEntranceVolume = 1f;

        [Header("Hammer And Unlock Flights")]
        [Tooltip("Played when the Hammer flies onto the board.")]
        [SerializeField] private AudioClip[] hammerEntranceClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float hammerEntranceVolume = .7f;
        [Tooltip("Played when the Hammer strikes down, just before its hit sound.")]
        [SerializeField] private AudioClip[] hammerSwingClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float hammerSwingVolume = .8f;
        [Tooltip("Played when a Key or Scissor flies to its Lock or Rope.")]
        [SerializeField] private AudioClip[] unlockFlightClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float unlockFlightVolume = .45f;

        [Header("Level Timer And Difficulty")]
        [Tooltip("Played when the tag of a hard level pops in.")]
        [SerializeField] private AudioClip[] difficultyTagClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float difficultyTagVolume = .7f;
        [Tooltip("Played when bought time reaches the level timer.")]
        [SerializeField] private AudioClip[] timeAddedClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float timeAddedVolume = .8f;
        [Tooltip("Played when the Freeze Timer runs out and its frost melts.")]
        [SerializeField] private AudioClip[] freezeTimerEndClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float freezeTimerEndVolume = .6f;

        [Header("Win Screens And Home")]
        [Tooltip("Played when the medallion and the second logo word pop in.")]
        [SerializeField] private AudioClip[] logoPartClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float logoPartVolume = .55f;
        [Tooltip("Played with each letter of the first logo word.")]
        [SerializeField] private AudioClip[] logoLetterClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float logoLetterVolume = .4f;
        [Tooltip("Played when the confetti of the reward screen starts.")]
        [SerializeField] private AudioClip[] confettiClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float confettiVolume = .4f;
        [Tooltip("Played when an ad doubles the coins of a win.")]
        [SerializeField] private AudioClip[] coinsDoubledClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float coinsDoubledVolume = .8f;
        [Tooltip("Played when the win streak gives unlimited lives.")]
        [SerializeField] private AudioClip[] unlimitedLivesClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float unlimitedLivesVolume = .8f;
        [Tooltip("Played when the player gets lives for coins or an ad.")]
        [SerializeField] private AudioClip[] livesRefilledClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float livesRefilledVolume = .7f;
        [Tooltip("Played while the Home play button charges up to the next level.")]
        [SerializeField] private AudioClip[] playButtonChargeClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float playButtonChargeVolume = .5f;
        [Tooltip("Played when the charged Home play button throws its sparks.")]
        [SerializeField] private AudioClip[] playButtonSparksClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float playButtonSparksVolume = .45f;

        [Header("Panels And Loading Cover")]
        [Tooltip("Played when Settings, the retry question or the out of lives popup opens.")]
        [SerializeField] private AudioClip[] panelOpenClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float panelOpenVolume = .6f;
        [Tooltip("Played when one of these panels closes.")]
        [SerializeField] private AudioClip[] panelCloseClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float panelCloseVolume = .6f;
        [Tooltip("Played when the loading cover closes. The scene and its AudioSource are unloaded right after, so keep it as short as the closing.")]
        [SerializeField] private AudioClip[] coverCloseClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float coverCloseVolume = .4f;
        [Tooltip("Played when the loading cover opens on the new scene.")]
        [SerializeField] private AudioClip[] coverOpenClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float coverOpenVolume = .5f;

        public AudioClip[] ButtonClickClips => buttonClickClips;
        public float ButtonClickVolume => buttonClickVolume;
        public AudioClip[] PieceDropClips => pieceDropClips;
        public float PieceDropVolume => pieceDropVolume;
        public AudioClip[] PieceLandingClips => pieceLandingClips;
        public float PieceLandingVolume => pieceLandingVolume;
        public float PieceLandingMinInterval => pieceLandingMinInterval;
        public float PieceLandingSmallPitch => pieceLandingSmallPitch;
        public float PieceLandingLargePitch => pieceLandingLargePitch;
        public int PieceLandingLargeCellCount => pieceLandingLargeCellCount;
        public AudioSource PieceLandingSourcePrefab => pieceLandingSourcePrefab;
        public AudioClip[] LockedPieceTapClips => lockedPieceTapClips;
        public float LockedPieceTapVolume => lockedPieceTapVolume;
        public float LockedPieceTapMinInterval => lockedPieceTapMinInterval;
        public AudioClip[] IcePieceTapClips => icePieceTapClips;
        public float IcePieceTapVolume => icePieceTapVolume;
        public AudioClip[] RopePieceTapClips => ropePieceTapClips;
        public float RopePieceTapVolume => ropePieceTapVolume;
        public AudioClip[] BarFillClips => barFillClips;
        public float BarFillVolume => barFillVolume;
        public float BarFillMinInterval => barFillMinInterval;
        public AudioClip ClockTickingClip => clockTickingClip;
        public float ClockTickingVolume => clockTickingVolume;
        public float ClockTickingBombDuckMultiplier => clockTickingBombDuckMultiplier;
        public AudioClip[] HammerBreakClips => hammerBreakClips;
        public float HammerBreakVolume => hammerBreakVolume;
        public AudioClip[] HammerBombDefuseClips => hammerBombDefuseClips;
        public float HammerBombDefuseVolume => hammerBombDefuseVolume;
        public AudioClip[] HammerLockBreakClips => hammerLockBreakClips;
        public float HammerLockBreakVolume => hammerLockBreakVolume;
        public AudioClip[] HammerRopeBreakClips => hammerRopeBreakClips;
        public float HammerRopeBreakVolume => hammerRopeBreakVolume;
        public AudioClip[] FreezeTimerEntranceSwishClips => freezeTimerEntranceSwishClips;
        public float FreezeTimerEntranceSwishVolume => freezeTimerEntranceSwishVolume;
        public AudioClip FreezeTimerCenterTickingClip => freezeTimerCenterTickingClip;
        public float FreezeTimerCenterTickingVolume => freezeTimerCenterTickingVolume;
        public AudioClip[] FreezeTimerFlightSwishClips => freezeTimerFlightSwishClips;
        public float FreezeTimerFlightSwishVolume => freezeTimerFlightSwishVolume;
        public AudioSource FreezeTimerSequenceSourcePrefab => freezeTimerSequenceSourcePrefab;
        public AudioClip[] FreezeTimerImpactClips => freezeTimerImpactClips;
        public float FreezeTimerImpactVolume => freezeTimerImpactVolume;
        public AudioClip[] RocketEntranceClips => rocketEntranceClips;
        public float RocketEntranceVolume => rocketEntranceVolume;
        public AudioClip[] RocketLatchClips => rocketLatchClips;
        public float RocketLatchVolume => rocketLatchVolume;
        public AudioClip[] RocketLaunchClips => rocketLaunchClips;
        public float RocketLaunchVolume => rocketLaunchVolume;
        public AudioClip[] RocketFlightClips => rocketFlightClips;
        public float RocketFlightVolume => rocketFlightVolume;
        public AudioClip[] RocketImpactClips => rocketImpactClips;
        public float RocketImpactVolume => rocketImpactVolume;
        public AudioClip[] ElevatorOpenClips => elevatorOpenClips;
        public float ElevatorOpenVolume => elevatorOpenVolume;
        public AudioClip[] ContinueOfferClips => continueOfferClips;
        public float ContinueOfferVolume => continueOfferVolume;
        public AudioClip[] BoxCounterStepClips => boxCounterStepClips;
        public float BoxCounterStepVolume => boxCounterStepVolume;
        public AudioClip[] BoxBreakClips => boxBreakClips;
        public float BoxBreakVolume => boxBreakVolume;
        public AudioClip[] IceBlockHitClips => iceBlockHitClips;
        public float IceBlockHitVolume => iceBlockHitVolume;
        public float IceBlockHitMinInterval => iceBlockHitMinInterval;
        public float IceBlockHitMinFallDistance => iceBlockHitMinFallDistance;
        public AudioClip[] IceCounterStepClips => iceCounterStepClips;
        public float IceCounterStepVolume => iceCounterStepVolume;
        public float HammerIceCounterStepVolume => hammerIceCounterStepVolume;
        public AudioClip[] IceBreakClips => iceBreakClips;
        public float IceBreakVolume => iceBreakVolume;
        public AudioClip[] KeyUnlockClips => keyUnlockClips;
        public float KeyUnlockVolume => keyUnlockVolume;
        public AudioClip[] ScissorCutClips => scissorCutClips;
        public float ScissorCutVolume => scissorCutVolume;
        public AudioClip[] SpringBreakClips => springBreakClips;
        public float SpringBreakVolume => springBreakVolume;
        public AudioClip BombFuseBurningClip => bombFuseBurningClip;
        public float BombFuseBurningVolume => bombFuseBurningVolume;
        public float BombFuseBurningStartVolumeScale => bombFuseBurningStartVolumeScale;
        public AudioSource BombFuseBurningSourcePrefab => bombFuseBurningSourcePrefab;
        public AudioClip[] BombExplosionClips => bombExplosionClips;
        public float BombExplosionVolume => bombExplosionVolume;
        public AudioClip[] BombShredClips => bombShredClips;
        public float BombShredVolume => bombShredVolume;
        public AudioClip[] CoinCollectedClips => coinCollectedClips;
        public float CoinCollectedVolume => coinCollectedVolume;
        public AudioClip[] BuildBlockClips => buildBlockClips;
        public float BuildBlockVolume => buildBlockVolume;
        public IReadOnlyList<int> BuildBlockNotes => buildBlockNotes;
        public int BuildBlocksPerNote => Mathf.Max(1, buildBlocksPerNote);
        public int BuildLoopNotes => Mathf.Max(1, buildLoopNotes);
        public float BuildBlockMinInterval => buildBlockMinInterval;
        public AudioClip[] StructureFinishedClips => structureFinishedClips;
        public float StructureFinishedVolume => structureFinishedVolume;
        public AudioClip[] ShredderPieceCompletedClips => shredderPieceCompletedClips;
        public float ShredderPieceCompletedVolume => shredderPieceCompletedVolume;
        public float ShredderComboSemitoneStep => shredderComboSemitoneStep;
        public int ShredderComboMaxSteps => shredderComboMaxSteps;
        public float ShredderComboResetSeconds => shredderComboResetSeconds;
        public float ShredderLoopComboPitchScale => shredderLoopComboPitchScale;
        public IReadOnlyList<AudioClip> BackgroundMusicPlaylist => backgroundMusicPlaylist;
        public float BackgroundMusicVolume => backgroundMusicVolume;
        public AudioSource BackgroundMusicSourcePrefab => backgroundMusicSourcePrefab;
        public float MusicJingleDuckMultiplier => musicJingleDuckMultiplier;
        public float MusicJingleDuckDuration => musicJingleDuckDuration;
        public float MusicJingleDuckRecoverDuration => musicJingleDuckRecoverDuration;
        public float MusicQuietMultiplier => musicQuietMultiplier;
        public float MusicQuietFadeDuration => musicQuietFadeDuration;
        public float MusicRestartFadeDuration => musicRestartFadeDuration;
        public AudioClip[] LevelWinClips => levelWinClips;
        public float LevelWinVolume => levelWinVolume;
        public AudioClip[] FireworkBurstClips => fireworkBurstClips;
        public float FireworkBurstVolume => fireworkBurstVolume;
        public AudioClip[] LevelFailClips => levelFailClips;
        public float LevelFailVolume => levelFailVolume;
        public AudioClip[] FeatureUnlockClips => featureUnlockClips;
        public float FeatureUnlockVolume => featureUnlockVolume;
        public AudioClip[] LevelEntranceClips => levelEntranceClips;
        public float LevelEntranceVolume => levelEntranceVolume;
        public AudioClip[] HammerEntranceClips => hammerEntranceClips;
        public float HammerEntranceVolume => hammerEntranceVolume;
        public AudioClip[] HammerSwingClips => hammerSwingClips;
        public float HammerSwingVolume => hammerSwingVolume;
        public AudioClip[] UnlockFlightClips => unlockFlightClips;
        public float UnlockFlightVolume => unlockFlightVolume;
        public AudioClip[] DifficultyTagClips => difficultyTagClips;
        public float DifficultyTagVolume => difficultyTagVolume;
        public AudioClip[] TimeAddedClips => timeAddedClips;
        public float TimeAddedVolume => timeAddedVolume;
        public AudioClip[] FreezeTimerEndClips => freezeTimerEndClips;
        public float FreezeTimerEndVolume => freezeTimerEndVolume;
        public AudioClip[] LogoPartClips => logoPartClips;
        public float LogoPartVolume => logoPartVolume;
        public AudioClip[] LogoLetterClips => logoLetterClips;
        public float LogoLetterVolume => logoLetterVolume;
        public AudioClip[] ConfettiClips => confettiClips;
        public float ConfettiVolume => confettiVolume;
        public AudioClip[] CoinsDoubledClips => coinsDoubledClips;
        public float CoinsDoubledVolume => coinsDoubledVolume;
        public AudioClip[] UnlimitedLivesClips => unlimitedLivesClips;
        public float UnlimitedLivesVolume => unlimitedLivesVolume;
        public AudioClip[] LivesRefilledClips => livesRefilledClips;
        public float LivesRefilledVolume => livesRefilledVolume;
        public AudioClip[] PlayButtonChargeClips => playButtonChargeClips;
        public float PlayButtonChargeVolume => playButtonChargeVolume;
        public AudioClip[] PlayButtonSparksClips => playButtonSparksClips;
        public float PlayButtonSparksVolume => playButtonSparksVolume;
        public AudioClip[] PanelOpenClips => panelOpenClips;
        public float PanelOpenVolume => panelOpenVolume;
        public AudioClip[] PanelCloseClips => panelCloseClips;
        public float PanelCloseVolume => panelCloseVolume;
        public AudioClip[] CoverCloseClips => coverCloseClips;
        public float CoverCloseVolume => coverCloseVolume;
        public AudioClip[] CoverOpenClips => coverOpenClips;
        public float CoverOpenVolume => coverOpenVolume;
    }
}
