using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class PieceJointGraphTests
    {
        [Test]
        public void RemovingOneOfTwoJointsKeepsTheMembersInOneGroup()
        {
            PieceJointGraph graph = CreateGraph(
                new PieceJointGraph.Joint(1, 10, 20, new GridCoordinate(0, 0), new GridCoordinate(1, 0)),
                new PieceJointGraph.Joint(2, 10, 20, new GridCoordinate(0, 1), new GridCoordinate(1, 1)));

            graph.RemoveJointsAtEndpoint(10, new GridCoordinate(0, 0));

            Assert.That(graph.AreInSameGroup(10, 20), Is.True);
            Assert.That(graph.JointCount, Is.EqualTo(1));
        }

        [Test]
        public void RemovingTheLastJointSeparatesTheMembers()
        {
            PieceJointGraph graph = CreateGraph(
                new PieceJointGraph.Joint(1, 10, 20, new GridCoordinate(0, 0), new GridCoordinate(1, 0)));

            graph.RemoveJointsAtEndpoint(10, new GridCoordinate(0, 0));

            Assert.That(graph.AreInSameGroup(10, 20), Is.False);
            List<int> members = new List<int>();
            graph.CollectGroupMembers(10, members);
            Assert.That(members, Is.EqualTo(new[] { 10 }));
        }

        [Test]
        public void RemovingCapturedJointIdSeparatesMembersAfterEndpointIdentityChanges()
        {
            PieceJointGraph graph = CreateGraph(
                new PieceJointGraph.Joint(77, 10, 20, new GridCoordinate(0, 0), new GridCoordinate(1, 0)));

            // Hammer records stable joint ids before it rebuilds the struck
            // piece's topology. The endpoint may be transferred to a fragment
            // in between, but the original edge must still be removable.
            graph.ApplyJointEdits(
                new[] { new PieceJointGraph.Joint(77, 30, 20, new GridCoordinate(0, 0), new GridCoordinate(1, 0)) },
                null);

            Assert.That(graph.RemoveJointsById(new[] { 77 }), Is.EqualTo(1));
            Assert.That(graph.AreInSameGroup(30, 20), Is.False);
            Assert.That(graph.JointCount, Is.EqualTo(0));
        }

        [Test]
        public void JointEditsRebaseByIdWithoutTouchingAnotherEdgeOnTheSameBlock()
        {
            // A hammer edit that moves the anchor up by one block maps the
            // upper endpoint onto the lower endpoint's old local block. The
            // id-based edit must not rewrite the other edge as well.
            PieceJointGraph graph = CreateGraph(
                new PieceJointGraph.Joint(1, 10, 20, new GridCoordinate(0, 0), new GridCoordinate(1, 0)),
                new PieceJointGraph.Joint(2, 10, 20, new GridCoordinate(0, 4), new GridCoordinate(1, 4)));

            graph.ApplyJointEdits(
                new[] { new PieceJointGraph.Joint(2, 10, 20, new GridCoordinate(0, 0), new GridCoordinate(1, 4)) },
                new[] { 1 });

            List<PieceJointGraph.Joint> joints = new List<PieceJointGraph.Joint>();
            graph.CollectJoints(joints);
            Assert.That(joints.Count, Is.EqualTo(1));
            Assert.That(joints[0].Id, Is.EqualTo(2));
            Assert.That(joints[0].BlockA, Is.EqualTo(new GridCoordinate(0, 0)));
            Assert.That(graph.AreInSameGroup(10, 20), Is.True);
        }

        [Test]
        public void RemovingMiddleMemberJointsSplitsAChain()
        {
            PieceJointGraph graph = CreateGraph(
                new PieceJointGraph.Joint(1, 10, 20, new GridCoordinate(0, 0), new GridCoordinate(1, 0)),
                new PieceJointGraph.Joint(2, 20, 30, new GridCoordinate(2, 0), new GridCoordinate(3, 0)));

            graph.RemoveJointsForMember(20);

            Assert.That(graph.AreInSameGroup(10, 20), Is.False);
            Assert.That(graph.AreInSameGroup(20, 30), Is.False);
        }

        [Test]
        public void CycleRemainsConnectedAfterOneJointBreaks()
        {
            PieceJointGraph graph = CreateGraph(
                new PieceJointGraph.Joint(1, 10, 20, new GridCoordinate(0, 0), new GridCoordinate(1, 0)),
                new PieceJointGraph.Joint(2, 20, 30, new GridCoordinate(0, 0), new GridCoordinate(1, 0)),
                new PieceJointGraph.Joint(3, 30, 10, new GridCoordinate(0, 0), new GridCoordinate(1, 0)));

            graph.RemoveJointsAtEndpoint(10, new GridCoordinate(0, 0));

            Assert.That(graph.AreInSameGroup(10, 20), Is.True);
            Assert.That(graph.AreInSameGroup(10, 30), Is.True);
        }

        [Test]
        public void GroupMoveIsAtomicWhenAnyMemberIsBlocked()
        {
            GravityBoardGrid grid = new GravityBoardGrid(5, 3);
            PieceModel first = CreateSingleCellPiece(10, 0, 1);
            PieceModel second = CreateSingleCellPiece(20, 2, 1);
            PieceModel blocker = CreateSingleCellPiece(30, 3, 1);
            Assert.That(grid.TryPlace(first), Is.True);
            Assert.That(grid.TryPlace(second), Is.True);
            Assert.That(grid.TryPlace(blocker), Is.True);

            bool moved = grid.TryMoveGroupIgnoringMembers(
                new[] { first, second },
                new[] { new GridCoordinate(1, 1), new GridCoordinate(3, 1) },
                out _);

            Assert.That(moved, Is.False);
            Assert.That(first.Anchor, Is.EqualTo(new GridCoordinate(0, 1)));
            Assert.That(second.Anchor, Is.EqualTo(new GridCoordinate(2, 1)));
        }

        [Test]
        public void GroupMoveCanEnterAnotherMembersOldCell()
        {
            GravityBoardGrid grid = new GravityBoardGrid(4, 2);
            PieceModel first = CreateSingleCellPiece(10, 0, 1);
            PieceModel second = CreateSingleCellPiece(20, 1, 1);
            Assert.That(grid.TryPlace(first), Is.True);
            Assert.That(grid.TryPlace(second), Is.True);

            bool moved = grid.TryMoveGroupIgnoringMembers(
                new[] { first, second },
                new[] { new GridCoordinate(1, 1), new GridCoordinate(2, 1) },
                out _);

            Assert.That(moved, Is.True);
            Assert.That(first.Anchor, Is.EqualTo(new GridCoordinate(1, 1)));
            Assert.That(second.Anchor, Is.EqualTo(new GridCoordinate(2, 1)));
        }

        [Test]
        public void GroupGravityStopsWhenAnyMemberHasSupport()
        {
            GravityBoardGrid grid = new GravityBoardGrid(4, 4);
            PieceModel first = CreateSingleCellPiece(10, 0, 2);
            PieceModel second = CreateSingleCellPiece(20, 2, 2);
            PieceModel blocker = CreateSingleCellPiece(30, 0, 1);
            Assert.That(grid.TryPlace(first), Is.True);
            Assert.That(grid.TryPlace(second), Is.True);
            Assert.That(grid.TryPlace(blocker), Is.True);

            List<GridCoordinate> targets = new List<GridCoordinate>();

            Assert.That(grid.TryGetGroupFallTarget(new[] { first, second }, targets), Is.False);
            Assert.That(targets, Is.EqualTo(new[] { new GridCoordinate(0, 2), new GridCoordinate(2, 2) }));
        }

        [Test]
        public void JointsChangedFiresOnAddRemoveAndTransfer()
        {
            PieceJointGraph graph = new PieceJointGraph();
            int eventCount = 0;
            graph.JointsChanged += () => eventCount++;

            graph.Configure(
                new[] { 10, 20, 30 },
                new[] { new PieceJointGraph.Joint(1, 10, 20, new GridCoordinate(0, 0), new GridCoordinate(1, 0)) });
            Assert.That(eventCount, Is.EqualTo(1));

            graph.TryAddJoint(new PieceJointGraph.Joint(2, 20, 30, new GridCoordinate(0, 0), new GridCoordinate(0, 1)));
            Assert.That(eventCount, Is.EqualTo(2));

            graph.ApplyJointEdits(
                new[] { new PieceJointGraph.Joint(1, 30, 20, new GridCoordinate(1, 1), new GridCoordinate(1, 0)) },
                null);
            Assert.That(eventCount, Is.EqualTo(3));

            graph.RemoveJointsAtEndpoint(30, new GridCoordinate(1, 1));
            Assert.That(eventCount, Is.EqualTo(4));

            graph.RemoveJointsForMember(20);
            Assert.That(eventCount, Is.EqualTo(5));
        }

        [Test]
        public void GroupGravityUsesTheShortestFreeFallAcrossMembers()
        {
            GravityBoardGrid grid = new GravityBoardGrid(4, 5);
            PieceModel first = CreateSingleCellPiece(10, 0, 3);
            PieceModel second = CreateSingleCellPiece(20, 2, 3);
            PieceModel blocker = CreateSingleCellPiece(30, 2, 0);
            Assert.That(grid.TryPlace(first), Is.True);
            Assert.That(grid.TryPlace(second), Is.True);
            Assert.That(grid.TryPlace(blocker), Is.True);

            List<GridCoordinate> targets = new List<GridCoordinate>();

            Assert.That(grid.TryGetGroupFallTarget(new[] { first, second }, targets), Is.True);
            Assert.That(targets, Is.EqualTo(new[] { new GridCoordinate(0, 1), new GridCoordinate(2, 1) }));
        }

        [Test]
        public void OrdinaryStackCanFallTogetherThroughItsPreviousCells()
        {
            GravityBoardGrid grid = new GravityBoardGrid(2, 6);
            PieceModel lower = CreateSingleCellPiece(10, 0, 3);
            PieceModel upper = CreateSingleCellPiece(20, 0, 4);
            Assert.That(grid.TryPlace(lower), Is.True);
            Assert.That(grid.TryPlace(upper), Is.True);
            var members = new[] { lower, upper };
            var targets = new List<GridCoordinate>();

            Assert.That(grid.TryGetGroupFallTarget(members, targets), Is.True);
            Assert.That(targets, Is.EqualTo(new[] { new GridCoordinate(0, 0), new GridCoordinate(0, 1) }));
            Assert.That(grid.TryMoveGroupIgnoringMembers(members, targets, out _), Is.True);
            Assert.That(upper.Anchor.Y - lower.Anchor.Y, Is.EqualTo(1));
        }

        [Test]
        public void TemporaryGroupDoesNotMoveThroughIndependentSupport()
        {
            GravityBoardGrid grid = new GravityBoardGrid(3, 5);
            PieceModel lower = CreateSingleCellPiece(10, 0, 3);
            PieceModel other = CreateSingleCellPiece(20, 1, 3);
            PieceModel support = CreateSingleCellPiece(30, 1, 2);
            Assert.That(grid.TryPlace(lower), Is.True);
            Assert.That(grid.TryPlace(other), Is.True);
            Assert.That(grid.TryPlace(support), Is.True);
            var targets = new List<GridCoordinate>();

            Assert.That(grid.TryGetGroupFallTarget(new[] { lower, other }, targets), Is.False);
            Assert.That(grid.TryGetFallTarget(lower, out GridCoordinate lowerTarget), Is.True);
            Assert.That(lowerTarget, Is.EqualTo(new GridCoordinate(0, 0)));
        }

        private static PieceJointGraph CreateGraph(params PieceJointGraph.Joint[] joints)
        {
            PieceJointGraph graph = new PieceJointGraph();
            graph.Configure(new[] { 10, 20, 30 }, joints);
            return graph;
        }

        private static PieceModel CreateSingleCellPiece(int id, int x, int y)
        {
            return new PieceModel(
                id,
                new GridCoordinate(x, y),
                default,
                new List<GridCoordinate> { new GridCoordinate(0, 0) });
        }
    }
}
