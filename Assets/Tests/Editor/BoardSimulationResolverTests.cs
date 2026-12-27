using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class BoardSimulationResolverTests
    {
        [Test]
        public void HangingBranchOverObstacle_BlocksExit_WhileClearDropExitsAndUnlocksAbove()
        {
            GravityBoardGrid grid = new GravityBoardGrid(12, 16);
            for (int y = 0; y < 4; y++)
            for (int x = 4; x < 8; x++)
                grid.SetBlocked(new GridCoordinate(x, y));

            // Gamma piece with foot at x=0..3,y=0..3 and hanging arm at x=4..7,y=4..7.
            List<GridCoordinate> gammaCells = new List<GridCoordinate>();
            for (int y = 0; y < 8; y++)
            for (int x = 0; x < 4; x++)
                gammaCells.Add(new GridCoordinate(x, y));
            for (int y = 4; y < 8; y++)
            for (int x = 4; x < 8; x++)
                gammaCells.Add(new GridCoordinate(x, y));

            PieceModel gamma = new PieceModel(1, new GridCoordinate(0, 0), new GridCoordinate(0, 0), gammaCells);
            PieceModel freePiece = new PieceModel(2, new GridCoordinate(8, 8), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            Assert.That(grid.TryPlace(gamma), Is.True);
            Assert.That(grid.TryPlace(freePiece), Is.True);

            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { gamma, freePiece },
                new List<LevelBoardSnapshotIssue>());

            FakeSimulationRules rules = new FakeSimulationRules(grid.Columns);
            BoardSimulationResolver resolver = new BoardSimulationResolver(rules);
            List<GridGravityMove> moves = new List<GridGravityMove>();
            List<MapExitEvent> exits = new List<MapExitEvent>();

            resolver.ResolveToRest(snapshot, null, alignmentStride: 4, moves, exits, out bool hitLimit);

            Assert.That(hitLimit, Is.False);
            Assert.That(exits.Count, Is.EqualTo(1));
            Assert.That(exits[0].PieceId, Is.EqualTo(2));
            Assert.That(exits[0].ExitAnchor, Is.EqualTo(new GridCoordinate(8, 0)));
            Assert.That(freePiece.State, Is.EqualTo(PieceState.OpenFreefall));
            Assert.That(freePiece.IsOnBoard, Is.False);
            Assert.That(gamma.State, Is.EqualTo(PieceState.Placed));
            Assert.That(gamma.IsOnBoard, Is.True);
            Assert.That(rules.DestroyedCount, Is.EqualTo(1));
        }

        [Test]
        public void HangingBranchOverExitedBodyReservation_ExitsAtOnce_InsteadOfWaitingForTheBody()
        {
            Assert.That(ResolveHookAboveReservedBlock(hasBlockExited: true), Is.EqualTo(1));
        }

        [Test]
        public void HangingBranchOverReservationOfAPieceStillOnBoard_BlocksExit()
        {
            Assert.That(ResolveHookAboveReservedBlock(hasBlockExited: false), Is.EqualTo(0));
        }

        // An L with its foot on the exit row and its arm above a reserved 4x4 block.
        private static int ResolveHookAboveReservedBlock(bool hasBlockExited)
        {
            GravityBoardGrid grid = new GravityBoardGrid(8, 12);
            PieceModel reserved = new PieceModel(1, new GridCoordinate(4, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            List<GridCoordinate> hookCells = CreateBoxCells(4, 8);
            foreach (GridCoordinate cell in CreateBoxCells(4, 4))
                hookCells.Add(new GridCoordinate(cell.X + 4, cell.Y + 4));
            PieceModel hook = new PieceModel(2, new GridCoordinate(0, 0), new GridCoordinate(0, 0), hookCells);
            Assert.That(grid.TryPlace(reserved), Is.True);
            Assert.That(grid.TryPlace(hook), Is.True);
            Assert.That(reserved.TrySetState(PieceState.HandoffToPhysics), Is.True);
            if (hasBlockExited)
            {
                Assert.That(reserved.TrySetState(PieceState.OpenFreefall), Is.True);
                grid.ClearPiece(reserved);
                Assert.That(grid.TryReserveExitedFootprint(reserved), Is.True);
            }
            else
            {
                Assert.That(grid.TryReserve(reserved), Is.True);
            }

            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { reserved, hook },
                new List<LevelBoardSnapshotIssue>());
            List<MapExitEvent> exits = new List<MapExitEvent>();
            new BoardSimulationResolver(new FakeSimulationRules(grid.Columns)).ResolveToRest(
                snapshot, null, alignmentStride: 4, new List<GridGravityMove>(), exits, out bool hitLimit);

            Assert.That(hitLimit, Is.False);
            return exits.Count;
        }

        [Test]
        public void ExitingPiece_ThawsIceAndFrozenShredder_CascadingUpperPiecesInDeterministicOrder()
        {
            GravityBoardGrid grid = new GravityBoardGrid(12, 20);
            PieceModel firstOpen = new PieceModel(3, new GridCoordinate(0, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            PieceModel secondOpen = new PieceModel(1, new GridCoordinate(4, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            PieceModel thawedIce = new PieceModel(2, new GridCoordinate(0, 8), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            PieceModel waitingAboveFrozen = new PieceModel(4, new GridCoordinate(8, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 4));

            Assert.That(grid.TryPlace(firstOpen), Is.True);
            Assert.That(grid.TryPlace(secondOpen), Is.True);
            Assert.That(grid.TryPlace(thawedIce), Is.True);
            Assert.That(grid.TryPlace(waitingAboveFrozen), Is.True);

            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { firstOpen, secondOpen, thawedIce, waitingAboveFrozen },
                new List<LevelBoardSnapshotIssue>());

            FakeSimulationRules rules = new FakeSimulationRules(grid.Columns);
            rules.FrozenColumns.Add(8);
            rules.FrozenColumns.Add(9);
            rules.FrozenColumns.Add(10);
            rules.FrozenColumns.Add(11);
            rules.FrozenSectionRemaining = 2; // Thaws after 2 destroyed pieces.
            rules.IceRemainingByPieceId[2] = 1; // Thaws after 1 destroyed piece.

            BoardSimulationResolver resolver = new BoardSimulationResolver(rules);
            List<GridGravityMove> moves = new List<GridGravityMove>();
            List<MapExitEvent> exits = new List<MapExitEvent>();

            resolver.ResolveToRest(snapshot, null, alignmentStride: 4, moves, exits, out bool hitLimit);

            Assert.That(hitLimit, Is.False);
            // Piece 1 exits first (smallest ID at Y=0), thawing Ice piece 2 while piece 3 still occupies (0,0).
            // Piece 2 drops 8->4 onto piece 3, then piece 3 exits (thawing column 8..11), then piece 2 drops 4->0 and exits before 4.
            Assert.That(exits.Count, Is.EqualTo(4));
            Assert.That(exits[0].PieceId, Is.EqualTo(1));
            Assert.That(exits[1].PieceId, Is.EqualTo(3));
            Assert.That(exits[2].PieceId, Is.EqualTo(2));
            Assert.That(exits[3].PieceId, Is.EqualTo(4));
            Assert.That(rules.DestroyedCount, Is.EqualTo(4));
            Assert.That(rules.FrozenSectionRemaining, Is.EqualTo(0));
            Assert.That(moves.Count, Is.EqualTo(2));
            Assert.That(moves[0].PieceId, Is.EqualTo(2));
            Assert.That(moves[0].FromAnchor, Is.EqualTo(new GridCoordinate(0, 8)));
            Assert.That(moves[0].ToAnchor, Is.EqualTo(new GridCoordinate(0, 4)));
            Assert.That(moves[1].PieceId, Is.EqualTo(2));
            Assert.That(moves[1].FromAnchor, Is.EqualTo(new GridCoordinate(0, 4)));
            Assert.That(moves[1].ToAnchor, Is.EqualTo(new GridCoordinate(0, 0)));
        }

        [Test]
        public void CombinedMemberOnExitRow_StaysJoined_WhilePartnerRestsOnObstacle()
        {
            // Level 14: a block leaves from under the lower member, the pair drops and
            // the upper member lands on the obstacle beside the exit row.
            GravityBoardGrid grid = new GravityBoardGrid(12, 20);
            SetBlockedSquare(grid, 0, 0);
            PieceModel leaving = new PieceModel(1, new GridCoordinate(4, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 8));
            PieceModel partner = new PieceModel(10, new GridCoordinate(0, 12), new GridCoordinate(0, 0), CreateBoxCells(4, 8));
            PieceModel member = new PieceModel(11, new GridCoordinate(4, 8), new GridCoordinate(0, 0), CreateBoxCells(4, 8));

            List<MapExitEvent> exits = ResolvePair(grid, new[] { leaving, partner, member }, new FakeSimulationRules(12), out PieceJointGraph joints);

            Assert.That(exits.ConvertAll(exit => exit.PieceId), Is.EqualTo(new[] { 1 }));
            Assert.That(joints.JointCount, Is.EqualTo(1));
            Assert.That(partner.Anchor, Is.EqualTo(new GridCoordinate(0, 4)));
            Assert.That(member.Anchor, Is.EqualTo(new GridCoordinate(4, 0)));
            Assert.That(member.State, Is.EqualTo(PieceState.Placed));
        }

        [Test]
        public void CombinedMemberOnExitRow_StaysJoined_WhilePartnerIsLocked()
        {
            GravityBoardGrid grid = new GravityBoardGrid(12, 20);
            PieceModel partner = new PieceModel(10, new GridCoordinate(0, 4), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            PieceModel member = new PieceModel(11, new GridCoordinate(4, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 8));
            FakeSimulationRules rules = new FakeSimulationRules(12);
            rules.IceRemainingByPieceId[10] = 5;

            List<MapExitEvent> exits = ResolvePair(grid, new[] { partner, member }, rules, out PieceJointGraph joints);

            Assert.That(exits, Is.Empty);
            Assert.That(joints.JointCount, Is.EqualTo(1));
        }

        [Test]
        public void CombinedMemberOnExitRow_LeavesFirst_WhenPartnerCanFollow()
        {
            GravityBoardGrid grid = new GravityBoardGrid(12, 20);
            PieceModel partner = new PieceModel(10, new GridCoordinate(0, 4), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            PieceModel member = new PieceModel(11, new GridCoordinate(4, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 8));

            List<MapExitEvent> exits = ResolvePair(grid, new[] { partner, member }, new FakeSimulationRules(12), out PieceJointGraph joints);

            Assert.That(exits.ConvertAll(exit => exit.PieceId), Is.EqualTo(new[] { 11, 10 }));
            Assert.That(joints.JointCount, Is.EqualTo(0));
        }

        // Level 84: 10-11-12 are joined, 1 is a loose piece that rests on 12 and holds up 10.
        [Test]
        public void CombinedBlock_LeavesWithTheLoosePieceCaughtBetweenItsMembers()
        {
            GravityBoardGrid grid = new GravityBoardGrid(12, 20);
            SetBlockedSquare(grid, 0, 0);

            List<MapExitEvent> exits = ResolveBlockAroundLoosePiece(
                grid, looseX: 4, looseWidth: 4, new FakeSimulationRules(12), out PieceJointGraph joints);

            Assert.That(exits[0].PieceId, Is.EqualTo(12));
            Assert.That(exits.ConvertAll(exit => exit.PieceId), Is.EquivalentTo(new[] { 1, 10, 11, 12 }));
            Assert.That(joints.JointCount, Is.EqualTo(0));
        }

        [Test]
        public void CombinedBlock_StaysJoined_WhileTheLoosePieceBetweenItsMembersIsHeldUp()
        {
            GravityBoardGrid grid = new GravityBoardGrid(12, 20);
            SetBlockedSquare(grid, 0, 0);
            Assert.That(
                ResolveBlockAroundLoosePiece(grid, looseX: 0, looseWidth: 8, new FakeSimulationRules(12), out PieceJointGraph joints),
                Is.Empty,
                "The loose piece also rests on the obstacle.");
            Assert.That(joints.JointCount, Is.EqualTo(2));

            FakeSimulationRules iced = new FakeSimulationRules(12);
            iced.IceRemainingByPieceId[1] = 5;
            Assert.That(
                ResolveBlockAroundLoosePiece(new GravityBoardGrid(12, 20), looseX: 4, looseWidth: 4, iced, out joints),
                Is.Empty,
                "The loose piece is frozen in place.");
            Assert.That(joints.JointCount, Is.EqualTo(2));
        }

        [Test]
        public void TwoCombinedBlocks_HoldingEachOtherUp_LeaveTogether()
        {
            // 10 stands on the exit row and its partner 11 rests on 20; 20 stands there
            // too and its partner 21 rests on 10.
            PieceModel[] pieces =
            {
                CreateBlock(10, 0, 0, 4, 4), CreateBlock(11, 4, 4, 4, 4),
                CreateBlock(20, 4, 0, 4, 4), CreateBlock(21, 0, 4, 4, 4),
            };

            List<MapExitEvent> exits = ResolveJoined(
                new GravityBoardGrid(8, 20), pieces, new FakeSimulationRules(8), out _, (10, 11), (20, 21));

            Assert.That(exits, Has.Count.EqualTo(4));
        }

        private static List<MapExitEvent> ResolveBlockAroundLoosePiece(
            GravityBoardGrid grid,
            int looseX,
            int looseWidth,
            FakeSimulationRules rules,
            out PieceJointGraph joints)
        {
            PieceModel[] pieces =
            {
                CreateBlock(1, looseX, 4, looseWidth, 4), CreateBlock(10, 4, 8, 8, 4),
                CreateBlock(11, 8, 4, 4, 4), CreateBlock(12, 4, 0, 8, 4),
            };
            return ResolveJoined(grid, pieces, rules, out joints, (10, 11), (11, 12));
        }

        private static PieceModel CreateBlock(int id, int x, int y, int width, int height)
        {
            return new PieceModel(id, new GridCoordinate(x, y), new GridCoordinate(0, 0), CreateBoxCells(width, height));
        }

        // Joins pieces 10 and 11 and settles the board.
        private static List<MapExitEvent> ResolvePair(
            GravityBoardGrid grid,
            PieceModel[] pieces,
            FakeSimulationRules rules,
            out PieceJointGraph joints)
        {
            return ResolveJoined(grid, pieces, rules, out joints, (10, 11));
        }

        private static List<MapExitEvent> ResolveJoined(
            GravityBoardGrid grid,
            PieceModel[] pieces,
            FakeSimulationRules rules,
            out PieceJointGraph joints,
            params (int A, int B)[] pairs)
        {
            List<int> ids = new List<int>();
            foreach (PieceModel piece in pieces)
            {
                Assert.That(grid.TryPlace(piece), Is.True);
                ids.Add(piece.Id);
            }

            joints = new PieceJointGraph();
            PieceJointGraph.Joint[] links = new PieceJointGraph.Joint[pairs.Length];
            for (int index = 0; index < pairs.Length; index++)
                links[index] = new PieceJointGraph.Joint(index + 1, pairs[index].A, pairs[index].B, default, new GridCoordinate(0, 4));
            joints.Configure(ids, links);
            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid, new List<PieceModel>(pieces), new List<LevelBoardSnapshotIssue>());
            List<MapExitEvent> exits = new List<MapExitEvent>();
            new BoardSimulationResolver(rules).ResolveToRest(
                snapshot, joints, alignmentStride: 4, new List<GridGravityMove>(), exits, out bool hitLimit);
            Assert.That(hitLimit, Is.False);
            Assert.That(rules.BeforeExitCallCount, Is.EqualTo(exits.Count));
            return exits;
        }

        private static void SetBlockedSquare(GravityBoardGrid grid, int fineX, int fineY)
        {
            foreach (GridCoordinate cell in CreateBoxCells(4, 4))
                grid.SetBlocked(new GridCoordinate(fineX + cell.X, fineY + cell.Y));
        }

        private static List<GridCoordinate> CreateBoxCells(int width, int height)
        {
            List<GridCoordinate> cells = new List<GridCoordinate>(width * height);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                cells.Add(new GridCoordinate(x, y));
            return cells;
        }

        private sealed class FakeSimulationRules : IBoardRuleQueries
        {
            private readonly int columns;
            public readonly HashSet<int> FrozenColumns = new HashSet<int>();
            public readonly Dictionary<int, int> IceRemainingByPieceId = new Dictionary<int, int>();
            public int FrozenSectionRemaining;
            public int DestroyedCount;
            public int BeforeExitCallCount;

            public FakeSimulationRules(int columns)
            {
                this.columns = columns;
            }

            public bool CanParticipateInGravity(PieceModel piece)
            {
                return !IceRemainingByPieceId.TryGetValue(piece.Id, out int remaining) || remaining <= 0;
            }

            public bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor) => true;

            public bool IsLandingSupportedByShredder(
                IReadOnlyList<PieceModel> pieces,
                IReadOnlyList<GridCoordinate> targetAnchors) => false;

            public bool CanAdmitToMapExit(PieceModel piece)
            {
                return CanParticipateInGravity(piece);
            }

            public bool IsInsideShredderLane(int fineColumn)
            {
                return fineColumn >= 0 && fineColumn < columns;
            }

            public bool IsShredderFineColumnFrozen(int fineColumn)
            {
                return FrozenSectionRemaining > 0 && FrozenColumns.Contains(fineColumn);
            }

            public void OnBeforePieceExitMap(PieceModel piece)
            {
                BeforeExitCallCount++;
            }

            public void OnPieceCommittedMapExit(PieceModel piece, PieceState previousState)
            {
                DestroyedCount++;
                if (FrozenSectionRemaining > 0)
                    FrozenSectionRemaining--;

                List<int> keys = new List<int>(IceRemainingByPieceId.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    int id = keys[i];
                    if (IceRemainingByPieceId[id] > 0)
                        IceRemainingByPieceId[id]--;
                }
            }
        }
    }
}
