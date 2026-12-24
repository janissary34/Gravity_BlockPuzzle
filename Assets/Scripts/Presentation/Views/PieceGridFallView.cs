using System;
using DG.Tweening;
using DG.Tweening.Core;
using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    [DisallowMultipleComponent]
    public sealed class PieceGridFallView : MonoBehaviour
    {
        [SerializeField] private TweenConfig tweenConfig;

        private Tween activeFallTween;
        private Action pendingOnComplete;
        private Vector3 fallStart;
        private Vector3 fallRunOrigin;
        private Vector3 fallTarget;
        private Vector3 fallDirection;
        private float fallDistance;
        private float fallStartSpeed;
        private float fallElapsed;
        private float arrivalSpeed;
        private float lastFallDrop;
        private int arrivalFrame = -1;
        private float cancelledSpeed;
        private int cancelledFrame = -1;
        private bool hasVisualFloor;
        private float visualFloorCenterY;
        private bool isWaitingOnFloor;

        private DOGetter<float> elapsedGetter;
        private DOSetter<float> elapsedSetter;
        private TweenCallback completeCallback;

        // Grid pieces deliberately have a non-simulated Rigidbody2D. Grid
        // movement is therefore presentation-only and must never depend on a
        // Rigidbody tween being simulated by Physics2D.
        public bool CanPlay => tweenConfig != null;
        public bool IsAnimating => activeFallTween != null && activeFallTween.IsActive();
        public TweenConfig Config => tweenConfig;

        /// <summary>
        /// Straight-line distance of the current fall run, known when the fall
        /// starts and grown by retargets. Lets presentation decide up front
        /// whether a fall is long enough for effects such as the fall trail.
        /// </summary>
        public float PlannedFallDistance => IsAnimating ? Vector3.Distance(fallRunOrigin, fallTarget) : 0f;

        /// <summary>
        /// Downward speed with which the most recent fall reached its target,
        /// valid only in the frame it arrived. Lets an immediate shredder
        /// handoff continue the fall without a visible speed drop.
        /// </summary>
        /// <summary>World height the most recent completed fall run dropped (retargets included).</summary>
        public float LastFallDrop => lastFallDrop;

        public float ArrivalSpeedThisFrame => arrivalFrame == Time.frameCount ? arrivalSpeed : 0f;

        /// <summary>Current speed along the active fall run, or zero when idle.</summary>
        public float CurrentFallSpeed => IsAnimating && tweenConfig != null
            ? tweenConfig.GetGridFallSpeed(fallElapsed, fallStartSpeed)
            : 0f;

        /// <summary>True while a visual floor holds this fall above a lower visual.</summary>
        public bool HasVisualFloor => hasVisualFloor;

        /// <summary>
        /// Downward speed carried when an active fall was cancelled this frame
        /// (for example by boundary shredder capture before OnComplete fired).
        /// </summary>
        public float CancelledSpeedThisFrame => cancelledFrame == Time.frameCount ? cancelledSpeed : 0f;

        /// <summary>
        /// Reads and clears this frame's arrival or cancellation downward speed
        /// so a single fall handoff cannot be consumed twice within one frame.
        /// </summary>
        public float ConsumeHandoffSpeedThisFrame()
        {
            float speed = Mathf.Max(ArrivalSpeedThisFrame, CancelledSpeedThisFrame);
            arrivalFrame = -1;
            cancelledFrame = -1;
            hasVisualFloor = false;
            visualFloorCenterY = 0f;
            return speed;
        }

        private void Awake()
        {
            elapsedGetter = () => fallElapsed;
            elapsedSetter = ApplyElapsed;
            completeCallback = CompleteFall;
        }

        private void OnDisable()
        {
            Cancel();
            arrivalFrame = -1;
            cancelledFrame = -1;
            hasVisualFloor = false;
            visualFloorCenterY = 0f;
        }

        /// <param name="startSpeedCap">
        /// Upper bound for the start speed, used when this piece trails another
        /// fall in the same column so it cannot visually catch up with it.
        /// </param>
        /// <param name="startSpeedFloor">
        /// Lower bound for the start speed, used when another fall comes down
        /// the same column above this piece so it cannot catch this one. The
        /// cap wins when the two conflict.
        /// </param>
        public bool PlayFallTo(
            Vector2 targetPosition,
            Action onComplete,
            float startSpeedCap = float.PositiveInfinity,
            float startSpeedFloor = 0f)
        {
            if (tweenConfig == null)
                return false;

            fallRunOrigin = transform.position;
            return PlayTo(
                targetPosition,
                BoundStartSpeed(tweenConfig.GridFallStartSpeed, startSpeedCap, startSpeedFloor),
                onComplete);
        }

        public bool PlayReleaseTo(
            Vector2 targetPosition,
            Action onComplete,
            float startSpeedCap = float.PositiveInfinity,
            float startSpeedFloor = 0f)
        {
            if (tweenConfig == null)
                return false;

            fallRunOrigin = transform.position;
            return PlayTo(
                targetPosition,
                BoundStartSpeed(tweenConfig.GridReleaseStartSpeed, startSpeedCap, startSpeedFloor),
                onComplete);
        }

        private static float BoundStartSpeed(float configuredSpeed, float cap, float floor)
        {
            return Mathf.Min(Mathf.Max(configuredSpeed, floor), cap);
        }

        /// <summary>
        /// Holds this fall above a lower visual. A fall held by another board visual
        /// waits there: its hidden progress must not run ahead, or the piece would drop
        /// into (or past) the one below as soon as the floor moves. With
        /// <paramref name="canEndOnFloor"/> the fall keeps its schedule and ends on the
        /// floor, where the owner's settling hold takes over.
        /// </summary>
        public void SetVisualFloorCenterY(float minCenterY, bool canEndOnFloor)
        {
            hasVisualFloor = true;
            visualFloorCenterY = minCenterY;
            isWaitingOnFloor = !canEndOnFloor;
            if (!IsAnimating)
                return;

            float reach = isWaitingOnFloor ? CurrentFallSpeed * Time.fixedDeltaTime : 0f;
            bool isOnFloor = transform.position.y <= minCenterY + reach;
            if (isWaitingOnFloor && isOnFloor && fallTarget.y < minCenterY)
            {
                // Applies the pose as well, clamped to the floor.
                activeFallTween.Goto(GetElapsedAtHeight(minCenterY));
                return;
            }

            if (!activeFallTween.IsPlaying())
                activeFallTween.Play();
            if (isOnFloor)
            {
                Vector3 position = transform.position;
                position.y = Mathf.Max(position.y, minCenterY);
                transform.position = position;
            }
        }

        public void ClearVisualFloor()
        {
            hasVisualFloor = false;
            visualFloorCenterY = 0f;
            isWaitingOnFloor = false;
            if (IsAnimating && !activeFallTween.IsPlaying())
                activeFallTween.Play();
        }

        private float GetElapsedAtHeight(float centerY)
        {
            if (fallDirection.y >= 0f)
                return fallElapsed;

            float travelled = Mathf.Clamp((centerY - fallStart.y) / fallDirection.y, 0f, fallDistance);
            return tweenConfig.GetGridFallDuration(travelled, fallStartSpeed);
        }

        /// <summary>
        /// Ends the active fall at its target this frame and runs its
        /// completion, as if it had arrived. Presentation only: the landing
        /// is already committed.
        /// </summary>
        public void FinishNow()
        {
            if (!IsAnimating)
                return;

            ClearVisualFloor();
            activeFallTween.Kill();
            CompleteFall();
        }

        /// <summary>
        /// Extends an active gravity presentation after more legal board space
        /// became available below it. Gameplay commits the new target before
        /// this presentation-only retarget occurs. The current fall speed is
        /// preserved so the piece keeps accelerating.
        /// </summary>
        public bool RetargetReleaseTo(Vector2 targetPosition, Action onComplete)
        {
            if (!IsAnimating || tweenConfig == null)
                return false;

            return PlayTo(
                targetPosition,
                tweenConfig.GetGridFallSpeed(fallElapsed, fallStartSpeed),
                onComplete);
        }

        private bool PlayTo(Vector2 targetPosition, float startSpeed, Action onComplete)
        {
            activeFallTween?.Kill();
            fallStart = transform.position;
            fallTarget = new Vector3(targetPosition.x, targetPosition.y, fallStart.z);
            Vector3 delta = fallTarget - fallStart;
            fallDistance = delta.magnitude;
            fallDirection = fallDistance > 0f ? delta / fallDistance : Vector3.zero;
            fallStartSpeed = startSpeed;
            fallElapsed = 0f;
            pendingOnComplete = onComplete;
            arrivalFrame = -1;
            cancelledFrame = -1;
            hasVisualFloor = false;
            visualFloorCenterY = 0f;
            isWaitingOnFloor = false;

            float duration = tweenConfig.GetGridFallDuration(fallDistance, startSpeed);
            activeFallTween = DOTween.To(elapsedGetter, elapsedSetter, duration, duration)
                // This shares the same transform-based movement path as drag.
                // Physics only owns the later OpenFreefall/Shredding phases.
                .SetUpdate(UpdateType.Normal)
                .SetEase(Ease.Linear)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true)
                .OnComplete(completeCallback);
            return true;
        }

        private void ApplyElapsed(float elapsed)
        {
            fallElapsed = elapsed;
            float travelled = Mathf.Min(
                fallDistance,
                tweenConfig.GetGridFallDistance(elapsed, fallStartSpeed));
            Vector3 next = fallStart + fallDirection * travelled;
            if (hasVisualFloor && next.y < visualFloorCenterY)
                next.y = visualFloorCenterY;
            transform.position = next;
        }

        private void CompleteFall()
        {
            if (hasVisualFloor && isWaitingOnFloor && fallTarget.y < visualFloorCenterY)
            {
                WaitOnFloor();
                return;
            }

            arrivalSpeed = tweenConfig.GetGridFallSpeed(fallElapsed, fallStartSpeed) * Mathf.Max(0f, -fallDirection.y);
            arrivalFrame = Time.frameCount;
            Vector3 finalPosition = hasVisualFloor && fallTarget.y < visualFloorCenterY
                ? new Vector3(fallTarget.x, visualFloorCenterY, fallTarget.z)
                : fallTarget;
            lastFallDrop = Mathf.Max(0f, fallRunOrigin.y - finalPosition.y);
            hasVisualFloor = false;
            visualFloorCenterY = 0f;
            activeFallTween = null;
            transform.position = finalPosition;
            Action onComplete = pendingOnComplete;
            pendingOnComplete = null;
            onComplete?.Invoke();
        }

        // A long frame let the hidden progress reach the end while a board visual still holds
        // this piece up. The finished tween cannot be resumed, so the rest is played anew.
        private void WaitOnFloor()
        {
            float floorCenterY = visualFloorCenterY;
            Vector3 position = transform.position;
            position.y = floorCenterY;
            transform.position = position;
            // DOTween is already retiring the completed tween; killing it again is not safe.
            activeFallTween = null;
            PlayTo(fallTarget, tweenConfig.GetGridFallSpeed(GetElapsedAtHeight(floorCenterY), fallStartSpeed), pendingOnComplete);
            SetVisualFloorCenterY(floorCenterY, canEndOnFloor: false);
        }

        /// <summary>
        /// Stops a grid-fall presentation when another lifecycle owner takes
        /// control of the piece, such as the shredder handoff.
        /// </summary>
        public void Cancel()
        {
            if (IsAnimating && tweenConfig != null)
            {
                cancelledSpeed = tweenConfig.GetGridFallSpeed(fallElapsed, fallStartSpeed) * Mathf.Max(0f, -fallDirection.y);
                cancelledFrame = Time.frameCount;
            }
            else
            {
                cancelledFrame = -1;
            }

            hasVisualFloor = false;
            visualFloorCenterY = 0f;
            activeFallTween?.Kill();
            activeFallTween = null;
            pendingOnComplete = null;
        }
    }
}
