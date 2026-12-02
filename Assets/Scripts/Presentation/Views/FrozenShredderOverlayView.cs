using System;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Infrastructure.Pooling;
using TMPro;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Pooled ice cover and counter drawn over one frozen shredder section.
    /// Presentation only: the counter value comes from
    /// <c>FrozenShredderCoordinator</c>, and a thaw has already opened the
    /// section in gameplay before this view starts fading. The view returns
    /// itself to its pool when the thaw fade completes.
    /// </summary>
    public sealed class FrozenShredderOverlayView : MonoBehaviour, IPoolable, IPoolReturnReceiver<FrozenShredderOverlayView>
    {
        [SerializeField] private SpriteRenderer iceRenderer;
        [SerializeField] private TextMeshPro counterText;

        private Action<FrozenShredderOverlayView> returnHandler;
        private MeshRenderer counterRenderer;
        private Sprite authoredSprite;
        private TMP_FontAsset authoredFont;
        private Vector3 iceBaseLocalPosition;
        private Vector3 counterBaseLocalScale = Vector3.one;
        private Color iceColor = Color.white;
        private Color counterColor = Color.white;
        private float fade = 1f;
        private Sequence activeSequence;
        private ShredderConfig config;
        private bool isThawing;

        private void Awake()
        {
            if (iceRenderer != null)
            {
                authoredSprite = iceRenderer.sprite;
                iceBaseLocalPosition = iceRenderer.transform.localPosition;
            }

            if (counterText != null)
            {
                authoredFont = counterText.font;
                counterBaseLocalScale = counterText.transform.localScale;
                counterRenderer = counterText.GetComponent<MeshRenderer>();
            }
        }

        public void SetPoolReturnHandler(Action<FrozenShredderOverlayView> handler)
        {
            returnHandler = handler;
        }

        /// <summary>Fits the overlay over a section's world bounds.</summary>
        public void Configure(Bounds worldBounds, int remaining, ShredderConfig shredderConfig)
        {
            config = shredderConfig;
            if (iceRenderer == null || counterText == null || config == null)
            {
                Debug.LogError(
                    "[FrozenShredder] Overlay prefab is missing its Ice renderer, Counter text, or ShredderConfig. " +
                    "Re-run Gravity Puzzle/Refactor/Create And Configure Frozen Shredder Overlay.",
                    this);
                return;
            }

            float padding = config.FrozenShredderOverlayPadding;
            Vector2 size = new Vector2(
                worldBounds.size.x + padding * 2f,
                worldBounds.size.y + padding * 2f);
            transform.position = new Vector3(worldBounds.center.x, worldBounds.center.y, transform.position.z);
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            iceRenderer.sprite = config.FrozenShredderIceSprite != null ? config.FrozenShredderIceSprite : authoredSprite;
            iceRenderer.drawMode = SpriteDrawMode.Simple;
            iceRenderer.sortingOrder = config.FrozenShredderIceSortingOrder;
            Vector2 spriteSize = iceRenderer.sprite != null ? (Vector2)iceRenderer.sprite.bounds.size : Vector2.one;
            iceRenderer.transform.localScale = new Vector3(
                size.x / Mathf.Max(.0001f, spriteSize.x),
                size.y / Mathf.Max(.0001f, spriteSize.y),
                1f);
            iceColor = config.FrozenShredderIceTint;
            iceRenderer.enabled = iceRenderer.sprite != null;

            counterText.font = config.FrozenShredderCounterFont != null ? config.FrozenShredderCounterFont : authoredFont;
            counterText.fontSize = config.FrozenShredderCounterFontSize;
            counterText.alignment = TextAlignmentOptions.MidlineGeoAligned;
            counterText.margin = Vector4.zero;
            counterText.rectTransform.sizeDelta = size;
            counterText.transform.localPosition = Vector3.zero;
            counterText.transform.localScale = counterBaseLocalScale;
            counterColor = config.FrozenShredderCounterColor;
            if (counterRenderer != null)
                counterRenderer.sortingOrder = config.FrozenShredderCounterSortingOrder;
            counterText.enabled = true;

            fade = 1f;
            ApplyFade();
            SetCount(remaining, false);
        }

        public void SetCount(int remaining, bool animate)
        {
            if (counterText == null || isThawing)
                return;

            counterText.SetText("{0}", Mathf.Max(0, remaining));
            if (!animate || config == null)
                return;

            KillActiveSequence();
            ResetAnimatedTransforms();
            float duration = config.FrozenShredderHitDuration;
            activeSequence = DOTween.Sequence()
                .Join(iceRenderer.transform.DOShakePosition(duration, config.FrozenShredderHitShakeStrength, 18, 90f, false, true))
                .Join(counterText.transform.DOPunchScale(Vector3.one * config.FrozenShredderCounterPunch, duration, 8, .6f))
                .OnComplete(ResetAnimatedTransforms)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        /// <summary>Breaks the ice: grow and fade, then return to the pool.</summary>
        public void PlayThaw()
        {
            if (isThawing)
                return;

            isThawing = true;
            KillActiveSequence();
            ResetAnimatedTransforms();
            if (config == null || iceRenderer == null)
            {
                ReturnToPool();
                return;
            }

            float duration = config.FrozenShredderThawDuration;
            Vector3 iceTargetScale = iceRenderer.transform.localScale * config.FrozenShredderThawScale;
            activeSequence = DOTween.Sequence()
                .Join(iceRenderer.transform.DOScale(iceTargetScale, duration).SetEase(Ease.OutQuad))
                .Join(DOTween.To(GetFade, SetFade, 0f, duration).SetEase(Ease.InQuad))
                .OnComplete(ReturnToPool)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        public void ReturnToPool()
        {
            KillActiveSequence();
            if (returnHandler != null)
                returnHandler(this);
            else
                gameObject.SetActive(false);
        }

        public void OnSpawn()
        {
            isThawing = false;
            fade = 1f;
            ResetAnimatedTransforms();
        }

        public void OnDespawn()
        {
            KillActiveSequence();
            isThawing = false;
            config = null;
            fade = 1f;
            ResetAnimatedTransforms();
            if (iceRenderer != null)
            {
                iceRenderer.sprite = authoredSprite;
                iceRenderer.transform.localScale = Vector3.one;
                iceRenderer.enabled = false;
            }

            if (counterText != null)
            {
                counterText.font = authoredFont;
                counterText.SetText(string.Empty);
                counterText.enabled = false;
            }
        }

        private float GetFade() => fade;

        private void SetFade(float value)
        {
            fade = value;
            ApplyFade();
        }

        private void ApplyFade()
        {
            if (iceRenderer != null)
            {
                Color color = iceColor;
                color.a *= fade;
                iceRenderer.color = color;
            }

            if (counterText != null)
            {
                Color color = counterColor;
                color.a *= fade;
                counterText.color = color;
            }
        }

        private void ResetAnimatedTransforms()
        {
            if (iceRenderer != null)
                iceRenderer.transform.localPosition = iceBaseLocalPosition;
            if (counterText != null)
                counterText.transform.localScale = counterBaseLocalScale;
        }

        private void KillActiveSequence()
        {
            if (activeSequence != null && activeSequence.IsActive())
                activeSequence.Kill();
            activeSequence = null;
        }
    }
}
