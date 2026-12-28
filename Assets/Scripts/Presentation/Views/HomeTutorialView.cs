using System;
using DG.Tweening;
using GravityPuzzle.Config;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>What the Home tutorial can show. The view's steps are authored in this order.</summary>
    public enum HomeTutorialStep
    {
        Story,
        OpenBuild,
        Hold,
        HoldAgain,
        LeaveBuild,
        Lives
    }

    /// <summary>
    /// The dark with its opening, the pointing hand and the texts of the Home tutorial. It
    /// shows the step it is told and reports a tap; HomeTutorialController decides what comes next.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeTutorialView : MonoBehaviour, IPointerClickHandler
    {
        [Serializable]
        private sealed class Step
        {
            [Tooltip("Optional. Without it everything is dark behind the texts.")]
            public RectTransform target;
            [Tooltip("Optional. Shown only during this step.")]
            public RectTransform texts;
            [Tooltip("Darkens everything but the target and keeps taps away from the rest.")]
            public bool isDimmed;
            public bool isPointedAt;
            [Tooltip("The hand keeps pressing this long.")]
            [Min(0f)] public float pressSeconds;
            [Tooltip("A tap anywhere ends the step. Otherwise the target itself takes the tap.")]
            public bool endsOnTap;
        }

        [SerializeField] private HomeTutorialConfig config;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private SpotlightScrimGraphic scrim;
        [SerializeField] private TutorialHandView hand;
        [Tooltip("In the order of HomeTutorialStep.")]
        [SerializeField] private Step[] steps;
        [Tooltip("{0} is the number of wins in a row.")]
        [SerializeField] private TMP_Text livesText;
        [TextArea] [SerializeField] private string livesMessage =
            "Losing a level costs 1 life.\nWin {0} in a row for unlimited lives!";

        private readonly Vector3[] corners = new Vector3[4];
        private Sequence motion;
        private bool endsOnTap;
        private float shownAt;

        /// <summary>The player tapped a step that waits for nothing else.</summary>
        public event Action Tapped;

        public void SetWinsForUnlimitedLives(int wins)
        {
            livesText.SetText(livesMessage, wins);
        }

        public void Show(HomeTutorialStep step)
        {
            Step shown = steps[(int)step];
            gameObject.SetActive(true);
            for (int index = 0; index < steps.Length; index++)
            {
                if (steps[index].texts != null)
                    steps[index].texts.gameObject.SetActive(steps[index] == shown);
            }

            endsOnTap = shown.endsOnTap;
            shownAt = Time.unscaledTime;
            group.blocksRaycasts = shown.isDimmed;
            scrim.gameObject.SetActive(shown.isDimmed);
            RestartMotion();
            motion.Insert(0f, group.DOFade(1f, config.FadeDuration));
            if (shown.isDimmed)
                OpenSpotlight(shown);
            if (shown.texts != null)
            {
                shown.texts.localScale = Vector3.zero;
                motion.Insert(config.TextDelay,
                    shown.texts.DOScale(1f, config.TextPopDuration).SetEase(config.TextPopEase));
            }

            if (shown.isPointedAt)
                hand.PointAt(shown.target, shown.pressSeconds);
            else
                hand.StopPointing();
        }

        /// <summary>Gives the screen back at once; only the picture fades.</summary>
        public void Hide()
        {
            if (!gameObject.activeSelf)
                return;

            endsOnTap = false;
            group.blocksRaycasts = false;
            hand.StopPointing();
            RestartMotion();
            motion.Append(group.DOFade(0f, config.FadeDuration)).OnComplete(() => gameObject.SetActive(false));
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (endsOnTap && Time.unscaledTime - shownAt >= config.TapDelay)
                Tapped?.Invoke();
        }

        private void RestartMotion()
        {
            motion?.Kill();
            motion = DOTween.Sequence().SetUpdate(true).SetLink(gameObject, LinkBehaviour.KillOnDisable);
        }

        private void OpenSpotlight(Step shown)
        {
            if (shown.target == null)
            {
                scrim.SetSpread(0f);
                scrim.Open(default, 0f, false);
                return;
            }

            shown.target.GetWorldCorners(corners);
            Vector2 min = scrim.rectTransform.InverseTransformPoint(corners[0]);
            Vector2 max = scrim.rectTransform.InverseTransformPoint(corners[2]);
            Vector2 padding = Vector2.one * config.SpotlightPadding;
            min -= padding;
            max += padding;
            scrim.Open(Rect.MinMaxRect(min.x, min.y, max.x, max.y), config.SpotlightSoftness, !shown.endsOnTap);
            motion.Insert(0f, DOTween.To(scrim.SetSpread, config.SpotlightSpread, 0f, config.SpotlightDuration)
                .SetEase(config.SpotlightEase));
        }
    }
}
