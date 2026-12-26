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

        /// <summary>Changed in memory only; the asset on disk keeps its value.</summary>
        private void Change(object config, string field, object value)
        {
            changedConfig = config;
            changedField = config.GetType().GetField(field, Any);
            changedValue = changedField.GetValue(config);
            changedField.SetValue(config, value);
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
