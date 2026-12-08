using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Pieces
{
    public readonly struct PieceRuntimeSetup
    {
        public PieceRuntimeSetup(
            int sourcePieceId,
            int progressUnits,
            Color visualColor,
            CompositeCollider2D compositeCollider,
            List<BoxCollider2D> collisionCells,
            List<SpriteRenderer> collisionCellVisuals,
            Sprite iceOverlaySprite,
            Color iceOverlayTint,
            Color iceFrostTint,
            Sprite bombOverlaySprite,
            float bombOverlayFill,
            Material bombDefuseSplitMaterial,
            int bombShredderVoxelSubdivisions,
            int frozenMoveCount,
            TMP_FontAsset iceCounterFont,
            float iceCounterFontSize,
            Color iceCounterTextColor,
            Color iceCounterOutlineColor,
            float iceCounterOutlineWidth,
            Vector2 iceCounterOffset,
            int iceCounterSortingOrder,
            PieceSpecialBlockType specialBlockType,
            float bombTimerSeconds,
            TMP_FontAsset bombCounterFont,
            float bombCounterFontSize,
            Color bombCounterTextColor,
            Color bombCounterOutlineColor,
            float bombCounterOutlineWidth,
            Vector2 bombCounterOffset,
            int bombCounterSortingOrder,
            string keyLinkId,
            Sprite keyBadgeSprite,
            Sprite lockBadgeSprite,
            float keyLockBadgeFill,
            Material keyLockBadgeMaterial,
            Color keyLockBadgeColor,
            RopeScissorRuntimeSetup ropeScissor = default,
            Sprite bombFuseGlowSprite = null,
            Vector2 bombFuseGlowNormalizedOffset = default,
            Vector2 bombFuseNormalizedOffset = default,
            float bombFuseScale = .18f,
            Sprite bombFuseCordSprite = null,
            Material bombFuseCordMaterial = null,
            Material bombFuseOverlayMaterial = null,
            Vector2 bombFuseCordBaseNormalizedOffset = default,
            float bombFuseCordLengthFraction = .44f,
            float bombFuseCordAngleDegrees = 28f,
            Vector2 bombFuseStubClipMinNormalized = default)
        {
            SourcePieceId = sourcePieceId;
            ProgressUnits = progressUnits;
            VisualColor = visualColor;
            CompositeCollider = compositeCollider;
            CollisionCells = collisionCells;
            CollisionCellVisuals = collisionCellVisuals;
            IceOverlaySprite = iceOverlaySprite;
            IceOverlayTint = iceOverlayTint;
            IceFrostTint = iceFrostTint;
            BombOverlaySprite = bombOverlaySprite;
            BombOverlayFill = bombOverlayFill;
            BombDefuseSplitMaterial = bombDefuseSplitMaterial;
            BombShredderVoxelSubdivisions = bombShredderVoxelSubdivisions;
            FrozenMoveCount = frozenMoveCount;
            IceCounterFont = iceCounterFont;
            IceCounterFontSize = iceCounterFontSize;
            IceCounterTextColor = iceCounterTextColor;
            IceCounterOutlineColor = iceCounterOutlineColor;
            IceCounterOutlineWidth = iceCounterOutlineWidth;
            IceCounterOffset = iceCounterOffset;
            IceCounterSortingOrder = iceCounterSortingOrder;
            SpecialBlockType = specialBlockType;
            BombTimerSeconds = bombTimerSeconds;
            BombCounterFont = bombCounterFont;
            BombCounterFontSize = bombCounterFontSize;
            BombCounterTextColor = bombCounterTextColor;
            BombCounterOutlineColor = bombCounterOutlineColor;
            BombCounterOutlineWidth = bombCounterOutlineWidth;
            BombCounterOffset = bombCounterOffset;
            BombCounterSortingOrder = bombCounterSortingOrder;
            KeyLinkId = keyLinkId;
            KeyBadgeSprite = keyBadgeSprite;
            LockBadgeSprite = lockBadgeSprite;
            KeyLockBadgeFill = keyLockBadgeFill;
            KeyLockBadgeMaterial = keyLockBadgeMaterial;
            KeyLockBadgeColor = keyLockBadgeColor;
            RopeScissor = ropeScissor;
            BombFuseGlowSprite = bombFuseGlowSprite;
            BombFuseGlowNormalizedOffset = bombFuseGlowNormalizedOffset;
            BombFuseNormalizedOffset = bombFuseNormalizedOffset == default ? new Vector2(.411f, .354f) : bombFuseNormalizedOffset;
            BombFuseScale = bombFuseScale > 0f ? bombFuseScale : .18f;
            BombFuseCordSprite = bombFuseCordSprite;
            BombFuseCordMaterial = bombFuseCordMaterial;
            BombFuseOverlayMaterial = bombFuseOverlayMaterial;
            BombFuseCordBaseNormalizedOffset = bombFuseCordBaseNormalizedOffset == default ? new Vector2(.28f, .34f) : bombFuseCordBaseNormalizedOffset;
            BombFuseCordLengthFraction = bombFuseCordLengthFraction > 0f ? bombFuseCordLengthFraction : .44f;
            BombFuseCordAngleDegrees = bombFuseCordAngleDegrees;
            BombFuseStubClipMinNormalized = bombFuseStubClipMinNormalized == default ? new Vector2(.26f, .315f) : bombFuseStubClipMinNormalized;
        }

        public int SourcePieceId { get; }
        public int ProgressUnits { get; }
        public Color VisualColor { get; }
        public CompositeCollider2D CompositeCollider { get; }
        public List<BoxCollider2D> CollisionCells { get; }
        public List<SpriteRenderer> CollisionCellVisuals { get; }
        public Sprite IceOverlaySprite { get; }
        public Color IceOverlayTint { get; }
        public Color IceFrostTint { get; }
        public Sprite BombOverlaySprite { get; }
        public Sprite BombFuseGlowSprite { get; }
        public Vector2 BombFuseGlowNormalizedOffset { get; }
        public Vector2 BombFuseNormalizedOffset { get; }
        public float BombFuseScale { get; }
        public Sprite BombFuseCordSprite { get; }
        public Material BombFuseCordMaterial { get; }
        public Material BombFuseOverlayMaterial { get; }
        public Vector2 BombFuseCordBaseNormalizedOffset { get; }
        public float BombFuseCordLengthFraction { get; }
        public float BombFuseCordAngleDegrees { get; }
        public Vector2 BombFuseStubClipMinNormalized { get; }
        public float BombOverlayFill { get; }
        public Material BombDefuseSplitMaterial { get; }
        public int BombShredderVoxelSubdivisions { get; }
        public int FrozenMoveCount { get; }
        public TMP_FontAsset IceCounterFont { get; }
        public float IceCounterFontSize { get; }
        public Color IceCounterTextColor { get; }
        public Color IceCounterOutlineColor { get; }
        public float IceCounterOutlineWidth { get; }
        public Vector2 IceCounterOffset { get; }
        public int IceCounterSortingOrder { get; }
        public PieceSpecialBlockType SpecialBlockType { get; }
        public float BombTimerSeconds { get; }
        public TMP_FontAsset BombCounterFont { get; }
        public float BombCounterFontSize { get; }
        public Color BombCounterTextColor { get; }
        public Color BombCounterOutlineColor { get; }
        public float BombCounterOutlineWidth { get; }
        public Vector2 BombCounterOffset { get; }
        public int BombCounterSortingOrder { get; }
        /// <summary>
        /// Stable authored pair identity: a Key piece's own Piece Id, or the
        /// Key Piece Id referenced by a Lock piece. Empty for other types.
        /// </summary>
        public string KeyLinkId { get; }
        public Sprite KeyBadgeSprite { get; }
        public Sprite LockBadgeSprite { get; }
        public float KeyLockBadgeFill { get; }
        public Material KeyLockBadgeMaterial { get; }
        /// <summary>Icon tint shared by a Key and its Lock.</summary>
        public Color KeyLockBadgeColor { get; }
        /// <summary>Scissor/Rope link and presentation data; default for other block types.</summary>
        public RopeScissorRuntimeSetup RopeScissor { get; }
    }

    /// <summary>
    /// Scissor/Rope part of a piece's runtime setup. Lists are borrowed for
    /// the duration of <see cref="PuzzlePiece.Configure"/> only; the piece
    /// copies what it needs and never keeps these references.
    /// </summary>
    public readonly struct RopeScissorRuntimeSetup
    {
        public RopeScissorRuntimeSetup(
            string scissorLinkId,
            Color scissorBadgeColor,
            IReadOnlyList<string> ropeScissorLinkIds,
            IReadOnlyList<Color> ropeScissorColors,
            Sprite scissorBadgeSprite,
            float scissorBadgeFill,
            Sprite ropeBandSprite,
            float ropeBandThicknessFraction,
            float ropeBandSpacingFraction,
            float ropeBandWidthFill,
            Material material,
            Sprite scissorFlightBladeBackSprite = null,
            Sprite scissorFlightBladeFrontSprite = null)
        {
            ScissorLinkId = scissorLinkId;
            ScissorBadgeColor = scissorBadgeColor;
            RopeScissorLinkIds = ropeScissorLinkIds;
            RopeScissorColors = ropeScissorColors;
            ScissorBadgeSprite = scissorBadgeSprite;
            ScissorBadgeFill = scissorBadgeFill;
            RopeBandSprite = ropeBandSprite;
            RopeBandThicknessFraction = ropeBandThicknessFraction;
            RopeBandSpacingFraction = ropeBandSpacingFraction;
            RopeBandWidthFill = ropeBandWidthFill;
            Material = material;
            ScissorFlightBladeBackSprite = scissorFlightBladeBackSprite;
            ScissorFlightBladeFrontSprite = scissorFlightBladeFrontSprite;
        }

        /// <summary>A Scissor piece's own Piece Id; null for other types.</summary>
        public string ScissorLinkId { get; }
        public Color ScissorBadgeColor { get; }
        /// <summary>A Rope piece's authored Scissor Piece Ids; null for other types.</summary>
        public IReadOnlyList<string> RopeScissorLinkIds { get; }
        /// <summary>Pair colour per entry of <see cref="RopeScissorLinkIds"/>.</summary>
        public IReadOnlyList<Color> RopeScissorColors { get; }
        public Sprite ScissorBadgeSprite { get; }
        public float ScissorBadgeFill { get; }
        public Sprite RopeBandSprite { get; }
        public float RopeBandThicknessFraction { get; }
        public float RopeBandSpacingFraction { get; }
        public float RopeBandWidthFill { get; }
        public Material Material { get; }
        /// <summary>Optional blade halves (pivot at the crossing) that let a flying Scissor snip.</summary>
        public Sprite ScissorFlightBladeBackSprite { get; }
        public Sprite ScissorFlightBladeFrontSprite { get; }
    }
}
