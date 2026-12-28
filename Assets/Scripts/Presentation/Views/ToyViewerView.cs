using System;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>One built toy large and solid, over the shelves of the toy shop.</summary>
    [DisallowMultipleComponent]
    public sealed class ToyViewerView : MonoBehaviour
    {
        [SerializeField] private ToyShopConfig config;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private ToyTurntable turntable;
        [Tooltip("Pops in with the toy.")]
        [SerializeField] private RectTransform stage;
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text categoryText;
        [SerializeField] private Button closeButton;

        public event Action ClosePressed;

        private void OnEnable()
        {
            closeButton.onClick.AddListener(HandleClosePressed);
        }

        private void OnDisable()
        {
            closeButton.onClick.RemoveListener(HandleClosePressed);
        }

        public void Open(ToyVoxels toy, string toyName, ToyCategory category)
        {
            gameObject.SetActive(true);
            nameText.SetText(toyName);
            categoryText.SetText(config.GetName(category));
            turntable.Show(toy);
            group.alpha = 0f;
            group.DOFade(1f, config.FadeDuration)
                .SetUpdate(true).SetLink(gameObject, LinkBehaviour.KillOnDisable);
            stage.localScale = Vector3.zero;
            stage.DOScale(1f, config.PopDuration).SetEase(config.PopEase)
                .SetUpdate(true).SetLink(gameObject, LinkBehaviour.KillOnDisable);
        }

        public void Close()
        {
            gameObject.SetActive(false);
        }

        private void HandleClosePressed()
        {
            ClosePressed?.Invoke();
        }
    }
}
