using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>
    /// Rules of the scene-free board, driven through the same drag, release and
    /// settle resolvers as the game.
    /// </summary>
    public sealed class HeadlessBoardSimulatorTests
    {
        [Test]
        public void PlainBoard_DropsAndExitsEveryFreePiece_ThenIsWon()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("low", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("high", 0, 12));
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(run.ExitOrder(), Is.EqualTo(new[] { "low", "high" }));
            Assert.That(run.Simulator.State.DestroyedPieceCount, Is.EqualTo(2));
            Assert.That(run.Simulator.EvaluateOutcome().IsLogicallyWon, Is.True);
        }

        [Test]
        public void CombinedPair_StaysTogetherWhileAWallHoldsOneMember()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 4);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("low", 0, 0, 1, 2));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("on-wall", 4, 4));
            HeadlessTestLevels.AddWall(level, 1, 0);
            HeadlessTestLevels.AddJoint(level, "low", "on-wall");
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(run.ExitOrder(), Is.Empty);
            Assert.That(run.Simulator.State.Joints.JointCount, Is.EqualTo(1));

            Assert.That(run.TryDrag("low", 8, 0), Is.False, "The wall is also in the way of a sideways drag.");
            Assert.That(run.TryDrag("low", 0, 4), Is.True);
            Assert.That(run.TryDrag("low", 8, 0), Is.True);
            run.Settle();
            Assert.That(run.ExitOrder(), Is.EqualTo(new[] { "low", "on-wall" }));
            Assert.That(run.Simulator.EvaluateOutcome().IsLogicallyWon, Is.True);
        }

        [Test]
        public void Ice_ThawsInsideTheSameCascade_AndLeavesInTurn()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("first", 0, 0));
            PieceDefinition ice = HeadlessTestLevels.CreateBlock("ice", 4, 0);
            ice.frozenMoveCount = 1;
            level.pieces.Add(ice);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("last", 8, 0));
            HeadlessRun run = new HeadlessRun(level);
            Assert.That(run.Simulator.CanBeginDrag(run.Find("ice")), Is.False);

            run.Settle();

            Assert.That(
                run.ExitOrder(),
                Is.EqualTo(new[] { "first", "ice", "last" }),
                "Ice thaws at the exit itself, so the lower id leaves before the last piece.");
        }

        [Test]
        public void Ice_HoldsUntilItsCountIsReached_OnAnyBlockType()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("free", 0, 0));
            PieceDefinition bomb = HeadlessTestLevels.CreateBlock("frozen-bomb", 4, 8);
            bomb.specialBlockType = PieceSpecialBlockType.Bomb;
            bomb.frozenMoveCount = 2;
            level.pieces.Add(bomb);
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(run.ExitOrder(), Is.EqualTo(new[] { "free" }));
            Assert.That(run.Find("frozen-bomb").Anchor, Is.EqualTo(new GridCoordinate(4, 8)), "Frozen pieces do not fall.");
            Assert.That(run.Simulator.CanBeginDrag(run.Find("frozen-bomb")), Is.False);
        }

        [Test]
        public void LockedMember_HoldsItsWholeGroup_AlsoAtTheExit()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("held", 0, 8));
            PieceDefinition ice = HeadlessTestLevels.CreateBlock("ice", 4, 8);
            ice.frozenMoveCount = 5;
            level.pieces.Add(ice);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("at-exit", 8, 0));
            PieceDefinition secondIce = HeadlessTestLevels.CreateBlock("second-ice", 12, 0);
            secondIce.frozenMoveCount = 5;
            level.pieces.Add(secondIce);
            HeadlessTestLevels.AddJoint(level, "held", "ice");
            HeadlessTestLevels.AddJoint(level, "at-exit", "second-ice");
            HeadlessRun run = new HeadlessRun(level);
            Assert.That(run.Simulator.CanBeginDrag(run.Find("held")), Is.False, "One frozen member locks the drag.");

            run.Settle();

            Assert.That(run.ExitOrder(), Is.Empty, "A member never leaves a locked partner behind.");
            Assert.That(run.Find("held").Anchor, Is.EqualTo(new GridCoordinate(0, 8)), "The frozen member holds the group up.");
        }

        [Test]
        public void Lock_OpensOnlyAfterTheCascade_ThenRunsASecondOne()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateSpecial("key", 0, 0, PieceSpecialBlockType.Key));
            level.pieces.Add(HeadlessTestLevels.CreateLock("lock", 4, 0, "key"));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("last", 8, 0));
            HeadlessRun run = new HeadlessRun(level);
            Assert.That(run.Simulator.CanBeginDrag(run.Find("lock")), Is.False);

            run.Settle();

            Assert.That(
                run.ExitOrder(),
                Is.EqualTo(new[] { "key", "last", "lock" }),
                "The Lock waits for the first cascade to finish, unlike ice.");
        }

        [Test]
        public void LockChain_OpensOneLinkPerCascade()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            PieceDefinition lockedScissor = HeadlessTestLevels.CreateSpecial("scissor", 4, 0, PieceSpecialBlockType.Scissor);
            lockedScissor.frozenMoveCount = 1;
            level.pieces.Add(HeadlessTestLevels.CreateLock("lock", 8, 0, "key"));
            level.pieces.Add(lockedScissor);
            level.pieces.Add(HeadlessTestLevels.CreateRope("rope", 0, 4, "scissor"));
            level.pieces.Add(HeadlessTestLevels.CreateSpecial("key", 0, 0, PieceSpecialBlockType.Key));
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(run.ExitOrder(), Is.EqualTo(new[] { "key", "scissor", "lock", "rope" }));
        }

        [Test]
        public void Rope_StaysFixedUntilEveryScissorIsGone()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 5);
            level.pieces.Add(HeadlessTestLevels.CreateSpecial("scissor-a", 0, 0, PieceSpecialBlockType.Scissor));
            level.pieces.Add(HeadlessTestLevels.CreateRope("rope", 4, 8, "scissor-a", "scissor-b"));
            level.pieces.Add(HeadlessTestLevels.CreateSpecial("scissor-b", 8, 4, PieceSpecialBlockType.Scissor));
            HeadlessTestLevels.AddWall(level, 2, 0);
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();
            Assert.That(run.ExitOrder(), Is.EqualTo(new[] { "scissor-a" }));
            Assert.That(run.Find("rope").Anchor, Is.EqualTo(new GridCoordinate(4, 8)));
            Assert.That(run.Simulator.CanBeginDrag(run.Find("rope")), Is.False);

            Assert.That(run.TryDrag("scissor-b", 4, 0), Is.True);
            run.Settle();
            Assert.That(run.ExitOrder(), Is.EqualTo(new[] { "scissor-a", "scissor-b", "rope" }));
        }

        [Test]
        public void Lock_WithoutAKeyOnTheLevel_NeverOpens()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("free", 0, 0));
            level.pieces.Add(HeadlessTestLevels.CreateLock("orphan", 4, 0, "missing"));
            level.pieces.Add(HeadlessTestLevels.CreateLock("unlinked", 8, 0, ""));
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(run.ExitOrder(), Is.EqualTo(new[] { "free", "unlinked" }));
        }

        [Test]
        public void Elevator_OpensWhenItsLastPieceLeaves_AndItsContentTakesTheNextIds()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("blocker", 4, 4));
            HeadlessTestLevels.AddWall(level, 1, 0);
            HeadlessTestLevels.AddElevator(
                level, 1, 1, 1, 2,
                HeadlessTestLevels.CreateBlock("inside-low", 4, 4),
                HeadlessTestLevels.CreateBlock("inside-high", 4, 8));
            HeadlessTestLevels.AddJoint(level, "inside-low", "inside-high");
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();
            Assert.That(run.Find("inside-low"), Is.Null, "A piece still covers the elevator.");
            Assert.That(run.Simulator.State.RevealAreas.HasPendingContent, Is.True);

            Assert.That(run.TryDrag("blocker", 4, 0), Is.True);
            run.Settle();

            Assert.That(run.ExitOrder(), Is.EqualTo(new[] { "blocker" }));
            Assert.That(run.Find("inside-low").Id, Is.EqualTo(1));
            Assert.That(run.Find("inside-high").Id, Is.EqualTo(2));
            Assert.That(run.Simulator.State.Joints.JointCount, Is.EqualTo(1), "Combined content stays combined.");
            Assert.That(run.Simulator.State.RevealAreas.HasPendingContent, Is.False);
            Assert.That(run.Simulator.EvaluateOutcome().IsLogicallyWon, Is.False);
        }

        [Test]
        public void EmptyElevator_OpensBeforeTheFirstFall_AndKeepsOutsidersOutWhileOpening()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("above", 0, 8));
            HeadlessTestLevels.AddElevator(level, 0, 0, 1, 2, HeadlessTestLevels.CreateBlock("inside", 0, 4));
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(run.ExitOrder(), Is.EqualTo(new[] { "inside", "above" }));
            Assert.That(run.Moves.Count, Is.EqualTo(2), "The outsider waits, then falls the whole way in one move.");
            Assert.That(run.Moves[1].FromAnchor.Y, Is.EqualTo(8));
            Assert.That(run.Moves[1].ToAnchor.Y, Is.EqualTo(0));
        }

        [Test]
        public void ElevatorClearedByACascade_StillKeepsOutsidersOutWhileOpening()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("blocker", 0, 4));
            PieceDefinition outsider = HeadlessTestLevels.CreateBlock("outsider", 0, 12);
            outsider.frozenMoveCount = 2;
            level.pieces.Add(outsider);
            PieceDefinition frozenInside = HeadlessTestLevels.CreateBlock("inside-ice", 4, 4);
            frozenInside.frozenMoveCount = 2;
            HeadlessTestLevels.AddElevator(level, 0, 1, 2, 2, HeadlessTestLevels.CreateBlock("inside", 0, 4), frozenInside);
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(
                run.ExitOrder(),
                Is.EqualTo(new[] { "blocker", "inside", "inside-ice", "outsider" }),
                "The outsider thaws with the content but may not pass the opening doors.");
        }

        [Test]
        public void ClosedElevator_LetsPiecesIn_AndCountsThemAsOccupants()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("occupant", 4, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("visitor", 0, 4));
            HeadlessTestLevels.AddWall(level, 0, 0);
            HeadlessTestLevels.AddWall(level, 1, 0);
            HeadlessTestLevels.AddWall(level, 2, 0);
            HeadlessTestLevels.AddElevator(level, 1, 1, 2, 1, HeadlessTestLevels.CreateBlock("inside", 4, 4));
            HeadlessRun run = new HeadlessRun(level);
            run.Settle();

            Assert.That(run.TryDrag("occupant", 4, 0), Is.True);
            Assert.That(run.TryDrag("visitor", 4, 0), Is.True, "A closed elevator does not block entry.");
            run.Settle();
            Assert.That(run.TryDrag("occupant", 4, 0), Is.True);
            run.Settle();

            Assert.That(run.Find("inside"), Is.Null, "The visitor still holds the elevator closed.");
        }

        [Test]
        public void Elevator_OpensDuringTheDragThatClearsIt()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("blocker", 0, 4));
            HeadlessTestLevels.AddWall(level, 0, 0);
            HeadlessTestLevels.AddElevator(level, 0, 1, 1, 1, HeadlessTestLevels.CreateBlock("inside", 0, 4));
            HeadlessRun run = new HeadlessRun(level);
            run.Settle();

            Assert.That(run.TryDrag("blocker", 0, 4), Is.True);
            Assert.That(run.Find("inside"), Is.Not.Null, "The doors open as soon as the held piece is clear.");
            run.Settle();
            Assert.That(run.Find("blocker").Anchor, Is.EqualTo(new GridCoordinate(0, 8)), "It now rests on the content.");
        }

        [Test]
        public void Elevator_WhoseContentDoesNotFit_StaysClosedWithoutPartialContent()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("free", 8, 0));
            HeadlessTestLevels.AddWall(level, 0, 1);
            HeadlessTestLevels.AddElevator(
                level, 0, 0, 1, 2,
                HeadlessTestLevels.CreateBlock("fits", 0, 0),
                HeadlessTestLevels.CreateBlock("in-wall", 0, 4));
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(run.Simulator.State.Snapshot.Pieces.Count, Is.EqualTo(1));
            Assert.That(run.Simulator.State.Snapshot.Grid.GetCellState(new GridCoordinate(0, 0)), Is.EqualTo(GridCellState.Empty));
            Assert.That(run.Simulator.EvaluateOutcome().IsLogicallyWon, Is.False);
        }

        [Test]
        public void Box_ReleasesEachExposedRowInsideTheCascade_AndItsOwnContentCounts()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateSpecial("trigger", 0, 0, PieceSpecialBlockType.Key));
            level.pieces.Add(HeadlessTestLevels.CreateLock("lock", 8, 0, "trigger"));
            HeadlessTestLevels.AddBox(
                level, 2, 1, 1, 1, 2,
                HeadlessTestLevels.CreateBlock("upper", 4, 8),
                HeadlessTestLevels.CreateBlock("lower", 4, 4));
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(
                run.ExitOrder(),
                Is.EqualTo(new[] { "trigger", "lower", "upper", "lock" }),
                "The lower row falls out, counts for its own Box and opens the rest before the Lock opens.");
            Assert.That(run.Simulator.EvaluateOutcome().IsLogicallyWon, Is.True);
        }

        [Test]
        public void ClosedBox_IsASolidObstacle_AndHidesItsContent()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("on-top", 4, 12));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("beside", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("covered", 4, 4));
            HeadlessTestLevels.AddWall(level, 0, 0);
            HeadlessTestLevels.AddBox(level, 1, 1, 0, 1, 2);
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(run.ExitOrder(), Is.Empty);
            Assert.That(run.Find("on-top").Anchor, Is.EqualTo(new GridCoordinate(4, 8)), "It lands on the lid.");
            Assert.That(run.Find("covered").Anchor, Is.EqualTo(new GridCoordinate(4, 4)), "A piece inside the bounds is held.");
            Assert.That(run.Simulator.CanBeginDrag(run.Find("covered")), Is.False);
            Assert.That(run.TryDrag("beside", 4, 0), Is.False, "Nothing enters a closed Box from the side.");
            Assert.That(run.Simulator.EvaluateOutcome().IsLogicallyWon, Is.False);
        }

        [Test]
        public void Box_KeepsCombinedContentHiddenUntilEveryMemberIsExposed()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("trigger", 0, 0));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("second-trigger", 0, 8));
            HeadlessTestLevels.AddWall(level, 0, 1);
            HeadlessTestLevels.AddWall(level, 1, 0);
            HeadlessTestLevels.AddWall(level, 2, 0);
            HeadlessTestLevels.AddBox(
                level, 2, 1, 1, 2, 2,
                HeadlessTestLevels.CreateBlock("pair-low", 4, 4),
                HeadlessTestLevels.CreateBlock("pair-high", 4, 8),
                HeadlessTestLevels.CreateBlock("single", 8, 4));
            HeadlessTestLevels.AddJoint(level, "pair-low", "pair-high");
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(run.ExitOrder(), Is.EqualTo(new[] { "trigger" }));
            Assert.That(run.Find("single"), Is.Not.Null);
            Assert.That(run.Find("pair-low"), Is.Null, "Half of a combined block may not appear alone.");
        }

        [Test]
        public void OpenedBox_HandsOutIdsFromTheBottomRowUp()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("trigger", 0, 0));
            HeadlessTestLevels.AddWall(level, 1, 0);
            HeadlessTestLevels.AddWall(level, 2, 0);
            HeadlessTestLevels.AddBox(
                level, 1, 1, 1, 2, 2,
                HeadlessTestLevels.CreateBlock("top", 4, 8),
                HeadlessTestLevels.CreateBlock("bottom-left", 4, 4),
                HeadlessTestLevels.CreateBlock("bottom-right", 8, 4));
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(run.Find("bottom-left").Id, Is.EqualTo(1));
            Assert.That(run.Find("bottom-right").Id, Is.EqualTo(2));
            Assert.That(run.Find("top").Id, Is.EqualTo(3), "The shutter exposes the top row last.");
        }

        [Test]
        public void ExposedBoxContent_IsDraggableOnlyOnAWall_AndMayGoBackIn()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("trigger", 0, 0));
            HeadlessTestLevels.AddWall(level, 1, 0);
            HeadlessTestLevels.AddWall(level, 2, 0);
            HeadlessTestLevels.AddBox(
                level, 3, 1, 1, 1, 3,
                HeadlessTestLevels.CreateBlock("on-wall", 4, 4),
                HeadlessTestLevels.CreateBlock("hidden", 4, 8));
            HeadlessRun run = new HeadlessRun(level);
            run.Settle();

            Assert.That(run.Find("hidden"), Is.Null);
            Assert.That(run.TryDrag("on-wall", 0, 4), Is.False, "Covered rows stay closed to the content too.");
            Assert.That(run.TryDrag("on-wall", 4, 0), Is.True);
            run.Settle();
            Assert.That(run.TryDrag("on-wall", -4, 0), Is.True, "The opened row is board space again.");
        }

        [Test]
        public void OpenedBoxRows_TakeOtherPieces_ExceptWhereHiddenContentStands()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("trigger", 0, 0));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("beside", 12, 4));
            for (int column = 1; column < 4; column++)
                HeadlessTestLevels.AddWall(level, column, 0);
            HeadlessTestLevels.AddBox(level, 2, 1, 1, 2, 2, HeadlessTestLevels.CreateBlock("tall", 4, 4, 1, 2));
            HeadlessRun run = new HeadlessRun(level);
            run.Settle();

            Assert.That(run.TryDrag("beside", -4, 0), Is.True, "The opened, empty cell takes a piece.");
            run.Settle();
            Assert.That(run.TryDrag("beside", -4, 0), Is.False, "The hidden piece keeps its place.");
            Assert.That(run.TryDrag("beside", 0, 4), Is.False, "The shut row stays closed.");
            Assert.That(run.TryDrag("beside", 4, 0), Is.True, "The piece comes back out.");
        }

        /// <summary>
        /// A piece authored on top of the hidden tall piece's foot keeps the
        /// finished Box shut until it is moved away.
        /// </summary>
        [Test]
        public void FinishedBoxWhoseContentHasNoRoom_OpensAsSoonAsTheRoomIsFree()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 6);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("first", 12, 0));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("second", 12, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("third", 12, 8));
            for (int column = 0; column < 3; column++)
                HeadlessTestLevels.AddWall(level, column, 0);
            PieceDefinition tall = HeadlessTestLevels.CreateBlock("tall", 4, 4, 1, 3);
            for (int y = 0; y < HeadlessTestLevels.Subdivisions; y++)
            for (int x = 0; x < HeadlessTestLevels.Subdivisions; x++)
                tall.cells.Add(new PieceCellDefinition(new UnityEngine.Vector2Int(HeadlessTestLevels.Subdivisions + x, y), PieceCellType.Block));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("on-foot", 8, 4));
            HeadlessTestLevels.AddBox(level, 3, 1, 1, 2, 3, tall);
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(run.ExitOrder(), Is.EqualTo(new[] { "first", "second", "third" }));
            Assert.That(run.Find("on-foot").Anchor, Is.EqualTo(new GridCoordinate(8, 4)), "It stands where the foot belongs.");
            Assert.That(run.Find("tall"), Is.Null);
            Assert.That(run.Simulator.EvaluateOutcome().IsLogicallyWon, Is.False);

            Assert.That(run.TryDrag("on-foot", 4, 0), Is.True);
            run.Settle();
            Assert.That(run.Find("tall"), Is.Not.Null, "The Box tries again once its place is free.");
            Assert.That(run.Find("tall").Anchor, Is.EqualTo(new GridCoordinate(4, 4)), "It appears at its authored place.");
        }

        [Test]
        public void ContentEnteringAfterItsKeyOrCount_StartsFree()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 5);
            level.pieces.Add(HeadlessTestLevels.CreateSpecial("key", 0, 0, PieceSpecialBlockType.Key));
            level.pieces.Add(HeadlessTestLevels.CreateLock("outside-lock", 12, 0, "key"));
            PieceDefinition ice = HeadlessTestLevels.CreateBlock("inside-ice", 8, 4);
            ice.frozenMoveCount = 1;
            HeadlessTestLevels.AddBox(level, 1, 1, 1, 2, 1, HeadlessTestLevels.CreateLock("inside-lock", 4, 4, "key"), ice);
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(
                run.ExitOrder(),
                Is.EqualTo(new[] { "key", "inside-lock", "inside-ice", "outside-lock" }),
                "A Lock revealed after its Key has gone starts open; one already on the board waits.");
        }

        [Test]
        public void ClosedBoxContent_HoldsAnElevatorClosed()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("trigger", 0, 4));
            HeadlessTestLevels.AddWall(level, 0, 0);
            HeadlessTestLevels.AddBox(level, 1, 1, 1, 1, 1, HeadlessTestLevels.CreateBlock("boxed", 4, 4));
            HeadlessTestLevels.AddElevator(level, 1, 1, 1, 1, HeadlessTestLevels.CreateBlock("behind", 4, 4));
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();
            Assert.That(run.Find("behind"), Is.Null);

            Assert.That(run.TryDrag("trigger", 0, 8), Is.True);
            Assert.That(run.TryDrag("trigger", 8, 0), Is.True);
            run.Settle();
            Assert.That(run.ExitOrder(), Is.EqualTo(new[] { "trigger", "boxed", "behind" }));
        }

        [Test]
        public void ZeroTargetBox_IsOpenFromTheStart()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 5);
            HeadlessTestLevels.AddBox(level, 0, 1, 1, 1, 1, HeadlessTestLevels.CreateBlock("inside", 4, 4));
            HeadlessRun run = new HeadlessRun(level);
            Assert.That(run.Find("inside"), Is.Not.Null);
            run.Settle();
            Assert.That(run.Simulator.EvaluateOutcome().IsLogicallyWon, Is.True);
        }

        [Test]
        public void BoxWithFarMorePiecesThanTheBoard_SettlesWithoutHittingTheLimit()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(9, 6);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("trigger", 0, 0));
            List<PieceDefinition> content = new List<PieceDefinition>();
            for (int row = 1; row < 6; row++)
            for (int column = 0; column < 9; column++)
                content.Add(HeadlessTestLevels.CreateBlock($"{column}-{row}", column * 4, row * 4));
            HeadlessTestLevels.AddBox(level, 1, 0, 1, 9, 5, content.ToArray());
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(run.Exits.Count, Is.EqualTo(46));
        }

        [Test]
        public void FrozenShredderSection_HoldsItsColumnsUntilEnoughPiecesLeave()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("frozen-column", 0, 0));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("half-frozen", 4, 0, 2));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("free", 12, 0));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("free-too", 12, 4));
            level.frozenShredderSections.Add(new FrozenShredderSectionDefinition
            {
                startColumn = -1,
                columnCount = 3,
                requiredPieceCount = 2
            });
            HeadlessRun run = new HeadlessRun(level);

            run.Settle();

            Assert.That(
                run.ExitOrder(),
                Is.EqualTo(new[] { "free", "free-too", "frozen-column", "half-frozen" }),
                "One frozen column holds a whole piece; the section thaws inside the cascade.");
        }

        [Test]
        public void PlainCampaignLevels_SettleOnceAndStayAtRest()
        {
            int plainLevels = 0;
            foreach (GravityLevelDefinition level in HeadlessTestLevels.LoadCampaign())
            {
                HeadlessRun run = new HeadlessRun(level);
                if (!IsPlain(run.Simulator.State.Level))
                    continue;

                plainLevels++;
                run.Settle();
                run.AssertConsistent(level.name);
                int moves = run.Moves.Count;
                int exits = run.Exits.Count;
                run.Settle();
                Assert.That(run.Moves.Count, Is.EqualTo(moves), $"{level.name}: a settled board moved again.");
                Assert.That(run.Exits.Count, Is.EqualTo(exits), $"{level.name}: a settled board lost a piece.");
            }

            Assert.That(plainLevels, Is.GreaterThan(15));
        }

        [Test]
        public void EveryCampaignLevel_ReplaysTheSameMoveScriptToTheSameBoard()
        {
            foreach (GravityLevelDefinition level in HeadlessTestLevels.LoadCampaign())
            {
                HeadlessRun first = new HeadlessRun(level);
                HeadlessRun second = new HeadlessRun(level);
                first.PlayScript(level.name, 30);
                second.PlayScript(level.name, 30);
                Assert.That(second.Describe(), Is.EqualTo(first.Describe()), level.name);
            }
        }

        private static bool IsPlain(HeadlessLevelData level)
        {
            if (level.Boxes.Count > 0 || level.Elevators.Count > 0 || level.FrozenSections.Count > 0 || level.LinkCount > 0)
                return false;

            for (int index = 0; index < level.Pieces.Count; index++)
            {
                if (level.Pieces[index].IceCount > 0)
                    return false;
            }

            return true;
        }
    }
}
