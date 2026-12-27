using UnityEngine;
using UnityEngine.UI;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle.Presentation.Views;

namespace GravityPuzzle
{
    /// <summary>Opens and closes the authored settings panel from Settings_btn.</summary>
    [DisallowMultipleComponent]
    public sealed class SettingsPanelButton : MonoBehaviour
    {
        [Header("Authored UI References")]
        [SerializeField] private GameObject settingsPanel;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button soundButton;
        [SerializeField] private Button musicButton;

        [Header("Authored Audio References")]
        [SerializeField] private AudioSource[] soundSources;
        [SerializeField] private AudioSource[] musicSources;
        private bool soundEnabled;
        private bool musicEnabled;
        private bool listenersBound;
        private PrototypeBoard pausedBoard;
        private PrototypeBoard idleHintPausedBoard;
        private SettingsPopupView settingsPopupView;
        private PanelEntrancePresentation settingsPanelMotion;

        private void Awake()
        {
            soundEnabled = SoundFeedbackRuntime.IsSoundEnabled;
            musicEnabled = SoundFeedbackRuntime.IsMusicEnabled;

            if (settingsButton == null)
                settingsButton = GetComponent<Button>();

            if (settingsPanel != null)
            {
                settingsPanel.SetActive(false);
                settingsPopupView = settingsPanel.GetComponent<SettingsPopupView>();
                settingsPanelMotion = settingsPanel.GetComponent<PanelEntrancePresentation>();
            }

            BindListeners();
            ApplyAudioState();
        }

        private void OnEnable()
        {
            BindListeners();
        }

        private void BindListeners()
        {
            if (listenersBound)
                return;

            if (settingsPopupView != null)
            {
                settingsPopupView.Closed += CloseSettingsPanel;
                settingsPopupView.SoundChanged += SetSoundEnabledFromPopup;
                settingsPopupView.MusicChanged += SetMusicEnabledFromPopup;
            }

            if (settingsButton != null)
                settingsButton.onClick.AddListener(ToggleSettingsPanel);
            else
                Debug.LogWarning("[Settings] Settings button reference is missing.", this);

            if (soundButton != null)
                soundButton.onClick.AddListener(ToggleSound);

            if (musicButton != null)
                musicButton.onClick.AddListener(ToggleMusic);

            listenersBound = true;
        }

        private void OnDisable()
        {
            RemoveListenersAndResumeTimer();
        }

        private void OnDestroy()
        {
            RemoveListenersAndResumeTimer();
        }

        private void RemoveListenersAndResumeTimer()
        {
            if (!listenersBound)
                return;

            if (settingsButton != null)
                settingsButton.onClick.RemoveListener(ToggleSettingsPanel);
            if (soundButton != null)
                soundButton.onClick.RemoveListener(ToggleSound);
            if (musicButton != null)
                musicButton.onClick.RemoveListener(ToggleMusic);
            if (settingsPopupView != null)
            {
                settingsPopupView.Closed -= CloseSettingsPanel;
                settingsPopupView.SoundChanged -= SetSoundEnabledFromPopup;
                settingsPopupView.MusicChanged -= SetMusicEnabledFromPopup;
            }

            listenersBound = false;
            ResumeTimer();
        }

        public void ToggleSettingsPanel()
        {
            if (settingsPanel != null)
                SetSettingsPanelVisible(!settingsPanel.activeSelf);
        }

        /// <summary>Called by the popup's close control to restore timer ownership.</summary>
        public void CloseSettingsPanel()
        {
            SetSettingsPanelVisible(false);
        }

        public void ToggleSound()
        {
            soundEnabled = !soundEnabled;
            SoundFeedbackRuntime.SetSoundPreference(soundEnabled);
            ApplyAudioState();
        }

        public void ToggleMusic()
        {
            musicEnabled = !musicEnabled;
            SoundFeedbackRuntime.SetMusicPreference(musicEnabled);
            ApplyAudioState();
        }

        /// <summary>
        /// The popup owns its authored toggle state. This adapter keeps the
        /// audio owner synchronized without re-binding or duplicating its UI.
        /// </summary>
        private void SetSoundEnabledFromPopup(bool enabled)
        {
            soundEnabled = enabled;
            ApplyAudioState();
        }

        private void SetMusicEnabledFromPopup(bool enabled)
        {
            musicEnabled = enabled;
            ApplyAudioState();
        }

        private void ApplyAudioState()
        {
            SoundFeedbackRuntime.NotifyPreferenceChanged(soundEnabled);
            SoundFeedbackRuntime.NotifyMusicPreferenceChanged(musicEnabled);
            ApplyMuteState(soundSources, !soundEnabled);
            ApplyMuteState(musicSources, !musicEnabled);
        }

        private void SetSettingsPanelVisible(bool visible)
        {
            if (settingsPanel == null)
                return;

            if (visible != settingsPanel.activeSelf)
            {
                if (visible)
                    SoundFeedbackRuntime.PanelOpened();
                else
                    SoundFeedbackRuntime.PanelClosed();
            }

            if (visible)
            {
                if (settingsPanelMotion != null)
                    settingsPanelMotion.Open();
                else
                    settingsPanel.SetActive(true);
                PauseTimer();
                return;
            }

            ResumeTimer();
            if (settingsPanelMotion != null)
                settingsPanelMotion.Close();
            else
                settingsPanel.SetActive(false);
        }

        private void PauseTimer()
        {
            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (activeBoard == null)
                return;

            if (pausedBoard == null && activeBoard.TryPauseTimer(this))
                pausedBoard = activeBoard;

            // SettingsPopupView owns the idle-hint pause when present so dual-ownership
            // cannot strand a pause token when the popup is closed externally.
            if (settingsPopupView == null && idleHintPausedBoard == null && activeBoard.TryPauseIdleHint(this))
                idleHintPausedBoard = activeBoard;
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

        private static void ApplyMuteState(AudioSource[] sources, bool muted)
        {
            if (sources == null)
                return;

            for (int index = 0; index < sources.Length; index++)
            {
                AudioSource source = sources[index];
                if (source != null)
                    source.mute = muted;
            }
        }
    }
}
