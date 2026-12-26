using DG.Tweening;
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
