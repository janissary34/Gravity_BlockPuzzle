using UnityEngine;
using System;
using System.Collections.Generic;
using DG.Tweening;
using DG.Tweening.Core;
using TMPro;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Infrastructure.Pooling;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle.Presentation.Views;
using GravityPuzzle.Presentation.VFX;

namespace GravityPuzzle
{
    /// <summary>
    /// Identifies the root of one complete movable puzzle piece.
    /// Its child colliders form the body and the smaller hook geometry.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(CompositeCollider2D))]
    public sealed class PuzzlePiece : MonoBehaviour, IPoolable, IPoolReturnReceiver<PuzzlePiece>, IRopeScissorPiece
    {
        public readonly struct TargetableCell
        {
            public Vector2 Center { get; }
            public Vector2 Size { get; }

            public TargetableCell(Vector2 center, Vector2 size)
            {
                Center = center;
                Size = size;
            }
        }

        public readonly struct RemovedCell
        {
            public readonly Vector2 worldPosition;
            public readonly Vector2 size;
            public readonly Color color;
            public readonly float progressUnits;
            public readonly int renderedVoxelCount;

            public RemovedCell(
                Vector2 worldPosition,
                Vector2 size,
                Color color,
                float progressUnits,
                int renderedVoxelCount)
            {
                this.worldPosition = worldPosition;
                this.size = size;
                this.color = color;
                this.progressUnits = progressUnits;
                this.renderedVoxelCount = renderedVoxelCount;
            }
        }

        private const float RuntimeIceCounterFontScale = .32f;
        private const float MinimumBombCounterFontScale = .18f;
        private const float MaximumBombCounterFontScale = .32f;
        private const string IceCounterPresentationName = "Ice Counter Presentation";
        private const string BombCounterPresentationName = "Bomb Counter Presentation";
        private static readonly int BombDefuseFadeId = Shader.PropertyToID("_DefuseFade");
        private static readonly int BombFragmentClipMinLocalId = Shader.PropertyToID("_ClipMinLocal");
        private static readonly int BombFragmentClipMaxLocalId = Shader.PropertyToID("_ClipMaxLocal");
        private static readonly List<PuzzlePiece> activePieces = new List<PuzzlePiece>();

        public static IReadOnlyList<PuzzlePiece> ActivePieces => activePieces;
        public Rigidbody2D Body { get; private set; }
        public PieceGridFallView GridFallView { get; private set; }
        public CompositeCollider2D CompositeCollider => compositeCollider;
        public LineRenderer Outline => rootOutline;
        /// <summary>True when the prefab provides its primary outline; valid before Awake.</summary>
        public bool HasAuthoredPrimaryOutline => primaryOutline != null || GetComponent<LineRenderer>() != null;
        internal RuntimePieceOutlineGrid OutlineGrid => outlineGrid;
        internal int OutlineRendererCount => outlineRenderers.Count;
        public bool IsSelected => isSelected;
        /// <summary>
        /// True only after this piece has won a physical shredder-mouth feed.
        /// A support piece inside a temporary physics island is deliberately
        /// not yet shredding: it remains visible, collidable and has not
        /// reported gameplay destruction.
        /// </summary>
        public bool IsBeingShredded => shredderHandoffMode == ShredderHandoffMode.Feeding;
        public bool IsInShredderPhysicsHandoff =>
            shredderHandoffMode == ShredderHandoffMode.PhysicsIsland;
        public bool IsInOpenFreefall
        {
            get
            {
                PrototypeBoard board = PrototypeBoard.Active;
                return board != null &&
                       board.TryGetPieceModel(this, out PieceModel model) &&
                       model.State == PieceState.OpenFreefall;
            }
        }
        /// <summary>
        /// Input eligibility follows the authoritative piece lifecycle, never
        /// a Rigidbody, collider, or layer setting. The local mode is only a
        /// safe fallback while a pooled root has no board model yet.
        /// </summary>
        public bool IsShredderInteractionLocked
        {
            get
            {
                PrototypeBoard board = PrototypeBoard.Active;
                if (board != null && board.TryGetPieceModel(this, out PieceModel model))
                {
                    return model.State == PieceState.HandoffToPhysics ||
                           model.State == PieceState.OpenFreefall ||
                           model.State == PieceState.Shredding;
                }

                return shredderHandoffMode != ShredderHandoffMode.None;
            }
        }
        public PiecePhysicsProfile PhysicsProfile { get; private set; } = PiecePhysicsProfile.Grid;
        public bool IsFrozen { get; private set; }
        public bool IsBomb { get; private set; }
        public bool IsBombDefused { get; private set; }
        /// <summary>True for an authored Key piece. Its Key leaves for its Lock when the piece is destroyed.</summary>
        public bool IsKey { get; private set; }
        /// <summary>True while this Lock piece waits for its Key. Like ice, it stays fixed and supports others.</summary>
        public bool IsKeyLocked { get; private set; }
        /// <summary>Authored Key/Lock pair identity (the Key piece's Piece Id); null for other pieces.</summary>
        public string KeyLinkId { get; private set; }
        /// <summary>True for an authored Scissor piece. Its Scissor leaves for its Rope when the piece is destroyed.</summary>
        public bool IsScissor { get; private set; }
        /// <summary>A Scissor piece's own authored Piece Id; null for other pieces.</summary>
        public string ScissorLinkId { get; private set; }
        /// <summary>True while at least one rope of this Rope piece is uncut. Like ice, it stays fixed and supports others.</summary>
        public bool IsRopeLocked { get; private set; }
        /// <summary>
        /// Ice, an unopened Lock or an uncut Rope: the piece cannot be dragged,
        /// fall, or enter a shredder, and it acts as a fixed gravity support.
        /// </summary>
        public bool IsMovementLocked => IsFrozen || IsKeyLocked || IsRopeLocked;
        public float BombTimerSeconds { get; private set; }
        private float bombRemainingSeconds = -1f;

        public float BombRemainingSeconds
        {
            get => bombRemainingSeconds >= 0f ? bombRemainingSeconds : BombTimerSeconds;
            private set => bombRemainingSeconds = value;
        }
        public float FrozenBombElapsedSeconds { get; private set; }
        public int SourcePieceId { get; private set; } = -1;
        /// <summary>Authored board-block units represented by this draggable piece.</summary>
        public int ProgressUnits { get; private set; } = 1;
        /// <summary>Number of visible voxel shards currently represented by this root.</summary>
        public int ActiveVoxelPresentationCount => Mathf.Max(
            1,
            (collisionCellVisuals != null ? collisionCellVisuals.Count : 0) *
            VoxelBlockBuilder.Subdivisions * VoxelBlockBuilder.Subdivisions);
        /// <summary>
        /// True only when this pooled root represents at least one authored
        /// board block. Empty level-editor entries must never contribute to a
        /// level's progress target.
        /// </summary>
        public bool HasRuntimeBlockCells => collisionCellVisuals != null && collisionCellVisuals.Count > 0;
        /// <summary>Unclaimed progress remaining after cell-level booster hits.</summary>
        public float RemainingProgressUnits { get; private set; } = 1f;
        /// <summary>Source colour from the authored piece definition.</summary>
        public Color VisualColor { get; private set; } = Color.white;
        /// <summary>Shared artist material used by the normal brick presentation.</summary>
        public Material PresentationMaterial { get; private set; }
        private Material fallbackPresentationMaterial;
        public Bounds CollisionBounds
        {
            get
            {
                if (compositeCollider != null && compositeCollider.enabled)
                    return compositeCollider.bounds;

                if (solidColliders == null)
                    CacheSolidColliders();

                Bounds bounds = new Bounds(transform.position, Vector3.zero);
                bool found = false;
                foreach (Collider2D collider in solidColliders)
                {
                    if (collider == null || !collider.enabled || collider.isTrigger)
                        continue;

                    if (found)
                        bounds.Encapsulate(collider.bounds);
                    else
                    {
                        bounds = collider.bounds;
                        found = true;
                    }
                }

                return bounds;
            }
        }

        public float CurrentCollisionInset => collisionCells == null || useFullCollisionGeometry
            ? 0f
            : GravityGridMetrics.RestingPieceCollisionSkinInCells;

        public int CollisionCellCount => collisionCells != null ? collisionCells.Count : 0;
        public IReadOnlyList<BoxCollider2D> CollisionCells => collisionCells;
        public IReadOnlyList<SpriteRenderer> CollisionCellVisuals => collisionCellVisuals;

        // These are presentation renderers only; joint gameplay remains grid-owned.
        public SpriteRenderer WholePieceVisual => wholePieceRenderer;
        public IReadOnlyList<SpriteRenderer> JoinedPieceVisuals => joinedPieceRenderers;

        public int PrimarySortingLayerID =>
            wholePieceRenderer != null && wholePieceRenderer.enabled
                ? wholePieceRenderer.sortingLayerID
                : (collisionCellVisuals != null && collisionCellVisuals.Count > 0 && collisionCellVisuals[0] != null
                    ? collisionCellVisuals[0].sortingLayerID
                    : 0);

        private readonly List<SpriteRenderer> iceRenderers = new List<SpriteRenderer>();
        private readonly List<SpriteRenderer> iceSlots = new List<SpriteRenderer>();
        private readonly List<JoinedPieceSegment> joinedPieceSegments = new List<JoinedPieceSegment>();
        private readonly List<SpriteRenderer> joinedPieceRenderers = new List<SpriteRenderer>();
        private SpriteRenderer wholePieceRenderer;
        private Sprite wholePieceNormalSprite;
        private Sprite wholePieceIceSprite;
        private bool tileWholePieceNormalPresentation;
        private bool preferModularNormalPresentation;
        private bool preferModularIcePresentation;
        private PieceShapeVisualTransform wholePieceTransform = PieceShapeVisualTransform.Identity;
        private Transform iceSlotsRoot;
        private readonly List<PiecePartSlot> partSlots = new List<PiecePartSlot>();
        private CompositeCollider2D compositeCollider;
        private bool isBatchingCompositeGeometry;
        private LineRenderer rootOutline;
        [Tooltip("Primary contour outline. It lives under the visual root so presentation transforms move it with the piece visuals.")]
        [SerializeField] private LineRenderer primaryOutline;
        private PieceLiftView liftView;
        private Vector2 liftPivotOverride;
        private bool hasLiftPivotOverride;
        // The prefab owns these renderers. They are cached once because a grid
        // silhouette can have an outer loop plus interior or island loops.
        private readonly List<LineRenderer> outlineRenderers = new List<LineRenderer>(8);
        private RuntimePieceOutlineGrid outlineGrid;
        private SpriteRenderer[] boxRevealRenderers;
        private bool[] boxRevealRendererEnabledStates;
        private int[] boxRevealRendererSortingOrders;
        private SpriteMaskInteraction[] boxRevealRendererMaskInteractions;
        private bool boxRevealPresentationCaptured;
        private bool[] boxRevealOutlineEnabledStates;
        private int[] boxRevealOutlineSortingOrders;
        private bool boxRevealIceCounterEnabled;
        private bool boxRevealBombCounterEnabled;
        private List<BoxCollider2D> collisionCells;
        private List<Vector2> fullCollisionCellSizes;
        private List<SpriteRenderer> collisionCellVisuals;
        private Sprite iceOverlaySprite;
        private Color iceOverlayTint = new Color(1f, 1f, 1f, .42f);
        private Color iceFrostTint = new Color(1f, 1f, 1f, .18f);
        private Sprite bombOverlaySprite;
        private Sprite bombFuseGlowSprite;
        private Vector2 bombFuseGlowNormalizedOffset = new Vector2(.24f, .28f);
        private Vector2 bombFuseNormalizedOffset = new Vector2(.411f, .354f);
        private float bombFuseScale = .18f;
        private Sprite bombFuseCordSprite;
        private Material bombFuseCordMaterial;
        private Material bombFuseOverlayMaterial;
        private Vector2 bombFuseCordBaseNormalizedOffset = new Vector2(.28f, .34f);
        private float bombFuseCordLengthFraction = .44f;
        private float bombFuseCordAngleDegrees = 28f;
        private Vector2 bombFuseStubClipMinNormalized = new Vector2(.26f, .315f);
        private float bombOverlayFill = .936f;
        private Material bombDefuseSplitMaterial;
        private int bombShredderVoxelSubdivisions = 4;
        private Material icePresentationMaterial;
        private IIceBlockParticleVfx iceParticleVfx;
        private IIceBlockParticleVfxHandle iceParticleVfxHandle;
        private IBombFuseParticleVfx bombFuseParticleVfx;
        private IBombFuseParticleVfxHandle bombFuseVfxHandle;
        private bool isBombFusePlaying;
        private bool isBombFuseAudioActive;
        private readonly List<ShredderReservationCell> shredderReservationCells =
            new List<ShredderReservationCell>();
        private readonly List<GridCoordinate> shredderCellsReadyToRelease =
            new List<GridCoordinate>();
        private float shredderReservationStartBodyY;
        // A contact-connected stack that enters the shredder together becomes
        // a short-lived physics island. Its original grid cells stay reserved
        // until every island member despawns, so normal grid gravity cannot
        // enter the same space while physics owns the contact response.
        private bool keepShredderGridReservationUntilDespawn;
        private readonly List<VoxelShard> configuredVoxelShards = new List<VoxelShard>();
        private SpriteRenderer[] configuredShredderRenderers;
        private Collider2D[] solidColliders;
        private PhysicsMaterial2D[] defaultSolidColliderMaterials;
        private int[] defaultSolidColliderLayers;
        private int defaultPhysicsLayer;
        private SpriteRenderer[] shredderPresentationRenderers;
        private ShredderDissolvePresentation shredderDissolvePresentation;
        private float restingOutlineWidth = 0.05f;
        private float selectedOutlineWidth = 0.08f;
        private Color restingOutlineColor = Color.black;
        private Color selectedOutlineColor = Color.white;
        private int restingOutlineSortingOrder = 10;
        private int selectedOutlineSortingOrder = 20;
        private bool[] shredderPresentationEnabledStates;
        private SpriteMaskInteraction[] shredderPresentationMaskStates;
        private int[] shredderPresentationSortingOrders;
        private int shredderPresentationCount;
        private bool hasShredderPresentationSnapshot;
        private int shredderPresentationOutlineSortingOrder;
        private static readonly string[] CachedSmallCounters = BuildSmallCounterStrings(100);
        private Vector2 currentVisualJitterOffset;
        private bool hasAppliedPhysicsProfile;
        private enum ShredderHandoffMode
        {
            None,
            PhysicsIsland,
            Feeding
        }

        private ShredderHandoffMode shredderHandoffMode;
        private bool gridDespawned;
        private bool useFullCollisionGeometry;
        private bool isSelected;
        // Presentation-only state for an armed Rocket or Hammer booster.
        // It never participates in board occupancy or input ownership.
        private bool isBoosterTargeted;
        private bool isBoosterHoverHighlighted;
        // A forced tutorial target must render over its dimmer without
        // changing piece state or normal booster targeting presentation.
        private bool isTutorialTargeted;
        private int tutorialTargetSortingOrder;
        // Normal Hammer and Rocket targeting use the same presentation lease
        // so every board piece remains readable above the world dimmer.
        private bool isBoosterTargetingForeground;
        private int boosterTargetingForegroundSortingOrder;
        private SpriteRenderer[] targetingForegroundRenderers;
        private int[] targetingForegroundOriginalSortingOrders;
        private TextMeshPro[] targetingForegroundTexts;
        private int[] targetingForegroundTextOriginalSortingOrders;
        private bool destructionReported;
        private bool iceReleaseAnimating;
        private int frozenUntilDestroyedCount;
        // Per-piece ice progress from direct Hammer hits; added to the
        // board-wide destroyed count when evaluating the freeze countdown.
        private int hammerIceHitCount;
        private int previousFrozenRemaining = -1;
        private TextMeshPro iceCounterText;
        private TextMeshPro bombCounterText;
        private TMP_FontAsset iceCounterFont;
        private TMP_FontAsset bombCounterFont;
        private TMP_FontAsset defaultCounterFont;
        private Action<PuzzlePiece> returnToPool;
        private float iceCounterFontSize = .55f;
        private int iceCounterSortingOrder = 50;
        private Color iceCounterTextColor = Color.black;
        private Color iceCounterOutlineColor = Color.white;
        private float iceCounterOutlineWidth = .18f;
        private Vector2 iceCounterOffset;
        private float bombCounterFontSize = .65f;
        private int bombCounterSortingOrder = 50;
        private Color bombCounterTextColor = new Color(.95f, .18f, .12f);
        private Color bombCounterOutlineColor = Color.white;
        private float bombCounterOutlineWidth = .18f;
        private Vector2 bombCounterOffset;
        private SpriteRenderer bombOverlayRenderer;
        private SpriteRenderer bombFuseCordRenderer;
        private SpriteRenderer bombFuseGlowRenderer;
        private Vector3 bombOverlayRestingScale = Vector3.one;
        private Vector3 bombFuseGlowRestingScale = Vector3.one;
        private Vector3 bombFuseCordBaseLocalPos;
        private Vector3 bombFuseCordLocalScale = Vector3.one;
        private Quaternion bombFuseCordLocalRotation = Quaternion.identity;
        private KeyLockBadgePresentation keyLockBadge;
        private Sprite keyBadgeSprite;
        private Sprite lockBadgeSprite;
        private float keyLockBadgeFill = .8f;
        private Material keyLockBadgeMaterial;
        private Color keyLockBadgeColor = Color.white;
        private bool keyBadgeDetached;
        private Action<PuzzlePiece> keyArrivalHandler;
        private TweenCallback keyArrivedCallback;
        private RopeBadgePresentation ropeBadge;
        private Sprite scissorBadgeSprite;
        private Sprite scissorFlightBladeBackSprite;
        private Sprite scissorFlightBladeFrontSprite;
        private float scissorBadgeFill = .8f;
        private Color scissorBadgeColor = Color.white;
        private Sprite ropeBandSprite;
        private float ropeBandThicknessFraction = .1f;
        private float ropeBandSpacingFraction = .2f;
        private float ropeBandWidthFill = .94f;
        private Material ropeScissorMaterial;
        private bool scissorBadgeDetached;
        // Parallel lists of uncut ropes: Scissor id, pair colour, and the
        // band's fixed layout slot so remaining bands never shift.
        private readonly List<string> activeRopeScissorIds = new List<string>(PieceDefinition.MaxRopeScissorCount);
        private readonly List<Color> activeRopeColors = new List<Color>(PieceDefinition.MaxRopeScissorCount);
        private readonly List<int> activeRopeLayoutSlots = new List<int>(PieceDefinition.MaxRopeScissorCount);
        private int ropeBandLayoutCount;
        private Action<IRopeScissorPiece, string> scissorArrivalHandler;
        private Action<string> scissorArrivedCallback;
        private SpriteRenderer bombDefuseLeftRenderer;
        private SpriteRenderer bombDefuseRightRenderer;
        private readonly List<SpriteRenderer> bombShredderFragmentRenderers =
            new List<SpriteRenderer>(16);
        private MaterialPropertyBlock bombDefusePropertyBlock;
        private MaterialPropertyBlock bombOverlayPropertyBlock;
        private MaterialPropertyBlock bombFuseCordPropertyBlock;
        private float lastAppliedBombBurnProgress = -1f;
        private bool lastAppliedBombFuseBurningState;
        private static readonly int BombBurnProgressShaderId = Shader.PropertyToID("_BurnProgress");
        private static readonly int BombIsBurningShaderId = Shader.PropertyToID("_IsBurning");
        private static readonly int BombStubClipMinShaderId = Shader.PropertyToID("_StubClipMin");
        private static readonly int BombStubClipEnabledShaderId = Shader.PropertyToID("_StubClipEnabled");
        private static readonly int MainTexShaderId = Shader.PropertyToID("_MainTex");
        private int previousBombRemaining = -1;
        private Tween iceCounterPunchTween;
        private Tween bombUrgencyPulseTween;
        private Tween bombFuseGlowTween;
        private Tween bombCounterPunchTween;
        private TweenConfig bombUrgencyConfig;
        private DOGetter<float> bombUrgencyPulseGetter;
        private DOSetter<float> bombUrgencyPulseSetter;
        private DOGetter<float> bombFuseGlowGetter;
        private DOSetter<float> bombFuseGlowSetter;
        private int bombUrgencyActiveSeconds = -1;
        private float bombUrgencyPulseProgress;
        private float bombFuseGlowProgress;
        private bool bombUrgencyPaused;
        private Tween idleHintTween;
        private TweenConfig idleHintConfig;
        private DOGetter<float> idleHintGetter;
        private DOSetter<float> idleHintSetter;
        private float idleHintProgress;
        private bool isIdleHintHighlighted;
        private Tween unlockPulseTween;
        private TweenConfig unlockPulseConfig;
        private DOGetter<float> unlockPulseGetter;
        private DOSetter<float> unlockPulseSetter;
        private TweenCallback stopUnlockPulseCallback;
        private float unlockPulseProgress;
        private bool isUnlockPulseActive;
        private MaterialPropertyBlock idleHintPropertyBlock;
        private static readonly int IdleHintShineColorId = Shader.PropertyToID("_ShineColor");
        private static readonly int IdleHintShineStrengthId = Shader.PropertyToID("_ShineStrength");
        private static readonly Color DefaultIdleHintGlowColor = new Color(1f, .97f, .86f, 1f);
        private const float DefaultIdleHintPulseHalfDuration = .75f;
        private const float DefaultIdleHintTintStrength = .10f;
        private const float DefaultIdleHintScaleMultiplier = 1.02f;
        private const float IdleHintShineBoostDelta = 1.5f;
        private const float IdleHintOutlineWidthFactor = .5f;
        private const float IdleHintOutlineAlpha = .32f;
        private bool hasIdleHintMaterialCache;
        private Material cachedIdleHintMaterial;
        private bool hasBaseShaderShineColor;
        private Color baseShaderShineColor = Color.white;
        private bool hasBaseShaderShineStrength;
        private float baseShaderShineStrength;

        public bool IsIdleHintHighlighted => isIdleHintHighlighted;

        private readonly struct JoinedPieceSegment
        {
            public Sprite Sprite { get; }
            public Vector2 Offset { get; }
            public Vector2 Size { get; }
            public bool Tiled { get; }

            public JoinedPieceSegment(Sprite sprite, Vector2 offset, Vector2 size, bool tiled)
            {
                Sprite = sprite;
                Offset = offset;
                Size = size;
                Tiled = tiled;
            }
        }

        private struct ShredderReservationCell
        {
            public GridCoordinate localCoordinate;
            public float initialWorldCenterY;
            public bool released;

            public ShredderReservationCell(
                GridCoordinate localCoordinate,
                float initialWorldCenterY)
            {
                this.localCoordinate = localCoordinate;
                this.initialWorldCenterY = initialWorldCenterY;
                released = false;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetActivePieces()
        {
            activePieces.Clear();
        }

        private void Awake()
        {
            bombDefusePropertyBlock = new MaterialPropertyBlock();
            bombOverlayPropertyBlock = new MaterialPropertyBlock();
            bombFuseCordPropertyBlock = new MaterialPropertyBlock();
            idleHintPropertyBlock = new MaterialPropertyBlock();
            bombUrgencyPulseGetter = GetBombUrgencyPulseProgress;
            bombUrgencyPulseSetter = ApplyBombUrgencyPulse;
            bombFuseGlowGetter = GetBombFuseGlowProgress;
            bombFuseGlowSetter = ApplyBombFuseGlow;
            idleHintGetter = GetIdleHintProgress;
            idleHintSetter = ApplyIdleHintProgress;
            unlockPulseGetter = GetUnlockPulseProgress;
            unlockPulseSetter = ApplyUnlockPulseProgress;
            stopUnlockPulseCallback = StopUnlockSourcePulse;
            defaultPhysicsLayer = gameObject.layer;
            Body = GetComponent<Rigidbody2D>();
            GridFallView = GetComponent<PieceGridFallView>();
            shredderDissolvePresentation = GetComponent<ShredderDissolvePresentation>();
            compositeCollider = GetComponent<CompositeCollider2D>();
            liftView = GetComponent<PieceLiftView>();
            rootOutline = primaryOutline != null ? primaryOutline : GetComponent<LineRenderer>();
            if (rootOutline != null)
                outlineRenderers.Add(rootOutline);
            LineRenderer[] cachedOutlineRenderers = GetComponentsInChildren<LineRenderer>(true);
            for (int index = 0; index < cachedOutlineRenderers.Length; index++)
            {
                LineRenderer outline = cachedOutlineRenderers[index];
                if (outline != null && outline != rootOutline)
                    outlineRenderers.Add(outline);
            }
            PiecePartSlot[] cachedPartSlots = GetComponentsInChildren<PiecePartSlot>(true);
            for (int index = 0; index < cachedPartSlots.Length; index++)
                partSlots.Add(cachedPartSlots[index]);
            SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);
            boxRevealRenderers = renderers;
            for (int index = 0; index < renderers.Length; index++)
            {
                SpriteRenderer renderer = renderers[index];
                if (renderer.transform.parent != null &&
                    renderer.transform.parent.name == "Ice Presentation Slots")
                {
                    iceSlotsRoot = renderer.transform.parent;
                    iceSlots.Add(renderer);
                    renderer.sharedMaterial = null;
                    renderer.SetPropertyBlock(null);
                }
            }

            TextMeshPro[] textComponents = GetComponentsInChildren<TextMeshPro>(true);
            for (int index = 0; index < textComponents.Length; index++)
            {
                if (textComponents[index].name == IceCounterPresentationName)
                {
                    iceCounterText = textComponents[index];
                    defaultCounterFont = iceCounterText.font;
                }
                else if (textComponents[index].name == BombCounterPresentationName)
                {
                    bombCounterText = textComponents[index];
                }
            }

            if (bombCounterText == null)
                bombCounterText = iceCounterText;

            if (iceSlots.Count > 0)
                wholePieceRenderer = iceSlots[0];

            keyLockBadge = new KeyLockBadgePresentation(iceSlotsRoot);
            keyArrivedCallback = HandleKeyArrived;
            ropeBadge = new RopeBadgePresentation(iceSlotsRoot, PieceDefinition.MaxRopeScissorCount);
            scissorArrivedCallback = HandleScissorArrived;
            if (Body != null && !hasAppliedPhysicsProfile)
                ApplyLifecyclePhysicsProfile(PieceState.Spawned);
        }

        public int PartSlotCount => partSlots.Count;

        public PiecePartSlot GetPartSlot(int index)
        {
            return index >= 0 && index < partSlots.Count ? partSlots[index] : null;
        }

        internal LineRenderer GetOutlineRenderer(int index)
        {
            return index >= 0 && index < outlineRenderers.Count ? outlineRenderers[index] : null;
        }

        internal void ConfigureOutlineGrid(RuntimePieceOutlineGrid grid)
        {
            outlineGrid = grid;
        }

        internal void ClearOutlineRenderers(int activeRendererCount = 0)
        {
            for (int index = 0; index < outlineRenderers.Count; index++)
            {
                LineRenderer outline = outlineRenderers[index];
                if (outline == null)
                    continue;

                outline.positionCount = 0;
                outline.enabled = index < activeRendererCount;
            }
        }

        private void SetOutlineRenderersEnabled(bool enabled)
        {
            for (int index = 0; index < outlineRenderers.Count; index++)
            {
                LineRenderer outline = outlineRenderers[index];
                if (outline != null)
                    outline.enabled = enabled && outline.positionCount >= 3;
            }
        }

        private void SetOutlineRenderersSortingOrder(int sortingOrder)
        {
            for (int index = 0; index < outlineRenderers.Count; index++)
            {
                LineRenderer outline = outlineRenderers[index];
                if (outline != null)
                    outline.sortingOrder = sortingOrder;
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.magenta;
            for (int outlineIndex = 0; outlineIndex < outlineRenderers.Count; outlineIndex++)
            {
                LineRenderer outline = outlineRenderers[outlineIndex];
                if (outline == null || outline.positionCount < 2)
                    continue;

                for (int index = 0; index < outline.positionCount; index++)
                {
                    Vector3 point = outline.transform.TransformPoint(outline.GetPosition(index));
                    Vector3 next = outline.transform.TransformPoint(
                        outline.GetPosition((index + 1) % outline.positionCount));
                    Gizmos.DrawSphere(point, .015f);
                    Gizmos.DrawLine(point, next);
                }
            }
        }
#endif

        private PiecePartSlot FindPartSlot(BoxCollider2D collision, SpriteRenderer visual)
        {
            for (int index = 0; index < partSlots.Count; index++)
            {
                PiecePartSlot slot = partSlots[index];
                if (slot != null && (slot.Collision == collision || slot.Visual == visual))
                    return slot;
            }

            return null;
        }

        private List<RuntimePieceFragmentCell> BuildFragmentCells(IReadOnlyList<int> indices)
        {
            List<RuntimePieceFragmentCell> cells = new List<RuntimePieceFragmentCell>(indices.Count);
            for (int index = 0; index < indices.Count; index++)
            {
                int sourceIndex = indices[index];
                BoxCollider2D cell = collisionCells[sourceIndex];
                Vector2 localPosition = transform.InverseTransformPoint(cell.bounds.center);
                cells.Add(new RuntimePieceFragmentCell(
                    localPosition,
                    fullCollisionCellSizes[sourceIndex]));
            }

            return cells;
        }

        private void OnEnable()
        {
            if (!activePieces.Contains(this))
                activePieces.Add(this);
        }

        private void OnDisable()
        {
            SetBoosterHoverHighlighted(false);
            StopUnlockSourcePulse();
            SetIdleHintHighlighted(false);
            activePieces.Remove(this);
        }

        private void OnDestroy()
        {
            SetBoosterHoverHighlighted(false);
            StopUnlockSourcePulse();
            SetIdleHintHighlighted(false);
            MarkDespawnedInBoard();
        }

        public void OnSpawn()
        {
            RestoreBoxRevealContentVisual();
            SetBoosterHoverHighlighted(false);
            StopUnlockSourcePulse();
            SetIdleHintHighlighted(false);
            RestoreShredderPresentation();
            ApplyLifecyclePhysicsProfile(PieceState.Spawned);
            shredderHandoffMode = ShredderHandoffMode.None;
            keepShredderGridReservationUntilDespawn = false;
            gridDespawned = false;
            destructionReported = false;
            iceReleaseAnimating = false;
            previousFrozenRemaining = -1;
            hammerIceHitCount = 0;
            useFullCollisionGeometry = false;
            isSelected = false;
            ResetLiftPresentation();
            isBoosterTargeted = false;
            isBoosterHoverHighlighted = false;
            isTutorialTargeted = false;
            isBoosterTargetingForeground = false;
            RestoreTargetingForegroundSorting();
            IsFrozen = false;
            IsBombDefused = false;
            FrozenBombElapsedSeconds = 0f;
            bombRemainingSeconds = -1f;
            ResetKeyLockState();
            ResetRopeScissorState();
            SourcePieceId = -1;
            SetOutlineRenderersEnabled(true);
            ApplyOutlinePresentation();
            InvalidateVoxelCache();
        }

        public void OnDespawn()
        {
            // Pool instances must not expose their previous shredder
            // presentation state between lifetimes. Gameplay lifecycle is
            // owned by the board, never by this presentation flag.
            shredderHandoffMode = ShredderHandoffMode.None;
            keepShredderGridReservationUntilDespawn = false;
            isSelected = false;
            ResetLiftPresentation();
            isBoosterTargeted = false;
            isBoosterHoverHighlighted = false;
            isTutorialTargeted = false;
            isBoosterTargetingForeground = false;
            RestoreBoxRevealContentVisual();
            RestoreTargetingForegroundSorting();
            ApplyOutlinePresentation();
            returnToPool = null;
            ClearIceVisuals();
            ClearBombVisuals();
            ReleaseBombFuseHandle();
            SetIdleHintHighlighted(false);
            StopUnlockSourcePulse();
            ResetKeyLockState();
            ResetRopeScissorState();
            ClearWholePiecePresentation();
            RestoreShredderPresentation();
            ApplyLifecyclePhysicsProfile(PieceState.Despawned);
            RuntimePieceFactory.ResetPooledPiece(this);
            InvalidateVoxelCache();
        }

        /// <summary>
        /// Keeps a partially revealed root in the authoritative grid while its
        /// Box preview owns the recessed visual. It never changes materials,
        /// colours, colliders, or gameplay state.
        /// </summary>
        public void HideBoxRevealContentVisual()
        {
            StopBombUrgencyPresentation();
            SetBombFuseCordVisible(false);
            CaptureBoxRevealPresentation();
            HideAllPresentationRenderers();
        }

        /// <summary>
        /// Hides every visual of an expired bomb at its burst moment. The board
        /// has already failed; grid, colliders and lifecycle are untouched and
        /// the level reloads before this root is reused.
        /// </summary>
        public void HideForBombExplosion()
        {
            StopBombUrgencyPresentation();
            SetBombFuseCordVisible(false);
            HideAllPresentationRenderers();
        }

        private void HideAllPresentationRenderers()
        {
            if (boxRevealRenderers != null)
            {
                for (int index = 0; index < boxRevealRenderers.Length; index++)
                {
                    if (boxRevealRenderers[index] != null)
                        boxRevealRenderers[index].enabled = false;
                }
            }

            SetOutlineRenderersEnabled(false);
            if (iceCounterText != null)
                iceCounterText.enabled = false;
            if (bombCounterText != null)
                bombCounterText.enabled = false;
        }

        /// <summary>Releases only the temporary Box visual lease.</summary>
        public void RestoreBoxRevealContentVisual()
        {
            if (!boxRevealPresentationCaptured)
                return;

            if (boxRevealRenderers != null)
            {
                for (int index = 0; index < boxRevealRenderers.Length; index++)
                {
                    SpriteRenderer renderer = boxRevealRenderers[index];
                    if (renderer == null)
                        continue;

                    renderer.enabled = boxRevealRendererEnabledStates[index];
                    renderer.sortingOrder = boxRevealRendererSortingOrders[index];
                    renderer.maskInteraction = boxRevealRendererMaskInteractions[index];
                }
            }

            RestoreBoxRevealOutlines();
            if (iceCounterText != null)
                iceCounterText.enabled = boxRevealIceCounterEnabled;
            if (bombCounterText != null)
                bombCounterText.enabled = boxRevealBombCounterEnabled;

            boxRevealPresentationCaptured = false;
            boxRevealRendererEnabledStates = null;
            boxRevealRendererSortingOrders = null;
            boxRevealRendererMaskInteractions = null;
            boxRevealOutlineEnabledStates = null;
            boxRevealOutlineSortingOrders = null;

            if (IsBomb && !IsBombDefused && !IsFrozen && !IsShredderInteractionLocked)
            {
                SetBombFuseCordVisible(true);
                UpdateBombUrgencyPresentation(Mathf.CeilToInt(BombRemainingSeconds), playCounterPunch: false);
            }
        }

        private void CaptureBoxRevealPresentation()
        {
            if (boxRevealPresentationCaptured)
                return;

            int rendererCount = boxRevealRenderers != null ? boxRevealRenderers.Length : 0;
            boxRevealRendererEnabledStates = new bool[rendererCount];
            boxRevealRendererSortingOrders = new int[rendererCount];
            boxRevealRendererMaskInteractions = new SpriteMaskInteraction[rendererCount];
            for (int index = 0; index < rendererCount; index++)
            {
                SpriteRenderer renderer = boxRevealRenderers[index];
                if (renderer == null)
                    continue;

                boxRevealRendererEnabledStates[index] = renderer.enabled;
                boxRevealRendererSortingOrders[index] = renderer.sortingOrder;
                boxRevealRendererMaskInteractions[index] = renderer.maskInteraction;
            }

            int outlineCount = outlineRenderers.Count;
            boxRevealOutlineEnabledStates = new bool[outlineCount];
            boxRevealOutlineSortingOrders = new int[outlineCount];
            for (int index = 0; index < outlineCount; index++)
            {
                LineRenderer outline = outlineRenderers[index];
                if (outline == null)
                    continue;

                boxRevealOutlineEnabledStates[index] = outline.enabled;
                boxRevealOutlineSortingOrders[index] = outline.sortingOrder;
            }
            boxRevealIceCounterEnabled = iceCounterText != null && iceCounterText.enabled;
            boxRevealBombCounterEnabled = bombCounterText != null && bombCounterText.enabled;
            boxRevealPresentationCaptured = true;
        }

        private void RestoreBoxRevealOutlines()
        {
            if (boxRevealOutlineEnabledStates == null || boxRevealOutlineSortingOrders == null)
                return;

            int count = Mathf.Min(
                outlineRenderers.Count,
                Mathf.Min(boxRevealOutlineEnabledStates.Length, boxRevealOutlineSortingOrders.Length));
            for (int index = 0; index < count; index++)
            {
                LineRenderer outline = outlineRenderers[index];
                if (outline == null)
                    continue;

                outline.enabled = boxRevealOutlineEnabledStates[index];
                outline.sortingOrder = boxRevealOutlineSortingOrders[index];
            }
        }

        /// <summary>
        /// Captures the pooled voxel presentation generated for this root.
        /// Shredder feeds consume this cache rather than discovering children
        /// after the piece enters its handoff state.
        /// </summary>
        public void ConfigureVoxelPresentation(IReadOnlyList<VoxelShard> voxels)
        {
            configuredVoxelShards.Clear();
            if (voxels == null || voxels.Count == 0)
            {
                configuredShredderRenderers = null;
                return;
            }

            for (int index = 0; index < voxels.Count; index++)
            {
                VoxelShard voxel = voxels[index];
                if (voxel != null)
                    configuredVoxelShards.Add(voxel);
            }

            configuredShredderRenderers = new SpriteRenderer[configuredVoxelShards.Count];
            for (int index = 0; index < configuredVoxelShards.Count; index++)
                configuredShredderRenderers[index] = configuredVoxelShards[index].Renderer;
        }

        public void ConfigureSolidCellPresentation(IReadOnlyList<SpriteRenderer> visuals)
        {
            configuredVoxelShards.Clear();
            if (visuals == null || visuals.Count == 0)
            {
                configuredShredderRenderers = null;
                return;
            }

            configuredShredderRenderers = new SpriteRenderer[visuals.Count];
            for (int index = 0; index < visuals.Count; index++)
                configuredShredderRenderers[index] = visuals[index];
        }

        /// <summary>
        /// Shows a single artist-authored sprite for an intact, module-aligned
        /// shape. Colliders and cell visuals remain the gameplay authority.
        /// Hammer edits explicitly return to the modular presentation.
        /// </summary>
        public void ConfigureWholePiecePresentation(
            Sprite normalSprite,
            Sprite iceSprite,
            PieceShapeVisualTransform transform,
            bool preferModularIce = false,
            bool preferModularNormal = false,
            bool tileNormalSpriteToBounds = false)
        {
            ClearIceVisuals();
            ClearBombVisuals();
            keyLockBadge?.ClearBadge();
            ropeBadge?.ClearStatic();
            ClearJoinedPiecePresentation();
            wholePieceNormalSprite = normalSprite;
            wholePieceIceSprite = iceSprite;
            preferModularNormalPresentation = preferModularNormal;
            preferModularIcePresentation = preferModularIce;
            tileWholePieceNormalPresentation = tileNormalSpriteToBounds;
            wholePieceTransform = transform;
            RefreshWholePiecePresentation();
            PrototypeBoard board = PrototypeBoard.Active;
            RefreshFreezeState(board != null ? board.DestroyedPieceCount : 0);
            RefreshBombState();
            RefreshKeyLockBadge();
            RefreshRopeScissorVisuals();
        }

        /// <summary>
        /// Builds an intact presentation for a uniform module shape that has no
        /// authored silhouette. Maximal horizontal and vertical bars overlap at
        /// corners, hiding internal module caps without changing colliders or
        /// authoritative board occupancy.
        /// </summary>
        public void ConfigureJoinedModulePresentation(
            IReadOnlyList<Vector2Int> moduleCells,
            Sprite singleModuleSprite,
            Sprite horizontalBarSprite,
            Sprite verticalBarSprite)
        {
            ClearIceVisuals();
            ClearBombVisuals();
            keyLockBadge?.ClearBadge();
            ropeBadge?.ClearStatic();
            ClearWholePiecePresentation();
            if (moduleCells == null || moduleCells.Count == 0 ||
                singleModuleSprite == null || horizontalBarSprite == null ||
                verticalBarSprite == null)
                return;

            HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();
            int minimumX = int.MaxValue;
            int minimumY = int.MaxValue;
            int maximumX = int.MinValue;
            int maximumY = int.MinValue;
            for (int index = 0; index < moduleCells.Count; index++)
            {
                Vector2Int cell = moduleCells[index];
                if (!occupied.Add(cell))
                    continue;

                minimumX = Mathf.Min(minimumX, cell.x);
                minimumY = Mathf.Min(minimumY, cell.y);
                maximumX = Mathf.Max(maximumX, cell.x);
                maximumY = Mathf.Max(maximumY, cell.y);
            }

            if (occupied.Count == 0)
                return;

            Vector2 shapeCenter = new Vector2(
                (minimumX + maximumX + 1f) * .5f,
                (minimumY + maximumY + 1f) * .5f);
            HashSet<Vector2Int> covered = new HashSet<Vector2Int>();
            HashSet<Vector2Int> horizontalCovered = new HashSet<Vector2Int>();
            HashSet<Vector2Int> verticalCovered = new HashSet<Vector2Int>();

            for (int y = minimumY; y <= maximumY; y++)
            {
                int x = minimumX;
                while (x <= maximumX)
                {
                    if (!occupied.Contains(new Vector2Int(x, y)))
                    {
                        x++;
                        continue;
                    }

                    int start = x;
                    while (x + 1 <= maximumX && occupied.Contains(new Vector2Int(x + 1, y)))
                        x++;

                    int length = x - start + 1;
                    if (length >= 2)
                    {
                        Vector2 runCenter = new Vector2(start + length * .5f, y + .5f);
                        joinedPieceSegments.Add(new JoinedPieceSegment(
                            horizontalBarSprite,
                            runCenter - shapeCenter,
                            new Vector2(length, 1f),
                            length != 3));
                        for (int coveredX = start; coveredX <= x; coveredX++)
                        {
                            Vector2Int coveredCell = new Vector2Int(coveredX, y);
                            covered.Add(coveredCell);
                            horizontalCovered.Add(coveredCell);
                        }
                    }

                    x++;
                }
            }

            for (int x = minimumX; x <= maximumX; x++)
            {
                int y = minimumY;
                while (y <= maximumY)
                {
                    if (!occupied.Contains(new Vector2Int(x, y)))
                    {
                        y++;
                        continue;
                    }

                    int start = y;
                    while (y + 1 <= maximumY && occupied.Contains(new Vector2Int(x, y + 1)))
                        y++;

                    int length = y - start + 1;
                    if (length >= 2)
                    {
                        Vector2 runCenter = new Vector2(x + .5f, start + length * .5f);
                        joinedPieceSegments.Add(new JoinedPieceSegment(
                            verticalBarSprite,
                            runCenter - shapeCenter,
                            new Vector2(1f, length),
                            length != 3));
                        for (int coveredY = start; coveredY <= y; coveredY++)
                        {
                            Vector2Int coveredCell = new Vector2Int(x, coveredY);
                            covered.Add(coveredCell);
                            verticalCovered.Add(coveredCell);
                        }
                    }

                    y++;
                }
            }

            // A one-module cap at every bar intersection masks the rounded
            // endpoints of both bars. The bars remain visible beneath it, so
            // the outer silhouette stays continuous through L/T/C corners.
            foreach (Vector2Int cell in horizontalCovered)
            {
                if (!verticalCovered.Contains(cell))
                    continue;

                joinedPieceSegments.Add(new JoinedPieceSegment(
                    singleModuleSprite,
                    new Vector2(cell.x + .5f, cell.y + .5f) - shapeCenter,
                    Vector2.one,
                    false));
            }

            foreach (Vector2Int cell in occupied)
            {
                if (covered.Contains(cell))
                    continue;

                joinedPieceSegments.Add(new JoinedPieceSegment(
                    singleModuleSprite,
                    new Vector2(cell.x + .5f, cell.y + .5f) - shapeCenter,
                    Vector2.one,
                    false));
            }

            RefreshWholePiecePresentation();
            PrototypeBoard board = PrototypeBoard.Active;
            RefreshFreezeState(board != null ? board.DestroyedPieceCount : 0);
            RefreshBombState();
            RefreshKeyLockBadge();
            RefreshRopeScissorVisuals();
        }

        public void ClearWholePiecePresentation()
        {
            ClearJoinedPiecePresentation();
            wholePieceNormalSprite = null;
            wholePieceIceSprite = null;
            preferModularNormalPresentation = false;
            preferModularIcePresentation = false;
            tileWholePieceNormalPresentation = false;
            wholePieceTransform = PieceShapeVisualTransform.Identity;
            ResetWholePieceRenderer(wholePieceRenderer);
            wholePieceRenderer = iceSlots.Count > 0 ? iceSlots[0] : null;
            ClearIdleHintPropertyBlocks();

            SetModularCellPresentationVisible(true);
        }

        private void ClearJoinedPiecePresentation()
        {
            for (int index = 0; index < joinedPieceRenderers.Count; index++)
                ResetWholePieceRenderer(joinedPieceRenderers[index]);

            joinedPieceRenderers.Clear();
            joinedPieceSegments.Clear();
        }

        private void ResetWholePieceRenderer(SpriteRenderer renderer)
        {
            if (renderer == null)
                return;

            renderer.enabled = false;
            renderer.sprite = null;
            renderer.color = Color.white;
            renderer.sharedMaterial = null;
            renderer.flipX = false;
            renderer.flipY = false;
            renderer.drawMode = SpriteDrawMode.Simple;
            renderer.transform.SetParent(iceSlotsRoot, false);
            renderer.transform.localPosition = Vector3.zero;
            renderer.transform.localRotation = Quaternion.identity;
            renderer.transform.localScale = Vector3.one;
        }

        public IReadOnlyList<VoxelShard> ConfiguredVoxelShards => configuredVoxelShards;
        public SpriteRenderer[] ConfiguredShredderRenderers => configuredShredderRenderers;
        public IReadOnlyList<PiecePartSlot> PartSlots => partSlots;

        /// <summary>
        /// Replaces an intact atlas silhouette with its already-authored modular
        /// cells before the piece enters the cutter. This is presentation-only:
        /// colliders and board ownership remain untouched. Having a real cell
        /// surface lets the shredder consume a row at a time instead of hiding
        /// one large rectangle behind the wheel art.
        /// </summary>
        public void PrepareModularShredderSurface()
        {
            StopBombUrgencyPresentation();
            SetBombFuseCordVisible(false);
            // Keep a complete authored silhouette intact for the full feed.
            // The feed mask occludes it inside the teeth, avoiding the visual
            // gaps that appeared when vertically stacked modules were exposed
            // one at a time. Modular cells remain the fallback for pieces that
            // do not have an authored whole-piece surface.
            if (wholePieceRenderer != null && wholePieceRenderer.enabled)
            {
                SetModularCellPresentationVisible(false);
                if (joinedPieceRenderers.Count > 0)
                {
                    configuredShredderRenderers = joinedPieceRenderers.ToArray();
                }
                else
                {
                    if (configuredShredderRenderers == null || configuredShredderRenderers.Length != 1)
                        configuredShredderRenderers = new SpriteRenderer[1];
                    configuredShredderRenderers[0] = wholePieceRenderer;
                }
                AppendBombOverlayToShredderPresentation();
                return;
            }

            if (collisionCellVisuals == null || collisionCellVisuals.Count == 0)
                return;

            // Most current pieces are already composed from modular cells and
            // therefore do not have an enabled atlas renderer to swap out.
            // They still need the same explicit renderer list as atlas-backed
            // pieces; without it the shredder has no contact surface to sample
            // and consequently emits no debris at all.
            SetModularCellPresentationVisible(true);

            if (configuredShredderRenderers == null ||
                configuredShredderRenderers.Length != collisionCellVisuals.Count)
            {
                configuredShredderRenderers = new SpriteRenderer[collisionCellVisuals.Count];
            }

            for (int index = 0; index < collisionCellVisuals.Count; index++)
                configuredShredderRenderers[index] = collisionCellVisuals[index];

            AppendBombOverlayToShredderPresentation();
        }

        private void AppendBombOverlayToShredderPresentation()
        {
            StopBombUrgencyPresentation();
            if (!IsBomb || IsBombDefused || bombOverlayRenderer == null ||
                !bombOverlayRenderer.enabled || configuredShredderRenderers == null)
            {
                return;
            }

            if (TryBuildBombShredderFragments())
            {
                int originalCount = configuredShredderRenderers.Length;
                SpriteRenderer[] renderersWithFragments = new SpriteRenderer[
                    originalCount + bombShredderFragmentRenderers.Count];
                Array.Copy(configuredShredderRenderers, renderersWithFragments, originalCount);
                for (int index = 0; index < bombShredderFragmentRenderers.Count; index++)
                    renderersWithFragments[originalCount + index] = bombShredderFragmentRenderers[index];
                configuredShredderRenderers = renderersWithFragments;
                return;
            }

            SpriteRenderer[] renderersWithBomb = new SpriteRenderer[
                configuredShredderRenderers.Length + 1];
            Array.Copy(
                configuredShredderRenderers,
                renderersWithBomb,
                configuredShredderRenderers.Length);
            renderersWithBomb[renderersWithBomb.Length - 1] = bombOverlayRenderer;
            configuredShredderRenderers = renderersWithBomb;
        }

        private bool TryBuildBombShredderFragments()
        {
            if (bombDefuseSplitMaterial == null || bombOverlayRenderer == null ||
                bombOverlayRenderer.sprite == null || bombShredderFragmentRenderers.Count > 0)
                return false;

            int subdivisions = bombShredderVoxelSubdivisions;
            int fragmentCount = subdivisions * subdivisions;
            for (int index = 0; index < fragmentCount; index++)
            {
                if (!TryGetAvailableIceSlot(out SpriteRenderer fragment))
                {
                    ClearBombShredderFragments();
                    return false;
                }

                // Add immediately so the next allocation cannot lease the
                // same pooled renderer.
                bombShredderFragmentRenderers.Add(fragment);
            }

            SpriteRenderer source = bombOverlayRenderer;
            Bounds spriteBounds = source.sprite.bounds;
            Vector2 minimum = spriteBounds.min;
            Vector2 fragmentSize = spriteBounds.size / subdivisions;
            for (int y = 0; y < subdivisions; y++)
            {
                for (int x = 0; x < subdivisions; x++)
                {
                    int index = y * subdivisions + x;
                    Vector2 clipMinimum = minimum + Vector2.Scale(
                        fragmentSize,
                        new Vector2(x, y));
                    ConfigureBombFragmentRenderer(
                        bombShredderFragmentRenderers[index],
                        source,
                        clipMinimum,
                        clipMinimum + fragmentSize,
                        $"Bomb Shred Voxel {x}_{y}");
                }
            }

            source.enabled = false;
            return true;
        }

        public void ClearVoxelPresentation()
        {
            configuredVoxelShards.Clear();
            configuredShredderRenderers = null;
        }

        /// <summary>
        /// Populates the buffer with world-space bounding boxes of each active block cell.
        /// This ensures cutter contact and voxel emission respect the true piece geometry,
        /// avoiding false bounds on empty notches in L, U, or irregular pieces.
        /// </summary>
        public int GetActiveCellBounds(List<Bounds> resultsBuffer)
        {
            if (resultsBuffer == null)
                return 0;

            resultsBuffer.Clear();

            // 1. Authoritative physical collision cells: each 1x1 block has its own
            // BoxCollider2D on its part slot with true local/world transform.
            if (collisionCells != null && collisionCells.Count > 0)
            {
                for (int i = 0; i < collisionCells.Count; i++)
                {
                    BoxCollider2D cell = collisionCells[i];
                    if (cell == null)
                        continue;

                    Vector3 center = cell.transform.TransformPoint(cell.offset);
                    resultsBuffer.Add(CreateWorldCellBounds(
                        cell.transform,
                        center,
                        cell.size));
                }

                if (resultsBuffer.Count > 0)
                    return resultsBuffer.Count;
            }

            // 2. Modular cell visuals fallback
            if (collisionCellVisuals != null && collisionCellVisuals.Count > 0)
            {
                for (int i = 0; i < collisionCellVisuals.Count; i++)
                {
                    SpriteRenderer visual = collisionCellVisuals[i];
                    if (visual == null)
                        continue;

                    Vector3 center = visual.transform.position;
                    Vector2 cellSize = (fullCollisionCellSizes != null && i < fullCollisionCellSizes.Count)
                        ? fullCollisionCellSizes[i]
                        : Vector2.one;

                    resultsBuffer.Add(CreateWorldCellBounds(
                        visual.transform,
                        center,
                        cellSize));
                }

                if (resultsBuffer.Count > 0)
                    return resultsBuffer.Count;
            }

            // 3. Last fallback: root transform / renderer bounds
            if (wholePieceRenderer != null && wholePieceRenderer.enabled)
            {
                resultsBuffer.Add(wholePieceRenderer.bounds);
                return 1;
            }

            resultsBuffer.Add(new Bounds(transform.position, Vector3.one));
            return 1;
        }

        /// <summary>
        /// Returns the true vertical footprint from the cached cell geometry.
        /// This deliberately does not read Collider2D.bounds: exit handoff
        /// runs while normal piece colliders are disabled.
        /// </summary>
        public bool TryGetActiveCellVerticalExtents(
            out float lowestCellY,
            out float highestCellY)
        {
            lowestCellY = float.PositiveInfinity;
            highestCellY = float.NegativeInfinity;

            if (collisionCells != null && collisionCells.Count > 0)
            {
                for (int index = 0; index < collisionCells.Count; index++)
                {
                    BoxCollider2D cell = collisionCells[index];
                    if (cell == null)
                        continue;

                    Vector3 center = cell.transform.TransformPoint(cell.offset);
                    Vector2 size = fullCollisionCellSizes != null && index < fullCollisionCellSizes.Count
                        ? fullCollisionCellSizes[index]
                        : cell.size;
                    Bounds bounds = CreateWorldCellBounds(cell.transform, center, size);
                    lowestCellY = Mathf.Min(lowestCellY, bounds.min.y);
                    highestCellY = Mathf.Max(highestCellY, bounds.max.y);
                }
            }

            if (lowestCellY != float.PositiveInfinity)
                return true;

            if (collisionCellVisuals != null && collisionCellVisuals.Count > 0)
            {
                for (int index = 0; index < collisionCellVisuals.Count; index++)
                {
                    SpriteRenderer visual = collisionCellVisuals[index];
                    if (visual == null)
                        continue;

                    Vector2 size = fullCollisionCellSizes != null && index < fullCollisionCellSizes.Count
                        ? fullCollisionCellSizes[index]
                        : Vector2.one;
                    Bounds bounds = CreateWorldCellBounds(
                        visual.transform,
                        visual.transform.position,
                        size);
                    lowestCellY = Mathf.Min(lowestCellY, bounds.min.y);
                    highestCellY = Mathf.Max(highestCellY, bounds.max.y);
                }
            }

            if (lowestCellY != float.PositiveInfinity)
                return true;

            lowestCellY = transform.position.y - .5f;
            highestCellY = transform.position.y + .5f;
            return true;
        }

        private static Bounds CreateWorldCellBounds(
            Transform cellTransform,
            Vector3 center,
            Vector2 localSize)
        {
            // TransformVector includes both the hierarchy scale and rotation.
            // Summing the projected local axes yields the world-space AABB of
            // this actual cell instead of treating a rotated cell as axis-aligned.
            Vector3 worldWidth = cellTransform.TransformVector(new Vector3(localSize.x, 0f, 0f));
            Vector3 worldHeight = cellTransform.TransformVector(new Vector3(0f, localSize.y, 0f));
            float width = Mathf.Max(.2f, Mathf.Abs(worldWidth.x) + Mathf.Abs(worldHeight.x));
            float height = Mathf.Max(.2f, Mathf.Abs(worldWidth.y) + Mathf.Abs(worldHeight.y));
            return new Bounds(center, new Vector3(width, height, 1f));
        }

        public void RemoveVoxelPresentation(IReadOnlyList<VoxelShard> voxels)
        {
            if (voxels == null || voxels.Count == 0 || configuredVoxelShards.Count == 0)
                return;

            for (int voxelIndex = 0; voxelIndex < voxels.Count; voxelIndex++)
            {
                VoxelShard voxel = voxels[voxelIndex];
                for (int configuredIndex = configuredVoxelShards.Count - 1; configuredIndex >= 0; configuredIndex--)
                {
                    if (configuredVoxelShards[configuredIndex] == voxel)
                        configuredVoxelShards.RemoveAt(configuredIndex);
                }
            }

            configuredShredderRenderers = new SpriteRenderer[configuredVoxelShards.Count];
            for (int index = 0; index < configuredVoxelShards.Count; index++)
                configuredShredderRenderers[index] = configuredVoxelShards[index].Renderer;
        }

        public void SetPoolReturnHandler(Action<PuzzlePiece> returnHandler)
        {
            returnToPool = returnHandler;
        }

        public void ReleaseInstance()
        {
            MarkDespawnedInBoard();

            if (returnToPool != null)
            {
                returnToPool(this);
                return;
            }

            Debug.LogError("[PiecePool] A PuzzlePiece was released without a pool return handler. The instance has been disabled instead of destroyed.", this);
            gameObject.SetActive(false);
        }

        private void MarkDespawnedInBoard()
        {
            if (gridDespawned)
                return;

            PrototypeBoard board = PrototypeBoard.Active;
            if (board == null)
                return;

            bool releasedShredderReservation = IsBeingShredded;
            if (!board.TryDespawnPieceFromGrid(this))
                return;

            gridDespawned = true;
            if (releasedShredderReservation)
                PuzzleDragController.WakeUpGravity();
        }

        private List<Vector2Int> cachedActiveVoxelOffsets;
        private Transform cachedFirstActiveVoxel;

        public void InvalidateVoxelCache()
        {
            cachedActiveVoxelOffsets = null;
            cachedFirstActiveVoxel = null;
        }

        public List<Vector2Int> GetActiveVoxelOffsets()
        {
            if (cachedActiveVoxelOffsets != null)
                return cachedActiveVoxelOffsets;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            float size = 1f;
            if (level != null && level.subdivisions > 0)
                size = 1f / level.subdivisions;

            cachedActiveVoxelOffsets = new List<Vector2Int>();
            foreach (Transform child in transform)
            {
                if (child.gameObject.activeSelf)
                {
                    string n = child.name;
                    if (n.Contains("Overlay") || 
                        n.Contains("Selection") || 
                        n.Contains("Collision Geometry") ||
                        n.Contains("Outline") ||
                        n.Contains("Ice") ||
                        n.Contains("Border") ||
                        n.Contains("Count")) 
                        continue;

                    int localX = Mathf.RoundToInt(child.localPosition.x / size);
                    int localY = Mathf.RoundToInt(child.localPosition.y / size);
                    Vector2Int cell = new Vector2Int(localX, localY);
                    if (!cachedActiveVoxelOffsets.Contains(cell))
                        cachedActiveVoxelOffsets.Add(cell);
                }
            }

            if (cachedActiveVoxelOffsets.Count == 0)
            {
                if (solidColliders == null) CacheSolidColliders();
                if (solidColliders != null && solidColliders.Length > 0)
                {
                    for (int i = 0; i < solidColliders.Length; i++)
                    {
                        if (solidColliders[i] != null && solidColliders[i].enabled && solidColliders[i].gameObject.activeInHierarchy)
                        {
                            Vector2 localPos = solidColliders[i].transform.localPosition;
                            int x = Mathf.RoundToInt(localPos.x / size);
                            int y = Mathf.RoundToInt(localPos.y / size);
                            Vector2Int cell = new Vector2Int(x, y);
                            if (!cachedActiveVoxelOffsets.Contains(cell))
                                cachedActiveVoxelOffsets.Add(cell);
                        }
                    }
                }
            }

            if (cachedActiveVoxelOffsets.Count == 0)
                cachedActiveVoxelOffsets.Add(Vector2Int.zero);

            return cachedActiveVoxelOffsets;
        }

        public Transform GetFirstActiveVoxelTransform()
        {
            if (cachedFirstActiveVoxel != null && cachedFirstActiveVoxel.gameObject.activeSelf)
                return cachedFirstActiveVoxel;

            foreach (Transform child in transform)
            {
                if (child.gameObject.activeSelf)
                {
                    string n = child.name;
                    if (n.Contains("Overlay") || 
                        n.Contains("Selection") || 
                        n.Contains("Collision Geometry") ||
                        n.Contains("Outline") ||
                        n.Contains("Ice") ||
                        n.Contains("Border") ||
                        n.Contains("Count")) 
                        continue;

                    cachedFirstActiveVoxel = child;
                    return child;
                }
            }
            return transform;
        }

        private void Start()
        {
            CacheSolidColliders();
        }

        public void SetSelected(bool isSelected)
        {
            // A piece is committed to the shredder as soon as it enters the
            // catch zone. It must not regain drag selection during the feed.
            if (isSelected && (IsMovementLocked || IsShredderInteractionLocked))
                return;

            if (isSelected)
            {
                StopUnlockSourcePulse();
                SetIdleHintHighlighted(false);
            }

            this.isSelected = isSelected;

            ApplyOutlinePresentation();
            ApplyLiftPresentation();
        }

        /// <summary>
        /// Parent of every piece visual. Presentation may scale or offset it;
        /// the piece root, body and collision slots stay authoritative.
        /// </summary>
        internal Transform PresentationRoot => liftView != null ? liftView.VisualRoot : transform;

        /// <summary>
        /// Makes the next lift scale about <paramref name="worldPivot"/> so a
        /// combined group grows as one shape instead of overlapping members.
        /// </summary>
        public void SetLiftPivotWorld(Vector2 worldPivot)
        {
            liftPivotOverride = transform.InverseTransformPoint(worldPivot);
            hasLiftPivotOverride = true;
        }

        /// <summary>World-space bounds of the piece's cell presentation.</summary>
        public bool TryGetPresentationWorldBounds(out Bounds bounds)
        {
            if (collisionCellVisuals == null || collisionCellVisuals.Count == 0)
            {
                bounds = default;
                return false;
            }

            GetModularPresentationBounds(out Vector2 center, out Vector2 size);
            Vector3 scale = transform.lossyScale;
            bounds = new Bounds(
                transform.TransformPoint(center),
                new Vector3(size.x * Mathf.Abs(scale.x), size.y * Mathf.Abs(scale.y), 0f));
            return true;
        }

        private void ApplyLiftPresentation()
        {
            if (liftView == null)
                return;

            if (!isSelected)
            {
                hasLiftPivotOverride = false;
                liftView.Drop();
                return;
            }

            Vector2 pivot = liftPivotOverride;
            if (!hasLiftPivotOverride && collisionCellVisuals != null)
                GetModularPresentationBounds(out pivot, out _);
            liftView.Lift(pivot);
        }

        /// <summary>Presentation-only side-to-side shake for a rejected drop.</summary>
        public bool CanEmitLandingDust(float fallDrop)
        {
            return liftView != null && liftView.CanEmitLandingDust(fallDrop);
        }

        /// <summary>
        /// Bottom edge for landing dust after a grid fall that dropped
        /// <paramref name="fallDrop"/> world units. False when the fall was too short.
        /// Uses the lowest authored collision cells rather than whole-piece sprite
        /// bounds so L/T shapes do not puff across empty overhangs.
        /// </summary>
        public bool TryGetLandingEdge(float fallDrop, out Vector2 bottomLeft, out Vector2 bottomRight)
        {
            bottomLeft = default;
            bottomRight = default;
            if (!CanEmitLandingDust(fallDrop))
                return false;

            if (TryGetLowestCollisionCellsEdge(out bottomLeft, out bottomRight))
                return true;

            return liftView != null && liftView.TryGetLandingEdge(fallDrop, out bottomLeft, out bottomRight);
        }

        private bool TryGetLowestCollisionCellsEdge(out Vector2 bottomLeft, out Vector2 bottomRight)
        {
            bottomLeft = default;
            bottomRight = default;
            if (collisionCells == null || collisionCells.Count == 0)
                return false;

            float lowestY = float.PositiveInfinity;
            for (int index = 0; index < collisionCells.Count; index++)
            {
                BoxCollider2D cell = collisionCells[index];
                if (cell == null)
                    continue;

                Vector3 worldMin = cell.transform.TransformPoint(cell.offset - cell.size * .5f);
                lowestY = Mathf.Min(lowestY, worldMin.y);
            }

            if (float.IsPositiveInfinity(lowestY))
                return false;

            const float RowTolerance = .05f;
            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            for (int index = 0; index < collisionCells.Count; index++)
            {
                BoxCollider2D cell = collisionCells[index];
                if (cell == null)
                    continue;

                Vector2 halfSize = cell.size * .5f;
                Vector3 worldMin = cell.transform.TransformPoint(cell.offset - halfSize);
                if (worldMin.y > lowestY + RowTolerance)
                    continue;

                Vector3 worldMax = cell.transform.TransformPoint(cell.offset + halfSize);
                minX = Mathf.Min(minX, Mathf.Min(worldMin.x, worldMax.x));
                maxX = Mathf.Max(maxX, Mathf.Max(worldMin.x, worldMax.x));
            }

            if (float.IsPositiveInfinity(minX) || float.IsNegativeInfinity(maxX))
                return false;

            bottomLeft = new Vector2(minX, lowestY);
            bottomRight = new Vector2(maxX, lowestY);
            return true;
        }

        /// <summary>Short white flash marking a piece just revealed from a Box or Elevator.</summary>
        public void PlayRevealFlash()
        {
            if (liftView != null)
                liftView.PlayRevealFlash();
        }

        /// <summary>
        /// Presentation-only scale-in when the level opens. Gameplay timing and input
        /// locks are computed by the board and never depend on this tween finishing.
        /// </summary>
        public void PlayLevelEntrance(float delay, TweenConfig tweenConfig)
        {
            if (tweenConfig == null || liftView == null || boxRevealPresentationCaptured)
                return;

            SetIdleHintHighlighted(false);
            Vector2 localPivot = Vector2.zero;
            if (collisionCellVisuals != null)
                GetModularPresentationBounds(out localPivot, out _);

            liftView.PlayLevelEntrance(
                localPivot,
                delay,
                tweenConfig.LevelEntrancePieceDuration,
                tweenConfig.LevelEntranceStartScale,
                tweenConfig.LevelEntranceEase);
        }

        public void SetIdleHintHighlighted(bool highlighted, TweenConfig tweenConfig = null)
        {
            if (highlighted && (IsMovementLocked || IsShredderInteractionLocked || boxRevealPresentationCaptured || isTutorialTargeted || isSelected))
                highlighted = false;

            if (isIdleHintHighlighted == highlighted)
                return;

            if (highlighted)
                StopUnlockSourcePulse();

            isIdleHintHighlighted = highlighted;
            idleHintTween?.Kill();
            idleHintTween = null;
            idleHintProgress = 0f;

            if (!highlighted)
            {
                idleHintConfig = null;
                ClearIdleHintPropertyBlocks();
                if (!IsBomb || IsBombDefused || bombUrgencyPulseTween == null || !bombUrgencyPulseTween.IsActive())
                    RestoreBombBlockColors();
                liftView?.SetIdleHintScale(1f, Vector2.zero);
                ApplyOutlinePresentation();
                return;
            }

            idleHintConfig = tweenConfig;
            CacheIdleHintMaterialBaseValues();
            float halfDuration = tweenConfig != null
                ? tweenConfig.IdleHintPulseHalfDuration
                : DefaultIdleHintPulseHalfDuration;
            idleHintTween = DOTween
                .To(idleHintGetter, idleHintSetter, 1f, halfDuration)
                .SetEase(Ease.InOutSine)
                .SetLoops(-1, LoopType.Yoyo)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        private float GetIdleHintProgress() => idleHintProgress;

        private void ApplyIdleHintProgress(float progress)
        {
            idleHintProgress = progress;
            ApplyHintVisualState(progress, idleHintConfig);
        }

        private void ApplyHintVisualState(float progress, TweenConfig config, float? tintStrengthOverride = null)
        {
            Color glowColor = config != null ? config.IdleHintGlowColor : DefaultIdleHintGlowColor;
            float tintStrength = tintStrengthOverride ?? (config != null ? config.IdleHintTintStrength : DefaultIdleHintTintStrength);
            float scaleMultiplier = config != null ? config.IdleHintScaleMultiplier : DefaultIdleHintScaleMultiplier;

            if (tintStrength > 0f)
                ApplyIdleHintTint(progress * tintStrength, glowColor);

            ApplyOutlinePresentation();

            if (liftView != null && !isSelected)
            {
                Vector2 localPivot = Vector2.zero;
                if (collisionCellVisuals != null)
                    GetModularPresentationBounds(out localPivot, out _);
                float scale = Mathf.Lerp(1f, scaleMultiplier, progress);
                liftView.SetIdleHintScale(scale, localPivot);
            }
        }

        private void CacheIdleHintMaterialBaseValues()
        {
            Material mat = PresentationMaterial;
            if (hasIdleHintMaterialCache && cachedIdleHintMaterial == mat)
                return;

            cachedIdleHintMaterial = mat;
            hasIdleHintMaterialCache = true;
            if (mat == null)
            {
                hasBaseShaderShineColor = false;
                hasBaseShaderShineStrength = false;
                return;
            }

            hasBaseShaderShineColor = mat.HasProperty(IdleHintShineColorId);
            if (hasBaseShaderShineColor)
                baseShaderShineColor = mat.GetColor(IdleHintShineColorId);

            hasBaseShaderShineStrength = mat.HasProperty(IdleHintShineStrengthId);
            if (hasBaseShaderShineStrength)
                baseShaderShineStrength = mat.GetFloat(IdleHintShineStrengthId);
        }

        private void ApplyIdleHintTint(float amount, Color glowColor)
        {
            if (IsBomb && !IsBombDefused && bombUrgencyPulseTween != null && bombUrgencyPulseTween.IsActive())
                return;

            if (PresentationMaterial != null)
            {
                CacheIdleHintMaterialBaseValues();
                if (!hasBaseShaderShineColor && !hasBaseShaderShineStrength)
                    return;

                // Keep base albedo (_Color) untouched so the piece retains its true hue;
                // lift only the shader's specular shine properties for a subtle shimmer.
                Color shineTarget = glowColor;
                shineTarget.a = baseShaderShineColor.a;
                Color shineColor = Color.Lerp(baseShaderShineColor, shineTarget, amount);
                float shineStrength = baseShaderShineStrength + IdleHintShineBoostDelta * amount;
                ApplyIdleHintShineToVisibleBrickRenderers(
                    hasBaseShaderShineColor,
                    shineColor,
                    hasBaseShaderShineStrength,
                    shineStrength);
                return;
            }

            Color tinted = Color.Lerp(VisualColor, glowColor, amount * .5f);
            if (wholePieceRenderer != null && wholePieceRenderer.enabled)
            {
                wholePieceRenderer.color = tinted;
                return;
            }

            if (joinedPieceRenderers.Count > 0)
            {
                for (int index = 0; index < joinedPieceRenderers.Count; index++)
                {
                    SpriteRenderer r = joinedPieceRenderers[index];
                    if (r != null && r.enabled)
                        r.color = tinted;
                }
                return;
            }

            if (collisionCellVisuals != null)
            {
                for (int index = 0; index < collisionCellVisuals.Count; index++)
                {
                    SpriteRenderer r = collisionCellVisuals[index];
                    if (r != null && r.enabled)
                        r.color = tinted;
                }
            }
        }

        private void ApplyIdleHintShineToVisibleBrickRenderers(
            bool setShineColor,
            Color shineColor,
            bool setShineStrength,
            float shineStrength)
        {
            if (IsShredderInteractionLocked)
                return;

            if (idleHintPropertyBlock == null)
                idleHintPropertyBlock = new MaterialPropertyBlock();

            if (wholePieceRenderer != null && wholePieceRenderer.enabled)
            {
                ApplyIdleHintShineToRenderer(wholePieceRenderer, setShineColor, shineColor, setShineStrength, shineStrength);
                return;
            }

            if (joinedPieceRenderers.Count > 0)
            {
                for (int index = 0; index < joinedPieceRenderers.Count; index++)
                {
                    SpriteRenderer r = joinedPieceRenderers[index];
                    if (r != null && r.enabled)
                        ApplyIdleHintShineToRenderer(r, setShineColor, shineColor, setShineStrength, shineStrength);
                }
                return;
            }

            if (collisionCellVisuals != null)
            {
                for (int index = 0; index < collisionCellVisuals.Count; index++)
                {
                    SpriteRenderer r = collisionCellVisuals[index];
                    if (r != null && r.enabled)
                        ApplyIdleHintShineToRenderer(r, setShineColor, shineColor, setShineStrength, shineStrength);
                }
            }
        }

        private void ApplyIdleHintShineToRenderer(
            SpriteRenderer renderer,
            bool setShineColor,
            Color shineColor,
            bool setShineStrength,
            float shineStrength)
        {
            renderer.GetPropertyBlock(idleHintPropertyBlock);
            if (setShineColor)
                idleHintPropertyBlock.SetColor(IdleHintShineColorId, shineColor);
            if (setShineStrength)
                idleHintPropertyBlock.SetFloat(IdleHintShineStrengthId, shineStrength);
            renderer.SetPropertyBlock(idleHintPropertyBlock);
        }

        private void ClearIdleHintPropertyBlocks()
        {
            if (IsShredderInteractionLocked)
                return;

            if (wholePieceRenderer != null)
                wholePieceRenderer.SetPropertyBlock(null);

            for (int index = 0; index < joinedPieceRenderers.Count; index++)
            {
                SpriteRenderer r = joinedPieceRenderers[index];
                if (r != null)
                    r.SetPropertyBlock(null);
            }

            if (collisionCellVisuals != null)
            {
                for (int index = 0; index < collisionCellVisuals.Count; index++)
                {
                    SpriteRenderer r = collisionCellVisuals[index];
                    if (r != null)
                        r.SetPropertyBlock(null);
                }
            }
        }

        /// <summary>Gently pulses the Ice countdown text when the player taps a frozen piece.</summary>
        public void PlayLockedCounterFeedback()
        {
            if (!IsFrozen || boxRevealPresentationCaptured || iceCounterText == null)
                return;

            TweenConfig tweenConfig = GridFallView != null ? GridFallView.Config : null;
            float pulseScale = tweenConfig != null ? tweenConfig.LockedIceCounterPulseScale : 1.08f;
            float pulseDuration = tweenConfig != null ? tweenConfig.LockedIceCounterPulseDuration : .5f;
            StopIceCounterPunch();
            iceCounterPunchTween = iceCounterText.transform
                .DOScale(Vector3.one * pulseScale, pulseDuration * .5f)
                .SetEase(Ease.InOutSine)
                .SetLoops(2, LoopType.Yoyo)
                .SetLink(iceCounterText.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        /// <summary>
        /// Plays one idle-hint-style highlight breath on this Key or Scissor piece
        /// when the player taps a Lock or Rope piece that depends on it.
        /// </summary>
        public void PlayUnlockSourcePulse(TweenConfig tweenConfig = null)
        {
            if (boxRevealPresentationCaptured || IsShredderInteractionLocked)
                return;

            if (IsFrozen)
                PlayLockedCounterFeedback();

            if (isIdleHintHighlighted || isSelected)
                return;

            StopUnlockSourcePulse();
            TweenConfig resolvedConfig = tweenConfig != null ? tweenConfig : (GridFallView != null ? GridFallView.Config : null);
            unlockPulseConfig = resolvedConfig;
            CacheIdleHintMaterialBaseValues();
            float totalDuration = resolvedConfig != null
                ? resolvedConfig.LockedSourceHighlightDuration
                : .45f;
            isUnlockPulseActive = true;
            unlockPulseProgress = 0f;
            unlockPulseTween = DOTween
                .To(unlockPulseGetter, unlockPulseSetter, 1f, totalDuration * .5f)
                .SetEase(Ease.InOutSine)
                .SetLoops(2, LoopType.Yoyo)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnComplete(stopUnlockPulseCallback)
                .SetAutoKill(true);
        }

        private void StopUnlockSourcePulse()
        {
            unlockPulseTween?.Kill();
            unlockPulseTween = null;
            isUnlockPulseActive = false;
            unlockPulseProgress = 0f;
            unlockPulseConfig = null;

            if (!isIdleHintHighlighted)
            {
                ClearIdleHintPropertyBlocks();
                if (!IsBomb || IsBombDefused || bombUrgencyPulseTween == null || !bombUrgencyPulseTween.IsActive())
                    RestoreBombBlockColors();
                if (!isSelected && !isBoosterHoverHighlighted)
                    liftView?.SetIdleHintScale(1f, Vector2.zero);
                ApplyOutlinePresentation();
            }
        }

        private float GetUnlockPulseProgress() => unlockPulseProgress;

        private void ApplyUnlockPulseProgress(float progress)
        {
            unlockPulseProgress = progress;
            if (isIdleHintHighlighted || isSelected || IsShredderInteractionLocked)
                return;

            float strength = unlockPulseConfig != null
                ? unlockPulseConfig.LockedSourceHighlightStrength
                : .04f;
            ApplyHintVisualState(progress, unlockPulseConfig, strength);
        }

        public void PlayRejectShake()
        {
            if (liftView != null)
                liftView.PlayRejectShake();
        }

        /// <summary>True when a drag that ended in its start cell travelled far enough to count as a blocked attempt.</summary>
        public bool IsBlockedDragAttempt(float attemptedWorldDistance)
        {
            return liftView != null && liftView.IsBlockedDragAttempt(attemptedWorldDistance);
        }

        private void ResetLiftPresentation()
        {
            hasLiftPivotOverride = false;
            if (liftView != null)
                liftView.ResetImmediate();
        }

        /// <summary>
        /// Enables the existing selected-outline styling for booster targeting
        /// without changing gameplay state or drag selection.
        /// </summary>
        public void SetBoosterTargeted(bool isTargeted)
        {
            isBoosterTargeted = isTargeted;
            if (!isTargeted)
                SetBoosterHoverHighlighted(false);
            ApplyOutlinePresentation();
        }

        /// <summary>
        /// Highlights a targetable piece while the booster pointer hovers over it.
        /// Presentation-only; cleared automatically on hide or pool reset.
        /// </summary>
        public void SetBoosterHoverHighlighted(bool hovered, float hoverScale = 1.05f)
        {
            if (isBoosterHoverHighlighted == hovered)
                return;

            isBoosterHoverHighlighted = hovered;
            if (!hovered)
            {
                if (!isIdleHintHighlighted)
                {
                    ClearIdleHintPropertyBlocks();
                    if (!IsBomb || IsBombDefused || bombUrgencyPulseTween == null || !bombUrgencyPulseTween.IsActive())
                        RestoreBombBlockColors();
                    if (!isSelected)
                        liftView?.SetIdleHintScale(1f, Vector2.zero);
                }
                ApplyOutlinePresentation();
                return;
            }

            if (!isIdleHintHighlighted && !isSelected && !IsShredderInteractionLocked && !boxRevealPresentationCaptured)
            {
                CacheIdleHintMaterialBaseValues();
                ApplyIdleHintTint(.05f, DefaultIdleHintGlowColor);
                if (liftView != null)
                {
                    Vector2 localPivot = Vector2.zero;
                    if (collisionCellVisuals != null)
                        GetModularPresentationBounds(out localPivot, out _);
                    liftView.SetIdleHintScale(Mathf.Max(1f, hoverScale), localPivot);
                }
            }

            ApplyOutlinePresentation();
        }

        /// <summary>
        /// Raises the already-authored contour of one piece above a tutorial
        /// dimmer. This preserves the real, possibly irregular piece outline
        /// instead of drawing an approximate filled rectangle over it.
        /// Also elevates child SpriteRenderers above the dimmer backdrop so the
        /// piece appears colorful and unobstructed by the dark backdrop.
        /// </summary>
        public bool IsTutorialTargeted => isTutorialTargeted;

        public void SetTutorialTargeted(bool isTargeted, int sortingOrder = 0)
        {
            if (isTutorialTargeted == isTargeted && tutorialTargetSortingOrder == sortingOrder)
                return;

            if (isTargeted)
                SetIdleHintHighlighted(false);
            isTutorialTargeted = isTargeted;
            tutorialTargetSortingOrder = sortingOrder;
            RefreshTargetingForegroundSorting();
            ApplyOutlinePresentation();
        }

        /// <summary>
        /// Keeps a piece's authored visuals in front of the world-space
        /// targeting dimmer. This is presentation-only: it neither marks the
        /// piece as a target nor affects board, input, or lifecycle state.
        /// </summary>
        public void SetBoosterTargetingForeground(bool isForeground, int sortingOrder = 0)
        {
            if (isBoosterTargetingForeground == isForeground &&
                boosterTargetingForegroundSortingOrder == sortingOrder)
            {
                return;
            }

            isBoosterTargetingForeground = isForeground;
            boosterTargetingForegroundSortingOrder = sortingOrder;
            RefreshTargetingForegroundSorting();
            ApplyOutlinePresentation();
        }

        private void RefreshTargetingForegroundSorting()
        {
            bool shouldRenderInForeground = isTutorialTargeted || isBoosterTargetingForeground;
            if (!shouldRenderInForeground)
            {
                RestoreTargetingForegroundSorting();
                return;
            }

            int sortingOrder = isTutorialTargeted
                ? tutorialTargetSortingOrder
                : boosterTargetingForegroundSortingOrder;
            ApplyTargetingForegroundSorting(sortingOrder);
        }

        private void ApplyTargetingForegroundSorting(int sortingOrder)
        {
            if (targetingForegroundRenderers == null)
            {
                SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);
                if (renderers != null && renderers.Length > 0)
                {
                    targetingForegroundRenderers = renderers;
                    targetingForegroundOriginalSortingOrders = new int[renderers.Length];
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        SpriteRenderer renderer = renderers[i];
                        if (renderer != null)
                            targetingForegroundOriginalSortingOrders[i] = renderer.sortingOrder;
                    }
                }

                TextMeshPro[] texts = GetComponentsInChildren<TextMeshPro>(true);
                if (texts != null && texts.Length > 0)
                {
                    targetingForegroundTexts = texts;
                    targetingForegroundTextOriginalSortingOrders = new int[texts.Length];
                    for (int i = 0; i < texts.Length; i++)
                    {
                        TextMeshPro text = texts[i];
                        if (text != null && text.renderer != null)
                            targetingForegroundTextOriginalSortingOrders[i] = text.renderer.sortingOrder;
                    }
                }
            }

            int targetOrder = Mathf.Max(0, sortingOrder - 1);
            if (targetingForegroundRenderers != null)
            {
                for (int i = 0; i < targetingForegroundRenderers.Length; i++)
                {
                    SpriteRenderer renderer = targetingForegroundRenderers[i];
                    if (renderer != null && renderer.transform.IsChildOf(transform))
                        renderer.sortingOrder = targetOrder;
                }
            }

            if (targetingForegroundTexts != null)
            {
                for (int i = 0; i < targetingForegroundTexts.Length; i++)
                {
                    TextMeshPro text = targetingForegroundTexts[i];
                    if (text != null && text.renderer != null && text.transform.IsChildOf(transform))
                        text.renderer.sortingOrder = targetOrder;
                }
            }
        }

        private void RestoreTargetingForegroundSorting()
        {
            if (targetingForegroundRenderers != null && targetingForegroundOriginalSortingOrders != null)
            {
                for (int i = 0; i < targetingForegroundRenderers.Length; i++)
                {
                    SpriteRenderer renderer = targetingForegroundRenderers[i];
                    if (renderer != null && renderer.transform.IsChildOf(transform))
                    {
                        renderer.sortingOrder = targetingForegroundOriginalSortingOrders[i];
                    }
                }
                targetingForegroundRenderers = null;
                targetingForegroundOriginalSortingOrders = null;
            }

            if (targetingForegroundTexts != null && targetingForegroundTextOriginalSortingOrders != null)
            {
                for (int i = 0; i < targetingForegroundTexts.Length; i++)
                {
                    TextMeshPro text = targetingForegroundTexts[i];
                    if (text != null && text.renderer != null && text.transform.IsChildOf(transform))
                    {
                        text.renderer.sortingOrder = targetingForegroundTextOriginalSortingOrders[i];
                    }
                }
                targetingForegroundTexts = null;
                targetingForegroundTextOriginalSortingOrders = null;
            }
        }

        /// <summary>
        /// Appends the current world-space footprints of each runtime cell
        /// without allocating. Hammer targeting uses these only as visual
        /// overlays; the board remains the action authority.
        /// </summary>
        public void CollectTargetableCells(List<TargetableCell> results)
        {
            if (results == null || IsMovementLocked || IsShredderInteractionLocked)
                return;

            int cellCount = collisionCells != null && collisionCells.Count > 0
                ? collisionCells.Count
                : (collisionCellVisuals != null ? collisionCellVisuals.Count : 0);
            if (cellCount == 0)
                return;

            for (int index = 0; index < cellCount; index++)
            {
                BoxCollider2D cell = collisionCells != null && index < collisionCells.Count
                    ? collisionCells[index]
                    : null;
                SpriteRenderer visual = collisionCellVisuals != null && index < collisionCellVisuals.Count
                    ? collisionCellVisuals[index]
                    : null;

                if (cell == null && (visual == null || !visual.gameObject.activeInHierarchy))
                    continue;

                Vector2 center = GetCellWorldCenter(cell, visual);
                Vector2 worldSize;
                if (fullCollisionCellSizes != null && index < fullCollisionCellSizes.Count)
                {
                    Vector3 scale = cell != null
                        ? cell.transform.lossyScale
                        : (visual != null ? visual.transform.lossyScale : Vector3.one);
                    Vector2 localSize = fullCollisionCellSizes[index];
                    worldSize = new Vector2(
                        localSize.x * Mathf.Abs(scale.x),
                        localSize.y * Mathf.Abs(scale.y));
                }
                else
                {
                    worldSize = GetCellWorldSize(cell, visual);
                }

                results.Add(new TargetableCell(center, worldSize));
            }
        }

        /// <summary>
        /// Resolves a point inside the rendered modular block and returns that
        /// block's complete world footprint. Tutorial presentation uses this to
        /// frame one authored block rather than one fine-grid subdivision.
        /// </summary>
        public bool TryGetTargetableCellAt(Vector2 worldPosition, out TargetableCell targetableCell)
        {
            targetableCell = default;
            if (!TryGetCellIndexAt(worldPosition, out int targetIndex) ||
                collisionCells == null || fullCollisionCellSizes == null ||
                targetIndex < 0 || targetIndex >= collisionCells.Count ||
                targetIndex >= fullCollisionCellSizes.Count)
                return false;

            BoxCollider2D cell = collisionCells[targetIndex];
            if (cell == null)
                return false;

            SpriteRenderer visual = collisionCellVisuals != null && targetIndex < collisionCellVisuals.Count
                ? collisionCellVisuals[targetIndex]
                : null;
            Vector3 scale = cell.transform.lossyScale;
            Vector2 localSize = fullCollisionCellSizes[targetIndex];
            targetableCell = new TargetableCell(
                GetCellWorldCenter(cell, visual),
                new Vector2(
                    localSize.x * Mathf.Abs(scale.x),
                    localSize.y * Mathf.Abs(scale.y)));
            return true;
        }

        internal void ApplyOutlinePresentation()
        {
            bool useTargetOutline = isSelected || isBoosterTargeted || isTutorialTargeted;
            float outlineWidth = useTargetOutline ? selectedOutlineWidth : restingOutlineWidth;
            Color outlineColor = useTargetOutline ? selectedOutlineColor : restingOutlineColor;
            if (!useTargetOutline && (isIdleHintHighlighted || isUnlockPulseActive))
            {
                TweenConfig activeHintConfig = isIdleHintHighlighted ? idleHintConfig : unlockPulseConfig;
                float activeHintProgress = isIdleHintHighlighted
                    ? idleHintProgress
                    : unlockPulseProgress * .5f;
                Color glowColor = activeHintConfig != null ? activeHintConfig.IdleHintGlowColor : DefaultIdleHintGlowColor;
                glowColor.a *= IdleHintOutlineAlpha;
                outlineWidth = Mathf.Lerp(restingOutlineWidth, selectedOutlineWidth * IdleHintOutlineWidthFactor, activeHintProgress);
                outlineColor = Color.Lerp(restingOutlineColor, glowColor, activeHintProgress);
            }
            int sortingOrder = isTutorialTargeted
                ? tutorialTargetSortingOrder
                : isBoosterTargetingForeground
                    ? boosterTargetingForegroundSortingOrder
                    : useTargetOutline ? selectedOutlineSortingOrder : restingOutlineSortingOrder;
            if (isBoosterHoverHighlighted && isBoosterTargeted)
            {
                outlineWidth *= 1.35f;
                outlineColor = Color.Lerp(outlineColor, new Color(1f, .96f, .55f, 1f), .65f);
                sortingOrder += 1;
            }
            for (int index = 0; index < outlineRenderers.Count; index++)
            {
                LineRenderer outline = outlineRenderers[index];
                // A pooled piece is reset before RuntimePieceFactory rebuilds
                // its contour. LineRenderer rejects presentation updates while
                // it has no valid contour points.
                if (outline == null || outline.positionCount < 3)
                    continue;

                outline.startWidth = outlineWidth;
                outline.endWidth = outlineWidth;
                outline.startColor = outlineColor;
                outline.endColor = outlineColor;
                outline.sortingOrder = sortingOrder;
            }
        }

        public void ConfigureOutlinePresentation(
            float restingWidth,
            float selectedWidth,
            Color restingColor,
            Color selectedColor,
            int restingSortingOrder,
            int selectedSortingOrder)
        {
            restingOutlineWidth = Mathf.Max(0.001f, restingWidth);
            selectedOutlineWidth = Mathf.Max(0.001f, selectedWidth);
            restingOutlineColor = restingColor;
            selectedOutlineColor = selectedColor;
            restingOutlineSortingOrder = restingSortingOrder;
            selectedOutlineSortingOrder = selectedSortingOrder;
            ApplyOutlinePresentation();
        }

        public void ConfigureCollisionGeometry(
            CompositeCollider2D composite,
            List<BoxCollider2D> cells,
            List<SpriteRenderer> cellVisuals)
        {
            List<Vector2> cellSizes = new List<Vector2>(cells.Count);
            for (int i = 0; i < cells.Count; i++)
                cellSizes.Add(cells[i].size);

            ConfigureCollisionGeometry(composite, cells, cellVisuals, cellSizes);
        }

        public void Configure(PieceRuntimeSetup setup)
        {
            PrepareForRuntimeSetup();
            ConfigureSourcePieceId(setup.SourcePieceId);
            ConfigureProgressUnits(setup.ProgressUnits);
            ConfigureVisualColor(setup.VisualColor);
            ConfigureCollisionGeometry(
                setup.CompositeCollider,
                setup.CollisionCells,
                setup.CollisionCellVisuals);
            iceOverlaySprite = setup.IceOverlaySprite;
            iceOverlayTint = setup.IceOverlayTint;
            iceFrostTint = setup.IceFrostTint;
            bombOverlaySprite = setup.BombOverlaySprite;
            bombFuseGlowSprite = setup.BombFuseGlowSprite;
            bombFuseGlowNormalizedOffset = setup.BombFuseGlowNormalizedOffset;
            bombFuseNormalizedOffset = setup.BombFuseNormalizedOffset;
            bombFuseScale = setup.BombFuseScale;
            bombFuseCordSprite = setup.BombFuseCordSprite;
            bombFuseCordMaterial = setup.BombFuseCordMaterial;
            bombFuseOverlayMaterial = setup.BombFuseOverlayMaterial;
            bombFuseCordBaseNormalizedOffset = setup.BombFuseCordBaseNormalizedOffset;
            bombFuseCordLengthFraction = setup.BombFuseCordLengthFraction;
            bombFuseCordAngleDegrees = setup.BombFuseCordAngleDegrees;
            bombFuseStubClipMinNormalized = setup.BombFuseStubClipMinNormalized;
            bombOverlayFill = setup.BombOverlayFill;
            bombDefuseSplitMaterial = setup.BombDefuseSplitMaterial;
            bombShredderVoxelSubdivisions = Mathf.Clamp(setup.BombShredderVoxelSubdivisions, 2, 8);
            bool usesIce = UsesIceCountdown(setup.SpecialBlockType);
            ConfigureFreeze(
                usesIce ? setup.FrozenMoveCount : 0,
                setup.IceCounterFont,
                setup.IceCounterFontSize,
                setup.IceCounterTextColor,
                setup.IceCounterOutlineColor,
                setup.IceCounterOutlineWidth,
                setup.IceCounterOffset,
                setup.IceCounterSortingOrder);
            iceParticleVfxHandle = usesIce && setup.FrozenMoveCount > 0
                ? iceParticleVfx?.RentPair()
                : null;
            bombFuseVfxHandle = setup.SpecialBlockType == PieceSpecialBlockType.Bomb
                ? bombFuseParticleVfx?.Rent()
                : null;
            ConfigureBomb(
                setup.SpecialBlockType == PieceSpecialBlockType.Bomb,
                setup.BombTimerSeconds,
                setup.BombCounterFontSize,
                setup.BombCounterTextColor,
                setup.BombCounterOutlineColor,
                setup.BombCounterOutlineWidth,
                setup.BombCounterOffset,
                setup.BombCounterFont,
                setup.BombCounterSortingOrder);
            ConfigureKeyLock(setup);
            ConfigureRopeScissor(setup);
        }

        /// <summary>
        /// Any piece type may carry an initial ice countdown when authored
        /// with a positive <see cref="PieceDefinition.frozenMoveCount"/>.
        /// </summary>
        public static bool UsesIceCountdown(PieceSpecialBlockType type)
        {
            return true;
        }

        public void ConfigureIceParticleVfx(IIceBlockParticleVfx particleVfx)
        {
            iceParticleVfx = particleVfx;
        }

        public void ConfigureBombFuseParticleVfx(IBombFuseParticleVfx particleVfx)
        {
            bombFuseParticleVfx = particleVfx;
        }

        private void PrepareForRuntimeSetup()
        {
            ClearIceVisuals();
            ClearBombVisuals();
            ReleaseBombFuseHandle();
            SetIdleHintHighlighted(false);
            StopUnlockSourcePulse();
            ResetKeyLockState();
            ResetRopeScissorState();
            ClearWholePiecePresentation();
            iceOverlaySprite = null;
            iceOverlayTint = new Color(1f, 1f, 1f, .42f);
            iceFrostTint = new Color(1f, 1f, 1f, .18f);
            bombOverlaySprite = null;
            bombFuseGlowSprite = null;
            bombFuseGlowNormalizedOffset = new Vector2(.24f, .28f);
            bombFuseNormalizedOffset = new Vector2(.411f, .354f);
            bombFuseScale = .18f;
            bombFuseCordSprite = null;
            bombFuseCordMaterial = null;
            bombFuseOverlayMaterial = null;
            bombFuseCordBaseNormalizedOffset = new Vector2(.28f, .34f);
            bombFuseCordLengthFraction = .44f;
            bombFuseCordAngleDegrees = 28f;
            bombFuseStubClipMinNormalized = new Vector2(.26f, .315f);
            bombOverlayFill = .936f;
            bombDefuseSplitMaterial = null;
            bombShredderVoxelSubdivisions = 4;
            shredderReservationCells.Clear();
            shredderCellsReadyToRelease.Clear();
            shredderReservationStartBodyY = 0f;
            shredderHandoffMode = ShredderHandoffMode.None;
            keepShredderGridReservationUntilDespawn = false;
            ApplyLifecyclePhysicsProfile(PieceState.Spawned);
            destructionReported = false;
            useFullCollisionGeometry = false;
            isSelected = false;
            ResetLiftPresentation();
            isBoosterTargeted = false;
            isBoosterHoverHighlighted = false;
            isTutorialTargeted = false;
            isBoosterTargetingForeground = false;
            RestoreTargetingForegroundSorting();
            IsFrozen = false;
            IsBomb = false;
            IsBombDefused = false;
            BombTimerSeconds = 0f;
            bombRemainingSeconds = -1f;
            FrozenBombElapsedSeconds = 0f;
            previousBombRemaining = -1;
            InvalidateVoxelCache();
        }

        public void ConfigureProgressUnits(int units)
        {
            ProgressUnits = Mathf.Max(1, units);
            RemainingProgressUnits = ProgressUnits;
        }

        public void ConfigureSourcePieceId(int sourcePieceId)
        {
            SourcePieceId = sourcePieceId;
        }

        /// <summary>
        /// Builds the authoritative fine-grid shape from this fragment's live
        /// collider cells. Hammer splitting changes topology at runtime, so the
        /// original level definition can no longer describe this particular
        /// fragment.
        /// </summary>
        public bool TryCreateGridModel(
            GravityLevelDefinition level,
            int modelId,
            out PieceModel model)
        {
            model = null;
            if (level == null || Body == null || collisionCells == null || collisionCells.Count == 0)
                return false;

            // A runtime collider is not always one fine grid cell.  The piece
            // factory collapses complete modules into a single 1x1 collider,
            // which represents subdivisions * subdivisions fine cells.  Using
            // just collider.bounds.center here made a hammer fragment look
            // almost empty to the grid and allowed other pieces to overlap its
            // visible area.  Expand every collider back into its full fine-cell
            // footprint before constructing the authoritative model.
            List<GridCoordinate> worldCells = new List<GridCoordinate>(collisionCells.Count);
            GridCoordinate minimum = default;
            bool hasCell = false;
            for (int index = 0; index < collisionCells.Count; index++)
            {
                BoxCollider2D cell = collisionCells[index];
                if (cell == null)
                    continue;

                // The resting collision profile deliberately shrinks colliders
                // by a small skin. That profile is presentation/physics
                // support only; deriving the board footprint from bounds made
                // a hammer fragment's grid cells depend on that shrink and
                // could move it into a neighbouring obstacle or piece.
                Vector2 fullLocalSize = fullCollisionCellSizes != null && index < fullCollisionCellSizes.Count
                    ? fullCollisionCellSizes[index]
                    : cell.size;
                Vector3 lossyScale = cell.transform.lossyScale;
                Vector2 fullWorldSize = Vector2.Scale(
                    fullLocalSize,
                    new Vector2(Mathf.Abs(lossyScale.x), Mathf.Abs(lossyScale.y)));
                Vector2 fullWorldCenter = cell.transform.TransformPoint(cell.offset);
                int fineWidth = Mathf.Max(
                    1,
                    Mathf.RoundToInt(fullWorldSize.x * level.subdivisions));
                int fineHeight = Mathf.Max(
                    1,
                    Mathf.RoundToInt(fullWorldSize.y * level.subdivisions));
                float fineCellSize = 1f / level.subdivisions;
                GridCoordinate bottomLeft = GravityLevelGridCoordinates.WorldToFineCell(
                    level,
                    new Vector2(
                        fullWorldCenter.x - fullWorldSize.x * .5f + fineCellSize * .5f,
                        fullWorldCenter.y - fullWorldSize.y * .5f + fineCellSize * .5f));

                for (int y = 0; y < fineHeight; y++)
                {
                    for (int x = 0; x < fineWidth; x++)
                    {
                        GridCoordinate coordinate = new GridCoordinate(
                            bottomLeft.X + x,
                            bottomLeft.Y + y);
                        if (!hasCell)
                        {
                            minimum = coordinate;
                            hasCell = true;
                        }
                        else
                        {
                            minimum = new GridCoordinate(
                                Mathf.Min(minimum.X, coordinate.X),
                                Mathf.Min(minimum.Y, coordinate.Y));
                        }

                        worldCells.Add(coordinate);
                    }
                }
            }

            if (!hasCell)
                return false;

            List<GridCoordinate> localCells = new List<GridCoordinate>(worldCells.Count);
            for (int index = 0; index < worldCells.Count; index++)
            {
                GridCoordinate worldCell = worldCells[index];
                localCells.Add(new GridCoordinate(
                    worldCell.X - minimum.X,
                    worldCell.Y - minimum.Y));
            }

            // Fragment topology is generated from this root's rendered slot
            // layout. Use the root position for its pivot as well: a pooled
            // Rigidbody may still expose its previous physics pose until the
            // next physics sync, which would shift the grid model away from
            // the newly built collider and visual geometry.
            GridCoordinate pivot = GravityLevelGridCoordinates.WorldToFineCell(
                level,
                transform.position);
            GridCoordinate pivotOffset = new GridCoordinate(
                minimum.X - pivot.X,
                minimum.Y - pivot.Y);
            model = new PieceModel(modelId, minimum, pivotOffset, localCells);
            return true;
        }

        public void ConfigureRemainingProgress(float units)
        {
            RemainingProgressUnits = Mathf.Max(0f, units);
        }

        public void ConfigureVisualColor(Color color)
        {
            VisualColor = new Color(color.r, color.g, color.b, 1f);
        }

        /// <summary>
        /// Supplies shared materials for a pooled root. This is presentation
        /// data only: board occupancy and collider geometry remain unchanged.
        /// </summary>
        public void ConfigurePresentationMaterials(
            Material normalMaterial,
            Material iceMaterial,
            Material fallbackMaterial)
        {
            PresentationMaterial = normalMaterial;
            icePresentationMaterial = iceMaterial;
            fallbackPresentationMaterial = fallbackMaterial;
        }

        /// <summary>
        /// Keeps a piece visually available for a presentation-only removal
        /// such as the rocket booster. Board physics and colliders must not
        /// participate while the transform is carried by the presentation.
        /// </summary>
        public void PrepareForPresentationRemoval()
        {
            SetSelected(false);
            ApplyLifecyclePhysicsProfile(PieceState.Despawned);
        }

        /// <summary>
        /// The piece root is the only Unity-side writer of Rigidbody2D,
        /// collider, material and layer state. Gameplay code must first move
        /// the authoritative PieceModel through its lifecycle, then ask this
        /// adapter to apply the matching engine profile. No profile inherits
        /// state from a previous phase.
        /// </summary>
        public void ApplyLifecyclePhysicsProfile(
            PieceState state,
            ShredderConfig shredderConfig = null,
            float downwardEntrySpeed = 0f)
        {
            // Each per-cell collider write in a profile (layer, material, size,
            // trigger, enabled) regenerates a Synchronous composite on its own.
            // On large pieces that cost grows quadratically and froze device
            // frames for seconds, so the whole profile shares one generation.
            bool batchCompositeGeometry = compositeCollider != null &&
                compositeCollider.generationType == CompositeCollider2D.GenerationType.Synchronous;
            if (batchCompositeGeometry)
            {
                compositeCollider.generationType = CompositeCollider2D.GenerationType.Manual;
                isBatchingCompositeGeometry = true;
            }

            try
            {
                ApplyLifecyclePhysicsProfileCore(state, shredderConfig, downwardEntrySpeed);
            }
            finally
            {
                if (batchCompositeGeometry)
                {
                    isBatchingCompositeGeometry = false;
                    compositeCollider.GenerateGeometry();
                    compositeCollider.generationType = CompositeCollider2D.GenerationType.Synchronous;
                }
            }
        }

        private void ApplyLifecyclePhysicsProfileCore(
            PieceState state,
            ShredderConfig shredderConfig,
            float downwardEntrySpeed)
        {
            switch (state)
            {
                case PieceState.Spawned:
                case PieceState.Placed:
                case PieceState.Dragging:
                case PieceState.Falling:
                case PieceState.HandoffToPhysics:
                case PieceState.Despawned:
                    ApplyGridPhysicsProfile();
                    return;

                case PieceState.OpenFreefall:
                    ApplyOpenFreefallPhysicsProfile(shredderConfig, downwardEntrySpeed);
                    return;

                case PieceState.Shredding:
                    ApplyShreddingPhysicsProfile();
                    return;

                default:
                    Debug.LogWarning($"[PiecePhysics] Unsupported lifecycle state '{state}' for piece {SourcePieceId}.", this);
                    return;
            }
        }

        /// <summary>
        /// Grid owns normal board movement. Physical collision geometry is
        /// intentionally inactive here: selection comes from the authoritative
        /// grid rather than Physics2D overlap queries.
        /// </summary>
        private void ApplyGridPhysicsProfile()
        {
            // Leave the simulation first so collider writes below do not
            // update broadphase shapes one by one.
            if (Body != null)
                Body.simulated = false;

            RestoreDefaultPhysicsLayers();
            RestoreDefaultCollisionMaterials();
            useFullCollisionGeometry = false;
            ApplyCollisionProfile();
            SetPiecePhysicsCollidersEnabled(false, false);
            PhysicsProfile = PiecePhysicsProfile.Grid;
            hasAppliedPhysicsProfile = true;

            if (Body == null)
                return;

            Body.position = transform.position;
            Body.rotation = transform.eulerAngles.z;
            Body.velocity = Vector2.zero;
            Body.angularVelocity = 0f;
            Body.drag = 0f;
            Body.angularDrag = 0f;
            Body.gravityScale = 0f;
            Body.bodyType = RigidbodyType2D.Kinematic;
            Body.constraints = RigidbodyConstraints2D.FreezeAll;
            Body.interpolation = RigidbodyInterpolation2D.None;
            Body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            Body.useFullKinematicContacts = false;
            Body.sleepMode = RigidbodySleepMode2D.NeverSleep;
            Body.simulated = false;
        }

        /// <summary>
        /// Restores the non-simulated grid profile before transform-owned grid
        /// input or presentation takes control. Rigidbody interpolation has no
        /// role here because the grid movement never uses Physics2D simulation.
        /// </summary>
        public void PrepareGridPresentationProfile()
        {
            // Drag start/release and grid falls call this for pieces that are
            // already grid-owned. Rebuilding every collider and the composite
            // geometry again stalled the release frame on large pieces, which
            // delayed the selection outline from clearing. Grid-profile collider
            // edits regenerate their own geometry, so only the pose needs sync.
            if (hasAppliedPhysicsProfile &&
                PhysicsProfile == PiecePhysicsProfile.Grid &&
                (Body == null || (!Body.simulated && Body.bodyType == RigidbodyType2D.Kinematic)))
            {
                if (Body != null)
                {
                    Body.position = transform.position;
                    Body.rotation = transform.eulerAngles.z;
                }
                return;
            }

            ApplyLifecyclePhysicsProfile(PieceState.Placed);
        }

        /// <summary>
        /// Updates the representation of an already-authorized grid move.
        /// Grid legality remains in PrototypeBoard; this only keeps the
        /// Rigidbody pose synchronized with that owned grid transform.
        /// </summary>
        public void SetGridPresentationPosition(Vector2 position, bool synchronizeTransforms = true)
        {
            if (PhysicsProfile != PiecePhysicsProfile.Grid)
                return;

            transform.position = position;
            if (Body != null)
                Body.position = position;
            if (synchronizeTransforms)
                Physics2D.SyncTransforms();
        }

        /// <summary>
        /// Applies the isolated off-board physics profile. This deliberately
        /// does not call any shredder support/approach setup: its only allowed
        /// contacts are other OpenFreefall pieces.
        /// </summary>
        private void ApplyOpenFreefallPhysicsProfile(ShredderConfig config, float downwardSpeed)
        {
            if (config == null)
                return;

            SetPiecePhysicsCollidersEnabled(true, false);
            if (config.FeedPhysicsMaterial != null)
                ApplyShredderCollisionMaterial(config.FeedPhysicsMaterial);
            else
                RestoreDefaultCollisionMaterials();
            ApplyPhysicsLayer(ShredderPhysicsLayers.FreefallLayer);
            useFullCollisionGeometry = true;
            ApplyCollisionProfile();
            if (compositeCollider != null)
            {
                if (config.FeedPhysicsMaterial != null)
                    compositeCollider.sharedMaterial = config.FeedPhysicsMaterial;
                if (!isBatchingCompositeGeometry)
                    compositeCollider.GenerateGeometry();
            }
            PhysicsProfile = PiecePhysicsProfile.OpenFreefall;
            hasAppliedPhysicsProfile = true;
            if (Body == null)
                return;

            // The kinematic exit phase owns the transform. Synchronise that
            // exact pose before Dynamic simulation starts so Box2D never
            // resolves from a stale pooled position.
            Body.position = transform.position;
            Body.rotation = 0f;
            transform.rotation = Quaternion.identity;
            Body.simulated = true;
            Body.bodyType = RigidbodyType2D.Dynamic;
            Body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            Body.constraints = RigidbodyConstraints2D.FreezePositionX | RigidbodyConstraints2D.FreezeRotation;
            Body.gravityScale = config.PhysicsFreefallGravityScale;
            Body.drag = 0f;
            Body.angularDrag = 0f;
            Body.useFullKinematicContacts = false;
            Body.interpolation = RigidbodyInterpolation2D.Interpolate;
            Body.sleepMode = RigidbodySleepMode2D.NeverSleep;
            Body.velocity = Vector2.down * Mathf.Max(downwardSpeed, config.PhysicsFreefallEntrySpeed);
            Body.angularVelocity = 0f;
            Body.WakeUp();
        }

        /// <summary>
        /// Shredding is a controlled presentation stage. The Rigidbody and
        /// every physical collider are inert before the feed coroutine moves
        /// the visual root and emits debris.
        /// </summary>
        private void ApplyShreddingPhysicsProfile()
        {
            if (Body != null)
                Body.simulated = false;

            RestoreDefaultPhysicsLayers();
            RestoreDefaultCollisionMaterials();
            useFullCollisionGeometry = true;
            ApplyCollisionProfile();
            SetPiecePhysicsCollidersEnabled(false, false);
            PhysicsProfile = PiecePhysicsProfile.Shredding;
            hasAppliedPhysicsProfile = true;
            if (Body == null)
                return;

            Body.velocity = Vector2.zero;
            Body.angularVelocity = 0f;
            Body.drag = 0f;
            Body.angularDrag = 0f;
            Body.gravityScale = 0f;
            Body.bodyType = RigidbodyType2D.Kinematic;
            Body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            Body.constraints = RigidbodyConstraints2D.FreezeAll;
            Body.useFullKinematicContacts = false;
            Body.interpolation = RigidbodyInterpolation2D.None;
            Body.sleepMode = RigidbodySleepMode2D.StartAsleep;
            Body.simulated = false;
        }

        /// <summary>
        /// Advances the non-physical shred presentation after its lifecycle
        /// has entered Shredding. No Rigidbody state is mutated here.
        /// </summary>
        public void MoveShreddingPresentation(float downwardDistance)
        {
            if (PhysicsProfile != PiecePhysicsProfile.Shredding)
                return;

            // Pieces never tilt; the feed is a straight vertical descent.
            transform.SetPositionAndRotation(
                transform.position + Vector3.down * downwardDistance,
                Quaternion.identity);
        }

        /// <summary>
        /// Resolves the one possible FixedUpdate overshoot when a Dynamic
        /// freefall body crosses the cutter seam. This is part of the
        /// OpenFreefall-to-Shredding transition, after physics has already
        /// been disabled; no running Rigidbody is teleported.
        /// </summary>
        public bool AlignShreddingFootprintToCutter(float cutterSeamY)
        {
            if (PhysicsProfile != PiecePhysicsProfile.Shredding ||
                !TryGetActiveCellVerticalExtents(out float lowestCellY, out _))
            {
                return false;
            }

            float correction = cutterSeamY - lowestCellY;
            if (Mathf.Approximately(correction, 0f))
                return true;

            transform.position += Vector3.up * correction;
            if (Body != null)
                Body.position = transform.position;
            return true;
        }

        private void SetPiecePhysicsCollidersEnabled(bool enabled, bool isTrigger)
        {
            if (solidColliders == null)
                CacheSolidColliders();

            if (solidColliders == null)
                return;

            for (int index = 0; index < solidColliders.Length; index++)
            {
                Collider2D collider = solidColliders[index];
                if (collider == null)
                    continue;

                // Unchanged writes still dirty the collider on device.
                if (collider.isTrigger != isTrigger)
                    collider.isTrigger = isTrigger;
                if (collider.enabled != enabled)
                    collider.enabled = enabled;
            }
        }

        /// <summary>
        /// Applies the authored shredder-feed material to colliders already
        /// cached by this piece. No hierarchy search occurs during feed.
        /// </summary>
        private void ApplyShredderCollisionMaterial(PhysicsMaterial2D material)
        {
            if (material == null || solidColliders == null)
                return;

            for (int index = 0; index < solidColliders.Length; index++)
            {
                if (solidColliders[index] != null)
                    solidColliders[index].sharedMaterial = material;
            }
        }

        /// <summary>
        /// Captures the authored renderer state immediately before a shredder
        /// feed changes clipping or visibility. Pool return restores this state
        /// before the next piece rents the prefab root.
        /// </summary>
        public void BeginShredderPresentation(
            SpriteRenderer[] renderers,
            float shredderY,
            ShredderConfig shredderConfig)
        {
            RestoreShredderPresentation();
            // The collider footprint shrinks one board cell at a time during
            // a shredder feed. Its outline would therefore draw artificial
            // horizontal seams through the still-visible voxel presentation.
            // The next pool spawn restores the authored root outline.
            SetOutlineRenderersEnabled(false);

            if (renderers == null || renderers.Length == 0)
                return;

            shredderPresentationRenderers = renderers;
            EnsureShredderPresentationCapacity(renderers.Length);
            shredderPresentationCount = renderers.Length;
            hasShredderPresentationSnapshot = true;
            shredderPresentationOutlineSortingOrder = rootOutline != null
                ? rootOutline.sortingOrder
                : 0;
            for (int index = 0; index < renderers.Length; index++)
            {
                SpriteRenderer renderer = renderers[index];
                if (renderer == null)
                    continue;

                shredderPresentationEnabledStates[index] = renderer.enabled;
                shredderPresentationMaskStates[index] = renderer.maskInteraction;
                shredderPresentationSortingOrders[index] = renderer.sortingOrder;
            }

            if (shredderConfig != null && shredderConfig.EnableAdvancedShreddingPresentation)
                shredderDissolvePresentation?.Begin(
                    renderers,
                    shredderY,
                    shredderConfig,
                    VisualColor);
        }

        /// <summary>
        /// Keeps later pieces visually behind the active shredder feed. This
        /// affects presentation only; board occupancy remains owned by the
        /// grid reservation captured at handoff.
        /// </summary>
        public void SetShredderPresentationDepth(int sortingOrderOffset)
        {
            if (shredderPresentationRenderers == null ||
                shredderPresentationSortingOrders == null)
                return;

            for (int index = 0; index < shredderPresentationRenderers.Length; index++)
            {
                SpriteRenderer renderer = shredderPresentationRenderers[index];
                if (renderer != null && renderer.transform.IsChildOf(transform))
                    renderer.sortingOrder = shredderPresentationSortingOrders[index] + sortingOrderOffset;
            }

            SetOutlineRenderersSortingOrder(shredderPresentationOutlineSortingOrder + sortingOrderOffset);
        }

        public void ApplyShredderPresentationClipping()
        {
            if (shredderPresentationRenderers == null)
                return;

            // The dissolve shader clips against the same world-space cutter
            // line but has a softly irregular edge. Keep the legacy mask as a
            // compatibility fallback for prefabs that do not carry it.
            if (shredderDissolvePresentation != null && shredderDissolvePresentation.IsActive)
                return;

            for (int index = 0; index < shredderPresentationRenderers.Length; index++)
            {
                SpriteRenderer renderer = shredderPresentationRenderers[index];
                if (renderer != null && renderer.transform.IsChildOf(transform))
                    renderer.maskInteraction = SpriteMaskInteraction.VisibleOutsideMask;
            }
        }

        private bool IsCollisionCellTransform(Transform candidate)
        {
            if (candidate == null || collisionCells == null)
                return false;

            for (int i = 0; i < collisionCells.Count; i++)
            {
                BoxCollider2D cell = collisionCells[i];
                if (cell != null && cell.transform == candidate)
                    return true;
            }

            return false;
        }

        public void ApplyShredderVisualJitter(Vector2 jitterOffset)
        {
            Vector2 delta = jitterOffset - currentVisualJitterOffset;
            if (delta == Vector2.zero)
                return;

            currentVisualJitterOffset = jitterOffset;
            if (shredderPresentationRenderers != null)
            {
                for (int i = 0; i < shredderPresentationRenderers.Length; i++)
                {
                    SpriteRenderer r = shredderPresentationRenderers[i];
                    if (r != null &&
                        r.transform.IsChildOf(transform) &&
                        !IsCollisionCellTransform(r.transform))
                        r.transform.localPosition += (Vector3)delta;
                }
            }

            if (configuredVoxelShards != null)
            {
                for (int i = 0; i < configuredVoxelShards.Count; i++)
                {
                    VoxelShard s = configuredVoxelShards[i];
                    if (s != null && s.transform.IsChildOf(transform))
                        s.transform.localPosition += (Vector3)delta;
                }
            }
        }

        public void ResetShredderVisualJitter()
        {
            if (currentVisualJitterOffset == Vector2.zero)
                return;

            Vector2 undoDelta = -currentVisualJitterOffset;
            currentVisualJitterOffset = Vector2.zero;

            if (shredderPresentationRenderers != null)
            {
                for (int i = 0; i < shredderPresentationRenderers.Length; i++)
                {
                    SpriteRenderer r = shredderPresentationRenderers[i];
                    if (r != null &&
                        r.transform.IsChildOf(transform) &&
                        !IsCollisionCellTransform(r.transform))
                        r.transform.localPosition += (Vector3)undoDelta;
                }
            }

            if (configuredVoxelShards != null)
            {
                for (int i = 0; i < configuredVoxelShards.Count; i++)
                {
                    VoxelShard s = configuredVoxelShards[i];
                    if (s != null && s.transform.IsChildOf(transform))
                        s.transform.localPosition += (Vector3)undoDelta;
                }
            }
        }

        public void HideShredderRenderer(SpriteRenderer renderer)
        {
            if (renderer == null || !renderer.transform.IsChildOf(transform))
                return;

            renderer.enabled = false;
            if (renderer == bombOverlayRenderer || bombShredderFragmentRenderers.Contains(renderer))
            {
                HideBombCounterAfterShredderPass();
            }
        }

        private void HideBombCounterAfterShredderPass()
        {
            if (bombCounterText == null)
                return;

            for (int index = 0; index < bombShredderFragmentRenderers.Count; index++)
            {
                SpriteRenderer fragment = bombShredderFragmentRenderers[index];
                if (fragment != null && fragment.enabled)
                    return;
            }

            bombCounterText.enabled = false;
            bombCounterText.gameObject.SetActive(false);
        }

        private void RestoreDefaultCollisionMaterials()
        {
            if (solidColliders == null || defaultSolidColliderMaterials == null)
                return;

            int count = Mathf.Min(solidColliders.Length, defaultSolidColliderMaterials.Length);
            for (int index = 0; index < count; index++)
            {
                if (solidColliders[index] != null)
                    solidColliders[index].sharedMaterial = defaultSolidColliderMaterials[index];
            }
        }

        private void EnsureShredderPresentationCapacity(int requiredCount)
        {
            if (shredderPresentationEnabledStates == null || shredderPresentationEnabledStates.Length < requiredCount)
                shredderPresentationEnabledStates = new bool[requiredCount];
            if (shredderPresentationMaskStates == null || shredderPresentationMaskStates.Length < requiredCount)
                shredderPresentationMaskStates = new SpriteMaskInteraction[requiredCount];
            if (shredderPresentationSortingOrders == null || shredderPresentationSortingOrders.Length < requiredCount)
                shredderPresentationSortingOrders = new int[requiredCount];
        }

        private void RestoreShredderPresentation()
        {
            ResetShredderVisualJitter();
            shredderDissolvePresentation?.Restore();
            if (!hasShredderPresentationSnapshot || shredderPresentationRenderers == null)
            {
                hasShredderPresentationSnapshot = false;
                shredderPresentationCount = 0;
                shredderPresentationRenderers = null;
                return;
            }

            int count = Mathf.Min(shredderPresentationCount, shredderPresentationRenderers.Length);
            for (int index = 0; index < count; index++)
            {
                SpriteRenderer renderer = shredderPresentationRenderers[index];
                if (renderer == null || !renderer.transform.IsChildOf(transform))
                    continue;

                renderer.enabled = shredderPresentationEnabledStates[index];
                renderer.maskInteraction = shredderPresentationMaskStates[index];
                renderer.sortingOrder = shredderPresentationSortingOrders[index];
                renderer.SetPropertyBlock(null);
            }

            hasShredderPresentationSnapshot = false;
            shredderPresentationCount = 0;
            shredderPresentationRenderers = null;
            SetOutlineRenderersSortingOrder(shredderPresentationOutlineSortingOrder);
        }

        private void CaptureShredderReservationCells(PieceModel model)
        {
            shredderReservationCells.Clear();
            shredderCellsReadyToRelease.Clear();

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (model == null || level == null)
                return;

            for (int index = 0; index < model.LocalCells.Count; index++)
            {
                GridCoordinate localCoordinate = model.LocalCells[index];
                Vector2 worldCenter = GravityLevelGridCoordinates.FineCellToWorld(
                    level,
                    model.Anchor.Offset(localCoordinate));
                shredderReservationCells.Add(new ShredderReservationCell(
                    localCoordinate,
                    worldCenter.y));
            }

            shredderReservationStartBodyY = Body != null ? Body.position.y : transform.position.y;
        }

        /// <summary>
        /// Advances the logical cutter frontier one or more fine rows. Feed
        /// tremor and rotation are presentation-only, so the authoritative
        /// release boundary uses the kinematic feed's vertical displacement.
        /// All cells on a crossed row are released in one board transaction.
        /// </summary>
        private void AdvanceShredderGridReleaseFrontier(float shredderY)
        {
            if (keepShredderGridReservationUntilDespawn)
                return;

            if (shredderReservationCells.Count == 0)
                return;

            float currentBodyY = Body != null ? Body.position.y : transform.position.y;
            float verticalFeedDistance = currentBodyY - shredderReservationStartBodyY;
            float initialSpaceFrontierY = shredderY - verticalFeedDistance;
            shredderCellsReadyToRelease.Clear();
            for (int index = 0; index < shredderReservationCells.Count; index++)
            {
                ShredderReservationCell cell = shredderReservationCells[index];
                if (cell.released || cell.initialWorldCenterY > initialSpaceFrontierY)
                    continue;

                cell.released = true;
                shredderReservationCells[index] = cell;
                shredderCellsReadyToRelease.Add(cell.localCoordinate);
            }

            if (shredderCellsReadyToRelease.Count > 0)
            {
                // Releasing a reserved row wakes the grid gravity owner. The
                // grid then selects and commits the next legal fall before
                // presentation moves any intact piece.
                PrototypeBoard.Active?.TryReleaseShredderGridCells(
                    this,
                    shredderCellsReadyToRelease);
            }
        }

        private void ConfigureCollisionGeometry(
            CompositeCollider2D composite,
            List<BoxCollider2D> cells,
            List<SpriteRenderer> cellVisuals,
            List<Vector2> cellSizes)
        {
            compositeCollider = composite;
            collisionCells = new List<BoxCollider2D>(cells);
            collisionCellVisuals = new List<SpriteRenderer>(cellVisuals);
            fullCollisionCellSizes = new List<Vector2>(cellSizes);

            ApplyCollisionProfile();
            CacheSolidColliders(true);
        }

        public void ConfigureFreeze(
            int requiredDestroyedPieces,
            TMP_FontAsset counterFont = null,
            float counterFontSize = 1f,
            Color counterTextColor = default,
            Color counterOutlineColor = default,
            float counterOutlineWidth = 0.2f,
            Vector2 counterOffset = default,
            int counterSortingOrder = 50)
        {
            frozenUntilDestroyedCount = Mathf.Max(0, requiredDestroyedPieces);
            hammerIceHitCount = 0;
            iceCounterFont = counterFont;
            iceCounterFontSize = counterFontSize > 5f
                ? Mathf.Clamp((counterFontSize / 36f) * .55f, .1f, 3f)
                : Mathf.Clamp(counterFontSize, .1f, 3f);
            iceCounterTextColor = counterTextColor;
            iceCounterOutlineColor = counterOutlineColor;
            iceCounterOutlineWidth = Mathf.Clamp01(counterOutlineWidth);
            iceCounterOffset = counterOffset;
            iceCounterSortingOrder = counterSortingOrder;
            PrototypeBoard board = PrototypeBoard.Active;
            RefreshFreezeState(board != null ? board.DestroyedPieceCount : 0);
        }

        public void ConfigureBomb(
            bool isBomb,
            float timerSeconds,
            float counterFontSize = 1f,
            Color counterTextColor = default,
            Color counterOutlineColor = default,
            float counterOutlineWidth = 0.2f,
            Vector2 counterOffset = default,
            TMP_FontAsset counterFont = null,
            int counterSortingOrder = 50)
        {
            IsBomb = isBomb;
            IsBombDefused = false;
            BombTimerSeconds = isBomb ? Mathf.Max(1f, timerSeconds) : 0f;
            bombRemainingSeconds = BombTimerSeconds;
            FrozenBombElapsedSeconds = 0f;
            bombCounterFontSize = counterFontSize > 5f
                ? Mathf.Clamp((counterFontSize / 36f) * .65f, .1f, 3f)
                : Mathf.Clamp(counterFontSize, .1f, 3f);
            bombCounterTextColor = counterTextColor;
            bombCounterOutlineColor = counterOutlineColor;
            bombCounterOutlineWidth = Mathf.Clamp01(counterOutlineWidth);
            bombCounterOffset = counterOffset;
            bombCounterFont = counterFont;
            bombCounterSortingOrder = counterSortingOrder;
            previousBombRemaining = -1;

            if (IsBomb)
            {
                RefreshBombState();
            }
        }

        public void SyncFrozenBombElapsed(float boardBombElapsedSeconds)
        {
            if (IsBomb && !IsBombDefused)
                FrozenBombElapsedSeconds = Mathf.Max(0f, boardBombElapsedSeconds);
        }

        public void RefreshBombState()
        {
            if (!IsBomb || IsShredderInteractionLocked || IsBombDefused)
                return;

            bool rehideBoxReveal = boxRevealPresentationCaptured;
            if (rehideBoxReveal)
                RestoreBoxRevealContentVisual();

            try
            {
                if (IsFrozen)
                {
                    StopBombUrgencyPresentation();
                    SetBombFuseCordVisible(false);
                    if (bombOverlayRenderer != null)
                        bombOverlayRenderer.enabled = false;
                    if (bombCounterText != null && bombCounterText != iceCounterText)
                    {
                        bombCounterText.enabled = false;
                        bombCounterText.gameObject.SetActive(false);
                    }
                    return;
                }

                if (bombOverlayRenderer == null && bombOverlaySprite != null)
                    BuildBombVisuals();
                else if (bombOverlayRenderer != null)
                    bombOverlayRenderer.enabled = true;

                SetBombFuseCordVisible(true);
                previousBombRemaining = -1;
                float remaining = BombRemainingSeconds > 0f ? BombRemainingSeconds : BombTimerSeconds;
                int remainingWholeSeconds = Mathf.CeilToInt(remaining);
                UpdateBombCounter(remainingWholeSeconds);
                if (!rehideBoxReveal)
                {
                    UpdateBombFuseBurnVisual(remaining, isBurning: false);
                    UpdateBombUrgencyPresentation(remainingWholeSeconds, playCounterPunch: false);
                }
            }
            finally
            {
                if (rehideBoxReveal)
                    HideBoxRevealContentVisual();
            }
        }

        public void TickBombTimer(float deltaTime)
        {
            if (!IsBomb || IsBombDefused || IsShredderInteractionLocked)
                return;

            BombRemainingSeconds = Mathf.Max(0f, BombRemainingSeconds - deltaTime);
            RefreshBombTimer(BombRemainingSeconds);
            if (bombUrgencyActiveSeconds > 0 && bombUrgencyConfig != null)
            {
                UpdateBombFuseBurnVisual(BombRemainingSeconds, isBurning: true);
                if (isBombFuseAudioActive)
                {
                    SoundFeedbackRuntime.SetBombUrgencyBurning(
                        GetInstanceID(),
                        true,
                        EvaluateBombFuseBurnProgress(BombRemainingSeconds));
                }
            }
        }

        public void RefreshBombUrgencyOnTimerStart()
        {
            if (!IsBomb || IsBombDefused || IsFrozen || IsShredderInteractionLocked || boxRevealPresentationCaptured)
                return;

            float remaining = BombRemainingSeconds > 0f ? BombRemainingSeconds : BombTimerSeconds;
            UpdateBombUrgencyPresentation(Mathf.CeilToInt(remaining), playCounterPunch: false);
        }

        public void RefreshBombTimer(float secondsRemaining)
        {
            BombRemainingSeconds = Mathf.Max(0f, secondsRemaining);
            if (!IsBomb || IsFrozen || IsShredderInteractionLocked || IsBombDefused)
                return;

            int remainingSeconds = Mathf.CeilToInt(Mathf.Max(0f, secondsRemaining));
            TextMeshPro counter = bombCounterText != null ? bombCounterText : iceCounterText;
            bool rehideBoxReveal = boxRevealPresentationCaptured;
            if (rehideBoxReveal)
            {
                if (remainingSeconds == previousBombRemaining)
                    return;

                RestoreBoxRevealContentVisual();
            }
            else if (remainingSeconds == previousBombRemaining && counter != null && counter.enabled)
            {
                return;
            }

            try
            {
                bool countedDown = previousBombRemaining >= 0 && remainingSeconds < previousBombRemaining;
                previousBombRemaining = remainingSeconds;
                UpdateBombCounter(remainingSeconds);
                if (!rehideBoxReveal)
                    UpdateBombUrgencyPresentation(remainingSeconds, playCounterPunch: countedDown);
            }
            finally
            {
                if (rehideBoxReveal)
                    HideBoxRevealContentVisual();
            }
        }

        /// <summary>
        /// Returns the visible Bomb icon centre for a Hammer-only presentation
        /// strike. Gameplay targeting remains owned by the selected grid cell.
        /// </summary>
        public bool TryGetBombVisualImpactPoint(out Vector2 impactPoint)
        {
            impactPoint = default;
            if (!IsBomb || IsBombDefused || bombOverlayRenderer == null ||
                !bombOverlayRenderer.enabled)
            {
                return false;
            }

            impactPoint = bombOverlayRenderer.bounds.center;
            return true;
        }

        private void ConfigureKeyLock(PieceRuntimeSetup setup)
        {
            keyBadgeSprite = setup.KeyBadgeSprite;
            lockBadgeSprite = setup.LockBadgeSprite;
            keyLockBadgeFill = setup.KeyLockBadgeFill;
            keyLockBadgeMaterial = setup.KeyLockBadgeMaterial;
            keyLockBadgeColor = setup.KeyLockBadgeColor;

            bool isKeyType = setup.SpecialBlockType == PieceSpecialBlockType.Key;
            bool isLockType = setup.SpecialBlockType == PieceSpecialBlockType.Lock;
            if (!isKeyType && !isLockType)
                return;

            if (string.IsNullOrEmpty(setup.KeyLinkId))
            {
                Debug.LogWarning(
                    $"[KeyLock] '{name}' is a {setup.SpecialBlockType} piece without a Key link. It behaves as a normal piece.",
                    this);
                return;
            }

            KeyLinkId = setup.KeyLinkId;

            // A Lock activated later (for example from a Box) opens at once
            // when its Key has already been destroyed. A Key activated after
            // its Lock was carried away by the Rocket is a normal piece.
            PrototypeBoard board = PrototypeBoard.Active;
            bool isKeyConsumed = board != null && board.IsKeyConsumed(KeyLinkId);
            IsKey = isKeyType && !isKeyConsumed;
            IsKeyLocked = isLockType && !isKeyConsumed;
            RefreshKeyLockBadge();
        }

        private void ResetKeyLockState()
        {
            keyLockBadge?.Clear();
            IsKey = false;
            IsKeyLocked = false;
            KeyLinkId = null;
            keyLockBadgeColor = Color.white;
            keyBadgeDetached = false;
            keyArrivalHandler = null;
        }

        /// <summary>
        /// Rebuilds the Key or Lock icon after a presentation rebuild. The
        /// icon reflects gameplay state; it never decides it.
        /// </summary>
        public void RefreshKeyLockBadge()
        {
            bool rehideBoxReveal = boxRevealPresentationCaptured;
            if (rehideBoxReveal)
                RestoreBoxRevealContentVisual();

            try
            {
                if (IsFrozen)
                {
                    keyLockBadge?.ClearBadge();
                    return;
                }

                if (keyLockBadge == null || keyLockBadge.HasBadge)
                    return;

                Sprite sprite = IsKeyLocked
                    ? lockBadgeSprite
                    : IsKey && !keyBadgeDetached ? keyBadgeSprite : null;
                if (sprite == null ||
                    !TryResolveCentralOverlayPlacement(
                        out SpriteRenderer sortingSource,
                        out Vector2 center,
                        out Vector2 targetSize))
                    return;

                if (!TryGetAvailableIceSlot(out SpriteRenderer slot))
                {
                    Debug.LogWarning("[KeyLock] Key/Lock presentation slot capacity exceeded.", this);
                    return;
                }

                keyLockBadge.ShowBadge(
                    slot,
                    PresentationRoot,
                    sprite,
                    keyLockBadgeMaterial,
                    keyLockBadgeColor,
                    new Vector3(center.x, center.y, transform.position.z - .01f),
                    GetOverlayScaleToFit(targetSize, sprite, keyLockBadgeFill),
                    sortingSource.sortingLayerID,
                    sortingSource.sortingOrder + 5,
                    IsKeyLocked ? "Lock Badge" : "Key Badge");
            }
            finally
            {
                if (rehideBoxReveal)
                    HideBoxRevealContentVisual();
            }
        }

        /// <summary>
        /// Removes this Key piece's icon so its flight can start, and returns
        /// where the flight begins. Called once, when the Key piece is destroyed.
        /// </summary>
        public Vector3 DetachKeyBadgeForFlight()
        {
            IsKey = false;
            keyBadgeDetached = true;
            Vector3 start = keyLockBadge != null && keyLockBadge.TryGetBadgeWorldPosition(out Vector3 position)
                ? position
                : transform.position;
            keyLockBadge?.ClearBadge();
            return start;
        }

        /// <summary>
        /// Its Lock was broken by the Hammer: this Key piece becomes a normal
        /// piece and its icon breaks in place.
        /// </summary>
        public void BreakKeyBadge()
        {
            IsKey = false;
            keyBadgeDetached = true;
            keyLockBadge?.PlayBadgeBreak(GridFallView != null ? GridFallView.Config : null, PresentationRoot);
        }

        /// <summary>
        /// Starts the Key's flight into this Lock. <paramref name="onArrived"/>
        /// runs when the Key reaches the Lock centre; the caller then opens
        /// the Lock. Returns false when no flight can be presented, so the
        /// caller must open the Lock immediately.
        /// </summary>
        public bool TryBeginKeyArrival(Vector3 worldStart, Action<PuzzlePiece> onArrived)
        {
            if (IsShredderInteractionLocked)
                return false;

            return TryPlayKeyFlight(worldStart, onArrived);
        }

        /// <summary>
        /// Presentation only: while the Rocket carries this Lock away, its Key
        /// jumps in and leaves with it. The Lock stays locked until it despawns.
        /// </summary>
        public bool TryCatchKeyWhileCarried(Vector3 worldStart)
        {
            return IsShredderInteractionLocked && TryPlayKeyFlight(worldStart, null);
        }

        private bool TryPlayKeyFlight(Vector3 worldStart, Action<PuzzlePiece> onArrived)
        {
            if (!IsKeyLocked || keyLockBadge == null ||
                keyLockBadge.IsKeyFlightPlaying || keyBadgeSprite == null ||
                !TryResolveCentralOverlayPlacement(out _, out _, out Vector2 targetSize) ||
                !TryGetAvailableIceSlot(out SpriteRenderer slot))
                return false;

            keyArrivalHandler = onArrived;
            bool isPlaying = keyLockBadge.PlayKeyArrival(
                slot,
                PresentationRoot,
                keyBadgeSprite,
                keyLockBadgeMaterial,
                keyLockBadgeColor,
                worldStart,
                GetOverlayScaleToFit(targetSize, keyBadgeSprite, keyLockBadgeFill),
                GridFallView != null ? GridFallView.Config : null,
                keyArrivedCallback);
            if (!isPlaying)
                keyArrivalHandler = null;
            return isPlaying;
        }

        /// <summary>Keeps Key/Lock and Scissor/Rope icons in front of cells that a carrier re-sorted.</summary>
        public void SetSpecialBadgeSortingOrder(int sortingOrder)
        {
            keyLockBadge?.SetSortingOrder(sortingOrder);
            ropeBadge?.SetSortingOrder(sortingOrder);
        }

        private void HandleKeyArrived()
        {
            Action<PuzzlePiece> handler = keyArrivalHandler;
            keyArrivalHandler = null;
            handler?.Invoke(this);
        }

        /// <summary>
        /// Opens this Lock. After its Key finished turning inside it
        /// (<paramref name="keyTurnedInLock"/>) the Lock and Key icons fade
        /// out; otherwise (Hammer hit, or no presentable Key flight) they
        /// play the break presentation. A Lock already carried away by the
        /// Rocket stays locked until it despawns. Returns false when nothing changed.
        /// </summary>
        public bool TryReleaseKeyLock(bool keyTurnedInLock)
        {
            if (!IsKeyLocked || IsShredderInteractionLocked)
                return false;

            IsKeyLocked = false;
            keyArrivalHandler = null;
            if (keyTurnedInLock)
            {
                keyLockBadge?.PlayUnlockFade(GridFallView != null ? GridFallView.Config : null, PresentationRoot);
                SoundFeedbackRuntime.KeyUnlocked();
            }
            else
                keyLockBadge?.PlayBadgeBreak(GridFallView != null ? GridFallView.Config : null, PresentationRoot);
            if (Body != null)
                Body.WakeUp();
            return true;
        }

        /// <summary>
        /// Returns the visible Lock icon centre for a Hammer-only presentation
        /// strike. Gameplay targeting remains owned by the selected grid cell.
        /// </summary>
        public bool TryGetLockVisualImpactPoint(out Vector2 impactPoint)
        {
            impactPoint = default;
            if (!IsKeyLocked || keyLockBadge == null ||
                !keyLockBadge.TryGetBadgeWorldPosition(out Vector3 position))
                return false;

            impactPoint = position;
            return true;
        }

        private void ConfigureRopeScissor(PieceRuntimeSetup setup)
        {
            RopeScissorRuntimeSetup ropeSetup = setup.RopeScissor;
            scissorBadgeSprite = ropeSetup.ScissorBadgeSprite;
            scissorFlightBladeBackSprite = ropeSetup.ScissorFlightBladeBackSprite;
            scissorFlightBladeFrontSprite = ropeSetup.ScissorFlightBladeFrontSprite;
            scissorBadgeFill = ropeSetup.ScissorBadgeFill > 0f ? ropeSetup.ScissorBadgeFill : .8f;
            scissorBadgeColor = ropeSetup.ScissorBadgeColor;
            ropeBandSprite = ropeSetup.RopeBandSprite;
            ropeBandThicknessFraction = ropeSetup.RopeBandThicknessFraction > 0f ? ropeSetup.RopeBandThicknessFraction : .1f;
            ropeBandSpacingFraction = ropeSetup.RopeBandSpacingFraction > 0f ? ropeSetup.RopeBandSpacingFraction : .2f;
            ropeBandWidthFill = ropeSetup.RopeBandWidthFill > 0f ? ropeSetup.RopeBandWidthFill : .94f;
            ropeScissorMaterial = ropeSetup.Material;

            PrototypeBoard board = PrototypeBoard.Active;
            if (setup.SpecialBlockType == PieceSpecialBlockType.Scissor)
            {
                if (string.IsNullOrEmpty(ropeSetup.ScissorLinkId))
                {
                    Debug.LogWarning($"[RopeScissor] '{name}' is a Scissor piece without a Piece Id. It behaves as a normal piece.", this);
                    return;
                }

                // A Scissor activated after its rope was cut by the Hammer is a normal piece.
                ScissorLinkId = ropeSetup.ScissorLinkId;
                IsScissor = board == null || !board.IsScissorConsumed(ScissorLinkId);
            }
            else if (setup.SpecialBlockType == PieceSpecialBlockType.Rope)
            {
                ConfigureActiveRopes(ropeSetup, board);
            }
            else
            {
                return;
            }

            RefreshRopeScissorVisuals();
        }

        /// <summary>
        /// Keeps only ropes whose Scissor is still unconsumed. A Rope activated
        /// later (for example from a Box) is created with those ropes already
        /// cut, and opens at once when every Scissor was consumed.
        /// </summary>
        private void ConfigureActiveRopes(RopeScissorRuntimeSetup ropeSetup, PrototypeBoard board)
        {
            IReadOnlyList<string> linkIds = ropeSetup.RopeScissorLinkIds;
            IReadOnlyList<Color> colors = ropeSetup.RopeScissorColors;
            int authoredCount = linkIds != null ? linkIds.Count : 0;
            if (authoredCount == 0)
            {
                Debug.LogWarning($"[RopeScissor] '{name}' is a Rope piece without Scissor links. It behaves as a normal piece.", this);
                return;
            }

            for (int index = 0; index < authoredCount; index++)
            {
                string scissorId = linkIds[index];
                if (string.IsNullOrEmpty(scissorId) || IsEarlierRopeLink(linkIds, index))
                    continue;

                if (ropeBandLayoutCount >= PieceDefinition.MaxRopeScissorCount)
                {
                    Debug.LogWarning(
                        $"[RopeScissor] '{name}' links more than {PieceDefinition.MaxRopeScissorCount} Scissors; extra links are ignored.",
                        this);
                    break;
                }

                // The layout slot counts every valid authored rope so a band
                // keeps the same place whether or not earlier ropes are cut.
                int layoutSlot = ropeBandLayoutCount++;
                if (board != null && board.IsScissorConsumed(scissorId))
                    continue;

                activeRopeScissorIds.Add(scissorId);
                activeRopeColors.Add(colors != null && index < colors.Count ? colors[index] : Color.white);
                activeRopeLayoutSlots.Add(layoutSlot);
            }

            IsRopeLocked = activeRopeScissorIds.Count > 0;
        }

        private static bool IsEarlierRopeLink(IReadOnlyList<string> linkIds, int index)
        {
            for (int earlier = 0; earlier < index; earlier++)
            {
                if (string.Equals(linkIds[earlier], linkIds[index], StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        private void ResetRopeScissorState()
        {
            ropeBadge?.Clear();
            IsScissor = false;
            IsRopeLocked = false;
            ScissorLinkId = null;
            scissorBadgeColor = Color.white;
            scissorBadgeDetached = false;
            activeRopeScissorIds.Clear();
            activeRopeColors.Clear();
            activeRopeLayoutSlots.Clear();
            ropeBandLayoutCount = 0;
            scissorArrivalHandler = null;
        }

        /// <summary>
        /// Rebuilds the Scissor icon or the uncut rope bands after a
        /// presentation rebuild. Hidden while frozen. The icons reflect
        /// gameplay state; they never decide it.
        /// </summary>
        public void RefreshRopeScissorVisuals()
        {
            if (ropeBadge == null || (!IsScissor && !IsRopeLocked))
                return;

            bool rehideBoxReveal = boxRevealPresentationCaptured;
            if (rehideBoxReveal)
                RestoreBoxRevealContentVisual();

            try
            {
                if (IsFrozen)
                {
                    ropeBadge.ClearStatic();
                    return;
                }

                if (!TryResolveCentralOverlayPlacement(
                        out SpriteRenderer sortingSource,
                        out Vector2 center,
                        out Vector2 targetSize))
                    return;

                if (IsScissor && !scissorBadgeDetached && !ropeBadge.HasScissorBadge && scissorBadgeSprite != null)
                {
                    if (TryGetAvailableIceSlot(out SpriteRenderer slot))
                    {
                        ropeBadge.ShowScissorBadge(
                            slot,
                            PresentationRoot,
                            scissorBadgeSprite,
                            ropeScissorMaterial,
                            scissorBadgeColor,
                            new Vector3(center.x, center.y, transform.position.z - .01f),
                            GetOverlayScaleToFit(targetSize, scissorBadgeSprite, scissorBadgeFill),
                            sortingSource.sortingLayerID,
                            sortingSource.sortingOrder + 5);
                    }
                    else
                    {
                        Debug.LogWarning("[RopeScissor] Scissor presentation slot capacity exceeded.", this);
                    }
                }

                if (IsRopeLocked && ropeBandSprite != null)
                    ShowMissingRopeBands(sortingSource, center, targetSize);
            }
            finally
            {
                if (rehideBoxReveal)
                    HideBoxRevealContentVisual();
            }
        }

        private void ShowMissingRopeBands(SpriteRenderer sortingSource, Vector2 center, Vector2 blockSize)
        {
            // Bands are stacked on the vertical run of cells under the icon
            // centre, so every band crosses real cells even on L or U shapes.
            if (!TryGetCoveredSpan(center, horizontal: false, out float runMin, out float runMax))
                return;

            float thickness = Mathf.Max(.001f, blockSize.y * ropeBandThicknessFraction);
            int layoutCount = Mathf.Max(1, ropeBandLayoutCount);
            float available = Mathf.Max(0f, runMax - runMin - thickness);
            float spacing = layoutCount > 1
                ? Mathf.Min(blockSize.y * ropeBandSpacingFraction, available / (layoutCount - 1))
                : 0f;
            float stackHalf = spacing * (layoutCount - 1) * .5f;
            float stackCenter = Mathf.Clamp(center.y, runMin + thickness * .5f + stackHalf, runMax - thickness * .5f - stackHalf);
            if (runMax - runMin < thickness + stackHalf * 2f)
                stackCenter = (runMin + runMax) * .5f;

            for (int index = 0; index < activeRopeScissorIds.Count; index++)
            {
                string scissorId = activeRopeScissorIds[index];
                if (ropeBadge.HasBand(scissorId))
                    continue;

                // Slot 0 is the top band.
                float y = stackCenter + stackHalf - activeRopeLayoutSlots[index] * spacing;
                Vector2 rowProbe = new Vector2(center.x, y);
                if (!TryGetCoveredSpan(rowProbe, horizontal: true, out float spanMin, out float spanMax))
                    continue;

                if (!TryGetAvailableIceSlot(out SpriteRenderer slot))
                {
                    Debug.LogWarning("[RopeScissor] Rope presentation slot capacity exceeded.", this);
                    return;
                }

                float width = (spanMax - spanMin) * ropeBandWidthFill;
                ropeBadge.ShowBand(
                    scissorId,
                    slot,
                    PresentationRoot,
                    ropeBandSprite,
                    ropeScissorMaterial,
                    activeRopeColors[index],
                    new Vector3((spanMin + spanMax) * .5f, y, transform.position.z - .01f),
                    new Vector2(width, thickness),
                    sortingSource.sortingLayerID,
                    sortingSource.sortingOrder + 4);
            }
        }

        /// <summary>
        /// Finds the contiguous run of live cells through <paramref name="probe"/>
        /// along one axis. Presentation-only geometry; cold path.
        /// </summary>
        private bool TryGetCoveredSpan(Vector2 probe, bool horizontal, out float spanMin, out float spanMax)
        {
            const float tolerance = .001f;
            spanMin = 0f;
            spanMax = 0f;
            if (collisionCellVisuals == null)
                return false;

            bool found = false;
            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer cell = collisionCellVisuals[index];
                if (cell == null)
                    continue;

                Bounds bounds = cell.bounds;
                if (probe.x < bounds.min.x - tolerance || probe.x > bounds.max.x + tolerance ||
                    probe.y < bounds.min.y - tolerance || probe.y > bounds.max.y + tolerance)
                    continue;

                spanMin = horizontal ? bounds.min.x : bounds.min.y;
                spanMax = horizontal ? bounds.max.x : bounds.max.y;
                found = true;
                break;
            }

            if (!found)
                return false;

            bool extended = true;
            while (extended)
            {
                extended = false;
                for (int index = 0; index < collisionCellVisuals.Count; index++)
                {
                    SpriteRenderer cell = collisionCellVisuals[index];
                    if (cell == null)
                        continue;

                    Bounds bounds = cell.bounds;
                    float crossMin = horizontal ? bounds.min.y : bounds.min.x;
                    float crossMax = horizontal ? bounds.max.y : bounds.max.x;
                    float crossProbe = horizontal ? probe.y : probe.x;
                    if (crossProbe < crossMin - tolerance || crossProbe > crossMax + tolerance)
                        continue;

                    float cellMin = horizontal ? bounds.min.x : bounds.min.y;
                    float cellMax = horizontal ? bounds.max.x : bounds.max.y;
                    if (cellMin < spanMin - tolerance && cellMax >= spanMin - tolerance)
                    {
                        spanMin = cellMin;
                        extended = true;
                    }

                    if (cellMax > spanMax + tolerance && cellMin <= spanMax + tolerance)
                    {
                        spanMax = cellMax;
                        extended = true;
                    }
                }
            }

            return spanMax > spanMin;
        }

        public bool HasActiveRope(string scissorId)
        {
            return !string.IsNullOrEmpty(scissorId) && activeRopeScissorIds.Contains(scissorId);
        }

        public void CopyActiveRopeIds(List<string> buffer)
        {
            if (buffer != null)
                buffer.AddRange(activeRopeScissorIds);
        }

        public Vector3 DetachScissorBadgeForFlight()
        {
            IsScissor = false;
            scissorBadgeDetached = true;
            Vector3 start = ropeBadge != null && ropeBadge.TryGetScissorBadgeWorldPosition(out Vector3 position)
                ? position
                : transform.position;
            ropeBadge?.ClearScissorBadge();
            return start;
        }

        public void BreakScissorBadge()
        {
            IsScissor = false;
            scissorBadgeDetached = true;
            ropeBadge?.PlayScissorBadgeBreak(GridFallView != null ? GridFallView.Config : null, PresentationRoot);
        }

        public bool TryBeginScissorArrival(
            string scissorId,
            Vector3 worldStart,
            Action<IRopeScissorPiece, string> onArrived)
        {
            if (IsShredderInteractionLocked || IsFrozen || !IsRopeLocked || ropeBadge == null ||
                scissorBadgeSprite == null || !HasActiveRope(scissorId) ||
                !TryResolveCentralOverlayPlacement(out _, out _, out Vector2 targetSize) ||
                !TryGetAvailableIceSlot(out SpriteRenderer slot))
                return false;

            // Two blade halves let the arrived Scissor snip; without them (or
            // without a second free slot) the whole icon flies and turns.
            bool canSnip = scissorFlightBladeBackSprite != null && scissorFlightBladeFrontSprite != null;
            SpriteRenderer frontSlot = null;
            if (canSnip && !TryGetAvailableIceSlot(out frontSlot, slot))
                frontSlot = null;
            bool snips = frontSlot != null;

            int ropeIndex = activeRopeScissorIds.IndexOf(scissorId);
            bool isPlaying = ropeBadge.PlayScissorArrival(
                scissorId,
                slot,
                frontSlot,
                PresentationRoot,
                snips ? scissorFlightBladeBackSprite : scissorBadgeSprite,
                snips ? scissorFlightBladeFrontSprite : null,
                ropeScissorMaterial,
                activeRopeColors[ropeIndex],
                worldStart,
                GetOverlayScaleToFit(targetSize, scissorBadgeSprite, scissorBadgeFill),
                GridFallView != null ? GridFallView.Config : null,
                scissorArrivedCallback);
            if (isPlaying)
                scissorArrivalHandler = onArrived;
            return isPlaying;
        }

        private void HandleScissorArrived(string scissorId)
        {
            scissorArrivalHandler?.Invoke(this, scissorId);
        }

        public bool TryCutRope(string scissorId)
        {
            if (!IsRopeLocked || IsShredderInteractionLocked || string.IsNullOrEmpty(scissorId))
                return false;

            int index = activeRopeScissorIds.IndexOf(scissorId);
            if (index < 0)
                return false;

            activeRopeScissorIds.RemoveAt(index);
            activeRopeColors.RemoveAt(index);
            activeRopeLayoutSlots.RemoveAt(index);
            ropeBadge?.PlayBandCut(scissorId, GridFallView != null ? GridFallView.Config : null, PresentationRoot);
            if (activeRopeScissorIds.Count == 0)
                OpenRope();
            return true;
        }

        public bool TryReleaseAllRopes(List<string> releasedScissorIds)
        {
            if (!IsRopeLocked || IsShredderInteractionLocked)
                return false;

            TweenConfig config = GridFallView != null ? GridFallView.Config : null;
            ropeBadge?.ClearFlights();
            for (int index = 0; index < activeRopeScissorIds.Count; index++)
            {
                releasedScissorIds?.Add(activeRopeScissorIds[index]);
                ropeBadge?.PlayBandCut(activeRopeScissorIds[index], config, PresentationRoot);
            }

            activeRopeScissorIds.Clear();
            activeRopeColors.Clear();
            activeRopeLayoutSlots.Clear();
            OpenRope();
            return true;
        }

        private void OpenRope()
        {
            IsRopeLocked = false;
            scissorArrivalHandler = null;
            if (Body != null)
                Body.WakeUp();
        }

        /// <summary>
        /// Returns the centre of the uncut rope bands for a Hammer-only
        /// presentation strike. Gameplay targeting remains owned by the grid cell.
        /// </summary>
        public bool TryGetRopeVisualImpactPoint(out Vector2 impactPoint)
        {
            impactPoint = default;
            if (!IsRopeLocked || ropeBadge == null || !ropeBadge.TryGetBandsWorldCenter(out Vector3 center))
                return false;

            impactPoint = center;
            return true;
        }

        /// <summary>
        /// Applies one Hammer hit to this piece's ice countdown. Returns false
        /// when the piece is not frozen, leaving state untouched.
        /// </summary>
        public bool TryChipIceWithHammer(int destroyedPieceCount)
        {
            if (!IsFrozen)
                return false;

            hammerIceHitCount++;
            RefreshFreezeState(destroyedPieceCount);
            return true;
        }

        public void RefreshFreezeState(int destroyedPieceCount)
        {
            // A frozen piece can only become interaction-locked through the
            // Rocket, which carries the ice block away whole. Keep its ice
            // until it despawns instead of thawing it mid-flight.
            if (IsFrozen && IsShredderInteractionLocked)
                return;

            destroyedPieceCount += hammerIceHitCount;
            bool shouldBeFrozen =
                frozenUntilDestroyedCount > 0 &&
                destroyedPieceCount < frozenUntilDestroyedCount &&
                !IsShredderInteractionLocked;

            bool rehideBoxReveal = boxRevealPresentationCaptured;
            if (rehideBoxReveal)
                RestoreBoxRevealContentVisual();

            try
            {
                bool wasFrozen = IsFrozen;
                if (wasFrozen && !shouldBeFrozen)
                {
                    CaptureWholePieceIceReleaseLayer();
                    PrototypeBoard activeBoard = PrototypeBoard.Active;
                    if (activeBoard != null)
                        SyncFrozenBombElapsed(activeBoard.BombElapsedSeconds);
                }

                IsFrozen = shouldBeFrozen;
                RefreshWholePiecePresentation();
                if (wasFrozen != shouldBeFrozen)
                    PrototypeBoard.Active?.JointSpringPresenter?.OnPieceFreezeChanged();
                if (shouldBeFrozen)
                {
                    StopBombUrgencyPresentation();
                    SetBombFuseCordVisible(false);
                    if (bombOverlayRenderer != null)
                        bombOverlayRenderer.enabled = false;
                    keyLockBadge?.ClearBadge();
                    ropeBadge?.ClearStatic();

                    if (iceRenderers.Count == 0 && UsesModularIcePresentation)
                        BuildIceVisuals();

                    int remainingCount = frozenUntilDestroyedCount - destroyedPieceCount;
                    bool countedDown = previousFrozenRemaining >= 0 && remainingCount < previousFrozenRemaining;
                    if (countedDown)
                    {
                        PlayIceCrackFeedback();
                        SoundFeedbackRuntime.IceCounterStep();
                    }

                    iceReleaseAnimating = false;
                    previousFrozenRemaining = remainingCount;
                    UpdateIceCounter(remainingCount);
                    if (countedDown)
                        PlayIceCounterPunch();
                }
                else
                {
                    previousFrozenRemaining = -1;
                    if (iceCounterText != null &&
                        (iceCounterText != bombCounterText || !IsBomb || IsBombDefused))
                    {
                        iceCounterText.enabled = false;
                        iceCounterText.gameObject.SetActive(false);
                    }

                    if ((wasFrozen || iceRenderers.Count > 0) && !iceReleaseAnimating)
                    {
                        if (rehideBoxReveal)
                        {
                            ClearIceVisuals();
                        }
                        else
                        {
                            PlayIceReleaseAnimation();
                            SoundFeedbackRuntime.IceBroken();
                        }
                    }
                    else if (!iceReleaseAnimating)
                    {
                        ClearIceVisuals();
                    }

                    if (IsBomb && !IsBombDefused)
                        RefreshBombState();
                    if (IsKey || IsKeyLocked)
                        RefreshKeyLockBadge();
                    if (IsScissor || IsRopeLocked)
                        RefreshRopeScissorVisuals();

                    if (Body != null)
                        Body.WakeUp();
                }
            }
            finally
            {
                if (rehideBoxReveal)
                    HideBoxRevealContentVisual();
            }
        }

        public void ReportDestroyed(bool wakeGravity = true)
        {
            if (destructionReported)
                return;

            destructionReported = true;
            PrototypeBoard board = PrototypeBoard.Active;
            if (board != null)
                board.NotifyPieceDestroyed(this, wakeGravity);
        }

        /// <summary>
        /// Removes the modular cell whose visible square contains worldPosition.
        /// Returns false when the tap did not land on this piece.
        /// </summary>
        public bool TryRemoveCellAt(Vector2 worldPosition)
        {
            return TryRemoveCellAt(worldPosition, out _);
        }

        /// <summary>
        /// Returns whether a visible modular cell owns the supplied board-space
        /// point. Booster targeting must use this presentation geometry rather
        /// than the disabled normal-play physics colliders.
        /// </summary>
        public bool ContainsVisibleCellAt(Vector2 worldPosition)
        {
            return !IsShredderInteractionLocked && TryGetCellIndexAt(worldPosition, out _);
        }

        /// <summary>
        /// Returns a visual attachment point suitable for a vertically moving
        /// carrier such as the rocket booster. A contiguous vertical stem is
        /// preferred and the carrier connects at its midpoint. This lets an L
        /// shape be lifted from its two-or-more stacked cells rather than from
        /// its unsupported end cell.
        /// </summary>
        public Vector2 GetPreferredRocketAttachmentPoint()
        {
            if (collisionCellVisuals == null || collisionCellVisuals.Count == 0)
                return transform.position;

            Bounds combinedBounds = default;
            bool hasVisual = false;
            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer visual = collisionCellVisuals[index];
                if (visual == null || !visual.gameObject.activeInHierarchy)
                    continue;

                if (hasVisual)
                    combinedBounds.Encapsulate(visual.bounds);
                else
                {
                    combinedBounds = visual.bounds;
                    hasVisual = true;
                }
            }

            if (!hasVisual)
                return transform.position;

            Vector2 visualCentre = combinedBounds.center;
            if (TryGetVerticalStemAttachmentPoint(visualCentre, out Vector2 stemAttachmentPoint))
                return stemAttachmentPoint;

            Vector2 attachmentPoint = visualCentre;
            float closestDistance = float.PositiveInfinity;
            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer visual = collisionCellVisuals[index];
                if (visual == null || !visual.gameObject.activeInHierarchy)
                    continue;

                Vector2 cellCentre = visual.bounds.center;
                float distance = (cellCentre - visualCentre).sqrMagnitude;
                if (distance >= closestDistance)
                    continue;

                closestDistance = distance;
                attachmentPoint = cellCentre;
            }

            return attachmentPoint;
        }

        private bool TryGetVerticalStemAttachmentPoint(
            Vector2 visualCentre,
            out Vector2 attachmentPoint)
        {
            attachmentPoint = default;
            int longestStemCount = 1;
            float closestDistance = float.PositiveInfinity;

            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer stemStart = collisionCellVisuals[index];
                if (stemStart == null || !stemStart.gameObject.activeInHierarchy ||
                    HasDirectlyAdjacentCellBelow(stemStart))
                {
                    continue;
                }

                Bounds stemBounds = stemStart.bounds;
                SpriteRenderer currentStemTop = stemStart;
                int stemCount = 1;
                while (TryGetDirectlyAdjacentCellAbove(currentStemTop, out SpriteRenderer nextStemCell))
                {
                    stemBounds.Encapsulate(nextStemCell.bounds);
                    currentStemTop = nextStemCell;
                    stemCount++;
                }

                if (stemCount < 2)
                    continue;

                Vector2 candidate = stemBounds.center;
                float distance = (candidate - visualCentre).sqrMagnitude;
                if (stemCount < longestStemCount ||
                    (stemCount == longestStemCount && distance >= closestDistance))
                {
                    continue;
                }

                longestStemCount = stemCount;
                closestDistance = distance;
                attachmentPoint = candidate;
            }

            return longestStemCount >= 2;
        }

        private bool HasDirectlyAdjacentCellBelow(SpriteRenderer cell)
        {
            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer candidate = collisionCellVisuals[index];
                if (candidate != null && candidate != cell &&
                    candidate.gameObject.activeInHierarchy &&
                    AreVerticallyAdjacent(candidate.bounds, cell.bounds))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryGetDirectlyAdjacentCellAbove(
            SpriteRenderer cell,
            out SpriteRenderer aboveCell)
        {
            aboveCell = null;
            float closestGap = float.PositiveInfinity;
            Bounds cellBounds = cell.bounds;
            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer candidate = collisionCellVisuals[index];
                if (candidate == null || candidate == cell ||
                    !candidate.gameObject.activeInHierarchy ||
                    !AreVerticallyAdjacent(cellBounds, candidate.bounds))
                {
                    continue;
                }

                float gap = Mathf.Abs(candidate.bounds.min.y - cellBounds.max.y);
                if (gap >= closestGap)
                    continue;

                closestGap = gap;
                aboveCell = candidate;
            }

            return aboveCell != null;
        }

        private static bool AreVerticallyAdjacent(Bounds lowerBounds, Bounds upperBounds)
        {
            float xAlignmentTolerance = Mathf.Min(lowerBounds.size.x, upperBounds.size.x) * .1f;
            float edgeTolerance = Mathf.Min(lowerBounds.size.y, upperBounds.size.y) * .1f;
            return Mathf.Abs(lowerBounds.center.x - upperBounds.center.x) <= xAlignmentTolerance &&
                   Mathf.Abs(lowerBounds.max.y - upperBounds.min.y) <= edgeTolerance;
        }

        /// <summary>
        /// Removes a cell and returns its exact visual/progress payload for a
        /// booster impact or another effect that must preserve the voxel reward.
        /// </summary>
        public bool TryRemoveCellAt(Vector2 worldPosition, out RemovedCell removedCell)
        {
            removedCell = default;
            if (IsShredderInteractionLocked || collisionCells == null || collisionCellVisuals == null)
                return false;

            if (!TryGetCellIndexAt(worldPosition, out int targetIndex))
                return false;

            return TryRemoveCellAtIndex(targetIndex, out removedCell);
        }

        /// <summary>
        /// Applies a hammer hit to a visible cell. An armed bomb is defused
        /// in place; its icon and countdown are removed without changing the
        /// piece's cells or authoritative grid footprint.
        /// </summary>
        public bool TryRemoveCellWithHammer(Vector2 worldPosition, out RemovedCell removedCell)
        {
            removedCell = default;
            if (IsShredderInteractionLocked || collisionCells == null || collisionCellVisuals == null)
                return false;

            if (!TryGetCellIndexAt(worldPosition, out int targetIndex))
                return false;

            if (IsBomb && !IsBombDefused)
            {
                DefuseBomb();
                return true;
            }

            bool removesFinalCell = collisionCells.Count == 1;
            int sourcePieceId = SourcePieceId;
            bool removed = TryRemoveCellAtIndex(targetIndex, out removedCell);
            if (removed && removesFinalCell)
                PrototypeBoard.Active?.NotifyPieceHammerDestroyed(sourcePieceId);

            return removed;
        }

        /// <summary>
        /// Removes the modular visual cell that owns an already-authoritative
        /// grid coordinate. The grid resolves ownership first; this method
        /// only maps the confirmed fine cell back to its prefab part slot.
        /// </summary>
        public bool TryRemoveCellAt(GridCoordinate coordinate, out RemovedCell removedCell)
        {
            removedCell = default;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null)
                return false;

            return TryRemoveCellAt(
                GravityLevelGridCoordinates.FineCellToWorld(level, coordinate),
                out removedCell);
        }

        private bool TryRemoveCellAtIndex(
            int targetIndex,
            out RemovedCell removedCell)
        {
            removedCell = default;
            if (targetIndex < 0 || collisionCells == null || collisionCellVisuals == null ||
                targetIndex >= collisionCells.Count || targetIndex >= collisionCellVisuals.Count)
                return false;

            // Keep the complete pre-hit shape until the grid accepts the new
            // topology. A damaged visual with the old grid footprint is never
            // a valid gameplay state: it causes suspended fragments, overlap
            // with obstacles and an incomplete selection outline.
            List<int> preHitIndices = new List<int>(collisionCells.Count);
            for (int index = 0; index < collisionCells.Count; index++)
                preHitIndices.Add(index);
            List<RuntimePieceFragmentCell> preHitCells = BuildFragmentCells(preHitIndices);
            float remainingBeforeHit = RemainingProgressUnits;

            SpriteRenderer targetVisual = collisionCellVisuals[targetIndex];
            BoxCollider2D targetCollider = collisionCells[targetIndex];
            int cellCountBeforeRemoval = Mathf.Max(1, collisionCellVisuals.Count);
            removedCell = new RemovedCell(
                GetCellWorldCenter(targetCollider, targetVisual),
                GetCellWorldSize(targetCollider, targetVisual),
                VisualColor,
                RemainingProgressUnits / cellCountBeforeRemoval,
                Mathf.Max(1, VoxelBlockBuilder.Subdivisions * VoxelBlockBuilder.Subdivisions));
            RemainingProgressUnits = Mathf.Max(0f, RemainingProgressUnits - removedCell.progressUnits);

            if (isSelected)
                SetSelected(false);

            ClearIceVisuals();
            ClearBombVisuals();
            keyLockBadge?.ClearBadge();
            ropeBadge?.ClearStatic();
            ClearWholePiecePresentation();

            SpriteRenderer removedVisual = collisionCellVisuals[targetIndex];
            BoxCollider2D removedCollider = collisionCells[targetIndex];
            if (removedCollider != null)
                removedCollider.enabled = false;

            collisionCellVisuals.RemoveAt(targetIndex);
            collisionCells.RemoveAt(targetIndex);
            fullCollisionCellSizes.RemoveAt(targetIndex);

            // The cells belong to authored prefab slots. Reset the slot and
            // return its pooled voxels instead of destroying the hierarchy;
            // it can then be rebuilt safely if this hit splits the piece.
            RuntimePieceFactory.ResetPiecePartSlot(this, FindPartSlot(removedCollider, removedVisual));

            if (compositeCollider != null)
                compositeCollider.GenerateGeometry();
            CacheSolidColliders();
            InvalidateVoxelCache();

            // Avoid leaving the original silhouette around a modified piece.
            SetOutlineRenderersEnabled(false);

            if (collisionCells.Count == 0)
            {
                ReportDestroyed();
                ReleaseInstance();
            }
            else
            {
                List<List<int>> components = FindConnectedComponents();
                bool topologyCommitted;
                if (components.Count > 1)
                {
                    topologyCommitted = SplitDisconnectedCells(components);
                }
                else
                {
                    topologyCommitted = PrototypeBoard.Active != null &&
                        PrototypeBoard.Active.TryRefreshHammerPieceGeometry(this);
                }

                if (!topologyCommitted)
                {
                    RestoreRejectedHammerHit(preHitCells, remainingBeforeHit);
                    removedCell = default;
                    return false;
                }

                if (components.Count <= 1)
                {
                    // A hammer can leave the piece connected while changing
                    // its silhouette. Rebuild its pooled slots from the same
                    // factory path as split fragments so no prior atlas
                    // transform, ice layer or voxel state survives the hit.
                    GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
                    if (level != null)
                    {
                        RuntimePieceFactory.RebuildFragment(
                            this,
                            level,
                            BuildFragmentCells(components[0]),
                            VisualColor,
                            RemainingProgressUnits);
                        Physics2D.SyncTransforms();
                    }

                    ApplyCollisionProfile();
                    PrototypeBoard board = PrototypeBoard.Active;
                    RefreshFreezeState(board != null ? board.DestroyedPieceCount : 0);
                }

                // Clearing the pre-hit overlay avoids sizing it from stale
                // cells. Recreate it only after the surviving root has its
                // accepted retained-cell geometry. Split-off roots are normal
                // fragments; the original root remains the sole bomb owner.
                RefreshBombState();
                RefreshKeyLockBadge();
                RefreshRopeScissorVisuals();
            }

            return true;
        }

        private void DefuseBomb()
        {
            bool isDefusePresentationPlaying = PlayBombDefusePresentation();
            IsBombDefused = true;
            ClearBombVisuals(isDefusePresentationPlaying);
        }

        // The rendered voxel grid is intentionally made of child VoxelShard
        // objects. Its parent SpriteRenderer is a disabled placeholder, so it
        // cannot be used as hit-test authority. Use the authored cell
        // bounds transformed into the piece's unscaled coordinate space
        // and its cached cell size instead. This remains valid
        // regardless of atlas sprite scales or presentation states.
        private bool TryGetCellIndexAt(Vector2 worldPosition, out int targetIndex)
        {
            targetIndex = -1;
            int cellCount = collisionCells != null
                ? collisionCells.Count
                : (collisionCellVisuals != null ? collisionCellVisuals.Count : 0);
            if (cellCount == 0 || fullCollisionCellSizes == null)
                return false;

            Vector2 pieceLocalPoint = transform.InverseTransformPoint(worldPosition);
            float closestDistance = float.PositiveInfinity;
            for (int index = 0; index < cellCount; index++)
            {
                if (index >= fullCollisionCellSizes.Count)
                    continue;

                BoxCollider2D cell = collisionCells != null && index < collisionCells.Count
                    ? collisionCells[index]
                    : null;
                SpriteRenderer visual = collisionCellVisuals != null && index < collisionCellVisuals.Count
                    ? collisionCellVisuals[index]
                    : null;

                if (cell == null && (visual == null || !visual.gameObject.activeInHierarchy))
                    continue;

                Vector2 cellWorldCenter = GetCellWorldCenter(cell, visual);
                Vector2 cellLocalCenter = transform.InverseTransformPoint(cellWorldCenter);

                Vector2 localSize = fullCollisionCellSizes[index];
                Vector2 halfSize = localSize * .5f;
                Vector2 diff = pieceLocalPoint - cellLocalCenter;
                if (Mathf.Abs(diff.x) > halfSize.x + .005f || Mathf.Abs(diff.y) > halfSize.y + .005f)
                    continue;

                float distance = diff.sqrMagnitude;
                if (distance >= closestDistance)
                    continue;

                closestDistance = distance;
                targetIndex = index;
            }

            return targetIndex >= 0;
        }

        private static Vector2 GetCellWorldCenter(BoxCollider2D cell, SpriteRenderer visual)
        {
            if (cell != null)
                return cell.transform.TransformPoint(cell.offset);

            return visual != null ? (Vector2)visual.bounds.center : Vector2.zero;
        }

        private static Vector2 GetCellWorldSize(BoxCollider2D cell, SpriteRenderer visual)
        {
            if (cell != null)
            {
                Vector3 scale = cell.transform.lossyScale;
                return Vector2.Scale(cell.size, new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
            }

            return visual != null ? (Vector2)visual.bounds.size : Vector2.one;
        }

        private void RestoreRejectedHammerHit(
            IReadOnlyList<RuntimePieceFragmentCell> preHitCells,
            float remainingBeforeHit)
        {
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null || preHitCells == null || preHitCells.Count == 0)
                return;

            RuntimePieceFactory.RebuildFragment(
                this,
                level,
                preHitCells,
                VisualColor,
                remainingBeforeHit);
            ConfigureRemainingProgress(remainingBeforeHit);
            SetSelected(false);
            ApplyCollisionProfile();
            // The rejected hit cleared the icons; restore them on the old shape.
            RefreshKeyLockBadge();
            RefreshRopeScissorVisuals();

            PrototypeBoard board = PrototypeBoard.Active;
            RefreshFreezeState(board != null ? board.DestroyedPieceCount : 0);
        }

        private bool SplitDisconnectedCells(List<List<int>> components)
        {
            if (components == null || components.Count <= 1)
                return false;

            int largestIndex = 0;
            for (int i = 1; i < components.Count; i++)
            {
                if (components[i].Count > components[largestIndex].Count)
                    largestIndex = i;
            }

            List<int> largest = components[largestIndex];
            components[largestIndex] = components[0];
            components[0] = largest;

            int totalCellCount = collisionCells.Count;
            float remainingBeforeSplit = RemainingProgressUnits;
            List<List<RuntimePieceFragmentCell>> fragmentCells =
                new List<List<RuntimePieceFragmentCell>>(components.Count);
            for (int componentIndex = 0; componentIndex < components.Count; componentIndex++)
                fragmentCells.Add(BuildFragmentCells(components[componentIndex]));

            List<PuzzlePiece> fragments = new List<PuzzlePiece>(components.Count);
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null)
                return false;

            float primaryProgress = remainingBeforeSplit * components[0].Count / totalCellCount;
            RuntimePieceFactory.RebuildFragment(
                this,
                level,
                fragmentCells[0],
                VisualColor,
                primaryProgress);
            fragments.Add(this);

            for (int componentIndex = 1; componentIndex < components.Count; componentIndex++)
            {
                float componentProgress = remainingBeforeSplit * components[componentIndex].Count / totalCellCount;
                PuzzlePiece fragment = RuntimePieceFactory.CreateFragment(
                    $"{name} - Split {componentIndex}",
                    level,
                    transform.position,
                    transform.rotation,
                    transform.localScale,
                    fragmentCells[componentIndex],
                    VisualColor,
                    PresentationMaterial,
                    componentProgress);
                fragments.Add(fragment);
            }

            // Newly rented fragment roots and their slot colliders must be
            // visible to the immediate grid-model transaction below. This is
            // a one-shot topology edit, not a gameplay collision query.
            Physics2D.SyncTransforms();

            PrototypeBoard board = PrototypeBoard.Active;
            // Register fragments as settled candidates. WakeUpGravity then
            // commits their legal fall targets and starts the matching grid
            // presentation tween. Registering them as Falling here skips the
            // planner entirely, leaving their visual roots behind the grid.
            if (board == null || !board.TryRegisterHammerFragments(fragments, PieceState.Placed))
            {
                // The caller restores the complete pre-hit source root. Do not
                // rebuild this root as disconnected presentation geometry.
                for (int index = 1; index < fragments.Count; index++)
                {
                    if (fragments[index] != null)
                        fragments[index].ReleaseInstance();
                }
                return false;
            }

            PuzzleDragController.WakeUpGravity();
            return true;
        }

        private List<List<int>> FindConnectedComponents()
        {
            const float adjacencyTolerance = .001f;
            List<List<int>> components = new List<List<int>>();
            bool[] visited = new bool[collisionCells.Count];
            Queue<int> pending = new Queue<int>();

            for (int start = 0; start < collisionCells.Count; start++)
            {
                if (visited[start])
                    continue;

                List<int> component = new List<int>();
                visited[start] = true;
                pending.Enqueue(start);
                while (pending.Count > 0)
                {
                    int current = pending.Dequeue();
                    component.Add(current);
                    for (int candidate = 0; candidate < collisionCells.Count; candidate++)
                    {
                        if (visited[candidate] ||
                            !CellsAreConnected(current, candidate, adjacencyTolerance))
                            continue;

                        visited[candidate] = true;
                        pending.Enqueue(candidate);
                    }
                }

                components.Add(component);
            }

            return components;
        }

        private bool CellsAreConnected(int first, int second, float tolerance)
        {
            // A cell collider can be a child of its authored part slot. Its
            // transform.localPosition is then relative to that slot, rather
            // than this piece. Compare all cells in the common piece space so
            // hammer topology splitting follows the rendered shape.
            Vector2 firstCentre = GetCellLocalCenter(collisionCells[first]);
            Vector2 secondCentre = GetCellLocalCenter(collisionCells[second]);
            Vector2 firstHalf = fullCollisionCellSizes[first] * .5f;
            Vector2 secondHalf = fullCollisionCellSizes[second] * .5f;
            float xDistance = Mathf.Abs(firstCentre.x - secondCentre.x);
            float yDistance = Mathf.Abs(firstCentre.y - secondCentre.y);
            float xReach = firstHalf.x + secondHalf.x;
            float yReach = firstHalf.y + secondHalf.y;

            bool sharesVerticalEdge =
                Mathf.Abs(xDistance - xReach) <= tolerance &&
                yDistance < yReach - tolerance;
            bool sharesHorizontalEdge =
                Mathf.Abs(yDistance - yReach) <= tolerance &&
                xDistance < xReach - tolerance;
            bool overlaps =
                xDistance < xReach - tolerance &&
                yDistance < yReach - tolerance;
            return sharesVerticalEdge || sharesHorizontalEdge || overlaps;
        }

        private Vector2 GetCellLocalCenter(BoxCollider2D cell)
        {
            if (cell == null)
                return Vector2.zero;

            return transform.InverseTransformPoint(cell.transform.TransformPoint(cell.offset));
        }

        private void ApplyCollisionProfile()
        {
            if (collisionCells == null || fullCollisionCellSizes == null)
                return;

            float inset = useFullCollisionGeometry
                ? 0f
                : GravityGridMetrics.RestingPieceCollisionSkinInCells;

            // Inset every modular cell around its own centre. Scaling the common
            // root instead would move the cells of concave pieces relative to
            // their artwork and recreate the intertwining bug.
            for (int i = 0; i < collisionCells.Count; i++)
            {
                Vector2 fullSize = fullCollisionCellSizes[i];
                collisionCells[i].size = new Vector2(
                    Mathf.Max(.01f, fullSize.x - inset * 2f),
                    Mathf.Max(.01f, fullSize.y - inset * 2f));
            }

            if (compositeCollider != null && !isBatchingCompositeGeometry)
                compositeCollider.GenerateGeometry();

            if (Body != null)
                Body.WakeUp();
        }

        /// <summary>
        /// Atomically hands this piece from normal board ownership to the
        /// shredder. Its current grid footprint is reserved before the visual
        /// feed begins, so no gravity move or placement can enter it.
        /// </summary>
        public bool TryBeginShredderHandoff(bool reportDestructionImmediately = true)
        {
            if (IsMovementLocked)
                return false;

            return TryBeginHandoff(reportDestructionImmediately, allowMovementLocked: false);
        }

        /// <summary>
        /// Rocket handoff. Unlike the shredder, the Rocket may take a frozen
        /// or locked piece: it is carried away whole, ice or lock included,
        /// and never thaws or opens.
        /// </summary>
        public bool TryBeginRocketHandoff()
        {
            if (!TryBeginHandoff(reportDestructionImmediately: false, allowMovementLocked: true))
                return false;

            // A Lock leaving the board takes its Key with it.
            if (IsKeyLocked)
                PrototypeBoard.Active?.NotifyLockCarriedAway(this);
            if (IsRopeLocked)
                PrototypeBoard.Active?.NotifyRopeCarriedAway(this);
            return true;
        }

        private bool TryBeginHandoff(bool reportDestructionImmediately, bool allowMovementLocked)
        {
            if (IsShredderInteractionLocked)
                return false;

            PrototypeBoard board = PrototypeBoard.Active;
            if (board != null)
            {
                if (!board.TryReservePieceInGrid(this, PieceState.HandoffToPhysics, allowMovementLocked))
                    return false;
            }

            return TryBeginShredderFeedAfterReservation(
                reportDestructionImmediately,
                keepReservationUntilDespawn: false);
        }

        /// <summary>
        /// Begins the atomic map-exit transition. The board reserves this
        /// footprint only long enough to validate and release it directly into
        /// OpenFreefall; no transform-driven approach phase may follow.
        /// </summary>
        public bool TryBeginShredderExitHandoff()
        {
            if (IsShredderInteractionLocked || IsMovementLocked)
                return false;

            PrototypeBoard board = PrototypeBoard.Active;
            if (board != null &&
                !board.TryReservePieceInGrid(this, PieceState.HandoffToPhysics))
            {
                return false;
            }

            GridFallView?.Cancel();
            // Map-exit handoff has no local physics-island mode. Lifecycle is
            // already the source of truth and the board commits OpenFreefall
            // immediately after it clears this short reservation.
            shredderHandoffMode = ShredderHandoffMode.None;
            keepShredderGridReservationUntilDespawn = false;
            SetSelected(false);
            return true;
        }

        /// <summary>
        /// Locks a member in the short-lived physical support island after
        /// the board atomically reserves the full support chain. This is not a
        /// shred: the member remains visible and has no destruction/progress
        /// side effects until it physically reaches the mouth gate.
        /// </summary>
        public bool TryEnterShredderPhysicsIslandHandoff()
        {
            if (IsShredderInteractionLocked || IsMovementLocked)
                return false;

            PrototypeBoard board = PrototypeBoard.Active;
            if (board != null &&
                (!board.TryGetPieceModel(this, out PieceModel model) ||
                 model.State != PieceState.HandoffToPhysics))
            {
                return false;
            }

            // An island must start from a grid-synchronised pose. The planner
            // rejects falling pieces, but cancel a stale visual handle here as
            // a defensive last line before Unity physics owns this body.
            GridFallView?.Cancel();
            StopBombUrgencyPresentation();
            shredderHandoffMode = ShredderHandoffMode.PhysicsIsland;
            keepShredderGridReservationUntilDespawn = true;
            SetSelected(false);
            return true;
        }

        /// <summary>
        /// Cancels a transaction that reserved an island before any Dynamic
        /// physics body or shred presentation was started. The board performs
        /// the matching Reserved-to-Occupied rollback first; this method only
        /// releases the local interaction lock.
        /// </summary>
        internal void CancelShredderPhysicsIslandHandoff()
        {
            if (!IsInShredderPhysicsHandoff)
                return;

            shredderHandoffMode = ShredderHandoffMode.None;
            keepShredderGridReservationUntilDespawn = false;
        }

        /// <summary>
        /// Promotes an already handoff-locked physical member to the actual
        /// shredder feed. This is the sole point where destruction, progress,
        /// clipping and cell-frontier release become eligible.
        /// </summary>
        public bool TryBeginShredderFeedFromPhysicsIsland()
        {
            if (!IsInShredderPhysicsHandoff)
                return false;

            return TryBeginShredderFeedAfterReservation(
                reportDestructionImmediately: true,
                keepReservationUntilDespawn: true);
        }

        /// <summary>
        /// Starts the cutter presentation for a piece already released from
        /// the board at the freefall line.  Its grid cells were cleared before
        /// Unity physics began, so this path deliberately has no reservation
        /// capture or frontier-release ownership.
        /// </summary>
        public bool TryBeginOffBoardFreefallShredding(bool wakeGravity = true)
        {
            if (IsMovementLocked)
                return false;

            PrototypeBoard board = PrototypeBoard.Active;
            if (board == null || !board.TryBeginOffBoardShredding(this))
                return false;

            GridFallView?.Cancel();
            StopBombUrgencyPresentation();
            ApplyLifecyclePhysicsProfile(PieceState.Shredding);
            shredderHandoffMode = ShredderHandoffMode.Feeding;
            keepShredderGridReservationUntilDespawn = false;
            SetSelected(false);
            board.TryLockFinalShredderOutcome(this);
            ReportDestroyed(wakeGravity);
            return true;
        }

        private bool TryBeginShredderFeedAfterReservation(
            bool reportDestructionImmediately,
            bool keepReservationUntilDespawn)
        {
            if (IsBeingShredded)
                return false;

            ShredderHandoffMode previousMode = shredderHandoffMode;
            if (previousMode != ShredderHandoffMode.None &&
                previousMode != ShredderHandoffMode.PhysicsIsland)
            {
                return false;
            }

            // The catch zone accepts only a settled anchor, but cancel any
            // stale presentation handle defensively before the feed becomes
            // the sole movement owner of the Rigidbody.
            GridFallView?.Cancel();
            StopBombUrgencyPresentation();
            shredderHandoffMode = ShredderHandoffMode.Feeding;
            keepShredderGridReservationUntilDespawn = keepReservationUntilDespawn;
            SetSelected(false);

            PrototypeBoard board = PrototypeBoard.Active;
            if (board != null)
            {
                if (!board.TryGetPieceModel(this, out PieceModel model))
                {
                    shredderHandoffMode = previousMode;
                    keepShredderGridReservationUntilDespawn =
                        previousMode == ShredderHandoffMode.PhysicsIsland;
                    return false;
                }

                CaptureShredderReservationCells(model);
                if (reportDestructionImmediately)
                    board.TryLockFinalShredderOutcome(this);
            }

            // The normal shredder owns destruction at handoff time. Rocket
            // presentation keeps the same grid reservation, but defers the
            // destruction event until its carried piece has actually left the
            // screen, so frozen-piece counters stay visually in sync.
            if (reportDestructionImmediately)
                ReportDestroyed();

            // A normal feed releases its grid frontier progressively. An
            // island keeps the whole chain reserved instead, but both modes
            // should let unrelated settled grid pieces reconsider their state
            // after the handoff is complete.
            PuzzleDragController.WakeUpGravity();
            return true;
        }

        private void BuildIceVisuals()
        {
            if (collisionCellVisuals == null)
                return;

            // A dedicated 1x1 overlay keeps modular frozen shapes on the same
            // new atlas as whole silhouettes. When it is assigned it already
            // contains the complete ice treatment, so a second frost layer
            // would wash out the sprite and duplicate its rim.
            Sprite frostOverlay = iceOverlaySprite != null
                ? iceOverlaySprite
                : PrototypeBootstrap.GetSquareSprite();

            foreach (SpriteRenderer source in collisionCellVisuals)
            {
                if (source == null)
                    continue;

                CreateIceLayer(
                    source,
                    "Ice Overlay",
                    Vector3.one,
                    iceOverlayTint,
                    source.sortingOrder + 5,
                    frostOverlay);
                if (iceOverlaySprite != null)
                    continue;

                CreateIceLayer(
                    source,
                    "Ice Frost",
                    new Vector3(.72f, .72f, 1f),
                    iceFrostTint,
                    source.sortingOrder + 6,
                    frostOverlay);
            }
        }

        private void BuildBombVisuals()
        {
            if (bombOverlaySprite == null ||
                !TryResolveCentralOverlayPlacement(
                    out SpriteRenderer sortingSource,
                    out Vector2 overlayCenter,
                    out Vector2 targetSize))
                return;

            CreateBombOverlay(
                sortingSource,
                overlayCenter,
                targetSize);
        }

        /// <summary>
        /// Resolves where a whole-piece icon (Bomb, Key, Lock) is drawn. An
        /// icon is a property of the complete authored piece, not of each
        /// cell: it renders once at the shape's centre when a one-block
        /// footprint fits there. Concave shapes instead use the most central
        /// occupied cell so the icon never floats in empty space.
        /// </summary>
        private bool TryResolveCentralOverlayPlacement(
            out SpriteRenderer sortingSource,
            out Vector2 overlayCenter,
            out Vector2 targetSize)
        {
            sortingSource = null;
            overlayCenter = default;
            targetSize = default;
            if (collisionCellVisuals == null)
                return false;

            Bounds combinedBounds = default;
            Vector2 weightedCenter = Vector2.zero;
            float totalCellArea = 0f;
            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer source = collisionCellVisuals[index];
                if (source == null)
                    continue;

                if (sortingSource == null)
                {
                    sortingSource = source;
                    combinedBounds = source.bounds;
                }
                else
                {
                    combinedBounds.Encapsulate(source.bounds);
                }

                Vector2 sourceSize = source.bounds.size;
                float sourceArea = sourceSize.x * sourceSize.y;
                if (sourceArea > Mathf.Epsilon)
                {
                    weightedCenter += (Vector2)source.bounds.center * sourceArea;
                    totalCellArea += sourceArea;
                }
            }

            if (sortingSource == null)
                return false;

            targetSize = GetBombOverlayTargetSize();
            Vector2 desiredCenter = totalCellArea > Mathf.Epsilon
                ? weightedCenter / totalCellArea
                : combinedBounds.center;
            overlayCenter = DoesBombFootprintFitPiece(desiredCenter, targetSize)
                ? desiredCenter
                : GetClosestBombCellCenter(desiredCenter, combinedBounds.center);
            return true;
        }

        private void CreateBombOverlay(
            SpriteRenderer sortingSource,
            Vector2 overlayCenter,
            Vector2 targetSize)
        {
            if (!TryGetAvailableIceSlot(out SpriteRenderer renderer))
            {
                Debug.LogWarning("[PuzzlePiece] Bomb presentation slot capacity exceeded.", this);
                return;
            }

            renderer.transform.SetParent(PresentationRoot, false);
            renderer.transform.position = new Vector3(
                overlayCenter.x,
                overlayCenter.y,
                transform.position.z - .01f);
            renderer.transform.localRotation = Quaternion.identity;
            renderer.transform.localScale = GetOverlayScaleToFit(
                targetSize,
                bombOverlaySprite,
                bombOverlayFill);
            renderer.gameObject.name = "Bomb Overlay";
            renderer.sprite = bombOverlaySprite;
            renderer.color = Color.white;
            renderer.sortingLayerID = sortingSource.sortingLayerID;
            renderer.sortingOrder = sortingSource.sortingOrder + 5;
            if (bombFuseOverlayMaterial != null && bombFuseCordSprite != null)
            {
                renderer.sharedMaterial = bombFuseOverlayMaterial;
                renderer.enabled = true;
                // Clip in sprite UV space: URP 2D SpriteRenderer batches quads into world-space
                // vertex positions, making object-space positionOS unreliable across board coordinates.
                Vector4 outerUv = UnityEngine.Sprites.DataUtility.GetOuterUV(bombOverlaySprite);
                if (bombOverlayPropertyBlock == null)
                    bombOverlayPropertyBlock = new MaterialPropertyBlock();
                bombOverlayPropertyBlock.Clear();
                if (bombOverlaySprite.texture != null)
                    bombOverlayPropertyBlock.SetTexture(MainTexShaderId, bombOverlaySprite.texture);
                bombOverlayPropertyBlock.SetVector(BombStubClipMinShaderId, new Vector4(
                    Mathf.Lerp(outerUv.x, outerUv.z, .5f + bombFuseStubClipMinNormalized.x),
                    Mathf.Lerp(outerUv.y, outerUv.w, .5f + bombFuseStubClipMinNormalized.y),
                    0f,
                    0f));
                bombOverlayPropertyBlock.SetFloat(BombStubClipEnabledShaderId, 1f);
                renderer.SetPropertyBlock(bombOverlayPropertyBlock);
            }
            else
            {
                renderer.sharedMaterial = fallbackPresentationMaterial;
                renderer.SetPropertyBlock(null);
                renderer.enabled = true;
            }
            bombOverlayRenderer = renderer;
            bombOverlayRestingScale = renderer.transform.localScale;
            CreateBombFuseCord();
        }

        private void CreateBombFuseCord()
        {
            if (bombFuseCordSprite == null || bombOverlayRenderer == null || bombFuseCordRenderer != null)
                return;

            if (!TryGetAvailableIceSlot(out SpriteRenderer cordRenderer))
                return;

            Bounds overlaySpriteBounds = bombOverlayRenderer.sprite != null
                ? bombOverlayRenderer.sprite.bounds
                : new Bounds(Vector3.zero, Vector3.one);
            Vector3 baseLocalPos = new Vector3(
                overlaySpriteBounds.center.x + overlaySpriteBounds.size.x * bombFuseCordBaseNormalizedOffset.x,
                overlaySpriteBounds.center.y + overlaySpriteBounds.size.y * bombFuseCordBaseNormalizedOffset.y,
                -.005f);
            float cordSpriteWidth = Mathf.Max(.001f, bombFuseCordSprite.bounds.size.x);
            float desiredLocalLength = Mathf.Max(.05f, overlaySpriteBounds.size.x * bombFuseCordLengthFraction);
            float uniformScale = desiredLocalLength / cordSpriteWidth;
            Quaternion localRot = Quaternion.Euler(0f, 0f, bombFuseCordAngleDegrees);
            Vector3 localScale = Vector3.one * uniformScale;

            cordRenderer.transform.SetParent(bombOverlayRenderer.transform, false);
            cordRenderer.transform.localPosition = baseLocalPos;
            cordRenderer.transform.localRotation = localRot;
            cordRenderer.transform.localScale = localScale;
            cordRenderer.gameObject.name = "Bomb Fuse Cord";
            cordRenderer.sprite = bombFuseCordSprite;
            cordRenderer.drawMode = SpriteDrawMode.Simple;
            cordRenderer.flipX = false;
            cordRenderer.flipY = false;
            cordRenderer.color = Color.white;
            cordRenderer.sharedMaterial = bombFuseCordMaterial != null
                ? bombFuseCordMaterial
                : fallbackPresentationMaterial;
            cordRenderer.SetPropertyBlock(null);
            cordRenderer.sortingLayerID = bombOverlayRenderer.sortingLayerID;
            cordRenderer.sortingOrder = bombOverlayRenderer.sortingOrder + 1;
            cordRenderer.enabled = true;

            bombFuseCordRenderer = cordRenderer;
            bombFuseCordBaseLocalPos = baseLocalPos;
            bombFuseCordLocalRotation = localRot;
            bombFuseCordLocalScale = localScale;
            lastAppliedBombBurnProgress = -1f;
            lastAppliedBombFuseBurningState = false;
            UpdateBombFuseBurnVisual(BombRemainingSeconds > 0f ? BombRemainingSeconds : BombTimerSeconds, isBurning: false);
        }

        private void SetBombFuseCordVisible(bool visible)
        {
            if (bombFuseCordRenderer != null)
                bombFuseCordRenderer.enabled = visible;
        }

        private float EvaluateBombFuseBurnProgress(float remainingSeconds)
        {
            if (!IsBomb || IsBombDefused)
                return 0f;

            TweenConfig tweenConfig = bombUrgencyConfig != null
                ? bombUrgencyConfig
                : (GridFallView != null ? GridFallView.Config : null);
            float threshold = tweenConfig != null ? tweenConfig.BombUrgencyThresholdSeconds : 10f;
            float burnWindow = Mathf.Min(threshold, Mathf.Max(1f, BombTimerSeconds));
            if (remainingSeconds >= burnWindow)
                return 0f;

            return 1f - Mathf.Clamp01(remainingSeconds / burnWindow);
        }

        private Vector3 EvaluateBombFuseTipLocalPosition(float burnProgress)
        {
            if (bombFuseCordRenderer != null && bombFuseCordSprite != null)
            {
                float u = .96f * (1f - Mathf.Clamp01(burnProgress));
                float cordWidth = Mathf.Max(.001f, bombFuseCordSprite.bounds.size.x);
                float cordHeight = Mathf.Max(.001f, bombFuseCordSprite.bounds.size.y);
                Vector3 tipInCord = new Vector3(
                    u * cordWidth,
                    .16f * Mathf.Sin(u * Mathf.PI) * cordHeight,
                    -.015f);
                return bombFuseCordBaseLocalPos + bombFuseCordLocalRotation * Vector3.Scale(tipInCord, bombFuseCordLocalScale);
            }

            Bounds spriteBounds = bombOverlayRenderer != null && bombOverlayRenderer.sprite != null
                ? bombOverlayRenderer.sprite.bounds
                : new Bounds(Vector3.zero, Vector3.one);
            return new Vector3(
                spriteBounds.center.x + spriteBounds.size.x * bombFuseNormalizedOffset.x,
                spriteBounds.center.y + spriteBounds.size.y * bombFuseNormalizedOffset.y,
                -.02f);
        }

        private void UpdateBombFuseBurnVisual(float remainingSeconds, bool isBurning)
        {
            float burnProgress = EvaluateBombFuseBurnProgress(remainingSeconds);
            if (bombFuseCordRenderer != null)
            {
                if (bombFuseCordPropertyBlock == null)
                    bombFuseCordPropertyBlock = new MaterialPropertyBlock();

                if (Mathf.Abs(burnProgress - lastAppliedBombBurnProgress) > .0005f ||
                    isBurning != lastAppliedBombFuseBurningState)
                {
                    bombFuseCordPropertyBlock.Clear();
                    if (bombFuseCordRenderer.sprite != null && bombFuseCordRenderer.sprite.texture != null)
                        bombFuseCordPropertyBlock.SetTexture(MainTexShaderId, bombFuseCordRenderer.sprite.texture);
                    bombFuseCordPropertyBlock.SetFloat(BombBurnProgressShaderId, burnProgress);
                    bombFuseCordPropertyBlock.SetFloat(BombIsBurningShaderId, isBurning ? 1f : 0f);
                    bombFuseCordRenderer.SetPropertyBlock(bombFuseCordPropertyBlock);
                    lastAppliedBombBurnProgress = burnProgress;
                    lastAppliedBombFuseBurningState = isBurning;
                }
            }

            if (isBombFusePlaying && bombFuseVfxHandle != null)
                bombFuseVfxHandle.SetLocalPosition(EvaluateBombFuseTipLocalPosition(burnProgress));
        }

        private Vector2 GetBombOverlayTargetSize()
        {
            if (fullCollisionCellSizes == null || fullCollisionCellSizes.Count == 0)
                return Vector2.one;

            Vector2 largestCellSize = Vector2.one;
            float largestCellArea = 0f;
            for (int index = 0; index < fullCollisionCellSizes.Count; index++)
            {
                Vector2 cellSize = fullCollisionCellSizes[index];
                float cellArea = cellSize.x * cellSize.y;
                if (cellSize.x <= 0f || cellSize.y <= 0f || cellArea <= largestCellArea)
                    continue;

                largestCellSize = cellSize;
                largestCellArea = cellArea;
            }

            return largestCellSize;
        }

        private bool DoesBombFootprintFitPiece(Vector2 center, Vector2 size)
        {
            const float edgeInset = .0001f;
            Vector2 halfSize = size * .5f;
            float horizontalInset = Mathf.Max(0f, halfSize.x - edgeInset);
            float verticalInset = Mathf.Max(0f, halfSize.y - edgeInset);

            return IsPointInsideBombPiece(center) &&
                   IsPointInsideBombPiece(center + new Vector2(-horizontalInset, -verticalInset)) &&
                   IsPointInsideBombPiece(center + new Vector2(-horizontalInset, verticalInset)) &&
                   IsPointInsideBombPiece(center + new Vector2(horizontalInset, -verticalInset)) &&
                   IsPointInsideBombPiece(center + new Vector2(horizontalInset, verticalInset));
        }

        private bool IsPointInsideBombPiece(Vector2 point)
        {
            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer cell = collisionCellVisuals[index];
                if (cell == null)
                    continue;

                Bounds bounds = cell.bounds;
                if (point.x >= bounds.min.x && point.x <= bounds.max.x &&
                    point.y >= bounds.min.y && point.y <= bounds.max.y)
                    return true;
            }

            return false;
        }

        private Vector2 GetClosestBombCellCenter(Vector2 target, Vector2 fallback)
        {
            Vector2 closestCenter = fallback;
            float closestDistance = float.PositiveInfinity;
            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer cell = collisionCellVisuals[index];
                if (cell == null)
                    continue;

                Vector2 center = cell.bounds.center;
                float distance = (center - target).sqrMagnitude;
                if (distance >= closestDistance)
                    continue;

                closestCenter = center;
                closestDistance = distance;
            }

            return closestCenter;
        }

        private static Vector3 GetOverlayScaleToFit(
            Vector2 targetSize,
            Sprite overlaySprite,
            float fill)
        {
            if (overlaySprite == null)
                return Vector3.one;

            Vector2 overlaySize = overlaySprite.bounds.size;
            if (targetSize.x <= 0f || targetSize.y <= 0f || overlaySize.x <= 0f || overlaySize.y <= 0f)
                return Vector3.one;

            float scale = Mathf.Min(targetSize.x / overlaySize.x, targetSize.y / overlaySize.y);
            scale *= Mathf.Clamp(fill, .1f, 1f);
            return new Vector3(scale, scale, 1f);
        }

        private void UpdateIceCounter(int remainingCount)
        {
            if (collisionCellVisuals == null || collisionCellVisuals.Count == 0)
                return;

            if (iceCounterText == null)
            {
                Debug.LogWarning("[PuzzlePiece] Ice counter presentation is missing from BlockPiece.prefab.", this);
                return;
            }

            Vector2 localCenter = GetIceCounterLocalCenter();

            iceCounterText.gameObject.SetActive(true);
            iceCounterText.isOrthographic = true;
            iceCounterText.enabled = true;
            iceCounterText.enableAutoSizing = false;
            // Centre the digit's glyph mesh, not its font line box, so the
            // number sits visually in the middle of the piece.
            iceCounterText.alignment = TextAlignmentOptions.MidlineGeoAligned;
            iceCounterText.margin = Vector4.zero;
            iceCounterText.rectTransform.pivot = new Vector2(.5f, .5f);

            if (iceCounterFont != null)
                iceCounterText.font = iceCounterFont;
            else if (iceCounterText.font == null && defaultCounterFont != null)
                iceCounterText.font = defaultCounterFont;

            iceCounterText.color = iceCounterTextColor;
            iceCounterText.fontSize = iceCounterFontSize;
            iceCounterText.outlineColor = iceCounterOutlineColor;
            iceCounterText.outlineWidth = iceCounterOutlineWidth;

            int targetSortingLayer = collisionCellVisuals[0] != null
                ? collisionCellVisuals[0].sortingLayerID
                : 0;
            if (wholePieceRenderer != null && wholePieceRenderer.enabled)
                targetSortingLayer = wholePieceRenderer.sortingLayerID;

            iceCounterText.renderer.sortingLayerID = targetSortingLayer;
            iceCounterText.renderer.sortingOrder = Mathf.Max(iceCounterSortingOrder, 50);

            iceCounterText.text = FormatCounterText(Mathf.Max(0, remainingCount));

            iceCounterText.transform.SetParent(PresentationRoot, false);
            iceCounterText.transform.localPosition = new Vector3(
                localCenter.x + iceCounterOffset.x,
                localCenter.y + iceCounterOffset.y,
                -.15f);
            iceCounterText.transform.localRotation = Quaternion.identity;
            iceCounterText.transform.localScale = Vector3.one;

            iceCounterText.rectTransform.sizeDelta = new Vector2(20f, 5f);
            iceCounterText.ForceMeshUpdate();
        }

        private void UpdateBombCounter(int remainingCount)
        {
            TextMeshPro counterText = bombCounterText != null ? bombCounterText : iceCounterText;
            if (collisionCellVisuals == null || collisionCellVisuals.Count == 0 || counterText == null)
                return;

            GetModularPresentationBounds(out Vector2 localCenter, out _);

            Vector3 targetLocalPos;
            if (bombOverlayRenderer != null && bombOverlayRenderer.enabled)
            {
                Vector3 localOverlayCenter = transform.InverseTransformPoint(bombOverlayRenderer.bounds.center);
                targetLocalPos = new Vector3(
                    localOverlayCenter.x + bombCounterOffset.x,
                    localOverlayCenter.y + bombCounterOffset.y,
                    -.1f);
            }
            else
            {
                targetLocalPos = new Vector3(
                    localCenter.x + bombCounterOffset.x,
                    localCenter.y + bombCounterOffset.y,
                    -.1f);
            }

            counterText.gameObject.SetActive(true);
            counterText.isOrthographic = true;
            counterText.enabled = true;
            counterText.enableAutoSizing = false;

            if (bombCounterFont != null)
                counterText.font = bombCounterFont;
            else if (counterText.font == null && defaultCounterFont != null)
                counterText.font = defaultCounterFont;

            counterText.color = bombCounterTextColor;
            counterText.fontSize = bombCounterFontSize;
            counterText.outlineColor = bombCounterOutlineColor;
            counterText.outlineWidth = bombCounterOutlineWidth;

            int targetSortingLayer = collisionCellVisuals[0] != null
                ? collisionCellVisuals[0].sortingLayerID
                : 0;
            if (bombOverlayRenderer != null && bombOverlayRenderer.enabled)
                targetSortingLayer = bombOverlayRenderer.sortingLayerID;

            counterText.renderer.sortingLayerID = targetSortingLayer;
            counterText.renderer.sortingOrder = Mathf.Max(bombCounterSortingOrder, 50);

            counterText.text = FormatCounterText(Mathf.Max(0, remainingCount));

            counterText.transform.SetParent(PresentationRoot, false);
            counterText.transform.localPosition = targetLocalPos;
            counterText.transform.localRotation = Quaternion.identity;
            counterText.transform.localScale = Vector3.one;

            counterText.rectTransform.sizeDelta = new Vector2(20f, 5f);
            counterText.ForceMeshUpdate();
        }

        private static string[] BuildSmallCounterStrings(int count)
        {
            string[] cache = new string[count];
            for (int i = 0; i < count; i++)
                cache[i] = i.ToString();
            return cache;
        }

        private static string FormatCounterText(int value)
        {
            return value >= 0 && value < CachedSmallCounters.Length
                ? CachedSmallCounters[value]
                : value.ToString();
        }

        private void CreateIceLayer(
            SpriteRenderer source,
            string layerName,
            Vector3 scale,
            Color color,
            int sortingOrder,
            Sprite overlaySprite)
        {
            if (!TryGetAvailableIceSlot(out SpriteRenderer renderer))
            {
                Debug.LogWarning("[PuzzlePiece] Ice presentation slot capacity exceeded.", this);
                return;
            }

            renderer.transform.SetParent(source.transform, false);
            renderer.transform.localPosition = Vector3.zero;
            renderer.transform.localRotation = Quaternion.identity;
            renderer.gameObject.name = layerName;
            renderer.sprite = overlaySprite != null ? overlaySprite : source.sprite;
            // The modular brick atlas and the ice overlay have different
            // pixels-per-unit values.  A child renderer inherits its source
            // cell's transform scale, but not its sprite bounds, so applying
            // only the authored effect multiplier made fallback ice appear
            // tiny or oversized (most visibly after a hammer split).  Fit the
            // overlay in the source renderer's local sprite space first, then
            // apply the intentional crack/frost multiplier.
            renderer.transform.localScale = GetIceLayerScale(source.sprite, renderer.sprite, scale);
            renderer.color = color;
            renderer.sharedMaterial = icePresentationMaterial != null
                ? icePresentationMaterial
                : source.sharedMaterial;
            renderer.sortingLayerID = source.sortingLayerID;
            renderer.sortingOrder = sortingOrder;
            renderer.enabled = true;
            iceRenderers.Add(renderer);
        }

        private static Vector3 GetIceLayerScale(
            Sprite sourceSprite,
            Sprite overlaySprite,
            Vector3 presentationMultiplier)
        {
            if (sourceSprite == null || overlaySprite == null)
                return presentationMultiplier;

            Vector2 sourceSize = sourceSprite.bounds.size;
            Vector2 overlaySize = overlaySprite.bounds.size;
            if (sourceSize.x <= 0f || sourceSize.y <= 0f ||
                overlaySize.x <= 0f || overlaySize.y <= 0f)
                return presentationMultiplier;

            return new Vector3(
                presentationMultiplier.x * sourceSize.x / overlaySize.x,
                presentationMultiplier.y * sourceSize.y / overlaySize.y,
                presentationMultiplier.z);
        }

        /// <summary>
        /// The first ice slot is reserved as the intact whole-piece renderer.
        /// Generic ice overlays must never borrow it: their release tween
        /// would otherwise fade the brick sprite itself to transparent.
        /// </summary>
        private bool TryGetAvailableIceSlot(out SpriteRenderer renderer)
        {
            return TryGetAvailableIceSlot(out renderer, null);
        }

        /// <summary>Same as above, skipping <paramref name="alreadyTaken"/> (a slot borrowed but not yet assigned).</summary>
        private bool TryGetAvailableIceSlot(out SpriteRenderer renderer, SpriteRenderer alreadyTaken)
        {
            for (int index = 0; index < iceSlots.Count; index++)
            {
                SpriteRenderer candidate = iceSlots[index];
                if (candidate == null || candidate == alreadyTaken || candidate == wholePieceRenderer ||
                    candidate == bombOverlayRenderer || candidate == bombFuseCordRenderer || candidate == bombFuseGlowRenderer ||
                    (keyLockBadge != null && keyLockBadge.Owns(candidate)) ||
                    (ropeBadge != null && ropeBadge.Owns(candidate)) ||
                    candidate == bombDefuseLeftRenderer || candidate == bombDefuseRightRenderer ||
                    bombShredderFragmentRenderers.Contains(candidate) || iceRenderers.Contains(candidate) ||
                    joinedPieceRenderers.Contains(candidate))
                    continue;

                renderer = candidate;
                return true;
            }

            renderer = null;
            return false;
        }

        private void PlayIceCounterPunch()
        {
            TweenConfig tweenConfig = GridFallView != null ? GridFallView.Config : null;
            if (tweenConfig == null || iceCounterText == null)
                return;

            StopIceCounterPunch();
            iceCounterPunchTween = iceCounterText.transform
                .DOPunchScale(Vector3.one * tweenConfig.IceCounterPunchScale, tweenConfig.IceCounterPunchDuration, 1, 0f)
                .SetLink(iceCounterText.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        private void StopIceCounterPunch()
        {
            iceCounterPunchTween?.Kill();
            iceCounterPunchTween = null;
            if (iceCounterText != null)
                iceCounterText.transform.localScale = Vector3.one;
        }

        public void SetBombUrgencyPaused(bool paused)
        {
            bombUrgencyPaused = paused;
            if (bombUrgencyPulseTween != null && bombUrgencyPulseTween.IsActive())
            {
                if (paused) bombUrgencyPulseTween.Pause();
                else bombUrgencyPulseTween.Play();
            }
            if (bombFuseGlowTween != null && bombFuseGlowTween.IsActive())
            {
                if (paused) bombFuseGlowTween.Pause();
                else bombFuseGlowTween.Play();
            }
            bombFuseVfxHandle?.SetPaused(paused);
        }

        public void StopBombUrgencyPresentation()
        {
            bombUrgencyPulseTween?.Kill();
            bombUrgencyPulseTween = null;
            bombFuseGlowTween?.Kill();
            bombFuseGlowTween = null;
            bombCounterPunchTween?.Kill();
            bombCounterPunchTween = null;

            bombUrgencyActiveSeconds = -1;
            bombUrgencyPulseProgress = 0f;
            bombFuseGlowProgress = 0f;
            bombUrgencyPaused = false;
            bombUrgencyConfig = null;

            if (bombOverlayRenderer != null)
            {
                bombOverlayRenderer.color = Color.white;
                bombOverlayRenderer.transform.localScale = bombOverlayRestingScale;
            }

            RestoreBombBlockColors();

            TextMeshPro counterText = bombCounterText != null ? bombCounterText : iceCounterText;
            if (counterText != null && IsBomb && !IsFrozen)
            {
                counterText.color = bombCounterTextColor;
                counterText.transform.localScale = Vector3.one;
            }

            if (isBombFusePlaying)
            {
                bombFuseVfxHandle?.StopAndDetach();
                isBombFusePlaying = false;
            }
            if (isBombFuseAudioActive)
            {
                isBombFuseAudioActive = false;
                SoundFeedbackRuntime.SetBombUrgencyBurning(GetInstanceID(), false);
            }

            UpdateBombFuseBurnVisual(BombRemainingSeconds > 0f ? BombRemainingSeconds : BombTimerSeconds, isBurning: false);
            ReturnBombFuseGlowSlot();
        }

        private void ReleaseBombFuseHandle()
        {
            isBombFusePlaying = false;
            if (bombFuseVfxHandle == null)
                return;

            bombFuseVfxHandle.Release();
            bombFuseVfxHandle = null;
        }

        private void UpdateBombUrgencyPresentation(int remainingSeconds, bool playCounterPunch)
        {
            TweenConfig tweenConfig = GridFallView != null ? GridFallView.Config : null;
            PrototypeBoard activeBoard = PrototypeBoard.Active;
            bool blockedBeforeStart = activeBoard != null && (!activeBoard.IsLevelRunning || !activeBoard.IsTimerStarted);
            if (tweenConfig == null || blockedBeforeStart || !IsBomb || IsBombDefused || IsFrozen ||
                IsShredderInteractionLocked || boxRevealPresentationCaptured ||
                bombOverlayRenderer == null || !bombOverlayRenderer.enabled)
            {
                StopBombUrgencyPresentation();
                return;
            }

            int threshold = tweenConfig.BombUrgencyThresholdSeconds;
            if (remainingSeconds <= 0 || remainingSeconds > threshold)
            {
                StopBombUrgencyPresentation();
                return;
            }

            bombUrgencyConfig = tweenConfig;
            bombUrgencyActiveSeconds = remainingSeconds;

            float urgencyT = threshold > 1
                ? 1f - Mathf.Clamp01((remainingSeconds - 1f) / (threshold - 1f))
                : 1f;
            float speedMultiplier = Mathf.Lerp(1f, tweenConfig.BombUrgencyMaxSpeedMultiplier, urgencyT);

            TextMeshPro counterText = bombCounterText != null ? bombCounterText : iceCounterText;
            if (counterText != null && counterText.enabled)
            {
                counterText.color = Color.Lerp(bombCounterTextColor, tweenConfig.BombUrgencyCounterColor, urgencyT);
                if (playCounterPunch)
                    PlayBombCounterPunch(counterText, tweenConfig);
            }

            EnsureBombUrgencyLoops(tweenConfig);
            if (bombUrgencyPulseTween != null)
                bombUrgencyPulseTween.timeScale = speedMultiplier;
            if (bombFuseGlowTween != null)
                bombFuseGlowTween.timeScale = speedMultiplier;
            bombFuseVfxHandle?.SetPlaybackSpeed(speedMultiplier);
            float currentBurn = EvaluateBombFuseBurnProgress(BombRemainingSeconds > 0f ? BombRemainingSeconds : remainingSeconds);
            UpdateBombFuseBurnVisual(BombRemainingSeconds > 0f ? BombRemainingSeconds : remainingSeconds, isBurning: true);
            isBombFuseAudioActive = true;
            SoundFeedbackRuntime.SetBombUrgencyBurning(GetInstanceID(), true, currentBurn);

            SetBombUrgencyPaused(activeBoard != null && activeBoard.IsTimerPaused);
        }

        private void EnsureBombUrgencyLoops(TweenConfig tweenConfig)
        {
            if (bombUrgencyPulseTween == null || !bombUrgencyPulseTween.IsActive())
            {
                bombUrgencyPulseProgress = 0f;
                bombUrgencyPulseTween = DOTween
                    .To(bombUrgencyPulseGetter, bombUrgencyPulseSetter, 1f, tweenConfig.BombUrgencyBaseHalfPulseDuration)
                    .SetEase(Ease.InOutSine)
                    .SetLoops(-1, LoopType.Yoyo)
                    .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                    .SetAutoKill(true);
            }

            EnsureBombFuseEffect();
            EnsureBombFuseGlowRenderer(tweenConfig);
            if (bombFuseGlowRenderer != null && (bombFuseGlowTween == null || !bombFuseGlowTween.IsActive()))
            {
                float fuseHalfDuration = tweenConfig.BombUrgencyBaseHalfPulseDuration /
                    tweenConfig.BombUrgencyFuseFlickerSpeedMultiplier;
                bombFuseGlowProgress = 0f;
                bombFuseGlowTween = DOTween
                    .To(bombFuseGlowGetter, bombFuseGlowSetter, 1f, Mathf.Max(.04f, fuseHalfDuration))
                    .SetEase(Ease.InOutSine)
                    .SetLoops(-1, LoopType.Yoyo)
                    .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                    .SetAutoKill(true);
            }
        }

        private void EnsureBombFuseEffect()
        {
            if (isBombFusePlaying || bombOverlayRenderer == null || !bombOverlayRenderer.enabled)
                return;

            if (bombFuseVfxHandle == null && bombFuseParticleVfx != null)
                bombFuseVfxHandle = bombFuseParticleVfx.Rent();
            if (bombFuseVfxHandle == null)
                return;

            Bounds spriteBounds = bombOverlayRenderer.sprite != null
                ? bombOverlayRenderer.sprite.bounds
                : new Bounds(Vector3.zero, Vector3.one);
            float currentBurn = EvaluateBombFuseBurnProgress(BombRemainingSeconds > 0f ? BombRemainingSeconds : BombTimerSeconds);
            Vector3 localPos = EvaluateBombFuseTipLocalPosition(currentBurn);
            float localScale = Mathf.Max(.001f, spriteBounds.size.x * bombFuseScale);

            bombFuseVfxHandle.AttachAndPlay(
                bombOverlayRenderer.transform,
                localPos,
                localScale,
                bombOverlayRenderer.sortingLayerID,
                bombOverlayRenderer.sortingOrder + 2);
            isBombFusePlaying = true;
        }

        private void EnsureBombFuseGlowRenderer(TweenConfig tweenConfig)
        {
            if (bombFuseGlowRenderer != null || bombFuseGlowSprite == null)
                return;

            if (bombOverlayRenderer == null || !TryGetAvailableIceSlot(out SpriteRenderer glow))
                return;

            glow.transform.SetParent(PresentationRoot, false);
            Bounds overlayBounds = bombOverlayRenderer.bounds;
            Vector3 localCenter = PresentationRoot.InverseTransformPoint(overlayBounds.center);
            Vector2 worldSize = overlayBounds.size;
            glow.transform.localPosition = new Vector3(
                localCenter.x + worldSize.x * bombFuseGlowNormalizedOffset.x,
                localCenter.y + worldSize.y * bombFuseGlowNormalizedOffset.y,
                bombOverlayRenderer.transform.localPosition.z - .005f);
            glow.transform.localScale = GetOverlayScaleToFit(
                new Vector2(worldSize.x * .55f, worldSize.y * .55f),
                bombFuseGlowSprite,
                1f);
            glow.sortingOrder = bombOverlayRenderer.sortingOrder + 1;

            glow.transform.localRotation = Quaternion.identity;
            glow.sprite = bombFuseGlowSprite;
            glow.drawMode = SpriteDrawMode.Simple;
            glow.flipX = false;
            glow.flipY = false;
            glow.sharedMaterial = fallbackPresentationMaterial;
            glow.SetPropertyBlock(null);
            glow.sortingLayerID = bombOverlayRenderer.sortingLayerID;
            Color initialColor = tweenConfig.BombUrgencyFuseGlowColor;
            initialColor.a *= .25f;
            glow.color = initialColor;
            glow.enabled = true;

            bombFuseGlowRenderer = glow;
            bombFuseGlowRestingScale = glow.transform.localScale;
        }

        private void ReturnBombFuseGlowSlot()
        {
            if (bombFuseGlowRenderer == null)
                return;

            DOTween.Kill(bombFuseGlowRenderer);
            DOTween.Kill(bombFuseGlowRenderer.transform);
            bombFuseGlowRenderer.SetPropertyBlock(null);
            ResetWholePieceRenderer(bombFuseGlowRenderer);
            bombFuseGlowRenderer = null;
            bombFuseGlowRestingScale = Vector3.one;
        }

        private void PlayBombCounterPunch(TextMeshPro counterText, TweenConfig tweenConfig)
        {
            bombCounterPunchTween?.Kill();
            counterText.transform.localScale = Vector3.one;
            if (tweenConfig.BombUrgencyCounterPunchScale <= 0f)
                return;

            bombCounterPunchTween = counterText.transform
                .DOPunchScale(
                    Vector3.one * tweenConfig.BombUrgencyCounterPunchScale,
                    tweenConfig.BombUrgencyCounterPunchDuration,
                    1,
                    0f)
                .SetLink(counterText.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        private float GetBombUrgencyPulseProgress() => bombUrgencyPulseProgress;
        private float GetBombFuseGlowProgress() => bombFuseGlowProgress;

        private void ApplyBombUrgencyPulse(float progress)
        {
            bombUrgencyPulseProgress = progress;
            if (bombUrgencyConfig == null)
                return;

            if (bombOverlayRenderer != null && bombOverlayRenderer.enabled)
            {
                bombOverlayRenderer.color = Color.white;
                float scaleMult = Mathf.Lerp(1f, bombUrgencyConfig.BombUrgencyOverlayScaleMultiplier, progress);
                bombOverlayRenderer.transform.localScale = bombOverlayRestingScale * scaleMult;
            }

            float blockTint = bombUrgencyConfig.BombUrgencyBlockTintStrength;
            if (blockTint > 0f && !IsFrozen)
                ApplyBombUrgencyBlockTint(progress * blockTint);
        }

        private void ApplyBombUrgencyBlockTint(float amount)
        {
            if (bombUrgencyConfig == null)
                return;

            Color restingColor = PresentationMaterial != null ? Color.white : VisualColor;
            Color tinted = Color.Lerp(restingColor, bombUrgencyConfig.BombUrgencyPulseColor, amount);
            if (wholePieceRenderer != null && wholePieceRenderer.enabled)
            {
                wholePieceRenderer.color = tinted;
                return;
            }

            if (joinedPieceRenderers.Count > 0)
            {
                for (int index = 0; index < joinedPieceRenderers.Count; index++)
                {
                    SpriteRenderer r = joinedPieceRenderers[index];
                    if (r != null && r.enabled)
                        r.color = tinted;
                }
                return;
            }

            if (collisionCellVisuals != null)
            {
                for (int index = 0; index < collisionCellVisuals.Count; index++)
                {
                    SpriteRenderer r = collisionCellVisuals[index];
                    if (r != null && r.enabled)
                        r.color = tinted;
                }
            }
        }

        private void RestoreBombBlockColors()
        {
            Color restingColor = PresentationMaterial != null ? Color.white : VisualColor;
            if (wholePieceRenderer != null && wholePieceRenderer.enabled)
                wholePieceRenderer.color = IsFrozen ? Color.white : restingColor;

            for (int index = 0; index < joinedPieceRenderers.Count; index++)
            {
                SpriteRenderer r = joinedPieceRenderers[index];
                if (r != null && r.enabled)
                    r.color = restingColor;
            }

            if (collisionCellVisuals != null)
            {
                for (int index = 0; index < collisionCellVisuals.Count; index++)
                {
                    SpriteRenderer r = collisionCellVisuals[index];
                    if (r != null && r.enabled)
                        r.color = restingColor;
                }
            }
        }

        private void ApplyBombFuseGlow(float progress)
        {
            bombFuseGlowProgress = progress;
            if (bombUrgencyConfig == null || bombFuseGlowRenderer == null || !bombFuseGlowRenderer.enabled)
                return;

            Color glowColor = bombUrgencyConfig.BombUrgencyFuseGlowColor;
            glowColor.a *= Mathf.Lerp(.25f, 1f, progress);
            bombFuseGlowRenderer.color = glowColor;
            float scaleMult = Mathf.Lerp(1f, bombUrgencyConfig.BombUrgencyFuseGlowScaleMultiplier, progress);
            bombFuseGlowRenderer.transform.localScale = bombFuseGlowRestingScale * scaleMult;
        }

        private void PlayIceCrackFeedback()
        {
            GetIceEffectPresentation(out Vector3 position, out int sortingLayerId, out int sortingOrder);
            iceParticleVfxHandle?.PlayCrack(position, sortingLayerId, sortingOrder);
        }

        private void PlayIceReleaseAnimation()
        {
            iceReleaseAnimating = true;
            GetIceEffectPresentation(out Vector3 position, out int sortingLayerId, out int sortingOrder);
            iceParticleVfxHandle?.PlayBreak(position, sortingLayerId, sortingOrder);
            TweenConfig tweenConfig = GridFallView != null ? GridFallView.Config : null;
            if (tweenConfig == null)
            {
                ClearIceVisuals();
                return;
            }

            Sequence release = DOTween.Sequence();
            bool hasIce = false;
            for (int index = 0; index < iceRenderers.Count; index++)
            {
                SpriteRenderer renderer = iceRenderers[index];
                if (renderer == null || !renderer.enabled)
                    continue;

                hasIce = true;
                DOTween.Kill(renderer);
                release.Join(renderer.DOFade(0f, tweenConfig.IceReleaseDuration));
            }

            if (!hasIce)
            {
                ClearIceVisuals();
                return;
            }

            release.OnComplete(ClearIceVisuals)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        /// <summary>
        /// Dedicated ice atlas art uses the reserved whole-piece renderer,
        /// while generic ice uses temporary overlay slots. Before switching a
        /// frozen piece back to its normal brick sprite, copy that dedicated
        /// art into an available pooled overlay slot so it can fade and emit
        /// the same break particle feedback as every other ice block.
        /// </summary>
        private void CaptureWholePieceIceReleaseLayer()
        {
            if (wholePieceRenderer == null || wholePieceIceSprite == null ||
                !wholePieceRenderer.enabled || wholePieceRenderer.sprite != wholePieceIceSprite ||
                !TryGetAvailableIceSlot(out SpriteRenderer releaseRenderer))
                return;

            releaseRenderer.transform.SetParent(PresentationRoot, false);
            releaseRenderer.transform.localPosition = wholePieceRenderer.transform.localPosition;
            releaseRenderer.transform.localRotation = wholePieceRenderer.transform.localRotation;
            releaseRenderer.transform.localScale = wholePieceRenderer.transform.localScale;
            releaseRenderer.sprite = wholePieceRenderer.sprite;
            releaseRenderer.drawMode = wholePieceRenderer.drawMode;
            if (wholePieceRenderer.drawMode != SpriteDrawMode.Simple)
                releaseRenderer.size = wholePieceRenderer.size;
            releaseRenderer.color = wholePieceRenderer.color;
            releaseRenderer.sharedMaterial = wholePieceRenderer.sharedMaterial;
            releaseRenderer.flipX = wholePieceRenderer.flipX;
            releaseRenderer.sortingLayerID = wholePieceRenderer.sortingLayerID;
            releaseRenderer.sortingOrder = wholePieceRenderer.sortingOrder + 1;
            releaseRenderer.gameObject.name = "Ice Atlas Release";
            releaseRenderer.enabled = true;
            iceRenderers.Add(releaseRenderer);
        }

        private Vector3 GetIceEffectPosition()
        {
            Bounds combinedBounds = default;
            bool hasIceVisual = wholePieceRenderer != null &&
                                wholePieceIceSprite != null &&
                                wholePieceRenderer.enabled &&
                                wholePieceRenderer.sprite == wholePieceIceSprite;
            if (hasIceVisual)
                combinedBounds = wholePieceRenderer.bounds;

            for (int index = 0; index < iceRenderers.Count; index++)
            {
                SpriteRenderer visual = iceRenderers[index];
                if (visual == null || !visual.enabled)
                    continue;

                if (hasIceVisual)
                    combinedBounds.Encapsulate(visual.bounds);
                else
                {
                    combinedBounds = visual.bounds;
                    hasIceVisual = true;
                }
            }

            // Modular ice intentionally uses the four full-size brick cells
            // themselves so their sixteen stud details remain visible. Those
            // cells are also the correct bounds owner for crack/break VFX.
            if (!hasIceVisual && preferModularIcePresentation && collisionCellVisuals != null)
            {
                for (int index = 0; index < collisionCellVisuals.Count; index++)
                {
                    SpriteRenderer visual = collisionCellVisuals[index];
                    if (visual == null || !visual.enabled)
                        continue;

                    if (hasIceVisual)
                        combinedBounds.Encapsulate(visual.bounds);
                    else
                    {
                        combinedBounds = visual.bounds;
                        hasIceVisual = true;
                    }
                }
            }

            return hasIceVisual ? combinedBounds.center : transform.position;
        }

        private void GetIceEffectPresentation(
            out Vector3 position,
            out int sortingLayerId,
            out int sortingOrder)
        {
            position = GetIceEffectPosition();
            sortingLayerId = 0;
            sortingOrder = 1;

            if (wholePieceRenderer != null && wholePieceIceSprite != null &&
                wholePieceRenderer.enabled && wholePieceRenderer.sprite == wholePieceIceSprite)
            {
                sortingLayerId = wholePieceRenderer.sortingLayerID;
                sortingOrder = wholePieceRenderer.sortingOrder + 1;
            }

            for (int index = 0; index < iceRenderers.Count; index++)
            {
                SpriteRenderer renderer = iceRenderers[index];
                if (renderer == null || !renderer.enabled)
                    continue;

                sortingLayerId = renderer.sortingLayerID;
                sortingOrder = Mathf.Max(sortingOrder, renderer.sortingOrder + 1);
            }

            if (preferModularIcePresentation && collisionCellVisuals != null)
            {
                for (int index = 0; index < collisionCellVisuals.Count; index++)
                {
                    SpriteRenderer renderer = collisionCellVisuals[index];
                    if (renderer == null || !renderer.enabled)
                        continue;

                    sortingLayerId = renderer.sortingLayerID;
                    sortingOrder = Mathf.Max(sortingOrder, renderer.sortingOrder + 1);
                }
            }
        }

        private void ClearIceVisuals()
        {
            StopIceCounterPunch();
            iceReleaseAnimating = false;
            previousFrozenRemaining = -1;
            foreach (SpriteRenderer renderer in iceRenderers)
            {
                if (renderer == null)
                    continue;

                DOTween.Kill(renderer);
                DOTween.Kill(renderer.transform);
                renderer.enabled = false;
                // The atlas release layer may have copied a sliced draw mode.
                renderer.drawMode = SpriteDrawMode.Simple;
                renderer.transform.SetParent(iceSlotsRoot, false);
            }
            iceRenderers.Clear();

            if (iceCounterText != null &&
                (iceCounterText != bombCounterText || !IsBomb || IsBombDefused))
            {
                iceCounterText.enabled = false;
                iceCounterText.gameObject.SetActive(false);
            }

            if (!IsFrozen)
            {
                if (IsBomb && !IsBombDefused)
                    RefreshBombState();
                if (IsKey || IsKeyLocked)
                    RefreshKeyLockBadge();
                if (IsScissor || IsRopeLocked)
                    RefreshRopeScissorVisuals();
            }
        }

        private bool PlayBombDefusePresentation()
        {
            if (bombOverlayRenderer == null || !bombOverlayRenderer.enabled ||
                bombOverlayRenderer.sprite == null || bombDefuseSplitMaterial == null ||
                bombDefusePropertyBlock == null)
            {
                return false;
            }

            TweenConfig tweenConfig = GridFallView != null ? GridFallView.Config : null;
            if (tweenConfig == null || !TryGetAvailableIceSlot(out SpriteRenderer leftRenderer))
                return false;

            // Reserve the first pooled slot before acquiring the second so the
            // generic allocator cannot hand back the same renderer twice.
            bombDefuseLeftRenderer = leftRenderer;
            if (!TryGetAvailableIceSlot(out SpriteRenderer rightRenderer))
            {
                bombDefuseLeftRenderer = null;
                return false;
            }
            bombDefuseLeftRenderer = null;

            SpriteRenderer source = bombOverlayRenderer;
            Bounds spriteBounds = source.sprite.bounds;
            Vector2 spriteMinimum = spriteBounds.min;
            Vector2 spriteMaximum = spriteBounds.max;
            float splitX = spriteBounds.center.x;
            ConfigureBombFragmentRenderer(
                leftRenderer,
                source,
                spriteMinimum,
                new Vector2(splitX, spriteMaximum.y),
                "Bomb Defuse Left");
            ConfigureBombFragmentRenderer(
                rightRenderer,
                source,
                new Vector2(splitX, spriteMinimum.y),
                spriteMaximum,
                "Bomb Defuse Right");
            bombDefuseLeftRenderer = leftRenderer;
            bombDefuseRightRenderer = rightRenderer;
            SetBombFuseCordVisible(false);

            Vector3 leftStart = leftRenderer.transform.localPosition;
            Vector3 rightStart = rightRenderer.transform.localPosition;
            float duration = tweenConfig.BombDefuseSplitDuration;
            Sequence splitSequence = DOTween.Sequence()
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
            splitSequence.Append(leftRenderer.transform.DOLocalMoveX(
                leftStart.x - tweenConfig.BombDefuseHalfSeparation,
                duration).SetEase(tweenConfig.BombDefuseSplitEase));
            splitSequence.Join(rightRenderer.transform.DOLocalMoveX(
                rightStart.x + tweenConfig.BombDefuseHalfSeparation,
                duration).SetEase(tweenConfig.BombDefuseSplitEase));
            splitSequence.Append(DOVirtual.Float(
                0f,
                1f,
                tweenConfig.BombDefuseFadeDuration,
                SetBombDefuseFade)
                .SetEase(tweenConfig.BombDefuseFadeEase));
            splitSequence.OnComplete(ClearBombDefusePresentation);
            return true;
        }

        private void ConfigureBombFragmentRenderer(
            SpriteRenderer renderer,
            SpriteRenderer source,
            Vector2 clipMinimum,
            Vector2 clipMaximum,
            string rendererName)
        {
            renderer.transform.SetParent(PresentationRoot, false);
            renderer.transform.localPosition = source.transform.localPosition;
            renderer.transform.localRotation = source.transform.localRotation;
            renderer.transform.localScale = source.transform.localScale;
            renderer.gameObject.name = rendererName;
            renderer.sprite = source.sprite;
            renderer.color = source.color;
            renderer.sharedMaterial = bombDefuseSplitMaterial;
            renderer.sortingLayerID = source.sortingLayerID;
            renderer.sortingOrder = source.sortingOrder;
            renderer.enabled = true;

            ApplyBombFragmentProperties(renderer, 0f, clipMinimum, clipMaximum);
        }

        private void SetBombDefuseFade(float fade)
        {
            if (bombDefuseLeftRenderer != null)
                SetBombFragmentFade(bombDefuseLeftRenderer, fade);
            if (bombDefuseRightRenderer != null)
                SetBombFragmentFade(bombDefuseRightRenderer, fade);
        }

        private void SetBombFragmentFade(SpriteRenderer renderer, float fade)
        {
            renderer.GetPropertyBlock(bombDefusePropertyBlock);
            bombDefusePropertyBlock.SetFloat(BombDefuseFadeId, Mathf.Clamp01(fade));
            renderer.SetPropertyBlock(bombDefusePropertyBlock);
        }

        private void ApplyBombFragmentProperties(
            SpriteRenderer renderer,
            float fade,
            Vector2 clipMinimum,
            Vector2 clipMaximum)
        {
            bombDefusePropertyBlock.Clear();
            if (renderer.sprite != null && renderer.sprite.texture != null)
                bombDefusePropertyBlock.SetTexture(MainTexShaderId, renderer.sprite.texture);
            bombDefusePropertyBlock.SetFloat(BombDefuseFadeId, Mathf.Clamp01(fade));
            bombDefusePropertyBlock.SetVector(BombFragmentClipMinLocalId, clipMinimum);
            bombDefusePropertyBlock.SetVector(BombFragmentClipMaxLocalId, clipMaximum);
            renderer.SetPropertyBlock(bombDefusePropertyBlock);
        }

        private void ClearBombDefusePresentation()
        {
            ClearBombDefuseRenderer(ref bombDefuseLeftRenderer);
            ClearBombDefuseRenderer(ref bombDefuseRightRenderer);
        }

        private void ClearBombDefuseRenderer(ref SpriteRenderer renderer)
        {
            if (renderer == null)
                return;

            DOTween.Kill(renderer);
            DOTween.Kill(renderer.transform);
            renderer.enabled = false;
            renderer.sprite = null;
            renderer.color = Color.white;
            renderer.sharedMaterial = null;
            renderer.SetPropertyBlock(null);
            renderer.transform.SetParent(iceSlotsRoot, false);
            renderer = null;
        }

        private void ClearBombShredderFragments()
        {
            for (int index = 0; index < bombShredderFragmentRenderers.Count; index++)
            {
                SpriteRenderer renderer = bombShredderFragmentRenderers[index];
                if (renderer == null)
                    continue;

                DOTween.Kill(renderer);
                DOTween.Kill(renderer.transform);
                renderer.enabled = false;
                renderer.sprite = null;
                renderer.color = Color.white;
                renderer.sharedMaterial = null;
                renderer.SetPropertyBlock(null);
                renderer.transform.SetParent(iceSlotsRoot, false);
            }

            bombShredderFragmentRenderers.Clear();
        }

        public void ClearBombVisuals(bool preserveDefusePresentation = false)
        {
            StopBombUrgencyPresentation();
            bombOverlayRestingScale = Vector3.one;
            if (!preserveDefusePresentation)
                ClearBombDefusePresentation();
            ClearBombShredderFragments();

            previousBombRemaining = -1;
            lastAppliedBombBurnProgress = -1f;
            lastAppliedBombFuseBurningState = false;
            bombFuseCordBaseLocalPos = Vector3.zero;
            bombFuseCordLocalRotation = Quaternion.identity;
            bombFuseCordLocalScale = Vector3.one;
            if (bombFuseCordRenderer != null)
            {
                DOTween.Kill(bombFuseCordRenderer);
                bombFuseCordRenderer.enabled = false;
                bombFuseCordRenderer.sprite = null;
                bombFuseCordRenderer.color = Color.white;
                bombFuseCordRenderer.sharedMaterial = null;
                bombFuseCordRenderer.SetPropertyBlock(null);
                bombFuseCordRenderer.transform.SetParent(iceSlotsRoot, false);
                bombFuseCordRenderer = null;
            }
            if (bombOverlayRenderer != null)
            {
                DOTween.Kill(bombOverlayRenderer);
                bombOverlayRenderer.enabled = false;
                bombOverlayRenderer.sprite = null;
                bombOverlayRenderer.color = Color.white;
                bombOverlayRenderer.sharedMaterial = null;
                bombOverlayRenderer.SetPropertyBlock(null);
                bombOverlayRenderer.transform.SetParent(iceSlotsRoot, false);
                bombOverlayRenderer = null;
            }
            if (bombCounterText != null && (bombCounterText != iceCounterText || !IsFrozen))
            {
                bombCounterText.enabled = false;
                bombCounterText.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Frozen shapes without dedicated whole-piece ice art are drawn as
        /// one ice layer per cell (<see cref="BuildIceVisuals"/>).
        /// </summary>
        private bool UsesModularIcePresentation =>
            wholePieceIceSprite == null || preferModularIcePresentation;

        /// <summary>
        /// A configured ice overlay sprite is the complete frozen cell surface.
        /// The palette brick underneath would only leak its colour through the
        /// overlay's rounded corners, so it stays hidden until the ice thaws.
        /// </summary>
        private bool HidesBrickBeneathModularIce =>
            IsFrozen && iceOverlaySprite != null && UsesModularIcePresentation;

        private void RefreshWholePiecePresentation()
        {
            if (wholePieceRenderer == null || collisionCellVisuals == null ||
                collisionCellVisuals.Count == 0)
                return;

            if (HidesBrickBeneathModularIce)
            {
                for (int index = 0; index < joinedPieceRenderers.Count; index++)
                    ResetWholePieceRenderer(joinedPieceRenderers[index]);
                joinedPieceRenderers.Clear();
                wholePieceRenderer.enabled = false;
                SetModularCellPresentationVisible(false);
                RuntimePieceFactory.RefreshOutline(this);
                return;
            }

            bool useModularNormal = !IsFrozen && preferModularNormalPresentation;
            bool useModularIce = IsFrozen && preferModularIcePresentation;
            if (!IsFrozen && !useModularNormal && joinedPieceSegments.Count > 0)
            {
                RefreshJoinedPiecePresentation();
                RuntimePieceFactory.RefreshOutline(this);
                return;
            }

            for (int index = 0; index < joinedPieceRenderers.Count; index++)
                ResetWholePieceRenderer(joinedPieceRenderers[index]);
            joinedPieceRenderers.Clear();
            Sprite sprite = IsFrozen && wholePieceIceSprite != null && !useModularIce
                ? wholePieceIceSprite
                : wholePieceNormalSprite;
            if (useModularNormal || useModularIce)
                sprite = null;
            if (sprite == null)
            {
                wholePieceRenderer.enabled = false;
                SetModularCellPresentationVisible(true);
                RuntimePieceFactory.RefreshOutline(this);
                return;
            }

            GetModularPresentationBounds(out Vector2 center, out Vector2 size);
            if (sprite.bounds.size.x <= 0f || sprite.bounds.size.y <= 0f)
                return;

            wholePieceRenderer.transform.SetParent(PresentationRoot, false);
            wholePieceRenderer.transform.localPosition = center;
            bool swapsDimensions = wholePieceTransform.QuarterTurns % 2 != 0;
            wholePieceRenderer.transform.localRotation = Quaternion.Euler(
                0f,
                0f,
                wholePieceTransform.QuarterTurns * 90f);
            wholePieceRenderer.sprite = sprite;
            wholePieceRenderer.flipX = wholePieceTransform.FlipX;
            wholePieceRenderer.flipY = false;
            bool tileNormalSprite = sprite == wholePieceNormalSprite &&
                                    tileWholePieceNormalPresentation &&
                                    wholePieceTransform.QuarterTurns == 0 &&
                                    !wholePieceTransform.FlipX;
            if (tileNormalSprite)
            {
                float moduleScale = size.x >= size.y
                    ? size.y / sprite.bounds.size.y
                    : size.x / sprite.bounds.size.x;
                wholePieceRenderer.drawMode = SpriteDrawMode.Tiled;
                wholePieceRenderer.tileMode = SpriteTileMode.Continuous;
                wholePieceRenderer.transform.localScale = new Vector3(moduleScale, moduleScale, 1f);
                wholePieceRenderer.size = size / moduleScale;
            }
            else if (sprite == wholePieceIceSprite && IsSlicedSprite(sprite))
            {
                // A 9-sliced ice sprite (for example the 1x2 bar drawn on a
                // 1x3 or 1x4 piece) keeps its rim and corners at one-module
                // proportions and stretches only its interior.
                Vector2 localSize = swapsDimensions ? new Vector2(size.y, size.x) : size;
                float moduleScale = Mathf.Min(localSize.x, localSize.y) /
                                    Mathf.Min(sprite.bounds.size.x, sprite.bounds.size.y);
                wholePieceRenderer.drawMode = SpriteDrawMode.Sliced;
                wholePieceRenderer.transform.localScale = new Vector3(moduleScale, moduleScale, 1f);
                wholePieceRenderer.size = localSize / moduleScale;
            }
            else
            {
                wholePieceRenderer.drawMode = SpriteDrawMode.Simple;
                wholePieceRenderer.transform.localScale = new Vector3(
                    (swapsDimensions ? size.y : size.x) / sprite.bounds.size.x,
                    (swapsDimensions ? size.x : size.y) / sprite.bounds.size.y,
                    1f);
            }
            wholePieceRenderer.sharedMaterial = IsFrozen && wholePieceIceSprite != null
                ? icePresentationMaterial
                : GetNormalPresentationMaterial();
            // Palette materials own normal-brick colour. SpriteRenderer tint
            // remains white there so material colour is never multiplied a
            // second time. VisualColor is still retained for voxel flights,
            // shards, and legacy unmaterialed pieces.
            wholePieceRenderer.color = IsFrozen || PresentationMaterial != null
                ? Color.white
                : VisualColor;
            wholePieceRenderer.sortingOrder = 5;
            wholePieceRenderer.enabled = true;
            SetModularCellPresentationVisible(false);
            configuredShredderRenderers = new[] { wholePieceRenderer };
            RuntimePieceFactory.RefreshOutline(this);
        }

        private static bool IsSlicedSprite(Sprite sprite)
        {
            return sprite != null && sprite.border != Vector4.zero;
        }

        private void RefreshJoinedPiecePresentation()
        {
            if (joinedPieceSegments.Count > iceSlots.Count)
            {
                Debug.LogWarning(
                    $"[PuzzlePiece] Joined presentation needs {joinedPieceSegments.Count} slots, " +
                    $"but the prefab provides {iceSlots.Count}. Falling back to modular cells.",
                    this);
                SetModularCellPresentationVisible(true);
                configuredShredderRenderers = null;
                return;
            }

            GetModularPresentationBounds(out Vector2 center, out Vector2 totalSize);
            GetJoinedPresentationExtents(out int width, out int height);
            Vector2 unitSize = new Vector2(totalSize.x / width, totalSize.y / height);
            joinedPieceRenderers.Clear();
            for (int index = 0; index < joinedPieceSegments.Count; index++)
            {
                JoinedPieceSegment segment = joinedPieceSegments[index];
                SpriteRenderer renderer = iceSlots[index];
                if (renderer == null || segment.Sprite == null ||
                    segment.Sprite.bounds.size.x <= 0f || segment.Sprite.bounds.size.y <= 0f)
                    continue;

                Vector2 targetSize = Vector2.Scale(segment.Size, unitSize);
                renderer.transform.SetParent(PresentationRoot, false);
                renderer.transform.localPosition = center + Vector2.Scale(segment.Offset, unitSize);
                renderer.transform.localRotation = Quaternion.identity;
                renderer.sprite = segment.Sprite;
                renderer.flipX = false;
                renderer.flipY = false;
                if (segment.Tiled)
                {
                    float scale = targetSize.x >= targetSize.y
                        ? targetSize.y / segment.Sprite.bounds.size.y
                        : targetSize.x / segment.Sprite.bounds.size.x;
                    renderer.drawMode = SpriteDrawMode.Tiled;
                    renderer.tileMode = SpriteTileMode.Continuous;
                    renderer.transform.localScale = new Vector3(scale, scale, 1f);
                    renderer.size = targetSize / scale;
                }
                else
                {
                    renderer.drawMode = SpriteDrawMode.Simple;
                    renderer.transform.localScale = new Vector3(
                        targetSize.x / segment.Sprite.bounds.size.x,
                        targetSize.y / segment.Sprite.bounds.size.y,
                        1f);
                }

                renderer.sharedMaterial = GetNormalPresentationMaterial();
                renderer.color = PresentationMaterial != null ? Color.white : VisualColor;
                renderer.sortingOrder = 5 + index;
                renderer.enabled = true;
                joinedPieceRenderers.Add(renderer);
            }

            if (joinedPieceRenderers.Count == 0)
            {
                SetModularCellPresentationVisible(true);
                configuredShredderRenderers = null;
                return;
            }

            wholePieceRenderer = joinedPieceRenderers[0];
            SetModularCellPresentationVisible(false);
            configuredShredderRenderers = joinedPieceRenderers.ToArray();
        }

        private Material GetNormalPresentationMaterial()
        {
            return PresentationMaterial != null
                ? PresentationMaterial
                : fallbackPresentationMaterial;
        }

        private void GetJoinedPresentationExtents(out int width, out int height)
        {
            float minimumX = float.PositiveInfinity;
            float minimumY = float.PositiveInfinity;
            float maximumX = float.NegativeInfinity;
            float maximumY = float.NegativeInfinity;
            for (int index = 0; index < joinedPieceSegments.Count; index++)
            {
                JoinedPieceSegment segment = joinedPieceSegments[index];
                minimumX = Mathf.Min(minimumX, segment.Offset.x - segment.Size.x * .5f);
                minimumY = Mathf.Min(minimumY, segment.Offset.y - segment.Size.y * .5f);
                maximumX = Mathf.Max(maximumX, segment.Offset.x + segment.Size.x * .5f);
                maximumY = Mathf.Max(maximumY, segment.Offset.y + segment.Size.y * .5f);
            }

            width = Mathf.Max(1, Mathf.RoundToInt(maximumX - minimumX));
            height = Mathf.Max(1, Mathf.RoundToInt(maximumY - minimumY));
        }

        private void SetModularCellPresentationVisible(bool visible)
        {
            if (collisionCellVisuals == null)
                return;

            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer visual = collisionCellVisuals[index];
                if (visual != null)
                    visual.enabled = visible;
            }

            // Voxel shards are a separate pooled presentation path. Leaving
            // them enabled underneath a whole-piece sprite double-renders the
            // piece and produces the dense, pixelated patterns seen on partial
            // transparent artwork.
            for (int index = 0; index < configuredVoxelShards.Count; index++)
            {
                VoxelShard voxel = configuredVoxelShards[index];
                if (voxel != null)
                    voxel.Renderer.enabled = visible;
            }
        }

        /// <summary>
        /// Local-space anchor for the ice counter: the piece bounds centre when
        /// a full one-block footprint around it is covered by occupied cells,
        /// otherwise (concave shapes such as L) the occupied cell closest to
        /// the area-weighted shape centre.
        /// </summary>
        private Vector2 GetIceCounterLocalCenter()
        {
            GetModularPresentationBounds(out Vector2 boundsCenter, out _);

            Vector2 weightedSum = Vector2.zero;
            float totalArea = 0f;
            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer visual = collisionCellVisuals[index];
                if (visual == null || index >= fullCollisionCellSizes.Count)
                    continue;

                Vector2 size = fullCollisionCellSizes[index];
                Vector2 position = visual.transform.localPosition;
                float area = size.x * size.y;
                weightedSum += position * area;
                totalArea += area;
            }

            Vector2 targetFootprint = GetBombOverlayTargetSize();
            if (totalArea <= 0f || DoesLocalFootprintFitPiece(boundsCenter, targetFootprint))
                return boundsCenter;

            Vector2 shapeCenter = weightedSum / totalArea;
            Vector2 closest = boundsCenter;
            float closestDistance = float.PositiveInfinity;
            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer visual = collisionCellVisuals[index];
                if (visual == null || index >= fullCollisionCellSizes.Count)
                    continue;

                Vector2 position = visual.transform.localPosition;
                float distance = (position - shapeCenter).sqrMagnitude;
                bool isCloser = distance < closestDistance - .0001f;
                bool isTieBreakBetter =
                    Mathf.Abs(distance - closestDistance) <= .0001f &&
                    (position.y > closest.y + .0001f ||
                     (Mathf.Abs(position.y - closest.y) <= .0001f && position.x < closest.x));
                if (!isCloser && !isTieBreakBetter)
                    continue;

                closest = position;
                closestDistance = distance;
            }

            return closest;
        }

        private bool DoesLocalFootprintFitPiece(Vector2 localCenter, Vector2 footprintSize)
        {
            const float edgeInset = .001f;
            Vector2 half = footprintSize * .5f;
            float dx = Mathf.Max(0f, half.x - edgeInset);
            float dy = Mathf.Max(0f, half.y - edgeInset);

            return IsLocalPointInsidePieceCell(localCenter) &&
                   IsLocalPointInsidePieceCell(localCenter + new Vector2(-dx, -dy)) &&
                   IsLocalPointInsidePieceCell(localCenter + new Vector2(-dx, dy)) &&
                   IsLocalPointInsidePieceCell(localCenter + new Vector2(dx, -dy)) &&
                   IsLocalPointInsidePieceCell(localCenter + new Vector2(dx, dy));
        }

        private bool IsLocalPointInsidePieceCell(Vector2 localPoint)
        {
            const float seamTolerance = .01f;
            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer visual = collisionCellVisuals[index];
                if (visual == null || index >= fullCollisionCellSizes.Count)
                    continue;

                Vector2 position = visual.transform.localPosition;
                Vector2 half = fullCollisionCellSizes[index] * .5f + new Vector2(seamTolerance, seamTolerance);
                if (localPoint.x >= position.x - half.x && localPoint.x <= position.x + half.x &&
                    localPoint.y >= position.y - half.y && localPoint.y <= position.y + half.y)
                    return true;
            }

            return false;
        }

        private void GetModularPresentationBounds(out Vector2 center, out Vector2 size)
        {
            Vector2 minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int index = 0; index < collisionCellVisuals.Count; index++)
            {
                SpriteRenderer visual = collisionCellVisuals[index];
                if (visual == null || index >= fullCollisionCellSizes.Count)
                    continue;

                Vector2 halfSize = fullCollisionCellSizes[index] * .5f;
                Vector2 position = visual.transform.localPosition;
                minimum = Vector2.Min(minimum, position - halfSize);
                maximum = Vector2.Max(maximum, position + halfSize);
            }

            if (float.IsPositiveInfinity(minimum.x))
            {
                center = Vector2.zero;
                size = Vector2.one;
                return;
            }

            center = (minimum + maximum) * .5f;
            size = maximum - minimum;
        }

        public float LowestColliderPoint()
        {
            if (compositeCollider != null && compositeCollider.enabled)
                return compositeCollider.bounds.min.y;

            if (solidColliders == null)
                CacheSolidColliders();

            float lowest = transform.position.y;
            bool found = false;
            foreach (Collider2D collider in solidColliders)
            {
                if (collider == null || !collider.enabled || collider.isTrigger)
                    continue;

                lowest = found ? Mathf.Min(lowest, collider.bounds.min.y) : collider.bounds.min.y;
                found = true;
            }

            return lowest;
        }

        private void CacheSolidColliders(bool captureDefaultMaterials = false)
        {
            solidColliders = GetComponentsInChildren<Collider2D>();
            if (!captureDefaultMaterials)
                return;

            defaultSolidColliderMaterials = new PhysicsMaterial2D[solidColliders.Length];
            defaultSolidColliderLayers = new int[solidColliders.Length];
            for (int index = 0; index < solidColliders.Length; index++)
            {
                defaultSolidColliderMaterials[index] = solidColliders[index] != null
                    ? solidColliders[index].sharedMaterial
                    : null;
                defaultSolidColliderLayers[index] = solidColliders[index] != null
                    ? solidColliders[index].gameObject.layer
                    : defaultPhysicsLayer;
            }
        }

        private void ApplyPhysicsLayer(int layer)
        {
            if (!ShredderPhysicsLayers.IsAvailable || layer < 0)
                return;

            gameObject.layer = layer;
            if (solidColliders == null)
                return;

            for (int index = 0; index < solidColliders.Length; index++)
            {
                if (solidColliders[index] != null)
                    solidColliders[index].gameObject.layer = layer;
            }
        }

        private void RestoreDefaultPhysicsLayers()
        {
            gameObject.layer = defaultPhysicsLayer;
            if (solidColliders == null)
                return;

            for (int index = 0; index < solidColliders.Length; index++)
            {
                Collider2D collider = solidColliders[index];
                if (collider == null)
                    continue;

                collider.gameObject.layer = defaultSolidColliderLayers != null &&
                                            index < defaultSolidColliderLayers.Length
                    ? defaultSolidColliderLayers[index]
                    : defaultPhysicsLayer;
            }
        }
    }
}
