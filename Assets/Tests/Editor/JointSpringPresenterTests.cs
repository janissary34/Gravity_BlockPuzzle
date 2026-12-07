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
            Object.DestroyImmediate(level);
            Object.DestroyImmediate(root);
        }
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
                SetPrivateField(piece, "sourcePieceId", id);
                var visualGo = new GameObject("Whole");
                visualGo.transform.SetParent(go.transform, false);
                visualGo.transform.localPosition = new Vector3(.5f, .5f, 0f);
                var sr = visualGo.AddComponent<SpriteRenderer>();
                sr.sprite = blockSprite;
                SetPrivateField(piece, "wholePieceVisual", sr);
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
            Object.DestroyImmediate(anchorConfig);
            Object.DestroyImmediate(vertSprite);
            Object.DestroyImmediate(horizSprite);
            Object.DestroyImmediate(blockSprite);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(level);
            Object.DestroyImmediate(root);
        }
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, fieldName);
        field.SetValue(target, value);
    }
}
