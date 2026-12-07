using System;
using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Infrastructure.Services
{
    /// <summary>
    /// Process-wide presentation adapter for sound cues and global mute state, mirroring <see cref="HapticFeedbackRuntime"/>.
    /// It owns no gameplay state. The scene bootstrap supplies the config and the AudioSource that plays the cues.
    /// </summary>
    public static class SoundFeedbackRuntime
    {
        public const string SoundPreferenceKey = "GravityPuzzle.SoundEnabled";

        private static SoundFeedbackConfig config;
        private static AudioSource source;
        private static AudioSource clockTickingSource;
        private static AudioSource shredderComboSource;
        private static int shredderComboStep;
        private static float lastShredderCompletionTime = float.NegativeInfinity;
        private static int lastShredderCompletionFrame = -1;
        private static bool preferenceLoaded;
        private static bool soundEnabled = true;
        private static bool clockTickingRequested;
        private static int lastElevatorOpenFrame = -1;
        private static int lastBoxCounterStepFrame = -1;
        private static int lastBoxBreakFrame = -1;
        private static int lastIceCounterStepFrame = -1;
        private static int lastIceBreakFrame = -1;
        private static int lastKeyUnlockFrame = -1;
        private static int lastSpringBreakFrame = -1;
        private static int lastScissorCutFrame = -1;
        private static readonly ShuffledClipSequence buttonClicks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence pieceDrops = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence hammerBreaks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence freezeTimerImpacts = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence rocketLaunches = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence elevatorOpens = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence boxCounterSteps = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence boxBreaks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence shredderPieceCompletions = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence barFills = new ShuffledClipSequence();
        private static float nextBarFillSoundTime;
        private static readonly ShuffledClipSequence iceCounterSteps = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence iceBreaks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence keyUnlocks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence springBreaks = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence bombExplosions = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence coinsCollected = new ShuffledClipSequence();
        private static readonly ShuffledClipSequence scissorCuts = new ShuffledClipSequence();

        public static event Action<bool> SoundEnabledChanged;

        public static bool IsSoundEnabled
        {
            get
            {
                EnsurePreferenceLoaded();
                return soundEnabled;
            }
        }

        public static void Configure(
            SoundFeedbackConfig value,
            AudioSource audioSource,
            AudioSource clockTickSource = null,
            AudioSource shredderComboAudioSource = null)
        {
            if (clockTickingSource != null && clockTickingSource != clockTickSource && clockTickingSource.isPlaying)
                clockTickingSource.Stop();

            config = value;
            source = audioSource;
            clockTickingSource = clockTickSource;
            shredderComboSource = shredderComboAudioSource;
            if (shredderComboSource != null)
            {
                shredderComboSource.playOnAwake = false;
                shredderComboSource.loop = false;
            }
            shredderComboStep = 0;
            lastShredderCompletionTime = float.NegativeInfinity;
            lastShredderCompletionFrame = -1;
            clockTickingRequested = false;
            lastElevatorOpenFrame = -1;
            lastBoxCounterStepFrame = -1;
            lastBoxBreakFrame = -1;
            lastIceCounterStepFrame = -1;
            lastIceBreakFrame = -1;
            lastKeyUnlockFrame = -1;
            lastSpringBreakFrame = -1;
            lastScissorCutFrame = -1;

            buttonClicks.Reset(config != null ? config.ButtonClickClips : null);
            pieceDrops.Reset(config != null ? config.PieceDropClips : null);
            hammerBreaks.Reset(config != null ? config.HammerBreakClips : null);
            freezeTimerImpacts.Reset(config != null ? config.FreezeTimerImpactClips : null);
            rocketLaunches.Reset(config != null ? config.RocketLaunchClips : null);
            elevatorOpens.Reset(config != null ? config.ElevatorOpenClips : null);
            boxCounterSteps.Reset(config != null ? config.BoxCounterStepClips : null);
            boxBreaks.Reset(config != null ? config.BoxBreakClips : null);
            shredderPieceCompletions.Reset(config != null ? config.ShredderPieceCompletedClips : null);
            barFills.Reset(config != null ? config.BarFillClips : null);
            nextBarFillSoundTime = 0f;
            iceCounterSteps.Reset(config != null ? config.IceCounterStepClips : null);
            iceBreaks.Reset(config != null ? config.IceBreakClips : null);
            keyUnlocks.Reset(config != null ? config.KeyUnlockClips : null);
            springBreaks.Reset(config != null ? config.SpringBreakClips : null);
            bombExplosions.Reset(config != null ? config.BombExplosionClips : null);
            coinsCollected.Reset(config != null ? config.CoinCollectedClips : null);
            scissorCuts.Reset(config != null ? config.ScissorCutClips : null);

            if (clockTickingSource != null)
            {
                clockTickingSource.playOnAwake = false;
                clockTickingSource.loop = true;
                clockTickingSource.clip = config != null ? config.ClockTickingClip : null;
                clockTickingSource.volume = config != null ? config.ClockTickingVolume : 1f;
                if (clockTickingSource.isPlaying)
                    clockTickingSource.Stop();
            }

            soundEnabled = PlayerPrefs.GetInt(SoundPreferenceKey, 1) == 1;
            preferenceLoaded = true;
            ApplySoundState(soundEnabled);

            if (config == null)
                Debug.LogWarning("[Sound] SoundFeedbackConfig is not assigned on the bootstrap; sound cues are disabled.");
            else if (source == null)
                Debug.LogWarning("[Sound] No AudioSource is assigned on the bootstrap; sound cues are disabled.");
            else if (!soundEnabled)
                Debug.Log("[Sound] Audio started muted because GravityPuzzle.SoundEnabled = 0 in PlayerPrefs. Open Settings (or Gravity Puzzle/Audio/Unmute All Audio) to re-enable sound.");
        }

        /// <summary>Applies a sound preference toggle immediately to all active audio playback.</summary>
        public static void NotifyPreferenceChanged(bool enabled)
        {
            soundEnabled = enabled;
            preferenceLoaded = true;
            ApplySoundState(enabled);
        }

        /// <summary>Releases the sources when their owning scene object is destroyed.</summary>
        public static void Release(
            AudioSource audioSource,
            AudioSource clockTickSource = null,
            AudioSource shredderComboAudioSource = null)
        {
            if (source == audioSource)
                source = null;

            if (shredderComboAudioSource != null && shredderComboSource == shredderComboAudioSource)
                shredderComboSource = null;

            if (clockTickSource != null && clockTickingSource == clockTickSource)
            {
                if (clockTickingSource.isPlaying)
                    clockTickingSource.Stop();
                clockTickingSource = null;
                clockTickingRequested = false;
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

        public static void HammerBreak()
        {
            if (config != null) Play(hammerBreaks.Next(), config.HammerBreakVolume);
        }

        public static void FreezeTimerImpact()
        {
            if (config != null) Play(freezeTimerImpacts.Next(), config.FreezeTimerImpactVolume);
        }

        public static void RocketLaunch()
        {
            if (config != null) Play(rocketLaunches.Next(), config.RocketLaunchVolume);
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

        /// <summary>Every ice counter drops together, so the cue plays once per frame.</summary>
        public static void IceCounterStep()
        {
            if (config == null)
                return;

            int frame = Time.frameCount;
            if (frame == lastIceCounterStepFrame)
                return;

            lastIceCounterStepFrame = frame;
            Play(iceCounterSteps.Next(), config.IceCounterStepVolume);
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

        private static void EnsurePreferenceLoaded()
        {
            if (preferenceLoaded)
                return;

            soundEnabled = PlayerPrefs.GetInt(SoundPreferenceKey, 1) == 1;
            preferenceLoaded = true;
            AudioListener.volume = soundEnabled ? 1f : 0f;
        }

        private static void ApplySoundState(bool enabled)
        {
            AudioListener.pause = false;
            AudioListener.volume = enabled ? 1f : 0f;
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

            UpdateClockTickingPlayback();

            SoundEnabledChanged?.Invoke(enabled);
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
            clockTickingSource.volume = config.ClockTickingVolume;
            clockTickingSource.loop = true;

            if (!clockTickingSource.isPlaying)
                clockTickingSource.Play();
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
            target.PlayOneShot(clip, volume);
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

            public void Reset(AudioClip[] value)
            {
                clips = value;
                int count = clips != null ? clips.Length : 0;
                if (order.Length != count)
                    order = new int[count];
                cursor = count;
                lastIndex = -1;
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
