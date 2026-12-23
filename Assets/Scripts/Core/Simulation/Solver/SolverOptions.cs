namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>
    /// Search budgets, counted in boards so that a result does not depend on
    /// the speed of the machine. A caller that wants a time limit cancels.
    /// </summary>
    public sealed class SolverOptions
    {
        /// <summary>Boards the shortest-first search may visit before the guided one takes over.</summary>
        public int MaxShortestFirstBoards { get; set; } = 20000;

        /// <summary>Boards the guided search may visit.</summary>
        public int MaxGuidedBoards { get; set; } = 60000;
    }
}
