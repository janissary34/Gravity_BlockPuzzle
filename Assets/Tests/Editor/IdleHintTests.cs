using System;
using System.Collections.Generic;
using System.Reflection;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Gameplay.Input;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Gameplay.Tutorial;
using GravityPuzzle.Infrastructure.Services;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class IdleHintTests
    {
        private readonly List<UnityEngine.Object> cleanupObjects = new List<UnityEngine.Object>();

        [SetUp]
        public void SetUp()
        {
            // Previous PlayMode or EditMode runs without domain reload may leave static flags set.
            typeof(LevelTimerUI)
                .GetProperty("IsGameOver", BindingFlags.Static | BindingFlags.Public)?
                .GetSetMethod(nonPublic: true)?
                .Invoke(null, new object[] { false });
            typeof(HammerBooster).GetField("activeBooster", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, null);
            typeof(HammerBooster).GetField("suppressGameplayThroughFrame", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, -1);
            typeof(HammerBooster).GetField("activeImpactCount", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, 0);
            typeof(RocketBooster).GetField("activeBooster", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, null);
            typeof(RocketBooster).GetField("suppressGameplayThroughFrame", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, -1);
            typeof(RocketBooster).GetField("activeLaunchCount", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, 0);
        }

        [TearDown]
        public void TearDown()
        {
            PrototypeBoard activeBoard = PrototypeBoard.Active;
            if (activeBoard != null)
            {
                InvokeNonPublicMethod(activeBoard, "OnDisable");
                DestroyImmediateTracked(activeBoard.gameObject);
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

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null)
                cleanupObjects.Add(obj);
            return obj;
        }

        private static void DestroyImmediateTracked(UnityEngine.Object obj)
        {
            if (obj != null)
                UnityEngine.Object.DestroyImmediate(obj);
        }

        private static GravityLevelDefinition CreateLevel(int columns, int rows, int subdivisions = 4)
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            level.boardColumns = columns;
            level.boardRows = rows;
            level.subdivisions = subdivisions;
            level.timeLimit = 60f;
            return level;
        }

        private void ConfigureRuntimeLevels(int levelNumber, GravityLevelDefinition level)
        {
            int count = Mathf.Max(1, levelNumber);
            GravityLevelDefinition[] levels = new GravityLevelDefinition[count];
            for (int i = 0; i < count; i++)
                levels[i] = level;

            Type runtimeType = typeof(GravityLevelRuntime);
            runtimeType.GetField("levels", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, levels);
            runtimeType.GetField("currentLevelIndex", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, count - 1);
            runtimeType.GetField("levelSequenceInitialized", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true);
        }

        private PrototypeBoard CreateBoard(GravityLevelDefinition level, int levelNumber = 1, TweenConfig config = null)
        {
            ConfigureRuntimeLevels(levelNumber, level);
            GameObject boardGo = Track(new GameObject("IdleHintTestBoard"));
            PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
            InvokeNonPublicMethod(board, "Awake");
            InvokeNonPublicMethod(board, "OnEnable");
            board.SetTimeLimit(level.timeLimit);
            if (config != null)
                SetNonPublicField(board, "cachedEntranceTweenConfig", config);
            return board;
        }

        private static PieceModel CreatePieceModel(int id, int anchorX, int anchorY, int widthCells, int heightCells)
        {
            List<GridCoordinate> cells = new List<GridCoordinate>(widthCells * heightCells);
            for (int y = 0; y < heightCells; y++)
            for (int x = 0; x < widthCells; x++)
                cells.Add(new GridCoordinate(x, y));

            return new PieceModel(id, new GridCoordinate(anchorX, anchorY), new GridCoordinate(0, 0), cells);
        }

        private PuzzlePiece CreatePieceStub(
            int sourceId,
            int anchorX,
            int anchorY,
            int widthCells,
            int heightCells,
            GravityLevelDefinition level,
            Material presentationMaterial = null)
        {
            GameObject go = Track(new GameObject($"Piece_{sourceId}"));
            go.SetActive(false);

            GameObject visualRoot = new GameObject("Visual Root");
            visualRoot.transform.SetParent(go.transform, false);

            float unit = 1f / level.subdivisions;
            List<BoxCollider2D> colliders = new List<BoxCollider2D>(1);
            List<SpriteRenderer> visuals = new List<SpriteRenderer>(1);
            GameObject cellGo = new GameObject("Cell");
            cellGo.transform.SetParent(go.transform, false);
            BoxCollider2D collider = cellGo.AddComponent<BoxCollider2D>();
            collider.size = new Vector2(widthCells * unit, heightCells * unit);
            colliders.Add(collider);

            GameObject visGo = new GameObject("Visual");
            visGo.transform.SetParent(visualRoot.transform, false);
            SpriteRenderer sr = visGo.AddComponent<SpriteRenderer>();
            sr.enabled = true;
            if (presentationMaterial != null)
                sr.sharedMaterial = presentationMaterial;
            visuals.Add(sr);

            PuzzlePiece piece = go.AddComponent<PuzzlePiece>();
            InvokeNonPublicMethod(piece, "Awake");
            piece.ConfigureSourcePieceId(sourceId);
            piece.ConfigureProgressUnits(1);
            piece.ConfigureVisualColor(Color.cyan);
            if (presentationMaterial != null)
                piece.ConfigurePresentationMaterials(presentationMaterial, null, null);
            piece.ConfigureCollisionGeometry(null, colliders, visuals);

            Vector2 originWorld = GravityLevelGridCoordinates.FineCellToWorld(level, new GridCoordinate(anchorX, anchorY));
            go.transform.position = originWorld;
            if (piece.Body != null)
                piece.Body.position = originWorld;

            go.SetActive(true);
            InvokeNonPublicMethod(piece, "OnEnable");
            return piece;
        }

        private ShredderCatchZone CreateShredderZone(GravityLevelDefinition level, int startCoarseCol, int columnCount)
        {
            GameObject go = Track(new GameObject("ShredderZone"));
            ShredderCatchZone zone = go.AddComponent<ShredderCatchZone>();
            InvokeNonPublicMethod(zone, "Awake");
            Vector2 min = GravityLevelGridCoordinates.FineCellToWorld(level, new GridCoordinate(startCoarseCol * level.subdivisions, 0));
            Vector2 max = GravityLevelGridCoordinates.FineCellToWorld(level, new GridCoordinate((startCoarseCol + columnCount) * level.subdivisions - 1, 0));
            float halfCell = 0.5f / level.subdivisions;
            float left = min.x - halfCell;
            float right = max.x + halfCell;
            zone.Configure(new Vector2((left + right) * 0.5f, -level.boardRows * 0.5f), new Vector2(right - left, 0.5f), -level.boardRows * 0.5f, 0.2f);
            InvokeNonPublicMethod(zone, "OnEnable");
            return zone;
        }

        private static IdleHintCoordinator GetCoordinator(PrototypeBoard board)
        {
            return (IdleHintCoordinator)typeof(PrototypeBoard)
                .GetField("idleHintCoordinator", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(board);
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

        [Test]
        public void TweenConfig_ResolvesEarlyAndStandardDelaysByLevelNumber()
        {
            TweenConfig config = Track(ScriptableObject.CreateInstance<TweenConfig>());
            SetNonPublicField(config, "earlyLevelThreshold", 5);
            SetNonPublicField(config, "earlyLevelIdleDelay", 6f);
            SetNonPublicField(config, "standardLevelIdleDelay", 12f);

            Assert.That(config.EarlyLevelThreshold, Is.EqualTo(5));
            Assert.That(config.EarlyLevelIdleDelay, Is.EqualTo(6f));
            Assert.That(config.StandardLevelIdleDelay, Is.EqualTo(12f));

            Assert.That(config.GetIdleHintDelaySeconds(1), Is.EqualTo(6f));
            Assert.That(config.GetIdleHintDelaySeconds(5), Is.EqualTo(6f));
            Assert.That(config.GetIdleHintDelaySeconds(6), Is.EqualTo(12f));
            Assert.That(config.GetIdleHintDelaySeconds(20), Is.EqualTo(12f));
        }

        [Test]
        public void StateA_PreGameplay_TriggersHighlightBeforeFirstMove()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 5, 4));
            TweenConfig config = Track(ScriptableObject.CreateInstance<TweenConfig>());
            PrototypeBoard board = CreateBoard(level, levelNumber: 1, config: config);

            GravityBoardGrid grid = new GravityBoardGrid(16, 20);
            PieceModel model = CreatePieceModel(1, 4, 4, 4, 4);
            Assert.That(grid.TryPlace(model), Is.True);
            PuzzlePiece piece = CreatePieceStub(1, 4, 4, 4, 4, level);

            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { model },
                new List<LevelBoardSnapshotIssue>()));

            Assert.That(board.GameState, Is.EqualTo(GameState.Ready));
            Assert.That(board.IsTimerStarted, Is.False);

            IdleHintCoordinator coordinator = GetCoordinator(board);
            coordinator.Tick(board, config, 5.9f);
            Assert.That(coordinator.IsHintActive, Is.False);
            Assert.That(piece.IsIdleHintHighlighted, Is.False);

            coordinator.Tick(board, config, 0.2f);
            Assert.That(coordinator.IsHintActive, Is.True);
            Assert.That(piece.IsIdleHintHighlighted, Is.True);
        }

        [Test]
        public void StateB_ActiveGameplay_DisarmsAndDoesNotTriggerMidGameHint()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 5, 4));
            TweenConfig config = Track(ScriptableObject.CreateInstance<TweenConfig>());
            PrototypeBoard board = CreateBoard(level, levelNumber: 6, config: config);

            GravityBoardGrid grid = new GravityBoardGrid(16, 20);
            PieceModel model = CreatePieceModel(1, 4, 4, 4, 4);
            Assert.That(grid.TryPlace(model), Is.True);
            PuzzlePiece piece = CreatePieceStub(1, 4, 4, 4, 4, level);

            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { model },
                new List<LevelBoardSnapshotIssue>()));
            board.StartTimer();
            Assert.That(board.GameState, Is.EqualTo(GameState.Playing));
            Assert.That(board.IsTimerStarted, Is.True);

            IdleHintCoordinator coordinator = GetCoordinator(board);
            coordinator.Tick(board, config, 20f);
            Assert.That(coordinator.Phase, Is.EqualTo(IdleHintCoordinator.IdleHintPhase.Disarmed));
            Assert.That(coordinator.IsHintActive, Is.False);
            Assert.That(piece.IsIdleHintHighlighted, Is.False);
        }

        [Test]
        public void TargetSelection_ExcludesFrozenLockedAndTrappedPieces()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 4, 4));
            TweenConfig config = Track(ScriptableObject.CreateInstance<TweenConfig>());
            PrototypeBoard board = CreateBoard(level, levelNumber: 1, config: config);

            GravityBoardGrid grid = new GravityBoardGrid(16, 16);
            // Block off bottom-left corner (0..3, 0..3) so trappedPiece at (0,0) has 0 moves.
            for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                if (x >= 4 || y >= 4)
                    grid.SetBlocked(new GridCoordinate(x, y));
            }

            PieceModel trappedModel = CreatePieceModel(1, 0, 0, 4, 4);
            PieceModel frozenModel = CreatePieceModel(2, 8, 8, 4, 4);
            PieceModel lockedModel = CreatePieceModel(3, 12, 8, 4, 4);
            PieceModel movableModel = CreatePieceModel(4, 8, 12, 4, 4);

            Assert.That(grid.TryPlace(trappedModel), Is.True);
            Assert.That(grid.TryPlace(frozenModel), Is.True);
            Assert.That(grid.TryPlace(lockedModel), Is.True);
            Assert.That(grid.TryPlace(movableModel), Is.True);

            PuzzlePiece trappedPiece = CreatePieceStub(1, 0, 0, 4, 4, level);
            PuzzlePiece frozenPiece = CreatePieceStub(2, 8, 8, 4, 4, level);
            SetNonPublicField(frozenPiece, "<IsFrozen>k__BackingField", true);
            PuzzlePiece lockedPiece = CreatePieceStub(3, 12, 8, 4, 4, level);
            SetNonPublicField(lockedPiece, "<IsKeyLocked>k__BackingField", true);
            PuzzlePiece movablePiece = CreatePieceStub(4, 8, 12, 4, 4, level);

            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { trappedModel, frozenModel, lockedModel, movableModel },
                new List<LevelBoardSnapshotIssue>()));

            Assert.That(board.HasValidIdleHintMove(trappedPiece), Is.False);
            Assert.That(board.HasValidIdleHintMove(frozenPiece), Is.False);
            Assert.That(board.HasValidIdleHintMove(lockedPiece), Is.False);
            Assert.That(board.HasValidIdleHintMove(movablePiece), Is.True);

            IdleHintCoordinator coordinator = GetCoordinator(board);
            coordinator.Tick(board, config, 6.5f);

            Assert.That(coordinator.IsHintActive, Is.True);
            Assert.That(movablePiece.IsIdleHintHighlighted, Is.True);
            Assert.That(trappedPiece.IsIdleHintHighlighted, Is.False);
            Assert.That(frozenPiece.IsIdleHintHighlighted, Is.False);
            Assert.That(lockedPiece.IsIdleHintHighlighted, Is.False);
        }

        [Test]
        public void TargetSelection_PrioritizesClearPathToShredderOverOtherMovablePieces()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 4, 4));
            TweenConfig config = Track(ScriptableObject.CreateInstance<TweenConfig>());
            PrototypeBoard board = CreateBoard(level, levelNumber: 1, config: config);
            CreateShredderZone(level, startCoarseCol: 2, columnCount: 1);

            GravityBoardGrid grid = new GravityBoardGrid(16, 16);
            // Wall off the top half so upperPiece can wiggle horizontally at Y=12,
            // while lowerPiece at (4, 0) has a direct 1-step path right into shredder at col 2 (x=8).
            for (int x = 0; x < 16; x++)
                grid.SetBlocked(new GridCoordinate(x, 8));

            PieceModel upperModel = CreatePieceModel(1, 0, 12, 4, 4);
            PieceModel shredderPathModel = CreatePieceModel(2, 4, 0, 4, 4);
            Assert.That(grid.TryPlace(upperModel), Is.True);
            Assert.That(grid.TryPlace(shredderPathModel), Is.True);

            PuzzlePiece upperPiece = CreatePieceStub(1, 0, 12, 4, 4, level);
            PuzzlePiece shredderPathPiece = CreatePieceStub(2, 4, 0, 4, 4, level);

            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { upperModel, shredderPathModel },
                new List<LevelBoardSnapshotIssue>()));

            IdleHintCoordinator coordinator = GetCoordinator(board);
            coordinator.Tick(board, config, 6.5f);

            Assert.That(shredderPathPiece.IsIdleHintHighlighted, Is.True);
            Assert.That(upperPiece.IsIdleHintHighlighted, Is.False);
        }

        [Test]
        public void TargetSelection_PrioritizesUnblockingPieceWhenNoDirectShredderPathExists()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 4, 4));
            TweenConfig config = Track(ScriptableObject.CreateInstance<TweenConfig>());
            PrototypeBoard board = CreateBoard(level, levelNumber: 1, config: config);

            GravityBoardGrid grid = new GravityBoardGrid(16, 16);
            // Piece 1 (unrelated) sits at top-right (12, 12) in a free row.
            // Piece 2 (trapped) sits at (0, 8) boxed by obstacles above/left/below except right (4, 8).
            // Piece 3 (unblocker) sits at (4, 8) blocking Piece 2, and can slide down to (4, 4).
            for (int x = 0; x < 4; x++)
            {
                grid.SetBlocked(new GridCoordinate(x, 12));
                grid.SetBlocked(new GridCoordinate(x, 4));
            }
            for (int x = 8; x < 12; x++)
                grid.SetBlocked(new GridCoordinate(x, 8));

            PieceModel unrelatedModel = CreatePieceModel(1, 12, 12, 4, 4);
            PieceModel trappedModel = CreatePieceModel(2, 0, 8, 4, 4);
            PieceModel unblockerModel = CreatePieceModel(3, 4, 8, 4, 4);

            Assert.That(grid.TryPlace(unrelatedModel), Is.True);
            Assert.That(grid.TryPlace(trappedModel), Is.True);
            Assert.That(grid.TryPlace(unblockerModel), Is.True);

            PuzzlePiece unrelatedPiece = CreatePieceStub(1, 12, 12, 4, 4, level);
            PuzzlePiece trappedPiece = CreatePieceStub(2, 0, 8, 4, 4, level);
            PuzzlePiece unblockerPiece = CreatePieceStub(3, 4, 8, 4, 4, level);

            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { unrelatedModel, trappedModel, unblockerModel },
                new List<LevelBoardSnapshotIssue>()));

            IdleHintCoordinator coordinator = GetCoordinator(board);
            coordinator.Tick(board, config, 6.5f);

            Assert.That(unblockerPiece.IsIdleHintHighlighted, Is.True);
            Assert.That(unrelatedPiece.IsIdleHintHighlighted, Is.False);
            Assert.That(trappedPiece.IsIdleHintHighlighted, Is.False);
        }

        /// <summary>Rating every piece in one frame is a visible stutter on a phone.</summary>
        [Test]
        public void HintSearch_OnACrowdedBoard_IsSpreadOverFrames_AndPicksTheSamePiece()
        {
            const int columns = 8;
            const int rows = 10;
            GravityLevelDefinition level = Track(CreateLevel(columns, rows, 4));
            TweenConfig config = Track(ScriptableObject.CreateInstance<TweenConfig>());
            PrototypeBoard board = CreateBoard(level, levelNumber: 1, config: config);
            GravityBoardGrid grid = new GravityBoardGrid(columns * 4, rows * 4);
            var models = new List<PieceModel>();
            for (int row = 1; row < rows; row += 2)
            for (int column = row / 2 % 2; column < columns; column += 2)
            {
                int id = models.Count + 1;
                PieceModel model = CreatePieceModel(id, column * 4, row * 4, 4, 4);
                Assert.That(grid.TryPlace(model), Is.True);
                CreatePieceStub(id, column * 4, row * 4, 4, 4, level);
                models.Add(model);
            }
            CreateShredderZone(level, 0, 1);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(grid, models, new List<LevelBoardSnapshotIssue>()));

            IdleHintCoordinator coordinator = GetCoordinator(board);
            object[] searchArguments = { board, null };
            typeof(IdleHintCoordinator)
                .GetMethod("TryFindBestMovableHintPiece", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(coordinator, searchArguments);
            var expected = (PuzzlePiece)searchArguments[1];
            Assert.That(expected, Is.Not.Null);

            coordinator.Tick(board, config, 7f);
            Assert.That(coordinator.IsHintActive, Is.False, "The whole search ran in one frame.");
            int frames = 1;
            for (; frames < 120 && !coordinator.IsHintActive; frames++)
                coordinator.Tick(board, config, 1f / 60f);

            Assert.That(coordinator.IsHintActive, Is.True, "The search never ended.");
            Assert.That(expected.IsIdleHintHighlighted, Is.True);
            TestContext.WriteLine($"Hint search took {frames} frames.");
        }

        [Test]
        public void VisualHighlight_AppliesAndClearsMaterialPropertyBlockOnPalettePieces()
        {
            Material redMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_Red.mat");
            Assert.That(redMaterial, Is.Not.Null, "Expected M_Red.mat for palette shader verification.");

            GravityLevelDefinition level = Track(CreateLevel(4, 4, 4));
            TweenConfig config = Track(ScriptableObject.CreateInstance<TweenConfig>());
            PuzzlePiece piece = CreatePieceStub(1, 0, 0, 4, 4, level, redMaterial);
            SpriteRenderer renderer = piece.GetComponentInChildren<SpriteRenderer>();
            Assert.That(renderer, Is.Not.Null);

            piece.SetIdleHintHighlighted(true, config);
            Assert.That(piece.IsIdleHintHighlighted, Is.True);

            // Simulate tween progress at peak (1.0).
            InvokeNonPublicMethod(piece, "ApplyIdleHintProgress", 1f);
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(mpb);
            Assert.That(mpb.isEmpty, Is.False, "Palette material pieces must receive MaterialPropertyBlock updates.");
            Assert.That(mpb.HasColor("_Color"), Is.False, "Idle hint shimmer must not override base _Color albedo.");
            Assert.That(mpb.GetFloat("_ShineStrength"), Is.GreaterThan(redMaterial.GetFloat("_ShineStrength")));

            piece.OnDespawn();
            Assert.That(piece.IsIdleHintHighlighted, Is.False);
            renderer.GetPropertyBlock(mpb);
            Assert.That(mpb.isEmpty, Is.True, "OnDespawn must clear MaterialPropertyBlock to keep pooling clean.");
        }

        [Test]
        public void Lifecycle_PausesDuringPreMovePopupAndClearsOnFailAndReset()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 4, 4));
            TweenConfig config = Track(ScriptableObject.CreateInstance<TweenConfig>());
            PrototypeBoard board = CreateBoard(level, levelNumber: 1, config: config);

            GravityBoardGrid grid = new GravityBoardGrid(16, 16);
            PieceModel model = CreatePieceModel(1, 4, 4, 4, 4);
            Assert.That(grid.TryPlace(model), Is.True);
            PuzzlePiece piece = CreatePieceStub(1, 4, 4, 4, 4, level);

            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { model },
                new List<LevelBoardSnapshotIssue>()));

            IdleHintCoordinator coordinator = GetCoordinator(board);
            coordinator.Tick(board, config, 4f);

            object popupOwner = new object();
            Assert.That(board.TryPauseIdleHint(popupOwner), Is.True);
            coordinator.Tick(board, config, 10f);
            Assert.That(coordinator.IsHintActive, Is.False, "Popup pause must freeze idle timer even before first move.");

            board.ResumeIdleHint(popupOwner);
            coordinator.Tick(board, config, 2.2f);
            Assert.That(coordinator.IsHintActive, Is.True, "Resuming popup must continue from paused elapsed time.");
            Assert.That(piece.IsIdleHintHighlighted, Is.True);

            // Fail clears and disarms.
            InvokeNonPublicMethod(board, "FailLevel", false, 0f);
            coordinator.Tick(board, config, 0.1f);
            Assert.That(coordinator.IsHintActive, Is.False);
            Assert.That(piece.IsIdleHintHighlighted, Is.False);
            Assert.That(coordinator.Phase, Is.EqualTo(IdleHintCoordinator.IdleHintPhase.Disarmed));
        }

        [Test]
        public void TargetSelection_PrioritizesFineStepShredderPathOverStrideMovablePiece()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 4, 4));
            TweenConfig config = Track(ScriptableObject.CreateInstance<TweenConfig>());
            PrototypeBoard board = CreateBoard(level, levelNumber: 1, config: config);
            CreateShredderZone(level, startCoarseCol: 2, columnCount: 1);

            GravityBoardGrid grid = new GravityBoardGrid(16, 16);
            // Wall off the top row (Y=8) so topPiece moves horizontally by stride (4 cells),
            // while lowerPiece sits at X=7, Y=0 and only needs 1 fine step right (+1 to X=8)
            // into the shredder lane, blocked at X=12 so it cannot move a full stride (4).
            for (int x = 0; x < 16; x++)
                grid.SetBlocked(new GridCoordinate(x, 8));
            for (int y = 0; y < 8; y++)
                grid.SetBlocked(new GridCoordinate(12, y));

            PieceModel topModel = CreatePieceModel(1, 0, 12, 4, 4);
            PieceModel fineShredderModel = CreatePieceModel(2, 7, 0, 4, 4);
            Assert.That(grid.TryPlace(topModel), Is.True);
            Assert.That(grid.TryPlace(fineShredderModel), Is.True);

            PuzzlePiece topPiece = CreatePieceStub(1, 0, 12, 4, 4, level);
            PuzzlePiece fineShredderPiece = CreatePieceStub(2, 7, 0, 4, 4, level);

            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { topModel, fineShredderModel },
                new List<LevelBoardSnapshotIssue>()));

            IdleHintCoordinator coordinator = GetCoordinator(board);
            coordinator.Tick(board, config, 6.5f);

            Assert.That(fineShredderPiece.IsIdleHintHighlighted, Is.True);
            Assert.That(topPiece.IsIdleHintHighlighted, Is.False);
        }

        [Test]
        public void ClearAndDisarm_StaysDisarmedAcrossTickUntilRearmed()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 4, 4));
            TweenConfig config = Track(ScriptableObject.CreateInstance<TweenConfig>());
            PrototypeBoard board = CreateBoard(level, levelNumber: 1, config: config);

            GravityBoardGrid grid = new GravityBoardGrid(16, 16);
            PieceModel model = CreatePieceModel(1, 4, 4, 4, 4);
            Assert.That(grid.TryPlace(model), Is.True);
            CreatePieceStub(1, 4, 4, 4, 4, level);

            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { model },
                new List<LevelBoardSnapshotIssue>()));

            IdleHintCoordinator coordinator = GetCoordinator(board);
            coordinator.ClearAndDisarm();
            coordinator.Tick(board, config, 10f);

            Assert.That(coordinator.Phase, Is.EqualTo(IdleHintCoordinator.IdleHintPhase.Disarmed));
            Assert.That(coordinator.IsHintActive, Is.False);
        }

        [Test]
        public void TargetSelection_HighlightsShreddablePieceAndUsableBoosterButtonsSimultaneously()
        {
            GravityLevelDefinition level = Track(CreateLevel(4, 4, 4));
            TweenConfig config = Track(ScriptableObject.CreateInstance<TweenConfig>());
            PrototypeBoard board = CreateBoard(level, levelNumber: 10, config: config);
            CreateShredderZone(level, startCoarseCol: 2, columnCount: 1);

            GravityBoardGrid grid = new GravityBoardGrid(16, 16);
            for (int x = 0; x < 16; x++)
                grid.SetBlocked(new GridCoordinate(x, 8));

            PieceModel upperModel = CreatePieceModel(1, 0, 12, 4, 4);
            PieceModel shredderPathModel = CreatePieceModel(2, 4, 0, 4, 4);
            Assert.That(grid.TryPlace(upperModel), Is.True);
            Assert.That(grid.TryPlace(shredderPathModel), Is.True);

            PuzzlePiece upperPiece = CreatePieceStub(1, 0, 12, 4, 4, level);
            PuzzlePiece shredderPathPiece = CreatePieceStub(2, 4, 0, 4, 4, level);

            GameObject hammerGo = Track(new GameObject("HammerHintButton"));
            hammerGo.AddComponent<UnityEngine.UI.Button>();
            hammerGo.AddComponent<HammerBooster>();
            BoosterButton hammerButton = hammerGo.AddComponent<BoosterButton>();
            InvokeNonPublicMethod(hammerButton, "Awake");
            GameObject rocketGo = Track(new GameObject("RocketHintButton"));
            rocketGo.AddComponent<UnityEngine.UI.Button>();
            rocketGo.AddComponent<RocketBooster>();
            BoosterButton rocketButton = rocketGo.AddComponent<BoosterButton>();
            InvokeNonPublicMethod(rocketButton, "Awake");
            GameObject freezeGo = Track(new GameObject("FreezeHintButton"));
            freezeGo.AddComponent<UnityEngine.UI.Button>();
            freezeGo.AddComponent<TimerBooster>();
            BoosterButton freezeButton = freezeGo.AddComponent<BoosterButton>();
            InvokeNonPublicMethod(freezeButton, "Awake");

            FieldInfo registeredButtonsField = typeof(BoosterFirstUseTutorialRuntime)
                .GetField("registeredButtons", BindingFlags.Static | BindingFlags.NonPublic);
            FieldInfo tutorialCurrentField = typeof(BoosterFirstUseTutorialRuntime)
                .GetField("current", BindingFlags.Static | BindingFlags.NonPublic);
            List<BoosterButton> registeredButtons = (List<BoosterButton>)registeredButtonsField.GetValue(null);
            List<BoosterButton> savedButtons = new List<BoosterButton>(registeredButtons);
            object savedTutorial = tutorialCurrentField.GetValue(null);
            registeredButtons.Clear();
            tutorialCurrentField.SetValue(null, null);

            BoosterInventoryRuntime.Configure(new TestBoosterInventory(count: 1, unlocked: true));
            try
            {
                InvokeNonPublicMethod(hammerButton, "OnEnable");
                InvokeNonPublicMethod(rocketButton, "OnEnable");
                InvokeNonPublicMethod(freezeButton, "OnEnable");
                BoosterFirstUseTutorialRuntime.RegisterButton(hammerButton);
                BoosterFirstUseTutorialRuntime.RegisterButton(rocketButton);
                BoosterFirstUseTutorialRuntime.RegisterButton(freezeButton);

                board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                    grid,
                    new List<PieceModel> { upperModel, shredderPathModel },
                    new List<LevelBoardSnapshotIssue>()));

                IdleHintCoordinator coordinator = GetCoordinator(board);
                coordinator.Tick(board, config, 12.5f);

                Assert.That(coordinator.IsHintActive, Is.True);
                Assert.That(shredderPathPiece.IsIdleHintHighlighted, Is.True);
                Assert.That(upperPiece.IsIdleHintHighlighted, Is.False);
                Assert.That(hammerButton.IsIdleHintHighlighted, Is.True);
                Assert.That(rocketButton.IsIdleHintHighlighted, Is.True);
                Assert.That(freezeButton.IsIdleHintHighlighted, Is.False, "FreezeTimer is not interactable before first move.");
                Assert.That(coordinator.HighlightedButtons.Count, Is.EqualTo(2));

                // Starting gameplay immediately clears and disarms idle hints for the rest of the run.
                board.StartTimer();
                coordinator.Tick(board, config, 20f);
                Assert.That(coordinator.Phase, Is.EqualTo(IdleHintCoordinator.IdleHintPhase.Disarmed));
                Assert.That(shredderPathPiece.IsIdleHintHighlighted, Is.False);
                Assert.That(hammerButton.IsIdleHintHighlighted, Is.False);
                Assert.That(rocketButton.IsIdleHintHighlighted, Is.False);
                Assert.That(freezeButton.IsIdleHintHighlighted, Is.False);
            }
            finally
            {
                InvokeNonPublicMethod(hammerButton, "OnDisable");
                InvokeNonPublicMethod(rocketButton, "OnDisable");
                InvokeNonPublicMethod(freezeButton, "OnDisable");
                registeredButtons.Clear();
                registeredButtons.AddRange(savedButtons);
                tutorialCurrentField.SetValue(null, savedTutorial);
                BoosterInventoryRuntime.Configure(new PlayerPrefsBoosterInventory());
            }
        }

        private sealed class TestBoosterInventory : IPlayerBoosterInventory
        {
            private readonly int count;
            private readonly bool unlocked;

            public TestBoosterInventory(int count, bool unlocked)
            {
                this.count = count;
                this.unlocked = unlocked;
            }

            public event Action<BoosterRewardType, int> CountChanged
            {
                add { }
                remove { }
            }

            public int GetCount(BoosterRewardType boosterType) => count;
            public bool IsUnlocked(BoosterRewardType boosterType) => unlocked;
            public void Grant(BoosterRewardType boosterType, int amount) { }
            public bool TryConsume(BoosterRewardType boosterType) => count > 0;
        }
    }
}
