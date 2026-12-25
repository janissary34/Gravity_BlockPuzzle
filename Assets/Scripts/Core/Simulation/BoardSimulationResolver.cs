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
    /// and notifies the rules at once, so whatever they unlock there takes part
    /// in the next pass. The game unlocks Frozen shredder sections and counts
    /// Box progress at the exit but thaws Ice at the cutter; the scene-free
    /// rules also thaw Ice and admit Box content at the exit.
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

            int initialMoveCount = committedMoves != null ? committedMoves.Count : 0;
            int initialExitCount = committedExits != null ? committedExits.Count : 0;
            List<GridGravityMove> targetMoves = committedMoves ?? scratchMoves;

            for (int iteration = 0; iteration < GetIterationLimit(snapshot); iteration++)
            {
                if (committedMoves == null)
                    scratchMoves.Clear();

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

                if (!mapExitResolver.TrySelectNextExit(snapshot, joints, out PieceModel exitingPiece, out int lowestCellY))
                    break;

                if (!TryCommitMapExit(snapshot, joints, exitingPiece, lowestCellY, committedExits))
                {
                    if (!movedGravity)
                        break;
                    continue;
                }

                if (iteration == GetIterationLimit(snapshot) - 1)
                    hitIterationLimit = true;
            }

            bool hasMoves = committedMoves != null && committedMoves.Count > initialMoveCount;
            bool hasExits = committedExits != null && committedExits.Count > initialExitCount;
            return hasMoves || hasExits;
        }

        // Read again on every pass: an exit can put Box content on the board.
        private static int GetIterationLimit(LevelBoardSnapshot snapshot)
        {
            return Math.Max(1, snapshot.Pieces.Count * (snapshot.Grid.Rows + 4));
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
