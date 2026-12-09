using UnityEngine;
using UnityEngine.UI;
using GravityPuzzle.Infrastructure.Services;
using UnityEngine.SceneManagement;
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
        private const string VibrationPreferenceKey = "GravityPuzzle.VibrationEnabled";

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
        [SerializeField] private string mainMenuSceneName = "Main_Menu";

        private bool soundEnabled;
        private bool musicEnabled;
        private bool vibrationEnabled;
        private PrototypeBoard pausedBoard;
        private PrototypeBoard idleHintPausedBoard;

        public event Action Closed;
        public event Action<bool> SoundChanged;
        public event Action<bool> MusicChanged;
        public event Action<bool> VibrationChanged;

        private void Awake()
        {
            soundEnabled = PlayerPrefs.GetInt(SoundFeedbackRuntime.SoundPreferenceKey, 1) == 1;
            musicEnabled = PlayerPrefs.GetInt(SoundFeedbackRuntime.MusicPreferenceKey, 1) == 1;
            vibrationEnabled = PlayerPrefs.GetInt(VibrationPreferenceKey, 1) == 1;

            if (closeButton != null)
                closeButton.onClick.AddListener(Close);
            if (resumeButton != null)
                resumeButton.onClick.AddListener(Close);
            if (quitButton != null)
                quitButton.onClick.AddListener(QuitToMainMenu);
            if (soundToggleButton != null)
                soundToggleButton.onClick.AddListener(ToggleSoundVisual);
            if (musicToggleButton != null)
                musicToggleButton.onClick.AddListener(ToggleMusic);
            if (vibrationToggleButton != null)
                vibrationToggleButton.onClick.AddListener(ToggleVibration);

            SoundFeedbackRuntime.NotifyPreferenceChanged(soundEnabled);
            SoundFeedbackRuntime.NotifyMusicPreferenceChanged(musicEnabled);
            RefreshToggleVisuals();
        }

        private void OnEnable()
        {
            soundEnabled = SoundFeedbackRuntime.IsSoundEnabled;
            musicEnabled = SoundFeedbackRuntime.IsMusicEnabled;
            RefreshToggleVisuals();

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
                quitButton.onClick.RemoveListener(QuitToMainMenu);
            if (soundToggleButton != null)
                soundToggleButton.onClick.RemoveListener(ToggleSoundVisual);
            if (musicToggleButton != null)
                musicToggleButton.onClick.RemoveListener(ToggleMusic);
            if (vibrationToggleButton != null)
                vibrationToggleButton.onClick.RemoveListener(ToggleVibration);

            ResumeTimer();
        }

        private void Close()
        {
            Closed?.Invoke();
            gameObject.SetActive(false);
        }

        private void ToggleSoundVisual()
        {
            soundEnabled = !soundEnabled;
            PlayerPrefs.SetInt(SoundFeedbackRuntime.SoundPreferenceKey, soundEnabled ? 1 : 0);
            PlayerPrefs.Save();
            SoundFeedbackRuntime.NotifyPreferenceChanged(soundEnabled);
            RefreshToggleVisuals();
            SoundChanged?.Invoke(soundEnabled);
        }

        private void ToggleMusic()
        {
            musicEnabled = !musicEnabled;
            PlayerPrefs.SetInt(SoundFeedbackRuntime.MusicPreferenceKey, musicEnabled ? 1 : 0);
            PlayerPrefs.Save();
            SoundFeedbackRuntime.NotifyMusicPreferenceChanged(musicEnabled);
            RefreshToggleVisuals();
            MusicChanged?.Invoke(musicEnabled);
        }

        private void ToggleVibration()
        {
            vibrationEnabled = !vibrationEnabled;
            PlayerPrefs.SetInt(VibrationPreferenceKey, vibrationEnabled ? 1 : 0);
            PlayerPrefs.Save();
            HapticFeedbackRuntime.NotifyPreferenceChanged(vibrationEnabled);
            VibrationChanged?.Invoke(vibrationEnabled);
            RefreshToggleVisuals();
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

        private void QuitToMainMenu()
        {
            Closed?.Invoke();
            ResumeTimer();
            SceneManager.LoadScene(mainMenuSceneName);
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
