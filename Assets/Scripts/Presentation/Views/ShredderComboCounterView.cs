using System.Collections.Generic;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Infrastructure.Services;
using TMPro;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Presentation-only "x2", "x3", ... counter for the shredder completion combo.
    /// It owns no combo state: it observes <see cref="SoundFeedbackRuntime.ShredderComboAdvanced"/>
    /// and keeps the label visible for the same window the combo itself survives
    /// (<see cref="SoundFeedbackRuntime.ShredderComboResetSeconds"/>) before fading out.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShredderComboCounterView : MonoBehaviour
    {
        [SerializeField] private ShredderConfig config;
        [SerializeField] private TMP_Text label;
        [SerializeField] private CanvasGroup canvasGroup;

        // Index = combo step. Grown lazily once per new step (cold path), never per frame.
        private readonly List<string> labels = new List<string>(16);
        private RectTransform labelRect;
        private bool enterFromRight;
        private Sequence sequence;

        private void Awake()
        {
            if (config == null || label == null || canvasGroup == null)
            {
                Debug.LogWarning("[Shredder Combo Counter] Config, label or canvas group reference is missing; counter is disabled.", this);
                enabled = false;
                return;
            }

            labelRect = label.rectTransform;
            canvasGroup.alpha = 0f;
        }

        private void OnEnable()
        {
            SoundFeedbackRuntime.ShredderComboAdvanced += HandleComboAdvanced;
        }

        private void OnDisable()
        {
            SoundFeedbackRuntime.ShredderComboAdvanced -= HandleComboAdvanced;
            KillSequence();
            if (canvasGroup != null)
                canvasGroup.alpha = 0f;
        }

        private void HandleComboAdvanced(int step)
        {
            if (step < config.ComboCounterMinStep)
                return;

            label.text = GetLabel(step);

            int fullStep = Mathf.Max(config.ComboCounterFullIntensityStep, config.ComboCounterMinStep + 1);
            float t = Mathf.Clamp01((step - config.ComboCounterMinStep) / (float)(fullStep - config.ComboCounterMinStep));
            label.color = Color.Lerp(config.ComboCounterLowColor, config.ComboCounterHighColor, t);
            float restScale = config.ComboCounterBaseScale + config.ComboCounterScaleBonus * t;

            KillSequence();
            enterFromRight = !enterFromRight;
            float side = enterFromRight ? 1f : -1f;
            float punch = config.ComboCounterPunchDuration;
            float hold = Mathf.Max(0f, SoundFeedbackRuntime.ShredderComboResetSeconds - punch);
            float fade = config.ComboCounterFadeOutDuration;

            canvasGroup.alpha = 1f;
            labelRect.anchoredPosition = new Vector2(side * config.ComboCounterSideOffset, 0f);
            labelRect.localRotation = Quaternion.Euler(0f, 0f, -side * config.ComboCounterEntryTiltDegrees);
            labelRect.localScale = Vector3.one * (restScale * .5f);

            sequence = DOTween.Sequence()
                .Append(labelRect.DOAnchorPos(Vector2.zero, punch).SetEase(Ease.OutCubic))
                .Join(labelRect.DOLocalRotate(Vector3.zero, punch).SetEase(Ease.OutCubic))
                .Join(labelRect.DOScale(restScale * config.ComboCounterPunchScale, punch).SetEase(config.ComboCounterPunchEase))
                .Append(labelRect.DOScale(restScale, .08f).SetEase(Ease.OutQuad))
                .AppendInterval(hold)
                .Append(labelRect.DOAnchorPos(new Vector2(0f, config.ComboCounterFlyAwayOffset), fade).SetEase(Ease.InQuad))
                .Join(labelRect.DOScale(restScale * config.ComboCounterFlyAwayScale, fade))
                .Join(canvasGroup.DOFade(0f, fade).SetEase(Ease.InQuad))
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        private string GetLabel(int step)
        {
            while (labels.Count <= step)
                labels.Add("x" + (labels.Count + 1));
            return labels[step];
        }

        private void KillSequence()
        {
            if (sequence != null && sequence.IsActive())
                sequence.Kill();
            sequence = null;
        }
    }
}
