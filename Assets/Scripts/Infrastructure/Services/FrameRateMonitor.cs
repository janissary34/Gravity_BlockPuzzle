namespace GravityPuzzle.Infrastructure.Services
{
    /// <summary>
    /// Rolling frame-time window for on-device FPS measurement: the average
    /// frame rate over the window and its slowest frame. Allocation-free after
    /// construction.
    /// </summary>
    public sealed class FrameRateMonitor
    {
        private readonly float[] frameSeconds;
        private int nextIndex;
        private int sampleCount;
        private float windowSeconds;

        public FrameRateMonitor(int windowFrameCount)
        {
            frameSeconds = new float[windowFrameCount < 1 ? 1 : windowFrameCount];
        }

        public int SampleCount => sampleCount;

        /// <summary>Frames per second averaged over the window; 0 before the first sample.</summary>
        public float AverageFramesPerSecond => windowSeconds > 0f ? sampleCount / windowSeconds : 0f;

        /// <summary>Slowest frame in the window, in milliseconds.</summary>
        public float WorstFrameMilliseconds
        {
            get
            {
                float worst = 0f;
                for (int index = 0; index < sampleCount; index++)
                {
                    if (frameSeconds[index] > worst)
                        worst = frameSeconds[index];
                }

                return worst * 1000f;
            }
        }

        public void AddFrame(float deltaSeconds)
        {
            if (deltaSeconds <= 0f)
                return;

            if (sampleCount == frameSeconds.Length)
                windowSeconds -= frameSeconds[nextIndex];
            else
                sampleCount++;

            frameSeconds[nextIndex] = deltaSeconds;
            windowSeconds += deltaSeconds;
            nextIndex = (nextIndex + 1) % frameSeconds.Length;
        }

        public void Reset()
        {
            nextIndex = 0;
            sampleCount = 0;
            windowSeconds = 0f;
        }
    }
}
