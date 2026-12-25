#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>
    /// Runs real campaign levels: springs of combined pieces inside a Box must stay
    /// on top of the Box previews, and the materials that first appear when a Box
    /// opens must be drawn once while the level loads.
    /// </summary>
    public sealed class BoxJointSpringPlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/Scene1.unity";
        private const string SequencePath = "Assets/Resources/LevelSequence.asset";
        private const string LevelIndexKey = "GravityPuzzle.Campaign.CurrentLevelIndex";
        private const int BoardSpringOrder = 20;
        private const int FirstTestPieceId = 90000;
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static readonly Type BoardType = Type.GetType("GravityPuzzle.PrototypeBoard, Assembly-CSharp", true);
        private static readonly Type LevelRuntimeType = Type.GetType("GravityLevelRuntime, Assembly-CSharp") ??
            Type.GetType("GravityPuzzle.GravityLevelRuntime, Assembly-CSharp", true);
        private static readonly Type PieceStateType =
            Type.GetType("GravityPuzzle.Gameplay.Pieces.PieceState, Assembly-CSharp", true);
        private static readonly Type BoxViewType =
            Type.GetType("GravityPuzzle.Presentation.Views.BoxRevealAreaView, Assembly-CSharp", true);

        // Unity reports this for a pooled piece outline whose authored width curve is empty.
        private const string EmptyOutlineCurveMessage = "Key index (0) is out of range";

        private readonly List<string> unexpectedErrors = new List<string>();
        private int? savedLevelIndex;
        private int targetCount;

        [SetUp]
        public void SetUp()
        {
            savedLevelIndex = PlayerPrefs.HasKey(LevelIndexKey) ? PlayerPrefs.GetInt(LevelIndexKey) : (int?)null;
            unexpectedErrors.Clear();
            Application.logMessageReceived += CollectUnexpectedError;
        }

        private static void SelectLevel(int levelIndex)
        {
            // Only takes effect from inside the test; TearDown fails on any other error.
            LogAssert.ignoreFailingMessages = true;
            PlayerPrefs.SetInt(LevelIndexKey, levelIndex);
            LevelRuntimeType.GetMethod("ResetCampaignState", Any).Invoke(null, null);
        }

        private void CollectUnexpectedError(string message, string stackTrace, LogType type)
        {
            if (type != LogType.Log && type != LogType.Warning && !message.Contains(EmptyOutlineCurveMessage))
                unexpectedErrors.Add(message);
        }

        [UnityTearDown]
        public IEnumerator UnloadScene()
        {
            Application.logMessageReceived -= CollectUnexpectedError;
            yield return PlayModeSceneIsolation.UnloadScenesAndResetStatics();
            if (savedLevelIndex.HasValue)
                PlayerPrefs.SetInt(LevelIndexKey, savedLevelIndex.Value);
            else
                PlayerPrefs.DeleteKey(LevelIndexKey);
            PlayerPrefs.Save();
            Assert.That(unexpectedErrors, Is.Empty);
        }

        [UnityTest]
        public IEnumerator SpringsOfPreviewedPieces_DrawAboveThePreview_AndKeepTheirPlacement()
        {
            SelectLevel(FindLevelWithMostJointsInOneBox());
            yield return LoadScene();
            yield return null;
            object board = BoardType.GetProperty("Active", Any).GetValue(null);
            object coordinator = Get(board, "revealAreaCoordinator");
            object presenter = Get(board, "JointSpringPresenter");
            var springs = (IDictionary)Get(presenter, "activeSpringViews");

            int removed = 0;
            for (; removed < targetCount - 1 && !Springs(springs).Any(IsOverPreview); removed++)
            {
                Call(coordinator, "NotifyPieceHammerDestroyed", FirstTestPieceId + removed);
                yield return new WaitForSeconds(.5f);
            }

            List<Component> previewed = Springs(springs).Where(IsOverPreview).ToList();
            Assert.That(previewed, Is.Not.Empty, "No combined piece was shown inside a partly open Box.");
            AssertAbovePreviews(previewed);
            int restingOrder = Order(previewed[0]);

            Vector3[] placed = previewed.Select(view => view.transform.position).ToArray();
            Call(presenter, "ReconcileSpringViews");
            for (int index = 0; index < previewed.Count; index++)
                Assert.That(Vector3.Distance(previewed[index].transform.position, placed[index]), Is.LessThan(.001f),
                    "A spring left its studs because its piece is hidden behind the preview.");

            object placedState = Enum.Parse(PieceStateType, "Placed");
            object dragging = Enum.Parse(PieceStateType, "Dragging");
            Call(coordinator, "NotifyPieceStateChanged", FirstTestPieceId, placedState, dragging);
            Assert.That(Order(previewed[0]), Is.LessThan(BoardSpringOrder), "The spring draws over the held piece.");
            AssertAbovePreviews(previewed);
            Call(coordinator, "NotifyPieceStateChanged", FirstTestPieceId, dragging, placedState);
            Assert.That(Order(previewed[0]), Is.EqualTo(restingOrder), "Releasing the piece hid the springs again.");

            for (; removed < targetCount; removed++)
                Call(coordinator, "NotifyPieceHammerDestroyed", FirstTestPieceId + removed);
            yield return new WaitForSeconds(1.5f);
            foreach (Component view in Springs(springs))
            {
                Assert.That(IsOverPreview(view), Is.False, "A spring still follows a Box that is gone.");
                Assert.That(Order(view), Is.EqualTo(BoardSpringOrder));
            }
        }

        [UnityTest]
        public IEnumerator RevealMaterials_AreDrawnWhileTheLevelLoads_ThenPutAway()
        {
            SelectLevel(FindLevelWithBombInABox());
            yield return LoadScene();
            Component warmUp = null;
            for (int frame = 0; frame < 5 && warmUp == null; frame++)
            {
                warmUp = BoxViews().FirstOrDefault(view => view.transform.localScale.x < .01f);
                if (warmUp == null)
                    yield return null;
            }

            Assert.That(warmUp, Is.Not.Null, "The burst is first drawn when a Box opens.");
            Camera.main.Render();
            string[] drawn = warmUp.GetComponentsInChildren<SpriteRenderer>()
                .Where(renderer => renderer.isVisible)
                .Select(renderer => renderer.sharedMaterial.name).ToArray();
            Assert.That(drawn, Does.Contain("BoxFragment"));
            Assert.That(drawn, Does.Contain("SpriteSolidFlash"));
            Assert.That(drawn, Does.Contain("BombFuseCord"));
            Assert.That(drawn, Does.Contain("BombFuseOverlay"));

            for (int frame = 0; frame < 5; frame++)
                yield return null;
            Assert.That(warmUp.gameObject.activeSelf, Is.False, "The borrowed Box view stayed on the board.");
            Assert.That(warmUp.transform.localScale, Is.EqualTo(Vector3.one));
            foreach (SpriteRenderer fragment in (SpriteRenderer[])Get(warmUp, "boxBurstRenderers"))
            {
                Assert.That(fragment.sharedMaterial.name, Is.EqualTo("BoxFragment"), "A borrowed fragment kept its warm-up material.");
                Assert.That(fragment.gameObject.activeSelf, Is.False);
            }
        }

        private static IEnumerator LoadScene()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        }

        private int FindLevelWithMostJointsInOneBox()
        {
            SerializedProperty levels = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(SequencePath)).FindProperty("levels");
            int bestLevel = -1;
            int bestJoints = 0;
            for (int levelIndex = 0; levelIndex < levels.arraySize; levelIndex++)
            {
                UnityEngine.Object level = levels.GetArrayElementAtIndex(levelIndex).objectReferenceValue;
                if (level == null)
                    continue;

                var boxes = (IList)Get(level, "boxes");
                for (int index = 0; index < boxes.Count; index++)
                {
                    var hiddenIds = new HashSet<string>(
                        ((IEnumerable)Get(boxes[index], "hiddenPieces")).Cast<object>().Select(piece => (string)Get(piece, "pieceId")));
                    int joints = ((IEnumerable)Get(level, "joints")).Cast<object>().Count(joint =>
                        hiddenIds.Contains((string)Get(Get(joint, "endpointA"), "pieceId")) &&
                        hiddenIds.Contains((string)Get(Get(joint, "endpointB"), "pieceId")));
                    if (joints <= bestJoints)
                        continue;

                    bestJoints = joints;
                    bestLevel = levelIndex;
                    targetCount = boxes.Cast<object>().Max(box => (int)Get(box, "targetShredCount"));
                }
            }

            Assert.That(bestLevel, Is.GreaterThanOrEqualTo(0), "No campaign level has a combined piece inside a Box.");
            return bestLevel;
        }

        private static int FindLevelWithBombInABox()
        {
            SerializedProperty levels = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(SequencePath)).FindProperty("levels");
            for (int levelIndex = 0; levelIndex < levels.arraySize; levelIndex++)
            {
                UnityEngine.Object level = levels.GetArrayElementAtIndex(levelIndex).objectReferenceValue;
                if (level != null && ((IEnumerable)Get(level, "boxes")).Cast<object>()
                    .SelectMany(box => ((IEnumerable)Get(box, "hiddenPieces")).Cast<object>())
                    .Any(piece => Get(piece, "specialBlockType").ToString() == "Bomb"))
                    return levelIndex;
            }

            Assert.Fail("No campaign level hides a Bomb inside a Box.");
            return -1;
        }

        private static void AssertAbovePreviews(IEnumerable<Component> springs)
        {
            int topPreview = BoxViews()
                .Where(view => view.gameObject.activeInHierarchy)
                .SelectMany(view => (SpriteRenderer[])Get(view, "boxPreviewRenderers"))
                .Where(renderer => renderer.gameObject.activeInHierarchy)
                .Max(renderer => renderer.sortingOrder);
            foreach (Component view in springs)
                Assert.That(Order(view), Is.GreaterThanOrEqualTo(topPreview), "A spring is hidden behind the Box preview.");
        }

        private static IEnumerable<Component> BoxViews() =>
            UnityEngine.Object.FindObjectsOfType(BoxViewType, true).Cast<Component>();

        private static IEnumerable<Component> Springs(IDictionary springs) => springs.Values.Cast<Component>();

        private static bool IsOverPreview(Component spring) => (bool)Get(spring, "IsOverBoxPreview");

        private static int Order(Component spring) => ((SpriteRenderer)Get(spring, "spriteRenderer")).sortingOrder;

        private static object Get(object target, string member)
        {
            Type type = target.GetType();
            FieldInfo field = type.GetField(member, Any | BindingFlags.FlattenHierarchy);
            return field != null ? field.GetValue(target) : type.GetProperty(member, Any).GetValue(target);
        }

        private static void Call(object target, string method, params object[] arguments) =>
            target.GetType().GetMethod(method, Any).Invoke(target, arguments);
    }
}
#endif
