using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>One block of a structure. The origin is the picture's lower left corner.</summary>
    public readonly struct BuildBlock
    {
        public readonly int X;
        public readonly int Y;
        public readonly Color32 Color;

        public BuildBlock(int x, int y, Color32 color)
        {
            X = x;
            Y = y;
            Color = color;
        }
    }

    /// <summary>A structure as the list of its blocks in the order they are built.</summary>
    public sealed class BuildPlan
    {
        public string Name { get; }
        public int CoinReward { get; }
        public int Width { get; }
        public int Height { get; }
        public IReadOnlyList<BuildBlock> Blocks { get; }

        private BuildPlan(string name, int coinReward, int width, int height, IReadOnlyList<BuildBlock> blocks)
        {
            Name = name;
            CoinReward = coinReward;
            Width = width;
            Height = height;
            Blocks = blocks;
        }

        /// <summary>
        /// Every visible pixel is one block. Rows are built from the ground up and each row
        /// starts where the one below it ended, so the next block is always next to the last one.
        /// </summary>
        /// <param name="pixels">Rows from the bottom up, each from left to right.</param>
        public static BuildPlan FromPixels(string name, int coinReward, int width, Color32[] pixels)
        {
            if (pixels == null)
                throw new ArgumentNullException(nameof(pixels));
            if (width <= 0 || pixels.Length == 0 || pixels.Length % width != 0)
                throw new ArgumentException($"{pixels.Length} pixels do not fill rows of {width}.", nameof(width));

            int height = pixels.Length / width;
            var blocks = new List<BuildBlock>(pixels.Length);
            bool toTheRight = true;
            for (int y = 0; y < height; y++)
            {
                int before = blocks.Count;
                for (int step = 0; step < width; step++)
                {
                    int x = toTheRight ? step : width - 1 - step;
                    Color32 color = pixels[y * width + x];
                    if (color.a > 0)
                        blocks.Add(new BuildBlock(x, y, color));
                }

                if (blocks.Count > before)
                    toTheRight = !toTheRight;
            }

            return new BuildPlan(name, coinReward, width, height, blocks);
        }
    }
}
