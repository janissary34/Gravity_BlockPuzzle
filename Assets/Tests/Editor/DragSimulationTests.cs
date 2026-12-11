using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class DragSimulationTests
    {
        [Test]
        public void DragDelta_SingleLargeStepVsManySmallSteps_ProduceIdenticalFinalState()
        {
            RunDeltaScript(new[] { (3000L, 1700L) }, out GridCoordinate singleStepAnchor, out DragSessionState singleStepState);
            RunDeltaScript(
                new[]
                {
                    (300L, 170L), (300L, 170L), (300L, 170L), (300L, 170L), (300L, 170L),
                    (300L, 170L), (300L, 170L), (300L, 170L), (300L, 170L), (300L, 170L),
                },
                out GridCoordinate multiStepAnchor,
                out DragSessionState multiStepState);

            Assert.That(multiStepAnchor, Is.EqualTo(singleStepAnchor));
            Assert.That(singleStepAnchor, Is.EqualTo(new GridCoordinate(2, 1)));
            Assert.That(multiStepState.RemainderTicksX, Is.EqualTo(singleStepState.RemainderTicksX));
            Assert.That(multiStepState.RemainderTicksY, Is.EqualTo(singleStepState.RemainderTicksY));
            Assert.That(singleStepState.RemainderTicksX, Is.EqualTo(952L));
            Assert.That(singleStepState.RemainderTicksY, Is.EqualTo(676L));
        }

        [Test]
        public void DragDelta_BlockedAxisBevel_FunnelsPastDeadzoneAndIgnoresWithinDeadzone()
        {
            // Blocker sits to the right at X=4..7, Y=0..3, leaving an opening above at Y=4..7.
            SetupBlockerCorridor(out GravityBoardGrid grid, out LevelBoardSnapshot snapshot, out PieceModel piece);
            Assert.That(piece.TrySetState(PieceState.Dragging), Is.True);

            FakeDragRules rules = new FakeDragRules();
            DragMoveResolver resolver = new DragMoveResolver(rules);

            // At Y lean = 20 ticks (<= AxisDeadzoneTicks), pushing right into the blocker must not funnel upward.
            DragSessionState deadzoneSession = default;
            deadzoneSession.Begin(piece.Id, piece.Anchor, hasStartAnchor: true);
            Assert.That(
                resolver.TryApplyDragDeltaFixed(
                    snapshot,
                    null,
                    alignmentStride: 4,
                    piece,
                    deltaTicksX: 0,
                    deltaTicksY: DragSessionState.AxisDeadzoneTicks,
                    ref deadzoneSession,
                    out _),
                Is.True);
            Assert.That(
                resolver.TryApplyDragDeltaFixed(
                    snapshot,
                    null,
                    alignmentStride: 4,
                    piece,
                    deltaTicksX: 500,
                    deltaTicksY: 0,
                    ref deadzoneSession,
                    out bool steppedInDeadzone),
                Is.True);
            Assert.That(steppedInDeadzone, Is.False);
            Assert.That(piece.Anchor, Is.EqualTo(new GridCoordinate(0, 0)));
            Assert.That(deadzoneSession.RemainderTicksY, Is.EqualTo(DragSessionState.AxisDeadzoneTicks));

            // Leaning past deadzone (> 20 ticks) and pushing right funnels 1:1 upward and clears the corner.
            DragSessionState funnelSession = default;
            funnelSession.Begin(piece.Id, piece.Anchor, hasStartAnchor: true);
            Assert.That(
                resolver.TryApplyDragDeltaFixed(
                    snapshot,
                    null,
                    alignmentStride: 4,
                    piece,
                    deltaTicksX: 0,
                    deltaTicksY: DragSessionState.AxisDeadzoneTicks + 1,
                    ref funnelSession,
                    out _),
                Is.True);
            Assert.That(
                resolver.TryApplyDragDeltaFixed(
                    snapshot,
                    null,
                    alignmentStride: 4,
                    piece,
                    deltaTicksX: 1024 * 4,
                    deltaTicksY: 0,
                    ref funnelSession,
                    out bool steppedPastDeadzone),
                Is.True);
            Assert.That(steppedPastDeadzone, Is.True);
            Assert.That(piece.Anchor.Y, Is.GreaterThanOrEqualTo(4));
            Assert.That(piece.Anchor.X, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void DragDelta_OverhangingDiagonalCorner_ClampsOrRetreatsDeterministically()
        {
            // Open cross around (4, 4): piece can step +X or +Y separately, but diagonal (+1, +1) is blocked at (8, 8).
            GravityBoardGrid grid = new GravityBoardGrid(16, 16);
            for (int y = 8; y < 12; y++)
            for (int x = 8; x < 12; x++)
                grid.SetBlocked(new GridCoordinate(x, y));

            PieceModel piece = new PieceModel(1, new GridCoordinate(4, 4), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            Assert.That(grid.TryPlace(piece), Is.True);
            Assert.That(piece.TrySetState(PieceState.Dragging), Is.True);

            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { piece },
                new List<LevelBoardSnapshotIssue>());
            DragMoveResolver resolver = new DragMoveResolver(new FakeDragRules());
            DragSessionState session = default;
            session.Begin(piece.Id, piece.Anchor, hasStartAnchor: true);

            // Lean partially along +X (still legal), then push diagonal into corner (+X, +Y).
            Assert.That(
                resolver.TryApplyDragDeltaFixed(snapshot, null, 4, piece, 512, 0, ref session, out _),
                Is.True);
            Assert.That(
                resolver.TryApplyDragDeltaFixed(snapshot, null, 4, piece, 1024, 1024, ref session, out _),
                Is.True);

            // Piece must never overlap the diagonal blocked cell at (8, 8).
            Assert.That(piece.Anchor.X + 4 <= 8 || piece.Anchor.Y + 4 <= 8, Is.True);
            Assert.That(
                System.Math.Abs(session.RemainderTicksX) <= DragSessionState.ClampedMaxRemainderTicks &&
                System.Math.Abs(session.RemainderTicksY) <= DragSessionState.ClampedMaxRemainderTicks,
                Is.True);
        }

        [Test]
        public void ClampRemainderToLegalCells_ZeroesRemainderWhenBlockerEntersAdjacentCell()
        {
            GravityBoardGrid grid = new GravityBoardGrid(12, 12);
            PieceModel piece = new PieceModel(1, new GridCoordinate(0, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            Assert.That(grid.TryPlace(piece), Is.True);
            Assert.That(piece.TrySetState(PieceState.Dragging), Is.True);

            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { piece },
                new List<LevelBoardSnapshotIssue>());
            DragMoveResolver resolver = new DragMoveResolver(new FakeDragRules());
            DragSessionState session = default;
            session.Begin(piece.Id, piece.Anchor, hasStartAnchor: true);

            // Move 300 ticks right into open space.
            Assert.That(
                resolver.TryApplyDragDeltaFixed(snapshot, null, 4, piece, 300, 0, ref session, out _),
                Is.True);
            Assert.That(session.RemainderTicksX, Is.EqualTo(300));

            // A blocker falls into the right neighbor X=4..7, Y=0..3.
            for (int y = 0; y < 4; y++)
            for (int x = 4; x < 8; x++)
                grid.SetBlocked(new GridCoordinate(x, y));

            bool clamped = resolver.ClampRemainderToLegalCells(snapshot, null, piece, ref session);
            Assert.That(clamped, Is.True);
            Assert.That(session.RemainderTicksX, Is.EqualTo(0));
        }

        [Test]
        public void ReleaseSnap_AlignsToNearestCanonicalAnchor_AndBlocksTeleportAcrossObstacle()
        {
            GravityBoardGrid grid = new GravityBoardGrid(16, 8);
            // Vertical wall blocking X=4..5 along full height so piece on left cannot teleport to X=8.
            for (int y = 0; y < 8; y++)
            for (int x = 4; x < 6; x++)
                grid.SetBlocked(new GridCoordinate(x, y));

            PieceModel piece = new PieceModel(1, new GridCoordinate(0, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            Assert.That(grid.TryPlace(piece), Is.True);
            Assert.That(piece.TrySetState(PieceState.Dragging), Is.True);

            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { piece },
                new List<LevelBoardSnapshotIssue>());
            FakeDragRules rules = new FakeDragRules();
            DragMoveResolver dragResolver = new DragMoveResolver(rules);
            ReleaseSnapResolver releaseResolver = new ReleaseSnapResolver(dragResolver, rules);

            DragSessionState session = default;
            session.Begin(piece.Id, piece.Anchor, hasStartAnchor: true);
            dragResolver.TryRecordCanonicalAnchor(snapshot, null, 4, piece, piece.Anchor, ref session);

            // Even if pointer visualAnchor suggests snapping at X=8 across the wall, traversal blocks it
            // and release snaps cleanly to reachable canonical X=0.
            bool snapped = releaseResolver.TryCommitCanonicalSnapRelease(
                snapshot,
                null,
                alignmentStride: 4,
                piece,
                visualAnchor: new GridCoordinate(8, 0),
                session,
                out GridCoordinate committedAnchor);

            Assert.That(snapped, Is.True);
            Assert.That(committedAnchor, Is.EqualTo(new GridCoordinate(0, 0)));
            Assert.That(piece.State, Is.EqualTo(PieceState.Placed));
        }

        [Test]
        public void ReleaseFallback_HoldsOffCanonicalWhenBlocked_ThenResettlesOnceBlockerClears()
        {
            GravityBoardGrid grid = new GravityBoardGrid(12, 8);
            PieceModel held = new PieceModel(1, new GridCoordinate(2, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            PieceModel leftBlocker = new PieceModel(2, new GridCoordinate(0, 4), new GridCoordinate(0, 0), CreateBoxCells(2, 4));
            PieceModel rightBlocker = new PieceModel(3, new GridCoordinate(6, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 4));

            // Block canonical X=0,Y=0 and X=4,Y=0 by placing pieces / walls in both directions.
            for (int y = 0; y < 4; y++)
            for (int x = 0; x < 2; x++)
                grid.SetBlocked(new GridCoordinate(x, y));
            Assert.That(grid.TryPlace(held), Is.True);
            Assert.That(grid.TryPlace(leftBlocker), Is.True);
            Assert.That(grid.TryPlace(rightBlocker), Is.True);
            Assert.That(held.TrySetState(PieceState.Dragging), Is.True);

            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { held, leftBlocker, rightBlocker },
                new List<LevelBoardSnapshotIssue>());
            FakeDragRules rules = new FakeDragRules();
            DragMoveResolver dragResolver = new DragMoveResolver(rules);
            ReleaseSnapResolver releaseResolver = new ReleaseSnapResolver(dragResolver, rules);

            DragSessionState session = default;
            session.Begin(held.Id, startAnchor: new GridCoordinate(0, 0), hasStartAnchor: false);

            // Every canonical candidate (X=0 or X=4) is blocked right now.
            Assert.That(
                releaseResolver.TryCommitCanonicalSnapRelease(snapshot, null, 4, held, held.Anchor, session, out _),
                Is.False);
            ReleaseFallbackOutcome outcome = releaseResolver.TryRestoreDragEndFallback(
                snapshot,
                null,
                alignmentStride: 4,
                held,
                session,
                out GridCoordinate heldAnchor);
            Assert.That(outcome, Is.EqualTo(ReleaseFallbackOutcome.HeldOffCanonical));
            Assert.That(heldAnchor, Is.EqualTo(new GridCoordinate(2, 0)));
            Assert.That(held.State, Is.EqualTo(PieceState.Placed));

            // Still blocked -> resettle stays put.
            Assert.That(
                releaseResolver.TryResettlePendingCanonical(snapshot, null, 4, held, out _),
                Is.False);

            // Clear the right blocker -> resettle moves to canonical (4, 0).
            grid.ClearPiece(rightBlocker);
            Assert.That(rightBlocker.TrySetState(PieceState.Despawned), Is.True);

            Assert.That(
                releaseResolver.TryResettlePendingCanonical(snapshot, null, 4, held, out GridCoordinate resettledAnchor),
                Is.True);
            Assert.That(resettledAnchor, Is.EqualTo(new GridCoordinate(4, 0)));
            Assert.That(held.Anchor, Is.EqualTo(new GridCoordinate(4, 0)));
        }

        [Test]
        public void CombinedGroupDragAndRelease_MovesJointMembersTogetherCanonically()
        {
            GravityBoardGrid grid = new GravityBoardGrid(16, 12);
            PieceModel left = new PieceModel(1, new GridCoordinate(0, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            PieceModel right = new PieceModel(2, new GridCoordinate(4, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            Assert.That(grid.TryPlace(left), Is.True);
            Assert.That(grid.TryPlace(right), Is.True);
            Assert.That(left.TrySetState(PieceState.Dragging), Is.True);
            Assert.That(right.TrySetState(PieceState.Dragging), Is.True);

            PieceJointGraph joints = new PieceJointGraph();
            joints.RegisterMember(left.Id);
            joints.RegisterMember(right.Id);
            Assert.That(
                joints.TryAddJoint(new PieceJointGraph.Joint(1, left.Id, right.Id, default, default)),
                Is.True);

            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { left, right },
                new List<LevelBoardSnapshotIssue>());
            FakeDragRules rules = new FakeDragRules();
            DragMoveResolver dragResolver = new DragMoveResolver(rules);
            ReleaseSnapResolver releaseResolver = new ReleaseSnapResolver(dragResolver, rules);

            DragSessionState session = default;
            session.Begin(left.Id, left.Anchor, hasStartAnchor: true);
            dragResolver.TryRecordCanonicalAnchor(snapshot, joints, 4, left, left.Anchor, ref session);

            // Drag right by 3 fine cells + 512 ticks (= 3.5 fine cells).
            Assert.That(
                dragResolver.TryApplyDragDeltaFixed(
                    snapshot,
                    joints,
                    alignmentStride: 4,
                    left,
                    deltaTicksX: 3 * 1024 + 512,
                    deltaTicksY: 0,
                    ref session,
                    out bool moved),
                Is.True);
            Assert.That(moved, Is.True);
            Assert.That(left.Anchor, Is.EqualTo(new GridCoordinate(3, 0)));
            Assert.That(right.Anchor, Is.EqualTo(new GridCoordinate(7, 0)));

            // Canonical snap aligns both group members to X=4 and X=8.
            Assert.That(
                releaseResolver.TryCommitCanonicalSnapRelease(
                    snapshot,
                    joints,
                    alignmentStride: 4,
                    left,
                    visualAnchor: new GridCoordinate(4, 0),
                    session,
                    out GridCoordinate committed),
                Is.True);
            Assert.That(committed, Is.EqualTo(new GridCoordinate(4, 0)));
            Assert.That(left.Anchor, Is.EqualTo(new GridCoordinate(4, 0)));
            Assert.That(right.Anchor, Is.EqualTo(new GridCoordinate(8, 0)));
            Assert.That(left.State, Is.EqualTo(PieceState.Placed));
            Assert.That(right.State, Is.EqualTo(PieceState.Placed));
        }

        private static void RunDeltaScript(
            IReadOnlyList<(long dx, long dy)> steps,
            out GridCoordinate finalAnchor,
            out DragSessionState finalSession)
        {
            GravityBoardGrid grid = new GravityBoardGrid(16, 16);
            PieceModel piece = new PieceModel(1, new GridCoordinate(0, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            Assert.That(grid.TryPlace(piece), Is.True);
            Assert.That(piece.TrySetState(PieceState.Dragging), Is.True);

            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { piece },
                new List<LevelBoardSnapshotIssue>());
            DragMoveResolver resolver = new DragMoveResolver(new FakeDragRules());
            DragSessionState session = default;
            session.Begin(piece.Id, piece.Anchor, hasStartAnchor: true);

            for (int index = 0; index < steps.Count; index++)
            {
                Assert.That(
                    resolver.TryApplyDragDeltaFixed(
                        snapshot,
                        null,
                        alignmentStride: 4,
                        piece,
                        steps[index].dx,
                        steps[index].dy,
                        ref session,
                        out _),
                    Is.True);
            }

            finalAnchor = piece.Anchor;
            finalSession = session;
        }

        private static void SetupBlockerCorridor(
            out GravityBoardGrid grid,
            out LevelBoardSnapshot snapshot,
            out PieceModel piece)
        {
            grid = new GravityBoardGrid(12, 12);
            for (int y = 0; y < 4; y++)
            for (int x = 4; x < 8; x++)
                grid.SetBlocked(new GridCoordinate(x, y));

            piece = new PieceModel(1, new GridCoordinate(0, 0), new GridCoordinate(0, 0), CreateBoxCells(4, 4));
            Assert.That(grid.TryPlace(piece), Is.True);
            snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { piece },
                new List<LevelBoardSnapshotIssue>());
        }

        private static List<GridCoordinate> CreateBoxCells(int width, int height)
        {
            List<GridCoordinate> cells = new List<GridCoordinate>(width * height);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                cells.Add(new GridCoordinate(x, y));
            return cells;
        }

        private sealed class FakeDragRules : IBoardRuleQueries
        {
            public bool CanParticipateInGravity(PieceModel piece) => true;
            public bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor) => true;
            public bool IsLandingSupportedByShredder(IReadOnlyList<PieceModel> pieces, IReadOnlyList<GridCoordinate> targetAnchors) => false;
            public bool CanAdmitToMapExit(PieceModel piece) => false;
            public bool IsInsideShredderLane(int fineColumn) => false;
            public bool IsShredderFineColumnFrozen(int fineColumn) => false;
            public void OnBeforePieceExitMap(PieceModel piece) { }
            public void OnPieceCommittedMapExit(PieceModel piece, PieceState previousState) { }
        }
    }
}
