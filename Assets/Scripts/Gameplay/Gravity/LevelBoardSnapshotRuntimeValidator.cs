using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Gameplay.Shredder;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Gravity
{
    public static class LevelBoardSnapshotRuntimeValidator
    {
        public static void Validate(
            GravityLevelDefinition level,
            LevelBoardSnapshot snapshot,
            IReadOnlyList<PuzzlePiece> runtimePieces,
            Object context)
        {
            if (level == null || snapshot == null || runtimePieces == null)
                return;

            int authoredPieceCount = CountAuthoredBreakablePieces(level);
            int authoredProgressUnits = CountAuthoredProgressUnits(level);
            int snapshotPieceCount = snapshot.Pieces.Count;
            int snapshotIssueCount = snapshot.Issues.Count;
            CountRuntimePieces(runtimePieces, out int runtimePieceCount, out int runtimeProgressUnits);

            if (snapshotPieceCount != authoredPieceCount)
            {
                Debug.LogWarning(
                    $"[LevelSnapshot] Piece count mismatch. Level='{level.levelName}', " +
                    $"authored={authoredPieceCount}, snapshot={snapshotPieceCount}.",
                    context);
            }

            if (runtimePieceCount != authoredPieceCount)
            {
                Debug.LogWarning(
                    $"[LevelSnapshot] Runtime piece count mismatch. Level='{level.levelName}', " +
                    $"authored={authoredPieceCount}, runtime={runtimePieceCount}.",
                    context);
            }

            if (runtimeProgressUnits != authoredProgressUnits)
            {
                Debug.LogWarning(
                    $"[LevelSnapshot] Runtime progress unit mismatch. Level='{level.levelName}', " +
                    $"authoredUnits={authoredProgressUnits}, runtimeUnits={runtimeProgressUnits}.",
                    context);
            }

            ValidatePieceAnchors(level, snapshot, runtimePieces, context);
            ValidateCanonicalBoardAlignment(level, snapshot, context);
            ValidateRevealAreaHiddenPieces(level.levelName, "Box", level.boxes, context);
            ValidateRevealAreaHiddenPieces(level.levelName, "Elevator", level.elevators, context);
            ValidateRopeScissorLinks(level, context);
            ValidateFrozenShredderSections(level, context);

            if (snapshotIssueCount > 0)
            {
                Debug.LogWarning(
                    $"[LevelSnapshot] Built with {snapshotIssueCount} placement issue(s). " +
                    $"Level='{level.levelName}'. Check earlier Level snapshot warnings for details.",
                    context);
            }
        }

        /// <summary>
        /// Authoring checks for frozen shredder sections (bounds, overlaps,
        /// unreachable counters, and the all-frozen deadlock). Warnings only.
        /// </summary>
        public static int ValidateFrozenShredderSections(GravityLevelDefinition level, Object context)
        {
            if (level == null || level.frozenShredderSections == null || level.frozenShredderSections.Count == 0)
                return 0;

            List<string> messages = new List<string>();
            FrozenShredderLevelValidation.Collect(level, messages);
            for (int index = 0; index < messages.Count; index++)
                Debug.LogWarning($"[LevelSnapshot] Level='{level.levelName}': {messages[index]}", context);

            return messages.Count;
        }

        /// <summary>
        /// Authoring checks for Rope/Scissor links: every Rope needs 1..Max
        /// unique, existing Scissor links and every Scissor should cut exactly
        /// one rope. Warnings only; runtime treats invalid links defensively.
        /// </summary>
        public static int ValidateRopeScissorLinks(GravityLevelDefinition level, Object context)
        {
            if (level == null)
                return 0;

            int issueCount = 0;
            Dictionary<string, PieceDefinition> scissorsById = new Dictionary<string, PieceDefinition>();
            Dictionary<string, int> ropeCountByScissorId = new Dictionary<string, int>();
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                if (piece != null && piece.specialBlockType == PieceSpecialBlockType.Scissor &&
                    !string.IsNullOrEmpty(piece.pieceId))
                    scissorsById[piece.pieceId] = piece;
            }

            HashSet<string> seenOnRope = new HashSet<string>();
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                if (piece == null || piece.specialBlockType != PieceSpecialBlockType.Rope)
                    continue;

                List<string> links = piece.ropeScissorPieceIds;
                int linkCount = links != null ? links.Count : 0;
                if (linkCount == 0)
                {
                    issueCount++;
                    Debug.LogWarning(
                        $"[RopeScissor] Rope '{piece.name}' has no Scissor links and plays as a normal piece. Level='{level.levelName}'.",
                        context);
                    continue;
                }

                if (linkCount > PieceDefinition.MaxRopeScissorCount)
                {
                    issueCount++;
                    Debug.LogWarning(
                        $"[RopeScissor] Rope '{piece.name}' has {linkCount} Scissor links; at most " +
                        $"{PieceDefinition.MaxRopeScissorCount} are used. Level='{level.levelName}'.",
                        context);
                }

                seenOnRope.Clear();
                for (int index = 0; index < linkCount; index++)
                {
                    string scissorId = links[index];
                    if (string.IsNullOrEmpty(scissorId) || !scissorsById.ContainsKey(scissorId))
                    {
                        issueCount++;
                        Debug.LogWarning(
                            $"[RopeScissor] Rope '{piece.name}' links missing or non-Scissor piece id '{scissorId}'. Level='{level.levelName}'.",
                            context);
                        continue;
                    }

                    if (!seenOnRope.Add(scissorId))
                    {
                        issueCount++;
                        Debug.LogWarning(
                            $"[RopeScissor] Rope '{piece.name}' links Scissor '{scissorsById[scissorId].name}' more than once. Level='{level.levelName}'.",
                            context);
                        continue;
                    }

                    ropeCountByScissorId.TryGetValue(scissorId, out int ropeCount);
                    ropeCountByScissorId[scissorId] = ropeCount + 1;
                }
            }

            foreach (KeyValuePair<string, PieceDefinition> scissor in scissorsById)
            {
                ropeCountByScissorId.TryGetValue(scissor.Key, out int ropeCount);
                if (ropeCount == 1)
                    continue;

                issueCount++;
                Debug.LogWarning(
                    ropeCount == 0
                        ? $"[RopeScissor] Scissor '{scissor.Value.name}' is not linked to any Rope. Level='{level.levelName}'."
                        : $"[RopeScissor] Scissor '{scissor.Value.name}' is linked to {ropeCount} Ropes; each Scissor should cut exactly one rope. Level='{level.levelName}'.",
                    context);
            }

            return issueCount;
        }

        private static void CountRuntimePieces(
            IReadOnlyList<PuzzlePiece> runtimePieces,
            out int runtimePieceCount,
            out int runtimeProgressUnits)
        {
            runtimePieceCount = 0;
            runtimeProgressUnits = 0;
            for (int index = 0; index < runtimePieces.Count; index++)
            {
                PuzzlePiece piece = runtimePieces[index];
                if (piece == null)
                    continue;

                runtimePieceCount++;
                runtimeProgressUnits += piece.ProgressUnits;
            }
        }

        private static int ValidatePieceAnchors(
            GravityLevelDefinition level,
            LevelBoardSnapshot snapshot,
            IReadOnlyList<PuzzlePiece> runtimePieces,
            Object context)
        {
            int mismatchCount = 0;
            Dictionary<int, PuzzlePiece> runtimePiecesBySourceId =
                new Dictionary<int, PuzzlePiece>(runtimePieces.Count);
            for (int index = 0; index < runtimePieces.Count; index++)
            {
                PuzzlePiece runtimePiece = runtimePieces[index];
                if (runtimePiece == null || runtimePiece.SourcePieceId < 0)
                    continue;

                runtimePiecesBySourceId[runtimePiece.SourcePieceId] = runtimePiece;
            }

            for (int index = 0; index < snapshot.Pieces.Count; index++)
            {
                PieceModel model = snapshot.Pieces[index];
                if (!runtimePiecesBySourceId.TryGetValue(model.Id, out PuzzlePiece runtimePiece))
                {
                    mismatchCount++;
                    Debug.LogWarning(
                        $"[LevelSnapshot] Runtime piece is missing for snapshot id={model.Id}. " +
                        $"Level='{level.levelName}'.",
                        context);
                    continue;
                }

                GridCoordinate runtimePivot = GravityLevelGridCoordinates.WorldToFineCell(
                    level,
                    runtimePiece.transform.position);
                GridCoordinate runtimeAnchor = runtimePivot.Offset(model.PivotOffset);
                GridCoordinate snapshotAnchor = model.Anchor;
                if (runtimeAnchor.Equals(snapshotAnchor))
                    continue;

                mismatchCount++;
                string pieceName = model.Id >= 0 && model.Id < level.pieces.Count
                    ? level.pieces[model.Id].name
                    : runtimePiece.name;
                Debug.LogWarning(
                    $"[LevelSnapshot] Piece anchor mismatch. Level='{level.levelName}', " +
                    $"piece='{pieceName}', id={model.Id}, " +
                    $"snapshotAnchor={Format(snapshotAnchor)}, runtimeAnchor={Format(runtimeAnchor)}, " +
                    $"runtimePosition={runtimePiece.transform.position}.",
                    context);
            }

            return mismatchCount;
        }

        private static void ValidateCanonicalBoardAlignment(
            GravityLevelDefinition level,
            LevelBoardSnapshot snapshot,
            Object context)
        {
            int alignmentStride = level.subdivisions;
            if (alignmentStride <= 1)
                return;

            for (int index = 0; index < snapshot.Pieces.Count; index++)
            {
                PieceModel model = snapshot.Pieces[index];
                if (model == null || !model.IsOnBoard ||
                    GridReleaseSnapPlanner.IsCanonicalAnchor(model.Anchor, alignmentStride))
                {
                    continue;
                }

                string pieceName = model.Id >= 0 && model.Id < level.pieces.Count
                    ? level.pieces[model.Id].name
                    : $"id={model.Id}";
                Debug.LogWarning(
                    $"[LevelSnapshot] Off-grid piece anchor detected. Level='{level.levelName}', " +
                    $"piece='{pieceName}', anchor={Format(model.Anchor)}, subdivisions={alignmentStride}.",
                    context);
            }

            ValidateRevealAreaBoundsAlignment(level.levelName, "Box", level.boxes, alignmentStride, context);
            ValidateRevealAreaBoundsAlignment(level.levelName, "Elevator", level.elevators, alignmentStride, context);
        }

        private static void ValidateRevealAreaBoundsAlignment<T>(
            string levelName,
            string kindLabel,
            IReadOnlyList<T> definitions,
            int alignmentStride,
            Object context) where T : RevealAreaDefinition
        {
            if (definitions == null)
                return;

            for (int index = 0; index < definitions.Count; index++)
            {
                RevealAreaDefinition definition = definitions[index];
                if (definition == null || definition.bounds.size.x <= 0 || definition.bounds.size.y <= 0)
                    continue;

                GridCoordinate origin = new GridCoordinate(definition.bounds.origin.x, definition.bounds.origin.y);
                GridCoordinate size = new GridCoordinate(definition.bounds.size.x, definition.bounds.size.y);
                if (GridReleaseSnapPlanner.IsCanonicalAnchor(origin, alignmentStride) &&
                    GridReleaseSnapPlanner.IsCanonicalAnchor(size, alignmentStride))
                {
                    continue;
                }

                Debug.LogWarning(
                    $"[LevelSnapshot] Off-grid {kindLabel} reveal bounds detected. Level='{levelName}', " +
                    $"area='{definition.name}', origin={Format(origin)}, size={Format(size)}, subdivisions={alignmentStride}.",
                    context);
            }
        }

        private static void ValidateRevealAreaHiddenPieces<T>(
            string levelName,
            string kindLabel,
            IReadOnlyList<T> definitions,
            Object context) where T : RevealAreaDefinition
        {
            if (definitions == null)
                return;

            for (int areaIndex = 0; areaIndex < definitions.Count; areaIndex++)
            {
                RevealAreaDefinition definition = definitions[areaIndex];
                if (definition == null || definition.bounds.size.x <= 0 || definition.bounds.size.y <= 0 ||
                    definition.hiddenPieces == null)
                {
                    continue;
                }

                for (int pieceIndex = 0; pieceIndex < definition.hiddenPieces.Count; pieceIndex++)
                {
                    PieceDefinition piece = definition.hiddenPieces[pieceIndex];
                    if (!HasBlockCells(piece) ||
                        GravityLevelDefinition.IsPieceFullyInsideRevealArea(piece, definition.bounds))
                    {
                        continue;
                    }

                    Debug.LogWarning(
                        $"[LevelSnapshot] Out-of-bounds {kindLabel} hidden piece detected. Level='{levelName}', " +
                        $"area='{definition.name}', piece='{piece.name}', " +
                        $"boundsOrigin=({definition.bounds.origin.x}, {definition.bounds.origin.y}), " +
                        $"boundsSize=({definition.bounds.size.x}, {definition.bounds.size.y}), " +
                        $"pieceOrigin=({piece.origin.x}, {piece.origin.y}).",
                        context);
                }
            }
        }

        private static int CountAuthoredProgressUnits(GravityLevelDefinition level)
        {
            int total = 0;
            HashSet<Vector2Int> occupiedBoardCells = new HashSet<Vector2Int>();

            for (int pieceIndex = 0; pieceIndex < level.pieces.Count; pieceIndex++)
            {
                PieceDefinition piece = level.pieces[pieceIndex];
                if (!HasBlockCells(piece))
                    continue;

                occupiedBoardCells.Clear();

                for (int cellIndex = 0; cellIndex < piece.cells.Count; cellIndex++)
                {
                    PieceCellDefinition cell = piece.cells[cellIndex];
                    if (cell.type != PieceCellType.Block)
                        continue;

                    Vector2Int rotated = QuarterTurnUtility.Rotate(cell.localCell, piece.quarterTurns);
                    Vector2Int absolute = piece.origin + rotated;
                    Vector2Int boardCell = new Vector2Int(
                        Mathf.FloorToInt((float)absolute.x / level.subdivisions),
                        Mathf.FloorToInt((float)absolute.y / level.subdivisions));
                    occupiedBoardCells.Add(boardCell);
                }

                total += Mathf.Max(1, occupiedBoardCells.Count);
            }

            return total;
        }

        private static int CountAuthoredBreakablePieces(GravityLevelDefinition level)
        {
            int count = 0;
            for (int index = 0; index < level.pieces.Count; index++)
            {
                if (HasBlockCells(level.pieces[index]))
                    count++;
            }

            return count;
        }

        private static bool HasBlockCells(PieceDefinition piece)
        {
            if (piece == null || piece.cells == null)
                return false;

            for (int index = 0; index < piece.cells.Count; index++)
            {
                if (piece.cells[index].type == PieceCellType.Block)
                    return true;
            }

            return false;
        }

        private static string Format(GridCoordinate coordinate)
        {
            return $"({coordinate.X}, {coordinate.Y})";
        }
    }
}
