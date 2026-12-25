using DG.Tweening;
using DG.Tweening.Core;
using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Presentation-only "held in hand" feedback for a selected piece. It scales
    /// the piece's visual root about a pivot and shows a drop shadow under the
    /// piece's visible sprites. The piece root, its body and its collision slots
    /// are never touched, so grid and physics state are unaffected.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PieceLiftView : MonoBehaviour
    {
        [SerializeField] private PieceLiftPresentationConfig config;
        [Tooltip("Parent of every piece visual. Collision slots must stay outside it.")]
        [SerializeField] private Transform visualRoot;
        [Tooltip("Pooled, disabled shadow renderers under the visual root.")]
        [SerializeField] private SpriteRenderer[] shadowRenderers = new SpriteRenderer[0];

        private SpriteRenderer[] shadowSources = new SpriteRenderer[0];
        private int[] restingSortingOrders = new int[0];
        private bool hasRaisedSorting;
        private DOGetter<float> scaleGetter;
        private DOSetter<float> scaleSetter;
        private DOGetter<float> shakeGetter;
        private DOSetter<float> shakeSetter;
        private DOGetter<float> flashGetter;
        private DOSetter<float> flashSetter;
        private TweenCallback stopFlashCallback;
        private Tween scaleTween;
        private Tween shakeTween;
        private Tween flashTween;
        private Material[] shadowMaterials = new Material[0];
        private float flashStrength;
        private bool isFlashing;
        private Vector2 pivot;
        private float currentScale = 1f;
        private float idleHintScale = 1f;
        private float shakeProgress;
        private float shakeOffsetX;
        private int activeShadowCount;
        private bool isLifted;
        private bool warnedShadowCapacity;

        public PieceLiftPresentationConfig Config => config;

        public Transform VisualRoot => visualRoot != null ? visualRoot : transform;

        private void Awake()
        {
            scaleGetter = GetScale;
            scaleSetter = ApplyScale;
            shakeGetter = GetShakeProgress;
            shakeSetter = ApplyShakeProgress;
            flashGetter = GetFlashStrength;
            flashSetter = ApplyFlashStrength;
            stopFlashCallback = StopFlash;
            CacheShadowSources();
            CacheShadowMaterials();
        }

        /// <summary>Starts the lift about <paramref name="localPivot"/>, given in the piece root's local space.</summary>
        public void Lift(Vector2 localPivot)
        {
            if (isLifted || visualRoot == null || config == null)
                return;

            isLifted = true;
            idleHintScale = 1f;
            pivot = localPivot;
            StopShake();
            StopFlash();
            ApplyScale(currentScale);
            RaiseSorting();
            ShowShadows();
            AnimateScale(config.LiftedScale, config.LiftDuration, config.LiftEase);
        }

        public void Drop()
        {
            if (!isLifted)
                return;

            isLifted = false;
            HideShadows();
            RestoreSorting();
            AnimateScale(1f, config.DropDuration, config.DropEase);
        }

        public bool IsBlockedDragAttempt(float attemptedWorldDistance)
        {
            return config != null && attemptedWorldDistance >= config.BlockedDragMinDistance;
        }

        /// <summary>Shakes the visuals side to side once, fading out; used when a drop is rejected.</summary>
        public void PlayRejectShake()
        {
            if (isLifted || visualRoot == null || config == null)
                return;

            shakeTween?.Kill();
            shakeProgress = 0f;
            shakeTween = DOTween.To(shakeGetter, shakeSetter, 1f, config.RejectShakeDuration)
                .SetEase(Ease.Linear)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable);
        }

        /// <summary>
        /// Briefly covers the piece with a flat white silhouette that fades out,
        /// drawing the eye to a piece revealed from a Box or Elevator. Uses the
        /// shadow renderers, so a lift during the flash simply ends it.
        /// </summary>
        public void PlayRevealFlash()
        {
            if (isLifted || visualRoot == null || config == null || config.RevealFlashMaterial == null)
                return;

            StopFlash();
            int sortingOrder = int.MinValue;
            for (int index = 0; index < shadowSources.Length; index++)
            {
                SpriteRenderer source = shadowSources[index];
                if (IsVisibleSprite(source))
                    sortingOrder = Mathf.Max(sortingOrder, source.sortingOrder);
            }

            if (sortingOrder == int.MinValue)
                return;

            CopySpritesToShadowRenderers(Vector3.zero, config.RevealFlashColor, sortingOrder + 1);
            Material flashMaterial = config.RevealFlashMaterial;
            for (int index = 0; index < activeShadowCount; index++)
                shadowRenderers[index].sharedMaterial = flashMaterial;

            isFlashing = true;
            flashStrength = 1f;
            flashTween = DOTween.To(flashGetter, flashSetter, 0f, config.RevealFlashDuration)
                .SetEase(Ease.OutQuad)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnComplete(stopFlashCallback);
        }

        /// <summary>
        /// Presentation-only scale-in when the level opens, staggered bottom-to-top.
        /// Scales only the visual root so piece colliders and grid state are unaffected.
        /// </summary>
        public void PlayLevelEntrance(
            Vector2 localPivot,
            float delay,
            float duration,
            float startScale,
            Ease ease)
        {
            if (visualRoot == null)
                return;

            HoldLevelEntranceStartPose(localPivot, startScale);
            scaleTween = DOTween.To(scaleGetter, scaleSetter, 1f, Mathf.Max(.01f, duration))
                .SetDelay(Mathf.Max(0f, delay))
                .SetEase(ease)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        /// <summary>
        /// Shows the entrance start pose without animating, for an entrance that
        /// waits (for example behind a level-start feature panel).
        /// </summary>
        public void HoldLevelEntranceStartPose(Vector2 localPivot, float startScale)
        {
            if (visualRoot == null)
                return;

            StopFlash();
            StopShake();
            isLifted = false;
            idleHintScale = 1f;
            HideShadows();
            pivot = localPivot;
            scaleTween?.Kill();
            scaleTween = null;
            ApplyScale(Mathf.Clamp01(startScale));
        }

        public bool CanEmitLandingDust(float fallDistance)
        {
            return !isLifted && config != null && fallDistance >= config.LandingMinFallDistance;
        }

        /// <summary>
        /// World end points of the piece's bottom edge for landing effects such
        /// as dust, when it fell at least the configured distance and is not held.
        /// </summary>
        public bool TryGetLandingEdge(float fallDistance, out Vector2 bottomLeft, out Vector2 bottomRight)
        {
            bottomLeft = default;
            bottomRight = default;
            return CanEmitLandingDust(fallDistance) &&
                   TryGetBottomEdge(out bottomLeft, out bottomRight);
        }

        /// <summary>Restores the resting pose without animation (pool reuse, despawn, shredder handoff).</summary>
        public void ResetImmediate()
        {
            StopFlash();
            scaleTween?.Kill();
            scaleTween = null;
            shakeTween?.Kill();
            shakeTween = null;
            shakeProgress = 0f;
            shakeOffsetX = 0f;
            isLifted = false;
            idleHintScale = 1f;
            HideShadows();
            RestoreSorting();
            currentScale = 1f;
            if (visualRoot != null)
            {
                visualRoot.localScale = Vector3.one;
                visualRoot.localPosition = Vector3.zero;
            }
        }

        private void AnimateScale(float target, float duration, Ease ease)
        {
            scaleTween?.Kill();
            scaleTween = DOTween.To(scaleGetter, scaleSetter, target, duration)
                .SetEase(ease)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable);
        }

        private float GetScale() => currentScale;

        private float GetShakeProgress() => shakeProgress;

        private float GetFlashStrength() => flashStrength;

        private void ApplyFlashStrength(float strength)
        {
            flashStrength = strength;
            Color color = config.RevealFlashColor;
            color.a *= strength;
            for (int index = 0; index < activeShadowCount; index++)
                shadowRenderers[index].color = color;
        }

        private void StopFlash()
        {
            flashTween?.Kill();
            flashTween = null;
            if (!isFlashing)
                return;

            isFlashing = false;
            HideShadows();
            for (int index = 0; index < shadowRenderers.Length && index < shadowMaterials.Length; index++)
            {
                if (shadowRenderers[index] != null)
                    shadowRenderers[index].sharedMaterial = shadowMaterials[index];
            }
        }

        private void ApplyScale(float scale)
        {
            currentScale = scale;
            ApplyVisualRootTransform();
        }

        // The swing is a sine whose amplitude fades linearly to zero, so the
        // shake always ends exactly at the resting position.
        private void ApplyShakeProgress(float progress)
        {
            shakeProgress = progress;
            float rootScaleX = transform.lossyScale.x;
            float amplitude = rootScaleX != 0f ? config.RejectShakeAmplitude / rootScaleX : 0f;
            shakeOffsetX = amplitude * (1f - progress) *
                Mathf.Sin(progress * config.RejectShakeCycles * 2f * Mathf.PI);
            ApplyVisualRootTransform();
        }

        private void StopShake()
        {
            shakeTween?.Kill();
            shakeTween = null;
            shakeProgress = 0f;
            shakeOffsetX = 0f;
        }

        public void SetIdleHintScale(float scale, Vector2 localPivot)
        {
            if (visualRoot == null || isLifted)
                return;

            idleHintScale = Mathf.Max(.5f, scale);
            pivot = localPivot;
            ApplyVisualRootTransform();
        }

        private void ApplyVisualRootTransform()
        {
            float effectiveScale = currentScale * idleHintScale;
            float pivotShift = 1f - effectiveScale;
            visualRoot.localScale = new Vector3(effectiveScale, effectiveScale, 1f);
            visualRoot.localPosition = new Vector3(pivot.x * pivotShift + shakeOffsetX, pivot.y * pivotShift, 0f);
        }

        // World end points of the lowest edge of the visible sprites.
        private bool TryGetBottomEdge(out Vector2 left, out Vector2 right)
        {
            left = default;
            right = default;
            float bottom = float.PositiveInfinity;
            for (int index = 0; index < shadowSources.Length; index++)
            {
                if (IsVisibleSprite(shadowSources[index]))
                    bottom = Mathf.Min(bottom, shadowSources[index].bounds.min.y);
            }

            if (float.IsPositiveInfinity(bottom))
                return false;

            // Sprites whose bottom sits on the lowest row form the landing edge.
            const float RowTolerance = .05f;
            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            for (int index = 0; index < shadowSources.Length; index++)
            {
                SpriteRenderer source = shadowSources[index];
                if (!IsVisibleSprite(source))
                    continue;

                Bounds bounds = source.bounds;
                if (bounds.min.y > bottom + RowTolerance)
                    continue;

                minX = Mathf.Min(minX, bounds.min.x);
                maxX = Mathf.Max(maxX, bounds.max.x);
            }

            left = new Vector2(minX, bottom);
            right = new Vector2(maxX, bottom);
            return true;
        }

        private void ShowShadows()
        {
            HideShadows();
            int sortingOrder = int.MaxValue;
            for (int index = 0; index < shadowSources.Length; index++)
            {
                SpriteRenderer source = shadowSources[index];
                if (IsVisibleSprite(source))
                    sortingOrder = Mathf.Min(sortingOrder, source.sortingOrder);
            }

            if (sortingOrder == int.MaxValue)
                return;

            Vector3 rootScale = visualRoot.lossyScale;
            Vector2 offset = config.ShadowOffset;
            Vector3 localOffset = new Vector3(
                rootScale.x != 0f ? offset.x / rootScale.x : 0f,
                rootScale.y != 0f ? offset.y / rootScale.y : 0f,
                0f);
            CopySpritesToShadowRenderers(localOffset, config.ShadowColor, sortingOrder - 1);
        }

        // Copies every visible sprite onto the pooled shadow renderers, moved by
        // localOffset (visual root space) and drawn in one colour and order.
        private void CopySpritesToShadowRenderers(Vector3 localOffset, Color color, int sortingOrder)
        {
            HideShadows();
            Vector3 rootScale = visualRoot.lossyScale;
            Quaternion inverseRootRotation = Quaternion.Inverse(visualRoot.rotation);
            for (int index = 0; index < shadowSources.Length; index++)
            {
                SpriteRenderer source = shadowSources[index];
                if (!IsVisibleSprite(source))
                    continue;

                if (activeShadowCount >= shadowRenderers.Length)
                {
                    if (!warnedShadowCapacity)
                    {
                        warnedShadowCapacity = true;
                        Debug.LogWarning(
                            $"[PieceLift] '{name}' has more visible sprites than its {shadowRenderers.Length} shadow renderers; extra shadows are skipped.",
                            this);
                    }
                    break;
                }

                SpriteRenderer shadow = shadowRenderers[activeShadowCount++];
                Transform sourceTransform = source.transform;
                Transform shadowTransform = shadow.transform;
                Vector3 sourceScale = sourceTransform.lossyScale;
                shadowTransform.localPosition = visualRoot.InverseTransformPoint(sourceTransform.position) + localOffset;
                shadowTransform.localRotation = inverseRootRotation * sourceTransform.rotation;
                shadowTransform.localScale = new Vector3(
                    rootScale.x != 0f ? sourceScale.x / rootScale.x : 1f,
                    rootScale.y != 0f ? sourceScale.y / rootScale.y : 1f,
                    1f);
                shadow.sprite = source.sprite;
                shadow.drawMode = source.drawMode;
                if (source.drawMode != SpriteDrawMode.Simple)
                    shadow.size = source.size;
                shadow.flipX = source.flipX;
                shadow.flipY = source.flipY;
                shadow.color = color;
                shadow.sortingLayerID = source.sortingLayerID;
                shadow.sortingOrder = sortingOrder;
                shadow.enabled = true;
            }
        }

        private void HideShadows()
        {
            for (int index = 0; index < activeShadowCount; index++)
            {
                SpriteRenderer shadow = shadowRenderers[index];
                if (shadow != null)
                    shadow.enabled = false;
            }

            activeShadowCount = 0;
        }

        private static bool IsVisibleSprite(SpriteRenderer source)
        {
            return source != null &&
                   source.enabled &&
                   source.sprite != null &&
                   source.color.a > .01f &&
                   source.gameObject.activeInHierarchy;
        }

        private void CacheShadowMaterials()
        {
            shadowMaterials = new Material[shadowRenderers.Length];
            for (int index = 0; index < shadowRenderers.Length; index++)
                shadowMaterials[index] = shadowRenderers[index] != null ? shadowRenderers[index].sharedMaterial : null;
        }

        private void CacheShadowSources()
        {
            if (visualRoot == null)
                return;

            SpriteRenderer[] renderers = visualRoot.GetComponentsInChildren<SpriteRenderer>(true);
            int count = 0;
            for (int index = 0; index < renderers.Length; index++)
            {
                if (!IsShadowRenderer(renderers[index]))
                    renderers[count++] = renderers[index];
            }

            shadowSources = new SpriteRenderer[count];
            System.Array.Copy(renderers, shadowSources, count);
            restingSortingOrders = new int[count];
        }

        // Neighbouring pieces share the resting sorting orders, so without this the
        // grown held piece is drawn under them. The orders are captured at lift and
        // restored on drop or reset; nothing else rewrites them while a piece is held.
        private void RaiseSorting()
        {
            if (hasRaisedSorting || config.LiftedSortingOrderOffset == 0)
                return;

            for (int index = 0; index < shadowSources.Length; index++)
            {
                SpriteRenderer source = shadowSources[index];
                if (source == null)
                    continue;

                restingSortingOrders[index] = source.sortingOrder;
                source.sortingOrder += config.LiftedSortingOrderOffset;
            }

            hasRaisedSorting = true;
        }

        private void RestoreSorting()
        {
            if (!hasRaisedSorting)
                return;

            for (int index = 0; index < shadowSources.Length; index++)
            {
                if (shadowSources[index] != null)
                    shadowSources[index].sortingOrder = restingSortingOrders[index];
            }

            hasRaisedSorting = false;
        }

        private bool IsShadowRenderer(SpriteRenderer renderer)
        {
            for (int index = 0; index < shadowRenderers.Length; index++)
            {
                if (shadowRenderers[index] == renderer)
                    return true;
            }

            return false;
        }
    }
}
