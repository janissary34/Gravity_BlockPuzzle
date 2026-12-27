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
    public sealed class StackedAndCombinedShredderPlayModeTests
    {
        private static readonly Type BootstrapType = Type.GetType("GravityPuzzle.PrototypeBootstrap, Assembly-CSharp");
        private static readonly Type LevelType = Type.GetType("GravityPuzzle.GravityLevelDefinition, Assembly-CSharp");
        private static readonly Type PieceDefinitionType = Type.GetType("GravityPuzzle.PieceDefinition, Assembly-CSharp");
        private static readonly Type PieceCellDefinitionType = Type.GetType("GravityPuzzle.PieceCellDefinition, Assembly-CSharp");
        private static readonly Type PieceCellType = Type.GetType("GravityPuzzle.PieceCellType, Assembly-CSharp");
        private static readonly Type JointDefinitionType = Type.GetType("GravityPuzzle.JointDefinition, Assembly-CSharp");
        private static readonly Type ShredderDefinitionType = Type.GetType("GravityPuzzle.ShredderDefinition, Assembly-CSharp");
        private static readonly Type RuntimeType = Type.GetType("GravityPuzzle.GravityLevelRuntime, Assembly-CSharp");
        private static readonly Type BoardType = Type.GetType("GravityPuzzle.PrototypeBoard, Assembly-CSharp");
        private static readonly Type DragControllerType = Type.GetType("GravityPuzzle.PuzzleDragController, Assembly-CSharp");
        private static readonly Type BlockShredderType = Type.GetType("GravityPuzzle.BlockShredder, Assembly-CSharp");
        private static readonly Type CatchZoneType = Type.GetType("GravityPuzzle.ShredderCatchZone, Assembly-CSharp");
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
        private static readonly Type TweenConfigType = Type.GetType("GravityPuzzle.Config.TweenConfig, Assembly-CSharp");
        private static readonly Type JointGraphType = Type.GetType("GravityPuzzle.Core.Grid.PieceJointGraph, Assembly-CSharp");
        private static readonly Type JointStructType = Type.GetType("GravityPuzzle.Core.Grid.PieceJointGraph+Joint, Assembly-CSharp");

        private readonly List<UnityEngine.Object> cleanupObjects = new List<UnityEngine.Object>();
        private Sprite cachedUnitSprite;
        private int savedTargetFrameRate;

        // The game runs at 60 FPS; an uncapped test run hides what one frame of lag looks like.
        [SetUp]
        public void SetUp()
        {
            savedTargetFrameRate = Application.targetFrameRate;
            Application.targetFrameRate = 60;
        }

        [TearDown]
        public void TearDown()
        {
            Application.targetFrameRate = savedTargetFrameRate;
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

        private static bool TryGetCellExtents(object piece, out float minY, out float maxY)
        {
            object[] args = { 0f, 0f };
            bool ok = (bool)PuzzlePieceType.GetMethod("TryGetActiveCellVerticalExtents").Invoke(piece, args);
            minY = (float)args[0];
            maxY = (float)args[1];
            return ok;
        }

        private static string FormatStepSnapshot(
            float t,
            float lowerMaxY,
            float upperMinY,
            object lowerModel,
            object lowerPiece,
            object upperModel,
            object upperPiece,
            object shredder)
        {
            object lowerAnchor = GetProp(lowerModel, "Anchor");
            int lowerAnchorY = (int)CoordinateType.GetField("Y").GetValue(lowerAnchor);
            object lowerState = GetProp(lowerModel, "State");
            object lowerProfile = GetProp(lowerPiece, "PhysicsProfile");
            float lowerTfY = ((Component)lowerPiece).transform.position.y;
            object upperAnchor = GetProp(upperModel, "Anchor");
            int upperAnchorY = (int)CoordinateType.GetField("Y").GetValue(upperAnchor);
            object upperState = GetProp(upperModel, "State");
            object upperProfile = GetProp(upperPiece, "PhysicsProfile");
            float upperTfY = ((Component)upperPiece).transform.position.y;
            bool upperAnim = (bool)FallViewType.GetProperty("IsAnimating").GetValue(GetProp(upperPiece, "GridFallView"));
            IList feedList = (IList)BlockShredderType.GetField("activeFeedPieces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(shredder);
            IList freeList = (IList)BlockShredderType.GetField("activeFreefallPieces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(shredder);
            float maxTopY = (float)BlockShredderType.GetField("maxActiveOffBoardTopY", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(shredder);
            return $"t={t:F2} lo[max={lowerMaxY:F3},ay={lowerAnchorY},{lowerState},{lowerProfile},y={lowerTfY:F3}] up[min={upperMinY:F3},ay={upperAnchorY},{upperState},{upperProfile},y={upperTfY:F3},anim={upperAnim}] feed={feedList.Count} free={freeList.Count} maxTop={maxTopY:F3}";
        }

        private static void RecordTrace(Queue<string> history, string entry)
        {
            if (history.Count >= 12)
                history.Dequeue();
            history.Enqueue(entry);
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

        [UnityTest]
        public IEnumerator FallHeldByAnotherBoardVisual_ContinuesFromThere_InsteadOfDroppingToItsHiddenProgress()
        {
            ScriptableObject tweenConfig = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/TweenConfig.asset");
            float maxSpeed = (float)TweenConfigType.GetField("gridFallMaxUnitsPerSecond", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(tweenConfig);
            GameObject go = Track(new GameObject("HeldFall"));
            go.SetActive(false);
            object view = go.AddComponent(FallViewType);
            SetField(view, "tweenConfig", tweenConfig);
            go.SetActive(true);
            go.transform.position = new Vector3(0f, 6f, 0f);

            bool completed = false;
            Action onComplete = () => completed = true;
            FallViewType.GetMethod("PlayFallTo").Invoke(
                view, new object[] { Vector2.zero, onComplete, float.PositiveInfinity, 0f });

            // Far longer than the whole unhindered fall takes.
            const float floorY = 2f;
            float heldUntil = Time.time + 1.5f;
            while (Time.time < heldUntil)
            {
                FallViewType.GetMethod("SetVisualFloorCenterY").Invoke(view, new object[] { floorY, false });
                yield return new WaitForFixedUpdate();
                Assert.That(completed, Is.False, "A fall held by another board visual must not land.");
                Assert.That(go.transform.position.y, Is.GreaterThanOrEqualTo(floorY - .001f));
            }

            // The loop ends before this frame's tween update; measure whole frames from here.
            yield return null;
            FallViewType.GetMethod("ClearVisualFloor").Invoke(view, null);
            float previousY = go.transform.position.y;
            float deadline = Time.time + 2f;
            while (!completed && Time.time < deadline)
            {
                yield return null;
                float y = go.transform.position.y;
                Assert.That(previousY - y, Is.LessThanOrEqualTo(maxSpeed * Time.deltaTime + .01f), "The piece must not jump down.");
                previousY = y;
            }

            Assert.That(completed, Is.True);
            Assert.That(go.transform.position.y, Is.EqualTo(0f).Within(.001f));
        }

        [UnityTest]
        public IEnumerator StackedVerticalPieces_IntoSlowShredder_NeverInterpenetrateOrInvert()
        {
            var sim = CreateMinimalSimulation(4, 6, 4);
            object grid = Activator.CreateInstance(GridType, 16, 24);

            // Bottom piece is 2 modules (8 fine cells = 2.0u) tall at Y=0..7 -> slower to clear board bottom!
            // Middle piece at Y=8..11, Top piece at Y=12..15.
            var bottom = CreateSimulatedBlock(1, 4, 0, 4, 8, sim.level, sim.tweenConfig);
            var middle = CreateSimulatedBlock(2, 4, 8, 4, 4, sim.level, sim.tweenConfig);
            var top = CreateSimulatedBlock(3, 4, 12, 4, 4, sim.level, sim.tweenConfig);

            MethodInfo tryPlace = GridType.GetMethod("TryPlace", new[] { PieceModelType });
            Assert.That((bool)tryPlace.Invoke(grid, new[] { bottom.model }), Is.True);
            Assert.That((bool)tryPlace.Invoke(grid, new[] { middle.model }), Is.True);
            Assert.That((bool)tryPlace.Invoke(grid, new[] { top.model }), Is.True);

            IList modelList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(PieceModelType));
            modelList.Add(bottom.model);
            modelList.Add(middle.model);
            modelList.Add(top.model);
            IList issueList = (IList)Activator.CreateInstance(
                typeof(List<>).MakeGenericType(SnapshotIssueType));
            object snapshot = Activator.CreateInstance(SnapshotType, grid, modelList, issueList);
            BoardType.GetMethod("InitializeBoardSnapshot").Invoke(sim.board, new[] { snapshot });
            BoardType.GetMethod("WakeUpGravity").Invoke(sim.board, null);

            float cutterSeamY = (float)CatchZoneType.GetProperty("ShredY").GetValue(sim.zone) -
                                (float)CatchZoneType.GetProperty("WheelRadius").GetValue(sim.zone) *
                                Mathf.Clamp((float)ShredderConfigType.GetProperty("GearClippingRatio").GetValue(sim.shredderConfig), 0.1f, 0.9f);

            float elapsed = 0f;
            Queue<string> trace = new Queue<string>(8);
            while (elapsed < 1.8f)
            {
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;

                float bottomMaxY = 0f;
                float middleMinY = 0f;
                float middleMaxY = 0f;
                float topMinY = 0f;
                bool hasBottom = bottom.piece != null && ((Component)bottom.piece).gameObject.activeInHierarchy &&
                                 TryGetCellExtents(bottom.piece, out _, out bottomMaxY) && bottomMaxY > cutterSeamY + 0.05f;
                bool hasMiddle = middle.piece != null && ((Component)middle.piece).gameObject.activeInHierarchy &&
                                 TryGetCellExtents(middle.piece, out middleMinY, out middleMaxY) && middleMaxY > cutterSeamY + 0.05f;
                bool hasTop = top.piece != null && ((Component)top.piece).gameObject.activeInHierarchy &&
                              TryGetCellExtents(top.piece, out topMinY, out _);

                if (hasBottom && hasMiddle)
                {
                    RecordTrace(trace, FormatStepSnapshot(elapsed, bottomMaxY, middleMinY, bottom.model, bottom.piece, middle.model, middle.piece, sim.shredder));
                    Assert.That(
                        middleMinY,
                        Is.GreaterThanOrEqualTo(bottomMaxY - 0.04f),
                        () => $"Middle block penetrated or swapped below Bottom block at t={elapsed:F2}s (middleMinY={middleMinY:F3}, bottomMaxY={bottomMaxY:F3}). Trace:\n{string.Join("\n", trace)}");
                }

                if (hasMiddle && hasTop)
                {
                    Assert.That(
                        topMinY,
                        Is.GreaterThanOrEqualTo(middleMaxY - 0.04f),
                        $"Top block penetrated or swapped below Middle block at t={elapsed:F2}s (topMinY={topMinY:F3}, middleMaxY={middleMaxY:F3}).");
                }
            }
        }

        [UnityTest]
        public IEnumerator CombinedBlock_VerticalSplitAtShredder_NeverInterpenetratesPartner()
        {
            var sim = CreateMinimalSimulation(4, 6, 4);
            object grid = Activator.CreateInstance(GridType, 16, 24);

            // Combined block: Bottom 2-tall piece at Y=4..11 joined vertically to Top piece at Y=12..15.
            // Starts above shredder (air at Y=0..3), falls together; Bottom enters shredder alone and breaks the joint.
            var lower = CreateSimulatedBlock(10, 4, 4, 4, 8, sim.level, sim.tweenConfig);
            var upper = CreateSimulatedBlock(11, 4, 12, 4, 4, sim.level, sim.tweenConfig);

            MethodInfo tryPlace = GridType.GetMethod("TryPlace", new[] { PieceModelType });
            Assert.That((bool)tryPlace.Invoke(grid, new[] { lower.model }), Is.True);
            Assert.That((bool)tryPlace.Invoke(grid, new[] { upper.model }), Is.True);

            IList modelList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(PieceModelType));
            modelList.Add(lower.model);
            modelList.Add(upper.model);
            IList issueList = (IList)Activator.CreateInstance(
                typeof(List<>).MakeGenericType(SnapshotIssueType));
            object snapshot = Activator.CreateInstance(SnapshotType, grid, modelList, issueList);
            BoardType.GetMethod("InitializeBoardSnapshot").Invoke(sim.board, new[] { snapshot });

            object jointGraph = BoardType.GetField("pieceJointGraph", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sim.board);
            Array joints = Array.CreateInstance(JointStructType, 1);
            joints.SetValue(Activator.CreateInstance(JointStructType, 1, 10, 11, Coord(0, 0), Coord(0, 0)), 0);
            JointGraphType.GetMethod("Configure").Invoke(jointGraph, new object[] { new[] { 10, 11 }, joints });

            BoardType.GetMethod("WakeUpGravity").Invoke(sim.board, null);

            float cutterSeamY = (float)CatchZoneType.GetProperty("ShredY").GetValue(sim.zone) -
                                (float)CatchZoneType.GetProperty("WheelRadius").GetValue(sim.zone) *
                                Mathf.Clamp((float)ShredderConfigType.GetProperty("GearClippingRatio").GetValue(sim.shredderConfig), 0.1f, 0.9f);

            bool upperEnteredFreefall = false;
            float elapsed = 0f;
            Queue<string> trace = new Queue<string>(8);
            while (elapsed < 2.0f)
            {
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;

                if (upper.piece != null && (bool)GetProp(upper.piece, "IsInOpenFreefall"))
                    upperEnteredFreefall = true;

                float lowerMaxY = 0f;
                float upperMinY = 0f;
                bool hasLower = lower.piece != null && ((Component)lower.piece).gameObject.activeInHierarchy &&
                                TryGetCellExtents(lower.piece, out _, out lowerMaxY) && lowerMaxY > cutterSeamY + 0.05f;
                bool hasUpper = upper.piece != null && ((Component)upper.piece).gameObject.activeInHierarchy &&
                                TryGetCellExtents(upper.piece, out upperMinY, out _);

                if (hasLower && hasUpper)
                {
                    RecordTrace(trace, FormatStepSnapshot(elapsed, lowerMaxY, upperMinY, lower.model, lower.piece, upper.model, upper.piece, sim.shredder));
                    Assert.That(
                        upperMinY,
                        Is.GreaterThanOrEqualTo(lowerMaxY - 0.04f),
                        () => $"Combined partner overlapped lower member at t={elapsed:F2}s (upperMinY={upperMinY:F3}, lowerMaxY={lowerMaxY:F3}). Trace:\n{string.Join("\n", trace)}");
                }
            }

            Assert.That(upperEnteredFreefall, Is.True, "Detached upper combined member must also follow smoothly into shredder without stalling mid-air.");
        }

        [UnityTest]
        public IEnumerator CombinedBlock_FallingFromAbove_MembersStayRigidUntilLowerReachesExitRow()
        {
            var sim = CreateMinimalSimulation(4, 6, 4);
            object grid = Activator.CreateInstance(GridType, 16, 24);

            // Level 8 shape: a wide lower member (coarse cols 0..1, row 2) hangs over
            // two empty rows, joined to an upper member offset one column right.
            // The group falls two rows; the lower member then leaves alone at row 0
            // and the upper one keeps falling. ADR-009: the pair must not separate
            // before the lower member reaches the exit row.
            var lowerMember = CreateSimulatedBlock(40, 0, 8, 8, 4, sim.level, sim.tweenConfig);
            var upperMember = CreateSimulatedBlock(41, 4, 12, 4, 4, sim.level, sim.tweenConfig);

            MethodInfo tryPlace = GridType.GetMethod("TryPlace", new[] { PieceModelType });
            Assert.That((bool)tryPlace.Invoke(grid, new[] { lowerMember.model }), Is.True);
            Assert.That((bool)tryPlace.Invoke(grid, new[] { upperMember.model }), Is.True);

            IList modelList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(PieceModelType));
            modelList.Add(lowerMember.model);
            modelList.Add(upperMember.model);
            IList issueList = (IList)Activator.CreateInstance(
                typeof(List<>).MakeGenericType(SnapshotIssueType));
            object snapshot = Activator.CreateInstance(SnapshotType, grid, modelList, issueList);
            BoardType.GetMethod("InitializeBoardSnapshot").Invoke(sim.board, new[] { snapshot });

            object jointGraph = BoardType.GetField("pieceJointGraph", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sim.board);
            Array joints = Array.CreateInstance(JointStructType, 1);
            joints.SetValue(Activator.CreateInstance(JointStructType, 1, 40, 41, Coord(4, 4), Coord(0, 0)), 0);
            JointGraphType.GetMethod("Configure").Invoke(jointGraph, new object[] { new[] { 40, 41 }, joints });

            Component lowerTransform = (Component)lowerMember.piece;
            Component upperTransform = (Component)upperMember.piece;
            float initialOffset = upperTransform.transform.position.y - lowerTransform.transform.position.y;
            float exitPoseY = (float)((Vector2)CoordsType.GetMethod("FineCellToWorld")
                .Invoke(null, new[] { sim.level, Coord(0, 0) })).y;

            BoardType.GetMethod("WakeUpGravity").Invoke(sim.board, null);

            bool lowerReachedExitRow = false;
            float elapsed = 0f;
            Queue<string> trace = new Queue<string>(12);
            while (elapsed < 1.5f && !lowerReachedExitRow)
            {
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;

                float lowerY = lowerTransform.transform.position.y;
                float upperY = upperTransform.transform.position.y;
                lowerReachedExitRow = lowerY <= exitPoseY + 0.01f;
                RecordTrace(trace, $"t={elapsed:F2} lowerY={lowerY:F3} upperY={upperY:F3} offset={upperY - lowerY:F3} " +
                                   $"lower[{GetProp(lowerMember.model, "State")},ay={(int)CoordinateType.GetField("Y").GetValue(GetProp(lowerMember.model, "Anchor"))},anim={(bool)FallViewType.GetProperty("IsAnimating").GetValue(GetProp(lowerMember.piece, "GridFallView"))},free={(bool)GetProp(lowerMember.piece, "IsInOpenFreefall")}] " +
                                   $"upper[{GetProp(upperMember.model, "State")},ay={(int)CoordinateType.GetField("Y").GetValue(GetProp(upperMember.model, "Anchor"))},anim={(bool)FallViewType.GetProperty("IsAnimating").GetValue(GetProp(upperMember.piece, "GridFallView"))},free={(bool)GetProp(upperMember.piece, "IsInOpenFreefall")}]");
                if (lowerReachedExitRow)
                    break;

                Assert.That(
                    upperY - lowerY,
                    Is.EqualTo(initialOffset).Within(0.02f),
                    () => $"Combined members separated mid-air before the lower member reached row 0. Trace:\n{string.Join("\n", trace)}");
            }

            Assert.That(lowerReachedExitRow, Is.True, "The lower member never reached the exit row.");
        }

        [UnityTest]
        public IEnumerator BlockDroppedIntoShredderQueueUnderObstacle_NeverRisesIntoObstacle()
        {
            var sim = CreateMinimalSimulation(4, 6, 4);
            // The footprint reservation (ADR-011) refuses this drop. Switched off, the
            // presentation clamp alone must still keep the queued body out of the bar.
            SetField(sim.shredderConfig, "reserveExitedFootprint", false);
            object grid = Activator.CreateInstance(GridType, 16, 24);

            // Level 25 shape: an obstacle bar at row 3 (fine Y 12..15) roofs a
            // three-row corridor above the exit row. A two-row piece leaves into a
            // slow shredder; while its body is still inside the board, the player
            // drops a three-row piece that fills the corridor into its exit row. That piece
            // must queue behind the body without being pushed up into the bar.
            MethodInfo setBlocked = GridType.GetMethod("SetBlocked", new[] { CoordinateType });
            for (int y = 12; y < 16; y++)
            for (int x = 0; x < 16; x++)
                setBlocked.Invoke(grid, new[] { Coord(x, y) });

            var queued = CreateSimulatedBlock(50, 4, 0, 8, 8, sim.level, sim.tweenConfig);
            var dropped = CreateSimulatedBlock(51, 4, 0, 8, 12, sim.level, sim.tweenConfig);
            ((Component)dropped.piece).transform.position = new Vector3(20f, 20f, 0f);

            MethodInfo tryPlace = GridType.GetMethod("TryPlace", new[] { PieceModelType });
            Assert.That((bool)tryPlace.Invoke(grid, new[] { queued.model }), Is.True);
            PieceModelType.GetMethod("MarkOffBoard").Invoke(dropped.model, null);

            IList modelList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(PieceModelType));
            modelList.Add(queued.model);
            modelList.Add(dropped.model);
            IList issueList = (IList)Activator.CreateInstance(
                typeof(List<>).MakeGenericType(SnapshotIssueType));
            object snapshot = Activator.CreateInstance(SnapshotType, grid, modelList, issueList);
            BoardType.GetMethod("InitializeBoardSnapshot").Invoke(sim.board, new[] { snapshot });

            Vector2 exitPose = (Vector2)CoordsType.GetMethod("FineCellToWorld").Invoke(null, new[] { sim.level, Coord(4, 0) });
            float obstacleBottomY = (float)((Vector2)CoordsType.GetMethod("FineCellToWorld")
                .Invoke(null, new[] { sim.level, Coord(4, 12) })).y - .125f;

            BoardType.GetMethod("WakeUpGravity").Invoke(sim.board, null);
            yield return new WaitForFixedUpdate();
            Assert.That((bool)GetProp(queued.piece, "IsInOpenFreefall"), Is.True);

            // Committed drop at the exit row: the queued body still overlaps it.
            PieceModelType.GetMethod("SetAnchor").Invoke(dropped.model, new[] { Coord(4, 0) });
            Assert.That((bool)tryPlace.Invoke(grid, new[] { dropped.model }), Is.True);
            PuzzlePieceType.GetMethod("SetGridPresentationPosition").Invoke(dropped.piece, new object[] { exitPose, true });
            BoardType.GetMethod("WakeUpGravity").Invoke(sim.board, null);

            float elapsed = 0f;
            Queue<string> trace = new Queue<string>(12);
            while (elapsed < 2.5f)
            {
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;
                if (dropped.piece == null || !((Component)dropped.piece).gameObject.activeInHierarchy)
                    break;

                Physics2D.SyncTransforms();
                if (!TryGetCellExtents(dropped.piece, out float droppedMinY, out float droppedMaxY))
                    continue;

                RecordTrace(trace, $"t={elapsed:F2} dropped[min={droppedMinY:F3},max={droppedMaxY:F3},free={(bool)GetProp(dropped.piece, "IsInOpenFreefall")}]");
                Assert.That(
                    droppedMaxY,
                    Is.LessThanOrEqualTo(obstacleBottomY + .01f),
                    () => $"Dropped block rose into the obstacle above it. Trace:\n{string.Join("\n", trace)}");
            }
        }

        [UnityTest]
        public IEnumerator CombinedBlock_MemberAtExit_StaysJoined_WhilePartnerRestsOnObstacle()
        {
            var sim = CreateMinimalSimulation(4, 6, 4);
            object grid = Activator.CreateInstance(GridType, 16, 24);

            // Obstacle under columns 0..3. The partner rests on it; the exit member
            // stands on the exit row. The held partner keeps it on the board (ADR-012).
            MethodInfo setBlocked = GridType.GetMethod("SetBlocked", new[] { CoordinateType });
            for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++)
                setBlocked.Invoke(grid, new[] { Coord(x, y) });

            var partner = CreateSimulatedBlock(30, 0, 4, 4, 4, sim.level, sim.tweenConfig);
            var exitMember = CreateSimulatedBlock(31, 4, 0, 4, 8, sim.level, sim.tweenConfig);

            MethodInfo tryPlace = GridType.GetMethod("TryPlace", new[] { PieceModelType });
            Assert.That((bool)tryPlace.Invoke(grid, new[] { partner.model }), Is.True);
            Assert.That((bool)tryPlace.Invoke(grid, new[] { exitMember.model }), Is.True);

            IList modelList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(PieceModelType));
            modelList.Add(partner.model);
            modelList.Add(exitMember.model);
            IList issueList = (IList)Activator.CreateInstance(
                typeof(List<>).MakeGenericType(SnapshotIssueType));
            object snapshot = Activator.CreateInstance(SnapshotType, grid, modelList, issueList);
            BoardType.GetMethod("InitializeBoardSnapshot").Invoke(sim.board, new[] { snapshot });

            object jointGraph = BoardType.GetField("pieceJointGraph", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sim.board);
            Array joints = Array.CreateInstance(JointStructType, 1);
            joints.SetValue(Activator.CreateInstance(JointStructType, 1, 30, 31, Coord(0, 0), Coord(0, 4)), 0);
            JointGraphType.GetMethod("Configure").Invoke(jointGraph, new object[] { new[] { 30, 31 }, joints });

            BoardType.GetMethod("WakeUpGravity").Invoke(sim.board, null);

            PropertyInfo jointCount = JointGraphType.GetProperty("JointCount");
            float elapsed = 0f;
            while (elapsed < 1.0f)
            {
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;
                Assert.That((bool)GetProp(exitMember.piece, "IsInOpenFreefall"), Is.False, $"Member left alone (t={elapsed:F2}s).");
                Assert.That((bool)GetProp(partner.piece, "IsInOpenFreefall"), Is.False, $"Partner left (t={elapsed:F2}s).");
            }

            Assert.That((int)jointCount.GetValue(jointGraph), Is.EqualTo(1));
            Assert.That(GetProp(exitMember.model, "State").ToString(), Is.EqualTo("Placed"));
            Assert.That(GetProp(partner.model, "State").ToString(), Is.EqualTo("Placed"));
            object partnerAnchor = GetProp(partner.model, "Anchor");
            Assert.That((int)CoordinateType.GetField("Y").GetValue(partnerAnchor), Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator CombinedBlock_StackedAboveFallingPiece_EntersFallSynchronouslyWithoutOverlap()
        {
            var sim = CreateMinimalSimulation(4, 6, 4);
            object grid = Activator.CreateInstance(GridType, 16, 24);

            // Base piece at Y=4..7 (gap Y=0..3 below), with a horizontal combined block (20 <-> 21) resting on top at Y=8..11.
            var basePiece = CreateSimulatedBlock(19, 4, 4, 4, 4, sim.level, sim.tweenConfig);
            var combinedLeft = CreateSimulatedBlock(20, 4, 8, 4, 4, sim.level, sim.tweenConfig);
            var combinedRight = CreateSimulatedBlock(21, 8, 8, 4, 4, sim.level, sim.tweenConfig);

            MethodInfo tryPlace = GridType.GetMethod("TryPlace", new[] { PieceModelType });
            Assert.That((bool)tryPlace.Invoke(grid, new[] { basePiece.model }), Is.True);
            Assert.That((bool)tryPlace.Invoke(grid, new[] { combinedLeft.model }), Is.True);
            Assert.That((bool)tryPlace.Invoke(grid, new[] { combinedRight.model }), Is.True);

            IList modelList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(PieceModelType));
            modelList.Add(basePiece.model);
            modelList.Add(combinedLeft.model);
            modelList.Add(combinedRight.model);
            IList issueList = (IList)Activator.CreateInstance(
                typeof(List<>).MakeGenericType(SnapshotIssueType));
            object snapshot = Activator.CreateInstance(SnapshotType, grid, modelList, issueList);
            BoardType.GetMethod("InitializeBoardSnapshot").Invoke(sim.board, new[] { snapshot });

            object jointGraph = BoardType.GetField("pieceJointGraph", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sim.board);
            Array joints = Array.CreateInstance(JointStructType, 1);
            joints.SetValue(Activator.CreateInstance(JointStructType, 1, 20, 21, Coord(0, 0), Coord(0, 0)), 0);
            JointGraphType.GetMethod("Configure").Invoke(jointGraph, new object[] { new[] { 20, 21 }, joints });

            BoardType.GetMethod("WakeUpGravity").Invoke(sim.board, null);

            // Combined block stacked above falling base must join the coordinated fall stack immediately.
            object fallViewBase = GetProp(basePiece.piece, "GridFallView");
            object fallViewLeft = GetProp(combinedLeft.piece, "GridFallView");
            object fallViewRight = GetProp(combinedRight.piece, "GridFallView");
            bool anyBaseMoving = (bool)FallViewType.GetProperty("IsAnimating").GetValue(fallViewBase) ||
                                 (bool)GetProp(basePiece.piece, "IsInOpenFreefall");
            Assert.That(anyBaseMoving, Is.True);
            bool bothCombinedMoving = ((bool)FallViewType.GetProperty("IsAnimating").GetValue(fallViewLeft) &&
                                       (bool)FallViewType.GetProperty("IsAnimating").GetValue(fallViewRight)) ||
                                      ((bool)GetProp(combinedLeft.piece, "IsInOpenFreefall") &&
                                       (bool)GetProp(combinedRight.piece, "IsInOpenFreefall"));
            Assert.That(bothCombinedMoving, Is.True, "Combined block stacked on a falling piece must start falling in lockstep.");

            yield return new WaitForFixedUpdate();

            float cutterSeamY = (float)CatchZoneType.GetProperty("ShredY").GetValue(sim.zone) -
                                (float)CatchZoneType.GetProperty("WheelRadius").GetValue(sim.zone) *
                                Mathf.Clamp((float)ShredderConfigType.GetProperty("GearClippingRatio").GetValue(sim.shredderConfig), 0.1f, 0.9f);

            float elapsed = 0f;
            while (elapsed < 1.5f)
            {
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;

                float baseMaxY = 0f;
                float leftMinY = 0f;
                bool hasBase = basePiece.piece != null && ((Component)basePiece.piece).gameObject.activeInHierarchy &&
                               TryGetCellExtents(basePiece.piece, out _, out baseMaxY) && baseMaxY > cutterSeamY + 0.05f;
                bool hasLeft = combinedLeft.piece != null && ((Component)combinedLeft.piece).gameObject.activeInHierarchy &&
                               TryGetCellExtents(combinedLeft.piece, out leftMinY, out _);

                if (hasBase && hasLeft)
                {
                    Assert.That(
                        leftMinY,
                        Is.GreaterThanOrEqualTo(baseMaxY - 0.04f),
                        $"Combined left partner penetrated base block at t={elapsed:F2}s (leftMinY={leftMinY:F3}, baseMaxY={baseMaxY:F3}).");
                }
            }
        }

        // Samples after every gameplay LateUpdate, i.e. the poses that are really drawn.
        [DefaultExecutionOrder(10000)]
        private sealed class RenderedPoseProbe : MonoBehaviour
        {
            public Action Sampled;

            private void LateUpdate() => Sampled?.Invoke();
        }

        // The pair starts high (common fall first) or already on the exit row (dropped there).
        [UnityTest]
        public IEnumerator CombinedBlock_LeavingThroughShredder_IsDrawnAsOneBodyUntilCutter(
            [Values(0, 8)] int startRow,
            [Values(4, 8)] int lowerHeight)
        {
            var sim = CreateMinimalSimulation(4, 8, 4);
            object grid = Activator.CreateInstance(GridType, 16, 32);
            var lower = CreateSimulatedBlock(50, 4, startRow, 4, lowerHeight, sim.level, sim.tweenConfig);
            var upper = CreateSimulatedBlock(51, 4, startRow + lowerHeight, 4, 4, sim.level, sim.tweenConfig);

            MethodInfo tryPlace = GridType.GetMethod("TryPlace", new[] { PieceModelType });
            Assert.That((bool)tryPlace.Invoke(grid, new[] { lower.model }), Is.True);
            Assert.That((bool)tryPlace.Invoke(grid, new[] { upper.model }), Is.True);
            IList modelList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(PieceModelType));
            modelList.Add(lower.model);
            modelList.Add(upper.model);
            IList issueList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(SnapshotIssueType));
            object snapshot = Activator.CreateInstance(SnapshotType, grid, modelList, issueList);
            BoardType.GetMethod("InitializeBoardSnapshot").Invoke(sim.board, new[] { snapshot });

            object jointGraph = BoardType.GetField("pieceJointGraph", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sim.board);
            Array joints = Array.CreateInstance(JointStructType, 1);
            joints.SetValue(Activator.CreateInstance(JointStructType, 1, 50, 51, Coord(0, 0), Coord(0, 0)), 0);
            JointGraphType.GetMethod("Configure").Invoke(jointGraph, new object[] { new[] { 50, 51 }, joints });

            Transform lowerTransform = ((Component)lower.piece).transform;
            Transform upperTransform = ((Component)upper.piece).transform;
            float jointOffset = upperTransform.position.y - lowerTransform.position.y;
            float startY = lowerTransform.position.y;
            float worstGap = 0f;
            float lowestY = startY;
            bool lowerReachedCutter = false;
            string worstPose = string.Empty;
            RenderedPoseProbe probe = Track(new GameObject("Probe")).AddComponent<RenderedPoseProbe>();
            probe.Sampled = () =>
            {
                string profile = GetProp(lower.piece, "PhysicsProfile").ToString();
                lowerReachedCutter |= profile == "Shredding";
                if (lowerReachedCutter)
                    return;

                lowestY = Mathf.Min(lowestY, lowerTransform.position.y);
                float gap = Mathf.Abs(upperTransform.position.y - lowerTransform.position.y - jointOffset);
                if (gap <= worstGap)
                    return;

                worstGap = gap;
                worstPose = $"lowerY={lowerTransform.position.y:F3} ({profile}) upperY={upperTransform.position.y:F3} " +
                            $"upperState={GetProp(upper.model, "State")}";
            };

            BoardType.GetMethod("WakeUpGravity").Invoke(sim.board, null);

            bool upperLeft = false;
            float elapsed = 0f;
            while (elapsed < 3f && !upperLeft)
            {
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;
                upperLeft = GetProp(upper.piece, "PhysicsProfile").ToString() != "Grid";
            }

            Assert.That(lowerReachedCutter, Is.True, "The lower member never reached the cutter.");
            Assert.That(lowestY, Is.LessThan(startY - 0.25f), "No descent was sampled.");
            Assert.That(worstGap, Is.LessThan(0.02f), $"The joined members were drawn apart: {worstPose}");
            Assert.That(upperLeft, Is.True, "The partner must still follow through the shredder on its own.");
        }

        // Level 84: a loose block rests on the lowest member of a combined block and holds up
        // its highest one. All of it comes down as one body, nothing drawn inside another.
        [UnityTest]
        public IEnumerator CombinedBlock_AroundALooseBlock_LeavesWithItAsOneBody([Values(0, 8)] int startRow)
        {
            const int LooseIndex = 3;
            var sim = CreateMinimalSimulation(4, 8, 4);
            object grid = Activator.CreateInstance(GridType, 16, 32);
            var blocks = new List<(object model, object piece)>
            {
                CreateSimulatedBlock(50, 4, startRow, 8, 4, sim.level, sim.tweenConfig),
                CreateSimulatedBlock(51, 8, startRow + 4, 4, 4, sim.level, sim.tweenConfig),
                CreateSimulatedBlock(52, 4, startRow + 8, 8, 4, sim.level, sim.tweenConfig),
                CreateSimulatedBlock(53, 4, startRow + 4, 4, 4, sim.level, sim.tweenConfig),
            };

            MethodInfo tryPlace = GridType.GetMethod("TryPlace", new[] { PieceModelType });
            IList modelList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(PieceModelType));
            for (int index = 0; index < blocks.Count; index++)
            {
                Assert.That((bool)tryPlace.Invoke(grid, new[] { blocks[index].model }), Is.True);
                modelList.Add(blocks[index].model);
            }

            IList issueList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(SnapshotIssueType));
            object snapshot = Activator.CreateInstance(SnapshotType, grid, modelList, issueList);
            BoardType.GetMethod("InitializeBoardSnapshot").Invoke(sim.board, new[] { snapshot });

            object jointGraph = BoardType.GetField("pieceJointGraph", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sim.board);
            Array joints = Array.CreateInstance(JointStructType, 2);
            joints.SetValue(Activator.CreateInstance(JointStructType, 1, 50, 51, Coord(0, 0), Coord(0, 0)), 0);
            joints.SetValue(Activator.CreateInstance(JointStructType, 2, 51, 52, Coord(0, 0), Coord(0, 0)), 1);
            JointGraphType.GetMethod("Configure").Invoke(jointGraph, new object[] { new[] { 50, 51, 52, 53 }, joints });

            Component lowest = (Component)blocks[0].piece;
            float startY = lowest.transform.position.y;
            float[] offsets = new float[blocks.Count];
            for (int index = 1; index < blocks.Count; index++)
                offsets[index] = ((Component)blocks[index].piece).transform.position.y - startY;

            float worstGap = 0f;
            float lowestY = startY;
            float worstOverlap = 0f;
            bool lowestReachedCutter = false;
            string worstPose = string.Empty;
            RenderedPoseProbe probe = Track(new GameObject("Probe")).AddComponent<RenderedPoseProbe>();
            probe.Sampled = () =>
            {
                Component loose = (Component)blocks[LooseIndex].piece;
                Component highest = (Component)blocks[2].piece;
                if (loose.gameObject.activeInHierarchy && highest.gameObject.activeInHierarchy)
                    worstOverlap = Mathf.Max(worstOverlap, 1f - (highest.transform.position.y - loose.transform.position.y));

                lowestReachedCutter |= GetProp(lowest, "PhysicsProfile").ToString() == "Shredding";
                if (lowestReachedCutter)
                    return;

                lowestY = Mathf.Min(lowestY, lowest.transform.position.y);
                for (int index = 1; index < blocks.Count; index++)
                {
                    float y = ((Component)blocks[index].piece).transform.position.y;
                    float gap = Mathf.Abs(y - lowest.transform.position.y - offsets[index]);
                    if (gap <= worstGap)
                        continue;

                    worstGap = gap;
                    worstPose = $"lowestY={lowest.transform.position.y:F3} block{50 + index}Y={y:F3} " +
                                $"state={GetProp(blocks[index].model, "State")}";
                }
            };

            BoardType.GetMethod("WakeUpGravity").Invoke(sim.board, null);
            float elapsed = 0f;
            while (elapsed < 10f && blocks.Exists(block => ((Component)block.piece).gameObject.activeInHierarchy))
            {
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;
            }

            Assert.That(blocks.Exists(block => ((Component)block.piece).gameObject.activeInHierarchy), Is.False,
                "Every block must be shredded; none may be left holding another up.");
            Assert.That(lowestReachedCutter, Is.True, "The lowest member never reached the cutter.");
            Assert.That(lowestY, Is.LessThan(startY - 0.25f), "No descent was sampled.");
            Assert.That(worstGap, Is.LessThan(0.02f), $"The blocks were drawn apart: {worstPose}");
            float feedStep = (float)ShredderConfigType.GetProperty("FeedSpeed").GetValue(sim.shredderConfig) * Time.fixedDeltaTime;
            Assert.That(worstOverlap, Is.LessThan(feedStep + 0.01f), "The highest member was drawn inside the loose block.");
        }

        // Level 9: a tall member with partners beside it. Each one has a free way down, so
        // nothing but the joint keeps it from overtaking the member the cutter feeds slowly.
        [UnityTest]
        public IEnumerator CombinedBlock_SideBySide_StaysTogetherWhileTheCutterFeedsIt(
            [Values(0, 8)] int startRow,
            [Values(false, true)] bool hasLowerPartner)
        {
            var sim = CreateMinimalSimulation(4, 8, 4);
            object grid = Activator.CreateInstance(GridType, 16, 32);
            var members = new List<(object model, object piece)>
            {
                CreateSimulatedBlock(50, 0, startRow, 4, 12, sim.level, sim.tweenConfig),
                CreateSimulatedBlock(51, 4, startRow + 8, 8, 4, sim.level, sim.tweenConfig),
            };
            if (hasLowerPartner)
                members.Add(CreateSimulatedBlock(52, 4, startRow, 4, 4, sim.level, sim.tweenConfig));

            MethodInfo tryPlace = GridType.GetMethod("TryPlace", new[] { PieceModelType });
            IList modelList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(PieceModelType));
            for (int index = 0; index < members.Count; index++)
            {
                Assert.That((bool)tryPlace.Invoke(grid, new[] { members[index].model }), Is.True);
                modelList.Add(members[index].model);
            }

            IList issueList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(SnapshotIssueType));
            object snapshot = Activator.CreateInstance(SnapshotType, grid, modelList, issueList);
            BoardType.GetMethod("InitializeBoardSnapshot").Invoke(sim.board, new[] { snapshot });

            object jointGraph = BoardType.GetField("pieceJointGraph", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sim.board);
            Array joints = Array.CreateInstance(JointStructType, members.Count - 1);
            int[] ids = new int[members.Count];
            ids[0] = 50;
            for (int index = 1; index < members.Count; index++)
            {
                ids[index] = 50 + index;
                joints.SetValue(Activator.CreateInstance(JointStructType, index, 50, ids[index], Coord(0, 0), Coord(0, 0)), index - 1);
            }
            JointGraphType.GetMethod("Configure").Invoke(jointGraph, new object[] { ids, joints });

            Component tall = (Component)members[0].piece;
            float[] offsets = new float[members.Count];
            for (int index = 1; index < members.Count; index++)
                offsets[index] = ((Component)members[index].piece).transform.position.y - tall.transform.position.y;

            float worstGap = 0f;
            int samplesAtCutter = 0;
            string worstPose = string.Empty;
            RenderedPoseProbe probe = Track(new GameObject("Probe")).AddComponent<RenderedPoseProbe>();
            probe.Sampled = () =>
            {
                if (!tall.gameObject.activeInHierarchy)
                    return;

                string tallProfile = GetProp(tall, "PhysicsProfile").ToString();
                for (int index = 1; index < members.Count; index++)
                {
                    Component partner = (Component)members[index].piece;
                    if (!partner.gameObject.activeInHierarchy)
                        continue;

                    if (tallProfile == "Shredding")
                        samplesAtCutter++;
                    float gap = Mathf.Abs(partner.transform.position.y - tall.transform.position.y - offsets[index]);
                    if (gap <= worstGap)
                        continue;

                    worstGap = gap;
                    worstPose = $"tallY={tall.transform.position.y:F3} ({tallProfile}) partner{ids[index]}Y=" +
                                $"{partner.transform.position.y:F3} ({GetProp(partner, "PhysicsProfile")})";
                }
            };

            BoardType.GetMethod("WakeUpGravity").Invoke(sim.board, null);
            float elapsed = 0f;
            while (elapsed < 8f && members.Exists(member => ((Component)member.piece).gameObject.activeInHierarchy))
            {
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;
            }

            Assert.That(samplesAtCutter, Is.GreaterThan(5), "The pair was never seen together at the cutter.");
            // One fixed step of feed: the freefall body is drawn interpolated, the fed one is not.
            float feedStep = (float)ShredderConfigType.GetProperty("FeedSpeed").GetValue(sim.shredderConfig) * Time.fixedDeltaTime;
            Assert.That(worstGap, Is.LessThan(feedStep + 0.01f), $"The joined members were drawn apart: {worstPose}");
            Assert.That(members.Exists(member => ((Component)member.piece).gameObject.activeInHierarchy), Is.False,
                "Every member must still be shredded.");
        }
    }
}
