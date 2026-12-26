using System;
using System.Collections.Generic;
using GravityPuzzle.Gameplay.Gravity;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>What <see cref="ExitFirstBot"/> found out about one level.</summary>
    public readonly struct ExitFirstReport
    {
        public ExitFirstReport(bool rests, int openingPieces, int openingExits, int fewestLeft, bool canWin, bool isComplete)
        {
            OpeningBoardRests = rests;
            OpeningPieceCount = openingPieces;
            OpeningExitCount = openingExits;
            FewestPiecesLeft = fewestLeft;
            CanWin = canWin;
            IsComplete = isComplete;
        }

        /// <summary>False when a piece leaves, or the board never settles, before the first move.</summary>
        public bool OpeningBoardRests { get; }

        /// <summary>Pieces that lie on the board before the first move; hidden content does not count.</summary>
        public int OpeningPieceCount { get; }

        /// <summary>How many of them some single move sends into the shredder, dragged or falling.</summary>
        public int OpeningExitCount { get; }
        public float OpeningExitShare => OpeningPieceCount > 0 ? (float)OpeningExitCount / OpeningPieceCount : 0f;

        /// <summary>The best the bot can do, hidden pieces included.</summary>
        public int FewestPiecesLeft { get; }
        public bool CanWin { get; }

        /// <summary>False when the board budget ran out, so a win may have been missed.</summary>
        public bool IsComplete { get; }

        /// <summary>True only when every order of play was tried and none wins.</summary>
        public bool IsStuck => IsComplete && !CanWin;
    }

    /// <summary>
    /// Plays a level like someone who never plans: whenever a move sends a
    /// piece into the shredder it makes one, and it gives up when none does.
    /// All orders of such moves are tried, so the answer does not hang on
    /// which piece it happens to take first.
    /// </summary>
    public static class ExitFirstBot
    {
        public static ExitFirstReport Play(HeadlessLevelData level, int maxBoards)
        {
            if (level == null)
                throw new ArgumentNullException(nameof(level));

            SolverBoard board = new SolverBoard(level);
            List<MapExitEvent> exits = new List<MapExitEvent>();
            board.Simulator.Settle(new List<GridGravityMove>(), exits, out bool hitLimit);
            if (hitLimit || exits.Count > 0 || board.Simulator.State.Snapshot.Issues.Count > 0)
                return default;

            SolverMoveGenerator generator = new SolverMoveGenerator(board);
            SolverState opening = board.Capture();
            HashSet<int> openingExits = new HashSet<int>();
            int openingPieces = CountOnBoard(opening, level.Pieces.Count);
            int fewestLeft = board.CountRemainingPieces(opening);
            HashSet<SolverState> seen = new HashSet<SolverState> { opening };
            Stack<SolverState> waiting = new Stack<SolverState>();
            List<SolverSuccessor> successors = new List<SolverSuccessor>();
            waiting.Push(opening);
            while (waiting.Count > 0)
            {
                SolverState current = waiting.Pop();
                int remaining = board.CountRemainingPieces(current);
                fewestLeft = Math.Min(fewestLeft, remaining);
                if (board.IsWon(current))
                    return new ExitFirstReport(true, openingPieces, openingExits.Count, 0, true, true);
                if (seen.Count > maxBoards)
                    return new ExitFirstReport(true, openingPieces, openingExits.Count, fewestLeft, false, false);

                successors.Clear();
                generator.Generate(current, successors);
                for (int index = 0; index < successors.Count; index++)
                {
                    SolverState next = successors[index].State;
                    if (board.CountRemainingPieces(next) == remaining)
                        continue;

                    if (ReferenceEquals(current, opening))
                        AddOpeningExits(opening, next, level.Pieces.Count, openingExits);
                    if (seen.Add(next))
                        waiting.Push(next);
                }
            }

            return new ExitFirstReport(
                true, openingPieces, openingExits.Count, fewestLeft, false, generator.UnusableSettleCount == 0);
        }

        private static int CountOnBoard(SolverState state, int slotCount)
        {
            int count = 0;
            for (int slot = 0; slot < slotCount; slot++)
            {
                if (SolverBoard.GetStatus(state.Words[slot]) == SolverBoard.OnBoard)
                    count++;
            }

            return count;
        }

        private static void AddOpeningExits(SolverState opening, SolverState next, int slotCount, HashSet<int> exits)
        {
            for (int slot = 0; slot < slotCount; slot++)
            {
                if (SolverBoard.GetStatus(opening.Words[slot]) == SolverBoard.OnBoard &&
                    SolverBoard.GetStatus(next.Words[slot]) == SolverBoard.Exited)
                {
                    exits.Add(slot);
                }
            }
        }
    }
}
