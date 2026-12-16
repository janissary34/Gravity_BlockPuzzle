using System;
using System.Collections.Generic;
using System.Reflection;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class CombinedBlockGravityAndShredderTests
    {
        private readonly List<UnityEngine.Object> cleanupObjects = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (activeBoard != null)
            {
                InvokeNonPublicMethod(activeBoard, "OnDisable");
                DestroyImmediateTracked(activeBoard.gameObject);
            }

            BlockShredder shredder = BlockShredder.Instance;
            if (shredder != null)
            {
                InvokeNonPublicMethod(shredder, "OnDisable");
                DestroyImmediateTracked(shredder.gameObject);
            }

            for (int index = cleanupObjects.Count - 1; index >= 0; index--)
            {
                UnityEngine.Object obj = cleanupObjects[index];
                if (obj == null)
                    continue;

                if (obj is GameObject go)
                {
                    ShredderCatchZone zone = go.GetComponent<ShredderCatchZone>();
                    if (zone != null)
                        InvokeNonPublicMethod(zone, "OnDisable");
                    PuzzlePiece piece = go.GetComponent<PuzzlePiece>();
                    if (piece != null)
                        InvokeNonPublicMethod(piece, "OnDisable");
                }

                DestroyImmediateTracked(obj);
            }

            cleanupObjects.Clear();
        }

        private static void DestroyImmediateTracked(UnityEngine.Object obj)
        {
            if (obj != null)
                UnityEngine.Object.DestroyImmediate(obj);
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null)
                cleanupObjects.Add(obj);
            return obj;
        }

        private static GravityLevelDefinition CreateLevel(int columns, int rows, int subdivisions)
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            level.boardColumns = columns;
            level.boardRows = rows;
            level.subdivisions = subdivisions;
            return level;
        }

        private static PieceModel CreatePieceModel(int id, int anchorX, int anchorY, int widthCells, int heightCells)
        {
            List<GridCoordinate> cells = new List<GridCoordinate>(widthCells * heightCells);
            for (int y = 0; y < heightCells; y++)
            for (int x = 0; x < widthCells; x++)
                cells.Add(new GridCoordinate(x, y));

            return new PieceModel(id, new GridCoordinate(anchorX, anchorY), new GridCoordinate(0, 0), cells);
        }

        private static void SetNonPublicField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.That(field, Is.Not.Null, $"Missing field '{fieldName}' on {target.GetType().Name}.");
            field.SetValue(target, value);
        }

        private static void InvokeNonPublicMethod(object target, string methodName, params object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.That(method, Is.Not.Null, $"Missing method '{methodName}' on {target.GetType().Name}.");
            method.Invoke(target, args);
        }

        private void ConfigureRuntimeLevel(GravityLevelDefinition level)
        {
            Type runtimeType = typeof(GravityLevelRuntime);
            GravityLevelDefinition[] levels = { level };
            runtimeType.GetField("levels", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, levels);
            runtimeType.GetField("currentLevelIndex", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0);
            runtimeType.GetField("levelSequenceInitialized", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true);
        }

        private PuzzlePiece CreateRuntimePieceStub(
            int sourceId,
            int worldCellX,
            int worldCellY,
            float width,
            float height,
            GravityLevelDefinition level,
            TweenConfig fallTweenConfig = null)
        {
            GameObject go = Track(new GameObject($"Piece_{sourceId}"));
            go.SetActive(false);
            if (fallTweenConfig != null)
            {
                PieceGridFallView fallView = go.AddComponent<PieceGridFallView>();
                SetNonPublicField(fallView, "tweenConfig", fallTweenConfig);
            }

            GameObject cellGo = Track(new GameObject("Cell"));
            cellGo.transform.SetParent(go.transform, false);
            cellGo.transform.localPosition = new Vector3(width * 0.5f - (0.5f / level.subdivisions), height * 0.5f - (0.5f / level.subdivisions), 0f);
            BoxCollider2D collider = cellGo.AddComponent<BoxCollider2D>();
            collider.size = new Vector2(width, height);

            PuzzlePiece piece = go.AddComponent<PuzzlePiece>();
            InvokeNonPublicMethod(piece, "Awake");
            piece.ConfigureSourcePieceId(sourceId);
            piece.ConfigureProgressUnits(1);
            piece.ConfigureCollisionGeometry(null, new List<BoxCollider2D> { collider }, new List<SpriteRenderer>());

            Vector2 originWorld = GravityLevelGridCoordinates.FineCellToWorld(level, new GridCoordinate(worldCellX, worldCellY));
            go.transform.position = originWorld;
            if (piece.Body != null)
                piece.Body.position = originWorld;

            go.SetActive(true);
            return piece;
        }

        [Test]
        public void PieceModel_GetLowestWorldCellY_HandlesNegativeLocalCells()
        {
            List<GridCoordinate> cells = new List<GridCoordinate>
            {
                new GridCoordinate(0, -1),
                new GridCoordinate(0, -4),
                new GridCoordinate(1, -2),
            };
            PieceModel model = new PieceModel(42, new GridCoordinate(2, 12), new GridCoordinate(0, 0), cells);

            Assert.That(model.GetLowestWorldCellY(), Is.EqualTo(8));
        }

        [Test]
        public void GravityResolver_DropsCombinedBlockAsOneGroup_AndLeavesItPlaced()
        {
            GravityBoardGrid grid = new GravityBoardGrid(16, 24);
            PieceModel lower = CreatePieceModel(1, 0, 8, 4, 4);
            PieceModel upper = CreatePieceModel(2, 0, 12, 4, 4);
            Assert.That(grid.TryPlace(lower), Is.True);
            Assert.That(grid.TryPlace(upper), Is.True);
            LevelBoardSnapshot snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { lower, upper },
                new List<LevelBoardSnapshotIssue>());

            PieceJointGraph jointGraph = new PieceJointGraph();
            jointGraph.Configure(
                new[] { 1, 2 },
                new[]
                {
                    new PieceJointGraph.Joint(1, 1, 2, new GridCoordinate(0, 0), new GridCoordinate(0, 0))
                });

            GravityResolver resolver = new GravityResolver(new AllowAllGravityRules());
            List<GridGravityMove> moves = new List<GridGravityMove>();
            Assert.That(resolver.ResolveToRest(snapshot, jointGraph, 4, moves, out bool hitLimit), Is.True);
            Assert.That(hitLimit, Is.False);
            Assert.That(moves.Count, Is.EqualTo(2), "Both members commit in one group move.");
            Assert.That(lower.Anchor, Is.EqualTo(new GridCoordinate(0, 0)));
            Assert.That(upper.Anchor, Is.EqualTo(new GridCoordinate(0, 4)));
            Assert.That(lower.State, Is.EqualTo(PieceState.Placed));
            Assert.That(upper.State, Is.EqualTo(PieceState.Placed));
        }

        private sealed class AllowAllGravityRules : IBoardRuleQueries
        {
            public bool CanParticipateInGravity(PieceModel piece) => true;

            public bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor) => true;

            public bool IsLandingSupportedByShredder(
                IReadOnlyList<PieceModel> pieces,
                IReadOnlyList<GridCoordinate> targetAnchors) => false;

            public bool CanAdmitToMapExit(PieceModel piece) => false;

            public bool IsInsideShredderLane(int fineColumn) => true;

            public bool IsShredderFineColumnFrozen(int fineColumn) => false;

            public void OnBeforePieceExitMap(PieceModel piece) { }

            public void OnPieceCommittedMapExit(PieceModel piece, PieceState previousState) { }
        }

        [Test]
        public void CantileveredCombinedBlock_IsLandingSupportedByShredderReservation_ChecksAcrossJoints()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 6, 4));
            ConfigureRuntimeLevel(level);
            GameObject boardGo = Track(new GameObject("Board"));
            PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
            InvokeNonPublicMethod(board, "OnEnable");

            GravityBoardGrid grid = new GravityBoardGrid(16, 24);
            PieceModel shredderPiece = CreatePieceModel(10, 0, 0, 4, 3);
            PieceModel anchoredPartner = CreatePieceModel(11, 0, 3, 4, 4);
            PieceModel cantileveredPartner = CreatePieceModel(12, 4, 3, 4, 4);

            Assert.That(grid.TryPlace(shredderPiece), Is.True);
            Assert.That(grid.TryReserve(shredderPiece), Is.True);
            Assert.That(shredderPiece.TrySetState(PieceState.Shredding), Is.True);
            Assert.That(grid.TryPlace(anchoredPartner), Is.True);
            Assert.That(grid.TryPlace(cantileveredPartner), Is.True);

            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { shredderPiece, anchoredPartner, cantileveredPartner },
                new List<LevelBoardSnapshotIssue>()));

            PieceJointGraph jointGraph = (PieceJointGraph)typeof(PrototypeBoard)
                .GetField("pieceJointGraph", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(board);
            jointGraph.Configure(
                new[] { 11, 12 },
                new[]
                {
                    new PieceJointGraph.Joint(1, 11, 12, new GridCoordinate(0, 0), new GridCoordinate(0, 0))
                });

            Assert.That(
                board.IsLandingSupportedByShredderReservation(cantileveredPartner, cantileveredPartner.Anchor),
                Is.True,
                "Cantilevered member joined to a shredder-supported partner must remain canonical-exempt.");

            jointGraph.RemoveJointsForMember(11);
            Assert.That(
                board.IsLandingSupportedByShredderReservation(cantileveredPartner, cantileveredPartner.Anchor),
                Is.False,
                "Once the joint breaks, the unsupported cantilever over empty cells must lose shredder support.");
        }

        [Test]
        public void ShredderCatchZone_FallingPieceAdmissionRequiresArrivalNearBottom_AndClearCorridor()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 6, 4));
            ConfigureRuntimeLevel(level);

            ShredderConfig config = Track(ScriptableObject.CreateInstance<ShredderConfig>());
            SetNonPublicField(config, "physicsFreefallEntrySpeed", 12.5f);
            SetNonPublicField(config, "physicsFreefallMaxSpeed", 25f);
            SetNonPublicField(config, "feedSpeed", 2f);
            SetNonPublicField(config, "enablePhysicsIsland", false);

            GameObject shredderGo = Track(new GameObject("BlockShredder"));
            BlockShredder shredder = shredderGo.AddComponent<BlockShredder>();
            SetNonPublicField(shredder, "shredderConfig", config);
            InvokeNonPublicMethod(shredder, "Awake");

            GameObject zoneGo = Track(new GameObject("CatchZone"));
            zoneGo.AddComponent<BoxCollider2D>();
            ShredderCatchZone zone = zoneGo.AddComponent<ShredderCatchZone>();
            InvokeNonPublicMethod(zone, "Awake");
            InvokeNonPublicMethod(zone, "OnEnable");
            float boardBottomY = -level.boardRows * 0.5f;
            float shredY = boardBottomY - 1.0f;
            zone.Configure(new Vector2(0f, shredY - 5f), new Vector2(4f, 10f), shredY, 0.7f, 0.5f);

            GameObject boardGo = Track(new GameObject("Board"));
            PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
            InvokeNonPublicMethod(board, "OnEnable");

            GravityBoardGrid grid = new GravityBoardGrid(16, 24);
            PieceModel fallingModel = CreatePieceModel(1, 0, 0, 4, 4);
            PieceModel blockingModel = CreatePieceModel(2, 0, 0, 4, 4);
            Assert.That(grid.TryPlace(fallingModel), Is.True);
            Assert.That(blockingModel.TrySetState(PieceState.HandoffToPhysics), Is.True);
            Assert.That(blockingModel.TrySetState(PieceState.OpenFreefall), Is.True);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { fallingModel, blockingModel },
                new List<LevelBoardSnapshotIssue>()));

            TweenConfig tweenConfig = Track(ScriptableObject.CreateInstance<TweenConfig>());
            PuzzlePiece fallingPiece = CreateRuntimePieceStub(1, 0, 0, 1f, 1f, level, tweenConfig);
            // The landing is committed at Y=0; only its fall is still playing.
            Assert.That(
                fallingPiece.GridFallView.PlayFallTo(fallingPiece.transform.position + Vector3.down, null),
                Is.True);
            Assert.That(fallingPiece.GridFallView.IsAnimating, Is.True);

            // Phase 3a: rules depend only on grid state, never on fall tween or off-board physics.
            fallingPiece.transform.position += Vector3.up * 0.30f;
            var resolver = new GravityPuzzle.Core.Simulation.MapExitResolver(board);
            Assert.That(
                resolver.TrySelectNextExit(board.BoardSnapshot, out PieceModel selectedExit, out _),
                Is.True,
                "Rule admission uses committed grid state regardless of fall animation pose.");
            Assert.That(selectedExit, Is.SameAs(fallingModel));

            // Place an active OpenFreefall obstacle overlapping row Y=0 in the same column:
            // board rules still allow exit/move, while BlockShredder reports the visual floor height.
            PuzzlePiece blockingPiece = CreateRuntimePieceStub(2, 0, 0, 1f, 1f, level);
            blockingPiece.ApplyLifecyclePhysicsProfile(PieceState.OpenFreefall, config, 12.5f);

            object handoffTypeInstance = Activator.CreateInstance(
                typeof(BlockShredder).GetNestedType("ExitHandoff", BindingFlags.NonPublic),
                nonPublic: true);
            SetNonPublicField(handoffTypeInstance, "Piece", blockingPiece);
            SetNonPublicField(handoffTypeInstance, "Zone", zone);
            SetNonPublicField(handoffTypeInstance, "EntrySequence", 1L);
            System.Collections.IList activeList = (System.Collections.IList)typeof(BlockShredder)
                .GetField("activeFreefallPieces", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(shredder);
            activeList.Add(handoffTypeInstance);
            InvokeNonPublicMethod(shredder, "UpdateMaxActiveOffBoardTopY");

            Assert.That(
                resolver.TrySelectNextExit(board.BoardSnapshot, out selectedExit, out _),
                Is.True,
                "Active OpenFreefall visual bodies do not gate map-exit rules.");

            PieceModel followerModel = CreatePieceModel(3, 0, 4, 4, 4);
            Assert.That(
                board.CanMovePiece(followerModel, new GridCoordinate(0, 0)),
                Is.True,
                "Grid movement rules do not depend on off-board shredder visual bodies.");
            Assert.That(
                shredder.TryGetHighestOffBoardTopYInColumns(level, followerModel, null, out float offBoardTopY),
                Is.True,
                "Presentation queries still report the off-board visual ceiling for visual clamping.");
        }

        [Test]
        public void BlockShredder_TopologicalSort_OrdersSupportingPieceBeforeLowerOverhangingPiece()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 6, 4));
            ConfigureRuntimeLevel(level);

            ShredderConfig config = Track(ScriptableObject.CreateInstance<ShredderConfig>());
            SetNonPublicField(config, "physicsFreefallEntrySpeed", 12.5f);
            SetNonPublicField(config, "physicsFreefallMaxSpeed", 25f);
            SetNonPublicField(config, "feedSpeed", 2f);
            SetNonPublicField(config, "enablePhysicsIsland", false);

            GameObject boardGo = Track(new GameObject("Board"));
            PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
            InvokeNonPublicMethod(board, "OnEnable");
            GravityBoardGrid grid = new GravityBoardGrid(16, 24);
            PieceModel supportModel = CreatePieceModel(1, 0, 0, 4, 4);
            PieceModel overhangModel = CreatePieceModel(2, 0, 4, 4, 4);
            Assert.That(supportModel.TrySetState(PieceState.HandoffToPhysics), Is.True);
            Assert.That(supportModel.TrySetState(PieceState.OpenFreefall), Is.True);
            Assert.That(overhangModel.TrySetState(PieceState.HandoffToPhysics), Is.True);
            Assert.That(overhangModel.TrySetState(PieceState.OpenFreefall), Is.True);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { supportModel, overhangModel },
                new List<LevelBoardSnapshotIssue>()));

            GameObject shredderGo = Track(new GameObject("BlockShredder"));
            BlockShredder shredder = shredderGo.AddComponent<BlockShredder>();
            SetNonPublicField(shredder, "shredderConfig", config);
            InvokeNonPublicMethod(shredder, "Awake");

            GameObject zoneGo = Track(new GameObject("CatchZone"));
            zoneGo.AddComponent<BoxCollider2D>();
            ShredderCatchZone zone = zoneGo.AddComponent<ShredderCatchZone>();
            InvokeNonPublicMethod(zone, "Awake");
            InvokeNonPublicMethod(zone, "OnEnable");
            zone.Configure(new Vector2(0f, -8f), new Vector2(6f, 10f), -3f, 0.7f, 0.5f);

            // Lower support P in column X=-0.5..0.5, Y=-3.2..-2.2 (CachedLowestY = -3.2)
            PuzzlePiece supportP = CreateRuntimePieceStub(1, 0, 0, 1f, 1f, level);
            supportP.transform.position = new Vector3(0f, -2.7f, 0f);
            BoxCollider2D pCell = ((List<BoxCollider2D>)typeof(PuzzlePiece).GetField("collisionCells", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(supportP))[0];
            pCell.transform.localPosition = Vector3.zero;
            pCell.size = new Vector2(1f, 1f);
            supportP.ApplyLifecyclePhysicsProfile(PieceState.OpenFreefall, config, 12.5f);

            // Overhanging piece Q rests ON support P in column X=0 (Y=-2.1..-1.1),
            // PLUS has an adjacent prong in column X=1 reaching LOWER (Y=-3.6..-2.6 -> CachedLowestY = -3.6 < -3.2!).
            GameObject qGo = Track(new GameObject("Piece_Q"));
            qGo.SetActive(false);
            qGo.transform.position = Vector3.zero;

            GameObject qTop = Track(new GameObject("QTop"));
            qTop.transform.SetParent(qGo.transform, false);
            qTop.transform.localPosition = new Vector3(0f, -1.6f, 0f);
            BoxCollider2D qTopCol = qTop.AddComponent<BoxCollider2D>();
            qTopCol.size = new Vector2(1f, 1f);

            GameObject qProng = Track(new GameObject("QProng"));
            qProng.transform.SetParent(qGo.transform, false);
            qProng.transform.localPosition = new Vector3(1.2f, -3.1f, 0f);
            BoxCollider2D qProngCol = qProng.AddComponent<BoxCollider2D>();
            qProngCol.size = new Vector2(1f, 1f);

            PuzzlePiece overhangQ = qGo.AddComponent<PuzzlePiece>();
            InvokeNonPublicMethod(overhangQ, "Awake");
            overhangQ.ConfigureSourcePieceId(2);
            overhangQ.ConfigureProgressUnits(2);
            overhangQ.ConfigureCollisionGeometry(null, new List<BoxCollider2D> { qTopCol, qProngCol }, new List<SpriteRenderer>());
            qGo.SetActive(true);
            overhangQ.ApplyLifecyclePhysicsProfile(PieceState.OpenFreefall, config, 12.5f);

            Type handoffType = typeof(BlockShredder).GetNestedType("ExitHandoff", BindingFlags.NonPublic);
            System.Collections.IList activeList = (System.Collections.IList)typeof(BlockShredder)
                .GetField("activeFreefallPieces", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(shredder);

            // Insert Q before P intentionally; scalar CachedLowestY would keep Q first and invert them!
            object qEntry = Activator.CreateInstance(handoffType, nonPublic: true);
            SetNonPublicField(qEntry, "Piece", overhangQ);
            SetNonPublicField(qEntry, "Zone", zone);
            SetNonPublicField(qEntry, "EntrySequence", 2L);
            activeList.Add(qEntry);

            object pEntry = Activator.CreateInstance(handoffType, nonPublic: true);
            SetNonPublicField(pEntry, "Piece", supportP);
            SetNonPublicField(pEntry, "Zone", zone);
            SetNonPublicField(pEntry, "EntrySequence", 1L);
            activeList.Add(pEntry);

            InvokeNonPublicMethod(shredder, "SortActiveFreefallPiecesTopologically");

            PuzzlePiece firstPiece = (PuzzlePiece)handoffType.GetField("Piece").GetValue(activeList[0]);
            PuzzlePiece secondPiece = (PuzzlePiece)handoffType.GetField("Piece").GetValue(activeList[1]);
            Assert.That(firstPiece, Is.EqualTo(supportP), "Supporting piece in shared column must run before overhanging piece above it.");
            Assert.That(secondPiece, Is.EqualTo(overhangQ));
        }

        [Test]
        public void ShredderCatchZone_HangingBranchWithObstacleFurtherBelow_IsNotAdmitted()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 6, 4));
            ConfigureRuntimeLevel(level);

            GameObject zoneGo = Track(new GameObject("CatchZone"));
            zoneGo.AddComponent<BoxCollider2D>();
            ShredderCatchZone zone = zoneGo.AddComponent<ShredderCatchZone>();
            InvokeNonPublicMethod(zone, "Awake");
            InvokeNonPublicMethod(zone, "OnEnable");
            float shredY = -level.boardRows * 0.5f - 1.0f;
            zone.Configure(new Vector2(0f, shredY - 5f), new Vector2(4f, 10f), shredY, 0.7f, 0.5f);

            GameObject boardGo = Track(new GameObject("Board"));
            PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
            InvokeNonPublicMethod(board, "OnEnable");

            // Gamma shape: a 1x3 coarse column on the exit row plus a coarse arm
            // at its top, hanging two coarse rows above the exit row.
            List<GridCoordinate> cells = new List<GridCoordinate>();
            for (int y = 0; y < 12; y++)
            for (int x = 0; x < 4; x++)
                cells.Add(new GridCoordinate(x, y));
            for (int y = 8; y < 12; y++)
            for (int x = 4; x < 8; x++)
                cells.Add(new GridCoordinate(x, y));

            GravityBoardGrid grid = new GravityBoardGrid(16, 24);
            PieceModel gammaModel = new PieceModel(1, new GridCoordinate(0, 0), new GridCoordinate(0, 0), cells);
            Assert.That(grid.TryPlace(gammaModel), Is.True);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { gammaModel },
                new List<LevelBoardSnapshotIssue>()));

            CreateRuntimePieceStub(1, 0, 0, 1f, 3f, level);
            var resolver = new GravityPuzzle.Core.Simulation.MapExitResolver(board);

            Assert.That(
                resolver.TrySelectNextExit(board.BoardSnapshot, out _, out _),
                Is.True,
                "A hanging arm with a clear drop to the exit row may leave with the piece.");

            for (int y = 0; y < 4; y++)
            for (int x = 4; x < 8; x++)
                grid.SetBlocked(new GridCoordinate(x, y));

            Assert.That(
                resolver.TrySelectNextExit(board.BoardSnapshot, out _, out _),
                Is.False,
                "Freefall ignores obstacles, so an obstacle anywhere under a hanging arm must keep the piece on the grid.");
        }

        [Test]
        public void QueuedPieceUnderObstacle_Level25Scenario_ExitsWithoutBeingLiftedIntoObstacleAbove()
        {
            // Level 25 topology: 7x9 board, subdivisions=4, obstacle bar across coarse X=3..6 at row 4 (fine Y=16..19).
            GravityLevelDefinition level = Track(CreateLevel(7, 9, 4));
            ConfigureRuntimeLevel(level);

            ShredderConfig config = Track(ScriptableObject.CreateInstance<ShredderConfig>());
            SetNonPublicField(config, "physicsFreefallEntrySpeed", 12.5f);
            SetNonPublicField(config, "physicsFreefallMaxSpeed", 25f);
            SetNonPublicField(config, "feedSpeed", 2f);
            SetNonPublicField(config, "enablePhysicsIsland", false);

            GameObject shredderGo = Track(new GameObject("BlockShredder"));
            BlockShredder shredder = shredderGo.AddComponent<BlockShredder>();
            SetNonPublicField(shredder, "shredderConfig", config);
            InvokeNonPublicMethod(shredder, "Awake");

            GameObject zoneGo = Track(new GameObject("CatchZone"));
            zoneGo.AddComponent<BoxCollider2D>();
            ShredderCatchZone zone = zoneGo.AddComponent<ShredderCatchZone>();
            InvokeNonPublicMethod(zone, "Awake");
            InvokeNonPublicMethod(zone, "OnEnable");
            float boardBottomY = -level.boardRows * 0.5f;
            float shredY = boardBottomY - 1.0f;
            zone.Configure(new Vector2(0f, shredY - 5f), new Vector2(7f, 10f), shredY, 0.7f, 0.5f);

            GameObject boardGo = Track(new GameObject("Board"));
            PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
            InvokeNonPublicMethod(board, "OnEnable");

            GravityBoardGrid grid = new GravityBoardGrid(28, 36);
            // Right obstacle bar at coarse X=3..6, Y=4 -> fine X=12..27, Y=16..19.
            for (int y = 16; y < 20; y++)
            for (int x = 12; x < 28; x++)
                grid.SetBlocked(new GridCoordinate(x, y));

            // Queued off-board stack (Pink L + Green Z in Level 25) protruding into fine Y=0..9 in columns 20..27.
            PieceModel queuedModel = CreatePieceModel(1, 20, 0, 8, 10);
            Assert.That(queuedModel.TrySetState(PieceState.HandoffToPhysics), Is.True);
            Assert.That(queuedModel.TrySetState(PieceState.OpenFreefall), Is.True);
            queuedModel.MarkOffBoard();
            PuzzlePiece queuedPiece = CreateRuntimePieceStub(1, 20, 0, 2f, 2.5f, level);
            InvokeNonPublicMethod(queuedPiece, "OnEnable");

            // Yellow 2x2 block sits below the row-4 obstacle at coarse X=5..6, Y=2..3 (fine X=20..27, Y=8..15 -> or Y=10..17 if pushed up!).
            // Start at canonical row 2 (fine Y=8..15) or row 2.5; place at fine Y=8..15 right below obstacle (Y=16..19).
            PieceModel yellowModel = CreatePieceModel(2, 20, 8, 8, 8);
            Assert.That(grid.TryPlace(yellowModel), Is.True);
            PuzzlePiece yellowPiece = CreateRuntimePieceStub(2, 20, 8, 2f, 2f, level);
            InvokeNonPublicMethod(yellowPiece, "OnEnable");

            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { queuedModel, yellowModel },
                new List<LevelBoardSnapshotIssue>()));

            Assert.That(shredder.BeginCommittedOpenFreefall(queuedPiece, zone, 12.5f), Is.True);

            List<GridGravityMove> moves = new List<GridGravityMove>();
            List<MapExitEvent> exits = new List<MapExitEvent>();
            board.TryResolveSimulation(moves, exits);

            for (int i = 0; i < exits.Count; i++)
            {
                if (exits[i].PieceId == yellowModel.Id)
                {
                    Vector2 exitWorld = GravityLevelGridCoordinates.FineCellToWorld(level, exits[i].ExitAnchor);
                    yellowPiece.SetGridPresentationPosition(exitWorld);
                    shredder.BeginCommittedOpenFreefall(yellowPiece, zone, 0f);
                }
            }

            // ADR-010: the core does not see the off-board queue, so the block
            // exits at once. Presentation must keep it out of the obstacle.
            Assert.That(yellowModel.State, Is.EqualTo(PieceState.OpenFreefall));

            float fineCellSize = 1f / level.subdivisions;
            float obstacleBottomY = GravityLevelGridCoordinates.FineCellToWorld(level, new GridCoordinate(20, 16)).y - fineCellSize * 0.5f;
            Physics2D.SyncTransforms();
            Assert.That(yellowPiece.TryGetActiveCellVerticalExtents(out _, out float yellowTopY), Is.True);
            Assert.That(
                yellowTopY,
                Is.LessThanOrEqualTo(obstacleBottomY + 0.01f),
                "A block above an active shredder queue must never be pushed upward into an obstacle above it.");
        }
    }
}
