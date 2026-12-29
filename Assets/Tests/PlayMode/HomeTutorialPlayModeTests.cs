#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>
    /// The Home tutorial must lead a new player through building and lives once, let through
    /// only the taps it asks for, and never lock anybody in.
    /// </summary>
    public sealed class HomeTutorialPlayModeTests
    {
        private const string TutorialKey = "GravityPuzzle.HomeTutorial.Finished.v1";
        private const string StoryKey = "GravityPuzzle.ToyStory.Told.v1";
        private const string MetaKey = "GravityPuzzle.Meta.State.v1";
        private const string LevelIndexKey = "GravityPuzzle.Campaign.CurrentLevelIndex";
        private const float TimeoutSeconds = 20f;
        private const float TapDelay = .8f;
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static readonly string[] TextKeys =
        {
            MetaKey, "GravityPuzzle.Build.State.v2", "GravityPuzzle.Lives.State.v1"
        };

        private readonly Dictionary<string, string> savedTexts = new Dictionary<string, string>();
        private int? savedLevelIndex;
        private int savedTutorial;
        private int savedStory;
        private object flowConfig;

        [SetUp]
        public void SetUp()
        {
            savedTexts.Clear();
            foreach (string key in TextKeys)
            {
                savedTexts[key] = PlayerPrefs.GetString(key, null);
                PlayerPrefs.DeleteKey(key);
            }

            savedLevelIndex = PlayerPrefs.HasKey(LevelIndexKey) ? PlayerPrefs.GetInt(LevelIndexKey) : (int?)null;
            savedTutorial = PlayerPrefs.GetInt(TutorialKey, 0);
            savedStory = PlayerPrefs.GetInt(StoryKey, 0);
            PlayerPrefs.SetInt(StoryKey, 1);
            PlayerPrefs.SetInt(LevelIndexKey, 1);
            PlayerPrefs.DeleteKey(TutorialKey);
            SaveBlocks(12);
            ResetCampaign();
            flowConfig = null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (flowConfig != null)
            {
                SwitchTutorial(true);
                Switch("leaveBuildWithoutBlocks", true);
            }

            yield return PlayModeSceneIsolation.UnloadScenesAndResetStatics();
            foreach (string key in TextKeys)
            {
                if (string.IsNullOrEmpty(savedTexts[key]))
                    PlayerPrefs.DeleteKey(key);
                else
                    PlayerPrefs.SetString(key, savedTexts[key]);
            }

            if (savedLevelIndex.HasValue)
                PlayerPrefs.SetInt(LevelIndexKey, savedLevelIndex.Value);
            else
                PlayerPrefs.DeleteKey(LevelIndexKey);
            PlayerPrefs.SetInt(TutorialKey, savedTutorial);
            PlayerPrefs.SetInt(StoryKey, savedStory);
            PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator FirstReturn_LeadsThroughBuildingAndLives_AndIsSaved(
            [Values(true, false)] bool leavesByItself)
        {
            Switch("leaveBuildWithoutBlocks", leavesByItself);
            yield return OpenHome();
            Assert.That(State(), Is.EqualTo("OpenBuild"));
            Component home = Find("HomeScreenView");
            Assert.That(TapOn(Field(home, "playButton")), Is.EqualTo("Dark"));
            Assert.That(TapOn(Field(home, "buildButton")), Is.EqualTo("Medallion"));
            Press(Field(home, "playButton"));
            yield return null;
            Assert.That(State(), Is.EqualTo("OpenBuild"), "Play started a level during the tutorial.");

            Press(Field(home, "buildButton"));
            yield return WaitForOpenBuildScreen();
            Component screen = Find("BuildScreenView");
            Component hold = Field(screen, "holdButton");
            Component close = Field(screen, "closeButton");
            Assert.That(State(), Is.EqualTo("Hold"));
            Assert.That(TapOn(hold), Is.EqualTo("HoldButton"));
            Assert.That(TapOn(close), Is.EqualTo("Dark"));

            Send(hold, "OnPointerDown");
            Assert.That(State(), Is.EqualTo("Building"));
            Assert.That(TapOn(close), Is.EqualTo("CloseButton"), "The dark still took taps while building.");
            yield return WaitForState(leavesByItself ? "Lives" : "LeaveBuild");
            Send(hold, "OnPointerUp");
            Assert.That(PlayerPrefs.GetInt(TutorialKey, 0), Is.EqualTo(0));

            if (!leavesByItself)
                Press(close);
            Assert.That(screen.gameObject.activeSelf, Is.False);
            yield return null;
            Assert.That(State(), Is.EqualTo("Lives"));
            Component pill = Find("LivesPillView");
            Assert.That(TapOn(pill), Is.EqualTo("Dark"));
            Tap(pill);
            Assert.That(State(), Is.EqualTo("Lives"), "An early tap skipped the text.");
            yield return new WaitForSecondsRealtime(TapDelay);
            Tap(pill);
            Assert.That(State(), Is.EqualTo("Done"));
            Assert.That(PlayerPrefs.GetInt(TutorialKey, 0), Is.EqualTo(1));
            Assert.That(TapOn(Field(home, "playButton")), Is.EqualTo("PlayButton"));

            Press(Field(home, "playButton"));
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (SceneManager.GetActiveScene().name != "Scene1")
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Play stayed locked.");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator FirstHome_TellsTheStoryOnce_ThenGoesOn([Values(true, false)] bool isTutorialLeft)
        {
            PlayerPrefs.DeleteKey(StoryKey);
            PlayerPrefs.SetInt(TutorialKey, isTutorialLeft ? 0 : 1);
            yield return OpenHome();
            Component home = Find("HomeScreenView");
            Assert.That(State(), Is.EqualTo("Story"));
            Assert.That(TapOn(Field(home, "buildButton")), Is.EqualTo("Dark"));
            Press(Field(home, "buildButton"));
            Press(Field(home, "shopButton"));
            Press(Field(home, "playButton"));
            yield return null;
            Assert.That(State(), Is.EqualTo("Story"), "A button worked behind the story.");
            Assert.That(PlayerPrefs.GetInt(StoryKey, 0), Is.EqualTo(0));

            yield return new WaitForSecondsRealtime(TapDelay);
            Tap(Field(home, "playButton"));
            Assert.That(State(), Is.EqualTo(isTutorialLeft ? "OpenBuild" : "Done"));
            Assert.That(PlayerPrefs.GetInt(StoryKey, 0), Is.EqualTo(1));
            Assert.That(PlayerPrefs.GetInt(TutorialKey, 0), Is.EqualTo(isTutorialLeft ? 0 : 1));
            Assert.That(TapOn(Field(home, "buildButton")), Is.EqualTo("Medallion"));
        }

        [UnityTest]
        public IEnumerator LettingGoEarly_ShowsTheHandAgain_AndLeavingStillGoesOn()
        {
            SaveBlocks(60);
            yield return OpenHome();
            Press(Field(Find("HomeScreenView"), "buildButton"));
            yield return WaitForOpenBuildScreen();
            Component screen = Find("BuildScreenView");
            Component hold = Field(screen, "holdButton");
            Send(hold, "OnPointerDown");
            yield return new WaitForSecondsRealtime(.4f);
            Send(hold, "OnPointerUp");
            Assert.That(State(), Is.EqualTo("HoldAgain"));
            Assert.That(TapOn(Field(screen, "closeButton")), Is.EqualTo("CloseButton"), "The player cannot leave.");

            Send(hold, "OnPointerDown");
            Assert.That(State(), Is.EqualTo("Building"));
            Send(hold, "OnPointerUp");
            Press(Field(screen, "closeButton"));
            yield return null;
            Assert.That(State(), Is.EqualTo("Lives"));
        }

        [UnityTest]
        public IEnumerator PlayDuringTheCollection_StartsTheTutorial_NotTheLevel()
        {
            PlayerPrefs.SetString(MetaKey,
                "{\"winStreak\":1,\"piggyBankCoins\":50,\"collectedBlocks\":40,\"unshownReceipt\":{\"levelNumber\":1," +
                "\"coinReward\":40,\"blockCount\":40,\"streakBefore\":0,\"streakAfter\":1,\"streakStored\":1," +
                "\"piggyBankBefore\":0,\"piggyBankAfter\":50}}");
            yield return OpenHome();
            Assert.That(State(), Is.EqualTo("Waiting"), "The rewards were not collected first.");

            Press(Field(Find("HomeScreenView"), "playButton"));
            yield return null;
            Assert.That(State(), Is.EqualTo("OpenBuild"));
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Home"));
        }

        [UnityTest]
        public IEnumerator SeenOrSwitchedOffOrWithoutBlocks_HomeIsFree([Values("seen", "off", "noBlocks")] string reason)
        {
            if (reason == "seen")
                PlayerPrefs.SetInt(TutorialKey, 1);
            else if (reason == "off")
                SwitchTutorial(false);
            else
                SaveBlocks(0);
            yield return OpenHome();

            Assert.That(Find("HomeTutorialView").gameObject.activeSelf, Is.False);
            Assert.That(TapOn(Field(Find("HomeScreenView"), "playButton")), Is.EqualTo("PlayButton"));
        }

        [UnityTest]
        public IEnumerator Music_StartsOverBetweenHomeAndLevel_ButNotOnARetry()
        {
            const float later = 20f;
            PlayerPrefs.SetInt(TutorialKey, 1);
            yield return Load("Scene1");
            yield return new WaitForSecondsRealtime(.5f);
            AudioSource music = Music();
            Assert.That(music.isPlaying, Is.True);
            music.time = later;

            yield return Load("Scene1");
            yield return new WaitForSecondsRealtime(1f);
            Assert.That(Music(), Is.SameAs(music));
            Assert.That(music.time, Is.GreaterThanOrEqualTo(later), "A retry started the music over.");

            foreach (string scene in new[] { "Home", "Scene1" })
            {
                music.time = later;
                yield return Load(scene);
                yield return new WaitForSecondsRealtime(1f);
                Assert.That(music.isPlaying, Is.True);
                Assert.That(music.time, Is.LessThan(later * .5f), $"The music went on into {scene}.");
                Assert.That(music.volume, Is.GreaterThan(0f));
            }
        }

        [UnityTest]
        public IEnumerator Music_IsQuietOnTheWinScreens_UntilTheNextSceneIsUncovered()
        {
            PlayerPrefs.SetInt(TutorialKey, 1);
            yield return Load("Scene1");
            yield return new WaitForSecondsRealtime(1f);
            AudioSource music = Music();
            float full = music.volume;
            Assert.That(full, Is.GreaterThan(0f));

            Component board = Find("PrototypeBoard");
            board.GetType().GetMethod("ShowWinPanel", Any).Invoke(board, null);
            // Longer than the duck of the fanfare, which must not bring the music back.
            yield return new WaitForSecondsRealtime(2f);
            Assert.That(music.volume, Is.LessThan(full * .5f), "The music is loud on the win screens.");

            KeepCoverQuiet(true);
            yield return Load("Home");
            yield return new WaitForSecondsRealtime(1f);
            Assert.That(music.volume, Is.LessThan(full * .5f), "The music is loud behind the loading cover.");

            KeepCoverQuiet(false);
            yield return new WaitForSecondsRealtime(1f);
            Assert.That(music.isPlaying, Is.True);
            Assert.That(music.volume, Is.EqualTo(full).Within(.001f), "The music did not come back.");
        }

        private static void KeepCoverQuiet(bool isQuiet)
        {
            object cover = Enum.Parse(Game("Infrastructure.Services.MusicQuietReason"), "LoadingCover");
            Game("Infrastructure.Services.SoundFeedbackRuntime").GetMethod("SetMusicQuiet")
                .Invoke(null, new[] { cover, isQuiet });
        }

        private static AudioSource Music()
        {
            return (AudioSource)Game("Infrastructure.Services.SoundFeedbackRuntime")
                .GetField("backgroundMusicSource", Any).GetValue(null);
        }

        private static void SaveBlocks(int count)
        {
            PlayerPrefs.SetString(MetaKey, "{\"winStreak\":1,\"piggyBankCoins\":50,\"collectedBlocks\":" + count + "}");
        }

        private static void ResetCampaign()
        {
            Type runtime = Type.GetType("GravityLevelRuntime, Assembly-CSharp") ?? Game("GravityLevelRuntime");
            runtime.GetMethod("ResetCampaignState", Any).Invoke(null, null);
        }

        private void SwitchTutorial(bool isOn)
        {
            Switch("showHomeTutorial", isOn);
        }

        /// <summary>Changed in memory only; the asset on disk keeps its value.</summary>
        private void Switch(string field, bool isOn)
        {
            flowConfig ??= UnityEditor.AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/Config/Presentation/UiFlowConfig.asset");
            flowConfig.GetType().GetField(field, Any).SetValue(flowConfig, isOn);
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

            // The dark takes taps only after it was drawn once.
            yield return null;
        }

        private static string BuildScreenState()
        {
            Component bootstrap = Find("HomeBootstrap");
            object screen = bootstrap.GetType().GetField("buildScreen", Any).GetValue(bootstrap);
            return screen.GetType().GetProperty("State").GetValue(screen).ToString();
        }

        private static IEnumerator OpenHome()
        {
            yield return Load("Home");
            yield return null;
        }

        private static AsyncOperation Load(string scene)
        {
            return EditorSceneManager.LoadSceneAsyncInPlayMode(
                $"Assets/Scenes/{scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
        }

        private static string State()
        {
            Component bootstrap = Find("HomeBootstrap");
            object tutorial = bootstrap.GetType().GetField("tutorial", Any).GetValue(bootstrap);
            return tutorial.GetType().GetProperty("State").GetValue(tutorial).ToString();
        }

        private static IEnumerator WaitForState(string state)
        {
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (State() != state)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), $"{state} never came after {State()}.");
                yield return null;
            }
        }

        private static Component Find(string type)
        {
            foreach (MonoBehaviour behaviour in Object.FindObjectsOfType<MonoBehaviour>(true))
            {
                if (behaviour.GetType().Name == type)
                    return behaviour;
            }

            Assert.Fail($"No {type} in the scene.");
            return null;
        }

        private static Component Field(Component owner, string name)
        {
            return (Component)owner.GetType().GetField(name, Any).GetValue(owner);
        }

        private static void Press(Component button)
        {
            ((Button)button).onClick.Invoke();
        }

        private static void Send(Component target, string message)
        {
            target.GetType().GetMethod(message).Invoke(target, new object[] { new PointerEventData(EventSystem.current) });
        }

        /// <summary>Name of the object a finger on the target's middle would hit.</summary>
        private static string TapOn(Component target)
        {
            GameObject hit = Hit(target);
            return hit != null ? hit.name : "nothing";
        }

        private static void Tap(Component target)
        {
            ExecuteEvents.ExecuteHierarchy(
                Hit(target), new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
        }

        private static GameObject Hit(Component target)
        {
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)target.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            return hits.Count > 0 ? hits[0].gameObject : null;
        }

        private static Type Game(string name)
        {
            return Type.GetType($"GravityPuzzle.{name}, Assembly-CSharp", true);
        }
    }
}
#endif
