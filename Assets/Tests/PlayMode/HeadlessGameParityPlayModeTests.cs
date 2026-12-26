#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>
    /// The scene-free board must match the real game when both play the same
    /// drags. HeadlessGameParityDriver holds the comparison itself. Every
    /// script is a fixed seed that sets off the named mechanic and stops
    /// before the level is won, except the solver's own solutions.
    /// </summary>
    public sealed class HeadlessGameParityPlayModeTests
    {
        private const string Campaign = "Assets/Levels/Campaign/";
        private const string SavedVariations = "Assets/Levels/Generated/";
        private const string SolutionSuffix = "_Solution.json";
        private const int MoveCount = 12;
        private const int TimeoutMilliseconds = 600000;

        private static readonly MethodInfo PlayMethod = FindDriverMethod("Play");
        private static readonly MethodInfo PlaySolutionMethod = FindDriverMethod("PlaySolution");

        private const string LevelRewardKeyPrefix = "GravityPuzzle.BoosterEconomy.LevelReward.";
        private const int LastLevelNumber = 100;

        // Starting a level grants boosters and may start their first-use
        // lesson; winning one pays coins and marks its reward as taken.
        private static readonly string[] TouchedPreferenceKeys =
        {
            "GravityPuzzle.Campaign.CurrentLevelIndex",
            "GravityPuzzle.PlayerCoins.Spent.v2",
            "GravityPuzzle.PlayerCoins.Earned.v1",
            "GravityPuzzle.BoosterInventory.FreezeTimer.Count",
            "GravityPuzzle.BoosterInventory.FreezeTimer.Unlocked",
            "GravityPuzzle.BoosterInventory.Rocket.Count",
            "GravityPuzzle.BoosterInventory.Rocket.Unlocked",
            "GravityPuzzle.BoosterInventory.Hammer.Count",
            "GravityPuzzle.BoosterInventory.Hammer.Unlocked",
            "GravityPuzzle.BoosterEconomy.InitialUnlock.FreezeTimer",
            "GravityPuzzle.BoosterEconomy.InitialUnlock.Rocket",
            "GravityPuzzle.BoosterEconomy.InitialUnlock.Hammer",
            "GravityPuzzle.BoosterFirstUse.FreezeTimer.FreezeTimer",
            "GravityPuzzle.BoosterFirstUse.InventoryRepair.FreezeTimer.FreezeTimer",
            "GravityPuzzle.BoosterFirstUse.hammer_first_use.Hammer",
            "GravityPuzzle.BoosterFirstUse.InventoryRepair.hammer_first_use.Hammer"
        };

        private readonly Dictionary<string, int?> savedPreferences = new Dictionary<string, int?>();

        [SetUp]
        public void SavePreferences()
        {
            savedPreferences.Clear();
            foreach (string key in TouchedPreferenceKeys)
                SavePreference(key);
            for (int level = 0; level <= LastLevelNumber; level++)
                SavePreference(LevelRewardKeyPrefix + level);
        }

        private void SavePreference(string key)
        {
            savedPreferences[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
        }

        [UnityTearDown]
        public IEnumerator UnloadScene1()
        {
            yield return PlayModeSceneIsolation.UnloadScenesAndResetStatics();
        }

        [TearDown]
        public void RestorePreferences()
        {
            foreach (KeyValuePair<string, int?> saved in savedPreferences)
            {
                if (saved.Value.HasValue)
                    PlayerPrefs.SetInt(saved.Key, saved.Value.Value);
                else
                    PlayerPrefs.DeleteKey(saved.Key);
            }

            PlayerPrefs.Save();
        }

        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator PlainLevel_MatchesTheGame() => Compare("Level14", 16, "exits=[1-9]");

        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator IceLevel_MatchesTheGame() => Compare("Level52", 1, "thawed=[1-9]");

        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator LockLevel_MatchesTheGame() => Compare("Level65", 10, "unlocked=[1-9]");

        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator RopeLevel_MatchesTheGame() => Compare("Level81", 1, "unlocked=[1-9]");

        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator BoxLevel_MatchesTheGame() => Compare("Level33", 10, "boxContent=[1-9]");

        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator ElevatorLevel_MatchesTheGame() => Compare("Level48", 1, "elevatorContent=[1-9]");

        /// <summary>What the solver calls a win must be one in the real game.</summary>
        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator PlainSolution_WinsTheGame() => PlaySolution("Level8", "won=True");

        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator IceSolution_WinsTheGame() => PlaySolution("Level52", "thawed=[1-9].*won=True");

        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator LockSolution_WinsTheGame() => PlaySolution("Level65", "unlocked=[1-9].*won=True");

        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator RopeSolution_WinsTheGame() => PlaySolution("Level81", "unlocked=[1-9].*won=True");

        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator BoxSolution_WinsTheGame() => PlaySolution("Level33", "boxContent=[1-9].*won=True");

        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator ElevatorSolution_WinsTheGame() => PlaySolution("Level48", "elevatorContent=[1-9].*won=True");

        /// <summary>Every saved variation is won by the moves saved with it.</summary>
        [UnityTest, Timeout(TimeoutMilliseconds)]
        public IEnumerator SavedVariation_IsWonByItsSavedSolution([ValueSource(nameof(FindSavedVariations))] string levelPath)
        {
            List<string> report = new List<string>();
            yield return (IEnumerator)PlaySolutionMethod.Invoke(null, new object[] { levelPath, report });

            Debug.Log("[HeadlessParity] " + string.Join(" ", report));
            if (report[0].StartsWith("STALE", StringComparison.Ordinal))
                Assert.Ignore("The level was edited after its solution was saved.");
            Assert.That(report[0], Does.StartWith("SAME").And.Match("won=True"));
        }

        private static IEnumerable<string> FindSavedVariations()
        {
            if (!Directory.Exists(SavedVariations))
                yield break;

            string[] solutions = Directory.GetFiles(SavedVariations, "*" + SolutionSuffix);
            Array.Sort(solutions, StringComparer.Ordinal);
            foreach (string solution in solutions)
                yield return SavedVariations + Path.GetFileName(solution).Replace(SolutionSuffix, ".asset");
        }

        private static MethodInfo FindDriverMethod(string name)
        {
            return Type
                .GetType("GravityPuzzle.Tests.Editor.HeadlessGameParityDriver, Assembly-CSharp-Editor")
                ?.GetMethod(name, BindingFlags.Public | BindingFlags.Static);
        }

        private static IEnumerator Compare(string levelName, uint seed, string requiredCoverage)
        {
            return Run(PlayMethod, requiredCoverage, report =>
                new object[] { $"{Campaign}{levelName}.asset", MoveCount, seed, report });
        }

        private static IEnumerator PlaySolution(string levelName, string requiredCoverage)
        {
            return Run(PlaySolutionMethod, requiredCoverage, report =>
                new object[] { $"{Campaign}{levelName}.asset", report });
        }

        private static IEnumerator Run(
            MethodInfo method, string requiredCoverage, Func<List<string>, object[]> getArguments)
        {
            Assert.That(method, Is.Not.Null, "HeadlessGameParityDriver is missing.");
            List<string> report = new List<string>();
            yield return (IEnumerator)method.Invoke(null, getArguments(report));

            Assert.That(report, Has.Count.EqualTo(1));
            Debug.Log("[HeadlessParity] " + report[0]);
            Assert.That(report[0], Does.StartWith("SAME"));
            Assert.That(report[0], Does.Match(requiredCoverage), "The script no longer sets off the mechanic under test.");
        }
    }
}
#endif
