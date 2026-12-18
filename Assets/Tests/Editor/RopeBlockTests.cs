using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Editor;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Gameplay.Reveal;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class RopeBlockTests
    {
        private readonly List<Object> cleanup = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            DOTween.KillAll();
            for (int index = cleanup.Count - 1; index >= 0; index--)
            {
                if (cleanup[index] != null)
                {
                    if (cleanup[index] is GameObject go && go.TryGetComponent(out PuzzlePiece trackedPiece))
                        typeof(PuzzlePiece).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(trackedPiece, null);
                    Object.DestroyImmediate(cleanup[index]);
                }
            }

            cleanup.Clear();
        }

        // ------------------------------------------------------------ Data

        [Test]
        public void GetScissorPairIndex_IsIndependentOfKeyPairIndex()
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            cleanup.Add(level);
            level.pieces = new List<PieceDefinition>
            {
                Piece("k1", PieceSpecialBlockType.Key),
                Piece("s1", PieceSpecialBlockType.Scissor),
                Piece("k2", PieceSpecialBlockType.Key),
                Piece("n1", PieceSpecialBlockType.Normal),
                Piece("s2", PieceSpecialBlockType.Scissor),
                Piece("r1", PieceSpecialBlockType.Rope)
            };

            Assert.That(level.GetKeyPairIndex("k1"), Is.EqualTo(0));
            Assert.That(level.GetKeyPairIndex("k2"), Is.EqualTo(1));
            Assert.That(level.GetScissorPairIndex("s1"), Is.EqualTo(0));
            Assert.That(level.GetScissorPairIndex("s2"), Is.EqualTo(1));
            Assert.That(level.GetScissorPairIndex("k1"), Is.EqualTo(-1));
            Assert.That(level.GetKeyPairIndex("s1"), Is.EqualTo(-1));
            Assert.That(level.GetScissorPairIndex("r1"), Is.EqualTo(-1));
            Assert.That(level.GetScissorPairIndex(null), Is.EqualTo(-1));
        }

        [Test]
        public void ScissorRopePairColor_WrapsAndIsSafeForInvalidIndex()
        {
            PieceVisualConfig config = ScriptableObject.CreateInstance<PieceVisualConfig>();
            cleanup.Add(config);

            Assert.That(config.GetScissorRopePairColor(10), Is.EqualTo(config.GetScissorRopePairColor(0)));
            Assert.That(config.GetScissorRopePairColor(-1), Is.EqualTo(Color.white));
            Assert.That(config.GetScissorRopePairColor(0), Is.Not.EqualTo(config.GetScissorRopePairColor(1)));
        }

        // ------------------------------------------------------------ Coordinator

        [Test]
        public void ThreeScissorRope_StaysLockedUntilThirdArrival_ThenWakesGravity()
        {
            int wakeCount = 0;
            RopeScissorCoordinator coordinator = new RopeScissorCoordinator(() => wakeCount++);
            FakePiece rope = FakePiece.Rope("s1", "s2", "s3");
            FakePiece s1 = FakePiece.Scissor("s1");
            FakePiece s2 = FakePiece.Scissor("s2");
            FakePiece s3 = FakePiece.Scissor("s3");
            List<FakePiece> active = new List<FakePiece> { rope, s1, s2, s3 };

            coordinator.NotifyPieceDestroyed(s1, active);
            rope.CompleteFlight("s1");
            coordinator.NotifyPieceDestroyed(s2, active);
            rope.CompleteFlight("s2");
            Assert.That(rope.IsRopeLocked, Is.True);
            Assert.That(wakeCount, Is.Zero);

            coordinator.NotifyPieceDestroyed(s3, active);
            Assert.That(rope.IsRopeLocked, Is.True, "The rope stays locked while the last Scissor is in the air.");
            rope.CompleteFlight("s3");

            Assert.That(rope.IsRopeLocked, Is.False);
            Assert.That(wakeCount, Is.EqualTo(1));
            Assert.That(coordinator.IsScissorConsumed("s1") && coordinator.IsScissorConsumed("s3"), Is.True);
        }

        [Test]
        public void ConcurrentScissorFlights_EachCutsOnlyItsOwnRope()
        {
            int wakeCount = 0;
            RopeScissorCoordinator coordinator = new RopeScissorCoordinator(() => wakeCount++);
            FakePiece rope = FakePiece.Rope("s1", "s2", "s3");
            FakePiece s1 = FakePiece.Scissor("s1");
            FakePiece s2 = FakePiece.Scissor("s2");
            List<FakePiece> active = new List<FakePiece> { rope, s1, s2 };

            coordinator.NotifyPieceDestroyed(s1, active);
            coordinator.NotifyPieceDestroyed(s2, active);
            Assert.That(rope.PendingFlightCount, Is.EqualTo(2));

            rope.CompleteFlight("s2");
            Assert.That(rope.HasActiveRope("s2"), Is.False);
            Assert.That(rope.HasActiveRope("s1"), Is.True);

            rope.CompleteFlight("s1");
            Assert.That(rope.HasActiveRope("s1"), Is.False);
            Assert.That(rope.HasActiveRope("s3"), Is.True);
            Assert.That(rope.IsRopeLocked, Is.True);
            Assert.That(wakeCount, Is.Zero);
        }

        [Test]
        public void ScissorWithoutPresentableFlight_CutsRopeImmediately()
        {
            int wakeCount = 0;
            RopeScissorCoordinator coordinator = new RopeScissorCoordinator(() => wakeCount++);
            FakePiece rope = FakePiece.Rope("s1");
            rope.CanPresentFlight = false;
            FakePiece s1 = FakePiece.Scissor("s1");

            coordinator.NotifyPieceDestroyed(s1, new List<FakePiece> { rope, s1 });

            Assert.That(rope.IsRopeLocked, Is.False);
            Assert.That(wakeCount, Is.EqualTo(1));
            Assert.That(s1.Detached, Is.True);
        }

        [Test]
        public void ScissorDestroyedBeforeRopeSpawns_IsRecordedAsConsumed()
        {
            RopeScissorCoordinator coordinator = new RopeScissorCoordinator(null);
            FakePiece s1 = FakePiece.Scissor("s1");

            coordinator.NotifyPieceDestroyed(s1, new List<FakePiece> { s1 });

            Assert.That(coordinator.IsScissorConsumed("s1"), Is.True);
            Assert.That(coordinator.IsScissorConsumed("s2"), Is.False);
            coordinator.Reset();
            Assert.That(coordinator.IsScissorConsumed("s1"), Is.False);
        }

        [Test]
        public void HammerOnRope_OpensAllRopes_AndBreaksActiveLinkedScissors()
        {
            RopeScissorCoordinator coordinator = new RopeScissorCoordinator(null);
            FakePiece rope = FakePiece.Rope("s1", "s2", "s3");
            FakePiece s1 = FakePiece.Scissor("s1");
            FakePiece s2 = FakePiece.Scissor("s2");
            FakePiece unrelated = FakePiece.Scissor("other");
            List<FakePiece> active = new List<FakePiece> { rope, s1, s2, unrelated };

            // s1 is already flying when the Hammer lands.
            coordinator.NotifyPieceDestroyed(s1, active);
            Assert.That(coordinator.TryBreakRopeWithHammer(rope, active), Is.True);

            Assert.That(rope.IsRopeLocked, Is.False);
            Assert.That(s2.IsScissor, Is.False);
            Assert.That(s2.BadgeBroken, Is.True);
            Assert.That(unrelated.IsScissor, Is.True);
            Assert.That(coordinator.IsScissorConsumed("s2"), Is.True);
            Assert.That(coordinator.IsScissorConsumed("s3"), Is.True, "A Scissor still inside a Box is consumed too.");

            // The late arrival is harmless and a second hit does nothing.
            rope.CompleteFlight("s1");
            Assert.That(coordinator.TryBreakRopeWithHammer(rope, active), Is.False);
        }

        // ------------------------------------------------------------ Validator

        [Test]
        public void Validator_WarnsForInvalidRopeAndScissorLinks()
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            cleanup.Add(level);
            PieceDefinition emptyRope = Piece("r0", PieceSpecialBlockType.Rope);
            PieceDefinition ropeA = Piece("rA", PieceSpecialBlockType.Rope);
            ropeA.ropeScissorPieceIds = new List<string> { "s1", "s1", "missing" };
            PieceDefinition ropeB = Piece("rB", PieceSpecialBlockType.Rope);
            ropeB.ropeScissorPieceIds = new List<string> { "s1" };
            level.pieces = new List<PieceDefinition>
            {
                emptyRope, ropeA, ropeB,
                Piece("s1", PieceSpecialBlockType.Scissor),
                Piece("s2", PieceSpecialBlockType.Scissor)
            };

            LogAssert.Expect(LogType.Warning, new Regex(@"\[RopeScissor\] Rope 'r0' has no Scissor links"));
            LogAssert.Expect(LogType.Warning, new Regex(@"\[RopeScissor\] Rope 'rA' links Scissor 's1' more than once"));
            LogAssert.Expect(LogType.Warning, new Regex(@"\[RopeScissor\] Rope 'rA' links missing or non-Scissor piece id 'missing'"));
            LogAssert.Expect(LogType.Warning, new Regex(@"\[RopeScissor\] Scissor 's1' is linked to 2 Ropes"));
            LogAssert.Expect(LogType.Warning, new Regex(@"\[RopeScissor\] Scissor 's2' is not linked to any Rope"));

            Assert.That(LevelBoardSnapshotRuntimeValidator.ValidateRopeScissorLinks(level, null), Is.EqualTo(5));
        }

        [Test]
        public void Validator_AcceptsValidRope()
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            cleanup.Add(level);
            PieceDefinition rope = Piece("r", PieceSpecialBlockType.Rope);
            rope.ropeScissorPieceIds = new List<string> { "s1", "s2" };
            level.pieces = new List<PieceDefinition>
            {
                rope,
                Piece("s1", PieceSpecialBlockType.Scissor),
                Piece("s2", PieceSpecialBlockType.Scissor)
            };

            Assert.That(LevelBoardSnapshotRuntimeValidator.ValidateRopeScissorLinks(level, null), Is.Zero);
        }

        [Test]
        public void EditorSelector_HidesAndBlocksScissorsAlreadyLinkedToAnotherRope()
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            cleanup.Add(level);
            PieceDefinition ropeA = Piece("rA", PieceSpecialBlockType.Rope);
            ropeA.ropeScissorPieceIds = new List<string> { "s1" };
            PieceDefinition ropeB = Piece("rB", PieceSpecialBlockType.Rope);
            PieceDefinition s1 = Piece("s1", PieceSpecialBlockType.Scissor);
            PieceDefinition s2 = Piece("s2", PieceSpecialBlockType.Scissor);
            level.pieces = new List<PieceDefinition> { ropeA, ropeB, s1, s2 };

            Assert.That(GravityLevelEditorWindow.IsScissorLinkedToAnotherRope(level, ropeB, "s1", out string ownerName), Is.True);
            Assert.That(ownerName, Is.EqualTo("rA"));
            Assert.That(GravityLevelEditorWindow.CanShowScissorInRopeMenu(level, ropeB, s1), Is.False);
            Assert.That(GravityLevelEditorWindow.CanAddRopeScissor(level, ropeB, s1), Is.False);

            Assert.That(GravityLevelEditorWindow.CanShowScissorInRopeMenu(level, ropeB, s2), Is.True);
            Assert.That(GravityLevelEditorWindow.CanAddRopeScissor(level, ropeB, s2), Is.True);

            // Own rope keeps the entry (shown disabled as "(linked)") while still preventing duplicates.
            Assert.That(GravityLevelEditorWindow.CanShowScissorInRopeMenu(level, ropeA, s1), Is.True);
            Assert.That(GravityLevelEditorWindow.CanAddRopeScissor(level, ropeA, s1), Is.False);

            ropeA.ropeScissorPieceIds.Clear();
            Assert.That(GravityLevelEditorWindow.CanShowScissorInRopeMenu(level, ropeB, s1), Is.True);
            Assert.That(GravityLevelEditorWindow.CanAddRopeScissor(level, ropeB, s1), Is.True);
        }

        [Test]
        public void LockedTapUnlockSources_ExcludeFrozenAndRevealContainedScissorsAndKeys()
        {
            GameObject boardGo = Track(new GameObject("UnlockSourceFilterBoard"));
            PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();

            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            cleanup.Add(level);
            level.boardColumns = 4;
            level.boardRows = 4;
            level.subdivisions = 1;
            level.boxes.Add(new BoxRevealDefinition
            {
                areaId = "box-1",
                bounds = new RevealAreaBounds { origin = new Vector2Int(2, 0), size = new Vector2Int(2, 2) },
                targetShredCount = 1
            });

            GravityBoardGrid grid = new GravityBoardGrid(4, 4);
            var cell = new List<GridCoordinate> { new GridCoordinate(0, 0) };
            PieceModel ropeModel = new PieceModel(1, new GridCoordinate(0, 0), default, cell);
            PieceModel frozenScissorModel = new PieceModel(2, new GridCoordinate(0, 1), default, cell);
            PieceModel boxedScissorModel = new PieceModel(3, new GridCoordinate(2, 0), default, cell);
            PieceModel visibleScissorModel = new PieceModel(4, new GridCoordinate(0, 2), default, cell);
            PieceModel lockModel = new PieceModel(5, new GridCoordinate(1, 0), default, cell);
            PieceModel frozenKeyModel = new PieceModel(6, new GridCoordinate(1, 1), default, cell);
            PieceModel boxedKeyModel = new PieceModel(7, new GridCoordinate(3, 0), default, cell);
            PieceModel visibleKeyModel = new PieceModel(8, new GridCoordinate(1, 2), default, cell);

            PieceModel[] allModels =
            {
                ropeModel, frozenScissorModel, boxedScissorModel, visibleScissorModel,
                lockModel, frozenKeyModel, boxedKeyModel, visibleKeyModel
            };
            for (int i = 0; i < allModels.Length; i++)
                grid.TryPlace(allModels[i]);

            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel>(allModels),
                new List<LevelBoardSnapshotIssue>());
            board.InitializeBoardSnapshot(snapshot);
            RevealAreaCoordinator revealCoordinator = new RevealAreaCoordinator();
            board.ConfigureRevealAreas(revealCoordinator);
            board.InitializeRevealAreas(level);

            PuzzlePiece ropePiece = CreateConfiguredPiece("Rope", 1, PieceSpecialBlockType.Rope,
                ropeScissorIds: new[] { "s-frozen", "s-boxed", "s-visible" });
            PuzzlePiece frozenScissor = CreateConfiguredPiece("FrozenScissor", 2, PieceSpecialBlockType.Scissor,
                frozenMoveCount: 1, scissorLinkId: "s-frozen");
            PuzzlePiece boxedScissor = CreateConfiguredPiece("BoxedScissor", 3, PieceSpecialBlockType.Scissor,
                scissorLinkId: "s-boxed");
            PuzzlePiece visibleScissor = CreateConfiguredPiece("VisibleScissor", 4, PieceSpecialBlockType.Scissor,
                scissorLinkId: "s-visible");

            PuzzlePiece lockPiece = CreateConfiguredPiece("Lock", 5, PieceSpecialBlockType.Lock,
                keyLinkId: "k-shared");
            PuzzlePiece frozenKey = CreateConfiguredPiece("FrozenKey", 6, PieceSpecialBlockType.Key,
                frozenMoveCount: 1, keyLinkId: "k-shared");
            PuzzlePiece boxedKey = CreateConfiguredPiece("BoxedKey", 7, PieceSpecialBlockType.Key,
                keyLinkId: "k-shared");
            PuzzlePiece visibleKey = CreateConfiguredPiece("VisibleKey", 8, PieceSpecialBlockType.Key,
                keyLinkId: "k-shared");

            List<string> ropeIdBuffer = new List<string>(4);
            HashSet<PuzzlePiece> results = new HashSet<PuzzlePiece>();

            PuzzleDragController.CollectMatchingScissorPieces(board, ropePiece, ropeIdBuffer, results);
            Assert.That(results, Is.EquivalentTo(new[] { visibleScissor }));

            // Direct pulse call on a frozen Scissor must stay suppressed.
            frozenScissor.PlayUnlockSourcePulse();
            Assert.That(GetPrivateBool(frozenScissor, "isUnlockPulseActive"), Is.False);

            results.Clear();
            PuzzleDragController.CollectMatchingKeyPieces(board, lockPiece, results);
            Assert.That(results, Is.EquivalentTo(new[] { visibleKey }));

            frozenKey.PlayUnlockSourcePulse();
            Assert.That(GetPrivateBool(frozenKey, "isUnlockPulseActive"), Is.False);

            // Once Ice thaws, those sources become visible for locked-tap feedback.
            frozenScissor.RefreshFreezeState(1);
            frozenKey.RefreshFreezeState(1);

            results.Clear();
            PuzzleDragController.CollectMatchingScissorPieces(board, ropePiece, ropeIdBuffer, results);
            Assert.That(results, Is.EquivalentTo(new[] { frozenScissor, visibleScissor }));

            results.Clear();
            PuzzleDragController.CollectMatchingKeyPieces(board, lockPiece, results);
            Assert.That(results, Is.EquivalentTo(new[] { frozenKey, visibleKey }));
        }

        // ------------------------------------------------------------ Presentation

        [Test]
        public void RopeBadgePresentation_ConcurrentFlightsReportTheirOwnIds()
        {
            TweenConfig tweenConfig = AssetDatabase.LoadAssetAtPath<TweenConfig>("Assets/TweenConfig.asset");
            Assert.That(tweenConfig, Is.Not.Null, "Expected Assets/TweenConfig.asset to exist.");

            GameObject owner = Track(new GameObject("RopeOwner"));
            GameObject slotRoot = Track(new GameObject("Slots"));
            slotRoot.transform.SetParent(owner.transform, false);
            Sprite sprite = Track(Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(.5f, .5f), 4f));
            List<SpriteRenderer> slots = new List<SpriteRenderer>();
            for (int index = 0; index < 6; index++)
            {
                GameObject slot = new GameObject("Slot" + index);
                slot.transform.SetParent(slotRoot.transform, false);
                SpriteRenderer renderer = slot.AddComponent<SpriteRenderer>();
                renderer.enabled = false;
                slots.Add(renderer);
            }

            RopeBadgePresentation presentation = new RopeBadgePresentation(slotRoot.transform, 10);
            presentation.ShowBand("s1", slots[0], owner.transform, sprite, null, Color.red, new Vector3(0f, .2f, 0f), new Vector2(1f, .1f), 0, 1);
            presentation.ShowBand("s2", slots[1], owner.transform, sprite, null, Color.blue, new Vector3(0f, -.2f, 0f), new Vector2(1f, .1f), 0, 1);
            Assert.That(presentation.Owns(slots[0]) && presentation.Owns(slots[1]), Is.True);

            List<string> arrivals = new List<string>();
            Action<string> onArrived = arrivals.Add;
            Assert.That(presentation.PlayScissorArrival("s1", slots[2], null, owner.transform, sprite, null, null, Color.red,
                new Vector3(-3f, 3f, 0f), Vector3.one, tweenConfig, onArrived), Is.True);
            Assert.That(presentation.PlayScissorArrival("s2", slots[3], null, owner.transform, sprite, null, null, Color.blue,
                new Vector3(3f, 3f, 0f), Vector3.one, tweenConfig, onArrived), Is.True);
            Assert.That(presentation.PlayScissorArrival("s1", slots[4], null, owner.transform, sprite, null, null, Color.red,
                Vector3.zero, Vector3.one, tweenConfig, onArrived), Is.False, "One flight per Scissor.");
            Assert.That(presentation.PlayScissorArrival("s3", slots[4], null, owner.transform, sprite, null, null, Color.red,
                Vector3.zero, Vector3.one, tweenConfig, onArrived), Is.False, "No band, no flight.");

            DOTween.CompleteAll(true);

            Assert.That(arrivals, Is.EquivalentTo(new[] { "s1", "s2" }));
            Assert.That(slots[2].transform.localPosition.y, Is.EqualTo(.2f).Within(.001f), "Flight s1 lands on band s1.");
            Assert.That(slots[3].transform.localPosition.y, Is.EqualTo(-.2f).Within(.001f), "Flight s2 lands on band s2.");

            presentation.Clear();
            for (int index = 0; index < slots.Count; index++)
            {
                Assert.That(presentation.Owns(slots[index]), Is.False);
                Assert.That(slots[index].enabled, Is.False);
            }
        }

        [Test]
        public void RopeBadgePresentation_SnipClosesBladesBeforeReportingArrival()
        {
            TweenConfig tweenConfig = AssetDatabase.LoadAssetAtPath<TweenConfig>("Assets/TweenConfig.asset");
            Assert.That(tweenConfig, Is.Not.Null, "Expected Assets/TweenConfig.asset to exist.");

            GameObject owner = Track(new GameObject("RopeOwner"));
            GameObject slotRoot = Track(new GameObject("Slots"));
            slotRoot.transform.SetParent(owner.transform, false);
            Sprite sprite = Track(Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(.5f, .5f), 4f));
            SpriteRenderer[] slots = new SpriteRenderer[3];
            for (int index = 0; index < slots.Length; index++)
            {
                GameObject slot = new GameObject("Slot" + index);
                slot.transform.SetParent(slotRoot.transform, false);
                slots[index] = slot.AddComponent<SpriteRenderer>();
                slots[index].enabled = false;
            }

            RopeBadgePresentation presentation = new RopeBadgePresentation(slotRoot.transform, 10);
            presentation.ShowBand("s1", slots[0], owner.transform, sprite, null, Color.red, Vector3.zero, new Vector2(1f, .1f), 0, 1);
            string arrived = null;
            Assert.That(presentation.PlayScissorArrival("s1", slots[1], slots[2], owner.transform, sprite, sprite, null,
                Color.red, new Vector3(2f, 2f, 0f), Vector3.one, tweenConfig, id => arrived = id), Is.True);
            Assert.That(slots[2].transform.parent, Is.SameAs(slots[1].transform), "The front blade rides on the back blade.");

            DOTween.CompleteAll(true);

            Assert.That(arrived, Is.EqualTo("s1"));
            float close = tweenConfig.ScissorSnipCloseAngle;
            Assert.That(Mathf.DeltaAngle(0f, slots[1].transform.eulerAngles.z), Is.EqualTo(close).Within(.5f));
            Assert.That(Mathf.DeltaAngle(0f, slots[2].transform.eulerAngles.z), Is.EqualTo(-close).Within(.5f));

            presentation.Clear();
            Assert.That(presentation.Owns(slots[1]) || presentation.Owns(slots[2]), Is.False);
            Assert.That(slots[2].transform.parent, Is.SameAs(slotRoot.transform));
        }

        // ------------------------------------------------------------ Helpers

        private T Track<T>(T obj) where T : Object
        {
            cleanup.Add(obj);
            return obj;
        }

        private PuzzlePiece CreateConfiguredPiece(
            string name,
            int sourceId,
            PieceSpecialBlockType type,
            int frozenMoveCount = 0,
            string keyLinkId = null,
            string scissorLinkId = null,
            IReadOnlyList<string> ropeScissorIds = null)
        {
            GameObject go = Track(new GameObject(name));
            PuzzlePiece piece = go.AddComponent<PuzzlePiece>();
            RopeScissorRuntimeSetup ropeSetup = new RopeScissorRuntimeSetup(
                scissorLinkId,
                Color.white,
                ropeScissorIds,
                null,
                null,
                1f,
                null,
                .1f,
                .1f,
                1f,
                null);
            piece.Configure(new PieceRuntimeSetup(
                sourceId,
                1,
                Color.white,
                null,
                new List<BoxCollider2D>(),
                new List<SpriteRenderer>(),
                null,
                Color.white,
                Color.white,
                null,
                1f,
                null,
                4,
                frozenMoveCount,
                null,
                1f,
                Color.black,
                Color.white,
                .2f,
                Vector2.zero,
                50,
                type,
                10f,
                null,
                1f,
                Color.red,
                Color.white,
                .2f,
                Vector2.zero,
                50,
                keyLinkId,
                null,
                null,
                1f,
                null,
                Color.white,
                ropeSetup));
            typeof(PuzzlePiece)
                .GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.Invoke(piece, null);
            return piece;
        }

        private static bool GetPrivateBool(object instance, string fieldName)
        {
            var field = instance.GetType().GetField(
                fieldName,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Expected field '{fieldName}'.");
            return (bool)field.GetValue(instance);
        }

        private static PieceDefinition Piece(string id, PieceSpecialBlockType type)
        {
            return new PieceDefinition { pieceId = id, name = id, specialBlockType = type };
        }

        /// <summary>Plain-C# stand-in for a PuzzlePiece. Flights wait until <see cref="CompleteFlight"/>.</summary>
        private sealed class FakePiece : IRopeScissorPiece
        {
            private readonly List<string> ropes = new List<string>();
            private readonly Dictionary<string, Action<IRopeScissorPiece, string>> pendingFlights =
                new Dictionary<string, Action<IRopeScissorPiece, string>>();

            public bool IsScissor { get; private set; }
            public string ScissorLinkId { get; private set; }
            public bool IsRopeLocked => ropes.Count > 0;
            public bool CanPresentFlight { get; set; } = true;
            public bool Detached { get; private set; }
            public bool BadgeBroken { get; private set; }
            public int PendingFlightCount => pendingFlights.Count;

            public static FakePiece Scissor(string id)
            {
                return new FakePiece { IsScissor = true, ScissorLinkId = id };
            }

            public static FakePiece Rope(params string[] scissorIds)
            {
                FakePiece piece = new FakePiece();
                piece.ropes.AddRange(scissorIds);
                return piece;
            }

            public void CompleteFlight(string scissorId)
            {
                if (pendingFlights.TryGetValue(scissorId, out Action<IRopeScissorPiece, string> handler))
                {
                    pendingFlights.Remove(scissorId);
                    handler(this, scissorId);
                }
            }

            public bool HasActiveRope(string scissorId) => ropes.Contains(scissorId);

            public void CopyActiveRopeIds(List<string> buffer) => buffer.AddRange(ropes);

            public Vector3 DetachScissorBadgeForFlight()
            {
                IsScissor = false;
                Detached = true;
                return Vector3.zero;
            }

            public void BreakScissorBadge()
            {
                IsScissor = false;
                BadgeBroken = true;
            }

            public bool TryBeginScissorArrival(string scissorId, Vector3 worldStart, Action<IRopeScissorPiece, string> onArrived)
            {
                if (!CanPresentFlight || !ropes.Contains(scissorId))
                    return false;

                pendingFlights[scissorId] = onArrived;
                return true;
            }

            public bool TryCutRope(string scissorId) => ropes.Remove(scissorId);

            public bool TryReleaseAllRopes(List<string> releasedScissorIds)
            {
                if (ropes.Count == 0)
                    return false;

                releasedScissorIds.AddRange(ropes);
                ropes.Clear();
                pendingFlights.Clear();
                return true;
            }
        }
    }
}
