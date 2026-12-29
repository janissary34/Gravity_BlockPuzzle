#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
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
        private const string BuildKey = "GravityPuzzle.Build.State.v2";
        private const string LivesKey = "GravityPuzzle.Lives.State.v1";
        private const string PreviewPathKey = "GravityPuzzle.PreviewLevelPath";
        private const string PreviewedLevelPath = "Assets/Levels/Campaign/Level8.asset";
        private const string TutorialKey = "GravityPuzzle.HomeTutorial.Finished.v1";
        private const string StoryKey = "GravityPuzzle.ToyStory.Told.v1";
        private const int FirstToyBlocks = 37;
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
        private string savedBuild;
        private string savedLives;
        private int savedTutorial;
        private int savedStory;
        private object changedConfig;
        private FieldInfo changedField;
        private object changedValue;
        private bool offeredLives;

        [SetUp]
        public void SetUp()
        {
            savedLevelIndex = PlayerPrefs.HasKey(LevelIndexKey) ? PlayerPrefs.GetInt(LevelIndexKey) : (int?)null;
            savedMeta = PlayerPrefs.HasKey(MetaKey) ? PlayerPrefs.GetString(MetaKey) : null;
            savedBuild = PlayerPrefs.HasKey(BuildKey) ? PlayerPrefs.GetString(BuildKey) : null;
            savedLives = PlayerPrefs.HasKey(LivesKey) ? PlayerPrefs.GetString(LivesKey) : null;
            PlayerPrefs.DeleteKey(LivesKey);
            savedTutorial = PlayerPrefs.GetInt(TutorialKey, 0);
            savedStory = PlayerPrefs.GetInt(StoryKey, 0);
            PlayerPrefs.SetInt(StoryKey, 1);
            PlayerPrefs.SetInt(TutorialKey, 1);
            PlayerPrefs.SetInt(LevelIndexKey, LevelNumber - 1);
            PlayerPrefs.SetString(MetaKey, "{\"winStreak\":2,\"piggyBankCoins\":1300,\"collectedBlocks\":100}");
            SaveBuild(placed: 10);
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
            if (savedBuild != null)
                PlayerPrefs.SetString(BuildKey, savedBuild);
            else
                PlayerPrefs.DeleteKey(BuildKey);
            if (savedLives != null)
                PlayerPrefs.SetString(LivesKey, savedLives);
            else
                PlayerPrefs.DeleteKey(LivesKey);
            PlayerPrefs.SetInt(TutorialKey, savedTutorial);
            PlayerPrefs.SetInt(StoryKey, savedStory);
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
            Assert.That(Text(home, "blockCountText"), Is.EqualTo("90"));
            var structure = Field<Component>(FindInScenes(BootstrapType), "buildPreview");
            Assert.That(structure.GetType().GetProperty("BuiltBlocks").GetValue(structure), Is.EqualTo(10));

            Press(Field<Component>(home, "playButton"));
            yield return WaitForScene("Scene1");
            Assert.That(CurrentLevelNumber(), Is.EqualTo(LevelNumber));
        }

        [UnityTest]
        public IEnumerator BuildSwitchedOff_HomeShowsTheNextLevelInstead()
        {
            void SwitchOff(Scene scene, LoadSceneMode mode) => Change(
                Field<object>(FindInScenes(BootstrapType), "uiFlowConfig"), "showBuild", false);
            SceneManager.sceneLoaded += SwitchOff;
            yield return OpenHome();
            SceneManager.sceneLoaded -= SwitchOff;

            Component preview = FindInScenes(Game("Presentation.Views.LevelPreviewGraphic"));
            Assert.That((int)preview.GetType().GetProperty("CellCount").GetValue(preview), Is.GreaterThan(0));
            Component home = FindInScenes(HomeType);
            Assert.That(Field<GameObject>(home, "blockBadge").activeSelf, Is.False);
            object button = Field<Component>(home, "buildButton");
            Assert.That(button.GetType().GetProperty("interactable").GetValue(button), Is.False);
        }

        [UnityTest]
        public IEnumerator HoldingTheBuildButton_BuildsUntilItIsReleased_AndIsSaved()
        {
            yield return OpenHome();
            Component home = FindInScenes(HomeType);
            Assert.That(TopmostAt(Field<Component>(home, "buildButton")), Is.EqualTo("Medallion"));
            Press(Field<Component>(home, "buildButton"));
            Assert.That(FlowState(), Is.EqualTo("Building"));
            yield return WaitForOpenBuildScreen();
            Component screen = FindInScenes(Game("Presentation.Views.BuildScreenView"));
            Component hold = Field<Component>(screen, "holdButton");
            Assert.That(TopmostAt(hold), Is.EqualTo("HoldButton"));

            var pile = Field<RectTransform>(screen, "blockPile");
            Vector2 pileRest = pile.anchoredPosition;
            float deepestDip = 0f;

            Hold(hold, true);
            for (float end = Time.realtimeSinceStartup + .8f; Time.realtimeSinceStartup < end;)
            {
                yield return null;
                Assert.That(pile.anchoredPosition.x, Is.EqualTo(pileRest.x).Within(.01f), "The pile trembles sideways.");
                Assert.That(pile.localScale, Is.EqualTo(Vector3.one));
                deepestDip = Mathf.Max(deepestDip, pileRest.y - pile.anchoredPosition.y);
            }
            Hold(hold, false);
            Assert.That(deepestDip, Is.GreaterThan(1f), "The pile does not react to the hold.");
            int placed = JsonUtility.FromJson<SavedBuild>(PlayerPrefs.GetString(BuildKey)).placedBlocks;
            Assert.That(placed, Is.GreaterThan(12));
            yield return new WaitForSecondsRealtime(.6f);
            Assert.That(Text(screen, "progressText"), Is.EqualTo(placed + "/" + FirstToyBlocks), "Blocks kept coming or got lost.");
            Assert.That(Vector2.Distance(pile.anchoredPosition, pileRest), Is.LessThan(.01f));

            Press(Field<Component>(screen, "closeButton"));
            Assert.That(FlowState(), Is.EqualTo("Idle"));
            Assert.That(screen.gameObject.activeSelf, Is.False);
            yield return null;
            Assert.That(Text(home, "blockCountText"), Is.EqualTo((100 - placed).ToString()));
        }

        [UnityTest]
        public IEnumerator LastBlock_PaysTheCoins_AndLeadsToTheNextStructure()
        {
            SaveBuild(placed: FirstToyBlocks - 2);
            yield return OpenHome();
            int coins = Balance();
            Component home = FindInScenes(HomeType);
            Press(Field<Component>(home, "buildButton"));
            yield return WaitForOpenBuildScreen();
            Component screen = FindInScenes(Game("Presentation.Views.BuildScreenView"));
            Component hold = Field<Component>(screen, "holdButton");
            Hold(hold, true);
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!Field<GameObject>(screen, "finishedArea").activeSelf)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "The structure was never finished.");
                yield return null;
            }

            Assert.That(Balance(), Is.EqualTo(coins + 100));
            Press(Field<Component>(screen, "continueButton"));
            yield return null;
            Assert.That(Text(screen, "titleText"), Is.EqualTo("Stacking Rings"));
            Assert.That(Text(screen, "progressText"), Does.StartWith("0/"));

            Press(Field<Component>(screen, "closeButton"));
            yield return null;
            Assert.That(Text(home, "coinText"), Is.EqualTo((coins + 100).ToString()));
        }

        [UnityTest]
        public IEnumerator BlocksRunOutDuringTheHold_LeavesByItself_AndTheScreenOpensAgain()
        {
            SaveBuild(placed: 10, spent: 97);
            yield return OpenHome();
            Component home = FindInScenes(HomeType);
            Press(Field<Component>(home, "buildButton"));
            yield return WaitForOpenBuildScreen();
            Component screen = FindInScenes(Game("Presentation.Views.BuildScreenView"));
            Component hold = Field<Component>(screen, "holdButton");
            Hold(hold, true);
            yield return WaitForFlow("Idle");
            Hold(hold, false);
            Assert.That(screen.gameObject.activeSelf, Is.False);
            Assert.That(JsonUtility.FromJson<SavedBuild>(PlayerPrefs.GetString(BuildKey)).placedBlocks, Is.EqualTo(13));
            Assert.That(Text(screen, "progressText"), Is.EqualTo("13/" + FirstToyBlocks), "It left before the last block landed.");
            yield return null;
            Assert.That(Text(home, "blockCountText"), Is.EqualTo("0"));

            foreach (string button in new[] { "outsideButton", "closeButton" })
            {
                Press(Field<Component>(home, "buildButton"));
                Press(Field<Component>(screen, "outsideButton"));
                Assert.That(FlowState(), Is.EqualTo("Building"), "A double tap on Home closed the screen again.");
                yield return new WaitForSecondsRealtime(1.2f);
                Assert.That(FlowState(), Is.EqualTo("Building"), "The screen left although the player opened it.");
                Assert.That(Field<GameObject>(screen, "emptyArea").activeSelf, Is.True);
                Assert.That(TopmostAt(Field<Component>(screen, "structure")), Is.EqualTo("Backdrop"));
                Press(Field<Component>(screen, button));
                Assert.That(FlowState(), Is.EqualTo("Idle"), button);
            }
        }

        [UnityTest]
        public IEnumerator BuildScreen_GrowsOutOfTheMedallion_AndTakesAnEarlyHold()
        {
            yield return OpenHome();
            Component medallion = Field<Component>(FindInScenes(HomeType), "buildButton");
            Press(medallion);
            Component screen = FindInScenes(Game("Presentation.Views.BuildScreenView"));
            Component structure = Field<Component>(screen, "structure");
            float size = screen.transform.localScale.x;
            Assert.That(size, Is.LessThan(.5f));
            Assert.That(Vector3.Distance(structure.transform.position, medallion.transform.position), Is.LessThan(1f));
            Assert.That(structure.transform.localScale, Is.EqualTo(Vector3.one));

            Hold(Field<Component>(screen, "holdButton"), true);
            int steps = 0;
            while (BuildScreenState() == "Opening")
            {
                Assert.That(screen.transform.localScale.x, Is.GreaterThanOrEqualTo(size));
                size = screen.transform.localScale.x;
                steps++;
                yield return null;
            }

            Assert.That(steps, Is.GreaterThan(5), "The screen jumped open.");
            Assert.That(BuildScreenState(), Is.EqualTo("Building"), "The early hold got lost.");
            Assert.That(screen.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(screen.transform.localPosition, Is.EqualTo(Vector3.zero));
            object mask = Field<object>(screen, "openingMask");
            Assert.That(mask.GetType().GetProperty("enabled").GetValue(mask), Is.False);
            Hold(Field<Component>(screen, "holdButton"), false);
        }

        [UnityTest]
        public IEnumerator PlayOnTheEmptyBuildScreen_StartsTheLevel_WhenThereIsALife([Values(true, false)] bool hasLife)
        {
            SaveBuild(placed: 10, spent: 100);
            if (!hasLife)
                PlayerPrefs.SetString(LivesKey, "{\"missingLives\":5,\"refillStartedAt\":" +
                    DateTimeOffset.UtcNow.ToUnixTimeSeconds() + "}");
            yield return OpenHome();
            Press(Field<Component>(FindInScenes(HomeType), "buildButton"));
            yield return WaitForOpenBuildScreen();
            Component screen = FindInScenes(Game("Presentation.Views.BuildScreenView"));
            Component play = Field<Component>(screen, "playButton");
            Assert.That(TopmostAt(play), Is.EqualTo("PlayButton"));

            Press(play);
            Assert.That(screen.gameObject.activeSelf, Is.False);
            Assert.That(FlowState(), Is.EqualTo(hasLife ? "Leaving" : "OutOfLives"));
            if (!hasLife)
                yield break;
            yield return WaitForScene("Scene1");
            Assert.That(CurrentLevelNumber(), Is.EqualTo(LevelNumber));
        }

        [UnityTest]
        public IEnumerator LastBlockAlsoFinishesTheStructure_LeavesAfterItsCelebration()
        {
            SaveBuild(placed: FirstToyBlocks - 2, spent: 98);
            yield return OpenHome();
            Press(Field<Component>(FindInScenes(HomeType), "buildButton"));
            yield return WaitForOpenBuildScreen();
            Component screen = FindInScenes(Game("Presentation.Views.BuildScreenView"));
            Hold(Field<Component>(screen, "holdButton"), true);
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!Field<GameObject>(screen, "finishedArea").activeSelf)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "The structure was never finished.");
                yield return null;
            }

            yield return new WaitForSecondsRealtime(1f);
            Press(Field<Component>(screen, "outsideButton"));
            Assert.That(FlowState(), Is.EqualTo("Building"), "The celebration was cut off.");
            Press(Field<Component>(screen, "continueButton"));
            Assert.That(FlowState(), Is.EqualTo("Idle"));
            Assert.That(screen.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator TapBesideTheControls_LeavesTheBuildScreen_ButNotDuringAHold()
        {
            yield return OpenHome();
            Press(Field<Component>(FindInScenes(HomeType), "buildButton"));
            yield return WaitForOpenBuildScreen();
            Component screen = FindInScenes(Game("Presentation.Views.BuildScreenView"));
            Component hold = Field<Component>(screen, "holdButton");
            Hold(hold, true);
            yield return new WaitForSecondsRealtime(.6f);
            Press(Field<Component>(screen, "outsideButton"));
            Assert.That(FlowState(), Is.EqualTo("Building"), "A second finger ended the hold.");
            Hold(hold, false);
            Press(Field<Component>(screen, "outsideButton"));
            Assert.That(FlowState(), Is.EqualTo("Idle"));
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
        public IEnumerator IdleHome_Moves_AndStandsAtRestWhenAnotherScreenOpens()
        {
            yield return OpenHome();
            Component motion = Field<Component>(FindInScenes(BootstrapType), "idleMotion");
            var moved = new System.Collections.Generic.HashSet<string>();
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < deadline)
            {
                foreach (string part in new[] { "playSlot", "middlePicture" })
                {
                    if (Field<RectTransform>(motion, part).localScale != Vector3.one)
                        moved.Add(part);
                }

                yield return null;
            }

            Assert.That(moved, Is.EquivalentTo(new[] { "playSlot", "middlePicture" }));
            RectTransform side = Field<RectTransform[]>(motion, "floating")[0];
            float floatedTo = side.anchoredPosition.y;

            Press(Field<Component>(FindInScenes(HomeType), "buildButton"));
            Assert.That(FlowState(), Is.EqualTo("Building"));
            Assert.That(IsMoving(motion), Is.False);
            Assert.That(side.anchoredPosition.y, Is.LessThan(floatedTo));
            Vector2 resting = side.anchoredPosition;
            foreach (string part in new[] { "playSlot", "middlePicture" })
                Assert.That(Field<RectTransform>(motion, part).localScale, Is.EqualTo(Vector3.one), part);
            foreach (RectTransform part in Field<RectTransform[]>(motion, "wiggling"))
            {
                Assert.That(part.localScale, Is.EqualTo(Vector3.one), part.name);
                Assert.That(part.localRotation, Is.EqualTo(Quaternion.identity), part.name);
            }

            yield return new WaitForSecondsRealtime(.7f);
            Assert.That(side.anchoredPosition, Is.EqualTo(resting), "It kept moving behind the build screen.");
            Press(Field<Component>(FindInScenes(Game("Presentation.Views.BuildScreenView")), "closeButton"));
            Assert.That(IsMoving(motion), Is.True, "Home stayed still after the build screen.");
        }

        [UnityTest]
        public IEnumerator IdleMotionSwitchedOff_HomeStandsStill()
        {
            void SwitchOff(Scene scene, LoadSceneMode mode) => Change(
                Field<object>(FindInScenes(BootstrapType), "uiFlowConfig"), "animateHome", false);
            SceneManager.sceneLoaded += SwitchOff;
            yield return OpenHome();
            SceneManager.sceneLoaded -= SwitchOff;

            Assert.That(FlowState(), Is.EqualTo("Idle"));
            Assert.That(IsMoving(Field<Component>(FindInScenes(BootstrapType), "idleMotion")), Is.False);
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

            Assert.That(offeredLives, Is.True);
            Assert.That(Text(FindInScenes(HomeType), "playButtonText"), Is.EqualTo("Level 19"));
        }

        [UnityTest]
        public IEnumerator WonEditorPreview_GoesHome_AndPlaysOn_WithoutLives_OrSavingTheLevel()
        {
            PlayerPrefs.SetString(LivesKey, "{\"missingLives\":5,\"refillStartedAt\":" +
                DateTimeOffset.UtcNow.ToUnixTimeSeconds() + "}");
            // What the level editor's play button leaves behind; the first scene takes it.
            EditorPrefs.SetString(PreviewPathKey, PreviewedLevelPath);
            yield return LeaveAWonLevel(showHome: true);
            Assert.That(offeredLives, Is.False, "The previewed level itself cost lives.");
            int nextLevel = CurrentLevelNumber();
            Assert.That(nextLevel, Is.Not.EqualTo(LevelNumber + 1), "The saved level opened, not the previewed one.");
            yield return WaitForScene("Home");
            yield return null;
            Component home = FindInScenes(HomeType);
            Assert.That(Text(home, "playButtonText"), Is.EqualTo("Level " + nextLevel));

            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (FlowState() != "Idle")
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Home never took input.");
                yield return null;
            }

            Press(Field<Component>(home, "playButton"));
            yield return WaitForScene("Scene1");
            Assert.That(CurrentLevelNumber(), Is.EqualTo(nextLevel));
            Assert.That(PlayerPrefs.GetInt(LevelIndexKey), Is.EqualTo(LevelNumber - 1), "The preview changed the saved level.");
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
            offeredLives = Field<object>(board, "playerLives") != null;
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
            foreach (string part in new[] { "playSlot", "piggyBankIcon", "buildBlockTarget", "streakRewardIcon", "middlePicture" })
                Assert.That(Field<RectTransform>(collect, part).localScale, Is.EqualTo(Vector3.one), part);
            foreach (string part in new[] { "buttonFlash", "piggyCoin", "block", "coinAmountText", "blockAmountText" })
                Assert.That(Field<Component>(collect, part).gameObject.activeSelf, Is.False, part);
        }

        [Serializable]
        private struct SavedBuild
        {
            public int placedBlocks;
        }

        /// <summary>The first structure with this many of its blocks in place.</summary>
        private static void SaveBuild(int placed)
        {
            SaveBuild(placed, placed);
        }

        /// <summary>100 blocks were collected, so what is not spent is left to build with.</summary>
        private static void SaveBuild(int placed, int spent)
        {
            PlayerPrefs.SetString(BuildKey, "{\"placedBlocks\":" + placed + ",\"spentBlocks\":" + spent + "}");
        }

        private static IEnumerator WaitForFlow(string state)
        {
            float deadline = Time.realtimeSinceStartup + 5f;
            while (FlowState() != state)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), $"{state} never came after {FlowState()}.");
                yield return null;
            }
        }

        private static void Hold(Component button, bool isDown)
        {
            button.GetType().GetMethod(isDown ? "OnPointerDown" : "OnPointerUp").Invoke(button, new object[] { null });
        }

        /// <summary>Name of the graphic a tap on the middle of this one would reach.</summary>
        private static string TopmostAt(Component target)
        {
            const string ui = ", UnityEngine.UI";
            Type systemType = Type.GetType("UnityEngine.EventSystems.EventSystem" + ui, true);
            Type pointerType = Type.GetType("UnityEngine.EventSystems.PointerEventData" + ui, true);
            Type resultType = Type.GetType("UnityEngine.EventSystems.RaycastResult" + ui, true);
            object system = systemType.GetProperty("current").GetValue(null);
            object pointer = Activator.CreateInstance(pointerType, system);
            pointerType.GetProperty("position").SetValue(pointer, (Vector2)target.transform.position);
            var hits = (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(resultType));
            systemType.GetMethod("RaycastAll").Invoke(system, new[] { pointer, hits });
            Assert.That(hits.Count, Is.GreaterThan(0), "Nothing takes the tap on " + target.name);
            return ((GameObject)resultType.GetProperty("gameObject").GetValue(hits[0])).name;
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

        private static bool IsMoving(Component motion)
        {
            return (bool)motion.GetType().GetProperty("IsPlaying").GetValue(motion);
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

        /// <summary>The build screen grows first and takes input afterwards.</summary>
        private static IEnumerator WaitForOpenBuildScreen()
        {
            float deadline = Time.realtimeSinceStartup + 5f;
            while (BuildScreenState() != "Idle")
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "The build screen never opened.");
                yield return null;
            }
        }

        private static string BuildScreenState()
        {
            Component bootstrap = FindInScenes(BootstrapType);
            object screen = bootstrap.GetType().GetField("buildScreen", Any).GetValue(bootstrap);
            return screen.GetType().GetProperty("State").GetValue(screen).ToString();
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
