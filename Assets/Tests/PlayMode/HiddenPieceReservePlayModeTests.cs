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
    /// Runs real campaign levels: a hidden piece that was built while the level
    /// loaded must come out exactly like one that is built when its area opens,
    /// whatever happened on the board in between.
    /// </summary>
    public sealed class HiddenPieceReservePlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/Scene1.unity";
        private const string SequencePath = "Assets/Resources/LevelSequence.asset";
        private const string LevelIndexKey = "GravityPuzzle.Campaign.CurrentLevelIndex";
        private const int TestPieceId = 90000;
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static readonly Type BoardType = Type.GetType("GravityPuzzle.PrototypeBoard, Assembly-CSharp", true);
        private static readonly Type PieceType = Type.GetType("GravityPuzzle.PuzzlePiece, Assembly-CSharp", true);
        private static readonly Type LevelRuntimeType = Type.GetType("GravityLevelRuntime, Assembly-CSharp") ??
            Type.GetType("GravityPuzzle.GravityLevelRuntime, Assembly-CSharp", true);
        private static readonly Type FactoryType =
            Type.GetType("GravityPuzzle.Gameplay.Pieces.RuntimePieceFactory, Assembly-CSharp", true);

        private static readonly Type TextType = Type.GetType("TMPro.TextMeshPro, Unity.TextMeshPro", true);

        private int? savedLevelIndex;

        [SetUp]
        public void SetUp()
        {
            savedLevelIndex = PlayerPrefs.HasKey(LevelIndexKey) ? PlayerPrefs.GetInt(LevelIndexKey) : (int?)null;
        }

        [UnityTearDown]
        public IEnumerator UnloadScene()
        {
            yield return PlayModeSceneIsolation.UnloadScenesAndResetStatics();
            if (savedLevelIndex.HasValue)
                PlayerPrefs.SetInt(LevelIndexKey, savedLevelIndex.Value);
            else
                PlayerPrefs.DeleteKey(LevelIndexKey);
            PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator PreparedPiece_ComesOutLikeANewOne(
            [Values("Frozen", "Bomb", "Key", "Lock", "Scissor", "Rope")] string kind,
            [Values(0, 1, 1000)] int destroyedPieces)
        {
            yield return LoadLevelHiding(kind);
            object board = BoardType.GetProperty("Active", Any).GetValue(null);
            BoardType.GetProperty("DestroyedPieceCount", Any).SetValue(board, destroyedPieces);

            foreach (KeyValuePair<object, Component> entry in Waiting(board))
            {
                Assert.That(entry.Value.gameObject.activeSelf, Is.False);
                Assert.That(ActivePieces(), Has.No.Member(entry.Value));
                AssertTakenLikeNew(board, entry.Key, entry.Value);
            }
        }

        [UnityTest]
        public IEnumerator PieceWhoseLinkWasUsedUp_ComesOutReleased(
            [Values("Key", "Lock", "Scissor", "Rope", "Rope with all Scissors")] string testCase)
        {
            string kind = testCase.Split(' ')[0];
            yield return LoadLevelHiding(kind);
            object board = BoardType.GetProperty("Active", Any).GetValue(null);
            bool isKeyLock = kind == "Key" || kind == "Lock";
            KeyValuePair<object, Component> entry = Waiting(board).First(pair => IsKind(pair.Key, kind));
            List<string> links = kind == "Rope"
                ? ((IEnumerable)Get(entry.Value, "activeRopeScissorIds")).Cast<string>().ToList()
                : new List<string> { (string)Get(entry.Value, isKeyLock ? "KeyLinkId" : "ScissorLinkId") };
            object coordinator = Get(board, isKeyLock ? "keyLockCoordinator" : "ropeScissorCoordinator");
            var consumed = (HashSet<string>)Get(coordinator, isKeyLock ? "consumedKeyIds" : "consumedScissorIds");
            consumed.UnionWith(testCase == kind ? links.Take(1) : links);

            AssertTakenLikeNew(board, entry.Key, entry.Value);
        }

        private static void AssertTakenLikeNew(object board, object definition, Component prepared)
        {
            object level = LevelRuntimeType.GetMethod("FindLevelToPlay", Any).Invoke(null, null);
            object reserve = Get(board, "hiddenPieceReserve");
            var taken = (Component)reserve.GetType().GetMethod("Take")
                .Invoke(reserve, new[] { level, definition, TestPieceId });
            Assert.That(taken, Is.SameAs(prepared));
            Assert.That(ActivePieces(), Has.Member(taken));
            Assert.That(Waiting(board).Any(pair => ReferenceEquals(pair.Key, definition)), Is.False);
            string[] takenLook = Describe(taken);
            PieceType.GetMethod("ReleaseInstance").Invoke(taken, null);

            var built = (Component)FactoryType.GetMethod("Create", Any)
                .Invoke(null, new[] { level, definition, TestPieceId });
            string[] builtLook = Describe(built);
            PieceType.GetMethod("ReleaseInstance").Invoke(built, null);
            Assert.That(takenLook, Is.EqualTo(builtLook), $"'{built.name}'");
        }

        /// <summary>Everything the player can see of a piece, and the state that rules read from it.</summary>
        private static string[] Describe(Component piece)
        {
            var lines = new List<string>();
            foreach (string state in new[]
                     {
                         "SourcePieceId", "IsFrozen", "IsBomb", "IsBombDefused", "BombRemainingSeconds", "IsKey",
                         "IsKeyLocked", "IsScissor", "IsRopeLocked", "IsMovementLocked", "RemainingProgressUnits"
                     })
                lines.Add($"{state}={Get(piece, state)}");
            foreach (SpriteRenderer sprite in piece.GetComponentsInChildren<SpriteRenderer>().Where(r => r.enabled))
                lines.Add($"sprite {sprite.sprite?.name} {sprite.sharedMaterial?.name} {sprite.color} {sprite.sortingOrder} {Place(sprite.transform)}");
            foreach (Behaviour text in piece.GetComponentsInChildren(TextType).Cast<Behaviour>().Where(t => t.enabled))
                lines.Add($"text {Get(text, "text")} {Get(text, "color")} {text.GetComponent<Renderer>().sortingOrder} {Place(text.transform)}");
            foreach (LineRenderer line in piece.GetComponentsInChildren<LineRenderer>().Where(r => r.enabled && r.positionCount > 0))
                lines.Add($"outline {line.positionCount} {line.startColor} {line.startWidth:F3} {line.sortingOrder}");
            var composite = piece.GetComponent<CompositeCollider2D>();
            lines.Add($"composite {composite.enabled} {composite.generationType} {composite.pathCount}");
            foreach (BoxCollider2D cell in ((IEnumerable)Get(piece, "collisionCells")).Cast<BoxCollider2D>())
                lines.Add($"cell {cell.enabled} {cell.size.x:F3} {cell.size.y:F3} {Place(cell.transform)}");
            lines.Sort(StringComparer.Ordinal);
            return lines.ToArray();
        }

        private static string Place(Transform transform) =>
            $"{transform.position.x:F3} {transform.position.y:F3} {transform.lossyScale.x:F3} {transform.lossyScale.y:F3} {transform.eulerAngles.z:F1}";

        private static List<KeyValuePair<object, Component>> Waiting(object board)
        {
            var waiting = (IDictionary)Get(Get(board, "hiddenPieceReserve"), "waiting");
            return waiting.Keys.Cast<object>()
                .Select(key => new KeyValuePair<object, Component>(key, (Component)waiting[key])).ToList();
        }

        private static List<Component> ActivePieces() =>
            ((IEnumerable)PieceType.GetProperty("ActivePieces", Any).GetValue(null)).Cast<Component>().ToList();

        private static bool IsKind(object definition, string kind) => kind == "Frozen"
            ? (int)Get(definition, "frozenMoveCount") > 0
            : Get(definition, "specialBlockType").ToString() == kind;

        private static IEnumerator LoadLevelHiding(string kind)
        {
            SerializedProperty levels = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(SequencePath)).FindProperty("levels");
            int levelIndex = -1;
            for (int index = 0; index < levels.arraySize && levelIndex < 0; index++)
            {
                UnityEngine.Object level = levels.GetArrayElementAtIndex(index).objectReferenceValue;
                if (level != null && ((IEnumerable)Get(level, "elevators")).Cast<object>()
                        .Concat(((IEnumerable)Get(level, "boxes")).Cast<object>())
                        .SelectMany(area => ((IEnumerable)Get(area, "hiddenPieces")).Cast<object>())
                        .Any(piece => IsKind(piece, kind)))
                    levelIndex = index;
            }

            if (levelIndex < 0)
                Assert.Ignore($"No campaign level hides a {kind} piece.");

            // Unity reports pooled outlines whose authored width curve is empty.
            LogAssert.ignoreFailingMessages = true;
            PlayerPrefs.SetInt(LevelIndexKey, levelIndex);
            LevelRuntimeType.GetMethod("ResetCampaignState", Any).Invoke(null, null);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
        }

        private static object Get(object target, string member)
        {
            Type type = target.GetType();
            FieldInfo field = type.GetField(member, Any | BindingFlags.FlattenHierarchy);
            return field != null ? field.GetValue(target) : type.GetProperty(member, Any).GetValue(target);
        }
    }
}
#endif
