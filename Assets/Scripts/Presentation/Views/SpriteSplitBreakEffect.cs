using DG.Tweening;
using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Splits an intact icon renderer down its vertical midpoint into two pooled
    /// SpriteRenderers that separate horizontally and fade out via
    /// <c>BombDefuseSplitSprite</c>, then returns both slots cleanly.
    /// </summary>
    public sealed class SpriteSplitBreakEffect
    {
        private static readonly int MainTexShaderId = Shader.PropertyToID("_MainTex");
        private static readonly int DefuseFadeShaderId = Shader.PropertyToID("_DefuseFade");
        private static readonly int ClipMinLocalShaderId = Shader.PropertyToID("_ClipMinLocal");
        private static readonly int ClipMaxLocalShaderId = Shader.PropertyToID("_ClipMaxLocal");

        private readonly MaterialPropertyBlock propertyBlock = new MaterialPropertyBlock();
        private readonly TweenCallback clearCallback;
        private readonly TweenCallback<float> fadeSetter;
        private Transform slotRoot;
        private SpriteRenderer leftRenderer;
        private SpriteRenderer rightRenderer;
        private Sequence sequence;

        public SpriteSplitBreakEffect(Transform slotRoot)
        {
            this.slotRoot = slotRoot;
            clearCallback = HandleComplete;
            fadeSetter = SetFade;
        }

        public bool Owns(SpriteRenderer candidate)
        {
            return candidate != null && (candidate == leftRenderer || candidate == rightRenderer);
        }

        public void SetSortingOrder(int sortingOrder)
        {
            if (leftRenderer != null)
                leftRenderer.sortingOrder = sortingOrder;
            if (rightRenderer != null)
                rightRenderer.sortingOrder = sortingOrder;
        }

        public bool Play(
            SpriteRenderer source,
            SpriteRenderer left,
            SpriteRenderer right,
            Transform owner,
            Material splitMaterial,
            TweenConfig tweenConfig,
            string leftName,
            string rightName,
            Transform releaseRoot = null)
        {
            Clear(releaseRoot);
            if (source == null || !source.enabled || source.sprite == null ||
                left == null || right == null || owner == null ||
                splitMaterial == null || tweenConfig == null)
            {
                return false;
            }

            if (releaseRoot != null)
                slotRoot = releaseRoot;

            Bounds spriteBounds = source.sprite.bounds;
            Vector2 spriteMinimum = spriteBounds.min;
            Vector2 spriteMaximum = spriteBounds.max;
            float splitX = spriteBounds.center.x;
            ConfigureClippedFragment(
                left,
                source,
                owner,
                splitMaterial,
                propertyBlock,
                spriteMinimum,
                new Vector2(splitX, spriteMaximum.y),
                leftName);
            ConfigureClippedFragment(
                right,
                source,
                owner,
                splitMaterial,
                propertyBlock,
                new Vector2(splitX, spriteMinimum.y),
                spriteMaximum,
                rightName);

            leftRenderer = left;
            rightRenderer = right;

            Vector3 leftStart = left.transform.localPosition;
            Vector3 rightStart = right.transform.localPosition;
            float duration = tweenConfig.BombDefuseSplitDuration;
            sequence = DOTween.Sequence()
                .SetLink(owner.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
            sequence.Append(left.transform.DOLocalMoveX(
                leftStart.x - tweenConfig.BombDefuseHalfSeparation,
                duration).SetEase(tweenConfig.BombDefuseSplitEase));
            sequence.Join(right.transform.DOLocalMoveX(
                rightStart.x + tweenConfig.BombDefuseHalfSeparation,
                duration).SetEase(tweenConfig.BombDefuseSplitEase));
            sequence.Append(DOVirtual.Float(
                0f,
                1f,
                tweenConfig.BombDefuseFadeDuration,
                fadeSetter)
                .SetEase(tweenConfig.BombDefuseFadeEase));
            sequence.OnComplete(clearCallback);
            sequence.OnKill(clearCallback);
            return true;
        }

        public void Clear(Transform releaseRoot = null)
        {
            if (releaseRoot != null)
                slotRoot = releaseRoot;

            Sequence active = sequence;
            sequence = null;
            if (active != null)
                active.Kill();

            ReleaseRenderer(ref leftRenderer, slotRoot);
            ReleaseRenderer(ref rightRenderer, slotRoot);
        }

        private void HandleComplete()
        {
            if (sequence == null && leftRenderer == null && rightRenderer == null)
                return;

            sequence = null;
            ReleaseRenderer(ref leftRenderer, slotRoot);
            ReleaseRenderer(ref rightRenderer, slotRoot);
        }

        public static void ConfigureClippedFragment(
            SpriteRenderer renderer,
            SpriteRenderer source,
            Transform owner,
            Material splitMaterial,
            MaterialPropertyBlock block,
            Vector2 clipMinimum,
            Vector2 clipMaximum,
            string rendererName)
        {
            renderer.transform.SetParent(owner, false);
            renderer.transform.localPosition = source.transform.localPosition;
            renderer.transform.localRotation = source.transform.localRotation;
            renderer.transform.localScale = source.transform.localScale;
            renderer.gameObject.name = rendererName;
            renderer.sprite = source.sprite;
            renderer.color = source.color;
            renderer.sharedMaterial = splitMaterial;
            renderer.drawMode = SpriteDrawMode.Simple;
            renderer.flipX = source.flipX;
            renderer.flipY = source.flipY;
            renderer.maskInteraction = SpriteMaskInteraction.None;
            renderer.sortingLayerID = source.sortingLayerID;
            renderer.sortingOrder = source.sortingOrder;
            renderer.enabled = true;

            block.Clear();
            if (renderer.sprite != null && renderer.sprite.texture != null)
                block.SetTexture(MainTexShaderId, renderer.sprite.texture);
            block.SetFloat(DefuseFadeShaderId, 0f);
            block.SetVector(ClipMinLocalShaderId, clipMinimum);
            block.SetVector(ClipMaxLocalShaderId, clipMaximum);
            renderer.SetPropertyBlock(block);
        }

        private void SetFade(float fade)
        {
            float clamped = Mathf.Clamp01(fade);
            ApplyFade(leftRenderer, clamped);
            ApplyFade(rightRenderer, clamped);
        }

        private void ApplyFade(SpriteRenderer renderer, float fade)
        {
            if (renderer == null)
                return;

            renderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetFloat(DefuseFadeShaderId, fade);
            renderer.SetPropertyBlock(propertyBlock);
        }

        private static void ReleaseRenderer(ref SpriteRenderer renderer, Transform targetParent)
        {
            if (renderer == null)
                return;

            DOTween.Kill(renderer);
            DOTween.Kill(renderer.transform);
            renderer.enabled = false;
            renderer.sprite = null;
            renderer.color = Color.white;
            renderer.sharedMaterial = null;
            renderer.SetPropertyBlock(null);
            renderer.transform.SetParent(targetParent, false);
            renderer.transform.localPosition = Vector3.zero;
            renderer.transform.localRotation = Quaternion.identity;
            renderer.transform.localScale = Vector3.one;
            renderer = null;
        }
    }
}
