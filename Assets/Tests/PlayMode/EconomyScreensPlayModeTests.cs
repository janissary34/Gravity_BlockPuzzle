#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>
    /// A booster that ran out offers itself for coins while the level waits, and a level
    /// chest hands out on Home what the win already credited.
    /// </summary>
    public sealed class EconomyScreensPlayModeTests
    {
        private const string HomePath = "Assets/Scenes/Home.unity";
        private const string Scene1Path = "Assets/Scenes/Scene1.unity";
        private const string EarnedKey = "GravityPuzzle.PlayerCoins.Earned.v1";
        private const string SpentKey = "GravityPuzzle.PlayerCoins.Spent.v2";
        private const string LevelKey = "GravityPuzzle.Campaign.CurrentLevelIndex";
        private const string MetaKey = "GravityPuzzle.Meta.State.v1";
        private const string LivesKey = "GravityPuzzle.Lives.State.v1";
        private const string InventoryKey = "GravityPuzzle.BoosterInventory.";
        private const float TimeoutSeconds = 30f;
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static readonly string[] Boosters = { "FreezeTimer", "Hammer", "Rocket" };
        private static readonly string[] SavedKeys = new[]
            {
                LevelKey, EarnedKey, SpentKey, MetaKey, LivesKey, "GravityPuzzle.Build.State.v2",
                "GravityPuzzle.HomeTutorial.Finished.v1", "GravityPuzzle.ToyStory.Told.v1",
                "GravityPuzzle.BoosterEconomy.LevelReward.20"
            }
            .Concat(Boosters.Select(booster => InventoryKey + booster + ".Count"))
            .Concat(Boosters.Select(booster => InventoryKey + booster + ".Unlocked"))
            .Concat(Boosters.Select(booster => "GravityPuzzle.BoosterEconomy.InitialUnlock." + booster))
            .ToArray();
        private static readonly Type LevelRuntimeType = Type.GetType("GravityLevelRuntime, Assembly-CSharp") ??
            Game("GravityLevelRuntime");
        private static readonly Type PopupType = Game("Presentation.Views.BoosterPurchasePopup");
        private static readonly Type ChestType = Game("Presentation.Views.LevelChestView");
        private static readonly Type HomeType = Game("Presentation.Views.HomeScreenView");
        private static readonly Type ButtonType = Game("BoosterButton");

        private readonly Dictionary<string, object> saved = new Dictionary<string, object>();

        [SetUp]
        public void SetUp()
        {
            saved.Clear();
            foreach (string key in SavedKeys)
            {
                if (!PlayerPrefs.HasKey(key))
                    continue;

                string text = PlayerPrefs.GetString(key, null);
                saved[key] = string.IsNullOrEmpty(text) ? PlayerPrefs.GetInt(key) : (object)text;
            }

            PlayerPrefs.DeleteKey(MetaKey);
            PlayerPrefs.DeleteKey(LivesKey);
            PlayerPrefs.SetInt("GravityPuzzle.HomeTutorial.Finished.v1", 1);
            PlayerPrefs.SetInt("GravityPuzzle.ToyStory.Told.v1", 1);
            foreach (string booster in Boosters)
            {
                PlayerPrefs.SetInt("GravityPuzzle.BoosterEconomy.InitialUnlock." + booster, 1);
                PlayerPrefs.SetInt(InventoryKey + booster + ".Unlocked", 1);
                PlayerPrefs.SetInt(InventoryKey + booster + ".Count", 0);
            }

            SaveLevel(20);
            SaveCoins(1000);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneIsolation.UnloadScenesAndResetStatics();
            foreach (string key in SavedKeys)
            {
                PlayerPrefs.DeleteKey(key);
                if (!saved.TryGetValue(key, out object value))
                    continue;

                if (value is int number)
                    PlayerPrefs.SetInt(key, number);
                else
                    PlayerPrefs.SetString(key, (string)value);
            }

            PlayerPrefs.Save();
            ForgetInventory();
        }

        [UnityTest]
        public IEnumerator UsedUpBooster_ShowsThePlus_AndSellsOne_WhileTheLevelWaits()
        {
            yield return Open(Scene1Path);
            yield return WaitForEntrance();
            object board = Board();
            board.GetType().GetMethod("StartTimer").Invoke(board, null);
            Component hammer = Button("Hammer");
            yield return null;
            Assert.That(Field<GameObject>(hammer, "purchaseBadge").activeInHierarchy, Is.True);
            Assert.That(Badge(hammer).activeInHierarchy, Is.False, "The empty count still shows.");
            Assert.That(Interactable(hammer), Is.True);

            Component popup = Find(PopupType);
            Click(hammer);
            yield return null;
            Assert.That(popup.gameObject.activeInHierarchy, Is.True);
            Assert.That(Text(popup, "titleText"), Is.EqualTo("Hammer"));
            Assert.That(Text(popup, "priceText"), Is.EqualTo("700"));
            Assert.That(Flag(board, "IsTimerPaused"), Is.True);
            Assert.That(Flag(board, "IsDragPaused"), Is.True);

            Press(popup, "buyButton");
            yield return WaitUntilClosed(popup);
            Assert.That(Coins(), Is.EqualTo(300));
            Assert.That(PlayerPrefs.GetInt(InventoryKey + "Hammer.Count"), Is.EqualTo(1));
            Assert.That(Flag(board, "IsTimerPaused"), Is.False);
            Assert.That(Flag(board, "IsDragPaused"), Is.False);
            Assert.That(Field<GameObject>(hammer, "purchaseBadge").activeInHierarchy, Is.False);
            Assert.That(Badge(hammer).activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator EveryUsedUpBooster_OpensItsOwnOffer_AndTooFewCoinsBuyNothing()
        {
            SaveCoins(1000);
            yield return Open(Scene1Path);
            yield return WaitForEntrance();
            Component popup = Find(PopupType);
            foreach ((string booster, string title, string price, bool affordable) in new[]
            {
                ("FreezeTimer", "Freeze Timer", "500", true), ("Rocket", "Rocket", "1900", false)
            })
            {
                Component button = Button(booster);
                Assert.That(Interactable(button), Is.True, booster);
                Click(button);
                yield return null;
                Assert.That(popup.gameObject.activeInHierarchy, Is.True, booster);
                Assert.That(Text(popup, "titleText"), Is.EqualTo(title));
                Assert.That(Text(popup, "priceText"), Is.EqualTo(price));
                Component buy = Field<Component>(popup, "buyButton");
                Assert.That(buy.GetType().GetProperty("interactable").GetValue(buy), Is.EqualTo(affordable));
                Press(popup, "closeButton");
                yield return WaitUntilClosed(popup);
            }

            Assert.That(Coins(), Is.EqualTo(1000));
        }

        [UnityTest]
        public IEnumerator LevelTwenty_OpensAChestOnHome_ThatWasCreditedWithTheWin()
        {
            yield return Open(Scene1Path);
            yield return WaitForEntrance();
            object board = Board();
            board.GetType().GetMethod("StartTimer").Invoke(board, null);
            int levelCoins = (int)LevelRuntimeType.GetProperty("CurrentLevelCoinAmount", Any).GetValue(null);
            board.GetType().GetMethod("CompleteLevel", Any).Invoke(board, null);
            Assert.That(Coins(), Is.EqualTo(1000 + levelCoins + 200));
            Assert.That(PlayerPrefs.GetInt(InventoryKey + "FreezeTimer.Count"), Is.EqualTo(1));

            SaveLevel(21);
            yield return Open(HomePath);
            Component home = Find(HomeType);
            Component chest = Find(ChestType);
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!chest.gameObject.activeInHierarchy)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "The chest never opened.");
                yield return null;
            }

            yield return null;
            Assert.That(Text(home, "coinText"), Is.EqualTo((1000 + levelCoins).ToString()));
            Assert.That(Text(chest, "coinText"), Is.EqualTo("200"));
            Assert.That(Text(chest, "boosterText"), Is.EqualTo("x1"));
            Assert.That(Field<RectTransform>(chest, "livesItem").gameObject.activeSelf, Is.False);

            Press(chest, "continueButton");
            Assert.That(chest.gameObject.activeSelf, Is.False);
            deadline = Time.realtimeSinceStartup + 5f;
            while (Text(home, "coinText") != (1200 + levelCoins).ToString())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "The chest coins never arrived.");
                yield return null;
            }

            Assert.That(Coins(), Is.EqualTo(1200 + levelCoins), "The chest paid twice.");
        }

        private static void SaveLevel(int levelNumber)
        {
            PlayerPrefs.SetInt(LevelKey, levelNumber - 1);
            LevelRuntimeType.GetMethod("ResetCampaignState", Any).Invoke(null, null);
            ForgetInventory();
        }

        private static void SaveCoins(int balance)
        {
            PlayerPrefs.SetInt(EarnedKey, 0);
            PlayerPrefs.SetInt(SpentKey, 0);
            int extra = Coins() - balance;
            PlayerPrefs.SetInt(extra > 0 ? SpentKey : EarnedKey, Math.Abs(extra));
        }

        /// <summary>The inventory remembers what it read; the level reads it again.</summary>
        private static void ForgetInventory()
        {
            Type inventory = Game("Infrastructure.Services.PlayerPrefsBoosterInventory");
            Game("Infrastructure.Services.BoosterInventoryRuntime").GetMethod("Configure", Any)
                .Invoke(null, new[] { Activator.CreateInstance(inventory) });
        }

        /// <summary>The visible button; its prefab has a second one at the root.</summary>
        private static Component Button(string booster)
        {
            return Object.FindObjectsOfType(ButtonType).Cast<Component>().Single(button =>
                button.name.EndsWith("(Enable)") &&
                button.GetType().GetProperty("BoosterType").GetValue(button).ToString() == booster);
        }

        private static GameObject Badge(Component button) => button.transform.Find("Banner_img").gameObject;

        private static bool Interactable(Component boosterButton)
        {
            object button = boosterButton.GetType().GetProperty("ButtonComponent").GetValue(boosterButton);
            return (bool)button.GetType().GetProperty("interactable").GetValue(button);
        }

        private static void Click(Component boosterButton)
        {
            object button = boosterButton.GetType().GetProperty("ButtonComponent").GetValue(boosterButton);
            ((UnityEvent)button.GetType().GetProperty("onClick").GetValue(button)).Invoke();
        }

        private static IEnumerator WaitUntilClosed(Component popup)
        {
            float deadline = Time.realtimeSinceStartup + 5f;
            while (popup.gameObject.activeSelf)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "The popup stayed open.");
                yield return null;
            }
        }

        private static IEnumerator WaitForEntrance()
        {
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (Board() == null || !Flag(Board(), "IsLevelRunning") || Flag(Board(), "IsEntranceInputLocked"))
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "The level never became playable.");
                yield return null;
            }
        }

        private static IEnumerator Open(string path)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
        }

        private static object Board() => Game("PrototypeBoard").GetProperty("Active", Any).GetValue(null);
        private static bool Flag(object owner, string name) => (bool)owner.GetType().GetProperty(name).GetValue(owner);
        private static int Coins() => (int)LevelRuntimeType.GetProperty("CurrentPlayerCoinAmount", Any).GetValue(null);

        private static Component Find(Type type)
        {
            var found = Object.FindObjectOfType(type, true) as Component;
            Assert.That(found, Is.Not.Null, type.Name);
            return found;
        }

        private static void Press(Component owner, string field)
        {
            var button = Field<Component>(owner, field);
            Assert.That(button.GetType().GetProperty("interactable").GetValue(button), Is.True, field);
            ((UnityEvent)button.GetType().GetProperty("onClick").GetValue(button)).Invoke();
        }

        private static string Text(Component owner, string field)
        {
            // SetText fills the mesh, not the text property.
            var label = Field<Component>(owner, field);
            return (string)label.GetType().GetMethod("GetParsedText", Type.EmptyTypes).Invoke(label, null);
        }

        private static T Field<T>(object owner, string name) where T : class
        {
            return owner.GetType().GetField(name, Any).GetValue(owner) as T;
        }

        private static Type Game(string name)
        {
            return Type.GetType("GravityPuzzle." + name + ", Assembly-CSharp", true);
        }
    }
}
#endif
