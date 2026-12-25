using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class LeavingPartnerDropPlannerTests
    {
        private const int LeaderId = 1;
        private const int SecondLeaverId = 5;
        private static readonly int[] LeaverIds = { LeaderId, SecondLeaverId };

        [Test]
        public void RiderOverOpenLane_FollowsTheLeaderOffTheMap()
        {
            GravityBoardGrid grid = CreateGridWithLeavingPiece();
            PieceModel rider = Place(grid, 2, 0, 4, 4, 4);

            Plan(grid, new Rules(), rider, out _, out bool leavesMap, rider);

            Assert.That(leavesMap, Is.True);
        }

        [Test]
        public void RiderOnALedge_CannotDrop()
        {
            GravityBoardGrid grid = CreateGridWithLeavingPiece();
            grid.SetBlocked(new GridCoordinate(4, 3));
            PieceModel rider = Place(grid, 2, 0, 4, 8, 4);

            Plan(grid, new Rules(), rider, out int extraRows, out bool leavesMap, rider);

            Assert.That(extraRows, Is.EqualTo(0));
            Assert.That(leavesMap, Is.False);
        }

        [Test]
        public void RiderPartlyOutsideTheLane_StopsOnTheFloor()
        {
            GravityBoardGrid grid = CreateGridWithLeavingPiece();
            PieceModel rider = Place(grid, 2, 0, 4, 8, 4);

            Plan(grid, new Rules { LaneColumns = 4 }, rider, out int extraRows, out bool leavesMap, rider);

            Assert.That(extraRows, Is.EqualTo(4));
            Assert.That(leavesMap, Is.False);
        }

        [Test]
        public void AnotherPiecesReservation_StillBlocks()
        {
            GravityBoardGrid grid = CreateGridWithLeavingPiece();
            Reserve(grid, 9, 4, 0, 4, 2);
            PieceModel rider = Place(grid, 2, 0, 4, 8, 4);

            Plan(grid, new Rules(), rider, out int extraRows, out bool leavesMap, rider);

            Assert.That(extraRows, Is.EqualTo(2));
            Assert.That(leavesMap, Is.False);
        }

        [Test]
        public void EveryFormerPartner_FreesItsCells()
        {
            GravityBoardGrid grid = CreateGridWithLeavingPiece();
            Reserve(grid, SecondLeaverId, 4, 0, 4, 4);
            PieceModel rider = Place(grid, 2, 0, 8, 8, 4);

            Plan(grid, new Rules(), rider, out _, out bool leavesMap, rider);

            Assert.That(leavesMap, Is.True);
        }

        [Test]
        public void PartnerHeldUp_HoldsTheWholeGroup()
        {
            GravityBoardGrid grid = CreateGridWithLeavingPiece();
            grid.SetBlocked(new GridCoordinate(4, 3));
            PieceModel rider = Place(grid, 2, 0, 4, 4, 4);
            PieceModel held = Place(grid, 3, 4, 4, 4, 4);

            Plan(grid, new Rules(), rider, out int extraRows, out bool leavesMap, rider, held);

            Assert.That(extraRows, Is.EqualTo(0));
            Assert.That(leavesMap, Is.False);
        }

        [Test]
        public void PartnerOnALedge_KeepsTheRiderOnTheExitRow()
        {
            GravityBoardGrid grid = CreateGridWithLeavingPiece();
            grid.SetBlocked(new GridCoordinate(4, 0));
            PieceModel rider = Place(grid, 2, 0, 4, 4, 4);
            PieceModel held = Place(grid, 3, 4, 5, 4, 4);

            Plan(grid, new Rules(), rider, out int extraRows, out bool leavesMap, rider, held);

            Assert.That(extraRows, Is.EqualTo(4));
            Assert.That(leavesMap, Is.False);
        }

        [Test]
        public void LockedRider_CannotDrop()
        {
            GravityBoardGrid grid = CreateGridWithLeavingPiece();
            PieceModel rider = Place(grid, 2, 0, 4, 4, 4);

            Plan(grid, new Rules { CanFall = false }, rider, out int extraRows, out bool leavesMap, rider);

            Assert.That(extraRows, Is.EqualTo(0));
            Assert.That(leavesMap, Is.False);
        }

        // A 4x4 piece at the origin that left the map and still reserves its cells.
        private static GravityBoardGrid CreateGridWithLeavingPiece()
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 16);
            Reserve(grid, LeaderId, 0, 0, 4, 4);
            return grid;
        }

        private static void Reserve(GravityBoardGrid grid, int id, int x, int y, int width, int height)
        {
            PieceModel piece = Place(grid, id, x, y, width, height);
            grid.ClearPiece(piece);
            Assert.That(grid.TryReserveExitedFootprint(piece), Is.True);
        }

        private static PieceModel Place(GravityBoardGrid grid, int id, int x, int y, int width, int height)
        {
            List<GridCoordinate> cells = new List<GridCoordinate>();
            for (int cellY = 0; cellY < height; cellY++)
            for (int cellX = 0; cellX < width; cellX++)
                cells.Add(new GridCoordinate(cellX, cellY));

            PieceModel piece = new PieceModel(id, new GridCoordinate(x, y), new GridCoordinate(0, 0), cells);
            Assert.That(grid.TryPlace(piece), Is.True);
            return piece;
        }

        private static void Plan(
            GravityBoardGrid grid,
            IBoardRuleQueries rules,
            PieceModel rider,
            out int extraRows,
            out bool leavesMap,
            params PieceModel[] group)
        {
            new LeavingPartnerDropPlanner().Plan(
                grid, rules, rider, group, LeaverIds, out extraRows, out leavesMap);
        }

        private sealed class Rules : IBoardRuleQueries
        {
            public int LaneColumns = 8;
            public bool CanFall = true;

            public bool CanParticipateInGravity(PieceModel piece) => CanFall;

            public bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor) => true;

            public bool IsLandingSupportedByShredder(
                IReadOnlyList<PieceModel> pieces,
                IReadOnlyList<GridCoordinate> targetAnchors) => false;

            public bool CanAdmitToMapExit(PieceModel piece) => true;

            public bool IsInsideShredderLane(int fineColumn) => fineColumn < LaneColumns;

            public bool IsShredderFineColumnFrozen(int fineColumn) => false;

            public void OnBeforePieceExitMap(PieceModel piece) { }

            public void OnPieceCommittedMapExit(PieceModel piece, PieceState previousState) { }
        }
    }
}
