using System.Collections.Generic;
using System.Linq;
using GravityPuzzle.Core.Simulation.Solver;
using GravityPuzzle.Editor;
using NUnit.Framework;
using UnityEditor;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>The Editor side of the solver: whole-campaign scans and their report.</summary>
    public sealed class LevelSolverBatchTests
    {
        private const string SequencePath = "Assets/Resources/LevelSequence.asset";

        /// <summary>Small budgets: this checks that no level breaks the scan, not which ones are solvable.</summary>
        [Test]
        public void WholeCampaign_IsScannedWithoutAFault_AndLeavesTheAssetsAlone()
        {
            GravityLevelSequence sequence = AssetDatabase.LoadAssetAtPath<GravityLevelSequence>(SequencePath);
            List<LevelSolverEntry> entries = LevelSolverEntry.FromSequence(sequence);
            Assert.That(entries.Count, Is.EqualTo(sequence.levels.Count));

            using (LevelSolverBatch batch = Run(entries, new SolverOptions { MaxShortestFirstBoards = 60, MaxGuidedBoards = 200 }))
            {
                int solved = 0;
                for (int index = 0; index < batch.Count; index++)
                {
                    LevelSolverResult result = batch.GetResult(index);
                    Assert.That(result, Is.Not.Null, batch.GetEntry(index).Name);
                    Assert.That(result.Error, Is.Null, batch.GetEntry(index).Name);
                    Assert.That(
                        result.Report.Status == SolveStatus.InvalidLevel,
                        Is.EqualTo(sequence.levels[index] == null),
                        $"HUD {index + 1}: only missing assets are invalid. {result.Report.Detail}");
                    if (result.Report.Status == SolveStatus.Solved)
                        solved++;
                }

                Assert.That(solved, Is.GreaterThan(10));
                string[] lines = LevelSolverReportText.BuildCsv(batch).TrimEnd().Split('\n');
                Assert.That(lines.Length, Is.EqualTo(batch.Count + 1));
            }

            Assert.That(sequence.levels.Any(level => level != null && EditorUtility.IsDirty(level)), Is.False);
        }

        [Test]
        public void Notes_NameWhatADesignerCannotSeeInTheStatus()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 3);
            level.name = "tight, \"iced\"";
            level.timeLimit = 2f;
            HeadlessTestLevels.AddWall(level, 0, 0);
            HeadlessTestLevels.AddWall(level, 1, 0);
            PieceDefinition bomb = HeadlessTestLevels.CreateSpecial("bomb", 0, 4, PieceSpecialBlockType.Bomb);
            bomb.bombTimerSeconds = 1f;
            level.pieces.Add(bomb);
            PieceDefinition ice = HeadlessTestLevels.CreateBlock("ice", 4, 4);
            ice.frozenMoveCount = 1;
            level.pieces.Add(ice);

            using (LevelSolverBatch batch = Run(
                new List<LevelSolverEntry> { new LevelSolverEntry(7, level), new LevelSolverEntry(8, null) },
                new SolverOptions()))
            {
                LevelSolverResult result = batch.GetResult(0);
                Assert.That(LevelSolverReportText.DescribeStatus(result), Is.EqualTo("Solvable"));
                string notes = string.Join("\n", LevelSolverReportText.CollectNotes(batch.GetEntry(0), result));
                Assert.That(notes, Does.Contain("Tight timer: 1 s per move"));
                Assert.That(notes, Does.Contain("Tight bomb: bomb has 1 s"));
                Assert.That(notes, Does.Contain("Not certain: ice and boxes"));

                List<string> moves = LevelSolverReportText.DescribeMoves(batch.GetEntry(0).Data, result.Report);
                Assert.That(moves.Count, Is.EqualTo(2));
                Assert.That(moves[0], Does.StartWith("1. bomb: column 1, row 2 to column 3, row "));

                Assert.That(LevelSolverReportText.DescribeStatus(batch.GetResult(1)), Is.EqualTo("Invalid level"));
                Assert.That(LevelSolverReportText.BuildCsv(batch), Does.Contain("\"tight, \"\"iced\"\"\""));
            }
        }

        [Test]
        public void TrappedPiece_IsNamedWithItsPlace()
        {
            GravityLevelDefinition level = HeadlessTestLevels.CreateLevel(3, 3);
            HeadlessTestLevels.AddWall(level, 1, 0);
            level.pieces.Add(HeadlessTestLevels.CreateBlock("bar", 0, 4, 3));

            using (LevelSolverBatch batch = Run(new List<LevelSolverEntry> { new LevelSolverEntry(1, level) }, new SolverOptions()))
            {
                Assert.That(LevelSolverReportText.DescribeStatus(batch.GetResult(0)), Is.EqualTo("No solution"));
                Assert.That(
                    LevelSolverReportText.CollectNotes(batch.GetEntry(0), batch.GetResult(0)).Single(),
                    Is.EqualTo("Certain: the walls never let bar (column 1, row 2) reach the shredder"));
            }
        }

        [Test]
        public void StoppedScan_KeepsNoHalfAnswers()
        {
            GravityLevelSequence sequence = AssetDatabase.LoadAssetAtPath<GravityLevelSequence>(SequencePath);
            LevelSolverBatch batch = new LevelSolverBatch(
                LevelSolverEntry.FromSequence(sequence), new SolverOptions(), 60f, 2);
            batch.Start();
            batch.Dispose();

            Assert.That(batch.IsRunning, Is.False);
            for (int index = 0; index < batch.Count; index++)
            {
                LevelSolverResult result = batch.GetResult(index);
                Assert.That(result?.Report == null || result.Report.Status != SolveStatus.Cancelled, Is.True);
            }
        }

        private static LevelSolverBatch Run(List<LevelSolverEntry> entries, SolverOptions options)
        {
            LevelSolverBatch batch = new LevelSolverBatch(entries, options, 60f, LevelSolverBatch.DefaultThreadCount);
            batch.Start();
            batch.WaitUntilDone();
            return batch;
        }
    }
}
