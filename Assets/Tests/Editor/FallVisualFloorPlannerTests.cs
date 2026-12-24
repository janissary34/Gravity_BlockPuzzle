using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class FallVisualFloorPlannerTests
    {
        private const float None = float.NegativeInfinity;
        private const float FineCell = .5f;

        // A 1-high piece: pivot centre is .5 above the bottom.
        private static FallVisualBody Piece(int group, bool falling, float minY, float targetMinY, float speed = 0f, float offBoardTop = None)
        {
            return new FallVisualBody
            {
                GroupId = group,
                IsFalling = falling,
                CenterY = minY + .5f,
                TargetCenterY = targetMinY + .5f,
                Speed = speed,
                OffBoardLift = offBoardTop - targetMinY,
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
                Piece(1, false, 3f, 1f),
                Piece(2, true, 8f, 2f, 4f),
            };

            List<FallVisualFloor> floors = Plan(bodies);

            Assert.That(floors[1].HasFloor, Is.True);

            // The lower visual tops out at 2, exactly the committed spot: nothing to hold back.
            bodies[0] = Piece(1, false, 1f, 1f);
            floors = Plan(bodies);
            Assert.That(floors[1].HasFloor, Is.False);
        }

        [Test]
        public void HookedPiece_LowerInTheSharedColumn_IsNeverLiftedOntoTheUpperOne()
        {
            // Both shapes span the same two rows and hook into each other: the lower one
            // fills column 0 and the bottom of column 1, the upper one the top of column 1
            // and column 2. The upper fall is one frame ahead, so its extents are lower.
            PieceModel lower = Model(1, (0, 0), (0, 1), (1, 0));
            PieceModel upper = Model(2, (1, 1), (2, 0), (2, 1));
            List<FallVisualBody> bodies = new List<FallVisualBody>
            {
                Falling(1, centerY: 4f, targetY: 2f, speed: 4f),
                Falling(2, centerY: 3.9f, targetY: 2f, speed: 4.2f),
            };

            List<FallVisualFloor> floors = Plan(bodies, new ModelOrder(lower, upper));

            Assert.That(floors[0].HasFloor, Is.False, "The lower piece must not jump above the upper one.");
            Assert.That(floors[1].CenterY, Is.EqualTo(4f).Within(.0001f), "The upper piece waits flush on the lower one.");
        }

        [Test]
        public void HookedPiece_HeldOffBoard_LiftsTheUpperOneByTheSameAmountOnly()
        {
            PieceModel lower = Model(1, (0, 0), (0, 1), (1, 0));
            PieceModel upper = Model(2, (1, 1), (2, 0), (2, 1));
            FallVisualBody held = Falling(1, centerY: 2.3f, targetY: 2f, speed: 4f);
            held.OffBoardLift = .75f;
            List<FallVisualBody> bodies = new List<FallVisualBody>
            {
                Falling(2, centerY: 2.3f, targetY: 2f, speed: 4f),
                held,
            };

            List<FallVisualFloor> floors = Plan(bodies, new ModelOrder(upper, lower));

            Assert.That(floors[1].CenterY, Is.EqualTo(2.75f).Within(.0001f));
            Assert.That(floors[0].CenterY, Is.EqualTo(2.75f).Within(.0001f));
        }

        [Test]
        public void Floor_TellsAnOffBoardHoldFromABoardVisual()
        {
            List<FallVisualBody> bodies = new List<FallVisualBody>
            {
                Piece(1, true, 2f, 0f, speed: 6f, offBoardTop: 1f),
                Piece(2, true, 3f, 1f, speed: 6f),
            };

            List<FallVisualFloor> floors = Plan(bodies);

            Assert.That(floors[0].IsOffBoard, Is.True);
            Assert.That(floors[1].HasFloor, Is.True);
            Assert.That(floors[1].IsOffBoard, Is.False);
        }

        [Test]
        public void PiecesHookedIntoEachOther_NeverHoldEachOtherForever()
        {
            // Each one has a cell above the other. Both still show above their landings, so if
            // both waited for the other neither would ever land.
            PieceModel hook = Model(1, (0, 0), (0, 1), (0, 2), (1, 0), (1, 2));
            PieceModel arm = Model(2, (1, 1), (2, 1));
            List<FallVisualBody> bodies = new List<FallVisualBody>
            {
                Falling(1, centerY: 2.6f, targetY: 2f, speed: 5f),
                Falling(2, centerY: 2.6f, targetY: 2f, speed: 4f),
            };

            List<FallVisualFloor> floors = Plan(bodies, new ModelOrder(hook, arm));

            Assert.That(floors[0].HasFloor && floors[1].HasFloor, Is.False);
        }

        [Test]
        public void ColumnOrder_MeasuresTheNearestCellsOfASharedColumn()
        {
            PieceModel lower = Model(1, (0, 0), (0, 1), (1, 0));
            PieceModel upper = Model(2, (1, 3), (2, 0), (2, 1), (2, 2), (2, 3));

            Assert.That(CommittedColumnOrder.TryGetFreeRows(upper, lower, out int freeRows), Is.True);
            Assert.That(freeRows, Is.EqualTo(2));
            Assert.That(CommittedColumnOrder.TryGetFreeRows(lower, upper, out _), Is.False);
            Assert.That(CommittedColumnOrder.TryGetFreeRows(upper, Model(3, (5, 0)), out _), Is.False);
        }

        private static FallVisualBody Falling(int group, float centerY, float targetY, float speed)
        {
            return new FallVisualBody
            {
                GroupId = group,
                IsFalling = true,
                CenterY = centerY,
                TargetCenterY = targetY,
                Speed = speed,
                OffBoardLift = None,
            };
        }

        private static PieceModel Model(int id, params (int x, int y)[] cells)
        {
            List<GridCoordinate> coordinates = new List<GridCoordinate>();
            foreach ((int x, int y) in cells)
                coordinates.Add(new GridCoordinate(x, y));
            return new PieceModel(id, new GridCoordinate(0, 0), new GridCoordinate(0, 0), coordinates);
        }

        private static List<FallVisualFloor> Plan(List<FallVisualBody> bodies, bool shareAll = true)
        {
            return Plan(bodies, new SimpleStack(bodies, shareAll));
        }

        private static List<FallVisualFloor> Plan(List<FallVisualBody> bodies, IFallStackOrder stackOrder)
        {
            FallVisualFloorPlanner planner = new FallVisualFloorPlanner();
            List<FallVisualFloor> floors = new List<FallVisualFloor>();
            planner.Plan(bodies, stackOrder, floors);
            return floors;
        }

        /// <summary>1-high pieces in one column, stacked by their committed landings.</summary>
        private sealed class SimpleStack : IFallStackOrder
        {
            private readonly List<FallVisualBody> bodies;
            private readonly bool shareAll;

            public SimpleStack(List<FallVisualBody> bodies, bool shareAll)
            {
                this.bodies = bodies;
                this.shareAll = shareAll;
            }

            public bool TryGetGapAbove(int upperIndex, int lowerIndex, out float gap)
            {
                gap = bodies[upperIndex].TargetCenterY - bodies[lowerIndex].TargetCenterY - 1f;
                return shareAll && gap >= 0f;
            }
        }

        private sealed class ModelOrder : IFallStackOrder
        {
            private readonly PieceModel[] models;

            public ModelOrder(params PieceModel[] models) { this.models = models; }

            public bool TryGetGapAbove(int upperIndex, int lowerIndex, out float gap)
            {
                bool isAbove = CommittedColumnOrder.TryGetFreeRows(models[upperIndex], models[lowerIndex], out int rows);
                gap = isAbove ? rows * FineCell : 0f;
                return isAbove;
            }
        }
    }
}
