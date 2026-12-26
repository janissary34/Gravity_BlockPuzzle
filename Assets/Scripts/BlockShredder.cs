using System;
using System.Collections.Generic;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle.Presentation.VFX;
using GravityPuzzle.Presentation.Views;
using Unity.Profiling;
using UnityEngine;

namespace GravityPuzzle
{
    /// <summary>
    /// Handles block shredding triggers, pre-fractured composite block voxelization,
    /// and pooled shard progress handoff to the level progress manager.
    /// </summary>
    [DefaultExecutionOrder(0)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public class BlockShredder : MonoBehaviour
    {
        private static readonly SpriteRenderer[] EmptyRenderers = new SpriteRenderer[0];
        private static readonly WaitForFixedUpdate FeedPhysicsStep = new WaitForFixedUpdate();
        private const float FeedCeilingOverlapEpsilon = 0.05f;
        private const float FeedCeilingSeamEpsilon = 0.01f;
        private const float OffBoardBoardOverlapX = 0.02f;
        private const float OffBoardBoardOverlapY = 0.001f;
        // Small excess above (dist / dt) guarantees crossing seamY on the final physics step
        // while keeping AlignShreddingFootprintToCutter snap-up negligible (~0.005u).
        private const float CutterSeamOvershootSpeedMargin = 0.25f;
        private const float FreefallLateralDriftEpsilon = 0.0005f;
        // Feed steps a member can lag its fed partner by when the cutter takes it.
        private const float MaxPartnerAlignSteps = 3f;

        private struct ActiveFeedEntry
        {
            public PuzzlePiece Piece;
            public float ClippingSeamY;
            public float FeedSpeed;
        }

        private readonly List<ActiveFeedEntry> activeFeedPieces = new List<ActiveFeedEntry>();
        private const float BoardCellEdgeEpsilon = .01f;
        private readonly List<Bounds> ceilingFreefallCells = new List<Bounds>();
        private readonly List<Bounds> ceilingFeedCells = new List<Bounds>();
        private readonly List<Bounds> sortCellBoundsBuffer = new List<Bounds>();
        private readonly List<Bounds> queryOffBoardCellsBuffer = new List<Bounds>(32);
        private readonly List<ExitHandoff> sortedFreefallBuffer = new List<ExitHandoff>(16);
        private int[] topoCellStart = new int[16];
        private int[] topoCellCount = new int[16];
        private int[] topoInDegree = new int[16];
        private bool[] topoVisited = new bool[16];
        private bool[] topoEdges = new bool[256];
        private float maxActiveOffBoardTopY = float.NegativeInfinity;
        private long nextFreefallEntrySequence = 1L;

        [Header("Configuration")]
        [Tooltip("Authoring asset used for both this feed behaviour and runtime-created shredder wheels.")]
        [SerializeField] private ShredderConfig shredderConfig;

        [Header("Grinding Presentation")]
        [Tooltip("One shared world-space particle system that emits square debris along active cutter edges.")]
        [SerializeField] private ShredderDebrisParticleSystem debrisParticleSystem;
        [Tooltip("Dark gradient under the wheel row so pieces look like they sink into the shredder. Optional.")]
        [SerializeField] private ShredderMouthShadeView mouthShadeView;

        [Header("Audio")]
        [Tooltip("One-shot played when a shredded voxel is handed to the flying particle presentation.")]
        [SerializeField] private AudioClip particleShredClip;
        [Tooltip("Cached 2D source used exclusively for shredded-particle feedback.")]
        [SerializeField] private AudioSource particleShredAudioSource;
        [Tooltip("Minimum time between particle shred one-shots so a large piece cannot flood the audio mix.")]
        [Min(0f)] [SerializeField] private float particleShredSoundMinInterval = .08f;

        public static BlockShredder Instance { get; private set; }
        public ShredderConfig Config => shredderConfig;

        /// <summary>
        /// Fits the mouth shade to the level's wheel row: it fades in above the
        /// clipped feed edge and is fully dark down to the wheel centres.
        /// </summary>
        public void ShowMouthShade(float leftEdge, float rightEdge, float wheelTopY, float wheelCenterY)
        {
            if (mouthShadeView == null || shredderConfig == null)
                return;

            float mouthY = wheelTopY - shredderConfig.FeedMaskMouthInset;
            mouthShadeView.Show(
                leftEdge,
                rightEdge,
                mouthY + shredderConfig.MouthShadeHeightAboveMouth,
                wheelCenterY,
                shredderConfig.MouthShadeColor,
                shredderConfig.MouthShadeSortingOrder);
        }

        /// <summary>Breathing light on the wheels while a single piece is left on the board.</summary>
        public void SetFinalPieceInvite(bool active)
        {
            if (wheelHighlight == null)
            {
                if (!active || shredderConfig == null || shredderConfig.FinalPieceInviteWheelMaterial == null)
                    return;

                wheelHighlight = new ShredderWheelHighlight(gameObject, shredderConfig);
            }

            wheelHighlight.SetActive(active);
        }

        private static readonly Action<ShredderContactGlowView> returnContactGlowToPool = ShredderContactGlowPool.Return;

        private ShredderWheelHighlight wheelHighlight;

        private ShredderFeedWarmUp feedWarmUp;

        private ShredderFeedMask activeFeedMask;
        private int activeFeedCount;
        private float nextParticleShredSoundTime;
        private readonly List<ExitHandoff> activeFreefallPieces = new List<ExitHandoff>();
        private readonly OffBoardPartnerBonds partnerBonds = new OffBoardPartnerBonds();

        private sealed class ExitHandoff
        {
            public PuzzlePiece Piece;
            public ShredderCatchZone Zone;
            public float CachedLowestY;
            public long EntrySequence;
            // Map-exit X; open freefall is a straight vertical drop.
            public float EntryX;
            public bool LateralDriftReported;
        }
        private sealed class FeedScratchBuffers
        {
            public readonly List<VoxelShard> ShardList = new List<VoxelShard>(32);
            public readonly HashSet<Transform> ShardTransforms = new HashSet<Transform>();
            public readonly HashSet<VoxelShard> ProcessedShards = new HashSet<VoxelShard>();

            public void Clear()
            {
                ShardList.Clear();
                ShardTransforms.Clear();
                ProcessedShards.Clear();
            }
        }

        private sealed class VoxelShardYComparer : IComparer<VoxelShard>
        {
            public int Compare(VoxelShard a, VoxelShard b)
            {
                if (ReferenceEquals(a, b))
                    return 0;
                if (a == null)
                    return 1;
                if (b == null)
                    return -1;
                return a.transform.position.y.CompareTo(b.transform.position.y);
            }
        }

        private sealed class ExitHandoffYComparer : IComparer<ExitHandoff>
        {
            public int Compare(ExitHandoff a, ExitHandoff b)
            {
                if (ReferenceEquals(a, b))
                    return 0;
                if (a == null)
                    return 1;
                if (b == null)
                    return -1;
                if (ReferenceEquals(a.Piece, b.Piece))
                    return 0;
                if (a.Piece == null)
                    return 1;
                if (b.Piece == null)
                    return -1;
                int cmp = a.CachedLowestY.CompareTo(b.CachedLowestY);
                if (cmp != 0)
                    return cmp;
                cmp = a.EntrySequence.CompareTo(b.EntrySequence);
                return cmp != 0 ? cmp : a.Piece.SourcePieceId.CompareTo(b.Piece.SourcePieceId);
            }
        }

        private static readonly VoxelShardYComparer ShardYComparer = new VoxelShardYComparer();
        private static readonly ExitHandoffYComparer FreefallYComparer = new ExitHandoffYComparer();

        private readonly Stack<FeedScratchBuffers> feedScratchPool =
            new Stack<FeedScratchBuffers>(8);

        private readonly struct CutterContactSegment
        {
            public readonly float MinX;
            public readonly float MaxX;
            public readonly float Width;
            public readonly float CenterX;

            public CutterContactSegment(float minX, float maxX)
            {
                MinX = minX;
                MaxX = maxX;
                Width = Mathf.Max(0.05f, maxX - minX);
                CenterX = (minX + maxX) * 0.5f;
            }
        }

        private readonly CutterContactSegment[] activeSegmentsBuffer = new CutterContactSegment[16];
        private readonly Vector2[] rawContactBoundsBuffer = new Vector2[32];
        private readonly List<Bounds> cachedCellBoundsBuffer = new List<Bounds>(32);


        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[Shredder] Duplicate BlockShredder component was disabled. Assign exactly one authored shredder controller.", this);
                enabled = false;
                return;
            }
            Instance = this;
            if (particleShredAudioSource == null)
                particleShredAudioSource = GetComponent<AudioSource>();
            if (particleShredAudioSource != null)
                particleShredBaseVolume = particleShredAudioSource.volume;
            if (debrisParticleSystem != null && shredderConfig != null &&
                shredderConfig.EnableContactDebrisPresentation)
                debrisParticleSystem.Configure(shredderConfig);
            if (shredderConfig != null && shredderConfig.WheelPrefab != null)
                ShredderWheelPool.Configure(shredderConfig.WheelPrefab, transform, shredderConfig.WheelPoolCapacity);
            // Always reconfigure (also with a null prefab) so a stale pool from
            // a previous scene is never rented.
            Gameplay.Shredder.FrozenShredderOverlayPool.Configure(
                shredderConfig != null ? shredderConfig.FrozenShredderOverlayPrefab : null,
                transform,
                shredderConfig != null ? shredderConfig.FrozenShredderOverlayPoolCapacity : 0);
            if (shredderConfig != null && shredderConfig.CatchZonePrefab != null)
                ShredderCatchZonePool.Configure(
                    shredderConfig.CatchZonePrefab,
                    transform,
                    shredderConfig.CatchZonePoolCapacity);
            // OpenFreefall always needs its isolated collision layer.
            if (shredderConfig != null)
                ShredderPhysicsLayers.Configure();
            if (shredderConfig != null && shredderConfig.FeedMaskPrefab != null)
                ShredderFeedMaskPool.Configure(shredderConfig.FeedMaskPrefab, transform);
            if (shredderConfig != null && shredderConfig.ContactGlowPrefab != null)
                ShredderContactGlowPool.Configure(
                    shredderConfig.ContactGlowPrefab,
                    transform,
                    shredderConfig.ContactGlowPoolCapacity);
            PrewarmFeedScratchPool(4);
        }

        /// <summary>
        /// Draws the shredder's effects once behind the loading screen. The composition root
        /// calls it from Start, before the first frame of the level is drawn.
        /// </summary>
        /// <param name="bombFragmentMaterial">Null in a level without bombs.</param>
        public void WarmUpFeed(Material bombFragmentMaterial)
        {
            bool showsDebris = shredderConfig != null && shredderConfig.EnableContactDebrisPresentation;
            feedWarmUp = new ShredderFeedWarmUp(
                showsDebris ? debrisParticleSystem : null,
                bombFragmentMaterial,
                shredderConfig != null ? shredderConfig.FinalPieceInviteWheelMaterial : null);
            StartCoroutine(feedWarmUp.Run());
        }

        private void PrewarmFeedScratchPool(int count)
        {
            while (feedScratchPool.Count < count)
                feedScratchPool.Push(new FeedScratchBuffers());
        }

        private FeedScratchBuffers AcquireFeedScratchBuffers()
        {
            FeedScratchBuffers scratch = feedScratchPool.Count > 0
                ? feedScratchPool.Pop()
                : new FeedScratchBuffers();
            scratch.Clear();
            return scratch;
        }

        private void ReleaseFeedScratchBuffers(FeedScratchBuffers scratch)
        {
            if (scratch == null)
                return;

            scratch.Clear();
            feedScratchPool.Push(scratch);
        }

        private static readonly ProfilerMarker FixedUpdateMarker = new ProfilerMarker("Gravity.Shredder.FixedUpdate");

        private void FixedUpdate()
        {
            using (FixedUpdateMarker.Auto())
            {
                TickActiveFeeds();
                TickFreefallPieces();
            }
        }

        private void EnsureActiveFeedEntry(PuzzlePiece piece, float clippingSeamY, float feedSpeed)
        {
            if (piece == null)
                return;

            for (int i = 0; i < activeFeedPieces.Count; i++)
            {
                if (activeFeedPieces[i].Piece == piece)
                {
                    activeFeedPieces[i] = new ActiveFeedEntry
                    {
                        Piece = piece,
                        ClippingSeamY = clippingSeamY,
                        FeedSpeed = feedSpeed,
                    };
                    return;
                }
            }

            activeFeedPieces.Add(new ActiveFeedEntry
            {
                Piece = piece,
                ClippingSeamY = clippingSeamY,
                FeedSpeed = feedSpeed,
            });
        }

        private void TickActiveFeeds()
        {
            if (activeFeedPieces.Count == 0)
                return;

            float dt = Time.fixedDeltaTime;
            bool movedAny = false;
            for (int i = activeFeedPieces.Count - 1; i >= 0; i--)
            {
                ActiveFeedEntry entry = activeFeedPieces[i];
                PuzzlePiece piece = entry.Piece;
                if (piece == null ||
                    !piece.gameObject.activeInHierarchy ||
                    piece.PhysicsProfile != PiecePhysicsProfile.Shredding)
                {
                    activeFeedPieces.RemoveAt(i);
                    movedAny = true;
                    continue;
                }

                if (entry.FeedSpeed > 0f && dt > 0f)
                {
                    piece.MoveShreddingPresentation(entry.FeedSpeed * dt);
                    movedAny = true;
                }
            }

            if (movedAny)
                UpdateMaxActiveOffBoardTopY();
        }

        private float GetLowestCellY(PuzzlePiece piece)
        {
            if (piece == null)
                return float.PositiveInfinity;

            if (piece.TryGetActiveCellVerticalExtents(out float lowestCellY, out _))
                return lowestCellY;

            return piece.transform.position.y;
        }

        private void TickFreefallPieces()
        {
            for (int index = activeFreefallPieces.Count - 1; index >= 0; index--)
            {
                ExitHandoff freefall = activeFreefallPieces[index];
                if (freefall.Piece != null && freefall.Piece.IsInOpenFreefall)
                    continue;

                activeFreefallPieces.RemoveAt(index);
                // A piece that left freefall without reaching the cutter feed
                // must not keep a carried spring under its pooled transform.
                if (freefall.Piece != null &&
                    freefall.Piece.PhysicsProfile != PiecePhysicsProfile.Shredding)
                    PrototypeBoard.Active?.JointSpringPresenter?.FinishShredderSprings(freefall.Piece);
            }

            if (activeFreefallPieces.Count == 0)
            {
                if (maxActiveOffBoardTopY != float.NegativeInfinity)
                    UpdateMaxActiveOffBoardTopY();
                return;
            }

            // Dynamic freefall bodies use RigidbodyInterpolation2D.Interpolate, which
            // leaves Transform.position lagged/interpolated from the previous Update().
            // Sync Transform to Body.position before reading cell bounds so topological
            // sorting and ceiling clamping act on the authoritative physics pose.
            for (int index = 0; index < activeFreefallPieces.Count; index++)
            {
                PuzzlePiece freefallPiece = activeFreefallPieces[index].Piece;
                if (freefallPiece == null || !freefallPiece.IsInOpenFreefall || freefallPiece.Body == null)
                    continue;

                Vector2 bodyPos = freefallPiece.Body.position;
                Vector3 tfPos = freefallPiece.transform.position;
                if (!Mathf.Approximately(tfPos.x, bodyPos.x) || !Mathf.Approximately(tfPos.y, bodyPos.y))
                    freefallPiece.transform.position = new Vector3(bodyPos.x, bodyPos.y, tfPos.z);
            }

            SortActiveFreefallPiecesTopologically();
            JointSpringPresenter springPresenter = PrototypeBoard.Active?.JointSpringPresenter;

            for (int index = 0; index < activeFreefallPieces.Count; index++)
            {
                ExitHandoff freefall = activeFreefallPieces[index];
                if (freefall.Piece == null || !freefall.Piece.IsInOpenFreefall)
                    continue;

                KeepFreefallVertical(freefall);
                // A spring carried from map exit snaps once it reaches the cutter line.
                springPresenter?.UpdateShredderSprings(
                    freefall.Piece,
                    GetClippedSeamY(freefall.Zone),
                    shredderConfig);
                if (TryCaptureFreefallPieceAtCutter(freefall.Piece, freefall.Zone))
                {
                    activeFreefallPieces.RemoveAt(index);
                    index--;
                    continue;
                }

                LimitFreefallDescentAboveObstacles(freefall, index);
            }

            UpdateMaxActiveOffBoardTopY();
        }

        private void EnsureFreefallSortCapacity(int count)
        {
            if (topoCellStart.Length < count)
            {
                int next = Mathf.Max(count, topoCellStart.Length * 2);
                topoCellStart = new int[next];
                topoCellCount = new int[next];
                topoInDegree = new int[next];
                topoVisited = new bool[next];
            }

            int edgeCapacity = count * count;
            if (topoEdges.Length < edgeCapacity)
                topoEdges = new bool[Mathf.Max(edgeCapacity, topoEdges.Length * 2)];
        }

        private int CompareExitHandoffTieBreaker(ExitHandoff a, ExitHandoff b)
        {
            return FreefallYComparer.Compare(a, b);
        }

        /// <summary>
        /// Orders freefall bodies so every piece strictly below another in at least
        /// one shared X column executes first, preventing L-shaped overhangs or
        /// penetrated pieces from sorting ahead of their lower support.
        /// </summary>
        private void SortActiveFreefallPiecesTopologically()
        {
            int count = activeFreefallPieces.Count;
            if (count == 0)
                return;

            for (int i = 0; i < count; i++)
                activeFreefallPieces[i].CachedLowestY = GetLowestCellY(activeFreefallPieces[i].Piece);

            if (count == 1)
                return;

            EnsureFreefallSortCapacity(count);
            sortCellBoundsBuffer.Clear();
            for (int i = 0; i < count; i++)
            {
                topoCellStart[i] = sortCellBoundsBuffer.Count;
                PuzzlePiece p = activeFreefallPieces[i].Piece;
                if (p != null)
                {
                    p.GetActiveCellBounds(queryOffBoardCellsBuffer);
                    sortCellBoundsBuffer.AddRange(queryOffBoardCellsBuffer);
                }
                topoCellCount[i] = sortCellBoundsBuffer.Count - topoCellStart[i];
                topoInDegree[i] = 0;
                topoVisited[i] = false;
            }

            int edgeStride = count;
            Array.Clear(topoEdges, 0, count * edgeStride);

            for (int i = 0; i < count; i++)
            {
                int iStart = topoCellStart[i];
                int iCount = topoCellCount[i];
                for (int j = i + 1; j < count; j++)
                {
                    int jStart = topoCellStart[j];
                    int jCount = topoCellCount[j];
                    bool iBelowJ = false;
                    bool jBelowI = false;

                    for (int aIndex = 0; aIndex < iCount; aIndex++)
                    {
                        Bounds cellA = sortCellBoundsBuffer[iStart + aIndex];
                        for (int bIndex = 0; bIndex < jCount; bIndex++)
                        {
                            Bounds cellB = sortCellBoundsBuffer[jStart + bIndex];
                            float overlapX = Mathf.Min(cellA.max.x, cellB.max.x) - Mathf.Max(cellA.min.x, cellB.min.x);
                            if (overlapX <= FeedCeilingOverlapEpsilon)
                                continue;

                            float centerDeltaY = cellB.center.y - cellA.center.y;
                            if (centerDeltaY > OffBoardBoardOverlapY)
                                iBelowJ = true;
                            else if (centerDeltaY < -OffBoardBoardOverlapY)
                                jBelowI = true;
                        }
                    }

                    if (iBelowJ && !jBelowI)
                    {
                        topoEdges[i * edgeStride + j] = true;
                        topoInDegree[j]++;
                    }
                    else if (jBelowI && !iBelowJ)
                    {
                        topoEdges[j * edgeStride + i] = true;
                        topoInDegree[i]++;
                    }
                    else if (iBelowJ && jBelowI)
                    {
                        if (CompareExitHandoffTieBreaker(activeFreefallPieces[i], activeFreefallPieces[j]) <= 0)
                        {
                            topoEdges[i * edgeStride + j] = true;
                            topoInDegree[j]++;
                        }
                        else
                        {
                            topoEdges[j * edgeStride + i] = true;
                            topoInDegree[i]++;
                        }
                    }
                }
            }

            sortedFreefallBuffer.Clear();
            for (int step = 0; step < count; step++)
            {
                int bestIndex = -1;
                for (int i = 0; i < count; i++)
                {
                    if (topoVisited[i] || topoInDegree[i] != 0)
                        continue;
                    if (bestIndex < 0 || CompareExitHandoffTieBreaker(activeFreefallPieces[i], activeFreefallPieces[bestIndex]) < 0)
                        bestIndex = i;
                }

                if (bestIndex < 0)
                {
                    for (int i = 0; i < count; i++)
                    {
                        if (topoVisited[i])
                            continue;
                        if (bestIndex < 0 || CompareExitHandoffTieBreaker(activeFreefallPieces[i], activeFreefallPieces[bestIndex]) < 0)
                            bestIndex = i;
                    }
                }

                topoVisited[bestIndex] = true;
                sortedFreefallBuffer.Add(activeFreefallPieces[bestIndex]);
                int rowOffset = bestIndex * edgeStride;
                for (int j = 0; j < count; j++)
                {
                    if (!topoVisited[j] && topoEdges[rowOffset + j])
                        topoInDegree[j]--;
                }
            }

            activeFreefallPieces.Clear();
            activeFreefallPieces.AddRange(sortedFreefallBuffer);
        }

        /// <summary>
        /// Open freefall must stay on its map-exit column with no tilt. The
        /// profile already freezes X/rotation; this restores that pose if any
        /// other writer moved the body or transform, and reports it once.
        /// </summary>
        private static void KeepFreefallVertical(ExitHandoff freefall)
        {
            PuzzlePiece piece = freefall.Piece;
            Rigidbody2D body = piece.Body;
            Transform pieceTransform = piece.transform;
            bool bodyDrifted = body != null &&
                               (Mathf.Abs(body.position.x - freefall.EntryX) > FreefallLateralDriftEpsilon ||
                                !Mathf.Approximately(body.rotation, 0f));
            bool transformDrifted =
                Mathf.Abs(pieceTransform.position.x - freefall.EntryX) > FreefallLateralDriftEpsilon ||
                pieceTransform.rotation != Quaternion.identity;
            if (!bodyDrifted && !transformDrifted)
                return;

            if (!freefall.LateralDriftReported)
            {
                freefall.LateralDriftReported = true;
                Debug.LogWarning(
                    $"[ShredderFreefall] Piece {piece.SourcePieceId} drifted off its vertical freefall " +
                    $"(entryX={freefall.EntryX:F3}, bodyX={(body != null ? body.position.x : float.NaN):F3}, " +
                    $"transformX={pieceTransform.position.x:F3}, bodyRot={(body != null ? body.rotation : 0f):F2}). Restoring.",
                    piece);
            }

            if (body != null)
            {
                body.position = new Vector2(freefall.EntryX, body.position.y);
                body.rotation = 0f;
                body.angularVelocity = 0f;
            }

            Vector3 position = pieceTransform.position;
            pieceTransform.SetPositionAndRotation(
                new Vector3(freefall.EntryX, position.y, position.z),
                Quaternion.identity);
        }

        private float GetClippedSeamY(ShredderCatchZone zone)
        {
            float ratio = shredderConfig != null ? Mathf.Clamp(shredderConfig.GearClippingRatio, 0.1f, 0.9f) : 0.45f;
            float wheelRadius = zone.WheelRadius > 0f ? zone.WheelRadius : 0.4f;
            return zone.ShredY - wheelRadius * ratio;
        }

        private void LimitFreefallDescentAboveObstacles(ExitHandoff freefall, int freefallIndex)
        {
            PuzzlePiece piece = freefall.Piece;
            ShredderCatchZone zone = freefall.Zone;
            Rigidbody2D body = piece.Body;
            if (body == null || zone == null || shredderConfig == null)
                return;

            // Accelerate from the current descent speed toward terminal speed.
            float currentDescentSpeed = Mathf.Max(shredderConfig.PhysicsFreefallEntrySpeed, -body.velocity.y);
            float targetFreefallSpeed = Mathf.Min(
                shredderConfig.PhysicsFreefallMaxSpeed,
                currentDescentSpeed + shredderConfig.PhysicsFreefallAcceleration * Time.fixedDeltaTime);

            float seamY = GetClippedSeamY(zone);
            piece.GetActiveCellBounds(ceilingFreefallCells);
            float lowestCellY = float.PositiveInfinity;
            for (int i = 0; i < ceilingFreefallCells.Count; i++)
                lowestCellY = Mathf.Min(lowestCellY, ceilingFreefallCells[i].min.y);

            float minGap = float.PositiveInfinity;
            float targetFeedSpeed = shredderConfig.FeedSpeed > 0f ? shredderConfig.FeedSpeed : 3.8f;
            float closestObstacleSpeed = targetFeedSpeed;
            float dt = Time.fixedDeltaTime;

            // 1. Check active feeding pieces currently being shredded
            for (int i = activeFeedPieces.Count - 1; i >= 0; i--)
            {
                ActiveFeedEntry feedEntry = activeFeedPieces[i];
                PuzzlePiece feed = feedEntry.Piece;
                if (feed == null || feed.PhysicsProfile != PiecePhysicsProfile.Shredding)
                {
                    activeFeedPieces.RemoveAt(i);
                    continue;
                }

                if (feed == piece)
                    continue;

                feed.GetActiveCellBounds(ceilingFeedCells);
                float drop = ComputeFeedCeilingDrop(ceilingFreefallCells, ceilingFeedCells, feedEntry.ClippingSeamY);
                if (drop < minGap)
                {
                    minGap = drop;
                    // TickActiveFeeds advances active Shredding feeds before Physics2D steps
                    // freefall bodies, so followers may close at most minGap on this tick.
                    closestObstacleSpeed = 0f;
                }
            }

            // 2. Check other freefall pieces that precede this piece in topological order
            for (int i = 0; i < freefallIndex; i++)
            {
                PuzzlePiece other = activeFreefallPieces[i].Piece;
                if (other == null || other == piece || !other.IsInOpenFreefall)
                    continue;

                other.GetActiveCellBounds(ceilingFeedCells);
                float drop = ComputeFeedCeilingDrop(ceilingFreefallCells, ceilingFeedCells, float.NegativeInfinity);
                if (drop < minGap)
                {
                    minGap = drop;
                    closestObstacleSpeed = other.Body != null ? Mathf.Max(targetFeedSpeed, -other.Body.velocity.y) : targetFeedSpeed;
                }
            }

            float desiredSpeed = targetFreefallSpeed;
            if (!float.IsPositiveInfinity(minGap))
            {
                // Resolve penetration by lifting the body, but never into a board cell
                // above it (Level 25: a block dropped under an obstacle bar onto a
                // queued body). What cannot be lifted waits in place until the lower
                // body has moved away.
                if (minGap < 0f)
                {
                    float lift = Mathf.Min(-minGap, GetMaxLiftBelowBoardCeiling(ceilingFreefallCells));
                    if (lift > 0f)
                    {
                        Vector2 newPos = new Vector2(body.position.x, body.position.y + lift);
                        body.position = newPos;
                        piece.transform.position = new Vector3(newPos.x, newPos.y, piece.transform.position.z);
                        lowestCellY += lift;
                        minGap += lift;
                    }

                    if (minGap < 0f)
                    {
                        body.velocity = Vector2.zero;
                        body.angularVelocity = 0f;
                        return;
                    }

                    minGap = 0f;
                }

                // Descend matching the obstacle's speed when resting on it; never clamp to 0 (which causes mid-air hanging)
                float maxAllowedSpeed = Mathf.Max(closestObstacleSpeed, minGap / dt);
                desiredSpeed = Mathf.Min(desiredSpeed, maxAllowedSpeed);
            }

            // Softly cap unobstructed final approach to the cutter seam so a fast freefall body
            // does not overshoot by 0.5u and jump upward in AlignShreddingFootprintToCutter into a follower.
            if (lowestCellY > seamY && lowestCellY != float.PositiveInfinity)
            {
                float distanceToSeam = lowestCellY - seamY;
                float seamArrivalSpeed = distanceToSeam / dt + CutterSeamOvershootSpeedMargin;
                if (desiredSpeed > seamArrivalSpeed)
                    desiredSpeed = Mathf.Max(targetFeedSpeed, seamArrivalSpeed);
            }

            desiredSpeed = LimitSpeedToJoinedPartners(piece, freefallIndex, desiredSpeed);
            body.velocity = new Vector2(0f, -desiredSpeed);
            body.angularVelocity = 0f;
        }

        // Presentation only: a former combined partner never overtakes the member it was joined to.
        private float LimitSpeedToJoinedPartners(PuzzlePiece piece, int freefallIndex, float desiredSpeed)
        {
            for (int index = 0; index < partnerBonds.Count; index++)
            {
                if (!partnerBonds.TryGetJoinedY(index, piece, out PuzzlePiece other, out float joinedY))
                    continue;

                // A fed body already moved this step; a falling one moves after its velocity is set,
                // so only those that come before this piece in the order can be followed.
                float otherSpeed = 0f;
                if (other.PhysicsProfile != PiecePhysicsProfile.Shredding)
                {
                    if (!IsFreefallBefore(other, freefallIndex) || other.Body == null)
                        continue;

                    otherSpeed = -other.Body.velocity.y;
                }

                float distanceToJoined = piece.transform.position.y - joinedY;
                desiredSpeed = Mathf.Min(
                    desiredSpeed,
                    Mathf.Max(0f, otherSpeed + distanceToJoined / Time.fixedDeltaTime));
            }

            return desiredSpeed;
        }

        // Presentation only: the seam alignment lifts a captured member by its last fall step.
        // Joined to one already being fed, it keeps its distance to that one instead.
        private void AlignToFedPartner(PuzzlePiece piece, float feedSpeed)
        {
            float maxCorrection = feedSpeed * Time.fixedDeltaTime * MaxPartnerAlignSteps;
            for (int index = 0; index < partnerBonds.Count; index++)
            {
                if (!partnerBonds.TryGetJoinedY(index, piece, out PuzzlePiece other, out float joinedY) ||
                    other.PhysicsProfile != PiecePhysicsProfile.Shredding)
                {
                    continue;
                }

                float distanceToJoined = piece.transform.position.y - joinedY;
                if (distanceToJoined <= 0f || distanceToJoined > maxCorrection)
                    continue;

                piece.MoveShreddingPresentation(distanceToJoined);
                return;
            }
        }

        private bool IsFreefallBefore(PuzzlePiece piece, int freefallIndex)
        {
            for (int index = 0; index < freefallIndex; index++)
            {
                if (activeFreefallPieces[index].Piece == piece)
                    return piece.IsInOpenFreefall;
            }

            return false;
        }

        /// <summary>
        /// Presentation only: keeps two members of a combined block together below the board
        /// after the map exit broke their joint.
        /// </summary>
        public void KeepPartnersTogether(PuzzlePiece leader, PuzzlePiece partner, Vector2 partnerOffset)
        {
            partnerBonds.Add(leader, partner, partnerOffset);
        }

        /// <summary>
        /// Presentation-only: how far an off-board body with these cell bounds may
        /// rise before its top meets a non-empty committed board cell in its columns.
        /// </summary>
        private static float GetMaxLiftBelowBoardCeiling(IReadOnlyList<Bounds> cells)
        {
            GravityBoardGrid grid = PrototypeBoard.Active != null && PrototypeBoard.Active.BoardSnapshot != null
                ? PrototypeBoard.Active.BoardSnapshot.Grid
                : null;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (grid == null || level == null || cells.Count == 0)
                return float.PositiveInfinity;

            float topY = float.NegativeInfinity;
            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            for (int index = 0; index < cells.Count; index++)
            {
                Bounds cell = cells[index];
                topY = Mathf.Max(topY, cell.max.y);
                minX = Mathf.Min(minX, cell.min.x);
                maxX = Mathf.Max(maxX, cell.max.x);
            }

            int subdivisions = Mathf.Max(1, level.subdivisions);
            float boardLeft = -level.boardColumns * .5f;
            float boardBottom = -level.boardRows * .5f;
            float fineCellSize = 1f / subdivisions;
            int firstColumn = Mathf.Max(0, Mathf.FloorToInt((minX - boardLeft) * subdivisions + BoardCellEdgeEpsilon));
            int lastColumn = Mathf.Min(grid.Columns - 1, Mathf.CeilToInt((maxX - boardLeft) * subdivisions - BoardCellEdgeEpsilon) - 1);
            int firstRow = Mathf.Max(0, Mathf.CeilToInt((topY - boardBottom) * subdivisions - BoardCellEdgeEpsilon));

            float maxLift = float.PositiveInfinity;
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                for (int row = firstRow; row < grid.Rows; row++)
                {
                    if (grid.GetCellState(new GridCoordinate(column, row)) == GridCellState.Empty)
                        continue;

                    maxLift = Mathf.Min(maxLift, boardBottom + row * fineCellSize - topY);
                    break;
                }
            }

            return Mathf.Max(0f, maxLift);
        }

        /// <summary>
        /// Calculates the maximum vertical drop before contacting any active feeding cells.
        /// Returns float.PositiveInfinity if there is no obstacle above the seam in shared columns.
        /// </summary>
        public static float ComputeFeedCeilingDrop(
            IReadOnlyList<Bounds> freefallCells,
            IReadOnlyList<Bounds> feedCells,
            float seamY)
        {
            float allowedDrop = float.PositiveInfinity;
            for (int a = 0; a < feedCells.Count; a++)
            {
                Bounds under = feedCells[a];
                if (under.max.y <= seamY + FeedCeilingSeamEpsilon)
                    continue;

                for (int b = 0; b < freefallCells.Count; b++)
                {
                    Bounds above = freefallCells[b];
                    if (above.max.y <= under.min.y)
                        continue;

                    float overlap = Mathf.Min(above.max.x, under.max.x) - Mathf.Max(above.min.x, under.min.x);
                    if (overlap <= FeedCeilingOverlapEpsilon)
                        continue;

                    allowedDrop = Mathf.Min(allowedDrop, above.min.y - under.max.y);
                }
            }

            return allowedDrop;
        }

        /// <summary>
        /// The map-exit freefall route never joins the legacy island queue.
        /// It remains Dynamic until the lowest occupied cell crosses the same
        /// seam hidden by the teeth, then starts only the established shred
        /// presentation.  Grid ownership was released at the handoff line.
        /// </summary>
        private bool TryCaptureFreefallPieceAtCutter(
            PuzzlePiece piece,
            ShredderCatchZone zone)
        {
            if (piece == null || zone == null || shredderConfig == null ||
                !zone.ContainsFreefallCutterFootprint(piece, shredderConfig.GearClippingRatio) ||
                !piece.TryGetActiveCellVerticalExtents(out _, out _))
            {
                return false;
            }

            if (!piece.TryBeginOffBoardFreefallShredding(wakeGravity: false))
            {
                Debug.LogError(
                    "[ShredderFreefall] Cutter capture rejected an off-board handoff piece.",
                    piece);
                return false;
            }

            float cutterSeamY = zone.ShredY - zone.WheelRadius *
                Mathf.Clamp(shredderConfig.GearClippingRatio, 0.1f, 0.9f);
            if (!piece.AlignShreddingFootprintToCutter(cutterSeamY))
            {
                Debug.LogError(
                    "[ShredderFreefall] Could not align the freefall footprint to the cutter seam.",
                    piece);
                UpdateMaxActiveOffBoardTopY();
                PuzzleDragController.WakeUpGravity();
                return false;
            }

            // Joints already broke at map exit in the simulation core.
            float feedSpeed = shredderConfig.FeedSpeed > 0f ? shredderConfig.FeedSpeed : 3.8f;
            AlignToFedPartner(piece, feedSpeed);
            EnsureActiveFeedEntry(piece, cutterSeamY, feedSpeed);
            UpdateMaxActiveOffBoardTopY();
            PuzzleDragController.WakeUpGravity();

            // Cutter contact ends open physics ownership. The established
            // controlled feed then owns only presentation: row-by-row clipping,
            // tremor, debris and progress must not be bypassed for freefall.
            StartCoroutine(FeedPieceIntoShredder(piece, zone));
            return true;
        }

        private void OnEnable()
        {
            SoundFeedbackRuntime.SoundEnabledChanged += HandleSoundEnabledChanged;
            SoundFeedbackRuntime.SoundVolumeChanged += HandleSoundVolumeChanged;
            HandleSoundEnabledChanged(SoundFeedbackRuntime.IsSoundEnabled);
        }

        private void OnDisable()
        {
            SoundFeedbackRuntime.SoundEnabledChanged -= HandleSoundEnabledChanged;
            SoundFeedbackRuntime.SoundVolumeChanged -= HandleSoundVolumeChanged;
            if (particleShredAudioSource != null && particleShredAudioSource.isPlaying)
                particleShredAudioSource.Stop();
            activeShredSoundCount = 0;
            activeFeedPieces.Clear();
            activeFreefallPieces.Clear();
            partnerBonds.Clear();
            sortedFreefallBuffer.Clear();
            sortCellBoundsBuffer.Clear();
            queryOffBoardCellsBuffer.Clear();
            ceilingFreefallCells.Clear();
            ceilingFeedCells.Clear();
            maxActiveOffBoardTopY = float.NegativeInfinity;
        }

        private void OnDestroy()
        {
            SoundFeedbackRuntime.SoundEnabledChanged -= HandleSoundEnabledChanged;
            SoundFeedbackRuntime.SoundVolumeChanged -= HandleSoundVolumeChanged;
            if (particleShredAudioSource != null && particleShredAudioSource.isPlaying)
                particleShredAudioSource.Stop();
            activeShredSoundCount = 0;

            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// Starts visual off-board freefall presentation for a piece whose
        /// map exit was already committed by the simulation core. Presentation
        /// never changes grid occupancy or counters here.
        /// </summary>
        public bool BeginCommittedOpenFreefall(
            PuzzlePiece piece,
            ShredderCatchZone zone,
            float handoffSpeed)
        {
            if (piece == null || zone == null || shredderConfig == null || !piece.IsInOpenFreefall)
                return false;

            for (int index = 0; index < activeFreefallPieces.Count; index++)
            {
                if (activeFreefallPieces[index].Piece == piece)
                    return true;
            }

            piece.GridFallView?.Cancel();
            Physics2D.SyncTransforms();
            piece.ApplyLifecyclePhysicsProfile(PieceState.OpenFreefall, shredderConfig, handoffSpeed);
            activeFreefallPieces.Add(new ExitHandoff
            {
                Piece = piece,
                Zone = zone,
                EntrySequence = nextFreefallEntrySequence++,
                EntryX = piece.Body != null ? piece.Body.position.x : piece.transform.position.x,
            });

            SortActiveFreefallPiecesTopologically();
            for (int index = 0; index < activeFreefallPieces.Count; index++)
            {
                if (activeFreefallPieces[index].Piece == piece)
                {
                    LimitFreefallDescentAboveObstacles(activeFreefallPieces[index], index);
                    break;
                }
            }

            UpdateMaxActiveOffBoardTopY();
            return true;
        }

        /// <summary>
        /// Presentation-only query: how far above its committed cells
        /// <paramref name="model"/> must be shown to rest on the active off-board
        /// freefall and unclipped feed cells in its columns. Negative while there
        /// is still room below the committed cells. Measured column by column, so a
        /// piece hooked over a queued body is not lifted by its whole height.
        /// </summary>
        public bool TryGetLiftAboveOffBoard(
            GravityLevelDefinition level,
            PieceModel model,
            PuzzlePiece ignoredPiece,
            out float lift)
        {
            lift = float.NegativeInfinity;
            if (!HasActiveOffBoardPieces || level == null || model == null || model.LocalCells.Count == 0)
                return false;

            for (int i = 0; i < activeFeedPieces.Count; i++)
            {
                ActiveFeedEntry feedEntry = activeFeedPieces[i];
                PuzzlePiece feed = feedEntry.Piece;
                if (feed == null || feed == ignoredPiece || feed.PhysicsProfile != PiecePhysicsProfile.Shredding)
                    continue;

                lift = Mathf.Max(lift, GetLiftAboveBody(level, model, feed, feedEntry.ClippingSeamY + FeedCeilingSeamEpsilon));
            }

            for (int i = 0; i < activeFreefallPieces.Count; i++)
            {
                PuzzlePiece freefall = activeFreefallPieces[i].Piece;
                if (freefall == null || freefall == ignoredPiece || !freefall.IsInOpenFreefall)
                    continue;

                lift = Mathf.Max(lift, GetLiftAboveBody(level, model, freefall, float.NegativeInfinity));
            }

            return lift > float.NegativeInfinity;
        }

        // The map exit only admits a piece whose columns are clear down to the shredder, so
        // every committed cell sharing a column with an off-board body belongs above it.
        private float GetLiftAboveBody(
            GravityLevelDefinition level,
            PieceModel model,
            PuzzlePiece body,
            float hiddenBelowY)
        {
            float halfFineCell = 0.5f / Mathf.Max(1, level.subdivisions);
            float lift = float.NegativeInfinity;
            body.GetActiveCellBounds(queryOffBoardCellsBuffer);
            for (int cellIndex = 0; cellIndex < model.LocalCells.Count; cellIndex++)
            {
                Vector2 center = GravityLevelGridCoordinates.FineCellToWorld(level, model.GetWorldCell(cellIndex));
                float cellMinX = center.x - halfFineCell;
                float cellMaxX = center.x + halfFineCell;
                float cellMinY = center.y - halfFineCell;
                for (int c = 0; c < queryOffBoardCellsBuffer.Count; c++)
                {
                    Bounds under = queryOffBoardCellsBuffer[c];
                    if (under.max.y > hiddenBelowY &&
                        Mathf.Min(cellMaxX, under.max.x) - Mathf.Max(cellMinX, under.min.x) > OffBoardBoardOverlapX)
                    {
                        lift = Mathf.Max(lift, under.max.y - cellMinY);
                    }
                }
            }

            return lift;
        }

        public bool HasActiveOffBoardPieces => activeFreefallPieces.Count > 0 || activeFeedPieces.Count > 0;

        private void UpdateMaxActiveOffBoardTopY()
        {
            maxActiveOffBoardTopY = float.NegativeInfinity;

            for (int i = 0; i < activeFeedPieces.Count; i++)
            {
                ActiveFeedEntry feedEntry = activeFeedPieces[i];
                PuzzlePiece feed = feedEntry.Piece;
                if (feed == null || feed.PhysicsProfile != PiecePhysicsProfile.Shredding)
                    continue;

                float minRelevantMaxY = feedEntry.ClippingSeamY + FeedCeilingSeamEpsilon;
                feed.GetActiveCellBounds(queryOffBoardCellsBuffer);
                for (int c = 0; c < queryOffBoardCellsBuffer.Count; c++)
                {
                    Bounds under = queryOffBoardCellsBuffer[c];
                    if (under.max.y > minRelevantMaxY && under.max.y > maxActiveOffBoardTopY)
                        maxActiveOffBoardTopY = under.max.y;
                }
            }

            for (int i = 0; i < activeFreefallPieces.Count; i++)
            {
                PuzzlePiece freefall = activeFreefallPieces[i].Piece;
                if (freefall == null || !freefall.IsInOpenFreefall)
                    continue;

                freefall.GetActiveCellBounds(queryOffBoardCellsBuffer);
                for (int c = 0; c < queryOffBoardCellsBuffer.Count; c++)
                {
                    Bounds under = queryOffBoardCellsBuffer[c];
                    if (under.max.y > maxActiveOffBoardTopY)
                        maxActiveOffBoardTopY = under.max.y;
                }
            }
        }

        private void RemoveActiveFeedPiece(PuzzlePiece piece)
        {
            for (int i = activeFeedPieces.Count - 1; i >= 0; i--)
            {
                if (activeFeedPieces[i].Piece == piece)
                    activeFeedPieces.RemoveAt(i);
            }
        }


        private void AcquireFeedMask(float shredderY)
        {
            if (activeFeedMask == null && !ShredderFeedMaskPool.TryRent(out activeFeedMask))
            {
                Debug.LogWarning("[Shredder] Feed-mask pool is not configured; feed continues without visual clipping.", this);
                return;
            }

            activeFeedCount++;
            float mouthInset = shredderConfig != null
                ? shredderConfig.FeedMaskMouthInset
                : 0f;
            activeFeedMask.Configure(
                shredderY,
                (shredderConfig != null ? shredderConfig.FeedMaskVerticalOffset : -15f) - mouthInset,
                shredderConfig != null ? shredderConfig.FeedMaskScale : new Vector2(60f, 30f));
        }

        private void ReleaseFeedMask()
        {
            if (activeFeedCount > 0)
                activeFeedCount--;

            if (activeFeedCount != 0 || activeFeedMask == null)
                return;

            ShredderFeedMaskPool.Return(activeFeedMask);
            activeFeedMask = null;
        }

        private System.Collections.IEnumerator FeedPieceIntoShredder(
            PuzzlePiece piece,
            ShredderCatchZone zone)
        {
            if (piece == null || zone == null)
            {
                yield break;
            }

            float shredderY = zone.ShredY;
            float wheelRadius = zone.WheelRadius > 0f ? zone.WheelRadius : 0.4f;
            float gearClippingRatio = shredderConfig != null ? shredderConfig.GearClippingRatio : 0.45f;
            float clippingSeamY = shredderY - (wheelRadius * gearClippingRatio);

            // The mask pool holds a single mask, so a running warm-up must give it back.
            feedWarmUp?.Finish();
            AcquireFeedMask(clippingSeamY);

            // 1. Release the piece into physics with its full collision geometry
            // intact. Individual lower cells are removed only when they reach
            // the cutter line below, preventing a feed from passing through an
            // obstacle or another falling piece.
            piece.SetSelected(false);
            piece.ApplyLifecyclePhysicsProfile(PieceState.Shredding, shredderConfig);

            // 2. Capture the current presentation before the feed mask begins
            // clipping the piece beneath the cutter.
            // An intact atlas is a single large SpriteRenderer and can only
            // ever read as a rectangular mask. Switch to the authored modular
            // cells before caching renderers so each row becomes a tangible
            // cutter surface with its own irregular edge.
            piece.PrepareModularShredderSurface();
            SpriteRenderer[] pieceRenderers = piece.ConfiguredShredderRenderers ?? EmptyRenderers;
            piece.BeginShredderPresentation(pieceRenderers, clippingSeamY, shredderConfig);
            piece.ApplyShredderPresentationClipping();
            piece.SetShredderPresentationDepth(0);
            // Always use the authored PuzzlePiece colour (or its palette material _Color)
            // for debris and UI voxels; renderer colours can be temporarily white/masked.
            Color tileColor = Opaque(RuntimePieceFactory.ResolvePresentationMaterialColor(
                piece.PresentationMaterial,
                piece.VisualColor));

            // The factory records all pooled shards while it configures this
            // piece. Copy only the references needed by this concurrent feed;
            // hierarchy traversal is not valid in a gameplay handoff.
            FeedScratchBuffers scratch = AcquireFeedScratchBuffers();
            IReadOnlyList<VoxelShard> configuredShards = piece.ConfiguredVoxelShards;
            List<VoxelShard> shardList = scratch.ShardList;
            HashSet<Transform> shardTransforms = scratch.ShardTransforms;
            for (int i = 0; i < configuredShards.Count; i++)
            {
                VoxelShard shard = configuredShards[i];
                if (shard == null)
                    continue;

                shardList.Add(shard);
                shardTransforms.Add(shard.transform);
            }
            shardList.Sort(ShardYComparer);

            HashSet<VoxelShard> processedShards = scratch.ProcessedShards;
            float totalProgress = Mathf.Max(0f, piece.RemainingProgressUnits);
            piece.GetActiveCellBounds(cachedCellBoundsBuffer);
            int blockCount = Mathf.Max(1, piece.ProgressUnits);
            if (cachedCellBoundsBuffer.Count > 0)
                blockCount = Mathf.Max(blockCount, cachedCellBoundsBuffer.Count);

            // Keep the visible progress stream proportional to the authored
            // piece size. The config owns the direct grains-per-block budget;
            // multiplying it by a hidden base burst scheduled 180 HUD grains
            // for one three-block piece.
            int progressFlightCount = shredderConfig != null
                ? shredderConfig.GetProgressVoxelFlightCount(blockCount)
                : blockCount;

            float feedSpeed = shredderConfig != null ? shredderConfig.FeedSpeed : 3.8f;
            float maxTime = 6.0f;
            float elapsed = 0f;
            float tremorIntensity = shredderConfig != null ? shredderConfig.TremorIntensity : .045f;
            float tremorFrequency = shredderConfig != null ? shredderConfig.TremorFrequency : 55f;
            float shakeAmplitude = shredderConfig != null ? shredderConfig.FeedShakeAmplitude : 2.5f;
            float currentFeedSpeed = feedSpeed;
            float debrisAccumulator = 0f;
            // Combo intensity is fixed for this feed: the step its completion
            // would get when it entered (0 outside a chain).
            int feedComboStep = SoundFeedbackRuntime.NextShredderComboStep;
            float comboGlowScale = 1f + feedComboStep * (shredderConfig != null ? shredderConfig.ComboGlowIntensityPerStep : 0f);
            float comboDebrisScale = 1f + feedComboStep * (shredderConfig != null ? shredderConfig.ComboDebrisPerStep : 0f);
            float comboWheelSpeed = 1f + feedComboStep * (shredderConfig != null ? shredderConfig.ComboWheelSpeedPerStep : 0f);
            // The clipping seam sits at the center/upper-middle line of the wheels.
            float visualCutterY = clippingSeamY;
            float debrisContactY = clippingSeamY;

            // Total area based on true cell blocks (1 unit per block)
            float totalRendererArea = Mathf.Max(0.5f, blockCount * 1.0f);
            float remainingProgressToEmit = totalProgress;
            int remainingFlightsToEmit = progressFlightCount;
            float progressVoxelAccumulator = 0f;

            bool contactPresentationStarted = false;
            Vector2 lastContactCenter = Vector2.zero;
            float lastContactWidth = 0f;
            bool isArmedBombFeed = piece.IsBomb && !piece.IsBombDefused;
            bool hasStartedFeedAudio = false;
            bool isShreddingSoundActive = false;
            bool hapticSessionActive = false;
            bool feedCompletedNormally = false;
            int hapticPieceId = piece.SourcePieceId;
            ShredderContactGlowView activeGlowView = null;
            ShredderContactGlowPool.TryRent(out activeGlowView);
            EnsureActiveFeedEntry(piece, clippingSeamY, currentFeedSpeed);

            try
            {
                // 3. The kinematic feed coroutine updates clipping, tremor, debris,
                // and progress on WaitForFixedUpdate while TickActiveFeeds advances
                // the physical descent cleanly before TickFreefallPieces and Physics2D.
                while (piece != null && elapsed < maxTime)
            {
                yield return FeedPhysicsStep;
                float feedDeltaTime = Time.fixedDeltaTime;
                elapsed += feedDeltaTime;
                PrototypeBoard.Active?.JointSpringPresenter?.UpdateShredderSprings(piece, clippingSeamY, shredderConfig);

                // Sample active block cells directly so concave/notched pieces (L, U, etc.)
                // never produce false contact in empty air.
                piece.GetActiveCellBounds(cachedCellBoundsBuffer);

                bool hasContactSurface = TryGetCutterContactSurface(
                    cachedCellBoundsBuffer,
                    debrisContactY,
                    out float contactWidth,
                    out Vector2 currentContactCenter);
                if (hasContactSurface)
                {
                    lastContactWidth = contactWidth;
                    lastContactCenter = currentContactCenter;

                    if (!hasStartedFeedAudio)
                    {
                        hasStartedFeedAudio = true;
                        if (!isArmedBombFeed || !SoundFeedbackRuntime.TryPlayBombShred())
                        {
                            isShreddingSoundActive = true;
                            StartContinuousShredSound();
                        }
                    }

                    if (!hapticSessionActive)
                    {
                        // Match the established continuous-audio ownership: the pattern begins
                        // on real cutter contact, not on the earlier physics handoff.
                        HapticFeedbackRuntime.BeginShredder(hapticPieceId);
                        hapticSessionActive = true;
                    }

                    HapticFeedbackRuntime.TickShredder();

                    // Apply high-frequency mechanical vibration to visual renderers without jittering the physics body
                    float shakeOffsetX = Mathf.Sin(Time.time * tremorFrequency) * tremorIntensity * shakeAmplitude;
                    float shakeOffsetY = Mathf.Cos(Time.time * tremorFrequency * 1.37f) * tremorIntensity * shakeAmplitude * 0.35f;
                    piece.ApplyShredderVisualJitter(new Vector2(shakeOffsetX, shakeOffsetY));

                    // Accelerate gears and vibrate active contact gears touching the block
                    IReadOnlyList<ShredderWheel> activeWheels = ShredderWheel.ActiveWheels;
                    float halfContact = contactWidth * 0.55f;
                    float contactMinX = currentContactCenter.x - halfContact;
                    float contactMaxX = currentContactCenter.x + halfContact;
                    for (int w = 0; w < activeWheels.Count; w++)
                    {
                        ShredderWheel wheel = activeWheels[w];
                        if (wheel == null) continue;
                        float wx = wheel.transform.position.x;
                        bool isTouching = wx >= contactMinX && wx <= contactMaxX;
                        wheel.SetShredSpeedMultiplier(comboWheelSpeed);
                        wheel.SetShredding(true, isTouching);
                    }

                    if (activeGlowView != null)
                    {
                        float glowIntensity = (shredderConfig != null ? shredderConfig.GlowIntensity : 1.4f) * comboGlowScale;
                        activeGlowView.UpdateGlow(currentContactCenter, contactWidth, tileColor, glowIntensity);
                    }
                }
                else
                {
                    piece.ResetShredderVisualJitter();
                    IReadOnlyList<ShredderWheel> activeWheels = ShredderWheel.ActiveWheels;
                    for (int w = 0; w < activeWheels.Count; w++)
                    {
                        ShredderWheel wheel = activeWheels[w];
                        if (wheel != null)
                            wheel.SetShredding(false, false);
                    }

                    if (activeGlowView != null)
                        activeGlowView.Hide();
                }

                // Continuous voxel stream: distribute voxels smoothly every frame while contacting cutter
                if (hasContactSurface && contactWidth > 0f && remainingFlightsToEmit > 0)
                {
                    float dy = feedSpeed * feedDeltaTime;
                    float frameArea = contactWidth * dy;
                    float frameFraction = frameArea / totalRendererArea;

                    progressVoxelAccumulator += progressFlightCount * frameFraction;

                    if (progressVoxelAccumulator >= 1f)
                    {
                        int flightsToEmit = Mathf.Min(remainingFlightsToEmit, Mathf.FloorToInt(progressVoxelAccumulator));
                        if (flightsToEmit > 0)
                        {
                            float progressToEmit = remainingFlightsToEmit > 0
                                ? Mathf.Min(remainingProgressToEmit, remainingProgressToEmit * (flightsToEmit / (float)remainingFlightsToEmit))
                                : remainingProgressToEmit;

                            progressVoxelAccumulator -= flightsToEmit;
                            remainingFlightsToEmit = Mathf.Max(0, remainingFlightsToEmit - flightsToEmit);
                            remainingProgressToEmit = Mathf.Max(0f, remainingProgressToEmit - progressToEmit);

                            LevelProgressManager progressManager = LevelProgressManager.Instance;
                            if (progressManager != null && progressToEmit > 0.00001f)
                            {
                                int segCount = GetActiveCutterSegments(cachedCellBoundsBuffer, debrisContactY);
                                if (segCount <= 1)
                                {
                                    float emitCenterX = segCount == 1 ? activeSegmentsBuffer[0].CenterX : currentContactCenter.x;
                                    float emitWidth = segCount == 1 ? activeSegmentsBuffer[0].Width : contactWidth;
                                    progressManager.SpawnFlyingVoxelBurst(
                                        new Vector3(emitCenterX, debrisContactY, 0f),
                                        tileColor,
                                        progressToEmit,
                                        flightsToEmit,
                                        emitWidth);
                                }
                                else
                                {
                                    float totalSegWidth = 0f;
                                    for (int s = 0; s < segCount; s++)
                                        totalSegWidth += activeSegmentsBuffer[s].Width;

                                    if (totalSegWidth <= 0.001f)
                                        totalSegWidth = 1f;

                                    int flightsLeftInBatch = flightsToEmit;
                                    float progressLeftInBatch = progressToEmit;

                                    for (int s = 0; s < segCount; s++)
                                    {
                                        CutterContactSegment seg = activeSegmentsBuffer[s];
                                        bool isLast = s == segCount - 1;
                                        int segFlights = isLast
                                            ? flightsLeftInBatch
                                            : Mathf.Min(flightsLeftInBatch, Mathf.Max(1, Mathf.RoundToInt(flightsToEmit * (seg.Width / totalSegWidth))));
                                        float segProgress = isLast
                                            ? progressLeftInBatch
                                            : Mathf.Min(progressLeftInBatch, progressToEmit * (seg.Width / totalSegWidth));

                                        flightsLeftInBatch = Mathf.Max(0, flightsLeftInBatch - segFlights);
                                        progressLeftInBatch = Mathf.Max(0f, progressLeftInBatch - segProgress);

                                        if (segFlights > 0 && segProgress > 0.00001f)
                                        {
                                            progressManager.SpawnFlyingVoxelBurst(
                                                new Vector3(seg.CenterX, debrisContactY, 0f),
                                                tileColor,
                                                segProgress,
                                                segFlights,
                                                seg.Width);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                // This is deliberately time-based rather than a final burst.
                // Do not begin until visible material reaches the hidden cutter
                // edge; before that moment no crumbs should appear at the mouth.
                if (hasContactSurface && debrisParticleSystem != null && shredderConfig != null &&
                    shredderConfig.EnableContactDebrisPresentation)
                {
                    if (!contactPresentationStarted)
                    {
                        int entryBurstCount = Mathf.Min(
                            shredderConfig.MaxDebrisEntryBurstPerFrame,
                            Mathf.CeilToInt(contactWidth * shredderConfig.DebrisEntryBurstPerWorldUnit * comboDebrisScale));
                        EmitEntryBurstAtContactSurface(
                            cachedCellBoundsBuffer,
                            debrisContactY,
                            contactWidth,
                            tileColor,
                            entryBurstCount);
                    }

                    debrisAccumulator += feedDeltaTime *
                                       shredderConfig.DebrisPerSecondPerWorldUnit * contactWidth * comboDebrisScale;
                    int debrisCount = Mathf.Min(
                        shredderConfig.MaxDebrisPerFrame,
                        Mathf.FloorToInt(debrisAccumulator));
                    if (debrisCount > 0)
                    {
                        debrisAccumulator -= debrisCount;
                        EmitDebrisAtContactSurface(
                            cachedCellBoundsBuffer,
                            debrisContactY,
                            contactWidth,
                            tileColor,
                            debrisCount);
                    }
                }

                if (hasContactSurface)
                    contactPresentationStarted = true;

                // A) Shred voxel shards crossing the cutter line. Their visual
                // material conversion is handled by the local cutter particles;
                // the single pooled HUD acknowledgement was already scheduled
                // from the first cutter-contact frame above.
                for (int i = 0; i < shardList.Count; i++)
                {
                    VoxelShard shard = shardList[i];
                    if (shard == null || processedShards.Contains(shard)) continue;

                    if (shard.transform.position.y <= clippingSeamY)
                    {
                        processedShards.Add(shard);

                        shard.Recycle();
                    }
                }

                // B) Erase generic renderers crossing the cutter line and use the same seam.
                int activeCount = 0;
                float topY = float.NegativeInfinity;

                for (int rendererIndex = 0; rendererIndex < pieceRenderers.Length; rendererIndex++)
                {
                    SpriteRenderer r = pieceRenderers[rendererIndex];
                    if (r == null || !r.enabled)
                        continue;

                    // Voxel shards are handled by the dedicated pooled-shard
                    // pass above. Do not perform GetComponent in this feed loop.
                    if (shardTransforms.Contains(r.transform))
                        continue;

                    // Keep the atlas renderer alive until its *top* is inside
                    // the occluded wheel mouth. Hiding at its transform centre
                    // was the visible pop that made a block read as deleted.
                    bool rendererFullyCrossed = r.bounds.max.y <= visualCutterY;
                    if (rendererFullyCrossed)
                    {
                        piece.HideShredderRenderer(r);

                        Vector2 contactWorldPos = new Vector2(
                            r.transform.position.x,
                            visualCutterY);
                        if (debrisParticleSystem != null && shredderConfig != null &&
                            shredderConfig.EnableContactDebrisPresentation)
                        {
                            debrisParticleSystem.EmitAtCutter(
                                contactWorldPos,
                                Mathf.Max(.05f, r.bounds.size.x),
                                tileColor,
                                Mathf.CeilToInt(shredderConfig.DebrisBurstPerCrossedCell * comboDebrisScale));
                        }
                    }
                    else
                    {
                        activeCount++;
                        topY = Mathf.Max(topY, r.bounds.max.y);
                    }
                }

                // The last visible pixel is now safely behind the wheel art.
                bool topBelowShredder = topY != float.NegativeInfinity &&
                                        topY <= visualCutterY;
                bool allShardsDone = shardList.Count == 0 || processedShards.Count >= shardList.Count;

                if (topBelowShredder || (allShardsDone && activeCount == 0))
                {
                    // Flush any remaining progress or flights when the piece finishes feeding
                    if (remainingProgressToEmit > 0.0001f || remainingFlightsToEmit > 0)
                    {
                        LevelProgressManager progressManager = LevelProgressManager.Instance;
                        if (progressManager != null)
                        {
                            int flushFlights = Mathf.Min(remainingFlightsToEmit, 4);
                            if (flushFlights > 0)
                            {
                                progressManager.SpawnFlyingVoxelBurst(
                                    new Vector3(lastContactCenter.x, debrisContactY, 0f),
                                    tileColor,
                                    remainingProgressToEmit,
                                    flushFlights,
                                    lastContactWidth);
                            }
                            else if (remainingProgressToEmit > 0.0001f)
                            {
                                progressManager.AddProgress(remainingProgressToEmit, tileColor);
                            }
                        }

                        remainingProgressToEmit = 0f;
                        remainingFlightsToEmit = 0;
                    }

                    EmitFinalDebrisBurst(lastContactCenter, lastContactWidth, tileColor, comboDebrisScale);
                    int comboStep = SoundFeedbackRuntime.ShredderPieceCompleted();
                    PrototypeBoard finishBoard = PrototypeBoard.Active;
                    bool isFinalPiece = finishBoard != null && finishBoard.IsFinalRemainingPiece(piece);
                    if (isFinalPiece && shredderConfig != null)
                    {
                        float shakeStrength = shredderConfig.FinalPieceCameraShakeStrength;
                        CameraShake.Play(
                            PrototypeBootstrap.SceneCamera,
                            shredderConfig.FinalPieceCameraShakeDuration,
                            new Vector3(shakeStrength, shakeStrength, 0f),
                            shredderConfig.FinalPieceCameraShakeVibrato,
                            shredderConfig.FinalPieceCameraShakeRandomness);
                    }
                    if (activeGlowView != null)
                    {
                        if (shredderConfig != null && shredderConfig.EnablePieceFinishFlash)
                        {
                            // The last cell has usually already left the seam, which hides
                            // the glow; re-show it at the final contact before it flares.
                            activeGlowView.UpdateGlow(lastContactCenter, lastContactWidth, tileColor, shredderConfig.GlowIntensity * comboGlowScale);
                            // The flash now owns the view and returns it to the pool itself.
                            activeGlowView.PlayFinishFlash(shredderConfig, comboStep, isFinalPiece, returnContactGlowToPool);
                            activeGlowView = null;
                        }
                        else
                        {
                            activeGlowView.Hide();
                        }
                    }
                    if (isShreddingSoundActive)
                    {
                        isShreddingSoundActive = false;
                        StopContinuousShredSound();
                    }
                    feedCompletedNormally = true;
                    break;
                }
            }
            }
            finally
            {
                RemoveActiveFeedPiece(piece);
                UpdateMaxActiveOffBoardTopY();
                PrototypeBoard.Active?.JointSpringPresenter?.FinishShredderSprings(piece);
                IReadOnlyList<ShredderWheel> activeWheels = ShredderWheel.ActiveWheels;
                for (int w = 0; w < activeWheels.Count; w++)
                {
                    ShredderWheel wheel = activeWheels[w];
                    if (wheel != null)
                        wheel.SetShredding(false, false);
                }

                if (piece != null)
                    piece.ResetShredderVisualJitter();

                if (activeGlowView != null)
                {
                    ShredderContactGlowPool.Return(activeGlowView);
                    activeGlowView = null;
                }

                if (isShreddingSoundActive)
                {
                    isShreddingSoundActive = false;
                    StopContinuousShredSound();
                }

                if (hapticSessionActive)
                    HapticFeedbackRuntime.EndShredder(hapticPieceId, feedCompletedNormally);

                ReleaseFeedScratchBuffers(scratch);
            }

            if (piece != null)
            {
                // A malformed or fully-occluded renderer can occasionally
                // miss the cutter sample. Preserve any remaining uncommitted
                // progress in this safe fallback.
                if (remainingProgressToEmit > 0.0001f)
                {
                    LevelProgressManager progressManager = LevelProgressManager.Instance;
                    if (progressManager != null)
                    {
                        // The shredder owns only the world-space conversion.
                        // The established prewarmed HUD-flight system owns the
                        // Bézier route and adds progress on arrival.
                        int flushFlights = Mathf.Min(remainingFlightsToEmit, 4);
                        if (flushFlights > 0)
                        {
                            progressManager.SpawnFlyingVoxelBurst(
                                new Vector3(lastContactCenter.x, debrisContactY, 0f),
                                tileColor,
                                remainingProgressToEmit,
                                flushFlights,
                                lastContactWidth);
                        }
                        else
                        {
                            progressManager.AddProgress(remainingProgressToEmit, tileColor);
                        }
                    }

                    remainingProgressToEmit = 0f;
                    remainingFlightsToEmit = 0;
                }

                piece.ReleaseInstance();
            }

            ReleaseFeedMask();
        }

        private static Color Opaque(Color color) => new Color(color.r, color.g, color.b, 1f);

        /// <summary>
        /// Finds the width of real material currently intersecting the cutter.
        /// We deliberately keep this separate from emission: a concave piece can
        /// have several disconnected contact cells, and emitting once over their
        /// enclosing bounds would put debris in the empty gaps.
        /// </summary>
        private static bool TryGetCutterContactSurface(
            List<Bounds> cellBounds,
            float cutterY,
            out float totalWidth,
            out Vector2 weightedCenter)
        {
            totalWidth = 0f;
            weightedCenter = new Vector2(0f, cutterY);
            if (cellBounds == null || cellBounds.Count == 0)
                return false;

            for (int index = 0; index < cellBounds.Count; index++)
            {
                Bounds bounds = cellBounds[index];
                if (bounds.min.y > cutterY + 0.08f || bounds.max.y < cutterY - 0.08f)
                    continue;

                float width = Mathf.Max(.05f, bounds.size.x);
                totalWidth += width;
                weightedCenter.x += bounds.center.x * width;
            }

            if (totalWidth <= 0f)
                return false;

            weightedCenter.x /= totalWidth;
            return true;
        }

        private int GetActiveCutterSegments(
            List<Bounds> cellBounds,
            float cutterY)
        {
            if (cellBounds == null || cellBounds.Count == 0)
                return 0;

            int touchingCount = 0;
            for (int index = 0; index < cellBounds.Count; index++)
            {
                Bounds bounds = cellBounds[index];
                if (bounds.min.y > cutterY + 0.08f || bounds.max.y < cutterY - 0.08f)
                    continue;

                if (touchingCount < rawContactBoundsBuffer.Length)
                {
                    rawContactBoundsBuffer[touchingCount] = new Vector2(bounds.min.x, bounds.max.x);
                    touchingCount++;
                }
            }

            if (touchingCount == 0)
                return 0;

            // In-place sort by min.x (insertion sort for tiny arrays - 0 allocations)
            for (int i = 1; i < touchingCount; i++)
            {
                Vector2 key = rawContactBoundsBuffer[i];
                int j = i - 1;
                while (j >= 0 && rawContactBoundsBuffer[j].x > key.x)
                {
                    rawContactBoundsBuffer[j + 1] = rawContactBoundsBuffer[j];
                    j--;
                }
                rawContactBoundsBuffer[j + 1] = key;
            }

            // Merge contiguous segments
            int segmentCount = 0;
            float currentMinX = rawContactBoundsBuffer[0].x;
            float currentMaxX = rawContactBoundsBuffer[0].y;

            for (int i = 1; i < touchingCount; i++)
            {
                if (rawContactBoundsBuffer[i].x - currentMaxX <= 0.35f)
                {
                    currentMaxX = Mathf.Max(currentMaxX, rawContactBoundsBuffer[i].y);
                }
                else
                {
                    if (segmentCount < activeSegmentsBuffer.Length)
                        activeSegmentsBuffer[segmentCount++] = new CutterContactSegment(currentMinX, currentMaxX);
                    currentMinX = rawContactBoundsBuffer[i].x;
                    currentMaxX = rawContactBoundsBuffer[i].y;
                }
            }

            if (segmentCount < activeSegmentsBuffer.Length)
                activeSegmentsBuffer[segmentCount++] = new CutterContactSegment(currentMinX, currentMaxX);

            return segmentCount;
        }

        /// <summary>
        /// Emits independently from every active cell touching the cutter. This
        /// keeps voxel sources glued to the teeth/material intersections even
        /// for stepped, split, and irregular piece silhouettes.
        /// </summary>
        private void EmitDebrisAtContactSurface(
            List<Bounds> cellBounds,
            float cutterY,
            float totalWidth,
            Color color,
            int totalCount)
        {
            if (totalCount <= 0 || totalWidth <= 0f || cellBounds == null)
                return;

            int emittedCount = 0;
            float remainingWidth = totalWidth;
            for (int index = 0; index < cellBounds.Count; index++)
            {
                Bounds bounds = cellBounds[index];
                if (bounds.min.y > cutterY + 0.08f || bounds.max.y < cutterY - 0.08f)
                    continue;

                float width = Mathf.Max(.05f, bounds.size.x);
                int remaining = totalCount - emittedCount;
                int count = remainingWidth <= width
                    ? remaining
                    : Mathf.Min(remaining, Mathf.RoundToInt(remaining * width / remainingWidth));
                if (count <= 0)
                {
                    remainingWidth -= width;
                    continue;
                }

                debrisParticleSystem.EmitAtCutter(
                    new Vector2(bounds.center.x, cutterY),
                    width,
                    color,
                    count);
                emittedCount += count;
                remainingWidth -= width;
            }
        }

        private void EmitEntryBurstAtContactSurface(
            List<Bounds> cellBounds,
            float cutterY,
            float totalWidth,
            Color color,
            int totalCount)
        {
            if (totalCount <= 0 || totalWidth <= 0f || cellBounds == null)
                return;

            int emittedCount = 0;
            float remainingWidth = totalWidth;
            for (int index = 0; index < cellBounds.Count; index++)
            {
                Bounds bounds = cellBounds[index];
                if (bounds.min.y > cutterY + 0.08f || bounds.max.y < cutterY - 0.08f)
                    continue;

                float width = Mathf.Max(.05f, bounds.size.x);
                int remaining = totalCount - emittedCount;
                int count = remainingWidth <= width
                    ? remaining
                    : Mathf.Min(remaining, Mathf.RoundToInt(remaining * width / remainingWidth));
                if (count > 0)
                {
                    debrisParticleSystem.EmitEntryBurstAtCutter(
                        new Vector2(bounds.center.x, cutterY), width, color, count);
                    emittedCount += count;
                }

                remainingWidth -= width;
            }
        }

        private void EmitFinalDebrisBurst(Vector2 contactCenter, float contactWidth, Color color, float countScale)
        {
            if (debrisParticleSystem == null || shredderConfig == null ||
                !shredderConfig.EnableContactDebrisPresentation || contactWidth <= 0f)
                return;

            int count = Mathf.Min(
                shredderConfig.MaxDebrisPerFrame,
                Mathf.CeilToInt(contactWidth * shredderConfig.DebrisFinalBurstPerWorldUnit * countScale));
            debrisParticleSystem.EmitAtCutter(contactCenter, contactWidth, color, count);
        }

        private int activeShredSoundCount;
        private float particleShredBaseVolume = 1f;

        private void HandleSoundVolumeChanged(float volume)
        {
            if (particleShredAudioSource != null)
                particleShredAudioSource.volume = particleShredBaseVolume * volume;
        }

        private void HandleSoundEnabledChanged(bool enabled)
        {
            if (particleShredAudioSource == null)
                return;

            particleShredAudioSource.mute = !enabled;
            if (!enabled && particleShredAudioSource.isPlaying)
            {
                particleShredAudioSource.Stop();
            }
            else if (enabled && activeShredSoundCount > 0 && particleShredClip != null && !particleShredAudioSource.isPlaying)
            {
                particleShredAudioSource.clip = particleShredClip;
                particleShredAudioSource.loop = true;
                particleShredAudioSource.volume = particleShredBaseVolume * SoundFeedbackRuntime.SoundVolume;
                particleShredAudioSource.pitch = SoundFeedbackRuntime.GetShredderLoopPitchMultiplier();
                particleShredAudioSource.Play();
            }
        }

        private void StartContinuousShredSound()
        {
            activeShredSoundCount++;
            if (particleShredAudioSource != null && particleShredClip != null)
            {
                bool soundEnabled = SoundFeedbackRuntime.IsSoundEnabled;
                particleShredAudioSource.mute = !soundEnabled;
                if (!soundEnabled)
                    return;

                particleShredAudioSource.clip = particleShredClip;
                particleShredAudioSource.loop = true;
                particleShredAudioSource.volume = particleShredBaseVolume * SoundFeedbackRuntime.SoundVolume;
                particleShredAudioSource.pitch = SoundFeedbackRuntime.GetShredderLoopPitchMultiplier();
                if (!particleShredAudioSource.isPlaying)
                {
                    particleShredAudioSource.Play();
                }
            }
        }

        private void StopContinuousShredSound()
        {
            activeShredSoundCount = Mathf.Max(0, activeShredSoundCount - 1);
            if (activeShredSoundCount == 0 && particleShredAudioSource != null)
            {
                if (particleShredAudioSource.isPlaying)
                    particleShredAudioSource.Stop();
                particleShredAudioSource.pitch = 1f;
            }
        }
    }
}
