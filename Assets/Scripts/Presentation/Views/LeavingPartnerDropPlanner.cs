using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Presentation-only. Answers how far below its committed cells a former combined
    /// partner may already be shown while it rides down on the member that is leaving
    /// the map: the rows it will fall through once the leaving member's cells
    /// (ADR-011 reservation) are free. It only reads the board and never moves a piece.
    /// </summary>
    public sealed class LeavingPartnerDropPlanner
    {
        private readonly List<PieceModel> remaining = new List<PieceModel>(8);
        private readonly List<int> vacatingIds = new List<int>(8);

        /// <param name="group">The rider, its current joint group and the pieces that come down with them.</param>
        /// <param name="leaverIds">Former partners of the rider that already left the map.</param>
        /// <param name="extraRows">Fine rows the rider can still drop below its committed anchor.</param>
        /// <param name="leavesMap">True when the rider will follow the leaving member off the map.</param>
        public void Plan(
            GravityBoardGrid grid,
            IBoardRuleQueries rules,
            PieceModel rider,
            IReadOnlyList<PieceModel> group,
            IReadOnlyList<int> leaverIds,
            out int extraRows,
            out bool leavesMap)
        {
            extraRows = 0;
            leavesMap = false;
            remaining.Clear();
            vacatingIds.Clear();
            for (int index = 0; index < group.Count; index++)
            {
                PieceModel member = group[index];
                if (member == null || !member.IsOnBoard || member.State != PieceState.Placed ||
                    !rules.CanParticipateInGravity(member))
                {
                    return;
                }

                remaining.Add(member);
            }

            for (int index = 0; index < leaverIds.Count; index++)
                vacatingIds.Add(leaverIds[index]);
            // Members leave one by one (ADR-009); each one that does frees its cells for the rest.
            while (remaining.Count > 0)
            {
                int drop = GetGroupDrop(grid, rules);
                int leaverIndex = FindNextLeaver(grid, rules, drop);
                if (leaverIndex < 0)
                {
                    extraRows = drop;
                    return;
                }

                if (remaining[leaverIndex].Id == rider.Id)
                {
                    leavesMap = true;
                    return;
                }

                vacatingIds.Add(remaining[leaverIndex].Id);
                remaining.RemoveAt(leaverIndex);
            }
        }

        private int GetGroupDrop(GravityBoardGrid grid, IBoardRuleQueries rules)
        {
            int drop = 0;
            while (drop < grid.Rows && CanGroupReach(grid, rules, drop + 1))
                drop++;
            return drop;
        }

        private bool CanGroupReach(GravityBoardGrid grid, IBoardRuleQueries rules, int rows)
        {
            GridCoordinate offset = new GridCoordinate(0, -rows);
            for (int index = 0; index < remaining.Count; index++)
            {
                PieceModel member = remaining[index];
                for (int cell = 0; cell < member.LocalCells.Count; cell++)
                {
                    if (!IsFree(grid, member.GetWorldCell(cell).Offset(offset), allowRemaining: true))
                        return false;
                }

                if (!rules.CanMovePiece(member, member.Anchor.Offset(offset)))
                    return false;
            }

            return true;
        }

        private int FindNextLeaver(GravityBoardGrid grid, IBoardRuleQueries rules, int drop)
        {
            for (int index = 0; index < remaining.Count; index++)
            {
                PieceModel member = remaining[index];
                if (member.GetLowestWorldCellY() <= drop &&
                    rules.CanAdmitToMapExit(member) &&
                    HasClearWayOut(grid, rules, member, throughRemaining: false) &&
                    CanOthersFollow(grid, rules, index))
                {
                    return index;
                }
            }

            return -1;
        }

        // A member that is held up keeps the whole group on the board (ADR-012).
        private bool CanOthersFollow(GravityBoardGrid grid, IBoardRuleQueries rules, int leaverIndex)
        {
            for (int index = 0; index < remaining.Count; index++)
            {
                if (index != leaverIndex &&
                    (!rules.CanAdmitToMapExit(remaining[index]) ||
                     !HasClearWayOut(grid, rules, remaining[index], throughRemaining: true) ||
                     !MapExitResolver.CanReachExitRow(rules, remaining[index])))
                {
                    return false;
                }
            }

            return true;
        }

        // Same footprint rule as MapExitResolver, with the vacating cells read as empty.
        // A partner that is still there is not an exit surface for the leaving member itself.
        private bool HasClearWayOut(
            GravityBoardGrid grid,
            IBoardRuleQueries rules,
            PieceModel member,
            bool throughRemaining)
        {
            for (int cell = 0; cell < member.LocalCells.Count; cell++)
            {
                GridCoordinate probe = member.GetWorldCell(cell);
                if (!rules.IsInsideShredderLane(probe.X) || rules.IsShredderFineColumnFrozen(probe.X))
                    return false;

                for (int y = probe.Y - 1; y >= 0; y--)
                {
                    GridCoordinate below = new GridCoordinate(probe.X, y);
                    if (grid.TryGetOccupantId(below, out int occupantId) && occupantId == member.Id)
                        break;

                    if (!IsFree(grid, below, throughRemaining))
                        return false;
                }
            }

            return true;
        }

        private bool IsFree(GravityBoardGrid grid, GridCoordinate cell, bool allowRemaining)
        {
            if (!grid.IsInside(cell))
                return false;

            GridCellState state = grid.GetCellState(cell);
            if (state == GridCellState.Empty)
                return true;

            if ((state != GridCellState.Occupied && state != GridCellState.Reserved) ||
                !grid.TryGetOccupantId(cell, out int occupantId))
            {
                return false;
            }

            if (vacatingIds.Contains(occupantId))
                return true;

            if (!allowRemaining)
                return false;

            for (int index = 0; index < remaining.Count; index++)
            {
                if (remaining[index].Id == occupantId)
                    return true;
            }

            return false;
        }
    }
}
