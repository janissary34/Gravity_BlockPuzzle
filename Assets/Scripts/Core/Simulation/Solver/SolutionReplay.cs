using System;
using System.Collections.Generic;
using GravityPuzzle.Gameplay.Gravity;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>
    /// Plays a recorded move list from the opening board, step by step through
    /// the drag, release, gravity and exit rules. It needs nothing from the
    /// search that found the moves.
    /// </summary>
    public static class SolutionReplay
    {
        /// <summary>
        /// True when every move can be played and the last one wins the level,
        /// no matter whether ice and Box counters drop during a cascade or only
        /// after it. The game does it somewhere in between.
        /// </summary>
        public static bool Wins(HeadlessLevelData level, IReadOnlyList<SolverMove> moves)
        {
            return Wins(level, moves, false) && Wins(level, moves, true);
        }

        private static bool Wins(HeadlessLevelData level, IReadOnlyList<SolverMove> moves, bool countsExitsAfterCascade)
        {
            if (level == null)
                throw new ArgumentNullException(nameof(level));
            if (moves == null)
                throw new ArgumentNullException(nameof(moves));

            SolverBoard board = new SolverBoard(level);
            board.Simulator.Rules.CountsExitsAfterCascade = countsExitsAfterCascade;
            if (board.Simulator.State.Snapshot.Issues.Count > 0)
                return false;

            board.Simulator.Settle(new List<GridGravityMove>(), new List<MapExitEvent>(), out bool hitLimit);
            if (hitLimit)
                return false;

            SolverMovePlayer player = new SolverMovePlayer(board);
            for (int index = 0; index < moves.Count; index++)
            {
                if (!player.TryPlay(moves[index]))
                    return false;
            }

            return board.Simulator.EvaluateOutcome().IsLogicallyWon;
        }
    }
}
