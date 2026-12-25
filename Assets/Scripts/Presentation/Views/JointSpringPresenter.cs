using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using UnityEngine;
using GravityPuzzle.Config;
using GravityPuzzle.Infrastructure.Services;

namespace GravityPuzzle.Presentation.Views
{
    public sealed class JointSpringPresenter : MonoBehaviour
    {
        [Header("Spring Visual Assets")]
        [SerializeField] private JointSpringView springPrefab;
        [SerializeField] private int prewarmCapacity = 16;
        [SerializeField] private Sprite springSprite;
        [SerializeField] private Material springMaterial;
        [SerializeField] private int sortingOrder = 20;
        [Tooltip("Optional authored sprite-local stud and spring-end anchors. Unauthored sprites keep the legacy placement.")]
        [SerializeField] private JointAnchorConfig anchorConfig;
        [Tooltip("Log which placement path each joint uses when views are reconciled.")]
        [SerializeField] private bool logAnchorDiagnostics;

        [Header("Alignment & Position Tuning")]
        [Tooltip("Scale multiplier for the joint spiral rings (default ~0.1495).")]
        [SerializeField, Min(0.01f)] private float springScale = 0.1495036f;

        [Tooltip("Distance from the block center along the seam to each stud (default 0.25).")]
        [SerializeField, Min(0f)] private float studOffset = 0.25f;

        [Tooltip("Vertical depth offset of the holes from sprite center (default 0.099). Adjusts how high or low the rings sit on the studs.")]
        [SerializeField] private float holeDepthOffset = 0.099f;

        [Tooltip("Global manual nudge (X, Y) applied to all spirals.")]
        [SerializeField] private Vector2 positionOffset = Vector2.zero;

        [Tooltip("Extra manual nudge applied only when pieces are connected side-by-side (horizontal).")]
        [SerializeField] private Vector2 horizontalJointOffset = Vector2.zero;

        [Tooltip("Extra manual nudge applied only when pieces are connected vertically.")]
        [SerializeField] private Vector2 verticalJointOffset = Vector2.zero;

        private PrototypeBoard boardState;
        private PieceJointGraph jointGraph;
        private GravityLevelDefinition activeLevel;
        private readonly Dictionary<int, JointSpringView> activeSpringViews = new Dictionary<int, JointSpringView>();
        private readonly List<PieceJointGraph.Joint> jointBuffer = new List<PieceJointGraph.Joint>();
        private readonly HashSet<int> currentSpringKeys = new HashSet<int>();
        private readonly List<int> springKeysToRemove = new List<int>();
        private struct FeedingSpring
        {
            public PuzzlePiece Piece;
            public JointSpringView View;
        }
        private readonly List<FeedingSpring> feedingSprings = new List<FeedingSpring>();
        private readonly List<JointSpringView> releasingSprings = new List<JointSpringView>();
        private Transform releaseParent;
        private int configuredPoolCapacity;
        private bool loggedPoolExhaustion;
        private bool refitPending;

        public static int ResolveRequiredSpringCapacity(GravityLevelDefinition level)
        {
            if (level == null || level.joints == null)
                return 0;

            int jointCount = 0;
            for (int i = 0; i < level.joints.Count; i++)
            {
                if (level.joints[i] != null)
                    jointCount++;
            }

            return jointCount * 2;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (Application.isPlaying && boardState != null && activeSpringViews.Count > 0)
            {
                ReconcileSpringViews();
            }
        }
#endif

        public void Configure(
            PrototypeBoard board,
            PieceJointGraph graph,
            GravityLevelDefinition level,
            Transform poolParent,
            Sprite customSprite = null,
            Material customMaterial = null)
        {
            if (jointGraph != null)
                jointGraph.JointsChanged -= OnJointsChanged;

            if (boardState != null && boardState.JointSpringPresenter == this)
                boardState.JointSpringPresenter = null;

            ClearAll();

            boardState = board;
            if (boardState != null)
                boardState.JointSpringPresenter = this;

            jointGraph = graph;
            activeLevel = level;

            if (customSprite != null)
                springSprite = customSprite;
            if (customMaterial != null)
                springMaterial = customMaterial;

            Transform parent = poolParent != null ? poolParent : transform;
            releaseParent = parent;
            int levelCapacity = ResolveRequiredSpringCapacity(level);
            int graphCapacity = graph != null ? graph.JointCount * 2 : 0;
            configuredPoolCapacity = Mathf.Max(prewarmCapacity, Mathf.Max(levelCapacity, graphCapacity));
            loggedPoolExhaustion = false;
            JointSpringPool.Configure(springPrefab, parent, configuredPoolCapacity);

            if (jointGraph != null)
            {
                jointGraph.JointsChanged += OnJointsChanged;
                ReconcileSpringViews();
            }
        }

        private void OnDestroy()
        {
            if (jointGraph != null)
                jointGraph.JointsChanged -= OnJointsChanged;

            if (boardState != null && boardState.JointSpringPresenter == this)
                boardState.JointSpringPresenter = null;

            activeSpringViews.Clear();
            feedingSprings.Clear();
            releasingSprings.Clear();
            jointBuffer.Clear();
            springKeysToRemove.Clear();
            configuredPoolCapacity = 0;
            loggedPoolExhaustion = false;
            JointSpringPool.ResetPool();
        }

        private void LateUpdate()
        {
            // If joints exist but activeSpringViews is empty (e.g. pieces were not yet instantiated
            // during early bootstrap), reconcile as soon as the live pieces become available.
            bool awaitingFirstFit = activeSpringViews.Count == 0 && jointGraph != null && jointGraph.JointCount > 0;
            if ((refitPending || awaitingFirstFit) && boardState != null)
            {
                refitPending = false;
                ReconcileSpringViews();
            }
        }

        public void OnJointsChanged()
        {
            ReconcileSpringViews();
        }

        // Transfer presentation ownership before the authoritative joint is removed. The
        // spring then follows the leaving piece, and UpdateShredderSprings snaps it at the
        // cutter line, both in freefall and in the feed.
        public void PrepareForShredder(PuzzlePiece piece)
        {
            CollectSpringKeys(piece, springKeysToRemove);
            for (int i = 0; i < springKeysToRemove.Count; i++)
            {
                JointSpringView view = activeSpringViews[springKeysToRemove[i]];
                activeSpringViews.Remove(springKeysToRemove[i]);
                view.DetachToPieceForShredder(piece.transform);
                feedingSprings.Add(new FeedingSpring { Piece = piece, View = view });
            }
        }

        public void UpdateShredderSprings(PuzzlePiece piece, float seamY, ShredderConfig config)
        {
            float lead = config != null ? config.SpringReleaseLead : .3f;
            for (int i = feedingSprings.Count - 1; i >= 0; i--)
            {
                FeedingSpring spring = feedingSprings[i];
                if (spring.Piece != piece || spring.View == null || spring.View.transform.position.y > seamY + lead)
                    continue;
                feedingSprings.RemoveAt(i);
                ReleaseSpring(spring.View, config);
            }
        }

        public void FinishShredderSprings(PuzzlePiece piece)
        {
            for (int i = feedingSprings.Count - 1; i >= 0; i--)
            {
                if (feedingSprings[i].Piece != piece)
                    continue;
                JointSpringView view = feedingSprings[i].View;
                feedingSprings.RemoveAt(i);
                if (view != null)
                    view.Despawn();
            }
        }

        /// <summary>
        /// Draws the piece's springs at the given order, so they stay visible
        /// on a piece the Rocket lifts above the board.
        /// </summary>
        public void SetSpringSortingOrder(PuzzlePiece piece, int order)
        {
            CollectSpringKeys(piece, springKeysToRemove);
            for (int i = 0; i < springKeysToRemove.Count; i++)
                activeSpringViews[springKeysToRemove[i]].SetSorting(piece.PrimarySortingLayerID, order);
        }

        /// <summary>
        /// Snaps every spring of the piece in place with the shredder's release
        /// effect. Call it before the joints are removed from the graph.
        /// </summary>
        public void ReleaseSprings(PuzzlePiece piece, ShredderConfig config)
        {
            CollectSpringKeys(piece, springKeysToRemove);
            for (int i = 0; i < springKeysToRemove.Count; i++)
            {
                JointSpringView view = activeSpringViews[springKeysToRemove[i]];
                activeSpringViews.Remove(springKeysToRemove[i]);
                ReleaseSpring(view, config);
            }
        }

        private void CollectSpringKeys(PuzzlePiece piece, List<int> results)
        {
            results.Clear();
            if (piece == null || boardState == null || !boardState.TryGetPieceModel(piece, out PieceModel model))
                return;

            foreach (KeyValuePair<int, JointSpringView> entry in activeSpringViews)
            {
                JointSpringView view = entry.Value;
                if (view != null && (view.MemberA == model.Id || view.MemberB == model.Id))
                    results.Add(entry.Key);
            }
        }

        private void ReleaseSpring(JointSpringView view, ShredderConfig config)
        {
            releasingSprings.Add(view);
            SoundFeedbackRuntime.SpringBroken();
            view.PlayShredderRelease(releaseParent,
                config != null ? config.SpringReleaseDuration : .2f,
                config != null ? config.SpringReleaseTravel : .18f,
                config != null ? config.SpringReleaseLift : .16f,
                config != null ? config.SpringReleaseRotation : 55f,
                OnSpringReleaseCompleted);
        }

        private void OnSpringReleaseCompleted(JointSpringView view)
        {
            releasingSprings.Remove(view);
        }

        // Ice covers the seam: springs of a joint stay hidden while either
        // member is frozen. Frozen bricks are hidden too, so stud anchors are
        // unavailable while frozen; re-fit every spring when a freeze state
        // changes so thawed joints return to their stud placement. The re-fit
        // waits for LateUpdate: freeze states also change while a level is
        // still spawning, before the other members' brick visuals exist, and a
        // fit then would fall back to legacy placement for good.
        public void OnPieceFreezeChanged()
        {
            refitPending = true;
        }

        /// <summary>
        /// Moves springs above or back below the Box previews. Other springs are
        /// left alone, so one the Rocket raised keeps its order.
        /// </summary>
        public void RefreshBoxContentSorting()
        {
            if (boardState == null)
                return;

            foreach (KeyValuePair<int, JointSpringView> entry in activeSpringViews)
            {
                JointSpringView view = entry.Value;
                if (view == null)
                    continue;

                bool wasOverPreview = view.IsOverBoxPreview;
                int order = ResolveSortingOrder(view, view.MemberA, view.MemberB);
                if (!wasOverPreview && !view.IsOverBoxPreview)
                    continue;

                PuzzlePiece anchorPiece = boardState.FindActivePiece(view.AnchorMemberId);
                view.SetSorting(anchorPiece != null ? anchorPiece.PrimarySortingLayerID : 0, order);
            }
        }

        private int ResolveSortingOrder(JointSpringView view, int memberA, int memberB)
        {
            bool isOverA = boardState.TryGetPreviewedPieceOverlayOrder(memberA, out int orderA);
            bool isOverB = boardState.TryGetPreviewedPieceOverlayOrder(memberB, out int orderB);
            view.IsOverBoxPreview = isOverA || isOverB;
            return isOverA ? orderA : isOverB ? orderB : Mathf.Max(sortingOrder, 20);
        }

        private bool IsAnyMemberFrozen(int memberA, int memberB)
        {
            PuzzlePiece pieceA = boardState.FindActivePiece(memberA);
            PuzzlePiece pieceB = boardState.FindActivePiece(memberB);
            return (pieceA != null && pieceA.IsFrozen) || (pieceB != null && pieceB.IsFrozen);
        }

        public void ReconcileSpringViews()
        {
            if (jointGraph == null || activeLevel == null || boardState == null)
            {
                ClearAll();
                return;
            }

            jointBuffer.Clear();
            jointGraph.CollectJoints(jointBuffer);
            currentSpringKeys.Clear();

            for (int i = 0; i < jointBuffer.Count; i++)
            {
                PieceJointGraph.Joint joint = jointBuffer[i];
                if (!CalculateJointGeometry(
                    joint,
                    out Vector3 studMidpoint1,
                    out Vector3 studMidpoint2,
                    out Quaternion rotation,
                    out bool isVertical,
                    out PuzzlePiece anchorPiece,
                    out Quaternion rotation2,
                    out float scale1,
                    out float scale2,
                    out Sprite chosenSprite,
                    out string placementStatus))
                {
                    continue;
                }

                if (logAnchorDiagnostics)
                    Debug.Log($"[JointSpring] joint={joint.Id} members={joint.MemberA},{joint.MemberB} placement={placementStatus}", this);

                int key1 = joint.Id * 2;
                int key2 = joint.Id * 2 + 1;
                currentSpringKeys.Add(key1);
                currentSpringKeys.Add(key2);

                UpdateOrSpawnSpring(key1, joint, studMidpoint1, rotation, isVertical, anchorPiece, scale1, chosenSprite);
                UpdateOrSpawnSpring(key2, joint, studMidpoint2, rotation2, isVertical, anchorPiece, scale2, chosenSprite);
            }

            // Return removed joints to pool
            springKeysToRemove.Clear();
            foreach (var kvp in activeSpringViews)
            {
                if (!currentSpringKeys.Contains(kvp.Key))
                    springKeysToRemove.Add(kvp.Key);
            }

            for (int i = 0; i < springKeysToRemove.Count; i++)
            {
                int id = springKeysToRemove[i];
                if (activeSpringViews.TryGetValue(id, out JointSpringView view))
                {
                    view.Despawn();
                    activeSpringViews.Remove(id);
                }
            }
        }

        private void UpdateOrSpawnSpring(
            int key,
            PieceJointGraph.Joint joint,
            Vector3 worldPosition,
            Quaternion rotation,
            bool isVertical,
            PuzzlePiece anchorPiece,
            float scale,
            Sprite chosenSprite)
        {
            int targetSortingLayer = anchorPiece != null ? anchorPiece.PrimarySortingLayerID : 0;
            int anchorMemberId = anchorPiece != null ? anchorPiece.SourcePieceId : -1;
            Transform springParent = anchorPiece != null ? anchorPiece.PresentationRoot : null;
            Vector3 localPosition = anchorPiece != null
                ? anchorPiece.transform.InverseTransformPoint(worldPosition)
                : worldPosition;
            Quaternion localRotation = anchorPiece != null
                ? Quaternion.Inverse(anchorPiece.transform.rotation) * rotation
                : rotation;

            if (!activeSpringViews.TryGetValue(key, out JointSpringView view))
            {
                if (JointSpringPool.TryRent(out view))
                {
                    int targetSortingOrder = ResolveSortingOrder(view, joint.MemberA, joint.MemberB);
                    view.Initialize(
                        key,
                        joint.MemberA,
                        joint.MemberB,
                        worldPosition,
                        isVertical,
                        chosenSprite,
                        springMaterial,
                        targetSortingOrder,
                        scale);

                    view.SetAnchorMemberId(anchorMemberId);
                    view.SetSorting(targetSortingLayer, targetSortingOrder);
                    view.SetParentedRestingTransform(springParent, localPosition, localRotation, scale);
                    view.SetHidden(IsAnyMemberFrozen(joint.MemberA, joint.MemberB));
                    activeSpringViews[key] = view;
                }
                else if (!loggedPoolExhaustion)
                {
                    loggedPoolExhaustion = true;
                    Debug.LogWarning(
                        $"[JointSpring] Spring pool exhausted (capacity {configuredPoolCapacity}) while spawning key {key} for joint {joint.Id}.",
                        this);
                }
            }
            else
            {
                view.SetAnchorMemberId(anchorMemberId);
                view.SetSprite(chosenSprite);
                view.SetSorting(targetSortingLayer, ResolveSortingOrder(view, joint.MemberA, joint.MemberB));
                view.SetHidden(IsAnyMemberFrozen(joint.MemberA, joint.MemberB));
                view.SetParentedRestingTransform(springParent, localPosition, localRotation, scale);
            }
        }

        private bool CalculateJointGeometry(
            PieceJointGraph.Joint joint,
            out Vector3 studMidpoint1,
            out Vector3 studMidpoint2,
            out Quaternion rotation,
            out bool isVertical,
            out PuzzlePiece anchorPiece,
            out Quaternion rotation2,
            out float scale1,
            out float scale2,
            out Sprite chosenSprite,
            out string placementStatus)
        {
            studMidpoint1 = Vector3.zero;
            studMidpoint2 = Vector3.zero;
            rotation = Quaternion.identity;
            isVertical = false;
            anchorPiece = null;
            rotation2 = Quaternion.identity;
            scale1 = scale2 = springScale > 0f ? springScale : 0.1495036f;
            chosenSprite = springSprite;
            placementStatus = "legacy: missing config, active piece, or valid spring anchors";

            if (boardState == null || boardState.BoardSnapshot == null || activeLevel == null)
                return false;

            if (!boardState.BoardSnapshot.TryGetPiece(joint.MemberA, out PieceModel modelA) ||
                !boardState.BoardSnapshot.TryGetPiece(joint.MemberB, out PieceModel modelB))
            {
                return false;
            }

            PuzzlePiece pieceA = boardState.FindActivePiece(joint.MemberA);
            PuzzlePiece pieceB = boardState.FindActivePiece(joint.MemberB);
            anchorPiece = pieceA != null ? pieceA : pieceB;

            int subdivisions = Mathf.Max(1, activeLevel.subdivisions);
            float fineCellSize = 1f / subdivisions;
            float halfBlock = subdivisions * 0.5f * fineCellSize;

            Vector3 localBlockCenterA = new Vector3(
                (modelA.PivotOffset.X + joint.BlockA.X) * fineCellSize + halfBlock,
                (modelA.PivotOffset.Y + joint.BlockA.Y) * fineCellSize + halfBlock,
                0f);

            Vector3 localBlockCenterB = new Vector3(
                (modelB.PivotOffset.X + joint.BlockB.X) * fineCellSize + halfBlock,
                (modelB.PivotOffset.Y + joint.BlockB.Y) * fineCellSize + halfBlock,
                0f);

            Vector3 worldCenterA = pieceA != null
                ? pieceA.transform.TransformPoint(localBlockCenterA)
                : (Vector3)GravityLevelGridCoordinates.FineCellToWorld(activeLevel, modelA.Anchor.Offset(joint.BlockA)) +
                  new Vector3(halfBlock, halfBlock, 0f);

            Vector3 worldCenterB = pieceB != null
                ? pieceB.transform.TransformPoint(localBlockCenterB)
                : (Vector3)GravityLevelGridCoordinates.FineCellToWorld(activeLevel, modelB.Anchor.Offset(joint.BlockB)) +
                  new Vector3(halfBlock, halfBlock, 0f);

            Vector3 delta = worldCenterB - worldCenterA;
            isVertical = Mathf.Abs(delta.y) > Mathf.Abs(delta.x);

            Vector3 seamMidpoint = (worldCenterA + worldCenterB) * 0.5f;

            if (isVertical)
            {
                rotation = delta.y >= 0f
                    ? Quaternion.Euler(0f, 0f, 90f)
                    : Quaternion.Euler(0f, 0f, -90f);
            }
            else
            {
                rotation = Quaternion.identity;
            }

            // In SpiralSpring sprite:
            // Holes are offset from center pivot by +66.2 pixels (unscaled 0.662 units at PPU 100).
            // When scaled by springScale, holeOffsetY in world units is:
            float effectiveScale = springScale > 0f ? springScale : 0.1495036f;
            float holeOffsetY = holeDepthOffset != 0f ? holeDepthOffset : (0.662f * effectiveScale);
            Vector3 holeOffsetWorld = rotation * new Vector3(0f, holeOffsetY, 0f);

            // Stud spacing along the seam:
            // A 1x1 block has 2 rows and 2 columns of studs spaced 0.5 units apart (0.25 units from center).
            float spacing = studOffset > 0f ? studOffset : 0.25f;
            Vector3 studOffsetVec = isVertical
                ? new Vector3(spacing, 0f, 0f)
                : new Vector3(0f, spacing, 0f);

            Vector3 userNudge = (Vector3)positionOffset + (isVertical ? (Vector3)verticalJointOffset : (Vector3)horizontalJointOffset);

            studMidpoint1 = (seamMidpoint - studOffsetVec) - holeOffsetWorld + userNudge;
            studMidpoint1.z = -0.15f;

            studMidpoint2 = (seamMidpoint + studOffsetVec) - holeOffsetWorld + userNudge;
            studMidpoint2.z = -0.15f;

            rotation2 = rotation;
            if (anchorConfig != null && pieceA != null && pieceB != null)
            {
                Sprite verticalSprite = null;
                Vector2 vertEndA = default;
                Vector2 vertEndB = default;
                bool useVerticalSprite = isVertical && anchorConfig.TryGetVerticalSpring(out verticalSprite, out vertEndA, out vertEndB);
                bool hasHorizontalAnchors = anchorConfig.TryGetSpringFitPoints(springSprite, out Vector2 horizEndA, out Vector2 horizEndB);

                if (useVerticalSprite || hasHorizontalAnchors)
                {
                    placementStatus = "legacy: stud anchors unavailable near one or more joint endpoints";
                    Vector3 along = isVertical ? Vector3.right : Vector3.up;
                    Vector3 across = isVertical ? Vector3.up : Vector3.right;
                    float sign = Vector3.Dot(delta, across) >= 0f ? 1f : -1f;
                    Vector3 studA1 = worldCenterA + across * (sign * .25f) - along * .25f;
                    Vector3 studB1 = worldCenterB - across * (sign * .25f) - along * .25f;
                    Vector3 studA2 = worldCenterA + across * (sign * .25f) + along * .25f;
                    Vector3 studB2 = worldCenterB - across * (sign * .25f) + along * .25f;
                    if (TryFindStud(pieceA, studA1, out Vector3 a1) && TryFindStud(pieceB, studB1, out Vector3 b1) &&
                        TryFindStud(pieceA, studA2, out Vector3 a2) && TryFindStud(pieceB, studB2, out Vector3 b2))
                    {
                        if (sign < 0f) { Vector3 t = a1; a1 = b1; b1 = t; t = a2; a2 = b2; b2 = t; }
                        AlignStudPairToJointAxis(ref a1, ref b1, isVertical);
                        AlignStudPairToJointAxis(ref a2, ref b2, isVertical);

                        if (useVerticalSprite &&
                            TryFitSpring(verticalSprite, a1, b1, vertEndA, vertEndB, out Vector3 vp1, out Quaternion vr1, out float vs1) &&
                            TryFitSpring(verticalSprite, a2, b2, vertEndA, vertEndB, out Vector3 vp2, out Quaternion vr2, out float vs2))
                        {
                            float centering = anchorConfig.VerticalSpringSeamCentering;
                            Vector3 seamShift1 = across * (Vector3.Dot(seamMidpoint - (a1 + b1) * .5f, across) * centering);
                            Vector3 seamShift2 = across * (Vector3.Dot(seamMidpoint - (a2 + b2) * .5f, across) * centering);
                            studMidpoint1 = vp1 + seamShift1 + userNudge; studMidpoint1.z = -0.15f;
                            studMidpoint2 = vp2 + seamShift2 + userNudge; studMidpoint2.z = -0.15f;
                            rotation = vr1; rotation2 = vr2; scale1 = vs1; scale2 = vs2;
                            chosenSprite = verticalSprite;
                            placementStatus = "authored vertical anchors";
                        }
                        else if (hasHorizontalAnchors &&
                            TryFitSpring(springSprite, a1, b1, horizEndA, horizEndB, out Vector3 hp1, out Quaternion hr1, out float hs1) &&
                            TryFitSpring(springSprite, a2, b2, horizEndA, horizEndB, out Vector3 hp2, out Quaternion hr2, out float hs2))
                        {
                            studMidpoint1 = hp1 + userNudge; studMidpoint1.z = -0.15f;
                            studMidpoint2 = hp2 + userNudge; studMidpoint2.z = -0.15f;
                            rotation = hr1; rotation2 = hr2; scale1 = hs1; scale2 = hs2;
                            chosenSprite = springSprite;
                            placementStatus = "authored anchors";
                        }
                    }
                }
            }

            return true;
        }

        private bool TryFindStud(PuzzlePiece piece, Vector3 expected, out Vector3 result)
        {
            result = Vector3.zero;
            float best = .3f * .3f;
            bool found = false;
            ConsiderRenderer(piece, piece.WholePieceVisual, expected, ref best, ref found, ref result);
            var joined = piece.JoinedPieceVisuals;
            for (int i = 0; i < joined.Count; i++)
                ConsiderRenderer(piece, joined[i], expected, ref best, ref found, ref result);
            var cells = piece.CollisionCellVisuals;
            if (cells != null)
                for (int i = 0; i < cells.Count; i++)
                    ConsiderRenderer(piece, cells[i], expected, ref best, ref found, ref result);
            return found;
        }

        private void ConsiderRenderer(PuzzlePiece piece, SpriteRenderer renderer, Vector3 expected, ref float best, ref bool found, ref Vector3 result)
        {
            if (!piece.IsRendererShown(renderer) || !renderer.gameObject.activeInHierarchy || renderer.sprite == null ||
                !anchorConfig.TryGetStuds(renderer.sprite, out List<Vector2> studs))
                return;

            if (renderer.drawMode == SpriteDrawMode.Simple)
            {
                for (int i = 0; i < studs.Count; i++)
                {
                    Vector2 local = JointAnchorConfig.SpriteLocalPoint(renderer.sprite, studs[i]);
                    ConsiderLocalStud(piece, renderer, local, expected, ref best, ref found, ref result);
                }
                return;
            }

            if (renderer.drawMode == SpriteDrawMode.Tiled)
                ConsiderTiledRendererStuds(piece, renderer, studs, expected, ref best, ref found, ref result);
        }

        private static void ConsiderTiledRendererStuds(
            PuzzlePiece piece,
            SpriteRenderer renderer,
            List<Vector2> studs,
            Vector3 expected,
            ref float best,
            ref bool found,
            ref Vector3 result)
        {
            Vector2 spriteSize = renderer.sprite.bounds.size;
            Vector2 tiledSize = renderer.size;
            if (spriteSize.x <= 0f || spriteSize.y <= 0f || tiledSize.x <= 0f || tiledSize.y <= 0f)
                return;

            bool isHorizontal = tiledSize.x >= tiledSize.y;
            float moduleSpan = isHorizontal ? spriteSize.y : spriteSize.x;
            float totalSpan = isHorizontal ? tiledSize.x : tiledSize.y;
            int moduleCount = Mathf.Max(1, Mathf.RoundToInt(totalSpan / moduleSpan));
            float step = totalSpan / moduleCount;
            float startOffset = -totalSpan * .5f;
            const float OneThird = 1f / 3f;
            const float TwoThirds = 2f / 3f;

            for (int moduleIndex = 0; moduleIndex < moduleCount; moduleIndex++)
            {
                // Map end modules to the authored 3-module sprite's end thirds and
                // interior modules to its repeating middle third.
                float sourceThird = moduleIndex == 0
                    ? 0f
                    : moduleIndex == moduleCount - 1 ? TwoThirds : OneThird;
                float moduleCenterOffset = startOffset + (moduleIndex + .5f) * step;

                for (int i = 0; i < studs.Count; i++)
                {
                    Vector2 norm = studs[i];
                    float axisNorm = isHorizontal ? norm.x : norm.y;
                    if (axisNorm < sourceThird || axisNorm > sourceThird + OneThird)
                        continue;

                    float localInModule = ((axisNorm - sourceThird) / OneThird - .5f) * step;
                    float crossLocal = isHorizontal
                        ? (norm.y - .5f) * tiledSize.y
                        : (norm.x - .5f) * tiledSize.x;
                    Vector2 local = isHorizontal
                        ? new Vector2(moduleCenterOffset + localInModule, crossLocal)
                        : new Vector2(crossLocal, moduleCenterOffset + localInModule);
                    ConsiderLocalStud(piece, renderer, local, expected, ref best, ref found, ref result);
                }
            }
        }

        private static void ConsiderLocalStud(
            PuzzlePiece piece,
            SpriteRenderer renderer,
            Vector2 local,
            Vector3 expected,
            ref float best,
            ref bool found,
            ref Vector3 result)
        {
            if (renderer.flipX) local.x = -local.x;
            if (renderer.flipY) local.y = -local.y;
            Vector3 world = TransformPointInRestingPieceSpace(piece, renderer, local);
            float distance = ((Vector2)(world - expected)).sqrMagnitude;
            if (distance >= best)
                return;

            best = distance;
            result = world;
            found = true;
        }

        // PresentationRoot scales temporarily during entrance and drag lifts (including
        // 0 scale before entrance starts). Walking up to PresentationRoot and then
        // transforming through piece.transform yields consistent resting stud anchors.
        private static Vector3 TransformPointInRestingPieceSpace(PuzzlePiece piece, SpriteRenderer renderer, Vector2 local)
        {
            Transform stopRoot = piece.PresentationRoot;
            Vector3 point = local;
            Transform current = renderer.transform;
            while (current != null && current != stopRoot && current != piece.transform)
            {
                point = current.localPosition + current.localRotation * Vector3.Scale(point, current.localScale);
                current = current.parent;
            }

            return piece.transform.TransformPoint(point);
        }

        // Cross-shape stud layouts vary slightly along the perpendicular axis due to
        // perspective bevels. Projecting onto the joint axis preserves spacing across
        // the seam without tilting the spring diagonally.
        private static void AlignStudPairToJointAxis(ref Vector3 a, ref Vector3 b, bool isVertical)
        {
            if (isVertical)
            {
                float sharedX = (a.x + b.x) * .5f;
                a.x = sharedX;
                b.x = sharedX;
            }
            else
            {
                float sharedY = (a.y + b.y) * .5f;
                a.y = sharedY;
                b.y = sharedY;
            }
        }

        private static void AlignSpriteAnchorsToPrimaryAxis(ref Vector2 localA, ref Vector2 localB)
        {
            Vector2 delta = localB - localA;
            if (Mathf.Abs(delta.y) > Mathf.Abs(delta.x))
            {
                float sharedX = (localA.x + localB.x) * .5f;
                localA.x = sharedX;
                localB.x = sharedX;
            }
            else
            {
                float sharedY = (localA.y + localB.y) * .5f;
                localA.y = sharedY;
                localB.y = sharedY;
            }
        }

        private static bool TryFitSpring(Sprite sprite, Vector3 a, Vector3 b, Vector2 anchorA, Vector2 anchorB,
            out Vector3 position, out Quaternion rotation, out float scale)
        {
            position = Vector3.zero; rotation = Quaternion.identity; scale = 0f;
            if (sprite == null || sprite.pixelsPerUnit <= 0f) return false;
            Vector2 localA = JointAnchorConfig.SpriteLocalPoint(sprite, anchorA);
            Vector2 localB = JointAnchorConfig.SpriteLocalPoint(sprite, anchorB);
            AlignSpriteAnchorsToPrimaryAxis(ref localA, ref localB);
            Vector2 localDelta = localB - localA;
            Vector2 worldDelta = b - a;
            if (localDelta.sqrMagnitude < .000001f || worldDelta.sqrMagnitude < .000001f) return false;
            scale = worldDelta.magnitude / localDelta.magnitude;
            float angle = Mathf.Atan2(worldDelta.y, worldDelta.x) - Mathf.Atan2(localDelta.y, localDelta.x);
            rotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg);
            position = a - rotation * (Vector3)(localA * scale);
            return true;
        }

        private void ClearAll()
        {
            for (int i = 0; i < feedingSprings.Count; i++)
                if (feedingSprings[i].View != null)
                    feedingSprings[i].View.Despawn();
            feedingSprings.Clear();
            for (int i = 0; i < releasingSprings.Count; i++)
                if (releasingSprings[i] != null)
                    releasingSprings[i].Despawn();
            releasingSprings.Clear();
            foreach (var kvp in activeSpringViews)
            {
                if (kvp.Value != null)
                    kvp.Value.Despawn();
            }
            activeSpringViews.Clear();
            jointBuffer.Clear();
            springKeysToRemove.Clear();
        }

        /// <summary>Keeps springs in the entrance start pose while the piece entrance waits.</summary>
        public void HoldLevelEntranceStartPose(TweenConfig tweenConfig)
        {
            if (tweenConfig == null)
                return;

            foreach (KeyValuePair<int, JointSpringView> entry in activeSpringViews)
            {
                if (entry.Value != null)
                    entry.Value.HoldLevelEntranceStartPose(tweenConfig.LevelEntranceStartScale);
            }
        }

        public void PlayLevelEntrance(IReadOnlyDictionary<int, float> delayByPieceId, TweenConfig tweenConfig)
        {
            if (delayByPieceId == null || tweenConfig == null || activeSpringViews.Count == 0)
                return;

            float duration = tweenConfig.LevelEntrancePieceDuration;
            float scale = tweenConfig.LevelEntranceStartScale;
            DG.Tweening.Ease ease = tweenConfig.LevelEntranceEase;
            foreach (KeyValuePair<int, JointSpringView> entry in activeSpringViews)
            {
                JointSpringView view = entry.Value;
                if (view == null)
                    continue;

                float delayA = delayByPieceId.TryGetValue(view.MemberA, out float a) ? a : 0f;
                float delayB = delayByPieceId.TryGetValue(view.MemberB, out float b) ? b : 0f;
                float maxDelay = Mathf.Max(delayA, delayB);
                float anchorDelay = view.AnchorMemberId == view.MemberB ? delayB : delayA;
                PuzzlePiece anchorPiece = boardState != null ? boardState.FindActivePiece(view.AnchorMemberId) : null;
                bool followsPresentationRoot = anchorPiece != null && anchorPiece.PresentationRoot != anchorPiece.transform;

                if (followsPresentationRoot && maxDelay <= anchorDelay + .0001f)
                    view.ResetEntranceScale();
                else
                    view.PlayLevelEntrance(maxDelay, duration, scale, ease);
            }
        }
    }
}

