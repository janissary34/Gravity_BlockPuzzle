using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Evaluates deterministic map-exit eligibility from the committed grid.
    /// A placed piece is admitted when at least one cell rests on row 0 inside
    /// an unfrozen shredder lane and every hanging branch above row 0 has an
    /// unobstructed column down to an unfrozen shredder lane. Cells reserved for
    /// an exited body (ADR-011) do not obstruct it: that body leaves first.
    /// Combined members evaluate individually; leaving breaks their joints.
    /// </summary>
    public sealed class MapExitResolver
    {
        private static readonly GridCoordinate Down = new GridCoordinate(0, -1);
        private readonly IBoardRuleQueries rules;

        public MapExitResolver(IBoardRuleQueries rules)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        }

        /// <summary>
        /// Selects the next piece eligible to exit the map, choosing the
        /// lowest world cell Y first and breaking ties by lowest PieceId.
        /// </summary>
        public bool TrySelectNextExit(
            LevelBoardSnapshot snapshot,
            out PieceModel selectedPiece,
            out int selectedLowestCellY)
        {
            selectedPiece = null;
            selectedLowestCellY = int.MaxValue;
            if (snapshot == null || snapshot.Grid == null)
                return false;

            int selectedPieceId = int.MaxValue;
            IReadOnlyList<PieceModel> pieces = snapshot.Pieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                PieceModel candidate = pieces[index];
                if (!CanPieceExit(snapshot, candidate))
                    continue;

                int lowestCellY = candidate.GetLowestWorldCellY();
                if (lowestCellY > selectedLowestCellY ||
                    (lowestCellY == selectedLowestCellY && candidate.Id >= selectedPieceId))
                {
                    continue;
                }

                selectedPiece = candidate;
                selectedLowestCellY = lowestCellY;
                selectedPieceId = candidate.Id;
            }

            return selectedPiece != null;
        }

        /// <summary>
        /// True when <paramref name="piece"/> would be admitted to the map exit
        /// if it were released where it is now. Unlike the resolve pass this
        /// accepts a held (Dragging) piece; the footprint rules are the same.
        /// </summary>
        public bool IsExitEligibleWhileHeld(LevelBoardSnapshot snapshot, PieceModel piece)
        {
            return snapshot != null &&
                   snapshot.Grid != null &&
                   piece != null &&
                   piece.IsOnBoard &&
                   rules.CanAdmitToMapExit(piece) &&
                   IsFootprintClearToExit(snapshot, piece);
        }

        private bool CanPieceExit(LevelBoardSnapshot snapshot, PieceModel piece)
        {
            if (piece == null ||
                !piece.IsOnBoard ||
                piece.State != PieceState.Placed ||
                !rules.CanAdmitToMapExit(piece))
            {
                return false;
            }

            return IsFootprintClearToExit(snapshot, piece);
        }

        private bool IsFootprintClearToExit(LevelBoardSnapshot snapshot, PieceModel piece)
        {
            GravityBoardGrid grid = snapshot.Grid;
            bool hasShredderEntryCell = false;
            IReadOnlyList<GridCoordinate> localCells = piece.LocalCells;
            for (int index = 0; index < localCells.Count; index++)
            {
                GridCoordinate cell = piece.GetWorldCell(index);
                GridCoordinate below = cell.Offset(Down);
                if (grid.TryGetOccupantId(below, out int occupantId) && occupantId == piece.Id)
                    continue;

                if (cell.Y == 0 && rules.IsInsideShredderLane(cell.X))
                {
                    if (rules.IsShredderFineColumnFrozen(cell.X))
                        return false;

                    hasShredderEntryCell = true;
                    continue;
                }

                if (!IsHangingBranchDropClear(snapshot, piece.Id, cell))
                    return false;
            }

            return hasShredderEntryCell;
        }

        private bool IsHangingBranchDropClear(
            LevelBoardSnapshot snapshot,
            int pieceId,
            GridCoordinate branchCell)
        {
            GravityBoardGrid grid = snapshot.Grid;
            for (int y = branchCell.Y - 1; y >= 0; y--)
            {
                GridCoordinate probe = new GridCoordinate(branchCell.X, y);
                if (grid.TryGetOccupantId(probe, out int occupantId) && occupantId == pieceId)
                    return true;

                GridCellState state = grid.GetCellState(probe);
                if (state != GridCellState.Empty &&
                    (state != GridCellState.Reserved || !IsExitedPiece(snapshot, occupantId)))
                {
                    return false;
                }
            }

            return rules.IsInsideShredderLane(branchCell.X) &&
                   !rules.IsShredderFineColumnFrozen(branchCell.X);
        }

        // A piece the Rocket carries is reserved too, but stays on board and does not
        // descend into the shredder, so it still blocks.
        private static bool IsExitedPiece(LevelBoardSnapshot snapshot, int pieceId)
        {
            return snapshot.TryGetPiece(pieceId, out PieceModel piece) && !piece.IsOnBoard;
        }
    }
}
