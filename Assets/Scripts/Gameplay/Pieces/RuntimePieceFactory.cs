using System.Collections.Generic;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.VFX;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Pieces
{
    public readonly struct RuntimePieceFragmentCell
    {
        public RuntimePieceFragmentCell(Vector2 localPosition, Vector2 size)
        {
            LocalPosition = localPosition;
            Size = size;
        }

        public Vector2 LocalPosition { get; }
        public Vector2 Size { get; }
    }

    /// <summary>
    /// Presentation-only occupancy snapshot expressed in the level's
    /// authoritative fine-grid coordinates. It exists so selection outlines
    /// can be rebuilt without reading Sprite alpha or physics geometry.
    /// </summary>
    public sealed class RuntimePieceOutlineGrid
    {
        public RuntimePieceOutlineGrid(float cellSize, HashSet<Vector2Int> occupiedCells)
        {
            CellSize = cellSize;
            this.occupiedCells = occupiedCells;
            OccupiedCells = this.occupiedCells;
        }

        public float CellSize { get; }
        public IReadOnlyCollection<Vector2Int> OccupiedCells { get; }
        public bool IsValid => CellSize > 0f && OccupiedCells != null && OccupiedCells.Count > 0;

        public bool Contains(Vector2Int cell) => occupiedCells != null && occupiedCells.Contains(cell);

        private readonly HashSet<Vector2Int> occupiedCells;
    }

    /// <summary>
    /// Renderer-only description of one part of an intact piece. Reveal-area
    /// presentations use this to mirror a future pooled piece without renting
    /// a gameplay root or creating colliders.
    /// </summary>
    public readonly struct RuntimePiecePreviewVisual
    {
        public RuntimePiecePreviewVisual(
            Sprite sprite,
            Material material,
            Color color,
            Vector2 localPosition,
            Vector3 localScale,
            Quaternion localRotation,
            SpriteDrawMode drawMode,
            Vector2 size,
            bool flipX,
            int sortingOrderOffset = 0,
            bool isOverlay = false)
        {
            Sprite = sprite;
            Material = material;
            Color = color;
            LocalPosition = localPosition;
            LocalScale = localScale;
            LocalRotation = localRotation;
            DrawMode = drawMode;
            Size = size;
            FlipX = flipX;
            SortingOrderOffset = sortingOrderOffset;
            IsOverlay = isOverlay;
        }

        public Sprite Sprite { get; }
        public Material Material { get; }
        public Color Color { get; }
        public Vector2 LocalPosition { get; }
        public Vector3 LocalScale { get; }
        public Quaternion LocalRotation { get; }
        public SpriteDrawMode DrawMode { get; }
        public Vector2 Size { get; }
        public bool FlipX { get; }
        public int SortingOrderOffset { get; }
        public bool IsOverlay { get; }
    }
    //arda
    public static class RuntimePieceFactory
    {
        private const string GridBlockName = "Grid Block";
        private const string BlockCellName = "Block Cell";
        private const string HookCellName = "Hook Cell";
        private static readonly int ShaderColorId = Shader.PropertyToID("_Color");
        private static readonly int ShaderShineColorId = Shader.PropertyToID("_ShineColor");

        private static Material sharedOutlineMaterial;
        private static IRuntimePieceRootProvider rootProvider;
        private static PieceVisualConfig pieceVisualConfig;
        private static IIceBlockParticleVfx iceParticleVfx;
        private static IBombFuseParticleVfx bombFuseParticleVfx;
        private static IUnlockBurstVfx unlockBurstVfx;
        private static bool useVoxelShardGrid = false;
        private static readonly HashSet<string> warnedMissingVisualIds = new HashSet<string>();
        private static readonly HashSet<string> warnedMissingPaletteIds = new HashSet<string>();
        private static readonly HashSet<string> warnedUnsupportedPaletteIds = new HashSet<string>();
        private static readonly List<GridOutlineEdge> outlineEdges = new List<GridOutlineEdge>(128);
        private static readonly List<List<Vector2Int>> outlineLoopBuffers = new List<List<Vector2Int>>(8);
        private static readonly List<List<Vector2Int>> outlineLoops = new List<List<Vector2Int>>(8);
        private static readonly List<Vector2> outlineSourcePoints = new List<Vector2>(64);
        private static readonly List<Vector2> outlineContourPoints = new List<Vector2>(96);
        private static readonly List<Color> ropeScissorColorBuffer = new List<Color>(PieceDefinition.MaxRopeScissorCount);

        public static void SetRootProvider(IRuntimePieceRootProvider provider)
        {
            rootProvider = provider ?? throw new System.ArgumentNullException(nameof(provider));
        }

        public static void SetVisualConfig(PieceVisualConfig config)
        {
            pieceVisualConfig = config;
        }

        public static void SetIceParticleVfx(IIceBlockParticleVfx particleVfx)
        {
            iceParticleVfx = particleVfx;
        }

        public static void SetBombFuseParticleVfx(IBombFuseParticleVfx particleVfx)
        {
            bombFuseParticleVfx = particleVfx;
        }

        public static void SetUnlockBurstVfx(IUnlockBurstVfx burstVfx)
        {
            unlockBurstVfx = burstVfx;
        }

        public static void SetPresentationMode(bool useVoxelGrid)
        {
            useVoxelShardGrid = useVoxelGrid;
        }

        /// <summary>
        /// True when this definition has no presentation sprite and therefore
        /// falls back to the legacy VoxelShard grid. Mirrors the decision in
        /// the slot build path so pool sizing matches actual rentals.
        /// </summary>
        public static bool UsesLegacyVoxelPresentation(PieceDefinition definition)
        {
            if (!useVoxelShardGrid || definition == null)
                return false;

            // Hammer fragments always rebuild with the normal fallback sprite,
            // so a missing one makes every piece a potential voxel renter.
            if (GetFallbackSprite(false) == null)
                return true;

            ResolveVisual(definition, out _, out Sprite voxelSprite, out _);
            return voxelSprite == null;
        }

        /// <summary>
        /// Appends the same base sprite composition that an unmodified pooled
        /// piece will receive. This intentionally excludes counters, colliders
        /// and runtime effects because callers use it only as a transient
        /// presentation preview before the real piece is activated.
        /// </summary>
        public static void AppendPreviewVisuals(
            GravityLevelDefinition level,
            PieceDefinition definition,
            List<RuntimePiecePreviewVisual> results)
        {
            if (level == null || definition == null || results == null || !HasBlockCells(definition))
                return;

            ResolveVisual(
                definition,
                out Color visualColor,
                out Sprite modularSprite,
                out Material presentationMaterial);

            bool isFrozenIce = PuzzlePiece.UsesIceCountdown(definition.specialBlockType) &&
                               definition.frozenMoveCount > 0;
            List<PiecePartGeometry> parts = BuildPartGeometry(
                level,
                definition,
                1f / Mathf.Max(1, level.subdivisions),
                out _);

            if (TryAppendWholePreviewVisual(
                    level,
                    definition,
                    parts,
                    visualColor,
                    presentationMaterial,
                    isFrozenIce,
                    results))
            {
                return;
            }

            Material fallbackBaseMaterial = GetFallbackSpriteMaterial();
            if (isFrozenIce && HasIceCoverSprite())
            {
                AppendIceOverlayPreviewVisuals(parts, fallbackBaseMaterial, results, true);
                return;
            }

            Sprite sprite = modularSprite != null ? modularSprite : PrototypeBootstrap.GetSquareSprite();
            if (sprite == null || sprite.bounds.size.x <= 0f || sprite.bounds.size.y <= 0f)
                return;

            Material material = presentationMaterial != null ? presentationMaterial : fallbackBaseMaterial;
            Color color = presentationMaterial != null ? Color.white : visualColor;
            for (int index = 0; index < parts.Count; index++)
            {
                PiecePartGeometry part = parts[index];
                results.Add(new RuntimePiecePreviewVisual(
                    sprite,
                    material,
                    color,
                    part.LocalPosition,
                    new Vector3(
                        part.Size.x / sprite.bounds.size.x,
                        part.Size.y / sprite.bounds.size.y,
                        1f),
                    Quaternion.identity,
                    SpriteDrawMode.Simple,
                    Vector2.one,
                    false));
            }

            if (isFrozenIce)
                AppendIceOverlayPreviewVisuals(parts, fallbackBaseMaterial, results, false);
        }

        /// <summary>
        /// Mirrors <c>PuzzlePiece</c>: a configured ice overlay sprite is the
        /// complete frozen cell surface, so no palette brick is drawn under it.
        /// </summary>
        private static bool HasIceCoverSprite()
        {
            Sprite overlaySprite = pieceVisualConfig != null ? pieceVisualConfig.IceOverlaySprite : null;
            return overlaySprite != null &&
                   overlaySprite.bounds.size.x > 0f &&
                   overlaySprite.bounds.size.y > 0f;
        }

        /// <param name="asSurface">
        /// True when the ice layers replace the brick preview: they then take
        /// the base slot order and cast the cavity shadow themselves.
        /// </param>
        private static void AppendIceOverlayPreviewVisuals(
            IReadOnlyList<PiecePartGeometry> parts,
            Material fallbackMaterial,
            List<RuntimePiecePreviewVisual> results,
            bool asSurface)
        {
            if (parts == null || parts.Count == 0 || results == null)
                return;

            float iceScale = pieceVisualConfig != null ? pieceVisualConfig.ModularIceCellScale : 1f;
            Material iceMaterial = pieceVisualConfig != null && pieceVisualConfig.IceMaterial != null
                ? pieceVisualConfig.IceMaterial
                : fallbackMaterial;
            Sprite overlaySprite = pieceVisualConfig != null ? pieceVisualConfig.IceOverlaySprite : null;
            Color overlayTint = pieceVisualConfig != null
                ? pieceVisualConfig.IceOverlayTint
                : new Color(0.84f, 0.96f, 1f, 0.42f);

            if (overlaySprite != null &&
                overlaySprite.bounds.size.x > 0f &&
                overlaySprite.bounds.size.y > 0f)
            {
                for (int index = 0; index < parts.Count; index++)
                {
                    PiecePartGeometry part = parts[index];
                    results.Add(new RuntimePiecePreviewVisual(
                        overlaySprite,
                        iceMaterial,
                        overlayTint,
                        part.LocalPosition,
                        new Vector3(
                            part.Size.x / overlaySprite.bounds.size.x * iceScale,
                            part.Size.y / overlaySprite.bounds.size.y * iceScale,
                            1f),
                        Quaternion.identity,
                        SpriteDrawMode.Simple,
                        Vector2.one,
                        false,
                        sortingOrderOffset: asSurface ? 0 : 1,
                        isOverlay: !asSurface));
                }

                return;
            }

            Sprite squareSprite = PrototypeBootstrap.GetSquareSprite();
            if (squareSprite == null ||
                squareSprite.bounds.size.x <= 0f ||
                squareSprite.bounds.size.y <= 0f)
            {
                return;
            }

            Color frostTint = pieceVisualConfig != null
                ? pieceVisualConfig.IceFrostTint
                : new Color(0.95f, 0.99f, 1f, 0.34f);

            for (int index = 0; index < parts.Count; index++)
            {
                PiecePartGeometry part = parts[index];
                Vector3 primaryScale = new Vector3(
                    part.Size.x / squareSprite.bounds.size.x * iceScale,
                    part.Size.y / squareSprite.bounds.size.y * iceScale,
                    1f);
                results.Add(new RuntimePiecePreviewVisual(
                    squareSprite,
                    iceMaterial,
                    overlayTint,
                    part.LocalPosition,
                    primaryScale,
                    Quaternion.identity,
                    SpriteDrawMode.Simple,
                    Vector2.one,
                    false,
                    sortingOrderOffset: 1,
                    isOverlay: true));
                results.Add(new RuntimePiecePreviewVisual(
                    squareSprite,
                    iceMaterial,
                    frostTint,
                    part.LocalPosition,
                    new Vector3(primaryScale.x * 0.72f, primaryScale.y * 0.72f, 1f),
                    Quaternion.identity,
                    SpriteDrawMode.Simple,
                    Vector2.one,
                    false,
                    sortingOrderOffset: 2,
                    isOverlay: true));
            }
        }


        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRootProvider()
        {
            rootProvider = null;
            sharedOutlineMaterial = null;
            pieceVisualConfig = null;
            iceParticleVfx = null;
            bombFuseParticleVfx = null;
            unlockBurstVfx = null;
            warnedMissingVisualIds.Clear();
            warnedMissingPaletteIds.Clear();
            warnedUnsupportedPaletteIds.Clear();
        }

        public static PuzzlePiece Create(
            GravityLevelDefinition level,
            PieceDefinition definition,
            int sourcePieceId)
        {
            if (rootProvider == null)
                throw new System.InvalidOperationException(
                    "[PiecePool] RuntimePieceFactory has not been configured by RuntimePieceFactoryBootstrap.");

            if (definition == null)
                throw new System.ArgumentNullException(nameof(definition));

            // The level editor can retain an empty entry after its final cell is
            // removed. It has no geometry to shred, so renting a BlockPiece for
            // it would create an unreachable progress unit.
            if (!HasBlockCells(definition))
            {
                Debug.LogWarning($"[PiecePool] Ignoring empty authored piece '{definition.name}' (id: {sourcePieceId}).");
                return null;
            }

            RuntimePieceRoot root = rootProvider.Create(definition.name);
            using CompositeGeometryBatch geometryBatch = root.Piece.BatchCompositeGeometry();
            ResolveVisual(
                definition,
                out Color visualColor,
                out Sprite voxelSprite,
                out Material presentationMaterial);
            PrepareRoot(root.Piece, level, definition);
            ConfigureBody(root.Piece);
            ConfigureComposite(root.CompositeCollider);

            PieceRuntimeContent content = BuildRuntimeContent(
                root.Piece,
                level,
                definition,
                visualColor,
                voxelSprite,
                presentationMaterial);

            root.CompositeCollider.GenerateGeometry();

            PuzzlePiece puzzlePiece = root.Piece;
            ApplyPieceSetup(
                puzzlePiece,
                level,
                sourcePieceId,
                definition,
                visualColor,
                presentationMaterial,
                root.CompositeCollider,
                content,
                BuildOutlineGrid(level, definition));
            ConfigureWholePiecePresentation(puzzlePiece, level, definition);

            return puzzlePiece;
        }

        public static RuntimePieceRoot RentSplitRoot(
            string pieceName,
            Vector3 position,
            Quaternion rotation,
            Vector3 scale)
        {
            if (rootProvider == null)
                throw new System.InvalidOperationException(
                    "[PiecePool] RuntimePieceFactory has not been configured by RuntimePieceFactoryBootstrap.");

            RuntimePieceRoot root = rootProvider.Create(pieceName);
            using CompositeGeometryBatch geometryBatch = root.Piece.BatchCompositeGeometry();
            root.Transform.SetParent(null, true);
            root.Transform.position = position;
            root.Transform.rotation = rotation;
            root.Transform.localScale = scale;
            ClearGeneratedContent(root.Piece);
            ConfigureComposite(root.CompositeCollider);
            return root;
        }

        /// <summary>
        /// Creates a hammer fragment from the same authored BlockPiece prefab
        /// used by normal level pieces. No live visual or collider hierarchy is
        /// moved between roots.
        /// </summary>
        public static PuzzlePiece CreateFragment(
            string pieceName,
            GravityLevelDefinition level,
            Vector3 position,
            Quaternion rotation,
            Vector3 scale,
            IReadOnlyList<RuntimePieceFragmentCell> cells,
            Color color,
            Material presentationMaterial,
            float remainingProgress)
        {
            if (rootProvider == null)
                throw new System.InvalidOperationException(
                    "[PiecePool] RuntimePieceFactory has not been configured by RuntimePieceFactoryBootstrap.");

            RuntimePieceRoot root = rootProvider.Create(pieceName);
            root.Transform.SetParent(null, true);
            root.Transform.position = position;
            root.Transform.rotation = rotation;
            root.Transform.localScale = scale;
            root.Piece.ConfigurePresentationMaterials(
                presentationMaterial,
                pieceVisualConfig != null ? pieceVisualConfig.IceMaterial : null,
                GetFallbackSpriteMaterial());
            ConfigureFragment(root.Piece, root.Body, root.CompositeCollider, root.Outline,
                level, cells, color, presentationMaterial, remainingProgress);
            return root.Piece;
        }

        /// <summary>
        /// Reuses an existing prefab root for the retained portion of a hammer
        /// hit. Clearing slots first also returns their VoxelShards to the pool.
        /// </summary>
        public static void RebuildFragment(
            PuzzlePiece piece,
            GravityLevelDefinition level,
            IReadOnlyList<RuntimePieceFragmentCell> cells,
            Color color,
            float remainingProgress)
        {
            if (piece == null)
                return;

            ConfigureFragment(piece, piece.Body, piece.CompositeCollider, piece.Outline,
                level, cells, color, piece.PresentationMaterial, remainingProgress);
        }

        public static void ResetPiecePartSlot(PuzzlePiece piece, PiecePartSlot slot)
        {
            if (slot == null)
                return;

            piece?.RemoveVoxelPresentation(slot.VoxelShards);
            slot.ReturnVoxels();
            slot.ResetSlot();
        }

        public static void RefreshOutline(PuzzlePiece piece)
        {
            if (piece == null || piece.Outline == null)
                return;

            ConfigureOutline(piece);
            // Contour rebuilds reset every loop to resting style. Reapply the
            // piece's selection/targeting style so a held piece keeps its glow
            // when an unrelated board event refreshes its presentation.
            piece.ApplyOutlinePresentation();
        }

        /// <summary>
        /// Restores a pooled BlockPiece root to an inert prefab-ready state.
        /// This is the one cleanup point for content generated into authored
        /// slots, presentation tweens, colliders and rigidbody state.
        /// </summary>
        public static void ResetPooledPiece(PuzzlePiece piece)
        {
            if (piece == null)
                return;

            using CompositeGeometryBatch geometryBatch = piece.BatchCompositeGeometry();
            DOTween.Kill(piece.gameObject);
            ClearGeneratedContent(piece);

            piece.ApplyLifecyclePhysicsProfile(PieceState.Despawned);

            if (piece.CompositeCollider != null)
                piece.CompositeCollider.enabled = false;
            piece.ConfigureOutlineGrid(null);
            piece.ClearOutlineRenderers();
        }

        private static void PrepareRoot(
            PuzzlePiece piece,
            GravityLevelDefinition level,
            PieceDefinition definition)
        {
            Transform pieceTransform = piece.transform;
            pieceTransform.position = CellWorldPosition(level, definition.origin);
            pieceTransform.rotation = Quaternion.identity;
            pieceTransform.localScale = Vector3.one;
            ClearGeneratedContent(piece);
        }

        private static void ConfigureBody(PuzzlePiece piece)
        {
            piece?.ApplyLifecyclePhysicsProfile(PieceState.Placed);
        }

        private static void ConfigureFragment(
            PuzzlePiece piece,
            Rigidbody2D body,
            CompositeCollider2D composite,
            LineRenderer outline,
            GravityLevelDefinition level,
            IReadOnlyList<RuntimePieceFragmentCell> cells,
            Color color,
            Material presentationMaterial,
            float remainingProgress)
        {
            if (piece == null || body == null || composite == null || outline == null ||
                level == null || cells == null || cells.Count == 0)
                throw new System.ArgumentException("A hammer fragment requires a configured BlockPiece prefab and at least one cell.");

            if (cells.Count > piece.PartSlotCount)
                throw new System.InvalidOperationException(
                    $"[PiecePool] BlockPiece prefab has {piece.PartSlotCount} part slots but hammer fragment needs {cells.Count}.");

            using CompositeGeometryBatch geometryBatch = piece.BatchCompositeGeometry();
            ClearGeneratedContent(piece);
            ConfigureBody(piece);
            ConfigureComposite(composite);

            List<BoxCollider2D> collisionCells = new List<BoxCollider2D>(cells.Count);
            List<SpriteRenderer> cellVisuals = new List<SpriteRenderer>(cells.Count);
            List<VoxelShard> voxelShards = new List<VoxelShard>(
                cells.Count * VoxelBlockBuilder.Subdivisions * VoxelBlockBuilder.Subdivisions);
            for (int index = 0; index < cells.Count; index++)
            {
                RuntimePieceFragmentCell fragmentCell = cells[index];
                PiecePartSlot slot = piece.GetPartSlot(index);
                BoxCollider2D collider = ConfigurePiecePartSlot(
                    slot,
                    new PiecePartGeometry(BlockCellName, fragmentCell.LocalPosition, fragmentCell.Size),
                    color,
                    GetCellPresentationSprite(GetFallbackSprite(false), fragmentCell.Size),
                    presentationMaterial,
                    GetFallbackSpriteMaterial(),
                    out SpriteRenderer visual,
                    voxelShards);
                collisionCells.Add(collider);
                cellVisuals.Add(visual);
            }

            composite.GenerateGeometry();
            piece.ConfigureOutlineGrid(BuildOutlineGrid(level, cells));
            ConfigureOutline(piece);
            piece.ConfigureProgressUnits(Mathf.Max(1, Mathf.CeilToInt(remainingProgress)));
            piece.ConfigureVisualColor(color);
            piece.ConfigurePresentationMaterials(
                presentationMaterial,
                pieceVisualConfig != null ? pieceVisualConfig.IceMaterial : null,
                GetFallbackSpriteMaterial());
            piece.ConfigureCollisionGeometry(composite, collisionCells, cellVisuals);
            if (voxelShards.Count > 0)
                piece.ConfigureVoxelPresentation(voxelShards);
            else
                piece.ConfigureSolidCellPresentation(cellVisuals);
            piece.ConfigureRemainingProgress(remainingProgress);
            ConfigureOutlinePresentation(piece);
            ConfigureFragmentJoinedPresentation(piece, cells);
            piece.ApplyLifecyclePhysicsProfile(PieceState.Placed);
        }

        /// <summary>
        /// Rebuilds the joined modular skin after a hammer edit. Fragment
        /// colliders remain independent grid cells; only their presentation is
        /// replaced by pooled horizontal/vertical bars so internal rounded caps
        /// cannot create a visible seam between retained neighbours.
        /// </summary>
        private static void ConfigureFragmentJoinedPresentation(
            PuzzlePiece piece,
            IReadOnlyList<RuntimePieceFragmentCell> cells)
        {
            if (piece == null || pieceVisualConfig == null || cells == null || cells.Count < 2)
                return;

            Vector2 moduleSize = cells[0].Size;
            if (moduleSize.x <= Mathf.Epsilon || moduleSize.y <= Mathf.Epsilon)
                return;

            Vector2 minimumEdge = cells[0].LocalPosition - moduleSize * .5f;
            for (int index = 1; index < cells.Count; index++)
            {
                RuntimePieceFragmentCell cell = cells[index];
                if (!Mathf.Approximately(cell.Size.x, moduleSize.x) ||
                    !Mathf.Approximately(cell.Size.y, moduleSize.y))
                    return;

                minimumEdge = Vector2.Min(minimumEdge, cell.LocalPosition - moduleSize * .5f);
            }

            List<Vector2Int> moduleCells = new List<Vector2Int>(cells.Count);
            HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();
            const float alignmentTolerance = .01f;
            for (int index = 0; index < cells.Count; index++)
            {
                Vector2 relativeCenter = cells[index].LocalPosition - minimumEdge;
                float moduleX = relativeCenter.x / moduleSize.x - .5f;
                float moduleY = relativeCenter.y / moduleSize.y - .5f;
                int x = Mathf.RoundToInt(moduleX);
                int y = Mathf.RoundToInt(moduleY);
                if (Mathf.Abs(moduleX - x) > alignmentTolerance ||
                    Mathf.Abs(moduleY - y) > alignmentTolerance)
                    return;

                Vector2Int coordinate = new Vector2Int(x, y);
                if (!occupied.Add(coordinate))
                    return;

                moduleCells.Add(coordinate);
            }

            string shapeKey = BuildNormalizedModuleShapeKey(occupied);
            if (pieceVisualConfig.TryGetShapePresentation(
                    shapeKey,
                    out PieceShapeVisualDefinition visual,
                    out PieceShapeVisualTransform transform) &&
                visual.NormalSprite != null)
            {
                // Prefer the exact atlas silhouette when one exists. In
                // particular, the authored 1x2/2x1 sprites preserve the right
                // stud count; resizing the generated 1x3/3x1 bar would squeeze
                // three modules of artwork into a two-module fragment.
                piece.ConfigureWholePiecePresentation(
                    visual.NormalSprite,
                    visual.IceSprite,
                    transform,
                    false,
                    false,
                    visual.TileNormalSpriteToBounds);
                return;
            }

            piece.ConfigureJoinedModulePresentation(
                moduleCells,
                pieceVisualConfig.NormalFallbackSprite,
                pieceVisualConfig.HorizontalJoinedFallbackSprite,
                pieceVisualConfig.VerticalJoinedFallbackSprite);
        }

        private static string BuildNormalizedModuleShapeKey(HashSet<Vector2Int> occupied)
        {
            int maximumX = 0;
            int maximumY = 0;
            foreach (Vector2Int cell in occupied)
            {
                maximumX = Mathf.Max(maximumX, cell.x);
                maximumY = Mathf.Max(maximumY, cell.y);
            }

            List<string> keys = new List<string>(occupied.Count);
            for (int y = 0; y <= maximumY; y++)
            {
                for (int x = 0; x <= maximumX; x++)
                {
                    if (occupied.Contains(new Vector2Int(x, y)))
                        keys.Add(x + "," + y);
                }
            }

            return string.Join(";", keys);
        }

        // The generation type belongs to the caller's CompositeGeometryBatch.
        private static void ConfigureComposite(CompositeCollider2D pieceComposite)
        {
            pieceComposite.enabled = true;
            pieceComposite.geometryType = CompositeCollider2D.GeometryType.Polygons;
            pieceComposite.edgeRadius = 0f;
        }

        private static void ApplyPieceSetup(
            PuzzlePiece puzzlePiece,
            GravityLevelDefinition level,
            int sourcePieceId,
            PieceDefinition definition,
            Color visualColor,
            Material presentationMaterial,
            CompositeCollider2D pieceComposite,
            PieceRuntimeContent content,
            RuntimePieceOutlineGrid outlineGrid)
        {
            puzzlePiece.ConfigureIceParticleVfx(iceParticleVfx);
            puzzlePiece.ConfigureBombFuseParticleVfx(bombFuseParticleVfx);
            puzzlePiece.ConfigureUnlockBurstVfx(unlockBurstVfx);
            puzzlePiece.ConfigurePresentationMaterials(
                presentationMaterial,
                pieceVisualConfig != null ? pieceVisualConfig.IceMaterial : null,
                GetFallbackSpriteMaterial());

            float baseIceFontSize = pieceVisualConfig != null ? pieceVisualConfig.IceCounterFontSize : .55f;
            float baseBombFontSize = pieceVisualConfig != null ? pieceVisualConfig.BombCounterFontSize : .65f;

            puzzlePiece.Configure(new PieceRuntimeSetup(
                sourcePieceId,
                Mathf.Max(1, content.ProgressUnits),
                visualColor,
                pieceComposite,
                content.CollisionCells,
                content.CollisionCellVisuals,
                pieceVisualConfig != null ? pieceVisualConfig.IceOverlaySprite : null,
                pieceVisualConfig != null ? pieceVisualConfig.IceOverlayTint : new Color(1f, 1f, 1f, .42f),
                pieceVisualConfig != null ? pieceVisualConfig.IceFrostTint : new Color(1f, 1f, 1f, .18f),
                pieceVisualConfig != null ? pieceVisualConfig.BombOverlaySprite : null,
                pieceVisualConfig != null ? pieceVisualConfig.BombOverlayFill : .936f,
                pieceVisualConfig != null ? pieceVisualConfig.BombDefuseSplitMaterial : null,
                pieceVisualConfig != null ? pieceVisualConfig.BombShredderVoxelSubdivisions : 4,
                definition.frozenMoveCount,
                pieceVisualConfig != null ? pieceVisualConfig.IceCounterFont : null,
                baseIceFontSize,
                pieceVisualConfig != null ? pieceVisualConfig.IceCounterTextColor : definition.iceCounterTextColor,
                pieceVisualConfig != null ? pieceVisualConfig.IceCounterOutlineColor : definition.iceCounterOutlineColor,
                pieceVisualConfig != null ? pieceVisualConfig.IceCounterOutlineWidth : definition.iceCounterOutlineWidth,
                pieceVisualConfig != null ? pieceVisualConfig.IceCounterOffset : Vector2.zero,
                pieceVisualConfig != null ? pieceVisualConfig.IceCounterSortingOrder : 50,
                definition.specialBlockType,
                definition.bombTimerSeconds,
                pieceVisualConfig != null ? pieceVisualConfig.BombCounterFont : null,
                baseBombFontSize,
                pieceVisualConfig != null ? pieceVisualConfig.BombCounterTextColor : definition.bombCounterTextColor,
                pieceVisualConfig != null ? pieceVisualConfig.BombCounterOutlineColor : definition.bombCounterOutlineColor,
                pieceVisualConfig != null ? pieceVisualConfig.BombCounterOutlineWidth : definition.bombCounterOutlineWidth,
                pieceVisualConfig != null && pieceVisualConfig.BombCounterOffset != Vector2.zero ? pieceVisualConfig.BombCounterOffset : definition.bombCounterOffset,
                pieceVisualConfig != null ? pieceVisualConfig.BombCounterSortingOrder : 50,
                ResolveKeyLinkId(definition),
                pieceVisualConfig != null ? pieceVisualConfig.KeyBadgeSprite : null,
                pieceVisualConfig != null ? pieceVisualConfig.LockBadgeSprite : null,
                pieceVisualConfig != null ? pieceVisualConfig.KeyLockBadgeFill : .8f,
                GetFallbackSpriteMaterial(),
                ResolveKeyLockColor(definition),
                BuildRopeScissorSetup(level, definition),
                pieceVisualConfig != null ? pieceVisualConfig.BombFuseGlowSprite : null,
                pieceVisualConfig != null ? pieceVisualConfig.BombFuseGlowNormalizedOffset : new Vector2(.24f, .28f),
                pieceVisualConfig != null ? pieceVisualConfig.BombFuseNormalizedOffset : new Vector2(.411f, .354f),
                pieceVisualConfig != null ? pieceVisualConfig.BombFuseScale : .18f,
                pieceVisualConfig != null ? pieceVisualConfig.BombFuseCordSprite : null,
                pieceVisualConfig != null ? pieceVisualConfig.BombFuseCordMaterial : null,
                pieceVisualConfig != null ? pieceVisualConfig.BombFuseOverlayMaterial : null,
                pieceVisualConfig != null ? pieceVisualConfig.BombFuseCordBaseNormalizedOffset : new Vector2(.28f, .34f),
                pieceVisualConfig != null ? pieceVisualConfig.BombFuseCordLengthFraction : .44f,
                pieceVisualConfig != null ? pieceVisualConfig.BombFuseCordAngleDegrees : 28f,
                pieceVisualConfig != null ? pieceVisualConfig.BombFuseStubClipMinNormalized : new Vector2(.26f, .315f)));
            puzzlePiece.ConfigureOutlineGrid(outlineGrid);
            ConfigureOutline(puzzlePiece);
            if (content.VoxelShards != null && content.VoxelShards.Count > 0)
                puzzlePiece.ConfigureVoxelPresentation(content.VoxelShards);
            else if (content.CollisionCellVisuals != null)
                puzzlePiece.ConfigureSolidCellPresentation(content.CollisionCellVisuals);

            ConfigureOutlinePresentation(puzzlePiece);
            puzzlePiece.ApplyLifecyclePhysicsProfile(PieceState.Placed);
        }

        private static string ResolveKeyLinkId(PieceDefinition definition)
        {
            switch (definition.specialBlockType)
            {
                case PieceSpecialBlockType.Key:
                    return definition.pieceId;
                case PieceSpecialBlockType.Lock:
                    return definition.lockKeyPieceId;
                default:
                    return null;
            }
        }

        private static Color ResolveKeyLockColor(PieceDefinition definition)
        {
            if (pieceVisualConfig == null || string.IsNullOrEmpty(ResolveKeyLinkId(definition)))
                return Color.white;

            return pieceVisualConfig.KeyLockBadgeColor;
        }

        /// <summary>Key and Lock blocks swap palettes that would hide their icon.</summary>
        private static string ResolveBlockPaletteId(PieceDefinition definition)
        {
            bool isKeyOrLock = definition.specialBlockType == PieceSpecialBlockType.Key ||
                               definition.specialBlockType == PieceSpecialBlockType.Lock;
            return isKeyOrLock && pieceVisualConfig != null
                ? pieceVisualConfig.ResolveKeyLockBlockPaletteId(definition.paletteId)
                : definition.paletteId;
        }

        /// <summary>
        /// Builds the Scissor/Rope setup. The colour buffer is borrowed only
        /// for the synchronous <see cref="PuzzlePiece.Configure"/> call, which
        /// copies what it keeps.
        /// </summary>
        private static RopeScissorRuntimeSetup BuildRopeScissorSetup(
            GravityLevelDefinition level,
            PieceDefinition definition)
        {
            bool isScissor = definition.specialBlockType == PieceSpecialBlockType.Scissor;
            bool isRope = definition.specialBlockType == PieceSpecialBlockType.Rope;
            if (!isScissor && !isRope)
                return default;

            ropeScissorColorBuffer.Clear();
            List<string> ropeLinks = isRope ? definition.ropeScissorPieceIds : null;
            if (ropeLinks != null)
            {
                for (int index = 0; index < ropeLinks.Count; index++)
                    ropeScissorColorBuffer.Add(ResolveScissorRopeColor(level, ropeLinks[index]));
            }

            return new RopeScissorRuntimeSetup(
                isScissor ? definition.pieceId : null,
                isScissor ? ResolveScissorRopeColor(level, definition.pieceId) : Color.white,
                ropeLinks,
                isRope ? ropeScissorColorBuffer : null,
                pieceVisualConfig != null ? pieceVisualConfig.ScissorBadgeSprite : null,
                pieceVisualConfig != null ? pieceVisualConfig.ScissorBadgeFill : .8f,
                pieceVisualConfig != null ? pieceVisualConfig.RopeBandSprite : null,
                pieceVisualConfig != null ? pieceVisualConfig.RopeBandThicknessFraction : .1f,
                pieceVisualConfig != null ? pieceVisualConfig.RopeBandSpacingFraction : .2f,
                pieceVisualConfig != null ? pieceVisualConfig.RopeBandWidthFill : .94f,
                GetFallbackSpriteMaterial(),
                pieceVisualConfig != null ? pieceVisualConfig.ScissorFlightBladeBackSprite : null,
                pieceVisualConfig != null ? pieceVisualConfig.ScissorFlightBladeFrontSprite : null);
        }

        private static Color ResolveScissorRopeColor(GravityLevelDefinition level, string scissorPieceId)
        {
            if (pieceVisualConfig == null || level == null || string.IsNullOrEmpty(scissorPieceId))
                return Color.white;

            return pieceVisualConfig.GetScissorRopePairColor(level.GetScissorPairIndex(scissorPieceId));
        }

        private static PieceRuntimeContent BuildRuntimeContent(
            PuzzlePiece puzzlePiece,
            GravityLevelDefinition level,
            PieceDefinition definition,
            Color visualColor,
            Sprite voxelSprite,
            Material presentationMaterial)
        {
            float fineCellSize = 1f / level.subdivisions;
            List<PiecePartGeometry> parts = BuildPartGeometry(level, definition, fineCellSize, out int progressUnits);
            GetPiecePartBounds(parts, out Vector2 minimum, out Vector2 maximum);
            if (parts.Count > puzzlePiece.PartSlotCount)
            {
                throw new System.InvalidOperationException(
                    $"[PiecePool] BlockPiece prefab has {puzzlePiece.PartSlotCount} part slots but '{definition.name}' needs {parts.Count}. Add more authored slots before Play.");
            }

            List<BoxCollider2D> collisionCells = new List<BoxCollider2D>(parts.Count);
            List<SpriteRenderer> collisionCellVisuals = new List<SpriteRenderer>(parts.Count);
            List<VoxelShard> voxelShards = new List<VoxelShard>(
                parts.Count * VoxelBlockBuilder.Subdivisions * VoxelBlockBuilder.Subdivisions);
            bool usesModularIce = PuzzlePiece.UsesIceCountdown(definition.specialBlockType) &&
                                  definition.frozenMoveCount > 0;
            float presentationScaleMultiplier = usesModularIce && pieceVisualConfig != null
                ? pieceVisualConfig.ModularIceCellScale
                : 1f;
            for (int index = 0; index < parts.Count; index++)
            {
                PiecePartSlot slot = puzzlePiece.GetPartSlot(index);
                BoxCollider2D collider = ConfigurePiecePartSlot(
                    slot,
                    parts[index],
                    visualColor,
                    GetCellPresentationSprite(voxelSprite, parts[index].Size),
                    presentationMaterial,
                    GetFallbackSpriteMaterial(),
                    out SpriteRenderer cellVisual,
                    voxelShards,
                    presentationScaleMultiplier);
                collisionCells.Add(collider);
                collisionCellVisuals.Add(cellVisual);
            }

            return new PieceRuntimeContent(
                progressUnits,
                collisionCells,
                collisionCellVisuals,
                voxelShards);
        }

        private static void ClearGeneratedContent(PuzzlePiece piece)
        {
            if (piece == null)
                return;

            // A pooled root can previously have carried a complete atlas
            // silhouette. Clear it before restoring modular part slots so a
            // hammer fragment or a new level piece never inherits a stale
            // whole-piece renderer from its former owner.
            piece.ClearWholePiecePresentation();

            IReadOnlyList<PiecePartSlot> partSlots = piece.PartSlots;
            for (int index = 0; index < partSlots.Count; index++)
            {
                PiecePartSlot slot = partSlots[index];
                if (slot == null)
                    continue;

                slot.ReturnVoxels();
                slot.ResetSlot();
            }

            piece.ClearVoxelPresentation();
        }


        /// <summary>Part slots a piece rents: one per whole block, one per loose fine cell.</summary>
        public static int GetRequiredPartSlots(GravityLevelDefinition level, PieceDefinition definition)
        {
            return BuildPartGeometry(level, definition, 1f / level.subdivisions, out _).Count;
        }

        private static List<PiecePartGeometry> BuildPartGeometry(
            GravityLevelDefinition level,
            PieceDefinition definition,
            float fineCellSize,
            out int progressUnits)
        {
            List<PiecePartGeometry> parts = new List<PiecePartGeometry>();
            Dictionary<Vector2Int, int> blockCounts = new Dictionary<Vector2Int, int>();

            for (int index = 0; index < definition.cells.Count; index++)
            {
                PieceCellDefinition cell = definition.cells[index];
                Vector2Int rotated = QuarterTurnUtility.Rotate(cell.localCell, definition.quarterTurns);
                if (cell.type != PieceCellType.Block)
                    continue;

                Vector2Int absolute = definition.origin + rotated;
                Vector2Int gridCell = new Vector2Int(
                    Mathf.FloorToInt((float)absolute.x / level.subdivisions),
                    Mathf.FloorToInt((float)absolute.y / level.subdivisions));
                blockCounts.TryGetValue(gridCell, out int count);
                blockCounts[gridCell] = count + 1;
            }

            HashSet<Vector2Int> completeModules = new HashSet<Vector2Int>();
            int cellsPerModule = level.subdivisions * level.subdivisions;
            foreach (KeyValuePair<Vector2Int, int> blockCount in blockCounts)
            {
                if (blockCount.Value != cellsPerModule)
                    continue;

                completeModules.Add(blockCount.Key);
                Vector2 localPosition =
                    GridCellWorldPosition(level, blockCount.Key) -
                    CellWorldPosition(level, definition.origin);
                parts.Add(new PiecePartGeometry(GridBlockName, localPosition, Vector2.one));
            }

            for (int index = 0; index < definition.cells.Count; index++)
            {
                PieceCellDefinition cell = definition.cells[index];
                Vector2Int rotated = QuarterTurnUtility.Rotate(cell.localCell, definition.quarterTurns);
                Vector2Int absolute = definition.origin + rotated;
                Vector2Int gridCell = new Vector2Int(
                    Mathf.FloorToInt((float)absolute.x / level.subdivisions),
                    Mathf.FloorToInt((float)absolute.y / level.subdivisions));
                if (cell.type == PieceCellType.Block && completeModules.Contains(gridCell))
                    continue;

                Vector2 localPosition = (Vector2)rotated * fineCellSize;
                string partName = cell.type == PieceCellType.Hook ? HookCellName : BlockCellName;
                parts.Add(new PiecePartGeometry(
                    partName,
                    localPosition,
                    Vector2.one * fineCellSize));
            }

            progressUnits = blockCounts.Count;
            return parts;
        }

        private static RuntimePieceOutlineGrid BuildOutlineGrid(
            GravityLevelDefinition level,
            PieceDefinition definition)
        {
            float fineCellSize = 1f / Mathf.Max(1, level.subdivisions);
            HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();
            for (int index = 0; index < definition.cells.Count; index++)
            {
                PieceCellDefinition cell = definition.cells[index];
                Vector2Int rotated = QuarterTurnUtility.Rotate(cell.localCell, definition.quarterTurns);
                occupied.Add(rotated);
            }

            return new RuntimePieceOutlineGrid(fineCellSize, occupied);
        }

        private static RuntimePieceOutlineGrid BuildOutlineGrid(
            GravityLevelDefinition level,
            IReadOnlyList<RuntimePieceFragmentCell> cells)
        {
            float fineCellSize = 1f / Mathf.Max(1, level.subdivisions);
            HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();
            for (int index = 0; index < cells.Count; index++)
            {
                RuntimePieceFragmentCell cell = cells[index];
                int widthInCells = Mathf.Max(1, Mathf.RoundToInt(cell.Size.x / fineCellSize));
                int heightInCells = Mathf.Max(1, Mathf.RoundToInt(cell.Size.y / fineCellSize));
                int minimumX = Mathf.RoundToInt(
                    (cell.LocalPosition.x - cell.Size.x * .5f + fineCellSize * .5f) / fineCellSize);
                int minimumY = Mathf.RoundToInt(
                    (cell.LocalPosition.y - cell.Size.y * .5f + fineCellSize * .5f) / fineCellSize);
                for (int y = 0; y < heightInCells; y++)
                {
                    for (int x = 0; x < widthInCells; x++)
                        occupied.Add(new Vector2Int(minimumX + x, minimumY + y));
                }
            }

            return new RuntimePieceOutlineGrid(fineCellSize, occupied);
        }

        private static bool HasBlockCells(PieceDefinition definition)
        {
            if (definition.cells == null)
                return false;

            for (int index = 0; index < definition.cells.Count; index++)
            {
                if (definition.cells[index].type == PieceCellType.Block)
                    return true;
            }

            return false;
        }

        private static void ConfigureOutline(PuzzlePiece piece)
        {
            RuntimePieceOutlineGrid grid = piece != null ? piece.OutlineGrid : null;
            if (grid == null || !grid.IsValid)
            {
                piece?.ClearOutlineRenderers();
                return;
            }

            TraceOutlineLoops(grid);
            SortOutlineLoops();
            int rendererCount = Mathf.Min(piece.OutlineRendererCount, outlineLoops.Count);
            piece.ClearOutlineRenderers(rendererCount);

            float maximumClearance = grid.CellSize * .45f;
            float outsideClearance = Mathf.Clamp(
                GetSelectedOutlineWidth() * .5f + GetOutlineOuterPadding() - GetOutlineVisualInset(),
                -GetSelectedOutlineWidth() * .5f,
                maximumClearance);
            float cornerRadius = Mathf.Min(GetOutlineCornerRadius(), maximumClearance);
            for (int loopIndex = 0; loopIndex < rendererCount; loopIndex++)
            {
                ConvertGridLoopToLocalPoints(outlineLoops[loopIndex], grid.CellSize, outlineSourcePoints);
                BuildOutlineContour(
                    outlineSourcePoints,
                    cornerRadius,
                    outsideClearance,
                    GetOutlineCornerVertices(),
                    outlineContourPoints);
                ConfigureOutlineRenderer(piece.GetOutlineRenderer(loopIndex), outlineContourPoints);
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (outlineLoops.Count > piece.OutlineRendererCount)
            {
                Debug.LogWarning(
                    $"[PieceOutline] '{piece.name}' produced {outlineLoops.Count} grid loops but its prefab provides " +
                    $"{piece.OutlineRendererCount} outline renderers. The smallest loops were not rendered.",
                    piece);
            }
#endif
        }

        private static void ConfigureOutlineRenderer(LineRenderer outline, IReadOnlyList<Vector2> contour)
        {
            if (outline == null || contour == null || contour.Count < 3)
                return;

            outline.enabled = true;
            outline.useWorldSpace = false;
            outline.loop = true;
            outline.startWidth = GetRestingOutlineWidth();
            outline.endWidth = GetRestingOutlineWidth();
            outline.alignment = LineAlignment.TransformZ;
            outline.numCornerVertices = 0;
            outline.numCapVertices = 0;
            outline.sortingOrder = GetRestingOutlineSortingOrder();
            if (sharedOutlineMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                    sharedOutlineMaterial = new Material(shader) { name = "Shared Outline Material" };
            }

            if (sharedOutlineMaterial != null)
                outline.sharedMaterial = sharedOutlineMaterial;

            outline.startColor = GetRestingOutlineColor();
            outline.endColor = GetRestingOutlineColor();
            outline.positionCount = contour.Count;
            for (int index = 0; index < contour.Count; index++)
            {
                Vector2 point = contour[index];
                outline.SetPosition(index, new Vector3(point.x, point.y, 0f));
            }
        }

        private static void TraceOutlineLoops(RuntimePieceOutlineGrid grid)
        {
            outlineEdges.Clear();
            foreach (Vector2Int cell in grid.OccupiedCells)
            {
                if (!grid.Contains(cell + Vector2Int.down))
                    outlineEdges.Add(new GridOutlineEdge(cell, cell + Vector2Int.right, 0));
                if (!grid.Contains(cell + Vector2Int.right))
                    outlineEdges.Add(new GridOutlineEdge(cell + Vector2Int.right, cell + Vector2Int.one, 1));
                if (!grid.Contains(cell + Vector2Int.up))
                    outlineEdges.Add(new GridOutlineEdge(cell + Vector2Int.one, cell + Vector2Int.up, 2));
                if (!grid.Contains(cell + Vector2Int.left))
                    outlineEdges.Add(new GridOutlineEdge(cell + Vector2Int.up, cell, 3));
            }

            outlineLoops.Clear();
            int loopCount = 0;
            for (int edgeIndex = 0; edgeIndex < outlineEdges.Count; edgeIndex++)
            {
                if (outlineEdges[edgeIndex].Visited)
                    continue;

                List<Vector2Int> loop = GetOutlineLoopBuffer(loopCount++);
                if (!TraceOutlineLoop(edgeIndex, loop))
                    loop.Clear();
                if (loop.Count >= 3)
                {
                    RemoveExactCollinearPoints(loop);
                    if (loop.Count >= 3)
                        outlineLoops.Add(loop);
                }
            }
        }

        private static List<Vector2Int> GetOutlineLoopBuffer(int index)
        {
            while (outlineLoopBuffers.Count <= index)
                outlineLoopBuffers.Add(new List<Vector2Int>(16));

            List<Vector2Int> loop = outlineLoopBuffers[index];
            loop.Clear();
            return loop;
        }

        private static bool TraceOutlineLoop(int firstEdgeIndex, List<Vector2Int> loop)
        {
            int edgeIndex = firstEdgeIndex;
            Vector2Int firstVertex = outlineEdges[firstEdgeIndex].Start;
            int safety = outlineEdges.Count + 1;
            while (safety-- > 0)
            {
                GridOutlineEdge edge = outlineEdges[edgeIndex];
                if (edge.Visited)
                    return false;

                edge.Visited = true;
                outlineEdges[edgeIndex] = edge;
                loop.Add(edge.Start);
                if (edge.End == firstVertex)
                    return true;

                edgeIndex = FindNextOutlineEdge(edge.End, edge.Direction);
                if (edgeIndex < 0)
                    return false;
            }

            return false;
        }

        private static int FindNextOutlineEdge(Vector2Int vertex, int incomingDirection)
        {
            int bestIndex = -1;
            int bestPriority = int.MaxValue;
            for (int index = 0; index < outlineEdges.Count; index++)
            {
                GridOutlineEdge candidate = outlineEdges[index];
                if (candidate.Visited || candidate.Start != vertex)
                    continue;

                int turn = (candidate.Direction - incomingDirection + 4) % 4;
                int priority = turn == 1 ? 0 : turn == 0 ? 1 : turn == 3 ? 2 : 3;
                if (priority >= bestPriority)
                    continue;

                bestPriority = priority;
                bestIndex = index;
            }

            return bestIndex;
        }

        private static void RemoveExactCollinearPoints(List<Vector2Int> loop)
        {
            for (int index = loop.Count - 1; index >= 0 && loop.Count >= 3; index--)
            {
                Vector2Int previous = loop[(index + loop.Count - 1) % loop.Count];
                Vector2Int current = loop[index];
                Vector2Int next = loop[(index + 1) % loop.Count];
                Vector2Int incoming = current - previous;
                Vector2Int outgoing = next - current;
                int cross = incoming.x * outgoing.y - incoming.y * outgoing.x;
                int dot = incoming.x * outgoing.x + incoming.y * outgoing.y;
                if (cross == 0 && dot > 0)
                    loop.RemoveAt(index);
            }
        }

        private static void ConvertGridLoopToLocalPoints(
            IReadOnlyList<Vector2Int> gridLoop,
            float cellSize,
            List<Vector2> localPoints)
        {
            localPoints.Clear();
            for (int index = 0; index < gridLoop.Count; index++)
            {
                Vector2Int vertex = gridLoop[index];
                localPoints.Add(new Vector2(
                    (vertex.x - .5f) * cellSize,
                    (vertex.y - .5f) * cellSize));
            }
        }

        private static void SortOutlineLoops()
        {
            for (int index = 1; index < outlineLoops.Count; index++)
            {
                List<Vector2Int> candidate = outlineLoops[index];
                float candidateArea = GetGridLoopSignedArea(candidate);
                int insertIndex = index - 1;
                while (insertIndex >= 0 && ShouldSortBefore(candidateArea, GetGridLoopSignedArea(outlineLoops[insertIndex])))
                {
                    outlineLoops[insertIndex + 1] = outlineLoops[insertIndex];
                    insertIndex--;
                }

                outlineLoops[insertIndex + 1] = candidate;
            }
        }

        private static bool ShouldSortBefore(float candidateArea, float currentArea)
        {
            bool candidateIsOuter = candidateArea > 0f;
            bool currentIsOuter = currentArea > 0f;
            if (candidateIsOuter != currentIsOuter)
                return candidateIsOuter;

            return Mathf.Abs(candidateArea) > Mathf.Abs(currentArea);
        }

        private static float GetGridLoopSignedArea(IReadOnlyList<Vector2Int> loop)
        {
            float area = 0f;
            for (int index = 0; index < loop.Count; index++)
            {
                Vector2Int current = loop[index];
                Vector2Int next = loop[(index + 1) % loop.Count];
                area += current.x * next.y - next.x * current.y;
            }

            return area * .5f;
        }

        /// <summary>
        /// Produces a presentation-only contour from deterministic grid edges.
        /// Both convex and concave corners receive explicit arc samples. This
        /// keeps the grid silhouette smooth without delegating joins to
        /// LineRenderer or reading a sprite/physics contour.
        /// </summary>
        private static void BuildOutlineContour(
            IReadOnlyList<Vector2> path,
            float requestedRadius,
            float outsideClearance,
            int cornerSegments,
            List<Vector2> contour)
        {
            contour.Clear();
            if (path == null || path.Count < 3)
                return;

            float signedArea = 0f;
            for (int index = 0; index < path.Count; index++)
            {
                Vector2 current = path[index];
                Vector2 next = path[(index + 1) % path.Count];
                signedArea += current.x * next.y - next.x * current.y;
            }

            float winding = signedArea >= 0f ? 1f : -1f;
            // A negative clearance intentionally consumes transparent atlas
            // gutter. It changes only the presentation path; collider and
            // authoritative grid bounds remain untouched.
            float clearance = outsideClearance;
            int segments = Mathf.Max(1, cornerSegments);
            const float minimumEdgeLength = .0001f;
            const float cornerEpsilon = .0001f;

            for (int index = 0; index < path.Count; index++)
            {
                Vector2 previous = path[(index + path.Count - 1) % path.Count];
                Vector2 current = path[index];
                Vector2 next = path[(index + 1) % path.Count];
                Vector2 incoming = current - previous;
                Vector2 outgoing = next - current;
                float incomingLength = incoming.magnitude;
                float outgoingLength = outgoing.magnitude;
                if (incomingLength < minimumEdgeLength || outgoingLength < minimumEdgeLength)
                    continue;

                incoming /= incomingLength;
                outgoing /= outgoingLength;
                Vector2 incomingOutside = GetOutsideNormal(incoming, winding);
                Vector2 outgoingOutside = GetOutsideNormal(outgoing, winding);
                float turn = incoming.x * outgoing.y - incoming.y * outgoing.x;

                if (Mathf.Abs(turn) < cornerEpsilon)
                {
                    AddContourPoint(contour, current + incomingOutside * clearance);
                    continue;
                }

                bool isConvex = turn * winding > 0f;
                if (requestedRadius <= cornerEpsilon)
                {
                    AddContourPoint(
                        contour,
                        IntersectOffsetEdges(
                            current,
                            incoming,
                            incomingOutside,
                            outgoing,
                            outgoingOutside,
                            clearance));
                    continue;
                }

                float radius = Mathf.Min(
                    requestedRadius,
                    Mathf.Max(0f, Mathf.Min(incomingLength, outgoingLength) * .5f - cornerEpsilon));
                if (radius <= cornerEpsilon)
                {
                    AddContourPoint(
                        contour,
                        IntersectOffsetEdges(
                            current,
                            incoming,
                            incomingOutside,
                            outgoing,
                            outgoingOutside,
                            clearance));
                    continue;
                }

                if (!isConvex)
                {
                    AddConcaveCornerArc(
                        contour,
                        current,
                        incoming,
                        outgoing,
                        incomingOutside,
                        outgoingOutside,
                        radius,
                        clearance,
                        winding,
                        segments);
                    continue;
                }

                Vector2 start = current - incoming * radius + incomingOutside * clearance;
                Vector2 end = current + outgoing * radius + outgoingOutside * clearance;
                Vector2 incomingInside = -incomingOutside;
                Vector2 outgoingInside = -outgoingOutside;
                Vector2 bisector = (incomingInside + outgoingInside).normalized;
                float bisectorProjection = Mathf.Abs(Vector2.Dot(bisector, incomingInside));
                if (bisectorProjection < cornerEpsilon)
                {
                    AddContourPoint(contour, start);
                    AddContourPoint(contour, end);
                    continue;
                }

                Vector2 center = current + bisector * (radius / bisectorProjection);
                float arcRadius = Vector2.Distance(center, start);
                float startAngle = Mathf.Atan2(start.y - center.y, start.x - center.x);
                float endAngle = Mathf.Atan2(end.y - center.y, end.x - center.x);
                float arc = winding > 0f
                    ? Mathf.Repeat(endAngle - startAngle, Mathf.PI * 2f)
                    : Mathf.Repeat(startAngle - endAngle, Mathf.PI * 2f);

                for (int segment = 0; segment <= segments; segment++)
                {
                    float angle = startAngle + winding * arc * segment / segments;
                    AddContourPoint(contour, center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * arcRadius);
                }
            }

        }

        private static void AddConcaveCornerArc(
            List<Vector2> contour,
            Vector2 corner,
            Vector2 incoming,
            Vector2 outgoing,
            Vector2 incomingOutside,
            Vector2 outgoingOutside,
            float radius,
            float clearance,
            float winding,
            int segments)
        {
            // A concave turn has no automatic LineRenderer join that can be
            // trusted: its offset-line intersection is the sharp L-notch seen
            // in the game. Use the same tangent distance as exterior corners;
            // the offset changes the circle radius but never its grid anchor.
            float arcRadius = radius - clearance;
            if (arcRadius <= .0001f)
            {
                AddContourPoint(
                    contour,
                    IntersectOffsetEdges(
                        corner,
                        incoming,
                        incomingOutside,
                        outgoing,
                        outgoingOutside,
                        clearance));
                return;
            }

            Vector2 start = corner - incoming * radius + incomingOutside * clearance;
            Vector2 end = corner + outgoing * radius + outgoingOutside * clearance;
            Vector2 center = start + incomingOutside * arcRadius;
            float startAngle = Mathf.Atan2(start.y - center.y, start.x - center.x);
            float endAngle = Mathf.Atan2(end.y - center.y, end.x - center.x);
            float arc = winding > 0f
                ? Mathf.Repeat(startAngle - endAngle, Mathf.PI * 2f)
                : Mathf.Repeat(endAngle - startAngle, Mathf.PI * 2f);

            for (int segment = 0; segment <= segments; segment++)
            {
                float angle = startAngle - winding * arc * segment / segments;
                AddContourPoint(contour, center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * arcRadius);
            }
        }

        private static Vector2 GetOutsideNormal(Vector2 direction, float winding)
        {
            return winding > 0f
                ? new Vector2(direction.y, -direction.x)
                : new Vector2(-direction.y, direction.x);
        }

        private static Vector2 IntersectOffsetEdges(
            Vector2 corner,
            Vector2 incoming,
            Vector2 incomingOutside,
            Vector2 outgoing,
            Vector2 outgoingOutside,
            float clearance)
        {
            Vector2 first = corner + incomingOutside * clearance;
            Vector2 second = corner + outgoingOutside * clearance;
            float denominator = incoming.x * outgoing.y - incoming.y * outgoing.x;
            if (Mathf.Abs(denominator) < .0001f)
                return (first + second) * .5f;

            Vector2 delta = second - first;
            float distance = (delta.x * outgoing.y - delta.y * outgoing.x) / denominator;
            return first + incoming * distance;
        }

        private static void AddContourPoint(List<Vector2> contour, Vector2 point)
        {
            if (contour.Count == 0 || (contour[contour.Count - 1] - point).sqrMagnitude > .00000001f)
                contour.Add(point);
        }

        private static void ConfigureOutlinePresentation(PuzzlePiece piece)
        {
            if (piece == null)
                return;

            piece.ConfigureOutlinePresentation(
                GetRestingOutlineWidth(),
                GetSelectedOutlineWidth(),
                GetRestingOutlineColor(),
                GetSelectedOutlineColor(),
                GetRestingOutlineSortingOrder(),
                GetSelectedOutlineSortingOrder());

        }

        private static float GetRestingOutlineWidth() => pieceVisualConfig != null ? pieceVisualConfig.RestingOutlineWidth : 0.05f;
        private static float GetSelectedOutlineWidth() => pieceVisualConfig != null ? pieceVisualConfig.SelectedOutlineWidth : 0.04f;
        private static Color GetRestingOutlineColor() => pieceVisualConfig != null ? pieceVisualConfig.RestingOutlineColor : Color.black;
        private static Color GetSelectedOutlineColor() => pieceVisualConfig != null ? pieceVisualConfig.SelectedOutlineColor : Color.white;
        private static int GetRestingOutlineSortingOrder() => pieceVisualConfig != null ? pieceVisualConfig.RestingOutlineSortingOrder : 10;
        private static int GetSelectedOutlineSortingOrder() => pieceVisualConfig != null ? pieceVisualConfig.SelectedOutlineSortingOrder : 20;
        private static float GetOutlineCornerRadius() => pieceVisualConfig != null ? pieceVisualConfig.OutlineCornerRadius : .12f;
        private static float GetOutlineOuterPadding() => pieceVisualConfig != null ? pieceVisualConfig.OutlineOuterPadding : 0f;
        private static float GetOutlineVisualInset() => pieceVisualConfig != null ? pieceVisualConfig.OutlineVisualInset : .075f;
        private static int GetOutlineCornerVertices() => pieceVisualConfig != null ? pieceVisualConfig.OutlineCornerVertices : 4;

        private static BoxCollider2D ConfigurePiecePartSlot(
            PiecePartSlot slot,
            PiecePartGeometry part,
            Color color,
            Sprite voxelSprite,
            Material presentationMaterial,
            Material fallbackSpriteMaterial,
            out SpriteRenderer cellVisual,
            List<VoxelShard> voxelShards = null,
            float presentationScaleMultiplier = 1f)
        {
            cellVisual = slot.Visual;
            bool visualUsesSlotTransform = cellVisual.transform == slot.transform;
            slot.transform.localPosition = part.LocalPosition;
            slot.transform.localRotation = Quaternion.identity;
            slot.transform.localScale = Vector3.one;
            if (!visualUsesSlotTransform)
            {
                cellVisual.transform.localPosition = Vector3.zero;
                cellVisual.transform.localRotation = Quaternion.identity;
            }

            Sprite presentationSprite = voxelSprite != null
                ? voxelSprite
                : PrototypeBootstrap.GetSquareSprite();
            cellVisual.sprite = presentationSprite;
            cellVisual.color = presentationMaterial != null ? Color.white : color;
            cellVisual.sharedMaterial = presentationMaterial != null
                ? presentationMaterial
                : fallbackSpriteMaterial;
            cellVisual.flipX = false;
            cellVisual.flipY = false;
            cellVisual.sortingOrder = 5;

            // VoxelShard rendering is retained only for legacy content that
            // has no artist-authored fallback sprite. Rendering a brick atlas
            // through an 8x8 voxel grid produces the old tiny/default voxel
            // appearance. Solid slots are already pooled on BlockPiece and
            // remain the authoritative presentation for all new art.
            bool useLegacyVoxelFallback = useVoxelShardGrid && voxelSprite == null;
            if (useLegacyVoxelFallback)
            {
                // The slot is the VoxelShard parent. Keep it unscaled so
                // each shard's part-size geometry remains in board space.
                if (!visualUsesSlotTransform)
                    cellVisual.transform.localScale = Vector3.one;
                cellVisual.enabled = false;
                VoxelBlockBuilder.BuildVoxelGrid(slot.transform, part.Name, part.Size, color, voxelSprite, voxelShards, slot);
            }
            else
            {
                // Scene_Tuna sprites are authored at their own pixels-per-unit.
                // Scale the presentation to the physical cell's bounds rather
                // than assuming a one-unit sprite. This keeps visual and
                // collider geometry aligned for standard, fragment and ice
                // fallback paths.
                Vector2 spriteBounds = presentationSprite != null
                    ? presentationSprite.bounds.size
                    : Vector2.one;
                Vector3 presentationScale = new Vector3(
                    (spriteBounds.x > 0f ? part.Size.x / spriteBounds.x : part.Size.x) * presentationScaleMultiplier,
                    (spriteBounds.y > 0f ? part.Size.y / spriteBounds.y : part.Size.y) * presentationScaleMultiplier,
                    1f);
                if (visualUsesSlotTransform)
                    slot.transform.localScale = presentationScale;
                else
                    cellVisual.transform.localScale = presentationScale;
                cellVisual.enabled = true;
            }

            BoxCollider2D partCollider = slot.Collision;
            // The authored collider lives on the slot itself (or beneath it).
            // The slot already owns the part offset, so applying that offset to
            // the collider as well moves its hit/physics geometry twice as far
            // as the rendered voxel grid. Besides making collisions incorrect,
            // that left booster taps testing an invisible, displaced shape.
            if (partCollider.transform == slot.transform ||
                partCollider.transform.IsChildOf(slot.transform))
            {
                partCollider.transform.localPosition = Vector3.zero;
            }
            else
            {
                partCollider.transform.localPosition = part.LocalPosition;
            }
            partCollider.transform.localScale = Vector3.one;
            partCollider.size = part.Size;
            partCollider.edgeRadius = 0f;
            partCollider.usedByComposite = true;
            partCollider.enabled = true;
            return partCollider;
        }

        private static void ResolveVisual(
            PieceDefinition definition,
            out Color color,
            out Sprite voxelSprite,
            out Material presentationMaterial)
        {
            bool isFrozenIce = PuzzlePiece.UsesIceCountdown(definition.specialBlockType) &&
                               definition.frozenMoveCount > 0;
            color = definition.color;
            string paletteId = ResolveBlockPaletteId(definition);
            presentationMaterial = ResolvePaletteMaterial(paletteId);
            if (presentationMaterial != null && IsSupportedSpriteMaterial(presentationMaterial))
            {
                color = ResolvePresentationMaterialColor(presentationMaterial, definition.color);
            }
            else if (presentationMaterial != null)
            {
                WarnUnsupportedPaletteMaterial(paletteId, presentationMaterial);
                // An unresolved Shader Graph renders Unity's solid magenta
                // error colour. Keep the authored palette tint and allow the
                // SpriteRenderer default material to render the brick sprite.
                presentationMaterial = null;
            }
            voxelSprite = GetFallbackSprite(isFrozenIce);
            if (string.IsNullOrWhiteSpace(definition.visualId))
                return;

            if (pieceVisualConfig == null ||
                !pieceVisualConfig.TryGet(definition.visualId, out PieceVisualDefinition visual))
            {
                WarnMissingVisualDefinition(definition.visualId);
                return;
            }

            if (presentationMaterial == null)
                color = visual.Tint;
            // ice_block was authored for the retired ice presentation. The
            // new atlas is only valid for an exact shape; all other frozen
            // shapes use the current 1x1 brick plus the generic frost layer.
            // Never reintroduce the old sprite in that fallback path.
            if (!isFrozenIce)
                voxelSprite = visual.Sprite;
        }

        private static Material ResolvePaletteMaterial(string paletteId)
        {
            if (string.IsNullOrWhiteSpace(paletteId))
                return null;

            if (pieceVisualConfig != null &&
                pieceVisualConfig.TryGetPaletteMaterial(paletteId, out Material material))
                return material;

            if (warnedMissingPaletteIds.Add(paletteId))
            {
                string source = pieceVisualConfig == null
                    ? "no PieceVisualConfig is assigned"
                    : $"'{pieceVisualConfig.name}' has no matching palette";
                Debug.LogWarning(
                    $"[PieceVisualConfig] paletteId '{paletteId}' cannot be resolved because {source}. " +
                    "The piece will use its legacy colour until the palette is fixed.");
            }

            return null;
        }

        public static Color ResolvePresentationMaterialColor(Material material, Color fallbackColor)
        {
            if (material == null)
                return new Color(fallbackColor.r, fallbackColor.g, fallbackColor.b, 1f);

            // URP Sprite ShaderGraph palettes store the brick tint in _Color while leaving
            // _BaseColor white, so Material.color can read white instead of the brick colour.
            bool hasCustomColor = material.HasProperty(ShaderColorId);
            Color resolved = hasCustomColor
                ? material.GetColor(ShaderColorId)
                : material.color;

            if (QualitySettings.activeColorSpace == ColorSpace.Linear && hasCustomColor)
                resolved = resolved.gamma;

            resolved.a = 1f;
            if (!IsNearWhite(resolved))
                return resolved;

            if (!IsNearWhite(fallbackColor))
                return new Color(fallbackColor.r, fallbackColor.g, fallbackColor.b, 1f);

            if (material.HasProperty(ShaderShineColorId))
            {
                Color shine = material.GetColor(ShaderShineColorId);
                if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                    shine = shine.gamma;
                shine.a = 1f;
                if (!IsNearWhite(shine))
                    return shine;
            }

            return resolved;
        }

        private static bool IsNearWhite(Color color)
        {
            return color.r > .95f && color.g > .95f && color.b > .95f;
        }

        private static bool IsSupportedSpriteMaterial(Material material)
        {
            return material != null &&
                   material.shader != null &&
                   material.shader.isSupported &&
                   material.shader.name != "Hidden/InternalErrorShader";
        }

        private static Material GetFallbackSpriteMaterial()
        {
            Material fallback = pieceVisualConfig != null
                ? pieceVisualConfig.FallbackSpriteMaterial
                : null;
            return IsSupportedSpriteMaterial(fallback) ? fallback : null;
        }

        private static void WarnUnsupportedPaletteMaterial(string paletteId, Material material)
        {
            string warningKey = string.IsNullOrWhiteSpace(paletteId)
                ? material.name
                : paletteId;
            if (!warnedUnsupportedPaletteIds.Add(warningKey))
                return;

            Debug.LogWarning(
                $"[PieceVisualConfig] Palette '{warningKey}' uses unsupported material " +
                $"'{material.name}'. Rendering with the SpriteRenderer default material and the authored colour instead.");
        }

        private static Sprite GetFallbackSprite(bool isIce)
        {
            if (pieceVisualConfig == null)
                return null;

            if (!isIce)
                return pieceVisualConfig.NormalFallbackSprite;

            // The artist supplied atlas silhouettes for the supported ice
            // shapes, not a standalone 1x1 ice brick. Unsupported ice
            // fragments still need to stay on the new modular presentation;
            // their normal brick is covered by the pooled ice overlay later
            // in the piece setup. Falling back to null here would reactivate
            // the legacy 8x8 voxel path.
            return pieceVisualConfig.IceFallbackSprite != null
                ? pieceVisualConfig.IceFallbackSprite
                : pieceVisualConfig.NormalFallbackSprite;
        }

        private static Sprite GetCellPresentationSprite(Sprite fallbackSprite, Vector2 partSize)
        {
            // A partial, broken or newly authored shape has no whole-piece
            // silhouette. Every pooled slot therefore renders the artist's
            // 1x1 brick at its own board-cell size. This keeps the fallback
            // visually consistent without letting VoxelShard subdivide the
            // brick image again.
            return fallbackSprite;
        }

        private static bool TryAppendWholePreviewVisual(
            GravityLevelDefinition level,
            PieceDefinition definition,
            List<PiecePartGeometry> parts,
            Color visualColor,
            Material presentationMaterial,
            bool isFrozenIce,
            List<RuntimePiecePreviewVisual> results)
        {
            if (pieceVisualConfig == null || parts == null || parts.Count == 0)
                return false;

            List<Vector2Int> moduleCells = new List<Vector2Int>();
            if (!TryGetUniformModuleShape(level, definition, moduleCells, out string shapeKey) ||
                !pieceVisualConfig.TryGetShapePresentation(
                    shapeKey,
                    out PieceShapeVisualDefinition visual,
                    out PieceShapeVisualTransform transform))
            {
                return false;
            }

            bool useModularIce = isFrozenIce &&
                                 (pieceVisualConfig.UseUnifiedModularIce || visual.PreferModularIce);
            bool usesWholeIceSprite = isFrozenIce && visual.IceSprite != null && !useModularIce;
            if (isFrozenIce && !usesWholeIceSprite && HasIceCoverSprite())
            {
                AppendIceOverlayPreviewVisuals(parts, GetFallbackSpriteMaterial(), results, true);
                return true;
            }

            Sprite sprite = usesWholeIceSprite
                ? visual.IceSprite
                : visual.NormalSprite;
            if (sprite == null || visual.PreferModularNormal ||
                sprite.bounds.size.x <= 0f || sprite.bounds.size.y <= 0f)
            {
                return false;
            }

            GetPiecePartBounds(parts, out Vector2 minimum, out Vector2 maximum);
            Vector2 size = maximum - minimum;
            Vector2 center = (minimum + maximum) * .5f;
            bool swapsDimensions = transform.QuarterTurns % 2 != 0;
            bool useTiledSprite = sprite == visual.NormalSprite &&
                                  visual.TileNormalSpriteToBounds &&
                                  transform.QuarterTurns == 0 &&
                                  !transform.FlipX;
            bool useSlicedIceSprite = usesWholeIceSprite && sprite.border != Vector4.zero;
            Vector3 scale;
            Vector2 tiledSize = Vector2.one;
            SpriteDrawMode drawMode = SpriteDrawMode.Simple;
            if (useSlicedIceSprite)
            {
                // Matches PuzzlePiece.RefreshWholePiecePresentation.
                Vector2 localSize = swapsDimensions ? new Vector2(size.y, size.x) : size;
                float moduleScale = Mathf.Min(localSize.x, localSize.y) /
                                    Mathf.Min(sprite.bounds.size.x, sprite.bounds.size.y);
                if (moduleScale <= 0f)
                    return false;

                scale = new Vector3(moduleScale, moduleScale, 1f);
                tiledSize = localSize / moduleScale;
                drawMode = SpriteDrawMode.Sliced;
            }
            else if (useTiledSprite)
            {
                float moduleScale = size.x >= size.y
                    ? size.y / sprite.bounds.size.y
                    : size.x / sprite.bounds.size.x;
                if (moduleScale <= 0f)
                    return false;

                scale = new Vector3(moduleScale, moduleScale, 1f);
                tiledSize = size / moduleScale;
                drawMode = SpriteDrawMode.Tiled;
            }
            else
            {
                scale = new Vector3(
                    (swapsDimensions ? size.y : size.x) / sprite.bounds.size.x,
                    (swapsDimensions ? size.x : size.y) / sprite.bounds.size.y,
                    1f);
            }

            Material fallbackBaseMaterial = GetFallbackSpriteMaterial();
            Material material = usesWholeIceSprite
                ? (pieceVisualConfig.IceMaterial != null ? pieceVisualConfig.IceMaterial : fallbackBaseMaterial)
                : presentationMaterial != null ? presentationMaterial : fallbackBaseMaterial;
            Color color = usesWholeIceSprite || presentationMaterial != null ? Color.white : visualColor;
            results.Add(new RuntimePiecePreviewVisual(
                sprite,
                material,
                color,
                center,
                scale,
                Quaternion.Euler(0f, 0f, transform.QuarterTurns * 90f),
                drawMode,
                tiledSize,
                transform.FlipX));
            if (isFrozenIce && !usesWholeIceSprite)
                AppendIceOverlayPreviewVisuals(parts, fallbackBaseMaterial, results, false);

            return true;
        }

        private static void ConfigureWholePiecePresentation(
            PuzzlePiece piece,
            GravityLevelDefinition level,
            PieceDefinition definition)
        {
            if (piece == null || pieceVisualConfig == null)
                return;

            List<Vector2Int> moduleCells = new List<Vector2Int>();
            if (!TryGetUniformModuleShape(level, definition, moduleCells, out string shapeKey))
                return;

            if (!pieceVisualConfig.TryGetShapePresentation(
                    shapeKey,
                    out PieceShapeVisualDefinition visual,
                    out PieceShapeVisualTransform transform))
            {
                piece.ConfigureJoinedModulePresentation(
                    moduleCells,
                    pieceVisualConfig.NormalFallbackSprite,
                    pieceVisualConfig.HorizontalJoinedFallbackSprite,
                    pieceVisualConfig.VerticalJoinedFallbackSprite);
                return;
            }

            bool isFrozenIce = PuzzlePiece.UsesIceCountdown(definition.specialBlockType) &&
                               definition.frozenMoveCount > 0;
            bool useModularIce = isFrozenIce &&
                                 (pieceVisualConfig.UseUnifiedModularIce ||
                                  visual.PreferModularIce);
            piece.ConfigureWholePiecePresentation(
                visual.NormalSprite,
                visual.IceSprite,
                transform,
                useModularIce,
                visual.PreferModularNormal,
                visual.TileNormalSpriteToBounds);
        }

        /// <summary>
        /// Matches the level's authoritative fine-cell geometry to an atlas
        /// silhouette. Atlas art is authored in module units while levels may
        /// describe the exact same silhouette in four-by-four fine cells.
        /// A candidate is valid only when every atlas module maps to a fully
        /// occupied square of the same scale; irregular damage safely falls
        /// back to the modular presentation.
        /// </summary>
        private static bool TryGetUniformModuleShape(
            GravityLevelDefinition level,
            PieceDefinition definition,
            List<Vector2Int> moduleCells,
            out string shapeKey)
        {
            shapeKey = null;
            moduleCells.Clear();
            if (level == null || definition == null || definition.cells == null ||
                definition.cells.Count == 0)
                return false;

            HashSet<Vector2Int> occupiedCells = new HashSet<Vector2Int>();
            int minimumX = int.MaxValue;
            int minimumY = int.MaxValue;
            int maximumX = int.MinValue;
            int maximumY = int.MinValue;
            for (int index = 0; index < definition.cells.Count; index++)
            {
                PieceCellDefinition cell = definition.cells[index];
                // Hooks and other special cells do not have a compatible
                // brick-atlas silhouette and must retain their own fallback.
                if (cell.type != PieceCellType.Block)
                    return false;

                Vector2Int localCell = QuarterTurnUtility.Rotate(
                    cell.localCell,
                    definition.quarterTurns);
                if (!occupiedCells.Add(localCell))
                    continue;

                minimumX = Mathf.Min(minimumX, localCell.x);
                minimumY = Mathf.Min(minimumY, localCell.y);
                maximumX = Mathf.Max(maximumX, localCell.x);
                maximumY = Mathf.Max(maximumY, localCell.y);
            }

            if (occupiedCells.Count == 0)
                return false;

            int width = maximumX - minimumX + 1;
            int height = maximumY - minimumY + 1;
            // Atlas modules represent authored board cells. Trying arbitrary
            // larger divisors makes a complete 2x2 piece look like one giant
            // 1x1 module and stretches BB_1X1 over all four cells. Use the
            // level's authoritative fine-cell subdivision so visual grouping
            // cannot silently change the piece's structural composition.
            int moduleScale = Mathf.Max(1, level.subdivisions);
            if (width % moduleScale != 0 || height % moduleScale != 0 ||
                occupiedCells.Count % (moduleScale * moduleScale) != 0)
                return false;

            if (!TryBuildUniformScaledShapeKey(
                    occupiedCells,
                    minimumX,
                    minimumY,
                    width,
                    height,
                    moduleScale,
                    moduleCells,
                    out string candidateKey))
                return false;

            shapeKey = candidateKey;
            return true;
        }

        private static bool TryBuildUniformScaledShapeKey(
            HashSet<Vector2Int> occupiedCells,
            int minimumX,
            int minimumY,
            int width,
            int height,
            int scale,
            List<Vector2Int> modules,
            out string shapeKey)
        {
            modules.Clear();
            List<string> moduleKeys = new List<string>();
            for (int moduleY = 0; moduleY < height / scale; moduleY++)
            {
                for (int moduleX = 0; moduleX < width / scale; moduleX++)
                {
                    int occupiedCount = 0;
                    int startX = minimumX + moduleX * scale;
                    int startY = minimumY + moduleY * scale;
                    for (int y = 0; y < scale; y++)
                    {
                        for (int x = 0; x < scale; x++)
                        {
                            if (occupiedCells.Contains(new Vector2Int(startX + x, startY + y)))
                                occupiedCount++;
                        }
                    }

                    if (occupiedCount == 0)
                        continue;
                    if (occupiedCount != scale * scale)
                    {
                        shapeKey = null;
                        return false;
                    }

                    modules.Add(new Vector2Int(moduleX, moduleY));
                    moduleKeys.Add(moduleX + "," + moduleY);
                }
            }

            // BuildShapeKey in the atlas authoring tool records cells in
            // bottom-to-top row order. Preserve that canonical order here;
            // lexicographic string sorting would place "0,1" before "1,0"
            // and make valid L/T silhouettes miss their authored sprite.
            shapeKey = moduleKeys.Count > 0 ? string.Join(";", moduleKeys) : null;
            return !string.IsNullOrEmpty(shapeKey);
        }

        private static void WarnMissingVisualDefinition(string visualId)
        {
            if (!warnedMissingVisualIds.Add(visualId))
                return;

            string source = pieceVisualConfig == null
                ? "no PieceVisualConfig is assigned"
                : $"'{pieceVisualConfig.name}' has no matching definition";
            Debug.LogWarning(
                $"[PieceVisualConfig] visualId '{visualId}' cannot be resolved because {source}. " +
                "The authored level color is being used as the safe fallback.");
        }

        private static void GetPiecePartBounds(
            List<PiecePartGeometry> parts,
            out Vector2 minimum,
            out Vector2 maximum)
        {
            minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int index = 0; index < parts.Count; index++)
            {
                PiecePartGeometry part = parts[index];
                Vector2 half = part.Size * .5f;
                minimum = Vector2.Min(minimum, part.LocalPosition - half);
                maximum = Vector2.Max(maximum, part.LocalPosition + half);
            }

            if (parts.Count == 0)
            {
                minimum = Vector2.zero;
                maximum = Vector2.one * .01f;
            }
        }

        private static Vector2 CellWorldPosition(GravityLevelDefinition level, Vector2Int cell)
        {
            float fineCellSize = 1f / level.subdivisions;
            return new Vector2(
                -level.boardColumns * .5f + (cell.x + .5f) * fineCellSize,
                -level.boardRows * .5f + (cell.y + .5f) * fineCellSize);
        }

        private static Vector2 GridCellWorldPosition(GravityLevelDefinition level, Vector2Int cell)
        {
            return new Vector2(
                -level.boardColumns * .5f + cell.x + .5f,
                -level.boardRows * .5f + cell.y + .5f);
        }

        private struct GridOutlineEdge
        {
            public GridOutlineEdge(Vector2Int start, Vector2Int end, int direction)
            {
                Start = start;
                End = end;
                Direction = direction;
                Visited = false;
            }

            public Vector2Int Start;
            public Vector2Int End;
            public int Direction;
            public bool Visited;
        }

        private readonly struct PiecePartGeometry
        {
            public PiecePartGeometry(string name, Vector2 localPosition, Vector2 size)
            {
                Name = name;
                LocalPosition = localPosition;
                Size = size;
            }

            public string Name { get; }
            public Vector2 LocalPosition { get; }
            public Vector2 Size { get; }
        }

        private readonly struct PieceRuntimeContent
        {
            public PieceRuntimeContent(
                int progressUnits,
                List<BoxCollider2D> collisionCells,
                List<SpriteRenderer> collisionCellVisuals,
                List<VoxelShard> voxelShards)
            {
                ProgressUnits = progressUnits;
                CollisionCells = collisionCells;
                CollisionCellVisuals = collisionCellVisuals;
                VoxelShards = voxelShards;
            }

            public int ProgressUnits { get; }
            public List<BoxCollider2D> CollisionCells { get; }
            public List<SpriteRenderer> CollisionCellVisuals { get; }
            public List<VoxelShard> VoxelShards { get; }
        }
    }
}
