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
    /// <summary>The toy shop must show what is built, open only built toys, and let the player turn and zoom them.</summary>
    public sealed class ToyShopPlayModeTests
    {
        private const string BuildKey = "GravityPuzzle.Build.State.v2";
        private const string MetaKey = "GravityPuzzle.Meta.State.v1";
        private const string TutorialKey = "GravityPuzzle.HomeTutorial.Finished.v1";
        private const string EarnedKey = "GravityPuzzle.PlayerCoins.Earned.v1";
        private const string StoryKey = "GravityPuzzle.ToyStory.Told.v1";
        private const int ClassicToys = 8;
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private string savedBuild;
        private string savedMeta;
        private int savedTutorial;
        private int savedStory;
        private int savedCoins;
        private object flowConfig;
        private string switchedOff;

        [SetUp]
        public void SetUp()
        {
            savedBuild = PlayerPrefs.GetString(BuildKey, string.Empty);
            savedMeta = PlayerPrefs.GetString(MetaKey, string.Empty);
            savedTutorial = PlayerPrefs.GetInt(TutorialKey, 0);
            savedStory = PlayerPrefs.GetInt(StoryKey, 0);
            savedCoins = PlayerPrefs.GetInt(EarnedKey, 0);
            PlayerPrefs.SetInt(TutorialKey, 1);
            PlayerPrefs.SetInt(StoryKey, 1);
            PlayerPrefs.SetString(MetaKey, "{\"winStreak\":1,\"piggyBankCoins\":50,\"collectedBlocks\":100}");
            switchedOff = null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (switchedOff != null)
                SetSwitch(switchedOff, true);
            yield return PlayModeSceneIsolation.UnloadScenesAndResetStatics();
            Restore(BuildKey, savedBuild);
            Restore(MetaKey, savedMeta);
            PlayerPrefs.SetInt(TutorialKey, savedTutorial);
            PlayerPrefs.SetInt(StoryKey, savedStory);
            PlayerPrefs.SetInt(EarnedKey, savedCoins);
            PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator Shop_OpensBuiltToysOnly_AndLeadsBackToHome()
        {
            SaveBuild(finishedToys: 3);
            yield return OpenHome();
            Component home = Find("HomeScreenView");
            Assert.That(TapOn(Field(home, "shopButton")), Is.EqualTo("ToyShop"));
            Press(Field(home, "shopButton"));
            yield return null;
            Component shop = Find("ToyShopView");
            Assert.That(FlowState(), Is.EqualTo("Shopping"));
            Assert.That(Text(shop, "totalText"), Is.EqualTo("3/27"));

            Component[] cells = CellsOfFirstShelf(shop);
            Component viewer = Field(shop, "viewer");
            Assert.That(PictureColor(cells[2]), Is.EqualTo(Color.white));
            Assert.That(PictureColor(cells[3]).maxColorComponent, Is.Zero, "An unbuilt toy is not an outline.");
            Tap(cells[3]);
            yield return null;
            Assert.That(viewer.gameObject.activeSelf, Is.False, "An unbuilt toy opened.");

            Tap(cells[2]);
            yield return null;
            Assert.That(viewer.gameObject.activeSelf, Is.True);
            Assert.That(Text(viewer, "nameText"), Is.EqualTo("Wind Up Duck"));
            var camera = (Camera)Field(Field(viewer, "turntable"), "toyCamera");
            Assert.That(camera.enabled, Is.True);

            Press(Field(viewer, "closeButton"));
            Assert.That(viewer.gameObject.activeSelf, Is.False);
            Assert.That(camera.enabled, Is.False, "The toy is still drawn.");
            Press(Field(shop, "closeButton"));
            Assert.That(shop.gameObject.activeSelf, Is.False);
            Assert.That(FlowState(), Is.EqualTo("Idle"));
        }

        [UnityTest]
        public IEnumerator Toy_FollowsOneFinger_AndZoomsWithTwo()
        {
            SaveBuild(finishedToys: 1);
            yield return OpenHome();
            Press(Field(Find("HomeScreenView"), "shopButton"));
            yield return null;
            Component shop = Find("ToyShopView");
            Tap(CellsOfFirstShelf(shop)[0]);
            yield return null;
            Component turntable = Field(Field(shop, "viewer"), "turntable");
            float middle = Screen.width * .5f;

            Touch(turntable, "OnPointerDown", 0, middle);
            yield return null;
            float yaw = Number(turntable, "Yaw");
            Touch(turntable, "OnDrag", 0, middle + Screen.width * .1f);
            Assert.That(Mathf.DeltaAngle(yaw, Number(turntable, "Yaw")), Is.EqualTo(-30f).Within(.1f));

            Touch(turntable, "OnPointerDown", 1, middle);
            Touch(turntable, "OnDrag", 1, middle - Screen.width * .1f);
            Assert.That(Number(turntable, "Zoom"), Is.EqualTo(2f).Within(.01f));
            Touch(turntable, "OnDrag", 1, middle - Screen.width * 5f);
            Assert.That(Number(turntable, "Zoom"), Is.EqualTo(2.6f).Within(.01f), "The zoom has no limit.");

            Touch(turntable, "OnPointerUp", 0, middle);
            yaw = Number(turntable, "Yaw");
            Touch(turntable, "OnDrag", 1, middle - Screen.width * 4.9f);
            Assert.That(Mathf.DeltaAngle(yaw, Number(turntable, "Yaw")), Is.EqualTo(-30f).Within(.1f),
                "The toy jumped or stood still when one of two fingers left.");
        }

        [UnityTest]
        public IEnumerator SwitchedOff_TheTabStaysLocked()
        {
            SwitchOff("showToyShop");
            SaveBuild(finishedToys: 3);
            yield return OpenHome();
            Component home = Find("HomeScreenView");
            Assert.That(Field(home, "shopButton").gameObject.activeSelf, Is.False);
            var locked = (GameObject)home.GetType().GetField("lockedShop", Any).GetValue(home);
            Assert.That(locked.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator LastToyOfAShelf_CelebratesTheShelf_AndShowsTheNextOne([Values(true, false)] bool isStoryOn)
        {
            if (!isStoryOn)
                SwitchOff("showToyStory");
            // More blocks than the toy has leave only its last one.
            SaveBuild(ClassicToys - 1, placedBlocks: 9999);
            yield return OpenHome();
            Press(Field(Find("HomeScreenView"), "buildButton"));
            yield return WaitForOpenBuildScreen();
            Component screen = Find("BuildScreenView");
            Component hold = Field(screen, "holdButton");
            Send(hold, "OnPointerDown", new PointerEventData(EventSystem.current));
            var finished = (GameObject)screen.GetType().GetField("finishedArea", Any).GetValue(screen);
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!finished.activeSelf)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "The toy was never finished.");
                yield return null;
            }

            Press(Field(screen, "continueButton"));
            yield return null;
            Component celebration = Find("ToyShelfCelebrationView");
            Assert.That(celebration.gameObject.activeSelf, Is.EqualTo(isStoryOn));
            if (isStoryOn)
            {
                Assert.That(Text(Field(celebration, "fullShelf"), "titleText"), Is.EqualTo("Classic Toys"));
                Assert.That(Text(Field(celebration, "nextShelf"), "titleText"), Is.EqualTo("Vehicles"));
                Assert.That(Field(celebration, "allFullArea").gameObject.activeSelf, Is.False);
                Press(Field(celebration, "continueButton"));
                yield return null;
                Assert.That(celebration.gameObject.activeSelf, Is.False);
            }

            Assert.That(Text(screen, "titleText"), Is.EqualTo("Race Car"));
            Press(Field(screen, "closeButton"));
            Assert.That(FlowState(), Is.EqualTo("Idle"));
        }

        private static void SaveBuild(int finishedToys, int placedBlocks = 0)
        {
            PlayerPrefs.SetString(BuildKey,
                "{\"structureIndex\":" + finishedToys + ",\"placedBlocks\":" + placedBlocks + ",\"spentBlocks\":0}");
        }

        private static void Restore(string key, string text)
        {
            if (text.Length > 0)
                PlayerPrefs.SetString(key, text);
            else
                PlayerPrefs.DeleteKey(key);
        }

        /// <summary>Changed in memory only; the asset on disk keeps its value.</summary>
        private void SwitchOff(string field)
        {
            switchedOff = field;
            SetSwitch(field, false);
        }

        private void SetSwitch(string field, bool isOn)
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
        }

        private static string BuildScreenState()
        {
            Component bootstrap = Find("HomeBootstrap");
            object screen = bootstrap.GetType().GetField("buildScreen", Any).GetValue(bootstrap);
            return screen.GetType().GetProperty("State").GetValue(screen).ToString();
        }

        private static IEnumerator OpenHome()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/Scenes/Home.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
        }

        private static string FlowState()
        {
            Component bootstrap = Find("HomeBootstrap");
            object flow = bootstrap.GetType().GetField("flow", Any).GetValue(bootstrap);
            return flow.GetType().GetProperty("State").GetValue(flow).ToString();
        }

        private static Component[] CellsOfFirstShelf(Component shop)
        {
            var shelves = (Component[])shop.GetType().GetField("shelfViews", Any).GetValue(shop);
            return (Component[])shelves[0].GetType().GetField("cells", Any).GetValue(shelves[0]);
        }

        private static Color PictureColor(Component cell)
        {
            return ((Image)Field(cell, "picture")).color;
        }

        private static float Number(Component owner, string property)
        {
            return (float)owner.GetType().GetProperty(property).GetValue(owner);
        }

        private static void Touch(Component target, string message, int finger, float x)
        {
            Send(target, message, new PointerEventData(EventSystem.current)
            {
                pointerId = finger,
                position = new Vector2(x, Screen.height * .5f)
            });
        }

        private static void Send(Component target, string message, PointerEventData data)
        {
            target.GetType().GetMethod(message).Invoke(target, new object[] { data });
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

        private static string Text(Component owner, string field)
        {
            // SetText fills the mesh, not the text property.
            Component label = Field(owner, field);
            return (string)label.GetType().GetMethod("GetParsedText", Type.EmptyTypes).Invoke(label, null);
        }

        private static void Press(Component button)
        {
            ((Button)button).onClick.Invoke();
        }

        private static string TapOn(Component target)
        {
            GameObject hit = Hit(target);
            return hit != null ? hit.name : "nothing";
        }

        /// <summary>Taps what a finger on the target's middle would really hit.</summary>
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
    }
}
#endif
