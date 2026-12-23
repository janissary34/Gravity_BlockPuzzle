using System.Collections.Generic;
using System.Linq;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.Simulation.Solver;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>Every board one player move away, and how the player gets there.</summary>
    public sealed class HeadlessSolverMoveTests
    {
        [Test]
        public void OneBlockCorridor_IsPassable_ButWallsAreNotJumped()
        {
            // The piece can go round the corner at the top; the pocket on the right is sealed.
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(5, 3);
            for (int column = 0; column < 5; column++)
                HeadlessTestLevels.AddWall(level, column, 0);
            HeadlessTestLevels.AddWall(level, 1, 1);
            HeadlessTestLevels.AddWall(level, 3, 1);
            HeadlessTestLevels.AddWall(level, 3, 2);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("piece", 0, 4));

            Assert.That(
                Targets(level, "piece"),
                Is.EquivalentTo(new[] { new GridCoordinate(4, 8), new GridCoordinate(8, 4) }),
                "One release per resting place, none behind the wall.");
        }

        [Test]
        public void CombinedGroup_MovesAsOne_AndNeedsRoomForEveryMember()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(5, 3);
            for (int column = 0; column < 5; column++)
                HeadlessTestLevels.AddWall(level, column, 0);
            HeadlessTestLevels.AddWall(level, 4, 2);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("low", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("high", 4, 4, 1, 2));
            HeadlessTestLevels.AddJoint(level, "low", "high");

            Assert.That(
                Targets(level, "low"),
                Is.EquivalentTo(new[] { new GridCoordinate(4, 4), new GridCoordinate(8, 4) }));
        }

        [Test]
        public void PieceThatFallsDuringTheDrag_OpensTheWayForTheSameDrag()
        {
            // "top" rests on "held" and closes the only way over the wall.
            // Sliding "held" aside drops it, so one drag carries "held" across.
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 4);
            for (int column = 0; column < 4; column++)
                HeadlessTestLevels.AddWall(level, column, 0);
            HeadlessTestLevels.AddWall(level, 2, 1);
            HeadlessTestLevels.AddWall(level, 0, 3);
            HeadlessTestLevels.AddWall(level, 1, 3);
            HeadlessTestLevels.AddWall(level, 2, 3);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("held", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("top", 0, 8));

            Assert.That(Targets(level, "held"), Does.Contain(new GridCoordinate(12, 4)));
            AssertMatchesStepByStepPlay(level, 0, 1);
        }

        [Test]
        public void NestedElevators_OpenTheInnerOneFirst_WhileTheOuterStaysCovered()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(5, 5);
            for (int column = 0; column < 5; column++)
                HeadlessTestLevels.AddWall(level, column, 0);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("outer", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("inner", 4, 4));
            HeadlessTestLevels.AddElevator(level, 0, 1, 3, 2, HeadlessTestLevels.CreateBlock("wide", 0, 4));
            HeadlessTestLevels.AddElevator(level, 1, 1, 1, 1, HeadlessTestLevels.CreateBlock("narrow", 4, 4));

            AssertMatchesStepByStepPlay(level, 3, 3);
        }

        [Test]
        public void ReleaseOverTheShredder_RunsTheWholeCascade()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 4);
            HeadlessTestLevels.AddWall(level, 0, 0);
            level.pieces.Add(HeadlessTestLevels.CreateSpecial("key", 0, 4, PieceSpecialBlockType.Key));
            level.pieces.Add(HeadlessTestLevels.CreateLock("lock", 8, 12, "key"));
            SolverBoard board = OpenBoard(level);

            List<SolverSuccessor> successors = new List<SolverSuccessor>();
            new SolverMoveGenerator(board).Generate(board.Capture(), successors);

            Assert.That(successors, Is.Not.Empty);
            foreach (SolverSuccessor successor in successors)
            {
                board.Restore(successor.State);
                Assert.That(board.Simulator.EvaluateOutcome().IsLogicallyWon, Is.True, "The key frees the lock, which leaves too.");
            }
        }

        /// <summary>
        /// The generator's shortcuts must not change anything: on real levels
        /// of every mechanic it has to find exactly the boards that trying
        /// every single drag step through the game's resolvers finds.
        /// </summary>
        [TestCase("Level14", 3)]
        [TestCase("Level52", 2)]
        [TestCase("Level65", 2)]
        [TestCase("Level81", 2)]
        [TestCase("Level33", 2)]
        [TestCase("Level48", 2)]
        public void CampaignBoards_GiveTheSameBoardsAsStepByStepPlay(string levelName, int boards)
        {
            foreach (GravityLevelDefinition level in HeadlessTestLevels.LoadCampaign())
            {
                if (level.name == levelName)
                {
                    AssertMatchesStepByStepPlay(level, 7, boards);
                    return;
                }
            }

            Assert.Fail($"{levelName} is not in the campaign.");
        }

        /// <summary>Walks through the level and compares at every board on the way.</summary>
        internal static int AssertMatchesStepByStepPlay(GravityLevelDefinition level, uint seed, int boards)
        {
            SolverBoard board = OpenBoard(level);
            SolverMoveGenerator generator = new SolverMoveGenerator(board);
            SolverMovePlayer player = new SolverMovePlayer(board);
            SolverState state = board.Capture();
            int compared = 0;
            for (int index = 0; index < boards; index++)
            {
                List<SolverSuccessor> successors = new List<SolverSuccessor>();
                generator.Generate(state, successors);
                HashSet<SolverState> fast = new HashSet<SolverState>(successors.Select(successor => successor.State));
                HashSet<SolverState> slow = CollectStepByStep(board, player, state);
                Assert.That(fast.Count(found => !slow.Contains(found)), Is.EqualTo(0), $"{level.name} board {index}: boards play cannot reach");
                Assert.That(slow.Count(found => !fast.Contains(found)), Is.EqualTo(0), $"{level.name} board {index}: boards the generator missed");
                compared += slow.Count;
                if (successors.Count == 0)
                    break;

                seed = seed * 1664525 + 1013904223;
                SolverSuccessor next = successors[(int)((seed >> 8) % (uint)successors.Count)];
                Assert.That(generator.TryFindMove(state, next, out SolverMove move), Is.True);
                board.Restore(state);
                Assert.That(player.TryPlay(move), Is.True, $"{level.name} board {index}: the move must be playable");
                Assert.That(board.Capture(), Is.EqualTo(next.State));
                state = next.State;
            }

            return compared;
        }

        private static HashSet<SolverState> CollectStepByStep(SolverBoard board, SolverMovePlayer player, SolverState state)
        {
            GridCoordinate[] steps =
            {
                new GridCoordinate(0, -1), new GridCoordinate(-1, 0), new GridCoordinate(1, 0), new GridCoordinate(0, 1)
            };
            HashSet<SolverState> results = new HashSet<SolverState>();
            for (int slot = 0; slot < board.Level.Pieces.Count; slot++)
            {
                board.Restore(state);
                if (!player.TryPickUp(slot))
                    continue;

                HashSet<SolverState> visited = new HashSet<SolverState> { state };
                Queue<SolverState> queue = new Queue<SolverState>();
                queue.Enqueue(state);
                while (queue.Count > 0)
                {
                    SolverState current = queue.Dequeue();
                    foreach (GridCoordinate step in steps)
                    {
                        board.Restore(current);
                        player.TryResumeDrag(slot);
                        if (!player.TryStep(step))
                            continue;

                        SolverState reached = board.Capture();
                        if (visited.Add(reached))
                            queue.Enqueue(reached);
                    }

                    board.Restore(current);
                    player.TryResumeDrag(slot);
                    if (player.TryRelease())
                        results.Add(board.Capture());
                }
            }

            results.Remove(state);
            return results;
        }

        private static SolverBoard OpenBoard(GravityLevelDefinition level)
        {
            SolverBoard board = new SolverBoard(HeadlessLevelDataBuilder.Build(level));
            new HeadlessRun(board.Simulator).Settle();
            return board;
        }

        private static List<GridCoordinate> Targets(GravityLevelDefinition level, string piece)
        {
            SolverBoard board = OpenBoard(level);
            List<SolverSuccessor> successors = new List<SolverSuccessor>();
            new SolverMoveGenerator(board).Generate(board.Capture(), successors);
            return successors
                .Where(successor => board.Level.Pieces[successor.PieceSlot].Name == piece)
                .Select(successor => successor.Target)
                .ToList();
        }
    }
}
