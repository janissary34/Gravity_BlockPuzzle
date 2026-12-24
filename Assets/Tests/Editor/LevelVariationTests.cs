using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.Simulation.Solver;
using GravityPuzzle.Editor;
using NUnit.Framework;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>Variations of authored levels: always playable, never touching the source.</summary>
    public sealed class LevelVariationTests
    {
        /// <summary>Plain, ice, box, combined, elevator, lock and rope levels.</summary>
        [TestCase("Level8")]
        [TestCase("Level26")]
        [TestCase("Level33")]
        [TestCase("Level48")]
        [TestCase("Level65")]
        [TestCase("Level81")]
        public void EveryVariation_IsAPlayableOpeningBoard(string levelName)
        {
            GravityLevelDefinition source = Load(levelName);
            string before = LevelVariationSearch.DescribeLayout(source);
            LevelVariationMutator mutator = new LevelVariationMutator(source, new LevelVariationRules { moveWalls = true }, 5);

            int made = 0;
            for (int attempt = 0; attempt < 60; attempt++)
            {
                GravityLevelDefinition level = mutator.TryCreate(source);
                if (level == null)
                    continue;

                made++;
                HeadlessBoardSimulator simulator = new HeadlessBoardSimulator(HeadlessLevelDataBuilder.Build(level));
                Assert.That(simulator.State.Snapshot.Issues, Is.Empty);
                Assert.That(level.pieces.Count, Is.EqualTo(source.pieces.Count).Within(3));
                Assert.That(
                    level.EnumerateAllPieceDefinitions().Select(piece => piece.pieceId).Where(id => !string.IsNullOrEmpty(id)),
                    Is.Unique);
                Assert.That(CountSpecials(level), Is.EqualTo(CountSpecials(source)), "Keys, Scissors and the like must all stay.");
                AssertHiddenPiecesStayInside(level);
                AssertJointsStillTouch(source, level);

                string layout = LevelVariationSearch.DescribeLayout(level);
                Assert.That(LevelVariationMutator.TryRestOpeningBoard(level), Is.True);
                Assert.That(LevelVariationSearch.DescribeLayout(level), Is.EqualTo(layout), "The opening board must already rest.");
                Object.DestroyImmediate(level);
            }

            Assert.That(made, Is.GreaterThan(5));
            Assert.That(LevelVariationSearch.DescribeLayout(source), Is.EqualTo(before), "The source must not change.");
        }

        [Test]
        public void SwitchedOffRules_LeaveThatPartAlone()
        {
            GravityLevelDefinition source = Load("Level26");
            LevelVariationRules onlyWalls = new LevelVariationRules
            {
                movePieces = false, reshapePieces = false, changeCounters = false, moveWalls = true, maxPieceCountChange = 0
            };
            LevelVariationMutator mutator = new LevelVariationMutator(source, onlyWalls, 3);
            for (int attempt = 0; attempt < 30; attempt++)
            {
                GravityLevelDefinition level = mutator.TryCreate(source);
                if (level == null)
                    continue;

                Assert.That(
                    level.pieces.Select(piece => $"{piece.name}{piece.cells.Count}{piece.frozenMoveCount}{piece.origin.x}"),
                    Is.EqualTo(source.pieces.Select(piece => $"{piece.name}{piece.cells.Count}{piece.frozenMoveCount}{piece.origin.x}")));
                Assert.That(level.obstacles.Count, Is.EqualTo(source.obstacles.Count));
            }

            LevelVariationRules none = new LevelVariationRules
            {
                movePieces = false, reshapePieces = false, changeCounters = false, maxPieceCountChange = 0
            };
            Assert.That(new LevelVariationMutator(source, none, 1).TryCreate(source), Is.Null);
        }

        [Test]
        public void Search_ReturnsSolvedDifferentLevels_BestFirst()
        {
            GravityLevelDefinition source = Load("Level8");
            LevelVariationSettings settings = new LevelVariationSettings
            {
                minMoves = 6, maxMoves = 9, rounds = 3, candidatesPerRound = 16, secondsPerCandidate = 30f
            };

            List<string> first;
            using (LevelVariationSearch search = Run(source, settings))
            {
                Assert.That(search.Error, Is.Empty);
                Assert.That(search.TriedCount, Is.EqualTo(48));
                Assert.That(
                    search.Variations.Count + search.UnsolvableCount + search.UndecidedCount, Is.EqualTo(search.TriedCount));
                Assert.That(search.SourceResult.Report.Moves.Count, Is.EqualTo(4));
                Assert.That(search.Variations[0].MovesOffTarget, Is.EqualTo(0));
                Assert.That(search.Variations.Select(variation => variation.MovesOffTarget), Is.Ordered);

                first = search.Variations.Select(variation => LevelVariationSearch.DescribeLayout(variation.Level)).ToList();
                Assert.That(first, Is.Unique);
                Assert.That(first, Has.No.Member(LevelVariationSearch.DescribeLayout(source)));
                foreach (LevelVariation variation in search.Variations.Take(5))
                {
                    SolveReport again = LevelSolver.Solve(HeadlessLevelDataBuilder.Build(variation.Level));
                    Assert.That(again.Status, Is.EqualTo(SolveStatus.Solved));
                    if (variation.IsShortestProven && again.Method == SolveMethod.ShortestFirst)
                        Assert.That(again.Moves.Count, Is.EqualTo(variation.MoveCount));
                }
            }

            using (LevelVariationSearch search = Run(source, settings))
            {
                Assert.That(
                    search.Variations.Select(variation => LevelVariationSearch.DescribeLayout(variation.Level)),
                    Is.EqualTo(first),
                    "The same seed must give the same levels.");
            }
        }

        [Test]
        public void StoppedSearch_KeepsWhatItFound()
        {
            using (LevelVariationSearch search = new LevelVariationSearch(Load("Level8"), new LevelVariationSettings()))
            {
                search.Tick();
                search.Stop();
                Assert.That(search.IsDone, Is.True);
                Assert.That(search.Tick(), Is.False);
            }
        }

        private static LevelVariationSearch Run(GravityLevelDefinition source, LevelVariationSettings settings)
        {
            LevelVariationSearch search = new LevelVariationSearch(source, settings);
            while (!search.IsDone)
            {
                search.Tick();
                Thread.Sleep(5);
            }

            return search;
        }

        private static GravityLevelDefinition Load(string levelName)
        {
            return HeadlessTestLevels.LoadCampaign().First(level => level.name == levelName);
        }

        private static int CountSpecials(GravityLevelDefinition level)
        {
            return level.EnumerateAllPieceDefinitions().Count(
                piece => piece.specialBlockType != PieceSpecialBlockType.Normal || piece.frozenMoveCount > 0);
        }

        private static void AssertHiddenPiecesStayInside(GravityLevelDefinition level)
        {
            foreach (RevealAreaDefinition area in level.boxes.Cast<RevealAreaDefinition>().Concat(level.elevators))
            foreach (PieceDefinition piece in area.hiddenPieces)
                Assert.That(GravityLevelDefinition.IsPieceFullyInsideRevealArea(piece, area.bounds), Is.True, piece.name);
        }

        /// <summary>A combined block moves as one, so its members keep their distance.</summary>
        private static void AssertJointsStillTouch(GravityLevelDefinition source, GravityLevelDefinition level)
        {
            foreach (JointDefinition joint in source.joints)
                Assert.That(GetOffset(level, joint), Is.EqualTo(GetOffset(source, joint)), joint.jointId);
        }

        private static Vector2Int GetOffset(GravityLevelDefinition level, JointDefinition joint)
        {
            List<PieceDefinition> pieces = level.EnumerateAllPieceDefinitions().ToList();
            return pieces.First(piece => piece.pieceId == joint.endpointA.pieceId).origin -
                   pieces.First(piece => piece.pieceId == joint.endpointB.pieceId).origin;
        }
    }
}
