using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.Simulation.Solver;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>What the solver reports, and that every reported solution really wins.</summary>
    public sealed class HeadlessLevelSolverTests
    {
        private static readonly SolverOptions GuidedOnly = new SolverOptions
        {
            MaxShortestFirstBoards = 1,
            MaxGuidedBoards = 20000
        };

        [Test]
        public void ShortestSolution_IsFound_AndWins()
        {
            // Three shelves over one open column: each piece needs its own drag.
            GravityLevelDefinition level = CreateShelf(4);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("a", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("b", 4, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("c", 8, 4));

            SolveReport report = SolveAndReplay(level);

            Assert.That(report.Method, Is.EqualTo(SolveMethod.ShortestFirst));
            Assert.That(report.Moves.Count, Is.EqualTo(3));
            Assert.That(report.DependsOnIceOrBoxTiming, Is.False);
            Assert.That(report.AverageBranching, Is.GreaterThan(0f));
        }

        [Test]
        public void LevelThatEmptiesItself_NeedsNoMove()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 4);
            PieceDefinition bomb = HeadlessTestLevels.CreateSpecial("bomb", 0, 4, PieceSpecialBlockType.Bomb);
            bomb.bombTimerSeconds = 30;
            level.pieces.Add(bomb);

            SolveReport report = SolveAndReplay(level);

            Assert.That(report.Moves, Is.Empty);
            Assert.That(report.BombExits.Single().MoveNumber, Is.EqualTo(0));
        }

        [Test]
        public void EveryMechanic_IsSolved()
        {
            GravityLevelDefinition level = CreateShelf(6);
            level.pieces.Add(HeadlessTestLevels.CreateSpecial("key", 0, 4, PieceSpecialBlockType.Key));
            level.pieces.Add(HeadlessTestLevels.CreateLock("lock", 4, 4, "key"));
            AssertSolvedBothWays(level, 2, "lock");

            level = CreateShelf(6);
            level.pieces.Add(HeadlessTestLevels.CreateSpecial("scissor", 0, 4, PieceSpecialBlockType.Scissor));
            level.pieces.Add(HeadlessTestLevels.CreateRope("rope", 4, 4, "scissor"));
            AssertSolvedBothWays(level, 2, "rope");

            level = CreateShelf(6);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("free", 0, 4));
            HeadlessTestLevels.AddBox(level, 1, 2, 1, 1, 1, HeadlessTestLevels.CreateBlock("boxed", 8, 4));
            AssertSolvedBothWays(level, 2, "box");

            level = CreateShelf(6);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("cover", 8, 4));
            HeadlessTestLevels.AddElevator(level, 2, 1, 1, 1, HeadlessTestLevels.CreateBlock("lifted", 8, 4));
            AssertSolvedBothWays(level, 2, "elevator");

            level = CreateShelf(6);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("low", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("high", 0, 8));
            HeadlessTestLevels.AddJoint(level, "low", "high");
            AssertSolvedBothWays(level, 1, "combined");

            level = CreateShelf(6);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("warm", 0, 4));
            PieceDefinition ice = HeadlessTestLevels.CreateBlock("ice", 4, 4);
            ice.frozenMoveCount = 1;
            level.pieces.Add(ice);
            AssertSolvedBothWays(level, 2, "ice");
        }

        [Test]
        public void BombExit_ReportsTheMoveItLeavesWith()
        {
            GravityLevelDefinition level = CreateShelf(4);
            PieceDefinition bomb = HeadlessTestLevels.CreateSpecial("bomb", 4, 4, PieceSpecialBlockType.Bomb);
            bomb.bombTimerSeconds = 25;
            level.pieces.Add(bomb);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("other", 8, 4));

            SolveReport report = SolveAndReplay(level);

            BombExit exit = report.BombExits.Single();
            Assert.That(exit.PieceSlot, Is.EqualTo(0));
            Assert.That(exit.Seconds, Is.EqualTo(25f));
            Assert.That(exit.MoveNumber, Is.InRange(1, 2));
        }

        [Test]
        public void HiddenOrFrozenBomb_CountsOnlyFromWhenItStartsTicking()
        {
            // The game pauses a bomb inside ice, a Box or an Elevator.
            GravityLevelDefinition level = CreateShelf(6);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("a", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("b", 4, 4));
            PieceDefinition bomb = HeadlessTestLevels.CreateSpecial("bomb", 8, 4, PieceSpecialBlockType.Bomb);
            bomb.bombTimerSeconds = 9;
            bomb.frozenMoveCount = 2;
            level.pieces.Add(bomb);

            BombExit exit = SolveAndReplay(level).BombExits.Single();

            Assert.That(exit.MoveNumber, Is.EqualTo(3));
            Assert.That(exit.MovesWhileTicking, Is.EqualTo(1));
        }

        [Test]
        public void ImpossibleLevel_IsReportedOnlyAfterEveryBoardWasTried()
        {
            GravityLevelDefinition level = CreateShelf(4);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("free", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateLock("no-key", 4, 4, "missing"));

            SolveReport report = Solve(level);

            Assert.That(report.Status, Is.EqualTo(SolveStatus.UnsolvableExhausted));
            Assert.That(report.Moves, Is.Empty);
            Assert.That(report.ExpandedCount, Is.EqualTo(report.VisitedCount));
        }

        [Test]
        public void PieceTheWallsNeverLetOut_IsNamed()
        {
            GravityLevelDefinition level = CreateShelf(4);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("free", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("too-wide", 0, 8, 2));

            SolveReport report = Solve(level);

            Assert.That(report.Status, Is.EqualTo(SolveStatus.UnsolvableTrappedPiece));
            Assert.That(report.TrappedSlots, Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void CombinedBlock_IsTrapped_WhenOnlyOneMemberFitsTheWayOut()
        {
            // "foot" reaches the shredder, but the shelf always holds "arm" up.
            GravityLevelDefinition level = CreateShelf(4);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("arm", 4, 8));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("foot", 8, 4, 1, 2));
            HeadlessTestLevels.AddJoint(level, "arm", "foot");

            SolveReport report = Solve(level);

            Assert.That(report.Status, Is.EqualTo(SolveStatus.UnsolvableTrappedPiece));
            Assert.That(report.TrappedSlots, Is.EqualTo(new[] { 0, 1 }));
        }

        [Test]
        public void SmallBudget_SaysNothingAboutTheLevel()
        {
            GravityLevelDefinition level = CreateShelf(6);
            for (int column = 0; column < 4; column++)
                level.pieces.Add(HeadlessTestLevels.CreateBlock($"piece-{column}", column * 4, 4));

            SolveReport report = Solve(level, new SolverOptions { MaxShortestFirstBoards = 2, MaxGuidedBoards = 2 });

            Assert.That(report.Status, Is.EqualTo(SolveStatus.BudgetExceeded));
        }

        [Test]
        public void UnplayableData_IsInvalid()
        {
            GravityLevelDefinition overlapping = HeadlessTestLevels.CreateLevel(3, 3);
            overlapping.pieces.Add(HeadlessTestLevels.CreateBlock("one", 0, 4));
            overlapping.pieces.Add(HeadlessTestLevels.CreateBlock("two", 0, 4));

            Assert.That(LevelSolver.Solve(null).Status, Is.EqualTo(SolveStatus.InvalidLevel));
            Assert.That(Solve(HeadlessTestLevels.CreateLevel(3, 3)).Status, Is.EqualTo(SolveStatus.InvalidLevel));
            Assert.That(Solve(overlapping).Status, Is.EqualTo(SolveStatus.InvalidLevel));
            Assert.That(Solve(overlapping).Detail, Is.Not.Empty);
        }

        [Test]
        public void CancelledSearch_StopsWithoutAnAnswer()
        {
            GravityLevelDefinition level = CreateShelf(4);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("a", 0, 4));
            using (CancellationTokenSource source = new CancellationTokenSource())
            {
                source.Cancel();
                SolveReport report = LevelSolver.Solve(HeadlessLevelDataBuilder.Build(level), null, source.Token);
                Assert.That(report.Status, Is.EqualTo(SolveStatus.Cancelled));
            }
        }

        /// <summary>Real levels that solve quickly; the guided answer may only be longer.</summary>
        [TestCase("Level8", 4)]
        [TestCase("Level52", 10)]
        [TestCase("Level65", 6)]
        [TestCase("Level81", 9)]
        public void CampaignLevel_IsSolvedTheSameWayEveryTime(string levelName, int shortest)
        {
            GravityLevelDefinition level = HeadlessTestLevels.LoadCampaign().First(candidate => candidate.name == levelName);

            SolveReport first = SolveAndReplay(level);
            SolveReport second = SolveAndReplay(level);
            SolveReport guided = SolveAndReplay(level, GuidedOnly);

            Assert.That(first.Moves.Count, Is.EqualTo(shortest));
            Assert.That(Describe(second), Is.EqualTo(Describe(first)));
            Assert.That(guided.Method, Is.EqualTo(SolveMethod.Guided));
            Assert.That(guided.Moves.Count, Is.GreaterThanOrEqualTo(shortest));
        }

        /// <summary>A walled floor with one open column at the right end.</summary>
        private static GravityLevelDefinition CreateShelf(int columns)
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(columns, 3);
            for (int column = 0; column < columns - 1; column++)
                HeadlessTestLevels.AddWall(level, column, 0);
            return level;
        }

        private static void AssertSolvedBothWays(GravityLevelDefinition level, int shortest, string label)
        {
            Assert.That(SolveAndReplay(level).Moves.Count, Is.EqualTo(shortest), label);
            Assert.That(SolveAndReplay(level, GuidedOnly).Moves.Count, Is.GreaterThanOrEqualTo(shortest), label);
        }

        private static SolveReport Solve(GravityLevelDefinition level, SolverOptions options = null)
        {
            return LevelSolver.Solve(HeadlessLevelDataBuilder.Build(level), options);
        }

        /// <summary>Solves, then plays the moves with the test driver, which knows nothing about the solver.</summary>
        private static SolveReport SolveAndReplay(GravityLevelDefinition level, SolverOptions options = null)
        {
            SolveReport report = Solve(level, options);
            Assert.That(report.Status, Is.EqualTo(SolveStatus.Solved), level.name);

            HeadlessRun run = new HeadlessRun(level);
            run.Settle();
            foreach (SolverMove move in report.Moves)
            {
                string piece = run.Simulator.State.Level.Pieces[move.PieceSlot].Name;
                Assert.That(run.TryBeginDrag(run.FindSlot(move.PieceSlot)), Is.True, $"{level.name}: {piece}");
                foreach (GridCoordinate step in move.Path)
                    run.StepDrag(step.X, step.Y);
                run.ReleaseDrag();
                run.Settle();
            }

            Assert.That(run.Simulator.EvaluateOutcome().IsLogicallyWon, Is.True, $"{level.name}: the solution must win.");
            return report;
        }

        private static string Describe(SolveReport report)
        {
            IEnumerable<string> moves = report.Moves.Select(
                move => $"{move.PieceSlot}>{move.Target.X},{move.Target.Y}/{move.Path.Count}");
            return $"{report.VisitedCount} {report.ExpandedCount} {string.Join(" ", moves)}";
        }
    }
}
