using GravityPuzzle.Infrastructure.Services;
using TMPro;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>The heart with the lives and the time until the next one, or until unlimited lives end.</summary>
    [DisallowMultipleComponent]
    public sealed class LivesPillView : MonoBehaviour
    {
        private const string FullText = "MAX";
        private const int SecondsPerMinute = 60;

        [SerializeField] private GameObject heart;
        [SerializeField] private GameObject infiniteHeart;
        [SerializeField] private TMP_Text countText;
        [SerializeField] private TMP_Text timeText;

        private IPlayerLivesService lives;
        private (int Lives, int Refill, int Unlimited)? shown;

        /// <summary>Without lives the pill keeps its authored look.</summary>
        public void Configure(IPlayerLivesService service)
        {
            lives = service;
            shown = null;
            Refresh();
        }

        private void OnEnable()
        {
            Refresh();
        }

        // The time runs on the device clock, so no event tells about its next second.
        private void Update()
        {
            Refresh();
        }

        private void Refresh()
        {
            if (lives == null)
                return;

            var current = (lives.Lives, lives.SecondsToNextLife, lives.UnlimitedSecondsLeft);
            if (current == shown)
                return;

            shown = current;
            bool isUnlimited = current.UnlimitedSecondsLeft > 0;
            heart.SetActive(!isUnlimited);
            infiniteHeart.SetActive(isUnlimited);
            countText.SetText("{0}", current.Lives);
            int seconds = isUnlimited ? current.UnlimitedSecondsLeft : current.SecondsToNextLife;
            if (seconds > 0)
                timeText.SetText("{0}:{1:00}", seconds / SecondsPerMinute, seconds % SecondsPerMinute);
            else
                timeText.SetText(FullText);
        }
    }
}
