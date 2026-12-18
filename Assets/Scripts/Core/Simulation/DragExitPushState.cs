namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Accumulates a held piece's downward push while it already rests on the
    /// board floor over an open shredder lane. Crossing the threshold means the
    /// player is pushing the piece into the shredder, so the drag ends as a
    /// normal release. Integer fixed-point ticks keep the result independent of
    /// how the pointer motion is split across frames.
    /// </summary>
    public struct DragExitPushState
    {
        private long accumulatedTicks;

        public long AccumulatedTicks => accumulatedTicks;

        public void Reset()
        {
            accumulatedTicks = 0;
        }

        /// <summary>
        /// Feeds one frame of vertical drag input. Returns true once the
        /// accumulated downward push reaches <paramref name="thresholdTicks"/>.
        /// </summary>
        public bool Accumulate(bool isExitReady, long deltaTicksY, long thresholdTicks)
        {
            if (!isExitReady || deltaTicksY > 0)
            {
                accumulatedTicks = 0;
                return false;
            }

            accumulatedTicks -= deltaTicksY;
            if (accumulatedTicks < thresholdTicks)
                return false;

            accumulatedTicks = 0;
            return true;
        }
    }
}
