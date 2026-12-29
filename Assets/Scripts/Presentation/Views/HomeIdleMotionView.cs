using System.Collections.Generic;
using DG.Tweening;
using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Keeps the Home screen alive while it waits for the player: the play button and the heart
    /// beat, the picture in the middle breathes, the pictures at the sides float, some of them
    /// wiggle in turn and small lights twinkle behind it all. The reward collection moves some
    /// of the same objects, so this runs only while Home is idle and puts everything back.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeIdleMotionView : MonoBehaviour
    {
        [SerializeField] private HomeIdleMotionConfig config;
        [Tooltip("Parent of the button, because JuicyButton owns the button's own scale.")]
        [SerializeField] private RectTransform playSlot;
        [SerializeField] private UiButtonSheenPresentation playSheen;
        [Tooltip("The normal and the infinite heart; only one of them is shown.")]
        [SerializeField] private RectTransform[] hearts;
        [SerializeField] private RectTransform middlePicture;
        [SerializeField] private RectTransform[] floating;
        [Tooltip("In the order in which they take their turns.")]
        [SerializeField] private RectTransform[] wiggling;
        [SerializeField] private TwinkleGraphic twinkles;

        private readonly List<Tween> tweens = new List<Tween>();
        private Vector2[] floatingPositions;

        public bool IsPlaying { get; private set; }

        private void Awake()
        {
            playSheen.enabled = false;
            floatingPositions = new Vector2[floating.Length];
            for (int index = 0; index < floating.Length; index++)
                floatingPositions[index] = floating[index].anchoredPosition;
        }

        private void OnDisable()
        {
            Stop();
        }

        public void Play()
        {
            if (IsPlaying)
                return;

            IsPlaying = true;
            playSheen.enabled = true;
            AddHeartbeat(playSlot, config.PlayBeatScale);
            foreach (RectTransform heart in hearts)
                AddHeartbeat(heart, config.HeartBeatScale);
            Run(middlePicture.DOScale(1f + config.BreathScale, config.BreathDuration)
                .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo));
            for (int index = 0; index < floating.Length; index++)
            {
                Run(floating[index]
                    .DOAnchorPosY(floatingPositions[index].y + config.FloatDistance, config.FloatDuration)
                    .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo), index * config.FloatStagger);
            }

            AddWiggles();
            Run(twinkles.CreateCycle(config.TwinkleCycle).SetLoops(-1, LoopType.Restart));
        }

        /// <summary>Ends every motion at once and leaves all objects where they were authored.</summary>
        public void Stop()
        {
            if (!IsPlaying)
                return;

            IsPlaying = false;
            foreach (Tween tween in tweens)
                tween.Kill();
            tweens.Clear();
            playSheen.enabled = false;
            Rest(playSlot);
            Rest(middlePicture);
            foreach (RectTransform heart in hearts)
                Rest(heart);
            foreach (RectTransform target in wiggling)
                Rest(target);
            for (int index = 0; index < floating.Length; index++)
                floating[index].anchoredPosition = floatingPositions[index];
            twinkles.Clear();
        }

        private void AddHeartbeat(RectTransform target, float strength)
        {
            Sequence beats = DOTween.Sequence();
            AppendBeat(beats, target, strength);
            AppendBeat(beats, target, strength * config.SecondBeatStrength);
            Run(beats.AppendInterval(config.BeatPause).SetLoops(-1, LoopType.Restart));
        }

        private void AppendBeat(Sequence beats, RectTransform target, float strength)
        {
            float half = config.BeatDuration * .5f;
            beats.Append(target.DOScale(1f + strength, half).SetEase(Ease.OutQuad));
            beats.Append(target.DOScale(1f, half).SetEase(Ease.InOutQuad));
        }

        private void AddWiggles()
        {
            Sequence turns = DOTween.Sequence();
            foreach (RectTransform target in wiggling)
            {
                turns.Append(target.DOPunchRotation(
                    new Vector3(0f, 0f, config.WiggleAngle), config.WiggleDuration, config.WiggleVibrato));
                turns.Join(target.DOPunchScale(Vector3.one * config.WiggleScale, config.WiggleDuration, 1, 0f));
                turns.AppendInterval(config.WigglePause);
            }

            Run(turns.SetLoops(-1, LoopType.Restart));
        }

        private void Run(Tween tween, float extraDelay = 0f)
        {
            // Once, not before every round of a sequence.
            tweens.Add(tween.SetDelay(config.StartDelay + extraDelay, false)
                .SetUpdate(true).SetLink(gameObject, LinkBehaviour.KillOnDisable));
        }

        private static void Rest(RectTransform target)
        {
            target.localScale = Vector3.one;
            target.localRotation = Quaternion.identity;
        }
    }
}
