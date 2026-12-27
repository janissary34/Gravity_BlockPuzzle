using System;

namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>Turns the time a button is held into blocks: slow at first, then faster and faster.</summary>
    public sealed class HoldBuildPace
    {
        private readonly float startRate;
        private readonly float fullRate;
        private readonly float secondsToFullRate;
        private float heldSeconds;
        private float dueBlocks;

        /// <param name="startRate">Blocks per second when the hold begins.</param>
        /// <param name="fullRate">Blocks per second after <paramref name="secondsToFullRate"/>.</param>
        public HoldBuildPace(float startRate, float fullRate, float secondsToFullRate)
        {
            if (startRate <= 0f || fullRate < startRate)
                throw new ArgumentException($"A pace from {startRate} to {fullRate} blocks per second is not possible.");

            this.startRate = startRate;
            this.fullRate = fullRate;
            this.secondsToFullRate = Math.Max(0f, secondsToFullRate);
        }

        /// <summary>The first block is due at once, so even a short tap builds.</summary>
        public void Begin()
        {
            heldSeconds = 0f;
            dueBlocks = 1f;
        }

        /// <summary>Returns the blocks that became due in this time.</summary>
        public int Advance(float deltaSeconds)
        {
            heldSeconds += deltaSeconds;
            float progress = secondsToFullRate > 0f ? Math.Min(1f, heldSeconds / secondsToFullRate) : 1f;
            dueBlocks += (startRate + (fullRate - startRate) * progress) * deltaSeconds;
            int blocks = (int)dueBlocks;
            dueBlocks -= blocks;
            return blocks;
        }
    }
}
