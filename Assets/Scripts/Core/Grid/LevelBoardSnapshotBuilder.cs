using System;
using System.Collections.Generic;
using GravityPuzzle.Gameplay.Pieces;
using UnityEngine;

namespace GravityPuzzle.Core.Grid
{
    public static class LevelBoardSnapshotBuilder
    {
        public static LevelBoardSnapshot Build(GravityLevelDefinition level)
        {
            level.LockUnlockedBoxes();
            int fineColumns = level.FineColumns;
            int fineRows = level.FineRows;
            GravityBoardGrid grid = new GravityBoardGrid(fineColumns, fineRows);
            List<LevelBoardSnapshotIssue> issues = new List<LevelBoardSnapshotIssue>();
            VisitBlockedCells(level, (cell, source) => MarkBlockedCell(level, grid, issues, cell, source));

            List<PieceModel> pieces = new List<PieceModel>(level.pieces.Count);
            for (int pieceIndex = 0; pieceIndex < level.pieces.Count; pieceIndex++)
            {
                PieceDefinition definition = level.pieces[pieceIndex];
                if (!HasBlockCells(definition))
                    continue;

                PieceModel model = CreatePieceModel(pieceIndex, definition);
                if (!grid.TryPlace(model, out GridPlacementResult placementResult))
                {
                    issues.Add(new LevelBoardSnapshotIssue(model.Id, definition.name, placementResult));
                    Debug.LogWarning(
                        FormatPlacementWarning(level, definition, model, placementResult),
                        level);
                }
                pieces.Add(model);
            }

            return new LevelBoardSnapshot(grid, pieces, issues);
        }

        public static bool HasBlockCells(PieceDefinition definition)
        {
            if (definition == null || definition.cells == null)
                return false;

            for (int index = 0; index < definition.cells.Count; index++)
            {
                if (definition.cells[index].type == PieceCellType.Block)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Creates the grid footprint represented by a serialized piece definition.
        /// Runtime setup uses this as the integrity baseline before registering a
        /// pooled piece, so visual/collider geometry cannot silently reserve a
        /// different board area than the authored level.
        /// </summary>
        public static PieceModel CreatePieceModel(int pieceId, PieceDefinition definition)
        {
            List<Vector2Int> rotatedCells = new List<Vector2Int>(definition.cells.Count);
            Vector2Int minimum = Vector2Int.zero;
            for (int cellIndex = 0; cellIndex < definition.cells.Count; cellIndex++)
            {
                Vector2Int rotated = QuarterTurnUtility.Rotate(
                    definition.cells[cellIndex].localCell,
                    definition.quarterTurns);
                rotatedCells.Add(rotated);
                if (cellIndex == 0)
                {
                    minimum = rotated;
                    continue;
                }

                minimum = new Vector2Int(
                    Math.Min(minimum.x, rotated.x),
                    Math.Min(minimum.y, rotated.y));
            }

            List<GridCoordinate> localCells = new List<GridCoordinate>(rotatedCells.Count);
            for (int cellIndex = 0; cellIndex < rotatedCells.Count; cellIndex++)
            {
                Vector2Int normalized = rotatedCells[cellIndex] - minimum;
                localCells.Add(new GridCoordinate(normalized.x, normalized.y));
            }

            Vector2Int anchor = definition.origin + minimum;
            return new PieceModel(
                pieceId,
                new GridCoordinate(anchor.x, anchor.y),
                new GridCoordinate(minimum.x, minimum.y),
                localCells);
        }

        /// <summary>
        /// Resolves an authored joint endpoint to the piece-local fine cell of
        /// its block module, after the piece's rotation and normalisation.
        /// </summary>
        public static bool TryResolveJointLocalBlock(
            PieceDefinition definition,
            Vector2Int localBlockOrigin,
            out GridCoordinate resolvedBlock)
        {
            resolvedBlock = default;
            if (definition == null || definition.cells == null || definition.cells.Count == 0)
                return false;

            Vector2Int pieceMinimum = new Vector2Int(int.MaxValue, int.MaxValue);
            for (int index = 0; index < definition.cells.Count; index++)
            {
                Vector2Int rotated = QuarterTurnUtility.Rotate(
                    definition.cells[index].localCell,
                    definition.quarterTurns);
                pieceMinimum = Vector2Int.Min(pieceMinimum, rotated);
            }

            Vector2Int blockMinimum = new Vector2Int(int.MaxValue, int.MaxValue);
            int subdivisions = GravityGridMetrics.FineCellsPerGridCell;
            for (int y = 0; y < subdivisions; y++)
            for (int x = 0; x < subdivisions; x++)
            {
                Vector2Int rotated = QuarterTurnUtility.Rotate(
                    localBlockOrigin + new Vector2Int(x, y),
                    definition.quarterTurns);
                blockMinimum = Vector2Int.Min(blockMinimum, rotated);
            }

            resolvedBlock = new GridCoordinate(
                blockMinimum.x - pieceMinimum.x,
                blockMinimum.y - pieceMinimum.y);
            return true;
        }

        /// <summary>
        /// Reports every authored blocked fine cell (map cut-outs, then
        /// obstacles) with its source. Cells may repeat or lie off the board.
        /// </summary>
        public static void VisitBlockedCells(GravityLevelDefinition level, Action<GridCoordinate, string> visit)
        {
            for (int index = 0; index < level.inactiveFineCells.Count; index++)
                visit(ToCoordinate(level.inactiveFineCells[index]), $"inactive fine cell #{index}");

            for (int index = 0; index < level.inactiveBoardCells.Count; index++)
            {
                VisitRectangle(
                    level.inactiveBoardCells[index] * level.subdivisions,
                    Vector2Int.one * level.subdivisions,
                    $"inactive board cell #{index}",
                    visit);
            }

            for (int index = 0; index < level.obstacles.Count; index++)
            {
                ObstacleDefinition obstacle = level.obstacles[index];
                if (obstacle.usesGridCells)
                {
                    Vector2Int size = obstacle.quarterTurns % 2 == 0
                        ? obstacle.sizeInGridCells
                        : new Vector2Int(obstacle.sizeInGridCells.y, obstacle.sizeInGridCells.x);
                    VisitRectangle(
                        obstacle.gridCell * level.subdivisions,
                        size * level.subdivisions,
                        $"obstacle '{obstacle.name}'",
                        visit);
                    continue;
                }

                Vector2Int legacySize = obstacle.quarterTurns % 2 == 0
                    ? obstacle.sizeInFineCells
                    : new Vector2Int(obstacle.sizeInFineCells.y, obstacle.sizeInFineCells.x);
                Vector2Int bottomLeft = obstacle.centreCell - new Vector2Int(
                    legacySize.x / 2,
                    legacySize.y / 2);
                VisitRectangle(bottomLeft, legacySize, $"obstacle '{obstacle.name}'", visit);
            }
        }

        private static void VisitRectangle(
            Vector2Int bottomLeft,
            Vector2Int size,
            string source,
            Action<GridCoordinate, string> visit)
        {
            for (int y = 0; y < size.y; y++)
            for (int x = 0; x < size.x; x++)
                visit(new GridCoordinate(bottomLeft.x + x, bottomLeft.y + y), source);
        }

        private static GridCoordinate ToCoordinate(Vector2Int coordinate)
        {
            return new GridCoordinate(coordinate.x, coordinate.y);
        }

        private static string FormatPlacementWarning(
            GravityLevelDefinition level,
            PieceDefinition definition,
            PieceModel model,
            GridPlacementResult result)
        {
            return $"Level snapshot could not place piece '{definition.name}' " +
                   $"(id: {model.Id}, level: {level.levelName}, anchor: {Format(model.Anchor)}). " +
                   $"Reason: {result.Reason}, cell: {Format(result.Coordinate)}, " +
                   $"cellState: {result.CellState}, occupantId: {result.OccupantId}.";
        }

        private static void MarkBlockedCell(
            GravityLevelDefinition level,
            GravityBoardGrid grid,
            List<LevelBoardSnapshotIssue> issues,
            GridCoordinate coordinate,
            string source)
        {
            if (grid.TrySetBlocked(coordinate, out GridPlacementResult result))
                return;

            issues.Add(new LevelBoardSnapshotIssue(
                LevelBoardSnapshotIssueKind.BlockedCellMarking,
                source,
                result));
            Debug.LogWarning(
                FormatBlockedCellWarning(level, source, result),
                level);
        }

        private static string FormatBlockedCellWarning(
            GravityLevelDefinition level,
            string source,
            GridPlacementResult result)
        {
            return $"Level snapshot could not mark blocked cell from {source} " +
                   $"(level: {level.levelName}). Reason: {result.Reason}, " +
                   $"cell: {Format(result.Coordinate)}, cellState: {result.CellState}, " +
                   $"occupantId: {result.OccupantId}.";
        }

        private static string Format(GridCoordinate coordinate)
        {
            return $"({coordinate.X}, {coordinate.Y})";
        }
    }
}
