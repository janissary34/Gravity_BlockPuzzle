using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>Draws a small picture of a level's opening board. Rough on purpose: colours and shapes, no game art.</summary>
    internal static class LevelPreviewDrawer
    {
        private const float SeamOverlap = .5f;
        private const float OutlineWidth = 1f;

        private static readonly Color BoardColor = new Color(.13f, .15f, .24f);
        private static readonly Color WallColor = new Color(.42f, .46f, .58f);
        private static readonly Color OutlineColor = new Color(.05f, .06f, .1f);
        private static readonly Color BoxColor = new Color(.62f, .42f, .22f, .85f);
        private static readonly Color ElevatorColor = new Color(.3f, .8f, .9f, .35f);

        public static void Draw(Rect area, GravityLevelDefinition level)
        {
            float cell = Mathf.Min(area.width / level.FineColumns, area.height / level.FineRows);
            Vector2 size = new Vector2(level.FineColumns, level.FineRows) * cell;
            Rect board = new Rect(area.center - size * .5f, size);
            EditorGUI.DrawRect(board, BoardColor);

            LevelBoardSnapshotBuilder.VisitBlockedCells(
                level,
                (position, source) => DrawCells(board, cell, new Vector2Int(position.X, position.Y), Vector2Int.one, WallColor));
            foreach (ElevatorRevealDefinition elevator in level.elevators)
                DrawCells(board, cell, elevator.bounds.origin, elevator.bounds.size, ElevatorColor);
            foreach (PieceDefinition piece in level.pieces)
                DrawPiece(board, cell, level.subdivisions, piece);
            foreach (BoxRevealDefinition box in level.boxes)
            {
                DrawCells(board, cell, box.bounds.origin, box.bounds.size, BoxColor);
                GUI.Label(GetRect(board, cell, box.bounds.origin, box.bounds.size), box.targetShredCount.ToString(), EditorStyles.centeredGreyMiniLabel);
            }
        }

        private static void DrawPiece(Rect board, float cell, int subdivisions, PieceDefinition piece)
        {
            Vector2Int first = piece.origin;
            HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();
            for (int index = 0; index < piece.cells.Count; index++)
            {
                Vector2Int position = piece.origin + QuarterTurnUtility.Rotate(piece.cells[index].localCell, piece.quarterTurns);
                if (index == 0)
                    first = position;
                DrawCells(board, cell, position, Vector2Int.one, piece.color);
                occupied.Add(position);
            }

            foreach (Vector2Int position in occupied)
                DrawOutline(board, cell, position, occupied);

            string mark = GetMark(piece);
            if (mark.Length > 0)
                GUI.Label(GetRect(board, cell, first, Vector2Int.one * subdivisions), mark, EditorStyles.whiteMiniLabel);
        }

        /// <summary>Lines only where the piece ends, so neighbours of the same colour stay apart.</summary>
        private static void DrawOutline(Rect board, float cell, Vector2Int position, HashSet<Vector2Int> occupied)
        {
            float left = board.x + position.x * cell;
            float top = board.yMax - (position.y + 1) * cell;
            if (!occupied.Contains(position + Vector2Int.left))
                EditorGUI.DrawRect(new Rect(left, top, OutlineWidth, cell), OutlineColor);
            if (!occupied.Contains(position + Vector2Int.right))
                EditorGUI.DrawRect(new Rect(left + cell - OutlineWidth, top, OutlineWidth, cell), OutlineColor);
            if (!occupied.Contains(position + Vector2Int.up))
                EditorGUI.DrawRect(new Rect(left, top, cell, OutlineWidth), OutlineColor);
            if (!occupied.Contains(position + Vector2Int.down))
                EditorGUI.DrawRect(new Rect(left, top + cell - OutlineWidth, cell, OutlineWidth), OutlineColor);
        }

        /// <summary>First letter of the special kind, or the ice count.</summary>
        private static string GetMark(PieceDefinition piece)
        {
            if (piece.frozenMoveCount > 0)
                return piece.frozenMoveCount.ToString();
            return piece.specialBlockType != PieceSpecialBlockType.Normal
                ? piece.specialBlockType.ToString().Substring(0, 1)
                : string.Empty;
        }

        private static void DrawCells(Rect board, float cell, Vector2Int origin, Vector2Int size, Color color)
        {
            EditorGUI.DrawRect(GetRect(board, cell, origin, size), color);
        }

        // Board rows count up, window rows count down. Slight overlap hides seams between cells.
        private static Rect GetRect(Rect board, float cell, Vector2Int origin, Vector2Int size)
        {
            return new Rect(
                board.x + origin.x * cell,
                board.yMax - (origin.y + size.y) * cell,
                size.x * cell + SeamOverlap,
                size.y * cell + SeamOverlap);
        }
    }
}
