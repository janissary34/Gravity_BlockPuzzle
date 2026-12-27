using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Infrastructure.Services;
using TMPro;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Rolls seconds the player bought into the timer: a "+60" label flies into
    /// the counter, which then counts up. The board already owns the full time;
    /// only the number shown trails behind it.
    /// </summary>
    public sealed class AddedTimePresentation
    {
        private readonly TMP_Text timerText;
        private readonly TMP_Text label;
        private readonly TweenConfig config;
        private readonly Vector2 labelRestingPosition;
        private readonly Vector3 timerRestingScale;
        private Sequence sequence;

        /// <summary>Seconds of the real time that the counter does not show yet.</summary>
        public float SecondsNotShown { get; private set; }

        public AddedTimePresentation(TMP_Text timerText, TweenConfig config)
        {
            this.timerText = timerText;
            this.config = config;
            timerRestingScale = timerText.rectTransform.localScale;

            // Prewarmed once with the HUD; the label only toggles afterwards.
            label = Object.Instantiate(timerText, timerText.transform.parent);
            label.name = "Added Time Label";
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            labelRestingPosition = label.rectTransform.anchoredPosition;
            label.gameObject.SetActive(false);
        }

        public void Play(float seconds)
        {
            Stop();
            if (seconds <= 0f)
                return;

            SecondsNotShown = seconds;
            label.SetText("+{0}", Mathf.RoundToInt(seconds));
            label.color = config.AddedTimeLabelColor;
            label.alpha = 0f;
            RectTransform labelRect = label.rectTransform;
            labelRect.anchoredPosition = labelRestingPosition + config.AddedTimeLabelStartOffset;
            labelRect.localScale = timerRestingScale;
            label.gameObject.SetActive(true);

            float roll = config.AddedTimeRollDuration;
            float flight = roll * .5f;
            float rollStart = config.AddedTimeDelay + flight;
            sequence = DOTween.Sequence()
                .SetLink(label.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true)
                .Insert(config.AddedTimeDelay, label.DOFade(1f, flight * .35f))
                .Insert(config.AddedTimeDelay, labelRect
                    .DOAnchorPos(labelRestingPosition, flight).SetEase(Ease.InBack))
                .Insert(rollStart - flight * .2f, label.DOFade(0f, flight * .2f))
                .InsertCallback(rollStart, SoundFeedbackRuntime.TimeAdded)
                .Insert(rollStart, DOVirtual
                    .Float(seconds, 0f, roll, value => SecondsNotShown = value).SetEase(Ease.OutCubic))
                .Insert(rollStart, timerText.rectTransform
                    .DOScale(timerRestingScale * config.AddedTimeTextPunchScale, roll * .25f).SetEase(Ease.OutQuad))
                .Insert(rollStart + roll * .25f, timerText.rectTransform
                    .DOScale(timerRestingScale, roll * .5f).SetEase(Ease.InOutSine))
                .OnComplete(Stop);
        }

        /// <summary>Ends the roll at once with the counter on the real time.</summary>
        public void Stop()
        {
            bool wasPlaying = sequence != null;
            sequence?.Kill();
            sequence = null;
            SecondsNotShown = 0f;
            if (!wasPlaying)
                return;

            if (label != null)
                label.gameObject.SetActive(false);
            if (timerText != null)
                timerText.rectTransform.localScale = timerRestingScale;
        }
    }
}
