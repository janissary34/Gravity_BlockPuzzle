using System;
using System.Collections.Generic;

namespace GravityPuzzle.Core.Simulation.Solver
{
    public enum SolveStatus
    {
        /// <summary>A move list that wins was found and played back.</summary>
        Solved,

        /// <summary>Every reachable board was visited and none is a win.</summary>
        UnsolvableExhausted,

        /// <summary>
        /// The walls alone keep a piece from ever reaching the shredder, see
        /// <see cref="SolveReport.TrappedSlots"/>. This one is certain.
        /// </summary>
        UnsolvableTrappedPiece,

        /// <summary>The budget ran out first: nothing is known about the level.</summary>
        BudgetExceeded,

        /// <summary>The level data cannot be played at all.</summary>
        InvalidLevel,
        Cancelled
    }

    public enum SolveMethod
    {
        None,

        /// <summary>Breadth-first: no shorter solution exists.</summary>
        ShortestFirst,

        /// <summary>Guided search: the solution may not be the shortest.</summary>
        Guided
    }

    /// <summary>When a bomb leaves the board in the reported solution.</summary>
    public readonly struct BombExit
    {
        public BombExit(int pieceSlot, float seconds, int moveNumber, int movesWhileTicking)
        {
            PieceSlot = pieceSlot;
            Seconds = seconds;
            MoveNumber = moveNumber;
            MovesWhileTicking = movesWhileTicking;
        }

        public int PieceSlot { get; }

        /// <summary>Authored countdown.</summary>
        public float Seconds { get; }

        /// <summary>1 for the first move; 0 when it leaves before any move.</summary>
        public int MoveNumber { get; }

        /// <summary>Moves the player makes during the countdown, which waits for ice, Boxes and Elevators.</summary>
        public int MovesWhileTicking { get; }
    }

    public sealed class SolveReport
    {
        internal SolveReport(SolveStatus status, string detail = null)
        {
            Status = status;
            Detail = detail ?? string.Empty;
        }

        public SolveStatus Status { get; }

        /// <summary>Why the level is invalid; empty otherwise.</summary>
        public string Detail { get; }

        /// <summary>The trapped piece and everything joined to it.</summary>
        public IReadOnlyList<int> TrappedSlots { get; internal set; } = Array.Empty<int>();
        public SolveMethod Method { get; internal set; }
        public IReadOnlyList<SolverMove> Moves { get; internal set; } = Array.Empty<SolverMove>();
        public IReadOnlyList<BombExit> BombExits { get; internal set; } = Array.Empty<BombExit>();

        /// <summary>Different resting boards seen by the search that gave the answer.</summary>
        public int VisitedCount { get; internal set; }

        /// <summary>Boards whose moves were tried.</summary>
        public int ExpandedCount { get; internal set; }
        public int MaxFrontierSize { get; internal set; }

        /// <summary>Different boards one move leads to, on average.</summary>
        public float AverageBranching { get; internal set; }

        /// <summary>Share of tried boards that are lost: not won, and no move changes them.</summary>
        public float DeadEndRatio { get; internal set; }

        /// <summary>
        /// True when ice or a Box takes part. The solver opens both inside the
        /// running cascade while the game does it a moment later, so neither a
        /// solution nor its absence is certain on such a level.
        /// </summary>
        public bool DependsOnIceOrBoxTiming { get; internal set; }
    }
}
