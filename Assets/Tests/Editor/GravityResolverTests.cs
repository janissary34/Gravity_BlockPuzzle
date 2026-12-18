using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class GravityResolverTests
    {
        private const int Stride = 4;

        [Test]
        public void ResolveToRest_SettlesAStackInOneStep_LowestLandingFirst()
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 24);
            PieceModel upper = Place(grid, 2, 0, 16, 4, 4);
            PieceModel lower = Place(grid, 1, 0, 8, 4, 4);
            LevelBoardSnapshot snapshot = Snapshot(grid, upper, lower);

            List<GridGravityMove> moves = Resolve(snapshot, new TestRules());

            Assert.That(moves.Count, Is.EqualTo(2));
            Assert.That(moves[0].PieceId, Is.EqualTo(1), "The lower landing commits first.");
            Assert.That(moves[1].PieceId, Is.EqualTo(2));
            Assert.That(lower.Anchor, Is.EqualTo(new GridCoordinate(0, 0)));
            Assert.That(upper.Anchor, Is.EqualTo(new GridCoordinate(0, 4)),
                "The upper piece lands on the lower piece's landing in the same resolve.");
            Assert.That(lower.State, Is.EqualTo(PieceState.Placed));
            Assert.That(upper.State, Is.EqualTo(PieceState.Placed));
        }

        [Test]
        public void ResolveToRest_EqualLandings_CommitInPieceIdOrder()
        {
            GravityBoardGrid grid = new GravityBoardGrid(16, 24);
            PieceModel second = Place(grid, 7, 8, 12, 4, 4);
            PieceModel first = Place(grid, 3, 0, 8, 4, 4);
            LevelBoardSnapshot snapshot = Snapshot(grid, second, first);

            List<GridGravityMove> moves = Resolve(snapshot, new TestRules());

            Assert.That(moves.Count, Is.EqualTo(2));
            Assert.That(moves[0].PieceId, Is.EqualTo(3));
            Assert.That(moves[1].PieceId, Is.EqualTo(7));
        }

        [Test]
        public void ResolveToRest_CombinedBlock_StopsWhenAnyMemberIsSupported()
        {
            GravityBoardGrid grid = new GravityBoardGrid(16, 24);
            for (int x = 4; x < 8; x++)
            for (int y = 0; y < 4; y++)
                grid.SetBlocked(new GridCoordinate(x, y));

            PieceModel left = Place(grid, 1, 0, 12, 4, 4);
            PieceModel right = Place(grid, 2, 4, 12, 4, 4);
            LevelBoardSnapshot snapshot = Snapshot(grid, left, right);
            PieceJointGraph joints = Join(1, 2);

            List<GridGravityMove> moves = Resolve(snapshot, new TestRules(), joints);

            Assert.That(moves.Count, Is.EqualTo(2));
            Assert.That(left.Anchor, Is.EqualTo(new GridCoordinate(0, 4)),
                "The free member stops with its partner on the obstacle.");
            Assert.That(right.Anchor, Is.EqualTo(new GridCoordinate(4, 4)));
        }

        [Test]
        public void ResolveToRest_TrimsAnOffLatticeLandingUpToTheCanonicalRow()
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 24);
            grid.SetBlocked(new GridCoordinate(0, 0));
            grid.SetBlocked(new GridCoordinate(0, 1));
            PieceModel piece = Place(grid, 1, 0, 12, 4, 4);
            LevelBoardSnapshot snapshot = Snapshot(grid, piece);

            Resolve(snapshot, new TestRules());

            Assert.That(piece.Anchor, Is.EqualTo(new GridCoordinate(0, 4)),
                "A raw landing at Y=2 lifts to the canonical Y=4.");
        }

        [Test]
        public void ResolveToRest_ShredderSupportedLanding_KeepsItsFineRow()
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 24);
            grid.SetBlocked(new GridCoordinate(0, 0));
            grid.SetBlocked(new GridCoordinate(0, 1));
            PieceModel piece = Place(grid, 1, 0, 12, 4, 4);
            LevelBoardSnapshot snapshot = Snapshot(grid, piece);

            Resolve(snapshot, new TestRules { ShredderSupportsEverything = true });

            Assert.That(piece.Anchor, Is.EqualTo(new GridCoordinate(0, 2)));
        }

        [Test]
        public void ResolveToRest_PieceTheRulesHold_StaysAndSupportsPiecesAbove()
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 24);
            PieceModel held = Place(grid, 1, 0, 8, 4, 4);
            PieceModel above = Place(grid, 2, 0, 16, 4, 4);
            LevelBoardSnapshot snapshot = Snapshot(grid, held, above);
            TestRules rules = new TestRules();
            rules.HeldPieceIds.Add(1);

            List<GridGravityMove> moves = Resolve(snapshot, rules);

            Assert.That(held.Anchor, Is.EqualTo(new GridCoordinate(0, 8)));
            Assert.That(above.Anchor, Is.EqualTo(new GridCoordinate(0, 12)));
            Assert.That(moves.Count, Is.EqualTo(1));
        }

        [Test]
        public void ResolveToRest_DraggedPieceIsNotMoved()
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 24);
            PieceModel dragged = Place(grid, 1, 0, 8, 4, 4);
            Assert.That(dragged.TrySetState(PieceState.Dragging), Is.True);
            LevelBoardSnapshot snapshot = Snapshot(grid, dragged);

            List<GridGravityMove> moves = Resolve(snapshot, new TestRules());

            Assert.That(moves, Is.Empty);
            Assert.That(dragged.Anchor, Is.EqualTo(new GridCoordinate(0, 8)));
        }

        [Test]
        public void ResolveToRest_SameBoardAndExtraIdleResolves_GiveTheSameResult()
        {
            List<GridGravityMove> firstRun = ResolveCascadeBoard(extraIdleResolves: 0, out string firstBoard);
            List<GridGravityMove> secondRun = ResolveCascadeBoard(extraIdleResolves: 3, out string secondBoard);

            Assert.That(secondBoard, Is.EqualTo(firstBoard));
            Assert.That(secondRun.Count, Is.EqualTo(firstRun.Count));
            for (int index = 0; index < firstRun.Count; index++)
            {
                Assert.That(secondRun[index].PieceId, Is.EqualTo(firstRun[index].PieceId));
                Assert.That(secondRun[index].FromAnchor, Is.EqualTo(firstRun[index].FromAnchor));
                Assert.That(secondRun[index].ToAnchor, Is.EqualTo(firstRun[index].ToAnchor));
            }
        }

        private static List<GridGravityMove> ResolveCascadeBoard(int extraIdleResolves, out string boardState)
        {
            GravityBoardGrid grid = new GravityBoardGrid(16, 32);
            grid.SetBlocked(new GridCoordinate(12, 0));
            PieceModel a = Place(grid, 4, 0, 20, 8, 4);
            PieceModel b = Place(grid, 2, 8, 12, 4, 4);
            PieceModel c = Place(grid, 1, 12, 24, 4, 4);
            PieceModel d = Place(grid, 3, 4, 28, 4, 4);
            LevelBoardSnapshot snapshot = Snapshot(grid, a, b, c, d);
            GravityResolver resolver = new GravityResolver(new TestRules());

            List<GridGravityMove> moves = new List<GridGravityMove>();
            resolver.ResolveToRest(snapshot, null, Stride, moves, out bool hitLimit);
            Assert.That(hitLimit, Is.False);
            for (int index = 0; index < extraIdleResolves; index++)
            {
                List<GridGravityMove> idleMoves = new List<GridGravityMove>();
                Assert.That(resolver.ResolveToRest(snapshot, null, Stride, idleMoves, out _), Is.False,
                    "A board at rest has nothing left to resolve.");
            }

            boardState = Describe(a) + Describe(b) + Describe(c) + Describe(d);
            return moves;
        }

        private static string Describe(PieceModel piece)
        {
            return $"{piece.Id}:{piece.Anchor.X},{piece.Anchor.Y}:{piece.State};";
        }

        [Test]
        public void ResolveToRest_PieceInsideCShapedJoint_DropsTogetherWhenReleased()
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 24);
            PieceModel bottom = Place(grid, 1, 0, 8, 8, 4);
            PieceModel middleRight = Place(grid, 2, 4, 12, 4, 4);
            PieceModel top = Place(grid, 3, 0, 16, 8, 4);
            PieceModel inside = Place(grid, 4, 0, 12, 4, 4);
            LevelBoardSnapshot snapshot = Snapshot(grid, bottom, middleRight, top, inside);

            PieceJointGraph joints = new PieceJointGraph();
            joints.Configure(
                new[] { 1, 2, 3, 4 },
                new[]
                {
                    new PieceJointGraph.Joint(1, 1, 2, default, default),
                    new PieceJointGraph.Joint(2, 2, 3, default, default)
                });

            TestRules rules = new TestRules();
            rules.HeldPieceIds.Add(inside.Id);
            List<GridGravityMove> lockedMoves = Resolve(snapshot, rules, joints);
            Assert.That(lockedMoves.Count, Is.EqualTo(0),
                "While the enclosed 1x1 piece is locked, it supports the joint above it.");

            rules.HeldPieceIds.Clear();
            List<GridGravityMove> freedMoves = Resolve(snapshot, rules, joints);
            Assert.That(freedMoves.Count, Is.EqualTo(4),
                "Once the enclosed 1x1 piece is released, it and the C-shaped joint drop together.");
            Assert.That(bottom.Anchor, Is.EqualTo(new GridCoordinate(0, 0)));
            Assert.That(middleRight.Anchor, Is.EqualTo(new GridCoordinate(4, 4)));
            Assert.That(top.Anchor, Is.EqualTo(new GridCoordinate(0, 8)));
            Assert.That(inside.Anchor, Is.EqualTo(new GridCoordinate(0, 4)));
        }

        [Test]
        public void ResolveToRest_PieceAboveReservedExitFootprint_WaitsUntilTheCellsAreReleased()
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 24);
            PieceModel exited = Place(grid, 1, 0, 0, 4, 4);
            grid.ClearPiece(exited);
            Assert.That(grid.TryReserveExitedFootprint(exited), Is.True);
            PieceModel above = Place(grid, 2, 0, 8, 4, 4);
            LevelBoardSnapshot snapshot = Snapshot(grid, exited, above);

            List<GridGravityMove> blocked = Resolve(snapshot, new TestRules { ShredderSupportsEverything = true });

            Assert.That(above.Anchor, Is.EqualTo(new GridCoordinate(0, 4)),
                "The piece stops on top of the reserved footprint, never inside it.");
            Assert.That(blocked.Count, Is.EqualTo(1));

            for (int index = 0; index < exited.LocalCells.Count; index++)
                grid.TryReleaseReservedCell(exited.GetWorldCell(index), exited.Id);

            List<GridGravityMove> afterRelease = Resolve(snapshot, new TestRules());

            Assert.That(above.Anchor, Is.EqualTo(new GridCoordinate(0, 0)));
            Assert.That(afterRelease.Count, Is.EqualTo(1));
        }

        private static List<GridGravityMove> Resolve(
            LevelBoardSnapshot snapshot,
            TestRules rules,
            PieceJointGraph joints = null)
        {
            List<GridGravityMove> moves = new List<GridGravityMove>();
            new GravityResolver(rules).ResolveToRest(snapshot, joints, Stride, moves, out bool hitLimit);
            Assert.That(hitLimit, Is.False);
            return moves;
        }

        private static PieceModel Place(GravityBoardGrid grid, int id, int x, int y, int width, int height)
        {
            List<GridCoordinate> cells = new List<GridCoordinate>();
            for (int cellY = 0; cellY < height; cellY++)
            for (int cellX = 0; cellX < width; cellX++)
                cells.Add(new GridCoordinate(cellX, cellY));

            PieceModel piece = new PieceModel(id, new GridCoordinate(x, y), default, cells);
            Assert.That(grid.TryPlace(piece), Is.True, $"Test setup could not place piece {id}.");
            return piece;
        }

        private static LevelBoardSnapshot Snapshot(GravityBoardGrid grid, params PieceModel[] pieces)
        {
            return new LevelBoardSnapshot(
                grid,
                new List<PieceModel>(pieces),
                new List<LevelBoardSnapshotIssue>());
        }

        private static PieceJointGraph Join(int first, int second)
        {
            PieceJointGraph joints = new PieceJointGraph();
            joints.Configure(
                new[] { first, second },
                new[] { new PieceJointGraph.Joint(1, first, second, default, default) });
            return joints;
        }

        private sealed class TestRules : IBoardRuleQueries
        {
            public readonly List<int> HeldPieceIds = new List<int>();
            public bool ShredderSupportsEverything;

            public bool CanParticipateInGravity(PieceModel piece) => !HeldPieceIds.Contains(piece.Id);

            public bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor) => true;

            public bool IsLandingSupportedByShredder(
                IReadOnlyList<PieceModel> pieces,
                IReadOnlyList<GridCoordinate> targetAnchors) => ShredderSupportsEverything;

            public bool CanAdmitToMapExit(PieceModel piece) => false;

            public bool IsInsideShredderLane(int fineColumn) => true;

            public bool IsShredderFineColumnFrozen(int fineColumn) => false;

            public void OnBeforePieceExitMap(PieceModel piece) { }

            public void OnPieceCommittedMapExit(PieceModel piece, PieceState previousState) { }
        }
    }
}
