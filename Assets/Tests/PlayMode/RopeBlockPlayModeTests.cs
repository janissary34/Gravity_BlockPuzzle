using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>
    /// Rope/Scissor rules on real pooled <c>PuzzlePiece</c> roots and the real
    /// board-owned coordinator. The test roots have no presentation slots, so
    /// every Scissor uses the ADR-006 "no presentable flight" path and cuts
    /// its rope immediately; flight timing itself is covered in EditMode.
    /// </summary>
    public sealed class RopeBlockPlayModeTests
    {
        private static readonly Type BootstrapType = Type.GetType("GravityPuzzle.PrototypeBootstrap, Assembly-CSharp");
        private static readonly Type BoardType = Type.GetType("GravityPuzzle.PrototypeBoard, Assembly-CSharp");
        private static readonly Type DragControllerType = Type.GetType("GravityPuzzle.PuzzleDragController, Assembly-CSharp");
        private static readonly Type PuzzlePieceType = Type.GetType("GravityPuzzle.PuzzlePiece, Assembly-CSharp");
        private static readonly Type FallViewType = Type.GetType("GravityPuzzle.Presentation.Views.PieceGridFallView, Assembly-CSharp");
        private static readonly Type SpecialBlockType = Type.GetType("GravityPuzzle.PieceSpecialBlockType, Assembly-CSharp");
        private static readonly Type SetupType = Type.GetType("GravityPuzzle.Gameplay.Pieces.PieceRuntimeSetup, Assembly-CSharp");
        private static readonly Type RopeSetupType = Type.GetType("GravityPuzzle.Gameplay.Pieces.RopeScissorRuntimeSetup, Assembly-CSharp");
        private static readonly Type CoordinatorType = Type.GetType("GravityPuzzle.Gameplay.Pieces.RopeScissorCoordinator, Assembly-CSharp");

        private readonly List<UnityEngine.Object> cleanupObjects = new List<UnityEngine.Object>();
        private object board;
        private object coordinator;
        private ScriptableObject tweenConfig;

        [SetUp]
        public void SetUp()
        {
            Assert.That(BoardType, Is.Not.Null);
            Assert.That(PuzzlePieceType, Is.Not.Null);
            Assert.That(SetupType, Is.Not.Null);
            Assert.That(RopeSetupType, Is.Not.Null);

            tweenConfig = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/TweenConfig.asset");
            GameObject camGo = Track(new GameObject("RopeTestCamera"));
            Camera camera = camGo.AddComponent<Camera>();
            BootstrapType?.GetMethod("ConfigureSceneCamera", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                ?.Invoke(null, new object[] { camera });

            GameObject boardGo = Track(new GameObject("RopeTestBoard"));
            board = boardGo.AddComponent(BoardType);
            boardGo.AddComponent(DragControllerType);
            coordinator = BoardType.GetField("ropeScissorCoordinator", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(board);
            Assert.That(coordinator, Is.Not.Null);
        }

        [TearDown]
        public void TearDown()
        {
            BootstrapType?.GetMethod("ConfigureSceneCamera", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                ?.Invoke(null, new object[] { null });

            for (int index = cleanupObjects.Count - 1; index >= 0; index--)
            {
                if (cleanupObjects[index] != null)
                    UnityEngine.Object.DestroyImmediate(cleanupObjects[index]);
            }

            cleanupObjects.Clear();
            board = null;
            coordinator = null;
        }

        [UnityTest]
        public IEnumerator Rope_StaysLockedUntilItsLastScissorIsDestroyed()
        {
            object rope = CreatePiece("Rope", 0, "Rope", null, new[] { "s1", "s2", "s3" });
            object s1 = CreatePiece("Scissor1", 1, "Scissor", "s1", null);
            object s2 = CreatePiece("Scissor2", 2, "Scissor", "s2", null);
            object s3 = CreatePiece("Scissor3", 3, "Scissor", "s3", null);
            yield return null;

            Assert.That(Get<bool>(rope, "IsRopeLocked"), Is.True);
            Assert.That(Get<bool>(rope, "IsMovementLocked"), Is.True);
            Assert.That(Get<bool>(s1, "IsScissor"), Is.True);

            NotifyDestroyed(s1);
            NotifyDestroyed(s2);
            Assert.That(Get<bool>(rope, "IsRopeLocked"), Is.True);
            Assert.That(HasActiveRope(rope, "s1") || HasActiveRope(rope, "s2"), Is.False);
            Assert.That(HasActiveRope(rope, "s3"), Is.True);

            NotifyDestroyed(s3);
            Assert.That(Get<bool>(rope, "IsRopeLocked"), Is.False);
            Assert.That(Get<bool>(rope, "IsMovementLocked"), Is.False);
        }

        [UnityTest]
        public IEnumerator RopeSpawnedAfterItsScissors_StartsWithThoseRopesCut()
        {
            object s1 = CreatePiece("Scissor1", 1, "Scissor", "s1", null);
            yield return null;
            NotifyDestroyed(s1);

            object partlyCut = CreatePiece("RopeFromBox", 0, "Rope", null, new[] { "s1", "s2" });
            Assert.That(Get<bool>(partlyCut, "IsRopeLocked"), Is.True);
            Assert.That(HasActiveRope(partlyCut, "s1"), Is.False);
            Assert.That(HasActiveRope(partlyCut, "s2"), Is.True);

            object fullyCut = CreatePiece("RopeFromBox2", 5, "Rope", null, new[] { "s1" });
            Assert.That(Get<bool>(fullyCut, "IsRopeLocked"), Is.False, "A Rope whose Scissors are all consumed spawns open.");
        }

        [UnityTest]
        public IEnumerator HammerOnRope_OpensAllRopes_AndActiveScissorsBecomeNormal()
        {
            object rope = CreatePiece("Rope", 0, "Rope", null, new[] { "s1", "s2" });
            object s1 = CreatePiece("Scissor1", 1, "Scissor", "s1", null);
            object s2 = CreatePiece("Scissor2", 2, "Scissor", "s2", null);
            yield return null;

            bool hit = (bool)BoardType.GetMethod("TryBreakRopeWithHammer").Invoke(board, new[] { rope });

            Assert.That(hit, Is.True);
            Assert.That(Get<bool>(rope, "IsRopeLocked"), Is.False);
            Assert.That(Get<bool>(s1, "IsScissor"), Is.False);
            Assert.That(Get<bool>(s2, "IsScissor"), Is.False);
            Assert.That(IsScissorConsumed("s1") && IsScissorConsumed("s2"), Is.True);
            Assert.That((bool)BoardType.GetMethod("TryBreakRopeWithHammer").Invoke(board, new[] { rope }), Is.False);
        }

        [UnityTest]
        public IEnumerator IceOverRope_IceBreaksFirst_ThenRopes()
        {
            object rope = CreatePiece("IceRope", 0, "Rope", null, new[] { "s1" }, frozenMoveCount: 1);
            yield return null;

            Assert.That(Get<bool>(rope, "IsFrozen"), Is.True);
            Assert.That(Get<bool>(rope, "IsRopeLocked"), Is.True);

            bool chipped = (bool)PuzzlePieceType.GetMethod("TryChipIceWithHammer").Invoke(rope, new object[] { 0 });
            Assert.That(chipped, Is.True);
            Assert.That(Get<bool>(rope, "IsFrozen"), Is.False);
            Assert.That(Get<bool>(rope, "IsRopeLocked"), Is.True, "The ice hit must not cut the ropes.");

            BoardType.GetMethod("TryBreakRopeWithHammer").Invoke(board, new[] { rope });
            Assert.That(Get<bool>(rope, "IsRopeLocked"), Is.False);
        }

        [UnityTest]
        public IEnumerator PooledPiece_DoesNotLeakRopeOrScissorState()
        {
            object piece = CreatePiece("Pooled", 0, "Rope", null, new[] { "s1", "s2" });
            yield return null;
            Assert.That(Get<bool>(piece, "IsRopeLocked"), Is.True);

            PuzzlePieceType.GetMethod("OnDespawn").Invoke(piece, null);
            Assert.That(Get<bool>(piece, "IsRopeLocked"), Is.False);
            Assert.That(HasActiveRope(piece, "s1"), Is.False);

            PuzzlePieceType.GetMethod("OnSpawn").Invoke(piece, null);
            Configure(piece, 0, "Normal", null, null, 0);
            Assert.That(Get<bool>(piece, "IsRopeLocked"), Is.False);
            Assert.That(Get<bool>(piece, "IsScissor"), Is.False);
            Assert.That(Get<string>(piece, "ScissorLinkId"), Is.Null);

            Configure(piece, 0, "Scissor", "s9", null, 0);
            Assert.That(Get<bool>(piece, "IsScissor"), Is.True);
            Assert.That(HasActiveRope(piece, "s1"), Is.False);
        }

        // ------------------------------------------------------------ Helpers

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null)
                cleanupObjects.Add(obj);
            return obj;
        }

        private static T Get<T>(object target, string property)
        {
            return (T)target.GetType().GetProperty(property, BindingFlags.Instance | BindingFlags.Public).GetValue(target);
        }

        private static bool HasActiveRope(object piece, string scissorId)
        {
            return (bool)PuzzlePieceType.GetMethod("HasActiveRope").Invoke(piece, new object[] { scissorId });
        }

        private bool IsScissorConsumed(string scissorId)
        {
            return (bool)BoardType.GetMethod("IsScissorConsumed").Invoke(board, new object[] { scissorId });
        }

        /// <summary>Same call the board makes from its authoritative piece-destruction notification.</summary>
        private void NotifyDestroyed(object piece)
        {
            object activePieces = PuzzlePieceType.GetProperty("ActivePieces", BindingFlags.Static | BindingFlags.Public).GetValue(null);
            MethodInfo notify = CoordinatorType.GetMethod("NotifyPieceDestroyed").MakeGenericMethod(PuzzlePieceType);
            notify.Invoke(coordinator, new[] { piece, activePieces });
        }

        private object CreatePiece(
            string name,
            int sourceId,
            string blockType,
            string scissorId,
            string[] ropeScissorIds,
            int frozenMoveCount = 0)
        {
            GameObject go = Track(new GameObject(name));
            go.SetActive(false);
            go.transform.position = new Vector3(sourceId * 2f, 0f, 0f);
            object fallView = go.AddComponent(FallViewType);
            FieldInfo tweenField = FallViewType.GetField("tweenConfig", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            tweenField?.SetValue(fallView, tweenConfig);
            object piece = go.AddComponent(PuzzlePieceType);
            go.SetActive(true);
            Configure(piece, sourceId, blockType, scissorId, ropeScissorIds, frozenMoveCount);
            return piece;
        }

        private void Configure(
            object piece,
            int sourceId,
            string blockType,
            string scissorId,
            string[] ropeScissorIds,
            int frozenMoveCount)
        {
            Component pieceComponent = (Component)piece;
            GameObject cell = Track(new GameObject("Cell"));
            cell.transform.SetParent(pieceComponent.transform, false);
            BoxCollider2D collider = cell.AddComponent<BoxCollider2D>();
            collider.size = Vector2.one;
            GameObject visual = Track(new GameObject("Visual"));
            visual.transform.SetParent(cell.transform, false);
            SpriteRenderer renderer = visual.AddComponent<SpriteRenderer>();
            renderer.sprite = Track(Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(.5f, .5f), 4f));

            List<Color> ropeColors = new List<Color>();
            if (ropeScissorIds != null)
            {
                for (int index = 0; index < ropeScissorIds.Length; index++)
                    ropeColors.Add(Color.red);
            }

            object ropeSetup = Construct(RopeSetupType, new Dictionary<string, object>
            {
                { "scissorLinkId", scissorId },
                { "scissorBadgeColor", Color.white },
                { "ropeScissorLinkIds", ropeScissorIds != null ? new List<string>(ropeScissorIds) : null },
                { "ropeScissorColors", ropeColors }
            });
            object setup = Construct(SetupType, new Dictionary<string, object>
            {
                { "sourcePieceId", sourceId },
                { "progressUnits", 1 },
                { "visualColor", Color.white },
                { "collisionCells", new List<BoxCollider2D> { collider } },
                { "collisionCellVisuals", new List<SpriteRenderer> { renderer } },
                { "specialBlockType", Enum.Parse(SpecialBlockType, blockType) },
                { "frozenMoveCount", frozenMoveCount },
                { "iceCounterFontSize", .55f },
                { "bombTimerSeconds", 10f },
                { "keyLockBadgeColor", Color.white },
                { "ropeScissor", ropeSetup }
            });

            PuzzlePieceType.GetMethod("Configure", new[] { SetupType }).Invoke(piece, new[] { setup });
        }

        /// <summary>Builds a readonly setup struct by parameter name; unnamed parameters take their type default.</summary>
        private static object Construct(Type type, Dictionary<string, object> values)
        {
            ConstructorInfo constructor = type.GetConstructors()[0];
            ParameterInfo[] parameters = constructor.GetParameters();
            object[] arguments = new object[parameters.Length];
            for (int index = 0; index < parameters.Length; index++)
            {
                ParameterInfo parameter = parameters[index];
                if (values.TryGetValue(parameter.Name, out object value))
                    arguments[index] = value;
                else
                    arguments[index] = parameter.ParameterType.IsValueType
                        ? Activator.CreateInstance(parameter.ParameterType)
                        : null;
            }

            return constructor.Invoke(arguments);
        }
    }
}
