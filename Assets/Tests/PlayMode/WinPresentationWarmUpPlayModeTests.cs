#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>
    /// The first draw of a material stalls its frame, so the win panel and its
    /// confetti must be drawn once while the level loads and leave no trace after it.
    /// Both sides of the UiFlowConfig switch are covered: the win flow and the previous panel.
    /// </summary>
    public sealed class WinPresentationWarmUpPlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/Scene1.unity";
        private const string LevelIndexKey = "GravityPuzzle.Campaign.CurrentLevelIndex";
        private const string FlowConfigPath = "Assets/Config/Presentation/UiFlowConfig.asset";
        private const int LevelIndexWithoutFeaturePanel = 1;
        private const int FramesUntilHidden = 5;
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static readonly Type BoardType = Type.GetType("GravityPuzzle.PrototypeBoard, Assembly-CSharp", true);
        private static readonly Type EntranceType =
            Type.GetType("GravityPuzzle.Presentation.Views.PanelEntrancePresentation, Assembly-CSharp", true);
        private static readonly Type LevelRuntimeType = Type.GetType("GravityLevelRuntime, Assembly-CSharp") ??
            Type.GetType("GravityPuzzle.GravityLevelRuntime, Assembly-CSharp", true);

        private int? savedLevelIndex;
        private bool savedUseNewWinFlow;
        private bool savedShowCelebration;
        private MonoBehaviour board;
        private GameObject panel;
        private GameObject vfx;
        private ParticleSystem[] particles;
        private CanvasRenderer coinText;

        [SetUp]
        public void SetUp()
        {
            savedLevelIndex = PlayerPrefs.HasKey(LevelIndexKey) ? PlayerPrefs.GetInt(LevelIndexKey) : (int?)null;
            PlayerPrefs.SetInt(LevelIndexKey, LevelIndexWithoutFeaturePanel);
            LevelRuntimeType.GetMethod("ResetCampaignState", Any).Invoke(null, null);
            savedUseNewWinFlow = (bool)FlowSwitch.GetValue(FlowConfig);
            savedShowCelebration = (bool)CelebrationSwitch.GetValue(FlowConfig);
        }

        [UnityTearDown]
        public IEnumerator UnloadScene()
        {
            FlowSwitch.SetValue(FlowConfig, savedUseNewWinFlow);
            CelebrationSwitch.SetValue(FlowConfig, savedShowCelebration);
            yield return PlayModeSceneIsolation.UnloadScenesAndResetStatics();
            if (savedLevelIndex.HasValue)
                PlayerPrefs.SetInt(LevelIndexKey, savedLevelIndex.Value);
            else
                PlayerPrefs.DeleteKey(LevelIndexKey);
            PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator PanelAndConfetti_AreDrawnWhileTheLevelLoads_ThenHidden([Values(true, false)] bool useNewWinFlow)
        {
            yield return LoadUntilWarmUpStarts(useNewWinFlow);

            Canvas.ForceUpdateCanvases();
            Camera.main.Render();
            Assert.That(coinText.transform.lossyScale.x, Is.GreaterThan(0f), "The coin amount has no size, so it is not drawn.");
            Assert.That(coinText.cull, Is.False, "The coin amount is culled.");
            Assert.That(coinText.GetAlpha(), Is.GreaterThan(0f).And.LessThan(.05f), "The panel must be drawn, but not seen.");
            // The cost belongs to a material and render mode, not to each system: the confetti
            // shower starts above the screen but shares both with the confetti blast.
            var used = new HashSet<string>();
            var drawn = new HashSet<string>();
            var drawnParticles = new List<ParticleSystem>(particles);
            drawnParticles.AddRange(panel.GetComponentsInChildren<ParticleSystem>(true));
            foreach (ParticleSystem system in drawnParticles)
            {
                Assert.That(system.particleCount, Is.GreaterThan(0), $"{system.name} is first drawn at the win.");
                var renderer = system.GetComponent<ParticleSystemRenderer>();
                string look = $"{renderer.sharedMaterial.name} ({renderer.renderMode})";
                used.Add(look);
                if (renderer.isVisible)
                    drawn.Add(look);
            }
            Assert.That(drawn, Is.EquivalentTo(used), "Some confetti looks are only warmed up outside the camera view.");

            for (int frame = 0; frame < FramesUntilHidden; frame++)
                yield return null;

            Assert.That(panel.activeSelf, Is.False, "The win panel stayed open.");
            Assert.That(vfx.activeSelf, Is.False, "The confetti stayed active.");
            if (!useNewWinFlow)
                Assert.That(((Behaviour)panel.GetComponent(EntranceType)).enabled, Is.True, "The panel lost its entrance motion.");
            Assert.That(coinText.GetAlpha(), Is.EqualTo(1f), "The panel stayed see-through.");
        }

        [UnityTest]
        public IEnumerator WinPanel_StillPlaysItsEntranceAndConfetti_AfterTheWarmUp([Values(true, false)] bool useNewWinFlow)
        {
            // The celebration screen before the rewards has its own tests.
            CelebrationSwitch.SetValue(FlowConfig, false);
            yield return LoadUntilWarmUpStarts(useNewWinFlow);
            Vector3 authoredScale = coinText.transform.lossyScale;
            for (int frame = 0; frame < FramesUntilHidden; frame++)
                yield return null;

            BoardType.GetMethod("ShowWinPanel", Any).Invoke(board, null);
            Assert.That(panel.activeSelf, Is.True);
            Assert.That(coinText.transform.lossyScale.x, Is.EqualTo(0f).Within(.0001f), "The coin entry must wait for its turn.");

            yield return new WaitForSecondsRealtime(.3f);
            int emitted = 0;
            foreach (ParticleSystem system in particles)
                emitted += system.particleCount;
            Assert.That(emitted, Is.GreaterThan(particles.Length), "The confetti did not play.");

            yield return new WaitForSecondsRealtime(1.5f);
            Assert.That(coinText.transform.lossyScale.x, Is.EqualTo(authoredScale.x).Within(authoredScale.x * .01f));
            Assert.That(coinText.GetAlpha(), Is.EqualTo(1f));
        }

        private static Object FlowConfig => AssetDatabase.LoadAssetAtPath<ScriptableObject>(FlowConfigPath);
        private static FieldInfo CelebrationSwitch => FlowConfig.GetType().GetField("showCelebration", Any);
        private static FieldInfo FlowSwitch => FlowConfig.GetType().GetField("useNewWinFlow", Any);

        private IEnumerator LoadUntilWarmUpStarts(bool useNewWinFlow)
        {
            // Changed in memory only; the asset on disk keeps its value.
            FlowSwitch.SetValue(FlowConfig, useNewWinFlow);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            board = (MonoBehaviour)BoardType.GetProperty("Active", Any).GetValue(null);
            Assert.That(board, Is.Not.Null, "Scene1 has no active board.");
            Component flow = Field<Component>("winFlow");
            panel = useNewWinFlow ? flow.gameObject : Field<GameObject>("winPanel");
            vfx = Field<GameObject>("winVfx");
            particles = Field<ParticleSystem[]>("winVfxParticleSystems");
            coinText = (useNewWinFlow ? RewardCoinText(flow) : Field<Component>("winPanelCoinAmountText"))
                .GetComponent<CanvasRenderer>();

            for (int frame = 0; frame < FramesUntilHidden && !panel.activeInHierarchy; frame++)
                yield return null;
            Assert.That(panel.activeInHierarchy, Is.True, "The win panel is first drawn at the win.");
            Assert.That(vfx.activeInHierarchy, Is.True, "The confetti is first drawn at the win.");
        }

        private static Component RewardCoinText(Component flow)
        {
            object rewardView = flow.GetType().GetField("rewardView", Any).GetValue(flow);
            return (Component)rewardView.GetType().GetField("coinAmountText", Any).GetValue(rewardView);
        }

        private T Field<T>(string name) where T : class
        {
            var value = BoardType.GetField(name, Any).GetValue(board) as T;
            Assert.That(value, Is.Not.Null, $"PrototypeBoard.{name} is not assigned in Scene1.");
            return value;
        }
    }
}
#endif
