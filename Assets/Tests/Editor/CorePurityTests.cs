using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>
    /// Guards the deterministic rule core: these files must stay plain C#,
    /// with no Unity API and no wall-clock or random source, so the same move
    /// script always produces the same board state.
    /// </summary>
    public sealed class CorePurityTests
    {
        private static readonly string[] CoreFiles =
        {
            "Scripts/Core/Grid/GravityBoardGrid.cs",
            "Scripts/Core/Grid/PieceJointGraph.cs",
            "Scripts/Core/Grid/GridReleaseSnapPlanner.cs",
            "Scripts/Core/Grid/FineGridDragStepper.cs",
            "Scripts/Core/Grid/LevelBoardSnapshot.cs",
            "Scripts/Core/Grid/LevelBoardSnapshotIssue.cs",
            "Scripts/Core/Grid/LevelBoardSnapshotIssueKind.cs",
            "Scripts/Core/Grid/GridCoordinate.cs",
            "Scripts/Core/Grid/GridCellState.cs",
            "Scripts/Core/Grid/GridPlacementResult.cs",
            "Scripts/Core/Grid/GridPlacementFailureReason.cs",
            "Scripts/Core/StateMachine/StateMachine.cs",
            "Scripts/Gameplay/Pieces/PieceModel.cs",
            "Scripts/Gameplay/Pieces/PieceState.cs",
            "Scripts/Gameplay/Gravity/GridGravityMove.cs",
        };

        // Every file under this folder belongs to the core.
        private const string SimulationFolder = "Scripts/Core/Simulation";

        private static readonly string[] ForbiddenTokens =
        {
            "UnityEngine",
            "UnityEditor",
            "System.Random",
            "new Random(",
            "DateTime",
            "Stopwatch",
            "Environment.TickCount",
        };

        [Test]
        public void CoreFiles_UseNoUnityApiOrNondeterministicSource()
        {
            for (int index = 0; index < CoreFiles.Length; index++)
                AssertPure(Path.Combine(Application.dataPath, CoreFiles[index]));

            string simulationPath = Path.Combine(Application.dataPath, SimulationFolder);
            if (!Directory.Exists(simulationPath))
                return;

            string[] simulationFiles = Directory.GetFiles(simulationPath, "*.cs", SearchOption.AllDirectories);
            for (int index = 0; index < simulationFiles.Length; index++)
                AssertPure(simulationFiles[index]);
        }

        private static void AssertPure(string path)
        {
            Assert.That(File.Exists(path), Is.True, $"Core file is missing: {path}");
            string source = File.ReadAllText(path);
            for (int index = 0; index < ForbiddenTokens.Length; index++)
            {
                Assert.That(
                    source.Contains(ForbiddenTokens[index]),
                    Is.False,
                    $"{path} must not use '{ForbiddenTokens[index]}'; the rule core stays plain, deterministic C#.");
            }
        }
    }
}
