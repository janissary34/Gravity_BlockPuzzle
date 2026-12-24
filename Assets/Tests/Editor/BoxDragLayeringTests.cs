using System.Collections.Generic;
using System.Reflection;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Gameplay.Reveal;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class BoxDragLayeringTests
    {
        private const string BoxPrefabPath = "Assets/MainPrefabs/BoxRevealArea.prefab";
        private const string ConfigPath = "Assets/Config/RevealPresentationConfig.asset";
        private const int RestingBrickOrder = 5;

        private sealed class LayeringPresentation : IRevealAreaPresentation, IBoxDragLayeringPresentation
        {
            public readonly List<bool> Calls = new List<bool>();

            public void SetBoxRemaining(int remaining, int target) { }
            public void PlayOpening(RevealAreaKind kind, System.Action onCompleted) { }
            public void SetPieceDragActive(bool isActive) => Calls.Add(isActive);
        }

        [Test]
        public void DraggedPieceShadow_DrawsAboveEveryBoxLayer_AndBoxOrderReturnsOnDrop()
        {
            RevealPresentationConfig config = AssetDatabase.LoadAssetAtPath<RevealPresentationConfig>(ConfigPath);
            PieceLiftPresentationConfig liftConfig = ScriptableObject.CreateInstance<PieceLiftPresentationConfig>();
            GameObject instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(BoxPrefabPath));
            try
            {
                BoxRevealAreaView view = instance.GetComponent<BoxRevealAreaView>();
                typeof(BoxRevealAreaView).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(view, null);
                // TextMeshPro logs a material-instance error for outline changes in edit mode.
                LogAssert.ignoreFailingMessages = true;
                view.Initialize("box", Vector2.zero, new Vector2(3f, 2f), config);
                LogAssert.ignoreFailingMessages = false;

                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                SpriteMask mask = instance.GetComponentInChildren<SpriteMask>(true);
                int[] restingOrders = System.Array.ConvertAll(renderers, renderer => renderer.sortingOrder);
                int restingMaskFront = mask.frontSortingOrder;
                int heldShadowOrder = RestingBrickOrder + liftConfig.LiftedSortingOrderOffset - 1;

                view.SetPieceDragActive(true);
                view.SetPieceDragActive(true);

                int offset = config.boxSortingOrderWhileDragging - config.boxSortingOrder;
                for (int index = 0; index < renderers.Length; index++)
                {
                    if (renderers[index] is SpriteMask)
                        continue;

                    Assert.That(renderers[index].sortingOrder, Is.LessThan(heldShadowOrder), renderers[index].name);
                    Assert.That(renderers[index].sortingOrder, Is.EqualTo(restingOrders[index] + offset), renderers[index].name);
                }
                Assert.That(mask.frontSortingOrder, Is.EqualTo(restingMaskFront + offset));

                view.SetPieceDragActive(false);

                for (int index = 0; index < renderers.Length; index++)
                    Assert.That(renderers[index].sortingOrder, Is.EqualTo(restingOrders[index]), renderers[index].name);
                Assert.That(mask.frontSortingOrder, Is.EqualTo(restingMaskFront));
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
                Object.DestroyImmediate(instance);
                Object.DestroyImmediate(liftConfig);
            }
        }

        [Test]
        public void BoxLayering_FollowsDraggingStateOfTheWholeGroup()
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            level.boardColumns = 4;
            level.boardRows = 10;
            level.subdivisions = 1;
            level.boxes.Add(new BoxRevealDefinition
            {
                areaId = "box",
                targetShredCount = 4,
                bounds = new RevealAreaBounds { origin = new Vector2Int(0, 6), size = new Vector2Int(2, 2) }
            });
            GameObject boardObject = new GameObject("BoxLayeringBoard");
            try
            {
                PrototypeBoard board = boardObject.AddComponent<PrototypeBoard>();
                PieceModel piece = new PieceModel(
                    1,
                    new GridCoordinate(3, 0),
                    new GridCoordinate(0, 0),
                    new List<GridCoordinate> { new GridCoordinate(0, 0) });
                board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                    new GravityBoardGrid(4, 10),
                    new List<PieceModel> { piece },
                    new List<LevelBoardSnapshotIssue>()));
                LayeringPresentation presentation = new LayeringPresentation();
                RevealAreaCoordinator coordinator = new RevealAreaCoordinator();
                coordinator.RegisterPresentation("box", presentation);
                board.ConfigureRevealAreas(coordinator);
                coordinator.Initialize(board, level);

                coordinator.NotifyPieceStateChanged(1, PieceState.Placed, PieceState.Dragging);
                coordinator.NotifyPieceStateChanged(2, PieceState.Placed, PieceState.Dragging);
                coordinator.NotifyPieceStateChanged(3, PieceState.Spawned, PieceState.Placed);
                Assert.That(presentation.Calls, Is.EqualTo(new[] { true }));

                coordinator.NotifyPieceStateChanged(1, PieceState.Dragging, PieceState.HandoffToPhysics);
                Assert.That(presentation.Calls, Is.EqualTo(new[] { true }), "One member is still held.");

                coordinator.NotifyPieceStateChanged(2, PieceState.Dragging, PieceState.Placed);
                Assert.That(presentation.Calls, Is.EqualTo(new[] { true, false }));
            }
            finally
            {
                Object.DestroyImmediate(boardObject);
                Object.DestroyImmediate(level);
            }
        }
    }
}
