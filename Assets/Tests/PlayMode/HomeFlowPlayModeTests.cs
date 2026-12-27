#if UNITY_EDITOR
using System;
using System.Collections;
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
    /// Home must show the saved campaign and rewards, stand between two levels only when
    /// its switch is on, and the loading cover must pick the right look for each trip.
    /// </summary>
    public sealed class HomeFlowPlayModeTests
    {
        private const string HomePath = "Assets/Scenes/Home.unity";
        private const string Scene1Path = "Assets/Scenes/Scene1.unity";
        private const string SplashPath = "Assets/Scenes/Splash.unity";
        private const string LevelIndexKey = "GravityPuzzle.Campaign.CurrentLevelIndex";
        private const string MetaKey = "GravityPuzzle.Meta.State.v1";
        private const int LevelNumber = 18;
        private const float TimeoutSeconds = 30f;
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static readonly Type BoardType = Game("PrototypeBoard");
        private static readonly Type LevelRuntimeType = Type.GetType("GravityLevelRuntime, Assembly-CSharp") ??
            Game("GravityLevelRuntime");
        private static readonly Type CoverType = Game("Presentation.Views.SplashScreenController");
        private static readonly Type HomeType = Game("Presentation.Views.HomeScreenView");
        private static readonly Type CollectType = Game("Presentation.Views.HomeRewardCollectView");
        private static readonly Type BootstrapType = Game("Bootstrap.HomeBootstrap");

        private int? savedLevelIndex;
        private string savedMeta;
        private object changedConfig;
        private FieldInfo changedField;
        private object changedValue;

        [SetUp]
        public void SetUp()
        {
            savedLevelIndex = PlayerPrefs.HasKey(LevelIndexKey) ? PlayerPrefs.GetInt(LevelIndexKey) : (int?)null;
            savedMeta = PlayerPrefs.HasKey(MetaKey) ? PlayerPrefs.GetString(MetaKey) : null;
            PlayerPrefs.SetInt(LevelIndexKey, LevelNumber - 1);
            PlayerPrefs.SetString(MetaKey, "{\"winStreak\":2,\"piggyBankCoins\":1300}");
            LevelRuntimeType.GetMethod("ResetCampaignState", Any).Invoke(null, null);
            changedConfig = null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            changedField?.SetValue(changedConfig, changedValue);
            changedField = null;
            MonoBehaviour cover = CurrentCover();
            if (cover != null)
                Object.Destroy(cover.gameObject);
            yield return PlayModeSceneIsolation.UnloadScenesAndResetStatics();

            if (savedLevelIndex.HasValue)
                PlayerPrefs.SetInt(LevelIndexKey, savedLevelIndex.Value);
            else
                PlayerPrefs.DeleteKey(LevelIndexKey);
            if (savedMeta != null)
                PlayerPrefs.SetString(MetaKey, savedMeta);
            else
                PlayerPrefs.DeleteKey(MetaKey);
            PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator Home_ShowsTheSavedState_AndPlayOpensThatLevel()
        {
            yield return Load(HomePath);
            yield return null;

            Component home = FindInScenes(HomeType);
            Assert.That(Text(home, "playButtonText"), Is.EqualTo("Level 18"));
            Assert.That(Text(home, "levelTagText"), Is.EqualTo("Lv. 18"));
            Assert.That(Text(home, "chestLevelText"), Is.EqualTo("Lv. 50"));
            Assert.That(Text(home, "piggyBankText"), Is.EqualTo("1300/3000"));
            Assert.That(Text(home, "coinText"),
                Is.EqualTo(LevelRuntimeType.GetProperty("CurrentPlayerCoinAmount", Any).GetValue(null).ToString()));
            Assert.That(Field<RectTransform>(home, "chestFill").anchorMax.x, Is.EqualTo(18f / 50f).Within(.001f));
            Component preview = FindInScenes(Game("Presentation.Views.LevelPreviewGraphic"));
            Assert.That((int)preview.GetType().GetProperty("CellCount").GetValue(preview), Is.GreaterThan(0));

            Press(Field<Component>(home, "playButton"));
            yield return WaitForScene("Scene1");
            Assert.That(CurrentLevelNumber(), Is.EqualTo(LevelNumber));
        }

        [UnityTest]
        public IEnumerator WonLevel_CollectsItsRewards_OnTime_AndOnlyOnce()
        {
            SaveUnshownReceipt(LevelNumber - 1);
            yield return OpenHome();
            Component home = FindInScenes(HomeType);
            AssertShown(home, level: 17, coins: Balance() - 40, piggyBank: 1250);
            Assert.That(FlowState(), Is.EqualTo("Collecting"));

            float started = Time.realtimeSinceStartup;
            while (FlowState() == "Collecting")
            {
                Assert.That(Time.realtimeSinceStartup - started, Is.LessThan(6f), "The collection never ended.");
                yield return null;
            }

            Assert.That(Time.realtimeSinceStartup - started, Is.GreaterThan(1.5f), "The collection was cut short.");
            AssertCollected(home);

            yield return OpenHome();
            Assert.That(FlowState(), Is.EqualTo("Idle"), "The same rewards were collected again.");
            AssertCollected(FindInScenes(HomeType));
        }

        [UnityTest]
        public IEnumerator TapDuringTheCollection_ShowsItsResultAtOnce([Values(0f, .45f, 1.4f)] float after)
        {
            SaveUnshownReceipt(LevelNumber - 1);
            yield return OpenHome();
            yield return new WaitForSecondsRealtime(after);
            Component collect = FindInScenes(CollectType);
            Assert.That(TapReaches(collect), Is.True, "Something covers the tap area.");

            CollectType.GetMethod("OnPointerDown").Invoke(collect, new object[] { null });
            Assert.That(FlowState(), Is.EqualTo("Idle"));
            yield return null;
            AssertCollected(FindInScenes(HomeType));
            Assert.That(TapReaches(collect), Is.False, "The tap area stayed in the way.");
        }

        [UnityTest]
        public IEnumerator PlayDuringTheCollection_StartsTheNextLevel()
        {
            SaveUnshownReceipt(LevelNumber - 1);
            yield return OpenHome();
            yield return new WaitForSecondsRealtime(.6f);
            Press(Field<Component>(FindInScenes(HomeType), "playButton"));

            yield return WaitForScene("Scene1");
            Assert.That(CurrentLevelNumber(), Is.EqualTo(LevelNumber));
        }

        [UnityTest]
        public IEnumerator ReceiptOfAnotherLevel_IsNotCollected()
        {
            SaveUnshownReceipt(LevelNumber - 5);
            yield return OpenHome();

            Assert.That(FlowState(), Is.EqualTo("Idle"));
            AssertCollected(FindInScenes(HomeType));
        }

        [UnityTest]
        public IEnumerator CollectionSwitchedOff_HomeOpensWithEverythingCounted()
        {
            SaveUnshownReceipt(LevelNumber - 1);
            // After the scene's Awake and before its Start.
            void SwitchOff(Scene scene, LoadSceneMode mode) => Change(
                Field<object>(FindInScenes(BootstrapType), "uiFlowConfig"), "collectRewardsOnHome", false);
            SceneManager.sceneLoaded += SwitchOff;
            yield return OpenHome();
            SceneManager.sceneLoaded -= SwitchOff;

            Assert.That(FlowState(), Is.EqualTo("Idle"));
            AssertCollected(FindInScenes(HomeType));
            Assert.That(PlayerPrefs.GetString(MetaKey), Does.Contain("\"levelNumber\":0"), "The receipt still waits.");
        }

        [UnityTest]
        public IEnumerator FeaturesThatDoNotExistYet_TakeNoInput()
        {
            yield return Load(HomePath);

            int locked = 0;
            Type buttonType = Type.GetType("UnityEngine.UI.Button, UnityEngine.UI", true);
            Type graphicType = Type.GetType("UnityEngine.UI.Graphic, UnityEngine.UI", true);
            foreach (RectTransform item in Object.FindObjectsOfType<RectTransform>())
            {
                if (!item.name.EndsWith("(Soon)", StringComparison.Ordinal))
                    continue;
                locked++;
                Assert.That(item.GetComponentInChildren(buttonType), Is.Null, item.name);
                foreach (Component graphic in item.GetComponentsInChildren(graphicType))
                    Assert.That((bool)graphicType.GetProperty("raycastTarget").GetValue(graphic), Is.False, item.name);
            }

            Assert.That(locked, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator SettingsButton_OpensAndClosesTheSharedPanel()
        {
            yield return Load(HomePath);
            Component settings = FindInScenes(Game("SettingsPanelButton"));
            var panel = Field<GameObject>(settings, "settingsPanel");
            Assert.That(panel.activeSelf, Is.False);

            Press(Field<Component>(settings, "settingsButton"));
            yield return new WaitForSecondsRealtime(1f);
            Assert.That(panel.activeSelf, Is.True);

            settings.GetType().GetMethod("CloseSettingsPanel").Invoke(settings, null);
            yield return new WaitForSecondsRealtime(1f);
            Assert.That(panel.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator ClaimedWin_GoesHome_WithTheNextLevelReady()
        {
            yield return LeaveAWonLevel(showHome: true);
            yield return WaitForScene("Home");
            yield return null;

            Assert.That(Text(FindInScenes(HomeType), "playButtonText"), Is.EqualTo("Level 19"));
        }

        [UnityTest]
        public IEnumerator Claim_FliesTheCoinsOnTheRewardScreen_OnlyWhenHomeDoesNotCollectThem(
            [Values(true, false)] bool collectOnHome)
        {
            yield return Load(Scene1Path);
            yield return null;
            object board = BoardType.GetProperty("Active", Any).GetValue(null);
            Change(Field<object>(Field<Component>(board, "winFlow"), "config"), "collectRewardsOnHome", collectOnHome);
            BoardType.GetField("awardedCoinReward", Any).SetValue(board, 40);
            var flight = Field<Component>(board, "winCoinRewardPresentation");
            FieldInfo playing = flight.GetType().GetField("playing", Any);

            BoardType.GetMethod("LoadNextLevelFromWinPanel", Any, null, Type.EmptyTypes, null).Invoke(board, null);
            bool flew = false;
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (SceneManager.GetActiveScene().name != "Home")
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Home never opened.");
                flew |= flight != null && (bool)playing.GetValue(flight);
                yield return null;
            }

            Assert.That(flew, Is.EqualTo(!collectOnHome));
        }

        [UnityTest]
        public IEnumerator HomeSwitchedOff_ClaimedWinGoesStraightToTheNextLevel()
        {
            yield return LeaveAWonLevel(showHome: false);
            yield return null;
            yield return WaitForScene("Scene1");

            Assert.That(FindInScenes(HomeType), Is.Null);
            Assert.That(CurrentLevelNumber(), Is.EqualTo(LevelNumber + 1));
        }

        [UnityTest]
        public IEnumerator LoadingCover_KeepsTheStartupPicture_AndUsesItsOwnLookBetweenScreens(
            [Values(true, false)] bool useNewLook)
        {
            yield return Load(SplashPath);
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (CurrentCover() == null || !(bool)CoverType.GetProperty("IsCovering").GetValue(CurrentCover()))
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "The cover never closed.");
                yield return null;
            }

            MonoBehaviour cover = CurrentCover();
            var look = Field<GameObject>(cover, "transitionLook");
            var startup = Field<GameObject[]>(cover, "startupLook");
            Assert.That(look.activeSelf, Is.False, "The game must start with the title picture.");
            Assert.That(startup, Is.Not.Empty);
            Assert.That(startup[0].activeSelf, Is.True);

            cover.StopAllCoroutines();
            Change(Field<object>(cover, "flowConfig"), "useNewLoadingLook", useNewLook);
            CoverType.GetMethod("TransitionToScene").Invoke(cover, new object[] { "Home" });
            Assert.That(look.activeSelf, Is.EqualTo(useNewLook));
            foreach (GameObject part in startup)
                Assert.That(part.activeSelf, Is.EqualTo(!useNewLook), part.name);

            // Batch mode never reaches WaitForEndOfFrame, so the opening is started here.
            cover.StopAllCoroutines();
            yield return cover.StartCoroutine((IEnumerator)CoverType.GetMethod("OpenCover", Any).Invoke(cover, null));
            Assert.That(look.activeSelf, Is.False, "The look kept animating behind the open cover.");
        }

        private IEnumerator LeaveAWonLevel(bool showHome)
        {
            yield return Load(Scene1Path);
            yield return null;
            object board = BoardType.GetProperty("Active", Any).GetValue(null);
            Component flow = Field<Component>(board, "winFlow");
            Change(Field<object>(flow, "config"), "showHome", showHome);
            BoardType.GetMethod("LoadNextLevelAfterWinPanel", Any).Invoke(board, null);
        }

        /// <summary>A won level that led to the saved piggy bank, with 40 coins in the balance.</summary>
        private static void SaveUnshownReceipt(int wonLevel)
        {
            PlayerPrefs.SetString(MetaKey,
                "{\"winStreak\":2,\"piggyBankCoins\":1300,\"unshownReceipt\":{\"levelNumber\":" + wonLevel +
                ",\"coinReward\":40,\"blockCount\":64,\"streakBefore\":1,\"streakAfter\":2,\"streakStored\":2," +
                "\"piggyBankBefore\":1250,\"piggyBankAfter\":1300}}");
        }

        private static void AssertShown(Component home, int level, int coins, int piggyBank)
        {
            Assert.That(Text(home, "playButtonText"), Is.EqualTo("Level " + level));
            Assert.That(Text(home, "levelTagText"), Is.EqualTo("Lv. " + level));
            Assert.That(Text(home, "coinText"), Is.EqualTo(coins.ToString()));
            Assert.That(Text(home, "piggyBankText"), Is.EqualTo(piggyBank + "/3000"));
        }

        private static void AssertCollected(Component home)
        {
            AssertShown(home, LevelNumber, Balance(), 1300);
            Assert.That(Field<RectTransform>(home, "chestFill").anchorMax.x, Is.EqualTo(LevelNumber / 50f).Within(.001f));
            Component collect = FindInScenes(CollectType);
            foreach (string part in new[] { "playSlot", "piggyBankIcon", "blockTarget", "streakRewardIcon", "levelPreview" })
                Assert.That(Field<RectTransform>(collect, part).localScale, Is.EqualTo(Vector3.one), part);
            foreach (string part in new[] { "buttonFlash", "piggyCoin", "block", "coinAmountText", "blockAmountText" })
                Assert.That(Field<Component>(collect, part).gameObject.activeSelf, Is.False, part);
        }

        private static bool TapReaches(Component collect)
        {
            var graphic = Field<Component>(collect, "tapArea");
            return (bool)graphic.GetType().GetProperty("raycastTarget").GetValue(graphic);
        }

        private static int Balance()
        {
            return (int)LevelRuntimeType.GetProperty("CurrentPlayerCoinAmount", Any).GetValue(null);
        }

        private static string FlowState()
        {
            object flow = Field<object>(FindInScenes(BootstrapType), "flow");
            return flow.GetType().GetProperty("State").GetValue(flow).ToString();
        }

        /// <summary>Changed in memory only; the asset on disk keeps its value.</summary>
        private void Change(object config, string field, object value)
        {
            changedConfig = config;
            changedField = config.GetType().GetField(field, Any);
            changedValue = changedField.GetValue(config);
            changedField.SetValue(config, value);
        }

        /// <summary>Returns once the scene's Start has run.</summary>
        private static IEnumerator OpenHome()
        {
            yield return Load(HomePath);
            yield return null;
        }

        private static AsyncOperation Load(string path)
        {
            return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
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

        private static int CurrentLevelNumber()
        {
            return (int)LevelRuntimeType.GetProperty("CurrentLevelNumber", Any).GetValue(null);
        }

        private static MonoBehaviour CurrentCover()
        {
            return CoverType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)
                .GetValue(null) as MonoBehaviour;
        }

        private static Component FindInScenes(Type type)
        {
            return Object.FindObjectOfType(type) as Component;
        }

        private static void Press(Component button)
        {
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
