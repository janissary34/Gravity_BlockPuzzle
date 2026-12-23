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
    public sealed class IdleHintPlayModeTests
    {
        private static readonly Type BootstrapType = Type.GetType("GravityPuzzle.PrototypeBootstrap, Assembly-CSharp");
        private static readonly Type LevelType = Type.GetType("GravityPuzzle.GravityLevelDefinition, Assembly-CSharp");
        private static readonly Type RuntimeType = Type.GetType("GravityPuzzle.GravityLevelRuntime, Assembly-CSharp");
        private static readonly Type BoardType = Type.GetType("GravityPuzzle.PrototypeBoard, Assembly-CSharp");
        private static readonly Type DragControllerType = Type.GetType("GravityPuzzle.PuzzleDragController, Assembly-CSharp");
        private static readonly Type PieceType = Type.GetType("GravityPuzzle.PuzzlePiece, Assembly-CSharp");
        private static readonly Type PieceModelType = Type.GetType("GravityPuzzle.Gameplay.Pieces.PieceModel, Assembly-CSharp");
        private static readonly Type GridType = Type.GetType("GravityPuzzle.Core.Grid.GravityBoardGrid, Assembly-CSharp");
        private static readonly Type SnapshotType = Type.GetType("GravityPuzzle.Core.Grid.LevelBoardSnapshot, Assembly-CSharp");
        private static readonly Type SnapshotIssueType = Type.GetType("GravityPuzzle.Core.Grid.LevelBoardSnapshotIssue, Assembly-CSharp");
        private static readonly Type CoordinateType = Type.GetType("GravityPuzzle.Core.Grid.GridCoordinate, Assembly-CSharp");
        private static readonly Type CoordsType = Type.GetType("GravityPuzzle.Core.Grid.GravityLevelGridCoordinates, Assembly-CSharp");
        private static readonly Type FallViewType = Type.GetType("GravityPuzzle.Presentation.Views.PieceGridFallView, Assembly-CSharp");
        private static readonly Type TweenConfigType = Type.GetType("GravityPuzzle.Config.TweenConfig, Assembly-CSharp");

        [UnityTest]
        public IEnumerator PreMove_EmptySpaceAndTrappedPieceTaps_DoNotResetIdleTimer()
        {
            IdleHintPlayModeFixture fixture = new IdleHintPlayModeFixture();
            try
            {
                fixture.Create(columns: 4, rows: 4, subdivisions: 4, earlyIdleDelay: 1.0f);
                // Block off bottom-left (0, 0) so piece 1 is completely trapped.
                for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    if (x >= 4 || y >= 4)
                        fixture.SetBlockedCell(x, y);
                }

                var trapped = fixture.AddBlock(1, anchorX: 0, anchorY: 0, widthCells: 4, heightCells: 4);
                var locked = fixture.AddBlock(2, anchorX: 12, anchorY: 0, widthCells: 4, heightCells: 4);
                fixture.SetPieceFrozen(locked.piece, true);
                var movable = fixture.AddBlock(3, anchorX: 8, anchorY: 0, widthCells: 4, heightCells: 4);

                fixture.InitializeBoard();
                yield return null;

                Assert.That(fixture.IsTimerStarted, Is.False);

                // Accumulate ~0.6s of inactivity before taps.
                yield return new WaitForSeconds(0.6f);
                float elapsedBeforeTaps = fixture.IdleHintElapsed;
                Assert.That(elapsedBeforeTaps, Is.GreaterThanOrEqualTo(0.5f));

                // Tap empty grid cell (4, 12) -> must NOT reset timer.
                fixture.TapWorldCell(4, 12);
                Assert.That(fixture.IdleHintElapsed, Is.GreaterThanOrEqualTo(elapsedBeforeTaps));

                // Tap trapped piece (0, 0) -> must NOT reset timer.
                fixture.TapWorldCell(0, 0);
                fixture.ReleaseDrag();
                Assert.That(fixture.IdleHintElapsed, Is.GreaterThanOrEqualTo(elapsedBeforeTaps));

                // Wait remainder past 1.0s threshold -> movable piece must highlight!
                yield return new WaitForSeconds(0.55f);

                Assert.That(fixture.IsIdleHintActive, Is.True);
                Assert.That(fixture.IsPieceHighlighted(movable.piece), Is.True);
                Assert.That(fixture.IsPieceHighlighted(trapped.piece), Is.False);
                Assert.That(fixture.IsPieceHighlighted(locked.piece), Is.False);
            }
            finally
            {
                fixture.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator TappingFrozenPiece_StartsLevelTimerAndDisarmsHint()
        {
            IdleHintPlayModeFixture fixture = new IdleHintPlayModeFixture();
            try
            {
                fixture.Create(columns: 4, rows: 4, subdivisions: 4, earlyIdleDelay: 1.0f);
                var frozen = fixture.AddBlock(1, anchorX: 12, anchorY: 0, widthCells: 4, heightCells: 4);
                fixture.SetPieceFrozen(frozen.piece, true);
                var movable = fixture.AddBlock(2, anchorX: 4, anchorY: 0, widthCells: 4, heightCells: 4);
                fixture.InitializeBoard();
                yield return new WaitForSeconds(0.3f);
                Assert.That(fixture.IsTimerStarted, Is.False);
                Assert.That(fixture.IdleHintElapsed, Is.GreaterThan(0f));

                // A locked-block tap is a real player action: the level starts, so the
                // level-start hint is over.
                fixture.TapWorldCell(12, 0);
                Assert.That(fixture.IsTimerStarted, Is.True);

                yield return new WaitForSeconds(1.15f);
                Assert.That(fixture.IsIdleHintActive, Is.False);
                Assert.That(fixture.IsPieceHighlighted(movable.piece), Is.False);
            }
            finally
            {
                fixture.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator TouchingMovablePiece_ClearsHighlightAndDisarmsForActiveGameplay()
        {
            IdleHintPlayModeFixture fixture = new IdleHintPlayModeFixture();
            try
            {
                fixture.Create(columns: 4, rows: 4, subdivisions: 4, earlyIdleDelay: 1.0f);
                var movable = fixture.AddBlock(1, anchorX: 4, anchorY: 0, widthCells: 4, heightCells: 4);
                fixture.InitializeBoard();

                yield return null;
                yield return new WaitForSeconds(1.15f);

                Assert.That(fixture.IsIdleHintActive, Is.True);
                Assert.That(fixture.IsPieceHighlighted(movable.piece), Is.True);

                // Touch movable piece -> clears highlight immediately, starts gameplay timer,
                // and keeps idle hint disarmed while actively playing.
                fixture.TapWorldCell(4, 0);
                Assert.That(fixture.IsTimerStarted, Is.True);
                Assert.That(fixture.IsIdleHintActive, Is.False);
                Assert.That(fixture.IsPieceHighlighted(movable.piece), Is.False);
                Assert.That(fixture.IdleHintElapsed, Is.EqualTo(0f).Within(0.05f));

                // Release movable piece and wait in active gameplay -> must NOT re-trigger mid-game.
                fixture.ReleaseDrag();
                yield return new WaitForSeconds(2.2f);

                Assert.That(fixture.IsTimerStarted, Is.True);
                Assert.That(fixture.IsIdleHintActive, Is.False);
                Assert.That(fixture.IsPieceHighlighted(movable.piece), Is.False);
            }
            finally
            {
                fixture.Dispose();
            }
        }

        private sealed class IdleHintPlayModeFixture : IDisposable
        {
            private readonly List<UnityEngine.Object> cleanupObjects = new List<UnityEngine.Object>();
            private readonly List<object> models = new List<object>();
            private ScriptableObject level;
            private object grid;
            private object board;
            private object controller;
            private ScriptableObject tweenConfig;
            private int subdivisions = 4;

            public bool IsTimerStarted => (bool)BoardType.GetProperty("IsTimerStarted").GetValue(board);
            public bool IsIdleHintActive => (bool)BoardType.GetProperty("IsIdleHintActive").GetValue(board);
            public float IdleHintElapsed => (float)BoardType.GetProperty("IdleHintElapsed").GetValue(board);

            public bool IsPieceHighlighted(Component piece)
            {
                return (bool)PieceType.GetProperty("IsIdleHintHighlighted").GetValue(piece);
            }

            public void Create(int columns, int rows, int subdivisions, float earlyIdleDelay)
            {
                this.subdivisions = subdivisions;
                level = Track(ScriptableObject.CreateInstance(LevelType));
                LevelType.GetField("boardColumns").SetValue(level, columns);
                LevelType.GetField("boardRows").SetValue(level, rows);
                LevelType.GetField("subdivisions").SetValue(level, subdivisions);
                LevelType.GetField("timeLimit").SetValue(level, 60f);

                RuntimeType.GetMethod("ResetLevelSequence", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null);
                Array levels = Array.CreateInstance(LevelType, 1);
                levels.SetValue(level, 0);
                RuntimeType.GetField("levels", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, levels);
                RuntimeType.GetField("currentLevelIndex", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0);
                RuntimeType.GetField("levelSequenceInitialized", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true);

                ScriptableObject sourceConfig = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/TweenConfig.asset");
                Assert.That(sourceConfig, Is.Not.Null);
                tweenConfig = Track(UnityEngine.Object.Instantiate(sourceConfig));
                TweenConfigType.GetField("earlyLevelThreshold", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(tweenConfig, 5);
                TweenConfigType.GetField("earlyLevelIdleDelay", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(tweenConfig, earlyIdleDelay);
                TweenConfigType.GetField("standardLevelIdleDelay", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(tweenConfig, earlyIdleDelay * 2f);

                grid = Activator.CreateInstance(GridType, columns * subdivisions, rows * subdivisions);

                GameObject camGo = Track(new GameObject("IdleHintTestCamera"));
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.transform.position = new Vector3(0f, 0f, -10f);
                BootstrapType.GetMethod("ConfigureSceneCamera", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                    ?.Invoke(null, new object[] { cam });

                GameObject boardGo = Track(new GameObject("IdleHintPlayModeBoard"));
                board = boardGo.AddComponent(BoardType);
                controller = boardGo.AddComponent(DragControllerType);
            }

            public void SetBlockedCell(int x, int y)
            {
                GridType.GetMethod("SetBlocked").Invoke(grid, new[] { Coord(x, y) });
            }

            public void SetPieceFrozen(Component piece, bool frozen)
            {
                PieceType.GetField("<IsFrozen>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.SetValue(piece, frozen);
            }

            public (object model, Component piece) AddBlock(int id, int anchorX, int anchorY, int widthCells, int heightCells)
            {
                IList cells = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(CoordinateType));
                for (int y = 0; y < heightCells; y++)
                for (int x = 0; x < widthCells; x++)
                    cells.Add(Coord(x, y));

                object model = Activator.CreateInstance(PieceModelType, id, Coord(anchorX, anchorY), Coord(0, 0), cells);
                Assert.That((bool)GridType.GetMethod("TryPlace", new[] { PieceModelType }).Invoke(grid, new[] { model }), Is.True);
                models.Add(model);

                GameObject go = Track(new GameObject($"IdleHintBlock_{id}"));
                go.SetActive(false);
                float fineSize = 1f / subdivisions;
                List<BoxCollider2D> colliders = new List<BoxCollider2D>();
                List<SpriteRenderer> visuals = new List<SpriteRenderer>();
                GameObject cGo = Track(new GameObject("Cell"));
                cGo.transform.SetParent(go.transform, false);
                cGo.transform.localPosition = new Vector3(
                    (widthCells * 0.5f - 0.5f) * fineSize,
                    (heightCells * 0.5f - 0.5f) * fineSize,
                    0f);
                BoxCollider2D col = cGo.AddComponent<BoxCollider2D>();
                col.size = new Vector2(widthCells * fineSize, heightCells * fineSize);
                colliders.Add(col);

                object fallView = go.AddComponent(FallViewType);
                FallViewType.GetField("tweenConfig", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(fallView, tweenConfig);

                Component piece = go.AddComponent(PieceType);
                PieceType.GetMethod("ConfigureSourcePieceId").Invoke(piece, new object[] { id });
                PieceType.GetMethod(
                    "ConfigureCollisionGeometry",
                    new[] { typeof(CompositeCollider2D), typeof(List<BoxCollider2D>), typeof(List<SpriteRenderer>) })
                    .Invoke(piece, new object[] { null, colliders, visuals });

                Vector2 originWorld = FineCellToWorld(anchorX, anchorY);
                go.transform.position = originWorld;
                go.GetComponent<Rigidbody2D>().position = originWorld;
                go.SetActive(true);

                return (model, piece);
            }

            public void InitializeBoard()
            {
                IList modelList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(PieceModelType));
                for (int i = 0; i < models.Count; i++)
                    modelList.Add(models[i]);
                IList issuesList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(SnapshotIssueType));

                object snapshot = Activator.CreateInstance(SnapshotType, grid, modelList, issuesList);
                BoardType.GetMethod("SetTimeLimit").Invoke(board, new object[] { 60f });
                BoardType.GetMethod("InitializeBoardSnapshot").Invoke(board, new[] { snapshot });
                BoardType.GetField("cachedEntranceTweenConfig", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.SetValue(board, tweenConfig);
            }

            public void TapWorldCell(int fineX, int fineY)
            {
                Vector2 worldPos = FineCellToWorld(fineX, fineY);
                DragControllerType.GetMethod("TrySelectPiece", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.Invoke(controller, new object[] { worldPos });
            }

            public void ReleaseDrag()
            {
                DragControllerType.GetMethod("ReleasePiece", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.Invoke(controller, null);
            }

            private object Coord(int x, int y)
            {
                return Activator.CreateInstance(CoordinateType, x, y);
            }

            private Vector2 FineCellToWorld(int x, int y)
            {
                return (Vector2)CoordsType.GetMethod("FineCellToWorld", BindingFlags.Static | BindingFlags.Public)
                    .Invoke(null, new object[] { level, Coord(x, y) });
            }

            private T Track<T>(T obj) where T : UnityEngine.Object
            {
                if (obj != null)
                    cleanupObjects.Add(obj);
                return obj;
            }

            public void Dispose()
            {
                for (int i = cleanupObjects.Count - 1; i >= 0; i--)
                {
                    if (cleanupObjects[i] != null)
                        UnityEngine.Object.DestroyImmediate(cleanupObjects[i]);
                }
                cleanupObjects.Clear();
            }
        }
    }
}
