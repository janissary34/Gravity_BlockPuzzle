using System;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Infrastructure.Services;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Celebrates a shelf whose last toy was just built and shows the outlines of the toys
    /// that come next. It lies over the build screen and only reports its button.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ToyShelfCelebrationView : MonoBehaviour
    {
        [SerializeField] private ToyShopConfig config;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private RectTransform title;
        [SerializeField] private ToyShelfView fullShelf;
        [SerializeField] private SparkBurstGraphic sparks;
        [Tooltip("Holds the next shelf and its heading.")]
        [SerializeField] private RectTransform nextArea;
        [SerializeField] private ToyShelfView nextShelf;
        [Tooltip("Shown instead of the next shelf after the last one.")]
        [SerializeField] private RectTransform allFullArea;
        [Tooltip("Parent of the button, because JuicyButton owns the button's own scale.")]
        [SerializeField] private RectTransform continueSlot;
        [SerializeField] private Button continueButton;

        private Sequence motion;

        public event Action ContinuePressed;

        private void OnEnable()
        {
            continueButton.onClick.AddListener(HandleContinuePressed);
        }

        private void OnDisable()
        {
            continueButton.onClick.RemoveListener(HandleContinuePressed);
        }

        /// <param name="next">Null when every shelf is full.</param>
        public void Open(ToyShelf full, ToyShelf next, BuildStructureCatalog catalog, int builtToys)
        {
            gameObject.SetActive(true);
            fullShelf.Show(full, catalog, builtToys);
            nextArea.gameObject.SetActive(next != null);
            allFullArea.gameObject.SetActive(next == null);
            if (next != null)
                nextShelf.Show(next, catalog, builtToys);

            SoundFeedbackRuntime.StructureFinished();
            HapticFeedbackRuntime.LevelCompleted();
            motion?.Kill();
            motion = DOTween.Sequence().SetUpdate(true).SetLink(gameObject, LinkBehaviour.KillOnDisable);
            group.alpha = 0f;
            motion.Insert(0f, group.DOFade(1f, config.FadeDuration));
            motion.Insert(0f, sparks.CreateBurst(config.SparkDuration));
            Pop(title, 0f);
            float time = config.CelebrationStagger;
            for (int index = 0; index < full.Toys.Count; index++)
            {
                RectTransform toy = fullShelf.GetPicture(index);
                if (toy != null)
                    Pop(toy, time + index * config.ToyStagger);
            }

            time += full.Toys.Count * config.ToyStagger + config.CelebrationStagger;
            Pop(next != null ? nextArea : allFullArea, time);
            Pop(continueSlot, time + config.CelebrationStagger);
        }

        public void Close()
        {
            sparks.Clear();
            gameObject.SetActive(false);
        }

        private void Pop(RectTransform target, float delay)
        {
            target.localScale = Vector3.zero;
            motion.Insert(delay, target.DOScale(1f, config.PopDuration).SetEase(config.PopEase));
        }

        private void HandleContinuePressed()
        {
            ContinuePressed?.Invoke();
        }
    }
}
