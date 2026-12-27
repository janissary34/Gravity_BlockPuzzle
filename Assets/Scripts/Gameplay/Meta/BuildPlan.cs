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
        /// Every visible pixel is one block; <see cref="BuildOrder"/> decides which one comes next.
        /// </summary>
        /// <param name="pixels">Rows from the bottom up, each from left to right.</param>
        public static BuildPlan FromPixels(string name, int coinReward, int width, Color32[] pixels)
        {
            if (pixels == null)
                throw new ArgumentNullException(nameof(pixels));
            if (width <= 0 || pixels.Length == 0 || pixels.Length % width != 0)
                throw new ArgumentException($"{pixels.Length} pixels do not fill rows of {width}.", nameof(width));

            var blocks = new List<BuildBlock>(pixels.Length);
            foreach (int cell in BuildOrder.Resolve(width, pixels))
                blocks.Add(new BuildBlock(cell % width, cell / width, pixels[cell]));

            return new BuildPlan(name, coinReward, width, pixels.Length / width, blocks);
        }
    }
}
