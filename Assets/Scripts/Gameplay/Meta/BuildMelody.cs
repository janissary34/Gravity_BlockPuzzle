using System;

namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>Which note the next block of a hold plays.</summary>
    public static class BuildMelody
    {
        /// <summary>Walks up all notes once and then keeps walking down and up over the last ones.</summary>
        /// <param name="step">Notes played before this one.</param>
        public static int ResolveNote(int step, int noteCount, int loopNotes)
        {
            if (step < noteCount)
                return step;

            int turn = Math.Min(loopNotes, noteCount) - 1;
            if (turn <= 0)
                return noteCount - 1;

            int position = (step - noteCount + 1) % (turn * 2);
            return noteCount - 1 - (position <= turn ? position : turn * 2 - position);
        }
    }
}
