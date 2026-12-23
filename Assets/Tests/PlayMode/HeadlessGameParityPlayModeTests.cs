#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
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
    /// before the level is won.
    /// </summary>
    public sealed class HeadlessGameParityPlayModeTests
    {
        private const string Campaign = "Assets/Levels/Campaign/";
        private const int MoveCount = 12;
        private const int TimeoutMilliseconds = 600000;

        private static readonly MethodInfo PlayMethod = Type
            .GetType("GravityPuzzle.Tests.Editor.HeadlessGameParityDriver, Assembly-CSharp-Editor")
            ?.GetMethod("Play", BindingFlags.Public | BindingFlags.Static);

        // Starting a level grants boosters and may start their first-use lesson.
        private static readonly string[] TouchedPreferenceKeys =
        {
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

        private static IEnumerator Compare(string levelName, uint seed, string requiredCoverage)
        {
            Assert.That(PlayMethod, Is.Not.Null, "HeadlessGameParityDriver is missing.");
            List<string> report = new List<string>();
            yield return (IEnumerator)PlayMethod.Invoke(
                null, new object[] { $"{Campaign}{levelName}.asset", MoveCount, seed, report });

            Assert.That(report, Has.Count.EqualTo(1));
            Debug.Log("[HeadlessParity] " + report[0]);
            Assert.That(report[0], Does.StartWith("SAME"));
            Assert.That(report[0], Does.Match(requiredCoverage), "The script no longer sets off the mechanic under test.");
        }
    }
}
#endif
