using UnityEngine;

namespace GravityPuzzle
{
    /// <summary>
    /// Automatically adjusts RectTransform anchors to fit within mobile Screen.safeArea cutouts (notches/dynamic island).
    /// Attach this component to a top-level UI Container panel inside your Canvas.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public class UISafeArea : MonoBehaviour
    {
        [Header("Safe Area Edges")]
        [SerializeField] private bool applyLeft = true;
        [SerializeField] private bool applyRight = true;
        [SerializeField] private bool applyTop = true;
        [SerializeField] private bool applyBottom = true;

        private RectTransform rectTransform;
        private Rect lastSafeArea = new Rect(0, 0, 0, 0);
        private Vector2Int lastScreenSize = new Vector2Int(0, 0);
        private ScreenOrientation lastOrientation = ScreenOrientation.Unknown;

        private void Awake()
        {
            CacheReferences();
            ApplySafeArea();
        }

        private void OnEnable()
        {
            CacheReferences();
            ApplySafeArea();
        }

        private void Update()
        {
            if (HasScreenOrSafeAreaChanged())
            {
                ApplySafeArea();
            }
        }

        private bool HasScreenOrSafeAreaChanged()
        {
            return lastSafeArea != Screen.safeArea ||
                   lastScreenSize.x != Screen.width ||
                   lastScreenSize.y != Screen.height ||
                   lastOrientation != Screen.orientation;
        }

        public void ApplySafeArea()
        {
            if (rectTransform == null)
                return;

            Rect safeArea = Screen.safeArea;

            lastSafeArea = safeArea;
            lastScreenSize = new Vector2Int(Screen.width, Screen.height);
            lastOrientation = Screen.orientation;

            if (Screen.width <= 0 || Screen.height <= 0)
                return;

            Vector2 anchorMin = safeArea.position;
            Vector2 anchorMax = safeArea.position + safeArea.size;

            anchorMin.x = applyLeft ? Mathf.Clamp01(anchorMin.x / Screen.width) : 0f;
            anchorMin.y = applyBottom ? Mathf.Clamp01(anchorMin.y / Screen.height) : 0f;
            anchorMax.x = applyRight ? Mathf.Clamp01(anchorMax.x / Screen.width) : 1f;
            anchorMax.y = applyTop ? Mathf.Clamp01(anchorMax.y / Screen.height) : 1f;

            rectTransform.anchorMin = anchorMin;
            rectTransform.anchorMax = anchorMax;
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;
        }

        private Canvas targetCanvas;

        private void CacheReferences()
        {
            if (rectTransform == null)
                rectTransform = GetComponent<RectTransform>();
            if (targetCanvas == null)
                targetCanvas = GetComponent<Canvas>();
            EnsureCanvasCamera();
        }

        private void EnsureCanvasCamera()
        {
            if (targetCanvas != null && targetCanvas.renderMode == RenderMode.ScreenSpaceCamera && targetCanvas.worldCamera == null)
            {
                Camera cam = PrototypeBootstrap.SceneCamera;
                if (cam != null)
                    targetCanvas.worldCamera = cam;
            }
        }
    }
}
