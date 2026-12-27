using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using GravityPuzzle;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Tutorial;
using GravityPuzzle.Infrastructure.Services;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Scene-authored tutorial pointer. Art may replace its sprite hierarchy
    /// freely as long as the root and optional effect references remain bound.
    /// It never interprets input or changes gameplay state.
    /// </summary>
    public sealed class TutorialHandView : MonoBehaviour
    {
        public static TutorialHandView Active { get; private set; }

        // Where the sprite's fingertip lies from its centre, as drawn and turned for buttons.
        private static readonly Vector2 NaturalFingertip = new Vector2(-54f, 48f);
        private static readonly Vector2 TurnedFingertip = new Vector2(-36f, -63f);
        private const float TurnedAngle = 102f;
        // Past this part of the screen the hand comes from the other side.
        private const float EdgePart = .75f;

        [Header("Authored References")]
        [SerializeField] private RectTransform handRoot;
        [SerializeField] private RectTransform rippleRoot;
        [SerializeField] private CanvasGroup rippleCanvasGroup;
        [SerializeField] private GameObject sparkleRoot;
        [SerializeField] private AudioSource tapAudioSource;
        [SerializeField] private AudioClip tapClip;

        [Header("Loop Tuning")]
        [SerializeField] private Vector2 approachOffset = new Vector2(0f, -72f);
        [SerializeField, Min(.01f)] private float approachDuration = .32f;
        [SerializeField, Min(.01f)] private float pressDuration = .1f;
        [SerializeField, Min(.01f)] private float releaseDuration = .16f;
        [SerializeField, Min(0f)] private float loopWaitDuration = .32f;
        [SerializeField, Min(0f)] private float pressDistance = 16f;
        [SerializeField] private Ease approachEase = Ease.OutSine;
        [SerializeField] private Ease pressEase = Ease.InQuad;
        [SerializeField] private Ease releaseEase = Ease.OutSine;

        private Sequence loop;
        private Vector3 authoredScale;
        private Image handImage;
        private RectTransform currentTarget;

        public bool IsPlaying => loop != null && loop.IsActive();

        private void Awake()
        {
            Active = this;
            if (handRoot == null)
                handRoot = transform as RectTransform;
            if (handImage == null && handRoot != null)
                handImage = handRoot.GetComponent<Image>();
            authoredScale = (handRoot != null && handRoot.localScale.sqrMagnitude > 0.001f)
                ? handRoot.localScale
                : Vector3.one;
            SetEffectsVisible(false);
            SetVisible(false);
        }

        private void Start()
        {
            RefreshActiveTutorial();
        }

        private float nextTutorialRefreshTime;

        private void Update()
        {
            IBoosterFirstUseTutorialGate gate = BoosterFirstUseTutorialRuntime.Gate;
            if (gate != null &&
                (gate.IsBoosterHighlighted(BoosterRewardType.FreezeTimer) ||
                 gate.IsBoosterHighlighted(BoosterRewardType.Hammer) ||
                 gate.IsBoosterHighlighted(BoosterRewardType.Rocket)))
            {
                if (handRoot != null && (!handRoot.gameObject.activeSelf || !IsPlaying) && Time.unscaledTime >= nextTutorialRefreshTime)
                {
                    nextTutorialRefreshTime = Time.unscaledTime + 0.25f;
                    RefreshActiveTutorial();
                }
            }
        }

        public void RefreshActiveTutorial()
        {
            IBoosterFirstUseTutorialGate gate = BoosterFirstUseTutorialRuntime.Gate;
            if (gate == null)
                return;

            BoosterRewardType? targetType = null;
            if (gate.IsBoosterHighlighted(BoosterRewardType.FreezeTimer))
                targetType = BoosterRewardType.FreezeTimer;
            else if (gate.IsBoosterHighlighted(BoosterRewardType.Hammer))
                targetType = BoosterRewardType.Hammer;
            else if (gate.IsBoosterHighlighted(BoosterRewardType.Rocket))
                targetType = BoosterRewardType.Rocket;

            if (targetType.HasValue)
            {
                BoosterButton btn = BoosterFirstUseTutorialRuntime.GetButton(targetType.Value);
                if (btn != null)
                {
                    btn.SetSelectionGlowVisible(true);
                    ShowForButton(btn);
                }
            }
        }

        private void OnDisable()
        {
            StopLoop();
        }

        private void OnDestroy()
        {
            StopLoop();
            if (Active == this)
                Active = null;
        }

        public static void ShowForButton(BoosterButton button)
        {
            if (Active == null || button == null)
                return;

            RectTransform targetRect = button.ButtonComponent != null
                ? button.ButtonComponent.transform as RectTransform
                : button.transform as RectTransform;

            if (targetRect == null)
                targetRect = button.transform as RectTransform;

            Active.ShowForUiTarget(targetRect);
        }

        public static void ShowForBoardTarget(Vector2 worldPosition, Camera gameplayCamera)
        {
            if (gameplayCamera == null)
                gameplayCamera = PrototypeBootstrap.SceneCamera;
            if (Active == null || gameplayCamera == null)
                return;

            Active.ShowAtScreenPosition(gameplayCamera.WorldToScreenPoint(worldPosition));
        }

        public static void Hide()
        {
            if (Active != null)
                Active.SetVisible(false);
        }

        private void ShowForUiTarget(RectTransform target)
        {
            if (target == null)
                return;

            if (target == currentTarget && IsPlaying)
                return;

            currentTarget = target;

            if (handRoot == null)
                handRoot = transform as RectTransform;

            RectTransform parent = handRoot != null ? handRoot.parent as RectTransform : null;
            if (parent == null)
                return;

            SetVisible(true);
            handRoot.SetAsLastSibling();

            Vector2 localTarget = FindLocalCenter(target, parent);

            Vector2 anchor = parent != null ? parent.pivot : new Vector2(0.5f, 0.5f);
            handRoot.anchorMin = anchor;
            handRoot.anchorMax = anchor;
            handRoot.pivot = new Vector2(0.5f, 0.5f);

            // New hand sprite points up-left (~(-54, +48) fingertip from sprite center).
            // Rotating +102 deg tilts the finger ~30 deg toward -X (pointing down-left) above the button.
            handRoot.localRotation = Quaternion.Euler(0f, 0f, 102f);
            if (rippleRoot != null)
                rippleRoot.anchoredPosition = new Vector2(-54f, 48f);

            // Offset aligns the rotated fingertip (~(-36, -63) in parent space) over the button center.
            Vector2 buttonHandCenter = localTarget + new Vector2(36f, 63f);
            Vector2 buttonTapDirection = new Vector2(-36f, -63f).normalized;
            float approachDistance = Mathf.Max(20f, approachOffset.magnitude * 0.65f);
            PlayLoop(buttonHandCenter, -buttonTapDirection * approachDistance, buttonTapDirection * pressDistance);
        }

        /// <summary>
        /// Points at a control from the side where the hand fits on the screen: from above, but
        /// from below at the top, and from the left at the right edge.
        /// </summary>
        /// <param name="pressSeconds">How long each press stays down.</param>
        public void PointAt(RectTransform target, float pressSeconds = 0f)
        {
            var parent = (RectTransform)handRoot.parent;
            SetVisible(true);
            Vector2 localTarget = FindLocalCenter(target, parent);
            Vector2 place = Rect.PointToNormalized(parent.rect, localTarget);
            bool isFromBelow = place.y > EdgePart;
            float side = place.x > EdgePart ? -1f : 1f;

            Vector2 fingertip = isFromBelow ? NaturalFingertip : TurnedFingertip;
            fingertip = new Vector2(fingertip.x * side, fingertip.y) * authoredScale.x;
            handRoot.anchorMin = handRoot.anchorMax = parent.pivot;
            handRoot.pivot = new Vector2(.5f, .5f);
            handRoot.localRotation = Quaternion.Euler(0f, 0f, isFromBelow ? 0f : TurnedAngle * side);
            if (rippleRoot != null)
                rippleRoot.anchoredPosition = NaturalFingertip;

            Vector2 direction = fingertip.normalized;
            float approachDistance = approachOffset.magnitude * authoredScale.x;
            PlayLoop(
                localTarget - fingertip, -direction * approachDistance, direction * pressDistance, pressSeconds);
            handRoot.localScale = new Vector3(authoredScale.x * side, authoredScale.y, authoredScale.z);
        }

        public void StopPointing()
        {
            SetVisible(false);
        }

        private Vector2 FindLocalCenter(RectTransform target, RectTransform parent)
        {
            Canvas handCanvas = handRoot.GetComponentInParent<Canvas>();
            Camera handCam = null;
            if (handCanvas != null && handCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                if (handCanvas.worldCamera == null)
                    handCanvas.worldCamera = PrototypeBootstrap.SceneCamera;
                handCam = handCanvas.worldCamera;
            }

            Canvas targetCanvas = target.GetComponentInParent<Canvas>();
            Camera targetCam = null;
            if (targetCanvas != null && targetCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                if (targetCanvas.worldCamera == null)
                    targetCanvas.worldCamera = PrototypeBootstrap.SceneCamera;
                targetCam = targetCanvas.worldCamera;
            }

            Vector3 worldCenter = target.TransformPoint(target.rect.center);
            Vector2 localTarget;
            if (targetCanvas != null && targetCanvas == handCanvas)
            {
                Vector3 localTarget3D = parent.InverseTransformPoint(worldCenter);
                localTarget = new Vector2(localTarget3D.x, localTarget3D.y);
            }
            else
            {
                Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(targetCam, worldCenter);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPoint, handCam, out localTarget))
                {
                    Vector3 localTarget3D = parent.InverseTransformPoint(worldCenter);
                    localTarget = new Vector2(localTarget3D.x, localTarget3D.y);
                }
            }

            return localTarget;
        }

        private void ShowAtScreenPosition(Vector2 screenPosition)
        {
            if (handRoot == null)
                handRoot = transform as RectTransform;

            RectTransform parent = handRoot != null ? handRoot.parent as RectTransform : null;
            if (parent == null)
                return;

            Canvas canvas = handRoot.GetComponentInParent<Canvas>();
            Camera camera = null;
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                if (canvas.worldCamera == null)
                    canvas.worldCamera = PrototypeBootstrap.SceneCamera;
                camera = canvas.worldCamera;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPosition, camera, out Vector2 localTarget))
                return;

            SetVisible(true);
            handRoot.SetAsLastSibling();

            Vector2 anchor = parent != null ? parent.pivot : new Vector2(0.5f, 0.5f);
            handRoot.anchorMin = anchor;
            handRoot.anchorMax = anchor;
            handRoot.pivot = new Vector2(0.5f, 0.5f);

            // Board targets use the sprite's natural up-left pointing pose.
            handRoot.localRotation = Quaternion.identity;
            if (rippleRoot != null)
                rippleRoot.anchoredPosition = new Vector2(-54f, 48f);

            Vector2 boardHandCenter = localTarget + new Vector2(54f, -48f);
            Vector2 boardTapDirection = new Vector2(-54f, 48f).normalized;
            float approachDistance = Mathf.Max(20f, approachOffset.magnitude * 0.7f);
            PlayLoop(boardHandCenter, -boardTapDirection * approachDistance, boardTapDirection * pressDistance);
        }

        private void PlayLoop(Vector2 targetPosition, Vector2 offset, Vector2 pressDelta, float pressSeconds = 0f)
        {
            StopLoop();
            if (handRoot == null)
                return;

            Vector3 scale = authoredScale;
            if (scale.sqrMagnitude < 0.001f)
                scale = Vector3.one;

            handRoot.localScale = scale;
            Vector2 approachPos = targetPosition + offset;
            Vector2 pressedPos = targetPosition + pressDelta;

            handRoot.anchoredPosition = approachPos;
            loop = DOTween.Sequence()
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
            loop.Append(handRoot.DOAnchorPos(targetPosition, approachDuration).SetEase(approachEase));
            loop.Append(handRoot.DOAnchorPos(pressedPos, pressDuration).SetEase(pressEase));
            loop.AppendCallback(PlayTapEffects);
            loop.AppendInterval(pressSeconds);
            loop.Append(handRoot.DOAnchorPos(targetPosition, releaseDuration).SetEase(releaseEase));
            loop.AppendInterval(loopWaitDuration);
            loop.AppendCallback(() => handRoot.anchoredPosition = approachPos);
            loop.SetLoops(-1, LoopType.Restart);
        }

        private void PlayTapEffects()
        {
            SetEffectsVisible(true);
            if (rippleRoot != null)
            {
                rippleRoot.DOKill();
                rippleRoot.localScale = Vector3.one * .55f;
                rippleRoot.DOScale(Vector3.one * 1.25f, releaseDuration)
                    .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                    .SetAutoKill(true);
            }

            if (rippleCanvasGroup != null)
            {
                rippleCanvasGroup.DOKill();
                rippleCanvasGroup.alpha = 1f;
                rippleCanvasGroup.DOFade(0f, releaseDuration)
                    .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                    .SetAutoKill(true)
                    .OnComplete(() => SetEffectsVisible(false));
            }

            if (SoundFeedbackRuntime.IsSoundEnabled && tapAudioSource != null && tapClip != null)
                tapAudioSource.PlayOneShot(tapClip);
        }

        private void SetVisible(bool visible)
        {
            if (!visible)
            {
                StopLoop();
                SetEffectsVisible(false);
            }

            if (handImage == null && handRoot != null)
                handImage = handRoot.GetComponent<Image>();

            if (handRoot != null)
            {
                if (visible)
                {
                    handRoot.SetAsLastSibling();
                    if (!handRoot.gameObject.activeSelf)
                        handRoot.gameObject.SetActive(true);
                    if (handImage != null)
                        handImage.enabled = true;
                }
                else
                {
                    if (handImage != null)
                        handImage.enabled = false;

                    if (handRoot.gameObject != gameObject)
                        handRoot.gameObject.SetActive(false);
                }
            }
        }

        private void SetEffectsVisible(bool visible)
        {
            if (sparkleRoot != null)
                sparkleRoot.SetActive(visible);
            if (rippleRoot != null)
                rippleRoot.gameObject.SetActive(visible);
        }

        private void StopLoop()
        {
            currentTarget = null;
            loop?.Kill();
            loop = null;
            if (handRoot != null)
                handRoot.DOKill();
            if (rippleRoot != null)
                rippleRoot.DOKill();
            if (rippleCanvasGroup != null)
                rippleCanvasGroup.DOKill();
        }
    }
}
