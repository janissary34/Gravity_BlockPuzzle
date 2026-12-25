using System;
using GravityPuzzle.Infrastructure.Pooling;
using UnityEngine;
using DG.Tweening;

namespace GravityPuzzle.Presentation.Views
{
    public sealed class JointSpringView : MonoBehaviour, IPoolable, IPoolReturnReceiver<JointSpringView>
    {
        [SerializeField] private SpriteRenderer spriteRenderer;

        private Action<JointSpringView> returnHandler;
        private Action<JointSpringView> releaseCompleted;
        private Sequence releaseTween;
        private Tween entranceTween;
        private Vector3 restingScale = Vector3.one;
        private bool isEntranceHeld;
        private float heldEntranceScale;
        private Sprite defaultSprite;
        private bool defaultSpriteCached;
        public int JointId { get; private set; }
        public int MemberA { get; private set; }
        public int MemberB { get; private set; }
        public int AnchorMemberId { get; private set; } = -1;
        /// <summary>True while the spring is drawn over a Box preview instead of at its board order.</summary>
        public bool IsOverBoxPreview { get; set; }

        private void Awake()
        {
            CacheDefaultSpriteIfNeeded();
        }

        private void CacheDefaultSpriteIfNeeded()
        {
            if (defaultSpriteCached || spriteRenderer == null)
                return;
            defaultSprite = spriteRenderer.sprite;
            defaultSpriteCached = true;
        }

        public void SetPoolReturnHandler(Action<JointSpringView> handler)
        {
            returnHandler = handler;
        }

        public void Initialize(
            int jointId,
            int memberA,
            int memberB,
            Vector3 worldPosition,
            bool isVertical,
            Sprite springSprite = null,
            Material springMaterial = null,
            int sortingOrder = 20,
            float scale = 0.1495036f)
        {
            JointId = jointId;
            MemberA = memberA;
            MemberB = memberB;

            transform.position = worldPosition;
            transform.rotation = Quaternion.Euler(0f, 0f, isVertical ? 90f : 0f);
            restingScale = Vector3.one * scale;
            isEntranceHeld = false;
            transform.localScale = restingScale;

            if (spriteRenderer != null)
            {
                CacheDefaultSpriteIfNeeded();
                spriteRenderer.sprite = springSprite != null ? springSprite : defaultSprite;
                if (springMaterial != null)
                    spriteRenderer.material = springMaterial;
                spriteRenderer.sortingOrder = sortingOrder;
                spriteRenderer.enabled = true;
            }
        }

        public void SetSprite(Sprite sprite)
        {
            if (spriteRenderer != null)
            {
                CacheDefaultSpriteIfNeeded();
                spriteRenderer.sprite = sprite != null ? sprite : defaultSprite;
            }
        }

        public void SetHidden(bool hidden)
        {
            if (spriteRenderer != null)
                spriteRenderer.enabled = !hidden;
        }

        public void SetSorting(int sortingLayerID, int sortingOrder)
        {
            if (spriteRenderer != null)
            {
                spriteRenderer.sortingLayerID = sortingLayerID;
                spriteRenderer.sortingOrder = sortingOrder;
            }
        }

        public void SetAnchorMemberId(int anchorMemberId)
        {
            AnchorMemberId = anchorMemberId;
        }

        /// <summary>
        /// Parents the spring in resting pose under its anchor's visual root,
        /// preserving any in-flight entrance tween's current scale while updating
        /// the resting target.
        /// </summary>
        public void SetParentedRestingTransform(
            Transform parent,
            Vector3 localPosition,
            Quaternion localRotation,
            float scale)
        {
            restingScale = Vector3.one * scale;
            if (parent != null)
            {
                if (transform.parent != parent)
                    transform.SetParent(parent, false);
                transform.localPosition = localPosition;
                transform.localRotation = localRotation;
            }
            else
            {
                transform.position = localPosition;
                transform.rotation = localRotation;
            }

            if (isEntranceHeld)
                transform.localScale = restingScale * heldEntranceScale;
            else if (entranceTween == null || !entranceTween.IsActive())
                transform.localScale = restingScale;
        }

        /// <summary>Waits in the entrance start pose until the entrance plays or is reset.</summary>
        public void HoldLevelEntranceStartPose(float startScale)
        {
            entranceTween?.Kill();
            entranceTween = null;
            isEntranceHeld = true;
            heldEntranceScale = Mathf.Clamp01(startScale);
            transform.localScale = restingScale * heldEntranceScale;
        }

        public void ResetEntranceScale()
        {
            isEntranceHeld = false;
            entranceTween?.Kill();
            entranceTween = null;
            transform.localScale = restingScale;
        }

        public void DetachToPieceForShredder(Transform pieceTransform)
        {
            isEntranceHeld = false;
            entranceTween?.Kill();
            entranceTween = null;
            transform.SetParent(pieceTransform, true);
            transform.localScale = restingScale;
        }

        public void UpdateTransform(Vector3 worldPosition, bool isVertical)
        {
            transform.position = worldPosition;
            transform.rotation = Quaternion.Euler(0f, 0f, isVertical ? 90f : 0f);
        }

        public void OnSpawn()
        {
            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
                spriteRenderer.enabled = true;
            }
        }

        public void PlayLevelEntrance(float delay, float duration, float startScale, Ease ease)
        {
            isEntranceHeld = false;
            entranceTween?.Kill();
            transform.localScale = restingScale * Mathf.Clamp01(startScale);
            entranceTween = transform.DOScale(restingScale, Mathf.Max(.01f, duration))
                .SetDelay(Mathf.Max(0f, delay))
                .SetEase(ease)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        public void OnDespawn()
        {
            isEntranceHeld = false;
            entranceTween?.Kill();
            entranceTween = null;
            if (releaseTween != null)
            {
                releaseTween.Kill();
                releaseTween = null;
            }
            releaseCompleted = null;
            JointId = -1;
            MemberA = -1;
            MemberB = -1;
            AnchorMemberId = -1;
            IsOverBoxPreview = false;
            restingScale = Vector3.one;
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            if (spriteRenderer != null)
            {
                spriteRenderer.sprite = defaultSprite;
                spriteRenderer.color = Color.white;
                spriteRenderer.enabled = false;
            }
        }

        public void PlayShredderRelease(Transform parent, float duration, float travel, float lift,
            float rotation, Action<JointSpringView> completed)
        {
            transform.SetParent(parent, true);
            releaseCompleted = completed;
            duration = Mathf.Max(.01f, duration);
            // Joint keys distinguish the two springs in a seam. Alternate the
            // kick and flick deterministically without a random allocation or
            // depending on the sprite's horizontal/vertical authored rotation.
            float direction = (JointId & 1) == 0 ? -1f : 1f;
            float variation = (JointId & 2) == 0 ? .85f : 1f;
            Vector3 position = transform.position;
            Vector3 angles = transform.eulerAngles;
            releaseTween = DOTween.Sequence().SetLink(gameObject, LinkBehaviour.KillOnDisable).SetAutoKill(true);
            releaseTween.Join(transform.DOMove(
                position + new Vector3(direction * travel * variation, lift * variation, 0f), duration)
                .SetEase(Ease.OutQuad));
            releaseTween.Join(transform.DORotate(
                angles + new Vector3(0f, 0f, -direction * rotation * variation), duration, RotateMode.FastBeyond360)
                .SetEase(Ease.OutQuad));
            if (spriteRenderer != null)
                releaseTween.Insert(duration * .25f,
                    spriteRenderer.DOFade(0f, duration * .75f).SetEase(Ease.InQuad));
            releaseTween.OnComplete(CompleteRelease);
        }

        private void CompleteRelease()
        {
            releaseTween = null;
            Action<JointSpringView> completed = releaseCompleted;
            releaseCompleted = null;
            completed?.Invoke(this);
            Despawn();
        }

        public void Despawn()
        {
            returnHandler?.Invoke(this);
        }
    }
}
