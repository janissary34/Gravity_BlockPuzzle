using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>
    /// Frozen shredder gate on the real catch-zone / drag-controller capture
    /// path, wheel freezing, and overlay pool reset. Uses the same minimal
    /// reflection simulation as StackedAndCombinedShredderPlayModeTests.
    /// </summary>
    public sealed class FrozenShredderPlayModeTests
    {
        private static readonly Type BootstrapType = Type.GetType("GravityPuzzle.PrototypeBootstrap, Assembly-CSharp");
        private static readonly Type LevelType = Type.GetType("GravityPuzzle.GravityLevelDefinition, Assembly-CSharp");
        private static readonly Type FrozenSectionType = Type.GetType("GravityPuzzle.FrozenShredderSectionDefinition, Assembly-CSharp");
        private static readonly Type RuntimeType = Type.GetType("GravityPuzzle.GravityLevelRuntime, Assembly-CSharp");
        private static readonly Type BoardType = Type.GetType("GravityPuzzle.PrototypeBoard, Assembly-CSharp");
        private static readonly Type DragControllerType = Type.GetType("GravityPuzzle.PuzzleDragController, Assembly-CSharp");
        private static readonly Type BlockShredderType = Type.GetType("GravityPuzzle.BlockShredder, Assembly-CSharp");
        private static readonly Type CatchZoneType = Type.GetType("GravityPuzzle.ShredderCatchZone, Assembly-CSharp");
        private static readonly Type WheelType = Type.GetType("GravityPuzzle.ShredderWheel, Assembly-CSharp");
        private static readonly Type PuzzlePieceType = Type.GetType("GravityPuzzle.PuzzlePiece, Assembly-CSharp");
        private static readonly Type PieceModelType = Type.GetType("GravityPuzzle.Gameplay.Pieces.PieceModel, Assembly-CSharp");
        private static readonly Type PieceStateType = Type.GetType("GravityPuzzle.Gameplay.Pieces.PieceState, Assembly-CSharp");
        private static readonly Type GridType = Type.GetType("GravityPuzzle.Core.Grid.GravityBoardGrid, Assembly-CSharp");
        private static readonly Type SnapshotType = Type.GetType("GravityPuzzle.Core.Grid.LevelBoardSnapshot, Assembly-CSharp");
        private static readonly Type SnapshotIssueType = Type.GetType("GravityPuzzle.Core.Grid.LevelBoardSnapshotIssue, Assembly-CSharp");
        private static readonly Type CoordinateType = Type.GetType("GravityPuzzle.Core.Grid.GridCoordinate, Assembly-CSharp");
        private static readonly Type CoordsType = Type.GetType("GravityPuzzle.Core.Grid.GravityLevelGridCoordinates, Assembly-CSharp");
        private static readonly Type FallViewType = Type.GetType("GravityPuzzle.Presentation.Views.PieceGridFallView, Assembly-CSharp");
        private static readonly Type ShredderConfigType = Type.GetType("GravityPuzzle.Config.ShredderConfig, Assembly-CSharp");
        private static readonly Type OverlayViewType = Type.GetType("GravityPuzzle.Presentation.Views.FrozenShredderOverlayView, Assembly-CSharp");
        private static readonly Type OverlayPoolType = Type.GetType("GravityPuzzle.Gameplay.Shredder.FrozenShredderOverlayPool, Assembly-CSharp");
        // The test assembly does not reference Unity.TextMeshPro directly.
        private static readonly Type TextMeshProType = Type.GetType("TMPro.TextMeshPro, Unity.TextMeshPro");

        [TearDown]
        public void TearDown()
        {
            if (BootstrapType != null)
            {
                BootstrapType.GetMethod("ConfigureSceneCamera", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                    ?.Invoke(null, new object[] { null });
            }

            if (DragControllerType != null)
            {
                object controller = DragControllerType.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
                if (controller is Component c && c != null)
                    UnityEngine.Object.DestroyImmediate(c.gameObject);
            }

            if (BlockShredderType != null)
            {
                object shredder = BlockShredderType.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
                if (shredder is Component c && c != null)
                    UnityEngine.Object.DestroyImmediate(c.gameObject);
            }

            for (int index = cleanupObjects.Count - 1; index >= 0; index--)
            {
                UnityEngine.Object obj = cleanupObjects[index];
                if (obj != null)
                    UnityEngine.Object.DestroyImmediate(obj);
            }

            cleanupObjects.Clear();
            OverlayPoolType?.GetMethod("Configure", BindingFlags.Static | BindingFlags.Public)
                ?.Invoke(null, new object[] { null, null, 0 });
            RuntimeType?.GetMethod("ResetLevelSequence", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null);
        }

        private readonly List<UnityEngine.Object> cleanupObjects = new List<UnityEngine.Object>();
        private Sprite cachedUnitSprite;

        [TearDown]
        public void TearDown()
        {
            if (BootstrapType != null)
            {
                BootstrapType.GetMethod("ConfigureSceneCamera", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                    ?.Invoke(null, new object[] { null });
            }

            if (DragControllerType != null)
            {
                object controller = DragControllerType.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
                if (controller is Component c && c != null)
                    UnityEngine.Object.DestroyImmediate(c.gameObject);
            }

            if (BlockShredderType != null)
            {
                object shredder = BlockShredderType.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
                if (shredder is Component c && c != null)
                    UnityEngine.Object.DestroyImmediate(c.gameObject);
            }

            for (int index = cleanupObjects.Count - 1; index >= 0; index--)
            {
                UnityEngine.Object obj = cleanupObjects[index];
                if (obj != null)
                    UnityEngine.Object.DestroyImmediate(obj);
            }

            cleanupObjects.Clear();
            RuntimeType?.GetMethod("ResetLevelSequence", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null);
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null)
                cleanupObjects.Add(obj);
            return obj;
        }

        private static object Coord(int x, int y) => Activator.CreateInstance(CoordinateType, x, y);

        private static void SetField(object target, string fieldName, object value)
        {
            FieldInfo f = target.GetType().GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.That(f, Is.Not.Null, $"Missing field '{fieldName}' on {target.GetType().Name}.");
            f.SetValue(target, value);
        }

        private static object GetProp(object target, string propName)
        {
            PropertyInfo p = target.GetType().GetProperty(propName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(p, Is.Not.Null, $"Missing property '{propName}' on {target.GetType().Name}.");
            return p.GetValue(target);
        }

        private (object board, object shredder, object zone, object level, ScriptableObject shredderConfig, ScriptableObject tweenConfig)
            CreateMinimalSimulation(int cols, int rows, int subdivisions)
        {
            ScriptableObject level = Track(ScriptableObject.CreateInstance(LevelType));
            LevelType.GetField("boardColumns").SetValue(level, cols);
            LevelType.GetField("boardRows").SetValue(level, rows);
            LevelType.GetField("subdivisions").SetValue(level, subdivisions);

            RuntimeType.GetMethod("ResetLevelSequence", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Array levels = Array.CreateInstance(LevelType, 1);
            levels.SetValue(level, 0);
            RuntimeType.GetField("levels", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, levels);
            RuntimeType.GetField("currentLevelIndex", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0);
            RuntimeType.GetField("levelSequenceInitialized", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true);

            ScriptableObject shredderConfig = Track(ScriptableObject.CreateInstance(ShredderConfigType));
            SetField(shredderConfig, "physicsHandoffDistanceBelowMap", 1f);
            SetField(shredderConfig, "physicsFreefallDistanceBelowHandoff", 0.5f);
            SetField(shredderConfig, "physicsFreefallGravityScale", 0f);
            SetField(shredderConfig, "physicsFreefallEntrySpeed", 12.5f);
            SetField(shredderConfig, "physicsFreefallAcceleration", 60f);
            SetField(shredderConfig, "physicsFreefallMaxSpeed", 25f);
            SetField(shredderConfig, "gearClippingRatio", 0.45f);
            SetField(shredderConfig, "captureApproachDistance", 0.04f);
            SetField(shredderConfig, "feedSpeed", 2f);
            SetField(shredderConfig, "enablePhysicsIsland", false);
            SetField(shredderConfig, "enableContactDebrisPresentation", false);

            ScriptableObject tweenConfig = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/TweenConfig.asset");
            Assert.That(tweenConfig, Is.Not.Null, "Expected Assets/TweenConfig.asset to exist.");

            cachedUnitSprite = Track(Sprite.Create(
                Texture2D.whiteTexture,
                new Rect(0f, 0f, 4f, 4f),
                new Vector2(0.5f, 0.5f),
                4f));

            GameObject camGo = Track(new GameObject("TestCamera"));
            Camera testCam = camGo.AddComponent<Camera>();
            BootstrapType.GetMethod("ConfigureSceneCamera", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                ?.Invoke(null, new object[] { testCam });

            GameObject boardGo = Track(new GameObject("TestBoard"));
            object board = boardGo.AddComponent(BoardType);
            boardGo.AddComponent(DragControllerType);

            GameObject shredderGo = Track(new GameObject("TestShredder"));
            shredderGo.SetActive(false);
            object shredder = shredderGo.AddComponent(BlockShredderType);
            SetField(shredder, "shredderConfig", shredderConfig);
            shredderGo.SetActive(true);

            GameObject zoneGo = Track(new GameObject("TestCatchZone"));
            zoneGo.AddComponent<BoxCollider2D>();
            object zone = zoneGo.AddComponent(CatchZoneType);
            float boardBottomY = -rows * 0.5f;
            float handoffBelow = (float)ShredderConfigType.GetProperty("PhysicsHandoffDistanceBelowMap").GetValue(shredderConfig);
            float shredY = boardBottomY - handoffBelow;
            float approach = (float)ShredderConfigType.GetProperty("CaptureApproachDistance").GetValue(shredderConfig);
            CatchZoneType.GetMethod("Configure").Invoke(zone, new object[]
            {
                new Vector2(0f, shredY - 5f),
                new Vector2(cols, 10f),
                shredY,
                approach,
                0.5f
            });

            return (board, shredder, zone, level, shredderConfig, tweenConfig);
        }

        private (object model, object piece) CreateSimulatedBlock(
            int id,
            int anchorX,
            int anchorY,
            int widthCells,
            int heightCells,
            object level,
            ScriptableObject tweenConfig)
        {
            IList cells = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(CoordinateType));
            for (int y = 0; y < heightCells; y++)
            for (int x = 0; x < widthCells; x++)
                cells.Add(Coord(x, y));

            object model = Activator.CreateInstance(PieceModelType, id, Coord(anchorX, anchorY), Coord(0, 0), cells);

            GameObject go = Track(new GameObject($"Block_{id}"));
            go.SetActive(false);
            int subdivisions = (int)LevelType.GetField("subdivisions").GetValue(level);
            float fineSize = 1f / subdivisions;

            List<BoxCollider2D> colliders = new List<BoxCollider2D>();
            List<SpriteRenderer> visuals = new List<SpriteRenderer>();
            for (int y = 0; y < heightCells; y += subdivisions)
            for (int x = 0; x < widthCells; x += subdivisions)
            {
                GameObject cGo = Track(new GameObject($"Cell_{x}_{y}"));
                cGo.transform.SetParent(go.transform, false);
                cGo.transform.localPosition = new Vector3(
                    (x + subdivisions * 0.5f - 0.5f) * fineSize,
                    (y + subdivisions * 0.5f - 0.5f) * fineSize,
                    0f);
                BoxCollider2D col = cGo.AddComponent<BoxCollider2D>();
                col.size = new Vector2(subdivisions * fineSize, subdivisions * fineSize);
                colliders.Add(col);

                GameObject visGo = Track(new GameObject($"Visual_{x}_{y}"));
                visGo.transform.SetParent(cGo.transform, false);
                SpriteRenderer sr = visGo.AddComponent<SpriteRenderer>();
                sr.sprite = cachedUnitSprite;
                visuals.Add(sr);
            }

            object fallView = go.AddComponent(FallViewType);
            SetField(fallView, "tweenConfig", tweenConfig);
            object piece = go.AddComponent(PuzzlePieceType);
            PuzzlePieceType.GetMethod("ConfigureSourcePieceId").Invoke(piece, new object[] { id });
            PuzzlePieceType.GetMethod("ConfigureProgressUnits").Invoke(piece, new object[] { Mathf.Max(1, visuals.Count) });
            PuzzlePieceType.GetMethod(
                "ConfigureCollisionGeometry",
                new[] { typeof(CompositeCollider2D), typeof(List<BoxCollider2D>), typeof(List<SpriteRenderer>) })
                .Invoke(piece, new object[] { null, colliders, visuals });

            ParameterExpression param = Expression.Parameter(PuzzlePieceType, "p");
            Delegate poolHandler = Expression.Lambda(
                typeof(Action<>).MakeGenericType(PuzzlePieceType),
                Expression.Call(
                    Expression.Property(param, "gameObject"),
                    typeof(GameObject).GetMethod("SetActive"),
                    Expression.Constant(false)),
                param).Compile();
            PuzzlePieceType.GetMethod("SetPoolReturnHandler").Invoke(piece, new object[] { poolHandler });

            Vector2 startPos = (Vector2)CoordsType.GetMethod("FineCellToWorld").Invoke(null, new[] { level, Coord(anchorX, anchorY) });
            go.transform.position = startPos;
            go.SetActive(true);
            PuzzlePieceType.GetMethod("ApplyLifecyclePhysicsProfile").Invoke(
                piece,
                new object[] { Enum.Parse(PieceStateType, "Placed"), null, 0f });
            PuzzlePieceType.GetMethod("SetGridPresentationPosition").Invoke(
                piece,
                new object[] { startPos, true });
            return (model, piece);
        }

        private void AddFrozenSection(object level, int startColumn, int columnCount, int required)
        {
            object section = Activator.CreateInstance(FrozenSectionType);
            FrozenSectionType.GetField("startColumn").SetValue(section, startColumn);
            FrozenSectionType.GetField("columnCount").SetValue(section, columnCount);
            FrozenSectionType.GetField("requiredPieceCount").SetValue(section, required);
            IList sections = (IList)LevelType.GetField("frozenShredderSections").GetValue(level);
            sections.Add(section);
        }

        private static void InitializeSnapshot(object board, object grid, params object[] models)
        {
            MethodInfo tryPlace = GridType.GetMethod("TryPlace", new[] { PieceModelType });
            IList modelList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(PieceModelType));
            foreach (object model in models)
            {
                Assert.That((bool)tryPlace.Invoke(grid, new[] { model }), Is.True);
                modelList.Add(model);
            }

            IList issueList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(SnapshotIssueType));
            object snapshot = Activator.CreateInstance(SnapshotType, grid, modelList, issueList);
            BoardType.GetMethod("InitializeBoardSnapshot").Invoke(board, new[] { snapshot });
        }

        private static void ConfigureFrozenShredders(object board, object level)
        {
            BoardType.GetMethod("ConfigureFrozenShredders").Invoke(board, new object[] { level, -6f, -5f });
        }

        private static string GetText(Component text)
        {
            return (string)TextMeshProType.GetProperty("text").GetValue(text);
        }

        private static bool HasLeftBoard(object model, object piece)
        {
            if (piece == null || !((Component)piece).gameObject.activeInHierarchy)
                return true;

            string state = GetProp(model, "State").ToString();
            return state != "Placed" && state != "Falling" && state != "Dragging";
        }

        private static IEnumerator WaitFixed(float seconds)
        {
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;
            }
        }

        [UnityTest]
        public IEnumerator PieceOnFrozenColumn_StaysOnBottomRow_UntilHammerThaws()
        {
            var sim = CreateMinimalSimulation(4, 6, 4);
            AddFrozenSection(sim.level, 0, 1, 2);
            ConfigureFrozenShredders(sim.board, sim.level);

            object grid = Activator.CreateInstance(GridType, 16, 24);
            var frozen = CreateSimulatedBlock(1, 0, 0, 4, 4, sim.level, sim.tweenConfig);
            var open = CreateSimulatedBlock(2, 8, 0, 4, 4, sim.level, sim.tweenConfig);
            InitializeSnapshot(sim.board, grid, frozen.model, open.model);
            BoardType.GetMethod("WakeUpGravity").Invoke(sim.board, null);

            yield return WaitFixed(.4f);
            Assert.That(HasLeftBoard(open.model, open.piece), Is.True, "A piece over an open column must enter the shredder.");
            Assert.That(GetProp(frozen.model, "State").ToString(), Is.EqualTo("Placed"),
                "A piece over a frozen column must stay Placed on the bottom row.");

            MethodInfo hammerHit = BoardType.GetMethod("TryApplyHammerHitToFrozenShredder");
            Assert.That((bool)hammerHit.Invoke(sim.board, new object[] { 0 }), Is.True);
            yield return WaitFixed(.2f);
            Assert.That(GetProp(frozen.model, "State").ToString(), Is.EqualTo("Placed"), "Counter 2 -> 1 keeps the ice.");

            Assert.That((bool)hammerHit.Invoke(sim.board, new object[] { 0 }), Is.True);
            Assert.That((bool)BoardType.GetMethod("IsShredderFineColumnFrozen").Invoke(sim.board, new object[] { 0 }), Is.False);
            yield return WaitFixed(.4f);
            Assert.That(HasLeftBoard(frozen.model, frozen.piece), Is.True, "Thawing must release the waiting piece into the shredder.");
            Assert.That((bool)hammerHit.Invoke(sim.board, new object[] { 0 }), Is.False, "A thawed section is no longer a Hammer target.");
        }

        [UnityTest]
        public IEnumerator WidePieceTouchingFrozenColumn_IsBlocked_UntilThaw()
        {
            var sim = CreateMinimalSimulation(4, 6, 4);
            AddFrozenSection(sim.level, 0, 1, 1);
            ConfigureFrozenShredders(sim.board, sim.level);

            object grid = Activator.CreateInstance(GridType, 16, 24);
            // 2x1 piece over column 0 (frozen) and column 1 (open).
            var wide = CreateSimulatedBlock(3, 0, 0, 8, 4, sim.level, sim.tweenConfig);
            InitializeSnapshot(sim.board, grid, wide.model);
            BoardType.GetMethod("WakeUpGravity").Invoke(sim.board, null);

            yield return WaitFixed(.4f);
            Assert.That(GetProp(wide.model, "State").ToString(), Is.EqualTo("Placed"),
                "Any branch on a frozen column blocks the whole piece.");

            Assert.That((bool)BoardType.GetMethod("TryApplyHammerHitToFrozenShredder").Invoke(sim.board, new object[] { 0 }), Is.True);
            yield return WaitFixed(.4f);
            Assert.That(HasLeftBoard(wide.model, wide.piece), Is.True);
        }

        [UnityTest]
        public IEnumerator FrozenWheel_DoesNotRotate_AndPoolReturnClearsFrozenState()
        {
            GameObject wheelGo = Track(new GameObject("TestWheel"));
            wheelGo.AddComponent<CircleCollider2D>();
            GameObject disc = Track(new GameObject("Disc"));
            disc.transform.SetParent(wheelGo.transform, false);
            SpriteRenderer discRenderer = disc.AddComponent<SpriteRenderer>();
            discRenderer.color = Color.white;
            Component wheel = wheelGo.AddComponent(WheelType);
            WheelType.GetMethod("Configure").Invoke(wheel, new object[] { .5f, 300f });

            WheelType.GetMethod("SetFrozen", new[] { typeof(bool), typeof(Color) })
                .Invoke(wheel, new object[] { true, new Color(.5f, .5f, 1f, 1f) });
            Quaternion frozenRotation = wheelGo.transform.rotation;
            Assert.That(discRenderer.color, Is.Not.EqualTo(Color.white), "Frozen tint is applied.");
            for (int frame = 0; frame < 10; frame++)
                yield return null;
            Assert.That(Quaternion.Angle(frozenRotation, wheelGo.transform.rotation), Is.LessThan(.01f));

            WheelType.GetMethod("SetFrozen", new[] { typeof(bool) }).Invoke(wheel, new object[] { false });
            Assert.That(discRenderer.color, Is.EqualTo(Color.white), "Thaw restores the authored colours.");
            for (int frame = 0; frame < 10; frame++)
                yield return null;
            Assert.That(Quaternion.Angle(frozenRotation, wheelGo.transform.rotation), Is.GreaterThan(.5f));

            WheelType.GetMethod("SetFrozen", new[] { typeof(bool) }).Invoke(wheel, new object[] { true });
            WheelType.GetMethod("OnDespawn").Invoke(wheel, null);
            Assert.That((bool)WheelType.GetProperty("IsFrozen").GetValue(wheel), Is.False,
                "A pooled wheel must not carry frozen state into the next level.");
            Assert.That(discRenderer.color, Is.EqualTo(Color.white));
        }

        [UnityTest]
        public IEnumerator OverlayPool_ThawReturnsView_AndNextRentIsReset()
        {
            ScriptableObject shredderConfig = Track(ScriptableObject.CreateInstance(ShredderConfigType));
            SetField(shredderConfig, "frozenShredderThawDuration", .05f);

            GameObject prefabGo = Track(new GameObject("OverlayPrefab"));
            prefabGo.SetActive(false);
            GameObject ice = Track(new GameObject("Ice"));
            ice.transform.SetParent(prefabGo.transform, false);
            SpriteRenderer iceRenderer = ice.AddComponent<SpriteRenderer>();
            iceRenderer.sprite = Track(Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(.5f, .5f), 4f));
            GameObject counter = Track(new GameObject("Counter"));
            counter.transform.SetParent(prefabGo.transform, false);
            Assert.That(TextMeshProType, Is.Not.Null, "TextMeshPro must be installed.");
            Component counterText = counter.AddComponent(TextMeshProType);
            Component prefabView = prefabGo.AddComponent(OverlayViewType);
            SetField(prefabView, "iceRenderer", iceRenderer);
            SetField(prefabView, "counterText", counterText);

            GameObject parent = Track(new GameObject("OverlayPoolParent"));
            OverlayPoolType.GetMethod("Configure").Invoke(null, new object[] { prefabView, parent.transform, 1 });

            object[] rentArgs = { null };
            Assert.That((bool)OverlayPoolType.GetMethod("TryRent").Invoke(null, rentArgs), Is.True);
            Component view = (Component)rentArgs[0];
            OverlayViewType.GetMethod("Configure").Invoke(view, new object[] { new Bounds(Vector3.zero, new Vector3(2f, 1f, 0f)), 3, shredderConfig });
            Component rentedText = view.GetComponentInChildren(TextMeshProType, true);
            Assert.That(GetText(rentedText), Is.EqualTo("3"));

            object[] secondRent = { null };
            Assert.That((bool)OverlayPoolType.GetMethod("TryRent").Invoke(null, secondRent), Is.False, "Capacity 1 is exhausted while rented.");

            OverlayViewType.GetMethod("PlayThaw").Invoke(view, null);
            yield return new WaitForSeconds(.3f);
            Assert.That(view.gameObject.activeSelf, Is.False, "The thaw fade returns the view to its pool.");

            Assert.That((bool)OverlayPoolType.GetMethod("TryRent").Invoke(null, secondRent), Is.True);
            Component reused = (Component)secondRent[0];
            Assert.That(reused, Is.SameAs(view));
            Component reusedText = reused.GetComponentInChildren(TextMeshProType, true);
            Assert.That(GetText(reusedText), Is.Empty, "Despawn clears the previous counter.");
            OverlayViewType.GetMethod("Configure").Invoke(reused, new object[] { new Bounds(Vector3.zero, Vector3.one), 5, shredderConfig });
            Assert.That(GetText(reusedText), Is.EqualTo("5"));
            Color reusedColor = (Color)TextMeshProType.GetProperty("color").GetValue(reusedText);
            Assert.That(reusedColor.a, Is.GreaterThan(.99f), "Fade from the previous thaw must not leak.");
        }
    }
}
