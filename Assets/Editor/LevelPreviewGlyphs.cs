using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Small pixel icons and digits for level pictures. Made of rectangles so
    /// a window and a CPU-painted thumbnail show the same marks.
    /// </summary>
    internal static class LevelPreviewGlyphs
    {
        public static readonly string[] Key =
        {
            "..###..",
            "..#.#..",
            "..###..",
            "...#...",
            "...##..",
            "...#...",
            "...##.."
        };

        public static readonly string[] Lock =
        {
            "..###..",
            ".#...#.",
            ".#...#.",
            "#######",
            "###.###",
            "###.###",
            "#######"
        };

        public static readonly string[] Scissor =
        {
            "#.....#",
            ".#...#.",
            ".##.##.",
            "..###..",
            "###.###",
            "#.#.#.#",
            "###.###"
        };

        public static readonly string[] BombBody =
        {
            "..#####..",
            ".#######.",
            "#########",
            "#########",
            "#########",
            "#########",
            "#########",
            ".#######.",
            "..#####.."
        };

        private const int DigitWidth = 3;
        private const int DigitHeight = 5;

        private static readonly string[][] Digits =
        {
            new[] { "###", "#.#", "#.#", "#.#", "###" },
            new[] { ".#.", "##.", ".#.", ".#.", "###" },
            new[] { "###", "..#", "###", "#..", "###" },
            new[] { "###", "..#", "###", "..#", "###" },
            new[] { "#.#", "#.#", "###", "..#", "..#" },
            new[] { "###", "#..", "###", "..#", "###" },
            new[] { "###", "#..", "###", "#.#", "###" },
            new[] { "###", "..#", "..#", ".#.", ".#." },
            new[] { "###", "#.#", "###", "#.#", "###" },
            new[] { "###", "#.#", "###", "..#", "###" }
        };

        /// <summary>Draws an icon around a centre point. <paramref name="unit"/> is the side of one icon pixel.</summary>
        public static void Draw(LevelPreviewCanvas canvas, string[] rows, Vector2 center, float unit, Color color, Color outline)
        {
            Vector2 topLeft = center - new Vector2(rows[0].Length, rows.Length) * (unit * .5f);
            DrawRows(canvas, rows, topLeft, unit, GetOutlineWidth(unit), outline);
            DrawRows(canvas, rows, topLeft, unit, 0f, color);
        }

        public static void DrawNumber(LevelPreviewCanvas canvas, int number, Vector2 center, float unit, Color color, Color outline)
        {
            string text = Mathf.Max(0, number).ToString();
            int step = DigitWidth + 1;
            Vector2 topLeft = center - new Vector2(text.Length * step - 1, DigitHeight) * (unit * .5f);
            for (int index = 0; index < text.Length; index++)
                DrawRows(canvas, Digits[text[index] - '0'], topLeft + Vector2.right * (index * step * unit), unit, GetOutlineWidth(unit), outline);
            for (int index = 0; index < text.Length; index++)
                DrawRows(canvas, Digits[text[index] - '0'], topLeft + Vector2.right * (index * step * unit), unit, 0f, color);
        }

        // Thinner than an icon pixel, so the gaps inside a mark stay open.
        private static float GetOutlineWidth(float unit)
        {
            return Mathf.Max(1f, Mathf.Round(unit * .5f));
        }

        /// <summary>One rectangle per run of set pixels, grown on every side by <paramref name="grow"/> canvas pixels.</summary>
        private static void DrawRows(LevelPreviewCanvas canvas, string[] rows, Vector2 topLeft, float unit, float grow, Color color)
        {
            for (int y = 0; y < rows.Length; y++)
            {
                string row = rows[y];
                for (int x = 0; x < row.Length; x++)
                {
                    if (row[x] != '#')
                        continue;

                    int end = x + 1;
                    while (end < row.Length && row[end] == '#')
                        end++;

                    // Shared rounded edges leave no gap between neighbouring pixels.
                    canvas.Fill(
                        Rect.MinMaxRect(
                            Mathf.Round(topLeft.x + x * unit) - grow,
                            Mathf.Round(topLeft.y + y * unit) - grow,
                            Mathf.Round(topLeft.x + end * unit) + grow,
                            Mathf.Round(topLeft.y + (y + 1) * unit) + grow),
                        color);
                    x = end;
                }
            }
        }
    }
}
