using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class ShredderQueueReservationTests
    {
        // Fine-cell board, 12 wide x 16 tall. Exiting piece: 4 wide x 4 tall block at (4..7, 0..3).
        private static GravityBoardGrid NewGrid() => new GravityBoardGrid(12, 16);

        private static PieceModel Block(int id, int anchorX, int anchorY, int width = 4, int height = 4)
        {
            List<GridCoordinate> cells = new List<GridCoordinate>();
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                cells.Add(new GridCoordinate(x, y));
            return new PieceModel(id, new GridCoordinate(anchorX, anchorY), new GridCoordinate(0, 0), cells);
        }

        private static PieceModel ExitedBlock(GravityBoardGrid grid, int id = 1)
        {
            PieceModel piece = Block(id, 4, 0);
            Assert.That(grid.TryPlace(piece), Is.True);
            grid.ClearPiece(piece);
            return piece;
        }

        [Test]
        public void ReserveExitedFootprint_HoldsEveryCell_AndKeepsPieceOffBoard()
        {
            GravityBoardGrid grid = NewGrid();
            PieceModel exited = ExitedBlock(grid);

            Assert.That(grid.TryReserveExitedFootprint(exited), Is.True);

            Assert.That(exited.IsOnBoard, Is.False);
            Assert.That(grid.HasReservedCells(exited), Is.True);
            for (int y = 0; y < 4; y++)
            for (int x = 4; x < 8; x++)
            {
                Assert.That(grid.GetCellState(new GridCoordinate(x, y)), Is.EqualTo(GridCellState.Reserved));
                Assert.That(grid.GetOccupantId(new GridCoordinate(x, y)), Is.EqualTo(exited.Id));
            }
        }

        [Test]
        public void ReservedFootprint_BlocksPlacementOfAnotherPiece()
        {
            GravityBoardGrid grid = NewGrid();
            PieceModel exited = ExitedBlock(grid);
            grid.TryReserveExitedFootprint(exited);
            PieceModel other = Block(2, 5, 2, width: 2, height: 2);

            GridPlacementResult result = grid.CheckPlacement(other, other.Anchor);

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Reason, Is.EqualTo(GridPlacementFailureReason.ReservedCell));
        }

        [Test]
        public void ReleaseReservedCell_FreesOnlyThatCell_AndOnlyForItsOwner()
        {
            GravityBoardGrid grid = NewGrid();
            PieceModel exited = ExitedBlock(grid);
            grid.TryReserveExitedFootprint(exited);
            GridCoordinate top = new GridCoordinate(5, 3);

            Assert.That(grid.TryReleaseReservedCell(top, exited.Id + 1), Is.False);
            Assert.That(grid.GetCellState(top), Is.EqualTo(GridCellState.Reserved));

            Assert.That(grid.TryReleaseReservedCell(top, exited.Id), Is.True);
            Assert.That(grid.GetCellState(top), Is.EqualTo(GridCellState.Empty));
            Assert.That(grid.GetCellState(new GridCoordinate(5, 2)), Is.EqualTo(GridCellState.Reserved));
            Assert.That(grid.HasReservedCells(exited), Is.True);
        }

        [Test]
        public void ReleasingEveryCell_ClearsTheReservation()
        {
            GravityBoardGrid grid = NewGrid();
            PieceModel exited = ExitedBlock(grid);
            grid.TryReserveExitedFootprint(exited);

            for (int index = 0; index < exited.LocalCells.Count; index++)
                grid.TryReleaseReservedCell(exited.GetWorldCell(index), exited.Id);

            Assert.That(grid.HasReservedCells(exited), Is.False);
            Assert.That(grid.CanPlace(Block(2, 4, 0), new GridCoordinate(4, 0)), Is.True);
        }

        [Test]
        public void ClearPiece_ReleasesTheWholeReservation()
        {
            GravityBoardGrid grid = NewGrid();
            PieceModel exited = ExitedBlock(grid);
            grid.TryReserveExitedFootprint(exited);

            grid.ClearPiece(exited);

            Assert.That(grid.HasReservedCells(exited), Is.False);
            Assert.That(grid.GetCellState(new GridCoordinate(5, 1)), Is.EqualTo(GridCellState.Empty));
        }

        [Test]
        public void Reserve_FailsWithoutPartialMutation_WhenAnotherPieceNowOccupiesACell()
        {
            GravityBoardGrid grid = NewGrid();
            PieceModel exited = ExitedBlock(grid);
            PieceModel intruder = Block(2, 7, 3, width: 2, height: 2);
            Assert.That(grid.TryPlace(intruder), Is.True);

            Assert.That(grid.TryReserveExitedFootprint(exited), Is.False);

            Assert.That(grid.HasReservedCells(exited), Is.False);
            Assert.That(grid.GetCellState(new GridCoordinate(4, 0)), Is.EqualTo(GridCellState.Empty));
            Assert.That(grid.GetOccupantId(new GridCoordinate(7, 3)), Is.EqualTo(intruder.Id));
        }

        [Test]
        public void Reserve_IsRejectedForAPieceStillOnTheBoard()
        {
            GravityBoardGrid grid = NewGrid();
            PieceModel placed = Block(1, 4, 0);
            Assert.That(grid.TryPlace(placed), Is.True);

            Assert.That(grid.TryReserveExitedFootprint(placed), Is.False);
            Assert.That(grid.GetCellState(new GridCoordinate(4, 0)), Is.EqualTo(GridCellState.Occupied));
        }
    }
}
