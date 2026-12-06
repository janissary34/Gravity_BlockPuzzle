using DG.Tweening;
using DG.Tweening.Core;
using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Single owner of the piece's visual root transform. It composes two
    /// presentation-only effects: the "held in hand" lift (uniform growth about
    /// a pivot plus a drop shadow) and the landing squash (non-uniform squash
    /// about the piece's bottom). The piece root, its body and its collision
    /// slots are never touched, so grid and physics state are unaffected.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PieceVisualRootView : MonoBehaviour
    {
        [SerializeField] private PieceHandlingPresentationConfig config;
        [Tooltip("Parent of every piece visual. Collision slots must stay outside it.")]
        [SerializeField] private Transform visualRoot;
        [Tooltip("Pooled, disabled shadow renderers under the visual root.")]
        [SerializeField] private SpriteRenderer[] shadowRenderers = new SpriteRenderer[0];

        private SpriteRenderer[] shadowSources = new SpriteRenderer[0];
        private DOGetter<float> scaleGetter;
        private DOSetter<float> scaleSetter;
        private DOGetter<float> squashGetter;
        private DOSetter<float> squashSetter;
        private Tween scaleTween;
        private Tween squashTween;
        private Vector2 pivot;
        private Vector2 squashPivot;
        private float currentScale = 1f;
        private float currentSquash;
        private int activeShadowCount;
        private bool isLifted;
        private bool warnedShadowCapacity;

        public Transform VisualRoot => visualRoot != null ? visualRoot : transform;

        private void Awake()
        {
            scaleGetter = GetScale;
            scaleSetter = ApplyScale;
            squashGetter = GetSquash;
            squashSetter = ApplySquash;
            CacheShadowSources();
        }

        /// <summary>Starts the lift about <paramref name="localPivot"/>, given in the piece root's local space.</summary>
        public void Lift(Vector2 localPivot)
        {
            if (isLifted || visualRoot == null || config == null)
                return;

            isLifted = true;
            pivot = localPivot;
            KillSquash();
            ApplyScale(currentScale);
            ShowShadows();
            AnimateScale(config.LiftedScale, config.LiftDuration, config.LiftEase);
        }

        public void Drop()
        {
            if (!isLifted)
                return;

            isLifted = false;
            HideShadows();
            AnimateScale(1f, config.DropDuration, config.DropEase);
        }

        /// <summary>
        /// Squashes the visuals about <paramref name="localBottomPivot"/> (piece
        /// root local space) and springs them back. Stronger for faster arrivals.
        /// </summary>
        public void PlayLanding(Vector2 localBottomPivot, float arrivalSpeed)
        {
            if (isLifted || visualRoot == null || config == null)
                return;

            squashPivot = localBottomPivot;
            squashTween?.Kill();
            ApplySquash(config.GetLandingSquash(arrivalSpeed));
            squashTween = DOTween.To(squashGetter, squashSetter, 0f, config.LandingRecoverDuration)
                .SetEase(config.LandingRecoverEase)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable);
        }

        /// <summary>Restores the resting pose without animation (pool reuse, despawn, shredder handoff).</summary>
        public void ResetImmediate()
        {
            scaleTween?.Kill();
            scaleTween = null;
            squashTween?.Kill();
            squashTween = null;
            isLifted = false;
            HideShadows();
            currentScale = 1f;
            currentSquash = 0f;
            if (visualRoot != null)
            {
                visualRoot.localScale = Vector3.one;
                visualRoot.localPosition = Vector3.zero;
            }
        }

        private void KillSquash()
        {
            squashTween?.Kill();
            squashTween = null;
            currentSquash = 0f;
        }

        private void AnimateScale(float target, float duration, Ease ease)
        {
            scaleTween?.Kill();
            scaleTween = DOTween.To(scaleGetter, scaleSetter, target, duration)
                .SetEase(ease)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable);
        }

        private float GetScale() => currentScale;

        private float GetSquash() => currentSquash;

        private void ApplyScale(float scale)
        {
            currentScale = scale;
            ApplyVisualRootTransform();
        }

        private void ApplySquash(float squash)
        {
            currentSquash = squash;
            ApplyVisualRootTransform();
        }

        // Squash about the bottom pivot, then lift about the lift pivot:
        // x -> pivot + lift * (squashPivot + squash * (x - squashPivot) - pivot).
        private void ApplyVisualRootTransform()
        {
            float lift = currentScale;
            float squashX = 1f + currentSquash * config.LandingWidenRatio;
            float squashY = 1f - currentSquash;
            visualRoot.localScale = new Vector3(lift * squashX, lift * squashY, 1f);
            visualRoot.localPosition = new Vector3(
                pivot.x * (1f - lift) + lift * squashPivot.x * (1f - squashX),
                pivot.y * (1f - lift) + lift * squashPivot.y * (1f - squashY),
                0f);
        }

        private void ShowShadows()
        {
            HideShadows();
            int sortingOrder = int.MaxValue;
            for (int index = 0; index < shadowSources.Length; index++)
            {
                SpriteRenderer source = shadowSources[index];
                if (IsShadowCaster(source))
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
            Quaternion inverseRootRotation = Quaternion.Inverse(visualRoot.rotation);
            for (int index = 0; index < shadowSources.Length; index++)
            {
                SpriteRenderer source = shadowSources[index];
                if (!IsShadowCaster(source))
                    continue;

                if (activeShadowCount >= shadowRenderers.Length)
                {
                    if (!warnedShadowCapacity)
                    {
                        warnedShadowCapacity = true;
                        Debug.LogWarning(
                            $"[PieceVisualRoot] '{name}' has more visible sprites than its {shadowRenderers.Length} shadow renderers; extra shadows are skipped.",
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
                shadow.color = config.ShadowColor;
                shadow.sortingLayerID = source.sortingLayerID;
                shadow.sortingOrder = sortingOrder - 1;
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

        private static bool IsShadowCaster(SpriteRenderer source)
        {
            return source != null &&
                   source.enabled &&
                   source.sprite != null &&
                   source.color.a > .01f &&
                   source.gameObject.activeInHierarchy;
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
