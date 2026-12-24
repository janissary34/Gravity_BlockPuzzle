using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using DG.Tweening;
using GravityPuzzle;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Gameplay.Reveal;
using GravityPuzzle.Presentation.VFX;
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

    [Test]
    public void IceCounter_VerticalTwoBlockPieceAlwaysCentersRegardlessOfCellOrder()
    {
        var rootBottomOrigin = new GameObject("Ice 1x2 Bottom Origin");
        var rootTopOrigin = new GameObject("Ice 1x2 Top Origin");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);
        MeshRenderer bottomCounterRenderer = null;
        Material bottomInitialMaterial = null;
        MeshRenderer topCounterRenderer = null;
        Material topInitialMaterial = null;

        try
        {
            TextMeshPro bottomCounter = ConfigureTwoCellIcePiece(
                rootBottomOrigin,
                sprite,
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(.995f, .995f),
                out bottomCounterRenderer,
                out bottomInitialMaterial);

            TextMeshPro topCounter = ConfigureTwoCellIcePiece(
                rootTopOrigin,
                sprite,
                new Vector2(0f, 0f),
                new Vector2(0f, -1f),
                new Vector2(.995f, .995f),
                out topCounterRenderer,
                out topInitialMaterial);

            Assert.That(bottomCounter.transform.localPosition.x, Is.EqualTo(0f).Within(.001f));
            Assert.That(bottomCounter.transform.localPosition.y, Is.EqualTo(.5f).Within(.001f));
            Assert.That(topCounter.transform.localPosition.x, Is.EqualTo(0f).Within(.001f));
            Assert.That(topCounter.transform.localPosition.y, Is.EqualTo(-.5f).Within(.001f));
        }
        finally
        {
            DestroyRootAndInstantiatedMaterial(rootBottomOrigin, bottomCounterRenderer, bottomInitialMaterial);
            DestroyRootAndInstantiatedMaterial(rootTopOrigin, topCounterRenderer, topInitialMaterial);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    private static TextMeshPro ConfigureTwoCellIcePiece(
        GameObject root,
        Sprite sprite,
        Vector2 firstCellLocalPos,
        Vector2 secondCellLocalPos,
        Vector2 cellSize,
        out MeshRenderer counterRenderer,
        out Material initialCounterMaterial)
    {
        var piece = root.AddComponent<PuzzlePiece>();
        var composite = root.AddComponent<CompositeCollider2D>();
        var cells = new List<BoxCollider2D>();
        var visuals = new List<SpriteRenderer>();
        var cellSizes = new List<Vector2> { cellSize, cellSize };
        Vector2[] positions = { firstCellLocalPos, secondCellLocalPos };

        for (int i = 0; i < positions.Length; i++)
        {
            var cellObj = new GameObject($"Cell {i}");
            cellObj.transform.SetParent(root.transform, false);
            cellObj.transform.localPosition = positions[i];
            var visual = cellObj.AddComponent<SpriteRenderer>();
            visual.sprite = sprite;
            var collider = cellObj.AddComponent<BoxCollider2D>();
            collider.size = cellSize;
            cells.Add(collider);
            visuals.Add(visual);
        }

        var counterObj = new GameObject("Ice Counter Presentation");
        counterObj.transform.SetParent(root.transform, false);
        var counter = counterObj.AddComponent<TextMeshPro>();
        counterRenderer = counter.GetComponent<MeshRenderer>();
        initialCounterMaterial = counterRenderer != null ? counterRenderer.sharedMaterial : null;
        SetField(piece, "iceCounterText", counter);

        MethodInfo configureGeometry = typeof(PuzzlePiece).GetMethod(
            "ConfigureCollisionGeometry",
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            new[] { typeof(CompositeCollider2D), typeof(List<BoxCollider2D>), typeof(List<SpriteRenderer>), typeof(List<Vector2>) },
            null);
        Assert.That(configureGeometry, Is.Not.Null);
        configureGeometry.Invoke(piece, new object[] { composite, cells, visuals, cellSizes });

        ExpectEditModeCounterMaterialError();
        piece.ConfigureFreeze(4, null, .55f, Color.white, Color.black, .22f, Vector2.zero, 50);
        return counter;
    }

    private static IEnumerable<TestCaseData> RocketGrabCases()
    {
        yield return new TestCaseData(
                new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) },
                new Vector2(.5f, .5f))
            .SetName("RocketGrab_SquarePiece_UsesExactCentre");
        yield return new TestCaseData(
                new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(2f, 0f), new Vector2(3f, 0f) },
                new Vector2(1.5f, 0f))
            .SetName("RocketGrab_WidePiece_UsesExactCentre");
        yield return new TestCaseData(
                new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f) },
                new Vector2(1f / 3f, 1f / 3f))
            .SetName("RocketGrab_LPiece_UsesCellCentroid");
        yield return new TestCaseData(
                new[]
                {
                    new Vector2(0f, 2f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(2f, 0f), new Vector2(2f, 1f), new Vector2(2f, 2f)
                },
                new Vector2(1f, 0f))
            .SetName("RocketGrab_DeepUPiece_StaysOnAnOccupiedCell");
    }

    [TestCaseSource(nameof(RocketGrabCases))]
    public void RocketGrabPoint_IsPieceCentre(Vector2[] cellCentres, Vector2 expected)
    {
        var root = new GameObject("Rocket grab test");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);

        try
        {
            var piece = root.AddComponent<PuzzlePiece>();
            ConfigureBombPresentation(piece, root.transform, sprite, cellCentres);

            Vector2 grabPoint = piece.GetPreferredRocketAttachmentPoint();

            Assert.That(grabPoint.x, Is.EqualTo(expected.x).Within(.001f));
            Assert.That(grabPoint.y, Is.EqualTo(expected.y).Within(.001f));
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

    private sealed class DeferredElevatorPresentation : IRevealAreaPresentation
    {
        private System.Action pendingCompletion;

        public void SetBoxRemaining(int remaining, int targetCount)
        {
        }

        public void PlayOpening(RevealAreaKind kind, System.Action onCompleted)
        {
            pendingCompletion = onCompleted;
        }

        public void FinishOpening()
        {
            System.Action callback = pendingCompletion;
            pendingCompletion = null;
            callback?.Invoke();
        }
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

            var topLayerModel = CreateTestPieceModel(1, 1, 1);
            var grid = new GravityBoardGrid(6, 10);
            grid.TryPlace(topLayerModel);

            var snapshot = new LevelBoardSnapshot(grid, new List<PieceModel> { topLayerModel }, new List<LevelBoardSnapshotIssue>());
            board.InitializeBoardSnapshot(snapshot);

            var coordinator = new RevealAreaCoordinator();
            var presentation = new DeferredElevatorPresentation();
            coordinator.RegisterPresentation("elev-1", presentation);
            board.ConfigureRevealAreas(coordinator);
            coordinator.Initialize(board, level);

            // Top-layer piece resting on a Locked elevator is NOT inside the elevator.
            Assert.That(coordinator.IsPieceInElevator(topLayerModel), Is.False);

            // Move top-layer piece away so the elevator transitions to Unlocking.
            grid.ClearPiece(topLayerModel);
            var outsideModel = CreateTestPieceModel(1, 5, 5);
            grid.TryPlace(outsideModel);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(grid, new List<PieceModel> { outsideModel }, new List<LevelBoardSnapshotIssue>()));
            coordinator.NotifyBoardChanged();

            // Place an interior bomb piece inside the Unlocking elevator.
            var interiorModel = CreateTestPieceModel(2, 1, 1);
            grid.TryPlace(interiorModel);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(grid, new List<PieceModel> { outsideModel, interiorModel }, new List<LevelBoardSnapshotIssue>()));
            piece.ConfigureSourcePieceId(2);

            Assert.That(coordinator.IsPieceInElevator(interiorModel), Is.True);

            MethodInfo updateBombTimers = typeof(PrototypeBoard).GetMethod(
                "UpdateBombTimers",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(updateBombTimers, Is.Not.Null);

            // Timer paused inside Unlocking elevator: ticking does not decrement
            updateBombTimers.Invoke(board, new object[] { new[] { piece } });
            Assert.That(piece.BombRemainingSeconds, Is.EqualTo(30f));

            // Finish elevator opening -> Unlocked -> no longer inside elevator
            presentation.FinishOpening();
            Assert.That(coordinator.IsPieceInElevator(interiorModel), Is.False);

            // Timer resumes outside / after elevator opens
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

    [Test]
    public void BombUrgency_ActivatesAtThresholdAndSpeedsUpOnIntegerTicks()
    {
        var root = new GameObject("Bomb Urgency Test");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);
        TweenConfig tweenConfig = ScriptableObject.CreateInstance<TweenConfig>();
        MeshRenderer counterRenderer = null;
        Material initialCounterMaterial = null;

        try
        {
            var fallView = root.AddComponent<PieceGridFallView>();
            typeof(PieceGridFallView)
                .GetField("tweenConfig", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(fallView, tweenConfig);

            var piece = root.AddComponent<PuzzlePiece>();
            InvokeAwake(piece);

            var slotsRoot = new GameObject("Ice Presentation Slots").transform;
            slotsRoot.SetParent(root.transform, false);
            var iceSlots = GetField<List<SpriteRenderer>>(piece, "iceSlots");
            for (int i = 0; i < 4; i++)
            {
                var slot = new GameObject($"Slot {i}").AddComponent<SpriteRenderer>();
                slot.transform.SetParent(slotsRoot, false);
                slot.enabled = false;
                iceSlots.Add(slot);
            }

            var cellVisual = new GameObject("Cell 0").AddComponent<SpriteRenderer>();
            cellVisual.transform.SetParent(root.transform, false);
            cellVisual.sprite = sprite;

            var cellCollider = new GameObject("Cell 0 Col").AddComponent<BoxCollider2D>();
            cellCollider.transform.SetParent(root.transform, false);

            SetField(piece, "iceSlotsRoot", slotsRoot);
            SetField(piece, "bombOverlaySprite", sprite);
            SetField(piece, "collisionCells", new List<BoxCollider2D> { cellCollider });
            SetField(piece, "collisionCellVisuals", new List<SpriteRenderer> { cellVisual });
            SetField(piece, "fullCollisionCellSizes", new List<Vector2> { Vector2.one });

            var fuseVfx = new FakeBombFuseParticleVfx();
            piece.ConfigureBombFuseParticleVfx(fuseVfx);

            var counter = AttachBombCounter(piece, root.transform, out counterRenderer, out initialCounterMaterial);
            ExpectEditModeCounterMaterialError();
            piece.ConfigureBomb(true, 15f);

            // Above threshold (15s -> 11s): no urgency pulse yet.
            piece.RefreshBombTimer(11.4f);
            Assert.That(GetField<Tween>(piece, "bombUrgencyPulseTween"), Is.Null);
            Assert.That(GetField<SpriteRenderer>(piece, "bombFuseGlowRenderer"), Is.Null);
            Assert.That(fuseVfx.LastHandle == null || !fuseVfx.LastHandle.IsPlaying, Is.True);

            // Cross threshold (10s): starts scale punch pulse + fuse burn at tip (no duplicate orange bomb glow slot).
            piece.RefreshBombTimer(9.6f); // CeilToInt == 10
            Tween initialPulse = GetField<Tween>(piece, "bombUrgencyPulseTween");
            SpriteRenderer overlay = GetField<SpriteRenderer>(piece, "bombOverlayRenderer");
            Assert.That(initialPulse, Is.Not.Null);
            Assert.That(GetField<SpriteRenderer>(piece, "bombFuseGlowRenderer"), Is.Null);
            Assert.That(fuseVfx.LastHandle, Is.Not.Null);
            Assert.That(fuseVfx.LastHandle.IsPlaying, Is.True);
            Assert.That(overlay.color, Is.EqualTo(Color.white));
            float speedAt10 = initialPulse.timeScale;
            Assert.That(speedAt10, Is.EqualTo(1f).Within(.001f));
            Assert.That(fuseVfx.LastHandle.PlaybackSpeed, Is.EqualTo(1f).Within(.001f));

            // Same integer second (9.2f -> CeilToInt == 10): keeps same tween and speed.
            piece.RefreshBombTimer(9.2f);
            Assert.That(GetField<Tween>(piece, "bombUrgencyPulseTween"), Is.SameAs(initialPulse));
            Assert.That(initialPulse.timeScale, Is.EqualTo(speedAt10).Within(.001f));

            // Drops to 5s and 1s: reuses same loop and accelerates smoothly.
            piece.RefreshBombTimer(4.5f); // 5s
            float speedAt5 = initialPulse.timeScale;
            Assert.That(speedAt5, Is.GreaterThan(speedAt10));
            Assert.That(fuseVfx.LastHandle.PlaybackSpeed, Is.EqualTo(speedAt5).Within(.001f));
            Assert.That(GetField<Tween>(piece, "bombUrgencyPulseTween"), Is.SameAs(initialPulse));

            piece.RefreshBombTimer(0.6f); // 1s
            float speedAt1 = initialPulse.timeScale;
            Assert.That(speedAt1, Is.GreaterThan(speedAt5));
            Assert.That(fuseVfx.LastHandle.PlaybackSpeed, Is.EqualTo(speedAt1).Within(.001f));

            // Cleanup stops tweens and detaches fuse cleanly.
            piece.StopBombUrgencyPresentation();
            Assert.That(GetField<Tween>(piece, "bombUrgencyPulseTween"), Is.Null);
            Assert.That(fuseVfx.LastHandle.IsPlaying, Is.False);
            Assert.That(counter.transform.localScale, Is.EqualTo(Vector3.one));
        }
        finally
        {
            DestroyRootAndInstantiatedMaterial(root, counterRenderer, initialCounterMaterial);
            Object.DestroyImmediate(tweenConfig);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void BombUrgency_StopsOnFreezeAndResumesOnThaw()
    {
        var root = new GameObject("Bomb Urgency Freeze Test");
        var texture = new Texture2D(16, 16);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);
        TweenConfig tweenConfig = ScriptableObject.CreateInstance<TweenConfig>();
        MeshRenderer counterRenderer = null;
        Material initialCounterMaterial = null;

        try
        {
            var fallView = root.AddComponent<PieceGridFallView>();
            typeof(PieceGridFallView)
                .GetField("tweenConfig", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(fallView, tweenConfig);

            var piece = root.AddComponent<PuzzlePiece>();
            InvokeAwake(piece);

            var slotsRoot = new GameObject("Ice Presentation Slots").transform;
            slotsRoot.SetParent(root.transform, false);
            var iceSlots = GetField<List<SpriteRenderer>>(piece, "iceSlots");
            for (int i = 0; i < 6; i++)
            {
                var slot = new GameObject($"Slot {i}").AddComponent<SpriteRenderer>();
                slot.transform.SetParent(slotsRoot, false);
                slot.enabled = false;
                iceSlots.Add(slot);
            }

            var cellVisual = new GameObject("Cell 0").AddComponent<SpriteRenderer>();
            cellVisual.transform.SetParent(root.transform, false);
            cellVisual.sprite = sprite;

            var cellCollider = new GameObject("Cell 0 Col").AddComponent<BoxCollider2D>();
            cellCollider.transform.SetParent(root.transform, false);

            SetField(piece, "iceSlotsRoot", slotsRoot);
            SetField(piece, "bombOverlaySprite", sprite);
            SetField(piece, "iceOverlaySprite", sprite);
            SetField(piece, "collisionCells", new List<BoxCollider2D> { cellCollider });
            SetField(piece, "collisionCellVisuals", new List<SpriteRenderer> { cellVisual });
            SetField(piece, "fullCollisionCellSizes", new List<Vector2> { Vector2.one });

            var fuseVfx = new FakeBombFuseParticleVfx();
            piece.ConfigureBombFuseParticleVfx(fuseVfx);

            AttachBombCounter(piece, root.transform, out counterRenderer, out initialCounterMaterial);
            ExpectEditModeCounterMaterialError();
            piece.ConfigureBomb(true, 5f);
            Assert.That(GetField<Tween>(piece, "bombUrgencyPulseTween"), Is.Not.Null);
            Assert.That(fuseVfx.LastHandle, Is.Not.Null);
            Assert.That(fuseVfx.LastHandle.IsPlaying, Is.True);

            // Freeze stops urgency and detaches the burning fuse.
            piece.ConfigureFreeze(1);
            Assert.That(piece.IsFrozen, Is.True);
            Assert.That(GetField<Tween>(piece, "bombUrgencyPulseTween"), Is.Null);
            Assert.That(fuseVfx.LastHandle.IsPlaying, Is.False);

            // Thaw restores bomb visuals and restarts urgency + fuse since remaining <= threshold.
            piece.RefreshFreezeState(1);
            Assert.That(piece.IsFrozen, Is.False);
            Assert.That(GetField<Tween>(piece, "bombUrgencyPulseTween"), Is.Not.Null);
            Assert.That(fuseVfx.LastHandle.IsPlaying, Is.True);

            piece.StopBombUrgencyPresentation();
        }
        finally
        {
            DestroyRootAndInstantiatedMaterial(root, counterRenderer, initialCounterMaterial);
            Object.DestroyImmediate(tweenConfig);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void LandingEdge_UsesLowestCollisionCellsInsteadOfWholePieceBounds()
    {
        var root = new GameObject("Landing Edge L-Shape Test");
        var texture = new Texture2D(32, 32);
        Sprite wholeSprite = Sprite.Create(texture, new Rect(0f, 0f, 32f, 32f), new Vector2(.5f, .5f), 16f); // 2x2 units
        PieceLiftPresentationConfig liftConfig = ScriptableObject.CreateInstance<PieceLiftPresentationConfig>();

        try
        {
            var visualRoot = new GameObject("VisualRoot").transform;
            visualRoot.SetParent(root.transform, false);

            var whole = new GameObject("Whole").AddComponent<SpriteRenderer>();
            whole.transform.SetParent(visualRoot, false);
            whole.sprite = wholeSprite; // 2 units wide bounding box
            whole.enabled = true;

            var liftView = root.AddComponent<PieceLiftView>();
            typeof(PieceLiftView)
                .GetField("config", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(liftView, liftConfig);
            typeof(PieceLiftView)
                .GetField("visualRoot", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(liftView, visualRoot);
            InvokeAwake(liftView);

            var piece = root.AddComponent<PuzzlePiece>();
            InvokeAwake(piece);

            // L-shape collision cells: only 1 cell at bottom (x=0, y=0), two cells above at y=1.
            var cells = new List<BoxCollider2D>();
            Vector2[] centers = { new Vector2(-.5f, -.5f), new Vector2(-.5f, .5f), new Vector2(.5f, .5f) };
            for (int i = 0; i < centers.Length; i++)
            {
                var col = new GameObject($"Col {i}").AddComponent<BoxCollider2D>();
                col.transform.SetParent(root.transform, false);
                col.offset = centers[i];
                col.size = Vector2.one;
                col.enabled = false;
                cells.Add(col);
            }
            SetField(piece, "collisionCells", cells);

            bool ok = piece.TryGetLandingEdge(5f, out Vector2 left, out Vector2 right);
            Assert.That(ok, Is.True);
            Assert.That(right.x - left.x, Is.EqualTo(1f).Within(.001f));
            Assert.That(left.x, Is.EqualTo(-1f).Within(.001f));
            Assert.That(right.x, Is.EqualTo(0f).Within(.001f));
            Assert.That(left.y, Is.EqualTo(-1f).Within(.001f));
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(liftConfig);
            Object.DestroyImmediate(wholeSprite);
            Object.DestroyImmediate(texture);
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

    private static void InvokeLifecycle(Component target, string methodName)
    {
        if (target == null)
            return;
        target.GetType()
            .GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?.Invoke(target, null);
    }

    private static void SetField<T>(PuzzlePiece piece, string name, T value)
    {
        typeof(PuzzlePiece).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(piece, value);
    }

    private static T GetField<T>(PuzzlePiece piece, string name)
    {
        return (T)typeof(PuzzlePiece).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(piece);
    }

    private sealed class FakeBombFuseParticleVfx : IBombFuseParticleVfx
    {
        public FakeBombFuseParticleVfxHandle LastHandle { get; private set; }

        public IBombFuseParticleVfxHandle Rent()
        {
            LastHandle = new FakeBombFuseParticleVfxHandle();
            return LastHandle;
        }
    }

    private sealed class FakeBombFuseParticleVfxHandle : IBombFuseParticleVfxHandle
    {
        public bool IsPlaying { get; private set; }
        public bool IsPaused { get; private set; }
        public float PlaybackSpeed { get; private set; } = 1f;
        public Vector3 LocalPosition { get; private set; }

        public void AttachAndPlay(Transform parent, Vector3 localPosition, float localScale, int sortingLayerId, int sortingOrder)
        {
            IsPlaying = true;
            IsPaused = false;
            LocalPosition = localPosition;
        }

        public void SetLocalPosition(Vector3 localPosition) => LocalPosition = localPosition;
        public void SetPaused(bool paused) => IsPaused = paused;
        public void SetPlaybackSpeed(float speedMultiplier) => PlaybackSpeed = speedMultiplier;
        public void StopAndDetach() => IsPlaying = false;
        public void Release() => IsPlaying = false;
    }

    [Test]
    public void BeginLevelEntrance_LocksInputAndTimerForCalculatedDurationWithoutWaitingOnTweens()
    {
        var boardGo = new GameObject("Entrance Board");
        var tweenConfig = ScriptableObject.CreateInstance<TweenConfig>();
        var pieceRoots = new List<GameObject>();

        try
        {
            PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
            InvokeLifecycle(board, "OnEnable");
            typeof(PrototypeBoard).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(board, null);

            GravityBoardGrid grid = new GravityBoardGrid(8, 12);
            List<PieceModel> models = new List<PieceModel>();
            for (int i = 0; i < 3; i++)
            {
                PieceModel model = new PieceModel(i, new GridCoordinate(0, i * 4), new GridCoordinate(0, 0), new List<GridCoordinate> { new GridCoordinate(0, 0) });
                Assert.That(grid.TryPlace(model), Is.True);
                models.Add(model);

                var go = new GameObject($"Piece_{i}");
                pieceRoots.Add(go);
                PuzzlePiece piece = go.AddComponent<PuzzlePiece>();
                InvokeAwake(piece);
                InvokeLifecycle(piece, "OnEnable");
                piece.ConfigureSourcePieceId(i);
            }

            board.InitializeBoardSnapshot(new LevelBoardSnapshot(grid, models, new List<LevelBoardSnapshotIssue>()));
            board.BeginLevelEntrance(tweenConfig);

            Assert.That(board.IsEntranceInputLocked, Is.True);
            board.StartTimer();
            Assert.That(board.IsTimerStarted, Is.False, "Timer must not start while level entrance input lock is active.");
        }
        finally
        {
            for (int i = 0; i < pieceRoots.Count; i++)
            {
                InvokeLifecycle(pieceRoots[i].GetComponent<PuzzlePiece>(), "OnDisable");
                Object.DestroyImmediate(pieceRoots[i]);
            }
            InvokeLifecycle(boardGo.GetComponent<PrototypeBoard>(), "OnDisable");
            Object.DestroyImmediate(boardGo);
            Object.DestroyImmediate(tweenConfig);
        }
    }

    [Test]
    public void IdleHint_FindsMovablePieceAndRespectsTutorialAndDeadlock()
    {
        var boardGo = new GameObject("Idle Hint Board");
        var tweenConfig = ScriptableObject.CreateInstance<TweenConfig>();
        var level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
        level.boardColumns = 2;
        level.boardRows = 2;
        level.subdivisions = 4;

        var pieceRoots = new List<GameObject>();
        try
        {
            typeof(GravityLevelRuntime).GetField("levels", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, new[] { level });
            typeof(GravityLevelRuntime).GetField("currentLevelIndex", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0);
            typeof(GravityLevelRuntime).GetField("levelSequenceInitialized", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true);

            PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
            InvokeLifecycle(board, "OnEnable");
            typeof(PrototypeBoard).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(board, null);

            GravityBoardGrid grid = new GravityBoardGrid(8, 8);
            PieceModel blockedFrozen = new PieceModel(1, new GridCoordinate(0, 0), new GridCoordinate(0, 0), new List<GridCoordinate>
            {
                new GridCoordinate(0, 0), new GridCoordinate(1, 0), new GridCoordinate(2, 0), new GridCoordinate(3, 0),
                new GridCoordinate(0, 1), new GridCoordinate(1, 1), new GridCoordinate(2, 1), new GridCoordinate(3, 1),
                new GridCoordinate(0, 2), new GridCoordinate(1, 2), new GridCoordinate(2, 2), new GridCoordinate(3, 2),
                new GridCoordinate(0, 3), new GridCoordinate(1, 3), new GridCoordinate(2, 3), new GridCoordinate(3, 3)
            });
            PieceModel movableModel = new PieceModel(2, new GridCoordinate(0, 4), new GridCoordinate(0, 0), new List<GridCoordinate>(blockedFrozen.LocalCells));
            Assert.That(grid.TryPlace(blockedFrozen), Is.True);
            Assert.That(grid.TryPlace(movableModel), Is.True);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(grid, new List<PieceModel> { blockedFrozen, movableModel }, new List<LevelBoardSnapshotIssue>()));

            var frozenGo = new GameObject("Frozen");
            pieceRoots.Add(frozenGo);
            PuzzlePiece frozenPiece = frozenGo.AddComponent<PuzzlePiece>();
            InvokeAwake(frozenPiece);
            InvokeLifecycle(frozenPiece, "OnEnable");
            frozenPiece.ConfigureSourcePieceId(1);
            frozenPiece.ConfigureFreeze(1);

            var movableGo = new GameObject("Movable");
            pieceRoots.Add(movableGo);
            PuzzlePiece movablePiece = movableGo.AddComponent<PuzzlePiece>();
            InvokeAwake(movablePiece);
            InvokeLifecycle(movablePiece, "OnEnable");
            movablePiece.ConfigureSourcePieceId(2);

            object coordinator = typeof(PrototypeBoard)
                .GetField("idleHintCoordinator", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(board);
            MethodInfo findHint = coordinator.GetType().GetMethod("TryFindBestMovableHintPiece", BindingFlags.Instance | BindingFlags.NonPublic);
            object[] args = { board, null };
            Assert.That((bool)findHint.Invoke(coordinator, args), Is.True);
            Assert.That(args[1], Is.SameAs(movablePiece));

            // Tutorial targeting suppresses idle hint evaluation.
            movablePiece.SetTutorialTargeted(true, 100);
            MethodInfo isTutorialActive = typeof(PrototypeBoard).GetMethod("IsTutorialTargetingActiveForIdleHint", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That((bool)isTutorialActive.Invoke(board, null), Is.True);
            movablePiece.SetTutorialTargeted(false);

            // Block the remaining empty right half so no piece can move -> reports deadlock (false).
            for (int y = 0; y < 8; y++)
            for (int x = 4; x < 8; x++)
                grid.SetBlocked(new GridCoordinate(x, y));

            args[1] = null;
            Assert.That((bool)findHint.Invoke(coordinator, args), Is.False);
            Assert.That(args[1], Is.Null);
        }
        finally
        {
            for (int i = 0; i < pieceRoots.Count; i++)
            {
                InvokeLifecycle(pieceRoots[i].GetComponent<PuzzlePiece>(), "OnDisable");
                Object.DestroyImmediate(pieceRoots[i]);
            }
            InvokeLifecycle(boardGo.GetComponent<PrototypeBoard>(), "OnDisable");
            Object.DestroyImmediate(boardGo);
            Object.DestroyImmediate(tweenConfig);
            Object.DestroyImmediate(level);
            typeof(GravityLevelRuntime).GetMethod("ResetLevelSequence", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null);
        }
    }

    [Test]
    public void JuicyButton_InsideSequentialPanelEntrance_PreservesNonZeroScaleAndRespectsInteractable()
    {
        var panelGo = new GameObject("Win Panel", typeof(RectTransform));
        var buttonGo = new GameObject("Claim_btn", typeof(RectTransform), typeof(UnityEngine.UI.Button));
        buttonGo.transform.SetParent(panelGo.transform, false);
        var tweenConfig = ScriptableObject.CreateInstance<TweenConfig>();

        try
        {
            var entrance = panelGo.AddComponent<PanelEntrancePresentation>();
            typeof(PanelEntrancePresentation).GetField("tweenConfig", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(entrance, tweenConfig);
            typeof(PanelEntrancePresentation).GetField("entranceStyle", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(entrance, PanelEntrancePresentation.EntranceStyle.SequentialScale);
            typeof(PanelEntrancePresentation).GetField("sequentialContent", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(entrance, new[] { (RectTransform)buttonGo.transform });

            var button = buttonGo.GetComponent<UnityEngine.UI.Button>();
            var juicy = buttonGo.AddComponent<JuicyButton>();
            typeof(JuicyButton).GetField("tweenConfig", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(juicy, tweenConfig);

            // Simulate parent PanelEntrancePresentation zeroing child scale before child Awake runs.
            InvokeAwake(entrance);
            typeof(PanelEntrancePresentation).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(entrance, null);
            Assert.That(buttonGo.transform.localScale, Is.EqualTo(Vector3.zero));

            InvokeAwake(juicy);

            // Entrance completes and restores scale to resting (1,1,1).
            buttonGo.transform.DOKill(false);
            buttonGo.transform.localScale = Vector3.one;

            juicy.OnPointerDown(null);
            buttonGo.transform.DOComplete();
            Assert.That(buttonGo.transform.localScale.x, Is.GreaterThan(0.5f), "JuicyButton must not collapse to zero scale after sequential panel reveal.");

            juicy.OnPointerUp(null);
            buttonGo.transform.DOComplete();
            Assert.That(buttonGo.transform.localScale.x, Is.GreaterThan(0.5f));

            // Non-interactable button must ignore press scaling.
            buttonGo.transform.localScale = Vector3.one;
            button.interactable = false;
            juicy.OnPointerDown(null);
            Assert.That(DOTween.IsTweening(buttonGo.transform), Is.False);
            Assert.That(buttonGo.transform.localScale, Is.EqualTo(Vector3.one));
        }
        finally
        {
            DOTween.KillAll();
            Object.DestroyImmediate(buttonGo);
            Object.DestroyImmediate(panelGo);
            Object.DestroyImmediate(tweenConfig);
        }
    }

    [Test]
    public void BombFuseCord_DoesNotBurnBeforeBoardTimerStarts_AndShortensAlongTipWhenActive()
    {
        var boardGo = new GameObject("Board");
        var root = new GameObject("Bomb Fuse Cord Test");
        var overlayTex = new Texture2D(16, 16);
        var cordTex = new Texture2D(32, 16);
        Sprite overlaySprite = Sprite.Create(overlayTex, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);
        Sprite cordSprite = Sprite.Create(cordTex, new Rect(0f, 0f, 32f, 16f), new Vector2(0f, .5f), 32f);
        TweenConfig tweenConfig = ScriptableObject.CreateInstance<TweenConfig>();
        MeshRenderer counterRenderer = null;
        Material initialCounterMaterial = null;

        try
        {
            PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
            InvokeLifecycle(board, "OnEnable");
            typeof(PrototypeBoard).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(board, null);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(new GravityBoardGrid(4, 4), new List<PieceModel>(), new List<LevelBoardSnapshotIssue>()));

            var fallView = root.AddComponent<PieceGridFallView>();
            typeof(PieceGridFallView)
                .GetField("tweenConfig", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(fallView, tweenConfig);

            var piece = root.AddComponent<PuzzlePiece>();
            InvokeAwake(piece);
            InvokeLifecycle(piece, "OnEnable");

            var slotsRoot = new GameObject("Ice Presentation Slots").transform;
            slotsRoot.SetParent(root.transform, false);
            var iceSlots = GetField<List<SpriteRenderer>>(piece, "iceSlots");
            for (int i = 0; i < 4; i++)
            {
                var slot = new GameObject($"Slot {i}").AddComponent<SpriteRenderer>();
                slot.transform.SetParent(slotsRoot, false);
                slot.enabled = false;
                iceSlots.Add(slot);
            }

            var cellVisual = new GameObject("Cell 0").AddComponent<SpriteRenderer>();
            cellVisual.transform.SetParent(root.transform, false);
            cellVisual.sprite = overlaySprite;
            var cellCollider = new GameObject("Cell 0 Col").AddComponent<BoxCollider2D>();
            cellCollider.transform.SetParent(root.transform, false);

            SetField(piece, "iceSlotsRoot", slotsRoot);
            SetField(piece, "bombOverlaySprite", overlaySprite);
            SetField(piece, "bombFuseCordSprite", cordSprite);
            SetField(piece, "collisionCells", new List<BoxCollider2D> { cellCollider });
            SetField(piece, "collisionCellVisuals", new List<SpriteRenderer> { cellVisual });
            SetField(piece, "fullCollisionCellSizes", new List<Vector2> { Vector2.one });

            var fuseVfx = new FakeBombFuseParticleVfx();
            piece.ConfigureBombFuseParticleVfx(fuseVfx);
            SetField(piece, "bombFuseVfxHandle", fuseVfx.Rent());

            AttachBombCounter(piece, root.transform, out counterRenderer, out initialCounterMaterial);
            ExpectEditModeCounterMaterialError();

            // Even with 5s timer (< 10s), urgency and fuse burning must stay inactive before board timer starts.
            piece.ConfigureBomb(true, 5f);
            Assert.That(fuseVfx.LastHandle.IsPlaying, Is.False);
            Assert.That(GetField<float>(piece, "lastAppliedBombBurnProgress"), Is.EqualTo(0f).Within(.001f));

            // Starting gameplay timer immediately ignites the fuse cord.
            board.StartTimer();
            Assert.That(board.IsTimerStarted, Is.True);
            Assert.That(fuseVfx.LastHandle.IsPlaying, Is.True);
            Vector3 initialTip = fuseVfx.LastHandle.LocalPosition;

            // Ticking down advances burn progress smoothly and pulls sparks inward along the cord toward the collar.
            piece.TickBombTimer(2.5f);
            float midBurn = GetField<float>(piece, "lastAppliedBombBurnProgress");
            Vector3 midTip = fuseVfx.LastHandle.LocalPosition;
            Assert.That(midBurn, Is.EqualTo(.5f).Within(.01f));

            piece.TickBombTimer(2.0f);
            float lateBurn = GetField<float>(piece, "lastAppliedBombBurnProgress");
            Vector3 lateTip = fuseVfx.LastHandle.LocalPosition;
            Assert.That(lateBurn, Is.EqualTo(.9f).Within(.01f));
            Assert.That(lateTip.x, Is.LessThan(midTip.x));
            Assert.That(midTip.x, Is.LessThan(initialTip.x));
        }
        finally
        {
            DOTween.KillAll();
            GravityPuzzle.Infrastructure.Services.SoundFeedbackRuntime.ClearAllBombFuseBurning();
            InvokeLifecycle(root.GetComponent<PuzzlePiece>(), "OnDisable");
            InvokeLifecycle(boardGo.GetComponent<PrototypeBoard>(), "OnDisable");
            DestroyRootAndInstantiatedMaterial(root, counterRenderer, initialCounterMaterial);
            Object.DestroyImmediate(boardGo);
            Object.DestroyImmediate(tweenConfig);
            Object.DestroyImmediate(overlaySprite);
            Object.DestroyImmediate(cordSprite);
            Object.DestroyImmediate(overlayTex);
            Object.DestroyImmediate(cordTex);
        }
    }

    [Test]
    public void BombOverlayAndFuseCord_BindMainTexInPropertyBlock_AndVolumeRampsNearExplosion()
    {
        var boardGo = new GameObject("Board");
        var root = new GameObject("Bomb Overlay And Audio Test");
        var audioGo = new GameObject("Bomb Audio");
        var fuseSource = audioGo.AddComponent<AudioSource>();
        var sfxSource = audioGo.AddComponent<AudioSource>();
        var overlayTex = new Texture2D(16, 16);
        var cordTex = new Texture2D(32, 16);
        Sprite overlaySprite = Sprite.Create(overlayTex, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);
        Sprite cordSprite = Sprite.Create(cordTex, new Rect(0f, 0f, 32f, 16f), new Vector2(0f, .5f), 32f);
        TweenConfig tweenConfig = ScriptableObject.CreateInstance<TweenConfig>();
        var soundConfig = ScriptableObject.CreateInstance<GravityPuzzle.Config.SoundFeedbackConfig>();
        Shader overlayShader = Shader.Find("GravityPuzzle/Bomb Fuse Overlay");
        Shader cordShader = Shader.Find("GravityPuzzle/Bomb Fuse Burn Sprite");
        Material overlayMaterial = overlayShader != null ? new Material(overlayShader) : null;
        Material cordMaterial = cordShader != null ? new Material(cordShader) : null;
        AudioClip clip = AudioClip.Create("TestFuse", 4410, 1, 4410, false);
        MeshRenderer counterRenderer = null;
        Material initialCounterMaterial = null;

        try
        {
            typeof(GravityPuzzle.Config.SoundFeedbackConfig)
                .GetField("bombFuseBurningClip", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(soundConfig, clip);
            typeof(GravityPuzzle.Config.SoundFeedbackConfig)
                .GetField("bombFuseBurningVolume", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(soundConfig, 1f);
            typeof(GravityPuzzle.Config.SoundFeedbackConfig)
                .GetField("bombFuseBurningStartVolumeScale", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(soundConfig, .25f);

            GravityPuzzle.Infrastructure.Services.SoundFeedbackRuntime.Configure(
                soundConfig,
                sfxSource,
                null,
                null,
                fuseSource);

            PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
            InvokeLifecycle(board, "OnEnable");
            typeof(PrototypeBoard).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(board, null);
            board.InitializeBoardSnapshot(new LevelBoardSnapshot(new GravityBoardGrid(4, 4), new List<PieceModel>(), new List<LevelBoardSnapshotIssue>()));

            var fallView = root.AddComponent<PieceGridFallView>();
            typeof(PieceGridFallView)
                .GetField("tweenConfig", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(fallView, tweenConfig);

            var piece = root.AddComponent<PuzzlePiece>();
            InvokeAwake(piece);
            InvokeLifecycle(piece, "OnEnable");

            var slotsRoot = new GameObject("Ice Presentation Slots").transform;
            slotsRoot.SetParent(root.transform, false);
            var iceSlots = GetField<List<SpriteRenderer>>(piece, "iceSlots");
            for (int i = 0; i < 4; i++)
            {
                var slot = new GameObject($"Slot {i}").AddComponent<SpriteRenderer>();
                slot.transform.SetParent(slotsRoot, false);
                slot.enabled = false;
                iceSlots.Add(slot);
            }

            var cellVisual = new GameObject("Cell 0").AddComponent<SpriteRenderer>();
            cellVisual.transform.SetParent(root.transform, false);
            cellVisual.sprite = overlaySprite;
            var cellCollider = new GameObject("Cell 0 Col").AddComponent<BoxCollider2D>();
            cellCollider.transform.SetParent(root.transform, false);

            SetField(piece, "iceSlotsRoot", slotsRoot);
            SetField(piece, "bombOverlaySprite", overlaySprite);
            SetField(piece, "bombFuseCordSprite", cordSprite);
            SetField(piece, "bombFuseOverlayMaterial", overlayMaterial);
            SetField(piece, "bombFuseCordMaterial", cordMaterial);
            SetField(piece, "collisionCells", new List<BoxCollider2D> { cellCollider });
            SetField(piece, "collisionCellVisuals", new List<SpriteRenderer> { cellVisual });
            SetField(piece, "fullCollisionCellSizes", new List<Vector2> { Vector2.one });

            AttachBombCounter(piece, root.transform, out counterRenderer, out initialCounterMaterial);
            ExpectEditModeCounterMaterialError();

            piece.ConfigureBomb(true, 10f);

            var overlayBlock = new MaterialPropertyBlock();
            SpriteRenderer overlayRenderer = GetField<SpriteRenderer>(piece, "bombOverlayRenderer");
            overlayRenderer.GetPropertyBlock(overlayBlock);
            Assert.That(overlayBlock.GetTexture("_MainTex"), Is.EqualTo(overlayTex));

            var cordBlock = new MaterialPropertyBlock();
            SpriteRenderer cordRenderer = GetField<SpriteRenderer>(piece, "bombFuseCordRenderer");
            cordRenderer.GetPropertyBlock(cordBlock);
            Assert.That(cordBlock.GetTexture("_MainTex"), Is.EqualTo(cordTex));

            board.StartTimer();
            float startVol = fuseSource.volume;
            piece.TickBombTimer(5f);
            float midVol = fuseSource.volume;
            piece.TickBombTimer(4f);
            float lateVol = fuseSource.volume;

            Assert.That(startVol, Is.EqualTo(.25f).Within(.02f));
            Assert.That(midVol, Is.GreaterThan(startVol + .15f));
            Assert.That(lateVol, Is.GreaterThan(midVol + .15f));
            Assert.That(lateVol, Is.LessThanOrEqualTo(1f));
        }
        finally
        {
            DOTween.KillAll();
            GravityPuzzle.Infrastructure.Services.SoundFeedbackRuntime.Release(sfxSource, null, null, fuseSource);
            InvokeLifecycle(root.GetComponent<PuzzlePiece>(), "OnDisable");
            InvokeLifecycle(boardGo.GetComponent<PrototypeBoard>(), "OnDisable");
            DestroyRootAndInstantiatedMaterial(root, counterRenderer, initialCounterMaterial);
            Object.DestroyImmediate(audioGo);
            Object.DestroyImmediate(boardGo);
            Object.DestroyImmediate(tweenConfig);
            Object.DestroyImmediate(soundConfig);
            if (overlayMaterial != null) Object.DestroyImmediate(overlayMaterial);
            if (cordMaterial != null) Object.DestroyImmediate(cordMaterial);
            Object.DestroyImmediate(overlaySprite);
            Object.DestroyImmediate(cordSprite);
            Object.DestroyImmediate(clip);
            Object.DestroyImmediate(overlayTex);
            Object.DestroyImmediate(cordTex);
        }
    }

    [Test]
    public void HammerHitOnLock_TargetsLockBadgeCenter_AndSplitsLockInTwoHalves()
    {
        var root = new GameObject("Hammer lock split test");
        var lockTex = new Texture2D(16, 16);
        var cellTex = new Texture2D(16, 16);
        Sprite lockSprite = Sprite.Create(lockTex, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);
        Sprite cellSprite = Sprite.Create(cellTex, new Rect(0f, 0f, 16f, 16f), new Vector2(.5f, .5f), 16f);
        TweenConfig tweenConfig = ScriptableObject.CreateInstance<TweenConfig>();
        Material splitMaterial = new Material(Shader.Find("Sprites/Default"));

        try
        {
            var fallView = root.AddComponent<PieceGridFallView>();
            typeof(PieceGridFallView)
                .GetField("tweenConfig", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(fallView, tweenConfig);

            var piece = root.AddComponent<PuzzlePiece>();
            var slotsRoot = new GameObject("Ice Presentation Slots").transform;
            slotsRoot.SetParent(root.transform, false);
            for (int i = 0; i < 6; i++)
            {
                var slot = new GameObject($"Slot {i}").AddComponent<SpriteRenderer>();
                slot.transform.SetParent(slotsRoot, false);
                slot.enabled = false;
            }

            var cellVisual = new GameObject("Cell 0").AddComponent<SpriteRenderer>();
            cellVisual.transform.SetParent(root.transform, false);
            cellVisual.transform.position = new Vector3(1.5f, 2.5f, 0f);
            cellVisual.sprite = cellSprite;

            InvokeAwake(piece);
            SetField(piece, "collisionCellVisuals", new List<SpriteRenderer> { cellVisual });
            SetField(piece, "fullCollisionCellSizes", new List<Vector2> { Vector2.one });
            SetField(piece, "lockBadgeSprite", lockSprite);
            SetField(piece, "keyLockBadgeFill", 1f);
            SetField(piece, "keyLockBadgeColor", Color.yellow);
            SetField(piece, "bombDefuseSplitMaterial", splitMaterial);
            SetField(piece, "<IsKeyLocked>k__BackingField", true);
            SetField(piece, "<KeyLinkId>k__BackingField", "k1");

            piece.RefreshKeyLockBadge();

            Assert.That(piece.TryGetLockVisualImpactPoint(out Vector2 impactPoint), Is.True);
            Assert.That(impactPoint.x, Is.EqualTo(1.5f).Within(.001f));
            Assert.That(impactPoint.y, Is.EqualTo(2.5f).Within(.001f));

            // While frozen, the Lock icon is hidden and Hammer must not aim at a stale badge point.
            SetField(piece, "<IsFrozen>k__BackingField", true);
            piece.RefreshKeyLockBadge();
            Assert.That(piece.TryGetLockVisualImpactPoint(out _), Is.False);

            SetField(piece, "<IsFrozen>k__BackingField", false);
            piece.RefreshKeyLockBadge();
            Assert.That(piece.TryGetLockVisualImpactPoint(out impactPoint), Is.True);

            Assert.That(piece.TryReleaseKeyLock(false, splitBadge: true), Is.True);
            Assert.That(piece.IsKeyLocked, Is.False);

            var iceSlots = GetField<List<SpriteRenderer>>(piece, "iceSlots");
            SpriteRenderer leftHalf = null;
            SpriteRenderer rightHalf = null;
            for (int i = 0; i < iceSlots.Count; i++)
            {
                if (iceSlots[i].gameObject.name == "Lock Break Left")
                    leftHalf = iceSlots[i];
                else if (iceSlots[i].gameObject.name == "Lock Break Right")
                    rightHalf = iceSlots[i];
                else if (i > 0)
                    Assert.That(iceSlots[i].enabled, Is.False);
            }

            Assert.That(leftHalf, Is.Not.Null);
            Assert.That(rightHalf, Is.Not.Null);
            Assert.That(leftHalf.enabled, Is.True);
            Assert.That(rightHalf.enabled, Is.True);
            Assert.That(leftHalf.sharedMaterial, Is.SameAs(splitMaterial));
            Assert.That(rightHalf.sharedMaterial, Is.SameAs(splitMaterial));
            Assert.That(leftHalf.color, Is.EqualTo(Color.yellow));
            Assert.That(rightHalf.color, Is.EqualTo(Color.yellow));

            InvokeLifecycle(piece, "OnDisable");
            Assert.That(leftHalf.enabled, Is.False);
            Assert.That(rightHalf.enabled, Is.False);
        }
        finally
        {
            DOTween.KillAll();
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(tweenConfig);
            Object.DestroyImmediate(splitMaterial);
            Object.DestroyImmediate(lockSprite);
            Object.DestroyImmediate(cellSprite);
            Object.DestroyImmediate(lockTex);
            Object.DestroyImmediate(cellTex);
        }
    }

    [Test]
    public void IceCountdown_WaitsUntilMapExitedPieceReachesShredder()
    {
        var boardGo = new GameObject("Ice Shredder Timing Board");
        var exitingGo = new GameObject("Exiting Piece");
        var secondGo = new GameObject("Second Piece");
        var iceGo = new GameObject("Ice Piece");
        try
        {
            PrototypeBoard board = boardGo.AddComponent<PrototypeBoard>();
            InvokeLifecycle(board, "OnEnable");
            GravityBoardGrid grid = new GravityBoardGrid(8, 12);
            var cell = new List<GridCoordinate> { new GridCoordinate(0, 0) };
            PieceModel exitingModel = new PieceModel(1, new GridCoordinate(0, 0), default, cell);
            PieceModel secondModel = new PieceModel(2, new GridCoordinate(1, 0), default, cell);
            PieceModel iceModel = new PieceModel(3, new GridCoordinate(0, 4), default, cell);
            grid.TryPlace(exitingModel);
            grid.TryPlace(secondModel);
            grid.TryPlace(iceModel);

            var snapshot = new LevelBoardSnapshot(
                grid,
                new List<PieceModel> { exitingModel, secondModel, iceModel },
                new List<LevelBoardSnapshotIssue>());
            board.InitializeBoardSnapshot(snapshot);

            PuzzlePiece exitingPiece = exitingGo.AddComponent<PuzzlePiece>();
            exitingPiece.ConfigureSourcePieceId(1);
            InvokeLifecycle(exitingPiece, "OnEnable");
            PuzzlePiece secondPiece = secondGo.AddComponent<PuzzlePiece>();
            secondPiece.ConfigureSourcePieceId(2);
            InvokeLifecycle(secondPiece, "OnEnable");
            PuzzlePiece icePiece = iceGo.AddComponent<PuzzlePiece>();
            icePiece.ConfigureSourcePieceId(3);
            icePiece.ConfigureFreeze(2);
            InvokeLifecycle(icePiece, "OnEnable");

            Assert.That(board.DestroyedPieceCount, Is.EqualTo(0));
            Assert.That(icePiece.IsFrozen, Is.True);
            Assert.That(GetField<int>(icePiece, "previousFrozenRemaining"), Is.EqualTo(2));

            // Map exit transitions the piece to OpenFreefall before shredder contact;
            // the Ice counter must stay at 2 while the piece is still falling.
            grid.ClearPiece(exitingModel);
            Assert.That(exitingModel.TrySetState(PieceState.HandoffToPhysics), Is.True);
            Assert.That(exitingModel.TrySetState(PieceState.OpenFreefall), Is.True);
            ((IBoardRuleQueries)board).OnPieceCommittedMapExit(exitingModel, PieceState.Placed);

            Assert.That(exitingPiece.IsMapExitCountersCommitted, Is.True);
            Assert.That(board.DestroyedPieceCount, Is.EqualTo(0));
            Assert.That(icePiece.IsFrozen, Is.True);
            Assert.That(GetField<int>(icePiece, "previousFrozenRemaining"), Is.EqualTo(2));

            // Reaching the shredder cutter triggers ReportDestroyed -> decrements 2 -> 1.
            exitingPiece.ReportDestroyed(wakeGravity: false);
            Assert.That(board.DestroyedPieceCount, Is.EqualTo(1));
            Assert.That(icePiece.IsFrozen, Is.True);
            Assert.That(GetField<int>(icePiece, "previousFrozenRemaining"), Is.EqualTo(1));

            // Second piece reaches the shredder -> Ice thaws (1 -> 0).
            grid.ClearPiece(secondModel);
            Assert.That(secondModel.TrySetState(PieceState.HandoffToPhysics), Is.True);
            Assert.That(secondModel.TrySetState(PieceState.OpenFreefall), Is.True);
            ((IBoardRuleQueries)board).OnPieceCommittedMapExit(secondModel, PieceState.Placed);
            Assert.That(icePiece.IsFrozen, Is.True);

            secondPiece.ReportDestroyed(wakeGravity: false);
            Assert.That(board.DestroyedPieceCount, Is.EqualTo(2));
            Assert.That(icePiece.IsFrozen, Is.False);
        }
        finally
        {
            DOTween.KillAll();
            if (iceGo != null && iceGo.TryGetComponent(out PuzzlePiece ip))
                InvokeLifecycle(ip, "OnDisable");
            if (secondGo != null && secondGo.TryGetComponent(out PuzzlePiece sp))
                InvokeLifecycle(sp, "OnDisable");
            if (exitingGo != null && exitingGo.TryGetComponent(out PuzzlePiece ep))
                InvokeLifecycle(ep, "OnDisable");
            if (boardGo != null && boardGo.TryGetComponent(out PrototypeBoard b))
                InvokeLifecycle(b, "OnDisable");
            Object.DestroyImmediate(iceGo);
            Object.DestroyImmediate(secondGo);
            Object.DestroyImmediate(exitingGo);
            Object.DestroyImmediate(boardGo);
        }
    }
}
