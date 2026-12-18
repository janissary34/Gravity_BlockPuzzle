using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Runs gravity and map-exit admission together until the board reaches a
    /// deterministic steady state. Each committed exit clears its grid footprint
    /// and updates destruction counters immediately, unlocking gravity, Ice,
    /// Frozen shredder sections, and Box progress for subsequent passes without
    /// waiting on visual animation timers or off-board physics.
    /// </summary>
    public sealed class BoardSimulationResolver
    {
        private readonly IBoardRuleQueries rules;
        private readonly GravityResolver gravityResolver;
        private readonly MapExitResolver mapExitResolver;
        private readonly List<GridGravityMove> scratchMoves = new List<GridGravityMove>();

        public BoardSimulationResolver(IBoardRuleQueries rules)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            gravityResolver = new GravityResolver(rules);
            mapExitResolver = new MapExitResolver(rules);
        }

        public GravityResolver GravityDiagnostics => gravityResolver;
        public int DiagOuterIterations { get; private set; }

        public bool ResolveToRest(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            int alignmentStride,
            List<GridGravityMove> committedMoves,
            List<MapExitEvent> committedExits,
            out bool hitIterationLimit)
        {
            hitIterationLimit = false;
            if (snapshot == null || snapshot.Grid == null)
                return false;

            gravityResolver.ResetDiagnostics();
            DiagOuterIterations = 0;
            int initialMoveCount = committedMoves != null ? committedMoves.Count : 0;
            int initialExitCount = committedExits != null ? committedExits.Count : 0;
            List<GridGravityMove> targetMoves = committedMoves ?? scratchMoves;
            int maxIterations = Math.Max(1, snapshot.Pieces.Count * (snapshot.Grid.Rows + 4));

            for (int iteration = 0; iteration < maxIterations; iteration++)
            {
                if (committedMoves == null)
                    scratchMoves.Clear();

                DiagOuterIterations++;
                bool movedGravity = gravityResolver.ResolveToRest(
                    snapshot,
                    joints,
                    alignmentStride,
                    targetMoves,
                    out bool gravityLimitHit);
                if (gravityLimitHit)
                {
                    hitIterationLimit = true;
                    break;
                }

                if (!mapExitResolver.TrySelectNextExit(snapshot, out PieceModel exitingPiece, out int lowestCellY))
                    break;

                if (!TryCommitMapExit(snapshot, joints, exitingPiece, lowestCellY, committedExits))
                {
                    if (!movedGravity)
                        break;
                    continue;
                }

                if (iteration == maxIterations - 1)
                    hitIterationLimit = true;
            }

            bool hasMoves = committedMoves != null && committedMoves.Count > initialMoveCount;
            bool hasExits = committedExits != null && committedExits.Count > initialExitCount;
            return hasMoves || hasExits;
        }

        private bool TryCommitMapExit(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel exitingPiece,
            int lowestCellY,
            List<MapExitEvent> committedExits)
        {
            if (exitingPiece == null)
                return false;

            GridCoordinate exitAnchor = exitingPiece.Anchor;
            PieceState previousState = exitingPiece.State;

            if (!exitingPiece.TrySetState(PieceState.HandoffToPhysics) ||
                !exitingPiece.TrySetState(PieceState.OpenFreefall))
            {
                return false;
            }

            rules.OnBeforePieceExitMap(exitingPiece);
            snapshot.Grid.ClearPiece(exitingPiece);
            joints?.RemoveJointsForMember(exitingPiece.Id);
            committedExits?.Add(new MapExitEvent(exitingPiece.Id, exitAnchor, lowestCellY));
            rules.OnPieceCommittedMapExit(exitingPiece, previousState);
            return true;
        }
    }
}
