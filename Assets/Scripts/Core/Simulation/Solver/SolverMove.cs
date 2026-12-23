using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>
    /// One player move: pick a piece up, take it along <see cref="Path"/> one
    /// fine cell at a time and let go at <see cref="Target"/>.
    /// </summary>
    public readonly struct SolverMove
    {
        public SolverMove(int pieceSlot, GridCoordinate start, GridCoordinate target, IReadOnlyList<GridCoordinate> path)
        {
            PieceSlot = pieceSlot;
            Start = start;
            Target = target;
            Path = path ?? Array.Empty<GridCoordinate>();
        }

        /// <summary>Index in <see cref="HeadlessLevelData.Pieces"/>; for combined blocks one of the members.</summary>
        public int PieceSlot { get; }
        public GridCoordinate Start { get; }

        /// <summary>Anchor at the release, before the board settles.</summary>
        public GridCoordinate Target { get; }

        /// <summary>Orthogonal one-cell steps from start to target.</summary>
        public IReadOnlyList<GridCoordinate> Path { get; }
    }

    /// <summary>A move and the resting board it leads to.</summary>
    public readonly struct SolverSuccessor
    {
        public SolverSuccessor(int pieceSlot, GridCoordinate target, SolverState state)
        {
            PieceSlot = pieceSlot;
            Target = target;
            State = state;
        }

        public int PieceSlot { get; }
        public GridCoordinate Target { get; }
        public SolverState State { get; }
    }
}
