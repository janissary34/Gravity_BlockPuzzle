using System;
using GravityPuzzle.Infrastructure.Services;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Asks once more before the player leaves a level. It lies over the settings, which keep
    /// the level paused and are there again when the player changes their mind.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class QuitLevelPopup : MonoBehaviour
    {
        [SerializeField] private PanelEntrancePresentation panel;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button quitButton;

        private Action quitConfirmed;

        private void Awake()
        {
            closeButton.onClick.AddListener(HandleClosePressed);
            quitButton.onClick.AddListener(HandleQuitPressed);
        }

        private void OnDestroy()
        {
            closeButton.onClick.RemoveListener(HandleClosePressed);
            quitButton.onClick.RemoveListener(HandleQuitPressed);
        }

        /// <summary>The callback runs at most once, and not at all when the player closes the popup.</summary>
        public void Open(Action onQuitConfirmed)
        {
            quitConfirmed = onQuitConfirmed ?? throw new ArgumentNullException(nameof(onQuitConfirmed));
            gameObject.SetActive(true);
            panel.Open();
            SoundFeedbackRuntime.PanelOpened();
        }

        private void HandleClosePressed()
        {
            if (quitConfirmed == null)
                return;

            quitConfirmed = null;
            panel.Close();
            SoundFeedbackRuntime.PanelClosed();
        }

        // Stays open: the loading cover closes over it.
        private void HandleQuitPressed()
        {
            Action confirmed = quitConfirmed;
            quitConfirmed = null;
            confirmed?.Invoke();
        }
    }
}
