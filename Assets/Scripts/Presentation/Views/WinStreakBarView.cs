using DG.Tweening;
using GravityPuzzle.Gameplay.Meta;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Stepped win streak bar. Shows the count it is given; PlayerMetaService owns it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WinStreakBarView : MonoBehaviour
    {
        [Tooltip("One left-pivoted fill per streak step, in order.")]
        [SerializeField] private RectTransform[] stepFills;

        [Header("Unlimited Lives")]
        [Tooltip("Marks the step that gives unlimited lives.")]
        [SerializeField] private RectTransform livesMarker;
        [Tooltip("Authored from LivesConfig, like the place of the marker.")]
        [SerializeField] private int livesStep;
        [SerializeField] private int livesMinutes;

        public RectTransform LivesMarker => livesMarker;
        public int LivesMinutes => livesMinutes;

        /// <summary>Hidden while attempts cost no lives.</summary>
        public void OfferLives(bool isOffered)
        {
            livesMarker.gameObject.SetActive(isOffered);
        }

        /// <summary>Whether this win gave the unlimited lives shown on the bar.</summary>
        public bool EarnsLives(in WinStreakResult streak)
        {
            return livesMarker.gameObject.activeSelf && LivesRules.EarnsUnlimited(streak, livesStep);
        }

        /// <summary>Steps this win fills until it reaches the marker.</summary>
        public int StepsToLives(in WinStreakResult streak)
        {
            return livesStep - streak.Before;
        }

        public void SetFilledSteps(int count)
        {
            for (int index = 0; index < stepFills.Length; index++)
                SetStep(index, index < count ? 1f : 0f);
        }

        /// <summary>Fills the steps between both counts one after the other.</summary>
        public Tween CreateFill(int before, int after, float durationPerStep)
        {
            Sequence sequence = DOTween.Sequence();
            int last = Mathf.Min(after, stepFills.Length);
            for (int index = Mathf.Max(0, before); index < last; index++)
                sequence.Append(stepFills[index].DOScaleX(1f, durationPerStep).SetEase(Ease.OutQuad));
            return sequence;
        }

        private void SetStep(int index, float fill)
        {
            Vector3 scale = stepFills[index].localScale;
            scale.x = fill;
            stepFills[index].localScale = scale;
        }
    }
}
