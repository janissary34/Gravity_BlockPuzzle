using System;
using System.Collections.Generic;
using System.Threading;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Gravity;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>
    /// Decides whether a level can be won without boosters and finds a short
    /// solution. A breadth-first search gives the shortest one; when it runs
    /// out of budget a guided search looks for any. Every solution is played
    /// back through the drag and release resolvers before it is reported.
    ///
    /// The player is assumed to wait until the board rests between drag steps,
    /// so "unsolvable" means unsolvable for such a player.
    /// </summary>
    public sealed class LevelSolver
    {
        private const int CancellationCheckInterval = 16;
        private const int Root = -1;

        private readonly SolverOptions options;
        private readonly SolverBoard board;
        private readonly SolverMoveGenerator generator;
        private readonly SolverGuide guide;
        private readonly List<SolverSuccessor> successors = new List<SolverSuccessor>();
        private readonly List<Entry> entries = new List<Entry>();
        private readonly Dictionary<SolverState, int> entryByState = new Dictionary<SolverState, int>();
        private readonly CancellationToken cancellation;
        private int expandedCount;
        private int deadEndCount;
        private int maxFrontier;
        private long distinctSuccessorCount;

        private LevelSolver(HeadlessLevelData level, SolverOptions options, CancellationToken cancellation)
        {
            this.options = options;
            this.cancellation = cancellation;
            board = new SolverBoard(level);
            generator = new SolverMoveGenerator(board);
            guide = new SolverGuide(board);
        }

        public static SolveReport Solve(
            HeadlessLevelData level,
            SolverOptions options = null,
            CancellationToken cancellation = default)
        {
            if (level == null)
                return new SolveReport(SolveStatus.InvalidLevel, "The level asset is missing.");
            if (level.Pieces.Count == 0)
                return new SolveReport(SolveStatus.InvalidLevel, "The level has no pieces.");
            if (!SolverBoard.CanRepresent(level))
                return new SolveReport(SolveStatus.InvalidLevel, "The board is too large for the solver.");

            return new LevelSolver(level, options ?? new SolverOptions(), cancellation).Run();
        }

        private SolveReport Run()
        {
            IReadOnlyList<LevelBoardSnapshotIssue> issues = board.Simulator.State.Snapshot.Issues;
            if (issues.Count > 0)
                return new SolveReport(SolveStatus.InvalidLevel, $"{issues.Count} piece(s) do not fit the opening board.");

            List<int> trapped = new SolverEscapeCheck(board.Level).FindTrappedPieces();
            if (trapped != null)
                return new SolveReport(SolveStatus.UnsolvableTrappedPiece) { TrappedSlots = trapped };

            List<MapExitEvent> openingExits = new List<MapExitEvent>();
            board.Simulator.Settle(new List<GridGravityMove>(), openingExits, out bool hitLimit);
            if (hitLimit)
                return new SolveReport(SolveStatus.InvalidLevel, "The opening board never comes to rest.");

            List<int> openingSlots = new List<int>();
            for (int index = 0; index < openingExits.Count; index++)
                openingSlots.Add(board.Simulator.State.GetSlot(openingExits[index].PieceId));

            SolverState opening = board.Capture();
            SolveMethod method = SolveMethod.ShortestFirst;
            SolveStatus status = Search(opening, options.MaxShortestFirstBoards, isGuided: false, out int winner);
            if (status == SolveStatus.BudgetExceeded && options.MaxGuidedBoards > 0)
            {
                method = SolveMethod.Guided;
                status = Search(opening, options.MaxGuidedBoards, isGuided: true, out winner);
            }

            SolveReport report = new SolveReport(status)
            {
                Method = method,
                VisitedCount = entries.Count,
                ExpandedCount = expandedCount,
                MaxFrontierSize = maxFrontier,
                AverageBranching = expandedCount > 0 ? (float)distinctSuccessorCount / expandedCount : 0f,
                DeadEndRatio = expandedCount > 0 ? (float)deadEndCount / expandedCount : 0f,
                DependsOnIceOrBoxTiming = HasIceOrBox(board.Level)
            };
            if (status == SolveStatus.Solved)
                AddSolution(report, opening, winner, openingSlots);
            return report;
        }

        private SolveStatus Search(SolverState opening, int maxBoards, bool isGuided, out int winner)
        {
            entries.Clear();
            entryByState.Clear();
            expandedCount = 0;
            deadEndCount = 0;
            maxFrontier = 1;
            distinctSuccessorCount = 0;
            winner = 0;
            SolverFrontier frontier = new SolverFrontier();
            entries.Add(new Entry(opening, Root, 0, default, 0));
            entryByState.Add(opening, 0);
            if (board.IsWon(opening))
                return SolveStatus.Solved;

            frontier.Push(0, 0);
            while (frontier.Count > 0)
            {
                if (expandedCount % CancellationCheckInterval == 0 && cancellation.IsCancellationRequested)
                    return SolveStatus.Cancelled;

                int current = frontier.Pop();
                if (TryExpand(current, frontier, isGuided, out winner))
                    return SolveStatus.Solved;
                if (entries.Count >= maxBoards)
                    return SolveStatus.BudgetExceeded;

                maxFrontier = Math.Max(maxFrontier, frontier.Count);
            }

            // A move that hit the loop guard was dropped, so the search was not complete.
            return generator.UnusableSettleCount > 0 ? SolveStatus.BudgetExceeded : SolveStatus.UnsolvableExhausted;
        }

        private bool TryExpand(int current, SolverFrontier frontier, bool isGuided, out int winner)
        {
            winner = 0;
            successors.Clear();
            generator.Generate(entries[current].State, successors);
            expandedCount++;
            if (successors.Count == 0)
                deadEndCount++;

            int depth = entries[current].Depth + 1;
            for (int index = 0; index < successors.Count; index++)
            {
                SolverSuccessor successor = successors[index];
                if (entryByState.TryGetValue(successor.State, out int known))
                {
                    if (entries[known].LastParent != current)
                    {
                        distinctSuccessorCount++;
                        entries[known] = entries[known].WithLastParent(current);
                    }

                    continue;
                }

                distinctSuccessorCount++;
                int added = entries.Count;
                entries.Add(new Entry(successor.State, current, successor.PieceSlot, successor.Target, depth));
                entryByState.Add(successor.State, added);
                if (board.IsWon(successor.State))
                {
                    winner = added;
                    return true;
                }

                frontier.Push(added, isGuided ? depth * SolverGuide.MoveCost + guide.Estimate(successor.State) : depth);
            }

            return false;
        }

        private void AddSolution(SolveReport report, SolverState opening, int winner, List<int> openingSlots)
        {
            List<Entry> steps = new List<Entry>();
            for (int index = winner; entries[index].Parent != Root; index = entries[index].Parent)
                steps.Add(entries[index]);
            steps.Reverse();
            if (report.Method == SolveMethod.Guided)
                Shorten(opening, steps);

            List<SolverMove> moves = new List<SolverMove>(steps.Count);
            SolverState state = opening;
            for (int index = 0; index < steps.Count; index++)
            {
                SolverSuccessor successor = new SolverSuccessor(steps[index].PieceSlot, steps[index].Target, steps[index].State);
                if (!generator.TryFindMove(state, successor, out SolverMove move))
                    throw new InvalidOperationException($"{board.Level.Name}: no drag leads to step {index + 1} of the solution.");

                moves.Add(move);
                state = successor.State;
            }

            report.Moves = moves;
            report.BombExits = PlayBack(moves, openingSlots);
        }

        /// <summary>Skips detours of the guided search: from each board, jump to the latest board one move away.</summary>
        private void Shorten(SolverState opening, List<Entry> steps)
        {
            SolverState state = opening;
            for (int index = 0; index < steps.Count; index++)
            {
                successors.Clear();
                generator.Generate(state, successors);
                bool found = false;
                for (int later = steps.Count - 1; later > index && !found; later--)
                {
                    for (int candidate = 0; candidate < successors.Count && !found; candidate++)
                    {
                        if (!successors[candidate].State.Equals(steps[later].State))
                            continue;

                        steps[later] = new Entry(steps[later].State, 0, successors[candidate].PieceSlot, successors[candidate].Target, 0);
                        steps.RemoveRange(index, later - index);
                        found = true;
                    }
                }

                state = steps[index].State;
            }
        }

        /// <summary>Plays the solution on a fresh board through the game's own resolvers.</summary>
        private List<BombExit> PlayBack(List<SolverMove> moves, List<int> openingSlots)
        {
            SolverBoard replay = new SolverBoard(board.Level);
            replay.Simulator.Settle(new List<GridGravityMove>(), new List<MapExitEvent>(), out _);
            SolverMovePlayer player = new SolverMovePlayer(replay);
            List<BombExit> bombs = new List<BombExit>();
            AddBombs(bombs, openingSlots, 0);
            for (int index = 0; index < moves.Count; index++)
            {
                if (!player.TryPlay(moves[index]))
                    throw new InvalidOperationException($"{board.Level.Name}: move {index + 1} of the solution cannot be played.");
                AddBombs(bombs, player.ExitedSlots, index + 1);
            }

            if (!replay.Simulator.EvaluateOutcome().IsLogicallyWon)
                throw new InvalidOperationException($"{board.Level.Name}: the solution does not win the level.");
            return bombs;
        }

        private void AddBombs(List<BombExit> bombs, List<int> exitedSlots, int moveNumber)
        {
            for (int index = 0; index < exitedSlots.Count; index++)
            {
                float seconds = board.Level.Pieces[exitedSlots[index]].BombSeconds;
                if (seconds > 0f)
                    bombs.Add(new BombExit(exitedSlots[index], seconds, moveNumber));
            }
        }

        private static bool HasIceOrBox(HeadlessLevelData level)
        {
            if (level.Boxes.Count > 0)
                return true;

            for (int slot = 0; slot < level.Pieces.Count; slot++)
            {
                if (level.Pieces[slot].IceCount > 0)
                    return true;
            }

            return false;
        }

        /// <summary>A visited board and the move that first reached it.</summary>
        private readonly struct Entry
        {
            public Entry(SolverState state, int parent, int pieceSlot, GridCoordinate target, int depth)
                : this(state, parent, pieceSlot, target, depth, parent)
            {
            }

            private Entry(SolverState state, int parent, int pieceSlot, GridCoordinate target, int depth, int lastParent)
            {
                State = state;
                Parent = parent;
                PieceSlot = pieceSlot;
                Target = target;
                Depth = depth;
                LastParent = lastParent;
            }

            public SolverState State { get; }
            public int Parent { get; }
            public int PieceSlot { get; }
            public GridCoordinate Target { get; }
            public int Depth { get; }

            /// <summary>Last board that led here, so one board counts once per parent.</summary>
            public int LastParent { get; }

            public Entry WithLastParent(int parent)
            {
                return new Entry(State, Parent, PieceSlot, Target, Depth, parent);
            }
        }
    }
}
