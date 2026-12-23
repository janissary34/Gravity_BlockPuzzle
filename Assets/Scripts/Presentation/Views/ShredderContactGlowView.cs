using System;
using DG.Tweening;
using DG.Tweening.Core;
using GravityPuzzle.Config;
using GravityPuzzle.Infrastructure.Pooling;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Presentation-only additive friction glow bar positioned over the cutter contact seam.
    /// Uses an additive material to saturate edge contrast and disguise the horizontal mask cutoff.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class ShredderContactGlowView : MonoBehaviour, IPoolable
    {
        [SerializeField] private SpriteRenderer spriteRenderer;
        [Tooltip("Target world-space vertical height of the friction glow bar.")]
        [SerializeField] private float heightMultiplier = 0.35f;
        [Tooltip("Multiplier applied to the contacting block width.")]
        [SerializeField] private float widthMargin = 1.20f;
        [SerializeField] private int presentationSortingOrder = 29;

        private Vector2 nativeSpriteSize = Vector2.one;
        private DOGetter<float> flashGetter;
        private DOSetter<float> flashSetter;
        private TweenCallback flashCompleteCallback;
        private Tween flashTween;
        private Action<ShredderContactGlowView> flashFinished;
        private Vector3 flashStartScale;
        private Vector3 flashEndScale;
        private Color flashStartColor;
        private float flashProgress;

        private void Awake()
        {
            flashGetter = () => flashProgress;
            flashSetter = ApplyFlash;
            flashCompleteCallback = CompleteFlash;

            if (spriteRenderer == null)
                spriteRenderer = GetComponent<SpriteRenderer>();

            if (spriteRenderer != null)
            {
                spriteRenderer.sortingOrder = presentationSortingOrder;
                CacheNativeSpriteSize();
            }
        }

        private void CacheNativeSpriteSize()
        {
            if (spriteRenderer != null && spriteRenderer.sprite != null)
            {
                Bounds b = spriteRenderer.sprite.bounds;
                nativeSpriteSize = new Vector2(
                    Mathf.Max(0.01f, b.size.x),
                    Mathf.Max(0.01f, b.size.y));
            }
            else
            {
                nativeSpriteSize = Vector2.one;
            }
        }

        public void UpdateGlow(Vector2 center, float width, Color blockColor, float intensityMultiplier = 1f)
        {
            if (spriteRenderer == null)
                return;

            if (!spriteRenderer.enabled)
                spriteRenderer.enabled = true;

            if (nativeSpriteSize.x <= 0.01f || nativeSpriteSize.y <= 0.01f)
                CacheNativeSpriteSize();

            transform.position = new Vector3(center.x, center.y, 0f);

            // High-frequency friction pulse for intense grinding mechanical glare
            float time = Time.time;
            float pulse = 0.90f + 0.10f * Mathf.Sin(time * 52f) + 0.05f * Mathf.Cos(time * 89f);
            float targetWorldWidth = Mathf.Max(0.35f, width * widthMargin) * pulse;
            float targetWorldHeight = Mathf.Max(0.1f, heightMultiplier) * pulse;

            float scaleX = targetWorldWidth / nativeSpriteSize.x;
            float scaleY = targetWorldHeight / nativeSpriteSize.y;
            transform.localScale = new Vector3(scaleX, scaleY, 1f);

            // Additive blowout: hot core blended with block tint
            Color hotGlow = Color.Lerp(blockColor, Color.white, 0.45f);
            hotGlow.a = Mathf.Clamp01(0.95f * intensityMultiplier);
            spriteRenderer.color = hotGlow;
        }

        /// <summary>
        /// Flares the glow out from its current pose: it grows, turns white and
        /// fades. Ownership passes to the flash, which hands the view to
        /// <paramref name="onFinished"/> (normally the pool) when it ends.
        /// </summary>
        public void PlayFinishFlash(ShredderConfig config, int comboStep, bool isFinalPiece, Action<ShredderContactGlowView> onFinished)
        {
            StopFlash();
            if (spriteRenderer == null || config == null || !spriteRenderer.enabled)
            {
                onFinished?.Invoke(this);
                return;
            }

            float sizeBoost = 1f + Mathf.Max(0, comboStep) * config.PieceFinishFlashComboScalePerStep;
            float duration = config.PieceFinishFlashDuration;
            if (isFinalPiece)
            {
                sizeBoost *= config.FinalPieceFlashScale;
                duration *= config.FinalPieceFlashDurationScale;
            }
            flashStartScale = transform.localScale;
            flashEndScale = new Vector3(
                flashStartScale.x * config.PieceFinishFlashWidthScale * sizeBoost,
                flashStartScale.y * config.PieceFinishFlashHeightScale * sizeBoost,
                1f);
            flashStartColor = spriteRenderer.color;
            flashFinished = onFinished;
            flashProgress = 0f;
            flashTween = DOTween.To(flashGetter, flashSetter, 1f, duration)
                .SetEase(config.PieceFinishFlashEase)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnComplete(flashCompleteCallback);
        }

        /// <summary>
        /// Breathes over the shredder mouth until <see cref="StopInvite"/>; it
        /// invites the last piece in. The caller keeps ownership meanwhile.
        /// </summary>
        public void PlayInvite(Vector2 center, float width, ShredderConfig config)
        {
            StopFlash();
            if (spriteRenderer == null || config == null)
                return;

            transform.position = new Vector3(center.x, center.y, 0f);
            transform.localScale = new Vector3(
                width / nativeSpriteSize.x,
                config.FinalPieceInviteHeight / nativeSpriteSize.y,
                1f);
            Color color = config.FinalPieceInviteColor;
            float peakAlpha = color.a;
            color.a = 0f;
            spriteRenderer.color = color;
            spriteRenderer.enabled = true;
            flashTween = spriteRenderer.DOFade(peakAlpha, config.FinalPieceInvitePulseHalfDuration)
                .SetEase(Ease.InOutSine)
                .SetLoops(-1, LoopType.Yoyo)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable);
        }

        /// <summary>Fades the invite out, then hands the view to <paramref name="onFinished"/> (normally the pool).</summary>
        public void StopInvite(ShredderConfig config, Action<ShredderContactGlowView> onFinished)
        {
            StopFlash();
            if (spriteRenderer == null || config == null)
            {
                onFinished?.Invoke(this);
                return;
            }

            flashFinished = onFinished;
            flashTween = spriteRenderer.DOFade(0f, config.FinalPieceInviteFadeOutDuration)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnComplete(flashCompleteCallback);
        }

        private void ApplyFlash(float progress)
        {
            flashProgress = progress;
            transform.localScale = Vector3.LerpUnclamped(flashStartScale, flashEndScale, progress);
            // The additive glow shader multiplies colour by alpha, so fading alpha fades the flash.
            Color color = Color.Lerp(flashStartColor, Color.white, Mathf.Clamp01(progress * 2f));
            color.a = flashStartColor.a * (1f - progress);
            spriteRenderer.color = color;
        }

        private void CompleteFlash()
        {
            flashTween = null;
            Hide();
            Action<ShredderContactGlowView> finished = flashFinished;
            flashFinished = null;
            finished?.Invoke(this);
        }

        private void StopFlash()
        {
            flashTween?.Kill();
            flashTween = null;
            flashFinished = null;
            flashProgress = 0f;
        }

        public void Hide()
        {
            if (spriteRenderer != null)
                spriteRenderer.enabled = false;
        }

        public void OnSpawn()
        {
            StopFlash();
            Hide();
        }

        public void OnDespawn()
        {
            StopFlash();
            Hide();
            transform.position = Vector3.zero;
            transform.localScale = Vector3.one;
        }
    }
}
