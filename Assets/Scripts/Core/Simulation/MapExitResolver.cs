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
    /// A combined member leaves alone and breaks its joints, but only while every
    /// partner could come down behind it: a partner that is held up holds it too
    /// (ADR-012). A loose piece caught between the members does not hold them up
    /// when it comes down along with them (ADR-013).
    /// </summary>
    public sealed class MapExitResolver
    {
        private static readonly GridCoordinate Down = new GridCoordinate(0, -1);
        private readonly IBoardRuleQueries rules;
        private readonly List<int> groupMemberIds = new List<int>();
        // The leaving member's group, then the loose pieces that come down along with it.
        private readonly List<int> descendingIds = new List<int>();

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
            PieceJointGraph joints,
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

                if (!CanPartnersFollow(snapshot, joints, candidate, arePartnersHeld: false))
                    continue;

                selectedPiece = candidate;
                selectedLowestCellY = lowestCellY;
                selectedPieceId = candidate.Id;
            }

            return selectedPiece != null;
        }

        /// <summary>
        /// True when <paramref name="piece"/> would be admitted to the map exit
        /// if it were released where it is now. Unlike the resolve pass this
        /// accepts a held (Dragging) piece and partners; the other rules are the same.
        /// </summary>
        public bool IsExitEligibleWhileHeld(LevelBoardSnapshot snapshot, PieceJointGraph joints, PieceModel piece)
        {
            return snapshot != null &&
                   snapshot.Grid != null &&
                   piece != null &&
                   piece.IsOnBoard &&
                   rules.CanAdmitToMapExit(piece) &&
                   IsFootprintClearToExit(snapshot, piece) &&
                   CanPartnersFollow(snapshot, joints, piece, arePartnersHeld: true);
        }

        /// <summary>
        /// Lists the pieces that come down behind a leaving combined member: its
        /// partners first, then the loose pieces caught between them. Empty when
        /// the piece has no partner or a partner is held up.
        /// </summary>
        public void CollectFollowers(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel leavingPiece,
            List<int> results)
        {
            results.Clear();
            if (!CanPartnersFollow(snapshot, joints, leavingPiece, arePartnersHeld: false))
                return;

            for (int index = 0; index < descendingIds.Count; index++)
            {
                if (descendingIds[index] != leavingPiece.Id)
                    results.Add(descendingIds[index]);
            }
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

        /// <summary>
        /// True when no partner of the leaving member is held up by a wall, a lock,
        /// a closed area or a piece that cannot come down itself. A loose piece below
        /// a partner joins the descent, with its own partners, under the same rules.
        /// </summary>
        private bool CanPartnersFollow(
            LevelBoardSnapshot snapshot,
            PieceJointGraph joints,
            PieceModel leavingPiece,
            bool arePartnersHeld)
        {
            descendingIds.Clear();
            if (joints == null || joints.JointCount == 0)
                return true;

            joints.CollectGroupMembers(leavingPiece.Id, descendingIds);
            int partnerCount = descendingIds.Count;
            // The list grows while it is read.
            for (int index = 0; index < descendingIds.Count; index++)
            {
                if (descendingIds[index] == leavingPiece.Id ||
                    !snapshot.TryGetPiece(descendingIds[index], out PieceModel follower) ||
                    !follower.IsOnBoard)
                {
                    continue;
                }

                bool mayBeHeld = arePartnersHeld && index < partnerCount;
                if ((!mayBeHeld && follower.State != PieceState.Placed) ||
                    !rules.CanAdmitToMapExit(follower) ||
                    !IsFollowerDropClear(snapshot, joints, follower) ||
                    !CanReachExitRow(rules, follower))
                {
                    return false;
                }
            }

            return true;
        }

        // Descending pieces do not hold each other up here: they all come down.
        private bool IsFollowerDropClear(LevelBoardSnapshot snapshot, PieceJointGraph joints, PieceModel follower)
        {
            for (int index = 0; index < follower.LocalCells.Count; index++)
            {
                GridCoordinate cell = follower.GetWorldCell(index);
                if (!rules.IsInsideShredderLane(cell.X) || rules.IsShredderFineColumnFrozen(cell.X))
                    return false;

                for (int y = cell.Y - 1; y >= 0; y--)
                {
                    GridCoordinate probe = new GridCoordinate(cell.X, y);
                    bool isTaken = snapshot.Grid.TryGetOccupantId(probe, out int occupantId);
                    // The cells below a descending piece are checked for that piece itself.
                    if (isTaken && descendingIds.Contains(occupantId))
                        break;

                    if (IsOpenForDrop(snapshot, probe, occupantId))
                        continue;

                    if (!isTaken ||
                        snapshot.Grid.GetCellState(probe) != GridCellState.Occupied ||
                        !snapshot.TryGetPiece(occupantId, out _))
                    {
                        return false;
                    }

                    AddToDescent(joints, occupantId);
                    break;
                }
            }

            return true;
        }

        private void AddToDescent(PieceJointGraph joints, int pieceId)
        {
            descendingIds.Add(pieceId);
            joints.CollectGroupMembers(pieceId, groupMemberIds);
            for (int index = 0; index < groupMemberIds.Count; index++)
            {
                if (!descendingIds.Contains(groupMemberIds[index]))
                    descendingIds.Add(groupMemberIds[index]);
            }
        }

        /// <summary>
        /// False when a closed area holds the piece up on its way to the exit row.
        /// Such an area does not occupy the grid.
        /// </summary>
        public static bool CanReachExitRow(IBoardRuleQueries rules, PieceModel piece)
        {
            for (int rows = piece.GetLowestWorldCellY(); rows > 0; rows--)
            {
                if (!rules.CanMovePiece(piece, piece.Anchor.Offset(new GridCoordinate(0, -rows))))
                    return false;
            }

            return true;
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

                if (!IsOpenForDrop(snapshot, probe, occupantId))
                    return false;
            }

            return rules.IsInsideShredderLane(branchCell.X) &&
                   !rules.IsShredderFineColumnFrozen(branchCell.X);
        }

        private static bool IsOpenForDrop(LevelBoardSnapshot snapshot, GridCoordinate cell, int occupantId)
        {
            GridCellState state = snapshot.Grid.GetCellState(cell);
            return state == GridCellState.Empty ||
                   (state == GridCellState.Reserved && IsExitedPiece(snapshot, occupantId));
        }

        // A piece the Rocket carries is reserved too, but stays on board and does not
        // descend into the shredder, so it still blocks.
        private static bool IsExitedPiece(LevelBoardSnapshot snapshot, int pieceId)
        {
            return snapshot.TryGetPiece(pieceId, out PieceModel piece) && !piece.IsOnBoard;
        }
    }
}
