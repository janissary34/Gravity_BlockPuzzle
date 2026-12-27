using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class DragExitPushTests
    {
        private const long Threshold = 3L * DragSessionState.FixedScale;

        [Test]
        public void Push_BelowThreshold_DoesNotRelease_AndCrossingThresholdDoes()
        {
            DragExitPushState state = default;

            Assert.That(state.Accumulate(true, -2L * DragSessionState.FixedScale, Threshold), Is.False);
            Assert.That(state.Accumulate(true, -DragSessionState.FixedScale / 2, Threshold), Is.False);
            Assert.That(state.Accumulate(true, -DragSessionState.FixedScale / 2, Threshold), Is.True);
        }

        [Test]
        public void Push_FrameSplitDoesNotChangeOutcome()
        {
            DragExitPushState single = default;
            Assert.That(single.Accumulate(true, -Threshold, Threshold), Is.True);

            DragExitPushState split = default;
            bool released = false;
            long perFrame = -Threshold / 30;
            for (int frame = 0; frame < 29; frame++)
                released |= split.Accumulate(true, perFrame, Threshold);
            Assert.That(released, Is.False);
            Assert.That(split.Accumulate(true, perFrame * 2, Threshold), Is.True);
        }

        [Test]
        public void Push_ResetsWhenNotExitReady_OrWhenPointerMovesBackUp()
        {
            DragExitPushState state = default;
            Assert.That(state.Accumulate(true, -Threshold + 1, Threshold), Is.False);
            Assert.That(state.Accumulate(false, -Threshold, Threshold), Is.False);
            Assert.That(state.AccumulatedTicks, Is.EqualTo(0));

            Assert.That(state.Accumulate(true, -Threshold + 1, Threshold), Is.False);
            Assert.That(state.Accumulate(true, 1, Threshold), Is.False);
            Assert.That(state.AccumulatedTicks, Is.EqualTo(0));
            Assert.That(state.Accumulate(true, -1, Threshold), Is.False);
        }

        [Test]
        public void Push_HorizontalOnlyFrame_KeepsProgress()
        {
            DragExitPushState state = default;
            Assert.That(state.Accumulate(true, -Threshold + 10, Threshold), Is.False);
            Assert.That(state.Accumulate(true, 0, Threshold), Is.False);
            Assert.That(state.AccumulatedTicks, Is.EqualTo(Threshold - 10));
            Assert.That(state.Accumulate(true, -10, Threshold), Is.True);
        }

        [Test]
        public void Push_ReleasesOnce_ThenStartsOver()
        {
            DragExitPushState state = default;
            Assert.That(state.Accumulate(true, -Threshold, Threshold), Is.True);
            Assert.That(state.AccumulatedTicks, Is.EqualTo(0));
        }

        [Test]
        public void HeldPiece_LegInOpenFloorGap_IsExitEligible()
        {
            // Level 86 shape: 3-coarse-wide gap in the floor row, L piece whose leg sits in the gap.
            BuildFloorGapBoard(out GravityBoardGrid grid, out LevelBoardSnapshot snapshot, out PieceModel piece, anchorX: 16);
            MapExitResolver resolver = new MapExitResolver(new FakeExitRules());

            Assert.That(piece.State, Is.EqualTo(PieceState.Dragging));
            Assert.That(resolver.IsExitEligibleWhileHeld(snapshot, null, piece), Is.True);
        }

        [Test]
        public void HeldPiece_HangingBranchOverFloorObstacle_IsNotExitEligible()
        {
            // Leg in the gap, but the 2-wide top row overhangs the obstacle at the floor.
            BuildFloorGapBoard(out _, out LevelBoardSnapshot snapshot, out PieceModel piece, anchorX: 8);
            MapExitResolver resolver = new MapExitResolver(new FakeExitRules());

            Assert.That(resolver.IsExitEligibleWhileHeld(snapshot, null, piece), Is.False);
        }

        [Test]
        public void HeldPiece_RestingOnObstacleTop_IsNotExitEligible()
        {
            BuildFloorGapBoard(out GravityBoardGrid grid, out LevelBoardSnapshot snapshot, out PieceModel piece, anchorX: 16);
            Assert.That(grid.TryMoveIgnoringPiece(piece, new GridCoordinate(0, 4), piece.Id, out _), Is.True);
            MapExitResolver resolver = new MapExitResolver(new FakeExitRules());

            Assert.That(resolver.IsExitEligibleWhileHeld(snapshot, null, piece), Is.False);
        }

        [Test]
        public void HeldPiece_AdmissionRefusedOrLaneFrozen_IsNotExitEligible()
        {
            BuildFloorGapBoard(out _, out LevelBoardSnapshot snapshot, out PieceModel piece, anchorX: 16);

            Assert.That(
                new MapExitResolver(new FakeExitRules { CanAdmit = false }).IsExitEligibleWhileHeld(snapshot, null, piece),
                Is.False);
            Assert.That(
                new MapExitResolver(new FakeExitRules { LaneFrozen = true }).IsExitEligibleWhileHeld(snapshot, null, piece),
                Is.False);
            Assert.That(
                new MapExitResolver(new FakeExitRules { InsideLane = false }).IsExitEligibleWhileHeld(snapshot, null, piece),
                Is.False);
        }

        [Test]
        public void HeldMember_IsExitEligible_OnlyWhenItsPartnerCanFollow()
        {
            Assert.That(IsHeldPairEligible(partnerX: 16), Is.True, "Both stand over the open gap.");
            Assert.That(IsHeldPairEligible(partnerX: 8), Is.False, "The partner is over the floor obstacle.");
        }

        [Test]
        public void HeldMember_IsExitEligible_WhenALoosePieceBetweenTheMembersComesAlong()
        {
            // The partner hangs over a loose block that rests on the member itself.
            Assert.That(IsHeldPairEligible(partnerX: 12, looseX: 12), Is.True, "The loose block stands over the open gap.");
            Assert.That(IsHeldPairEligible(partnerX: 12, looseX: 10), Is.False, "The loose block also rests on the obstacle.");
        }

        private static bool IsHeldPairEligible(int partnerX, int? looseX = null)
        {
            GravityBoardGrid grid = new GravityBoardGrid(24, 24);
            List<GridCoordinate> cells = new List<GridCoordinate>();
            for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++)
            {
                cells.Add(new GridCoordinate(x, y));
                grid.SetBlocked(new GridCoordinate(8 + x, y));
            }

            PieceModel member = new PieceModel(1, new GridCoordinate(12, 0), new GridCoordinate(0, 0), cells);
            PieceModel partner = new PieceModel(
                2, new GridCoordinate(partnerX, looseX.HasValue ? 8 : 4), new GridCoordinate(0, 0), cells);
            List<PieceModel> pieces = new List<PieceModel> { member, partner };
            foreach (PieceModel piece in pieces)
            {
                Assert.That(grid.TryPlace(piece), Is.True);
                Assert.That(piece.TrySetState(PieceState.Dragging), Is.True);
            }

            if (looseX.HasValue)
            {
                PieceModel loose = new PieceModel(3, new GridCoordinate(looseX.Value, 4), new GridCoordinate(0, 0), cells);
                Assert.That(grid.TryPlace(loose), Is.True);
                pieces.Add(loose);
            }

            PieceJointGraph joints = new PieceJointGraph();
            joints.Configure(new[] { 1, 2 }, new[] { new PieceJointGraph.Joint(1, 1, 2, default, default) });
            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid, pieces, new List<LevelBoardSnapshotIssue>());
            return new MapExitResolver(new FakeExitRules()).IsExitEligibleWhileHeld(snapshot, joints, member);
        }

        private static void BuildFloorGapBoard(
            out GravityBoardGrid grid,
            out LevelBoardSnapshot snapshot,
            out PieceModel piece,
            int anchorX)
        {
            const int sub = 4;
            grid = new GravityBoardGrid(9 * sub, 12 * sub);
            int[] blockedColumns = { 0, 1, 2, 6, 7, 8 };
            for (int index = 0; index < blockedColumns.Length; index++)
            for (int y = 0; y < sub; y++)
            for (int x = 0; x < sub; x++)
                grid.SetBlocked(new GridCoordinate(blockedColumns[index] * sub + x, y));

            List<GridCoordinate> cells = new List<GridCoordinate>();
            for (int y = sub; y < 2 * sub; y++)
            for (int x = 0; x < 2 * sub; x++)
                cells.Add(new GridCoordinate(x, y));
            for (int y = 0; y < sub; y++)
            for (int x = sub; x < 2 * sub; x++)
                cells.Add(new GridCoordinate(x, y));

            piece = new PieceModel(1, new GridCoordinate(anchorX, 0), new GridCoordinate(0, 0), cells);
            Assert.That(grid.TryPlace(piece), Is.True);
            Assert.That(piece.TrySetState(PieceState.Dragging), Is.True);
            snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { piece },
                new List<LevelBoardSnapshotIssue>());
        }

        private sealed class FakeExitRules : IBoardRuleQueries
        {
            public bool CanAdmit = true;
            public bool InsideLane = true;
            public bool LaneFrozen;

            public bool CanParticipateInGravity(PieceModel piece) => true;
            public bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor) => true;
            public bool IsLandingSupportedByShredder(IReadOnlyList<PieceModel> pieces, IReadOnlyList<GridCoordinate> targetAnchors) => false;
            public bool CanAdmitToMapExit(PieceModel piece) => CanAdmit;
            public bool IsInsideShredderLane(int fineColumn) => InsideLane;
            public bool IsShredderFineColumnFrozen(int fineColumn) => LaneFrozen;
            public void OnBeforePieceExitMap(PieceModel piece) { }
            public void OnPieceCommittedMapExit(PieceModel piece, PieceState previousState) { }
        }
    }
}
