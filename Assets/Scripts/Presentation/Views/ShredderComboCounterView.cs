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
        private Transform labelTransform;
        private Sequence sequence;

        private void Awake()
        {
            if (config == null || label == null || canvasGroup == null)
            {
                Debug.LogWarning("[Shredder Combo Counter] Config, label or canvas group reference is missing; counter is disabled.", this);
                enabled = false;
                return;
            }

            labelTransform = label.transform;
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
            canvasGroup.alpha = 1f;
            labelTransform.localScale = Vector3.one * (restScale * config.ComboCounterPunchScale);

            float punch = config.ComboCounterPunchDuration;
            float hold = Mathf.Max(0f, SoundFeedbackRuntime.ShredderComboResetSeconds - punch);
            sequence = DOTween.Sequence()
                .Append(labelTransform.DOScale(restScale, punch).SetEase(config.ComboCounterPunchEase))
                .AppendInterval(hold)
                .Append(canvasGroup.DOFade(0f, config.ComboCounterFadeOutDuration))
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
