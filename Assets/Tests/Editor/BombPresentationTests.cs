using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using GravityPuzzle;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Gameplay.Reveal;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class BombPresentationTests
{
    [Test]
    public void BoosterForeground_RendersAboveDimmerAndRestoresAuthoredSorting()
    {
        var root = new GameObject("Booster foreground test");
        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            var visual = new GameObject("Visual").AddComponent<SpriteRenderer>();
            visual.transform.SetParent(root.transform);
            visual.sortingOrder = 7;

            piece.SetBoosterTargetingForeground(true, 102);
            Assert.That(visual.sortingOrder, Is.EqualTo(101));

            piece.SetBoosterTargetingForeground(false);
            Assert.That(visual.sortingOrder, Is.EqualTo(7));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void BoosterRewardContent_ReactivatesItsAuthoredVisualWhenShown()
    {
        GameObject contentObject = new GameObject("Reward Content");
        GameObject visualObject = new GameObject("Rocket Visual");

        try
        {
            visualObject.transform.SetParent(contentObject.transform, false);
            visualObject.AddComponent<BoosterVisualView>();
            BoosterRewardContentView content = contentObject.AddComponent<BoosterRewardContentView>();
            InvokeAwake(content);

            visualObject.SetActive(false);
            content.SetVisible(true);

            Assert.That(visualObject.activeSelf, Is.True);
        }
        finally
        {
            Object.DestroyImmediate(contentObject);
        }
    }

    [Test]
    public void IceRefresh_ClearsIceWithoutClearingBombPresentation()
    {
        var root = new GameObject("Bomb test");
        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            var slots = new GameObject("Ice Presentation Slots").transform;
            slots.SetParent(root.transform);
            var bomb = new GameObject("Bomb").AddComponent<SpriteRenderer>();
            bomb.transform.SetParent(slots);
            var ice = new GameObject("Ice").AddComponent<SpriteRenderer>();
            ice.transform.SetParent(slots);
            var counter = new GameObject("Bomb counter").AddComponent<TextMeshPro>();
            counter.transform.SetParent(root.transform);
            counter.enabled = true;

            SetField(piece, "iceSlotsRoot", slots);
            SetField(piece, "bombOverlayRenderer", bomb);
            SetField(piece, "bombCounterText", counter);
            SetField(piece, "<IsBomb>k__BackingField", true);
            GetField<List<SpriteRenderer>>(piece, "iceRenderers").Add(ice);

            piece.RefreshFreezeState(1);

            Assert.That(bomb.enabled, Is.True);
            Assert.That(counter.enabled, Is.True);
            Assert.That(counter.gameObject.activeSelf, Is.True);
            Assert.That(ice.enabled, Is.False);
            Assert.That(GetField<SpriteRenderer>(piece, "bombOverlayRenderer"), Is.SameAs(bomb));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void FreezeRefreshWhileBoxRevealHidden_SynchronizesThawedStateWithoutLeakingVisuals()
    {
        var root = new GameObject("Box Reveal Hidden Freeze Test");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);
        MeshRenderer iceCounterRenderer = null;
        Material initialIceCounterMaterial = null;
        MeshRenderer counterRenderer = null;
        Material initialCounterMaterial = null;
        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            var whole = new GameObject("Whole Piece Presentation").AddComponent<SpriteRenderer>();
            whole.transform.SetParent(root.transform, false);
            whole.enabled = true;

            var cellVisual = new GameObject("Cell 0").AddComponent<SpriteRenderer>();
            cellVisual.transform.SetParent(root.transform, false);
            cellVisual.sprite = sprite;

            var slots = new GameObject("Ice Presentation Slots").transform;
            slots.SetParent(root.transform, false);
            var ice = new GameObject("Ice").AddComponent<SpriteRenderer>();
            ice.transform.SetParent(slots, false);
            ice.enabled = true;
            var bomb = new GameObject("Bomb").AddComponent<SpriteRenderer>();
            bomb.transform.SetParent(slots, false);
            bomb.enabled = false;

            var iceCounter = new GameObject("Ice Counter Presentation").AddComponent<TextMeshPro>();
            iceCounter.transform.SetParent(root.transform, false);
            iceCounter.enabled = true;
            iceCounterRenderer = iceCounter.GetComponent<MeshRenderer>();
            initialIceCounterMaterial = iceCounterRenderer != null ? iceCounterRenderer.sharedMaterial : null;
            TextMeshPro bombCounter = AttachBombCounter(piece, root.transform, out counterRenderer, out initialCounterMaterial);
            bombCounter.enabled = false;

            InvokeAwake(piece);
            SetField(piece, "wholePieceRenderer", whole);
            SetField(piece, "wholePieceNormalSprite", sprite);
            SetField(piece, "bombOverlayRenderer", bomb);
            SetField(piece, "iceCounterText", iceCounter);
            SetField(piece, "collisionCellVisuals", new List<SpriteRenderer> { cellVisual });
            SetField(piece, "fullCollisionCellSizes", new List<Vector2> { Vector2.one });
            SetField(piece, "<IsBomb>k__BackingField", true);
            SetField(piece, "<BombTimerSeconds>k__BackingField", 10f);
            SetField(piece, "<IsFrozen>k__BackingField", true);
            SetField(piece, "frozenUntilDestroyedCount", 2);
            GetField<List<SpriteRenderer>>(piece, "iceRenderers").Add(ice);

            piece.HideBoxRevealContentVisual();
            Assert.That(whole.enabled, Is.False);
            Assert.That(ice.enabled, Is.False);
            Assert.That(bomb.enabled, Is.False);
            Assert.That(iceCounter.enabled, Is.False);
            Assert.That(bombCounter.enabled, Is.False);

            // Decrement while still frozen: counters/renderers remain hidden behind the Box.
            ExpectEditModeCounterMaterialError();
            piece.RefreshFreezeState(1);
            Assert.That(piece.IsFrozen, Is.True);
            Assert.That(whole.enabled, Is.False);
            Assert.That(ice.enabled, Is.False);
            Assert.That(iceCounter.enabled, Is.False);

            // Thaw while still hidden behind the Box: visuals stay hidden until release.
            ExpectEditModeCounterMaterialError();
            piece.RefreshFreezeState(2);
            Assert.That(piece.IsFrozen, Is.False);
            Assert.That(whole.enabled, Is.False);
            Assert.That(ice.enabled, Is.False);
            Assert.That(bomb.enabled, Is.False);
            Assert.That(iceCounter.enabled, Is.False);
            Assert.That(bombCounter.enabled, Is.False);

            // Releasing the Box lease restores the thawed bomb state without re-enabling stale ice.
            piece.RestoreBoxRevealContentVisual();
            Assert.That(whole.enabled, Is.True);
            Assert.That(ice.enabled, Is.False);
            Assert.That(iceCounter.enabled, Is.False);
            Assert.That(bomb.enabled, Is.True);
            Assert.That(bombCounter.enabled, Is.True);
            Assert.That(bombCounter.gameObject.activeSelf, Is.True);
        }
        finally
        {
            Material runtimeIceMaterial = iceCounterRenderer != null ? iceCounterRenderer.sharedMaterial : null;
            DestroyRootAndInstantiatedMaterial(root, counterRenderer, initialCounterMaterial);
            if (runtimeIceMaterial != null && runtimeIceMaterial != initialIceCounterMaterial)
                Object.DestroyImmediate(runtimeIceMaterial);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void HammerHitOnArmedBomb_DefusesWithoutRemovingItsBlock()
    {
        var root = new GameObject("Hammer bomb defuse test");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);
        MeshRenderer counterRenderer = null;
        Material initialCounterMaterial = null;

        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            InvokeAwake(piece);
            SpriteRenderer overlay = ConfigureBombPresentation(piece, root.transform, sprite, new[] { Vector2.zero });
            TextMeshPro counter = AttachBombCounter(piece, root.transform, out counterRenderer, out initialCounterMaterial);
            ExpectEditModeCounterMaterialError();
            piece.RefreshBombState();

            BoxCollider2D blockCollider = GetField<List<BoxCollider2D>>(piece, "collisionCells")[0];
            Assert.That(piece.TryRemoveCellWithHammer(blockCollider.bounds.center, out PuzzlePiece.RemovedCell result), Is.True);

            Assert.That(result.progressUnits, Is.Zero);
            Assert.That(piece.CollisionCellCount, Is.EqualTo(1));
            Assert.That(blockCollider.enabled, Is.True);
            Assert.That(piece.IsBombDefused, Is.True);
            Assert.That(overlay.enabled, Is.False);
            Assert.That(counter.enabled, Is.False);
        }
        finally
        {
            DestroyRootAndInstantiatedMaterial(root, counterRenderer, initialCounterMaterial);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void ArmedBomb_HammerVisualImpactUsesBombIconCenter()
    {
        var root = new GameObject("Hammer bomb impact point test");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);

        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            SpriteRenderer overlay = ConfigureBombPresentation(piece, root.transform, sprite, new[] { new Vector2(2f, 3f) });
            piece.RefreshBombState();

            Assert.That(piece.TryGetBombVisualImpactPoint(out Vector2 impactPoint), Is.True);
            Assert.That(impactPoint, Is.EqualTo((Vector2)overlay.bounds.center));

            SetField(piece, "<IsBombDefused>k__BackingField", true);
            Assert.That(piece.TryGetBombVisualImpactPoint(out _), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void ArmedBomb_ShredderPresentationReplacesBombIconWithVisualVoxels()
    {
        var root = new GameObject("Shredder bomb icon test");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);
        Material fragmentMaterial = new Material(Shader.Find("Sprites/Default"));

        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            InvokeAwake(piece);
            int visualSubdivisions = GetField<int>(piece, "bombShredderVoxelSubdivisions");
            SpriteRenderer overlay = ConfigureBombPresentation(
                piece,
                root.transform,
                sprite,
                new[] { Vector2.zero },
                visualSubdivisions * visualSubdivisions);
            SetField(piece, "bombDefuseSplitMaterial", fragmentMaterial);
            piece.RefreshBombState();
            piece.PrepareModularShredderSurface();

            CollectionAssert.DoesNotContain(piece.ConfiguredShredderRenderers, overlay);
            Assert.That(
                piece.ConfiguredShredderRenderers.Length,
                Is.EqualTo(1 + visualSubdivisions * visualSubdivisions));
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(fragmentMaterial);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [TestCase(true, false, true)]
    [TestCase(true, true, false)]
    [TestCase(false, false, false)]
    public void HammerTargeting_UsesWholePieceOutlineForArmedBombsOnly(
        bool isBomb,
        bool isBombDefused,
        bool expected)
    {
        var root = new GameObject("Hammer targeting policy test");
        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            SetField(piece, "<IsBomb>k__BackingField", isBomb);
            SetField(piece, "<IsBombDefused>k__BackingField", isBombDefused);

            MethodInfo method = typeof(BoosterTargetingPresentation).GetMethod(
                "UsesWholePieceHammerHighlight",
                BindingFlags.Static | BindingFlags.NonPublic);

            Assert.That(method, Is.Not.Null);
            Assert.That((bool)method.Invoke(null, new object[] { piece }), Is.EqualTo(expected));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void BombPresentation_MultiBlockPieceUsesOneBlockFootprintAtPieceCenter()
    {
        var root = new GameObject("Bomb footprint test");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);

        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            SpriteRenderer overlay = ConfigureBombPresentation(piece, root.transform, sprite, new[]
            {
                new Vector2(-.5f, -.5f),
                new Vector2(.5f, -.5f),
                new Vector2(-.5f, .5f),
                new Vector2(.5f, .5f)
            });

            piece.RefreshBombState();

            Assert.That(overlay.bounds.center.x, Is.EqualTo(root.transform.position.x).Within(.001f));
            Assert.That(overlay.bounds.center.y, Is.EqualTo(root.transform.position.y).Within(.001f));
            Assert.That(overlay.bounds.size.x, Is.EqualTo(.936f).Within(.001f));
            Assert.That(overlay.bounds.size.y, Is.EqualTo(.936f).Within(.001f));
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void BombPresentation_ConcavePieceUsesCentralOccupiedBlock()
    {
        var root = new GameObject("Concave bomb footprint test");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);

        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            SpriteRenderer overlay = ConfigureBombPresentation(piece, root.transform, sprite, new[]
            {
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(2f, 1f),
                new Vector2(3f, 1f),
                new Vector2(3f, 0f),
                new Vector2(3f, -1f)
            });

            piece.RefreshBombState();

            Assert.That(overlay.bounds.center.x, Is.EqualTo(2f).Within(.001f));
            Assert.That(overlay.bounds.center.y, Is.EqualTo(1f).Within(.001f));
            Assert.That(overlay.bounds.size.x, Is.EqualTo(.936f).Within(.001f));
            Assert.That(overlay.bounds.size.y, Is.EqualTo(.936f).Within(.001f));
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void BombCounter_UpdatesTextAcrossCachedAndFallbackRange()
    {
        var root = new GameObject("Bomb counter format test");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);
        Material initialCounterMaterial = null;
        MeshRenderer counterRenderer = null;

        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            ConfigureBombPresentation(piece, root.transform, sprite, new[] { Vector2.zero });
            TextMeshPro counter = AttachBombCounter(piece, root.transform, out counterRenderer, out initialCounterMaterial);
            ExpectEditModeCounterMaterialError();

            piece.RefreshBombTimer(19.2f);
            Assert.That(counter.text, Is.EqualTo("20"));

            piece.RefreshBombTimer(0f);
            Assert.That(counter.text, Is.EqualTo("0"));

            piece.RefreshBombTimer(99f);
            Assert.That(counter.text, Is.EqualTo("99"));

            piece.RefreshBombTimer(125f);
            Assert.That(counter.text, Is.EqualTo("125"));
        }
        finally
        {
            DestroyRootAndInstantiatedMaterial(root, counterRenderer, initialCounterMaterial);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void BombPresentation_AppliesFallbackSpriteMaterialAndClearsOnDefusal()
    {
        var root = new GameObject("Bomb fallback material test");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);
        var material = new Material(Shader.Find("Sprites/Default"));

        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            InvokeAwake(piece);
            SpriteRenderer overlay = ConfigureBombPresentation(piece, root.transform, sprite, new[] { Vector2.zero });
            piece.ConfigurePresentationMaterials(null, null, material);
            piece.RefreshBombState();

            Assert.That(overlay.sharedMaterial, Is.EqualTo(material));

            piece.ClearBombVisuals();
            Assert.That(overlay.sharedMaterial, Is.Null);
            Assert.That(overlay.sprite, Is.Null);
            Assert.That(overlay.enabled, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(material);
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void ShredderPresentation_RestoreRestoresStateAndReusesSnapshotArrays()
    {
        var root = new GameObject("Shredder snapshot reuse test");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);

        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            var renderer = new GameObject("CellVisual").AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(root.transform);
            renderer.sprite = sprite;
            renderer.enabled = true;
            renderer.maskInteraction = SpriteMaskInteraction.None;
            renderer.sortingOrder = 7;

            var surface = new[] { renderer };
            piece.BeginShredderPresentation(surface, 0f, null);
            bool[] firstEnabledCache = GetField<bool[]>(piece, "shredderPresentationEnabledStates");
            Assert.That(firstEnabledCache, Is.Not.Null);

            renderer.enabled = false;
            renderer.maskInteraction = SpriteMaskInteraction.VisibleOutsideMask;
            renderer.sortingOrder = 19;

            MethodInfo restore = typeof(PuzzlePiece).GetMethod(
                "RestoreShredderPresentation",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(restore, Is.Not.Null);
            restore.Invoke(piece, null);

            Assert.That(renderer.enabled, Is.True);
            Assert.That(renderer.maskInteraction, Is.EqualTo(SpriteMaskInteraction.None));
            Assert.That(renderer.sortingOrder, Is.EqualTo(7));
            Assert.That(GetField<bool[]>(piece, "shredderPresentationEnabledStates"), Is.SameAs(firstEnabledCache));

            piece.BeginShredderPresentation(surface, 0f, null);
            Assert.That(GetField<bool[]>(piece, "shredderPresentationEnabledStates"), Is.SameAs(firstEnabledCache));
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    private static SpriteRenderer ConfigureBombPresentation(
        PuzzlePiece piece,
        Transform root,
        Sprite sprite,
        IReadOnlyList<Vector2> centers,
        int extraIceSlotCount = 0)
    {
        var slots = new GameObject("Ice Presentation Slots").transform;
        slots.SetParent(root);
        var overlay = new GameObject("Bomb Overlay Slot").AddComponent<SpriteRenderer>();
        overlay.transform.SetParent(slots);

        SetField(piece, "iceSlotsRoot", slots);
        List<SpriteRenderer> iceSlots = GetField<List<SpriteRenderer>>(piece, "iceSlots");
        iceSlots.Add(overlay);
        for (int index = 0; index < extraIceSlotCount; index++)
        {
            var extraSlot = new GameObject($"Bomb Pool Slot {index}").AddComponent<SpriteRenderer>();
            extraSlot.transform.SetParent(slots);
            extraSlot.enabled = false;
            iceSlots.Add(extraSlot);
        }

        SetField(piece, "bombOverlaySprite", sprite);
        SetField(piece, "bombOverlayFill", .936f);
        SetField(piece, "<IsBomb>k__BackingField", true);

        var cellVisuals = new List<SpriteRenderer>();
        var collisionCells = new List<BoxCollider2D>();
        var cellSizes = new List<Vector2>();
        SetField(piece, "collisionCellVisuals", cellVisuals);
        SetField(piece, "collisionCells", collisionCells);
        SetField(piece, "fullCollisionCellSizes", cellSizes);
        for (int index = 0; index < centers.Count; index++)
        {
            var cell = new GameObject($"Cell {index}").AddComponent<SpriteRenderer>();
            cell.transform.SetParent(root);
            cell.transform.localPosition = centers[index];
            cell.sprite = sprite;
            cellVisuals.Add(cell);
            collisionCells.Add(cell.gameObject.AddComponent<BoxCollider2D>());
            cellSizes.Add(Vector2.one);
        }

        return overlay;
    }

    private static PieceModel CreateTestPieceModel(int id, int anchorX, int anchorY)
    {
        return new PieceModel(
            id,
            new GridCoordinate(anchorX, anchorY),
            new GridCoordinate(0, 0),
            new List<GridCoordinate> { new GridCoordinate(0, 0) });
    }

    [Test]
    public void BombTimer_PausesInsideElevator_ResumesWhenLeaving()
    {
        var level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
        level.levelName = "ElevatorBombTest";
        level.elevators.Add(new ElevatorRevealDefinition
        {
            name = "TestElevator",
            areaId = "elev-1",
            bounds = new RevealAreaBounds(0, 0, 4, 4)
        });

        var boardGo = new GameObject("Board");
        var pieceGo = new GameObject("BombPiece");
        try
        {
            var board = boardGo.AddComponent<PrototypeBoard>();
            var piece = pieceGo.AddComponent<PuzzlePiece>();
            piece.ConfigureBomb(true, 30f);
            piece.ConfigureSourcePieceId(1);

            var model = CreateTestPieceModel(1, 1, 1);
            var grid = new GravityBoardGrid(6, 10);
            grid.TryPlace(model);

            var snapshot = new LevelBoardSnapshot(grid, new List<PieceModel> { model }, new List<LevelBoardSnapshotIssue>());
            board.InitializeBoardSnapshot(snapshot);

            var coordinator = new RevealAreaCoordinator();
            board.ConfigureRevealAreas(coordinator);
            coordinator.Initialize(board, level);

            Assert.That(coordinator.IsPieceInElevator(model), Is.True);

            MethodInfo updateBombTimers = typeof(PrototypeBoard).GetMethod(
                "UpdateBombTimers",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(updateBombTimers, Is.Not.Null);

            // Timer paused inside elevator: ticking does not decrement
            updateBombTimers.Invoke(board, new object[] { new[] { piece } });
            Assert.That(piece.BombRemainingSeconds, Is.EqualTo(30f));

            // Move piece outside elevator bounds
            grid.ClearPiece(model);
            var outsideModel = CreateTestPieceModel(1, 5, 5);
            grid.TryPlace(outsideModel);
            var updatedSnapshot = new LevelBoardSnapshot(grid, new List<PieceModel> { outsideModel }, new List<LevelBoardSnapshotIssue>());
            board.InitializeBoardSnapshot(updatedSnapshot);
            coordinator.NotifyBoardChanged();

            Assert.That(coordinator.IsPieceInElevator(outsideModel), Is.False);

            // Timer resumes outside elevator
            piece.TickBombTimer(1f);
            Assert.That(piece.BombRemainingSeconds, Is.EqualTo(29f));
        }
        finally
        {
            Object.DestroyImmediate(pieceGo);
            Object.DestroyImmediate(boardGo);
            Object.DestroyImmediate(level);
        }
    }

    [Test]
    public void BombTimer_PausesInsideBox_ResumesWhenLeaving()
    {
        var level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
        level.levelName = "BoxBombTest";
        level.boxes.Add(new BoxRevealDefinition
        {
            name = "TestBox",
            areaId = "box-1",
            bounds = new RevealAreaBounds(0, 0, 4, 4),
            targetShredCount = 3
        });

        var boardGo = new GameObject("Board");
        var pieceGo = new GameObject("BombPiece");
        try
        {
            var board = boardGo.AddComponent<PrototypeBoard>();
            var piece = pieceGo.AddComponent<PuzzlePiece>();
            piece.ConfigureBomb(true, 25f);
            piece.ConfigureSourcePieceId(2);

            var model = CreateTestPieceModel(2, 1, 1);
            var grid = new GravityBoardGrid(6, 10);
            grid.TryPlace(model);

            var snapshot = new LevelBoardSnapshot(grid, new List<PieceModel> { model }, new List<LevelBoardSnapshotIssue>());
            board.InitializeBoardSnapshot(snapshot);

            var coordinator = new RevealAreaCoordinator();
            board.ConfigureRevealAreas(coordinator);
            coordinator.Initialize(board, level);

            Assert.That(coordinator.IsPieceInBox(model), Is.True);

            MethodInfo updateBombTimers = typeof(PrototypeBoard).GetMethod(
                "UpdateBombTimers",
                BindingFlags.Instance | BindingFlags.NonPublic);

            // Timer paused inside box
            updateBombTimers.Invoke(board, new object[] { new[] { piece } });
            Assert.That(piece.BombRemainingSeconds, Is.EqualTo(25f));

            // Move piece outside box bounds
            grid.ClearPiece(model);
            var outsideModel = CreateTestPieceModel(2, 5, 5);
            grid.TryPlace(outsideModel);
            var updatedSnapshot = new LevelBoardSnapshot(grid, new List<PieceModel> { outsideModel }, new List<LevelBoardSnapshotIssue>());
            board.InitializeBoardSnapshot(updatedSnapshot);
            coordinator.NotifyBoardChanged();

            Assert.That(coordinator.IsPieceInBox(outsideModel), Is.False);

            piece.TickBombTimer(2f);
            Assert.That(piece.BombRemainingSeconds, Is.EqualTo(23f));
        }
        finally
        {
            Object.DestroyImmediate(pieceGo);
            Object.DestroyImmediate(boardGo);
            Object.DestroyImmediate(level);
        }
    }

    [Test]
    public void BombTimer_PausesWhileFrozen_ResumesWhenThawed()
    {
        var root = new GameObject("Frozen Bomb Test");
        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            piece.ConfigureBomb(true, 20f);
            piece.ConfigureFreeze(2);
            Assert.That(piece.IsFrozen, Is.True);

            var boardGo = new GameObject("Board");
            try
            {
                var board = boardGo.AddComponent<PrototypeBoard>();
                MethodInfo updateBombTimers = typeof(PrototypeBoard).GetMethod(
                    "UpdateBombTimers",
                    BindingFlags.Instance | BindingFlags.NonPublic);

                // Frozen bomb is paused
                updateBombTimers.Invoke(board, new object[] { new[] { piece } });
                Assert.That(piece.BombRemainingSeconds, Is.EqualTo(20f));

                // Thaw
                ExpectEditModeCounterMaterialError();
                piece.RefreshFreezeState(2);
                Assert.That(piece.IsFrozen, Is.False);

                // Resumes after thaw
                piece.TickBombTimer(3f);
                Assert.That(piece.BombRemainingSeconds, Is.EqualTo(17f));
            }
            finally
            {
                Object.DestroyImmediate(boardGo);
            }
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static TextMeshPro AttachBombCounter(
        PuzzlePiece piece,
        Transform root,
        out MeshRenderer counterRenderer,
        out Material initialCounterMaterial)
    {
        var counter = new GameObject("Bomb Counter Presentation").AddComponent<TextMeshPro>();
        counter.transform.SetParent(root);
        counterRenderer = counter.GetComponent<MeshRenderer>();
        initialCounterMaterial = counterRenderer != null ? counterRenderer.sharedMaterial : null;
        SetField(piece, "bombCounterText", counter);
        return counter;
    }

    private static void ExpectEditModeCounterMaterialError()
    {
        // TMPro.SetOutlineColor touches renderer.material on first outline setup,
        // which Unity flags as an Error in EditMode.
        LogAssert.Expect(
            LogType.Error,
            new Regex("Instantiating material due to calling renderer\\.material during edit mode"));
    }

    private static void DestroyRootAndInstantiatedMaterial(
        GameObject root,
        MeshRenderer renderer,
        Material initialSharedMaterial)
    {
        Material runtimeMaterial = renderer != null ? renderer.sharedMaterial : null;
        Object.DestroyImmediate(root);
        if (runtimeMaterial != null && runtimeMaterial != initialSharedMaterial)
            Object.DestroyImmediate(runtimeMaterial);
    }

    private static void InvokeAwake(Component target)
    {
        MethodInfo awake = target.GetType().GetMethod(
            "Awake",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(awake, Is.Not.Null);
        awake.Invoke(target, null);
    }

    private static void SetField<T>(PuzzlePiece piece, string name, T value)
    {
        typeof(PuzzlePiece).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(piece, value);
    }

    private static T GetField<T>(PuzzlePiece piece, string name)
    {
        return (T)typeof(PuzzlePiece).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(piece);
    }
}
