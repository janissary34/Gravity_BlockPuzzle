using DG.Tweening;
using GravityPuzzle.Config;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// The "final blow" screen flash: a full-screen white image that flares
    /// and fades when the board is cleared, before the win panel opens.
    /// Presentation only; the image stays disabled while idle.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class LevelClearFlashPresentation : MonoBehaviour
    {
        [SerializeField] private TweenConfig config;

        private Image image;
        private Sequence sequence;

        private void Awake()
        {
            image = GetComponent<Image>();
            image.raycastTarget = false;
            HideImmediate();
        }

        private void OnDisable()
        {
            sequence?.Kill();
            sequence = null;
            HideImmediate();
        }

        public void Play()
        {
            if (config == null || image == null)
                return;

            sequence?.Kill();
            SetAlpha(0f);
            image.enabled = true;
            sequence = DOTween.Sequence()
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .Append(image.DOFade(config.LevelClearFlashPeakAlpha, config.LevelClearFlashInDuration))
                .Append(image.DOFade(0f, config.LevelClearFlashOutDuration).SetEase(config.LevelClearFlashOutEase))
                .OnComplete(HideImmediate);
        }

        private void HideImmediate()
        {
            if (image == null)
                return;

            SetAlpha(0f);
            image.enabled = false;
        }

        private void SetAlpha(float alpha)
        {
            Color color = image.color;
            color.a = alpha;
            image.color = color;
        }
    }
}
