using System;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Infrastructure.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Opens a level chest over Home and shows what was in it. Everything it shows was
    /// credited when the level was won.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LevelChestView : MonoBehaviour
    {
        [Serializable]
        private struct BoosterIcon
        {
            public BoosterRewardType boosterType;
            public Sprite icon;
        }

        private const int ShakeCount = 10;

        [SerializeField] private HomeRewardCollectConfig config;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private RectTransform title;
        [SerializeField] private RectTransform chest;
        [Tooltip("Takes the place of the closed chest when it opens.")]
        [SerializeField] private RectTransform openChest;
        [Tooltip("Appears behind the rewards when the chest opens.")]
        [SerializeField] private RectTransform rays;
        [SerializeField] private SparkBurstGraphic sparks;

        [Header("Rewards")]
        [SerializeField] private RectTransform coinItem;
        [SerializeField] private TMP_Text coinText;
        [SerializeField] private RectTransform boosterItem;
        [SerializeField] private Image boosterImage;
        [SerializeField] private TMP_Text boosterText;
        [SerializeField] private BoosterIcon[] boosterIcons;
        [SerializeField] private RectTransform livesItem;
        [SerializeField] private TMP_Text livesText;

        [Header("Continue")]
        [Tooltip("Parent of the button, because JuicyButton owns the button's own scale.")]
        [SerializeField] private RectTransform continueSlot;
        [SerializeField] private Button continueButton;

        private Sequence motion;
        private Action closed;

        private void OnEnable()
        {
            continueButton.onClick.AddListener(Close);
        }

        private void OnDisable()
        {
            continueButton.onClick.RemoveListener(Close);
        }

        /// <param name="offersLives">False while attempts cost no lives, so unlimited ones mean nothing.</param>
        /// <param name="onClosed">Runs once, when the player goes on.</param>
        public void Open(in LevelChestReward reward, bool offersLives, Action onClosed)
        {
            closed = onClosed;
            gameObject.SetActive(true);
            bool hasLives = offersLives && reward.UnlimitedLivesMinutes > 0;
            coinItem.gameObject.SetActive(reward.Coins > 0);
            coinText.SetText("{0}", reward.Coins);
            boosterItem.gameObject.SetActive(reward.BoosterAmount > 0);
            boosterText.SetText("x{0}", reward.BoosterAmount);
            if (reward.BoosterAmount > 0)
                boosterImage.sprite = FindIcon(reward.BoosterType);
            livesItem.gameObject.SetActive(hasLives);
            livesText.SetText("{0}m", reward.UnlimitedLivesMinutes);
            Play();
        }

        private void Play()
        {
            motion?.Kill();
            motion = DOTween.Sequence().SetUpdate(true).SetLink(gameObject, LinkBehaviour.KillOnDisable);
            SoundFeedbackRuntime.PanelOpened();
            group.alpha = 0f;
            motion.Insert(0f, group.DOFade(1f, config.ChestFadeDuration));
            chest.gameObject.SetActive(true);
            openChest.gameObject.SetActive(false);
            chest.localRotation = Quaternion.identity;
            Pop(title, 0f);
            Pop(chest, 0f);

            float shake = config.ChestItemPopDuration;
            float open = shake + config.ChestShakeDuration;
            motion.Insert(shake, chest.DOPunchRotation(
                new Vector3(0f, 0f, config.ChestShakeAngle), config.ChestShakeDuration, ShakeCount, 1f));
            motion.Insert(open - config.ChestBurstDuration,
                chest.DOScale(config.ChestBurstScale, config.ChestBurstDuration).SetEase(Ease.InBack));
            motion.InsertCallback(open, ShowOpened);
            openChest.localScale = Vector3.one * config.ChestBurstScale;
            motion.Insert(open, openChest.DOScale(1f, config.ChestItemPopDuration).SetEase(config.PopEase));
            motion.Insert(open, sparks.CreateBurst(config.ChestSparkDuration));
            Pop(rays, open);

            float next = open;
            next = PopReward(coinItem, next);
            next = PopReward(boosterItem, next);
            next = PopReward(livesItem, next);
            Pop(continueSlot, next + config.ChestItemStagger);
        }

        private void ShowOpened()
        {
            chest.gameObject.SetActive(false);
            openChest.gameObject.SetActive(true);
            SoundFeedbackRuntime.StructureFinished();
            HapticFeedbackRuntime.LevelCompleted();
        }

        private float PopReward(RectTransform item, float delay)
        {
            if (!item.gameObject.activeSelf)
                return delay;

            Pop(item, delay);
            return delay + config.ChestItemStagger;
        }

        private void Pop(RectTransform target, float delay)
        {
            target.localScale = Vector3.zero;
            motion.Insert(delay, target.DOScale(1f, config.ChestItemPopDuration).SetEase(config.PopEase));
        }

        private Sprite FindIcon(BoosterRewardType boosterType)
        {
            foreach (BoosterIcon entry in boosterIcons)
            {
                if (entry.boosterType == boosterType)
                    return entry.icon;
            }

            Debug.LogError($"[LevelChest] No icon for {boosterType}.", this);
            return null;
        }

        private void Close()
        {
            Action outcome = closed;
            closed = null;
            if (outcome == null)
                return;

            sparks.Clear();
            gameObject.SetActive(false);
            outcome();
        }
    }
}
