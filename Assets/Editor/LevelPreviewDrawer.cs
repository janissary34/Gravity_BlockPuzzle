using System;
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

        /// <summary>Takes a square from the current layout and draws the level in it. No level takes no space.</summary>
        public static void DrawLayout(GravityLevelDefinition level, float size)
        {
            if (level == null)
                return;

            Rect area = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size));
            if (Event.current.type == EventType.Repaint)
                Draw(area, level);
        }

        public static void Draw(Rect area, GravityLevelDefinition level)
        {
            DrawBoard(new Canvas(area, level, SeamOverlap, EditorGUI.DrawRect, (rect, text, style) => GUI.Label(rect, text, style)), level);
        }

        /// <summary>
        /// Paints the same picture without counters into a new texture that the
        /// caller owns. Uses no GPU, so import workers can run it too.
        /// </summary>
        public static Texture2D CreateTexture(GravityLevelDefinition level, int width, int height)
        {
            Color[] pixels = new Color[width * height];
            Canvas canvas = new Canvas(
                new Rect(0f, 0f, width, height),
                level,
                0f,
                (rect, color) => FillPixels(pixels, width, height, rect, color),
                null);
            DrawBoard(canvas, level);

            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        private static void DrawBoard(Canvas canvas, GravityLevelDefinition level)
        {
            canvas.Fill(canvas.Board, BoardColor);
            LevelBoardSnapshotBuilder.VisitBlockedCells(
                level,
                (position, source) => canvas.FillCells(new Vector2Int(position.X, position.Y), Vector2Int.one, WallColor));
            foreach (ElevatorRevealDefinition elevator in level.elevators)
                canvas.FillCells(elevator.bounds.origin, elevator.bounds.size, ElevatorColor);
            foreach (PieceDefinition piece in level.pieces)
                DrawPiece(canvas, level.subdivisions, piece);
            foreach (BoxRevealDefinition box in level.boxes)
            {
                canvas.FillCells(box.bounds.origin, box.bounds.size, BoxColor);
                canvas.Label?.Invoke(
                    canvas.GetRect(box.bounds.origin, box.bounds.size), box.targetShredCount.ToString(), EditorStyles.centeredGreyMiniLabel);
            }
        }

        private static void DrawPiece(Canvas canvas, int subdivisions, PieceDefinition piece)
        {
            Vector2Int first = piece.origin;
            HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();
            for (int index = 0; index < piece.cells.Count; index++)
            {
                Vector2Int position = piece.origin + QuarterTurnUtility.Rotate(piece.cells[index].localCell, piece.quarterTurns);
                if (index == 0)
                    first = position;
                canvas.FillCells(position, Vector2Int.one, piece.color);
                occupied.Add(position);
            }

            foreach (Vector2Int position in occupied)
                DrawOutline(canvas, position, occupied);

            string mark = GetMark(piece);
            if (mark.Length > 0)
                canvas.Label?.Invoke(canvas.GetRect(first, Vector2Int.one * subdivisions), mark, EditorStyles.whiteMiniLabel);
        }

        /// <summary>Lines only where the piece ends, so neighbours of the same colour stay apart.</summary>
        private static void DrawOutline(Canvas canvas, Vector2Int position, HashSet<Vector2Int> occupied)
        {
            float cell = canvas.Cell;
            float left = canvas.Board.x + position.x * cell;
            float top = canvas.Board.yMax - (position.y + 1) * cell;
            if (!occupied.Contains(position + Vector2Int.left))
                canvas.Fill(new Rect(left, top, OutlineWidth, cell), OutlineColor);
            if (!occupied.Contains(position + Vector2Int.right))
                canvas.Fill(new Rect(left + cell - OutlineWidth, top, OutlineWidth, cell), OutlineColor);
            if (!occupied.Contains(position + Vector2Int.up))
                canvas.Fill(new Rect(left, top, cell, OutlineWidth), OutlineColor);
            if (!occupied.Contains(position + Vector2Int.down))
                canvas.Fill(new Rect(left, top + cell - OutlineWidth, cell, OutlineWidth), OutlineColor);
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

        // Texture rows count up, canvas rows count down.
        private static void FillPixels(Color[] pixels, int width, int height, Rect rect, Color color)
        {
            int left = Mathf.Clamp(Mathf.RoundToInt(rect.xMin), 0, width);
            int right = Mathf.Clamp(Mathf.RoundToInt(rect.xMax), 0, width);
            int bottom = Mathf.Clamp(Mathf.RoundToInt(height - rect.yMax), 0, height);
            int top = Mathf.Clamp(Mathf.RoundToInt(height - rect.yMin), 0, height);
            Color opaque = new Color(color.r, color.g, color.b, 1f);
            for (int y = bottom; y < top; y++)
            {
                for (int x = left; x < right; x++)
                    pixels[y * width + x] = Color.Lerp(pixels[y * width + x], opaque, color.a);
            }
        }

        /// <summary>Where the board sits in the picture and how a rectangle or text gets there.</summary>
        private sealed class Canvas
        {
            private readonly float seamOverlap;

            public Canvas(
                Rect area,
                GravityLevelDefinition level,
                float seamOverlap,
                Action<Rect, Color> fill,
                Action<Rect, string, GUIStyle> label)
            {
                this.seamOverlap = seamOverlap;
                Fill = fill;
                Label = label;
                Cell = Mathf.Min(area.width / level.FineColumns, area.height / level.FineRows);
                Vector2 size = new Vector2(level.FineColumns, level.FineRows) * Cell;
                Board = new Rect(area.center - size * .5f, size);
            }

            public Rect Board { get; }
            public float Cell { get; }
            public Action<Rect, Color> Fill { get; }

            /// <summary>Null when the target cannot show text.</summary>
            public Action<Rect, string, GUIStyle> Label { get; }

            public void FillCells(Vector2Int origin, Vector2Int size, Color color)
            {
                Fill(GetRect(origin, size), color);
            }

            // Board rows count up, canvas rows count down. Slight overlap hides seams between cells in a window.
            public Rect GetRect(Vector2Int origin, Vector2Int size)
            {
                return new Rect(
                    Board.x + origin.x * Cell,
                    Board.yMax - (origin.y + size.y) * Cell,
                    size.x * Cell + seamOverlap,
                    size.y * Cell + seamOverlap);
            }
        }
    }
}
