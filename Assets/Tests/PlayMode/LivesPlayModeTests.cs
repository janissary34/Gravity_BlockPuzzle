#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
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
    /// A lost attempt must cost one life, however it ends, and a player without lives must
    /// get one before a level goes on, wherever it was started from.
    /// </summary>
    public sealed class LivesPlayModeTests
    {
        private const string HomePath = "Assets/Scenes/Home.unity";
        private const string Scene1Path = "Assets/Scenes/Scene1.unity";
        private const string LivesKey = "GravityPuzzle.Lives.State.v1";
        private const string EarnedKey = "GravityPuzzle.PlayerCoins.Earned.v1";
        private const string SpentKey = "GravityPuzzle.PlayerCoins.Spent.v2";
        // Level 5, the one these tests play.
        private const string BoosterRewardKey = "GravityPuzzle.BoosterEconomy.LevelReward.5";
        private const string TutorialKey = "GravityPuzzle.HomeTutorial.Finished.v1";
        private const string StoryKey = "GravityPuzzle.ToyStory.Told.v1";
        private const int StartCoins = 1000;
        private const int RefillCost = 900;
        private const float TimeoutSeconds = 30f;
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static readonly string[] SavedKeys =
        {
            "GravityPuzzle.Campaign.CurrentLevelIndex", EarnedKey, SpentKey,
            "GravityPuzzle.Meta.State.v1", "GravityPuzzle.Build.State.v2", LivesKey, BoosterRewardKey,
            TutorialKey, StoryKey
        };
        private static readonly Type LevelRuntimeType = Type.GetType("GravityLevelRuntime, Assembly-CSharp") ??
            Game("GravityLevelRuntime");
        private static readonly Type PopupType = Game("Presentation.Views.OutOfLivesPopup");
        private static readonly Type PillType = Game("Presentation.Views.LivesPillView");
        private static readonly Type TimerType = Game("LevelTimerUI");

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

            PlayerPrefs.SetInt(EarnedKey, 0);
            PlayerPrefs.SetInt(SpentKey, 0);
            int extra = Coins() - StartCoins;
            PlayerPrefs.SetInt(extra > 0 ? SpentKey : EarnedKey, Math.Abs(extra));
            PlayerPrefs.SetInt("GravityPuzzle.Campaign.CurrentLevelIndex", 4);
            PlayerPrefs.DeleteKey("GravityPuzzle.Meta.State.v1");
            // Already claimed, so a win here grants no booster.
            PlayerPrefs.SetInt(BoosterRewardKey, 1);
            PlayerPrefs.SetInt(TutorialKey, 1);
            PlayerPrefs.SetInt(StoryKey, 1);
            LevelRuntimeType.GetMethod("ResetCampaignState", Any).Invoke(null, null);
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
        }

        [UnityTest]
        public IEnumerator Home_WithoutLives_SellsARefill_BeforeTheLevelOpens()
        {
            SaveLives(missing: 5);
            yield return Open(HomePath);
            Component home = Find(Game("Presentation.Views.HomeScreenView"));
            Component popup = Find(PopupType);
            Assert.That(Text(Find(PillType), "countText"), Is.EqualTo("0"));

            Press(home, "playButton");
            yield return null;
            Assert.That(popup.gameObject.activeInHierarchy, Is.True, "The level opened without a life.");
            Assert.That(Text(popup, "refillPriceText"), Is.EqualTo("900"));

            Press(popup, "closeButton");
            yield return WaitUntilClosed(popup);
            Assert.That(Coins(), Is.EqualTo(StartCoins));

            Press(home, "playButton");
            yield return null;
            Press(popup, "refillButton");
            yield return WaitUntilClosed(popup);
            Assert.That(Coins(), Is.EqualTo(StartCoins - RefillCost));
            Assert.That(Text(home, "coinText"), Is.EqualTo("100"));
            Assert.That(Text(Find(PillType), "countText"), Is.EqualTo("5"));
            Assert.That(Text(Find(PillType), "timeText"), Is.EqualTo("MAX"));

            Press(home, "playButton");
            yield return WaitForScene("Scene1");
        }

        [UnityTest]
        public IEnumerator LostAttempt_CostsOneLife_OnceAndOnlyAfterTheFirstMove()
        {
            SaveLives(missing: 0);
            yield return Open(Scene1Path);
            Component timer = Find(TimerType);
            yield return WaitForEntrance();
            object board = Board();

            board.GetType().GetMethod("RecordRetry").Invoke(board, null);
            Assert.That(MissingLives(), Is.Zero, "Nothing was tried yet.");

            timer.GetType().GetMethod("OpenRetryConfirmation").Invoke(timer, null);
            Assert.That(Warning(timer), Is.EqualTo("You will lose 1 life!"), "The authored warning always stays.");
            timer.GetType().GetMethod("CloseRetryConfirmation").Invoke(timer, null);
            board.GetType().GetMethod("StartTimer").Invoke(board, null);
            timer.GetType().GetMethod("ShowFailPopup").Invoke(timer, null);
            yield return null;
            Assert.That(MissingLives(), Is.EqualTo(1));
            Assert.That(Text(Field<Component>(timer, "failPanelLives"), "countText"), Is.EqualTo("4"));

            board.GetType().GetMethod("RecordRetry").Invoke(board, null);
            Assert.That(MissingLives(), Is.EqualTo(1), "Trying again after the loss cost a second life.");
        }

        [UnityTest]
        public IEnumerator AttemptBegunWithUnlimitedLives_IsFree_EvenIfTheyEndDuringIt()
        {
            SaveLives(missing: 1, unlimitedSeconds: 600);
            yield return Open(Scene1Path);
            Component timer = Find(TimerType);
            yield return WaitForEntrance();
            object board = Board();
            board.GetType().GetMethod("StartTimer").Invoke(board, null);
            object lives = Field<object>(board, "playerLives");
            Assert.That(Flag(lives, "HasUnlimitedLives"), Is.True);

            FieldInfo state = lives.GetType().GetField("state", Any);
            object ended = state.GetValue(lives);
            ended.GetType().GetField("unlimitedUntil").SetValue(ended, 0L);
            state.SetValue(lives, ended);
            Assert.That(Flag(lives, "HasUnlimitedLives"), Is.False);

            timer.GetType().GetMethod("ShowFailPopup").Invoke(timer, null);
            Assert.That(lives.GetType().GetProperty("Lives").GetValue(lives), Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator ThirdWinInARow_StartsUnlimitedLives_ShownOnHome()
        {
            SaveLives(missing: 2);
            PlayerPrefs.SetString("GravityPuzzle.Meta.State.v1", "{\"winStreak\":2}");
            yield return Open(Scene1Path);
            yield return WaitForEntrance();
            object board = Board();
            board.GetType().GetMethod("StartTimer").Invoke(board, null);
            board.GetType().GetMethod("CompleteLevel", Any).Invoke(board, null);
            object lives = Field<object>(board, "playerLives");
            Assert.That(lives.GetType().GetProperty("UnlimitedSecondsLeft").GetValue(lives), Is.InRange(890, 900));

            yield return Open(HomePath);
            Component pill = Find(PillType);
            Assert.That(Field<GameObject>(pill, "infiniteHeart").activeInHierarchy, Is.True);
            Assert.That(Field<GameObject>(pill, "heart").activeSelf, Is.False);
            Assert.That(Text(pill, "timeText"), Does.Match("^1[45]:"));
        }

        [UnityTest]
        public IEnumerator Retry_ThatCostsTheLastLife_LeadsToHome_WhenThePlayerGivesUp()
        {
            SaveLives(missing: 4);
            yield return Open(Scene1Path);
            Component timer = Find(TimerType);
            yield return WaitForEntrance();
            object board = Board();
            board.GetType().GetMethod("StartTimer").Invoke(board, null);

            timer.GetType().GetMethod("OnRetryClicked").Invoke(timer, null);
            yield return null;
            Component popup = Find(PopupType);
            Assert.That(popup.gameObject.activeInHierarchy, Is.True);
            Assert.That(IsGameOver(), Is.True, "The board behind the popup still takes input.");
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Scene1"));

            Press(popup, "closeButton");
            yield return WaitForScene("Home");
        }

        [UnityTest]
        public IEnumerator Quit_AsksFirst_ThenCostsOneLifeAndTheStreak_AndOpensHome()
        {
            SaveLives(missing: 0);
            PlayerPrefs.SetString("GravityPuzzle.Meta.State.v1", "{\"winStreak\":2}");
            yield return Open(Scene1Path);
            yield return WaitForEntrance();
            object board = Board();
            board.GetType().GetMethod("StartTimer").Invoke(board, null);
            Component settings = OpenSettings();
            Component popup = Find(Game("Presentation.Views.QuitLevelPopup"));

            Press(settings, "quitButton");
            yield return null;
            Component panel = Field<Component>(popup, "panel");
            Assert.That(panel.gameObject.activeInHierarchy, Is.True);
            Assert.That(Flag(board, "IsTimerPaused"), Is.True);

            Press(popup, "closeButton");
            yield return WaitUntilClosed(panel);
            Assert.That(settings.gameObject.activeInHierarchy, Is.True, "Closing the question also closed the settings.");
            Assert.That(MissingLives(), Is.Zero);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Scene1"));

            Press(settings, "quitButton");
            yield return null;
            Press(popup, "quitButton");
            Press(popup, "quitButton");
            Assert.That(MissingLives(), Is.EqualTo(1));
            Assert.That(PlayerPrefs.GetString("GravityPuzzle.Meta.State.v1"), Does.Contain("\"winStreak\":0"));
            yield return WaitForScene("Home");
            yield return null;
            Assert.That(Text(Find(PillType), "countText"), Is.EqualTo("4"));
            Component homeSettings = Find(Game("Presentation.Views.SettingsPopupView"));
            Assert.That(Field<Component>(homeSettings, "quitButton").gameObject.activeSelf, Is.False,
                "Home has no level to quit.");
        }

        [UnityTest]
        public IEnumerator Quit_BeforeTheFirstMove_IsFree()
        {
            SaveLives(missing: 0);
            yield return Open(Scene1Path);
            yield return WaitForEntrance();
            Press(OpenSettings(), "quitButton");
            yield return null;
            Press(Find(Game("Presentation.Views.QuitLevelPopup")), "quitButton");
            yield return WaitForScene("Home");
            Assert.That(MissingLives(), Is.Zero);
        }

        [UnityTest]
        public IEnumerator LevelOpenedWithoutLives_WaitsForALife_ThenGoesOn()
        {
            SaveLives(missing: 5);
            yield return Open(Scene1Path);
            Component popup = Find(PopupType);
            Assert.That(popup.gameObject.activeInHierarchy, Is.True);
            Assert.That(IsGameOver(), Is.True);

            Press(popup, "adButton");
            Assert.That(MissingLives(), Is.EqualTo(4));
            Assert.That(IsGameOver(), Is.False);
            yield return WaitUntilClosed(popup);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Scene1"));
        }

        [UnityTest]
        public IEnumerator Popup_ClosesByItself_WhenALifeCameBack()
        {
            SaveLives(missing: 5, refillSecondsLeft: 2);
            yield return Open(HomePath);
            Press(Find(Game("Presentation.Views.HomeScreenView")), "playButton");
            yield return null;
            Component popup = Find(PopupType);
            Assert.That(popup.gameObject.activeInHierarchy, Is.True);

            yield return WaitUntilClosed(popup);
            Assert.That(Text(Find(PillType), "countText"), Is.EqualTo("1"));
        }

        private static void SaveLives(int missing, int refillSecondsLeft = 1500, int unlimitedSeconds = 0)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long started = now - (1800 - refillSecondsLeft);
            PlayerPrefs.SetString(LivesKey, "{\"missingLives\":" + missing + ",\"refillStartedAt\":" + started +
                ",\"unlimitedUntil\":" + (now + unlimitedSeconds) + "}");
        }

        private static int MissingLives()
        {
            string json = PlayerPrefs.GetString(LivesKey);
            int start = json.IndexOf("\"missingLives\":", StringComparison.Ordinal) + 15;
            return int.Parse(json.Substring(start, json.IndexOf(',', start) - start));
        }

        /// <summary>Through the HUD, because the scene holds a second settings panel that nothing opens.</summary>
        private static Component OpenSettings()
        {
            foreach (Object found in Object.FindObjectsOfType(Game("SettingsPanelButton"), true))
            {
                var button = (Component)found;
                if (!button.gameObject.activeInHierarchy || button.transform.parent.name != "UI_Settings")
                    continue;

                button.GetType().GetMethod("ToggleSettingsPanel").Invoke(button, null);
                Component settings = Field<GameObject>(button, "settingsPanel")
                    .GetComponent(Game("Presentation.Views.SettingsPopupView"));
                Assert.That(settings.gameObject.activeInHierarchy, Is.True);
                Assert.That(Field<Component>(settings, "quitButton").gameObject.activeInHierarchy, Is.True);
                return settings;
            }

            Assert.Fail("The HUD has no settings button.");
            return null;
        }

        private static string Warning(Component timer)
        {
            Component text = Field<GameObject>(timer, "retryConfirmationPanel").transform
                .Find("Retry_title").GetComponent("TextMeshProUGUI");
            return (string)text.GetType().GetProperty("text").GetValue(text);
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

        private static IEnumerator WaitForScene(string name)
        {
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (SceneManager.GetActiveScene().name != name || !SceneManager.GetActiveScene().isLoaded)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), $"'{name}' never opened.");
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
        private static bool IsGameOver() => (bool)TimerType.GetProperty("IsGameOver", Any).GetValue(null);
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
