using UnityEngine;
using UnityEngine.UI;
using GravityPuzzle.Infrastructure.Services;
using System;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Owns the presentation-only interactions for the authored settings popup.
    /// Audio routing remains owned by the existing SettingsPanelButton component.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SettingsPopupView : MonoBehaviour
    {
        [SerializeField] private Button closeButton;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button quitButton;
        [SerializeField] private Button soundToggleButton;
        [SerializeField] private Button musicToggleButton;
        [SerializeField] private Button vibrationToggleButton;
        [SerializeField] private Image soundToggleImage;
        [SerializeField] private Image musicToggleImage;
        [SerializeField] private Image vibrationToggleImage;
        [SerializeField] private Sprite toggleOffSprite;
        [SerializeField] private Sprite toggleOnSprite;
        [Tooltip("Artist-authored red strike shown only while sound is disabled.")]
        [SerializeField] private GameObject soundDisabledIndicator;
        [Tooltip("Artist-authored red strike shown only while music is disabled.")]
        [SerializeField] private GameObject musicDisabledIndicator;
        [Tooltip("Artist-authored red strike shown only while haptics are disabled.")]
        [SerializeField] private GameObject vibrationDisabledIndicator;
        [Tooltip("Optional; authored by Gravity Puzzle/UI/Add Volume Sliders To Settings Panel.")]
        [SerializeField] private Slider soundVolumeSlider;
        [SerializeField] private Slider musicVolumeSlider;

        private bool soundEnabled;
        private bool musicEnabled;
        private bool vibrationEnabled;
        private PanelEntrancePresentation panelMotion;
        private PrototypeBoard pausedBoard;
        private PrototypeBoard idleHintPausedBoard;
        private Action quitPressed;

        public event Action Closed;
        public event Action<bool> SoundChanged;
        public event Action<bool> MusicChanged;
        public event Action<bool> VibrationChanged;

        private void Awake()
        {
            panelMotion = GetComponent<PanelEntrancePresentation>();
            soundEnabled = SoundFeedbackRuntime.IsSoundEnabled;
            musicEnabled = SoundFeedbackRuntime.IsMusicEnabled;
            vibrationEnabled = HapticFeedbackRuntime.IsVibrationEnabled;

            if (closeButton != null)
                closeButton.onClick.AddListener(Close);
            if (resumeButton != null)
                resumeButton.onClick.AddListener(Close);
            if (quitButton != null)
                quitButton.onClick.AddListener(HandleQuitPressed);
            if (soundToggleButton != null)
                soundToggleButton.onClick.AddListener(ToggleSoundVisual);
            if (musicToggleButton != null)
                musicToggleButton.onClick.AddListener(ToggleMusic);
            if (vibrationToggleButton != null)
                vibrationToggleButton.onClick.AddListener(ToggleVibration);

            if (soundVolumeSlider != null)
                soundVolumeSlider.onValueChanged.AddListener(OnSoundVolumeSliderChanged);
            if (musicVolumeSlider != null)
                musicVolumeSlider.onValueChanged.AddListener(OnMusicVolumeSliderChanged);

            SoundFeedbackRuntime.NotifyPreferenceChanged(soundEnabled);
            SoundFeedbackRuntime.NotifyMusicPreferenceChanged(musicEnabled);
            RefreshToggleVisuals();
            RefreshVolumeSliders();
        }

        private void OnEnable()
        {
            soundEnabled = SoundFeedbackRuntime.IsSoundEnabled;
            musicEnabled = SoundFeedbackRuntime.IsMusicEnabled;
            RefreshToggleVisuals();
            RefreshVolumeSliders();

            // The popup can be opened through a parent overlay as well as the
            // Settings button. Its active state is therefore the authoritative
            // presentation signal for this pause owner.
            if (pausedBoard != null)
                return;

            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (activeBoard != null)
            {
                if (activeBoard.TryPauseTimer(this))
                    pausedBoard = activeBoard;
                if (idleHintPausedBoard == null && activeBoard.TryPauseIdleHint(this))
                    idleHintPausedBoard = activeBoard;
            }
        }

        private void OnDisable()
        {
            ResumeTimer();
        }

        private void OnDestroy()
        {
            if (closeButton != null)
                closeButton.onClick.RemoveListener(Close);
            if (resumeButton != null)
                resumeButton.onClick.RemoveListener(Close);
            if (quitButton != null)
                quitButton.onClick.RemoveListener(HandleQuitPressed);
            if (soundToggleButton != null)
                soundToggleButton.onClick.RemoveListener(ToggleSoundVisual);
            if (musicToggleButton != null)
                musicToggleButton.onClick.RemoveListener(ToggleMusic);
            if (vibrationToggleButton != null)
                vibrationToggleButton.onClick.RemoveListener(ToggleVibration);
            if (soundVolumeSlider != null)
                soundVolumeSlider.onValueChanged.RemoveListener(OnSoundVolumeSliderChanged);
            if (musicVolumeSlider != null)
                musicVolumeSlider.onValueChanged.RemoveListener(OnMusicVolumeSliderChanged);

            ResumeTimer();
        }

        /// <summary>Shows the quit button. The settings stay open below whatever it leads to.</summary>
        public void OfferQuit(Action onQuitPressed)
        {
            quitPressed = onQuitPressed;
            quitButton.gameObject.SetActive(true);
        }

        private void HandleQuitPressed()
        {
            quitPressed?.Invoke();
        }

        private void Close()
        {
            Closed?.Invoke();
            if (panelMotion != null)
                panelMotion.Close();
            else
                gameObject.SetActive(false);
        }

        private void ToggleSoundVisual()
        {
            soundEnabled = !soundEnabled;
            SoundFeedbackRuntime.SetSoundPreference(soundEnabled);
            RefreshToggleVisuals();
            SoundChanged?.Invoke(soundEnabled);
        }

        private void ToggleMusic()
        {
            musicEnabled = !musicEnabled;
            SoundFeedbackRuntime.SetMusicPreference(musicEnabled);
            RefreshToggleVisuals();
            MusicChanged?.Invoke(musicEnabled);
        }

        private void ToggleVibration()
        {
            vibrationEnabled = !vibrationEnabled;
            HapticFeedbackRuntime.SetPreference(vibrationEnabled);
            VibrationChanged?.Invoke(vibrationEnabled);
            RefreshToggleVisuals();
        }

        private void OnSoundVolumeSliderChanged(float value)
        {
            SoundFeedbackRuntime.SetSoundVolume(value);
        }

        private void OnMusicVolumeSliderChanged(float value)
        {
            SoundFeedbackRuntime.SetMusicVolume(value);
        }

        private void RefreshVolumeSliders()
        {
            if (soundVolumeSlider != null)
                soundVolumeSlider.SetValueWithoutNotify(SoundFeedbackRuntime.SoundVolume);
            if (musicVolumeSlider != null)
                musicVolumeSlider.SetValueWithoutNotify(SoundFeedbackRuntime.MusicVolume);
        }

        private void RefreshToggleVisuals()
        {
            if (soundToggleImage != null)
                soundToggleImage.sprite = soundEnabled ? toggleOnSprite : toggleOffSprite;
            if (musicToggleImage != null)
                musicToggleImage.sprite = musicEnabled ? toggleOnSprite : toggleOffSprite;
            if (vibrationToggleImage != null)
                vibrationToggleImage.sprite = vibrationEnabled ? toggleOnSprite : toggleOffSprite;

            if (soundDisabledIndicator != null)
                soundDisabledIndicator.SetActive(!soundEnabled);
            if (musicDisabledIndicator != null)
                musicDisabledIndicator.SetActive(!musicEnabled);
            if (vibrationDisabledIndicator != null)
                vibrationDisabledIndicator.SetActive(!vibrationEnabled);
        }

        private void ResumeTimer()
        {
            if (pausedBoard != null)
            {
                pausedBoard.ResumeTimer(this);
                pausedBoard = null;
            }

            if (idleHintPausedBoard != null)
            {
                idleHintPausedBoard.ResumeIdleHint(this);
                idleHintPausedBoard = null;
            }
        }
    }
}
