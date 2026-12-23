using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace GravityPuzzle.Config
{
    [CreateAssetMenu(fileName = "PieceVisualConfig", menuName = "Gravity Puzzle/Config/Piece Visuals")]
    public sealed class PieceVisualConfig : ScriptableObject
    {
        [SerializeField] private List<PieceVisualDefinition> definitions = new List<PieceVisualDefinition>();

        [Header("Material Palette")]
        [Tooltip("Valid SpriteRenderer material used when a prefab or palette material is missing or unsupported. It preserves the level-authored renderer tint.")]
        [SerializeField] private Material fallbackSpriteMaterial;
        [Tooltip("Shared ice material used while an ice silhouette or frost layer is visible.")]
        [SerializeField] private Material iceMaterial;
        [Tooltip("Named palette entries used by level piece definitions. The material owns the brick colour; level definitions do not need a renderer tint.")]
        [SerializeField] private List<PiecePaletteDefinition> paletteDefinitions = new List<PiecePaletteDefinition>();

        [Header("Modular Block Presentation")]
        [Tooltip("Keeps every frozen shape on the same cell-based presentation path. The underlying modules remain identical before and after ice breaks, while optional whole-shape normal art can still appear after thawing.")]
        [SerializeField] private bool useUnifiedModularIce = true;
        [Tooltip("Artist-authored 1x1 brick used when a complete piece has no matching silhouette, including hammer fragments.")]
        [SerializeField] private Sprite normalFallbackSprite;
        [Tooltip("Seamless horizontal three-module bar used to compose connected shapes that have no dedicated atlas silhouette.")]
        [SerializeField] private Sprite horizontalJoinedFallbackSprite;
        [Tooltip("Seamless vertical three-module bar used to compose connected shapes that have no dedicated atlas silhouette.")]
        [SerializeField] private Sprite verticalJoinedFallbackSprite;
        [Tooltip("Artist-authored 1x1 ice block used when a frozen piece has no matching silhouette.")]
        [SerializeField] private Sprite iceFallbackSprite;
        [Tooltip("Small presentation-only overlap for adjacent modular ice cells. It closes transparent sprite gutters without changing board or collider scale.")]
        [SerializeField, Min(1f)] private float modularIceCellScale = 1.045f;
        [Tooltip("Whole-piece atlas sprites keyed by a normalized silhouette. Frozen shapes without a matching ice sprite use the modular brick-and-frost fallback.")]
        [SerializeField] private List<PieceShapeVisualDefinition> shapeDefinitions = new List<PieceShapeVisualDefinition>();

        [Header("Ice Presentation")]
        [Tooltip("Sprite rendered only above pieces whose Block Type is Ice. Leave empty to retain the legacy source-sprite overlay.")]
        [SerializeField] private Sprite iceOverlaySprite;
        [SerializeField] private Color iceOverlayTint = new Color(1f, 1f, 1f, .42f);
        [SerializeField] private Color iceFrostTint = new Color(1f, 1f, 1f, .18f);
        [Tooltip("Shared counter style for every frozen piece. Level assets own the remaining move count, while this config owns its visual language.")]
        [SerializeField] private TMP_FontAsset iceCounterFont;
        [SerializeField, Min(.1f)] private float iceCounterFontSize = .55f;
        [SerializeField] private Color iceCounterTextColor = Color.white;
        [SerializeField] private Color iceCounterOutlineColor = new Color(.055f, .08f, .28f, 1f);
        [SerializeField, Range(0f, 1f)] private float iceCounterOutlineWidth = .22f;
        [SerializeField] private Vector2 iceCounterOffset = Vector2.zero;
        [SerializeField] private int iceCounterSortingOrder = 50;
        [Tooltip("Ice shards thrown when a frozen block breaks free. Empty keeps only the particle poof.")]
        [SerializeField] private IceShatterConfig iceShatterConfig;

        [Header("Bomb Presentation")]
        [Tooltip("Sprite rendered above Bomb blocks. Leave empty to keep their normal piece visual.")]
        [SerializeField] private Sprite bombOverlaySprite;
        [Tooltip("Looping particle prefab played at the tip of an urgent bomb's fuse during the final seconds.")]
        [SerializeField] private ParticleSystem bombFuseParticlePrefab;
        [Tooltip("Normalized offset from the Bomb icon centre to the fuse tip (fraction of sprite bounds).")]
        [SerializeField] private Vector2 bombFuseNormalizedOffset = new Vector2(.411f, .354f);
        [Tooltip("Scale of the Bomb fuse particle effect relative to the Bomb icon size.")]
        [SerializeField, Min(.01f)] private float bombFuseScale = .18f;
        [Tooltip("Optional braided fuse cord sprite attached to the Bomb collar and burned down over the urgency window.")]
        [SerializeField] private Sprite bombFuseCordSprite;
        [Tooltip("Material with BombFuseBurnSprite shader used by the burning fuse cord.")]
        [SerializeField] private Material bombFuseCordMaterial;
        [Tooltip("Optional Bomb overlay material that clips the baked fuse stub past the collar when using BombFuseCordSprite.")]
        [SerializeField] private Material bombFuseOverlayMaterial;
        [Tooltip("Normalized collar anchor offset relative to the Bomb sprite bounds where the fuse cord emerges.")]
        [SerializeField] private Vector2 bombFuseCordBaseNormalizedOffset = new Vector2(.28f, .34f);
        [Tooltip("Fuse cord visual length as a fraction of the Bomb sprite width.")]
        [SerializeField, Min(.05f)] private float bombFuseCordLengthFraction = .44f;
        [Tooltip("Angle in degrees of the fuse cord extending out from the Bomb collar.")]
        [SerializeField] private float bombFuseCordAngleDegrees = 28f;
        [Tooltip("Normalized (x,y) threshold in Bomb sprite bounds past which the baked yellow fuse stub is clipped.")]
        [SerializeField] private Vector2 bombFuseStubClipMinNormalized = new Vector2(.26f, .315f);
        [Tooltip("Optional soft glow sprite drawn over the Bomb fuse tip during urgency. Leave empty when using BombFuseParticlePrefab.")]
        [SerializeField] private Sprite bombFuseGlowSprite;
        [Tooltip("Offset of the fuse glow relative to the Bomb icon bounds (fraction of icon size) when BombFuseGlowSprite is assigned.")]
        [SerializeField] private Vector2 bombFuseGlowNormalizedOffset = new Vector2(.24f, .28f);
        [Tooltip("Atlas-fit factor that preserves Scene Tuna's authored 0.30 Bomb scale on a standard one-cell piece.")]
        [SerializeField, Range(.1f, 1f)] private float bombOverlayFill = .936f;
        [Tooltip("Shared sprite material that clips the two pooled halves of a Bomb icon during Hammer defusal.")]
        [SerializeField] private Material bombDefuseSplitMaterial;
        [Tooltip("Number of visual fragments per Bomb-icon side while it is consumed by the shredder. This affects presentation only.")]
        [SerializeField, Range(2, 8)] private int bombShredderVoxelSubdivisions = 4;
        [SerializeField] private TMP_FontAsset bombCounterFont;
        [Tooltip("Global world-space font size for every Bomb counter. Level assets cannot override this value.")]
        [SerializeField, Min(.1f)] private float bombCounterFontSize = .65f;
        [SerializeField] private Color bombCounterTextColor = Color.white;
        [SerializeField] private Color bombCounterOutlineColor = new Color(.055f, .08f, .28f, 1f);
        [SerializeField, Range(0f, 1f)] private float bombCounterOutlineWidth = .22f;
        [SerializeField] private Vector2 bombCounterOffset = new Vector2(-0.055f, -0.059f);
        [SerializeField] private int bombCounterSortingOrder = 50;

        [Header("Key / Lock Presentation")]
        [Tooltip("Icon rendered at the centre of Key blocks. It flies to its Lock when the Key block is destroyed.")]
        [SerializeField] private Sprite keyBadgeSprite;
        [Tooltip("Icon rendered at the centre of Lock blocks until their Key arrives.")]
        [SerializeField] private Sprite lockBadgeSprite;
        [Tooltip("Fraction of one authored block that the Key and Lock icons fill.")]
        [SerializeField, Range(.1f, 1f)] private float keyLockBadgeFill = .8f;
        [Tooltip("Colour of every Key and Lock icon, including the flying Key.")]
        [SerializeField] private Color keyLockBadgeColor = new Color(1f, .85f, .1f, 1f);
        [Tooltip("Key and Lock blocks whose palette would hide the icon colour render with the replacement palette instead. Presentation only; the level asset keeps its authored palette.")]
        [SerializeField] private PaletteReplacement[] keyLockBlockPaletteReplacements =
        {
            new PaletteReplacement("Yellow", "Purple"),
            new PaletteReplacement("Orange", "Red"),
            new PaletteReplacement("GreenLight", "GreenDark"),
            new PaletteReplacement("White", "BlueDark")
        };

        [Header("Scissor / Rope Presentation")]
        [Tooltip("Icon rendered at the centre of Scissor blocks. It flies to its Rope block when the Scissor block is destroyed.")]
        [SerializeField] private Sprite scissorBadgeSprite;
        [Tooltip("Back blade (tip up-right, handle down-left) of the flying Scissor. Its pivot must be the blade crossing so the blades can close around it. Leave both blades empty to fly the whole icon without a snip.")]
        [SerializeField] private Sprite scissorFlightBladeBackSprite;
        [Tooltip("Front blade (tip up-left, handle down-right) of the flying Scissor, drawn over the back blade. Its pivot must be the blade crossing.")]
        [SerializeField] private Sprite scissorFlightBladeFrontSprite;
        [Tooltip("Straight rope band drawn across a Rope block, one per linked Scissor. Sliced sprites (with borders) keep their caps; others are stretched.")]
        [SerializeField] private Sprite ropeBandSprite;
        [Tooltip("Fraction of one authored block that the Scissor icon fills.")]
        [SerializeField, Range(.1f, 1f)] private float scissorBadgeFill = .8f;
        [Tooltip("Rope band thickness as a fraction of one authored block height.")]
        [SerializeField, Range(.02f, .5f)] private float ropeBandThicknessFraction = .1f;
        [Tooltip("Preferred centre-to-centre distance between rope bands, as a fraction of one block height. Bands are compressed automatically to stay inside the block.")]
        [SerializeField, Range(.05f, 1f)] private float ropeBandSpacingFraction = .2f;
        [Tooltip("Fraction of the covered piece width that each rope band spans.")]
        [SerializeField, Range(.1f, 1f)] private float ropeBandWidthFill = .94f;
        [Tooltip("Sparks of an opened Lock and fibers of a cut rope. Leave empty to open them without particles.")]
        [SerializeField] private UnlockBurstConfig unlockBurstConfig;
        [Tooltip("Colour per Scissor/rope pair, in Scissor order (independent of Key order). A Scissor icon and its rope band share one colour. Keep these mutually distinct; pairs beyond the list reuse it cyclically.")]
        [SerializeField] private Color[] scissorRopePairColors =
        {
            new Color(.9f, .12f, .14f, 1f),
            new Color(.1f, .35f, .95f, 1f),
            new Color(1f, .85f, .1f, 1f),
            new Color(.1f, .75f, .25f, 1f),
            new Color(1f, .5f, .05f, 1f),
            new Color(.6f, .2f, .85f, 1f),
            new Color(.1f, .85f, .9f, 1f),
            new Color(.95f, .3f, .75f, 1f),
            Color.white,
            new Color(.12f, .12f, .16f, 1f)
        };

        [Header("Outline Presentation")]
        [SerializeField, Min(0.001f)] private float restingOutlineWidth = 0.05f;
        [SerializeField, Min(0.001f)] private float selectedOutlineWidth = 0.04f;
        [SerializeField] private Color restingOutlineColor = Color.black;
        [SerializeField] private Color selectedOutlineColor = Color.white;
        [SerializeField] private int restingOutlineSortingOrder = 10;
        [SerializeField] private int selectedOutlineSortingOrder = 20;
        [Tooltip("Radius, in board-cell units, used to round the glow path at exterior piece corners. The path is clamped automatically for small fine-grid cells.")]
        [SerializeField, Min(0f)] private float outlineCornerRadius = .12f;
        [Tooltip("Extra space between the rendered block art and its selection glow. The selected line half-width is added automatically.")]
        [SerializeField, Min(0f)] private float outlineOuterPadding;
        [Tooltip("Known transparent gutter between the grid-cell boundary and visible atlas art. It offsets the line centre inward by this amount while retaining half the line width outside, so the glow meets rather than cuts into the artwork.")]
        [SerializeField, Min(0f)] private float outlineVisualInset = .075f;
        [Tooltip("Segments used to approximate each rounded exterior glow corner.")]
        [SerializeField, Range(1, 8)] private int outlineCornerVertices = 4;

        [Header("Joint Springs Presentation")]
        [Tooltip("Scale multiplier for the joint spiral rings.")]
        [SerializeField, Min(0.01f)] private float springScale = 0.1495036f;
        [Tooltip("Distance from the block center along the seam to each stud (default 0.25).")]
        [SerializeField, Min(0f)] private float springStudOffset = 0.25f;
        [Tooltip("Vertical offset of the holes from sprite center (default 0.099). Adjusts how high or low the rings sit on the studs.")]
        [SerializeField] private float springHoleDepthOffset = 0.099f;
        [Tooltip("General manual nudge offset (X, Y) applied to all spiral positions.")]
        [SerializeField] private Vector2 springPositionOffset = Vector2.zero;
        [Tooltip("Additional manual nudge applied only when pieces are connected side-by-side (horizontal).")]
        [SerializeField] private Vector2 springHorizontalJointOffset = Vector2.zero;
        [Tooltip("Additional manual nudge applied only when pieces are connected vertically.")]
        [SerializeField] private Vector2 springVerticalJointOffset = Vector2.zero;

        public IReadOnlyList<PieceVisualDefinition> Definitions => definitions;
        public Material FallbackSpriteMaterial => fallbackSpriteMaterial;
        public Material IceMaterial => iceMaterial;
        public IReadOnlyList<PiecePaletteDefinition> PaletteDefinitions => paletteDefinitions;
        public bool UseUnifiedModularIce => useUnifiedModularIce;
        public Sprite NormalFallbackSprite => normalFallbackSprite;
        public Sprite HorizontalJoinedFallbackSprite => horizontalJoinedFallbackSprite;
        public Sprite VerticalJoinedFallbackSprite => verticalJoinedFallbackSprite;
        public Sprite IceFallbackSprite => iceFallbackSprite;
        public float ModularIceCellScale => Mathf.Max(1f, modularIceCellScale);
        public Sprite IceOverlaySprite => iceOverlaySprite;
        public Color IceOverlayTint => iceOverlayTint;
        public Color IceFrostTint => iceFrostTint;
        public TMP_FontAsset IceCounterFont => iceCounterFont;
        public float IceCounterFontSize => Mathf.Max(.1f, iceCounterFontSize);
        public Color IceCounterTextColor => iceCounterTextColor;
        public Color IceCounterOutlineColor => iceCounterOutlineColor;
        public float IceCounterOutlineWidth => Mathf.Clamp01(iceCounterOutlineWidth);
        public Vector2 IceCounterOffset => iceCounterOffset;
        public int IceCounterSortingOrder => iceCounterSortingOrder;
        public IceShatterConfig IceShatterConfig => iceShatterConfig;
        public Sprite BombOverlaySprite => bombOverlaySprite;
        public ParticleSystem BombFuseParticlePrefab => bombFuseParticlePrefab;
        public Vector2 BombFuseNormalizedOffset => bombFuseNormalizedOffset;
        public float BombFuseScale => Mathf.Max(.01f, bombFuseScale);
        public Sprite BombFuseCordSprite => bombFuseCordSprite;
        public Material BombFuseCordMaterial => bombFuseCordMaterial;
        public Material BombFuseOverlayMaterial => bombFuseOverlayMaterial;
        public Vector2 BombFuseCordBaseNormalizedOffset => bombFuseCordBaseNormalizedOffset;
        public float BombFuseCordLengthFraction => Mathf.Max(.05f, bombFuseCordLengthFraction);
        public float BombFuseCordAngleDegrees => bombFuseCordAngleDegrees;
        public Vector2 BombFuseStubClipMinNormalized => bombFuseStubClipMinNormalized;
        public Sprite BombFuseGlowSprite => bombFuseGlowSprite;
        public Vector2 BombFuseGlowNormalizedOffset => bombFuseGlowNormalizedOffset;
        public float BombOverlayFill => bombOverlayFill;
        public Material BombDefuseSplitMaterial => bombDefuseSplitMaterial;
        public int BombShredderVoxelSubdivisions => Mathf.Clamp(bombShredderVoxelSubdivisions, 2, 8);
        public TMP_FontAsset BombCounterFont => bombCounterFont != null ? bombCounterFont : iceCounterFont;
        public float BombCounterFontSize => Mathf.Max(.1f, bombCounterFontSize);
        public Color BombCounterTextColor => bombCounterTextColor;
        public Color BombCounterOutlineColor => bombCounterOutlineColor;
        public float BombCounterOutlineWidth => Mathf.Clamp01(bombCounterOutlineWidth);
        public Vector2 BombCounterOffset => bombCounterOffset;
        public int BombCounterSortingOrder => bombCounterSortingOrder;
        public Sprite KeyBadgeSprite => keyBadgeSprite;
        public Sprite LockBadgeSprite => lockBadgeSprite;
        public float KeyLockBadgeFill => keyLockBadgeFill;

        public Color KeyLockBadgeColor => keyLockBadgeColor;

        /// <summary>
        /// Palette a Key or Lock block renders with so its icon stays readable;
        /// returns <paramref name="paletteId"/> when no replacement applies.
        /// </summary>
        public string ResolveKeyLockBlockPaletteId(string paletteId)
        {
            if (keyLockBlockPaletteReplacements == null || string.IsNullOrWhiteSpace(paletteId))
                return paletteId;

            for (int index = 0; index < keyLockBlockPaletteReplacements.Length; index++)
            {
                PaletteReplacement replacement = keyLockBlockPaletteReplacements[index];
                if (replacement.FromPaletteId == paletteId && !string.IsNullOrWhiteSpace(replacement.ToPaletteId))
                    return replacement.ToPaletteId;
            }

            return paletteId;
        }

        public Sprite ScissorBadgeSprite => scissorBadgeSprite;
        public Sprite RopeBandSprite => ropeBandSprite;
        public Sprite ScissorFlightBladeBackSprite => scissorFlightBladeBackSprite;
        public Sprite ScissorFlightBladeFrontSprite => scissorFlightBladeFrontSprite;
        public float ScissorBadgeFill => scissorBadgeFill;
        public float RopeBandThicknessFraction => ropeBandThicknessFraction;
        public float RopeBandSpacingFraction => ropeBandSpacingFraction;
        public float RopeBandWidthFill => ropeBandWidthFill;
        public UnlockBurstConfig UnlockBurstConfig => unlockBurstConfig;

        /// <summary>Colour shared by a Scissor and its rope band; pairs beyond the list reuse it cyclically.</summary>
        public Color GetScissorRopePairColor(int pairIndex)
        {
            if (scissorRopePairColors == null || scissorRopePairColors.Length == 0 || pairIndex < 0)
                return Color.white;

            return scissorRopePairColors[pairIndex % scissorRopePairColors.Length];
        }
        public float RestingOutlineWidth => restingOutlineWidth;
        public float SelectedOutlineWidth => selectedOutlineWidth;
        public Color RestingOutlineColor => restingOutlineColor;
        public Color SelectedOutlineColor => selectedOutlineColor;
        public int RestingOutlineSortingOrder => restingOutlineSortingOrder;
        public int SelectedOutlineSortingOrder => selectedOutlineSortingOrder;
        public float OutlineCornerRadius => Mathf.Max(0f, outlineCornerRadius);
        public float OutlineOuterPadding => Mathf.Max(0f, outlineOuterPadding);
        public float OutlineVisualInset => Mathf.Clamp(outlineVisualInset, 0f, .1f);
        public int OutlineCornerVertices => Mathf.Max(1, outlineCornerVertices);
        public float SpringScale => springScale > 0f ? springScale : 0.1495036f;
        public float SpringStudOffset => springStudOffset > 0f ? springStudOffset : 0.25f;
        public float SpringHoleDepthOffset => springHoleDepthOffset;
        public Vector2 SpringPositionOffset => springPositionOffset;
        public Vector2 SpringHorizontalJointOffset => springHorizontalJointOffset;
        public Vector2 SpringVerticalJointOffset => springVerticalJointOffset;

        public bool TryGet(string visualId, out PieceVisualDefinition definition)
        {
            for (int index = 0; index < definitions.Count; index++)
            {
                PieceVisualDefinition candidate = definitions[index];
                if (candidate.VisualId == visualId)
                {
                    definition = candidate;
                    return true;
                }
            }

            definition = default;
            return false;
        }

        public bool TryGetPaletteMaterial(string paletteId, out Material material)
        {
            if (!string.IsNullOrWhiteSpace(paletteId))
            {
                for (int index = 0; index < paletteDefinitions.Count; index++)
                {
                    PiecePaletteDefinition candidate = paletteDefinitions[index];
                    if (candidate.PaletteId == paletteId && candidate.Material != null)
                    {
                        material = candidate.Material;
                        return true;
                    }
                }
            }

            material = null;
            return false;
        }

        public bool TryGetShape(string shapeKey, out PieceShapeVisualDefinition definition)
        {
            for (int index = 0; index < shapeDefinitions.Count; index++)
            {
                PieceShapeVisualDefinition candidate = shapeDefinitions[index];
                if (candidate.ShapeKey == shapeKey)
                {
                    definition = candidate;
                    return true;
                }
            }

            definition = default;
            return false;
        }

        /// <summary>
        /// Finds an artist silhouette for the requested shape without rotating
        /// or mirroring its renderer. Brick lighting is baked into the atlas,
        /// therefore a geometric transform would invert the shadow direction.
        /// Shapes missing an exact authored orientation deliberately use the
        /// modular brick fallback instead.
        /// </summary>
        public bool TryGetShapePresentation(
            string shapeKey,
            out PieceShapeVisualDefinition definition,
            out PieceShapeVisualTransform transform)
        {
            if (TryGetShape(shapeKey, out definition))
            {
                transform = PieceShapeVisualTransform.Identity;
                return true;
            }

            definition = default;
            transform = PieceShapeVisualTransform.Identity;
            return false;
        }
    }

    [Serializable]
    public struct PieceVisualDefinition
    {
        [SerializeField] private string visualId;
        [SerializeField] private Sprite sprite;
        [SerializeField] private Color tint;

        public string VisualId => visualId;
        public Sprite Sprite => sprite;
        public Color Tint => tint;
    }

    /// <summary>
    /// Data-only bridge between a level's semantic palette key and the
    /// artist-authored shared material. Keeping this lookup in the visual
    /// config avoids duplicated material references across every level asset.
    /// </summary>
    [Serializable]
    public struct PiecePaletteDefinition
    {
        [SerializeField] private string paletteId;
        [SerializeField] private Material material;

        public string PaletteId => paletteId;
        public Material Material => material;
    }

    /// <summary>Swaps one palette id for another in a presentation-only context.</summary>
    [Serializable]
    public struct PaletteReplacement
    {
        [SerializeField] private string fromPaletteId;
        [SerializeField] private string toPaletteId;

        public PaletteReplacement(string fromPaletteId, string toPaletteId)
        {
            this.fromPaletteId = fromPaletteId;
            this.toPaletteId = toPaletteId;
        }

        public string FromPaletteId => fromPaletteId;
        public string ToPaletteId => toPaletteId;
    }

    /// <summary>
    /// Presentation-only mapping for an artist-authored silhouette. Runtime
    /// normalizes compatible fine-cell geometry to this module key; it never
    /// affects board occupancy, collisions, or any gameplay decision.
    /// </summary>
    [Serializable]
    public struct PieceShapeVisualDefinition
    {
        [SerializeField] private string shapeKey;
        [SerializeField] private Sprite normalSprite;
        [Tooltip("Optional. When missing, frozen pieces use the modular brick-and-frost fallback rather than this normal silhouette.")]
        [SerializeField] private Sprite iceSprite;
        [Tooltip("Keeps the intact normal piece on its authored 1x1 modules instead of replacing it with one atlas silhouette.")]
        [SerializeField] private bool preferModularNormal;
        [Tooltip("Keeps frozen presentation on full-size 1x1 brick modules instead of covering the shape with an opaque ice silhouette. Use for structures whose per-cell stud detail must remain visible.")]
        [SerializeField] private bool preferModularIce;
        [Tooltip("Renders this silhouette as a bordered tiled sprite so straight pieces can grow without exposing seams between 1x1 modules.")]
        [SerializeField] private bool tileNormalSpriteToBounds;

        public string ShapeKey => shapeKey;
        public Sprite NormalSprite => normalSprite;
        public Sprite IceSprite => iceSprite;
        public bool PreferModularNormal => preferModularNormal;
        public bool PreferModularIce => preferModularIce;
        public bool TileNormalSpriteToBounds => tileNormalSpriteToBounds;
    }

    /// <summary>
    /// Renderer-only transform retained for serialized compatibility. Atlas
    /// matching now returns identity because baked brick lighting must not be
    /// rotated or mirrored at runtime.
    /// </summary>
    public struct PieceShapeVisualTransform
    {
        public static PieceShapeVisualTransform Identity => new PieceShapeVisualTransform(0, false);

        public PieceShapeVisualTransform(int quarterTurns, bool flipX)
        {
            QuarterTurns = (quarterTurns % 4 + 4) % 4;
            FlipX = flipX;
        }

        public int QuarterTurns { get; }
        public bool FlipX { get; }
    }
}
