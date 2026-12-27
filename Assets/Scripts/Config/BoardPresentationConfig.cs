using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Shared art direction for every runtime board. Level assets own their
    /// topology and gameplay values; this asset owns the reusable board skin.
    /// </summary>
    [CreateAssetMenu(fileName = "BoardPresentation", menuName = "Gravity Puzzle/Presentation/Board")]
    public sealed class BoardPresentationConfig : ScriptableObject
    {
        [Header("Palette")]
        [Tooltip("When enabled, every level uses this common board palette instead of an authored per-level background colour.")]
        [SerializeField] private bool overrideLevelBackground = true;
        [SerializeField] private Color backgroundColor = new Color(.035f, .055f, .13f, 1f);
        [SerializeField] private Color alternateBackgroundColor = new Color(.085f, .115f, .22f, 1f);
        [Tooltip("Solid colour outside the playable board. This is shared with the frame and obstacle palette for a continuous environment.")]
        [SerializeField] private Color exteriorColor = new Color(.047f, .032f, .321f, 1f);
        [Tooltip("Tint applied to the environment material behind the grid and below the board.")]
        [SerializeField] private Color environmentTint = Color.white;
        [Tooltip("Material used behind the checker grid to give every generated board the authored environment base.")]
        [SerializeField] private Material environmentBackdropMaterial;
        [Tooltip("Faint motes drifting behind the board. Leave empty for a still background.")]
        [SerializeField] private AmbientParticleConfig ambientParticles;
        [Tooltip("Transparent gradient material used to darken only the outer viewport edges behind the board.")]
        [SerializeField] private Material exteriorEdgeDarkeningMaterial;
        [Tooltip("Width in world units over which the exterior environment gently darkens toward each screen edge.")]
        [SerializeField, Min(.1f)] private float exteriorEdgeDarkeningWidth = 1.25f;
        [Tooltip("Maximum black overlay alpha at the outermost viewport edge.")]
        [SerializeField, Range(0f, .5f)] private float exteriorEdgeDarkeningAlpha = .16f;
        [Tooltip("Dedicated material behind playable grid cells. Keeping this separate from the exterior environment reproduces Scene Tuna's dark board interior without coupling the board to an ice material.")]
        [SerializeField] private Material boardInteriorMaterial;
        [Tooltip("Scalable Scene Tuna panel sprite drawn behind the complete grid. Its rounded corners provide one continuous board contour without assembling decorative edge fragments.")]
        [SerializeField] private Sprite boardInteriorSprite;
        [Tooltip("Presentation-only size added around the grid so the rounded panel remains visible behind the outer cells.")]
        [SerializeField, Min(0f)] private float boardInteriorPadding = .3f;
        [Tooltip("Soft same-hue highlight that fades from the board boundary into the exterior, matching Scene Tuna without introducing a second solid rail colour.")]
        [SerializeField] private Color boardEdgeGlowColor = new Color(.28f, .24f, .68f, .32f);
        [Tooltip("World-space distance over which the board-edge highlight fades into the exterior.")]
        [SerializeField, Range(.02f, .5f)] private float boardEdgeGlowWidth = .16f;
        [Tooltip("Tint applied to the board-interior material behind the checker grid.")]
        [SerializeField] private Color boardInteriorTint = new Color(.07f, .056f, .34f, 1f);
        [Tooltip("Material used by static board modules such as authored obstacles.")]
        [SerializeField] private Material boardBlockMaterial;
        [Tooltip("Base map-atlas module for static gameplay blocks. It is scaled to the authored grid footprint until a dedicated obstacle silhouette is supplied.")]
        [SerializeField] private Sprite staticBlockSprite;
        [Tooltip("Shared tint for static gameplay obstacles. This keeps them in the same palette as the frame instead of retaining per-level placeholder colours.")]
        [SerializeField] private Color staticBlockTint = Color.white;
        [Tooltip("Presentation-only overlap used by merged obstacle strips when no exact connected silhouette exists. Values above one close transparent sprite gutters without changing collision geometry.")]
        [SerializeField, Min(1f)] private float modularStaticBlockScale = 1.03f;
        [Tooltip("Inset from the ends of a shared edge when filling the join between fallback obstacle rectangles. This preserves the authored outer bevel while hiding internal rounded caps.")]
        [SerializeField, Range(0f, .45f)] private float modularStaticBlockJoinInset = .2f;
        [Tooltip("Depth of the presentation-only fill centred across a shared edge between fallback obstacle rectangles.")]
        [SerializeField, Range(.05f, 1f)] private float modularStaticBlockJoinDepth = .14f;
        [Tooltip("Whole map-atlas silhouettes keyed by normalized occupied board cells. Adjacent obstacle cells use these instead of rendering separate 1x1 modules.")]
        [SerializeField] private List<BoardShapeVisualDefinition> staticBlockShapes = new List<BoardShapeVisualDefinition>();
        [Tooltip("Material used by the darker checker-grid cells.")]
        [SerializeField] private Material gridDarkMaterial;
        [Tooltip("Material used by the lighter checker-grid cells.")]
        [SerializeField] private Material gridLightMaterial;
        [Tooltip("Artist-authored grid tile from the map atlas. When empty, the legacy generated square is used.")]
        [SerializeField] private Sprite gridSprite;
        [Tooltip("Designer-adjustable tint multiplied over the dark grid material.")]
        [SerializeField] private Color gridDarkTint = Color.white;
        [Tooltip("Designer-adjustable tint multiplied over the light grid material.")]
        [SerializeField] private Color gridLightTint = Color.white;

        [Header("Lower Screen Continuation")]
        [Tooltip("Extends the solid environment background and side walls from the shredder to the bottom of the gameplay viewport.")]
        [SerializeField] private bool extendPresentationToViewportBottom = true;
        [Tooltip("Continues the same checker tiles below the shredder to the bottom of the gameplay viewport.")]
        [SerializeField] private bool renderGridBelowShredder;
        [Tooltip("Extra world-space coverage below the camera edge so aspect-ratio rounding cannot expose a seam.")]
        [SerializeField, Min(0f)] private float viewportBottomPadding = .35f;
        [Tooltip("Transparent material used for the presentation-only glow around the board edges.")]
        [FormerlySerializedAs("lowerGridDarkeningMaterial")]
        [SerializeField] private Material boardEdgeGlowMaterial;

        [Header("Grid Geometry")]
        [Tooltip("Presentation-only scale of each authored grid tile inside its logical cell. Scene Tuna's tiles use 0.96, exposing the dark board interior in the seams without changing grid rules.")]
        [SerializeField, Range(.8f, 1.05f)] private float gridCellVisualScale = .96f;

        [Header("Camera Framing")]
        [Tooltip("Shared safety margin applied after a level has calculated its camera fit. Keeps the complete board frame visible on every level.")]
        [SerializeField, Min(1f)] private float cameraSizeMultiplier = 1f;
        [Tooltip("Normalized viewport height occupied by the top Timer/Progress HUD, measured from the top of the gameplay viewport.")]
        [SerializeField, Range(.05f, .45f)] private float boardTopViewportInset = .12f;
        [Tooltip("Normalized viewport height occupied by the top HUD when Hard/Very Hard shows the Difficulty tag below the Timer.")]
        [SerializeField, Range(.05f, .45f)] private float difficultyTagTopViewportInset = .145f;
        [Tooltip("Normalized viewport height occupied by the bottom Booster HUD bar, measured from the bottom of the gameplay viewport.")]
        [SerializeField, Range(.05f, .45f)] private float boardBottomViewportInset = .13f;
        [Tooltip("World-space height above the top grid edge reserved for the decorative top frame rail when fitting the camera.")]
        [SerializeField, Min(0f)] private float frameTopAllowance = .55f;
        [Tooltip("World-space width outside each left/right grid edge reserved for the decorative side frame rails when fitting the camera horizontally.")]
        [SerializeField, Min(0f)] private float frameSideAllowance = .42f;
        [Tooltip("Minimum world-space clearance (in grid cells) kept between the top decorative board frame and the bottom of the Timer HUD.")]
        [SerializeField, Min(0f)] private float topHudGapInGridCells = .5f;
        [Tooltip("Minimum world-space clearance (in grid cells) kept between the bottom of the shredder wheels and the top of the Booster HUD bar.")]
        [SerializeField, Min(0f)] private float shredderToBoosterGapInGridCells = 1.5f;
        [Tooltip("When enabled, fits and vertically centers the complete board + shredder block inside the safe band between the top HUD and bottom Booster bar.")]
        [SerializeField] private bool centerBoardAndShredderVertically = true;
        [Tooltip("When enabled, camera framing reserves Screen.safeArea bottom/horizontal cutouts globally (the top HUD insets already include the notch) even when per-level useRuntimeSafeAreaForCameraFit is off.")]
        [SerializeField] private bool respectRuntimeSafeArea = true;

        [Header("Scene Tuna Frame Atlas")]
        [SerializeField] private Sprite topEdge;
        [SerializeField] private Sprite bottomEdge;
        [SerializeField] private Sprite leftEdge;
        [SerializeField] private Sprite rightEdge;
        [SerializeField] private Sprite topLeftCorner;
        [SerializeField] private Sprite topRightCorner;
        [SerializeField] private Sprite bottomLeftCorner;
        [SerializeField] private Sprite bottomRightCorner;
        [Tooltip("Draws short bottom-frame segments beside the shredder opening. Disable for the open-bottom Scene Tuna frame.")]
        [SerializeField] private bool renderBottomEdgeSegments;
        [SerializeField] private Material frameMaterial;
        [SerializeField] private Color frameTint = Color.white;
        [Tooltip("Native Scene Tuna scale used to derive the visual thickness of the frame atlas. Each long edge is rendered as one fitted run so adjacent modules cannot leave seams.")]
        [SerializeField, Min(.1f)] private float frameModuleScale = .5f;
        [Tooltip("Presentation-only thickness of straight frame modules relative to gameplay frame thickness. Collision geometry is unaffected.")]
        [SerializeField, Range(.2f, 1f)] private float frameVisualThicknessMultiplier = .55f;
        [Tooltip("Dedicated thickness for the authored top-edge sprite, whose atlas rect contains more vertical padding than the side modules.")]
        [SerializeField, Range(.1f, 1f)] private float topEdgeVisualThicknessMultiplier = .25f;
        [Tooltip("Moves the authored top-edge sprite into the board to compensate for transparent atlas padding. Collision geometry is unaffected.")]
        [SerializeField, Range(0f, .5f)] private float topEdgeInwardOverlap = .2f;
        [Tooltip("Fine correction from the exact intersection of the adjoining straight edges. Zero joins the corner to both edges; positive values move it outward.")]
        [SerializeField] private Vector2 cornerOutset = Vector2.zero;
        [Tooltip("Moves the top-left corner right and the top-right corner left. The top straight edge is shortened by the same amount so the sprites meet without overlap.")]
        [SerializeField, Min(0f)] private float topCornerHorizontalInset = .25f;
        [Tooltip("Moves both top corners downward. The side edges are shortened by the same amount so the sprites meet without overlap.")]
        [SerializeField, Min(0f)] private float topCornerVerticalInset = .25f;
        [Tooltip("When enabled, uses the scene-authored Tuna modular border GameObjects and suppresses the runtime procedural frame runners.")]
        [SerializeField] private bool useSceneAuthoredBorders = true;

        [Header("Scene Tuna Frame Alignment")]
        [Tooltip("Source-scene corner inset from the grid's top-left and top-right bounds, measured in runtime grid cells.")]
        [SerializeField] private Vector2 sceneTunaCornerInset = new Vector2(.02208f, .0013f);
        [Tooltip("Source-scene top-edge height above the grid and side-edge distance outside the grid, in runtime grid cells.")]
        [SerializeField] private Vector2 sceneTunaEdgeOffset = new Vector2(.3091f, .3234f);
        [Tooltip("Source-scene horizontal edge inset from each grid side, in runtime grid cells.")]
        [SerializeField, Min(0f)] private float sceneTunaTopRunInset = .25325f;
        [Tooltip("Distance from the grid top to the first left and right side module centres, in runtime grid cells.")]
        [SerializeField] private Vector2 sceneTunaFirstSideDrop = new Vector2(1.25455f, .92338f);

        [Header("Board Frame Backdrop")]
        [Tooltip("Independent 9-sliced glow panel rendered behind the board grid. It deliberately does not inherit Frame Tint.")]
        [SerializeField] private Sprite frameBackdropSprite;
        [SerializeField] private Material frameBackdropMaterial;
        [SerializeField] private Color frameBackdropTint = Color.white;
        [Tooltip("Extra world-space coverage around the level bounds for the continuous glow panel.")]
        [SerializeField] private Vector2 frameBackdropPadding = new Vector2(.35f, .35f);
        [Tooltip("Sorting order for the continuous glow panel. It must remain behind grid cells and modular frame artwork.")]
        [SerializeField] private int frameBackdropSortingOrder = -20;

        [Header("Calibrated Frame Roles")]
        [SerializeField] private BoardFrameRolePresentation topLeftFrameRole = new BoardFrameRolePresentation();
        [SerializeField] private BoardFrameRolePresentation topRightFrameRole = new BoardFrameRolePresentation();
        [SerializeField] private BoardFrameRolePresentation bottomLeftFrameRole = new BoardFrameRolePresentation();
        [SerializeField] private BoardFrameRolePresentation bottomRightFrameRole = new BoardFrameRolePresentation();
        [SerializeField] private BoardFrameRolePresentation topFrameRole = new BoardFrameRolePresentation();
        [SerializeField] private BoardFrameRolePresentation bottomFrameRole = new BoardFrameRolePresentation();
        [SerializeField] private BoardFrameRolePresentation leftFrameRole = new BoardFrameRolePresentation();
        [SerializeField] private BoardFrameRolePresentation rightFrameRole = new BoardFrameRolePresentation();

        public bool OverrideLevelBackground => overrideLevelBackground;
        public Color BackgroundColor => backgroundColor;
        public Color AlternateBackgroundColor => alternateBackgroundColor;
        public Color ExteriorColor => exteriorColor;
        public Color EnvironmentTint => environmentTint;
        public float CameraSizeMultiplier => Mathf.Max(1f, cameraSizeMultiplier);
        public float BoardTopViewportInset => Mathf.Clamp(boardTopViewportInset, .05f, .45f);
        public float DifficultyTagTopViewportInset => Mathf.Clamp(difficultyTagTopViewportInset, BoardTopViewportInset, .45f);
        public float ResolveTopViewportInset(bool hasVisibleDifficultyTag) =>
            hasVisibleDifficultyTag ? DifficultyTagTopViewportInset : BoardTopViewportInset;
        public float BoardBottomViewportInset => Mathf.Clamp(boardBottomViewportInset, .05f, .45f);
        public float FrameTopAllowance => Mathf.Max(0f, frameTopAllowance);
        public float FrameSideAllowance => Mathf.Max(0f, frameSideAllowance);
        public float TopHudGapInGridCells => Mathf.Max(0f, topHudGapInGridCells);
        public float ShredderToBoosterGapInGridCells => Mathf.Max(0f, shredderToBoosterGapInGridCells);
        public bool CenterBoardAndShredderVertically => centerBoardAndShredderVertically;
        public bool RespectRuntimeSafeArea => respectRuntimeSafeArea;
        public AmbientParticleConfig AmbientParticles => ambientParticles;
        public Material EnvironmentBackdropMaterial => environmentBackdropMaterial;
        public Material ExteriorEdgeDarkeningMaterial => exteriorEdgeDarkeningMaterial;
        public float ExteriorEdgeDarkeningWidth => Mathf.Max(.1f, exteriorEdgeDarkeningWidth);
        public float ExteriorEdgeDarkeningAlpha => Mathf.Clamp(exteriorEdgeDarkeningAlpha, 0f, .5f);
        public Material BoardInteriorMaterial => boardInteriorMaterial;
        public Sprite BoardInteriorSprite => boardInteriorSprite;
        public float BoardInteriorPadding => Mathf.Max(0f, boardInteriorPadding);
        public Color BoardEdgeGlowColor => boardEdgeGlowColor;
        public float BoardEdgeGlowWidth => Mathf.Clamp(boardEdgeGlowWidth, .02f, .5f);
        public Color BoardInteriorTint => boardInteriorTint;
        public Material BoardBlockMaterial => boardBlockMaterial;
        public Sprite StaticBlockSprite => staticBlockSprite;
        public Color StaticBlockTint => staticBlockTint;
        public float ModularStaticBlockScale => Mathf.Max(1f, modularStaticBlockScale);
        public float ModularStaticBlockJoinInset => Mathf.Clamp(modularStaticBlockJoinInset, 0f, .45f);
        public float ModularStaticBlockJoinDepth => Mathf.Clamp(modularStaticBlockJoinDepth, .05f, 1f);
        public Sprite GridSprite => gridSprite;
        public Color GridDarkTint => gridDarkTint;
        public Color GridLightTint => gridLightTint;
        public bool ExtendPresentationToViewportBottom => extendPresentationToViewportBottom;
        public bool RenderGridBelowShredder => renderGridBelowShredder;
        public float ViewportBottomPadding => Mathf.Max(0f, viewportBottomPadding);
        public Material BoardEdgeGlowMaterial => boardEdgeGlowMaterial;
        public float GridCellVisualScale => Mathf.Clamp(gridCellVisualScale, .8f, 1.05f);
        public bool RenderBottomEdgeSegments => renderBottomEdgeSegments;
        public Material FrameMaterial => frameMaterial;
        public Color FrameTint => frameTint;
        public float FrameModuleScale => Mathf.Max(.1f, frameModuleScale);
        public float FrameVisualThicknessMultiplier => Mathf.Clamp(frameVisualThicknessMultiplier, .2f, 1f);
        public float TopEdgeVisualThicknessMultiplier =>
            Mathf.Clamp(topEdgeVisualThicknessMultiplier, .1f, 1f);
        public float TopEdgeInwardOverlap => Mathf.Clamp(topEdgeInwardOverlap, 0f, .5f);
        public Vector2 CornerOutset => Vector2.Max(Vector2.zero, cornerOutset);
        public float TopCornerHorizontalInset => Mathf.Max(0f, topCornerHorizontalInset);
        public float TopCornerVerticalInset => Mathf.Max(0f, topCornerVerticalInset);
        public bool UseSceneAuthoredBorders => useSceneAuthoredBorders;
        public Vector2 SceneTunaCornerInset => sceneTunaCornerInset;
        public Vector2 SceneTunaEdgeOffset => sceneTunaEdgeOffset;
        public float SceneTunaTopRunInset => Mathf.Max(0f, sceneTunaTopRunInset);
        public Vector2 SceneTunaFirstSideDrop => sceneTunaFirstSideDrop;
        public Sprite FrameBackdropSprite => frameBackdropSprite;
        public Material FrameBackdropMaterial => frameBackdropMaterial;
        public Color FrameBackdropTint => frameBackdropTint;
        public Vector2 FrameBackdropPadding => Vector2.Max(Vector2.zero, frameBackdropPadding);
        public int FrameBackdropSortingOrder => frameBackdropSortingOrder;

        public bool TryGetStaticBlockShape(string shapeKey, out Sprite sprite)
        {
            if (staticBlockShapes == null)
            {
                sprite = null;
                return false;
            }

            for (int index = 0; index < staticBlockShapes.Count; index++)
            {
                BoardShapeVisualDefinition definition = staticBlockShapes[index];
                if (definition.ShapeKey == shapeKey && definition.Sprite != null)
                {
                    sprite = definition.Sprite;
                    return true;
                }
            }

            sprite = null;
            return false;
        }

        public Material GetGridMaterial(bool alternateCell)
        {
            return alternateCell ? gridLightMaterial : gridDarkMaterial;
        }

        public Color GetGridTint(bool alternateCell)
        {
            return alternateCell ? gridLightTint : gridDarkTint;
        }

        public Sprite GetEdgeSprite(BoardFrameEdge edge)
        {
            switch (edge)
            {
                case BoardFrameEdge.Top:
                    return topEdge;
                case BoardFrameEdge.Bottom:
                    return bottomEdge;
                case BoardFrameEdge.Left:
                    return leftEdge;
                case BoardFrameEdge.Right:
                    return rightEdge;
                case BoardFrameEdge.TopLeftCorner:
                    return topLeftCorner;
                case BoardFrameEdge.TopRightCorner:
                    return topRightCorner;
                case BoardFrameEdge.BottomLeftCorner:
                    return bottomLeftCorner;
                case BoardFrameEdge.BottomRightCorner:
                    return bottomRightCorner;
                default:
                    return null;
            }
        }

        public BoardFrameRolePresentation GetFrameRole(BoardFrameEdge edge)
        {
            switch (edge)
            {
                case BoardFrameEdge.Top:
                    return topFrameRole;
                case BoardFrameEdge.Bottom:
                    return bottomFrameRole;
                case BoardFrameEdge.Left:
                    return leftFrameRole;
                case BoardFrameEdge.Right:
                    return rightFrameRole;
                case BoardFrameEdge.TopLeftCorner:
                    return topLeftFrameRole;
                case BoardFrameEdge.TopRightCorner:
                    return topRightFrameRole;
                case BoardFrameEdge.BottomLeftCorner:
                    return bottomLeftFrameRole;
                case BoardFrameEdge.BottomRightCorner:
                    return bottomRightFrameRole;
                default:
                    return null;
            }
        }

    }

    [Serializable]
    public struct BoardShapeVisualDefinition
    {
        [SerializeField] private string shapeKey;
        [SerializeField] private Sprite sprite;

        public string ShapeKey => shapeKey;
        public Sprite Sprite => sprite;
    }

    public enum BoardFrameEdge
    {
        Top,
        Bottom,
        Left,
        Right,
        TopLeftCorner,
        TopRightCorner,
        BottomLeftCorner,
        BottomRightCorner
    }
/// <summary>
/// Per-role presentation calibration. Insets are normalized against the sprite's
/// atlas rectangle and describe transparent padding around the painted artwork.
/// They are deliberately data, rather than inferred at runtime, because source
/// atlas textures are not guaranteed to be readable in player builds.
/// </summary>
[Serializable]
public sealed class BoardFrameRolePresentation
{
    [SerializeField] private Sprite sprite;
    [SerializeField] private Material material;
    [SerializeField] private Color tint = Color.white;
    [Tooltip("Normalized painted-art insets: left, bottom, right, top.")]
    [SerializeField] private Vector4 paintedBoundsInset;
    [Tooltip("World-space correction from the sprite pivot to its painted-art centre.")]
    [SerializeField] private Vector2 paintedBoundsOffset;
    [SerializeField, Min(.01f)] private float sourceScale = 1f;
    [SerializeField, Min(0f)] private float joinInset;
    [SerializeField, Min(0f)] private float overlap = .02f;
    [SerializeField] private int sortingOrder = -8;

    public Sprite Sprite => sprite;
    public Material Material => material;
    public Color Tint => tint;
    public Vector4 PaintedBoundsInset => new Vector4(
        Mathf.Clamp01(paintedBoundsInset.x),
        Mathf.Clamp01(paintedBoundsInset.y),
        Mathf.Clamp01(paintedBoundsInset.z),
        Mathf.Clamp01(paintedBoundsInset.w));
    public Vector2 PaintedBoundsOffset => paintedBoundsOffset;
    public float SourceScale => Mathf.Max(.01f, sourceScale);
    public float JoinInset => Mathf.Max(0f, joinInset);
    public float Overlap => Mathf.Max(0f, overlap);
    public int SortingOrder => sortingOrder;

}
}
