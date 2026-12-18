using System.Collections.Generic;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class FallVisualFloorPlannerTests
    {
        private const float None = float.NegativeInfinity;

        // A 1-high piece: pivot centre is .5 above the bottom.
        private static FallVisualBody Piece(int group, bool falling, float minY, float targetMinY, float speed = 0f, float offBoardTop = None)
        {
            return new FallVisualBody
            {
                GroupId = group,
                IsFalling = falling,
                MinY = minY,
                MaxY = minY + 1f,
                CenterY = minY + .5f,
                TargetCenterY = targetMinY + .5f,
                Speed = speed,
                OffBoardTopY = offBoardTop,
            };
        }

        [Test]
        public void FallingPiece_NeverPassesThroughHeldPieceBelow()
        {
            // A held piece shows at 3..4 above an off-board body (its committed cell is 1..2). The upper
            // piece falls toward the committed cell just above it (2..3) and must stop on the held visual.
            List<FallVisualBody> bodies = new List<FallVisualBody>
            {
                Piece(1, falling: false, minY: 3f, targetMinY: 1f),
                Piece(2, falling: true, minY: 6f, targetMinY: 2f, speed: 4f),
            };

            List<FallVisualFloor> floors = Plan(bodies);

            Assert.That(floors[0].HasFloor, Is.False);
            Assert.That(floors[1].HasFloor, Is.True);
            Assert.That(floors[1].CenterY, Is.EqualTo(4.5f));
        }

        [Test]
        public void FallingPiece_OverNonSharedColumn_GetsNoFloor()
        {
            List<FallVisualBody> bodies = new List<FallVisualBody>
            {
                Piece(1, false, 2f, 2f),
                Piece(2, true, 6f, 3f, 4f),
            };

            List<FallVisualFloor> floors = Plan(bodies, shareAll: false);

            Assert.That(floors[1].HasFloor, Is.False);
        }

        [Test]
        public void UncappedFasterLowerFall_DoesNotFloorThePieceAboveIt()
        {
            List<FallVisualBody> bodies = new List<FallVisualBody>
            {
                Piece(1, true, 2f, 0f, speed: 5f),
                Piece(2, true, 6f, 1f, speed: 5f),
            };

            List<FallVisualFloor> floors = Plan(bodies);

            Assert.That(floors[0].HasFloor, Is.False);
            Assert.That(floors[1].HasFloor, Is.False);
        }

        [Test]
        public void SlowerLowerFall_FloorsThePieceAboveIt()
        {
            List<FallVisualBody> bodies = new List<FallVisualBody>
            {
                Piece(1, true, 2f, 0f, speed: 2f),
                Piece(2, true, 4f, 1f, speed: 5f),
            };

            List<FallVisualFloor> floors = Plan(bodies);

            Assert.That(floors[1].HasFloor, Is.True);
            Assert.That(floors[1].CenterY, Is.EqualTo(3.5f));
        }

        [Test]
        public void ThreeStackedFalls_CascadeFromTheClampedBottomUp()
        {
            // The bottom piece sits below an off-board body's top (3) and is lifted to 3..4; the two
            // above stack on it in the same pass, each on the lifted extent of the piece below.
            List<FallVisualBody> bodies = new List<FallVisualBody>
            {
                Piece(3, true, 4f, 2f, speed: 6f),
                Piece(1, true, 2f, 0f, speed: 6f, offBoardTop: 3f),
                Piece(2, true, 3f, 1f, speed: 6f),
            };

            List<FallVisualFloor> floors = Plan(bodies);

            Assert.That(floors[1].CenterY, Is.EqualTo(3.5f));
            Assert.That(floors[2].CenterY, Is.EqualTo(4.5f));
            Assert.That(floors[0].CenterY, Is.EqualTo(5.5f));
        }

        [Test]
        public void CombinedMembers_ShareOneRigidOffset_InsteadOfFlooringEachOther()
        {
            // Lower member (group 7) is held up by an off-board body: committed target 0..1, floor lifts it to 3..4.
            // The upper member (same group, committed target 1..2) must keep the same offset: floor centre 4.5.
            List<FallVisualBody> bodies = new List<FallVisualBody>
            {
                Piece(7, true, 5f, 0f, speed: 6f, offBoardTop: 3f),
                Piece(7, true, 6f, 1f, speed: 6f),
            };

            List<FallVisualFloor> floors = Plan(bodies);

            Assert.That(floors[0].HasFloor, Is.True);
            Assert.That(floors[0].CenterY, Is.EqualTo(3.5f));
            Assert.That(floors[1].HasFloor, Is.True);
            Assert.That(floors[1].CenterY, Is.EqualTo(4.5f));
        }

        [Test]
        public void CombinedMembers_WithoutAnyConstraint_GetNoFloor()
        {
            List<FallVisualBody> bodies = new List<FallVisualBody>
            {
                Piece(7, true, 5f, 0f, speed: 6f),
                Piece(7, true, 6f, 1f, speed: 6f),
            };

            List<FallVisualFloor> floors = Plan(bodies);

            Assert.That(floors[0].HasFloor, Is.False);
            Assert.That(floors[1].HasFloor, Is.False);
        }

        [Test]
        public void FloorBelowTheCommittedTarget_IsDropped()
        {
            // The lower visual tops out at 4 while the committed spot starts at 2: clamp.
            List<FallVisualBody> bodies = new List<FallVisualBody>
            {
                Piece(1, false, 3f, 3f),
                Piece(2, true, 8f, 2f, 4f),
            };

            List<FallVisualFloor> floors = Plan(bodies);

            Assert.That(floors[1].HasFloor, Is.True);

            // The lower visual tops out at 2, exactly the committed spot: nothing to hold back.
            bodies[0] = Piece(1, false, 1f, 1f);
            floors = Plan(bodies);
            Assert.That(floors[1].HasFloor, Is.False);
        }

        private static List<FallVisualFloor> Plan(List<FallVisualBody> bodies, bool shareAll = true)
        {
            FallVisualFloorPlanner planner = new FallVisualFloorPlanner();
            List<FallVisualFloor> floors = new List<FallVisualFloor>();
            planner.Plan(bodies, new FakeColumns(shareAll), floors);
            return floors;
        }

        private sealed class FakeColumns : IFallColumnOverlap
        {
            private readonly bool shareAll;
            public FakeColumns(bool shareAll) { this.shareAll = shareAll; }
            public bool SharesColumn(int bodyIndexA, int bodyIndexB) => shareAll;
        }
    }
}
