using System;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Infrastructure.Services;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// First screen of a won level: the medallion, the logo word by word and fireworks.
    /// WinFlowController decides when it ends.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WinCelebrationView : MonoBehaviour, IPointerDownHandler
    {
        [Tooltip("Parent of the medallion and the logo. Its own canvas keeps it in front of the fireworks.")]
        [SerializeField] private RectTransform emblem;
        [SerializeField] private RectTransform medallion;
        [Tooltip("First word of the logo, one piece per letter.")]
        [SerializeField] private RectTransform[] logoLetters;
        [Tooltip("Second word of the logo.")]
        [SerializeField] private RectTransform logoWord;
        [Tooltip("The logo in one piece. It covers the cut edges once both words are in place.")]
        [SerializeField] private GameObject finishedLogo;
        [Tooltip("In firing order.")]
        [SerializeField] private ParticleSystem[] fireworks;
        [Tooltip("Full-screen graphic that receives the skip tap.")]
        [SerializeField] private Graphic tapArea;

        private Sequence sequence;

        public event Action Tapped;

        public void Show(UiFlowConfig config)
        {
            tapArea.raycastTarget = true;
            emblem.gameObject.SetActive(true);
            emblem.localScale = Vector3.one;
            finishedLogo.SetActive(false);

            sequence?.Kill();
            sequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject, LinkBehaviour.KillOnDisable);
            sequence.InsertCallback(config.MedallionDelay, SoundFeedbackRuntime.LogoPartPopped);
            Pop(medallion, config.MedallionDelay, config.MedallionPopDuration, config.MedallionOvershoot);
            for (int index = 0; index < logoLetters.Length; index++)
            {
                float delay = config.LogoLetterDelay + index * config.LogoLetterStagger;
                sequence.InsertCallback(delay, SoundFeedbackRuntime.LogoLetterPopped);
                Pop(logoLetters[index], delay,
                    config.LogoLetterPopDuration, config.LogoLetterOvershoot);
            }

            sequence.InsertCallback(config.LogoWordDelay, SoundFeedbackRuntime.LogoPartPopped);
            Pop(logoWord, config.LogoWordDelay, config.LogoWordPopDuration, config.LogoWordOvershoot);
            sequence.InsertCallback(config.LogoWordDelay + config.LogoWordPopDuration, ShowFinishedLogo);
            for (int index = 0; index < fireworks.Length; index++)
            {
                ParticleSystem firework = fireworks[index];
                sequence.InsertCallback(
                    config.FireworksDelay + index * config.FireworkStagger, () => Fire(firework));
            }

            sequence.Insert(config.LogoExitDelay,
                emblem.DOScale(0f, config.LogoExitDuration).SetEase(Ease.InBack));
        }

        /// <summary>Removes the emblem and lets the sparks in the air burn out.</summary>
        public void Hide()
        {
            sequence?.Kill();
            sequence = null;
            tapArea.raycastTarget = false;
            emblem.gameObject.SetActive(false);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            Tapped?.Invoke();
        }

        private void Pop(RectTransform target, float delay, float duration, float overshoot)
        {
            target.localScale = Vector3.zero;
            sequence.Insert(delay, target.DOScale(1f, duration).SetEase(Ease.OutBack, overshoot));
        }

        private static void Fire(ParticleSystem firework)
        {
            firework.Play(true);
            SoundFeedbackRuntime.FireworkBurst();
        }

        private void ShowFinishedLogo()
        {
            finishedLogo.SetActive(true);
        }
    }
}
