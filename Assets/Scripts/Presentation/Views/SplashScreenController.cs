using System;
using System.Collections;
using GravityPuzzle.Config;
using GravityPuzzle.Infrastructure.Services;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Owns the splash screen presentation and persistent level-transition overlay.
    /// It survives across scenes via DontDestroyOnLoad so level changes can display
    /// the loading cover without needing an extra intermediate scene load.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SplashScreenController : MonoBehaviour
    {
        public static SplashScreenController Instance { get; private set; }

        [Header("Presentation")]
        [SerializeField] private Image loadingBarFill;
        [SerializeField] private Canvas rootCanvas;
        [SerializeField] private CanvasGroup fadeCanvasGroup;
        [SerializeField, Min(0f)] private float fadeDurationSeconds = .15f;

        [Header("Looks")]
        [Tooltip("Decides whether transitions use their own look. Empty keeps the start-up picture everywhere.")]
        [SerializeField] private UiFlowConfig flowConfig;
        [Tooltip("Picture shown while the game starts.")]
        [SerializeField] private GameObject[] startupLook;
        [Tooltip("Shown between screens. Inactive while the cover is open, so nothing on it animates unseen.")]
        [SerializeField] private GameObject transitionLook;
        [Tooltip("Share of their speed the gears turn at until the old scene is gone. Replacing it holds one frame, which only shows on something that moves fast.")]
        [SerializeField, Range(0f, 1f)] private float gearStartSpeed = .2f;
        [SerializeField, Min(0f)] private float gearSpinUpSeconds = .3f;

        [Header("Circle Transition")]
        [Tooltip("UIScreenIris material. When set, in-game transitions close and open as a circle instead of fading.")]
        [SerializeField] private Material irisMaterial;
        [SerializeField, Min(.01f)] private float irisCloseSeconds = .32f;
        [SerializeField, Min(.01f)] private float irisOpenSeconds = .38f;

        [Header("Scene Handoff")]
        [SerializeField] private string destinationSceneName = "Scene1";
        [SerializeField, Min(0f)] private float minimumDisplaySeconds = 0f;

        // Fully open: just past the screen corners, soft edge included.
        private const float IrisOpenRadius = 1.06f;
        // The first frames after a load are long; without a cap the circle would jump open.
        private const float MaxIrisFrameSeconds = 1f / 30f;
        private const float LevelReadyTimeoutSeconds = 5f;
        private static readonly int IrisRadiusId = Shader.PropertyToID("_ScreenIrisRadius");

        private Graphic[] uncutGraphics;
        private RotatingShinePresentation gears;
        private float irisRadius;
        private Coroutine activeTransitionRoutine;
        private bool isLevelReady;
        private Action coverOpened;

        /// <summary>True from the start of a transition until the cover has fully opened.</summary>
        public bool IsCovering => activeTransitionRoutine != null;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            PrototypeBootstrap.EnforcePortraitOrientation();

            if (rootCanvas == null)
                rootCanvas = GetComponent<Canvas>();

            if (fadeCanvasGroup == null)
                fadeCanvasGroup = GetComponent<CanvasGroup>();

            if (transitionLook != null)
                gears = transitionLook.GetComponentInChildren<RotatingShinePresentation>(true);

            if (rootCanvas != null)
                rootCanvas.sortingOrder = 999;

            if (fadeCanvasGroup != null)
            {
                fadeCanvasGroup.alpha = 1f;
                fadeCanvasGroup.blocksRaycasts = true;
            }

            PrepareIris();
            SetProgress(0f);
        }

        private void PrepareIris()
        {
            if (irisMaterial == null)
                return;

            // Text has its own shader and cannot be cut; it only shows while
            // the cover is fully closed.
            Graphic[] graphics = GetComponentsInChildren<Graphic>(true);
            var uncut = new System.Collections.Generic.List<Graphic>();
            for (int index = 0; index < graphics.Length; index++)
            {
                if (graphics[index] is Image image)
                    image.material = irisMaterial;
                else
                    uncut.Add(graphics[index]);
            }

            uncutGraphics = uncut.ToArray();
            SetIrisRadius(0f);
        }

        private IEnumerator Start()
        {
            // If already running a transition, do not duplicate
            if (activeTransitionRoutine != null)
                yield break;

            yield return null;

            if (string.IsNullOrWhiteSpace(destinationSceneName) ||
                !Application.CanStreamedLevelBeLoaded(destinationSceneName))
            {
                Debug.LogError(
                    $"[Splash] Destination scene '{destinationSceneName}' is not available in Build Settings.",
                    this);
                yield break;
            }

            activeTransitionRoutine = StartCoroutine(ExecuteTransition(destinationSceneName, fadeIn: false));
        }

        /// <summary>
        /// Transitions to the specified scene using the persistent loading cover.
        /// </summary>
        public void TransitionToScene(string targetScene)
        {
            if (string.IsNullOrWhiteSpace(targetScene))
                return;

            if (activeTransitionRoutine != null)
                StopCoroutine(activeTransitionRoutine);

            activeTransitionRoutine = StartCoroutine(ExecuteTransition(targetScene, fadeIn: true));
        }

        /// <summary>
        /// Called by the scene composition root when the board and level runtime
        /// have finished building and the level is ready for user interaction.
        /// <paramref name="onCoverOpened"/> runs once, when the cover has fully
        /// opened; a new transition drops it.
        /// </summary>
        public void NotifyLevelReady(Action onCoverOpened = null)
        {
            isLevelReady = true;
            coverOpened = onCoverOpened;
        }

        private IEnumerator ExecuteTransition(string targetScene, bool fadeIn)
        {
            isLevelReady = false;
            coverOpened = null;
            SetProgress(0f);
            ShowLook(isTransition: fadeIn);
            bool coverWasVisible = rootCanvas != null && rootCanvas.enabled;

            if (rootCanvas != null)
            {
                rootCanvas.enabled = true;
                rootCanvas.sortingOrder = 999;
            }

            SoundFeedbackRuntime.SetMusicQuiet(MusicQuietReason.LoadingCover, true);
            if (fadeIn)
                SoundFeedbackRuntime.CoverClosing();

            if (fadeCanvasGroup != null)
            {
                fadeCanvasGroup.blocksRaycasts = true;
                if (fadeIn && irisMaterial != null)
                {
                    // An interrupted opening closes from where it was.
                    if (!coverWasVisible)
                        SetIrisRadius(IrisOpenRadius);
                    fadeCanvasGroup.alpha = 1f;
                    yield return AnimateIris(0f, irisCloseSeconds);
                }
                else if (fadeIn && fadeDurationSeconds > 0f)
                {
                    yield return FadeCanvasGroup(0f, 1f, fadeDurationSeconds);
                }
                else
                {
                    fadeCanvasGroup.alpha = 1f;
                }
            }

            // Ensure the loading screen is drawn before the active scene is torn down
            yield return new WaitForEndOfFrame();

            AsyncOperation loadOperation = SceneManager.LoadSceneAsync(targetScene);
            if (loadOperation == null)
            {
                Debug.LogError($"[Splash] Unable to begin loading '{targetScene}'.", this);
                if (fadeCanvasGroup != null)
                {
                    fadeCanvasGroup.alpha = 0f;
                    fadeCanvasGroup.blocksRaycasts = false;
                }
                HideCover();
                SoundFeedbackRuntime.SetMusicQuiet(MusicQuietReason.LoadingCover, false);
                activeTransitionRoutine = null;
                yield break;
            }

            float elapsedSeconds = 0f;

            while (!loadOperation.isDone)
            {
                elapsedSeconds += Time.unscaledDeltaTime;
                float loadProgress = Mathf.Clamp01(loadOperation.progress / 0.9f);
                float displayProgress = minimumDisplaySeconds <= 0f
                    ? loadProgress
                    : Mathf.Min(loadProgress, elapsedSeconds / minimumDisplaySeconds);
                SetProgress(displayProgress);
                yield return null;
            }

            SetProgress(1f);
            if (IsTransitionLookShown && gears != null)
                gears.SetSpeed(1f, gearSpinUpSeconds);

            // The level is built over many frames; the limit only frees a scene that never answers.
            float waitTimeout = LevelReadyTimeoutSeconds;
            while (!isLevelReady && waitTimeout > 0f)
            {
                waitTimeout -= Time.unscaledDeltaTime;
                elapsedSeconds += Time.unscaledDeltaTime;
                yield return null;
            }

            while (IsTransitionLookShown && elapsedSeconds < flowConfig.LoadingLookMinimumSeconds)
            {
                elapsedSeconds += Time.unscaledDeltaTime;
                yield return null;
            }

            // Brief frame buffer so the newly initialized board renders cleanly
            yield return null;
            yield return OpenCover();
        }

        private IEnumerator OpenCover()
        {
            SoundFeedbackRuntime.CoverOpening();
            SoundFeedbackRuntime.SetMusicQuiet(MusicQuietReason.LoadingCover, false);
            if (fadeCanvasGroup != null)
            {
                if (irisMaterial != null)
                    yield return AnimateIris(IrisOpenRadius, irisOpenSeconds);
                else if (fadeDurationSeconds > 0f)
                    yield return FadeCanvasGroup(fadeCanvasGroup.alpha, 0f, fadeDurationSeconds);
                fadeCanvasGroup.alpha = 0f;
                fadeCanvasGroup.blocksRaycasts = false;
            }

            HideCover();
            activeTransitionRoutine = null;
            Action opened = coverOpened;
            coverOpened = null;
            opened?.Invoke();
        }

        private bool IsTransitionLookShown => transitionLook != null && transitionLook.activeSelf;

        private void ShowLook(bool isTransition)
        {
            if (transitionLook == null)
                return;

            bool usesTransitionLook = isTransition && flowConfig != null && flowConfig.UseNewLoadingLook;
            transitionLook.SetActive(usesTransitionLook);
            if (usesTransitionLook && gears != null)
                gears.SetSpeed(gearStartSpeed, 0f);
            for (int index = 0; index < startupLook.Length; index++)
                startupLook[index].SetActive(!usesTransitionLook);
        }

        private void HideCover()
        {
            if (rootCanvas != null)
                rootCanvas.enabled = false;
            if (transitionLook != null)
                transitionLook.SetActive(false);
        }

        private IEnumerator AnimateIris(float targetRadius, float duration)
        {
            float startRadius = irisRadius;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Mathf.Min(Time.unscaledDeltaTime, MaxIrisFrameSeconds);
                float progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                SetIrisRadius(Mathf.Lerp(startRadius, targetRadius, progress));
                yield return null;
            }

            SetIrisRadius(targetRadius);
        }

        private void SetIrisRadius(float radius)
        {
            irisRadius = radius;
            Shader.SetGlobalFloat(IrisRadiusId, radius);
            bool isClosed = radius <= 0f;
            for (int index = 0; index < uncutGraphics.Length; index++)
            {
                if (uncutGraphics[index].enabled != isClosed)
                    uncutGraphics[index].enabled = isClosed;
            }
        }

        private IEnumerator FadeCanvasGroup(float fromAlpha, float toAlpha, float duration)
        {
            float elapsed = 0f;
            fadeCanvasGroup.alpha = fromAlpha;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                fadeCanvasGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }
            fadeCanvasGroup.alpha = toAlpha;
        }

        private void SetProgress(float progress)
        {
            if (loadingBarFill != null)
                loadingBarFill.fillAmount = Mathf.Clamp01(progress);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }
    }
}
