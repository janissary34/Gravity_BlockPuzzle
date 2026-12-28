using System;
using DG.Tweening;
using GravityPuzzle.Config;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>One place on a toy shelf: the finished toy, or its outline until it is built.</summary>
    [DisallowMultipleComponent]
    public sealed class ToyCellView : MonoBehaviour
    {
        [Tooltip("Optional. Without it the toy can only be seen.")]
        [SerializeField] private Button button;
        [SerializeField] private Image picture;

        private int toy;

        public event Action<int> Pressed;

        public RectTransform Picture => picture.rectTransform;

        private void OnEnable()
        {
            if (button != null)
                button.onClick.AddListener(HandlePressed);
        }

        private void OnDisable()
        {
            if (button != null)
                button.onClick.RemoveListener(HandlePressed);
        }

        public void Show(int shownToy, Sprite thumbnail, bool isBuilt, ToyShopConfig config)
        {
            toy = shownToy;
            picture.sprite = thumbnail;
            picture.color = isBuilt ? Color.white : config.SilhouetteColor;
            Picture.DOKill();
            Picture.localScale = Vector3.one;
            Picture.localRotation = Quaternion.identity;
        }

        /// <summary>Rocks the toy on its feet: there is nothing to look at yet.</summary>
        public void Refuse(ToyShopConfig config)
        {
            Picture.DOKill(true);
            Picture.DOPunchRotation(Vector3.forward * config.RefuseAngle, config.RefuseDuration)
                .SetUpdate(true).SetLink(picture.gameObject, LinkBehaviour.KillOnDisable);
        }

        private void HandlePressed()
        {
            Pressed?.Invoke(toy);
        }
    }
}
