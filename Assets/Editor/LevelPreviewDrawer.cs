using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Draws a small picture of a level's opening board: shapes, colours and a
    /// simple mark for every special piece and area. Rough on purpose, no game art.
    /// </summary>
    internal static class LevelPreviewDrawer
    {
        private const string VisualConfigPath = "Assets/PieceVisualConfig.asset";
        private const float SeamOverlap = .5f;
        private const float OutlineWidth = 1f;
        // Icon pixels per grid block. More pixels make a smaller mark.
        private const float IconPixelsPerBlock = 9f;
        private const float BombPixelsPerBlock = 11f;
        private const float NumberPixelsPerBlock = 10f;
        private const float JointWidthInBlocks = .2f;
        private const float RopeWidthInBlocks = .12f;

        private static readonly Color BoardColor = new Color(.13f, .15f, .24f);
        private static readonly Color WallColor = new Color(.42f, .46f, .58f);
        private static readonly Color OutlineColor = new Color(.05f, .06f, .1f);
        private static readonly Color IceColor = new Color(.78f, .95f, 1f, .7f);
        private static readonly Color BoxColor = new Color(.5f, .31f, .13f, .7f);
        private static readonly Color BoxFrameColor = new Color(.93f, .64f, .3f);
        private static readonly Color ElevatorColor = new Color(.2f, .5f, .6f, .6f);
        private static readonly Color ElevatorFrameColor = new Color(.4f, .9f, 1f);
        private static readonly Color BombColor = new Color(.13f, .13f, .18f);
        private static readonly Color BombFuseColor = new Color(1f, .55f, .1f);
        private static readonly Color JointColor = new Color(1f, .82f, .18f);

        /// <summary>Takes a square from the current layout and draws the level in it. No level takes no space.</summary>
        public static void DrawLayout(GravityLevelDefinition level, float size)
        {
            if (level == null)
                return;

            Rect area = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size));
            if (Event.current.type == EventType.Repaint)
                DrawBoard(new LevelPreviewCanvas(area, level, SeamOverlap, EditorGUI.DrawRect), level);
        }

        /// <summary>
        /// Paints the same picture into a new texture that the caller owns.
        /// Uses no GPU, so import workers can run it too.
        /// </summary>
        public static Texture2D CreateTexture(GravityLevelDefinition level, int width, int height)
        {
            Color[] pixels = new Color[width * height];
            LevelPreviewCanvas canvas = new LevelPreviewCanvas(
                new Rect(0f, 0f, width, height),
                level,
                0f,
                (rect, color) => FillPixels(pixels, width, height, rect, color));
            DrawBoard(canvas, level);

            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        private static void DrawBoard(LevelPreviewCanvas canvas, GravityLevelDefinition level)
        {
            PieceVisualConfig config = AssetDatabase.LoadAssetAtPath<PieceVisualConfig>(VisualConfigPath);
            canvas.Fill(canvas.Board, BoardColor);
            LevelBoardSnapshotBuilder.VisitBlockedCells(
                level,
                (position, source) => canvas.FillCells(new Vector2Int(position.X, position.Y), Vector2Int.one, WallColor));

            // An elevator lies behind the board pieces that keep it closed, a box in front of everything.
            foreach (ElevatorRevealDefinition elevator in level.elevators)
            {
                DrawPieces(canvas, level, elevator.hiddenPieces, config);
                canvas.FillCells(elevator.bounds.origin, elevator.bounds.size, ElevatorColor);
            }

            DrawPieces(canvas, level, level.pieces, config);
            foreach (ElevatorRevealDefinition elevator in level.elevators)
                DrawElevatorFrame(canvas, elevator);
            DrawFrozenShredders(canvas, level);
            foreach (BoxRevealDefinition box in level.boxes)
                DrawBox(canvas, level, box, config);
        }

        /// <summary>Pieces, then their joints, then their marks, so a joint never covers a counter.</summary>
        private static void DrawPieces(
            LevelPreviewCanvas canvas, GravityLevelDefinition level, List<PieceDefinition> pieces, PieceVisualConfig config)
        {
            foreach (PieceDefinition piece in pieces)
                DrawPieceBody(canvas, piece);
            foreach (JointDefinition joint in level.joints)
                DrawJoint(canvas, level.subdivisions, pieces, joint);
            foreach (PieceDefinition piece in pieces)
                DrawPieceMark(canvas, level, piece, config);
        }

        private static void DrawPieceBody(LevelPreviewCanvas canvas, PieceDefinition piece)
        {
            HashSet<Vector2Int> occupied = GetCells(piece);
            foreach (Vector2Int position in occupied)
            {
                canvas.FillCells(position, Vector2Int.one, piece.color);
                if (piece.frozenMoveCount > 0)
                    canvas.Fill(canvas.GetRect(position, Vector2Int.one), IceColor);
            }

            foreach (Vector2Int position in occupied)
                DrawOutline(canvas, position, occupied);
        }

        private static HashSet<Vector2Int> GetCells(PieceDefinition piece)
        {
            HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();
            foreach (PieceCellDefinition cell in piece.cells)
                occupied.Add(piece.origin + QuarterTurnUtility.Rotate(cell.localCell, piece.quarterTurns));
            return occupied;
        }

        /// <summary>Lines only where the piece ends, so neighbours of the same colour stay apart.</summary>
        private static void DrawOutline(LevelPreviewCanvas canvas, Vector2Int position, HashSet<Vector2Int> occupied)
        {
            Rect cell = canvas.GetRect(position, Vector2Int.one);
            if (!occupied.Contains(position + Vector2Int.left))
                canvas.Fill(new Rect(cell.x, cell.y, OutlineWidth, cell.height), OutlineColor);
            if (!occupied.Contains(position + Vector2Int.right))
                canvas.Fill(new Rect(cell.xMax - OutlineWidth, cell.y, OutlineWidth, cell.height), OutlineColor);
            if (!occupied.Contains(position + Vector2Int.up))
                canvas.Fill(new Rect(cell.x, cell.y, cell.width, OutlineWidth), OutlineColor);
            if (!occupied.Contains(position + Vector2Int.down))
                canvas.Fill(new Rect(cell.x, cell.yMax - OutlineWidth, cell.width, OutlineWidth), OutlineColor);
        }

        private static void DrawPieceMark(
            LevelPreviewCanvas canvas, GravityLevelDefinition level, PieceDefinition piece, PieceVisualConfig config)
        {
            if (piece.cells.Count == 0)
                return;

            HashSet<Vector2Int> occupied = GetCells(piece);
            Vector2 center = canvas.GetPoint(GetMarkPosition(occupied, level.subdivisions));
            float iconUnit = GetUnit(canvas, IconPixelsPerBlock);
            Color badgeColor = config != null ? config.KeyLockBadgeColor : JointColor;
            switch (piece.specialBlockType)
            {
                case PieceSpecialBlockType.Bomb:
                    DrawBomb(canvas, center, Mathf.CeilToInt(piece.bombTimerSeconds));
                    break;
                case PieceSpecialBlockType.Key:
                    LevelPreviewGlyphs.Draw(canvas, LevelPreviewGlyphs.Key, center, iconUnit, badgeColor, OutlineColor);
                    break;
                case PieceSpecialBlockType.Lock:
                    LevelPreviewGlyphs.Draw(canvas, LevelPreviewGlyphs.Lock, center, iconUnit, badgeColor, OutlineColor);
                    break;
                case PieceSpecialBlockType.Scissor:
                    LevelPreviewGlyphs.Draw(
                        canvas, LevelPreviewGlyphs.Scissor, center, iconUnit, GetPairColor(level, config, piece.pieceId), OutlineColor);
                    break;
                case PieceSpecialBlockType.Rope:
                    DrawRopes(canvas, level, config, piece, occupied);
                    break;
                default:
                    if (piece.frozenMoveCount > 0)
                        DrawCounter(canvas, piece.frozenMoveCount, center);
                    break;
            }
        }

        /// <summary>The middle of the piece, or the grid block nearest to it when a mark would not fit there.</summary>
        private static Vector2 GetMarkPosition(HashSet<Vector2Int> occupied, int subdivisions)
        {
            Vector2 min = Vector2.positiveInfinity;
            Vector2 max = Vector2.negativeInfinity;
            foreach (Vector2Int position in occupied)
            {
                min = Vector2.Min(min, position);
                max = Vector2.Max(max, position + Vector2Int.one);
            }

            Vector2 middle = (min + max) * .5f;
            float reach = (subdivisions - 1) * .5f;
            if (occupied.Contains(Vector2Int.FloorToInt(middle + new Vector2(-reach, -reach))) &&
                occupied.Contains(Vector2Int.FloorToInt(middle + new Vector2(-reach, reach))) &&
                occupied.Contains(Vector2Int.FloorToInt(middle + new Vector2(reach, -reach))) &&
                occupied.Contains(Vector2Int.FloorToInt(middle + new Vector2(reach, reach))))
                return middle;

            Vector2 nearest = middle;
            float nearestDistance = float.PositiveInfinity;
            foreach (Vector2Int position in occupied)
            {
                Vector2 block = new Vector2(
                    Mathf.Floor((float)position.x / subdivisions) + .5f,
                    Mathf.Floor((float)position.y / subdivisions) + .5f) * subdivisions;
                float distance = (block - middle).sqrMagnitude;
                if (distance >= nearestDistance)
                    continue;

                nearest = block;
                nearestDistance = distance;
            }

            return nearest;
        }

        private static void DrawBomb(LevelPreviewCanvas canvas, Vector2 center, int seconds)
        {
            float unit = GetUnit(canvas, BombPixelsPerBlock);
            LevelPreviewGlyphs.Draw(canvas, LevelPreviewGlyphs.BombBody, center, unit, BombColor, Color.white);
            canvas.Fill(new Rect(center.x + unit * 2f, center.y - unit * 6f, unit * 3f, unit * 2.5f), BombFuseColor);
            LevelPreviewGlyphs.DrawNumber(canvas, seconds, center, unit, Color.white, BombColor);
        }

        /// <summary>One band per linked Scissor in that pair's colour, only where the piece has cells.</summary>
        private static void DrawRopes(
            LevelPreviewCanvas canvas,
            GravityLevelDefinition level,
            PieceVisualConfig config,
            PieceDefinition piece,
            HashSet<Vector2Int> occupied)
        {
            int bottom = int.MaxValue;
            int top = int.MinValue;
            foreach (Vector2Int position in occupied)
            {
                bottom = Mathf.Min(bottom, position.y);
                top = Mathf.Max(top, position.y + 1);
            }

            int count = piece.ropeScissorPieceIds.Count;
            float width = Mathf.Max(2f, canvas.Block * RopeWidthInBlocks);
            for (int index = 0; index < count; index++)
            {
                float height = Mathf.Lerp(bottom, top, (index + 1f) / (count + 1f));
                float y = Mathf.Round(canvas.GetPoint(new Vector2(0f, height)).y - width * .5f);
                int row = Mathf.Min(top - 1, Mathf.FloorToInt(height));
                Color color = GetPairColor(level, config, piece.ropeScissorPieceIds[index]);
                foreach (Vector2Int position in occupied)
                {
                    if (position.y != row)
                        continue;

                    Rect cell = canvas.GetRect(position, Vector2Int.one);
                    canvas.Fill(new Rect(cell.x, y - 1f, cell.width, width + 2f), OutlineColor);
                    canvas.Fill(new Rect(cell.x, y, cell.width, width), color);
                }
            }
        }

        private static Color GetPairColor(GravityLevelDefinition level, PieceVisualConfig config, string scissorPieceId)
        {
            int pairIndex = level.GetScissorPairIndex(scissorPieceId);
            return config != null && pairIndex >= 0 ? config.GetScissorRopePairColor(pairIndex) : Color.white;
        }

        /// <summary>A bar between the two joined blocks. Joints of pieces outside the list are skipped.</summary>
        private static void DrawJoint(LevelPreviewCanvas canvas, int subdivisions, List<PieceDefinition> pieces, JointDefinition joint)
        {
            if (!TryGetBlockCenter(pieces, joint.endpointA, subdivisions, out Vector2 a) ||
                !TryGetBlockCenter(pieces, joint.endpointB, subdivisions, out Vector2 b))
                return;

            a = canvas.GetPoint(a);
            b = canvas.GetPoint(b);
            float half = Mathf.Max(3f, canvas.Block * JointWidthInBlocks) * .5f;
            Rect bar = Rect.MinMaxRect(
                Mathf.Min(a.x, b.x) - half, Mathf.Min(a.y, b.y) - half, Mathf.Max(a.x, b.x) + half, Mathf.Max(a.y, b.y) + half);
            canvas.Fill(new Rect(bar.x - 1f, bar.y - 1f, bar.width + 2f, bar.height + 2f), OutlineColor);
            canvas.Fill(bar, JointColor);
        }

        private static bool TryGetBlockCenter(
            List<PieceDefinition> pieces, JointEndpointDefinition endpoint, int subdivisions, out Vector2 center)
        {
            foreach (PieceDefinition piece in pieces)
            {
                if (piece.pieceId != endpoint.pieceId)
                    continue;

                Vector2Int first = QuarterTurnUtility.Rotate(endpoint.localBlockOrigin, piece.quarterTurns);
                Vector2Int last = QuarterTurnUtility.Rotate(
                    endpoint.localBlockOrigin + Vector2Int.one * (subdivisions - 1), piece.quarterTurns);
                center = piece.origin + (Vector2)(first + last + Vector2Int.one) * .5f;
                return true;
            }

            center = default;
            return false;
        }

        private static void DrawBox(
            LevelPreviewCanvas canvas, GravityLevelDefinition level, BoxRevealDefinition box, PieceVisualConfig config)
        {
            Rect rect = canvas.GetRect(box.bounds.origin, box.bounds.size);
            canvas.Fill(rect, BoardColor);
            DrawPieces(canvas, level, box.hiddenPieces, config);
            canvas.Fill(rect, BoxColor);
            canvas.DrawFrame(rect, Mathf.Max(2f, canvas.Cell * .5f), BoxFrameColor);
            DrawCounter(canvas, box.targetShredCount, rect.center);
        }

        /// <summary>Drawn over the pieces: a frame and the line where the two doors meet.</summary>
        private static void DrawElevatorFrame(LevelPreviewCanvas canvas, ElevatorRevealDefinition elevator)
        {
            Rect rect = canvas.GetRect(elevator.bounds.origin, elevator.bounds.size);
            canvas.DrawFrame(rect, Mathf.Max(1f, canvas.Cell * .4f), ElevatorFrameColor);
            canvas.Fill(new Rect(rect.center.x - .5f, rect.y, 1f, rect.height), ElevatorFrameColor);
        }

        /// <summary>An ice strip with its counter along the board bottom, above the frozen columns.</summary>
        private static void DrawFrozenShredders(LevelPreviewCanvas canvas, GravityLevelDefinition level)
        {
            foreach (FrozenShredderSectionDefinition section in level.frozenShredderSections)
            {
                Rect strip = canvas.GetRect(
                    new Vector2Int(section.startColumn * level.subdivisions, 0),
                    new Vector2Int(section.columnCount * level.subdivisions, 1));
                canvas.Fill(strip, IceColor);
                DrawCounter(canvas, section.requiredPieceCount, new Vector2(strip.center.x, strip.yMax - canvas.Block * .5f));
            }
        }

        private static void DrawCounter(LevelPreviewCanvas canvas, int count, Vector2 center)
        {
            LevelPreviewGlyphs.DrawNumber(canvas, count, center, GetUnit(canvas, NumberPixelsPerBlock), Color.white, OutlineColor);
        }

        // Below one pixel a mark would lose its shape, so it may grow past its block on a crowded board.
        private static float GetUnit(LevelPreviewCanvas canvas, float pixelsPerBlock)
        {
            return Mathf.Max(1f, canvas.Block / pixelsPerBlock);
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
    }
}
