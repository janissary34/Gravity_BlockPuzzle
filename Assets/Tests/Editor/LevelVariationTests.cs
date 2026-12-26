using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.Simulation.Solver;
using GravityPuzzle.Editor;
using GravityPuzzle.Gameplay.Gravity;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>
    /// Every accepted variation is measured again here from the finished
    /// asset alone, without the search's own notes.
    /// </summary>
    public sealed class LevelVariationTests
    {
        private const int BotBoards = 400;

        [TestCase("Level5", LevelBlockers.None, false)]
        [TestCase("Level14", LevelBlockers.Combined, false)]
        [TestCase("Level40", LevelBlockers.Ice, false)]
        [TestCase("Level38", LevelBlockers.Bomb, false)]
        [TestCase("Level77", LevelBlockers.Ice | LevelBlockers.Bomb | LevelBlockers.KeyLock, false)]
        [TestCase("Level82", LevelBlockers.Combined | LevelBlockers.Rope, false)]
        [TestCase("Level33", LevelBlockers.Box, false)]
        [TestCase("Level48", LevelBlockers.Combined | LevelBlockers.Elevator, false)]
        [TestCase("Level20", LevelBlockers.Combined | LevelBlockers.Ice, true)]
        [TestCase("Level38", LevelBlockers.Bomb, true)]
        [TestCase("Level33", LevelBlockers.Box, true)]
        [TestCase("Level48", LevelBlockers.Combined | LevelBlockers.Elevator, true)]
        public void Variation_KeepsDifficultyAndBlockers_AndPassesEveryCheck(
            string levelName, LevelBlockers blockers, bool keepWalls)
        {
            List<GravityLevelDefinition> campaign = HeadlessTestLevels.LoadCampaign().Distinct().ToList();
            GravityLevelDefinition source = campaign.First(level => level.name == levelName);
            string[] before = campaign.Select(EditorJsonUtility.ToJson).ToArray();
            LevelVariationSettings settings = new LevelVariationSettings { wantedVariations = 1, keepWalls = keepWalls };

            using (LevelVariationSearch search = Run(source, campaign, new GravityLevelDefinition[0], settings))
            {
                Assert.That(search.Error, Is.Empty);
                Assert.That(search.Variations, Is.Not.Empty);
                GravityLevelDefinition level = search.Variations[0].Level;
                LevelVariationRecord record = search.Variations[0].Record;
                LevelBlueprint blueprint = LevelBlueprint.FromDefinition(level);
                Assert.That(LevelBlueprint.FromDefinition(source).Blockers, Is.EqualTo(blockers));
                Assert.That(blueprint.Blockers, Is.EqualTo(blockers));
                Assert.That(level.difficulty, Is.EqualTo(source.difficulty));
                Assert.That(level.EnumerateAllPieceDefinitions().Select(piece => piece.pieceId), Is.Unique);
                Assert.That(level.EnumerateAllPieceDefinitions().Select(piece => piece.paletteId), Has.None.Empty);

                Assert.That(level.EnumerateAllPieceDefinitions().Select(piece => piece.bombTimerSeconds), Has.All.AtLeast(10f));
                AssertTouchingPiecesDiffer(level);
                foreach (RevealAreaDefinition area in level.boxes.Cast<RevealAreaDefinition>().Concat(level.elevators))
                {
                    float filled = area.hiddenPieces.Sum(piece => piece.cells.Count);
                    Assert.That(filled / (area.bounds.size.x * area.bounds.size.y), Is.AtLeast(.57f), "It must hide something.");
                }

                if (keepWalls)
                    AssertSameBoard(level, source);
                AssertBoardRests(level);
                ExitFirstReport bot = ExitFirstBot.Play(HeadlessLevelDataBuilder.Build(level), BotBoards);
                Assert.That(bot.OpeningExitShare, Is.LessThanOrEqualTo(settings.maxOpeningExitShare));
                Assert.That(bot.OpeningExitCount, Is.EqualTo(record.openingExits));
                Assert.That(bot.IsStuck || search.Goal.IsVeryEasy, Is.True, "Taking every exit must not win.");

                LevelFingerprint fingerprint = new LevelFingerprint(blueprint);
                foreach (GravityLevelDefinition other in campaign)
                {
                    LevelFingerprint otherFingerprint = new LevelFingerprint(LevelBlueprint.FromDefinition(other));
                    float similarity = fingerprint.Compare(otherFingerprint, keepWalls).Total;
                    Assert.That(similarity, Is.LessThanOrEqualTo(settings.maxSimilarity), other.name);
                }

                // Through JSON, the way it is stored.
                LevelVariationRecord stored = JsonUtility.FromJson<LevelVariationRecord>(JsonUtility.ToJson(record));
                Assert.That(stored.keepsWalls, Is.EqualTo(keepWalls));
                Assert.That(stored.solution.Count, Is.InRange(search.Goal.MinMoves, search.Goal.MaxMoves));
                Assert.That(SolutionReplay.Wins(HeadlessLevelDataBuilder.Build(level), stored.GetSolution()), Is.True);
            }

            Assert.That(campaign.Select(EditorJsonUtility.ToJson), Is.EqualTo(before), "The campaign must not change.");
        }

        [Test]
        public void SameSeed_MakesTheSameLevels_AndTheyDifferFromEachOther()
        {
            List<GravityLevelDefinition> campaign = HeadlessTestLevels.LoadCampaign().Distinct().ToList();
            GravityLevelDefinition source = campaign.First(level => level.name == "Level5");
            LevelVariationSettings settings = new LevelVariationSettings { wantedVariations = 3 };

            List<string> first;
            using (LevelVariationSearch search = Run(source, campaign, new GravityLevelDefinition[0], settings))
            {
                Assert.That(search.Variations.Count, Is.EqualTo(3));
                first = search.Variations.Select(variation => JsonUtility.ToJson(variation.Record)).ToList();
                foreach (LevelVariation variation in search.Variations)
                foreach (LevelVariation other in search.Variations.Where(other => other != variation))
                {
                    float similarity = variation.Fingerprint.Compare(other.Fingerprint).Total;
                    Assert.That(similarity, Is.LessThanOrEqualTo(variation.Record.similarityToVariations));
                    Assert.That(variation.Record.similarityToVariations, Is.LessThanOrEqualTo(settings.maxSimilarity));
                }
            }

            using (LevelVariationSearch search = Run(source, campaign, new GravityLevelDefinition[0], settings))
                Assert.That(search.Variations.Select(variation => JsonUtility.ToJson(variation.Record)), Is.EqualTo(first));
        }

        [Test]
        public void SavedVariation_IsAnIndependentAsset_AndIsNotFoundAgain()
        {
            List<GravityLevelDefinition> campaign = HeadlessTestLevels.LoadCampaign().Distinct().ToList();
            GravityLevelDefinition source = campaign.First(level => level.name == "Level5");
            LevelVariationSettings settings = new LevelVariationSettings { wantedVariations = 1 };
            bool folderExisted = AssetDatabase.IsValidFolder(LevelVariationWriter.OutputFolder);
            string path = null;
            try
            {
                string saved;
                using (LevelVariationSearch search = Run(source, campaign, new GravityLevelDefinition[0], settings))
                {
                    saved = JsonUtility.ToJson(search.Variations[0].Record);
                    path = LevelVariationWriter.Save(search.Variations[0].Level, search.Variations[0].Record);
                }

                GravityLevelDefinition level = AssetDatabase.LoadAssetAtPath<GravityLevelDefinition>(path);
                Assert.That(path, Does.StartWith(LevelVariationWriter.OutputFolder + "/Level5_Variation"));
                Assert.That(level.hideFlags, Is.EqualTo(HideFlags.None), "It must be editable.");
                Assert.That(level.levelName, Is.EqualTo(level.name));
                LevelVariationRecord record = LevelVariationRecord.Load(path);
                Assert.That(JsonUtility.ToJson(record), Is.EqualTo(saved));
                Assert.That(SolutionReplay.Wins(HeadlessLevelDataBuilder.Build(level), record.GetSolution()), Is.True);

                using (LevelVariationSearch search = Run(source, campaign, new[] { level }, settings))
                {
                    Assert.That(search.CountTries(LevelVariationVerdict.LikeOtherVariation), Is.GreaterThan(0));
                    Assert.That(search.Variations[0].Record.seed, Is.Not.EqualTo(record.seed));
                }
            }
            finally
            {
                if (path != null)
                {
                    AssetDatabase.DeleteAsset(path);
                    AssetDatabase.DeleteAsset(LevelVariationRecord.GetPath(path));
                }

                if (!folderExisted)
                    AssetDatabase.DeleteAsset(LevelVariationWriter.OutputFolder);
            }
        }

        [Test]
        public void SolverWithoutAnAnswer_AcceptsNothing()
        {
            List<GravityLevelDefinition> campaign = HeadlessTestLevels.LoadCampaign().Distinct().ToList();
            LevelBlueprint source = LevelBlueprint.FromDefinition(campaign.First(level => level.name == "Level40"));
            LevelVariationFactory factory =
                new LevelVariationFactory(new LevelDesignCatalog(campaign), source, new LevelVariationSettings());
            LevelVariationGoal goal = factory.MeasureSource(CancellationToken.None);
            using (CancellationTokenSource cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                for (int seed = 1; seed <= 10; seed++)
                    Assert.That(factory.Create(goal, seed, cancelled.Token).Verdict, Is.Not.EqualTo(LevelVariationVerdict.Accepted));
            }
        }

        [Test]
        public void StoppedSearch_IsDone()
        {
            List<GravityLevelDefinition> campaign = HeadlessTestLevels.LoadCampaign().Distinct().ToList();
            using (LevelVariationSearch search = new LevelVariationSearch(
                       campaign[0], campaign, new GravityLevelDefinition[0], new LevelVariationSettings()))
            {
                search.Stop();
                Assert.That(search.IsDone, Is.True);
                Assert.That(search.Tick(), Is.False);
            }
        }

        private static void AssertTouchingPiecesDiffer(GravityLevelDefinition level)
        {
            Dictionary<Vector2Int, PieceDefinition> owners = new Dictionary<Vector2Int, PieceDefinition>();
            foreach (PieceDefinition piece in level.pieces)
            foreach (PieceCellDefinition cell in piece.cells)
                owners.Add(piece.origin + cell.localCell, piece);
            foreach (KeyValuePair<Vector2Int, PieceDefinition> owner in owners)
            foreach (Vector2Int step in new[] { Vector2Int.right, Vector2Int.up })
            {
                if (owners.TryGetValue(owner.Key + step, out PieceDefinition other) && other != owner.Value)
                    Assert.That(other.paletteId, Is.Not.EqualTo(owner.Value.paletteId), $"{owner.Value.name} and {other.name}");
            }
        }

        private static void AssertSameBoard(GravityLevelDefinition level, GravityLevelDefinition source)
        {
            LevelBlueprint board = LevelBlueprint.FromDefinition(level);
            LevelBlueprint sourceBoard = LevelBlueprint.FromDefinition(source);
            Assert.That(board.Walls, Is.EqualTo(sourceBoard.Walls));
            Assert.That(
                level.obstacles.Select(obstacle => JsonUtility.ToJson(obstacle)),
                Is.EqualTo(source.obstacles.Select(obstacle => JsonUtility.ToJson(obstacle))));
            Assert.That(
                board.Areas.Select(area => (area.IsBox, area.Origin, area.Size)),
                Is.EqualTo(sourceBoard.Areas.Select(area => (area.IsBox, area.Origin, area.Size))));
        }

        private static void AssertBoardRests(GravityLevelDefinition level)
        {
            HeadlessBoardSimulator simulator = new HeadlessBoardSimulator(HeadlessLevelDataBuilder.Build(level));
            List<GridGravityMove> moves = new List<GridGravityMove>();
            List<MapExitEvent> exits = new List<MapExitEvent>();
            Assert.That(simulator.State.Snapshot.Issues, Is.Empty);
            simulator.Settle(moves, exits, out bool hitLimit);
            Assert.That(hitLimit, Is.False);
            Assert.That(moves, Is.Empty, "Nothing may fall before the first move.");
            Assert.That(exits, Is.Empty);
        }

        private static LevelVariationSearch Run(
            GravityLevelDefinition source,
            IEnumerable<GravityLevelDefinition> campaign,
            IEnumerable<GravityLevelDefinition> saved,
            LevelVariationSettings settings)
        {
            LevelVariationSearch search = new LevelVariationSearch(source, campaign, saved, settings);
            DateTime end = DateTime.UtcNow.AddMinutes(4);
            while (!search.IsDone && DateTime.UtcNow < end)
            {
                search.Tick();
                Thread.Sleep(5);
            }

            return search;
        }
    }
}
