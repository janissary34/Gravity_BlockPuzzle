using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.Simulation.Solver;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>Copying, restoring and comparing resting boards for the search.</summary>
    public sealed class HeadlessSolverStateTests
    {
        [Test]
        public void Restore_BringsBackAnEarlierBoard_AfterPiecesLeft()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 5);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("stays", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("moves", 0, 8));
            HeadlessTestLevels.AddWall(level, 0, 0);
            SolverBoard board = CreateBoard(level);
            HeadlessRun run = new HeadlessRun(board.Simulator);
            run.Settle();
            SolverState opening = board.Capture();

            Assert.That(run.TryDrag("moves", 4, 0), Is.True);
            run.Settle();
            SolverState later = board.Capture();
            Assert.That(later, Is.Not.EqualTo(opening));
            Assert.That(board.Simulator.State.DestroyedPieceCount, Is.EqualTo(1));

            board.Restore(opening);

            Assert.That(board.Capture(), Is.EqualTo(opening));
            Assert.That(board.Capture().Hash, Is.EqualTo(opening.Hash));
            Assert.That(board.Simulator.State.DestroyedPieceCount, Is.EqualTo(0));
            Assert.That(run.Find("moves").Anchor, Is.EqualTo(new GridCoordinate(0, 8)));
            run.AssertConsistent("restored");

            board.Restore(later);
            Assert.That(board.Capture(), Is.EqualTo(later));
            Assert.That(run.Find("moves"), Is.Null, "An exited piece needs no model any more.");
        }

        [Test]
        public void OrderOfIndependentMoves_GivesEqualStates()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(6, 4);
            for (int column = 0; column < 6; column++)
                HeadlessTestLevels.AddWall(level, column, 0);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("left", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("right", 20, 4));

            SolverState first = PlayAndCapture(level, ("left", 4), ("right", -4));
            SolverState second = PlayAndCapture(level, ("right", -4), ("left", 4));
            SolverState other = PlayAndCapture(level, ("right", -4));

            Assert.That(first, Is.EqualTo(second));
            Assert.That(first.GetHashCode(), Is.EqualTo(second.GetHashCode()));
            Assert.That(first, Is.Not.EqualTo(other));
        }

        [Test]
        public void Restore_KeepsReleasedLinksAndBoxCounters_OnABoardThatNeverSawTheExits()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(5, 5);
            level.pieces.Add(HeadlessTestLevels.CreateSpecial("key", 0, 0, PieceSpecialBlockType.Key));
            level.pieces.Add(HeadlessTestLevels.CreateLock("lock", 4, 4, "key"));
            HeadlessTestLevels.AddWall(level, 1, 0);
            HeadlessTestLevels.AddWall(level, 3, 0);
            HeadlessTestLevels.AddBox(level, 2, 3, 1, 1, 1, HeadlessTestLevels.CreateBlock("boxed", 12, 4));
            SolverBoard first = CreateBoard(level);
            HeadlessRun firstRun = new HeadlessRun(first.Simulator);
            firstRun.Settle();
            Assert.That(firstRun.ExitOrder(), Is.EqualTo(new[] { "key" }));

            SolverBoard second = CreateBoard(level);
            HeadlessRun secondRun = new HeadlessRun(second.Simulator);
            second.Restore(first.Capture());

            Assert.That(secondRun.TryDrag("lock", 4, 0), Is.True, "The key has already opened the lock.");
            secondRun.Settle();
            Assert.That(secondRun.ExitOrder(), Is.EqualTo(new[] { "lock" }));
            Assert.That(secondRun.Find("boxed"), Is.Not.Null, "The second exit completes the Box.");
        }

        /// <summary>
        /// A search only sees restored boards, so a game handed from one board
        /// to another before every move must play exactly like an untouched one.
        /// The receiving board last held an older position, so anything that
        /// Restore forgets shows up. Covers every mechanic the campaign uses.
        /// </summary>
        [Test]
        public void EveryCampaignLevel_PlaysTheSame_WhenRestoredBeforeEveryMove()
        {
            int exits = 0;
            foreach (GravityLevelDefinition level in HeadlessTestLevels.LoadCampaign())
            {
                HeadlessLevelData data = HeadlessLevelDataBuilder.Build(level);
                SolverBoard plain = new SolverBoard(data);
                SolverBoard restored = new SolverBoard(data);
                SolverBoard spare = new SolverBoard(data);
                HeadlessRun plainRun = new HeadlessRun(plain.Simulator);
                HeadlessRun restoredRun = new HeadlessRun(restored.Simulator);
                HeadlessRun spareRun = new HeadlessRun(spare.Simulator);
                plainRun.Settle();
                restoredRun.Settle();
                HeadlessMoveScript script = new HeadlessMoveScript(5);
                for (int move = 0; move < 40; move++)
                {
                    HeadlessMove next = script.Next(plain.Simulator.State.Snapshot, data.Subdivisions);
                    if (!next.Piece.IsOnBoard)
                        continue;

                    SolverState before = restored.Capture();
                    spare.Restore(before);
                    (restored, spare) = (spare, restored);
                    (restoredRun, spareRun) = (spareRun, restoredRun);
                    Assert.That(restored.Capture(), Is.EqualTo(before), $"{level.name} move {move}");
                    int slot = plain.Simulator.State.GetSlot(next.Piece.Id);
                    PieceModel twin = FindSlot(restored, slot);

                    bool moved = plainRun.TryDrag(next.Piece, next.FineX, next.FineY);
                    Assert.That(
                        restoredRun.TryDrag(twin, next.FineX, next.FineY),
                        Is.EqualTo(moved),
                        $"{level.name} move {move}");
                    plainRun.Settle();
                    restoredRun.Settle();
                    Assert.That(restored.Capture(), Is.EqualTo(plain.Capture()), $"{level.name} move {move}");
                    Assert.That(
                        restored.Simulator.State.Joints.JointCount,
                        Is.EqualTo(plain.Simulator.State.Joints.JointCount),
                        $"{level.name} move {move}");
                    Assert.That(
                        restored.Simulator.EvaluateOutcome().IsLogicallyWon,
                        Is.EqualTo(plain.Simulator.EvaluateOutcome().IsLogicallyWon));
                    restoredRun.AssertConsistent($"{level.name} move {move}");
                }

                exits += plainRun.Exits.Count;
            }

            Assert.That(exits, Is.GreaterThan(50), "The scripts must reach the exit rules.");
        }

        private static PieceModel FindSlot(SolverBoard board, int slot)
        {
            foreach (PieceModel piece in board.Simulator.State.Snapshot.Pieces)
            {
                if (board.Simulator.State.GetSlot(piece.Id) == slot)
                    return piece;
            }

            return null;
        }

        private static SolverBoard CreateBoard(GravityLevelDefinition level)
        {
            return new SolverBoard(HeadlessLevelDataBuilder.Build(level));
        }

        private static SolverState PlayAndCapture(
            GravityLevelDefinition level,
            params (string Piece, int FineX)[] moves)
        {
            SolverBoard board = CreateBoard(level);
            HeadlessRun run = new HeadlessRun(board.Simulator);
            run.Settle();
            foreach ((string piece, int fineX) in moves)
            {
                Assert.That(run.TryDrag(piece, fineX, 0), Is.True, piece);
                run.Settle();
            }

            return board.Capture();
        }
    }
}
