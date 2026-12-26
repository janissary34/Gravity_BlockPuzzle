using System.Collections.Generic;
using System.Linq;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.Simulation.Solver;
using GravityPuzzle.Editor;
using NUnit.Framework;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>The yardsticks the variation search judges levels with.</summary>
    public sealed class LevelSimilarityTests
    {
        [Test]
        public void MirroredOrShiftedCopy_IsTheSameLevel()
        {
            LevelFingerprint original = new LevelFingerprint(CreateBlueprint(0, false));
            Assert.That(original.Compare(original).Total, Is.EqualTo(1f).Within(.001f));
            Assert.That(original.Compare(new LevelFingerprint(CreateBlueprint(0, true))).Total, Is.EqualTo(1f).Within(.001f));
            Assert.That(original.Compare(new LevelFingerprint(CreateBlueprint(1, false))).Total, Is.EqualTo(1f).Within(.001f));
        }

        [Test]
        public void OneMovedPiece_IsStillAlmostTheSameLevel()
        {
            LevelBlueprint moved = CreateBlueprint(0, false);
            moved.Pieces[0].Position += Vector2Int.up * 3;
            LevelSimilarityScore score = new LevelFingerprint(CreateBlueprint(0, false)).Compare(new LevelFingerprint(moved));
            Assert.That(score.Walls, Is.EqualTo(1f));
            Assert.That(score.PieceSet, Is.EqualTo(1f));
            Assert.That(score.Placements, Is.EqualTo(.5f).Within(.001f), "2 of 4 different placements are shared.");
            Assert.That(score.Total, Is.GreaterThan(.6f));
        }

        [Test]
        public void IgnoredWalls_LeaveOnlyThePiecesToCompare()
        {
            LevelBlueprint otherWalls = CreateBlueprint(0, false);
            System.Array.Clear(otherWalls.Walls, 0, otherWalls.Walls.Length);
            LevelFingerprint original = new LevelFingerprint(CreateBlueprint(0, false));
            Assert.That(original.Compare(new LevelFingerprint(otherWalls)).Total, Is.LessThan(.99f));
            Assert.That(original.Compare(new LevelFingerprint(otherWalls), true).Total, Is.EqualTo(1f).Within(.001f));

            LevelBlueprint noPieces = CreateBlueprint(0, false);
            noPieces.Pieces.Clear();
            noPieces.Joints.Clear();
            Assert.That(original.Compare(new LevelFingerprint(noPieces), true).Total, Is.EqualTo(0f).Within(.001f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HandMadeLevels_AreMostlyBelowTheLimit(bool ignoreWalls)
        {
            List<LevelFingerprint> campaign = HeadlessTestLevels.LoadCampaign().Distinct()
                .Select(level => new LevelFingerprint(LevelBlueprint.FromDefinition(level))).ToList();
            float limit = new LevelVariationSettings().maxSimilarity;
            int pairs = 0;
            int above = 0;
            for (int a = 0; a < campaign.Count; a++)
            for (int b = a + 1; b < campaign.Count; b++)
            {
                pairs++;
                above += campaign[a].Compare(campaign[b], ignoreWalls).Total > limit ? 1 : 0;
            }

            Assert.That((float)above / pairs, Is.LessThan(.02f));
        }

        /// <summary>Two blocks in a corridor one block high: each needs one move and no plan.</summary>
        [Test]
        public void ExitFirstBot_WinsALevelWithoutAKnot()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(4, 2);
            HeadlessTestLevels.AddWall(level, 0, 0);
            HeadlessTestLevels.AddWall(level, 1, 0);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("a", 0, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("b", 4, 4));

            ExitFirstReport report = ExitFirstBot.Play(HeadlessLevelDataBuilder.Build(level), 100);
            Assert.That(report.OpeningBoardRests, Is.True);
            Assert.That(report.OpeningPieceCount, Is.EqualTo(2));
            Assert.That(report.OpeningExitCount, Is.EqualTo(1), "The left one has the other in its way.");
            Assert.That(report.CanWin, Is.True);
            Object.DestroyImmediate(level);
        }

        [Test]
        public void SolutionReplay_RefusesAnIncompleteOrWrongSolution()
        {
            HeadlessLevelData level = HeadlessLevelDataBuilder.Build(
                HeadlessTestLevels.LoadCampaign().First(candidate => candidate.name == "Level40"));
            List<SolverMove> moves = LevelSolver.Solve(level).Moves.ToList();
            Assert.That(SolutionReplay.Wins(level, moves), Is.True);
            Assert.That(SolutionReplay.Wins(level, moves.Take(moves.Count - 1).ToList()), Is.False);
            Assert.That(SolutionReplay.Wins(level, moves.Skip(1).ToList()), Is.False);
        }

        [Test]
        public void EscapeCheck_NamesEveryTrappedPiece()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(5, 3);
            foreach (int column in new[] { 0, 1, 3, 4 })
                HeadlessTestLevels.AddWall(level, column, 0);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("wide", 0, 4, 2));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("free", 8, 4));
            level.pieces.Add(HeadlessTestLevels.CreateBlock("wide too", 12, 4, 2));
            HeadlessLevelData data = HeadlessLevelDataBuilder.Build(level);
            Assert.That(new SolverEscapeCheck(data).FindAllTrappedPieces(), Is.EqualTo(new[] { 0, 2 }));
            Object.DestroyImmediate(level);
        }

        /// <summary>Three pieces, one wall and the same free space on both sides, so it can move by one column.</summary>
        private static LevelBlueprint CreateBlueprint(int column, bool isMirrored)
        {
            const int Columns = 8;
            LevelBlueprint level = new LevelBlueprint("Test", Columns, 6);
            level.Walls[isMirrored ? Columns - 3 : 2 + column, 0] = true;
            AddPiece(level, 2 + column, 1, isMirrored, new Vector2Int(0, 0), new Vector2Int(1, 0));
            AddPiece(level, 4 + column, 0, isMirrored, new Vector2Int(0, 0), new Vector2Int(0, 1), new Vector2Int(1, 0));
            AddPiece(level, 3 + column, 2, isMirrored, new Vector2Int(0, 0));
            return level;
        }

        private static void AddPiece(LevelBlueprint level, int x, int y, bool isMirrored, params Vector2Int[] blocks)
        {
            IEnumerable<Vector2Int> placed = blocks.Select(block => new Vector2Int(x, y) + block);
            if (isMirrored)
                placed = placed.Select(block => new Vector2Int(level.Columns - 1 - block.x, block.y));
            level.Pieces.Add(new BlueprintPiece { Shape = BlockShape.FromBlocks(placed, out Vector2Int position), Position = position });
        }
    }
}
