using GravityPuzzle;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Build-time test control that moves the active campaign to the next or
    /// previous level without completing the board or granting its rewards.
    /// Holding the button asks for a level number instead (device builds only).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DebugLevelStepButton : MonoBehaviour, IPointerDownHandler
    {
        [SerializeField] private Button button;
        [SerializeField] private GravityLevelRuntime.LevelStep step = GravityLevelRuntime.LevelStep.Next;
        [Tooltip("Holding the button at least this long opens the level number keyboard on release.")]
        [Min(.1f)] [SerializeField] private float holdSecondsForLevelPrompt = .5f;
        private bool transitionStarted;
        private float pointerDownTime;
        private TouchScreenKeyboard levelPrompt;

        private void Awake()
        {
            if (button == null)
                button = GetComponent<Button>();

            if (button == null)
            {
                Debug.LogWarning("[DebugLevelStep] Button reference is missing; control is disabled.", this);
                enabled = false;
                return;
            }

            // Ensure the button has an enabled, raycastable graphic so user clicks are received
            Image image = GetComponent<Image>();
            if (image != null)
            {
                image.enabled = true;
                image.raycastTarget = true;
                button.targetGraphic = image;
            }

            Graphic[] childGraphics = GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < childGraphics.Length; i++)
            {
                if (childGraphics[i] != null)
                    childGraphics[i].raycastTarget = true;
            }

            button.interactable = true;
        }

        private void OnEnable()
        {
            if (button == null)
                return;

            button.onClick.AddListener(HandleClick);
            RefreshAvailability();
        }

        private void Start()
        {
            RefreshAvailability();
        }

        private void Update()
        {
            if (levelPrompt != null)
                UpdateLevelPrompt();

            if (button != null && !button.interactable && !transitionStarted)
                RefreshAvailability();
        }

        private void OnDisable()
        {
            if (button != null)
                button.onClick.RemoveListener(HandleClick);

            if (levelPrompt != null)
            {
                levelPrompt.active = false;
                levelPrompt = null;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            pointerDownTime = Time.unscaledTime;
        }

        private void HandleClick()
        {
            bool held = Time.unscaledTime - pointerDownTime >= holdSecondsForLevelPrompt;
            if (held && TouchScreenKeyboard.isSupported)
                OpenLevelPrompt();
            else
                StepLevel();
        }

        private void OpenLevelPrompt()
        {
            if (transitionStarted || levelPrompt != null)
                return;

            levelPrompt = TouchScreenKeyboard.Open(
                string.Empty,
                TouchScreenKeyboardType.NumberPad,
                false,
                false,
                false,
                false,
                $"Level 1-{GravityLevelRuntime.CampaignLevelCount}");
        }

        private void UpdateLevelPrompt()
        {
            TouchScreenKeyboard.Status status = levelPrompt.status;
            if (status == TouchScreenKeyboard.Status.Visible)
                return;

            string enteredText = levelPrompt.text;
            levelPrompt = null;
            if (status == TouchScreenKeyboard.Status.Done && int.TryParse(enteredText, out int levelNumber))
                JumpToLevel(levelNumber);
        }

        private void JumpToLevel(int levelNumber)
        {
            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (transitionStarted || activeBoard == null)
                return;

            if (!activeBoard.TryJumpToLevelForDebug(levelNumber))
            {
                Debug.LogWarning($"[DebugLevelStep] Cannot open level {levelNumber}.", this);
                return;
            }

            transitionStarted = true;
            button.interactable = false;
        }

        private void StepLevel()
        {
            if (transitionStarted)
                return;

            transitionStarted = true;
            if (button != null)
                button.interactable = false;

            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (activeBoard != null)
            {
                if (!activeBoard.TryStepLevelForDebug(step))
                {
                    transitionStarted = false;
                    RefreshAvailability();
                    return;
                }
            }
            else
            {
                if (!GravityLevelRuntime.TryStepLevel(step))
                {
                    transitionStarted = false;
                    RefreshAvailability();
                    return;
                }

                UnityEngine.SceneManagement.Scene activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                Infrastructure.Services.SplashSceneLoader.LoadViaSplash(activeScene.name);
            }
        }

        private void RefreshAvailability()
        {
            if (button != null && !transitionStarted)
                button.interactable = GravityLevelRuntime.HasNextLevel;
        }
    }
}
