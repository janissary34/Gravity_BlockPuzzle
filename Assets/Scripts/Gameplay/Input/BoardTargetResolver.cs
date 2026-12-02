using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Input
{
    /// <summary>
    /// Resolves a board tap through the authoritative snapshot rather than
    /// presentation colliders.  Targeted boosters share this path so a pooled
    /// or fragmented piece cannot become visually selectable but logically
    /// untargetable (or the reverse).
    /// </summary>
    public static class BoardTargetResolver
    {
        public readonly struct Target
        {
            public PuzzlePiece Piece { get; }
            public GridCoordinate Cell { get; }
            public Vector2 WorldPosition { get; }

            public Target(PuzzlePiece piece, GridCoordinate cell, Vector2 worldPosition)
            {
                Piece = piece;
                Cell = cell;
                WorldPosition = worldPosition;
            }
        }

        public readonly struct BoxTarget
        {
            public string AreaId { get; }
            public Vector2 WorldCenter { get; }

            public BoxTarget(string areaId, Vector2 worldCenter)
            {
                AreaId = areaId;
                WorldCenter = worldCenter;
            }
        }

        public readonly struct FrozenShredderTarget
        {
            public int SectionIndex { get; }
            public Vector2 WorldCenter { get; }

            public FrozenShredderTarget(int sectionIndex, Vector2 worldCenter)
            {
                SectionIndex = sectionIndex;
                WorldCenter = worldCenter;
            }
        }

        /// <summary>
        /// Resolves a still-frozen shredder section under the tap (Hammer only).
        /// Callers try piece targets first, so a piece always wins.
        /// </summary>
        public static bool TryResolveFrozenShredder(
            PrototypeBoard board,
            Vector2 worldPosition,
            out FrozenShredderTarget target)
        {
            target = default;
            if (board == null ||
                !board.TryResolveTargetableFrozenShredder(worldPosition, out int sectionIndex, out Bounds bounds))
                return false;

            target = new FrozenShredderTarget(sectionIndex, bounds.center);
            return true;
        }

        /// <summary>
        /// Resolves a still-closed Box under the tap. Callers try piece
        /// targets first, so a piece in front of a Box always wins.
        /// </summary>
        public static bool TryResolveBox(
            PrototypeBoard board,
            Vector2 worldPosition,
            out BoxTarget target)
        {
            target = default;
            if (board == null)
                return false;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null)
                return false;

            GridCoordinate cell = GravityLevelGridCoordinates.WorldToFineCell(level, worldPosition);
            if (!board.TryGetTargetableBox(cell, out string areaId, out RevealAreaBounds bounds))
                return false;

            Vector2 min = GravityLevelGridCoordinates.FineCellToWorld(
                level, new GridCoordinate(bounds.XMin, bounds.YMin));
            Vector2 max = GravityLevelGridCoordinates.FineCellToWorld(
                level, new GridCoordinate(bounds.XMaxExclusive - 1, bounds.YMaxExclusive - 1));
            target = new BoxTarget(areaId, (min + max) * .5f);
            return true;
        }

        public static bool TryResolve(
            PrototypeBoard board,
            Vector2 worldPosition,
            out Target target)
        {
            target = default;
            if (board == null || !board.IsLevelRunning || board.BoardSnapshot == null)
                return false;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null)
                return false;

            GridCoordinate cell = GravityLevelGridCoordinates.WorldToFineCell(level, worldPosition);
            GravityBoardGrid grid = board.BoardSnapshot.Grid;
            var pieces = PuzzlePiece.ActivePieces;

            // Grid gravity commits its destination before the presentation
            // tween reaches it. During that short interval, the player's tap
            // is on the visible piece but its authoritative footprint is
            // already at the destination. Resolve this explicitly from the
            // authored cell presentation; it is geometry, not a physics
            // collider/raycast decision. The gameplay mutation still goes
            // through PrototypeBoard afterwards.
            for (int index = 0; index < pieces.Count; index++)
            {
                PuzzlePiece piece = pieces[index];
                if (piece == null || piece.IsShredderInteractionLocked ||
                    !board.CanUseTargetedBooster(piece) || !piece.ContainsVisibleCellAt(worldPosition))
                    continue;

                target = new Target(piece, cell, worldPosition);
                return true;
            }

            GridCellState cellState = grid.GetCellState(cell);
            if (cellState == GridCellState.Occupied || cellState == GridCellState.Reserved)
            {
                int occupantId = grid.GetOccupantId(cell);
                for (int index = 0; index < pieces.Count; index++)
                {
                    PuzzlePiece piece = pieces[index];
                    if (piece == null || piece.IsShredderInteractionLocked ||
                        !board.CanUseTargetedBooster(piece) || piece.SourcePieceId != occupantId)
                        continue;

                    target = new Target(
                        piece,
                        cell,
                        worldPosition);
                    return true;
                }
            }

            // A drag/fall presentation can clear a model's matrix cells for a
            // frame while the model itself remains authoritative. Resolve the
            // owning model, then restore its occupancy atomically before a
            // booster mutates it. This is intentionally model based: no
            // collider or raycast decides which board cell was selected.
            for (int index = 0; index < pieces.Count; index++)
            {
                PuzzlePiece piece = pieces[index];
                if (piece == null || piece.IsShredderInteractionLocked || !board.CanUseTargetedBooster(piece) ||
                    !board.TryGetPieceModel(piece, out PieceModel model) ||
                    !ModelOwnsCell(model, cell))
                    continue;

                if (!board.TryRestorePieceGridOccupancy(piece))
                    return false;

                target = new Target(
                    piece,
                    cell,
                    worldPosition);
                return true;
            }

            return false;
        }

        private static bool ModelOwnsCell(PieceModel model, GridCoordinate cell)
        {
            for (int index = 0; index < model.LocalCells.Count; index++)
            {
                if (model.GetWorldCell(index).Equals(cell))
                    return true;
            }

            return false;
        }
    }
}
