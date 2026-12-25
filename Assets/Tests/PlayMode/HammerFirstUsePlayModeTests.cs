#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>
    /// Reproduces the Level 6 Hammer first-use lesson in the real Scene1 with
    /// the save state a player has after finishing Level 5 (Freeze Timer lesson
    /// done, Hammer never granted). Every touched PlayerPrefs key is restored.
    /// </summary>
    public sealed class HammerFirstUsePlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/Scene1.unity";
        private const int Level6Index = 5;

        private static readonly Type BoardType = Type.GetType("GravityPuzzle.PrototypeBoard, Assembly-CSharp");
        private static readonly Type ButtonType = Type.GetType("GravityPuzzle.BoosterButton, Assembly-CSharp");
        private static readonly Type HammerType = Type.GetType("GravityPuzzle.HammerBooster, Assembly-CSharp");
        private static readonly Type PanelType =
            Type.GetType("GravityPuzzle.Presentation.Views.NewBoosterPanelView, Assembly-CSharp");
        private static readonly Type TutorialRuntimeType =
            Type.GetType("GravityPuzzle.Gameplay.Tutorial.BoosterFirstUseTutorialRuntime, Assembly-CSharp");
        private static readonly Type LevelRuntimeType = Type.GetType("GravityLevelRuntime, Assembly-CSharp") ??
            Type.GetType("GravityPuzzle.GravityLevelRuntime, Assembly-CSharp");
        private static readonly Type RewardType =
            Type.GetType("GravityPuzzle.Config.BoosterRewardType, Assembly-CSharp");

        private static readonly string[] IntKeys =
        {
            "GravityPuzzle.Campaign.CurrentLevelIndex",
            "GravityPuzzle.BoosterInventory.FreezeTimer.Count",
            "GravityPuzzle.BoosterInventory.FreezeTimer.Unlocked",
            "GravityPuzzle.BoosterInventory.Hammer.Count",
            "GravityPuzzle.BoosterInventory.Hammer.Unlocked",
            "GravityPuzzle.BoosterInventory.Rocket.Count",
            "GravityPuzzle.BoosterInventory.Rocket.Unlocked",
            "GravityPuzzle.BoosterFirstUse.FreezeTimer.FreezeTimer",
            "GravityPuzzle.BoosterFirstUse.InventoryRepair.FreezeTimer.FreezeTimer",
            "GravityPuzzle.BoosterFirstUse.hammer_first_use.Hammer",
            "GravityPuzzle.BoosterFirstUse.InventoryRepair.hammer_first_use.Hammer",
            "GravityPuzzle.BoosterEconomy.InitialUnlock.FreezeTimer",
            "GravityPuzzle.BoosterEconomy.InitialUnlock.Hammer",
            "GravityPuzzle.BoosterEconomy.InitialUnlock.Rocket",
            "GravityPuzzle.BoosterEconomy.LevelReward.6",
            "GravityPuzzle.BoosterRewardPresented.Hammer.Level6",
        };

        private readonly Dictionary<string, int?> savedKeys = new Dictionary<string, int?>();

        [SetUp]
        public void SetUp()
        {
            savedKeys.Clear();
            for (int index = 0; index < IntKeys.Length; index++)
            {
                string key = IntKeys[index];
                savedKeys[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
                PlayerPrefs.DeleteKey(key);
            }

            // State after Level 5: Freeze Timer unlocked, its lesson completed,
            // one use left. Hammer has never been granted.
            PlayerPrefs.SetInt("GravityPuzzle.Campaign.CurrentLevelIndex", Level6Index);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterInventory.FreezeTimer.Count", 1);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterInventory.FreezeTimer.Unlocked", 1);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterFirstUse.FreezeTimer.FreezeTimer", 5);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterFirstUse.InventoryRepair.FreezeTimer.FreezeTimer", 1);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterEconomy.InitialUnlock.FreezeTimer", 1);
            PlayerPrefs.Save();

            LevelRuntimeType.GetMethod("ResetCampaignState", BindingFlags.Public | BindingFlags.Static)
                .Invoke(null, null);
        }

        [UnityTearDown]
        public IEnumerator UnloadScene1()
        {
            yield return PlayModeSceneIsolation.UnloadScenesAndResetStatics();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (KeyValuePair<string, int?> pair in savedKeys)
            {
                if (pair.Value.HasValue)
                    PlayerPrefs.SetInt(pair.Key, pair.Value.Value);
                else
                    PlayerPrefs.DeleteKey(pair.Key);
            }

            PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator Level6_FirstVisit_HammerButtonIsUsableAndArmsTheLesson()
        {
            yield return RunLevel6Lesson();
        }

        [UnityTest]
        public IEnumerator Level6_ReplayAfterLessonAndHammersSpent_HammerButtonIsUsableAndArmsTheLesson()
        {
            PlayerPrefs.SetInt("GravityPuzzle.BoosterInventory.Hammer.Unlocked", 1);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterFirstUse.hammer_first_use.Hammer", 5);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterFirstUse.InventoryRepair.hammer_first_use.Hammer", 1);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterEconomy.InitialUnlock.Hammer", 1);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterEconomy.LevelReward.6", 1);
            PlayerPrefs.Save();
            yield return RunLevel6Lesson();
        }

        [UnityTest]
        public IEnumerator Level6_RestartWhileLessonPending_HammerButtonIsUsableAndArmsTheLesson()
        {
            PlayerPrefs.SetInt("GravityPuzzle.BoosterInventory.Hammer.Count", 2);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterInventory.Hammer.Unlocked", 1);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterFirstUse.hammer_first_use.Hammer", 1);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterFirstUse.InventoryRepair.hammer_first_use.Hammer", 1);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterEconomy.InitialUnlock.Hammer", 1);
            PlayerPrefs.Save();
            yield return RunLevel6Lesson();
        }

        [UnityTest]
        public IEnumerator Level6_LessonSpendsTheLastHammer_CountLabelShowsZero()
        {
            PlayerPrefs.SetInt("GravityPuzzle.BoosterInventory.Hammer.Unlocked", 1);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterFirstUse.hammer_first_use.Hammer", 5);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterFirstUse.InventoryRepair.hammer_first_use.Hammer", 1);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterEconomy.InitialUnlock.Hammer", 1);
            PlayerPrefs.SetInt("GravityPuzzle.BoosterEconomy.LevelReward.6", 1);
            PlayerPrefs.Save();
            yield return RunLevel6Lesson();

            // Same order as HammerBooster.ConsumeHammerUse: the use is spent
            // while the lesson is active, then the lesson completes.
            Component hammerButton = FindButton(2);
            object gate = TutorialRuntimeType.GetProperty("Gate").GetValue(null);
            MethodInfo consume = ButtonType.GetMethod("TryConsumeUse");
            while ((bool)consume.Invoke(hammerButton, null)) { }
            gate.GetType().GetMethod("NotifyEffectApplied")
                .Invoke(gate, new[] { Enum.ToObject(RewardType, 2) });

            object label = ButtonType.GetField("countTmpText", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(hammerButton);
            Assert.That((int)ButtonType.GetProperty("RemainingCount").GetValue(hammerButton), Is.Zero);
            Assert.That(label, Is.Not.Null, "The Hammer button has no count label.");
            Assert.That(label.GetType().GetProperty("text").GetValue(label), Is.EqualTo("0"));
        }

        [UnityTest]
        public IEnumerator Level6_PiecesEnterOnlyAfterTheFeaturePanelCloses()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));

            object board = null;
            Component panel = null;
            float deadline = Time.realtimeSinceStartup + 10f;
            while ((board == null || panel == null) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                board = BoardType.GetProperty("Active", BindingFlags.Public | BindingFlags.Static).GetValue(null);
                UnityEngine.Object[] panels = UnityEngine.Object.FindObjectsByType(
                    PanelType, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                if (panels.Length > 0)
                    panel = (Component)panels[0];
            }

            Assert.That(board, Is.Not.Null, "Scene1 did not build a board.");
            Assert.That(panel, Is.Not.Null, "The Hammer intro panel did not open on Level 6.");

            // The player reads the panel longer than any placement animation.
            float reading = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < reading)
                yield return null;

            PanelType.GetMethod("Continue").Invoke(panel, null);
            yield return null;

            Assert.That((bool)BoardType.GetProperty("IsEntranceInputLocked").GetValue(board), Is.True,
                "Pieces did not start entering when the feature panel closed.");
        }

        private IEnumerator RunLevel6Lesson()
        {
            Assert.That(BoardType, Is.Not.Null);
            Assert.That(ButtonType, Is.Not.Null);
            Assert.That(HammerType, Is.Not.Null);
            Assert.That(PanelType, Is.Not.Null);
            Assert.That(LevelRuntimeType, Is.Not.Null);

            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));

            object board = null;
            float deadline = Time.realtimeSinceStartup + 10f;
            while (board == null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                board = BoardType.GetProperty("Active", BindingFlags.Public | BindingFlags.Static).GetValue(null);
            }

            Assert.That(board, Is.Not.Null, "Scene1 did not build a board.");
            Assert.That(
                (int)LevelRuntimeType.GetProperty("CurrentLevelNumber").GetValue(null),
                Is.EqualTo(Level6Index + 1));

            // The Hammer milestone panel opens over Level 6; the player taps Continue.
            Component panel = null;
            deadline = Time.realtimeSinceStartup + 5f;
            while (panel == null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                UnityEngine.Object[] panels = UnityEngine.Object.FindObjectsByType(
                    PanelType, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                if (panels.Length > 0)
                    panel = (Component)panels[0];
            }

            Assert.That(panel, Is.Not.Null, "The Hammer intro panel did not open on Level 6.");
            PanelType.GetMethod("Continue").Invoke(panel, null);

            // Let the level entrance finish before the player reaches for the button.
            float settle = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < settle)
                yield return null;

            Component hammerButton = FindButton(2);
            Component freezeButton = FindButton(0);
            Assert.That(hammerButton, Is.Not.Null, "No Hammer BoosterButton in Scene1.");

            string state = Describe(board, hammerButton, freezeButton);
            CanvasGroup group = hammerButton.GetComponent<CanvasGroup>();
            Assert.That((int)ButtonType.GetProperty("RemainingCount").GetValue(hammerButton), Is.GreaterThan(0), state);
            Assert.That(group == null || (group.interactable && group.alpha > .99f), Is.True, "Hammer button is faded or not interactable.\n" + state);

            object gate = TutorialRuntimeType.GetProperty("Gate").GetValue(null);
            Assert.That(gate, Is.Not.Null, state);
            MethodInfo highlighted = gate.GetType().GetMethod("IsBoosterHighlighted");
            Assert.That((bool)highlighted.Invoke(gate, new[] { Enum.ToObject(RewardType, 2) }), Is.True,
                "Hammer lesson is not waiting for the button tap.\n" + state);

            CanvasGroup freezeGroup = freezeButton != null ? freezeButton.GetComponent<CanvasGroup>() : null;
            Assert.That(freezeGroup == null || !freezeGroup.interactable, Is.True,
                "Freeze Timer stays usable during the Hammer lesson.\n" + state);

            // A real tap: the topmost UI hit at the button centre must be the Hammer button.
            Assert.That(TopUiHitBelongsTo(hammerButton, out string hitName), Is.True,
                $"A tap on the Hammer button lands on '{hitName}'.\n" + state);

            Component hammer = hammerButton.GetComponent(HammerType);
            HammerType.GetMethod("ActivateHammerBooster").Invoke(hammer, null);
            yield return null;

            Assert.That((bool)HammerType.GetProperty("IsTargeting", BindingFlags.Public | BindingFlags.Static).GetValue(null),
                Is.True, "Tapping the Hammer did not arm targeting.\n" + Describe(board, hammerButton, freezeButton));
        }

        private static readonly Type EventSystemType =
            Type.GetType("UnityEngine.EventSystems.EventSystem, UnityEngine.UI");
        private static readonly Type PointerDataType =
            Type.GetType("UnityEngine.EventSystems.PointerEventData, UnityEngine.UI");
        private static readonly Type RaycastResultType =
            Type.GetType("UnityEngine.EventSystems.RaycastResult, UnityEngine.UI");

        private static bool TopUiHitBelongsTo(Component target, out string hitName)
        {
            hitName = "nothing";
            object eventSystem = EventSystemType?.GetProperty("current").GetValue(null);
            var rect = target.transform as RectTransform;
            if (eventSystem == null || rect == null)
                return true;

            Canvas canvas = target.GetComponentInParent<Canvas>();
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
            object pointer = Activator.CreateInstance(PointerDataType, eventSystem);
            PointerDataType.GetProperty("position").SetValue(pointer, screen);
            IList hits = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(RaycastResultType));
            EventSystemType.GetMethod("RaycastAll").Invoke(eventSystem, new[] { pointer, hits });
            if (hits.Count == 0)
                return false;

            var hitObject = (GameObject)RaycastResultType.GetProperty("gameObject").GetValue(hits[0]);
            hitName = hitObject != null ? hitObject.name : "null";
            return hitObject != null && hitObject.transform.IsChildOf(target.transform);
        }

        private static Component FindButton(int rewardType)
        {
            UnityEngine.Object[] buttons = UnityEngine.Object.FindObjectsByType(
                ButtonType, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Component fallback = null;
            for (int index = 0; index < buttons.Length; index++)
            {
                var button = (Component)buttons[index];
                if (!(bool)ButtonType.GetProperty("HasBoosterType").GetValue(button) ||
                    (int)ButtonType.GetProperty("BoosterType").GetValue(button) != rewardType)
                    continue;

                if ((bool)ButtonType.GetProperty("OwnsLockedStateVisuals").GetValue(button))
                    return button;
                fallback ??= button;
            }

            return fallback;
        }

        private static string Describe(object board, Component hammerButton, Component freezeButton)
        {
            var text = new StringBuilder();
            text.Append("gameState=").Append(BoardType.GetProperty("GameState").GetValue(board));
            text.Append(" timerStarted=").Append(BoardType.GetProperty("IsTimerStarted").GetValue(board));
            text.Append(" timerPaused=").Append(BoardType.GetProperty("IsTimerPaused").GetValue(board));
            text.Append(" entranceLocked=").Append(BoardType.GetProperty("IsEntranceInputLocked").GetValue(board));
            text.Append(" awaitingReward=").Append(BoardType.GetProperty("IsAwaitingBoosterRewardDismissal").GetValue(board));
            AppendButton(text, "hammer", hammerButton);
            AppendButton(text, "freeze", freezeButton);
            object gate = TutorialRuntimeType.GetProperty("Gate").GetValue(null);
            if (gate != null)
            {
                FieldInfo stateField = gate.GetType().GetField("state", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo configField = gate.GetType().GetField("activeConfig", BindingFlags.NonPublic | BindingFlags.Instance);
                text.Append(" lesson=").Append(stateField?.GetValue(gate));
                text.Append(" lessonConfig=").Append(configField?.GetValue(gate));
            }

            text.Append(" hammerPrefs=").Append(PlayerPrefs.GetInt("GravityPuzzle.BoosterFirstUse.hammer_first_use.Hammer", -1));
            return text.ToString();
        }

        private static void AppendButton(StringBuilder text, string label, Component button)
        {
            if (button == null)
            {
                text.Append(' ').Append(label).Append("=missing");
                return;
            }

            CanvasGroup group = button.GetComponent<CanvasGroup>();
            text.Append(' ').Append(label)
                .Append("[count=").Append(ButtonType.GetProperty("RemainingCount").GetValue(button))
                .Append(",introduced=").Append(ButtonType.GetProperty("IsIntroduced").GetValue(button))
                .Append(",alpha=").Append(group != null ? group.alpha.ToString("F2") : "-")
                .Append(",interactable=").Append(group != null && group.interactable)
                .Append(']');
        }
    }
}
#endif
