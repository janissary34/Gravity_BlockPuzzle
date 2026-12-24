using System.Collections.Generic;
using System.Reflection;
using GravityPuzzle;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class JointSpringPresenterTests
{
    [Test]
    public void ResolveRequiredSpringCapacity_ReturnsTwoSpringsPerNonNullJoint()
    {
        Assert.That(JointSpringPresenter.ResolveRequiredSpringCapacity(null), Is.EqualTo(0));

        var level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
        try
        {
            level.joints = new List<JointDefinition>
            {
                new JointDefinition { jointId = "a" },
                null,
                new JointDefinition { jointId = "b" }
            };

            Assert.That(JointSpringPresenter.ResolveRequiredSpringCapacity(level), Is.EqualTo(4));
        }
        finally
        {
            Object.DestroyImmediate(level);
        }
    }

    [Test]
    public void Level69_RequiredSpringCapacityExceedsLegacyFloorOfSixteen()
    {
        var level69 = AssetDatabase.LoadAssetAtPath<GravityLevelDefinition>(
            AssetDatabase.GUIDToAssetPath("e7887b33638c2478787652f97a9f39e0")); // campaign level formerly named Level69
        Assert.That(level69, Is.Not.Null);
        Assert.That(JointSpringPresenter.ResolveRequiredSpringCapacity(level69), Is.EqualTo(level69.joints.Count * 2));
        Assert.That(JointSpringPresenter.ResolveRequiredSpringCapacity(level69), Is.GreaterThan(16));
    }

    [Test]
    public void Configure_ScalesPoolBeyondDefaultPrewarmCapacityForDenseLevels()
    {
        var springPrefab = AssetDatabase.LoadAssetAtPath<JointSpringView>("Assets/MainPrefabs/JointSpringView.prefab");
        Assert.That(springPrefab, Is.Not.Null);

        var root = new GameObject("SpringPresenterTestRoot");
        root.SetActive(false);
        var level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
        level.boardColumns = 9;
        level.boardRows = 13;
        level.subdivisions = 4;
        try
        {
            var board = root.AddComponent<PrototypeBoard>();
            var presenter = root.AddComponent<JointSpringPresenter>();
            SetPrivateField(presenter, "springPrefab", springPrefab);

            const int jointCount = 12;
            var pieceIds = new List<int>(jointCount + 1);
            var initialJoints = new List<PieceJointGraph.Joint>(jointCount);
            var definitions = new List<PieceDefinition>(jointCount + 1);
            var snapshotPieces = new List<PieceModel>(jointCount + 1);
            var originCell = new GridCoordinate(0, 0);

            for (int i = 0; i <= jointCount; i++)
            {
                pieceIds.Add(i);
                var def = new PieceDefinition
                {
                    pieceId = $"p{i}",
                    origin = new Vector2Int(0, i * 4),
                    cells = new List<PieceCellDefinition>
                    {
                        new PieceCellDefinition(new Vector2Int(0, 0), PieceCellType.Block)
                    }
                };
                definitions.Add(def);
                snapshotPieces.Add(new PieceModel(
                    i,
                    new GridCoordinate(0, i * 4),
                    originCell,
                    new List<GridCoordinate> { originCell }));
            }

            level.pieces = definitions;
            level.joints = new List<JointDefinition>(jointCount);
            for (int i = 0; i < jointCount; i++)
            {
                level.joints.Add(new JointDefinition
                {
                    jointId = $"j{i}",
                    endpointA = new JointEndpointDefinition { pieceId = $"p{i}" },
                    endpointB = new JointEndpointDefinition { pieceId = $"p{i + 1}" }
                });
                initialJoints.Add(new PieceJointGraph.Joint(
                    i,
                    i,
                    i + 1,
                    originCell,
                    originCell));
            }

            var grid = new GravityBoardGrid(36, (jointCount + 1) * 4);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(grid, snapshotPieces, new List<LevelBoardSnapshotIssue>()));

            var graph = new PieceJointGraph();
            presenter.Configure(board, graph, level, root.transform);
            graph.Configure(pieceIds, initialJoints);

            var activeViews = (Dictionary<int, JointSpringView>)typeof(JointSpringPresenter)
                .GetField("activeSpringViews", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(presenter);

            Assert.That(activeViews.Count, Is.EqualTo(jointCount * 2));
        }
        finally
        {
            JointSpringPool.ResetPool();
            foreach (var p in root.GetComponentsInChildren<PuzzlePiece>(true))
                InvokeLifecycle(p, "OnDisable");
            foreach (var b in root.GetComponentsInChildren<PrototypeBoard>(true))
                InvokeLifecycle(b, "OnDisable");
            Object.DestroyImmediate(level);
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void ReleaseSprings_SnapsOnlyTheCarriedPiecesSpringsAndSurvivesJointRemoval()
    {
        var springPrefab = AssetDatabase.LoadAssetAtPath<JointSpringView>("Assets/MainPrefabs/JointSpringView.prefab");
        var root = new GameObject("RocketSpringReleaseTestRoot");
        var level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
        level.boardColumns = 4;
        level.boardRows = 4;
        level.subdivisions = 4;
        try
        {
            var board = root.AddComponent<PrototypeBoard>();
            var presenter = root.AddComponent<JointSpringPresenter>();
            SetPrivateField(presenter, "springPrefab", springPrefab);

            var origin = new GridCoordinate(0, 0);
            var models = new List<PieceModel>();
            PuzzlePiece carried = null;
            for (int id = 0; id < 3; id++)
            {
                var go = new GameObject($"Piece_{id}");
                go.transform.SetParent(root.transform, false);
                go.transform.position = new Vector3(id, 0f, 0f);
                var piece = go.AddComponent<PuzzlePiece>();
                InvokeLifecycle(piece, "Awake");
                InvokeLifecycle(piece, "OnEnable");
                piece.ConfigureSourcePieceId(id);
                carried = carried != null ? carried : piece;
                models.Add(new PieceModel(id, new GridCoordinate(id * 4, 0), origin, new List<GridCoordinate> { origin }));
            }

            board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                new GravityBoardGrid(16, 16), models, new List<LevelBoardSnapshotIssue>()));
            var graph = new PieceJointGraph();
            presenter.Configure(board, graph, level, root.transform);
            graph.Configure(new[] { 0, 1, 2 }, new[]
            {
                new PieceJointGraph.Joint(0, 0, 1, origin, origin),
                new PieceJointGraph.Joint(1, 1, 2, origin, origin)
            });

            var active = GetPresenterField<Dictionary<int, JointSpringView>>(presenter, "activeSpringViews");
            var releasing = GetPresenterField<List<JointSpringView>>(presenter, "releasingSprings");
            Assert.That(active.Count, Is.EqualTo(4));
            JointSpringView carriedSpring = active[0];
            JointSpringView otherSpring = active[2];
            int otherOrder = otherSpring.GetComponent<SpriteRenderer>().sortingOrder;

            presenter.SetSpringSortingOrder(carried, 29999);
            Assert.That(carriedSpring.GetComponent<SpriteRenderer>().sortingOrder, Is.EqualTo(29999));
            Assert.That(otherSpring.GetComponent<SpriteRenderer>().sortingOrder, Is.EqualTo(otherOrder));

            presenter.ReleaseSprings(carried, null);
            graph.RemoveJointsForMember(0);

            Assert.That(releasing, Has.Count.EqualTo(2));
            Assert.That(releasing, Has.Member(carriedSpring));
            Assert.That(carriedSpring.GetComponent<SpriteRenderer>().enabled, Is.True);
            Assert.That(carriedSpring.transform.parent, Is.EqualTo(root.transform), "A snapped spring must not ride along.");
            Assert.That(active.Keys, Is.EquivalentTo(new[] { 2, 3 }), "The other joint keeps its springs.");
        }
        finally
        {
            InvokeLifecycle(root.GetComponent<JointSpringPresenter>(), "ClearAll");
            JointSpringPool.ResetPool();
            foreach (var p in root.GetComponentsInChildren<PuzzlePiece>(true))
                InvokeLifecycle(p, "OnDisable");
            foreach (var b in root.GetComponentsInChildren<PrototypeBoard>(true))
                InvokeLifecycle(b, "OnDisable");
            Object.DestroyImmediate(level);
            Object.DestroyImmediate(root);
        }
    }

    private static T GetPresenterField<T>(JointSpringPresenter presenter, string fieldName)
    {
        return (T)typeof(JointSpringPresenter)
            .GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(presenter);
    }

    private static void InvokeLifecycle(Component target, string methodName)
    {
        if (target == null)
            return;
        target.GetType()
            .GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?.Invoke(target, null);
    }

    [Test]
    public void VerticalSpring_UsesVerticalSpriteWhenAuthored_ResetsOnPoolReuse_AndFallsBackWhenStudsMissing()
    {
        var springPrefab = AssetDatabase.LoadAssetAtPath<JointSpringView>("Assets/MainPrefabs/JointSpringView.prefab");
        Assert.That(springPrefab, Is.Not.Null);

        var root = new GameObject("VerticalSpringTestRoot");
        var level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
        level.boardColumns = 4;
        level.boardRows = 4;
        level.subdivisions = 4;

        var tex = new Texture2D(100, 100);
        var blockSprite = Sprite.Create(tex, new Rect(0, 0, 100, 100), Vector2.one * .5f, 100f);
        var horizSprite = Sprite.Create(tex, new Rect(0, 0, 100, 50), Vector2.one * .5f, 100f);
        var vertSprite = Sprite.Create(tex, new Rect(0, 0, 50, 100), Vector2.one * .5f, 100f);
        var anchorConfig = ScriptableObject.CreateInstance<JointAnchorConfig>();

        try
        {
            var so = new SerializedObject(anchorConfig);
            so.FindProperty("springSprite").objectReferenceValue = horizSprite;
            so.FindProperty("springEndA").vector2Value = new Vector2(.2f, .7f);
            so.FindProperty("springEndB").vector2Value = new Vector2(.8f, .7f);
            so.FindProperty("springEndsAuthored").boolValue = true;
            so.FindProperty("verticalSpringSprite").objectReferenceValue = vertSprite;
            so.FindProperty("verticalSpringEndA").vector2Value = new Vector2(.25f, .15f);
            so.FindProperty("verticalSpringEndB").vector2Value = new Vector2(.25f, .85f);
            so.FindProperty("verticalSpringEndsAuthored").boolValue = true;
            var layouts = so.FindProperty("layouts");
            layouts.InsertArrayElementAtIndex(0);
            var layout = layouts.GetArrayElementAtIndex(0);
            layout.FindPropertyRelative("sprite").objectReferenceValue = blockSprite;
            var studs = layout.FindPropertyRelative("studs");
            Vector2[] blockStuds =
            {
                new Vector2(.25f, .75f), new Vector2(.75f, .75f),
                new Vector2(.25f, .25f), new Vector2(.75f, .25f)
            };
            for (int i = 0; i < blockStuds.Length; i++)
            {
                studs.InsertArrayElementAtIndex(i);
                studs.GetArrayElementAtIndex(i).vector2Value = blockStuds[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            var board = root.AddComponent<PrototypeBoard>();
            var presenter = root.AddComponent<JointSpringPresenter>();
            SetPrivateField(presenter, "springPrefab", springPrefab);
            SetPrivateField(presenter, "springSprite", horizSprite);
            SetPrivateField(presenter, "anchorConfig", anchorConfig);

            PuzzlePiece CreateTestPiece(int id, Vector3 worldPos)
            {
                var go = new GameObject($"TestPiece_{id}");
                go.transform.SetParent(root.transform, false);
                go.transform.position = worldPos;
                var piece = go.AddComponent<PuzzlePiece>();
                InvokeLifecycle(piece, "Awake");
                InvokeLifecycle(piece, "OnEnable");
                piece.ConfigureSourcePieceId(id);
                var visualGo = new GameObject("Whole");
                visualGo.transform.SetParent(go.transform, false);
                visualGo.transform.localPosition = new Vector3(.5f, .5f, 0f);
                var sr = visualGo.AddComponent<SpriteRenderer>();
                sr.sprite = blockSprite;
                SetPrivateField(piece, "wholePieceRenderer", sr);
                return piece;
            }

            PuzzlePiece piece0 = CreateTestPiece(0, new Vector3(0f, 0f, 0f));
            PuzzlePiece piece1 = CreateTestPiece(1, new Vector3(0f, 1f, 0f));
            PuzzlePiece piece2 = CreateTestPiece(2, new Vector3(1f, 0f, 0f));

            var origin = new GridCoordinate(0, 0);
            var snapshotPieces = new List<PieceModel>
            {
                new PieceModel(0, new GridCoordinate(0, 0), origin, new List<GridCoordinate> { origin }),
                new PieceModel(1, new GridCoordinate(0, 4), origin, new List<GridCoordinate> { origin }),
                new PieceModel(2, new GridCoordinate(4, 0), origin, new List<GridCoordinate> { origin })
            };
            level.pieces = new List<PieceDefinition>
            {
                new PieceDefinition { pieceId = "p0", origin = new Vector2Int(0, 0), cells = new List<PieceCellDefinition> { new PieceCellDefinition(Vector2Int.zero, PieceCellType.Block) } },
                new PieceDefinition { pieceId = "p1", origin = new Vector2Int(0, 4), cells = new List<PieceCellDefinition> { new PieceCellDefinition(Vector2Int.zero, PieceCellType.Block) } },
                new PieceDefinition { pieceId = "p2", origin = new Vector2Int(4, 0), cells = new List<PieceCellDefinition> { new PieceCellDefinition(Vector2Int.zero, PieceCellType.Block) } }
            };
            level.joints = new List<JointDefinition>
            {
                new JointDefinition { jointId = "j0", endpointA = new JointEndpointDefinition { pieceId = "p0" }, endpointB = new JointEndpointDefinition { pieceId = "p1" } }
            };

            var grid = new GravityBoardGrid(16, 16);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(grid, snapshotPieces, new List<LevelBoardSnapshotIssue>()));

            var graph = new PieceJointGraph();
            presenter.Configure(board, graph, level, root.transform);
            graph.Configure(new[] { 0, 1, 2 }, new[] { new PieceJointGraph.Joint(0, 0, 1, origin, origin) });

            var activeViews = (Dictionary<int, JointSpringView>)typeof(JointSpringPresenter)
                .GetField("activeSpringViews", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(presenter);
            Assert.That(activeViews.Count, Is.EqualTo(2));
            var pooledViews = new List<JointSpringView>(activeViews.Values);
            Sprite prefabDefaultSprite = springPrefab.GetComponentInChildren<SpriteRenderer>().sprite;
            foreach (var view in pooledViews)
            {
                var sr = view.GetComponentInChildren<SpriteRenderer>();
                Assert.That(sr.sprite, Is.EqualTo(vertSprite));
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(0f, view.transform.eulerAngles.z)), Is.LessThan(5f));
            }

            // Despawn to pool and verify SpriteRenderer.sprite resets to the prefab default.
            graph.Configure(new[] { 0, 1, 2 }, System.Array.Empty<PieceJointGraph.Joint>());
            Assert.That(activeViews.Count, Is.EqualTo(0));
            foreach (var view in pooledViews)
            {
                Assert.That(view.GetComponentInChildren<SpriteRenderer>().sprite, Is.EqualTo(prefabDefaultSprite));
            }

            // Respawn from pool for a horizontal joint; views must use horizSprite.
            graph.Configure(new[] { 0, 1, 2 }, new[] { new PieceJointGraph.Joint(0, 0, 2, origin, origin) });
            Assert.That(activeViews.Count, Is.EqualTo(2));
            foreach (var view in activeViews.Values)
            {
                var sr = view.GetComponentInChildren<SpriteRenderer>();
                Assert.That(sr.sprite, Is.EqualTo(horizSprite));
            }

            // Tier 1 -> Tier 2 fallback: vertical joint with valid studs but unauthored vertical ends uses horizSprite.
            so.FindProperty("verticalSpringEndsAuthored").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            graph.Configure(new[] { 0, 1, 2 }, new[] { new PieceJointGraph.Joint(0, 0, 1, origin, origin) });
            Assert.That(activeViews.Count, Is.EqualTo(2));
            foreach (var view in activeViews.Values)
            {
                var sr = view.GetComponentInChildren<SpriteRenderer>();
                Assert.That(sr.sprite, Is.EqualTo(horizSprite));
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(90f, view.transform.eulerAngles.z)), Is.LessThan(5f));
            }

            // Tier 3 fallback: missing stud anchors on vertical joint still uses horizSprite in legacy placement.
            so.FindProperty("verticalSpringEndsAuthored").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            piece1.WholePieceVisual.sprite = null;
            graph.Configure(new[] { 0, 1, 2 }, new[] { new PieceJointGraph.Joint(0, 0, 1, origin, origin) });
            Assert.That(activeViews.Count, Is.EqualTo(2));
            foreach (var view in activeViews.Values)
            {
                var sr = view.GetComponentInChildren<SpriteRenderer>();
                Assert.That(sr.sprite, Is.EqualTo(horizSprite));
            }
        }
        finally
        {
            JointSpringPool.ResetPool();
            foreach (var p in root.GetComponentsInChildren<PuzzlePiece>(true))
                InvokeLifecycle(p, "OnDisable");
            foreach (var b in root.GetComponentsInChildren<PrototypeBoard>(true))
                InvokeLifecycle(b, "OnDisable");
            Object.DestroyImmediate(anchorConfig);
            Object.DestroyImmediate(vertSprite);
            Object.DestroyImmediate(horizSprite);
            Object.DestroyImmediate(blockSprite);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(level);
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void TiledStraightSprite_ResolvesAuthoredStudAnchors()
    {
        var anchorConfig = AssetDatabase.LoadAssetAtPath<JointAnchorConfig>("Assets/Config/Presentation/JointAnchorConfig.asset");
        var sprite3x1 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/BrickBlock_3x1_Generated.png");
        Assert.That(anchorConfig, Is.Not.Null);
        Assert.That(sprite3x1, Is.Not.Null);

        var springPrefab = AssetDatabase.LoadAssetAtPath<JointSpringView>("Assets/MainPrefabs/JointSpringView.prefab");
        var horizSpringSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Features_Sprites.png");
        var root = new GameObject("TiledSpringTestRoot");
        var level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
        level.boardColumns = 6;
        level.boardRows = 6;
        level.subdivisions = 4;

        try
        {
            var board = root.AddComponent<PrototypeBoard>();
            var presenter = root.AddComponent<JointSpringPresenter>();
            SetPrivateField(presenter, "springPrefab", springPrefab);
            SetPrivateField(presenter, "anchorConfig", anchorConfig);

            var horizSpringField = typeof(JointAnchorConfig).GetField("springSprite", BindingFlags.Instance | BindingFlags.NonPublic);
            Sprite authoredSpringSprite = (Sprite)horizSpringField.GetValue(anchorConfig);
            SetPrivateField(presenter, "springSprite", authoredSpringSprite != null ? authoredSpringSprite : horizSpringSprite);

            float moduleScale = 1f / sprite3x1.bounds.size.y;
            var p0Go = new GameObject("Piece0");
            p0Go.transform.SetParent(root.transform, false);
            var piece0 = p0Go.AddComponent<PuzzlePiece>();
            InvokeLifecycle(piece0, "Awake");
            InvokeLifecycle(piece0, "OnEnable");
            piece0.ConfigureSourcePieceId(0);
            var vis0 = new GameObject("Visual0");
            vis0.transform.SetParent(p0Go.transform, false);
            vis0.transform.localPosition = new Vector3(2f, .5f, 0f);
            vis0.transform.localScale = new Vector3(moduleScale, moduleScale, 1f);
            var sr0 = vis0.AddComponent<SpriteRenderer>();
            sr0.sprite = sprite3x1;
            sr0.drawMode = SpriteDrawMode.Tiled;
            sr0.size = new Vector2(4f / moduleScale, 1f / moduleScale);
            typeof(PuzzlePiece).GetField("wholePieceRenderer", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(piece0, sr0);

            var p1Go = new GameObject("Piece1");
            p1Go.transform.SetParent(root.transform, false);
            p1Go.transform.position = new Vector3(0f, 1f, 0f);
            var piece1 = p1Go.AddComponent<PuzzlePiece>();
            InvokeLifecycle(piece1, "Awake");
            InvokeLifecycle(piece1, "OnEnable");
            piece1.ConfigureSourcePieceId(1);
            var vis1 = new GameObject("Visual1");
            vis1.transform.SetParent(p1Go.transform, false);
            vis1.transform.localPosition = new Vector3(2f, .5f, 0f);
            vis1.transform.localScale = new Vector3(moduleScale, moduleScale, 1f);
            var sr1 = vis1.AddComponent<SpriteRenderer>();
            sr1.sprite = sprite3x1;
            sr1.drawMode = SpriteDrawMode.Tiled;
            sr1.size = new Vector2(4f / moduleScale, 1f / moduleScale);
            typeof(PuzzlePiece).GetField("wholePieceRenderer", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(piece1, sr1);

            var origin = new GridCoordinate(0, 0);
            var model0 = new PieceModel(0, new GridCoordinate(0, 0), origin, new List<GridCoordinate> { origin });
            var model1 = new PieceModel(1, new GridCoordinate(0, 4), origin, new List<GridCoordinate> { origin });
            var grid = new GravityBoardGrid(24, 24);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(grid, new List<PieceModel> { model0, model1 }, new List<LevelBoardSnapshotIssue>()));

            var graph = new PieceJointGraph();
            presenter.Configure(board, graph, level, root.transform);
            var joint = new PieceJointGraph.Joint(0, 0, 1, origin, origin);
            var calculateGeometry = typeof(JointSpringPresenter).GetMethod("CalculateJointGeometry", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(calculateGeometry, Is.Not.Null);
            object[] args = { joint, null, null, null, null, null, null, null, null, null, null };
            bool ok = (bool)calculateGeometry.Invoke(presenter, args);
            Assert.That(ok, Is.True);
            string status = (string)args[10];
            Assert.That(status, Does.StartWith("authored"));
        }
        finally
        {
            JointSpringPool.ResetPool();
            foreach (var p in root.GetComponentsInChildren<PuzzlePiece>(true))
                InvokeLifecycle(p, "OnDisable");
            foreach (var b in root.GetComponentsInChildren<PrototypeBoard>(true))
                InvokeLifecycle(b, "OnDisable");
            Object.DestroyImmediate(level);
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void AxisAlignedFit_MisalignedStudsAndTiltedSpriteAnchorsRemainLevel()
    {
        var springPrefab = AssetDatabase.LoadAssetAtPath<JointSpringView>("Assets/MainPrefabs/JointSpringView.prefab");
        Assert.That(springPrefab, Is.Not.Null);

        var root = new GameObject("AxisAlignedSpringTestRoot");
        var level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
        level.boardColumns = 4;
        level.boardRows = 4;
        level.subdivisions = 4;

        var tex = new Texture2D(100, 100);
        var leftBlockSprite = Sprite.Create(tex, new Rect(0, 0, 100, 100), Vector2.one * .5f, 100f);
        var rightBlockSprite = Sprite.Create(tex, new Rect(0, 0, 100, 100), Vector2.one * .5f, 100f);
        var topBlockSprite = Sprite.Create(tex, new Rect(0, 0, 100, 100), Vector2.one * .5f, 100f);
        var horizSprite = Sprite.Create(tex, new Rect(0, 0, 100, 50), Vector2.one * .5f, 100f);
        var vertSprite = Sprite.Create(tex, new Rect(0, 0, 50, 100), Vector2.one * .5f, 100f);
        var anchorConfig = ScriptableObject.CreateInstance<JointAnchorConfig>();

        try
        {
            var so = new SerializedObject(anchorConfig);
            so.FindProperty("springSprite").objectReferenceValue = horizSprite;
            so.FindProperty("springEndA").vector2Value = new Vector2(.2f, .64f);
            so.FindProperty("springEndB").vector2Value = new Vector2(.8f, .72f);
            so.FindProperty("springEndsAuthored").boolValue = true;
            so.FindProperty("verticalSpringSprite").objectReferenceValue = vertSprite;
            so.FindProperty("verticalSpringEndA").vector2Value = new Vector2(.14f, .15f);
            so.FindProperty("verticalSpringEndB").vector2Value = new Vector2(.22f, .86f);
            so.FindProperty("verticalSpringEndsAuthored").boolValue = true;

            var layouts = so.FindProperty("layouts");
            AddStudLayout(layouts, 0, leftBlockSprite, new[]
            {
                new Vector2(.24f, .86f), new Vector2(.72f, .86f),
                new Vector2(.24f, .40f), new Vector2(.72f, .40f)
            });
            AddStudLayout(layouts, 1, rightBlockSprite, new[]
            {
                new Vector2(.27f, .72f), new Vector2(.73f, .72f),
                new Vector2(.27f, .31f), new Vector2(.73f, .31f)
            });
            AddStudLayout(layouts, 2, topBlockSprite, new[]
            {
                new Vector2(.34f, .77f), new Vector2(.81f, .77f),
                new Vector2(.34f, .34f), new Vector2(.81f, .34f)
            });
            so.ApplyModifiedPropertiesWithoutUndo();

            var board = root.AddComponent<PrototypeBoard>();
            var presenter = root.AddComponent<JointSpringPresenter>();
            SetPrivateField(presenter, "springPrefab", springPrefab);
            SetPrivateField(presenter, "springSprite", horizSprite);
            SetPrivateField(presenter, "anchorConfig", anchorConfig);

            PuzzlePiece CreatePiece(int id, Vector3 worldPos, Sprite sprite)
            {
                var go = new GameObject($"Piece_{id}");
                go.transform.SetParent(root.transform, false);
                go.transform.position = worldPos;
                var piece = go.AddComponent<PuzzlePiece>();
                InvokeLifecycle(piece, "Awake");
                InvokeLifecycle(piece, "OnEnable");
                piece.ConfigureSourcePieceId(id);
                var vis = new GameObject("Whole");
                vis.transform.SetParent(go.transform, false);
                vis.transform.localPosition = new Vector3(.5f, .5f, 0f);
                var sr = vis.AddComponent<SpriteRenderer>();
                sr.sprite = sprite;
                SetPrivateField(piece, "wholePieceRenderer", sr);
                return piece;
            }

            CreatePiece(0, new Vector3(0f, 0f, 0f), leftBlockSprite);
            CreatePiece(1, new Vector3(1f, 0f, 0f), rightBlockSprite);
            CreatePiece(2, new Vector3(0f, 1f, 0f), topBlockSprite);

            var origin = new GridCoordinate(0, 0);
            var snapshotPieces = new List<PieceModel>
            {
                new PieceModel(0, new GridCoordinate(0, 0), origin, new List<GridCoordinate> { origin }),
                new PieceModel(1, new GridCoordinate(4, 0), origin, new List<GridCoordinate> { origin }),
                new PieceModel(2, new GridCoordinate(0, 4), origin, new List<GridCoordinate> { origin })
            };
            var grid = new GravityBoardGrid(16, 16);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(grid, snapshotPieces, new List<LevelBoardSnapshotIssue>()));

            var graph = new PieceJointGraph();
            presenter.Configure(board, graph, level, root.transform);
            graph.Configure(
                new[] { 0, 1, 2 },
                new[]
                {
                    new PieceJointGraph.Joint(0, 0, 1, origin, origin),
                    new PieceJointGraph.Joint(1, 0, 2, origin, origin)
                });

            var activeViews = (Dictionary<int, JointSpringView>)typeof(JointSpringPresenter)
                .GetField("activeSpringViews", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(presenter);
            Assert.That(activeViews.Count, Is.EqualTo(4));

            foreach (var kvp in activeViews)
            {
                JointSpringView view = kvp.Value;
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(0f, view.transform.eulerAngles.z)), Is.LessThan(.01f), $"Key {kvp.Key} should stay axis-aligned.");
            }
        }
        finally
        {
            JointSpringPool.ResetPool();
            foreach (var p in root.GetComponentsInChildren<PuzzlePiece>(true))
                InvokeLifecycle(p, "OnDisable");
            foreach (var b in root.GetComponentsInChildren<PrototypeBoard>(true))
                InvokeLifecycle(b, "OnDisable");
            Object.DestroyImmediate(anchorConfig);
            Object.DestroyImmediate(vertSprite);
            Object.DestroyImmediate(horizSprite);
            Object.DestroyImmediate(topBlockSprite);
            Object.DestroyImmediate(rightBlockSprite);
            Object.DestroyImmediate(leftBlockSprite);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(level);
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void ReconcileDuringZeroScaleEntranceOrLift_UsesRestingPieceSpaceAndFollowsPresentationRoot()
    {
        var springPrefab = AssetDatabase.LoadAssetAtPath<JointSpringView>("Assets/MainPrefabs/JointSpringView.prefab");
        var liftConfig = AssetDatabase.LoadAssetAtPath<PieceLiftPresentationConfig>("Assets/Config/Presentation/PieceLiftPresentationConfig.asset");
        Assert.That(springPrefab, Is.Not.Null);
        Assert.That(liftConfig, Is.Not.Null);

        var root = new GameObject("LiftSyncSpringTestRoot");
        var level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
        level.boardColumns = 4;
        level.boardRows = 4;
        level.subdivisions = 4;

        var tex = new Texture2D(100, 100);
        var blockSprite = Sprite.Create(tex, new Rect(0, 0, 100, 100), Vector2.one * .5f, 100f);
        var horizSprite = Sprite.Create(tex, new Rect(0, 0, 100, 50), Vector2.one * .5f, 100f);
        var anchorConfig = ScriptableObject.CreateInstance<JointAnchorConfig>();

        try
        {
            var so = new SerializedObject(anchorConfig);
            so.FindProperty("springSprite").objectReferenceValue = horizSprite;
            so.FindProperty("springEndA").vector2Value = new Vector2(.2f, .7f);
            so.FindProperty("springEndB").vector2Value = new Vector2(.8f, .7f);
            so.FindProperty("springEndsAuthored").boolValue = true;
            var layouts = so.FindProperty("layouts");
            AddStudLayout(layouts, 0, blockSprite, new[]
            {
                new Vector2(.25f, .75f), new Vector2(.75f, .75f),
                new Vector2(.25f, .25f), new Vector2(.75f, .25f)
            });
            so.ApplyModifiedPropertiesWithoutUndo();

            var board = root.AddComponent<PrototypeBoard>();
            var presenter = root.AddComponent<JointSpringPresenter>();
            SetPrivateField(presenter, "springPrefab", springPrefab);
            SetPrivateField(presenter, "springSprite", horizSprite);
            SetPrivateField(presenter, "anchorConfig", anchorConfig);

            PuzzlePiece CreateLiftablePiece(int id, Vector3 worldPos, out Transform visualRoot, out PieceLiftView liftView)
            {
                var go = new GameObject($"LiftPiece_{id}");
                go.transform.SetParent(root.transform, false);
                go.transform.position = worldPos;
                var vr = new GameObject("Visual Root");
                vr.transform.SetParent(go.transform, false);
                visualRoot = vr.transform;

                liftView = go.AddComponent<PieceLiftView>();
                SetPrivateField(liftView, "config", liftConfig);
                SetPrivateField(liftView, "visualRoot", visualRoot);
                InvokeLifecycle(liftView, "Awake");

                var piece = go.AddComponent<PuzzlePiece>();
                SetPrivateField(piece, "liftView", liftView);
                InvokeLifecycle(piece, "Awake");
                InvokeLifecycle(piece, "OnEnable");
                piece.ConfigureSourcePieceId(id);

                var vis = new GameObject("Whole");
                vis.transform.SetParent(visualRoot, false);
                vis.transform.localPosition = new Vector3(.5f, .5f, 0f);
                var sr = vis.AddComponent<SpriteRenderer>();
                sr.sprite = blockSprite;
                SetPrivateField(piece, "wholePieceRenderer", sr);
                return piece;
            }

            PuzzlePiece piece0 = CreateLiftablePiece(0, new Vector3(0f, 0f, 0f), out Transform vr0, out PieceLiftView lift0);
            PuzzlePiece piece1 = CreateLiftablePiece(1, new Vector3(1f, 0f, 0f), out Transform vr1, out PieceLiftView lift1);

            var origin = new GridCoordinate(0, 0);
            var snapshotPieces = new List<PieceModel>
            {
                new PieceModel(0, new GridCoordinate(0, 0), origin, new List<GridCoordinate> { origin }),
                new PieceModel(1, new GridCoordinate(4, 0), origin, new List<GridCoordinate> { origin })
            };
            var grid = new GravityBoardGrid(16, 16);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(grid, snapshotPieces, new List<LevelBoardSnapshotIssue>()));

            var graph = new PieceJointGraph();
            presenter.Configure(board, graph, level, root.transform);
            graph.Configure(new[] { 0, 1 }, new[] { new PieceJointGraph.Joint(0, 0, 1, origin, origin) });

            var activeViews = (Dictionary<int, JointSpringView>)typeof(JointSpringPresenter)
                .GetField("activeSpringViews", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(presenter);
            Assert.That(activeViews.Count, Is.EqualTo(2));
            JointSpringView sampleView = activeViews[0];
            float restingLocalScale = sampleView.transform.localScale.x;
            Vector3 restingWorldPos = sampleView.transform.position;

            Assert.That(sampleView.transform.parent, Is.EqualTo(vr0));

            // Simulate Frame 1 LateUpdate refit while VisualRoot is at 0 start scale during level entrance.
            vr0.localScale = Vector3.zero;
            vr1.localScale = Vector3.zero;
            presenter.ReconcileSpringViews();
            Assert.That(sampleView.transform.localScale.x, Is.EqualTo(restingLocalScale).Within(.001f));
            Assert.That(sampleView.transform.localPosition.x, Is.EqualTo(restingWorldPos.x).Within(.001f));

            // Simulate group lift (1.06x around groupBounds.center = (1, 0.5)).
            vr0.localScale = new Vector3(1.06f, 1.06f, 1f);
            vr0.localPosition = new Vector3(1f * (1f - 1.06f), .5f * (1f - 1.06f), 0f);
            vr1.localScale = new Vector3(1.06f, 1.06f, 1f);
            vr1.localPosition = new Vector3(0f, .5f * (1f - 1.06f), 0f);

            // Spring must scale and shift with VisualRoot automatically.
            Assert.That(sampleView.transform.lossyScale.x, Is.EqualTo(restingLocalScale * 1.06f).Within(.001f));
            float expectedLiftedY = .5f + (restingWorldPos.y - .5f) * 1.06f;
            Assert.That(sampleView.transform.position.y, Is.EqualTo(expectedLiftedY).Within(.001f));

            // Reconcile while lifted must still compute resting local pose (never double-scaling by 1.06^2).
            presenter.ReconcileSpringViews();
            Assert.That(sampleView.transform.localScale.x, Is.EqualTo(restingLocalScale).Within(.001f));
            Assert.That(sampleView.transform.lossyScale.x, Is.EqualTo(restingLocalScale * 1.06f).Within(.001f));

            // Detaching for shredder must reset local scale back to restingScale on piece.transform.
            presenter.PrepareForShredder(piece0);
            Assert.That(sampleView.transform.parent, Is.EqualTo(piece0.transform));
            Assert.That(sampleView.transform.localScale.x, Is.EqualTo(restingLocalScale).Within(.001f));
        }
        finally
        {
            JointSpringPool.ResetPool();
            foreach (var p in root.GetComponentsInChildren<PuzzlePiece>(true))
                InvokeLifecycle(p, "OnDisable");
            foreach (var b in root.GetComponentsInChildren<PrototypeBoard>(true))
                InvokeLifecycle(b, "OnDisable");
            Object.DestroyImmediate(anchorConfig);
            Object.DestroyImmediate(horizSprite);
            Object.DestroyImmediate(blockSprite);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(level);
            Object.DestroyImmediate(root);
        }
    }

    private static void AddStudLayout(SerializedProperty layouts, int index, Sprite sprite, Vector2[] points)
    {
        layouts.InsertArrayElementAtIndex(index);
        var layout = layouts.GetArrayElementAtIndex(index);
        layout.FindPropertyRelative("sprite").objectReferenceValue = sprite;
        var studs = layout.FindPropertyRelative("studs");
        for (int i = 0; i < points.Length; i++)
        {
            studs.InsertArrayElementAtIndex(i);
            studs.GetArrayElementAtIndex(i).vector2Value = points[i];
        }
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, fieldName);
        field.SetValue(target, value);
    }
}
