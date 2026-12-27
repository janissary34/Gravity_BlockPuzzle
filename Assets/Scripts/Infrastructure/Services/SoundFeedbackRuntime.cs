using System;
using System.Collections.Generic;
using DG.Tweening;
using DG.Tweening.Core;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using UnityEngine;

namespace GravityPuzzle.Infrastructure.Services
{
    /// <summary>Why the background music is lowered. Several reasons may hold at once.</summary>
    [Flags]
    public enum MusicQuietReason
    {
        None = 0,
        WinScreens = 1,
        LoadingCover = 2
    }

    /// <summary>Where the player is as far as the background music cares.</summary>
    public enum MusicPlace
    {
        None,
        Level,
        Home
    }

    /// <summary>
    /// Process-wide presentation adapter for sound cues and global mute state, mirroring <see cref="HapticFeedbackRuntime"/>.
    /// It owns no gameplay state. The scene bootstrap supplies the config and the AudioSource that plays the cues.
    /// </summary>
    public static class SoundFeedbackRuntime
    {
        public const string SoundPreferenceKey = "GravityPuzzle.SoundEnabled";
        public const string MusicPreferenceKey = "GravityPuzzle.MusicEnabled";
        public const string SoundVolumeKey = "GravityPuzzle.SoundVolume";
        public const string MusicVolumeKey = "GravityPuzzle.MusicVolume";

        private enum FreezeTimerAudioStage
        {
            None,
            EntranceSwish,
            CenterTicking,
            FlightSwish
        }

        private static SoundFeedbackConfig config;
        private static AudioSource source;
        private static AudioSource clockTickingSource;
        private static AudioSource shredderComboSource;
        private static AudioSource buildBlockSource;
        private static AudioSource bombFuseBurningSource;
        private static AudioSource pieceLandingSource;
        private static AudioSource freezeTimerSequenceSource;
        private static AudioSource backgroundMusicSource;
        private static int shredderComboStep;
        private static float lastShredderCompletionTime = float.NegativeInfinity;
        private static int lastShredderCompletionFrame = -1;
        private static bool preferenceLoaded;
        private static bool soundEnabled = true;
        private static bool musicPreferenceLoaded;
        private static bool musicEnabled = true;
        private static bool volumeLoaded;
        private static float soundVolume = 1f;
        private static float musicVolume = 1f;
        private static bool clockTickingRequested;
        private static FreezeTimerAudioStage freezeTimerAudioStage;
        private static bool bombFuseBurningPaused;
        private static readonly Dictionary<int, float> urgentBurningBombUrgencies = new Dictionary<int, float>(8);
        private static int lastElevatorOpenFrame = -1;
        private static int lastBoxCounterStepFrame = -1;
        private static int lastBoxBreakFrame = -1;
        private static int lastIceCounterStepFrame = -1;
        private static int lastIceBreakFrame = -1;
        private static int lastKeyUnlockFrame = -1;
        private static int lastSpringBreakFrame = -1;
        private static int lastScissorCutFrame = -1;
        private static int lastLevelFailFrame = -1;
        private static int lastLevelWinFrame = -1;
        private static int lastFeatureUnlockFrame = -1;
        private static int lastLevelEntranceFrame = -1;
        // Float error must not add a cue that would start as the last piece lands.
        private const float LevelEntranceCueCountTolerance = .0001f;
        private static int lastBombShredFrame = -1;
        private static float backgroundMusicDuckFactor = 1f;
        private static Sequence musicDuckSequence;
        // Multiplies the duck factor, so a jingle on the win screen recovers to the quiet level.
        private static float musicQuietFactor = 1f;
        private static MusicQuietReason musicQuietReasons;
        private static Tween musicQuietTween;
        private static MusicPlace musicPlace;
        private static int backgroundMusicTrackIndex;
        private static Tween backgroundMusicTrackTimer;
        private static readonly TweenCallback backgroundMusicTrackTimerCallback = OnBackgroundMusicTrackTimer;
        // Remaining playback below this counts as "track ended" so the timer firing a frame early still advances.
        private const float BackgroundMusicTrackEndToleranceSeconds = .15f;
        private const float BackgroundMusicTrackMinTimerSeconds = .05f;
        private static readonly DOGetter<float> musicDuckGetter = () => backgroundMusicDuckFactor;
        private static readonly DOSetter<float> musicDuckSetter = ApplyBackgroundMusicDuckFactor;
        private static readonly DOGetter<float> musicQuietGetter = () => musicQuietFactor;
        private static readonly DOSetter<float> musicQuietSetter = ApplyMusicQuietFactor;
        private static readonly ShuffledClipSequence buttonClicks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence pieceDrops = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence pieceLandings = new ShuffledClipSequence();
        private static float nextPieceLandingSoundTime;
        private static readonly ShuffledClipSequence lockedPieceTaps = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence icePieceTaps = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence ropePieceTaps = new ShuffledClipSequence();
        private static float nextLockedPieceTapSoundTime;
        private static readonly ShuffledClipSequence hammerBreaks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence hammerBombDefuses = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence hammerLockBreaks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence hammerRopeBreaks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence freezeTimerEntranceSwishes = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence freezeTimerFlightSwishes = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence freezeTimerImpacts = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence rocketEntrances = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence rocketLatches = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence rocketLaunches = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence rocketFlights = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence rocketImpacts = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence elevatorOpens = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence continueOffers = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence boxCounterSteps = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence boxBreaks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence shredderPieceCompletions = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence barFills = new ShuffledClipSequence();
        private static float nextBarFillSoundTime;
        private static float nextBuildBlockSoundTime;
        private static readonly ShuffledClipSequence iceBlockHits = new ShuffledClipSequence();
        private static float nextIceBlockHitSoundTime;
        private static readonly ShuffledClipSequence iceCounterSteps = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence iceBreaks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence keyUnlocks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence springBreaks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence bombExplosions = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence bombShreds = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence coinsCollected = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence scissorCuts = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence buildBlocks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence structureFinishes = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence levelWins = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence fireworkBursts = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence levelFails = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence featureUnlocks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence levelEntrances = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence hammerEntranceCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence hammerSwingCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence unlockFlightCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence difficultyTagCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence timeAddedCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence freezeTimerEndCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence logoPartCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence logoLetterCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence confettiCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence coinsDoubledCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence unlimitedLivesCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence livesRefilledCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence playButtonChargeCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence playButtonSparksCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence panelOpenCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence panelCloseCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence coverCloseCue = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence coverOpenCue = new ShuffledClipSequence();

        public static event Action<bool> SoundEnabledChanged;
        public static event Action<bool> MusicEnabledChanged;
        public static event Action<float> SoundVolumeChanged;
        public static event Action<float> MusicVolumeChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticAudioState()
        {
            config = null;
            source = null;
            clockTickingSource = null;
            shredderComboSource = null;
            buildBlockSource = null;
            bombFuseBurningSource = null;
            pieceLandingSource = null;
            freezeTimerSequenceSource = null;
            backgroundMusicSource = null;
            backgroundMusicTrackIndex = 0;
            musicPlace = MusicPlace.None;
            KillBackgroundMusicTrackTimer();
            KillMusicDuckSequence();
            musicQuietTween?.Kill();
            musicQuietTween = null;
            musicQuietFactor = 1f;
            musicQuietReasons = MusicQuietReason.None;
            preferenceLoaded = false;
            musicPreferenceLoaded = false;
            volumeLoaded = false;
            clockTickingRequested = false;
            freezeTimerAudioStage = FreezeTimerAudioStage.None;
            bombFuseBurningPaused = false;
            urgentBurningBombUrgencies.Clear();
            nextPieceLandingSoundTime = 0f;
            nextIceBlockHitSoundTime = 0f;
            nextLockedPieceTapSoundTime = 0f;
            nextBarFillSoundTime = 0f;
            nextBuildBlockSoundTime = 0f;
            lastBombShredFrame = -1;
        }

        public static bool HasBackgroundMusicSource => backgroundMusicSource != null;

        public static bool IsSoundEnabled
        {
            get
            {
                EnsurePreferenceLoaded();
                return soundEnabled;
            }
        }

        public static bool IsMusicEnabled
        {
            get
            {
                EnsureMusicPreferenceLoaded();
                return musicEnabled;
            }
        }

        /// <summary>Master SFX level in 0..1; scales every cue's configured volume.</summary>
        public static float SoundVolume
        {
            get
            {
                EnsureVolumeLoaded();
                return soundVolume;
            }
        }

        /// <summary>Background music level in 0..1; scales the configured music volume.</summary>
        public static float MusicVolume
        {
            get
            {
                EnsureVolumeLoaded();
                return musicVolume;
            }
        }

        public static void Configure(
            SoundFeedbackConfig value,
            AudioSource audioSource,
            AudioSource clockTickSource = null,
            AudioSource shredderComboAudioSource = null,
            AudioSource bombFuseAudioSource = null,
            AudioSource pieceLandingAudioSource = null,
            AudioSource musicAudioSource = null,
            AudioSource freezeTimerSequenceAudioSource = null,
            AudioSource buildBlockAudioSource = null)
        {
            if (clockTickingSource != null && clockTickingSource != clockTickSource && clockTickingSource.isPlaying)
                clockTickingSource.Stop();
            if (bombFuseBurningSource != null && bombFuseBurningSource != bombFuseAudioSource && bombFuseBurningSource.isPlaying)
                bombFuseBurningSource.Stop();
            if (freezeTimerSequenceSource != null &&
                freezeTimerSequenceSource != freezeTimerSequenceAudioSource &&
                freezeTimerSequenceSource.isPlaying)
            {
                freezeTimerSequenceSource.Stop();
            }

            KillMusicDuckSequence();
            config = value;
            source = audioSource;
            if (source != null)
                source.pitch = 1f;
            clockTickingSource = clockTickSource;
            if (clockTickingSource != null)
                clockTickingSource.pitch = 1f;
            shredderComboSource = shredderComboAudioSource;
            buildBlockSource = buildBlockAudioSource;
            bombFuseBurningSource = bombFuseAudioSource;
            if (bombFuseBurningSource != null)
                bombFuseBurningSource.pitch = 1f;
            pieceLandingSource = pieceLandingAudioSource != audioSource ? pieceLandingAudioSource : null;
            freezeTimerSequenceSource = freezeTimerSequenceAudioSource != audioSource ? freezeTimerSequenceAudioSource : null;
            if (musicAudioSource != null && backgroundMusicSource != musicAudioSource)
            {
                if (backgroundMusicSource != null && backgroundMusicSource.isPlaying)
                    backgroundMusicSource.Stop();
                KillBackgroundMusicTrackTimer();
                backgroundMusicSource = musicAudioSource;
                backgroundMusicSource.playOnAwake = false;
                backgroundMusicSource.loop = true;
                backgroundMusicSource.spatialBlend = 0f;
                backgroundMusicSource.pitch = 1f;
                if (backgroundMusicSource.transform.parent == null)
                    UnityEngine.Object.DontDestroyOnLoad(backgroundMusicSource.gameObject);
            }
            if (shredderComboSource != null)
            {
                shredderComboSource.playOnAwake = false;
                shredderComboSource.loop = false;
            }
            if (pieceLandingSource != null)
            {
                pieceLandingSource.playOnAwake = false;
                pieceLandingSource.loop = false;
            }
            if (freezeTimerSequenceSource != null)
            {
                freezeTimerSequenceSource.playOnAwake = false;
                freezeTimerSequenceSource.loop = false;
                freezeTimerSequenceSource.spatialBlend = 0f;
                freezeTimerSequenceSource.pitch = 1f;
                freezeTimerSequenceSource.clip = null;
                if (freezeTimerSequenceSource.isPlaying)
                    freezeTimerSequenceSource.Stop();
            }
            shredderComboStep = 0;
            lastShredderCompletionTime = float.NegativeInfinity;
            lastShredderCompletionFrame = -1;
            clockTickingRequested = false;
            freezeTimerAudioStage = FreezeTimerAudioStage.None;
            bombFuseBurningPaused = false;
            urgentBurningBombUrgencies.Clear();
            lastElevatorOpenFrame = -1;
            lastBoxCounterStepFrame = -1;
            lastBoxBreakFrame = -1;
            lastIceCounterStepFrame = -1;
            lastIceBreakFrame = -1;
            lastKeyUnlockFrame = -1;
            lastSpringBreakFrame = -1;
            lastScissorCutFrame = -1;
            lastLevelFailFrame = -1;
            lastLevelWinFrame = -1;
            lastFeatureUnlockFrame = -1;
            lastLevelEntranceFrame = -1;
            lastBombShredFrame = -1;

            buttonClicks.Reset(config != null ? config.ButtonClickClips : null);
            pieceDrops.Reset(config != null ? config.PieceDropClips : null);
            pieceLandings.Reset(config != null ? config.PieceLandingClips : null);
            nextPieceLandingSoundTime = 0f;
            lockedPieceTaps.Reset(config != null ? config.LockedPieceTapClips : null);
            icePieceTaps.Reset(config != null ? config.IcePieceTapClips : null);
            ropePieceTaps.Reset(config != null ? config.RopePieceTapClips : null);
            nextLockedPieceTapSoundTime = 0f;
            hammerBreaks.Reset(config != null ? config.HammerBreakClips : null);
            hammerBombDefuses.Reset(config != null ? config.HammerBombDefuseClips : null);
            hammerLockBreaks.Reset(config != null ? config.HammerLockBreakClips : null);
            hammerRopeBreaks.Reset(config != null ? config.HammerRopeBreakClips : null);
            freezeTimerEntranceSwishes.Reset(config != null ? config.FreezeTimerEntranceSwishClips : null);
            freezeTimerFlightSwishes.Reset(config != null ? config.FreezeTimerFlightSwishClips : null);
            freezeTimerImpacts.Reset(config != null ? config.FreezeTimerImpactClips : null);
            rocketEntrances.Reset(config != null ? config.RocketEntranceClips : null);
            rocketLatches.Reset(config != null ? config.RocketLatchClips : null);
            rocketLaunches.Reset(config != null ? config.RocketLaunchClips : null);
            rocketFlights.Reset(config != null ? config.RocketFlightClips : null);
            rocketImpacts.Reset(config != null ? config.RocketImpactClips : null);
            elevatorOpens.Reset(config != null ? config.ElevatorOpenClips : null);
            continueOffers.Reset(config != null ? config.ContinueOfferClips : null);
            boxCounterSteps.Reset(config != null ? config.BoxCounterStepClips : null);
            boxBreaks.Reset(config != null ? config.BoxBreakClips : null);
            shredderPieceCompletions.Reset(config != null ? config.ShredderPieceCompletedClips : null);
            barFills.Reset(config != null ? config.BarFillClips : null);
            nextBarFillSoundTime = 0f;
            iceBlockHits.Reset(config != null ? config.IceBlockHitClips : null);
            nextIceBlockHitSoundTime = 0f;
            iceCounterSteps.Reset(config != null ? config.IceCounterStepClips : null);
            iceBreaks.Reset(config != null ? config.IceBreakClips : null);
            keyUnlocks.Reset(config != null ? config.KeyUnlockClips : null);
            springBreaks.Reset(config != null ? config.SpringBreakClips : null);
            bombExplosions.Reset(config != null ? config.BombExplosionClips : null);
            bombShreds.Reset(config != null ? config.BombShredClips : null);
            coinsCollected.Reset(config != null ? config.CoinCollectedClips : null);
            scissorCuts.Reset(config != null ? config.ScissorCutClips : null);
            buildBlocks.Reset(config != null ? config.BuildBlockClips : null);
            nextBuildBlockSoundTime = 0f;
            structureFinishes.Reset(config != null ? config.StructureFinishedClips : null);
            levelWins.Reset(config != null ? config.LevelWinClips : null);
            fireworkBursts.Reset(config != null ? config.FireworkBurstClips : null);
            levelFails.Reset(config != null ? config.LevelFailClips : null);
            featureUnlocks.Reset(config != null ? config.FeatureUnlockClips : null);
            levelEntrances.Reset(config != null ? config.LevelEntranceClips : null);
            hammerEntranceCue.Reset(config != null ? config.HammerEntranceClips : null);
            hammerSwingCue.Reset(config != null ? config.HammerSwingClips : null);
            unlockFlightCue.Reset(config != null ? config.UnlockFlightClips : null);
            difficultyTagCue.Reset(config != null ? config.DifficultyTagClips : null);
            timeAddedCue.Reset(config != null ? config.TimeAddedClips : null);
            freezeTimerEndCue.Reset(config != null ? config.FreezeTimerEndClips : null);
            logoPartCue.Reset(config != null ? config.LogoPartClips : null);
            logoLetterCue.Reset(config != null ? config.LogoLetterClips : null);
            confettiCue.Reset(config != null ? config.ConfettiClips : null);
            coinsDoubledCue.Reset(config != null ? config.CoinsDoubledClips : null);
            unlimitedLivesCue.Reset(config != null ? config.UnlimitedLivesClips : null);
            livesRefilledCue.Reset(config != null ? config.LivesRefilledClips : null);
            playButtonChargeCue.Reset(config != null ? config.PlayButtonChargeClips : null);
            playButtonSparksCue.Reset(config != null ? config.PlayButtonSparksClips : null);
            panelOpenCue.Reset(config != null ? config.PanelOpenClips : null);
            panelCloseCue.Reset(config != null ? config.PanelCloseClips : null);
            coverCloseCue.Reset(config != null ? config.CoverCloseClips : null);
            coverOpenCue.Reset(config != null ? config.CoverOpenClips : null);

            if (clockTickingSource != null)
            {
                clockTickingSource.playOnAwake = false;
                clockTickingSource.loop = true;
                clockTickingSource.clip = config != null ? config.ClockTickingClip : null;
                clockTickingSource.volume = config != null ? config.ClockTickingVolume : 1f;
                if (clockTickingSource.isPlaying)
                    clockTickingSource.Stop();
            }

            if (bombFuseBurningSource != null)
            {
                bombFuseBurningSource.playOnAwake = false;
                bombFuseBurningSource.loop = true;
                bombFuseBurningSource.spatialBlend = 0f;
                bombFuseBurningSource.clip = config != null ? config.BombFuseBurningClip : null;
                bombFuseBurningSource.volume = config != null ? config.BombFuseBurningVolume : 1f;
                if (bombFuseBurningSource.isPlaying)
                    bombFuseBurningSource.Stop();
            }

            soundEnabled = PlayerPrefs.GetInt(SoundPreferenceKey, 1) != 0;
            preferenceLoaded = true;
            musicEnabled = PlayerPrefs.GetInt(MusicPreferenceKey, 1) != 0;
            musicPreferenceLoaded = true;
            ApplySoundState(soundEnabled);
            ApplyMusicState(musicEnabled);

            if (config == null)
                Debug.LogWarning("[Sound] SoundFeedbackConfig is not assigned on the bootstrap; sound cues are disabled.");
            else if (source == null)
                Debug.LogWarning("[Sound] No AudioSource is assigned on the bootstrap; sound cues are disabled.");
            else if (!soundEnabled)
                Debug.Log("[Sound] Audio started muted because GravityPuzzle.SoundEnabled = 0 in PlayerPrefs. Open Settings (or Gravity Puzzle/Audio/Unmute All Audio) to re-enable sound.");
        }

        /// <summary>Persists and applies a sound preference toggle.</summary>
        public static void SetSoundPreference(bool enabled)
        {
            PlayerPrefs.SetInt(SoundPreferenceKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            NotifyPreferenceChanged(enabled);
        }

        /// <summary>Persists and applies a music preference toggle.</summary>
        public static void SetMusicPreference(bool enabled)
        {
            PlayerPrefs.SetInt(MusicPreferenceKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            NotifyMusicPreferenceChanged(enabled);
        }

        /// <summary>Persists and applies the SFX level (0..1) to cues and active loops.</summary>
        public static void SetSoundVolume(float volume)
        {
            EnsureVolumeLoaded();
            soundVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(SoundVolumeKey, soundVolume);
            PlayerPrefs.Save();
            ApplySoundVolumeToActiveLoops();
            SoundVolumeChanged?.Invoke(soundVolume);
        }

        /// <summary>Persists and applies the music level (0..1) to background music.</summary>
        public static void SetMusicVolume(float volume)
        {
            EnsureVolumeLoaded();
            musicVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(MusicVolumeKey, musicVolume);
            PlayerPrefs.Save();
            ApplyBackgroundMusicDuckFactor(backgroundMusicDuckFactor);
            MusicVolumeChanged?.Invoke(musicVolume);
        }

        /// <summary>Applies a sound preference toggle immediately to all active SFX playback.</summary>
        public static void NotifyPreferenceChanged(bool enabled)
        {
            soundEnabled = enabled;
            preferenceLoaded = true;
            ApplySoundState(enabled);
        }

        /// <summary>Applies a music preference toggle immediately to background music playback.</summary>
        public static void NotifyMusicPreferenceChanged(bool enabled)
        {
            musicEnabled = enabled;
            musicPreferenceLoaded = true;
            ApplyMusicState(enabled);
        }

        /// <summary>
        /// Silences all audio while the app is backgrounded (the project runs in background, so
        /// loops would otherwise keep playing) and restarts the requested loops on return, since
        /// OS audio interruptions can leave a source stopped.
        /// </summary>
        public static void NotifyApplicationPaused(bool paused)
        {
            AudioListener.pause = paused;
            if (paused)
                return;

            UpdateBackgroundMusicPlayback();
            UpdateClockTickingPlayback();
            UpdateBombFuseBurningPlayback();
            if (freezeTimerAudioStage == FreezeTimerAudioStage.CenterTicking)
                UpdateFreezeTimerCenterTickingPlayback(forceRestart: false);
        }

        /// <summary>Releases the sources when their owning scene object is destroyed.</summary>
        public static void Release(
            AudioSource audioSource,
            AudioSource clockTickSource = null,
            AudioSource shredderComboAudioSource = null,
            AudioSource bombFuseAudioSource = null,
            AudioSource pieceLandingAudioSource = null,
            AudioSource freezeTimerSequenceAudioSource = null,
            AudioSource buildBlockAudioSource = null)
        {
            if (source == audioSource)
            {
                source = null;
                KillMusicDuckSequence();
            }

            if (shredderComboAudioSource != null && shredderComboSource == shredderComboAudioSource)
                shredderComboSource = null;

            if (buildBlockAudioSource != null && buildBlockSource == buildBlockAudioSource)
                buildBlockSource = null;

            if (pieceLandingAudioSource != null && pieceLandingSource == pieceLandingAudioSource)
                pieceLandingSource = null;

            if (freezeTimerSequenceAudioSource != null && freezeTimerSequenceSource == freezeTimerSequenceAudioSource)
            {
                if (freezeTimerSequenceSource.isPlaying)
                    freezeTimerSequenceSource.Stop();
                freezeTimerSequenceSource = null;
                freezeTimerAudioStage = FreezeTimerAudioStage.None;
            }

            if (clockTickSource != null && clockTickingSource == clockTickSource)
            {
                if (clockTickingSource.isPlaying)
                    clockTickingSource.Stop();
                clockTickingSource = null;
                clockTickingRequested = false;
            }

            if (bombFuseAudioSource != null && bombFuseBurningSource == bombFuseAudioSource)
            {
                if (bombFuseBurningSource.isPlaying)
                    bombFuseBurningSource.Stop();
                bombFuseBurningSource = null;
                bombFuseBurningPaused = false;
                urgentBurningBombUrgencies.Clear();
            }
        }

        public static void ButtonClicked()
        {
            if (config != null) Play(buttonClicks.Next(), config.ButtonClickVolume);
        }

        /// <summary>Played once when a dragged piece is released onto a valid board position.</summary>
        public static void PieceDropped()
        {
            if (config != null) Play(pieceDrops.Next(), config.PieceDropVolume);
        }

        /// <summary>Played when a piece lands after a long gravity fall, rate-limited and pitched by size.</summary>
        public static void PieceLanded(int cellCount)
        {
            if (config == null)
                return;

            float now = Time.unscaledTime;
            if (now < nextPieceLandingSoundTime)
                return;

            AudioClip clip = pieceLandings.Next();
            if (clip == null)
                return;

            nextPieceLandingSoundTime = now + config.PieceLandingMinInterval;
            PlayLandingClip(clip, config.PieceLandingVolume, cellCount);
        }

        /// <summary>
        /// Played when a falling piece or combined group lands on a frozen Ice block,
        /// rate-limited and pitched by size when a dedicated landing source is assigned.
        /// Returns true when an ice-hit cue is configured and the fall met
        /// <see cref="SoundFeedbackConfig.IceBlockHitMinFallDistance"/>, so callers
        /// suppress the normal <see cref="PieceLanded"/> thud even while rate-limited or muted.
        /// </summary>
        public static bool TryPlayIceBlockHit(int cellCount, float fallDistance)
        {
            if (config == null || fallDistance < config.IceBlockHitMinFallDistance)
                return false;

            if (!HasAssignedClip(config.IceBlockHitClips))
                return false;

            float now = Time.unscaledTime;
            if (now < nextIceBlockHitSoundTime)
                return true;

            AudioClip clip = iceBlockHits.Next();
            if (clip == null)
                return false;

            nextIceBlockHitSoundTime = now + config.IceBlockHitMinInterval;
            PlayLandingClip(clip, config.IceBlockHitVolume, cellCount);
            return true;
        }

        private static void PlayLandingClip(AudioClip clip, float volume, int cellCount)
        {
            if (pieceLandingSource != null)
            {
                int maxCells = Mathf.Max(2, config.PieceLandingLargeCellCount);
                float t = Mathf.Clamp01((Mathf.Max(1, cellCount) - 1f) / (maxCells - 1f));
                float pitch = Mathf.Lerp(config.PieceLandingSmallPitch, config.PieceLandingLargePitch, t);
                pieceLandingSource.pitch = Mathf.Clamp(pitch + UnityEngine.Random.Range(-.02f, .02f), .5f, 1.5f);
                Play(pieceLandingSource, clip, volume);
                return;
            }

            Play(clip, volume);
        }

        private static bool HasAssignedClip(AudioClip[] clips)
        {
            if (clips == null)
                return false;

            for (int index = 0; index < clips.Length; index++)
            {
                if (clips[index] != null)
                    return true;
            }

            return false;
        }

        /// <summary>Played when the player taps a piece locked by Key/Lock (or as fallback for Ice/Rope taps).</summary>
        public static void LockedPieceTapped()
        {
            if (config == null)
                return;

            PlayLockedTapCueOrFallback(null, config.LockedPieceTapVolume);
        }

        /// <summary>Played when the player taps or tries to move a frozen Ice block; falls back to <see cref="LockedPieceTapped"/> when unassigned.</summary>
        public static void IcePieceTapped()
        {
            if (config == null)
                return;

            PlayLockedTapCueOrFallback(icePieceTaps.Next(), config.IcePieceTapVolume);
        }

        /// <summary>Played when the player taps or tries to move a locked Rope block; falls back to <see cref="LockedPieceTapped"/> when unassigned.</summary>
        public static void RopePieceTapped()
        {
            if (config == null)
                return;

            PlayLockedTapCueOrFallback(ropePieceTaps.Next(), config.RopePieceTapVolume);
        }

        private static void PlayLockedTapCueOrFallback(AudioClip specializedClip, float specializedVolume)
        {
            if (config == null)
                return;

            float now = Time.unscaledTime;
            if (now < nextLockedPieceTapSoundTime)
                return;

            AudioClip clip = specializedClip;
            float volume = specializedVolume;
            if (clip == null)
            {
                clip = lockedPieceTaps.Next();
                volume = config.LockedPieceTapVolume;
            }

            if (clip == null)
                return;

            nextLockedPieceTapSoundTime = now + config.LockedPieceTapMinInterval;
            Play(clip, volume);
        }

        /// <summary>Returns the continuous shredder grinding pitch multiplier for the current combo chain.</summary>
        public static float GetShredderLoopPitchMultiplier()
        {
            if (config == null || config.ShredderComboSemitoneStep <= 0f || config.ShredderLoopComboPitchScale <= 0f)
                return 1f;

            int step = NextShredderComboStep;
            if (step <= 0)
                return 1f;

            float semitones = step * config.ShredderComboSemitoneStep * config.ShredderLoopComboPitchScale;
            return Mathf.Pow(2f, semitones / 12f);
        }

        public static void HammerBreak()
        {
            if (config != null) Play(hammerBreaks.Next(), config.HammerBreakVolume);
        }

        public static void HammerBombDefuse()
        {
            PlayHammerCueOrFallback(
                hammerBombDefuses.Next(),
                config != null ? config.HammerBombDefuseVolume : 1f);
        }

        public static void HammerLockBreak()
        {
            PlayHammerCueOrFallback(
                hammerLockBreaks.Next(),
                config != null ? config.HammerLockBreakVolume : 1f);
        }

        public static void HammerRopeBreak()
        {
            PlayHammerCueOrFallback(
                hammerRopeBreaks.Next(),
                config != null ? config.HammerRopeBreakVolume : 1f);
        }

        private static void PlayHammerCueOrFallback(AudioClip specializedClip, float volume)
        {
            if (config == null)
                return;

            if (specializedClip != null)
            {
                Play(specializedClip, volume);
                return;
            }

            Play(hammerBreaks.Next(), config.HammerBreakVolume);
        }

        public static void FreezeTimerImpact()
        {
            if (config != null) Play(freezeTimerImpacts.Next(), config.FreezeTimerImpactVolume);
        }

        /// <summary>Plays the first Freeze Timer swish while the clock travels to screen center.</summary>
        public static void StartFreezeTimerEntranceSwish()
        {
            PlayFreezeTimerSequenceClip(
                FreezeTimerAudioStage.EntranceSwish,
                config != null ? freezeTimerEntranceSwishes.Next() : null,
                config != null ? config.FreezeTimerEntranceSwishVolume : 1f,
                loop: false,
                forceRestart: true);
        }

        /// <summary>Stops the entrance swish and loops the antique clock ticking while the clock freezes at center.</summary>
        public static void StartFreezeTimerCenterTicking()
        {
            UpdateFreezeTimerCenterTickingPlayback(forceRestart: true);
        }

        /// <summary>Stops the center ticking loop and plays the second swish until the frozen clock hits the timer.</summary>
        public static void StartFreezeTimerFlightSwish()
        {
            PlayFreezeTimerSequenceClip(
                FreezeTimerAudioStage.FlightSwish,
                config != null ? freezeTimerFlightSwishes.Next() : null,
                config != null ? config.FreezeTimerFlightSwishVolume : 1f,
                loop: false,
                forceRestart: true);
        }

        /// <summary>Stops any active Freeze Timer sequence cue (swish or center ticking).</summary>
        public static void StopFreezeTimerSequenceAudio()
        {
            freezeTimerAudioStage = FreezeTimerAudioStage.None;
            if (freezeTimerSequenceSource != null && freezeTimerSequenceSource.isPlaying)
                freezeTimerSequenceSource.Stop();
        }

        public static void RocketEntrance()
        {
            if (config != null) Play(rocketEntrances.Next(), config.RocketEntranceVolume);
        }

        public static void RocketLatch()
        {
            if (config != null) Play(rocketLatches.Next(), config.RocketLatchVolume);
        }

        public static void RocketLaunch()
        {
            if (config != null) Play(rocketLaunches.Next(), config.RocketLaunchVolume);
        }

        public static void RocketFlight()
        {
            if (config != null) Play(rocketFlights.Next(), config.RocketFlightVolume);
        }

        public static void RocketImpact()
        {
            if (config != null) Play(rocketImpacts.Next(), config.RocketImpactVolume);
        }

        public static void ContinueOfferOpened()
        {
            if (config == null)
                return;

            AudioClip clip = continueOffers.Next();
            if (clip != null)
                Play(clip, config.ContinueOfferVolume);
            else
                ElevatorOpened();
        }

        public static void ElevatorOpened()
        {
            if (config == null)
                return;

            int frame = Time.frameCount;
            if (frame == lastElevatorOpenFrame)
                return;

            lastElevatorOpenFrame = frame;
            Play(elevatorOpens.Next(), config.ElevatorOpenVolume);
        }

        public static void BoxCounterStep()
        {
            if (config == null)
                return;

            int frame = Time.frameCount;
            if (frame == lastBoxCounterStepFrame)
                return;

            lastBoxCounterStepFrame = frame;
            Play(boxCounterSteps.Next(), config.BoxCounterStepVolume);
        }

        public static void BoxBreak()
        {
            if (config == null)
                return;

            int frame = Time.frameCount;
            if (frame == lastBoxBreakFrame)
                return;

            lastBoxBreakFrame = frame;
            Play(boxBreaks.Next(), config.BoxBreakVolume);
        }

        /// <summary>
        /// Every ice counter drops together, so the cue plays once per frame.
        /// Direct Hammer chips foreground the ice cue at <see cref="SoundFeedbackConfig.HammerIceCounterStepVolume"/>.
        /// </summary>
        public static void IceCounterStep(bool fromHammer = false)
        {
            if (config == null)
                return;

            int frame = Time.frameCount;
            if (frame == lastIceCounterStepFrame && !fromHammer)
                return;

            lastIceCounterStepFrame = frame;
            float volume = fromHammer ? config.HammerIceCounterStepVolume : config.IceCounterStepVolume;
            Play(iceCounterSteps.Next(), volume);
        }

        /// <summary>Plays when an ice block fully melts; several melting in one frame play once.</summary>
        public static void IceBroken()
        {
            if (config == null)
                return;

            int frame = Time.frameCount;
            if (frame == lastIceBreakFrame)
                return;

            lastIceBreakFrame = frame;
            Play(iceBreaks.Next(), config.IceBreakVolume);
        }

        /// <summary>Plays when a Scissor snips its rope; several snips in one frame play once.</summary>
        public static void ScissorCut()
        {
            if (config == null)
                return;

            int frame = Time.frameCount;
            if (frame == lastScissorCutFrame)
                return;

            lastScissorCutFrame = frame;
            Play(scissorCuts.Next(), config.ScissorCutVolume);
        }

        /// <summary>Plays when a reward coin reaches the HUD coin counter.</summary>
        public static void CoinCollected()
        {
            if (config == null)
                return;

            Play(coinsCollected.Next(), config.CoinCollectedVolume);
        }

        /// <summary>Plays when a Key turns in its Lock; several Locks opening in one frame play once.</summary>
        public static void KeyUnlocked()
        {
            if (config == null)
                return;

            int frame = Time.frameCount;
            if (frame == lastKeyUnlockFrame)
                return;

            lastKeyUnlockFrame = frame;
            Play(keyUnlocks.Next(), config.KeyUnlockVolume);
        }

        /// <summary>Plays when combined-block springs break apart; several springs in one frame play once.</summary>
        public static void SpringBroken()
        {
            if (config == null)
                return;

            int frame = Time.frameCount;
            if (frame == lastSpringBreakFrame)
                return;

            lastSpringBreakFrame = frame;
            Play(springBreaks.Next(), config.SpringBreakVolume);
        }

        /// <summary>Plays when an expired Bomb block bursts. A level fails at most once, so no frame guard.</summary>
        public static void BombExploded()
        {
            if (config == null)
                return;

            Play(bombExplosions.Next(), config.BombExplosionVolume);
        }

        /// <summary>
        /// Played once per frame when an armed Bomb block begins shredding at the cutter,
        /// replacing the normal continuous shredding loop for that feed. Returns false when
        /// no BombShredClips are assigned so callers fall back to the normal shred loop.
        /// </summary>
        public static bool TryPlayBombShred()
        {
            if (config == null || !HasAssignedClip(config.BombShredClips))
                return false;

            int frame = Time.frameCount;
            if (frame == lastBombShredFrame)
                return true;

            AudioClip clip = bombShreds.Next();
            if (clip == null)
                return false;

            lastBombShredFrame = frame;
            Play(clip, config.BombShredVolume);
            return true;
        }

        /// <summary>Plays once when the level win panel is revealed and briefly ducks background music.</summary>
        public static void LevelCompleted(AudioClip fallbackClip = null)
        {
            if (!IsSoundEnabled)
                return;

            int frame = Time.frameCount;
            if (frame == lastLevelWinFrame)
                return;

            AudioClip clip = config != null ? levelWins.Next() : null;
            if (clip == null)
                clip = fallbackClip;
            if (clip == null)
                return;

            lastLevelWinFrame = frame;
            float volume = config != null ? config.LevelWinVolume : 1f;
            Play(clip, volume);
            DuckBackgroundMusic();
        }

        /// <summary>Plays with each firework of the win celebration; several in one frame play once.</summary>
        public static void FireworkBurst()
        {
            if (config != null) PlayOncePerFrame(fireworkBursts, config.FireworkBurstVolume);
        }

        /// <summary>Plays when the Hammer flies onto the board.</summary>
        public static void HammerEntrance()
        {
            if (config != null) PlayOncePerFrame(hammerEntranceCue, config.HammerEntranceVolume);
        }

        /// <summary>Plays when the Hammer strikes down, just before its hit cue.</summary>
        public static void HammerSwing()
        {
            if (config != null) PlayOncePerFrame(hammerSwingCue, config.HammerSwingVolume);
        }

        /// <summary>Plays when a Key or Scissor leaves for its Lock or Rope.</summary>
        public static void UnlockFlight()
        {
            if (config != null) PlayOncePerFrame(unlockFlightCue, config.UnlockFlightVolume);
        }

        /// <summary>Plays when the tag of a hard level pops in.</summary>
        public static void DifficultyTagPopped()
        {
            if (config != null) PlayOncePerFrame(difficultyTagCue, config.DifficultyTagVolume);
        }

        /// <summary>Plays when bought time reaches the level timer.</summary>
        public static void TimeAdded()
        {
            if (config != null) PlayOncePerFrame(timeAddedCue, config.TimeAddedVolume);
        }

        /// <summary>Plays when the Freeze Timer runs out and its frost melts.</summary>
        public static void FreezeTimerEnded()
        {
            if (config != null) PlayOncePerFrame(freezeTimerEndCue, config.FreezeTimerEndVolume);
        }

        /// <summary>Plays when the medallion or the second word of the win logo pops in.</summary>
        public static void LogoPartPopped()
        {
            if (config != null) PlayOncePerFrame(logoPartCue, config.LogoPartVolume);
        }

        /// <summary>Plays with each letter of the first word of the win logo.</summary>
        public static void LogoLetterPopped()
        {
            if (config != null) PlayOncePerFrame(logoLetterCue, config.LogoLetterVolume);
        }

        /// <summary>Plays when the confetti of the reward screen starts.</summary>
        public static void ConfettiBurst()
        {
            if (config != null) PlayOncePerFrame(confettiCue, config.ConfettiVolume);
        }

        /// <summary>Plays when an ad doubles the coins of a win.</summary>
        public static void CoinsDoubled()
        {
            if (config != null) PlayOncePerFrame(coinsDoubledCue, config.CoinsDoubledVolume);
        }

        /// <summary>Plays when the win streak gives unlimited lives.</summary>
        public static void UnlimitedLivesEarned()
        {
            if (config != null) PlayOncePerFrame(unlimitedLivesCue, config.UnlimitedLivesVolume);
        }

        /// <summary>Plays when the player gets lives for coins or an ad.</summary>
        public static void LivesRefilled()
        {
            if (config != null) PlayOncePerFrame(livesRefilledCue, config.LivesRefilledVolume);
        }

        /// <summary>Plays while the Home play button charges up to the next level.</summary>
        public static void PlayButtonCharged()
        {
            if (config != null) PlayOncePerFrame(playButtonChargeCue, config.PlayButtonChargeVolume);
        }

        /// <summary>Plays when the charged Home play button throws its sparks.</summary>
        public static void PlayButtonSparked()
        {
            if (config != null) PlayOncePerFrame(playButtonSparksCue, config.PlayButtonSparksVolume);
        }

        /// <summary>Plays when a panel without a cue of its own opens.</summary>
        public static void PanelOpened()
        {
            if (config != null) PlayOncePerFrame(panelOpenCue, config.PanelOpenVolume);
        }

        /// <summary>Plays when a panel without a cue of its own closes.</summary>
        public static void PanelClosed()
        {
            if (config != null) PlayOncePerFrame(panelCloseCue, config.PanelCloseVolume);
        }

        /// <summary>Plays when the loading cover closes over the scene that is left.</summary>
        public static void CoverClosing()
        {
            if (config != null) PlayOncePerFrame(coverCloseCue, config.CoverCloseVolume);
        }

        /// <summary>Plays when the loading cover opens on the new scene.</summary>
        public static void CoverOpening()
        {
            if (config != null) PlayOncePerFrame(coverOpenCue, config.CoverOpenVolume);
        }

        /// <summary>Plays once when the level fail popup is revealed and briefly ducks background music.</summary>
        public static void LevelFailed()
        {
            if (config == null || !IsSoundEnabled)
                return;

            int frame = Time.frameCount;
            if (frame == lastLevelFailFrame)
                return;

            AudioClip clip = levelFails.Next();
            if (clip == null)
                return;

            lastLevelFailFrame = frame;
            Play(clip, config.LevelFailVolume);
            DuckBackgroundMusic();
        }

        /// <summary>Plays once when the New Feature or New Booster unlock popup opens.</summary>
        public static void FeatureUnlocked()
        {
            if (config == null)
                return;

            int frame = Time.frameCount;
            if (frame == lastFeatureUnlockFrame)
                return;

            lastFeatureUnlockFrame = frame;
            Play(featureUnlocks.Next(), config.FeatureUnlockVolume);
        }

        /// <summary>
        /// Plays one level-entrance cue while the board pieces animate onto
        /// screen. Returns the played clip length (0 when nothing played) so
        /// the caller can repeat the cue until placement ends.
        /// </summary>
        public static float LevelEntrance()
        {
            if (config == null || !IsSoundEnabled)
                return 0f;

            int frame = Time.frameCount;
            if (frame == lastLevelEntranceFrame)
                return 0f;

            AudioClip clip = levelEntrances.Next();
            if (clip == null)
                return 0f;

            lastLevelEntranceFrame = frame;
            Play(clip, config.LevelEntranceVolume);
            return clip.length;
        }

        /// <summary>
        /// How many back-to-back entrance cues cover a placement of the given
        /// length, so the entrance sound lasts until the last piece lands.
        /// </summary>
        public static int GetLevelEntranceCueCount(float placementDuration, float clipLength)
        {
            if (clipLength <= 0f || placementDuration <= clipLength)
                return 1;

            return Mathf.CeilToInt(placementDuration / clipLength - LevelEntranceCueCountTolerance);
        }

        /// <summary>
        /// Plays while shredded voxels fill the progress bar, rate-limited. It
        /// uses the shredder combo source, so it carries the current combo pitch
        /// and other cues keep theirs.
        /// </summary>
        public static void ProgressBarFilled()
        {
            if (config == null)
                return;

            float now = Time.unscaledTime;
            if (now < nextBarFillSoundTime)
                return;

            nextBarFillSoundTime = now + config.BarFillMinInterval;
            Play(shredderComboSource != null ? shredderComboSource : source, barFills.Next(), config.BarFillVolume);
        }

        /// <summary>
        /// Plays a block of the structure being built. The longer the hold, the higher the
        /// note, on a source of its own so other cues keep their pitch.
        /// </summary>
        /// <param name="blockInHold">One for the first block of a hold.</param>
        public static void BuildBlockLanded(int blockInHold)
        {
            float now = Time.unscaledTime;
            if (config == null || buildBlockSource == null || now < nextBuildBlockSoundTime)
                return;

            nextBuildBlockSoundTime = now + config.BuildBlockMinInterval;
            IReadOnlyList<int> notes = config.BuildBlockNotes;
            if (notes.Count > 0)
            {
                int note = BuildMelody.ResolveNote(
                    (Mathf.Max(1, blockInHold) - 1) / config.BuildBlocksPerNote, notes.Count, config.BuildLoopNotes);
                buildBlockSource.pitch = Mathf.Pow(2f, notes[note] / 12f);
            }

            Play(buildBlockSource, buildBlocks.Next(), config.BuildBlockVolume);
        }

        public static void StructureFinished()
        {
            if (config != null)
                Play(structureFinishes.Next(), config.StructureFinishedVolume);
        }

        /// <summary>
        /// Plays the piece-completed cue once per frame. Completions that follow
        /// each other within the combo window rise in pitch on the dedicated
        /// combo source, so other one-shots on the shared source keep their pitch.
        /// Returns the combo step (0 = first in a chain) so visuals can follow
        /// the same chain; completions in the same frame share one step.
        /// </summary>
        /// <summary>
        /// The combo step the next completion would get if it happened now (0
        /// once the combo window has passed). Read-only; lets feed visuals
        /// intensify with the same chain the sound follows.
        /// </summary>
        public static int NextShredderComboStep
        {
            get
            {
                if (config == null ||
                    Time.unscaledTime - lastShredderCompletionTime > config.ShredderComboResetSeconds)
                {
                    return 0;
                }

                return Mathf.Min(shredderComboStep + 1, config.ShredderComboMaxSteps);
            }
        }

        public static int ShredderPieceCompleted()
        {
            if (config == null)
                return 0;

            int frame = Time.frameCount;
            if (frame == lastShredderCompletionFrame)
                return shredderComboStep;

            lastShredderCompletionFrame = frame;
            float now = Time.unscaledTime;
            shredderComboStep = now - lastShredderCompletionTime > config.ShredderComboResetSeconds
                ? 0
                : Mathf.Min(shredderComboStep + 1, config.ShredderComboMaxSteps);
            lastShredderCompletionTime = now;

            AudioClip clip = shredderPieceCompletions.Next();
            if (shredderComboSource == null)
            {
                Play(clip, config.ShredderPieceCompletedVolume);
                return shredderComboStep;
            }

            shredderComboSource.pitch = Mathf.Pow(2f, shredderComboStep * config.ShredderComboSemitoneStep / 12f);
            Play(shredderComboSource, clip, config.ShredderPieceCompletedVolume);
            return shredderComboStep;
        }

        /// <summary>
        /// Controls the looping countdown-urgency clock ticking track. Stops immediately
        /// whenever the countdown pauses, freezes, exits the urgency window, or sound is muted.
        /// </summary>
        public static void SetClockTickingActive(bool active)
        {
            if (clockTickingRequested == active)
            {
                if (active && clockTickingSource != null && IsSoundEnabled &&
                    clockTickingSource.clip != null && !clockTickingSource.isPlaying)
                {
                    clockTickingSource.Play();
                }
                return;
            }

            clockTickingRequested = active;
            UpdateClockTickingPlayback();
        }

        public static void SetBombFuseBurningSource(AudioSource bombFuseAudioSource)
        {
            if (bombFuseBurningSource != null && bombFuseBurningSource != bombFuseAudioSource && bombFuseBurningSource.isPlaying)
                bombFuseBurningSource.Stop();

            bombFuseBurningSource = bombFuseAudioSource;
            if (bombFuseBurningSource != null)
            {
                bombFuseBurningSource.playOnAwake = false;
                bombFuseBurningSource.loop = true;
                bombFuseBurningSource.spatialBlend = 0f;
                bombFuseBurningSource.clip = config != null ? config.BombFuseBurningClip : null;
                bombFuseBurningSource.volume = config != null ? config.BombFuseBurningVolume : 1f;
                if (bombFuseBurningSource.isPlaying)
                    bombFuseBurningSource.Stop();
            }

            UpdateBombFuseBurningPlayback();
        }

        /// <summary>
        /// Tracks active urgent bombs (final 10 seconds) so the looping fuse-burning track
        /// plays continuously across that window without overlapping or cutting off prematurely.
        /// </summary>
        public static void SetBombUrgencyBurning(int bombInstanceId, bool active)
        {
            SetBombUrgencyBurning(bombInstanceId, active, 1f);
        }

        /// <summary>
        /// Updates urgency (0 at window start -> 1 at explosion) for an active burning bomb so
        /// fuse audio scales smoothly upward as the bomb approaches detonation.
        /// </summary>
        public static void SetBombUrgencyBurning(int bombInstanceId, bool active, float normalizedUrgency)
        {
            if (active)
            {
                float clamped = Mathf.Clamp01(normalizedUrgency);
                bool hadEntry = urgentBurningBombUrgencies.TryGetValue(bombInstanceId, out float previous);
                bool urgencyChanged = !hadEntry || Mathf.Abs(clamped - previous) >= .002f;
                if (urgencyChanged)
                    urgentBurningBombUrgencies[bombInstanceId] = clamped;

                bool needsPlaybackStart = bombFuseBurningSource != null && IsSoundEnabled &&
                    !bombFuseBurningPaused && !bombFuseBurningSource.isPlaying;
                if (!urgencyChanged && !needsPlaybackStart)
                    return;

                if (hadEntry && !needsPlaybackStart && bombFuseBurningSource != null && bombFuseBurningSource.isPlaying && config != null)
                {
                    bombFuseBurningSource.volume = ComputeBombFuseBurningVolume();
                    return;
                }
            }
            else if (!urgentBurningBombUrgencies.Remove(bombInstanceId))
            {
                return;
            }

            UpdateBombFuseBurningPlayback();
        }

        public static void SetBombFuseBurningPaused(bool paused)
        {
            if (bombFuseBurningPaused == paused)
                return;

            bombFuseBurningPaused = paused;
            UpdateBombFuseBurningPlayback();
        }

        public static void ClearAllBombFuseBurning()
        {
            urgentBurningBombUrgencies.Clear();
            bombFuseBurningPaused = false;
            UpdateBombFuseBurningPlayback();
        }

        private static void EnsurePreferenceLoaded()
        {
            if (preferenceLoaded)
                return;

            soundEnabled = PlayerPrefs.GetInt(SoundPreferenceKey, 1) != 0;
            preferenceLoaded = true;
            AudioListener.volume = 1f;
        }

        private static void EnsureVolumeLoaded()
        {
            if (volumeLoaded)
                return;

            soundVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SoundVolumeKey, 1f));
            musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, 1f));
            volumeLoaded = true;
        }

        private static void ApplySoundVolumeToActiveLoops()
        {
            UpdateClockTickingVolumeIfPlaying();
            if (bombFuseBurningSource != null && bombFuseBurningSource.isPlaying)
                bombFuseBurningSource.volume = ComputeBombFuseBurningVolume();
            if (freezeTimerSequenceSource != null && freezeTimerSequenceSource.isPlaying)
                UpdateFreezeTimerSequenceVolume();
        }

        private static void UpdateFreezeTimerSequenceVolume()
        {
            if (config == null)
                return;

            float baseVolume = freezeTimerAudioStage == FreezeTimerAudioStage.CenterTicking
                ? config.FreezeTimerCenterTickingVolume
                : freezeTimerAudioStage == FreezeTimerAudioStage.EntranceSwish
                    ? config.FreezeTimerEntranceSwishVolume
                    : config.FreezeTimerFlightSwishVolume;
            freezeTimerSequenceSource.volume = baseVolume * SoundVolume;
        }

        private static void EnsureMusicPreferenceLoaded()
        {
            if (musicPreferenceLoaded)
                return;

            musicEnabled = PlayerPrefs.GetInt(MusicPreferenceKey, 1) != 0;
            musicPreferenceLoaded = true;
        }

        private static void ApplySoundState(bool enabled)
        {
            // Keep AudioListener active so SFX mute never silences independent background music.
            AudioListener.pause = false;
            AudioListener.volume = 1f;
            if (source != null)
            {
                source.mute = !enabled;
                if (!enabled)
                    source.Stop();
            }

            if (shredderComboSource != null)
            {
                shredderComboSource.mute = !enabled;
                if (!enabled)
                    shredderComboSource.Stop();
            }

            if (buildBlockSource != null)
            {
                buildBlockSource.mute = !enabled;
                if (!enabled)
                    buildBlockSource.Stop();
            }

            if (pieceLandingSource != null)
            {
                pieceLandingSource.mute = !enabled;
                if (!enabled)
                    pieceLandingSource.Stop();
            }

            if (freezeTimerSequenceSource != null)
            {
                freezeTimerSequenceSource.mute = !enabled;
                if (!enabled)
                {
                    if (freezeTimerSequenceSource.isPlaying)
                        freezeTimerSequenceSource.Stop();
                }
                else if (freezeTimerAudioStage == FreezeTimerAudioStage.CenterTicking)
                {
                    UpdateFreezeTimerCenterTickingPlayback(forceRestart: false);
                }
            }

            UpdateClockTickingPlayback();
            UpdateBombFuseBurningPlayback();

            SoundEnabledChanged?.Invoke(enabled);
        }

        private static void ApplyMusicState(bool enabled)
        {
            if (!enabled)
                KillMusicDuckSequence();
            UpdateBackgroundMusicPlayback();
            MusicEnabledChanged?.Invoke(enabled);
        }

        private static void DuckBackgroundMusic()
        {
            if (backgroundMusicSource == null || !IsMusicEnabled || !backgroundMusicSource.isPlaying)
                return;

            float duckMultiplier = config != null ? config.MusicJingleDuckMultiplier : .2f;
            float holdSeconds = config != null ? config.MusicJingleDuckDuration : .85f;
            float recoverSeconds = config != null ? config.MusicJingleDuckRecoverDuration : .35f;

            musicDuckSequence?.Kill();
            musicDuckSequence = DOTween.Sequence()
                .Append(DOTween.To(musicDuckGetter, musicDuckSetter, duckMultiplier, .06f).SetEase(Ease.OutQuad))
                .AppendInterval(holdSeconds)
                .Append(DOTween.To(musicDuckGetter, musicDuckSetter, 1f, recoverSeconds).SetEase(Ease.InOutSine))
                .SetUpdate(true)
                .SetLink(backgroundMusicSource.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        /// <summary>
        /// Lowers the music while any reason is set and brings it back when the last one is
        /// cleared. Other sounds keep their volume.
        /// </summary>
        public static void SetMusicQuiet(MusicQuietReason reason, bool isQuiet)
        {
            MusicQuietReason reasons = isQuiet ? musicQuietReasons | reason : musicQuietReasons & ~reason;
            if (reasons == musicQuietReasons)
                return;

            bool wasQuiet = musicQuietReasons != MusicQuietReason.None;
            musicQuietReasons = reasons;
            bool becomesQuiet = reasons != MusicQuietReason.None;
            if (becomesQuiet == wasQuiet)
                return;

            musicQuietTween?.Kill();
            musicQuietTween = null;
            float factor = becomesQuiet ? (config != null ? config.MusicQuietMultiplier : .25f) : 1f;
            if (backgroundMusicSource == null || !backgroundMusicSource.isPlaying)
            {
                ApplyMusicQuietFactor(factor);
                return;
            }

            musicQuietTween = DOTween
                .To(musicQuietGetter, musicQuietSetter, factor, config != null ? config.MusicQuietFadeDuration : .5f)
                .SetEase(Ease.InOutSine)
                .SetUpdate(true)
                .SetLink(backgroundMusicSource.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        private static void ApplyMusicQuietFactor(float factor)
        {
            musicQuietFactor = Mathf.Clamp01(factor);
            if (backgroundMusicSource != null)
                backgroundMusicSource.volume = ComputeBackgroundMusicVolume();
        }

        /// <summary>
        /// Starts the music over when the player comes from the other place. Levels that follow
        /// each other, retries included, keep it playing.
        /// </summary>
        public static void EnterMusicPlace(MusicPlace place)
        {
            bool cameFromElsewhere = musicPlace != MusicPlace.None && musicPlace != place;
            musicPlace = place;
            // The win screens are gone with their scene.
            SetMusicQuiet(MusicQuietReason.WinScreens, false);
            if (!cameFromElsewhere || backgroundMusicSource == null)
                return;

            if (!backgroundMusicSource.isPlaying)
            {
                StartBackgroundMusicOver();
                return;
            }

            musicDuckSequence?.Kill();
            musicDuckSequence = DOTween.Sequence()
                .Append(DOTween.To(musicDuckGetter, musicDuckSetter, 0f, config != null ? config.MusicRestartFadeDuration : .25f)
                    .SetEase(Ease.OutQuad))
                .AppendCallback(StartBackgroundMusicOver)
                .SetUpdate(true)
                .SetLink(backgroundMusicSource.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        private static void StartBackgroundMusicOver()
        {
            backgroundMusicTrackIndex = 0;
            backgroundMusicSource.Stop();
            ApplyBackgroundMusicDuckFactor(1f);
            UpdateBackgroundMusicPlayback();
        }

        private static void KillMusicDuckSequence()
        {
            musicDuckSequence?.Kill();
            musicDuckSequence = null;
            ApplyBackgroundMusicDuckFactor(1f);
        }

        private static void ApplyBackgroundMusicDuckFactor(float factor)
        {
            backgroundMusicDuckFactor = Mathf.Clamp01(factor);
            if (backgroundMusicSource != null)
                backgroundMusicSource.volume = ComputeBackgroundMusicVolume();
        }

        private static float ComputeBackgroundMusicVolume()
        {
            return (config != null ? config.BackgroundMusicVolume : .35f) *
                   backgroundMusicDuckFactor * musicQuietFactor * MusicVolume;
        }

        private static void UpdateBackgroundMusicPlayback()
        {
            if (backgroundMusicSource == null)
                return;

            bool enabled = IsMusicEnabled;
            backgroundMusicSource.mute = !enabled;

            AudioClip clip = ResolveBackgroundMusicClip(out bool isPlaylist);
            if (!enabled || clip == null)
            {
                KillBackgroundMusicTrackTimer();
                if (backgroundMusicSource.isPlaying)
                    backgroundMusicSource.Pause();
                return;
            }

            EnsureClipLoaded(clip);
            if (backgroundMusicSource.clip != clip)
                backgroundMusicSource.clip = clip;

            // A single track keeps the engine loop; a playlist advances through the track timer instead.
            backgroundMusicSource.loop = !isPlaylist;
            backgroundMusicSource.spatialBlend = 0f;
            backgroundMusicSource.volume = ComputeBackgroundMusicVolume();

            if (!backgroundMusicSource.isPlaying)
                backgroundMusicSource.Play();

            if (isPlaylist)
                ScheduleBackgroundMusicTrackTimer(clip);
            else
                KillBackgroundMusicTrackTimer();
        }

        /// <summary>Returns the current track; <paramref name="isPlaylist"/> is true when more than one track is configured.</summary>
        private static AudioClip ResolveBackgroundMusicClip(out bool isPlaylist)
        {
            IReadOnlyList<AudioClip> playlist = config != null ? config.BackgroundMusicPlaylist : null;
            int count = playlist != null ? playlist.Count : 0;
            if (count == 0)
            {
                isPlaylist = false;
                return backgroundMusicSource.clip;
            }

            isPlaylist = count > 1;
            backgroundMusicTrackIndex %= count;
            return playlist[backgroundMusicTrackIndex];
        }

        private static void ScheduleBackgroundMusicTrackTimer(AudioClip clip)
        {
            KillBackgroundMusicTrackTimer();
            float remaining = Mathf.Max(clip.length - backgroundMusicSource.time, BackgroundMusicTrackMinTimerSeconds);
            backgroundMusicTrackTimer = DOVirtual.DelayedCall(remaining, backgroundMusicTrackTimerCallback, ignoreTimeScale: true)
                .SetLink(backgroundMusicSource.gameObject, LinkBehaviour.KillOnDisable);
        }

        private static void OnBackgroundMusicTrackTimer()
        {
            backgroundMusicTrackTimer = null;
            if (backgroundMusicSource == null || !IsMusicEnabled)
                return;

            AudioClip clip = backgroundMusicSource.clip;
            bool trackEnded = clip == null ||
                              !backgroundMusicSource.isPlaying ||
                              clip.length - backgroundMusicSource.time <= BackgroundMusicTrackEndToleranceSeconds;
            if (trackEnded)
                backgroundMusicTrackIndex++;

            // Not ended (e.g. audio was paused while the app was backgrounded): reschedule from the real position.
            UpdateBackgroundMusicPlayback();
        }

        private static void KillBackgroundMusicTrackTimer()
        {
            backgroundMusicTrackTimer?.Kill();
            backgroundMusicTrackTimer = null;
        }

        private static void UpdateFreezeTimerCenterTickingPlayback(bool forceRestart)
        {
            PlayFreezeTimerSequenceClip(
                FreezeTimerAudioStage.CenterTicking,
                config != null ? config.FreezeTimerCenterTickingClip : null,
                config != null ? config.FreezeTimerCenterTickingVolume : 1f,
                loop: true,
                forceRestart: forceRestart);
        }

        private static void PlayFreezeTimerSequenceClip(
            FreezeTimerAudioStage stage,
            AudioClip clip,
            float volume,
            bool loop,
            bool forceRestart)
        {
            freezeTimerAudioStage = stage;
            if (freezeTimerSequenceSource == null)
                return;

            bool enabled = IsSoundEnabled;
            freezeTimerSequenceSource.mute = !enabled;

            if (!enabled || config == null || clip == null)
            {
                if (freezeTimerSequenceSource.isPlaying)
                    freezeTimerSequenceSource.Stop();
                return;
            }

            if (!forceRestart && freezeTimerSequenceSource.isPlaying && freezeTimerSequenceSource.clip == clip)
            {
                freezeTimerSequenceSource.volume = volume * SoundVolume;
                freezeTimerSequenceSource.loop = loop;
                return;
            }

            if (freezeTimerSequenceSource.isPlaying)
                freezeTimerSequenceSource.Stop();

            EnsureClipLoaded(clip);
            freezeTimerSequenceSource.playOnAwake = false;
            freezeTimerSequenceSource.spatialBlend = 0f;
            freezeTimerSequenceSource.pitch = 1f;
            freezeTimerSequenceSource.loop = loop;
            freezeTimerSequenceSource.clip = clip;
            freezeTimerSequenceSource.volume = volume * SoundVolume;
            freezeTimerSequenceSource.Play();
        }

        private static void UpdateClockTickingPlayback()
        {
            if (clockTickingSource == null)
                return;

            bool enabled = IsSoundEnabled;
            clockTickingSource.mute = !enabled;

            if (!clockTickingRequested || !enabled || config == null || config.ClockTickingClip == null)
            {
                if (clockTickingSource.isPlaying)
                    clockTickingSource.Stop();
                return;
            }

            EnsureClipLoaded(config.ClockTickingClip);
            if (clockTickingSource.clip != config.ClockTickingClip)
                clockTickingSource.clip = config.ClockTickingClip;
            clockTickingSource.volume = ComputeClockTickingVolume();
            clockTickingSource.loop = true;

            if (!clockTickingSource.isPlaying)
                clockTickingSource.Play();
        }

        private static float ComputeClockTickingVolume()
        {
            if (config == null)
                return 1f;

            bool bombFuseActive = !bombFuseBurningPaused &&
                urgentBurningBombUrgencies.Count > 0 &&
                config.BombFuseBurningClip != null;
            float volume = bombFuseActive
                ? config.ClockTickingVolume * config.ClockTickingBombDuckMultiplier
                : config.ClockTickingVolume;
            return volume * SoundVolume;
        }

        private static void UpdateClockTickingVolumeIfPlaying()
        {
            if (clockTickingSource != null && clockTickingSource.isPlaying)
                clockTickingSource.volume = ComputeClockTickingVolume();
        }

        private static void UpdateBombFuseBurningPlayback()
        {
            if (bombFuseBurningSource == null)
            {
                UpdateClockTickingVolumeIfPlaying();
                return;
            }

            bool enabled = IsSoundEnabled;
            bombFuseBurningSource.mute = !enabled;

            if (urgentBurningBombUrgencies.Count == 0 || !enabled || config == null || config.BombFuseBurningClip == null)
            {
                if (bombFuseBurningSource.isPlaying)
                    bombFuseBurningSource.Stop();
                UpdateClockTickingVolumeIfPlaying();
                return;
            }

            if (bombFuseBurningPaused)
            {
                if (bombFuseBurningSource.isPlaying)
                    bombFuseBurningSource.Pause();
                UpdateClockTickingVolumeIfPlaying();
                return;
            }

            EnsureClipLoaded(config.BombFuseBurningClip);
            if (bombFuseBurningSource.clip != config.BombFuseBurningClip)
                bombFuseBurningSource.clip = config.BombFuseBurningClip;
            bombFuseBurningSource.playOnAwake = false;
            bombFuseBurningSource.volume = ComputeBombFuseBurningVolume();
            bombFuseBurningSource.loop = true;

            if (!bombFuseBurningSource.isPlaying)
                bombFuseBurningSource.Play();

            UpdateClockTickingVolumeIfPlaying();
        }

        private static float ComputeBombFuseBurningVolume()
        {
            if (config == null)
                return 1f;

            float peak = config.BombFuseBurningVolume;
            float maxUrgency = 0f;
            foreach (float urgency in urgentBurningBombUrgencies.Values)
            {
                if (urgency > maxUrgency)
                    maxUrgency = urgency;
            }

            // Even loudness steps (constant dB per second) keep the rise audible right up to the explosion;
            // a linear amplitude ramp flattens out perceptually in the last seconds.
            float startScale = Mathf.Max(.01f, config.BombFuseBurningStartVolumeScale);
            return peak * Mathf.Pow(startScale, 1f - Mathf.Clamp01(maxUrgency)) * SoundVolume;
        }

        /// <summary>Several requests for the same cue in one frame play once.</summary>
        private static void PlayOncePerFrame(ShuffledClipSequence cue, float volume)
        {
            if (cue.TryClaimFrame(Time.frameCount))
                Play(cue.Next(), volume);
        }

        private static void Play(AudioClip clip, float volume)
        {
            Play(source, clip, volume);
        }

        private static void Play(AudioSource target, AudioClip clip, float volume)
        {
            if (clip == null || target == null || !IsSoundEnabled)
                return;

            EnsureClipLoaded(clip);
            target.PlayOneShot(clip, volume * SoundVolume);
        }

        private static void EnsureClipLoaded(AudioClip clip)
        {
            if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
                clip.LoadAudioData();
        }

        /// <summary>
        /// Plays every clip once in random order, then reshuffles. With two or more clips the
        /// first clip of a new round never repeats the last clip of the previous round.
        /// </summary>
        private sealed class ShuffledClipSequence
        {
            private AudioClip[] clips;
            private int[] order = new int[0];
            private int cursor;
            private int lastIndex = -1;
            private int claimedFrame = -1;

            public void Reset(AudioClip[] value)
            {
                clips = value;
                int count = clips != null ? clips.Length : 0;
                if (order.Length != count)
                    order = new int[count];
                cursor = count;
                lastIndex = -1;
                claimedFrame = -1;
            }

            /// <summary>False when this frame was already claimed.</summary>
            public bool TryClaimFrame(int frame)
            {
                if (claimedFrame == frame)
                    return false;

                claimedFrame = frame;
                return true;
            }

            public AudioClip Next()
            {
                if (order.Length == 0)
                    return null;

                if (cursor >= order.Length)
                    Reshuffle();

                lastIndex = order[cursor++];
                return clips[lastIndex];
            }

            private void Reshuffle()
            {
                for (int index = 0; index < order.Length; index++)
                    order[index] = index;

                for (int index = order.Length - 1; index > 0; index--)
                {
                    int swapIndex = UnityEngine.Random.Range(0, index + 1);
                    (order[index], order[swapIndex]) = (order[swapIndex], order[index]);
                }

                if (order.Length > 1 && order[0] == lastIndex)
                    (order[0], order[order.Length - 1]) = (order[order.Length - 1], order[0]);

                cursor = 0;
            }
        }
    }
}
