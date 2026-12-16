using GravityPuzzle.Infrastructure.Services;
using TMPro;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Development-build FPS readout: average frame rate and slowest frame of
    /// the last <see cref="windowFrameCount"/> frames. Place it on a HUD text
    /// in the Editor; it disables itself (and hides its text) in release builds.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FpsOverlayView : MonoBehaviour
    {
        [SerializeField] private TMP_Text label;
        [Tooltip("Frames averaged for the readout (120 = two seconds at 60 FPS).")]
        [Min(1)] [SerializeField] private int windowFrameCount = 120;
        [Tooltip("Seconds between text refreshes, so the readout does not rebuild every frame.")]
        [Min(.05f)] [SerializeField] private float refreshInterval = .5f;

        private FrameRateMonitor monitor;
        private float nextRefreshTime;

        private void Awake()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            monitor = new FrameRateMonitor(windowFrameCount);
            if (label == null)
            {
                Debug.LogWarning("[FPS Overlay] Label reference is missing; overlay is disabled.", this);
                enabled = false;
            }
#else
            if (label != null)
                label.enabled = false;
            enabled = false;
#endif
        }

        private void OnEnable()
        {
            monitor?.Reset();
            nextRefreshTime = 0f;
        }

        private void Update()
        {
            monitor.AddFrame(Time.unscaledDeltaTime);
            if (Time.unscaledTime < nextRefreshTime)
                return;

            nextRefreshTime = Time.unscaledTime + refreshInterval;
            label.SetText("{0:0} FPS  max {1:0.0} ms", monitor.AverageFramesPerSecond, monitor.WorstFrameMilliseconds);
        }
    }
}
