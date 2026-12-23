using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.VFX;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Presentation-only owner of a piece's Key or Lock icon and of a Key's
    /// flight into a Lock. Renderers are borrowed from the owning piece's
    /// pooled presentation slots and fully reset before they are returned.
    /// The owning piece decides the Key/Lock gameplay state; this class only
    /// reports when the arrival presentation has finished.
    /// </summary>
    public sealed class KeyLockBadgePresentation
    {
        // Lays the upright Key icon horizontal; geometry, not tuning.
        private const float KeyLayDownAngle = 90f;

        private readonly Transform slotRoot;
        private readonly SpriteSplitBreakEffect splitEffect;
        private SpriteRenderer badgeRenderer;
        private SpriteRenderer flightRenderer;
        private Sequence flightSequence;
        private Sequence breakSequence;
        private readonly TweenCallback moveKeyBehindLockCallback;
        private readonly TweenCallback emitTrailCallback;
        private IUnlockBurstVfx flightTrail;
        private Vector2 lastTrailPosition;
        private bool isKeyBehindLock;
        private Vector3 lastBadgeWorldPosition;
        private bool hasBadgePosition;

        public KeyLockBadgePresentation(Transform slotRoot)
        {
            this.slotRoot = slotRoot;
            splitEffect = new SpriteSplitBreakEffect(slotRoot);
            moveKeyBehindLockCallback = MoveKeyBehindLock;
            emitTrailCallback = EmitTrail;
        }

        /// <summary>Supplies the trail drawn behind a flying Key; null flies without one.</summary>
        public void SetFlightTrail(IUnlockBurstVfx trail)
        {
            flightTrail = trail;
        }

        public bool HasBadge => badgeRenderer != null;
        public bool IsKeyFlightPlaying => flightSequence != null && flightSequence.IsActive();

        public void SetSortingOrder(int sortingOrder)
        {
            if (badgeRenderer != null)
                badgeRenderer.sortingOrder = sortingOrder;
            if (flightRenderer != null)
                flightRenderer.sortingOrder = GetFlightSortingOrder(sortingOrder);
            splitEffect.SetSortingOrder(sortingOrder);
        }

        /// <summary>
        /// Returns the live badge centre, or its last centre after it was
        /// cleared, so a Key destroyed by its final Hammer hit can still fly.
        /// </summary>
        public bool TryGetBadgeWorldPosition(out Vector3 position)
        {
            if (badgeRenderer != null)
                lastBadgeWorldPosition = badgeRenderer.transform.position;

            position = lastBadgeWorldPosition;
            return hasBadgePosition;
        }

        /// <summary>
        /// Returns the live visible badge bounds centre when the badge is active,
        /// ensuring Hammer strikes align with the rendered icon rather than a stale position.
        /// </summary>
        public bool TryGetBadgeVisualCenter(out Vector2 center)
        {
            if (badgeRenderer != null && badgeRenderer.enabled)
            {
                Vector3 boundsCenter = badgeRenderer.bounds.center;
                lastBadgeWorldPosition = boundsCenter;
                center = boundsCenter;
                return true;
            }

            center = default;
            return false;
        }

        public bool Owns(SpriteRenderer renderer)
        {
            return renderer != null &&
                   (renderer == badgeRenderer || renderer == flightRenderer || splitEffect.Owns(renderer));
        }

        public void ShowBadge(
            SpriteRenderer slot,
            Transform owner,
            Sprite sprite,
            Material material,
            Color color,
            Vector3 worldPosition,
            Vector3 localScale,
            int sortingLayerId,
            int sortingOrder,
            string objectName)
        {
            ClearBadge();
            if (slot == null || owner == null || sprite == null)
                return;

            ConfigureSlot(slot, owner, sprite, material, color, sortingLayerId, sortingOrder, objectName);
            slot.transform.position = worldPosition;
            slot.transform.localScale = localScale;
            badgeRenderer = slot;
            lastBadgeWorldPosition = worldPosition;
            hasBadgePosition = true;
        }

        public void ClearBadge()
        {
            KillBreak();
            splitEffect.Clear(slotRoot);
            if (badgeRenderer != null)
                lastBadgeWorldPosition = badgeRenderer.transform.position;
            Release(ref badgeRenderer);
        }

        /// <summary>
        /// Plays a Key jumping from <paramref name="worldStart"/> to this
        /// piece's Lock badge while lying down horizontally, then turning about
        /// its long axis inside it. <paramref name="onArrived"/>
        /// runs only if the sequence completes; a kill (pool return or Clear)
        /// never reports an arrival. Returns false when nothing can be played.
        /// </summary>
        public bool PlayKeyArrival(
            SpriteRenderer slot,
            Transform owner,
            Sprite keySprite,
            Material material,
            Color color,
            Vector3 worldStart,
            Vector3 localScale,
            TweenConfig config,
            TweenCallback onArrived)
        {
            if (slot == null || owner == null || keySprite == null || config == null || badgeRenderer == null)
                return false;

            KillFlight();
            Release(ref flightRenderer);
            isKeyBehindLock = false;
            ConfigureSlot(
                slot,
                owner,
                keySprite,
                material,
                color,
                badgeRenderer.sortingLayerID,
                GetFlightSortingOrder(badgeRenderer.sortingOrder),
                "Key Flight");

            // The flight runs in the Lock's local space so it still lands on a
            // Lock that moves meanwhile (for example one carried by the Rocket).
            Vector3 lockCentre = badgeRenderer.transform.localPosition;
            Vector3 localStart = owner.InverseTransformPoint(worldStart);
            localStart.z = lockCentre.z - .01f;
            slot.transform.localPosition = localStart;
            slot.transform.localScale = localScale;
            flightRenderer = slot;
            lastTrailPosition = slot.transform.position;

            // The Key icon stands upright with its bit at the bottom. In flight it
            // lies down so the bit points at the Lock and lands with its tip at
            // the Lock's near edge. It then slides in behind the Lock, which hides
            // the inserted bit, and turns about its own long axis like a key
            // turning in a keyhole.
            float direction = lockCentre.x >= localStart.x ? 1f : -1f;
            float layDownAngle = KeyLayDownAngle * direction;
            Bounds lockBounds = badgeRenderer.sprite.bounds;
            Vector3 lockScale = badgeRenderer.transform.localScale;
            float lockHalfWidth = lockBounds.extents.x * Mathf.Abs(lockScale.x);
            Bounds keyBounds = keySprite.bounds;
            float keyCentreToTip = (keyBounds.center.y - keyBounds.min.y) * Mathf.Abs(localScale.y);
            float keyholeY = lockCentre.y + (lockBounds.center.y + config.KeyholeHeightOffset * lockBounds.size.y) * lockScale.y;
            float insertedTipX = lockCentre.x + direction * config.KeyInsertedTipOffset * lockHalfWidth;
            Vector3 insertedPosition = new Vector3(insertedTipX - direction * keyCentreToTip, keyholeY, localStart.z);
            Vector3 entryPosition = new Vector3(
                lockCentre.x - direction * (lockHalfWidth + keyCentreToTip),
                keyholeY,
                localStart.z);

            float ownerScale = Mathf.Max(Mathf.Abs(owner.lossyScale.y), .0001f);
            flightSequence = DOTween.Sequence()
                .Append(slot.transform
                    .DOLocalJump(entryPosition, config.KeyFlightArcHeight / ownerScale, 1, config.KeyFlightDuration)
                    .SetEase(config.KeyFlightEase))
                .Join(slot.transform
                    .DOLocalRotate(new Vector3(0f, 0f, layDownAngle), config.KeyFlightDuration)
                    .SetEase(config.KeyFlightEase))
                .AppendCallback(moveKeyBehindLockCallback)
                .Append(slot.transform
                    .DOLocalMove(insertedPosition, config.KeyInsertDuration)
                    .SetEase(config.KeyInsertEase))
                .Append(slot.transform
                    .DOLocalRotate(new Vector3(0f, config.KeyTurnAngle, 0f), config.KeyTurnDuration, RotateMode.LocalAxisAdd)
                    .SetEase(config.KeyTurnEase))
                .OnUpdate(emitTrailCallback)
                .OnComplete(onArrived)
                .SetLink(owner.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
            return true;
        }

        /// <summary>
        /// Grows and fades the Key or Lock badge and any arrived Key, then
        /// returns both renderers. Without a config they are returned immediately.
        /// </summary>
        public void PlayBadgeBreak(TweenConfig config, Transform owner)
        {
            KillFlight();
            KillBreak();
            if (config == null || owner == null || (badgeRenderer == null && flightRenderer == null))
            {
                Clear();
                return;
            }

            breakSequence = DOTween.Sequence();
            AppendBreak(breakSequence, badgeRenderer, config);
            AppendBreak(breakSequence, flightRenderer, config);
            breakSequence
                .OnComplete(Clear)
                .SetLink(owner.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        /// <summary>
        /// Splits the Lock badge into left and right halves that separate and fade
        /// out like Bomb defusal. Falls back to false if split slots or material are unavailable.
        /// </summary>
        public bool PlayBadgeSplit(
            SpriteRenderer leftRenderer,
            SpriteRenderer rightRenderer,
            Material splitMaterial,
            TweenConfig config,
            Transform owner)
        {
            KillFlight();
            KillBreak();
            splitEffect.Clear(slotRoot);
            if (badgeRenderer == null || !badgeRenderer.enabled || badgeRenderer.sprite == null ||
                leftRenderer == null || rightRenderer == null ||
                splitMaterial == null || config == null || owner == null)
            {
                return false;
            }

            if (!splitEffect.Play(
                    badgeRenderer,
                    leftRenderer,
                    rightRenderer,
                    owner,
                    splitMaterial,
                    config,
                    "Lock Break Left",
                    "Lock Break Right",
                    slotRoot))
            {
                return false;
            }

            lastBadgeWorldPosition = badgeRenderer.bounds.center;
            Release(ref badgeRenderer);
            Release(ref flightRenderer);
            hasBadgePosition = false;
            isKeyBehindLock = false;
            return true;
        }

        /// <summary>
        /// The arrived Key finished turning: the Lock and Key icons fade out
        /// in place, then both renderers are returned. Without a config they
        /// are returned immediately.
        /// </summary>
        public void PlayUnlockFade(TweenConfig config, Transform owner)
        {
            KillFlight();
            KillBreak();
            if (config == null || owner == null || (badgeRenderer == null && flightRenderer == null))
            {
                Clear();
                return;
            }

            breakSequence = DOTween.Sequence();
            AppendFade(breakSequence, badgeRenderer, config);
            AppendFade(breakSequence, flightRenderer, config);
            breakSequence
                .OnComplete(Clear)
                .SetLink(owner.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        public void ClearSplit()
        {
            splitEffect.Clear(slotRoot);
        }

        public void Clear()
        {
            KillFlight();
            KillBreak();
            splitEffect.Clear(slotRoot);
            Release(ref badgeRenderer);
            Release(ref flightRenderer);
            hasBadgePosition = false;
            isKeyBehindLock = false;
        }

        private int GetFlightSortingOrder(int lockSortingOrder)
        {
            return isKeyBehindLock ? lockSortingOrder - 1 : lockSortingOrder + 1;
        }

        private void MoveKeyBehindLock()
        {
            isKeyBehindLock = true;
            if (flightRenderer != null && badgeRenderer != null)
                flightRenderer.sortingOrder = GetFlightSortingOrder(badgeRenderer.sortingOrder);
        }

        private void EmitTrail()
        {
            // Once inserted the Key only turns inside the Lock.
            if (flightTrail == null || flightRenderer == null || isKeyBehindLock)
                return;

            lastTrailPosition = flightTrail.EmitFlightTrail(
                lastTrailPosition,
                flightRenderer.transform.position,
                flightRenderer.color,
                flightRenderer.sortingOrder - 1);
        }

        private static void AppendBreak(Sequence sequence, SpriteRenderer renderer, TweenConfig config)
        {
            if (renderer == null)
                return;

            Transform target = renderer.transform;
            sequence.Join(target
                .DOScale(target.localScale * config.LockBreakScale, config.LockBreakDuration)
                .SetEase(config.LockBreakEase));
            sequence.Join(renderer
                .DOFade(0f, config.LockBreakDuration)
                .SetEase(config.LockBreakEase));
        }

        private static void AppendFade(Sequence sequence, SpriteRenderer renderer, TweenConfig config)
        {
            if (renderer == null)
                return;

            sequence.Join(renderer
                .DOFade(0f, config.LockUnlockFadeDuration)
                .SetEase(config.LockUnlockFadeEase));
        }

        private static void ConfigureSlot(
            SpriteRenderer slot,
            Transform owner,
            Sprite sprite,
            Material material,
            Color color,
            int sortingLayerId,
            int sortingOrder,
            string objectName)
        {
            slot.transform.SetParent(owner, false);
            slot.transform.localRotation = Quaternion.identity;
            slot.gameObject.name = objectName;
            slot.sprite = sprite;
            if (material != null)
                slot.sharedMaterial = material;
            slot.SetPropertyBlock(null);
            slot.color = color;
            slot.flipX = false;
            slot.flipY = false;
            slot.drawMode = SpriteDrawMode.Simple;
            slot.maskInteraction = SpriteMaskInteraction.None;
            slot.sortingLayerID = sortingLayerId;
            slot.sortingOrder = sortingOrder;
            slot.enabled = true;
        }

        private void Release(ref SpriteRenderer renderer)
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
            renderer.transform.SetParent(slotRoot, false);
            renderer.transform.localPosition = Vector3.zero;
            renderer.transform.localRotation = Quaternion.identity;
            renderer.transform.localScale = Vector3.one;
            renderer = null;
        }

        private void KillFlight()
        {
            if (flightSequence != null)
            {
                flightSequence.Kill();
                flightSequence = null;
            }
        }

        private void KillBreak()
        {
            if (breakSequence != null)
            {
                breakSequence.Kill();
                breakSequence = null;
            }
        }
    }
}
